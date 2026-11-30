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
import {
    RECORDING_DEFAULTS, Recording, ScoreBeat, audioPathFor, recordingPlan, audioReader, barAt, chartForRecording, lineUp, newRecording, parseRecording,
    CopySource, chartPathFor, copiedRecordingText, rebasedParts, shownPartOrder, sourceForCopy,
    audioRef, jsonLineOf, recordingPathFor, recordingSecondAt, resolveAudio, samePath, scoreBars, scoreTimeAt, serializeRecording, timeWarp, unwarpTime, warpBeats, warpNotes, warpTime, workForRename,
} from '../src/recordingCore';

// Orecchiante's own example (SIDECAR.md), cut to its first bars.
const FORMAT1 = JSON.stringify({
    orecchiante: 1, audio: 'song.wav', duration: 53.52, tempo: { note: '4', bpm: 117 }, time: '4/4', key: 'F# major',
    doubt: 0.84, form: ['Pickup', 'A'],
    bars: [
        { bar: 0, pickup: 3, start: 0.355, end: 1.9, section: 'Pickup', barOfSection: 1, chords: [{ start: 0.355, end: 1.9, symbol: 'C#7' }] },
        { bar: 1, start: 1.9, end: 3.96, section: 'A', barOfSection: 1, chords: [{ start: 1.9, end: 3.96, symbol: 'F#/A#' }] },
        { bar: 2, start: 3.96, end: 6.0, section: 'A', barOfSection: 2, chords: [{ start: 3.96, end: 6.0, symbol: 'B' }] },
    ],
});

function ok(text: string): Recording {
    const r = parseRecording(text);
    assert.ok(!('error' in r), 'error' in r ? r.error : '');
    return r as Recording;
}

/** 4/4 at 120: a beat is 0.5 s, a bar 2 s. `pickupBeats` beats before the first full bar. */
function beats(bars: number, pickupBeats = 0): ScoreBeat[] {
    const out: ScoreBeat[] = [];
    for (let k = 0; k < pickupBeats; k++) {
        out.push({ T: k * 0.5, A: false });
    }
    for (let b = 0; b < bars; b++) {
        for (let k = 0; k < 4; k++) {
            out.push({ T: pickupBeats * 0.5 + b * 2 + k * 0.5, A: k === 0 });
        }
    }
    return out;
}

describe('the file beside a chart', () => {
    it('is the chart\'s stem with .orecchiante.json, and names the recording in its own folder', () => {
        assert.equal(recordingPathFor('C:\\songs\\My Song.lys'), 'C:\\songs\\My Song.orecchiante.json');
        assert.equal(recordingPathFor('/a.b/song'), '/a.b/song.orecchiante.json');
        assert.equal(audioPathFor('C:\\songs\\My Song.orecchiante.json', 'take 1.m4a'), 'C:\\songs\\take 1.m4a');
    });

    it('reads Orecchiante\'s format 1, a pickup among its bars', () => {
        const r = ok(FORMAT1);
        assert.equal(r.format, 1);
        assert.equal(r.audio, 'song.wav');
        assert.equal(r.duration, 53.52);
        assert.equal(r.pickup, true);
        assert.deepEqual(r.bars.map(b => [b.start, b.end]), [[0.355, 1.9], [1.9, 3.96], [3.96, 6.0]]);
    });

    it('refuses a file with no format number', () => {
        assert.deepEqual(parseRecording(JSON.stringify({ audio: 'x.wav', bars: [{ start: 0, end: 2 }] })), { error: 'no "orecchiante" format number', line: 1 });
        assert.deepEqual(parseRecording(JSON.stringify({}, null, 2)), { error: 'no "orecchiante" format number', line: 1 });
        assert.equal(ok(JSON.stringify({ orecchiante: 1, audio: 'x.wav', bars: [{ start: 0, end: 2 }] })).pickup, false);
    });

    // Owner's request 2026-11-30: the mixer names the line the error is about.
    it('says the line an error is about', () => {
        const lineOf = (o: unknown) => (parseRecording(JSON.stringify(o, null, 2)) as { line?: number }).line;
        assert.equal(lineOf({ dettato: 2, audio: 'x.wav', bars: [] }), 2);   // missing: where it is written, the first item
        assert.equal(lineOf({ orecchiante: 2, bars: [] }), 1);               // another item missing: the object's line
        assert.equal(lineOf({ audio: 'x.wav', orecchiante: 'two', bars: [] }), 3);
        assert.equal(lineOf({ orecchiante: 9, audio: 'x.wav', bars: [] }), 2);
        assert.equal(lineOf({ orecchiante: 2, duration: 1, audio: '', bars: [] }), 4);
        // bars[1] begins at its `{`: "bars": [ on line 4, bar 0 on lines 5-8, bar 1 on line 9.
        assert.equal(lineOf({ orecchiante: 2, audio: 'x.wav', bars: [{ start: 2, end: 4 }, { start: 1, end: 2 }] }), 9);
        assert.equal((parseRecording('{\n  "orecchiante": 2,\n  "audio": "x.wav"\n  "bars": []\n}') as { line?: number }).line, 4);
    });

    it('finds an item of a JSON text by its path', () => {
        const text = '{\n  "a": { "b": [1, {"c": "x\\"y"}, 3] },\n  "d": [\n    5,\n    6\n  ]\n}';
        assert.equal(jsonLineOf(text, ['a']), 2);
        assert.equal(jsonLineOf(text, ['d']), 3);
        assert.equal(jsonLineOf(text, ['d', 1]), 5);
        assert.equal(jsonLineOf(text, ['a', 'b', 2]), 2);
        assert.equal(jsonLineOf(text, ['z']), undefined);
        assert.equal(jsonLineOf(text, ['d', 7]), undefined);
    });

    it('refuses a newer format, an empty audio, and bars out of order', () => {
        assert.match((parseRecording(JSON.stringify({ orecchiante: 3, audio: 'x.wav', bars: [] })) as { error: string }).error, /newer/);
        assert.match((parseRecording(JSON.stringify({ orecchiante: 1, audio: ' ', bars: [] })) as { error: string }).error, /name the recording/);
        // A way to the recording is read (Orecchiante's request 6, 2026-11-16).
        assert.equal(ok(JSON.stringify({ orecchiante: 1, audio: '../Music/x.mp3', bars: [] })).audio, '../Music/x.mp3');
        assert.match((parseRecording(JSON.stringify({ orecchiante: 1, audio: 'x.wav', bars: [{ start: 2, end: 4 }, { start: 1, end: 2 }] })) as { error: string }).error, /before/);
        assert.match((parseRecording(JSON.stringify({ orecchiante: 1, audio: 'x.wav', bars: [{ start: 2, end: 2 }] })) as { error: string }).error, /after/);
        assert.match((parseRecording('{ nope') as { error: string }).error, /JSON/);
    });

    it('is written back as format 2, keeping what it does not know and setting byHand', () => {
        const r = ok(FORMAT1);
        r.bars[1] = { start: 1.95, end: 3.96, byHand: true };
        const back = JSON.parse(serializeRecording(r));
        assert.equal(back.orecchiante, 2);
        assert.equal(back.key, 'F# major');
        assert.deepEqual(back.form, ['Pickup', 'A']);
        assert.equal(back.bars[1].start, 1.95);
        assert.equal(back.bars[1].byHand, true);
        assert.equal(back.bars[1].chords[0].symbol, 'F#/A#');
        assert.equal(back.bars[0].pickup, 3);
        assert.equal('byHand' in back.bars[0], false);
        // …and reads back the same.
        const again = ok(serializeRecording(r));
        assert.equal(again.format, 2);
        assert.deepEqual(again.bars, r.bars);
        assert.equal(again.pickup, true);
    });

    it('starts empty for a recording a person attached', () => {
        const back = JSON.parse(serializeRecording(newRecording('take.mp3', 120.5)));
        assert.deepEqual(back, { orecchiante: 2, audio: 'take.mp3', duration: 120.5, bars: [] });
    });
});

describe('attaching a recording', () => {
    it('reads wav, mp3, flac and ogg in the webview, an m4a by the server on Windows and macOS, a wma on Windows', () => {
        assert.equal(audioReader('a.WAV', ''), 'webview');
        assert.equal(audioReader('C:\\x\\take.ogg', 'win32'), 'webview');
        assert.equal(audioReader('take.m4a', 'win32'), 'server');
        assert.equal(audioReader('take.wma', 'win32'), 'server');
        // macOS: AudioToolbox reads an m4a, not a wma (Orecchiante's request 31)
        assert.equal(audioReader('/Users/x/Voice Memo.M4A', 'darwin'), 'server');
        assert.equal(audioReader('take.aac', 'darwin'), 'server');
        assert.equal((audioReader('take.wma', 'darwin') as { refused: string }).refused,
            'a .wma recording is read on Windows only — use a wav, mp3, flac, ogg or m4a');
        assert.match((audioReader('take.m4a', 'linux') as { refused: string }).refused, /Windows and macOS only/);
        assert.match((audioReader('take.wma', 'linux') as { refused: string }).refused, /Windows only — use a wav, mp3, flac, ogg$/);
        assert.match((audioReader('take.opus', 'win32') as { refused: string }).refused, /not a recording/);
        assert.equal((audioReader('take.opus', 'darwin') as { refused: string }).refused, 'not a recording Lily# reads (wav, mp3, flac, ogg, m4a, mp4, aac)');
        assert.match((audioReader('noext', 'win32') as { refused: string }).refused, /not a recording/);
    });

    it('goes to the chart of its own name, else the open chart in its folder, else the folder\'s only chart', () => {
        assert.equal(chartForRecording('Song.m4a', ['other.lys', 'song.lys'], 'other.lys'), 'song.lys');
        assert.equal(chartForRecording('take 3.wav', ['a.lys', 'b.lys'], 'b.lys'), 'b.lys');
        assert.equal(chartForRecording('take 3.wav', ['a.lys', 'b.lys'], 'elsewhere.lys'), undefined);
        assert.equal(chartForRecording('take 3.wav', ['a.lys']), 'a.lys');
        assert.equal(chartForRecording('take 3.wav', []), undefined);
    });

    it('takes the file beside a chart along when the chart is renamed, not over one already there', () => {
        const files = new Set(['/s/song.orecchiante.json']);
        assert.deepEqual(workForRename('/s/song.lys', '/s/tune.lys', p => files.has(p), () => undefined),
            [{ kind: 'move', from: '/s/song.orecchiante.json', to: '/s/tune.orecchiante.json' }]);
        files.add('/s/tune.orecchiante.json');
        assert.deepEqual(workForRename('/s/song.lys', '/s/tune.lys', p => files.has(p), () => undefined), []);
        assert.deepEqual(workForRename('/s/none.lys', '/s/x.lys', p => files.has(p), () => undefined), []);
    });

    it('renames the recording inside every file that names it, wherever it moves', () => {
        const names: Record<string, string> = { '/s/chart.orecchiante.json': 'take.m4a', '/s/other.orecchiante.json': 'b.wav', '/u/far.orecchiante.json': '../s/take.m4a' };
        const work = workForRename('/s/take.m4a', '/s/final.m4a', p => p in names, p => names[p], Object.keys(names));
        assert.deepEqual(work, [
            { kind: 'rename', file: '/s/chart.orecchiante.json', audio: 'final.m4a' },
            { kind: 'rename', file: '/u/far.orecchiante.json', audio: '../s/final.m4a' },
        ]);
        // Moved to another folder: the files name the way to it (since 2026-11-16).
        assert.deepEqual(workForRename('/s/take.m4a', '/t/take.m4a', p => p in names, p => names[p], Object.keys(names)), [
            { kind: 'rename', file: '/s/chart.orecchiante.json', audio: '../t/take.m4a' },
            { kind: 'rename', file: '/u/far.orecchiante.json', audio: '../t/take.m4a' },
        ]);
    });

    // Owner's request 2026-11-16: the file beside a chart moved takes its chart along.
    it('moves the chart with its file, the way to the recording written from the new folder', () => {
        const files = new Set(['/s/song.lys', '/t/song.orecchiante.json']);
        const names: Record<string, string> = { '/t/song.orecchiante.json': 'take.wav' };
        assert.deepEqual(workForRename('/s/song.orecchiante.json', '/t/song.orecchiante.json', p => files.has(p), p => names[p]), [
            { kind: 'moveChart', from: '/s/song.lys', to: '/t/song.lys' },
            { kind: 'rename', file: '/t/song.orecchiante.json', audio: '../s/take.wav' },
        ]);
        // renamed in its folder: the chart takes the name, the way is as it was
        assert.deepEqual(workForRename('/s/song.orecchiante.json', '/s/tune.orecchiante.json', p => files.has(p), () => 'take.wav'),
            [{ kind: 'moveChart', from: '/s/song.lys', to: '/s/tune.lys' }]);
        // a chart already there, or none to move: the chart stays
        files.add('/t/song.lys');
        assert.deepEqual(workForRename('/s/song.orecchiante.json', '/t/song.orecchiante.json', p => files.has(p), () => 'F:/m/take.wav'), []);
    });

    it('moves a chart\'s file with it, the way to the recording written from the new folder', () => {
        const names: Record<string, string> = { '/s/chart.orecchiante.json': 'take.m4a' };
        assert.deepEqual(workForRename('/s/chart.lys', '/s/song.lys', p => p in names, p => names[p]),
            [{ kind: 'move', from: '/s/chart.orecchiante.json', to: '/s/song.orecchiante.json' }]);
        assert.deepEqual(workForRename('/s/chart.lys', '/s/charts/song.lys', p => p in names, p => names[p]),
            [{ kind: 'move', from: '/s/chart.orecchiante.json', to: '/s/charts/song.orecchiante.json', audio: '../take.m4a' }]);
    });

    // Orecchiante's request 6: the recording's name beside the chart, the way to it from the chart's
    // folder, or — on another drive — its whole path.
    it('names the recording from the chart\'s folder, and reads the name back', () => {
        assert.equal(audioRef('C:/songs/a.orecchiante.json', 'C:/songs/a.wav'), 'a.wav');
        assert.equal(audioRef('C:/songs/a.orecchiante.json', 'C:/Music/x.mp3'), '../Music/x.mp3');
        assert.equal(audioRef('C:\\songs\\sub\\a.orecchiante.json', 'C:\\songs\\x.mp3'), '../x.mp3');
        assert.equal(audioRef('C:/songs/a.orecchiante.json', 'F:/Music/x.mp3'), 'F:/Music/x.mp3');
        assert.equal(audioRef('c:/Songs/a.orecchiante.json', 'C:/songs/A.wav'), 'A.wav');   // Windows: case aside
        assert.equal(resolveAudio('C:/songs/a.orecchiante.json', '../Music/x.mp3'), 'C:/Music/x.mp3');
        assert.equal(resolveAudio('C:\\songs\\a.orecchiante.json', 'a.wav'), 'C:/songs/a.wav');
        assert.equal(resolveAudio('C:/songs/a.orecchiante.json', 'F:/Music/x.mp3'), 'F:/Music/x.mp3');
        assert.equal(resolveAudio('/home/me/s/a.orecchiante.json', '../../m/x.mp3'), '/home/m/x.mp3');
        for (const [file, audio] of [['C:/a/b/c.orecchiante.json', 'C:/a/x/y.wav'], ['/r/s/c.orecchiante.json', '/q/y.wav'], ['C:/a/c.orecchiante.json', 'D:/y.wav']]) {
            assert.ok(samePath(resolveAudio(file, audioRef(file, audio)), audio), file + ' ' + audio);
        }
    });
});

describe('the recording panel', () => {
    it('plays the recording as it is, resampled at 1, when nothing is changed', () => {
        assert.deepEqual(recordingPlan(RECORDING_DEFAULTS), { engine: 'resample', rate: 1, semitones: 0, gain: 1 });
    });

    // The chart's own transpose (owner's decision 2026-11-16): the recording follows it, by pitch alone.
    it('follows the chart\'s transpose by pitch alone', () => {
        assert.deepEqual(recordingPlan({ ...RECORDING_DEFAULTS, chart: 2 }), { engine: 'stretch', rate: 1, semitones: 2, gain: Math.pow(10, -3 / 20) });
        assert.equal(recordingPlan({ octave: 1, chart: -2 }).semitones, 10);
        assert.equal(recordingPlan({ octave: 1, chart: -2 }).rate, 1);
    });

    // The octave is the panel's one setting (owner's decision 2026-11-19): a bass line an octave up.
    it('moves the octave by pitch alone, turning a raised pitch down 3 dB', () => {
        const up = recordingPlan({ octave: 1 });
        assert.deepEqual([up.engine, up.rate, up.semitones], ['stretch', 1, 12]);
        assert.ok(Math.abs(up.gain - 0.7079) < 1e-4);
        assert.equal(recordingPlan({ octave: -1 }).gain, 1);
        assert.equal(recordingPlan({ octave: 5 }).semitones, 24);       // (kept in its range)
        assert.equal(recordingPlan({ octave: NaN }).semitones, 0);
    });

    it('plays at the practice menu\'s tempo too, the pitch kept (§1 7)', () => {
        const slow = recordingPlan(RECORDING_DEFAULTS, 0.8);
        assert.equal(slow.engine, 'stretch');
        assert.equal(slow.rate, 0.8);
        assert.equal(slow.semitones, 0);
        // An octave up at another tempo: the tempo is the rate, the octave the pitch.
        const up = recordingPlan({ octave: 1 }, 0.5);
        assert.deepEqual([up.engine, up.rate, up.semitones], ['stretch', 0.5, 12]);
        assert.deepEqual(recordingPlan(RECORDING_DEFAULTS, 1), recordingPlan(RECORDING_DEFAULTS));
        assert.equal(recordingPlan(RECORDING_DEFAULTS, NaN).rate, 1);
    });
});

describe('the score played with the recording (§1 7)', () => {
    it('lines up the score\'s bars with the recording\'s, or says it cannot', () => {
        const r = ok(FORMAT1);
        const w = timeWarp(beats(2, 3), 5.5, r)!;
        assert.deepEqual(w.score, [[0, 1.5], [1.5, 3.5], [3.5, 5.5]]);
        assert.deepEqual(w.rec, [[0.355, 1.9], [1.9, 3.96], [3.96, 6.0]]);
        // A bar more in the score (Orecchiante's request 11, the owner 2026-11-16): the two play
        // together as far as the shorter goes, the n-th bar with the n-th, and say the counts.
        const more = timeWarp(beats(3, 3), 7.5, r)!;
        assert.deepEqual(more.score, [[0, 1.5], [1.5, 3.5], [3.5, 5.5]]);
        assert.deepEqual(more.rec, [[0.355, 1.9], [1.9, 3.96], [3.96, 6.0]]);
        assert.deepEqual(more.counts, { score: 4, rec: 3 });
        // …and the score past the shorter end goes on at the last bar's pace.
        const near = (a: number, b: number) => assert.ok(Math.abs(a - b) < 1e-9, `${a} vs ${b}`);
        near(warpTime(more, 7.5), 6.0 + (7.5 - 5.5) * (6.0 - 3.96) / 2);
        // A bar fewer in the score: the recording's extra bar is not played with.
        const fewer = timeWarp(beats(1, 3), 3.5, r)!;
        assert.equal(fewer.rec.length, 2);
        assert.deepEqual(fewer.counts, { score: 2, rec: 3 });
        assert.equal(w.counts, undefined);                             // equal counts: none
        assert.equal(timeWarp(beats(2, 3), 5.5, { bars: [] }), null);  // only attached: no bar placed
        assert.equal(timeWarp(null, 5.5, r), null);
        assert.equal(timeWarp(beats(2, 3), null, r), null);
    });

    it('moves the score\'s notes onto the recording\'s seconds, bar by bar', () => {
        const w = timeWarp(beats(2, 3), 5.5, ok(FORMAT1))!;
        const near = (a: number, b: number) => assert.ok(Math.abs(a - b) < 1e-9, `${a} vs ${b}`);
        near(warpTime(w, 0), 0.355);
        near(warpTime(w, 2.5), 2.93);
        near(warpTime(w, 5.5), 6.0);
        // Before the first bar and past the last, at that bar's pace.
        near(warpTime(w, 6.5), 6.0 + 1 * (6.0 - 3.96) / 2);
        near(warpTime(w, -0.5), 0.355 - 0.5 * (1.9 - 0.355) / 1.5);
        for (const t of [-0.5, 0, 0.7, 1.5, 2.5, 3.5, 4.9, 5.5, 6.5]) {
            near(unwarpTime(w, warpTime(w, t)), t);
        }
        // A note across a bar line: its start and end each moved by its own bar.
        const [n] = warpNotes([{ T: 1, D: 1.5, P: 60 }], w);
        near(n.T, warpTime(w, 1));
        near(n.T + n.D, warpTime(w, 2.5));
        assert.equal(n.P, 60);
        assert.equal(warpNotes([{ T: 1, D: 0 }], w)[0].D, 0);
        const [b] = warpBeats([{ T: 3.5, A: true }], w);
        assert.deepEqual(b, { T: 3.96, A: true });
    });
});

describe('the score\'s bars and the recording\'s seconds', () => {
    it('counts the score\'s bars by the accented beats, a pickup as bar 0', () => {
        assert.deepEqual(scoreBars(beats(2), 4), [[0, 2], [2, 4]]);
        // A 3-beat pickup: the first accent is where it ends (session 1242).
        assert.deepEqual(scoreBars(beats(2, 3), 5.5), [[0, 1.5], [1.5, 3.5], [3.5, 5.5]]);
    });

    it('finds the bar a time is in', () => {
        const bars = scoreBars(beats(3), 6);
        assert.equal(barAt(bars, 0), 0);
        assert.equal(barAt(bars, 1.99), 0);
        assert.equal(barAt(bars, 2), 1);
        assert.equal(barAt(bars, 6), 2);
        assert.equal(barAt(bars, 6.5), -1);
        assert.equal(barAt(bars, -0.1), -1);
    });

    it('maps a time inside a bar in a straight line, each bar its own tempo', () => {
        const r = ok(FORMAT1);
        const bars = scoreBars(beats(2, 3), 5.5);
        assert.equal(recordingSecondAt(bars, r, 0), 0.355);
        assert.ok(Math.abs(recordingSecondAt(bars, r, 1.5)! - 1.9) < 1e-9);
        // Halfway through bar 1 (score 1.5..3.5) is halfway through 1.9..3.96.
        assert.ok(Math.abs(recordingSecondAt(bars, r, 2.5)! - 2.93) < 1e-9);
        assert.ok(Math.abs(scoreTimeAt(bars, r, 2.93)! - 2.5) < 1e-9);
        assert.ok(Math.abs(scoreTimeAt(bars, r, 6.0)! - 5.5) < 1e-9);
        assert.equal(scoreTimeAt(bars, r, 0.1), null);
        assert.equal(scoreTimeAt(bars, r, 7), null);
    });

    it('says when the chart and the recording no longer line up, and places no bar past the recording', () => {
        const r = ok(FORMAT1);
        const bars = scoreBars(beats(3, 3), 7.5);
        assert.deepEqual(lineUp(bars, r), { scoreBars: 4, recordingBars: 3, same: false });
        assert.equal(recordingSecondAt(bars, r, 6.0), null);
        assert.deepEqual(lineUp(scoreBars(beats(2, 3), 5.5), r).same, true);
    });
});

// A chart copied in VS Code takes its recording along (owner's request 2026-11-16).
describe('a chart copied takes the file beside it', () => {
    const src = (chart: string, audio: string): CopySource => ({ chart, recordingFile: recordingPathFor(chart), audio });

    it('takes nothing when no chart of the same text has a recording', () => {
        assert.equal(sourceForCopy('C:/b/song.lys', []), undefined);
        assert.equal(sourceForCopy('C:/b/song.lys', [src('C:/b/song.lys', 'C:/m/x.mp3')]), undefined, 'not from itself');
    });

    it('takes the one of the same name when several name the same recording', () => {
        const got = sourceForCopy('C:/b/song.lys', [src('C:/a/other.lys', 'C:/m/x.mp3'), src('C:/c/Song.lys', 'C:/m/x.mp3')]);
        assert.ok(got && got !== 'ambiguous');
        assert.equal(got.chart, 'C:/c/Song.lys');
        const first = sourceForCopy('C:/b/new.lys', [src('C:/a/other.lys', 'C:/m/x.mp3'), src('C:/c/song.lys', 'C:/m/x.mp3')]);
        assert.ok(first && first !== 'ambiguous');
        assert.equal(first.chart, 'C:/a/other.lys');
    });

    it('asks when the charts of the same text name different recordings — a name in another folder is not the same file', () => {
        assert.equal(sourceForCopy('C:/b/song.lys', [src('C:/a/song.lys', 'C:/a/take.wav'), src('C:/c/song.lys', 'C:/c/take.wav')]), 'ambiguous');
    });

    it('writes the way to the recording from the new place', () => {
        const text = serializeRecording(newRecording('take.wav', 12));
        const moved = parseRecording(copiedRecordingText(text, 'C:/a/song.orecchiante.json', 'C:/a/sub/song.orecchiante.json'));
        assert.ok(!('error' in moved));
        assert.equal(moved.audio, '../take.wav');
        // beside the recording still, or a whole path: as it was
        assert.equal(copiedRecordingText(text, 'C:/a/song.orecchiante.json', 'C:/a/copy.orecchiante.json'), text);
        const whole = serializeRecording(newRecording('F:/Music/x.mp3', 12));
        assert.equal(copiedRecordingText(whole, 'C:/a/song.orecchiante.json', 'C:/b/song.orecchiante.json'), whole);
        assert.equal(copiedRecordingText('not json', 'C:/a/x.orecchiante.json', 'C:/b/x.orecchiante.json'), 'not json');
    });

    it('finds the chart of a file beside a chart', () => {
        assert.equal(chartPathFor('C:/a/My Life.orecchiante.json'), 'C:/a/My Life.lys');
        assert.equal(chartPathFor('C:/a/notes.json'), undefined);
    });
});

// The recording in parts (Orecchiante's `parts`, REQUESTS 16; docs/recording-design.md §8): as many as
// written, in the order written, each found as `audio` is and moved with the file as it is.
describe('the recording\'s parts', () => {
    const withParts = (parts: unknown) => JSON.stringify({ orecchiante: 1, audio: 'song.mp3', bars: [{ start: 0, end: 2 }], parts });

    it('are read in the order written, as many as written, whatever their names', () => {
        const r = parseRecording(withParts({ drums: 'song.parts/drums.flac', bass: 'song.parts/bass.flac', other: 'song.parts/other.flac',
            vocals: 'song.parts/vocals.flac', guitar: 'song.parts/guitar.flac', piano: 'song.parts/piano.flac' }));
        assert.ok(!('error' in r));
        assert.deepEqual(r.parts!.map(p => p.name), ['drums', 'bass', 'other', 'vocals', 'guitar', 'piano']);
        assert.equal(r.parts![1].file, 'song.parts/bass.flac');
        assert.equal(resolveAudio('C:/a/song.orecchiante.json', r.parts![1].file), 'C:/a/song.parts/bass.flac');
    });

    it('are shown the voice first and the drums last, the unknown ones after in the file\'s order', () => {
        assert.deepEqual(shownPartOrder(['drums', 'bass', 'other', 'vocals', 'guitar', 'piano']),
            ['vocals', 'guitar', 'piano', 'other', 'bass', 'drums']);
        assert.deepEqual(shownPartOrder(['Drums', 'strings', 'Vocal', 'brass', 'bass']), ['Vocal', 'bass', 'Drums', 'strings', 'brass']);
        assert.deepEqual(shownPartOrder([]), []);
    });

    it('leave out an entry that is not a file, and are absent when none is', () => {
        const r = parseRecording(withParts({ drums: 'd.flac', bass: 3, '': 'x.flac', vocals: '' }));
        assert.ok(!('error' in r));
        assert.deepEqual(r.parts, [{ name: 'drums', file: 'd.flac' }]);
        for (const none of [undefined, ['d.flac'], 'd.flac', {}, { bass: 1 }]) {
            const n = parseRecording(withParts(none));
            assert.ok(!('error' in n));
            assert.equal(n.parts, undefined, JSON.stringify(none));
        }
    });

    it('are written back as they were', () => {
        const r = parseRecording(withParts({ drums: 'song.parts/drums.flac', bass: 'song.parts/bass.flac' }));
        assert.ok(!('error' in r));
        const again = JSON.parse(serializeRecording(r));
        assert.deepEqual(again.parts, { drums: 'song.parts/drums.flac', bass: 'song.parts/bass.flac' });
    });

    it('are found from the new place when the file moves or is copied, in their order', () => {
        const raw = { parts: { drums: 'song.parts/drums.flac', bass: 'song.parts/bass.flac' } };
        assert.deepEqual(rebasedParts(raw, 'C:/a/song.orecchiante.json', 'C:/a/sub/song.orecchiante.json').parts,
            { drums: '../song.parts/drums.flac', bass: '../song.parts/bass.flac' });
        assert.deepEqual(Object.keys(rebasedParts(raw, 'C:/a/song.orecchiante.json', 'C:/b/song.orecchiante.json').parts as object), ['drums', 'bass']);
        // The same folder, or none to move: the very object back.
        assert.equal(rebasedParts(raw, 'C:/a/song.orecchiante.json', 'C:/a/copy.orecchiante.json'), raw);
        const none = { audio: 'x.mp3' };
        assert.equal(rebasedParts(none, 'C:/a/x.orecchiante.json', 'C:/b/x.orecchiante.json'), none);
        // A copy into another folder: the recording's way and the parts' both written from there.
        const copied = parseRecording(copiedRecordingText(withParts(raw.parts), 'C:/a/song.orecchiante.json', 'C:/a/sub/song.orecchiante.json'));
        assert.ok(!('error' in copied));
        assert.equal(copied.audio, '../song.mp3');
        assert.deepEqual(copied.parts!.map(p => p.file), ['../song.parts/drums.flac', '../song.parts/bass.flac']);
    });
});
