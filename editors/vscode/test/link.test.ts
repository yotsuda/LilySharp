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
import { extensionSource } from './extensionSource';

// docs/daw-link-design.md §4, step L0: the song a DAW plays from Lily#, on the extension's exports
// for the extension that links Lily# to a DAW (a promise kept by its version, as the stems' is).
describe('the link on the exports', () => {
    const link = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'link.ts'), 'utf8');

    it('is spread into what activate returns, beside the stems', () => {
        assert.match(extensionSource(), /\.\.\.linkApi\(\{\s*context, getClient: \(\) => \(clientReady \? client : undefined\), whenReady: ensureClientReady,\s*postToPreview: \(lys, message\) => void previewPanels\.get\(lys\.toString\(\)\)\?\.webview\.postMessage\(message\),\s*soundFont: \(\) => previewSoundFontPath\(context\.extensionUri\),\s*(?:\/\/[^\n]*\n\s*)?starterChanged: \(\) => \{[^\n]*\},\s*(?:\/\/[^\n]*\n\s*)?shownScore: lys => [^\n]*,\s*(?:\/\/[^\n]*\n\s*)?renderAudioAsHeard: lys => [^\n]*,\s*(?:\/\/[^\n]*\n\s*)?practiceFor: \(lys, score\) => \{[\s\S]{0,300}?previewPractice\.get\(panel\) : undefined;\s*\},\s*\}\),/);
    });

    it('gives the preview\'s sound font, so that a DAW plays the score with the same sound', () => {
        assert.match(link, /soundFont: \(\) => deps\.soundFont\(\),/);
        assert.match(fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'soundFont.ts'), 'utf8'), /export function previewSoundFontPath\(extensionUri: vscode\.Uri\): string \| undefined \{\s*return soundFontFile\(extensionUri\)\?\.file\.fsPath;/);
    });

    it('follows the DAW: its place goes to the .lys\'s preview, which lights the notes there and sounds nothing', () => {
        // …with when the DAW was there, placed then on the page's clock (not when the word came: it was late), and how far ahead
        // of what is heard it computes.
        assert.match(link, /follow: \(lys, at\) => \{[\s\S]*?deps\.postToPreview\(lys, playing \? \{ type: 'dawPosition', playing: true, q: at!\.q, bpm: at!\.bpm, at: at!\.at, lead: Math\.max\(0, at!\.lead\), \.\.\.cycle \} : \{ type: 'dawPosition', playing: false \}\);/);
        const page = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');
        assert.match(page, /const age = typeof message\.at === 'number' \? Date\.now\(\) - message\.at : -1;[\s\S]{0,400}const lead = typeof message\.lead === 'number' && message\.lead >= 0 && message\.lead < 2000 \? message\.lead : 0;\s*const now = performance\.now\(\) - \(age >= 0 && age < 1000 \? age : 0\) \+ lead;/);
    });

    it('carries its version, the song and its change, and asks the server for the song', () => {
        assert.match(link, /export const LINK_VERSION = 2;/);
        assert.match(link, /linkVersion: LINK_VERSION,\s*song: \(lys, options\) => songOf\(deps, lys, options \?\? \{\}\),\s*onDidChangeSong: changed\.event,/);
        assert.match(link, /client\.sendRequest<LinkSong>\('lilysharp\/link\/song', \{/);
        // The open document as it stands, else the file on the disk; the score as asked (every part goes).
        assert.match(link, /\.\.\.\(open \? \{ textDocument: \{ uri: lys\.toString\(\) \} \} : \{ path: lys\.fsPath \}\),\s*renderName: options\.score \?\? null,\s*\}\);/);
    });

    it('tells a change a moment after the edits rest, not with every keystroke', () => {
        assert.match(link, /export const LINK_SETTLE_MS = 300;/);
        assert.match(link, /setTimeout\(\(\) => \{ timers\.delete\(key\); changed\.fire\(uri\); \}, LINK_SETTLE_MS\)/);
    });
});

// The voices alone (docs/daw-link-design.md §1): a DAW's Suonatore plays the parts itself and takes the
// voices as audio, so renderStems can leave the parts unrendered.
describe('the stems for a DAW: the voices alone', () => {
    const stems = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'stems.ts'), 'utf8');
    it('renders no part and needs no sound font with voicesOnly', () => {
        assert.match(stems, /voicesOnly\?: boolean;/);
        assert.match(stems, /const soundFont = options\.voicesOnly \? undefined : await wavSoundFont\(deps\.context\);/);
        assert.match(stems, /const parts = options\.voicesOnly \? \[\] : notesByPart\(sung\.Notes, sung\.Parts\);/);
    });
    it('lets a DAW play the file for the preview\'s Play, and tells the preview which (setDawPlayer)', () => {
        const link = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'link.ts'), 'utf8');
        assert.match(link, /setDawPlayer: \(lys, player\) => \{\s*if \(player\) \{ dawPlayers\.set\(lys\.toString\(\), player\); \} else \{ dawPlayers\.delete\(lys\.toString\(\)\); \}\s*deps\.postToPreview\(lys, dawPlayerMessage\(lys\.toString\(\)\)\);/);
        // One message wherever the page is told (owner's report 2026-12-02: turned to a score with VST3 sounds, the page heard
        // the player without followsMixer and the instruments' lamp did not show).
        assert.match(link, /return \{ type: 'dawPlayer', name: player\?\.name \?\? null, followsMixer: player\?\.followsPreviewMixer === true \};/);
        assert.doesNotMatch(fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8'), /type: 'dawPlayer'/);
        const ext = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8');
        assert.match(ext, /if \(message\.type === 'dawPlay' \|\| message\.type === 'dawStop'\) \{[\s\S]{0,400}player\.play\(Math\.max\(0, message\.q\), typeof message\.to === 'number' && Number\.isFinite\(message\.to\) && message\.to > message\.q \? message\.to : null, message\.repeat === true\);[\s\S]{0,120}player\.stop\(\);/);
        assert.match(ext, /if \(message\.type === 'webviewReady'\) \{\s*\/\/ \(and whether a DAW plays this file for its Play\)/);
    });
});