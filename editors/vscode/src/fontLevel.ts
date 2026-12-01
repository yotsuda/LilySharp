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

// A sound font's level, measured (fontLevelCore.ts says what and why): the reference rendered
// through the font by the exports' own synth (spessasynth_core, offline), and the gain kept for
// the font file — in memory, and in a file of the extension's storage when the host names one
// (useFontLevelCache), so a font is measured once, not at every load. Runs in the extension host
// and in lysc-render.js; no `vscode` here.

import * as fs from 'fs';
import * as path from 'path';
import { SoundBankLoader, SpessaSynthProcessor } from 'spessasynth_core';
import { OfflineSynth, WAV_SAMPLE_RATE, renderNotes } from './audioRenderCore';
import { fontGainDb, fontLevelKey, referenceLevel, referenceNotes } from './fontLevelCore';

/** How loud the font in `bytes` plays the reference, in dB (fontLevelCore.referenceLevel). */
export async function measureFontLevel(bytes: ArrayBuffer): Promise<number> {
    // (a bank of its own: a processor torn down must not take a bank another one plays — audioRender)
    const bank = SoundBankLoader.fromArrayBuffer(bytes);
    const synth = new SpessaSynthProcessor(WAV_SAMPLE_RATE, { eventsEnabled: false });
    synth.soundBankManager.addSoundBank(bank, 'lys');
    await synth.processorInitialized;
    try {
        const [left, right] = await renderNotes(synth as unknown as OfflineSynth, referenceNotes(), WAV_SAMPLE_RATE);
        return referenceLevel(left, right, WAV_SAMPLE_RATE);
    } finally {
        synth.destroySynthProcessor();
    }
}

let cacheFile: string | undefined;
const known = new Map<string, Promise<number>>();

/** Where the measured gains are kept between sessions (a JSON object, key → dB). */
export function useFontLevelCache(file: string): void {
    cacheFile = file;
}

function readCache(): Record<string, number> {
    if (!cacheFile) { return {}; }
    try {
        const read = JSON.parse(fs.readFileSync(cacheFile, 'utf8'));
        return read && typeof read === 'object' ? read as Record<string, number> : {};
    } catch { return {}; }
}

function keep(key: string, db: number): void {
    if (!cacheFile) { return; }
    try {
        const all = readCache();
        all[key] = db;
        fs.mkdirSync(path.dirname(cacheFile), { recursive: true });
        fs.writeFileSync(cacheFile, JSON.stringify(all, null, 1));
    } catch { /* kept in memory only */ }
}

/**
 * The gain, in dB, that brings the font at `file` to the default font's level (fontGainDb): kept
 * for the file as it is (fontLevelKey), else measured — from `bytes` when the caller has read the
 * file already. A font that cannot be measured gets 0 dB.
 */
export function fontGainFor(file: string, bytes?: ArrayBuffer): Promise<number> {
    let key: string;
    try {
        const stat = fs.statSync(file);
        key = fontLevelKey(path.resolve(file), stat.size, stat.mtimeMs);
    } catch { return Promise.resolve(0); }
    let gain = known.get(key);
    if (!gain) {
        const kept = readCache()[key];
        gain = typeof kept === 'number' && Number.isFinite(kept) ? Promise.resolve(kept) : (async () => {
            let data = bytes;
            if (!data) {
                const read = fs.readFileSync(file);
                data = read.buffer.slice(read.byteOffset, read.byteOffset + read.byteLength) as ArrayBuffer;
            }
            const db = fontGainDb(await measureFontLevel(data));
            keep(key, db);
            return db;
        })().catch(() => 0);
        known.set(key, gain);
    }
    return gain;
}
