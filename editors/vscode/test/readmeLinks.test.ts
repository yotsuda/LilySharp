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
        assert.match(readme, /\*\*File > New File… → \*Lily# Score\*\*\* is the door to everything/);
        assert.doesNotMatch(readme, /New Score \(Blank, AI, Audio, Scan, MusicXML\)…\*\* in the Command Palette/);
    });
});
