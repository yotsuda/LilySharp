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
import { getPreviewHtml } from '../src/previewHtml';
import { DeckSkin, deckSkinOf } from '../src/previewDeck';

// Session 1295 (review F3, stage 1): the page stands in a file of its own that knows no VS Code,
// so the text the webview is handed can be BUILT here — until then the tests could only read the
// template's source and cut functions out of it.
describe('the preview\'s page, built', () => {
    const html = getPreviewHtml('font://music', 'font://brace', 'csp://source', 'NONCE', 'dark', '/* text fonts */',
        { script: 'synth://script', processor: 'synth://processor', soundFont: 'synth://sf', stretch: 'synth://stretch' },
        'Some "MIDI" Port');
    const inline = [...html.matchAll(/<script nonce="NONCE">([\s\S]*?)<\/script>/g)].map(m => m[1]);

    it('is one document, every script of it under the nonce', () => {
        assert.ok(html.startsWith('<!DOCTYPE html>') && html.endsWith('</html>'));
        assert.equal((html.match(/<script\b/g) ?? []).length, 3);
        assert.equal((html.match(/<script nonce="NONCE"/g) ?? []).length, 3);
        assert.equal(inline.length, 2);
        assert.match(html, /script-src 'nonce-NONCE' csp:\/\/source /);
        assert.match(html, /<script nonce="NONCE" src="synth:\/\/script"><\/script>/);
    });
    it('carries what the host gave it', () => {
        assert.match(html, /const mode = 'dark';/);
        assert.match(html, /let themeMode = 'dark';/);
        assert.match(html, /processor: 'synth:\/\/processor', soundFont: 'synth:\/\/sf', stretch: 'synth:\/\/stretch', midiOutput: "Some \\"MIDI\\" Port" \};/);
        assert.match(html, /const HIGHLIGHT_THRESHOLD = 50;/);
        assert.ok(html.includes('/* text fonts */'));
        // Nothing of the template is left unfilled where the host's values go.
        assert.ok(!/\$\{(nonce|cspSource|theme|fontUri|braceFontUri|textFontCss|synth\.\w+|PLAIN_TONES_JS|FOLLOW_SCROLL_\w+)\}/.test(html));
    });
    it('has scripts a browser can read: each is JavaScript that compiles', () => {
        for (const code of inline) {
            assert.doesNotThrow(() => new vm.Script(code));
        }
        // …and the big one is the page's: it is where the page tells the host it is ready.
        assert.match(inline[1], /vscode\.postMessage\(\{ type: 'webviewReady' \}\);\s*$/);
    });
    // Owner's report 2026-12-01: the step keys stepped a midiInstrument in silence — the preview,
    // never clicked, could not sound (the browser's autoplay rule), and only the status bar said so.
    it('says on the page itself that a click lets the sound through, and replaces a context a click cannot wake', () => {
        assert.match(html, /vscode\.postMessage\(\{ type: 'audioBlocked', state: audioCtx\.state \}\);[\s\S]{0,400}?showClickToHear\(\);/);
        // Kept until the page is clicked (owner's request 2026-12-01): no timer takes it away, a flash gives it back.
        assert.match(html, /function showClickToHear\(\) \{\s*clickToHear = true;\s*zoomInfo\.textContent = 'Click the preview once to hear its sound';\s*zoomInfo\.classList\.add\('visible'\);\s*\}/);
        assert.match(html, /function infoDone\(\) \{\s*if \(clickToHear\) \{ showClickToHear\(\); \} else \{ zoomInfo\.classList\.remove\('visible'\); \}\s*\}/);
        // …and every word in that place ends there: the zoom's "100%" at each render took it away (owner's report).
        assert.doesNotMatch(html, /setTimeout\(\(\) => \{?\s*zoomInfo\.classList\.remove\('visible'\)/);
        assert.match(html, /hideTimeout = setTimeout\(infoDone, 1500\);/);
        assert.match(html, /function resumeAudioOnGesture\(\) \{\s*if \(clickToHear\) \{ clickToHear = false; zoomInfo\.classList\.remove\('visible'\); \}[\s\S]{0,500}?ensureRunning\(ctx, AUDIO_WAKE_WAIT_MS\)[\s\S]{0,300}?rebuildAudio\('a click did not wake it'\)/);
    });
});

// Owner's decision 2026-11-30: the deck's skin, lilysharp.preview.deck — black, walnut, or black
// between walnut cheeks — a class on <html> set before the body parses, swapped on a message.
describe('the deck\'s skin', () => {
    const build = (deck: DeckSkin) => getPreviewHtml('font://music', 'font://brace', 'csp://source', 'NONCE', 'dark', '',
        undefined, '', deck);
    /** The class the head script leaves on <html>, run as a browser would. */
    function rootClasses(deck: DeckSkin): string[] {
        const head = build(deck).match(/<script nonce="NONCE">([\s\S]*?)<\/script>/)![1];
        const classes = new Set<string>();
        const documentElement = { classList: {
            toggle: (c: string, on: boolean) => { if (on) { classes.add(c); } else { classes.delete(c); } },
            add: (c: string) => classes.add(c),
        } };
        vm.runInNewContext(head, { document: { documentElement }, window: { matchMedia: () => ({ matches: false }) } });
        return [...classes].filter(c => c.startsWith('deck-'));
    }

    it('reads the setting, anything else black', () => {
        assert.equal(deckSkinOf('walnut'), 'walnut');
        assert.equal(deckSkinOf('walnutCheeks'), 'walnutCheeks');
        assert.equal(deckSkinOf('black'), 'black');
        assert.equal(deckSkinOf('maple'), 'black');
        assert.equal(deckSkinOf(undefined), 'black');
    });
    it('is a class on <html> before the body: none for black', () => {
        assert.deepEqual(rootClasses('black'), []);
        assert.deepEqual(rootClasses('walnut'), ['deck-walnut']);
        assert.deepEqual(rootClasses('walnutCheeks'), ['deck-walnutCheeks']);
    });
    it('has rules for each wood skin, and the page swaps it on setDeckSkin', () => {
        const html = build('black');
        assert.match(html, /:root\.deck-walnut #deck \{/);
        // (the mixer and the Range panel alike — owner's request 2026-11-30 — and the tempo panel, 2026-12-01)
        assert.match(html, /:root\.deck-walnut #practicePanel, :root\.deck-walnut #tempoPanel, :root\.deck-walnut #rangePanel \{/);
        assert.match(html, /:root\.deck-walnut #tempoPanel \.mlabel \{/);
        assert.match(html, /:root\.deck-walnutCheeks #deck \{/);
        assert.match(html, /:root\.deck-walnutCheeks #practicePanel, :root\.deck-walnutCheeks #tempoPanel, :root\.deck-walnutCheeks #rangePanel \{/);
        assert.match(html, /\n\s*#rangePanel \{/);
    });
    // The tempo panel in the deck's skin as the mixer is (owner's decision 2026-12-01): its metal, its
    // keys, its fader and scale, its close key; its one line laid out for itself, the mixer's top
    // for the MIX row.
    it('dresses the tempo panel as the mixer, and lays out both panels\' tops', () => {
        const html = build('black');
        assert.match(html, /\n\s*#practicePanel, #tempoPanel \{\s*color-scheme: dark;/);
        assert.match(html, /#practicePanel \.mlabel, #practicePanel button\.mfold, #practicePanel \.plbl, #tempoPanel \.mlabel \{/);
        assert.match(html, /#tempoPanel button\[aria-pressed="true"\]:not\(\.mfold\):not\(\.panel-close\) \{/);
        assert.match(html, /#practicePanel input\.fader, #tempoPanel input\.fader \{ width: 148px;/);
        assert.match(html, /#tempoPanel input\[type="range"\]#tempoSlider::-webkit-slider-runnable-track \{/);
        assert.match(html, /#tempoPanel input\[type="range"\]\.fader::-webkit-slider-thumb \{/);
        assert.match(html, /#tempoPanel button\.picto \{/);
        assert.match(html, /#practicePanel \.panel-close, #tempoPanel \.panel-close, #rangePanel \.panel-close \{/);
        assert.match(html, /#tempoPanel button:disabled:not\(\.mfold\)/);
        // The tempo panel's lines: the close key right of Count-in, 16px between, the tops aligned; the metronome's
        // row under the tempo's, its key under Count-in, its fader a level fader as the mixer's.
        assert.match(html, /#tempoPanel \.panel-close \{ margin: 8px 9px -34px 8px; \}\s*#tempoPanel \.mgroup \{ padding-top: 8px; \}\s*#tempoPanel \.mhead\.mtempo \{ padding-right: 49px; \}/);
        assert.match(html, /#tempoPanel \.mhead\.mclick \{ margin-top: 6px; \}/);
        // (TIMING as tall as the faders' rows: the three rows an even 32px apart)
        assert.match(html, /#tempoPanel \.mhead\.mtiming \{ min-height: 26px; \}/);
        assert.match(html, /#practicePanel input\[type="range"\]\.fader\.db, #tempoPanel input\[type="range"\]\.fader\.db \{/);
        // (its track the mixer's too: 26px tall — without it the scale was squeezed into the browser's own track)
        assert.match(html, /#practicePanel input\[type="range"\]\.fader::-webkit-slider-runnable-track, #tempoPanel input\[type="range"\]\.fader::-webkit-slider-runnable-track \{\s*height: 26px;/);
        assert.match(html, /#tempoPanel \.mtitle \{ width: 8\.2em; white-space: nowrap; \}/);
        // The mixer's top: the MIX row beside the close key; nothing of the tempo row is left there.
        assert.match(html, /#practicePanel #mixGroup \{ padding-top: 8px; \}\s*#practicePanel #mixGroup > \.mhead:first-child, #practicePanel #dawMixNote \{ padding-right: 34px; \}/);
        assert.doesNotMatch(html, /#practicePanel[^{,]*(mtempo|tempoSlider|tempoValue|countInBtn|picto)/);
        assert.match(html, /case 'setDeckSkin':\s*applyDeckSkin\(message\.skin\);/);
    });
    // Owner's request 2026-12-01: the voices' microphone a lamp in the key, not a disc over its corner.
    it('lights the voices\' microphone inside ▶ and a voice\'s line, a lamp of the state\'s colour', () => {
        const html = build('black');
        assert.match(html, /#deck \.voice-badge, #practicePanel \.parts \.voice-badge \{\s*right: 4px; bottom: 3px; width: 9px; height: 9px; padding: 0;\s*background: none; border-radius: 0;/);
        for (const state of ['preparing', 'ready', 'failed'])
            assert.match(html, new RegExp(`#deck \\.voice-badge\\[data-state="${state}"\\], #practicePanel \\.parts \\.voice-badge\\[data-state="${state}"\\] \\{\\s*color: [^;]+; filter: drop-shadow`));
        assert.doesNotMatch(html, /#(deck|practicePanel) \.voice-badge \{ background: #1b1d20; \}/);
    });
});
