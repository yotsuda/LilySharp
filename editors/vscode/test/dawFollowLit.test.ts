import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

const page = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');

// Following the DAW, the parts this page's mixer turns off light nowhere, as when the page plays
// itself (owner's decision 2026-11-29): one rule for which notes light.
describe('the notes the DAW\'s place lights', () => {
    it('are the page\'s own list: the parts turned off kept, marked Z, at the score\'s pace', () => {
        assert.match(page, /function dawNotes\(\) \{[\s\S]*?practiceNotes\(rawNotes, rawParts, rawBeats, Object\.assign\(\{\}, eff\(\), \{ speed: 1, click: false, mix: rawMix \}\), rawExtra, true, false\)/);
        assert.doesNotMatch(page, /followAlong\(rawNotes, 0, dawClock/);
    });
    it('change at once when a part is turned on or off', () => {
        assert.match(page, /function postPracticeState\(\) \{[\s\S]{0,900}if \(dawFollow && rawNotes\) followAlong\(dawNotes\(\), 0, dawClock, true\);/);
    });
    it('start at the DAW\'s first word with the notes in hand, the ones asked for taking their place', () => {
        // (owner's report 2026-11-29: Cubase from the start, a sung score — the first bar went unlit while the
        // follow waited for the notes it asked for)
        assert.match(page, /if \(!dawFollow\) \{[\s\S]{0,700}if \(rawNotes && rawBeats && rawBeats\.length >= 2 && typeof rawBeats\[0\]\.Q === 'number'\) dawFollowStart\(\);\s*pendingDawFollow = true;\s*requestPlay\(\);/);
    });
    it('are lit by a worker\'s tick too, which a busy extension host or a page behind another window does not stop', () => {
        assert.match(page, /playheadTimer = setInterval\(tick, 50\);\s*workerTicks\(true\);/);
        assert.match(page, /followTick = null;\s*workerTicks\(false\);/);
        assert.match(page, /tickWorker\.onmessage = \(\) => \{ if \(followTick\) followTick\(\); \};/);
        assert.match(page, /var tickWorker = null;/);
    });
    it('do not run past a DAW loop\'s end before the turn is told', () => {
        // (owner's report 2026-11-29: bars 3-4 looped in Cubase, bar 5's first note flashed at each turn)
        const m = /function dawQNow\(\) \{[\s\S]*?\n        \}/.exec(page);
        assert.ok(m, 'dawQNow');
        const run = (follow: object, now: number) => new Function('dawFollow', 'performance', `${m![0]}; return dawQNow();`)(follow, { now: () => now });
        // 112 bpm: 1.8667 quarters a second; told 15.9 at 0 ms, the loop 8 to 16.
        const follow = { q: 15.9, at: 0, qps: 112 / 60, told: 15.9, cycle: [8, 16] };
        assert.ok(Math.abs(run(follow, 30) - (15.9 + 0.03 * 112 / 60)) < 1e-9);
        assert.ok(run(follow, 200) < 16, 'held at the end');
        assert.ok(run({ ...follow, cycle: null }, 200) > 16, 'no loop: on past it');
        assert.match(page, /dawFollow\.cycle = cycle; dawFollow\.told = message\.q;/);
        // Turned, not yet heard (the lead): held at A, not the bar before it (owner's report 2026-11-30: the note before A
        // flashed at each turn).
        const turned = { q: 8.1, at: 200, qps: 4, told: 8.1, cycle: [8, 16] };
        assert.equal(run(turned, 100), 8, 'q 7.7 held at A');
        assert.ok(Math.abs(run(turned, 250) - 8.3) < 1e-9);
    });
    it('leave no timer of a walk before running on: a loop\'s turn walks again with no stop between', () => {
        // (owner's report 2026-11-29: each turn left a timer whose cursor stood at the old place, taking the ticks'
        // turn; the notes lit later and later)
        assert.match(page, /function followAlong\(notes, offset, elapsed, keepPlace, goesOn\) \{[\s\S]{0,900}if \(playheadTimer\) \{ clearInterval\(playheadTimer\); playheadTimer = null; \}\s*if \(!keepPlace\) \{/);
    });
    it('light the editor again from the edited text when its notes come, the DAW playing on', () => {
        assert.match(page, /dawFollow\.beats = beats;[\s\S]{0,500}if \(sourceLit\) \{ sourceLit = false; vscode\.postMessage\(\{ type: 'soundingSource', positions: \[\], ended: true \}\); \}\s*followAlong\(dawNotes\(\), 0, dawClock, true\);/);
    });
    it('ask the DAW that plays the file to play from the A flag\'s bar, and to stop, sounding nothing here', () => {
        // (owner's request 2026-11-29: the preview's Play plays the DAW)
        assert.match(page, /document\.getElementById\('playBtn'\)\.addEventListener\('click', \(\) => \{\s*if \(dawPlayerName\) \{ paused = null; stoppedAt = null; clearShownBar\(\); showAFlag\(\); dawPlayFromA\(\); return; \}/);
        assert.match(page, /const seconds = paused \? paused\.seconds : playClock \? playbackScoreSeconds\(\) : null;\s*if \(dawPlayerName\) \{ vscode\.postMessage\(\{ type: 'dawStop' \}\); dawHeldHere\(\); \}/);
        // (paused or stopped from here: the follow ends at once, the DAW's words still playing let go a moment)
        assert.match(page, /function dawHeldHere\(\) \{ dawHoldUntil = performance\.now\(\) \+ DAW_HOLD_MS; dawFollowEnd\(\); \}/);
        assert.match(page, /if \(performance\.now\(\) < dawHoldUntil\) return;/);
        assert.match(page, /const tA = barStartIn\(rawNotes, rawBeats, Math\.max\(0, abFrom\)\);\s*const q = qOfSeconds\(rawBeats, tA\);/);
        // As the page plays itself: A-B, A to the start of the bar after B, once or round with the loop button in; the loop
        // button alone, the whole piece round; else on to the end (owner's decisions 2026-11-29).
        assert.match(page, /if \(abOn\) \{\s*tTo = barStartIn\(rawNotes, rawBeats, abTo \+ 1\);\s*if \(!\(tTo > tA\)\) tTo = pieceEnd;\s*\} else if \(loopOn\) tTo = pieceEnd;/);
        assert.match(page, /return \{ q: Math\.max\(0, Math\.round\(q \* 1e6\) \/ 1e6\), to, repeat: to !== null && loopOn \};/);
        assert.match(page, /const r = dawRange\(\);\s*vscode\.postMessage\(\{ type: 'dawPlay', q: r\.q, to: r\.to, repeat: r\.repeat \}\);/);
        assert.match(page, /if \(pendingDawPlay\) \{ pendingDawPlay = false; setPlayUi\(false\); dawPlayFromA\(false\); break; \}/);
        // The quarter at a second, secondsOfQ's way back: 112 bpm to q 16, then 109.
        const m = /function qOfSeconds\(beats, t\) \{[\s\S]*?\n        \}/.exec(page);
        const qOf = new Function(`${m![0]}; return qOfSeconds;`)();
        const beats = [{ T: 0, Q: 0 }, { T: 16 * 60 / 112, Q: 16 }, { T: 16 * 60 / 112 + 4 * 60 / 109, Q: 20 }];
        assert.ok(Math.abs(qOf(beats, 8.571428) - 16) < 1e-5);
        assert.ok(Math.abs(qOf(beats, 8.571428 + 60 / 109) - 17) < 1e-5);
    });
    it('make Stop live while the DAW that plays the file plays, and Pause stop it', () => {
        // (owner's report 2026-11-29: REAPER started from Play, Stop stayed grey)
        assert.match(page, /vscode\.postMessage\(\{ type: 'playState', playing: true \}\);[\s\S]{0,300}if \(dawPlayerName\) \{ if \(paused && paused\.daw\) paused = null; setPlayUi\(true\); \}/);
        // (Pause pauses the DAW there, and pressed again goes on — owner's report 2026-11-29: it stopped it)
        assert.match(page, /getElementById\('pauseBtn'\)\.addEventListener\('click', \(\) => \{[\s\S]{0,300}if \(dawPlayerName && paused && paused\.daw\) \{ paused = null; vscode\.postMessage\(\{ type: 'dawPause' \}\); return; \}\s*if \(dawPlayerName && dawFollow\) \{ vscode\.postMessage\(\{ type: 'dawPause' \}\); paused = \{ daw: true \}; dawHeldHere\(\); setPlayUi\(false\); return; \}/);
    });
    it('say in the mixer, while a DAW plays the file for Play, that its mixer sets what is heard', () => {
        // (owner's decision 2026-11-29: the faders kept — they set the exports and the score's mix — and said so)
        assert.match(page, /<div id="dawMixNote" class="mnote" hidden><\/div>/);
        assert.match(page, /note\.hidden = !dawPlayerName; note\.textContent = !dawPlayerName \? ''[\s\S]{0,200}?: "Playing in " \+ dawPlayerName \+ ": its mixer sets what you hear\. These faders set the exports \(WAV, MP3, MP4\) and the score's mix\."/);
    });
    it('tell the DAW playing the file where it now stops or turns when the loop button is turned', () => {
        // (owner's report 2026-11-29: Repeat turned off while REAPER looped A-B, it went on looping)
        assert.match(page, /loopBtn\.addEventListener\('click', \(\) => \{\s*loopOn = !loopOn;[\s\S]{0,1200}if \(dawPlayerName && dawFollow && rawNotes[^\n]*\{\s*const r = dawRange\(\);\s*vscode\.postMessage\(\{ type: 'dawLoop', q: r\.q, to: r\.to, repeat: r\.repeat \}\);/);
        const ext = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8');
        assert.match(ext, /if \(message\.type === 'dawLoop'\) \{[\s\S]{0,300}player\.loop\(Math\.max\(0, message\.q\)/);
    });
    it('tell the DAW playing the file the new bars when a flag moves, playing nothing here', () => {
        // (owner's report 2026-11-29: B moved while REAPER looped, the page played too and the sound came twice)
        assert.match(page, /function replayIfPlaying\(\) \{\s*if \(!playingNow\(\)\) return;\s*if \(resumeHere\(\)\) return;[\s\S]{0,500}if \(dawPlayerName && dawFollow\) \{[\s\S]{0,500}vscode\.postMessage\(\{ type: inside \? 'dawLoop' : 'dawPlay', q: r\.q, to: r\.to, repeat: r\.repeat \}\);\s*\}\s*return;\s*\}\s*stopPlayback\(\);/);
    });
});
