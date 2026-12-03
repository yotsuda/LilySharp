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
import * as fs from 'fs';
import * as path from 'path';

// The README (owner's report 2026-12-03: its New Score and File > New File… links did nothing): the
// Extensions view runs a README's `command:` link for VS Code's own built-in extensions alone, and the
// Marketplace's page never — so the README names where a command is, and links none.
describe('the README', () => {
    it('links no command, and says where New Score is', () => {
        const readme = fs.readFileSync(path.join(__dirname, '..', '..', 'README.md'), 'utf8');
        assert.deepEqual([...readme.matchAll(/\]\(command:[^)]*\)/g)].map(m => m[0]), []);
        // (the New Score menu — Blank, AI, Audio, Scan, MusicXML — is File > New File…'s one entry; the
        // command palette's New Score opens a blank score, so it is not offered as the way in)
        assert.match(readme, /\*\*File > New File… → \*Lily# Score \(\.lys\)…\*\*\* is the door to everything/);
        assert.doesNotMatch(readme, /New Score \(Blank, AI, Audio, Scan, MusicXML\)…\*\* in the Command Palette/);
    });
});

// The walkthrough "Get started with Lily#" (owner's request 2026-12-03): the clickable way in that a
// README cannot be — every button works with nothing open (owner's report: the preview's and Ask AI's
// did nothing without a .lys): a song to hear, a song written down from a recording (New Score beside
// it), Compose with AI, the lessons, a voice, your instruments.
describe('the getting-started walkthrough', () => {
    it('has a button on every step that works with nothing open', () => {
        const root = path.join(__dirname, '..', '..');
        const manifest = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
        const own = new Set<string>(manifest.contributes.commands.map((c: { command: string }) => c.command));
        const start = manifest.contributes.walkthroughs[0];
        assert.equal(start.id, 'start');
        // Opens by itself when Lily# is installed (owner's decision 2026-12-04): VS Code opens the first of an
        // extension's walkthroughs whose `when` holds, so this one is first and has no `when`; the others wait
        // for theirs (lilysharp.singingGuide, lilysharp.danceGuide)
        assert.equal(start.when, undefined);
        assert.ok(manifest.contributes.walkthroughs.slice(1).every((w: { when?: string }) => w.when));
        const steps: { id: string; description: string; media: { markdown: string }; completionEvents: string[] }[] = start.steps;
        const lessons = steps.find(s => s.id === 'lessons')!;
        assert.match(lessons.description, /\]\(https:\/\/yotsuda\.github\.io\/LilySharp\/learn\.html\)/);
        assert.deepEqual(lessons.completionEvents, ['onLink:https://yotsuda.github.io/LilySharp/learn.html']);
        const commanded = steps.filter(s => s !== lessons);
        const buttons = commanded.map(s => [...s.description.matchAll(/\]\(command:([\w.]+)\)/g)].map(m => m[1]));
        // (none needs a .lys open: Open Preview to Side and Ask AI in Chat do, and are not here)
        // (the recording's step opens Convert Audio itself, as Compose with AI has its own; the other starts
        // stay a button away, in New Score — owner's decision the same day)
        // (the voice right after the first song, which an instrument plays until one is set up — owner's request
        // the same day)
        assert.deepEqual(steps.map(s => s.id), ['first-song', 'voice', 'recording', 'compose', 'lessons', 'instruments']);
        // (the voice's step downloads one, Cantoria first where it is missing — it opens no walkthrough of its own:
        // owner's report the same day, the Welcome page then knew no way back to this one)
        assert.deepEqual(buttons, [['lilysharp.openFirstSong'], ['lilysharp.downloadVoice'], ['lilysharp.convertRecording', 'lilysharp.newScoreMenu'],
            ['lilysharp.composeWithAiInChat'], ['lilysharp.offerSuonatore']]);
        assert.ok(steps.every(s => !s.description.includes('command:lilysharp.setUpSingingVoice')));
        const src = path.join(root, 'src');
        const allSource = fs.readdirSync(src).filter(f => f.endsWith('.ts')).map(f => fs.readFileSync(path.join(src, f), 'utf8')).join('\n');
        for (const [i, step] of commanded.entries()) {
            for (const button of buttons[i]) {
                assert.ok(own.has(button), button);
                assert.match(allSource, new RegExp(`registerCommand\\('${button.replace('.', '\\.')}'`));
            }
            assert.deepEqual(step.completionEvents, buttons[i].map(b => `onCommand:${b}`));
            assert.ok(fs.existsSync(path.join(root, step.media.markdown)), step.media.markdown);
        }
    });
});
