import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

import { installedDaws as find, installedVst3 } from '../src/dawFind';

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
        // Shown for a DAW or a VST3 plugin (owner's request 2026-12-01: Suonatore plays the instruments with no DAW).
        assert.match(src, /setContext', CONTEXT_KEY, daws\.length > 0 \|\| plugins\.length > 0\)/);
        // (every DAW found, named: 'REAPER or Cubase')
        assert.match(src, /` — and in \$\{daws\.join\(' or '\)\}`/);
        const command = pkg.contributes.commands.find((c: { command: string }) => c.command === 'lilysharp.offerSuonatore');
        assert.equal(command.icon, '$(plug)');
        // (run with Suonatore installed — the walkthrough's button — it says how to use it, and offers no install:
        // owner's report 2026-12-03)
        assert.match(src, /registerCommand\('lilysharp\.offerSuonatore', async \(\) => \{\s*const page = 'Learn More';[\s\S]*?if \(vscode\.extensions\.getExtension\(SUONATORE_ID\) !== undefined\) \{[\s\S]*?Suonatore is installed\.[\s\S]*?return;\s*\}\s*const installIt = 'Install Suonatore';/);
    });
    it('is said once when a part\'s sound is written with no Suonatore, and can be asked no more', () => {
        assert.match(src, /\(\^\|\[\\s\{;\]\)sound\[ \\t\]\+"\[\^"\\n\]\+"/);
        assert.match(src, /globalState\.update\(NO_MORE_KEY, true\)/);
        assert.match(src, /INSTRUMENTS_PAGE = 'https:\/\/yotsuda\.github\.io\/LilySharp\/instruments\.html'/);
    });
    it('finds the VST3 plugins where a DAW looks, Suonatore\'s own aside', () => {
        if (process.platform !== 'win32') { assert.deepEqual(installedVst3(), []); return; }
        const root = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'vst3-'));
        try {
            const common = path.join(root, 'Common', 'VST3');
            fs.mkdirSync(path.join(common, 'Steinberg', 'HALion Sonic.vst3'), { recursive: true });
            fs.mkdirSync(path.join(common, 'Surge XT.vst3'), { recursive: true });
            fs.mkdirSync(path.join(root, 'Local', 'Programs', 'Common', 'VST3', 'Suonatore.vst3'), { recursive: true });
            assert.deepEqual(installedVst3('win32', { CommonProgramFiles: path.join(root, 'Common'), LOCALAPPDATA: path.join(root, 'Local') }).sort(), ['HALion Sonic', 'Surge XT']);
        } finally {
            fs.rmSync(root, { recursive: true, force: true });
        }
    });
});
