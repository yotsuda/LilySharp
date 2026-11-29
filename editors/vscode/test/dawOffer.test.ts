import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

import { installedDaws as find } from '../src/dawFind';

const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'dawOffer.ts'), 'utf8');
const pkg = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
const installedDaw = (platform: string, env: Record<string, string>, files: string[], dirs: Record<string, string[]>) =>
    find(platform, env, async p => files.includes(p), async d => dirs[d] ?? []);

describe('the plug button for a user with a DAW and no Suonatore', () => {
    const env = { ProgramFiles: 'C:\\Program Files' };
    it('finds REAPER or Cubase where their installers put them', async () => {
        assert.deepEqual(await installedDaw('win32', env, ['C:\\Program Files\\REAPER (x64)\\reaper.exe'], {}), ['REAPER']);
        assert.deepEqual(await installedDaw('win32', env, [], { 'C:\\Program Files\\Steinberg': ['Cubase 16', 'Activation Manager'] }), ['Cubase']);
        // Both: both named (owner's report 2026-11-30: the offer named REAPER alone).
        assert.deepEqual(await installedDaw('win32', env, ['C:\\Program Files\\REAPER (x64)\\reaper.exe'], { 'C:\\Program Files\\Steinberg': ['Cubase 16'] }), ['Cubase', 'REAPER']);
        assert.deepEqual(await installedDaw('win32', env, [], { 'C:\\Program Files\\Steinberg': ['Activation Manager'] }), []);
        // …and where Windows says it was installed, a folder of the user's choosing.
        assert.deepEqual(await find('win32', env, async p => p === 'D:\\DAW\\Cubase 16\\Cubase 16.exe', async () => [], Promise.resolve({ reaper: [], cubase: ['D:\\DAW\\Cubase 16\\Cubase 16.exe'] })), ['Cubase']);
    });
    it('is shown on a .lys only while the context says so, and is not Suonatore\'s own', () => {
        const item = pkg.contributes.menus['editor/title'].find((m: { command: string }) => m.command === 'lilysharp.offerSuonatore');
        assert.equal(item.when, 'resourceLangId == lilysharp && lilysharp.offerSuonatore');
        assert.match(src, /getExtension\(SUONATORE_ID\) !== undefined;\s*daws = has \? \[\]/);
        // (every DAW found, named: 'REAPER or Cubase')
        assert.match(src, /Play this score in \$\{daws\.length > 0 \? daws\.join\(' or '\) : 'your DAW'\}:/);
        const command = pkg.contributes.commands.find((c: { command: string }) => c.command === 'lilysharp.offerSuonatore');
        assert.equal(command.icon, '$(plug)');
    });
});
