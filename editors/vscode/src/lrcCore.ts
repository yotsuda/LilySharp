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

// The seconds of a timed lyrics file (.lrc, owner's request 2026-12-03): the server writes the words
// and their score seconds (LilySharp.Core.Export.Lrc); the editor says where those seconds fall in
// the file, as points joined by straight lines (`lrcTimeline`). A chart with a recording beside it
// sings on the recording's bars — its seconds the recording's, so the file goes beside the song —
// and, asked for, at the preview's speed after its count-in, as the WAV or MP3 it exports plays.

import { TimeWarp } from './audioCore';
import { PlaybackBeat, PracticeState, countIn } from './webview/playbackCore';

/** Whether the preview plays the score other than as written in time: another speed, or a count-in
 *  before it — then the export asks which the file follows (owner's decision 2026-12-03). */
export function practiceChangesTime(practice: PracticeState | null | undefined): boolean {
    return !!practice && ((practice.speed > 0 && Math.abs(practice.speed - 1) > 1e-9) || practice.countIn);
}

/**
 * The points [score second, file second] the server moves the words by (ExportParams.LrcTimeline),
 * or null for the score's own seconds. `warp`: the recording's bars, where the chart plays on them;
 * `practised`: at the preview's speed after its count-in (practiceChangesTime), as its exports play.
 * Between and past the points the server goes straight on, at the first and the last stretch's
 * pace — as the warp itself does before its first bar and after its last.
 */
export function lrcTimeline(warp: TimeWarp | null, practice: PracticeState | null | undefined,
    beats: readonly PlaybackBeat[] | null, practised: boolean): number[][] | null {
    // The recording's bars: each bar line of the score at the recording's second.
    let points: number[][] = warp
        ? [...warp.score.map((b, i) => [b[0], warp.audio[i][0]]), [warp.score[warp.score.length - 1][1], warp.audio[warp.audio.length - 1][1]]]
        : [[0, 0], [1, 1]];
    if (practised && practice) {
        const speed = practice.speed > 0 ? practice.speed : 1;
        const onFile = (t: number) => t / speed;
        let lead = 0;
        if (practice.countIn && beats) {
            const moved = warp ? beats.map(b => ({ ...b, T: carry(points, b.T) })) : beats;
            lead = countIn([], 0, 0, moved.map(b => ({ ...b, T: onFile(b.T) })))?.lead ?? 0;
        }
        points = points.map(([s, f]) => [s, lead + onFile(f)]);
    }
    const identity = points.every(([s, f]) => Math.abs(s - f) < 1e-9);
    return identity ? null : points;
}

/** A score second through the points, as the server reads them (Lrc.Timeline). */
function carry(points: readonly number[][], t: number): number {
    let i = 1;
    while (i < points.length - 1 && t > points[i][0]) { i++; }
    const [s0, f0] = points[i - 1], [s1, f1] = points[i];
    return s1 > s0 ? f0 + (t - s0) * (f1 - f0) / (s1 - s0) : f0;
}
