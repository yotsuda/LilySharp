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
import * as vm from 'node:vm';
import { PLAY_RECORDING_TOO, accompanimentRequest, addedParts, declaredParts, silencedMessage } from '../src/accompanimentCore';
import { parseRecording, serializeRecording } from '../src/recordingCore';
import { recordedExportPlan } from '../src/recordingExportCore';
import type { PlaybackBeat, PlaybackNote, PracticeState } from '../src/webview/playbackCore';

const root = path.join(__dirname, '..', '..');
const read = (...p: string[]) => fs.readFileSync(path.join(root, ...p), 'utf8');

// A score read from a recording, as Orecchiante writes it (abridged), and the same with a band added.
const chart = `// read from band.mp3 by orecchiante
title "Band"
part bass { instrument bass }
section A {
  chords prog { D | C | }
  bass { d8 d d d d d d d | c c c c c c c c | }
}
form { A }
score { chords prog  tab bass }
`;
const arranged = chart.replace('section A', 'part piano { instrument piano }\npart drums { clef percussion }\n// part guitar { }\nsection A');

// The fourth step of the way from a song to a dance (Shosa's, 2026-11-26; docs/accompaniment-design.md).
describe('Arrange an Accompaniment', () => {
    it('knows the parts a score has, and the ones an arrangement added', () => {
        assert.deepEqual(declaredParts(chart), ['bass']);
        assert.deepEqual(addedParts(chart, arranged), ['piano', 'drums'], 'not the one in a comment');
        assert.deepEqual(addedParts(chart, chart.replace('d8 d d', 'd8 a d')), [], 'notes changed, no part added');
    });

    it('asks the chat for parts in THIS file, keeping the ones it has, through the accompaniment guide', () => {
        const q = accompanimentRequest('C:\\songs\\Band.lys', ['bass'], ' a funk band ', true, true);
        assert.match(q, /^Arrange an accompaniment for the Lily# score C:\\songs\\Band\.lys: add accompanying parts to THIS file, written from its chords/);
        assert.match(q, /The parts it has stay as they are: bass\. Add only the instruments it does not have\./);
        assert.match(q, /plays in its place, on its bars/);
        assert.match(q, /lilysharp_readGuide, topic "accompaniment"/);
        assert.match(q, /The request: a funk band$/);
        const none = accompanimentRequest('C:\\x.lys', [], '', false, false);
        assert.match(none, /written from its harmony/);
        assert.doesNotMatch(none, /stay as they are|recording/);
        assert.match(none, /No request was given: a band \(piano, bass and drums\)/);
    });

    it('is a command on a .lys, with its guide topic, and makes the recording silent when accepted', () => {
        const pkg = read('package.json');
        assert.match(pkg, /"command": "lilysharp\.arrangeAccompaniment",\s*"category": "Lily#",\s*"icon": "\$\(comment-discussion\)",\s*"title": "Arrange an Accompaniment…"/);
        const transform = read('src', 'aiTransform.ts');
        assert.match(transform, /registerCommand\('lilysharp\.arrangeAccompaniment'/);
        assert.match(transform, /if \(arranging\.has\(arrangedFor\) && addedParts\(current, text\)\.length > 0\) \{\s*arranging\.delete\(arrangedFor\);\s*void silenceRecordingUnder\(currentUri\(uri\)\);/);
        assert.match(silencedMessage('Band.lys'), /^Lily#: Band\.lys has its own accompaniment now, so its recording is silent/);
        assert.equal(PLAY_RECORDING_TOO, 'Play the Audio Too');
    });
});

describe('a silent recording', () => {
    const file = JSON.stringify({ orecchiante: 2, audio: 'band.mp3', bars: [{ bar: 0, start: 1, end: 3, section: 'A' }, { bar: 1, start: 3, end: 5 }], tempoBpm: 120 });

    it('is "silent" in the file beside the chart, the rest kept', () => {
        const rec = parseRecording(file);
        assert.ok(!('error' in rec));
        assert.equal(rec.silent, undefined);
        rec.silent = true;
        const written = serializeRecording(rec);
        const again = parseRecording(written);
        assert.ok(!('error' in again));
        assert.equal(again.silent, true);
        assert.equal(JSON.parse(written).tempoBpm, 120);
        assert.equal(JSON.parse(written).bars[0].section, 'A');
        again.silent = false;
        assert.equal(JSON.parse(serializeRecording(again)).silent, undefined, 'heard again: the item goes');
    });

    it('times an export by its bars, and is not mixed in', () => {
        const notes: PlaybackNote[] = [{ T: 0, D: 0.5, P: 62 } as PlaybackNote, { T: 2, D: 0.5, P: 60 } as PlaybackNote];
        const beats: PlaybackBeat[] = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5].map((t, i) => ({ T: t, A: i % 4 === 0 } as PlaybackBeat));
        const practice = (silent: boolean): PracticeState => ({ speed: 1, muted: [], click: false, countIn: false,
            recording: { bars: [{ start: 1, end: 3 }, { start: 3, end: 5 }], sound: { octave: 0 }, level: silent ? 0 : 1, ...(silent ? { silent: true } : {}) } });
        const heard = recordedExportPlan(notes, null, beats, 4, practice(false));
        const silent = recordedExportPlan(notes, null, beats, 4, practice(true));
        assert.ok(heard.recording, 'heard: mixed in');
        assert.equal(silent.recording, null, 'silent: not mixed in');
        // …and the notes on the recording's seconds all the same: bar 2 starts at its second 3.
        assert.deepEqual(silent.notes.map(n => n.T), heard.notes.map(n => n.T));
        assert.equal(silent.notes[1].T - silent.notes[0].T, 2);
    });

    it('is turned on again from the mixer, and said in the export\'s message and the stems', () => {
        const page = read('src', 'previewHtml.ts');
        assert.match(page, /if \(recOn && recSilent\) \{\s*recSilent = false;\s*if \(recording\) vscode\.postMessage\(\{ type: 'recordingSilent', chart: recording\.chart, silent: false \}\);/);
        assert.match(page, /if \(!\(recordingAlong\(\) \|\| recTimesOnly\(\)\) \|\| !window\.LysSynth\.timeWarp\) return null;/);
        assert.match(read('src', 'extension.ts'), /message\.type === 'recordingSilent'[\s\S]{0,300}setRecordingSilent\(chart\.fsPath, message\.silent === true\)/);
        assert.match(read('src', 'exportPreview.ts'), /The recording is not heard, so it is not in the file \(the score plays on its bars\)/);
        assert.match(read('src', 'stems.ts'), /const heard = !!\(warp && recording && !recording\.silent\);/);
    });

    // Owner's decision 2026-12-02: turned off in the mixer while playing, the voices were sung again for the score's own
    // seconds. A recording beside the chart times the score whether it is heard or not: off is a mute, as silent is.
    it('times the score on its bars when it is turned off too, so that nothing is sung again', () => {
        const page = read('src', 'previewHtml.ts');
        assert.match(page, /function recTimesOnly\(\) \{\s*return !!\(recording && !recording\.error && recording\.bars\.length > 0 && !recordingAlong\(\) && recSettings\.timing !== 'score'\);/);
    });

    // Owner's request 2026-12-02: with none of the recording heard, the score's timing chosen in the tempo panel —
    // Recording (its bars) or Score (its own tempo); while it is heard, the choice waits.
    it('lets the tempo panel choose the timing while none of the recording is heard, and keeps it', () => {
        const page = read('src', 'previewHtml.ts');
        assert.match(page, /<div class="mhead mtiming" id="timingRow" hidden><span class="mlabel">Timing<\/span><span class="seg" role="group" aria-label="Timing"><button type="button" id="timingRec" class="toggle" aria-pressed="true">Recording<\/button><button type="button" id="timingScore" class="toggle" aria-pressed="false">Score<\/button>/);
        assert.match(page, /const heard = recordingAlong\(\);\s*const score = !heard && recSettings\.timing === 'score';/);
        assert.match(page, /rec\.disabled = heard; sc\.disabled = heard;/);
        assert.match(page, /if \(!recording \|\| recordingAlong\(\) \|\| recSettings\.timing === timing\) return;\s*recSettings\.timing = timing;\s*vscode\.postMessage\(\{ type: 'recordingSettings'[^\n]*\n\s*practiceChanged\(practice\.speed\);/);
        assert.match(page, /timing: m\.settings && m\.settings\.timing === 'score' \? 'score' : 'recording' \};/);
        const glue = read('src', 'recording.ts');
        assert.match(glue, /\.\.\.\(s\.timing === 'score' \? \{ timing: 'score' \} : \{\}\)/);
    });

    // Owner's report 2026-12-02: the Timing row showed on a chart with no recording — the last chart's, kept when
    // the page was told there is none. Shown only with a recording, its bars placed; hidden again when it goes.
    it('shows the Timing row only with a recording, and takes it away with the recording', () => {
        const page = read('src', 'previewHtml.ts');
        const at = page.indexOf('function showTiming()');
        // (the page's script as the template string writes it: `\\'` is `\'` in the page)
        const body = page.slice(at, page.indexOf('\n        }', at) + '\n        }'.length).replace(/\\\\/g, '\\');
        const row = { hidden: true };
        const keys = { timingRec: { setAttribute() { /* */ }, disabled: false, title: '' }, timingScore: { setAttribute() { /* */ }, disabled: false, title: '' } };
        const context = vm.createContext({
            document: { getElementById: (id: string) => id === 'timingRow' ? row : (keys as Record<string, unknown>)[id] },
            recording: null as unknown, recSettings: { timing: 'recording' }, recordingAlong: () => false,
        });
        new vm.Script(body).runInContext(context);
        const show = () => { new vm.Script('showTiming()').runInContext(context); return row.hidden; };
        context.recording = { bars: [{ start: 0, end: 2 }], error: null };
        assert.equal(show(), false, 'a recording, its bars placed');
        context.recording = null;
        assert.equal(show(), true, 'none: hidden again');
        context.recording = { bars: [], error: null };
        assert.equal(show(), true, 'no bars placed yet');
        context.recording = { bars: [{ start: 0, end: 2 }], error: 'not JSON' };
        assert.equal(show(), true, 'a file beside the chart that cannot be read');
        // …and hidden is hidden: the mixer's rows are flex boxes, which beat the attribute's own display: none.
        assert.match(page, /\.mixer-panel \.mhead \{ display: flex;[^}]*\}\s*\/\*[\s\S]*?\*\/\s*\.mixer-panel \.mhead\[hidden\] \{ display: none; \}/);
        // A chart with none: the page is told so (m.none), and the row goes with the recording.
        assert.match(page, /if \(m\.none\) \{[\s\S]{0,500}?recording = null;[\s\S]{0,400}?showTiming\(\);[\s\S]{0,200}?return;/);
    });
});
