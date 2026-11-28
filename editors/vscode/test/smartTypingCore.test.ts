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

// The smart typing rules, one keystroke at a time. Each case is a document
// with the caret as ‸, a key, and the document the extension leaves behind;
// the numbers are the rules at the top of src/smartTypingCore.ts, and the
// examples are that list's own. Run with `npm test` (node's test runner —
// nothing here needs VS Code, which is the point of smartTypingCore.ts).

import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import { composeFix, insertionPlan, multiCursorPlan, planFor, stayPut, surroundPlan } from '../src/smartTypingCore';
import { parseMulti, pressBackspace, pressDelete, show, showMulti, typeKey, typeKeyAtCarets, typeOverSelection } from './simulate';

/** Asserts that typing `key` at the caret of `before` leaves `after`. */
function typed(before: string, key: string, after: string, opts?: { autoClose?: boolean }) {
    assert.equal(show(typeKey(before, key, opts)), after, `${JSON.stringify(before)} + ${key}`);
}

describe('the editor side keeps the document\'s own whitespace', () => {
    it('a span that runs over lines is not indented again by the snippet', () => {
        const source = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'smartTyping.ts'), 'utf8');
        assert.match(source, /undoStopAfter: true, keepWhitespace: true \}\)/);
    });
});

describe('the core is editor-free', () => {
    it('never imports vscode — the property that lets it run here at all', () => {
        const source = fs.readFileSync(
            path.join(__dirname, '..', '..', 'src', 'smartTypingCore.ts'), 'utf8');
        assert.doesNotMatch(source, /from\s+'vscode'/);
        assert.doesNotMatch(source, /require\(\s*'vscode'\s*\)/);
    });
});

describe('chord brackets (rules 1–7)', () => {
    it('1. < before a note wraps that one note, caret inside', () => {
        typed('‸c4 d', '<', '<c‸>4 d');
        typed('‸cis,4 d', '<', '<cis,‸>4 d');
    });
    it('1. < in whitespace keeps the plain auto-closed pair', () => {
        typed('c4 ‸ d', '<', 'c4 <‸> d');
    });
    it('2. < doubled promotes the matching > to >>', () => {
        typed('‸<c e>4', '<', '<‸<c e>>4');
    });
    it('3. one < of a << deleted demotes the matching >>', () => {
        assert.equal(show(pressDelete('‸<<c e>>4')), '‸<c e>4');
        assert.equal(show(pressBackspace('<<‸c e>>4')), '<‸c e>4');
    });
    it('4. > doubled promotes the matching < to <<', () => {
        typed('<c e>‸4', '>', '<<c e>>‸4');
    });
    it('5. one > of a >> deleted demotes the matching <<', () => {
        assert.equal(show(pressDelete('<<c e>‸>4')), '<c e>‸4');
        assert.equal(show(pressBackspace('<<c e>>‸4')), '<c e>‸4');
    });
    it('6. an unresolved > ahead keeps a typed < bare', () => {
        typed('c4 ‸ e g>4', '<', 'c4 <‸ e g>4');   // the auto-closed > is dropped
        typed('‸e g>4', '<', '<‸e g>4');           // the wrap is suppressed
    });
    it('7. a lone > with nothing to close auto-opens', () => {
        typed('c‸ d', '>', '<c>‸ d');
        typed('c4 ‸d', '>', 'c4 <>‸d');
        typed('<c e‸', '>', '<c e>‸');            // closes the open <, adds nothing
    });
    it('deleting a lone bracket leaves its partner — that is how a range is redrawn', () => {
        assert.equal(show(pressDelete('‸<c e>4')), '‸c e>4');
        assert.equal(show(pressDelete('<c e‸>4')), '<c e‸4');
    });
});

describe('slurs (rules 8–13)', () => {
    it('8. ( after a note closes after the following note', () => {
        typed('c4‸ d e', '(', 'c4(‸ d) e');
        typed('c‸ d e', '(', 'c(‸ d) e');
        typed('c‸4 d', '(', 'c4(‸ d)');            // typed mid-note: the note is read whole
    });
    it('8. ( glued to the note ahead starts the slur on that note', () => {
        typed('c ‸d e', '(', 'c d(‸ e)');
    });
    it('8. ( on the note before an open slur extends it backwards', () => {
        typed('b‸ c4( d) e', '(', 'b(‸ c4 d) e');
    });
    it('9. an unresolved ) ahead keeps the ( bare', () => {
        typed('c4 d‸ e) f', '(', 'c4 d(‸ e) f');
    });
    it('10. no note ahead leaves the pair as typed', () => {
        typed('c4‸', '(', 'c4(‸)');
    });
    it('11. ) after a note opens after the note before', () => {
        typed('c4 d‸', ')', 'c4( d)‸');
        typed('c4 ‸d', ')', 'c4( d)‸');           // typed at the note's start: same slur
    });
    it('11. the note before may lie in the bar before — a slur crosses barlines', () => {
        typed('c4 | d‸', ')', 'c4( | d)‸');
        typed('c4 | time 3/4 | d‸', ')', 'c4( | time 3/4 | d)‸'); // an event-less bar between
        typed('c4 Melody | d‸', ')', 'c4 Melody | d)‸');           // a barrier there still resets
    });
    it('a barline inside a comment or a string is no place to start reading from', () => {
        typed('c4 // bar |\n d‸', ')', 'c4( // bar |\n d)‸');
        typed('c4@text("|") d‸', ')', 'c4@text("|")( d)‸');
    });
    it('12. an unresolved ( before the ) is simply closed — annotations included', () => {
        typed('c4( d‸', ')', 'c4( d)‸');
        typed('c4@finger(3‸', ')', 'c4@finger(3)‸');
    });
    it('13. ) on the note after a slur\'s end extends that slur', () => {
        typed('c4( d) e‸', ')', 'c4( d e)‸');
    });
    it(') inside an open slur moves its end here', () => {
        typed('c4( d‸ e) f', ')', 'c4( d)‸ e f');
    });
    it('a slur spans a mid-music command, never lands on its operand', () => {
        typed('c4‸ key g major d', '(', 'c4(‸ key g major d)');
    });
    it('a chord is one note to a slur', () => {
        typed('<c e>4‸ d', '(', '<c e>4(‸ d)');
    });
    it('a ( in a comment or a string is plain text', () => {
        typed('// c4‸ d', '(', '// c4(‸) d');
        typed('c4 "a‸ b" d', '(', 'c4 "a(‸) b" d');
    });
});

describe('ties (rule 19)', () => {
    it('~ anywhere on a note moves to its end', () => {
        typed('‸c2 c', '~', 'c2~‸ c');
        typed('c‸2 c', '~', 'c2~‸ c');
        typed('c2‸ c', '~', 'c2~‸ c');
    });
});

describe('beams (rules 20–22)', () => {
    it('20. [ on a beamable note closes on the next one', () => {
        typed('c8‸ d e f', '[', 'c8[‸ d] e f');
    });
    it('20. a beam already starting on the next note is extended backwards', () => {
        typed('c8‸ d[ e]', '[', 'c8[‸ d e]');
    });
    it('20. a rest is spanned but never closed on; a quarter is a wall', () => {
        typed('c8‸ r8 d', '[', 'c8[‸ r8 d]');
        typed('c8‸ d4 e8', '[', 'c8[‸] d4 e8');
    });
    it('20. a beam never crosses a barline', () => {
        typed('c8‸ | d8', '[', 'c8[‸] | d8');
    });
    it('21. ] after a note opens after the beamable note before', () => {
        typed('c8 d‸', ']', 'c8[ d]‸');
    });
    it('21. ] on the note after a beam\'s end extends that beam', () => {
        typed('c8[ d] e‸', ']', 'c8[ d e]‸');
    });
    it('22. a note that cannot carry a beam, or a [ off a note, is left as typed', () => {
        typed('c4‸ d', '[', 'c4‸ d');
        typed('c4 ‸ d', '[', 'c4 [‸] d');
    });
    it('the running duration is carried: the d e f of c8 d e f are eighths', () => {
        typed('c8 d‸ e f', '[', 'c8 d[‸ e] f');
    });
});

describe('octave marks (rules 14–15)', () => {
    it('14. a mark at either end of a note moves into its slot, caret unmoved', () => {
        typed('‸c4', "'", '‸c\'4');
        typed('c4‸', "'", 'c\'4‸');
        typed('c4‸', ',', 'c,4‸');
    });
    it('14. a mark already in its slot is typed as pressed', () => {
        typed('c‸4', "'", 'c\'‸4');
    });
    it('14. marks stack from wherever the caret rests', () => {
        typed('c\'4‸', "'", 'c\'\'4‸');
    });
    it('15. the opposite mark cancels one', () => {
        typed('c\'‸4', ',', 'c‸4');
        typed('c,4‸', "'", 'c4‸');
    });
    it('a rest takes no octave mark', () => {
        typed('r4‸', "'", 'r4\'‸');
    });
});

describe('durations (rules 16–18a, 25, 28)', () => {
    it('16. a digit anywhere on a note goes after the octave marks, caret unmoved', () => {
        typed('‸c', '4', '‸c4');
        typed('‸c,', '4', '‸c,4');
        typed('c‸4', '2', 'c‸2');
    });
    it('16. a digit already in its slot is typed as pressed', () => {
        typed('c,‸', '4', 'c,4‸');
    });
    it('17. right after the digits the keystroke extends them only into a valid duration', () => {
        typed('c1‸', '6', 'c16‸');
        typed('c1‸', '2', 'c2‸');                  // 12 is no duration: replaced, not kept for 128
        typed('c1‸.', '2', 'c2‸.');
        typed('c4‸', '8', 'c8‸');
        typed('c16‸', '1', 'c1‸');
        typed('c12‸', '8', 'c128‸');               // a 12 already on the page is finished
    });
    it('18. elsewhere on the note, 1/2/4/8 start afresh and 3/6 extend', () => {
        typed('c1.‸', '2', 'c2.‸');
        typed('c1.‸', '6', 'c16.‸');
        typed('c‸1', '6', 'c‸16');
        typed('c12.‸', '8', 'c8.‸');
    });
    it('18a. a 3 or 6 that extends into nothing is completed, wherever the caret is', () => {
        typed('c1.‸', '3', 'c32.‸');
        typed('c2.‸', '6', 'c64.‸');
        typed('c4‸', '6', 'c64‸');
        typed('c1‸', '3', 'c32‸');
        typed('c‸', '3', 'c32‸');
    });
    it('18a. retyping the same duration changes nothing', () => {
        typed('c1.‸', '1', 'c1.‸');
        typed('c4‸', '4', 'c4‸');
        typed('c32‸', '3', 'c32‸');
    });
    it('18b. a digit that starts no duration leaves the note unchanged', () => {
        typed('c4‸', '5', 'c4‸');
        typed('c‸4', '7', 'c‸4');
        typed('c‸4', '0', 'c‸4');
        typed('r2‸', '9', 'r2‸');
        typed('c‸4\\', '0', 'c‸4\\');              // not a string number either
    });
    it('18b. off a note those digits are ordinary typing', () => {
        typed('time ‸', '5', 'time 5‸');
        typed('c4@finger(‸)', '5', 'c4@finger(5‸)');
        typed('R1*‸', '5', 'R1*5‸');
    });
    it('25. a digit on a note whose \\ is waiting takes the string number', () => {
        typed('c‸4\\', '3', 'c‸4\\3');
        typed('c4\\‸', '3', 'c4\\3‸');            // right after the \: ordinary typing
    });
    it('28. a digit among the note\'s marks is still typed on the note', () => {
        typed('c8\\8(‸[', '4', 'c4\\8(‸[');
    });
    it('28. inside an annotation\'s arguments a digit is the argument', () => {
        typed('c4@figuredBass(6‸)', '4', 'c4@figuredBass(64‸)');
    });
    it('28. right after @ a digit begins the name — @8va, @15ma — not the duration', () => {
        // Owner's report 2026-10-28: `@8` wrote `c'8@`, so `@8va` never reached the list.
        typed('c\'4@‸', '8', 'c\'4@8‸');
        typed('c4@‸', '1', 'c4@1‸');
        typed('c4@1‸', '5', 'c4@15‸');
        typed('c4@!‸', '8', 'c4@!8‸');
        typed('c4@!1‸', '5', 'c4@!15‸');
        // Past a name a digit is the note's again (rule 28).
        typed('c8@fermata‸', '4', 'c4@fermata‸');
    });
    it('a digit in a header line is typed as pressed', () => {
        typed('time 4/‸', '4', 'time 4/4‸');
    });
});

// THE DIGIT TABLE: every event that takes a duration, and what each digit
// leaves on it, the caret right after the digits (rule 17), elsewhere on it
// (rule 18) and at its start (rule 16). Every result is a valid duration or the
// note untouched (rule 18b).
describe('the digit table (rules 16–18b) over notes, rests, chords and slash notes', () => {
    const cases: [string, string, string][] = [
        // right after the digits
        ['c1‸', '6', 'c16‸'], ['c1‸', '2', 'c2‸'], ['c1‸', '4', 'c4‸'], ['c1‸', '8', 'c8‸'],
        ['c1‸', '3', 'c32‸'], ['c1‸', '1', 'c1‸'], ['c1‸', '5', 'c1‸'],
        ['c2‸', '1', 'c1‸'], ['c2‸', '6', 'c64‸'], ['c4‸', '5', 'c4‸'], ['c4‸', '6', 'c64‸'],
        ['c6‸', '4', 'c64‸'], ['c3‸', '2', 'c32‸'], ['c8‸', '6', 'c64‸'], ['c16‸', '8', 'c8‸'],
        ['c64‸', '2', 'c2‸'], ['c‸', '8', 'c8‸'], ['c‸', '6', 'c64‸'], ['c,‸', '9', 'c,‸'],
        // elsewhere on the note
        ['c‸4', '8', 'c‸8'], ['‸c4.', '2', '‸c2.'], ['c\'‸4', '6', 'c\'‸64'], ['c‸1', '6', 'c‸16'],
        // rests
        ['r4‸', '8', 'r8‸'], ['r1‸', '2', 'r2‸'], ['R1‸', '6', 'R16‸'], ['s4‸', '0', 's4‸'],
        // chords, at their ends
        ['<c e>4‸', '8', '<c e>8‸'], ['<c e>1‸', '2', '<c e>2‸'], ['‸<c e>4', '7', '‸<c e>4'],
        ['<c e>4‸', '6', '<c e>64‸'],
        // slash notes (rule 3 of the review: `/4|` + '8' used to give `/48`)
        ['/4‸', '8', '/8‸'], ['/1‸', '6', '/16‸'], ['/1‸', '2', '/2‸'], ['/4‸', '5', '/4‸'],
        ['/‸', '4', '/4‸'], ['‸/4.', '2', '‸/2.'], ['c4 /4‸ d', '6', 'c4 /64‸ d'],
        ['/4~‸', '8', '/8~‸'],
    ];
    for (const [before, key, after] of cases) {
        it(`${before} + ${key} → ${after}`, () => typed(before, key, after));
    }
});

describe('a settings block holds no notes (paper, layout, fonts, …)', () => {
    // Session 1030 audit: `paper { size a5 }` lost its 5 — the `a` read as a note and the
    // digit as its duration (a3 became a32, a10 a1).
    it('a paper size is typed as pressed', () => {
        typed('paper { size a‸ }', '5', 'paper { size a5‸ }');
        typed('paper { size a‸ }', '3', 'paper { size a3‸ }');
        typed('paper { size b1‸ }', '0', 'paper { size b10‸ }');
        typed('paper { size c‸ }', '6', 'paper { size c6‸ }');
    });
    it('nor do the other keys there rewrite a letter', () => {
        typed('layout { x { a‸ } }', ',', 'layout { x { a,‸ } }');
        typed('paper { size a4‸ }', '.', 'paper { size a4.‸ }');
    });
    // Session 1419: the name of a named block hid it — `paper big { size a5 }` lost its 5,
    // at the top level and where a score changes part of the block.
    it('a named block, and a score\'s change of one, is a settings block too', () => {
        typed('paper big { size a‸ }', '5', 'paper big { size a5‸ }');
        typed('paper big { size a4 }\nscore { paper big { size a‸ }  staff p }', '5',
            'paper big { size a4 }\nscore { paper big { size a5‸ }  staff p }');
        typed('layout chart { x { a‸ } }', ',', 'layout chart { x { a,‸ } }');
    });
    it('music outside the block is unchanged', () => {
        typed('paper { size a4 }\nsection A { p { c4‸ } }', '8', 'paper { size a4 }\nsection A { p { c8‸ } }');
        // …and after a named block, and after a score that names one, a part's block is music still.
        typed('paper big { size a4 }\nscore { paper big  staff p }\nsection A { p { c4‸ } }', '8',
            'paper big { size a4 }\nscore { paper big  staff p }\nsection A { p { c8‸ } }');
    });
});

describe('slash notes', () => {
    it('take dots, ties and beams like a note', () => {
        typed('‸/4', '.', '‸/4.');
        typed('/‸2 /', '~', '/2~‸ /');
        typed('/8‸ /', '[', '/8[‸ /]');
    });
    it('take no octave mark and no string number — those are typed as pressed', () => {
        typed('/4‸', "'", '/4\'‸');
        typed('/4‸', '\\', '/4\\‸');
    });
    it('only a slash that stands alone is one: tuplet ratios and chord slashes are not', () => {
        typed('tuplet 3/‸', '8', 'tuplet 3/8‸');
        typed('tuplet 3/2‸', '4', 'tuplet 3/24‸');
        typed('c/g‸', '8', 'c/g8‸');
        typed('time 3/4‸', '8', 'time 3/48‸');
        // An additive meter, whole or half typed, is a meter: its '/' is no slash note.
        typed('time 2+‸/2', '3', 'time 2+3‸/2');
        typed('time 3+2/‸ c4', '8', 'time 3+2/8‸ c4');
        typed('time 3+2/8 c‸4', '8', 'time 3+2/8 c‸8');
    });
});

describe('several carets (rule 30)', () => {
    const multi = (before: string, key: string, after: string) =>
        assert.equal(showMulti(typeKeyAtCarets(before, key)), after, `${JSON.stringify(before)} + ${key}`);
    it('each caret gets its own aid, on its own note', () => {
        multi('c4‸ d4‸ e4‸', '8', 'c8‸ d8‸ e8‸');
        multi('c1‸ d2‸ /4‸', '6', 'c16‸ d64‸ /64‸');
        multi('c4‸ d1‸ /4‸', '6', 'c64‸ d16‸ /64‸');   // the site's example
        multi('c1‸ d4‸', '2', 'c2‸ d2‸');
        multi('‸c4 ‸d4', "'", '‸c\'4 ‸d\'4');
        multi('c4‸ d8.‸', '.', 'c4.‸ d8..‸');
    });
    it('a caret with no aid gets the key as pressed, the others their aid', () => {
        multi('c4‸ time ‸', '8', 'c8‸ time 8‸');
        multi('c4‸ d4‸', '5', 'c4‸ d4‸');
        multi('c4‸ time ‸', '5', 'c4‸ time 5‸');
    });
    it('carets shift with the rewrites before them', () => {
        multi('c‸ d‸ e‸', '3', 'c32‸ d32‸ e32‸');
        multi('c32‸ d‸', '8', 'c8‸ d8‸');
    });
    it('two carets on one note have no single answer: the key is typed as pressed', () => {
        multi('‸c‸4', '8', '8‸c8‸4');
    });
    it('the result is one set of edits — one undo step', () => {
        const { text, carets } = parseMulti('c4‸ d4‸');
        const plan = multiCursorPlan('8', text, carets)!;
        assert.equal(plan.intercepted.length, 2);
        assert.equal(plan.afterKeystroke.length, 2);
    });
});

describe('the typingAids.enabled setting (rule 31)', () => {
    const root = path.join(__dirname, '..', '..');
    const pkg = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
    it('is declared, on by default', () => {
        const setting = Object.assign({}, ...pkg.contributes.configuration.map((c: { properties: object }) => c.properties))['lilysharp.editing.typingAids'];
        assert.equal(setting?.type, 'boolean');
        assert.equal(setting?.default, true);
    });
    it('holds off every intercepted key', () => {
        const bindings = pkg.contributes.keybindings.filter((b: { command: string }) => b.command === 'lilysharp.smartType');
        assert.equal(bindings.length, 14);
        for (const b of bindings) { assert.match(b.when, /config\.lilysharp\.editing\.typingAids/); }
    });
    it('holds off the change-event route and the command', () => {
        const source = fs.readFileSync(path.join(root, 'src', 'smartTyping.ts'), 'utf8');
        assert.match(source, /if \(applyingFix \|\| !aidsEnabled\) \{ return; \}/);
        assert.match(source, /\|\| !aidsEnabled\s*\n/);
        assert.match(source, /affectsConfiguration\('lilysharp\.editing\.typingAids'\)/);
    });
});

describe('dots (rule 23)', () => {
    it('a dot anywhere on a note goes to the end of its core, caret unmoved', () => {
        typed('c‸\'8.', '.', 'c‸\'8..');
        typed('‸r4', '.', '‸r4.');
    });
    it('a dot already in its slot is typed as pressed', () => {
        typed('r4‸', '.', 'r4.‸');
    });
    it('after an annotation a dot is the .up placement, not an augmentation', () => {
        typed('c4@text("x")‸', '.', 'c4@text("x").‸');
    });
});

describe('string numbers (rules 24–24a, 29)', () => {
    it('24. \\ anywhere on a note opens its slot, the caret following', () => {
        typed('‸a4', '\\', 'a4\\‸');
        typed('a‸4', '\\', 'a4\\‸');
    });
    it('24. the slot is directly after the core, before the marks', () => {
        typed('‸c4( d)', '\\', 'c4\\‸( d)');
    });
    it('24a. a note already numbered gets its digit selected, nothing inserted', () => {
        typed('a4\\3‸', '\\', 'a4\\‸«3»');
        typed('g\')\\2‸', '\\', 'g\')\\‸«2»');   // the \N may follow a mark
    });
    it('24a. a \\ still waiting for its digit absorbs the keystroke', () => {
        typed('a4\\‸', '\\', 'a4\\‸');
    });
    it('a rest plays no string', () => {
        typed('r4‸', '\\', 'r4\\‸');
    });
    it('29. inside a chord the \\ is the member\'s under the caret', () => {
        typed('<‸c e>4', '\\', '<c\\‸ e>4');
        typed('<c‸ e>4', '\\', '<c\\‸ e>4');
    });
    it('29. at the chord\'s ends it is typed as pressed', () => {
        typed('‸<c e>4', '\\', '\\‸<c e>4');
    });
});

// What docs/LEARN_FOR_LLM.md tells a person, stage 2 (owner's question 2026-11-02: do the duration and
// the `\` go as the `@` does?). Told wrongly once: this holds the path to what the keys do.
describe('the keys as the teaching path says they go', () => {
    const everywhere = ['‸cis4. d8', 'c‸is4. d8', 'cis‸4. d8', 'cis4‸. d8', 'cis4.‸ d8'];
    const lands = (key: string, text: string) => {
        for (const place of everywhere) {
            assert.equal(show(typeKey(place, key)).replace('‸', ''), text, `${place} + ${key}`);
        }
    };
    const follows = (key: string, marked: string) => {
        for (const place of everywhere) { typed(place, key, marked); }
    };
    it('a digit, an octave mark and a dot find their place, the caret staying', () => {
        lands('8', 'cis8. d8');
        lands("'", "cis'4. d8");
        lands(',', 'cis,4. d8');
        lands('.', 'cis4.. d8');
        typed('c‸is4. d8', '8', 'c‸is8. d8');
    });
    it('@, the string number, the tie and the slur find their place, the caret following', () => {
        follows('@', 'cis4.@‸ d8');
        follows('\\', 'cis4.\\‸ d8');
        follows('~', 'cis4.~‸ d8');
        follows('(', 'cis4.(‸ d8)');
    });
    it('< wraps a note only from just before it', () => {
        typed('‸c4 d', '<', '<c‸>4 d');
        typed('c‸4 d', '<', '<c‸>4 d');
    });
    it('[ beams an eighth and the next from anywhere on it; on a longer note it is typed where the caret is', () => {
        for (const place of ['‸c8 d e', 'c‸8 d e', 'c8‸ d e']) { typed(place, '[', 'c8[‸ d] e'); }
        typed('c‸4 d e', '[', 'c‸4 d e');
    });
    it('a rest and a slash take no octave mark and no string number; the rest of the keys work', () => {
        for (const key of ["'", ',', '\\']) {
            typed('r4‸ d', key, `r4${key}‸ d`);
            typed('/4‸ /', key, `/4${key}‸ /`);
        }
        typed('‸r4 d', '8', '‸r8 d');
        typed('‸/4 /', '8', '‸/8 /');
        typed('‸r4 d', '@', 'r4@‸ d');
        typed('‸/8 / /', '[', '/8[‸ /] /');
        typed('‸r8 d e', '[', '‸r8 d e');
    });
    it('on a chord, from outside its brackets the whole chord, inside them the note under the caret', () => {
        typed('<c e>4‸ d', "'", "<c e>'4‸ d");
        typed('<c‸ e>4 d', "'", "<c'‸ e>4 d");
        typed('<c e>4‸ d', '@', '<c e>4@‸ d');
        typed('<c‸ e>4 d', '@', '<c@‸ e>4 d');
        typed('<c‸ e>4 d', '~', '<c~‸ e>4 d');
        typed('<c‸ e>4 d', '\\', '<c\\‸ e>4 d');
        typed('‸<c e>8 d e', '[', '<c e>8[‸ d] e');
    });
    it('on a chord, the string number from outside is only typed', () => {
        typed('<c e>4‸ d', '\\', '<c e>4\\‸ d');
        typed('<c e>‸4 d', '\\', '<c e>\\‸4 d');
    });
    it('on a chord, a length or a dot from inside is the whole chord\'s', () => {
        typed('<c‸ e>4 d', '8', '<c‸ e>8 d');
        typed('<c‸ e>4 d', '.', '<c‸ e>4. d');
    });
});

describe('what is a whole chord\'s, typed on a member (rule 33)', () => {
    it('a digit is its length, the caret staying', () => {
        typed('<c e g‸> d', '4', '<c e g‸>4 d');
        typed('<c e g‸>4 d', '8', '<c e g‸>8 d');
        typed('<c‸ e g>4. d', '2', '<c‸ e g>2. d');
        typed('<c e‸ g>1 d', '6', '<c e‸ g>16 d');
        typed('<c e‸ g>4 d', '3', '<c e‸ g>32 d');
        typed('<cis‸ e>4 d', '8', '<cis‸ e>8 d');
        typed("<c'‸ e>4 d", '8', "<c'‸ e>8 d");
        typed('<‸c e>4 d', '8', '<‸c e>8 d');
        typed('<<c e‸>>4 d', '8', '<<c e‸>>8 d');
    });
    it('a digit that begins no duration is absorbed, as on a note', () => {
        typed('<c‸ e>4 d', '5', '<c‸ e>4 d');
    });
    it('a spaced digit is still a degree, and an argument still an argument', () => {
        typed('<c e g ‸> d', '4', '<c e g 4‸> d');
        typed('<c 3‸ 5>4 d', '8', '<c 38‸ 5>4 d');
        typed('<c@finger(‸) e>4 d', '3', '<c@finger(3‸) e>4 d');
        typed('<c@‸ e>4 d', '8', '<c@8‸ e>4 d');
    });
    it('a string number waiting on the member takes the digit', () => {
        typed('<c\\‸ e>4 d', '3', '<c\\3‸ e>4 d');
        typed('<c‸\\ e>4 d', '3', '<c‸\\3 e>4 d');
        typed('<c\\3‸ e>4 d', '8', '<c\\3‸ e>8 d');
    });
    it('a chord not closed yet, or nested, is left as typed', () => {
        typed('<c e‸', '4', '<c e4‸');
        typed('<c <e g> a‸>4 d', '8', '<c <e g> a8‸>4 d');
    });
    it('a dot is its dot, the caret staying; after a member\'s text it is the placement', () => {
        typed('<c e g‸>4 d', '.', '<c e g‸>4. d');
        typed('<c e g‸> d', '.', '<c e g‸>. d');
        typed('<c‸ e>4. d', '.', '<c‸ e>4.. d');
        typed('<c@text("x")‸ e>4 d', '.', '<c@text("x").‸ e>4 d');
    });
    it('( is its slur, the caret following', () => {
        typed('<c e g‸>4 d', '(', '<c e g>4(‸ d)');
        typed('<c ‸e>4 d', '(', '<c e>4(‸ d)');
        typed('<‸c e>4 d', '(', '<c e>4(‸ d)');
        typed('<c‸is e>4 d', '(', '<cis e>4(‸ d)');
        typed('<c‸ e>4', '(', '<c e>4(‸)');
        typed('<c@finger(‸) e>4 d', '(', '<c@finger((‸)) e>4 d');
    });
    it('[ is its beam, the caret following', () => {
        typed('<c e‸>8 d', '[', '<c e>8[‸ d]');
        typed('<c‸is e>8 d', '[', '<cis e>8[‸ d]');
        typed('<c e‸>4 d', '[', '<c e‸>4 d');
    });
    it('what stays the member\'s stays', () => {
        typed('<c‸ e>4 d', "'", "<c'‸ e>4 d");
        typed('<c‸ e>4 d', '\\', '<c\\‸ e>4 d');
        typed('<c‸ e>4 d', '@', '<c@‸ e>4 d');
        typed('<c‸ e>4 d', '~', '<c~‸ e>4 d');
    });
    it('several carets on chords each write their own', () => {
        assert.equal(showMulti(typeKeyAtCarets('<c‸ e>4 <d‸ f>4', '8')), '<c‸ e>8 <d‸ f>8');
    });
});

describe('a sharp typed on a note goes into its name (rule 35)', () => {
    it('anywhere on the note, the caret going on only from the end of the name', () => {
        typed('c‸', '#', 'cis‸');
        typed('c‸4 d', '#', 'cis‸4 d');
        typed('c4‸ d', '#', 'cis4‸ d');
        typed('‸c4 d', '#', '‸cis4 d');
        typed("c'‸4 d", '#', "cis'‸4 d");
        typed('c4.@mf‸ d', '#', 'cis4.@mf‸ d');
        typed('c8 ‸d', '#', 'c8 ‸dis');
    });
    it('a second one makes a double sharp, and there it stops and says so', () => {
        typed('cis‸4 d', '#', 'cisis‸4 d');
        typed('c‸is4 d', '#', 'c‸isis4 d');
        typed('cisis‸4 d', '#', 'cisis‸4 d');
        assert.match(planFor('#', 'cisis4 d', 5)?.hint ?? '', /double sharp/);
    });
    it('against a flat it cancels one', () => {
        typed('ces‸4 d', '#', 'c‸4 d');
        typed('ces4‸ d', '#', 'c4‸ d');
        typed('c‸es4 d', '#', 'c‸4 d');
        typed('ceses‸4 d', '#', 'ces‸4 d');
    });
    it('on a chord member it is the member\'s', () => {
        typed('<c‸ e>4 d', '#', '<cis‸ e>4 d');
        typed('<c e g‸>4 d', '#', '<c e gis‸>4 d');
        typed("<c'‸ e>4 d", '#', "<cis'‸ e>4 d");
        typed('<ces‸ e>4 d', '#', '<c‸ e>4 d');
    });
    it('what has no name to spell absorbs it', () => {
        typed('<c e>4‸ d', '#', '<c e>4‸ d');
        typed('r4‸ d', '#', 'r4‸ d');
        typed('/4‸ d', '#', '/4‸ d');
        assert.match(planFor('#', '<c e>4 d', 6)?.hint ?? '', /on its notes/);
        assert.match(planFor('#', 'r4 d', 2)?.hint ?? '', /no pitch/);
    });
    it('off a note it is typed as pressed, where it means something', () => {
        typed('c4 ‸ d', '#', 'c4 #‸ d');
        typed('c4@chord(F‸) d', '#', 'c4@chord(F#‸) d');
        typed('chord(F‸)4 d', '#', 'chord(F#‸)4 d');
        typed('chord(c‸)4 d', '#', 'chord(c#‸)4 d');
        typed('chords p { c‸ }', '#', 'chords p { c#‸ }');
        typed('chords { c‸ }', '#', 'chords { c#‸ }');
        typed('lyrics w { c‸ }', '#', 'lyrics w { c#‸ }');
        typed('// c‸', '#', '// c#‸');
        typed('title "c‸"', '#', 'title "c#‸"');
        typed('paper { c‸ }', '#', 'paper { c#‸ }');
        typed('<c 3‸ 5>4 d', '#', '<c 3#‸ 5>4 d');
    });
    it('several carets each write their own', () => {
        assert.equal(showMulti(typeKeyAtCarets('c‸4 d‸4', '#')), 'cis‸4 dis‸4');
    });
});

describe('the contracted flats es, as, eses and ases are notes to the keys', () => {
    it('a digit, an octave mark and a dot find their slots', () => {
        typed('es4‸ d', '8', 'es8‸ d');
        typed('es‸4 d', '8', 'es‸8 d');
        typed('‸as4 d', '8', '‸as8 d');
        typed('ases4‸ d', '8', 'ases8‸ d');
        typed('es4‸ d', "'", "es'4‸ d");
        typed('a‸s4 d', "'", "a‸s'4 d");
        typed('‸eses4 d', '.', '‸eses4. d');
    });
    it('the marks land after them, and a slur reaches them', () => {
        typed('‸es4 d', '@', 'es4@‸ d');
        typed('‸es4 d', '~', 'es4~‸ d');
        typed('‸es4 d', '(', 'es4(‸ d)');
        typed('c4‸ as d', '(', 'c4(‸ as) d');
        typed('‸as8 d', '[', 'as8[‸ d]');
    });
    it('# cancels them, as it does ees and aes', () => {
        typed('es‸4 d', '#', 'e‸4 d');
        typed('as4‸ d', '#', 'a4‸ d');
        typed('ases‸4 d', '#', 'as‸4 d');
        typed('eses4‸ d', '#', 'es4‸ d');
    });
    it('< wraps them, from just before and from inside', () => {
        typed('‸es4 d', '<', '<es‸>4 d');
        typed('e‸s4 d', '<', '<es‸>4 d');
        typed('as‸4 d', '<', '<as‸>4 d');
    });
    it('in a chord and over a selection', () => {
        typed('<es‸ g>4 d', '#', '<e‸ g>4 d');
        typed('<es‸ g>4 d', '8', '<es‸ g>8 d');
        assert.equal(show(typeOverSelection('«es4 as» r', '<')), '<es as‸>4 r');
    });
    it('a key spelled with one, and a longer word, are not', () => {
        typed('key es‸ major d', '8', 'key es8‸ major d');
        typed('c4‸ key as major d', '(', 'c4(‸ key as major d)');
        typed('ess‸4 d', '8', 'ess8‸4 d');
        typed('esa4‸ d', '#', 'esa4#‸ d');
    });
});

describe('inside a note, < and [ do not split it (rule 36)', () => {
    it('< wraps the note, from anywhere inside it, the caret after its name', () => {
        typed('c‸is4 d', '<', '<cis‸>4 d');
        typed('ci‸s4. d', '<', '<cis‸>4. d');
        typed('cis‸4. d', '<', '<cis‸>4. d');
        typed('cis4‸. d', '<', '<cis‸>4. d');
        typed("c‸'4 d", '<', "<c'‸>4 d");
        typed("c'‸4 d", '<', "<c'‸>4 d");
    });
    it('< at the end of a note, between notes and on what is no note stays as it was', () => {
        typed('cis4.‸ d', '<', 'cis4.<‸> d');
        typed('c4 ‸ d', '<', 'c4 <‸> d');
        typed('r‸4 d', '<', 'r<‸4 d');
        typed('<c e>‸4 d', '<', '<c e><‸4 d');
        typed('c‸is e>4', '<', 'c<‸is e>4');
        typed('// c‸is4', '<', '// c<‸is4');
        typed('lyrics w { c‸is }', '<', 'lyrics w { c<‸is }');
    });
    it('[ on a note that takes none is absorbed, wherever the caret is, and says why', () => {
        for (const place of ['‸c4 d', 'c‸4 d', 'c4‸ d']) { typed(place, '[', place); }
        for (const place of ['‸r8 d', 'r‸8 d', 'r8‸ d']) { typed(place, '[', place); }
        typed('/4‸ /', '[', '/4‸ /');
        const hint = (before: string, at: number) => insertionPlan('[', before, at)?.hint ?? '';
        assert.match(hint('c[4 d', 1), /eighths/);
        assert.match(hint('r[8 d', 1), /rest/);
    });
    it('[ on a beamable note with nothing beside it keeps its pair, at the note\'s slot', () => {
        typed('c8‸ | d8', '[', 'c8[‸] | d8');
        typed('c‸8 | d8', '[', 'c8[‸] | d8');
        typed('‸c8 | d8', '[', 'c8[‸] | d8');
        typed('c‸is8 | d8', '[', 'cis8[‸] | d8');
        typed('c8~‸ | d8', '[', 'c8[‸]~ | d8');
    });
    it('[ on the first note of a bar reads the length from the bars before', () => {
        typed('c8 d | e‸ f', '[', 'c8 d | e[‸ f]');
        typed('c8 d | ‸e f', '[', 'c8 d | e[‸ f]');
        typed('c8 d | e‸is f', '[', 'c8 d | eis[‸ f]');
        typed('c8 d | e f | g‸ a', '[', 'c8 d | e f | g[‸ a]');
        typed('c16 | e‸ f', '[', 'c16 | e[‸ f]');
        typed('c8. | e‸ f', '[', 'c8. | e[‸ f]');
        typed('c4 8 | e‸ f', '[', 'c4 8 | e[‸ f]');
        typed('c8 r | e‸ f', '[', 'c8 r | e[‸ f]');
        typed('<c e>8 | e‸ f', '[', '<c e>8 | e[‸ f]');
        typed('/8 | /‸ /', '[', '/8 | /[‸ /]');
        typed('c8 | r‸ d', '[', 'c8 | r‸ d');
        typed('c8 | r d‸ e', '[', 'c8 | r d[‸ e]');
    });
    it('the last spelled length is the one, and what is not beamable is refused as ever', () => {
        typed('c8 d4 | e‸ f', '[', 'c8 d4 | e‸ f');
        typed('c4 d8 | e‸ f', '[', 'c4 d8 | e[‸ f]');
        typed('c4 | e‸ f', '[', 'c4 | e‸ f');
        typed('c4 | e8‸ f', '[', 'c4 | e8[‸ f]');
        assert.match(insertionPlan('[', 'c4 | e[ f', 6)?.hint ?? '', /eighths/);
    });
    it('] reaches back on the same reading', () => {
        typed('c8 | e f‸ g', ']', 'c8 | e[ f]‸ g');
    });
    it('a length that cannot be read keeps the pair: a block\'s first bar, or a bar it cannot count', () => {
        typed('section A { e‸ f', '[', 'section A { e[‸] f');
        typed('section A { c e | f‸ g', '[', 'section A { c e | f[‸] g');
        typed('foo | e‸ f', '[', 'foo | e[‸] f');
    });
    it('[ in a block of words is typed as pressed', () => {
        typed('lyrics w { r‸ }', '[', 'lyrics w { r[‸] }');
        typed('form { c4‸ }', '[', 'form { c4[‸] }');
    });
});

describe('on a shape-chord item\'s word a digit is its length; in its parentheses keys are as typed (rule 33a)', () => {
    it('on the word any digit and dot are the item\'s, the caret staying', () => {
        for (const place of ['c‸hord(F#) d', 'chor‸d(F#) d', 'chord‸(F#) d']) {
            assert.equal(show(typeKey(place, '8')).replace('‸', ''), 'chord(F#)8 d', place);
            assert.equal(show(typeKey(place, '.')).replace('‸', ''), 'chord(F#). d', place);
        }
        typed('c‸hord(F#) d', '8', 'c‸hord(F#)8 d');
        typed('c‸hord(F#)4. d', '8', 'c‸hord(F#)8. d');
        typed('d‸iagram(G) d', '4', 'd‸iagram(G)4 d');
        typed('c‸hord(F#)4 d', '5', 'c‸hord(F#)4 d');
        typed('chord‸ (F#) d', '8', 'chord‸ (F#)8 d');
    });
    it('its two ends, as they were', () => {
        typed('‸chord(F#) d', '8', '‸chord(F#)8 d');
        typed('chord(F#)‸ d', '8', 'chord(F#)8‸ d');
    });
    it('in the parentheses every digit and dot is as typed', () => {
        for (const digit of ['2', '4', '5', '7', '8', '1']) {
            typed('chord(F#‸) d', digit, `chord(F#${digit}‸) d`);
        }
        typed('chord(‸F#) d', '8', 'chord(8‸F#) d');
        typed('chord(F‸#) d', '8', 'chord(F8‸#) d');
        typed('chord(F ‸) d', '8', 'chord(F 8‸) d');
        typed('diagram(1332‸) d', '4', 'diagram(13324‸) d');
        typed('chord(F#‸) d', '.', 'chord(F#.‸) d');
    });
    it('not an annotation, not another word, not a block of words', () => {
        typed('c4@c‸hord(F#) d', '8', 'c8@c‸hord(F#) d');     // rule 28: the note's, as it was
        typed('chordal‸ d', '8', 'chordal8‸ d');
        typed('c‸hord d', '8', 'c8‸hord d');
        typed('chords p { c‸hord(F#) }', '8', 'chords p { c8‸hord(F#) }');
    });
});

describe('selected music takes the mark on its notes (rule 34)', () => {
    const over = (marked: string, key: string, expected: string) =>
        assert.equal(show(typeOverSelection(marked, key)), expected, `${marked} + ${key}`);
    const refused = (marked: string, key: string, hint: RegExp) => {
        const s = typeOverSelection(marked, key);
        assert.equal(s.text, marked.replace('«', '').replace('»', ''), `${marked} + ${key}: the pair is gone`);
        assert.equal(s.select, marked.indexOf('»') - marked.indexOf('«') - 1, 'the selection stands');
        assert.match(s.hint ?? '', hint);
    };
    it('( writes a slur over the selection', () => {
        over('«c4 d e» f', '(', 'c4(‸ d e) f');
        over('«cis4. d8» e', '(', 'cis4.(‸ d8) e');
        over('«c4 d | e f» g', '(', 'c4(‸ d | e f) g');
        over('a «c4 d e | » f', '(', 'a c4(‸ d e) |  f');
        over('«c4~ d\\2 e@mf» f', '(', 'c4(‸~ d\\2 e@mf) f');
        over('c«4 d» e', '(', 'c4(‸ d) e');
    });
    it('[ writes a beam over the selection', () => {
        over('«c8 d e» f', '[', 'c8[‸ d e] f');
        over('«/8 /» /', '[', '/8[‸ /] /');
        over('«<c e>8 d» e', '[', '<c e>8[‸ d] e');
        over('c8 «r8 d e» f', '[', 'c8 r8 d[‸ e] f');
        over('«c8 r8 e» f', '[', 'c8[‸ r8 e] f');
    });
    it('< makes a chord of the selection, its length after the bracket', () => {
        over('«c4 d e» f', '<', '<c d e‸>4 f');
        over('«c8. d8. e» f', '<', '<c d e‸>8. f');
        over("«cis'4 ees,» r", '<', "<cis' ees,‸>4 r");
        over('«c d e» f', '<', '<c d e‸> f');
        over('«c4\n  d» f', '<', '<c d‸>4 f');
    });
    it('one note selected goes as the key does on that note', () => {
        over('«c4» d', '(', 'c4(‸ d)');
        over('«c8» d', '[', 'c8[‸ d]');
        over('«c4» d', '<', '<c‸>4 d');
    });
    it('a chord keeps the next note where it sounded, in relative octaves', () => {
        over("c'4 «e g» c r", '<', "c'4 <e g‸> c' r");     // C5 after the g, C4 after the e
        over("c'4 «e g» c' r", '<', "c'4 <e g‸> c'' r");
        over("c'4 «e g» c, r", '<', "c'4 <e g‸> c r");
        over("c'4 «e g» <c e> r", '<', "c'4 <e g‸> <c' e> r");
        over("c'4 «e g» | r c", '<', "c'4 <e g‸> | r c'");
        over("c'4 «g e» c r", '<', "c'4 <g e‸> c, r");
        over("c'4 «e g» e r", '<', "c'4 <e g‸> e r");     // the same from both
        over("c'4 «e g'» c r", '<', "c'4 <e g'‸> c'' r"); // a later member's mark moves the chain
        over("c'4 «e g» Tune c", '<', "c'4 <e g‸> Tune c"); // past a word nothing is guessed
        over("octave absolute c'4 «e' g'» c' r", '<', "octave absolute c'4 <e' g'‸> c' r");
    });
    it('the rewrite stays on the line of its notes: nothing below them is touched (owner\'s report)', () => {
        // Selected `c e g` + '<' is `<c e g>` already. A span reaching the end of the file went
        // through a snippet, which indented every line after it.
        const span = (marked: string, key: string) => {
            const lo = marked.indexOf('«');
            const hi = marked.indexOf('»') - 1;
            const before = marked.replace('«', '').replace('»', '');
            const close: Record<string, string> = { '(': ')', '[': ']', '<': '>' };
            const text = before.slice(0, lo) + key + before.slice(lo, hi) + close[key] + before.slice(hi);
            const plan = surroundPlan(key, text, lo, hi)!;
            return composeFix(text, plan.edits, plan.caret!).out;
        };
        const rest = ' }\n}\n\nscore { staff m }\n';
        for (const [marked, key] of [['section A { «c e g»' + rest, '<'], ['section A { «c4 e g»' + rest, '<'],
            ['section A { «c4 e g»' + rest, '('], ['section A { «c8 e g»' + rest, '[']]) {
            assert.doesNotMatch(span(marked, key), /\n/, marked);
        }
        over('section A { «c e g»' + rest, '<', 'section A { <c e g‸>' + rest);
    });
    it('a beam over a selection at a bar\'s head reads the length from the bars before', () => {
        over('c8 d | «e f» g', '[', 'c8 d | e[‸ f] g');
        over('c8 d | «e f» g', ']', 'c8 d | e[ f]‸ g');
        refused('c4 d | «e f» g', '[', /eighths/);
    });
    it('a closing key does the same, the caret after the mark', () => {
        over('«c4 d e» f', ')', 'c4( d e)‸ f');
        over('«c4 d | e f» g', ')', 'c4( d | e f)‸ g');
        over('«c8 d e» f', ']', 'c8[ d e]‸ f');
        over('c8 «r8 d e» f', ']', 'c8 r8 d[ e]‸ f');
        over('«c4 d e» f', '>', '<c d e>‸4 f');
        over('«c d e» f', '>', '<c d e>‸ f');
        over("c'4 «e g» c r", '>', "c'4 <e g>‸ c' r");
    });
    it('a closing key on one note goes as that key does on it', () => {
        over('b4 «c4» d', ')', 'b4( c4)‸ d');
        over('b8 «c8» d', ']', 'b8[ c8]‸ d');
        over('«c4» d', '>', '<c>‸4 d');
        over('b4( c4) «d» e', ')', 'b4( c4 d)‸ e');
    });
    it('music that cannot take a closing key gets its notes back, selected, and says why', () => {
        const back = (marked: string, key: string, hint: RegExp) => {
            const s = typeOverSelection(marked, key);
            assert.equal(s.text, marked.replace('«', '').replace('»', ''), `${marked} + ${key}`);
            assert.equal(s.select, marked.indexOf('»') - marked.indexOf('«') - 1, 'the selection stands');
            assert.match(s.hint ?? '', hint);
        };
        back('«c4 d» e', ']', /eighths/);
        back('«c8 d | e f» g', ']', /one bar/);
        back('«c4( d) e» f', ')', /already/);
        back('«c4 d8» e', '>', /one length/);
        back('«c4 r» e', '>', /notes/);
        back('«c4» d', ')', /come from/);
        back('«c8» d', ']', /one before/);
    });
    it('what is not music is replaced by a closing key, as anywhere', () => {
        over('«c4 foo» d', ')', ')‸ d');
        over('title "«My» Tune"', ')', 'title ")‸ Tune"');
        over('// «c4 d» e', ']', '// ]‸ e');
    });
    it('music that cannot take it loses the pair and says why', () => {
        refused('«c4 d» e', '[', /eighths/);
        refused('«c8 d | e f» g', '[', /one bar/);
        refused('«c8 r8» e4', '[', /two notes/);
        refused('«c8[ d e] f» g', '[', /already/);
        refused('«c4( d) e» f', '(', /already/);
        refused('«c4» | }', '(', /a note to go to/);
        refused('«c4 d8» e', '<', /one length/);
        refused('«c d8» e', '<', /one length/);
        refused('«c4 d | e» f', '<', /one bar/);
        refused('«c4~ d» e', '<', /marks/);
        refused('«c4 r» e', '<', /notes/);
        refused('«<c e>4 d» e', '<', /notes/);
        refused('«<c e>4» d', '<', /notes/);
    });
    it('what is not music keeps the pair VS Code wrote', () => {
        over('title "«My» Tune"', '(', 'title "(‸«My») Tune"');
        over('// «c4 d» e', '(', '// (‸«c4 d») e');
        over('«foo c4» d', '(', '(‸«foo c4») d');
        over('«c4 foo» d', '(', '(‸«c4 foo») d');
        over('«c4 foo d» e', '(', '(‸«c4 foo d») e');
        over('paper { «a4 b» }', '(', 'paper { (‸«a4 b») }');
    });
});

describe('annotations (rule 27, 29)', () => {
    it('27. @ on a note lands after the string number, before the marks', () => {
        typed('c4~‸', '@', 'c4@‸~');
        typed('c8\\8(‸', '@', 'c8\\8@‸(');
    });
    it('27. between events the @ stays where it was typed', () => {
        typed('c4 ‸ d', '@', 'c4 @‸ d');
    });
    it('27. on a slash note it lands in the same place, wherever the caret is on it', () => {
        typed('‸/4 / / /', '@', '/4@‸ / / /');
        typed('/‸4 / / /', '@', '/4@‸ / / /');
        typed('/4 ‸/ / /', '@', '/4 /@‸ / /');
        typed('/4 /‸ / /', '@', '/4 /@‸ / /');
        typed('/2~‸ /2', '@', '/2@‸~ /2');
        typed('/4(‸ / / /)', '@', '/4@‸( / / /)');
        typed('/4 / ‸ / /', '@', '/4 / @‸ / /');
    });
    it('29. inside a chord the @ is the member\'s under the caret', () => {
        typed('<c‸\\3 e>', '@', '<c\\3@‸ e>');
        typed('<c\\3‸ e>', '@', '<c\\3@‸ e>');
    });
});

describe('a shape-chord item — chord(…), diagram(…) — is a chord to the rules, its parentheses its brackets', () => {
    it('a digit inside the parentheses is the shape\'s; at the item\'s ends it is the duration (rules 16–18)', () => {
        typed('chord(F 13321‸)4', '1', 'chord(F 133211‸)4');
        typed('chord(F 133211)4‸', '8', 'chord(F 133211)8‸');
        typed('‸chord(F 133211)4', '2', '‸chord(F 133211)2');
        typed('diagram(G 320003)‸', '4', 'diagram(G 320003)4‸');
    });
    it('its ( is the item\'s own, not a slur\'s, and its ) just closes it', () => {
        typed('chord‸ a4 b', '(', 'chord(‸) a4 b');
        typed('c4 diagram ‸', '(', 'c4 diagram (‸)');
        typed('a4 chord(F 133211‸', ')', 'a4 chord(F 133211)‸');
    });
    it('a slur, a tie, a beam and an annotation hang on it as on a chord', () => {
        typed('chord(F 133211)4‸ a4', '(', 'chord(F 133211)4(‸ a4)');
        typed('a4‸ chord(G 320003)4', '(', 'a4(‸ chord(G 320003)4)');
        typed('‸chord(F 133211)4 c', '~', 'chord(F 133211)4~‸ c');
        typed('chord(G)8‸ a8', '[', 'chord(G)8[‸ a8]');
        typed('chord(F 133211)4~‸', '@', 'chord(F 133211)4@‸~');
    });
    it('an octave mark is typed as pressed: the item takes none', () => {
        typed('chord(F 133211)4‸', "'", 'chord(F 133211)4\'‸');
    });
});

describe('the canonical order of a note\'s marks (rule 26)', () => {
    it('a [ on a note that already opens a slur goes inside the (, before the ~', () => {
        typed('c8(~‸ d', '[', 'c8([‸~ d]');
    });
    it('a ( on a note whose marks include a [ goes before the [', () => {
        typed('a8[‸ b', '(', 'a8(‸[ b)');
    });
    it('what ends on a note is written before what begins on it', () => {
        typed('c4( d)‸ e f', '(', 'c4( d)(‸ e) f');
    });
});

describe('composeFix', () => {
    it('rebuilds one span with every edit applied, the insert before the delete at a shared offset', () => {
        const c = composeFix('c4 d', [{ at: 2, del: 1 }, { at: 2, ins: '(' }], 3);
        assert.deepEqual(c, { lo: 2, hi: 3, out: '(', caretIn: 1, selectLen: 0 });
    });
    it('grows the span to reach a caret outside it, copying the text on the way', () => {
        const c = composeFix('c4 d)', [{ at: 2, ins: '(' }], 6);
        assert.deepEqual(c, { lo: 2, hi: 5, out: '( d)', caretIn: 4, selectLen: 0 });
        const back = composeFix('c4', [{ at: 1, ins: "'" }], 0);
        assert.deepEqual(back, { lo: 0, hi: 1, out: "c'", caretIn: 0, selectLen: 0 });
    });
});

describe('stayPut', () => {
    it('a caret before the rewritten run does not move', () => {
        assert.equal(stayPut(1, 3, 1, 2), 1);
        assert.equal(stayPut(3, 3, 1, 2), 3);
    });
    it('a caret past the run shifts by the length change', () => {
        assert.equal(stayPut(6, 3, 1, 2), 7);
        assert.equal(stayPut(6, 3, 2, 0), 4);
    });
    it('a caret inside the run is clamped to the rewritten run', () => {
        assert.equal(stayPut(4, 3, 2, 1), 4);
        assert.equal(stayPut(5, 3, 3, 1), 4);
    });
});

describe('a space after the note that fills its bar writes the bar line (rule 32)', () => {
    it('32. writes it when the bar comes to exactly the meter', () => {
        typed('section A { c d e r‸', ' ', 'section A { c d e r | ‸');
        typed('section A { c2 d‸', ' ', 'section A { c2 d | ‸');                 // d carries the half
        typed('section A { c4. d8 e2‸', ' ', 'section A { c4. d8 e2 | ‸');
        typed('section A { <c e g>1‸', ' ', 'section A { <c e g>1 | ‸');
        typed('section A { R1‸', ' ', 'section A { R1 | ‸');
        typed('section A { c4~ c2.~‸', ' ', 'section A { c4~ c2.~ | ‸');       // the tie is the note's
        typed('section A { c d e f‸ }', ' ', 'section A { c d e f | ‸ }');     // only '}' after it
    });
    it('32. carries the running duration and its dots from the bars before, as the compiler does', () => {
        typed('section A { c8 d e f g a b c | d e f g a b c d‸', ' ', 'section A { c8 d e f g a b c | d e f g a b c d | ‸');
        typed('section A { c4. d8 e2 | f4. g‸', ' ', 'section A { c4. d8 e2 | f4. g ‸');   // 3/8 + 3/8: not full
        typed('section A {\n  c2 d |\n  e f‸', ' ', 'section A {\n  c2 d |\n  e f | ‸');
    });
    it('32. reads the meter in force: the header\'s, or the block\'s own', () => {
        typed('time 3/4\nsection A { c d e‸', ' ', 'time 3/4\nsection A { c d e | ‸');
        typed('time 3/4\nsection A { c d e f‸', ' ', 'time 3/4\nsection A { c d e f ‸');   // overfull
        typed('section A { time 6/8 c4. d8 e f‸', ' ', 'section A { time 6/8 c4. d8 e f | ‸');
        typed('part a { time 3/4 c d e | }\npart b { c d e‸', ' ', 'part a { time 3/4 c d e | }\npart b { c d e ‸');
    });
    // Owner's report 2026-11-20: a bass line under a chord chart whose row writes the meter
    // (`| time 2/4 G | time 4/4 C |`) got no bar line — the row's `time` stood in a block already
    // closed. A `time` at a bar's head in any block of the section is the score's meter from that
    // bar to the section's end (GRAMMAR ChordRowTime), and the section opens on its header's or
    // the score's.
    it('32. reads a section\'s meter bar by bar, a chords row\'s time included, and resets it at the section', () => {
        const chart = 'section G {\n  chords prog { G | G | time 2/4 G | time 4/4 C | }\n  bass {\n    ';
        typed(chart + 'g2 fis8 fis4.‸\n  }\n}', ' ', chart + 'g2 fis8 fis4. | ‸\n  }\n}');                      // bar 1: the score's 4/4
        typed(chart + 'g1 | g1 | d4.. d16‸\n  }\n}', ' ', chart + 'g1 | g1 | d4.. d16 | ‸\n  }\n}');          // bar 3: 2/4
        typed(chart + 'g1 | g1 | d2 | cis1‸\n  }\n}', ' ', chart + 'g1 | g1 | d2 | cis1 | ‸\n  }\n}');        // bar 4: 4/4 again
        typed(chart + 'g1 | g1 | d2 d‸\n  }\n}', ' ', chart + 'g1 | g1 | d2 d ‸\n  }\n}');                    // 4/4 in a 2/4 bar: overfull
        // The next section opens on the score's meter again.
        typed(chart + 'g1 |\n  }\n}\nsection H {\n  bass { c2 d‸ }\n}', ' ', chart + 'g1 |\n  }\n}\nsection H {\n  bass { c2 d | ‸ }\n}');
        // …and on its own header's.
        typed('time 4/4\nsection A {\n  time 3/4\n  chords p { C | }\n  b { c d e‸ }\n}', ' ', 'time 4/4\nsection A {\n  time 3/4\n  chords p { C | }\n  b { c d e | ‸ }\n}');
    });
    it('32. counts a bare duration — the previous event again at that length (GRAMMAR §8.2)', () => {
        typed('section A { c8 8 8 8 8 8 8 8‸', ' ', 'section A { c8 8 8 8 8 8 8 8 | ‸');      // the bass pump
        typed('section A { c 8 8 8 8 8 8‸', ' ', 'section A { c 8 8 8 8 8 8 | ‸');          // a quarter and six eighths
        typed('section A { c 8 8 8 8 8 8 8‸', ' ', 'section A { c 8 8 8 8 8 8 8 ‸');        // 9/8: overfull
        typed('section A { <c e g>4 4 2‸', ' ', 'section A { <c e g>4 4 2 | ‸');
        typed('section A { /4 4 4 4‸', ' ', 'section A { /4 4 4 4 | ‸');
        typed('section A { c8 8 8 8 8 8 8 8 | 8 8 8 8 8 8 8 8‸', ' ', 'section A { c8 8 8 8 8 8 8 8 | 8 8 8 8 8 8 8 8 | ‸');
        typed('section A { c2. 8 8~‸', ' ', 'section A { c2. 8 8~ | ‸');
        typed('section A { 8 8 8 8 8 8 8 8‸', ' ', 'section A { 8 8 8 8 8 8 8 8 ‸');        // nothing to repeat: LYS0016
        typed('section A { <<c e g>>2 2‸', ' ', 'section A { <<c e g>>2 2 ‸');           // after an arpeggio: LYS0016
    });
    it('32. counts a shape-chord item — chord(…), diagram(…) — as the chord it is (owner request 2026-10-31)', () => {
        typed('section A { chord(Cmaj7)1‸', ' ', 'section A { chord(Cmaj7)1 | ‸');
        typed('section A { chord(F 133211)2 diagram(G 320003)2‸', ' ', 'section A { chord(F 133211)2 diagram(G 320003)2 | ‸');
        typed('section A { chord(C7(b9) x32310)2. c8 d‸', ' ', 'section A { chord(C7(b9) x32310)2. c8 d | ‸');   // a symbol's own parentheses
        typed('section A { c4 d chord(G)2@f‸', ' ', 'section A { c4 d chord(G)2@f | ‸');
        typed('section A { chord(G)4 4 2‸', ' ', 'section A { chord(G)4 4 2 | ‸');       // bare durations repeat it
        typed('section A { chord (G)1‸', ' ', 'section A { chord (G)1 | ‸');              // the '(' after a space
        typed('section A { chord(G)2 d‸', ' ', 'section A { chord(G)2 d | ‸');            // the d carries the half
        typed('section A { chord(G)2 d4‸', ' ', 'section A { chord(G)2 d4 ‸');            // 3/4: not full
        typed('section A { c4@chord(G) d e f‸', ' ', 'section A { c4@chord(G) d e f | ‸');  // the MARK is its note's
    });
    it('32. a percent mark is its bar: the space after it writes the bar line, so % % % leaves % | % | % |', () => {
        typed('section A { c d e f | %‸', ' ', 'section A { c d e f | % | ‸');
        typed('section A { c d e f | % | %‸', ' ', 'section A { c d e f | % | % | ‸');
        typed('section A { a2 b | c d | %2‸', ' ', 'section A { a2 b | c d | %2 | ‸');
        typed('section A { c d e f | break %‸', ' ', 'section A { c d e f | break % | ‸');
        typed('section A { c d e f |\n  %‸', ' ', 'section A { c d e f |\n  % | ‸');
        typed('section A { c d e f | %‸ }', ' ', 'section A { c d e f | % | ‸ }');
        typed('section A { %‸', ' ', 'section A { % ‸');                          // nothing before it to repeat
        typed('section A { c d e f | c4 %‸', ' ', 'section A { c d e f | c4 % ‸');  // not alone in its bar
        typed('section A { c d e f | %‸ d', ' ', 'section A { c d e f | % ‸ d');    // music after it
    });
    it('32. writes nothing short of the meter, mid-line, or where it cannot count for sure', () => {
        typed('section A { c d e‸', ' ', 'section A { c d e ‸');                  // not full
        typed('section A { c d e r‸ f', ' ', 'section A { c d e r ‸ f');          // music after it
        typed('section A { c d e r |‸', ' ', 'section A { c d e r | ‸');          // after a bar line
        typed('section A { tuplet 3/2 { c8 d e } d e f‸', ' ', 'section A { tuplet 3/2 { c8 d e } d e f ‸');
        typed('section A { partial 4 c‸', ' ', 'section A { partial 4 c ‸');      // a pickup
        typed('section A { R1*2‸', ' ', 'section A { R1*2 ‸');
        typed('lyrics w { la la la la‸', ' ', 'lyrics w { la la la la ‸');
        typed('title "c d e r‸', ' ', 'title "c d e r ‸');                        // a string
        typed('// c d e r‸', ' ', '// c d e r ‸');                                // a comment
    });
});

describe('a space after the bar that fills a voice moves on (rule 32, voice { } { })', () => {
    it('32. the first voice\'s first bar full opens the next voice', () => {
        typed('m { voice { c d e f‸', ' ', 'm { voice { c d e f } { ‸');
        typed('m { voice { c d e f‸}', ' ', 'm { voice { c d e f } { ‸}');                  // VS Code closed the '{'
        typed('m { voice sop { c d e f‸}', ' ', 'm { voice sop { c d e f } { ‸}');
        typed('m { c1 | voice { c2 d‸}', ' ', 'm { c1 | voice { c2 d } { ‸}');
    });
    it('32. a first voice written over bars goes on bar by bar', () => {
        typed('m { voice { c1 | d4 e f g‸}', ' ', 'm { voice { c1 | d4 e f g | ‸}');
        typed('m { voice { c1 | d e f g‸}', ' ', 'm { voice { c1 | d e f g ‸}');           // d e f g carry the whole: over
    });
    it('32. a later voice as long as the first closes the span; a bar of it short of that, a bar line', () => {
        typed('m { voice { c d e f } { g2 a‸}', ' ', 'm { voice { c d e f } { g2 a } ‸');
        typed('m { voice { c d e f } { g2 a‸ }', ' ', 'm { voice { c d e f } { g2 a } ‸');
        typed('m { voice { c d e f } { g2 a‸', ' ', 'm { voice { c d e f } { g2 a } ‸');
        typed('m { voice { c1 | d1 } { e1‸}', ' ', 'm { voice { c1 | d1 } { e1 | ‸}');
        typed('m { voice { c1 | d1 } { e1 | f1‸}', ' ', 'm { voice { c1 | d1 } { e1 | f1 } ‸');
        typed('m { voice { c d e f } sop { g2 a‸}', ' ', 'm { voice { c d e f } sop { g2 a } ‸');
    });
    it('32. each voice counts from the duration in force where the span opens (lysc, 2026-10-15)', () => {
        typed('m { c8 d e f g a b c | voice { d d d d d d d d‸}', ' ', 'm { c8 d e f g a b c | voice { d d d d d d d d } { ‸}');
        typed('m { c8 d e f g a b c | voice { d1 } { e e e e e e e e‸}', ' ', 'm { c8 d e f g a b c | voice { d1 } { e e e e e e e e } ‸');
    });
    it('32. a span that opens mid-bar, or a voice that opens on a bare duration, is not counted', () => {
        typed('m { c2 voice { d e‸}', ' ', 'm { c2 voice { d e ‸}');
        typed('m { c1 | voice { c1 } { 1‸}', ' ', 'm { c1 | voice { c1 } { 1 ‸}');
    });
});

describe('rule 32 counts a closed voice span in the bar it stands in', () => {
    it('32. a span lasts what its first voice does (the owner\'s `voice { c d } { d e } c2`)', () => {
        typed('section A { voice { c d } { d e } c2‸', ' ', 'section A { voice { c d } { d e } c2 | ‸');
        typed('m { c4 voice { d e } { f g } f‸', ' ', 'm { c4 voice { d e } { f g } f | ‸');
        typed('m { voice sop { c d } alt { d e } c2‸', ' ', 'm { voice sop { c d } alt { d e } c2 | ‸');
    });
    it('32. what follows the span carries the FIRST voice\'s duration (lysc check, 2026-10-15)', () => {
        typed('m { voice { c4 d } { e8 e e e } c c‸', ' ', 'm { voice { c4 d } { e8 e e e } c c | ‸');
        typed('m { voice { c8 d } { e4 } c c c‸', ' ', 'm { voice { c8 d } { e4 } c c c ‸');           // five eighths
        typed('m { voice { c4 d } { e8 e e e } c c | d e f g‸', ' ', 'm { voice { c4 d } { e8 e e e } c c | d e f g | ‸');
    });
    it('32. a first voice written over bars ends a bar inside the span', () => {
        typed('m { voice { c1 | d2 } { e1 | f2 } c2‸', ' ', 'm { voice { c1 | d2 } { e1 | f2 } c2 | ‸');
    });
});

describe('rule 32 counts bars, not the bodies inside them', () => {
    it('32. writes no bar line inside a tuplet, a grace or a repeat\'s alternatives', () => {
        typed('m { tuplet 3/2 { c4 d e f‸}', ' ', 'm { tuplet 3/2 { c4 d e f ‸}');
        typed('m { tuplet 3/2 bare { c4 d e f‸}', ' ', 'm { tuplet 3/2 bare { c4 d e f ‸}');
        typed('m { grace { c4 d e f‸}', ' ', 'm { grace { c4 d e f ‸}');
        typed('m { repeat volta 2 { c d e f‸}', ' ', 'm { repeat volta 2 { c d e f ‸}');
    });
});
