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
import { extensionSource } from './extensionSource';

// The README's command links (owner's report 2026-12-03: File > New File… did nothing): the
// Extensions view runs a README link only on a command the extension itself contributes.
describe('the README\'s command links', () => {
    it('name commands of Lily#\'s own, each registered', () => {
        const root = path.join(__dirname, '..', '..');
        const readme = fs.readFileSync(path.join(root, 'README.md'), 'utf8');
        const manifest = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
        const own = new Set<string>(manifest.contributes.commands.map((c: { command: string }) => c.command));
        const links = [...readme.matchAll(/\]\(command:([\w.]+)\)/g)].map(m => m[1]);
        assert.ok(links.includes('lilysharp.newScoreMenu') && links.includes('lilysharp.showNewFileEntries'));
        for (const c of links) {
            assert.ok(own.has(c), `${c} is not a command of Lily#'s own`);
            assert.match(extensionSource(), new RegExp(`registerCommand\\('${c.replace('.', '\\.')}'`));
        }
    });
});
