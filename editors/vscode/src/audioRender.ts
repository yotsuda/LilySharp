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

// Writes the WAVs and MP3s the server named (lilysharp/export with playbackOnly) through the
// preview's synth: spessasynth_core — the engine under spessasynth_lib, which the preview plays
// through — and the preview's sound font, a .sf2, a .sf3 or a DLS bank alike. An MP3 is that
// sound encoded by lamejs (@breezystack/lamejs, LGPL-3.0, unmodified; THIRD-PARTY-NOTICES.md).
// The scheduling, the level and the MP3 framing are audioRenderCore.ts.

import * as fs from 'fs';
import * as path from 'path';
import { SoundBankLoader, SpessaSynthProcessor, audioToWav } from 'spessasynth_core';
import { Mp3Encoder } from '@breezystack/lamejs';
import { PlaybackBeat, PlaybackMix, PlaybackNote, mixGain, mixLevels, mixPan } from './webview/playbackCore';
import {
    MP3_KBPS, OfflineSynth, RecordingTrack, VoiceTrack, WAV_SAMPLE_RATE, decodeWav, encodeMp3, fileLevel, mixIn, mixInStereo, renderNotes, setFile,
} from './audioRenderCore';
import type { RecordingPlay } from './recordingExportCore';
import { fontGainFor } from './fontLevel';
import { gainOfDb } from './fontLevelCore';

/** One file to write, as the server gives it (PlaybackExport): where it goes and the notes it
 *  sounds, with what the practice menu needs (the parts, the beats) and its score's name. */
export interface AudioJob {
    OutputPath: string;
    Notes: PlaybackNote[];
    Parts?: string[] | null;
    /** The parts the score does not sound: played only when the menu turned them on. */
    Extra?: string[] | null;
    /** The parts the score sings and plays (PlaybackResponse.Sung / Played). */
    Sung?: string[] | null;
    Played?: string[] | null;
    Beats?: PlaybackBeat[] | null;
    Score?: string | null;
    /** The mix the score sounds with (PlaybackExport.Mix): each line's volume and place, applied
     *  under the practice menu's faders (docs/mix-engine-design.md §4). */
    Mix?: PlaybackMix | null;
    /** Where the music's time 0 stands in the file: a count-in's lead, else 0 (exportPlan). */
    Lead?: number;
    /** The sung voices mixed into the file (docs/singing-design.md §5), rendered by the singing
     *  engine for the practice speed; a sung-only part's notes are already out of `Notes`. */
    Voices?: VoiceTrack[] | null;
    /** The notes a video lights: the whole list, where `Notes` lost a sung part's to its voice. */
    Lit?: PlaybackNote[] | null;
    /** Where the music's last bar ends (PlaybackExport.BarEnd): with `Beats`, the bars a
     *  recording beside the chart lines up with. */
    BarEnd?: number | null;
    /** The names the score's rows show, top to bottom (PlaybackExport.Rows): the stems' order. */
    Rows?: string[] | null;
    /** How the recording beside the chart plays in this file, when the preview sounds it with the
     *  score and its bars line up (recordedExportPlan; docs/recording-design.md §7). */
    RecordingPlay?: RecordingPlay | null;
    /** That recording as rendered for the file (the preview's player, offline), mixed in. */
    Recording?: RecordingTrack | null;
}

/** The sound formats the editor renders itself. */
export type AudioFormat = 'wav' | 'mp3';

/** Lets the extension host take other work between stretches of a long render. */
const breathe = () => new Promise<void>(resolve => setImmediate(resolve));

/** The band's two channels times `gain` (the font's level: fontLevel.fontGainFor). */
function scaleBand(left: Float32Array, right: Float32Array, gain: number): void {
    if (gain === 1) { return; }
    for (let i = 0; i < left.length; i++) { left[i] *= gain; right[i] *= gain; }
}

/**
 * Renders every job through the sound font at `bankPath` and writes it as `format`. The bank is
 * read once; each job gets a synth of its own, so one score's programs and pedal do not carry
 * into the next. `progress` is told each file as it begins.
 */
export async function renderAudioFiles(jobs: readonly AudioJob[], bankPath: string, format: AudioFormat,
    progress?: (file: string, index: number) => void): Promise<void> {
    const bytes = fs.readFileSync(bankPath);
    const buffer = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
    // The font's level brought to the default font's (fontLevelCore.ts), as the preview's synth is:
    // the band as loud whichever font plays it, so the voices keep their place over it.
    const bandGain = gainOfDb(await fontGainFor(bankPath, buffer));
    for (let i = 0; i < jobs.length; i++) {
        const job = jobs[i];
        progress?.(job.OutputPath, i);
        // A bank parsed per synth: addSoundBank keeps the object, and a processor torn down
        // must not take a bank another one still plays.
        const bank = SoundBankLoader.fromArrayBuffer(buffer);
        const synth = new SpessaSynthProcessor(WAV_SAMPLE_RATE, { eventsEnabled: false });
        synth.soundBankManager.addSoundBank(bank, 'lys');
        await synth.processorInitialized;
        // The synth's defaults are the preview's (spessasynth_lib's worklet sets none of its
        // own: the same voice cap, effects on), so nothing is set here.
        let [left, right] = await renderNotes(synth as unknown as OfflineSynth, job.Notes, WAV_SAMPLE_RATE, breathe);
        synth.destroySynthProcessor();
        scaleBand(left, right, bandGain);
        // The sung voices, in the instruments' place, from the music's zero (after a count-in).
        for (const voice of job.Voices ?? []) {
            [left, right] = mixIn(left, right, decodeWav(fs.readFileSync(voice.wav)), voice.at, WAV_SAMPLE_RATE, voice.gain ?? 1, voice.pan ?? 0);
            await breathe();
        }
        // The mix's `score` row: on the score's sound alone — its instruments and voices — as the
        // preview's score bus; the recording comes in after it.
        const score = mixLevels(job.Mix)?.score;
        setFile(left, right, mixGain(score), mixPan(score));
        // The recording beside the chart, as Play sounds it with the score (recording-design §7).
        if (job.Recording) {
            [left, right] = mixInStereo(left, right, job.Recording, WAV_SAMPLE_RATE);
        }
        fileLevel(left, right);
        const data = format === 'mp3'
            ? await encodeMp3(new Mp3Encoder(2, WAV_SAMPLE_RATE, MP3_KBPS), left, right, breathe)
            : new Uint8Array(audioToWav([left, right], WAV_SAMPLE_RATE, { normalizeAudio: false }));
        fs.mkdirSync(path.dirname(job.OutputPath), { recursive: true });
        fs.writeFileSync(job.OutputPath, data);
    }
}

/**
 * One part's notes through the sound font, as they sound in the preview — the synth's own level,
 * nothing scaled (a stem, docs/stems-api-design.md: the parts must keep their balance when another
 * extension sums them). The two channels at WAV_SAMPLE_RATE.
 */
export async function renderPartSound(notes: readonly PlaybackNote[], bankPath: string): Promise<[Float32Array, Float32Array]> {
    const bytes = fs.readFileSync(bankPath);
    const bank = SoundBankLoader.fromArrayBuffer(bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer);
    const synth = new SpessaSynthProcessor(WAV_SAMPLE_RATE, { eventsEnabled: false });
    synth.soundBankManager.addSoundBank(bank, 'lys');
    await synth.processorInitialized;
    try {
        return await renderNotes(synth as unknown as OfflineSynth, notes, WAV_SAMPLE_RATE, breathe);
    } finally {
        synth.destroySynthProcessor();
    }
}

/**
 * A mix another extension made (docs/stems-api-design.md: Shosa sums the stems with its mixer and
 * hands the two channels here) written as `format`, as it is — no level set: the mixer's is the one.
 * An MP3 carries the LAME tag, so its 0 is the mix's 0.
 */
export async function writeMixFile(left: Float32Array, right: Float32Array, sampleRate: number, format: AudioFormat, file: string): Promise<void> {
    const data = format === 'mp3'
        ? await encodeMp3(new Mp3Encoder(2, sampleRate, MP3_KBPS), left, right, breathe)
        : new Uint8Array(audioToWav([left, right], sampleRate, { normalizeAudio: false }));
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, data);
}
