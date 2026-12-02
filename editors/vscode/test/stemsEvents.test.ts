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
import { onVoiceSung, tellVoiceSung } from '../src/stemsEvents';

// Suonatore's request, 2026-12-02: with no word that a voice was sung, its own player asked renderStems again every few
// seconds until the voice came — and for ever where none can be. A voice newly sung for a preview is told to the exports'
// onDidChangeStems; one taken from the engine's cache is not (the caller's renderStems takes it from there: no loop).
describe('a voice sung for the preview is told to the stems\' listeners', () => {
    it('is told to the one listener, and to none once it is gone', () => {
        const told: string[] = [];
        onVoiceSung(u => told.push(String(u)));
        tellVoiceSung('file:///a.lys' as unknown as Parameters<typeof tellVoiceSung>[0]);
        onVoiceSung(undefined);
        tellVoiceSung('file:///b.lys' as unknown as Parameters<typeof tellVoiceSung>[0]);
        assert.deepEqual(told, ['file:///a.lys']);
    });

    it('is told when the engine sang the voice, not when it came from the cache, and fires onDidChangeStems a moment later', () => {
        const src = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8');
        assert.match(src('singing.ts'), /if \(!cached && sungUri\) \{ tellVoiceSung\(vscode\.Uri\.parse\(sungUri\)\); \}/);
        assert.match(src('stems.ts'), /onVoiceSung\(uri => \{[\s\S]{0,300}changed\.fire\(uri\); \}, VOICE_SUNG_SETTLE_MS\)\);/);
    });
});
