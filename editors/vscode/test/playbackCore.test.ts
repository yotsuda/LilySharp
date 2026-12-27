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
    BEND_CENTRE, DRUM_CHANNEL, FAMILY_PROGRAM, Lookahead, PlaybackNote, SoundingCursor,
    CLICK_ACCENT, CLICK_BEAT, channelOf, channelsOf, countIn, endOf, loopNotes, loopPlace, loopRounds, playSpan, playSpanWindow, practiceNotes,
    programOf, toEvents, nextVoiceEntry, strikeKey, strikeKeys, voiceEntries, voiceEntryEarly, VOICE_ENTRY_NOTICE_S, VOICE_ENTRY_EARLY_S,
    fromOffset, playBarsWindow, exportNotes, practiceSummary, PracticeState, voiceCues, voiceBadge, soundStart, withVoiceLead,
    velocityAt,
    exportPlan, mixGain, mixLevels, mixPan, panGains, voiceMix,
} from '../src/webview/playbackCore';
import { instrumentsOnly, withTrackSounds } from '../src/webview/playbackCore';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { extensionSource } from './extensionSource';

const note = (t: number, d: number, p: number, extra: Partial<PlaybackNote> = {}): PlaybackNote =>
    ({ T: t, D: d, P: p, V: 90, S: 10 * t, O: 0, I: 0, C: 0, G: 0, ...extra });

// The WAV, MP3 and MP4 exports play under the preview's practice menu, the loop aside (owner's
// request 2026-11-07): the same practiceNotes and countIn as a Play of the whole piece.
describe('the exports under the practice menu', () => {
    // 4/4 at one second a beat, two bars; the melody on track 1, the bass on track 2.
    const beats = Array.from({ length: 8 }, (_, i) => ({ T: i, A: i % 4 === 0 }));
    const parts = ['Tempo', 'melody', 'bass'];
    const tune = [0, 1, 2, 3, 4, 5, 6, 7].map(t => note(t, 1, 60 + t, { S: 100 + t, N: 1 }))
        .concat([note(0, 4, 36, { S: 200, N: 2 }), note(4, 4, 38, { S: 201, N: 2 })]);
    const asWritten: PracticeState = { speed: 1, muted: [], click: false, countIn: false };

    it('are the notes as written with no menu, or a menu that changes nothing', () => {
        assert.deepEqual(exportNotes(tune, parts, beats, undefined), tune);
        // (under a menu the notes carry their lines' levels: PlaybackNote.A, 1 as written)
        assert.deepEqual(exportNotes(tune, parts, beats, asWritten), tune.map(n => ({ ...n, A: 1 })));
    });

    it('are what Play sounds: the tempo, the parts, the metronome, then the count-in', () => {
        const practice: PracticeState = { speed: 0.5, muted: ['bass'], click: true, countIn: true };
        const played = practiceNotes(tune, parts, beats, practice, null, false, true);
        const expected = countIn(played, 0, 0, beats.map(b => ({ T: b.T * 2, A: b.A })))!.notes;
        assert.deepEqual(exportNotes(tune, parts, beats, practice), expected);
    });

    it('count in one bar of clicks, the music after it, at the menu\'s tempo', () => {
        const out = exportNotes(tune, parts, beats, { ...asWritten, speed: 0.5, countIn: true });
        const clicks = out.filter(n => n.S < 0);
        assert.deepEqual(clicks.map(n => n.T), [0, 2, 4, 6], 'one bar at half speed: a click every 2 s');
        assert.equal(out.filter(n => n.S >= 0)[0].T, 8, 'the music comes in after the bar');
    });

    it('leave a silenced part out and keep the rest', () => {
        const out = exportNotes(tune, parts, beats, { ...asWritten, muted: ['bass'] });
        assert.ok(out.every(n => n.N !== 2));
        assert.equal(out.length, 8);
    });

    it('are said in words for the message, nothing when as written', () => {
        assert.equal(practiceSummary(undefined), '');
        assert.equal(practiceSummary(asWritten), '');
        assert.equal(practiceSummary({ speed: 0.8, muted: ['Piano', 'Bass'], click: true, countIn: true }),
            'at 80%, with the metronome, with a count-in, without Piano, Bass');
        assert.equal(practiceSummary({ ...asWritten, click: true, clickLevel: 0.5 }), 'with the metronome at -6dB');
    });

    it('sound the metronome and the count-in at the menu\'s metronome level', () => {
        const out = exportNotes(tune, parts, beats, { ...asWritten, click: true, clickLevel: 0.25, countIn: true });
        assert.ok(out.filter(n => n.S < 0).every(n => n.A === 0.25));
    });
});

// A count-in (owner's choice 2026-10-26): one bar of clicks, the music moved after it so the
// bar line falls where the count ends — as a player counts in.
// The first syllable's consonant before the beat (docs/singing-design.md §3): the voice's WAV
// begins VOICE_LEAD_S before the score's 0, and a Play from the top lets the instruments wait for
// what sounds in that lead.
describe('the voice\'s lead before the beat', () => {
    it('finds where the sound begins in the lead, or nothing', () => {
        const rate = 1000;
        const samples = new Float32Array(1000);
        for (let i = 200; i < 1000; i++) { samples[i] = 0.5; }
        assert.equal(soundStart(samples, rate, 0.3), 0.2);
        assert.equal(soundStart(samples, rate, 0.1), null);            // silent for the first 100 ms
        assert.equal(soundStart(new Float32Array(50), rate, 0.3), null);
        assert.equal(soundStart([0.01, 0.01, 0.5], 1, 10, 0.02), 2);    // under the threshold is silence
    });

    it('moves the cues by the lead and pulls the one from the score\'s 0 earlier, as far as there is room', () => {
        // A Play from the top with no count-in: the instruments wait `room` (= the pull), the voice
        // starts from where its consonant begins in the lead.
        assert.deepEqual(withVoiceLead([{ at: 0, offset: 0 }], 0.3, 0.1, 0.1), [{ at: -0.1, offset: 0.2 }]);
        // No room (a MIDI-out Play): no pull, the lead's consonant is not heard.
        assert.deepEqual(withVoiceLead([{ at: 0, offset: 0 }], 0.3, 0.1, 0), [{ at: 0, offset: 0.3 }]);
        // A count-in gives the room itself.
        assert.deepEqual(withVoiceLead([{ at: 2, offset: 0, duration: 4 }], 0.3, 0.1), [{ at: 1.9, offset: 0.2, duration: 4.1 }]);
        // Never more than the lead holds, nor than the voice needs.
        assert.deepEqual(withVoiceLead([{ at: 2, offset: 0 }], 0.3, 0.5), [{ at: 1.7, offset: 0 }]);
        // A cue from inside the score is only moved by the lead: before it lies the previous syllable.
        assert.deepEqual(withVoiceLead([{ at: 0, offset: 4.5, duration: 2 }], 0.3, 0.1, 0.1), [{ at: 0, offset: 4.8, duration: 2 }]);
    });
});

// The pane's voice badge (owner's request 2026-11-08): one sign for the score's voices.
describe('the voice badge', () => {
    it('shows nothing without a voice', () => {
        assert.equal(voiceBadge([]), null);
    });

    it('is preparing while any voice is, ready when all are, and names the parts', () => {
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'preparing' }]),
            { state: 'preparing', title: 'singing melody… (the instrument plays until the voice is ready)' });
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'ready' }, { part: 'alto', state: 'preparing' }]),
            { state: 'preparing', title: 'singing alto… (the instrument plays until the voice is ready)\nready: melody' });
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'ready' }, { part: 'alto', state: 'ready' }]),
            { state: 'ready', title: 'voice ready: melody, alto' });
    });

    it('stays preparing on the nameless placeholder between one document\'s voices and the next\'s', () => {
        assert.deepEqual(voiceBadge([{ part: '', state: 'preparing' }]),
            { state: 'preparing', title: 'singing… (the instrument plays until the voice is ready)' });
        assert.deepEqual(voiceBadge([{ part: '', state: 'preparing' }, { part: 'melody', state: 'ready' }]),
            { state: 'preparing', title: 'singing… (the instrument plays until the voice is ready)\nready: melody' });
    });

    it('is waiting, grey and still, on a voice whose text is new and not yet sent to the engine (session 1148)', () => {
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'waiting' }]),
            { state: 'waiting', title: 'voice not sung yet: melody (the instrument plays until it is)' });
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'waiting' }, { part: 'alto', state: 'ready' }]),
            { state: 'waiting', title: 'voice not sung yet: melody (the instrument plays until it is)\nready: alto' });
        // The engine at work outranks it; so does a failure.
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'waiting' }, { part: 'alto', state: 'preparing' }]),
            { state: 'preparing', title: 'singing alto… (the instrument plays until the voice is ready)\nnot sung yet: melody' });
        assert.equal(voiceBadge([{ part: 'melody', state: 'waiting' }, { part: 'alto', state: 'failed' }])!.state, 'failed');
    });

    it('is failed when any voice is, with the engine\'s sentence, and still lists the rest', () => {
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'failed', detail: 'no engine is set up' }, { part: 'alto', state: 'ready' }]),
            { state: 'failed', title: 'melody: not sung — no engine is set up (its instrument plays)\nready: alto' });
        assert.deepEqual(voiceBadge([{ part: 'melody', state: 'failed' }]),
            { state: 'failed', title: 'melody: not sung (its instrument plays)' });
    });
});

describe('the count-in', () => {
    // 4/4 at one second a beat: bar lines at 0, 4, 8, 12.
    const beats = Array.from({ length: 12 }, (_, i) => ({ T: i, A: i % 4 === 0 }));
    const tune = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11].map(t => note(t, 1, 60 + t, { S: 100 + t }));
    const clicksOf = (ns: PlaybackNote[]) => ns.filter(n => n.S < 0).map(n => [n.T, n.P]);
    const firstNote = (ns: PlaybackNote[]) => ns.filter(n => n.S >= 0)[0];

    it('counts one bar of the meter, its first beat accented, and starts the music after it', () => {
        const c = countIn(tune, 0, 0, beats)!;
        assert.deepEqual(clicksOf(c.notes), [[0, CLICK_ACCENT], [1, CLICK_BEAT], [2, CLICK_BEAT], [3, CLICK_BEAT]]);
        assert.equal(c.lead, 4);
        assert.deepEqual([firstNote(c.notes).S, firstNote(c.notes).T], [100, 4]);
        assert.equal(c.notes.filter(n => n.S >= 0).length, tune.length);
    });

    it('clicks at the metronome\'s level: the velocity, or the line\'s gain when the music is on lines; at 0 not at all', () => {
        const velocities = countIn(tune, 0, 0, beats, 0.5)!.notes.filter(n => n.S < 0).map(n => [n.V, n.A]);
        assert.deepEqual(velocities, [[60, undefined], [48, undefined], [48, undefined], [48, undefined]]);
        const onLines = countIn(tune.map(n => ({ ...n, A: 1 })), 0, 0, beats, 0.5)!.notes.filter(n => n.S < 0);
        assert.deepEqual(onLines.map(n => [n.V, n.A]), [[120, 0.5], [95, 0.5], [95, 0.5], [95, 0.5]]);
        const silent = countIn(tune, 0, 0, beats, 0)!;
        assert.equal(silent.notes.filter(n => n.S < 0).length, 0);
        assert.equal(silent.lead, 4, 'the bar is still counted: the music comes in where it would');
    });

    it('from inside a bar, counts "1, 2" and comes in on 3', () => {
        // Play from Here on the note at beat 3 of bar 2 (t = 6): the music enters at 2, under
        // the count's third click.
        const c = countIn(tune, 6, 0, beats)!;
        assert.equal(c.lead, 2);
        assert.deepEqual([firstNote(c.notes).S, firstNote(c.notes).T], [106, 2]);
        assert.equal(clicksOf(c.notes).length, 4);
        assert.ok(c.notes.every(n => n.S < 0 || n.S >= 106), 'nothing before the start plays');
    });

    it('sounds a pickup over the count\'s last beat', () => {
        // A one-beat pickup: the first bar line is at 1.
        const pickup = Array.from({ length: 9 }, (_, i) => ({ T: i, A: i % 4 === 1 }));
        const c = countIn(tune.slice(0, 9), 0, 0, pickup)!;
        assert.equal(c.lead, 3);
        assert.deepEqual(clicksOf(c.notes).map(x => x[0]), [0, 1, 2, 3]);
        assert.equal(clicksOf(c.notes)[0][1], CLICK_ACCENT);
    });

    it('counts a stretch from where it stands in the score, in its own meter', () => {
        // Selected bars that start at 8 (the list's 0): a 3/4 bar there is counted in three.
        const mixed = [...beats.slice(0, 8), { T: 8, A: true }, { T: 9, A: false }, { T: 10, A: false }, { T: 11, A: true }];
        const stretch = tune.slice(8).map(n => ({ ...n, T: n.T - 8 }));
        const c = countIn(stretch, 0, 8, mixed)!;
        assert.equal(c.lead, 3);
        assert.deepEqual(clicksOf(c.notes).map(x => x[0]), [0, 1, 2]);
    });

    it('does nothing where there is no bar to count', () => {
        assert.equal(countIn(tune, 0, 0, [{ T: 0, A: true }]), null);
        assert.equal(countIn(tune, 0, 0, []), null);
    });
});

// The sung part's voice is a WAV in the score's time; a Play's list is that time moved by a count-in
// and cut to a stretch, so the voice is cut to match (docs/singing-design.md §5, session 1132).
describe('where the voice is cut from for a Play', () => {
    const cues = (listTime: number, lead: number, pieces: [number, number][] | null, rounds = 1, buffer = 100) =>
        voiceCues(listTime, lead, pieces, rounds, buffer);

    it('the whole piece: from the list\'s time, to the buffer\'s end', () => {
        assert.deepEqual(cues(0, 0, null), [{ at: 0, offset: 0 }]);
        assert.deepEqual(cues(3, 0, null), [{ at: 0, offset: 3 }]);
        assert.deepEqual(cues(0, 0, null, 1, 2.5), [{ at: 0, offset: 0 }]);
        assert.deepEqual(cues(3, 0, null, 1, 2.5), []);
    });

    it('after a count-in the voice comes in with the music, from the score\'s 0', () => {
        // The count's lead is list time with no score under it: the voice waits for it, and does
        // not skip its first seconds (it ran a count-in ahead of the instruments before).
        assert.deepEqual(cues(0, 2, null), [{ at: 2, offset: 0 }]);
        assert.deepEqual(cues(0, 2, [[4, 8]]), [{ at: 2, offset: 4, duration: 4 }]);
    });

    it('a selected stretch stops at its end, and a seek into it starts inside', () => {
        assert.deepEqual(cues(0, 0, [[4, 8]]), [{ at: 0, offset: 4, duration: 4 }]);
        assert.deepEqual(cues(1.5, 0, [[4, 8]]), [{ at: 0, offset: 5.5, duration: 2.5 }]);
        assert.deepEqual(cues(4, 0, [[4, 8]]), []);
        // A buffer shorter than the stretch gives what it has.
        assert.deepEqual(cues(0, 0, [[4, 8]], 1, 5), [{ at: 0, offset: 4, duration: 1 }]);
        assert.deepEqual(cues(0, 0, [], 1), []);
    });

    it('a stretch whose repeat was closed up is sung piece by piece', () => {
        assert.deepEqual(cues(0, 0, [[0, 4], [8, 12]]), [{ at: 0, offset: 0, duration: 4 }, { at: 4, offset: 8, duration: 4 }]);
        assert.deepEqual(cues(6, 0, [[0, 4], [8, 12]]), [{ at: 0, offset: 10, duration: 2 }]);
    });

    it('a loop sings the stretch round after round, as many rounds as are laid out', () => {
        assert.deepEqual(cues(0, 0, [[4, 8]], 3), [0, 4, 8].map(at => ({ at, offset: 4, duration: 4 })));
        assert.deepEqual(cues(5, 0, [[4, 8]], 3), [{ at: 0, offset: 5, duration: 3 }, { at: 3, offset: 4, duration: 4 }]);
        assert.deepEqual(cues(0, 1, [[4, 8]], 2), [{ at: 1, offset: 4, duration: 4 }, { at: 5, offset: 4, duration: 4 }]);
        // The rounds loopNotes lays out, which the voice follows.
        assert.equal(loopRounds(600, 4), 150);
        assert.equal(loopRounds(10, 4), 3);
        assert.equal(loopRounds(600, 0.5), 500);
        const bar = [0, 1, 2, 3].map(t => note(t, 1, 60 + t));
        assert.equal(loopNotes(bar, 10).length / bar.length, loopRounds(10, 4));
    });

    it('a loop with a count-in before each round sings each round after its count', () => {
        // Rounds of 4 s after a count of 2 s: the music at 2, 8, 14 of the list.
        assert.deepEqual(voiceCues(0, 2, [[4, 8]], 3, 100, 2), [2, 8, 14].map(at => ({ at, offset: 4, duration: 4 })));
        // From inside the second round's count: that round, then the next.
        assert.deepEqual(voiceCues(7, 2, [[4, 8]], 3, 100, 2), [{ at: 1, offset: 4, duration: 4 }, { at: 7, offset: 4, duration: 4 }]);
    });
});

// A count-in before every round of a loop (docs/transport-mixer-design.md §1 4, owner's decision
// 2026-11-17): Repeat goes round with a bar of clicks before each round, as before the first.
describe('the count-in before each round of a loop', () => {
    const beats = Array.from({ length: 12 }, (_, i) => ({ T: i, A: i % 4 === 0 }));
    // A stretch of two bars from the score's 4, as playSpanWindow cuts it (from 0).
    const stretch = [0, 1, 2, 3, 4, 5, 6, 7].map(t => note(t, 1, 60 + t, { S: 100 + t }));
    const gapOf = (origin: number) => { const c = countIn([], 0, origin, beats)!; return { lead: c.lead, clicks: c.notes }; };

    it('lays each round out as the count and then the music', () => {
        const gap = gapOf(4);
        assert.equal(gap.lead, 4);
        const list = loopNotes(stretch, 30, 8, gap);
        // A round is 12 s: three rounds fill 30.
        const clicks = list.filter(n => n.S < 0);
        assert.deepEqual(clicks.map(n => n.T), [0, 1, 2, 3, 12, 13, 14, 15, 24, 25, 26, 27]);
        assert.deepEqual(clicks.filter(n => n.P === CLICK_ACCENT).map(n => n.T), [0, 12, 24]);
        assert.deepEqual(list.filter(n => n.S === 100).map(n => n.T), [4, 16, 28]);
        assert.ok(list.every((n, i) => i === 0 || list[i - 1].T <= n.T), 'in time order');
        // Without a gap, round after round as before.
        assert.deepEqual(loopNotes(stretch, 30, 8, null).filter(n => n.S === 100).map(n => n.T), [0, 8, 16, 24]);
    });

    it('says where a looping list is: in a round\'s music, or how far into its count-in', () => {
        // The list above: count 0-4, music 4-12, count 12-16, music 16-24…
        assert.deepEqual(loopPlace(2, 4, 8, 4), { tau: 0, counting: 2 });
        assert.deepEqual(loopPlace(5, 4, 8, 4), { tau: 1, counting: null });
        assert.deepEqual(loopPlace(13, 4, 8, 4), { tau: 0, counting: 1 });
        assert.deepEqual(loopPlace(17.5, 4, 8, 4), { tau: 1.5, counting: null });
        // No count-in: rounds back to back.
        assert.deepEqual(loopPlace(9, 0, 8, 0), { tau: 1, counting: null });
        assert.deepEqual(loopPlace(0, 0, 8, 0), { tau: 0, counting: null });
    });
});

// Play of a selected stretch, and the loop that ignores repeats (owner's request 2026-10-25).
describe('the stretch a Play sounds', () => {
    // A bar A (written at 0..3) played twice — a repeat — then a bar B (10..13), one second a
    // quarter; a bass holds a whole note under each bar (A's at 100, B's at 110).
    const melody = (s0: number, t0: number) => [0, 1, 2, 3].map(i => note(t0 + i, 1, 60 + i, { S: s0 + i }));
    const piece: PlaybackNote[] = [
        ...melody(0, 0), note(0, 4, 36, { S: 100 }),
        ...melody(0, 4), note(4, 4, 36, { S: 100 }),
        ...melody(10, 8), note(8, 4, 41, { S: 110 }),
    ];
    const at = (ns: PlaybackNote[]) => ns.map(n => [n.S, n.T]);

    it('plays the selected bar where it first plays, every part with it, from 0', () => {
        assert.deepEqual(at(playSpan(piece, 10, 13, false)), [[10, 0], [110, 0], [11, 1], [12, 2], [13, 3]]);
        assert.deepEqual(at(playSpan(piece, 2, 3, false)), [[2, 0], [3, 1]]);
    });

    it('with the loop on, goes through the music once: a repeat is dropped and its time closed up', () => {
        const once = playSpan(piece, null, null, true);
        assert.deepEqual(at(once), [[0, 0], [100, 0], [1, 1], [2, 2], [3, 3], [10, 4], [110, 4], [11, 5], [12, 6], [13, 7]]);
        // Without it, the whole piece is the piece.
        assert.equal(playSpan(piece, null, null, false).length, piece.length);
    });

    it('drops the metronome clicks of a dropped repeat with it', () => {
        const clicks = [0, 2, 4, 6, 8, 10].map(t => note(t, 0.1, 76, { S: -1, C: 9 }));
        const once = playSpan([...piece, ...clicks], null, null, true).filter(n => n.S < 0);
        assert.deepEqual(once.map(n => n.T), [0, 2, 4, 6]);
    });

    it('says which stretches of the score the list plays, for the voice to be cut from them', () => {
        // The whole piece once: bar A, then bar B — the repeat's second pass (4..8) is not played.
        assert.deepEqual(playSpanWindow(piece, null, null, true).pieces, [[0, 4], [8, 12]]);
        // Bar B as a stretch: one piece, where it first plays — with or without the loop.
        assert.deepEqual(playSpanWindow(piece, 10, 13, false).pieces, [[8, 12]]);
        assert.deepEqual(playSpanWindow(piece, 10, 13, true, [0, 4, 8, 12]).pieces, [[8, 12]]);
        assert.deepEqual(playSpanWindow(piece, 50, 60, false).pieces, []);
    });

    it('lays a loop\'s rounds out ahead, each as long as the stretch sounds', () => {
        // Restarted at a page timer, a round on the MIDI output lost or gained up to three
        // beats (owner's report 2026-10-25): the timer was held to a second.
        const bar = playSpan(piece, 10, 13, true);            // four quarters, 0..4
        const rounds = loopNotes(bar, 10);
        assert.equal(rounds.length, bar.length * 3);
        assert.deepEqual(rounds.filter(n => n.S === 10).map(n => n.T), [0, 4, 8]);
        assert.deepEqual(loopNotes([], 10), []);
    });

    it('makes a round whole bars, a rest at either end included', () => {
        // A bar (4 s, bars at 0, 4, 8) whose notes sound only on its beats 2 and 3: the round is
        // the bar, from its start, not the notes' second and a half.
        const restful = [note(5, 1, 60, { S: 20 }), note(6, 0.5, 62, { S: 21 })];
        const w = playSpanWindow(restful, 20, 21, true, [0, 4, 8]);
        assert.equal(w.length, 4);
        assert.deepEqual(w.notes.map(n => n.T), [1, 2]);
        // Without the bars, from the first note to the last one's end, as before.
        assert.equal(playSpanWindow(restful, 20, 21, true).length, 1.5);
    });

    it('keeps a chord row\'s chord whole, and never pulls the notes onto one moment', () => {
        // A chord row sounds its chord's members from one place: taken for a repeat's notes, its
        // second and third were dropped and every note fell to 0 (owner's report 2026-10-25,
        // samples/morning-light.lys looped).
        const chordRow = [0, 4].flatMap(t => [55, 59, 62].map(p => note(t, 4, p, { S: 900 + t })));
        const tune = [0, 1, 2, 3, 4, 5, 6, 7].map(t => note(t, 1, 67 + t, { S: 10 + t }));
        const w = playSpanWindow([...chordRow, ...tune], null, null, true, [0, 4, 8]);
        assert.equal(w.notes.length, chordRow.length + tune.length);
        assert.deepEqual(w.notes.filter(n => n.S < 900).map(n => n.T), [0, 1, 2, 3, 4, 5, 6, 7]);
        assert.equal(w.length, 8);
    });

    it('keeps every stroke of a chord that plays strokes, and still drops a repeat of them', () => {
        // Owner's report 2026-11-01: one symbol's strokes share its place, its copy and its pitch,
        // so a loop kept each chord's first stroke and closed up the rest.
        const strokes = (from: number) => [0, 1.5, 3].map((t, k) => note(from + t, 1, 60, { S: 900, O: 0, K: k }));
        const round = strokes(0);
        const w = playSpanWindow(round, null, null, true, [0, 4]);
        assert.deepEqual(w.notes.map(n => n.T), [0, 1.5, 3]);
        assert.equal(w.length, 4);
        // The same strokes again, a repeat's second pass: one round of them is left.
        const twice = playSpanWindow([...round, ...strokes(4)], null, null, true, [0, 4, 8]);
        assert.deepEqual(twice.notes.map(n => n.T), [0, 1.5, 3]);
        assert.equal(twice.length, 4);
    });

    it('plays nothing for a selection with no notes', () => {
        assert.deepEqual(playSpan(piece, 50, 60, false), []);
    });
});

// The practice menu: tempo, parts on and off, the metronome (owner's request 2026-10-25).
describe('the notes the practice menu plays', () => {
    const parts = ['Tempo', 'sop', 'alt'];
    const notes = [note(0, 1, 72, { N: 1 }), note(0, 1, 64, { N: 2 }), note(1, 1, 74, { N: 1 })];
    const beats = [{ T: 0, A: true }, { T: 0.5, A: false }];
    const as = { speed: 1, muted: [] as string[], click: false };

    it('plays the score as it is with nothing set', () => {
        assert.deepEqual(practiceNotes(notes, parts, beats, as), notes);
    });

    it('leaves a muted part out', () => {
        assert.deepEqual(practiceNotes(notes, parts, beats, { ...as, muted: ['alt'] }).map(n => n.P), [72, 74]);
    });

    // Owner's report 2026-11-17: every part off but the recording, a loop's round — measured on the
    // notes left — was 0 s. The round and the A-B window are measured with the parts kept, marked.
    it('keeps a muted part marked Z when asked, for a loop\'s round to be measured on', () => {
        const all = practiceNotes(notes, parts, beats, { ...as, muted: ['sop', 'alt'], speed: 0.5 }, null, true);
        assert.deepEqual(all.map(n => [n.P, n.T, !!n.Z]), [[72, 0, true], [64, 0, true], [74, 2, true]]);
        const w = playSpanWindow(all, null, null, false, [0, 2, 4]);
        assert.equal(w.length, 4);
        assert.deepEqual(w.notes.filter(n => !n.Z), []);
        assert.equal(practiceNotes(notes, parts, beats, { ...as, muted: ['alt'] }, null, true).filter(n => !n.Z).length, 2);
    });

    it('stretches every time to the tempo', () => {
        const slow = practiceNotes(notes, parts, beats, { ...as, speed: 0.5 });
        assert.deepEqual(slow.map(n => [n.T, n.D]), [[0, 2], [0, 2], [2, 2]]);
    });

    it('keeps a repeated note sounding at any tempo: its off before the re-strike', () => {
        // Two C5 eighths at 162 bpm (a user's file, 2026-10-25): stretched to 150%, the first's
        // end came a bit after the second's start, and the off silenced the second.
        const two: PlaybackNote[] = [
            { T: 4.259255, D: 0.1851850000000006, P: 72, V: 80, S: 371, O: 0, I: 3, C: 0, G: 40, N: 1 },
            { T: 4.44444, D: 0.1851849999999997, P: 72, V: 80, S: 375, O: 0, I: 3, C: 0, G: 40, N: 1 },
        ];
        for (const speed of [0.5, 0.8, 1.2, 1.5]) {
            const ev = toEvents(practiceNotes(two, parts, null, { ...as, speed }))
                .filter(e => e.kind === 'on' || e.kind === 'off');
            assert.deepEqual(ev.map(e => e.kind), ['on', 'off', 'on', 'off'], `at ${speed}`);
        }
    });

    it('clicks every beat with the metronome on, the bar\'s first louder, lighting nothing', () => {
        const clicks = practiceNotes(notes, parts, beats, { ...as, click: true, speed: 0.5 }).filter(n => n.C === DRUM_CHANNEL);
        assert.deepEqual(clicks.map(n => [n.T, n.P, n.S]), [[0, 76, -1], [1, 77, -1]]);
        assert.ok(clicks[0].V > clicks[1].V);
    });

    // A line's gain in the file's mix (its fader writes the row, 2026-11-28) scales its velocity
    // where there are no lines; the halving and the silence at 0 are the mix's tests below.
    it('leaves a line at the mix\'s 0dB untouched, and keeps a louder one within MIDI\'s 127', () => {
        // A line at 1, or not named, is untouched (the very same objects); a tiny level still sounds.
        assert.deepEqual(practiceNotes(notes, parts, beats, { ...as, mix: { parts: { sop: { gain: 1 } } } }), notes);
        assert.equal(velocityAt(80, 0.001), 1);
        assert.equal(velocityAt(127, 1), 127);
        // Louder (+6dB is about twice), within MIDI's 127.
        assert.equal(velocityAt(60, 2), 120);
        assert.equal(velocityAt(90, 2), 127, 'the ceiling');
        assert.deepEqual(practiceNotes(notes, parts, beats, { ...as, mix: { parts: { alt: { gain: 1.5 } } } }).map(n => n.V), [90, 127, 90]);
        // In words, for the export's message.
        assert.equal(practiceSummary({ speed: 1, muted: [], click: false, countIn: false, voicesOn: ['melody'] }), 'singing melody');
        assert.equal(practiceSummary({ speed: 1, muted: [], click: false, countIn: false, instrumentsOn: ['melody'] }), 'with the instrument of melody');
    });

    // The parts the score does not sound ride in the list after its tracks (PlaybackResponse.Extra,
    // owner's request 2026-11-08): silent until the menu turns one on, and a muted one stays silent.
    it('leaves the parts the score does not sound out, unless the menu turned them on', () => {
        const withExtra = ['Tempo', 'sop', 'alt', 'bass'];
        const list = [...notes, note(0, 2, 40, { N: 3 })];
        assert.deepEqual(practiceNotes(list, withExtra, beats, as, ['bass']).map(n => n.P), [72, 64, 74]);
        assert.deepEqual(practiceNotes(list, withExtra, beats, { ...as, extraOn: ['bass'] }, ['bass']).map(n => n.P), [72, 64, 74, 40]);
        assert.deepEqual(practiceNotes(list, withExtra, beats, { ...as, extraOn: ['bass'], muted: ['bass'] }, ['bass']).map(n => n.P), [72, 64, 74]);
        // An export with no menu open plays the score as written: without them.
        assert.deepEqual(exportNotes(list, withExtra, beats, undefined, ['bass']).map(n => n.P), [72, 64, 74]);
        assert.deepEqual(exportNotes(list, withExtra, beats, { ...as, countIn: false, extraOn: ['bass'] }, ['bass']).map(n => n.P), [72, 64, 74, 40]);
    });
});

// docs/mix-engine-design.md §4 (stage 3, step 2): the file's `mix` sounds under the practice menu —
// each line at its mix gain (the mixer's faders write the rows), at the mix's place.
describe('the file\'s mix under the practice menu', () => {
    const parts = ['sop', 'alt', 'kit'];
    const notes = [note(0, 1, 72, { N: 0 }), note(0, 1, 64, { N: 1, C: 1 }), note(1, 1, 38, { N: 2, C: 9, I: 9 }), note(1, 1, 74, { N: 0 })];
    const as = { speed: 1, muted: [] as string[], click: false };

    it('reads the server\'s rows by line, and nothing where none sets anything', () => {
        const mix = mixLevels({ Name: null, Own: null, Names: ['stage'], Lines: [
            { Kind: 'part', Name: 'sop', Track: 'sop', Volume: -6, Gain: 0.5, Pan: -0.2 },
            { Kind: 'chords', Name: 'prog', Track: 'prog (chords)', Pan: 1 },
            { Kind: 'voice', Name: 'sop', Track: 'sop', Gain: 2 },
            { Kind: 'audio', Name: '', Gain: 0 },
            { Kind: 'score', Name: '', Pan: 0.5 },
            { Kind: 'part', Name: 'unsounded', Gain: 0.1 },       // a part this score does not sound: no track
            { Kind: 'part', Name: 'bare', Track: 'bare' },        // a row that sets nothing
        ] });
        assert.deepEqual(mix, {
            parts: { sop: { gain: 0.5, pan: -0.2 }, 'prog (chords)': { pan: 1 } },
            voices: { sop: { gain: 2 } }, audio: { gain: 0 }, score: { pan: 0.5 },
        });
        assert.equal(mixLevels(null), null);
        assert.equal(mixLevels({ Lines: [] }), null);
        assert.equal(mixLevels({ Lines: [{ Kind: 'part', Name: 'bare', Track: 'bare' }] }), null);
        // The defaults: as written, in the middle; and a voice's row is its part's, whichever line of it sings.
        assert.equal(mixGain(undefined), 1);
        assert.equal(mixPan(undefined), 0);
        assert.equal(mixGain({ gain: -3 }), 0);
        assert.equal(mixPan({ pan: 7 }), 1);
        assert.deepEqual(voiceMix(mix, 'sop#2'), { gain: 2 });
        assert.deepEqual(voiceMix(mix, 'sop'), { gain: 2 });
        assert.equal(voiceMix(mix, 'alt'), undefined);
        assert.equal(voiceMix(null, 'sop'), undefined);
    });

    it('places a line by the synth\'s own law: the middle untouched, a side all the way 3 dB up', () => {
        const db = (g: number) => 20 * Math.log10(g);
        assert.deepEqual(panGains(0), [1, 1]);
        assert.deepEqual(panGains(-1), [Math.SQRT2, 0]);
        assert.deepEqual(panGains(1), [0, Math.SQRT2]);
        // Measured on the synth (Lab sessions/p1414/gain/gain.mjs): half way +2.32 dB and −5.33 dB.
        const [l, r] = panGains(-0.5);
        assert.ok(Math.abs(db(l) - 2.32) < 0.01 && Math.abs(db(r) + 5.33) < 0.01, `${db(l)} ${db(r)}`);
        const [rl, rr] = panGains(0.5);
        assert.ok(Math.abs(rl - r) < 1e-12 && Math.abs(rr - l) < 1e-12, 'the same law to the right');
        // Constant power: the two channels' power is the middle's, wherever the line stands.
        for (const p of [-0.9, -0.3, 0.2, 0.7]) { const [a, b] = panGains(p); assert.ok(Math.abs(a * a + b * b - 2) < 1e-12); }
        assert.deepEqual(panGains(NaN), [1, 1]);
        assert.deepEqual(panGains(-5), panGains(-1));
    });

    it('on lines, a note carries its mix gain and its place, and keeps its velocity', () => {
        const mix = { parts: { sop: { gain: 0.5, pan: -0.2 }, kit: { pan: 1 } } };
        const played = practiceNotes(notes, parts, null, { ...as, mix }, null, false, true);
        assert.deepEqual(played.map(n => [n.P, n.V, n.A, n.X]), [[72, 90, 0.5, -0.2], [64, 90, 1, 0], [38, 90, 1, 1], [74, 90, 0.5, -0.2]]);
        // An empty mix is a mix: every line is said to stand in the middle. None known: no place at all.
        assert.deepEqual(practiceNotes(notes, parts, null, { ...as, mix: {} }, null, false, true).map(n => n.X), [0, 0, 0, 0]);
        assert.deepEqual(practiceNotes(notes, parts, null, as, null, false, true).map(n => n.X), [undefined, undefined, undefined, undefined]);
        assert.deepEqual(practiceNotes(notes, parts, null, { ...as, mix: null }, null, false, true).map(n => n.A), [1, 1, 1, 1]);
    });

    it('a line at -60dB is silent, as a fader at 0 is', () => {
        const mix = { parts: { alt: { gain: 0 } } };
        assert.deepEqual(practiceNotes(notes, parts, null, { ...as, mix }, null, false, true).map(n => n.P), [72, 38, 74]);
        // Kept for a loop's round, marked (keepSilent), like any silent part.
        assert.deepEqual(practiceNotes(notes, parts, null, { ...as, mix }, null, true, true).map(n => !!n.Z), [false, true, false, false]);
    });

    it('where there are no lines (a MIDI port, the plain tones) the gain is the velocity, and there is no place', () => {
        const mix = { parts: { sop: { gain: 0.5, pan: -1 } } };
        const played = practiceNotes(notes, parts, null, { ...as, mix });
        assert.deepEqual(played.map(n => [n.P, n.V, n.A, n.X]), [[72, 45, undefined, undefined], [64, 90, undefined, undefined], [38, 90, undefined, undefined], [74, 45, undefined, undefined]]);
    });

    it('the events give a line its place at the start, and again where it changes', () => {
        const lined = [note(0, 1, 60, { C: 0, A: 1, X: -0.2 }), note(0, 1, 64, { C: 1, A: 0.5, X: 0 }), note(2, 1, 62, { C: 0, A: 1, X: 0.4 })];
        const pans = toEvents(lined).filter(e => e.kind === 'pan');
        assert.deepEqual(pans, [{ t: 0, kind: 'pan', c: 0, value: -0.2 }, { t: 0, kind: 'pan', c: 1, value: 0 }, { t: 2, kind: 'pan', c: 0, value: 0.4 }]);
        // Before the notes it places; and notes that carry no place send none.
        const events = toEvents(lined);
        assert.ok(events.findIndex(e => e.kind === 'pan') < events.findIndex(e => e.kind === 'on'));
        assert.equal(toEvents([note(0, 1, 60, { A: 1 })]).some(e => e.kind === 'pan'), false);
        // A playback from an offset is told the place that stands there.
        assert.deepEqual(toEvents(lined, 1.5).filter(e => e.kind === 'pan'), [{ t: 0, kind: 'pan', c: 0, value: 0.4 }]);
    });

    it('an export sounds the mix with no preview open, and under the menu with one', () => {
        const mix = { parts: { sop: { gain: 0.5, pan: 0.3 } } };
        // No menu, no mix: the notes as they came (the very same objects).
        const plain = exportPlan(notes, parts, null, undefined);
        assert.ok(plain.notes.every((n, i) => n === notes[i]));
        // No menu, a mix: on lines, each at its mix.
        assert.deepEqual(exportPlan(notes, parts, null, undefined, null, mix).notes.map(n => [n.A, n.X]), [[0.5, 0.3], [1, 0], [1, 0], [0.5, 0.3]]);
        // …the parts the score does not sound still silent.
        assert.deepEqual(exportPlan(notes, parts, null, undefined, ['alt'], mix).notes.map(n => n.P), [72, 38, 74]);
        // A menu: the mix under it (its muted part silent, the others at their mix); no mix, no place.
        const menu: PracticeState = { speed: 1, muted: ['alt'], click: false, countIn: false };
        assert.deepEqual(exportPlan(notes, parts, null, menu, null, mix).notes.map(n => [n.P, n.A, n.X]), [[72, 0.5, 0.3], [38, 1, 0], [74, 0.5, 0.3]]);
        assert.deepEqual(exportPlan(notes, parts, null, menu, null, null).notes.map(n => [n.P, n.A, n.X]), [[72, 1, undefined], [38, 1, undefined], [74, 1, undefined]]);
    });
});

describe('the events a note list becomes (docs/playback-design.md §2)', () => {
    it('sets each pitched channel\'s program once, first, and plays drums with none', () => {
        const events = toEvents([
            note(0, 1, 60, { C: 0, G: 40 }),
            note(0, 1, 36, { C: DRUM_CHANNEL, I: 9, G: 0 }),
            note(1, 1, 64, { C: 1, G: 73 }),
            note(2, 1, 62, { C: 0, G: 40 }),
        ]);
        const programs = events.filter(e => e.kind === 'program');
        assert.deepEqual(programs.map(e => [e.c, (e as { g: number }).g]), [[0, 40], [1, 73]]);
        assert.deepEqual(events.slice(0, 2).map(e => e.kind), ['program', 'program']);
        assert.ok(!events.some(e => e.kind === 'program' && e.c === DRUM_CHANNEL));
    });

    it('changes a channel\'s program where a note of another starts (an instrument change in the music)', () => {
        const events = toEvents([
            note(0, 1, 72, { C: 0, G: 73 }),
            note(1, 1, 84, { C: 0, G: 72 }),
            note(2, 1, 84, { C: 0, G: 72 }),
            note(3, 1, 72, { C: 0, G: 73 }),
        ]);
        const programs = events.filter(e => e.kind === 'program') as { t: number; g: number }[];
        assert.deepEqual(programs.map(e => [e.t, e.g]), [[0, 73], [1, 72], [3, 73]]);
        // …before the note it changes the sound of.
        const at1 = events.filter(e => e.t === 1).map(e => e.kind);
        assert.deepEqual(at1, ['off', 'program', 'on']);
    });

    it('orders a note\'s off before a re-strike of the same pitch at the same instant', () => {
        const events = toEvents([note(0, 1, 60), note(1, 1, 60)]);
        const at1 = events.filter(e => e.t === 1).map(e => e.kind);
        assert.deepEqual(at1, ['off', 'on']);
    });

    it('drops the notes before the offset whole and re-times the rest from it', () => {
        const events = toEvents([note(0, 1, 60), note(1, 1, 62), note(2, 1, 64)], 1);
        const ons = events.filter(e => e.kind === 'on') as { t: number; p: number }[];
        assert.deepEqual(ons.map(o => [o.t, o.p]), [[0, 62], [1, 64]]);
        assert.equal(endOf([note(0, 1, 60), note(1, 1, 62), note(2, 1, 64)], 1), 3);
    });

    it('bends the wheel for a quarter tone and centres it after', () => {
        const events = toEvents([note(0, 1, 60.5)]);
        const bends = events.filter(e => e.kind === 'bend') as { t: number; value: number }[];
        assert.deepEqual(bends.map(b => [b.t, b.value]), [[0, BEND_CENTRE + 2048], [1, BEND_CENTRE]]);
        // The bend precedes the on it is for; the on strikes the key below, bent up.
        const kinds = events.map(e => e.kind);
        assert.ok(kinds.indexOf('bend') < kinds.indexOf('on'));
        assert.equal((events.find(e => e.kind === 'on') as { p: number }).p, 60);
        assert.ok(!toEvents([note(0, 1, 60.001)]).some(e => e.kind === 'bend'), 'dust is no quarter tone');
        assert.equal((toEvents([note(0, 1, 60.999)]).find(e => e.kind === 'on') as { p: number }).p, 61);
    });

    it('clamps velocity to 1..127 and pitch to the keyboard', () => {
        const [on] = toEvents([note(0, 1, 200, { V: 0 })]).filter(e => e.kind === 'on') as { p: number; v: number }[];
        assert.equal(on.p, 127);
        assert.equal(on.v, 1);
    });

    it('names the channels a stop must silence', () => {
        assert.deepEqual(channelsOf(toEvents([note(0, 1, 60, { C: 3 }), note(0, 1, 36, { C: 9 })])), [3, 9]);
    });
});

describe('the sustain pedal in the list (docs/pedal-playback-design.md)', () => {
    const pedal = (T: number, V: number, C = 0) => ({ T, D: 0, P: -1, V, S: -1, C, G: 0, I: 0, N: 0 });
    const note = (T: number, P: number, D = 1) => ({ T, D, P, V: 90, S: 10 + T, C: 0, G: 0, I: 0, N: 0 });

    it('is a controller, no note and no program', () => {
        assert.deepEqual(toEvents([pedal(0, 127)]), [{ t: 0, kind: 'pedal', c: 0, v: 127 }]);
    });
    it('lifts before the old note ends and presses before the new one starts', () => {
        const at1 = toEvents([note(0, 48), note(1, 53), pedal(1, 127), pedal(1, 0)]).filter(e => e.t === 1);
        assert.deepEqual(at1.map(e => e.kind === 'pedal' ? `pedal${e.v}` : e.kind), ['pedal0', 'off', 'pedal127', 'on']);
    });
    it('makes the piece no longer', () => {
        assert.equal(endOf([note(0, 48), pedal(5, 0)]), 1);
    });
    it('held across a seek, goes down at the offset; lifted before it, does not', () => {
        const list = [pedal(0, 127), note(0, 48), pedal(1, 0), pedal(1, 127), note(1, 53), pedal(2, 0), note(2, 55)];
        const mid = fromOffset(list, 1.5);
        assert.deepEqual(mid[0], { ...pedal(0, 127), T: 1.5 });
        assert.deepEqual(mid.slice(1).map(n => n.T), [2, 2]);
        assert.ok(!fromOffset(list, 2.5).some(n => n.P < 0));
    });
    it('goes with the time under the practice tempo, and with a muted part', () => {
        const slower = practiceNotes([pedal(2, 127)], null, null, { speed: 0.5, muted: [], click: false });
        assert.equal(slower[0].T, 4);
        assert.equal(practiceNotes([pedal(2, 127)], ['lh'], null, { speed: 1, muted: ['lh'], click: false }).length, 0);
    });
    it('a stretch starts with the pedal held into it, and lifts one held out of it', () => {
        const list = [pedal(0, 127), note(0, 48), note(1, 53), note(2, 55), note(3, 57)];
        const { notes, length } = playSpanWindow(list, 11, 12, false);
        assert.equal(length, 2);
        assert.deepEqual(notes.filter(n => n.P < 0).map(n => [n.T, n.V]), [[0, 127], [2, 0]]);
    });
    it('...and so when the repeats in it are closed up', () => {
        const list = [pedal(0, 127), note(0, 48), note(1, 53)];
        const { notes } = playSpanWindow(list, null, null, true);
        assert.deepEqual(notes.filter(n => n.P < 0).map(n => [n.T, n.V]), [[0, 127], [2, 0]]);
        // Held into a stretch that starts later: its copy at the start is kept too.
        const later = playSpanWindow([pedal(0, 127), note(0, 48), note(1, 53), note(2, 55), note(3, 57)], 11, 12, true);
        assert.deepEqual(later.notes.filter(n => n.P < 0).map(n => [n.T, n.V]), [[0, 127], [2, 0]]);
    });
    it('a count-in brings the pedal held at its start', () => {
        const beats = [{ T: 0, A: true }, { T: 1, A: false }, { T: 2, A: true }, { T: 3, A: false }, { T: 4, A: true }];
        const counted = countIn([pedal(0, 127), note(0, 48), note(2, 53)], 2, 0, beats)!;
        assert.ok(counted.notes.some(n => n.P < 0 && n.V === 127 && n.T === counted.lead));
    });
    it('the browser half sends it, and a stop lifts it', () => {
        const src = readFileSync(join(__dirname, '..', '..', 'src', 'webview', 'previewSynth.ts'), 'utf8');
        assert.match(src, /case 'pedal': this\.synth\.controllerChange\(e\.c, SUSTAIN, e\.v, at\)/);
        assert.match(src, /this\.synth\.controllerChange\(c, SUSTAIN, 0, quietAt\)/);
        const page = extensionSource();
        assert.match(page, /window\.LysSynth\.fromOffset\(notes, offset\)/);
        // The plain tones are one text for the preview and the candidate panel (plainTones.ts).
        assert.match(readFileSync(join(__dirname, '..', '..', 'src', 'plainTones.ts'), 'utf8'), /if \(n\.P < 0\) \{ continue; \}/);
    });
});

describe('the channel and the program of a note', () => {
    it('are the server\'s, else the drum channel for the drum family, else the family\'s voice', () => {
        assert.equal(channelOf({ C: 4 }), 4);
        assert.equal(channelOf({ I: 9 }), DRUM_CHANNEL);
        assert.equal(channelOf({ I: 3 }), 0);
        assert.equal(programOf(40, 3), 40);
        assert.equal(programOf(-1, 3), FAMILY_PROGRAM[3]);
        assert.equal(programOf(undefined, undefined), 0);
        assert.equal(FAMILY_PROGRAM.length, 10);
    });
});

describe('the lookahead', () => {
    it('hands out the events up to the horizon, each once, in order', () => {
        const look = new Lookahead(toEvents([note(0, 1, 60), note(1, 1, 62), note(2, 1, 64)]));
        const first = look.take(0.25);
        assert.deepEqual(first.map(e => e.kind), ['program', 'on']);
        assert.deepEqual(look.take(0.25), []);
        assert.deepEqual(look.take(1.1).map(e => [e.t, e.kind]), [[1, 'off'], [1, 'on']]);
        assert.equal(look.handedOutUntil, 1);
        assert.ok(!look.done);
        look.take(10);
        assert.ok(look.done);
    });
});

// Owner's request 2026-11-11: a voice that is ready while the piece plays comes in, its
// instrument giving way there — at the next note it sings (the first build waited for a rest,
// and in the owner's song the voice came in bars later than expected).
describe('a voice that comes in while its part plays', () => {
    it('may enter at each note it sings, with the silence before it as its room', () => {
        // Two notes joined, a rest of half a second, a note, another joined, a long rest, a note.
        const sung = [{ T: 0, D: 1 }, { T: 1, D: 1 }, { T: 2.5, D: 0.5 }, { T: 3, D: 1 }, { T: 6, D: 1 }];
        assert.deepEqual(voiceEntries(sung).map(e => [e.at, e.room]), [[0, 0], [1, 0], [2.5, 0.5], [3, 0], [6, 2]]);
        assert.deepEqual(voiceEntries([]), []);
        // A first note that is not at the score's 0 has the silence before it.
        assert.deepEqual(voiceEntries([{ T: 4, D: 1 }]), [{ at: 4, room: 4 }]);
        // Given out of order, and a note held under the others: its end is what the silence is counted from.
        assert.deepEqual(voiceEntries([{ T: 3, D: 1 }, { T: 0, D: 2.5 }, { T: 1, D: 0.5 }]).map(e => [e.at, e.room]), [[0, 0], [1, 0], [3, 0.5]]);
    });
    it('starts before the beat: the rest up to the lead, a consonant\'s worth inside a phrase', () => {
        // After a long rest: the whole lead, where the first consonant is.
        assert.equal(voiceEntryEarly({ at: 6, room: 2 }, 0.3, 3), 0.3);
        // After a short one: what it gives.
        assert.equal(voiceEntryEarly({ at: 6, room: 0.2 }, 0.3, 3), 0.2);
        // Inside a phrase: a consonant's worth, over the tail of the instrument's note before.
        assert.equal(voiceEntryEarly({ at: 6, room: 0 }, 0.3, 3), VOICE_ENTRY_EARLY_S);
        // Never sooner than a tenth of a second from now.
        assert.ok(Math.abs(voiceEntryEarly({ at: 6, room: 2 }, 0.3, 0.25) - 0.15) < 1e-9);
        assert.equal(voiceEntryEarly({ at: 6, room: 2 }, 0.3, 0.05), 0);
    });
    it('takes the first entry there is time for, past what the synth already holds', () => {
        const entries = [{ at: 2.5, room: 0.5 }, { at: 6, room: 2 }, { at: 9, room: 1 }];
        assert.equal(nextVoiceEntry(entries, 0, 1, 1.2)?.at, 2.5);
        // Too close to bring a voice in: the one after.
        assert.equal(nextVoiceEntry(entries, 0, 2.5 - VOICE_ENTRY_NOTICE_S + 0.01, 2.4)?.at, 6);
        // The synth already has the strikes up to 6 (a hidden page looks further ahead): the one after.
        assert.equal(nextVoiceEntry(entries, 0, 1, 6)?.at, 9);
        // A Play from 2 s into the score: the list's time is the score's less 2.
        assert.equal(nextVoiceEntry(entries, 2, 0.2, 0.4)?.at, 6);
        assert.equal(nextVoiceEntry(entries, 2, 0, 0.05)?.at, 2.5);
        // No sung note left: the instrument plays to the end.
        assert.equal(nextVoiceEntry(entries, 0, 9, 9), undefined);
    });
    it('leaves the part\'s later strikes out, and no one else\'s', () => {
        const melody = [note(0, 1, 60, { C: 0, N: 0 }), note(2, 1, 62, { C: 0, N: 0 }), note(3, 1, 64, { C: 0, N: 0 })];
        const bass = [note(0, 4, 36, { C: 1, N: 1 }), note(2, 1, 62, { C: 1, N: 1 })];   // the melody's D at 2, on its own channel
        const silent = new Set(strikeKeys(melody.filter(n => n.T >= 2)));
        const struck = toEvents([...melody, ...bass]).filter(e => e.kind === 'on' && !silent.has(strikeKey(e)));
        assert.deepEqual(struck.map(e => e.kind === 'on' ? [e.t, e.c, e.p] : []), [[0, 0, 60], [0, 1, 36], [2, 1, 62]]);
        // From an offset the times are the played list's, as the player's events are.
        assert.deepEqual(strikeKeys([melody[1]], 1.5), [strikeKey({ c: 0, p: 62, t: 0.5 })]);
        // The player asks before each strike, and says how far the synth already holds.
        const src = readFileSync(join(__dirname, '..', '..', 'src', 'webview', 'previewSynth.ts'), 'utf8');
        assert.match(src, /if \(e\.kind === 'on' && this\.silent\.has\(strikeKey\(e\)\)\) \{ continue; \}/);
        assert.match(src, /get handedOutUntil\(\): number \{ return this\.look\.handedOutUntil; \}/);
        assert.match(src, /for \(const key of strikeKeys\(this\.lines \? onLines\(notes, this\.lines\) : notes, this\.offset\)\) \{ this\.silent\.add\(key\); \}/);
    });
});

describe('the follow-along cursor', () => {
    const notes = [
        { t: 0, d: 2, s: 5, o: 0 },     // a half note
        { t: 0, d: 1, s: 9, o: 0 },     // an eighth under it…
        { t: 1, d: 1, s: 12, o: 0 },    // …then another
        { t: 1, d: 1, s: 12, o: 0 },    // the same printed note, played twice (a repeat)
        { t: 3, d: 1, s: -1, o: 0 },    // nothing printed: never lit
    ];

    it('lights what sounds, newest first, one entry per printed note', () => {
        const cursor = new SoundingCursor(notes);
        const a = cursor.at(0.5);
        assert.deepEqual(a.sounding.map(x => x.pos), [5, 9]);
        assert.ok(a.changed && a.hadNew);
        const b = cursor.at(0.7);
        assert.ok(!b.changed && !b.hadNew);
        const c = cursor.at(1.5);
        assert.deepEqual(c.sounding.map(x => x.pos), [12, 5]);   // the half still lit under the new eighth
        assert.ok(c.changed && c.hadNew);
        const d = cursor.at(2.5);
        assert.deepEqual(d.sounding, []);
        assert.ok(d.changed && !d.hadNew);
        assert.deepEqual(cursor.at(3.5).sounding, []);
    });

    it('reports a change with nothing new when a note merely ends', () => {
        const cursor = new SoundingCursor([{ t: 0, d: 1, s: 1, o: 0 }, { t: 0, d: 2, s: 2, o: 0 }]);
        cursor.at(0.5);
        const r = cursor.at(1.5);
        assert.ok(r.changed);
        assert.ok(!r.hadNew);
        assert.deepEqual(r.sounding.map(x => x.pos), [2]);
    });
});

// A `%` bar lights its mark for the whole bar (owner's request 2026-11-16): the server sends a
// light (L) with the bar's time; nothing sounds it, and a seek inside the bar keeps the rest lit.
describe('a light for a % bar', () => {
    const light = note(2, 2, 0, { V: 0, S: 52, L: true });
    const notes = [note(0, 0.5, 60), light, note(2, 0.5, 60, { S: 52 })];

    it('sounds nothing', () => {
        const ons = toEvents(notes, 0).filter(e => e.kind === 'on');
        assert.equal(ons.length, 2);
    });

    it('stays lit for the rest of its bar after a seek inside it', () => {
        const from = fromOffset(notes, 3);
        assert.deepEqual(from.map(n => [n.T, n.D, n.S, !!n.L]), [[3, 1, 52, true]]);
        assert.deepEqual(fromOffset(notes, 4.5), []);
    });
});

// The A-B repeat (docs/ab-repeat-design.md; owner's decision 2026-11-17): the printed bars A to B,
// where they first play, as printed — a repeat inside them is not taken, its time closed up.
describe('the A-B repeat\'s bars', () => {
    // `|: bar0 | bar1 | bar2 | bar3 :| bar4 | bar5 |`, a bar a second: played 0 1 2 3 0 1 2 3 4 5.
    const played = [0, 1, 2, 3, 0, 1, 2, 3, 4, 5];
    const notes = played.map((m, t) => note(t, 1, 60 + m, { S: 100 + m, O: 0, M: m, N: 0 }));
    const bars = played.map((_, t) => t).concat([played.length]);

    it('plays the printed bars once through, the repeat\'s second time and its jump back left out', () => {
        const w = playBarsWindow(notes, 2, 4, true, bars);
        assert.deepEqual(w.notes.map(n => [n.M, n.T]), [[2, 0], [3, 1], [4, 2]]);
        assert.equal(w.length, 3);
    });

    it('takes a single bar, and the bars inside the repeat', () => {
        assert.deepEqual(playBarsWindow(notes, 1, 1, true, bars).notes.map(n => [n.M, n.T]), [[1, 0]]);
        const w = playBarsWindow(notes, 0, 3, true, bars);
        assert.deepEqual(w.notes.map(n => n.M), [0, 1, 2, 3]);
        assert.equal(w.length, 4);
    });

    it('is empty for bars that do not sound', () => {
        assert.deepEqual(playBarsWindow(notes, 7, 9, true, bars).notes, []);
    });

    // Owner's report 2026-11-17 (ずんだもんとめたん, A-B over bars 5-6 with Repeat on, the voice sang on past
    // B): bar 5 begins Verse1, and the light of the form's section name (E) lasts the section's eight
    // bars — the stretch, the loop's round and the voice's pieces ran to the section's end. A light
    // counts by where it begins, and lasts no longer than the stretch.
    it('is not made longer by a light that lasts past it (a form section\'s name)', () => {
        const section = { ...note(8, 6, 0, { S: 900, O: 0, M: 4, N: -1 }), E: 1 } as typeof notes[number];
        for (const once of [true, false]) {
            const w = playBarsWindow([...notes, section], 4, 5, once, bars);
            assert.equal(w.length, 2, 'two bars, once ' + once);
            assert.deepEqual(w.pieces, [[8, 10]]);
            const light = w.notes.find(n => n.E);
            assert.ok(light, 'the light is in the stretch');
            assert.deepEqual([light!.T, light!.D], [0, 2], 'cut at the stretch\'s end');
        }
    });

    it('keeps a bar of rests at its end (a rest\'s light begins it)', () => {
        const rest = { ...note(9, 1, 0, { S: 950, O: 0, M: 5, N: 0 }), E: 1 } as typeof notes[number];
        const only = notes.filter(n => n.M !== 5).concat([rest]);
        const w = playBarsWindow(only, 4, 5, true, bars);
        assert.equal(w.length, 2);
    });

    // Owner's report 2026-11-17 (My Life, A-B over bars 5-8): `d,8 d' d, d' d, d' d, d' | % | % | % |`
    // — a `%` bar's notes all carry the mark's place (S, O), each the written note it plays (Q).
    it('sounds every note of a `%` bar, not each pitch\'s first only', () => {
        const written = [0, 1, 2, 3, 4, 5, 6, 7].map(i => note(i * 0.25, 0.25, i % 2 ? 50 : 38, { S: 200 + i * 4, O: 0, M: 4, N: 0 }));
        const percent = (m: number, mark: number) => written.map((n, i) => ({ ...n, T: (m - 4) * 2 + i * 0.25, S: mark, O: 0, M: m, Q: 200 + i * 4 }));
        const all = [...written, ...percent(5, 300), ...percent(6, 310), ...percent(7, 320)];
        const w = playBarsWindow(all, 4, 7, true, [0, 2, 4, 6, 8]);
        assert.equal(w.notes.length, 32);
        assert.deepEqual([4, 5, 6, 7].map(m => w.notes.filter(n => n.M === m).length), [8, 8, 8, 8]);
        assert.equal(w.length, 8);
    });
});

// An edit while it plays (owner's decision 2026-11-27): only instruments changed — retuned, nothing
// struck again; nothing that sounds changed — nothing done; anything else — played on from here.
describe('An edit heard while it plays', () => {
    const piano = (t: number, n: number, extra: Partial<PlaybackNote> = {}) => note(t, 0.5, 60 + t, { N: n, G: 0, I: 0, C: n, ...extra });
    const before = [piano(0, 0), piano(0, 1, { G: 32, I: 4 }), piano(1, 0), piano(1, 1, { G: 32, I: 4 })];

    it('sees a midiInstrument changed — the positions moved by the longer word — as instruments alone', () => {
        // (the edit made the text 6 characters longer before every note: S and O moved)
        const after = before.map(n => ({ ...n, S: n.S + 6, ...(n.N === 0 ? { G: 40, I: 5 } : {}) }));
        const sounds = instrumentsOnly(before, after);
        assert.ok(sounds);
        assert.deepEqual([...sounds], [[0, { G: 40, I: 5 }]]);
        assert.deepEqual(withTrackSounds(before, sounds).map(n => [n.N, n.G, n.I]), [[0, 40, 5], [1, 32, 4], [0, 40, 5], [1, 32, 4]]);
    });

    it('sees nothing that sounds changed (a comment written) as an empty answer', () => {
        assert.equal(instrumentsOnly(before, before.map(n => ({ ...n, S: n.S + 12, O: 3 })))?.size, 0);
    });

    it('plays on from here for anything else: a pitch, a time, a strength, a channel, a note more or less', () => {
        const changed = (f: (n: PlaybackNote) => PlaybackNote) => instrumentsOnly(before, before.map((n, i) => i === 2 ? f(n) : n));
        assert.equal(changed(n => ({ ...n, P: n.P + 1 })), null);
        assert.equal(changed(n => ({ ...n, T: n.T + 0.25 })), null);
        assert.equal(changed(n => ({ ...n, V: 40 })), null);
        assert.equal(changed(n => ({ ...n, C: 5, G: 40 })), null);    // (the server put the new sound on another channel)
        assert.equal(instrumentsOnly(before, before.slice(1)), null);
    });

    it('plays on from here when a track sounds two instruments after the edit (an instrument change in the music)', () => {
        const after = before.map((n, i) => i === 2 ? { ...n, G: 72, I: 7 } : n);   // (track 0: piano, then a clarinet)
        assert.equal(instrumentsOnly(before, after), null);
    });

    it('retunes in the player, and the page plays on from here otherwise', () => {
        const synth = readFileSync(join(__dirname, '..', '..', 'src', 'webview', 'previewSynth.ts'), 'utf8');
        const retune = /retune\(sounds: ReadonlyMap<number, TrackSound>\): void \{([^]*?)\n {4}\}/.exec(synth)?.[1] ?? '';
        assert.match(retune, /look\.take\(this\.look\.handedOutUntil\)/);       // (on from what the synth has)
        assert.match(retune, /this\.synth\.programChange\(c, g, at\)/);         // (each channel its sound now)
        assert.doesNotMatch(retune, /stopAll|noteOff|noteOn/);                  // (nothing cut, nothing struck)
        const page = extensionSource();
        const live = /function liveRefresh\(message\) \{([^]*?)\n {8}\}/.exec(page)?.[1] ?? '';
        assert.match(live, /sfPlayer\.retune\(sounds\)/);
        assert.match(live, /resumeHere\(\);\s*$/);
        assert.match(page, /if \(playClock && playingNow\(\) && !midiPlaying && !relaying\) \{\s*pendingLiveRefresh = true;\s*followHeld = performance\.now\(\) \+ 2000;\s*requestPlay\(\);/);
    });

    // Owner's report the same day: a midiInstrument rewritten (above every note) and the view jumped
    // away and back — the follow-along looked the notes up at their old places.
    it('moves what plays to the edit\'s new places and follows it there, its place kept, held while the notes come', () => {
        const page = extensionSource();
        const live = /function liveRefresh\(message\) \{([^]*?)\n {8}\}/.exec(page)?.[1] ?? '';
        assert.match(live, /^\s*followHeld = false;/);
        assert.match(live, /moved\.set\(b\.S, a\.S\)/);
        assert.match(live, /if \(playingNotes\) playingNotes = renew\(playingNotes\);\s*if \(loopList\) loopList = renew\(loopList\);/);
        assert.match(live, /followAlong\(playingNotes, playOffset, playClock, true\)/);
        const follow = /function followAlong\(notes, offset, elapsed, keepPlace, goesOn\) \{([^]*?)\n {8}\}/.exec(page)?.[1] ?? '';
        // (keeping its place: the old tick stopped, nothing of the view's state reset — nor when the
        // same playback goes on from the moment now sounding, goesOn: a part soloed, Ripresa's report 2026-12-27)
        assert.match(follow, /if \(playheadTimer\) \{ clearInterval\(playheadTimer\); playheadTimer = null; \}\s*if \(!keepPlace\) \{\s*if \(!relay\) follow\.start\(\);\s*if \(!goesOn \|\| relay\) \{\s*followSystemDocTop = null;/);
        // …which practiceChanged says of a start from the moment now sounding, and startPlayback carries through its waits.
        const changed = /function practiceChanged\(oldSpeed\) \{([^]*?)\n {8}\}/.exec(page)?.[1] ?? '';
        assert.match(changed, /followGoesOn = true;\s*if \(lastSpan === undefined\)/);
        assert.match(changed, /followGoesOn = inside;/);
        assert.match(page, /const goesOn = followGoesOn;\s*followGoesOn = false;/);
        assert.match(page, /followGoesOn = goesOn;\s*startPlayback\(notes, offset, tones, here, countFix, origin, span\);/);
        assert.match(follow, /const tick = \(\) => \{\s*if \(followHeld && performance\.now\(\) < followHeld\) return;/);
    });
});
