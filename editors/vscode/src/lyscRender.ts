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

// lysc-render.js: the editor's WAV rendering as a program of its own, for `lysc wav`
// (docs/mix-engine-design.md §4.7; owner's decision 2026-11-28: the command line sounds as the
// editor does). One file, bundled by esbuild.js, that stands beside lysc and runs under Node —
// or under VS Code's own executable with ELECTRON_RUN_AS_NODE=1:
//
//   node lysc-render.js <request.json>
//
// The request is lyscRenderCore's LyscRequest. Nothing is printed on success; a failure is one
// line on stderr and exit code 1. No `vscode` is imported on this road.

import * as fs from 'fs';
import { renderAudioFiles } from './audioRender';
import { LyscRequest, audioJobsOf, requestProblem } from './lyscRenderCore';

async function main(): Promise<void> {
    const file = process.argv[2];
    if (!file) { throw new Error('usage: node lysc-render.js <request.json>'); }
    const request = JSON.parse(fs.readFileSync(file, 'utf8')) as LyscRequest;
    const problem = requestProblem(request);
    if (problem) { throw new Error(problem); }
    await renderAudioFiles(audioJobsOf(request), request.SoundFont, request.Format === 'mp3' ? 'mp3' : 'wav');
}

main().catch(e => {
    process.stderr.write(`lysc-render: ${e instanceof Error ? e.message : String(e)}\n`);
    process.exit(1);
});
