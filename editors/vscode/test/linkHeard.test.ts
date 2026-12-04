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
import { HeardPart, heardOf } from '../src/linkHeard';
import { PracticeState } from '../src/webview/playbackCore';

// Owner's report 2026-12-02: a part a voice sings, its instrument turned on in the preview's mixer, played nothing in its
// VST3 sound (Suonatore leaves a sung note to the voice) or the sound font's midiInstrument. The owner's decisions: "it has
// to sound as the mixer is set" (2026-12-01), and the song stays what the score says, the mixer's state beside it (A).

const parts: HeardPart[] = [
    { Name: 'vn', Sung: true, InScore: true },
    { Name: 'kit', Sung: false, InScore: false },
    { Name: 'bass', Sung: false, InScore: true },
];
const menu = (over: Partial<PracticeState> = {}): PracticeState => ({ speed: 1, muted: [], click: false, countIn: false, ...over });

describe('what the preview hears, for a player with no mixer of its own', () => {
    it('plays a sung part\'s sung notes on its instrument only when the mixer turned the instrument on', () => {
        assert.deepEqual(heardOf(parts, null, menu()).InstrumentsWithVoices, []);
        assert.deepEqual(heardOf(parts, null, menu({ instrumentsOn: ['vn'] })).InstrumentsWithVoices, ['vn']);
        // …not while the part itself is off.
        assert.deepEqual(heardOf(parts, null, menu({ instrumentsOn: ['vn'], muted: ['vn'] })).InstrumentsWithVoices, []);
    });

    it('says every line on or off: a part muted, one the score leaves out unless turned on, a voice turned off', () => {
        const on = (h: ReturnType<typeof heardOf>, kind: string, name?: string) => h.Lines.find(l => l.Kind === kind && l.Name === name)?.On;
        const plain = heardOf(parts, null, menu());
        assert.equal(on(plain, 'part', 'vn'), true);
        assert.equal(on(plain, 'voice', 'vn'), true);
        assert.equal(on(plain, 'part', 'kit'), false);
        assert.equal(on(plain, 'score'), true);
        const set = heardOf(parts, null, menu({ muted: ['bass'], extraOn: ['kit'], voicesOff: ['vn'] }));
        assert.equal(on(set, 'part', 'bass'), false);
        assert.equal(on(set, 'part', 'kit'), true);
        assert.equal(on(set, 'voice', 'vn'), false);
    });

    it('reads the mix heard as the preview and the exports read it: its rows, its switches, the faders while none is heard', () => {
        const mix = { Lines: [{ Kind: 'part', Track: 'bass', Gain: 0.5, Pan: -0.5 }, { Kind: 'part', Track: 'vn', On: true }, { Kind: 'voice', Track: 'vn', Gain: 0.25 }] };
        const heard = heardOf(parts, mix, menu());
        const bass = heard.Lines.find(l => l.Kind === 'part' && l.Name === 'bass')!;
        assert.equal(bass.Gain, 0.5);
        assert.ok(Math.abs(bass.Volume! - -6.0206) < 1e-3);
        assert.equal(bass.Pan, -0.5);
        assert.equal(heard.Lines.find(l => l.Kind === 'voice')!.Gain, 0.25);
        // A sung part's line `on` in the mix: its instrument beside the voice (underMixSwitches), as the preview hears it.
        assert.deepEqual(heard.InstrumentsWithVoices, ['vn']);
        // The mixer's own faders while no mix is heard stand in for the mix.
        const own = heardOf(parts, mix, menu({ mixNow: { parts: { bass: { gain: 1 } } } }));
        assert.equal(own.Lines.find(l => l.Kind === 'part' && l.Name === 'bass')!.Gain, 1);
        // A page whose lists are the mix's already: the switches are not laid on again.
        assert.deepEqual(heardOf(parts, mix, menu({ mixSwitched: true })).InstrumentsWithVoices, []);
    });

    it('is the link\'s own call beside the song, told when the mixer changes, and the preview says who sets the sound', () => {
        const src = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8');
        const link = src('link.ts'), ext = src('extension.ts'), page = src('previewHtml.ts');
        assert.match(link, /heard\(lys: vscode\.Uri, options\?: LinkSongOptions\): Promise<LinkHeard \| undefined>;/);
        assert.match(link, /onDidChangeHeard: vscode\.Event<vscode\.Uri>;/);
        // The score the preview shows, for the player (owner's report 2026-12-02: the preview on score english, Suonatore's
        // own player sang the first score's Japanese, asking with no score); told when the picker turns it, or a preview opens.
        assert.match(link, /shownScore\(lys: vscode\.Uri\): string \| undefined;/);
        assert.match(ext, /shownScore: lys => previewPanels\.has\(lys\.toString\(\)\) \? \(selectedRenders\.get\(lys\.toString\(\)\) \|\| ''\) : undefined,/);
        assert.match(ext, /selectedRenders\.set\(uri, message\.renderName\);\s*\/\/[^\n]*\n\s*tellShownScoreChanged\(vscode\.Uri\.parse\(uri\)\);/);
        assert.match(link, /return heardOf\(song\.Parts\.map\(p => \(\{ Name: p\.Name, Sung: p\.Sung, InScore: p\.InScore \}\)\), mix, practice\);/);
        assert.match(ext, /if \(JSON\.stringify\(was\) !== JSON\.stringify\(now\)\) \{ tellHeardChanged\(vscode\.Uri\.parse\(uri\)\); \}/);
        assert.match(page, /message\.followsMixer \? "Playing with " \+ dawPlayerName \+ ": this mixer sets what you hear, its VST3 sounds too\."/);
        // A stretch the page would play by itself goes to the player too: a bar alone (Alt+M), an AI change's place.
        assert.match(page, /function auditionMeasure\(start, end\) \{\s*if \(dawPlayStretch\(n => n\.S >= start && n\.S < end\)\) \{ return; \}/);
        assert.match(page, /if \(dawPlayStretch\(n => named\.has\(n\.S\)\)\) return;/);
        // The player of the VST3 sounds started as the preview opens, as the voices are prepared (owner's decision 2026-12-02),
        // once for the preview; Play starts it where it is not (closed by hand, or it did not start).
        assert.match(link, /setPlayerStarter\(starter: PlayerStarter \| undefined\): void;/);
        // (once for each file the preview shows: the follower turned to another score with VST3 sounds starts it for that one)
        assert.match(ext, /const autoStarted = new WeakMap<vscode\.WebviewPanel, Set<string>>\(\);/);
        assert.match(ext, /if \(name && !started\.has\(uri\)\) \{\s*started\.add\(uri\);\s*void startPlayer\(uri, panel, 'the preview'\);/);
        assert.match(ext, /message\.type === 'dawStart'\) \{[\s\S]{0,300}await startPlayer\(uri, panel, 'Play'\);/);
        assert.match(page, /case 'dawStarting':[\s\S]{0,400}vstState = 'loading';/);
        // Play before it is ready plays at once in the sound font, and goes over to the player the moment it is there, from
        // where it is (owner's decision 2026-12-02); Stop lets nothing go over; a player that does not come leaves the sound font.
        assert.match(page, /if \(vstState === 'loading' \|\| \(dawStartable && !dawStartTried\)\) \{\s*handOverToPlayer = true;/);
        // …and, come before the page has begun (Play's notes still asked for), the notes are the player's to play from the A flag
        // (owner's report 2026-12-04: the lamp lit and the sound font played on).
        assert.match(page, /if \(dawPlayerName && handOverToPlayer\) \{\s*handOverToPlayer = false;\s*if \(playClock\) handOver\(\);\s*else if \(playUiOn && !paused\) pendingDawPlay = true;/);
        assert.match(page, /function handOver\(\) \{[\s\S]{0,500}const q = Math\.max\(0, Math\.round\(qOfSeconds\(rawBeats, t\) \* 1e6\) \/ 1e6\);\s*stopPlayback\(\);\s*vscode\.postMessage\(\{ type: 'dawPlay', q,/);
        assert.match(page, /getElementById\('stopBtn'\)\.addEventListener\('click', \(\) => \{\s*clearShownBar\(\);\s*\/\/[^\n]*\n\s*handOverToPlayer = false;/);
        assert.match(page, /if \(handOverToPlayer\) \{ handOverToPlayer = false; flashInfo\(\(message\.reason \|\| 'The player did not start'\) \+ ': the sound font plays on'/);
        assert.match(ext, /await starter\.start\(vscode\.Uri\.parse\(uri\), p => \{/);
        assert.match(ext, /name = starter && !dawPlayerOf\(uri\) && starter\.wants\(vscode\.Uri\.parse\(uri\)\) \? starter\.name : null;/);
        // The instruments' badge and bar over Play (owner's decision 2026-12-02): the top for the instruments, the bottom for the voices.
        assert.match(page, /<span id="vstBadge" class="vst-badge" role="status" hidden aria-label="VST3 instruments">/);
        assert.match(page, /\.vst-badge \{\s*position: absolute; right: -5px; top: -5px;/);
        assert.match(page, /\.toolbar \.vst-bar \{\s*\/\*[^*]*\*\/\s*position: absolute; left: 4px; right: 4px; top: -5px;/);
        assert.match(page, /const VST_LOADING_SHOWN_MS = 700;/);
        // The lamp on each VST3 part's line in the mixer too, in the same state (owner's request 2026-12-02).
        assert.match(ext, /vstParts = \(song\.Parts \?\? \[\]\)\.filter\(p => p\.Sound\)\.map\(p => p\.Name\);/);
        assert.match(page, /\} else if \(kind === 'part' && vstParts\.has\(levelKey\)\) \{[\s\S]{0,400}lamp\.appendChild\(document\.querySelector\('#vstBadge svg'\)\.cloneNode\(true\)\);/);
        assert.match(page, /for \(const lamp of document\.querySelectorAll\('#partsList \.vst-badge'\)\) \{/);
        // Each part's own state as the player tells it (owner's decision 2026-12-02: each part goes over to its VST3 sound as
        // it is ready; Suonatore's request 8): loading with a bar along the line, ready, failed; one not told waits unlit.
        assert.match(link, /export interface PlayerStartProgress \{\s*done: number;\s*total: number;\s*part\?: string;\s*state\?: 'loading' \| 'ready' \| 'failed';/);
        assert.match(ext, /type: 'dawStartProgress', done: p\.done, total: p\.total, part: p\.part \?\? null, state: p\.state \?\? null/);
        assert.match(page, /vstPartStates\.set\(message\.part, message\.state\);/);
        assert.match(page, /: own \|\| \(told && state === 'loading' \? 'asleep' : state\);/);
        assert.match(page, /if \(rowBar\) rowBar\.hidden = rowState !== 'loading';/);
        assert.match(page, /const state = dawPlayerName \? \(dawFollowsMixer \? \(partsLoading \? 'loading' : 'ready'\) : null\)/);
        // (the voices' bar under Play ends where the instruments' bar over it does: owner's request 2026-12-02)
        assert.match(page, /\.toolbar \.voice-bar \{\s*position: absolute; left: 4px; right: 4px; bottom: -5px;/);
        // …a lamp in the key, as the microphone is (owner's request 2026-12-02): inside the face at its upper right.
        const deck = src('previewDeck.ts');
        assert.match(deck, /#deck \.vst-badge \{\s*right: 3.5px; top: 3px; width: 10px; height: 10px; padding: 0;\s*background: none; border-radius: 0;/);
        assert.match(page, /case 'dawStartProgress':/);
        assert.match(ext, /type: 'dawStartProgress', done: p\.done, total: p\.total/);        // The sound font standing in for a VST3 sound is said.
        assert.match(ext, /the preview plays its sound font here — a part\\'s VST3 sound plays when Suonatore plays the score/);
    });
});
