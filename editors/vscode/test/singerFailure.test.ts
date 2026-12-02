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
import { Said, SungVoiceDto, VoiceProblems, engineFailureProblem, engineProblem, failurePlace, silentSyllableProblems, silentSyllables, silentSyllablesNotice, singerFailureCause, singerFailureText, unsungSyllable, unsungSyllableNotice, unsungSyllableProblem, unsingableProblem, voiceWho, wordsProblems } from '../src/singerCore';

// Owner, 2026-11-13 (kaze.lys): the engine failed on the alto - NEUTRINO's "Failed to load phrase
// data" - and the editor showed its words for eight seconds in the status bar, naming no line of
// the file and no cause. The failure is a warning on the voice's `singer` line in the Problems
// panel: which line, what happened in plain words, where to look, the engine's own words last.
// Core's Audio.SingerFailure says the same causes for `lysc wav --singer`.

const TEXT = [
    'part alt "Alto" { instrument alto  lyrics aw }',
    '',
    '   singer female "neutrino/REINA"   on alt   // the alto',
    'section Verse3 {',
    "  alt { a'8 a' a' a'4 a'8 | fis'2. | }",
    '  lyrics aw { ど い た だ ろ~う | か | }',
    '}',
].join('\n');
const singerStart = TEXT.indexOf('singer');
const singerEnd = TEXT.indexOf('   // the alto');
const firstNote = TEXT.indexOf("a'8");
const strange = TEXT.indexOf("a'4");
const alto: SungVoiceDto = {
    Part: 'alt', Language: 'ja', Singer: 'neutrino/REINA', Gender: 'female', SingerStart: singerStart, SingerEnd: singerEnd,
    Notes: [{ T: 0, D: 1, P: 69, L: 'ど', S: firstNote }],
};

// What Cantoria says, as data (Lily#'s request 3, 2026-11-30): a kind, the notes by their place in the score sent, the sentence.
const PHRASE: Said = { kind: 'phrase-failed', engine: 'neutrino', message: 'Failed to load phrase data' };
const say = (message: string): Said => ({ kind: '', message });

describe('what is said when the engine fails on a voice', () => {
    it('names the singer line, the cause in plain words, and the engine\'s own message last', () => {
        const problem = engineFailureProblem(alto, PHRASE, TEXT);
        assert.equal(problem.message,
            'alt (singer female "neutrino/REINA" on alt, line 3) is not sung: NEUTRINO could not make a phrase out of the notes it was given '
            + '(seen when a phrase begins on a held note with no syllable, or a syllable is not one it has a sound for). '
            + 'Its instrument plays instead. The engine said: Failed to load phrase data');
        assert.equal(TEXT.slice(problem.start, problem.end), 'singer female "neutrino/REINA"   on alt');
        assert.equal(problem.related, undefined);
    });

    it('says where to look first when the server found a syllable that is not kana', () => {
        const voice = { ...alto, Warnings: ['1 syllable(s) are not kana'], WarningAt: strange, WarningPlace: 'line 5 (section Verse3, bar 1)' };
        const problem = engineFailureProblem(voice, PHRASE, TEXT);
        assert.match(problem.message, /Its instrument plays instead\. Look first at line 5 \(section Verse3, bar 1\)\. The engine said: Failed to load phrase data$/);
        assert.equal(TEXT.slice(problem.related!.start, problem.related!.end), "a'4");
    });

    // Owner's report 2026-11-19 (Moon-on-the-River.lys): TIGER's dictionary spells 思 "s iz", its
    // pitch model has no "iz", and the warning was `the phoneme "iz" is not in …phonemes.txt`.
    // Cantoria names the syllable's note; the editor points at it.
    const NO_SOUND: Said = { kind: 'no-sound', notes: [3], phoneme: 'a',
        message: 'diffsinger/V has no sound for "だ" (note 3 at 1.5 s): its dictionary spells it "d a", and its pitch model has no phoneme "a" (C:\\v\\dspitch\\phonemes.txt). Write other words there, or take another voice' };
    const four: SungVoiceDto = { ...alto, Singer: 'diffsinger/V', Notes: [
        { T: 0, D: 0.5, P: 69, L: 'ど', S: firstNote }, { T: 0.5, D: 0.5, P: 69, L: 'い', S: firstNote + 4 },
        { T: 1, D: 0.5, P: 69, L: 'た', S: firstNote + 7 }, { T: 1.5, D: 1, P: 69, L: 'だ', S: strange },
    ] };

    it('says a syllable the voice has no sound for by the syllable, and points at its note', () => {
        const problem = engineFailureProblem(four, NO_SOUND, TEXT);
        assert.match(problem.message, /^alt \(singer female "neutrino\/REINA" on alt, line 3\) is not sung: the voice has no sound for the syllable "だ" \(its models were not taught a phoneme the syllable needs\): write other words there, or give the singer line another voice\. Its instrument plays instead\. Look first at line 5\. The engine said: diffsinger\/V has no sound for/);
        assert.equal(TEXT.slice(problem.related!.start, problem.related!.end), "a'4");
        assert.equal(problem.related!.message, 'the syllable "だ" stands under this note');
        assert.deepEqual(unsungSyllable(four, NO_SOUND), { syllable: 'だ', at: strange });
        assert.equal(failurePlace(four, NO_SOUND, TEXT), 'line 5');
    });

    it('warns on the note itself too, naming the voice and the two ways out', () => {
        const problem = unsungSyllableProblem(four, NO_SOUND, TEXT)!;
        assert.equal(TEXT.slice(problem.start, problem.end), "a'4");
        assert.equal(problem.message, 'diffsinger/V has no sound for the syllable "だ" under this note, so alt is not sung at all: write other words here, or give its singer line another voice.');
        // The notification stands away from the note: it says the line.
        assert.equal(unsungSyllableNotice(four, NO_SOUND, TEXT),
            'alt is not sung: diffsinger/V has no sound for the syllable "だ" (line 5). Write other words there, or give the singer line another voice.');
        assert.equal(unsungSyllableNotice(four, PHRASE, TEXT), undefined);
    });

    // Session 1375 (Cantoria's request 1): the file wrote the syllable's phonemes, `だ[/d.ax/]`, and
    // the voice has no "ax" - other words are not the remedy, its own symbols are.
    const NO_SYMBOL: Said = { kind: 'no-sound', notes: [3], phoneme: 'ax', written: 'd ax',
        message: 'diffsinger/V has no sound for "だ" (note 3 at 1.5 s): its phonemes are written "d ax", and its duration model has no phoneme "ax" (C:\\v\\dsdur\\phonemes.json)' };
    it('says a symbol of the written phonemes the voice lacks, by the symbol, on the note and in the notice', () => {
        const problem = engineFailureProblem(four, NO_SYMBOL, TEXT);
        assert.match(problem.message, /is not sung: the phonemes written on the syllable "だ" are not all the voice's own: it has no "ax" - write its own symbols in the \[\/…\/\] there, or give the singer line another voice\. Its instrument plays instead\. Look first at line 5\./);
        assert.equal(TEXT.slice(problem.related!.start, problem.related!.end), "a'4");
        assert.equal(unsungSyllableProblem(four, NO_SYMBOL, TEXT)!.message,
            'diffsinger/V has no "ax" among the phonemes written on the syllable "だ" under this note, so alt is not sung at all: write its own symbols here, or give its singer line another voice.');
        assert.equal(unsungSyllableNotice(four, NO_SYMBOL, TEXT),
            'alt is not sung: diffsinger/V has no "ax" among the phonemes written on the syllable "だ" (line 5). Write its own symbols there, or give the singer line another voice.');
    });

    it('points at no note the voice does not have, nor for another failure', () => {
        assert.equal(unsungSyllable(alto, NO_SOUND), undefined);                                   // the voice has one note
        assert.equal(unsungSyllableProblem(four, PHRASE, TEXT), undefined);
        assert.equal(failurePlace({ ...four, WarningPlace: 'line 9' }, PHRASE, TEXT), 'line 9');
        // The syllable is the voice's own note's, whatever the sentence says.
        assert.equal(singerFailureCause({ ...NO_SOUND, message: 'anything' }, four)?.includes('the syllable "だ"'), true);
    });

    // Owner's report 2026-11-19 (Moon-on-the-River.lys): TIGER's Chinese dictionary has no "an", 岸
    // was a silent note in a voice that sang, and nothing said so. Cantoria says it with the voice.
    const SILENT: Said = { kind: 'not-in-dictionary', notes: [1, 3, 9],
        message: 'diffsinger/V does not sing "い" (note 1 at 0.8 s), "だ" (note 3 at 1.8 s), "だ" (note 9 at 9 s): these syllables are not in its dictionary (dsdict-zh.yaml), and their notes are silent. Write other words there, or take another voice' };

    it('warns on every note the voice left silent, and says them with their lines', () => {
        const problems = silentSyllableProblems(four, SILENT, TEXT);
        assert.deepEqual(problems.map(p => TEXT.slice(p.start, p.end)), ["a'", "a'4"]);     // note 9 is not the voice's
        assert.equal(problems[0].message, 'diffsinger/V is silent on this note: the syllable "い" under it is not in the voice\'s dictionary. Write other words here, or give the singer line another voice.');
        assert.equal(silentSyllablesNotice(four, SILENT, TEXT),
            'alt: diffsinger/V is silent on "い" (line 5), "だ" (line 5): these syllables are not in the voice\'s dictionary. Write other words there, or give the singer line another voice.');
        assert.deepEqual(silentSyllables(four, SILENT).map(s => s.syllable), ['い', 'だ']);
    });

    it('takes no other kind for a silent note', () => {
        const setting: Said = { kind: 'unknown-setting', name: 'tension', message: 'diffsinger/V does not take the setting "tension"' };
        assert.deepEqual(silentSyllables(four, NO_SOUND), []);
        assert.deepEqual(silentSyllableProblems(four, setting, TEXT), []);
        assert.equal(silentSyllablesNotice(four, setting, TEXT), undefined);
    });

    it('shows a kind it does not know, and an error with no kind, as the engine said it', () => {
        assert.equal(singerFailureCause({ kind: 'failed', message: 'the acoustic model wants energy' }), undefined);
        assert.equal(singerFailureText('alt', say(' the acoustic model wants energy\n')),
            'alt is not sung; its instrument plays instead. The engine said: the acoustic model wants energy');
        assert.deepEqual(engineProblem(new Error('Error: NEUTRINO did not sing')), say('NEUTRINO did not sing'));
        // Cantoria's SingError: another extension's class, read by its field.
        const thrown = Object.assign(new Error(NO_SOUND.message), { problem: NO_SOUND });
        assert.equal(engineProblem(thrown), NO_SOUND);
    });

    it('knows the engine that did not start or took too long', () => {
        assert.equal(singerFailureCause({ kind: 'engine-not-started', engine: 'neutrino', message: 'neutrino_server.exe did not become ready within 60 s' }), "the engine's program did not start");
        assert.equal(singerFailureCause({ kind: 'engine-timeout', seconds: 120, message: 'the engine gave no answer in 120 s' }), 'the engine took too long and was given up');
    });

    it('stands on the voice\'s first note when no line of the file asks for the voice', () => {
        const bare = { ...alto, SingerStart: null, SingerEnd: null };
        assert.equal(voiceWho(bare, TEXT), 'alt');
        const problem = engineFailureProblem(bare, say('boom'), TEXT);
        assert.equal(TEXT.slice(problem.start, problem.end), "a'8");
        assert.equal(problem.message, 'alt is not sung; its instrument plays instead. The engine said: boom');
    });

    it('names a part\'s second voice by its key', () => {
        assert.equal(voiceWho({ ...alto, Key: 'alt#2' }, TEXT), 'alt#2 (singer female "neutrino/REINA" on alt, line 3)');
    });
});

describe('the words a voice will not sing', () => {
    it('are a warning on the note the first of them stands under', () => {
        const warning = '1 syllable(s) are not kana, which the Japanese voice needs: la — the first at line 5 (section Verse3, bar 1)';
        const [problem] = wordsProblems({ ...alto, Warnings: [warning], WarningAt: strange }, TEXT);
        assert.equal(problem.message, `alt: ${warning}`);
        assert.equal(TEXT.slice(problem.start, problem.end), "a'4");
        assert.deepEqual(wordsProblems({ ...alto, Warnings: [warning] }, TEXT), []);     // no place: the status bar's alone
        assert.deepEqual(wordsProblems(alto, TEXT), []);
    });
    it('leave out the notice of the words sung as kana (Orecchiante\'s request 29)', () => {
        const notice = 'sung as kana, as no reading is written: Ah → あぁ';
        const problems = wordsProblems({ ...alto, Warnings: ['1 syllable(s) are not kana and are not sung', notice], WarningAt: strange }, TEXT);
        assert.deepEqual(problems.map(p => p.message), ['alt: 1 syllable(s) are not kana and are not sung']);
    });
});

describe('the Problems panel\'s voices', () => {
    const failed = engineFailureProblem(alto, say('boom'), TEXT);
    it('keeps a failure until the voice is sung', () => {
        const problems = new VoiceProblems();
        assert.equal(problems.set('a.lys', 'engine', 'alt', [failed]), true);
        assert.deepEqual(problems.of('a.lys'), [failed]);
        assert.deepEqual(problems.of('b.lys'), []);
        assert.equal(problems.set('a.lys', 'engine', 'alt', []), true);      // sung
        assert.deepEqual(problems.of('a.lys'), []);
        assert.equal(problems.set('a.lys', 'engine', 'alt', []), false);     // nothing to take away: nothing to redraw
    });

    it('keeps the kinds apart, and drops a voice the score sings no more', () => {
        const problems = new VoiceProblems();
        const words = { start: 1, end: 2, message: 'alt: not kana' };
        problems.set('a.lys', 'engine', 'alt', [failed]);
        problems.set('a.lys', 'words', 'alt', [words]);
        problems.set('a.lys', 'engine', 'sop', [failed]);
        problems.set('a.lys', 'words', 'alt', []);
        assert.equal(problems.of('a.lys').length, 2);
        assert.equal(problems.keep('a.lys', ['sop']), true);
        assert.deepEqual(problems.of('a.lys'), [failed]);
        assert.equal(problems.keep('a.lys', ['sop']), false);
        problems.forget('a.lys');
        assert.deepEqual(problems.of('a.lys'), []);
    });
});
// Owner's decision 2026-12-02 (docs/lyrics-singer-design.md §8): a line with no `sings` sings the words the score shows — a
// Japanese voice given a score's English words cannot sing them, and Cantoria's plan says so before anything is sung. Said
// at the singer line, with the way out: a line of the score's own with a voice of the words' language.
describe('what is said when no voice installed can sing a line', () => {
    it('names the line, why, that the instrument plays, and a singer line in the score that shows the words', () => {
        const english: SungVoiceDto = { ...alto, Language: 'en' };
        const problem = unsingableProblem(english, 'neutrino/REINA does not sing en.', TEXT);
        assert.equal(problem.message,
            'alt (singer female "neutrino/REINA" on alt, line 3) is not sung: neutrino/REINA does not sing en — its part\'s instrument plays instead. '
            + 'Give the score that shows these words a singer line of its own with a voice that sings English '
            + '(inside its score { }: singer "…" on alt), or have this line sing other words (sings NAME).');
        assert.equal(TEXT.slice(problem.start, problem.end), 'singer female "neutrino/REINA"   on alt');
    });
});