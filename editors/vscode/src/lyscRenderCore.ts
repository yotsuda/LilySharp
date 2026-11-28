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

// What `lysc wav` asks of the editor's renderer (docs/mix-engine-design.md §4.7): the files of
// one run as the editor's own export would write them with no preview open — each score as
// written, under its own mix. The request is the command line's (LilySharp.Core.Audio.NodeRender
// writes it); this turns it into the jobs audioRender.ts renders. No file is read here.

import type { AudioJob } from './audioRender';
import { exportPlan, mixGain, mixLevels, mixPan, voiceMix } from './webview/playbackCore';

/** A voice already sung (lysc's `--singer`): its WAV, where its first sample stands against the
 *  file's 0, and which voice it is (the mix's `voice PART` line is found by it). */
export interface LyscVoice { Wav: string; At: number; Key: string }

/** One file: the server's PlaybackExport (LilySharp.Core.Playback), with the voices sung for it.
 *  Its notes are already those the file sounds: a part a voice sings in its instrument's place
 *  has left them, and a voice's lead has moved them later. */
export type LyscJob = Omit<AudioJob, 'Voices'> & { Voices?: LyscVoice[] | null };

/** The request: the sound font every file is played through, the format, the files. */
export interface LyscRequest {
    SoundFont: string;
    Format?: string | null;
    Jobs: LyscJob[];
}

/** Why a request cannot be rendered, or null. */
export function requestProblem(request: unknown): string | null {
    const r = request as Partial<LyscRequest> | null;
    if (!r || typeof r !== 'object') { return 'the request is not a JSON object'; }
    if (typeof r.SoundFont !== 'string' || r.SoundFont === '') { return 'the request names no SoundFont'; }
    if (r.Format != null && r.Format !== 'wav' && r.Format !== 'mp3') { return `the format '${r.Format}' is not wav or mp3`; }
    if (!Array.isArray(r.Jobs)) { return 'the request has no Jobs'; }
    for (const job of r.Jobs) {
        if (!job || typeof job.OutputPath !== 'string' || job.OutputPath === '' || !Array.isArray(job.Notes)) {
            return 'a job needs an OutputPath and its Notes';
        }
    }
    return null;
}

/**
 * The request's files as audioRender renders them: each job's notes under its mix (a line's
 * volume in the note, its place on the note's channel — exportPlan, with no practice menu), and
 * each voice at its line's volume and place. A voice the mix silences is left out, as the
 * editor's export leaves it.
 */
export function audioJobsOf(request: LyscRequest): AudioJob[] {
    return request.Jobs.map(job => {
        const levels = mixLevels(job.Mix);
        const voices = (job.Voices ?? []).flatMap(v => {
            const line = voiceMix(levels, v.Key);
            const gain = mixGain(line);
            return gain > 0 ? [{ wav: v.Wav, at: v.At, duration: 0, gain, pan: mixPan(line), name: v.Key }] : [];
        });
        return {
            ...job,
            Notes: exportPlan(job.Notes, job.Parts ?? null, job.Beats ?? null, null, job.Extra ?? null, levels).notes,
            Voices: voices,
        };
    });
}
