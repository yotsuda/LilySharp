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

// The DECIDING half of smart typing: everything a keystroke does to a `.lys`
// document, worked out on a plain string and an offset — what to insert or
// remove where, and where the caret ends up. Nothing here touches an editor,
// so the whole of it runs, and is tested, under plain node
// (`npm test` → test/smartTypingCore.test.ts). smartTyping.ts is the other
// half: it hears the keystrokes from VS Code, asks here, and carries the
// answer out.
//
// ⚠️ This file must not import 'vscode'. The test checks that it does not —
// that is the one property everything below depends on.
//
// The rules, numbered as the tests cite them:
//
// Smart angle-bracket typing — keeps a chord's/arpeggio's two ends in sync as
// the user edits ONE of them:
//
// 1. Typing '<' directly before a note wraps that one note (`c4` → `<c>4`,
//    durations live after the '>') and puts the caret after the note so typing
//    continues the chord. A '<' typed in whitespace keeps the plain `<>` pair.
// 2. '<'  → '<<' : the measure's matching '>'  becomes '>>'.
// 3. '<<' → '<'  : the measure's matching '>>' becomes '>'.
// 4. '>'  → '>>' : the measure's matching '<'  becomes '<<'.
// 5. '>>' → '>'  : the measure's matching '<<' becomes '<'.
// 6. When the measure AHEAD already holds an unresolved '>', a typed '<' stays
//    bare — the note wrap is suppressed and an auto-closed `<>` pair has its
//    '>' removed — so the '<' pairs with the existing close.
// 7. Typing a lone '>' with NO unresolved '<' before it in the measure
//    auto-opens: the pitch directly before is wrapped (`c` + '>' → `<c>`),
//    else an empty `<>` forms. With an unresolved '<' the '>' simply closes
//    it, and nothing is added.
//
// Smart slur typing, on the same principle — a typed '(' reaches for what the
// slur will actually cover instead of closing on itself:
//
// 8. Typing '(' after a note puts the ')' after the FOLLOWING note event
//    (`c4( d e` → `c4( d) e`), so the shortest real slur is one keystroke and
//    widening it means dragging one ')' forward. Which note the slur STARTS on
//    is read off the caret: a '(' glued to the note AHEAD of it points at that
//    note and moves just past it (`c |d e` → `c d( e)`), while one glued to the
//    note behind — or spaced from both — stays put (`c| d e` → `c( d) e`). The
//    pair always covers two notes; the caret picks which two.
// 9. When an unresolved ')' already lies ahead, the '(' stays bare — it pairs
//    with that existing end (an auto-closed `()` has its ')' removed), which is
//    how a slur's range is WIDENED: retype the '(' earlier.
// 10. With no note event ahead — end of the block, or anything the scan cannot
//    positively identify as a note — the plain `()` pair is left as typed.
// 11. Typing ')' mirrors it: the '(' goes after the note BEFORE the one the ')'
//    closes on (`c4 d` + ')' → `c4( d)`), so the shortest automatic slur spans
//    two notes whichever end is typed first.
// 12. An unresolved '(' before the typed ')' means it simply closes that, and
//    nothing is added — which is also what keeps `@finger(3)` intact.
// 13. When a slur already ends on that preceding note, the typed ')' EXTENDS it
//    by one note (`c4( d) e` + ')' → `c4( d e)`) instead of opening a second
//    one. A slur that ended further back is left alone and a new slur starts,
//    so both readings stay reachable: ')' extends, '(' begins.
//
// 19. A tie is the same mark-after-its-note shape with no second note to find,
//    so '~' typed anywhere ON a note moves to that note's end (`|c2` + '~' →
//    `c2~`). Which note it ties TO is whatever follows, and whether the pitch
//    repeats is the compiler's business (LYS4007), not the editor's.
//
// 20. A manual beam opens the same way and closes the way a slur does — on the
//    FOLLOWING note, not on a run: '[' typed on a note puts the ']' after the
//    next note in the SAME MEASURE that can still be beamed (`c8|` + '[' →
//    `c8[ d] e f`), so the shortest real beam is one keystroke and widening it
//    means dragging one ']' forward — exactly rule 8. (Until 2026-09-03 it ran to
//    the LAST beamable note of the measure, `c8[ d e f]`; owner request.) A
//    beam cannot cross a barline and cannot hold a quarter, a longer note or a
//    rest, so the measure bounds the search, the running duration is carried
//    along (the `d e f` of `c8 d e f` count as eighths even though only the
//    first says so), and a rest is SPANNED (`c8[ r8 d]`) but never closed on.
//    A beam already starting on that next note is extended backwards instead
//    (`c8| d[ e]` + '[' → `c8[ d e]`), rule 8's extension in the other direction.
// 21. ']' mirrors it backwards, as ')' does '(' (rule 11): the '[' goes after
//    the beamable note BEFORE the one the ']' closes on (`c8 d` + ']' →
//    `c8[ d]`), and a beam already ending on that note is EXTENDED by one
//    (`c8[ d] e` + ']' → `c8[ d e]`, rule 13) instead of opening a second one.
// 22. A note that cannot carry a beam, or one with nothing beamable beside it,
//    is left as typed — as is a '[' that is not on a note, which is what an
//    inline volta's `[1.` is.
//
// Smart octave marks, on the same reading of the caret:
//
// 14. "'" or ',' typed at either END of a note (`|c4`, `c4|`) moves into the
//    slot the pitch actually takes it in — between the pitch letters and the
//    duration (`c'4`), or after a chord's '>'. Typed where it already belongs
//    it is simply left alone.
// 15. Typed against the OPPOSITE mark it CANCELS one of them ("'" undoes a ',',
//    ',' undoes a "'"), so an overshot octave is walked back with the same key
//    that caused it.
//
// Smart durations, read the same way:
//
// 16. A digit typed anywhere on a note moves into the duration slot, which sits
//    AFTER the octave marks (`|c` and `c,|` alike → `c,4`).
// 17. WHAT A DIGIT WRITES IS ALWAYS A VALID DURATION (1 2 4 8 16 32 64 128 —
//    GRAMMAR §Duration; there is no breve or longa). With the caret DIRECTLY
//    AFTER the digits the keystroke EXTENDS them when that makes a duration
//    (`c1|` + '6' → `c16`, `c3|`… never arises) and otherwise REPLACES them:
//    `c1|` + '2' → `c2`, `c4|` + '8' → `c8`, `c16|` + '1' → `c1`. A PREFIX of a
//    duration is not kept for the typist to finish — owner decision 2026-09-28,
//    reversing the 2026-08-11 one that left `c12` on the page as a 128th in the
//    making. ⇒ A 128th is written by typing '8' onto a `12` already there
//    (`c12|` + '8' → `c128`), by pasting `128`, or with the aids off
//    (`lilysharp.editing.typingAids`); it cannot be typed digit by digit.
// 18. ANYWHERE ELSE on the note it turns on whether the digit IS a duration.
//    1, 2, 4 and 8 are, so they start a FRESH one: `c1.|` + '2' is `c2.`.
//    3 and 6 are not — nothing sounds for six — so they EXTEND when that makes a
//    duration: `c1.|` + '6' is `c16.`.
// 18a. A 3 or 6 that extends into no duration is COMPLETED to the one duration
//    that begins with it — '3' writes `32` and '6' writes `64`, wherever the
//    caret is: `c1.|` + '3' is `c32.`, `c2.|` + '6' is `c64.`, `c4|` + '6' is
//    `c64`. Nothing is guessed: those are the only durations beginning with
//    those digits. Retyping the SAME duration changes nothing at all.
// 18b. A digit that begins no duration (5, 7, 9, 0) and continues none is
//    ABSORBED on a note: the note is left exactly as it was and the status bar
//    says why. Typed as pressed it could only write an invalid note (`c45`) —
//    no spelling glues one of those digits to a note's core — so absorbing it
//    loses nothing and keeps the score compiling. Off a note (a header, `time
//    5/4`, `@finger(5)`, `R1*5`) it is ordinary typing.
// Rules 16–18b hold for every event that takes a duration: a note, a rest, a
// chord (at its ends) and a SLASH NOTE (`/4|` + '8' → `/8`). A slash note, like
// a rest, takes no octave mark and no string number — those keys are typed as
// pressed on it — but takes dots, ties, slurs and beams as a note does.
//
// 23. An augmentation dot is the LAST thing on a note's core, after the duration
//    and after the dots already there, so one typed anywhere else on the note
//    moves to the end of that run: `c|'8.` + '.' → `c'8..`. A REST takes dots on
//    the same terms (`r4.`), unlike octave marks.
//
// Smart string numbers (tab), on the same reading of the caret — owner request,
// 2026-09-03:
//
// 24. A '\' typed anywhere ON a note opens that note's string number in its slot
//    — directly after the core, before any `@` annotation or slur/tie/beam mark
//    (`|c4( d)` + '\' → `c4\|( d)`), which is where every `\N` in the language's
//    own tests is spelled; the parser reads the post-events unordered, so the
//    slot is a convention, not a constraint. ⚠️ Unlike every other relocated
//    mark THE CARET FOLLOWS, to just after the '\': a backslash is never the
//    end of what is being typed — the string number comes next, and it has to
//    land after the '\' (owner decision, 2026-09-03: `|a4` + '\' → `a4\|`). A
//    rest plays no string, so on one the '\' is typed as pressed; inside a
//    chord it is the member's (rule 29).
// 24a. When the note ALREADY carries a `\N` — in the slot, or after a mark, as
//    `g')\2` is legal — the keystroke inserts nothing and SELECTS the N, so the
//    next digit typed replaces it: the string is changed with '\' + digit, no
//    backspacing. A '\' still waiting for its digit absorbs the keystroke.
// 25. A digit typed on a note whose '\' is still waiting for its digit is that
//    string number, not a duration: `c|4\` + '3' → `c4\3`, the caret staying
//    put. Rule 24 leaves the caret after the '\' so the common case never
//    comes here; this is for a caret that was moved away and back onto the
//    core, where rule 16 would otherwise take the digit and write `c43\`. 0 is
//    no string number and is typed as pressed.
//
// 26. EVERY mark this module places lands in its note's CANONICAL SLOT, so one
//    spelling reaches the page whatever order the keys were pressed in
//    (owner decision, 2026-09-03 — see POST_EVENT_RANK for the reasoning):
//
//        core  \N  @…  ]  )  (  [  ~
//
//    `c8([ d e f])`, `d4)( e`, `a,4\4~`, `c4)~ c`. A note whose marks are in
//    another order is not rewritten; the new mark goes after the last one that
//    ranks at or below it. The parser reads any order.
// 27. '@' is placed by the same table (owner request, 2026-09-03: "its position
//    was indeterminate"): typed anywhere on a note it lands after the string
//    number and the annotations already there, before the marks, with the
//    caret after it and the name completion re-opened there. It is not
//    intercepted — '@' has no layout-safe key — so it travels through the
//    change-event route, with that route's one-frame flicker.
// 28. A digit or an octave mark typed among a note's marks is still typed ON
//    the note (`c8\8(|[` + '4' → `c4\8([`, the caret staying put; owner
//    request 2026-09-03) — the run is the note's. Inside an annotation's
//    argument list it is the argument and is typed as pressed. The dot keeps
//    to the core: after `@text("x")` a '.' is the `.up` placement.
// 29. Inside a chord, '\' and '@' belong to the MEMBER the caret is on
//    (`<c| e>4` + '\' → `<c\| e>4`; `<c\3 e>` + '@' on the c → `<c\3@| e>`),
//    which is where the parser reads a member's string number and annotations
//    (`<c\3 e\2>`, `<c@finger(1) e>`). At the chord's ends and on a degree
//    member they are typed as pressed.
//
// 30. SEVERAL CARETS: a key planned here (', ',', '.', '\', '@', the digits)
//    typed with several empty carets is decided for EACH caret on its own, on
//    the same pre-keystroke text, and carried out as one edit in one undo step
//    (multiCursorPlan). Two carets whose rewrites would touch — both on one
//    note — have no single answer, so the key is then typed as pressed at every
//    caret. The bracket, slur, beam and tie keys are single-caret: with several
//    carets they are typed as pressed. A NON-EMPTY selection is ordinary typing
//    — the key replaces the selection, as everywhere in VS Code — but for the
//    three keys that surround it (rule 34).
// 31. `lilysharp.editing.typingAids: false` turns ALL of the above off: every
//    key is typed as pressed. (The Ctrl+Shift+Up/Down step commands are
//    commands, not typing, and are not affected.)
// 32. A SPACE typed right after the note that FILLS its bar writes the bar line
//    after it (`c d e r` + ' ' → `c d e r | `; owner request 2026-10-14) — only at
//    the end of what is being written (nothing but '}' after the caret on its line),
//    only when the bar comes to EXACTLY the meter, and only where every event of it
//    can be counted for sure: notes, rests, chords, shape-chord items (`chord(Cmaj7)1`,
//    `diagram(G 320003)2`) and slash notes, their durations
//    and dots carried from the bar before as the compiler carries them (reset to a
//    quarter at each block), the meter from the last `time` in force. Anything the
//    count cannot be sure of — a tuplet, grace or voice block, a phrase reference, a
//    multi-bar rest, a pickup bar, a `time` in a block the caret is not in — writes
//    nothing: nothing is guessed. The bar line is its own undo step, and a '|' typed
//    right after it — then a space — is absorbed, so typing it as well does not
//    double it (smartTyping.ts keeps that state).
// 33. A length, a dot, a slur and a beam belong to a chord WHOLE, whichever member the
//    caret is on (owner decision 2026-11-02): `<c e g|>` + '4' → `<c e g|>4`,
//    `<c e g|>4` + '.' → `<c e g|>4.`, the caret staying as rules 16–18b and 23 have it;
//    `<c e g|>4 d` + '(' → `<c e g>4(| d)`, and '[' alike, the caret following as rules 8
//    and 20 have it. Glued to a member none of them means anything: `<c e g4>` and
//    `<c. e>` do not compile and `<c() e>` draws no slur. Not a member's: a spaced digit is
//    a scale degree (`<c e g |>`), an annotation's arguments are its own, a '\' waiting
//    for its digit takes it (rule 25), and the marks of rule 29 and a tie stay the member's.
// 33a. A digit or a dot typed on the WORD of a shape-chord item is the item's, the caret
//    staying (owner decision 2026-11-02): `c|hord(F#)` + '8' → `c|hord(F#)8`, as `c8hord` is
//    nothing. Inside its parentheses every key is typed as pressed, whatever it spells
//    (`F#7`, a fret): one plain rule, where sorting the digits that make a symbol from
//    those that do not would have `F#7` and `F#8` go two ways.
// 34. SELECTED MUSIC + '(', '[' or '<': VS Code surrounds a selection with the pair, which
//    in music is never what is meant (owner decision 2026-11-02): `c4 d e` selected gives
//    `(c4 d e)`, where no slur is drawn, and `<c4 d e>`, which does not compile. So the
//    pair is rewritten: `c4( d e)`, `c8[ d e]`, `<c d e>4`, the caret after the mark or
//    after the chord's last member, one Ctrl+Z taking back the key and the rewrite
//    together (smartTyping.ts carries the undo a step on: see surroundStep). One selected
//    note goes as the key does on that note. The selection must hold nothing but notes
//    and bar lines, or the pair stands as VS Code wrote it (a title, an unknown word).
//    Music that cannot take the mark loses the pair and keeps its selection, with the
//    reason in the status bar: a beam over a bar line or a quarter, a chord of notes of
//    different lengths, or notes that carry marks of their own. A chord changes what the
//    NEXT note is relative to, its first member and no longer the last one selected, so
//    in relative octaves that note is given the marks that keep it where it sounded.
//    ')', ']' and '>' over the selection do the same, the caret after the closing mark
//    (owner decision 2026-11-02): VS Code surrounds only for an opening key, and a closing
//    one replaced the notes with itself. What is not music is replaced as anywhere.
// 35. '#' typed on a note writes the sharp into its name (owner decision 2026-11-02): a
//    sharp is spelled `is`, and `c#` compiles to an error. `c|` + '#' → `cis|`, `c4|` →
//    `cis4|`, `cis|` → `cisis|`; against a flat it cancels one, as an octave mark does its
//    opposite (rule 15): `ces|` → `c|`. On a chord's member it is the member's; the caret
//    goes on with the name when it stood at the end of the name, and otherwise stays. A
//    double sharp, a rest, a slash note or a whole chord takes none: the key is absorbed and
//    the status bar says why. Off a note it is typed as pressed, which is where it means
//    something: `chord(F#m)`, `@chord(F#)`, a `chords` row, a lyric. Like '@' it has no
//    layout-safe key, so it comes through the change-event route (rule 27).
// 36. '<' and '[' typed inside a note do not split it (owner decision 2026-11-02): `c<is4`
//    breaks the file down to its end, and `c[4` is reported as a volta. So `c|is4` + '<' is
//    `<cis|>4`, as from just before it (rule 1), and `c|8 | d8` + '[' is `c8[|] | d8`. A note
//    that can carry no beam, a quarter or a rest, absorbs the '[' wherever the caret is,
//    with the reason in the status bar: `c4[]` drew nothing and said nothing. This narrows
//    rule 22 for a note whose length is known, the bars before read for one that inherits
//    it (rule 20); where it cannot be read it keeps its pair. A rest absorbs a '<' no more
//    than it did.
//
// Rules 14–23 and 25 move TEXT and never the CARET: the mark or digit travels to the
// slot it belongs in and the cursor keeps the position it was pressed at (see
// stayPut), because a correction to what was typed is not a request to go
// somewhere. Octave marks stay reachable from wherever the caret rests and stack
// there (`c4|` + "'" + "'" → `c''4|`), the slot being re-read off the note each
// time rather than remembered from the caret. Durations read the caret once, and
// only to break a tie: right after the digits a valid extension wins (rule 17),
// and elsewhere the digit itself decides (rule 18).
//
// A caret INSIDE a chord is pointing at a member (`<c, e g>`, `<c 3 5>` — the
// spaced digits are scale degrees), and one past the note's core is in its
// annotations (`@figuredBass(6,4)`); both are left as typed, but for what is the
// whole chord's (rule 33).
//
// The search for both the following note and the unresolved ')' is bounded by
// the innermost `{ … }` block, so an auto-placed ')' never leaves the part (or
// voice) the '(' was typed in, let alone its section. Unlike chords, a slur DOES
// cross barlines, so measure bounds are not used. A '(' glued to a name is an
// annotation's argument list (`@finger(3)`), never a slur, and is left alone — as is
// one inside a string or a comment.
//
// Deleting a lone '<' or '>' deliberately does NOT delete its partner: an
// orphaned end is how a chord's RANGE is changed (delete the '>', retype it
// after more notes — rules 6/7 then pair the retyped end with the orphan
// instead of adding brackets). Only the '<<'⇄'<' / '>>'⇄'>' promotions watch
// deletions.
//
// "Matching" honors nested chord members (`<< c <e g> … >>`) by depth counting
// and never crosses a measure boundary ('|', '{', '}'). An end that is already
// consistent is left alone, as is anything that would make a triple bracket.

// The note token a typed '<' wraps: a pitch letter with its glued accidental
// letters (cis, des, bd …) and octave marks. The duration and dots are NOT part
// of a chord member — they belong AFTER the closing '>' — so they stay outside:
// typing '<' before `c4` yields `<c>4`.
const NOTE_TOKEN = /^[a-g][a-z]*[',]*/;

// A complete note EVENT as written: a pitch (letter + accidental spelling +
// octave marks) or a rest, plus the duration and dots glued to it. Anchored, and
// every caller checks that a word character does NOT follow, so `clef`, `bass`
// and `rightHand` can never pose as notes.
const NOTE_EVENT = /^(?:(?:[ae]s(?:es)?|[a-g](?:isis|eses|is|es)?)[',]*|[rsR])(?:[0-9]+\.*)?/;

/** Where the `chord(…)` / `diagram(…)` ITEM beginning at `i` — a chord from a shape,
 * GRAMMAR §8, whose tail is a chord's: duration, dots, post-events — has its `)`: just
 * past it. -1 when no item begins there: another word, an `@chord(…)` mark's word, or an
 * item still unclosed before `end` (the walk reads that as the barrier it always did).
 * The '(' may follow the word after a space, as the parser allows; a symbol's own
 * `(…)` nests inside (`chord(C7(b9) x32310)`). */
function shapeItemClose(text: string, i: number, end: number): number {
    const word = text[i] === 'c' ? 'chord' : text[i] === 'd' ? 'diagram' : null;
    if (!word || !text.startsWith(word, i) || text[i - 1] === '@' || isWordChar(text[i - 1])) { return -1; }
    let j = i + word.length;
    while (j < end && (text[j] === ' ' || text[j] === '\t')) { j++; }
    if (text[j] !== '(') { return -1; }
    for (let depth = 0; j < end; j++) {
        if (text[j] === '(') { depth++; }
        else if (text[j] === ')' && --depth === 0) { return j + 1; }
    }
    return -1;
}

// ⚠️ PER-CHARACTER TESTS ARE CHARACTER COMPARISONS, NOT REGEXES. The walks below
// look at every character of the block before the caret, and a regex `.test()`
// per character — a matcher call, and for a literal an allocation, each — was
// most of what a keystroke cost: 8–25 ms at the end of a 1000-bar block
// (2026-09-04, owner report of a sluggish editor). The same tests as
// comparisons are well under a millisecond. The one exception is kept exact:
// `\s` matches the Unicode spaces too, so a character above ASCII falls through
// to the regex.
const isSpace = (c: string | undefined): boolean =>
    c !== undefined && (c === ' ' || c === '\n' || c === '\r' || c === '\t'
        || (c > '~' && /\s/.test(c)) || c === '\f' || c === '\v');
const isDigit = (c: string | undefined): boolean => c !== undefined && c >= '0' && c <= '9';
const isOctaveMark = (c: string | undefined): boolean => c === "'" || c === ',';
/** A character of a word — a keyword's, a phrase name's: what a note's letters
 * must NOT run into, or `clef` and `bass` would pose as notes. */
const isWordChar = (c: string | undefined): boolean =>
    c !== undefined && ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || isDigit(c) || c === '_');
/** A character of an annotation's name: `@finger`, `@text-above`, `@fig_2`. */
const isNameChar = (c: string | undefined): boolean => isWordChar(c) || c === '-';
/** A string number's digit: the lexer reads `\1`–`\9` (Lexer.cs, StringNumber). */
const isStringDigit = (c: string | undefined): boolean => c !== undefined && c >= '1' && c <= '9';

// Characters that sit BETWEEN note events — barlines and repeat marks, beam and
// volta brackets, ties, other slur marks, and the bare numbers of a volta or a
// `:|*N` repeat count. A slur spans all of them.
const isBetweenEvents = (c: string): boolean =>
    c === '|' || c === ':' || c === '.' || c === '*' || c === '[' || c === ']' || c === '~'
    || c === '(' || c === ')' || c === '-' || isDigit(c);

// The pitch letters an octave mark attaches to: the note name with its glued
// accidental spelling. The marks go after these and BEFORE the duration.
// `es`, `as` and their doubles `eses`, `ases` are names too, the contracted flats.
const PITCH_LETTERS = /^(?:[ae]s(?:es)?|[a-g](?:isis|eses|is|es)?)/;

// Every DurationBase there is (GRAMMAR.md §Duration). Tested as a MEMBER for
// what gets written (rule 17), and — for a single digit — as a PREFIX for
// whether the key can mean a duration at all (5, 7, 9, 0 cannot: rule 18b).
// Dots and a ':' tremolo are separate slots.
const DURATIONS = ['1', '2', '4', '8', '16', '32', '64', '128'];
const isDurationPrefix = (digits: string) => DURATIONS.some(d => d.startsWith(digits));
// ⚠️ The two tests disagree, for one digit, on exactly 3 and 6: nothing sounds
// for six, so a typed '6' can only ever be reaching for 16 or 64.
const isDuration = (digits: string) => DURATIONS.includes(digits);

// A mid-music command, which changes context between two notes without being one
// — a slur spans it, so the scan for the following note skips the whole command
// (its operands included, or `key g major` would offer 'g' as the note).
const MID_MUSIC_COMMAND =
    /^(?:clef\s+[A-Za-z_][A-Za-z0-9_]*|key\s+(?:[ae]s(?:es)?|[a-g](?:isis|eses|is|es)?)\s+[A-Za-z]+|time\s+[0-9]+(?:\s*\+\s*[0-9]*)*\s*\/\s*[0-9]*|partial\s+[0-9]+\.*|octave\s+[A-Za-z0-9]+|break)(?![A-Za-z0-9_])/;

// The insertions this module reacts to — the pairs VS Code auto-closes included.
// Checked BEFORE the document text is read, so an ordinary letter, a space or a
// paste never pays for a full getText().
const SMART_INSERTS = new Set(['<', '<>', '>', '(', '()', ')', "'", ',', '.', '~', '[', '[]', ']', '\\', '@', '#']);

// The durations that carry a flag, and so can be beamed. A note that spells no
// duration inherits the running one — `c8 d e f` beams all four and only the
// first says '8' — so a beam run can only be read with the measure's running
// value carried along.
const BEAMABLE = new Set([8, 16, 32, 64, 128]);
export const isSmartInsert = (t: string) => SMART_INSERTS.has(t) || /^[0-9]$/.test(t);

/** The keys whose keystroke is decided as a TypePlan on the text WITHOUT it —
 * the ones planFor answers for. The rest (the brackets, the tie) are decided on
 * the text WITH the keystroke, by insertionPlan. */
export const isPlannedKey = (t: string) => t.length === 1 && ("',.\\@#".includes(t) || /^[0-9]$/.test(t));

/** One replacement in the document as it stands: `del` characters at `at` give
 * way to `ins`. Either half may be absent. */
export interface Edit { at: number, del?: number, ins?: string }

/** What a keystroke decided on the text WITH it does: the edits, in the current
 * text's offsets, and where the caret ends up in the FINISHED text — or no
 * caret at all, when the keystroke's own caret (wherever VS Code left it) is
 * the right one and only the text changes. */
export interface FixPlan { edits: Edit[], caret?: number, what: string, hint?: string, select?: number }

/** What a typed octave mark or duration digit does to the text, decided ENTIRELY
 * on the text as it stands WITHOUT that keystroke.
 *
 * That framing is what lets one decision serve both routes into this module. The
 * `type` interception has the pre-keystroke text in hand already; the
 * onDidChangeTextDocument fallback reconstructs it. Neither can be decided on the
 * text WITH the keystroke in it — a mark parked mid-note splits the very token
 * that has to be read (`c|2` + "'" reads as `c`, `'`, `2` and hides the note
 * `c2`) — so both want the same view, and now compute the same answer from it.
 *
 * `at`/`del`/`ins` replace one span; `caret` is the finished text's offset for
 * the cursor. A plan whose `ins` equals what it replaces is a NO-OP: the
 * keystroke is absorbed and nothing is edited at all — unless it carries a
 * `select`, the number of characters from `caret` to leave SELECTED, which is
 * how a keystroke that changes no text still offers something to retype
 * (rule 24a). */
export interface TypePlan {
    at: number, del: number, ins: string, caret: number, what: string, select?: number,
    /** A short message for the status bar — set when the keystroke was
     * absorbed for a reason the typist cannot see on the page (rule 18b). */
    hint?: string,
}

/** The characters whose keys are intercepted, mapped to what they plan — and
 * '@', which is not intercepted but is decided the same way (rule 27). */
export function planFor(ch: string, before: string, offset: number): TypePlan | null {
    if (inSettingsBlock(before, offset)) { return null; }
    if (ch === "'" || ch === ',') { return octaveMarkPlan(before, offset, ch); }
    if (ch === '.') { return dotPlan(before, offset); }
    if (ch === '\\') { return stringNumberPlan(before, offset); }
    if (ch === '@') { return annotationPlan(before, offset); }
    if (ch === '#') { return sharpPlan(before, offset); }
    if (/^[0-9]$/.test(ch)) { return durationPlan(before, offset, ch); }
    return null;
}

/** What an insertion of `typed` at `offset` does, the document ALREADY holding
 * it — the change-event route's dispatch, for the keys that are decided on the
 * text with the keystroke in it: the chord brackets, the slur and beam marks
 * and the tie, each alone or as the pair VS Code auto-closed it into. */
export function insertionPlan(typed: string, text: string, offset: number): FixPlan | null {
    if (inSettingsBlock(text, offset)) { return null; }
    switch (typed) {
        case '<': return chordOpenPlan(text, offset);
        case '<>': return chordAutoClosePlan(text, offset);
        case '>': return chordClosePlan(text, offset);
        case '(': return slurOpenPlan(text, offset, false);
        case '()': return slurOpenPlan(text, offset, true);
        case ')': return slurClosePlan(text, offset);
        case '~': return tiePlan(text, offset);
        case '[': return beamOpenPlan(text, offset, false);
        case '[]': return beamOpenPlan(text, offset, true);
        case ']': return beamClosePlan(text, offset);
        case ' ': return autoBarlinePlan(text, offset);
        default: return null;
    }
}

/** What a one-character deletion at `offset` does — `deleted` is the character
 * that went, `text` the document without it and `oldText` the document as it
 * was. Only the chord brackets watch deletions (rules 3 and 5). */
export function deletionPlan(deleted: string, text: string, oldText: string, offset: number): FixPlan | null {
    if (deleted === '<') { return chordDeleteOpenPlan(text, oldText, offset); }
    if (deleted === '>') { return chordDeleteClosePlan(text, oldText, offset); }
    return null;
}

/** The one span [lo, hi) of `text` that carries out `edits`, rebuilt as `out`,
 * with the caret (and a selection of `selectLen` characters from it) located
 * INSIDE that span — the arithmetic behind the single snippet insertion that
 * applies a fix and places the caret in one operation.
 *
 * `edits` and `caret` are offsets into the document as it stands NOW, except
 * that `caret` is where the caret should end up in the FINISHED text. Every
 * position below `lo` is untouched by definition, so the two agree there and
 * the tabstop can be placed by simple subtraction. */
export interface ComposedFix { lo: number, hi: number, out: string, caretIn: number, selectLen: number }

export function composeFix(text: string, edits: Edit[], caret: number, selectLen = 0): ComposedFix {
    let lo = Infinity;
    let hi = -Infinity;
    for (const e of edits) {
        lo = Math.min(lo, e.at);
        hi = Math.max(hi, e.at + (e.del ?? 0));
    }
    // The span [lo, hi) rebuilt with every edit applied — one replacement, so
    // the edits can never half-land or overlap. Where a delete and an insert
    // share an offset — which is every keystroke replaced in place — the INSERT
    // goes first: taking the deletion first would step the cursor past the text
    // the insert then copies again, emitting it twice.
    const ordered = [...edits].sort((a, b) =>
        a.at - b.at || (a.ins ? 0 : 1) - (b.ins ? 0 : 1));
    let out = '';
    let i = lo;
    for (const e of ordered) {
        out += text.slice(i, e.at);
        if (e.ins) { out += e.ins; }
        i = Math.max(i, e.at + (e.del ?? 0));
    }
    out += text.slice(i, hi);

    // A tabstop can only be placed INSIDE the replaced span, and the caret is
    // often outside it — an inserted '(' three notes back leaves a one-character
    // span and a caret at the far end. Grow the span until it reaches, copying
    // the text on the way; unchanged text costs nothing to replace with itself.
    let caretIn = caret - lo;
    while (caretIn + selectLen > out.length && hi < text.length) { out += text[hi]; hi++; }
    while (caretIn < 0 && lo > 0) { lo--; out = text[lo] + out; caretIn++; }
    caretIn = Math.max(0, Math.min(out.length, caretIn));
    selectLen = Math.min(selectLen, out.length - caretIn);
    return { lo, hi, out, caretIn, selectLen };
}

/** The single replacement that carries out `plan` — decided on the text WITHOUT
 * the keystroke — on a document that ALREADY holds it at `offset`: the fallback
 * route, used when the key was not intercepted. The typed character is removed
 * and the plan's span rewritten in ONE replacement, so the two can overlap
 * freely (a digit typed inside the digit run is exactly that case). */
export function afterKeystrokeEdit(text: string, offset: number, plan: TypePlan): Edit {
    const lo = Math.min(plan.at, offset);
    const hi = Math.max(plan.at + plan.del, offset);
    const before = text.slice(0, offset) + text.slice(offset + 1);
    const replacement =
        before.slice(lo, plan.at) + plan.ins + before.slice(plan.at + plan.del, hi);
    return { at: lo, del: hi + 1 - lo, ins: replacement };
}

/** What carrying out `plan` on a document that does NOT hold the keystroke
 * comes to — the intercepted route. Nothing was inserted at the cursor, so
 * there is no keystroke to take back out; a plan that changes no text is
 * either a selection (rule 24a) or absorbed outright. */
export type TypedKeyOutcome =
    | { kind: 'select', caret: number, select: number }
    | { kind: 'absorbed' }
    | { kind: 'fix', edits: Edit[], caret: number, select: number };

export function typedKeyOutcome(before: string, offset: number, plan: TypePlan): TypedKeyOutcome {
    if (plan.ins === before.slice(plan.at, plan.at + plan.del)) {
        if (plan.select) { return { kind: 'select', caret: plan.caret, select: plan.select }; }
        if (plan.caret === offset) { return { kind: 'absorbed' }; }
    }
    return {
        kind: 'fix',
        edits: [{ at: plan.at, del: plan.del, ins: plan.ins }],
        caret: plan.caret, select: plan.select ?? 0,
    };
}

/** One key typed at SEVERAL carets at once (rule 30): each caret gets the aid
 * it would get alone, decided on the same pre-keystroke text, and the results
 * are carried out together — one edit, one undo step.
 *
 * `intercepted` is the edit list for the document WITHOUT the keystrokes (the
 * key binding's route); `afterKeystroke` the list for the document that
 * already holds one `ch` at every caret (the change-event route). Both reach
 * the same text, and `carets` are the finished text's offsets, in the order of
 * `offsets`. A caret the key plans nothing for simply gets `ch` there.
 *
 * null when no caret has an aid — ordinary typing is then already right — or
 * when two carets' rewrites would OVERLAP (two carets on one note): there is
 * no single answer for that, so the key is typed as pressed at every caret. */
export interface MultiCursorPlan {
    intercepted: Edit[], afterKeystroke: Edit[],
    carets: { caret: number, select: number }[], what: string[], hints: string[],
}

export function multiCursorPlan(ch: string, before: string, offsets: number[]): MultiCursorPlan | null {
    const order = offsets.map((offset, k) => ({ offset, k })).sort((a, b) => a.offset - b.offset);
    const spans: { lo: number, hi: number, out: string, caret: number, select: number, planned: boolean }[] = [];
    const what: string[] = [];
    const hints: string[] = [];
    for (const { offset } of order) {
        const plan = planFor(ch, before, offset);
        if (!plan) {
            spans.push({ lo: offset, hi: offset, out: ch, caret: offset + 1, select: 0, planned: false });
            continue;
        }
        // The same one-span reading afterKeystrokeEdit makes: the plan's span
        // widened to take in the caret, rebuilt without the keystroke.
        const lo = Math.min(plan.at, offset);
        const hi = Math.max(plan.at + plan.del, offset);
        const out = before.slice(lo, plan.at) + plan.ins + before.slice(plan.at + plan.del, hi);
        spans.push({ lo, hi, out, caret: plan.caret, select: plan.select ?? 0, planned: true });
        what.push(plan.what);
        if (plan.hint) { hints.push(plan.hint); }
    }
    if (!spans.some(s => s.planned)) { return null; }
    for (let i = 1; i < spans.length; i++) {
        // Touching counts as overlapping: two rewrites meeting at one offset
        // have no order to be applied in.
        if (spans[i].lo <= spans[i - 1].hi) { return null; }
    }

    const intercepted: Edit[] = [];
    const afterKeystroke: Edit[] = [];
    const sortedCarets: { caret: number, select: number }[] = [];
    let shift = 0;
    spans.forEach((s, i) => {
        // `i` keystrokes stand before this caret in the document that holds them.
        if (s.out !== before.slice(s.lo, s.hi)) {
            intercepted.push({ at: s.lo, del: s.hi - s.lo, ins: s.out });
        }
        if (s.planned) {
            afterKeystroke.push({ at: s.lo + i, del: s.hi - s.lo + 1, ins: s.out });
        }
        // Each caret is in the text with only its own span rewritten; every
        // span before it moves it by that span's change in length.
        sortedCarets.push({ caret: s.caret + shift, select: s.select });
        shift += s.out.length - (s.hi - s.lo);
    });
    const carets: { caret: number, select: number }[] = new Array(offsets.length);
    order.forEach(({ k }, i) => { carets[k] = sortedCarets[i]; });
    return { intercepted, afterKeystroke, carets, what, hints };
}

/** Where the caret belongs when a keystroke was RELOCATED rather than accepted
 * where it was pressed: exactly where the typist left it.
 *
 * The marks that travel — an octave mark into its slot, a digit into the
 * duration — are corrections to the TEXT, not requests to move the cursor, and
 * moving it makes the editor feel like it is typing back. So the caret keeps the
 * position it had BEFORE the keystroke (`at`, in the text without it), adjusted
 * only for characters the rewrite added or removed IN FRONT of it: text sliding
 * under a cursor is not the cursor moving.
 *
 * `spanAt` is where the rewritten run starts, `oldLen`/`newLen` its length before
 * and after — all in the pre-keystroke text, which is what every caller computes
 * in. A caret at or before the run's start does not move; one past its end shifts
 * by the length change; one INSIDE it is clamped to the rewritten run, which is
 * as close to "unmoved" as a caret in text that no longer exists can be.
 *
 * ⚠️ A keystroke that ALREADY lands in its slot never reaches here — those return
 * early and are typed the ordinary way, carrying the caret past the character as
 * typing does. `c1|` + '6' → `c16|` is that case; `c1.|` + '2' → `c2.|` is this
 * one, where the digit travelled and the caret did not. */
export function stayPut(at: number, spanAt: number, oldLen: number, newLen: number): number {
    if (at <= spanAt) { return at; }
    if (at >= spanAt + oldLen) { return at + newLen - oldLen; }
    return Math.min(at, spanAt + newLen);
}

/** The measure bounds around `at`: (start, end) offsets between '|'/'{'/'}'. */
function measureBounds(text: string, at: number): [number, number] {
    let start = 0;
    for (let i = at - 1; i >= 0; i--) {
        const c = text[i];
        if (c === '|' || c === '{' || c === '}') { start = i + 1; break; }
    }
    let end = text.length;
    for (let i = at; i < text.length; i++) {
        const c = text[i];
        if (c === '|' || c === '{' || c === '}') { end = i; break; }
    }
    return [start, end];
}

/** True when the measure span [from, end) holds a '>' that no '<' inside the
 * span opens — an unresolved close a just-typed '<' will pair with, so no
 * automatic '>' should be added for it. */
function hasUnresolvedClose(text: string, from: number, end: number): boolean {
    let depth = 0;
    for (let i = from; i < end; i++) {
        const c = text[i];
        if (c === '<') { depth++; }
        else if (c === '>') {
            if (depth === 0) { return true; }
            depth--;
        }
    }
    return false;
}

/** The offset of the matching close ('>') for an opener whose body starts at
 * `from`, skipping nested '<…>' members by depth; -1 when the measure has none. */
function findClose(text: string, from: number, end: number): number {
    let depth = 0;
    for (let i = from; i < end; i++) {
        const c = text[i];
        if (c === '<') { depth++; }
        else if (c === '>') {
            if (depth > 0) { depth--; }
            else { return i; }
        }
    }
    return -1;
}

/** The offset of the matching opener ('<') for a close whose body ends at
 * `from` (exclusive), skipping nested members; -1 when the measure has none. */
function findOpen(text: string, from: number, start: number): number {
    let depth = 0;
    for (let i = from - 1; i >= start; i--) {
        const c = text[i];
        if (c === '>') { depth++; }
        else if (c === '<') {
            if (depth > 0) { depth--; }
            else { return i; }
        }
    }
    return -1;
}

/** The innermost `{ … }` block around `at`, as (start, end) offsets. A slur
 * closes inside the part/voice block it opened in — which is nested in the
 * section, so the bound is at least as tight as "the same section" everywhere. */
function blockBounds(text: string, at: number): [number, number] {
    let start = 0;
    for (let i = at - 1, depth = 0; i >= 0; i--) {
        const c = text[i];
        if (c === '}') { depth++; }
        else if (c === '{') {
            if (depth === 0) { start = i + 1; break; }
            depth--;
        }
    }
    let end = text.length;
    for (let i = at, depth = 0; i < text.length; i++) {
        const c = text[i];
        if (c === '{') { depth++; }
        else if (c === '}') {
            if (depth === 0) { end = i; break; }
            depth--;
        }
    }
    return [start, end];
}

/** Where a walk that only needs the events AROUND the caret at `offset` may
 * start: just after the nearest barline before it that is not inside a string
 * or a comment, or `blockStart` when there is none.
 *
 * A '|' cannot sit inside a note, a chord or an annotation's arguments, so the
 * walk from `blockStart` is at a token boundary there and reads the same events
 * from there on — the walk keeps no state between tokens. That is what makes a
 * keystroke cost the size of a BAR and not of the block: read from the block's
 * start, a key at the end of a 1000-bar block cost 8–25 ms, and 3–13 ms even
 * with the character tests made cheap (2026-09-04, owner report of a sluggish
 * editor). The bar it costs now is a few notes.
 *
 * ⚠️ Only for readers that want the event the caret is ON. One that reaches
 * BACK for earlier events (precedingNote) has to allow for them lying in the
 * bar before. */
function walkStart(text: string, blockStart: number, offset: number): number {
    for (let i = offset - 1; i >= blockStart; i--) {
        if (text[i] === '|' && !inStringOrComment(text, i + 1)) { return i + 1; }
    }
    return blockStart;
}

/** The offset of the first ')' in [from, end) that no '(' inside the span opens
 * — the end of the slur that is already open at `from`, and the one a just-typed
 * '(' would pair with. -1 when there is none. An annotation's `(args)` is
 * balanced, so it neither hides nor fakes one. */
function unresolvedSlurClose(text: string, from: number, end: number): number {
    let depth = 0;
    for (let i = from; i < end; i++) {
        const c = text[i];
        if (c === '(') { depth++; }
        else if (c === ')') {
            if (depth === 0) { return i; }
            depth--;
        }
    }
    return -1;
}

const hasUnresolvedSlurClose = (text: string, from: number, end: number) =>
    unresolvedSlurClose(text, from, end) >= 0;

/** Past the `@annotation`s glued to the note ending at `i` — name, any
 * `(args)`, and a `.up` / `.down` placement suffix — and past a tab's `\N`
 * string number, which the parser reads in the same post-event list as the
 * `@`s and in any order with them — so a ')' lands after the whole note item
 * rather than between the note and its own markings.
 *
 * ⚠️ The string number was not read here until 2026-09-03 (owner report): in
 * `c\3 d` the walk ended the note at `c`, met `\3` as a BARRIER, and every mark
 * typed on that note — '(' , '[' and their closes — found "no note ahead" and
 * did nothing. The lexer's rule is the one used: a backslash directly followed
 * by a digit 1–9 (Lexer.cs, StringNumber). */
function skipAnnotations(text: string, i: number, end: number): number {
    while (text[i] === '@' || (text[i] === '\\' && isStringDigit(text[i + 1]))) {
        i = text[i] === '\\' ? i + 2 : skipAnnotation(text, i, end);
    }
    return i;
}

/** Past ONE `@annotation` starting at `i`: its name, any `(args)` and a
 * `.up` / `.down` placement suffix. Nothing past `end` is read. */
function skipAnnotation(text: string, i: number, end: number): number {
    let k = i + 1;
    while (k < end && isNameChar(text[k])) { k++; }
    if (text[k] === '(') {
        let depth = 1;
        for (k++; k < end && depth > 0; k++) {
            if (text[k] === '(') { depth++; }
            else if (text[k] === ')') { depth--; }
        }
    }
    if (k + 3 <= end && text.startsWith('.up', k)) { return k + 3; }
    if (k + 5 <= end && text.startsWith('.down', k)) { return k + 5; }
    return k;
}

/** The tab string number glued to the note whose core ends at `from` — the `\`
 * of its `\N` — read across everything the parser lets stand between the note
 * and it: `@` annotations and the slur, tie and beam marks (`g')\2` is legal,
 * the post-events being unordered). `digit` says whether the N is there yet; a
 * bare `\` is one still waiting for it (rules 24a, 25). null when the note has
 * none. Whitespace or anything else ends the note, so the scan is short. */
function stringNumberAt(text: string, from: number): { at: number, digit: boolean } | null {
    const item = postEventRun(text, from).find(e => e.kind === 'string');
    return item ? { at: item.at, digit: item.end - item.at === 2 } : null;
}

/** THE CANONICAL ORDER OF A NOTE'S POST-EVENTS — what every smart key writes, so
 * that one shape reaches the page whatever order the marks were typed in and
 * `\3~`, `)~`, `([` can be searched for (owner decision, 2026-09-03).
 *
 * From the note outward, by how much music the mark spans: the string number
 * and the `@` annotations belong to this note alone; a beam stays inside the
 * bar; a slur spans a phrase; and the tie stands between the two notes it
 * joins, so it goes last, next to its partner. What ENDS on the note is written
 * before what BEGINS on it (`d4)(`), and the brackets nest — slur outside, beam
 * inside — so `c8([ d e f])` reads like parenthesised code:
 *
 *     core  \N  @…  ]  )  (  [  ~
 *
 * The parser reads the post-events unordered (LILYPOND-REF: lily/parser.yy
 * post_events), so this is a writing convention and not a constraint: text in
 * another order is left as it is, and a new mark simply goes after the last
 * item that ranks at or below it — which nudges `c4(~` + '[' to `c4([~`. */
export type PostEventKind = 'string' | 'annotation' | ']' | ')' | '(' | '[' | '~';
export const POST_EVENT_RANK: Record<PostEventKind, number> =
    { string: 0, annotation: 1, ']': 2, ')': 3, '(': 4, '[': 5, '~': 6 };

/** The post-events glued to the note whose core ends at `from`, in source
 * order, each as [at, end). A `\` still waiting for its digit is a 'string'
 * item of length 1. Whitespace or anything else ends the note. */
export function postEventRun(text: string, from: number): { kind: PostEventKind, at: number, end: number }[] {
    const run: { kind: PostEventKind, at: number, end: number }[] = [];
    for (let i = from; i < text.length;) {
        const end = postEventItemEnd(text, i);
        if (end < 0) { break; }
        const c = text[i];
        run.push({ kind: c === '\\' ? 'string' : c === '@' ? 'annotation' : c as PostEventKind, at: i, end });
        i = end;
    }
    return run;
}

/** The end of the post-event item that starts at `i` — a `\N` (or a bare `\`
 * still waiting for its digit), an `@annotation`, or one slur, beam or tie
 * mark — or -1 when `i` starts none, which is what ends a run. */
function postEventItemEnd(text: string, i: number): number {
    const c = text[i];
    if (c === '\\') { return isStringDigit(text[i + 1]) ? i + 2 : i + 1; }
    if (c === '@') { return skipAnnotation(text, i, text.length); }
    if (c === '(' || c === ')' || c === '~' || c === '[' || c === ']') { return i + 1; }
    return -1;
}

/** Where the post-event run starting at `from` ends — `from` itself when there
 * is none. The same reading as postEventRun's, without building the items:
 * this is asked of EVERY event the walk passes on its way to the caret. */
function postEventsEnd(text: string, from: number): number {
    for (let i = from; ;) {
        const end = postEventItemEnd(text, i);
        if (end < 0) { return i; }
        i = end;
    }
}

/** Where a new post-event of `kind` goes on the note whose core ends at
 * `coreEnd`: after the last mark already there that ranks at or below it, so
 * the run stays in the canonical order. */
export function postEventSlot(text: string, coreEnd: number, kind: PostEventKind): number {
    let slot = coreEnd;
    for (const item of postEventRun(text, coreEnd)) {
        if (POST_EVENT_RANK[item.kind] <= POST_EVENT_RANK[kind]) { slot = item.end; }
    }
    return slot;
}

/** The mark of `kind` already on the note whose core ends at `coreEnd`, or
 * undefined — the question "does this note already open a slur?" asked of the
 * run rather than of the one character after the note, where it used to be
 * asked and where a `~` or a `\3` in front of the '(' hid it. */
function postEventOn(text: string, coreEnd: number, kind: PostEventKind) {
    return postEventRun(text, coreEnd).find(e => e.kind === kind);
}

/** Where the core of the note event [start, end) ends — the slot the
 * post-events hang off. Falls back to the event's end for anything noteSlots
 * cannot read. */
function coreEndOf(text: string, event: { start: number, end: number }): number {
    return noteSlots(text, event.start, event.end)?.coreEnd ?? event.end;
}

/** The pitch MEMBER of a chord the caret at `offset` is on — inside the `<…>`,
 * on the letters, the octave marks or the member's own glued `@`s and `\N` — as
 * the offset where that member's core (letters + octave marks) ends; null when
 * the caret is not inside a chord, or is on a degree (`<c 3 5>`), a space, the
 * brackets, or inside a member annotation's argument list. A chord's members
 * carry their own string number and annotations (the parser's chord_body
 * post-events: `<c\3 e\2>`, `<c@finger(1) e>`), so a '\' or '@' typed on one
 * belongs to that member and not to the chord (rule 29). */
function chordMemberAtCaret(text: string, offset: number): number | null {
    return chordMemberHit(text, offset)?.core ?? null;
}

/** chordMemberAtCaret's reading in full: the member's core end and its chord.
 *
 * ⚠️ A WALK, asked by keys that have just had one answer "not on a note" — which is
 * also the answer on every space and in every header. The digit and the dot ask
 * mayBeInChord first, so only a caret really after a '<' pays for a second walk. */
function chordMemberHit(text: string, offset: number)
    : { start: number, core: number, chord: { start: number, end: number } } | null {
    const [blockStart, blockEnd] = blockBounds(text, offset);
    for (const event of musicEvents(text, walkStart(text, blockStart, offset), blockEnd)) {
        if (!event.note || postEventEnd(text, event) < offset) { continue; }
        if (event.start > offset || text[event.start] !== '<') { return null; }
        const arpeggio = text[event.start + 1] === '<';
        const bodyStart = event.start + (arpeggio ? 2 : 1);
        let close = bodyStart;
        for (let depth = 0; close < event.end; close++) {
            if (text[close] === '<') { depth++; }
            else if (text[close] === '>') {
                if (depth === 0) { break; }
                depth--;
            }
        }
        for (let k = bodyStart; k < close;) {
            if (isSpace(text[k])) { k++; continue; }
            const m = PITCH_LETTERS.exec(text.slice(k, close));
            if (!m) {
                while (k < close && !isSpace(text[k])) { k++; } // a degree, a nested chord
                continue;
            }
            let core = k + m[0].length;
            while (core < close && isOctaveMark(text[core])) { core++; }
            const run = postEventRun(text, core);
            const end = run.length > 0 ? run[run.length - 1].end : core;
            if (offset >= k && offset <= end) {
                return insideAnnotationArgs(text, core, offset) ? null
                    : { start: k, core, chord: { start: event.start, end: event.end } };
            }
            k = Math.max(end, k + 1);
        }
        return null;
    }
    return null;
}

/** Whether a '<' stands open before `offset` in its bar: back over the characters
 * to the nearest bracket or bar line, a few at most, with no walk and no allocation. A
 * nested chord's '>' answers no, and the key is typed as pressed there, as it was. */
function mayBeInChord(text: string, offset: number): boolean {
    for (let i = offset - 1; i >= 0; i--) {
        const c = text[i];
        if (c === '<') { return true; }
        if (c === '>' || c === '|' || c === '{' || c === '}') { return false; }
    }
    return false;
}

/** Where the note event's glued post-events end — the far end of what a caret
 * can be "on" for that note. musicEvents ends an event after its `@`s and `\N`
 * only; the slur, tie and beam marks are read here.
 *
 * Read on from the event's END, not from its core: the walk stopped at an item
 * boundary of the same run, so the two readings end at the same place, and
 * this one costs no noteSlots. It used to go through coreEndOf, which put a
 * regex on a slice under every event before the caret — the bulk of the 8–25 ms
 * a keystroke cost at the end of a long block (2026-09-04). */
function postEventEnd(text: string, event: { start: number, end: number }): number {
    return postEventsEnd(text, event.end);
}

/** One step of a music walk: a note EVENT with its offsets, or a BARRIER —
 * anything the scan cannot positively identify as a note (a keyword, a phrase
 * reference, a nested block, an unclosed chord). Trivia a slur spans — barlines,
 * beams, ties, other slur marks, comments, mid-music commands — is not reported. */
type MusicEvent = { note: true, start: number, end: number } | { note: false };

/** Past a nested `{ … }` (a tuplet's, grace's or repeat's body), which the walk
 * treats as one opaque item rather than descending into it. */
function skipBlock(text: string, i: number, end: number): number {
    for (let depth = 0; i < end; i++) {
        if (text[i] === '{') { depth++; }
        else if (text[i] === '}') {
            depth--;
            if (depth === 0) { return i + 1; }
        }
    }
    return end;
}

/** Walks the music in [from, end), yielding each note event — a pitch/rest or a
 * chord/arpeggio with its duration, trailing octave marks and annotations — and
 * a barrier for everything else. Both slur ends read this one walk, so they
 * agree on what a "note" is and on what they refuse to reach across. */
function* musicEvents(text: string, from: number, end: number, bareDurations = false): Generator<MusicEvent> {
    let i = from;
    while (i < end) {
        const c = text[i];
        if (bareDurations && isDigit(c)) {
            // A BARE DURATION (`bes8 8 8 8`, GRAMMAR §8.2 BareDuration): the previous
            // event again at this length — spaced from what is before it (a glued
            // number is that item's own duration) and not running into a word. Only
            // rule 32 asks for it; the marks' rules keep reading it as a barrier.
            const prev = text[i - 1];
            let j = i;
            while (j < end && isDigit(text[j])) { j++; }
            while (j < end && text[j] === '.') { j++; }
            if ((prev === undefined || isSpace(prev) || prev === '|' || prev === '{')
                && !(j < end && (isWordChar(text[j]) || isOctaveMark(text[j])))) {
                const bareEnd = skipAnnotations(text, j, end);
                yield { note: true, start: i, end: bareEnd };
                i = bareEnd;
                continue;
            }
        }
        if (isSpace(c) || isBetweenEvents(c)) { i++; continue; }
        if (c === '/' && text[i + 1] === '/') {
            while (i < end && text[i] !== '\n') { i++; }
            continue;
        }
        if (c === '/' && text[i + 1] === '*') {
            for (i += 2; i < end && !(text[i] === '*' && text[i + 1] === '/'); i++) { /* skip */ }
            i += 2;
            continue;
        }
        if (c === '/') {
            // A SLASH NOTE (`/4`, `/8.~`): a pitchless note, rhythm notation
            // (GRAMMAR §8.2 SlashNote). Only a slash that STANDS ALONE is one —
            // the other spellings of '/' are glued to what is before them
            // (`tuplet 3/2`, a chord entry's `c/g`; `time 4/4` never gets here,
            // MID_MUSIC_COMMAND takes it whole — an additive `time 3+2/8` too, and
            // one half typed, `time 2+/2`: the owner typed 3 there and got `2+/32`,
            // 2026-10-16) — and like a note it may not
            // run into a word.
            const prev = text[i - 1];
            let j = i + 1;
            while (j < end && isDigit(text[j])) { j++; }
            while (j < end && text[j] === '.') { j++; }
            if (!isWordChar(prev) && prev !== '/' && prev !== '*'
                && !(j < end && (isWordChar(text[j]) || isOctaveMark(text[j]) || text[j] === '/'))) {
                const slashEnd = skipAnnotations(text, j, end);
                yield { note: true, start: i, end: slashEnd };
                i = slashEnd;
                continue;
            }
        }
        if (c === '<') {
            // A chord `<c e g>4` or an arpeggio `<< c e g >>2`; members may nest.
            const arpeggio = text[i + 1] === '<';
            let j = i + (arpeggio ? 2 : 1);
            for (let depth = 0; j < end; j++) {
                if (text[j] === '<') { depth++; }
                else if (text[j] === '>') {
                    if (depth === 0) { break; }
                    depth--;
                }
            }
            if (j >= end) { yield { note: false }; return; } // unclosed
            j++;                                                        // past '>'
            if (arpeggio && text[j] === '>') { j++; }
            while (j < end && isOctaveMark(text[j])) { j++; }            // octave marks
            while (j < end && (isDigit(text[j]) || text[j] === '.')) { j++; } // duration + dots
            const chordEnd = skipAnnotations(text, j, end);
            yield { note: true, start: i, end: chordEnd };
            i = chordEnd;
            continue;
        }
        if (c === 'c' || c === 'd') {
            // A shape-chord item `chord(F 133211)4` / `diagram(G 320003)2.`: a chord
            // event, its parentheses its own like a chord's brackets (owner request
            // 2026-10-31: the space after `chord(Cmaj7)1` wrote no bar line, the word
            // read as a barrier). Unclosed, it falls through to the barrier below.
            const close = shapeItemClose(text, i, end);
            if (close >= 0) {
                let j = close;
                while (j < end && isOctaveMark(text[j])) { j++; }            // reported LYS, still glued
                while (j < end && (isDigit(text[j]) || text[j] === '.')) { j++; } // duration + dots
                const itemEnd = skipAnnotations(text, j, end);
                yield { note: true, start: i, end: itemEnd };
                i = itemEnd;
                continue;
            }
        }
        // The two anchored regexes are asked only of a character that could
        // begin their match — the first letter of a command, a pitch or a rest
        // — so an ordinary note pays for one exec and a barrier word for none.
        const rest = text.slice(i, end);
        const command = 'cktpob'.includes(c) ? MID_MUSIC_COMMAND.exec(rest) : null;
        if (command) { i += command[0].length; continue; }
        const m = (c >= 'a' && c <= 'g') || c === 'r' || c === 's' || c === 'R' ? NOTE_EVENT.exec(rest) : null;
        const after = m ? i + m[0].length : -1;
        // A longer word merely STARTS like a note: `clef`, `bass`, `rightHand`.
        if (m && !(after < end && (isWordChar(text[after]) || isOctaveMark(text[after])))) {
            const noteEnd = skipAnnotations(text, after, end);
            yield { note: true, start: i, end: noteEnd };
            i = noteEnd;
            continue;
        }
        yield { note: false };
        if (c === '{') { i = skipBlock(text, i, end); }
        else {
            const word = /^[A-Za-z_][A-Za-z0-9_]*/.exec(rest);
            i += word ? word[0].length : 1;
        }
    }
}

/** The first note event in [from, end), or null when a barrier or the block end
 * comes first — so an automatic slur mark is only ever placed on something the
 * walk positively identified. */
function firstNoteEvent(text: string, from: number, end: number)
    : { start: number, end: number } | null {
    for (const event of musicEvents(text, from, end)) {
        return event.note ? { start: event.start, end: event.end } : null;
    }
    return null;
}

/** The note event BEFORE the one a ')' typed at `at` closes on — the note that
 * ')' wants its '(' on. Mirrors firstNoteEvent, so the shortest automatic slur
 * spans two notes whichever end is typed first. A barrier resets the pair,
 * keeping the '(' on this side of anything unrecognized. null = none.
 *
 * Read from the nearest barline first (walkStart), a bar further back each
 * time the events run out: a slur crosses barlines, so the note wanted may lie
 * in the bar before (`c4 | d4` + ')' → `c4( | d4)`). A walk that met a BARRIER
 * is final either way — the walk from the block's start resets at that same
 * barrier — and so is one that found its two notes, which are the last two
 * before `at` from wherever the walk began. */
function precedingNote(text: string, start: number, at: number)
    : { start: number, end: number } | null {
    for (let from = walkStart(text, start, at); ; from = walkStart(text, start, from - 1)) {
        let beforeLast: { start: number, end: number } | null = null;
        let last: { start: number, end: number } | null = null;
        let barrier = false;
        for (const event of musicEvents(text, from, at)) {
            if (!event.note) { beforeLast = null; last = null; barrier = true; continue; }
            beforeLast = last;
            last = { start: event.start, end: event.end };
        }
        if (beforeLast || barrier || from === start) { return beforeLast; }
    }
}

/** True when [start, at) holds a '(' that no ')' inside the span closes — the
 * slur the typed ')' is there to close. An annotation's still-open `(args)`
 * counts too, which is exactly right: that ')' closes the arguments. */
function hasUnresolvedSlurOpen(text: string, start: number, at: number): boolean {
    return unresolvedSlurOpen(text, start, at) >= 0;
}

/** The offset of the '(' in [start, at) that no ')' inside the span closes, or
 * -1 — the one hasUnresolvedSlurOpen reports on. */
function unresolvedSlurOpen(text: string, start: number, at: number): number {
    let depth = 0;
    for (let i = at - 1; i >= start; i--) {
        const c = text[i];
        if (c === ')') { depth++; }
        else if (c === '(') {
            if (depth === 0) { return i; }
            depth--;
        }
    }
    return -1;
}

/** True when `offset` sits inside a string literal or a comment, where a '(' is
 * plain text. Strings are single-line; block comments are not. */
function inStringOrComment(text: string, offset: number): boolean {
    const blockOpen = text.lastIndexOf('/*', offset);
    if (blockOpen >= 0 && text.lastIndexOf('*/', offset) < blockOpen) { return true; }
    let inString = false;
    for (let i = text.lastIndexOf('\n', offset - 1) + 1; i < offset; i++) {
        if (text[i] === '"') { inString = !inString; }
        else if (!inString && text[i] === '/' && text[i + 1] === '/') { return true; }
    }
    return inString;
}

/** True when a '(' typed at `offset` opens a SLUR. A '(' GLUED to a name is an
 * annotation's argument list (`@finger(3)`); everything else is a slur — the same
 * adjacency rule the parser uses.
 *
 * ⚠️ A GLUED '(' AFTER A PHRASE REFERENCE IS A SLUR NOW. It used to be that reference's
 * diatonic interval argument (`Melody'(3)`), so this returned false for a name that was
 * not a note event in full — which suppressed the auto-close after `Melody'(`. The
 * spelling was removed 2026-08-28 and the parser reads that '(' as a slur, so the editor
 * has to as well or it silently stops closing a slur the compiler is expecting. */
function isSlurOpen(text: string, offset: number): boolean {
    // The '(' of a shape-chord item being typed — `chord(`, `diagram (` — opens the item's
    // own parentheses (reserved words in music; the parser lets a space stand before it).
    const item = /(?:^|[^@A-Za-z0-9_])(?:chord|diagram)[ \t]*$/.test(text.slice(Math.max(0, offset - 16), offset));
    if (item) { return false; }
    const prev = text[offset - 1];
    if (prev === undefined || /\s/.test(prev) || prev === '|' || prev === '>') { return true; }
    let j = offset - 1;
    while (j >= 0 && /[A-Za-z0-9'.,_-]/.test(text[j])) { j--; }
    if (text[j] === '@') { return false; }  // @annotation(args)
    return true;                            // a note (`c4(`), a chord's `>4(`, a phrase ref
}

/** The note a typed '(' attaches to: the one the caret is ON, wherever in it the
 * caret sits — at its end, in its middle or at its start are all the same note.
 * 'member' when the caret is inside a chord's brackets, where it is pointing at
 * a member and no slur mark can go; null when it is between events. */
function slurAnchorAt(text: string, offset: number)
    : { start: number, end: number } | 'member' | null {
    const [blockStart, blockEnd] = blockBounds(text, offset);
    for (const event of musicEvents(text, walkStart(text, blockStart, offset), blockEnd)) {
        // The note reaches to the end of its glued post-events — a caret after
        // the '[' of `a8[|` is still on the a (owner report 2026-09-03: '(' typed
        // there stayed put, because the walk's event ends before the marks).
        if (!event.note || postEventEnd(text, event) < offset) { continue; }
        if (event.start > offset) { return null; } // between events
        const slots = noteSlots(text, event.start, event.end);
        if (slots && (text[event.start] === '<' || slots.shape)
            && offset > event.start && offset < slots.marksEnd) { return 'member'; }
        // Past the core the caret is among the note's annotations, and an
        // unclosed '(' there that is GLUED TO A NAME is an argument list being
        // typed (`@figuredBass(6| 4)`) — the parens are the annotation's, not the
        // music's. An unclosed slur '(' (`c4(|`) is the note's own mark, and
        // the caret after it is still on the note (2026-09-03: it used to read
        // as 'member' too, which left a '@' typed there where it was).
        if (slots && insideAnnotationArgs(text, slots.coreEnd, offset)) { return 'member'; }
        return { start: event.start, end: event.end };
    }
    return null;
}

/** True when a caret past the note's core (which ends at `coreEnd`) sits inside
 * an annotation's still-open argument list (`@figuredBass(6| 4)`): the unclosed '(' is
 * glued to a NAME — back over the name's characters to an '@', the same reading
 * isSlurOpen uses. An unclosed slur '(' (`c4(|`) is the note's own mark and the
 * caret after it is still on the note. ⚠️ Testing just the one character before
 * the '(' read the `8` of `c8\8(` as a name and left a '@' typed after that '('
 * where it was (owner report, 2026-09-03). */
function insideAnnotationArgs(text: string, coreEnd: number, offset: number): boolean {
    if (offset <= coreEnd) { return false; }
    const open = unresolvedSlurOpen(text, coreEnd, offset);
    if (open < 0) { return false; }
    let j = open - 1;
    while (j >= 0 && /[A-Za-z0-9_-]/.test(text[j])) { j--; }
    return text[j] === '@';
}

/** '(' typed in music: the slur's ')' belongs after the note the slur COVERS,
 * not at the caret. Places it after the following note event, drops it entirely
 * when an unresolved ')' already lies ahead, and leaves the plain `()` pair
 * alone when there is no note left in the block. `autoClosed` = VS Code already
 * inserted the ')' at the caret (it does so before whitespace and EOL). */
export function slurOpenPlan(text: string, offset: number, autoClosed: boolean): FixPlan | null {
    if (inStringOrComment(text, offset) || !isSlurOpen(text, offset)) { return null; }
    // Decided on the text WITHOUT the keystroke, like the octave marks and the
    // durations: a paren parked mid-note splits the very token that has to be
    // read (`c|2` + '(' reads as `c`, `(`, `2` and hides the note `c2`).
    const typedLen = autoClosed ? 2 : 1;
    const before = text.slice(0, offset) + text.slice(offset + typedLen);
    const [, end] = blockBounds(before, offset);

    // WHICH note the slur starts on is read off the caret: it is the note the
    // caret is ON — at its end, in its middle, or at its start, all the same
    // note — and the '(' is written after that note, because that is where the
    // parser reads a slur start from. So `c| d e` and `c|2 d` and `c |d e` all
    // start the slur on the note the caret was in, and the paren travels to that
    // note's end by itself.
    const found = slurAnchorAt(before, offset);
    // Inside a chord's brackets: on a member, the mark is the whole chord's (rule 33).
    const member = found === 'member' ? chordMemberHit(before, offset) : null;
    if (found === 'member' && !member) { return null; }
    const anchor = member ? member.chord : found as Exclude<typeof found, 'member'>;
    // The '(' goes into the note's canonical slot (POST_EVENT_RANK): after what
    // ends there, before a '[' and the tie.
    let openAt = anchor ? postEventSlot(before, coreEndOf(before, anchor), '(') : offset;
    let closeOn = firstNoteEvent(before, anchor ? anchor.end : offset, end);
    if (!closeOn) {
        if (member) { return markMovedToItsSlot(offset, typedLen, openAt, '(', ')'); }
        // Nothing after the anchor to cover. When the caret was pointing AHEAD
        // at that note, the nearest legal two-note slur is the one anchored on
        // the note BEFORE the caret, so the paren stays where it was typed.
        if (!anchor || offset !== anchor.start) { return null; }
        openAt = offset;
        closeOn = firstNoteEvent(before, offset, end);
        if (!closeOn) { return null; } // nothing to slur to — keep the pair as typed
    }
    const closeCore = coreEndOf(before, closeOn);

    // An unresolved ')' ahead: the '(' pairs with THAT, so no close is added —
    // it still moves onto the note the caret pointed at.
    const paired = hasUnresolvedSlurClose(before, openAt, end);
    // A slur already STARTING where this one would close is extended backwards
    // instead: its open gives way to this one (`e| c4( d)` → `e( c4 d)`).
    const existingOpen = paired ? undefined : postEventOn(before, closeCore, '(');
    const extend = existingOpen !== undefined
        && hasUnresolvedSlurClose(before, existingOpen.at + 1, end);

    // Offsets computed on `before` are placed in the document as it stands, which
    // still holds the keystroke. The caret goes right after the '(' — in the same
    // edit, so it is never seen at the position the key was pressed.
    const insertAt = (p: number) => (p <= offset ? p : p + typedLen);
    const charAt = (p: number) => (p < offset ? p : p + typedLen);
    const edits: Edit[] = [
        { at: offset, del: typedLen },
        { at: insertAt(openAt), ins: '(' },
    ];
    if (extend) { edits.push({ at: charAt(existingOpen!.at), del: 1 }); }
    else if (!paired) { edits.push({ at: insertAt(postEventSlot(before, closeCore, ')')), ins: ')' }); }
    return {
        edits, caret: openAt + 1,
        what: `( typed -> ${openAt === offset ? '' : 'moved to the end of its note, '}`
            + (extend ? 'extended the slur starting there'
                : paired ? 'paired with the unresolved ) ahead'
                    : ') placed after the following note'),
    };
}

/** A '(' or '[' typed inside a note or on a chord's member, with nothing for it to close
 * on: the pair at the note's slot is what the key leaves after any note in that case
 * (rules 10, 22), and where it was typed it would be no mark at all. */
function markMovedToItsSlot(offset: number, typedLen: number, slot: number, open: string, close: string): FixPlan {
    return {
        edits: [
            { at: offset, del: typedLen },
            { at: slot <= offset ? slot : slot + typedLen, ins: open + close },
        ],
        caret: slot + 1,
        what: `${open} typed inside a note -> moved to its slot`,
    };
}

/** The note events of the measure around `at`, each with the duration it
 * actually sounds — the running value carried from the measure's start, because
 * only the first note of `c8 d e f` spells the eighth out. Bounded by the
 * MEASURE and not by the block, which is what separates a beam from a slur: a
 * beam cannot cross a barline. A barrier ends what can be read. */
type MeasureEvent = { start: number, end: number, core: number, duration: number, rest: boolean };

function measureEvents(text: string, at: number): MeasureEvent[] {
    const [mStart, mEnd] = measureBounds(text, at);
    const events: MeasureEvent[] = [];
    let running = 0;
    for (const event of musicEvents(text, mStart, mEnd)) {
        if (!event.note) {
            if (events.length > 0) { break; }
            continue;
        }
        const slots = noteSlots(text, event.start, event.end);
        if (!slots) { break; }
        const digits = text.slice(slots.marksEnd, slots.digitsEnd);
        running = digits ? parseInt(digits, 10)
            : events.length === 0 ? inheritedBase(text, mStart) : running;
        events.push({
            start: event.start, end: event.end, core: slots.coreEnd,
            // A slash note has no pitch either, but it is a NOTE to a beam — a shape item too.
            duration: running, rest: slots.octave === null && !slots.shape && text[event.start] !== '/',
        });
    }
    return events;
}

/** What the first note of the bar starting at `barStart` inherits when it spells no duration
 * (`c8 d | e f`: owner's request 2026-11-02, a beam typed on the e found no length and left
 * `e[] f`): the base last spelled in the bars before, read back a bar at a time. 0 when it
 * cannot be read: a block's first bar, whose opening depends on what the block is, or a bar
 * back there the walk cannot count. Only the beam keys ask, and only of a first note with
 * no number of its own, so no other keystroke pays for this. */
function inheritedBase(text: string, barStart: number): number {
    if (text[barStart - 1] !== '|') { return 0; }
    const [blockStart] = blockBounds(text, barStart);
    return runningBefore(text, blockStart, barStart, { base: 0, dots: 0 })?.base ?? 0;
}

/** The beamable note NEXT to `events[i]` in `step` direction — the one a beam
 * typed on `events[i]` pairs with — as its index, or -1 when the note at `i`
 * cannot carry a beam or nothing beamable stands beside it. A rest is spanned —
 * `c8[ r8 d8]` is a beam over a rest — but is never the partner, so the walk
 * steps over beamable rests to the first NOTE. A duration that carries no flag
 * (a quarter, a longer note) is a wall, rest or not: the beam cannot reach past
 * it. Until 2026-09-03 this walked the whole run and answered its far end. */
function beamNeighbour(events: MeasureEvent[], i: number, step: 1 | -1): number {
    if (i < 0 || !events[i] || events[i].rest || !BEAMABLE.has(events[i].duration)) { return -1; }
    for (let k = i + step; k >= 0 && k < events.length; k += step) {
        if (!BEAMABLE.has(events[k].duration)) { return -1; }
        if (!events[k].rest) { return k; }
    }
    return -1;
}

/** True when [from, end) holds a ']' that no '[' inside the span opens — an
 * existing beam end a just-typed '[' pairs with. */
function hasUnresolvedBeamClose(text: string, from: number, end: number): boolean {
    let depth = 0;
    for (let i = from; i < end; i++) {
        if (text[i] === '[') { depth++; }
        else if (text[i] === ']') {
            if (depth === 0) { return true; }
            depth--;
        }
    }
    return false;
}

/** True when [start, at) holds a '[' that no ']' inside the span closes — the
 * beam a just-typed ']' is there to close. */
function hasUnresolvedBeamOpen(text: string, start: number, at: number): boolean {
    let depth = 0;
    for (let i = at - 1; i >= start; i--) {
        if (text[i] === ']') { depth++; }
        else if (text[i] === '[') {
            if (depth === 0) { return true; }
            depth--;
        }
    }
    return false;
}

/** '[' typed in music: a manual beam opens after the note it starts on, exactly
 * as a slur and a tie do, and closes on the FOLLOWING beamable note of the same
 * measure (`c8|` + '[' → `c8[ d] e f`) — the slur's shape (slurOpenPlan),
 * bounded by the barline. A note that cannot carry a beam, or one with nothing
 * beamable beside it, is left as typed — as is a '[' that is not on a note at
 * all, which is what an inline volta's `[1.` is. */
export function beamOpenPlan(text: string, offset: number, autoClosed: boolean): FixPlan | null {
    if (inStringOrComment(text, offset)) { return null; }
    const typedLen = autoClosed ? 2 : 1;
    const before = text.slice(0, offset) + text.slice(offset + typedLen);
    const found = slurAnchorAt(before, offset);
    if (!found) { return null; }
    // Inside a chord's brackets: on a member, the mark is the whole chord's (rule 33).
    const member = found === 'member' ? chordMemberHit(before, offset) : null;
    if (found === 'member' && !member) { return null; }
    const anchor = member ? member.chord : found as Exclude<typeof found, 'member' | null>;
    const events = measureEvents(before, anchor.start);
    const closeIdx = beamNeighbour(events, events.findIndex(e => e.start === anchor.start), 1);
    // Both ends go into their notes' canonical slots (POST_EVENT_RANK).
    const openAt = postEventSlot(before, coreEndOf(before, anchor), '[');
    if (closeIdx < 0) { // not beamable, or nothing to group with
        if (inWordBlock(before, offset)) { return null; }
        const on = events.find(e => e.start === anchor.start);
        const refused = on?.rest ? 'a beam starts on a note, not a rest'
            : on && on.duration > 0 && !BEAMABLE.has(on.duration) ? 'a beam takes eighths and shorter' : null;
        if (refused) {
            return { edits: [{ at: offset, del: typedLen }], caret: offset, what: `[ -> ${refused}`, hint: `Lily#: ${refused}` };
        }
        // Rules 10 and 22: the pair, for what is typed next; never inside the note.
        return offset === openAt ? null : markMovedToItsSlot(offset, typedLen, openAt, '[', ']');
    }
    const closeOn = events[closeIdx];
    const closeAt = postEventSlot(before, closeOn.core, ']');

    // An unresolved ']' ahead: the '[' pairs with THAT, so no close is added.
    const [, mEnd] = measureBounds(before, anchor.end);
    const paired = hasUnresolvedBeamClose(before, openAt, mEnd);
    // A beam already STARTING on the note this one would close on is extended
    // backwards instead: its open gives way to this one (`c8| d[ e]` → `c8[ d e]`).
    const existingOpen = paired ? undefined : postEventOn(before, closeOn.core, '[');
    const extend = existingOpen !== undefined
        && hasUnresolvedBeamClose(before, existingOpen.at + 1, mEnd);

    const insertAt = (p: number) => (p <= offset ? p : p + typedLen);
    const charAt = (p: number) => (p < offset ? p : p + typedLen);
    const edits: Edit[] = [
        { at: offset, del: typedLen },
        { at: insertAt(openAt), ins: '[' },
    ];
    if (extend) { edits.push({ at: charAt(existingOpen!.at), del: 1 }); }
    else if (!paired) { edits.push({ at: insertAt(closeAt), ins: ']' }); }
    return {
        edits, caret: openAt + 1,
        what: `[ typed -> beam ${extend ? 'extended the beam starting on the next note'
            : paired ? 'opened against the ] ahead' : '] placed after the following note'}`,
    };
}

/** ']' typed in music: the end of a beam is written after its note like every
 * other mark here, so one typed inside a note moves to that note's end — and it
 * reaches BACK for the beamable note BEFORE the one it closes on, the mirror of
 * what '[' does forwards and the shape ')' has (slurClosePlan). A beam that
 * already ends on that preceding note is EXTENDED by one instead of a second one
 * opening beside it. An unresolved '[' already in the measure means the ']'
 * simply closes that, and only moves. */
export function beamClosePlan(text: string, offset: number): FixPlan | null {
    if (inStringOrComment(text, offset)) { return null; }
    const before = text.slice(0, offset) + text.slice(offset + 1);
    const anchor = slurAnchorAt(before, offset);
    if (!anchor || anchor === 'member') { return null; }

    const [mStart] = measureBounds(before, anchor.start);
    const events = measureEvents(before, anchor.start);
    // The ']' goes into its note's canonical slot (POST_EVENT_RANK): after the
    // string number and the annotations, before a ')' and anything that opens.
    const closeAt = postEventSlot(before, coreEndOf(before, anchor), ']');
    const insertAt = (p: number) => (p <= offset ? p : p + 1);
    const charAt = (p: number) => (p < offset ? p : p + 1);
    const edits: Edit[] = [];
    if (closeAt !== offset) {
        edits.push({ at: offset, del: 1 }, { at: insertAt(closeAt), ins: ']' });
    }
    let caret = closeAt + 1;
    let what: string;

    if (hasUnresolvedBeamOpen(before, mStart, anchor.start)) {
        // Already open — this ']' is its close, and only moves onto its note.
        if (edits.length === 0) { return null; } // nothing to do at all
        what = 'moved into its slot on the note';
    } else {
        const openIdx = beamNeighbour(events, events.findIndex(e => e.start === anchor.start), -1);
        const openOn = openIdx >= 0 ? events[openIdx] : undefined;
        const old = openOn ? postEventOn(before, openOn.core, ']') : undefined;
        if (openOn && old && hasUnresolvedBeamOpen(before, mStart, old.at)) {
            // A beam already ends on that note: EXTEND it by one rather than
            // opening a second one beside it (`c8[ d] e` + ']' → `c8[ d e]`).
            edits.push({ at: charAt(old.at), del: 1 });
            caret -= 1;
            what = 'extended the beam ending on the previous note';
        } else if (openOn) {
            edits.push({ at: insertAt(postEventSlot(before, openOn.core, '[')), ins: '[' });
            // Past the ']' — which the '[' inserted before it has pushed along by one.
            caret += 1;
            what = '[ placed after the preceding note';
        } else if (edits.length === 0) {
            return null; // not beamable, or nothing to open on — leave the ']' as typed
        } else {
            what = 'moved into its slot on the note';
        }
    }
    return { edits, caret, what: `] typed -> ${what}` };
}

/** '~' typed in music: a tie is written after the note it starts from, exactly
 * as a slur's '(' is (`c4~ | c4`), so one typed anywhere ON a note moves to that
 * note's end. Unlike a slur it is a single mark — it needs no second note here,
 * because the note it ties TO is whatever follows, and the compiler is the one
 * that checks the pitch repeats (LYS4007). */
export function tiePlan(text: string, offset: number): FixPlan | null {
    if (inStringOrComment(text, offset)) { return null; }
    const before = text.slice(0, offset) + text.slice(offset + 1);
    const anchor = slurAnchorAt(before, offset);
    if (!anchor || anchor === 'member') { return null; } // between events, or a chord member
    // The tie is the LAST post-event (POST_EVENT_RANK): it stands between the
    // two notes it joins, after everything that ends or begins on this one.
    const slot = postEventSlot(before, coreEndOf(before, anchor), '~');
    if (slot === offset) { return null; } // already where it belongs
    return {
        edits: [
            { at: offset, del: 1 },
            { at: slot <= offset ? slot : slot + 1, ins: '~' },
        ],
        caret: slot + 1,
        what: '~ typed -> moved to the end of its note',
    };
}

/** ')' typed in music: the slur's '(' belongs after the note BEFORE the one the
 * ')' closes on (`c4 d` + ')' → `c4( d)`), the mirror of a typed '(' reaching
 * forward. An unresolved '(' before it — a slur the user already opened, or an
 * annotation's argument list — means the ')' just closes that, so nothing is
 * added; nor is anything added with no preceding note to open on. */
export function slurClosePlan(text: string, offset: number): FixPlan | null {
    if (inStringOrComment(text, offset)) { return null; }
    const before = text.slice(0, offset) + text.slice(offset + 1);
    const [blockStart, blockEnd] = blockBounds(before, offset);

    // WHERE it belongs: in its slot on the note the caret is on (POST_EVENT_RANK
    // — after a ']', before anything that opens and before the tie).
    const anchor = slurAnchorAt(before, offset);
    if (anchor === 'member') { return null; }
    const closeAt = anchor ? postEventSlot(before, coreEndOf(before, anchor), ')') : offset;

    const insertAt = (p: number) => (p <= offset ? p : p + 1);
    const charAt = (p: number) => (p < offset ? p : p + 1);
    const edits: Edit[] = [];
    if (closeAt !== offset) {
        edits.push({ at: offset, del: 1 }, { at: insertAt(closeAt), ins: ')' });
    }
    let caret = closeAt + 1;
    let what: string;

    if (hasUnresolvedSlurOpen(before, blockStart, closeAt)) {
        // INSIDE an open slur, so this ')' is that slur's end now and the end it
        // used to have — necessarily ahead — gives way: `(c d| e)` becomes
        // `(c d) e`. Slurs nest, and both searches count depth, so the pair that
        // moves is the INNERMOST one the caret sits in.
        const oldClose = unresolvedSlurClose(before, closeAt, blockEnd);
        if (oldClose < 0 && edits.length === 0) { return null; } // nothing to do
        if (oldClose >= 0) { edits.push({ at: charAt(oldClose), del: 1 }); }
        what = oldClose >= 0 ? 'moved the slur end here' : 'closed the open slur';
    } else {
        // Not inside one: the ')' needs a slur to belong to, so it reaches back
        // for the note BEFORE the one it closes on.
        const openOn = precedingNote(before, blockStart, anchor ? anchor.end : offset);
        const openCore = openOn ? coreEndOf(before, openOn) : -1;
        const old = openOn ? postEventOn(before, openCore, ')') : undefined;
        if (openOn && old && hasUnresolvedSlurOpen(before, blockStart, old.at)) {
            // A slur already ends on that note: EXTEND it by one rather than
            // opening a second one beside it.
            edits.push({ at: charAt(old.at), del: 1 });
            caret -= 1;
            what = 'extended the slur ending on the previous note';
        } else if (openOn) {
            edits.push({ at: insertAt(postEventSlot(before, openCore, '(')), ins: '(' });
            caret += 1;
            what = '( placed after the preceding note';
        } else if (edits.length === 0) {
            return null; // nothing to open on — leave the ')' as typed
        } else {
            what = 'moved to the end of its note';
        }
    }
    return { edits, caret, what: `) typed -> ${what}` };
}

/** The written slots of the note event at [start, end): where its octave marks
 * go (null for a rest, which takes none), where the marks already there END —
 * which is also where the duration starts — where its digits end, and where its
 * CORE does (pitch, marks, duration and dots, but NOT its annotations). null
 * when the event is not something these slots apply to. `shape`: a `chord(…)` /
 * `diagram(…)` item, whose parentheses are its own like a chord's brackets — a
 * digit or a '(' typed inside them is the shape's, not the item's — and which
 * takes no octave mark (the shape says where it sounds), so `octave` is null. */
interface NoteSlots { octave: number | null, marksEnd: number, digitsEnd: number, coreEnd: number, shape?: true }

function noteSlots(text: string, start: number, end: number): NoteSlots | null {
    let octave: number | null = null;
    let marksEnd: number;
    let shape: true | undefined;
    const itemClose = text[start] === 'c' || text[start] === 'd' ? shapeItemClose(text, start, end) : -1;
    if (itemClose >= 0) {
        marksEnd = itemClose;
        shape = true;
    } else if (text[start] === '<') {
        const arpeggio = text[start + 1] === '<';
        let j = start + (arpeggio ? 2 : 1);
        for (let depth = 0; j < end; j++) {
            if (text[j] === '<') { depth++; }
            else if (text[j] === '>') {
                if (depth === 0) { break; }
                depth--;
            }
        }
        if (j >= end) { return null; }
        j++;
        if (arpeggio && text[j] === '>') { j++; }
        octave = marksEnd = j;
    } else {
        const m = PITCH_LETTERS.exec(text.slice(start, end));
        if (m) { octave = marksEnd = start + m[0].length; }
        // A rest — or a slash note, pitchless like one: it takes a duration and
        // dots but no octave mark and no string number.
        else if ('rsR/'.includes(text[start])) { marksEnd = start + 1; }
        else { return null; }
    }
    while (marksEnd < end && isOctaveMark(text[marksEnd])) { marksEnd++; }
    let digitsEnd = marksEnd;
    while (digitsEnd < end && isDigit(text[digitsEnd])) { digitsEnd++; }
    let coreEnd = digitsEnd;
    while (coreEnd < end && text[coreEnd] === '.') { coreEnd++; }
    return shape ? { octave, marksEnd, digitsEnd, coreEnd, shape } : { octave, marksEnd, digitsEnd, coreEnd };
}

/** The note event the caret at `offset` is ON, with its slots — or null when the
 * caret is between events, on a barrier, or past a note's core (inside its
 * annotations, where a ',' or a digit means something else entirely). Anywhere
 * inside a plain note counts; a chord counts only at its ENDS, because its
 * interior belongs to the members (`<c, e g>`, `<c 3 5>`) and what is typed
 * there is already in the right place. */
function noteAtCaret(text: string, offset: number, throughMarks = false)
    : { start: number, slots: NoteSlots } | null {
    const [blockStart, blockEnd] = blockBounds(text, offset);
    for (const event of musicEvents(text, walkStart(text, blockStart, offset), blockEnd)) {
        if (!event.note || postEventEnd(text, event) < offset) { continue; }
        if (event.start > offset) { return null; } // the caret is between events
        const slots = noteSlots(text, event.start, event.end);
        if (!slots) { return null; }
        // `throughMarks`: the caret is on the note ANYWHERE in its glued
        // post-events too (`c8\8(|[` + '4' → `c4\8([`, owner request 2026-09-03)
        // — except inside an annotation's argument list, where a digit is the
        // argument. The dot does not ask for this: a '.' typed after
        // `@text("x")` is the `.up` placement, not an augmentation dot.
        const far = throughMarks && !insideAnnotationArgs(text, slots.coreEnd, offset)
            ? postEventEnd(text, event) : slots.coreEnd;
        const onIt = text[event.start] === '<' || slots.shape
            ? offset === event.start
                || (offset >= slots.marksEnd && offset <= far)
            : offset >= event.start && offset <= far;
        return onIt ? { start: event.start, slots } : null;
    }
    return null;
}

/** "'" or ',' typed in music. An octave mark belongs between the pitch and the
 * duration, so one typed at either END of a note (`|c4`, `c4|`) moves into that
 * slot rather than splitting the token. Typed against the OPPOSITE mark it
 * CANCELS one instead — "'" undoes a ',' and vice versa — so an overshot octave
 * is walked back with the key that caused it, no selecting or backspacing. */
export function octaveMarkPlan(before: string, offset: number, mark: string): TypePlan | null {
    if (inStringOrComment(before, offset)) { return null; }
    const found = noteAtCaret(before, offset, true);
    if (!found || found.slots.octave === null) { return null; } // a rest takes none
    const { octave, marksEnd } = found.slots;

    const opposite = mark === "'" ? ',' : "'";
    const cancel = before.lastIndexOf(opposite, marksEnd - 1);
    if (cancel >= octave) {
        // The caret STAYS where it was pressed (stayPut): the cancelled mark is
        // one character leaving the note, so a caret after it slides back with
        // the text and one before it does not move at all.
        return {
            at: cancel, del: 1, ins: '',
            caret: stayPut(offset, cancel, 1, 0),
            what: `cancelled one ${opposite}`,
        };
    }
    if (marksEnd === offset) { return null; } // already in the slot — type it normally
    // The caret STAYS where it was pressed (stayPut). The mark travelling into
    // the slot is not a cursor movement the typist asked for, and each further
    // mark stacks correctly anyway — the slot is re-read from the note every
    // time, not remembered from where the caret was left.
    return {
        at: marksEnd, del: 0, ins: mark,
        caret: stayPut(offset, marksEnd, 0, 1),
        what: 'moved into the octave slot',
    };
}

/** A digit typed in music: a duration belongs AFTER the octave marks (`c,4`),
 * so one typed anywhere else on the note moves there — `|c` and `c,|` alike.
 * Whatever is written is a VALID duration: digits already in the slot are
 * EXTENDED only when that makes one (`c1` + '6' → `c16`), REPLACED otherwise
 * (`c4` + '2' → `c2`, `c1|` + '2' → `c2`), and a 3 or 6 that extends into
 * nothing is completed (`c4` + '6' → `c64`). A digit that starts no duration
 * at all — 5, 7, 9, 0 — leaves the note unchanged (the keystroke is absorbed,
 * with a status-bar hint). Notes, rests, chords and slash notes alike. */
export function durationPlan(before: string, offset: number, digit: string): TypePlan | null {
    if (inStringOrComment(before, offset)) { return null; }
    // Right after '@' (or '@!') a digit begins the annotation's name — the printed
    // ottava spellings @8va, @8vb, @15ma, @15mb — and is typed as pressed. Rule 28
    // reads the caret as on the note there too, so `c'4@` + '8' wrote `c'8@` and
    // `@8va` never reached the completion list (owner's report 2026-10-28).
    if (/@!?\d*$/.test(before.slice(Math.max(0, offset - 6), offset))) { return null; }
    const found = noteAtCaret(before, offset, true);
    if (!found) {
        if (mayBeInChord(before, offset)) { return chordDurationPlan(before, offset, digit); }
        const item = shapeItemWordAt(before, offset);
        return item ? writtenDuration(before, offset, digit, item.marksEnd, item.digitsEnd) : null;
    }
    const { marksEnd, digitsEnd } = found.slots;

    // A '\' on the note still waiting for its digit takes this one (rule 25): it
    // is the string number rule 24 opened, and handing the digit to the duration
    // would write `c43\`. The caret stays put here as well. 0 is no string number
    // (the lexer reads `\1`–`\9`) and goes to the duration path, which absorbs
    // it (rule 18b). A caret DIRECTLY after that '\' — where rule 24 leaves it — is
    // ordinary typing: the digit lands there by itself and carries the caret.
    const stringNumber = found.slots.octave === null ? null
        : stringNumberAt(before, found.slots.coreEnd);
    if (stringNumber && !stringNumber.digit && digit !== '0') {
        const slot = stringNumber.at + 1;
        if (slot === offset) { return null; }
        return {
            at: slot, del: 0, ins: digit,
            caret: stayPut(offset, slot, 0, 1),
            what: `string number ${digit} (rule 25)`,
        };
    }

    return writtenDuration(before, offset, digit, marksEnd, digitsEnd);
}

/** The `chord(…)` / `diagram(…)` item whose WORD the caret is on (rule 33a), or null: over
 * the word's letters and no further, so a key off a note pays for a few comparisons. */
function shapeItemWordAt(text: string, offset: number): NoteSlots | null {
    let start = offset;
    while (start > 0 && isWordChar(text[start - 1])) { start--; }
    if (start === offset && !isWordChar(text[offset])) { return null; }
    const close = shapeItemClose(text, start, text.length);
    if (close < 0 || inWordBlock(text, offset)) { return null; }
    const slots = noteSlots(text, start, text.length);
    return slots?.shape ? slots : null;
}

/** A digit typed on a chord's member is the whole chord's length (rule 33), or the
 * string number a '\' on that member is waiting for (rule 25). */
function chordDurationPlan(before: string, offset: number, digit: string): TypePlan | null {
    const member = chordMemberHit(before, offset);
    if (!member) { return null; }
    const stringNumber = stringNumberAt(before, member.core);
    if (stringNumber && !stringNumber.digit && digit !== '0') {
        const slot = stringNumber.at + 1;
        if (slot === offset) { return null; }
        return {
            at: slot, del: 0, ins: digit,
            caret: stayPut(offset, slot, 0, 1),
            what: `string number ${digit} (rule 25)`,
        };
    }
    const slots = noteSlots(before, member.chord.start, member.chord.end);
    return slots ? writtenDuration(before, offset, digit, slots.marksEnd, slots.digitsEnd) : null;
}

/** What a digit writes into the duration slot [marksEnd, digitsEnd), the caret at
 * `offset` — rules 17–18b, for a note and a chord alike. */
function writtenDuration(before: string, offset: number, digit: string, marksEnd: number, digitsEnd: number)
    : TypePlan | null {
    const digits = before.slice(marksEnd, digitsEnd);

    // 5, 7, 9 and 0 begin no duration and continue none, so no reading of the
    // keystroke leaves a valid note: it is ABSORBED, the note left as it was,
    // and the status bar says why (rule 18b). Typing it as pressed would only
    // write `c45`, an error the typist then has to find and delete.
    if (!isDurationPrefix(digit)) {
        return {
            at: offset, del: 0, ins: '', caret: offset,
            what: `${digit} starts no duration -> note left unchanged`,
            hint: `Lily#: no duration begins with ${digit} (durations are ${DURATIONS.join(' ')})`,
        };
    }

    // THE RULE: what is written is a VALID duration (rule 17). The digits
    // already there are extended only when the result is one — `c1|` + '6' is
    // `c16` — and never into a prefix that might become one later: `c1|` + '2'
    // is `c2`, not `c12` (owner decision, 2026-09-28; this reverses the
    // 2026-08-11 reading that kept `c12` open for a 128th). Right after the
    // digits a valid extension always wins; ELSEWHERE on the note a digit that
    // is a duration by itself (1/2/4/8) starts afresh (rule 18: `c1.|` + '2' is
    // `c2.`, `c12.|` + '8' is `c8.`) and only 3 and 6 — which are not — extend.
    const atRunEnd = offset === digitsEnd;
    let written: string;
    let action: string;
    if (isDuration(digits + digit) && (atRunEnd || !isDuration(digit))) {
        written = digits + digit;
        action = 'extended';
    } else if (isDuration(digit)) {
        written = digit;                              // a fresh duration
        action = written === digits ? 'restarted' : 'replaced';
    } else {
        // 3 or 6 with nothing it extends into a duration: COMPLETED to the one
        // duration that begins with it (rule 18a) — only 32 begins with a 3 and
        // only 64 with a 6, so nothing is guessed, and `c3` sounds as nothing.
        written = DURATIONS.find(d => d.startsWith(digit))!;
        action = 'completed';
    }

    // Ordinary typing already produces this, so leave it to do so — that path
    // relocates nothing and cannot flicker.
    if (atRunEnd && written === digits + digit) { return null; }

    // At the run end the digits are being typed and the caret carries on past
    // what was written, exactly where ordinary typing would have left it.
    // Everywhere else it STAYS where it was pressed (stayPut), the digit run
    // having grown or shrunk under it — `c1.|` + '2' gives `c2.|`.
    // `written === digits` is the same duration retyped (`c1.` + '1'): the plan
    // is then a no-op, and the keystroke is simply absorbed.
    return {
        at: marksEnd, del: digitsEnd - marksEnd, ins: written,
        caret: atRunEnd ? marksEnd + written.length
            : stayPut(offset, marksEnd, digitsEnd - marksEnd, written.length),
        what: `duration ${action} (${written})`,
    };
}

/** '.' typed in music: an augmentation dot is the LAST thing on a note's core —
 * after the duration and after any dots already there — so one typed anywhere
 * else on the note moves to the end of that run (`c|'8.` + '.' → `c'8..`), the
 * same slot rule the octave marks and the duration follow.
 *
 * A dot is the one slot a REST takes on the same terms as a note (`r4.`), so
 * unlike an octave mark this does not ask whether the event has a pitch. Past the
 * core the caret is in the note's annotations, where a '.' is an argument's
 * decimal point or the `.up` of a placement suffix — noteAtCaret already refuses
 * those, and they are typed exactly as pressed. */
export function dotPlan(before: string, offset: number): TypePlan | null {
    if (inStringOrComment(before, offset)) { return null; }
    const found = noteAtCaret(before, offset);
    // On a chord's member the dot is the whole chord's (rule 33). Only on the member's
    // core, as on a note's: after its `@text("x")` a '.' is the `.up` placement.
    const member = !found && mayBeInChord(before, offset) ? chordMemberHit(before, offset) : null;
    const slots = found ? found.slots
        : member ? (offset <= member.core ? noteSlots(before, member.chord.start, member.chord.end) : null)
            : shapeItemWordAt(before, offset);
    if (!slots) { return null; }
    const { coreEnd } = slots;
    if (coreEnd === offset) { return null; } // already in the slot — type it normally
    return {
        at: coreEnd, del: 0, ins: '.',
        caret: stayPut(offset, coreEnd, 0, 1),
        what: 'moved into the dot slot',
    };
}

/** '\' typed in music: a tab string number belongs to the note it plays, in the
 * slot directly after the note's core (`c4\3`, `g'\2`) — so one typed anywhere
 * ON the note opens it there, and the caret goes with it, to just after the
 * '\', because the digit is what gets typed next (rule 24; `|a4` + '\' →
 * `a4\|`). A note that already carries a `\N` gets nothing inserted: its N is SELECTED
 * instead, so the digit typed next replaces it (rule 24a). A `\` still waiting
 * for its digit absorbs the keystroke.
 *
 * The caret counts as on the note ANYWHERE in the event — its core, its
 * annotations, its own `\N` — because a string number is about the note, not a
 * slot the caret has to be in. A rest plays no string and takes the '\' as
 * pressed; inside a chord the '\' is the MEMBER's the caret is on (rule 29,
 * chordMemberAtCaret), and at the chord's ends it is typed as pressed. */
export function stringNumberPlan(before: string, offset: number): TypePlan | null {
    if (inStringOrComment(before, offset)) { return null; }
    const [blockStart, blockEnd] = blockBounds(before, offset);
    for (const event of musicEvents(before, walkStart(before, blockStart, offset), blockEnd)) {
        if (!event.note || postEventEnd(before, event) < offset) { continue; }
        if (event.start > offset) { return null; } // the caret is between events
        let core: number;
        if (before[event.start] === '<') {
            // A chord: the string number is the MEMBER's (`<c\3 e\2>`), so the
            // caret has to be on one; at the chord's ends it is typed as pressed: there it
            // would number every member alike (`<c e>4\2`, the compiler's reading), which
            // a chord has little use for (tried as rule 37, owner decision 2026-11-02: out).
            const member = chordMemberAtCaret(before, offset);
            if (member === null) { return null; }
            core = member;
        } else {
            const slots = noteSlots(before, event.start, event.end);
            if (!slots || slots.octave === null) { return null; } // a rest plays no string
            core = slots.coreEnd;
        }

        const existing = stringNumberAt(before, core);
        if (existing && existing.digit) {
            // Already numbered: offer the digit for retyping. No text changes —
            // the plan replaces the digit with itself — and the caret becomes a
            // one-character selection over it.
            const at = existing.at + 1;
            return {
                at, del: 1, ins: before[at], caret: at, select: 1,
                what: 'selected the string number to retype',
            };
        }
        if (existing) {
            // A `\` with no digit yet: the string number is already opened.
            return {
                at: existing.at + 1, del: 0, ins: '', caret: offset,
                what: 'string number already opened, waiting for its digit',
            };
        }
        const slot = postEventSlot(before, core, 'string'); // = the core's end
        if (slot === offset) { return null; } // already in the slot — type it normally
        // The caret FOLLOWS the '\' (not stayPut): the string number is typed
        // next and belongs right after it.
        return {
            at: slot, del: 0, ins: '\\',
            caret: slot + 1,
            what: 'moved into the string-number slot, caret after it',
        };
    }
    return null;
}

/** '@' typed in music: an annotation belongs to the note it decorates, in the
 * slot after the string number and the annotations already there and before
 * every slur, tie and beam mark (POST_EVENT_RANK, rule 27) — so one typed
 * anywhere ON a note goes there, the caret following it because the name is
 * typed next (`c4~|` + '@' → `c4@|~`). Between events, in a chord's brackets or
 * inside an annotation's arguments the '@' is left where it was typed. */
export function annotationPlan(before: string, offset: number): TypePlan | null {
    if (inStringOrComment(before, offset)) { return null; }
    const anchor = slurAnchorAt(before, offset);
    if (!anchor) { return null; }
    // 'member' is a caret inside a chord's brackets or inside an annotation's
    // arguments: on a chord MEMBER the '@' is that member's (`<c@finger(1) e>`,
    // rule 29); in an argument list it is typed as pressed.
    const core = anchor === 'member' ? chordMemberAtCaret(before, offset) : coreEndOf(before, anchor);
    if (core === null) { return null; }
    const slot = postEventSlot(before, core, 'annotation');
    if (slot === offset) { return null; } // already in the slot
    return {
        at: slot, del: 0, ins: '@', caret: slot + 1,
        what: 'moved into the annotation slot, caret after it',
    };
}

/** The words whose blocks are words and not notes: a '#' there is a chord symbol's or a
 * lyric's, a '[' a verse's or a volta's. Asked of the innermost block only, by the keys
 * that need it, and only once they mean to do something. */
const WORD_BLOCKS = new Set(['chords', 'lyrics', 'form', 'score']);

function inWordBlock(text: string, offset: number): boolean {
    for (let i = offset - 1, depth = 0; i >= 0; i--) {
        const c = text[i];
        if (c === '}') { depth++; }
        else if (c === '{') {
            if (depth > 0) { depth--; continue; }
            // The block's head: `chords NAME {`, `lyrics w language english {`, each word looked at.
            let at = i;
            for (let words = 0; words < 4; words++) {
                const head = wordBefore(text, at);
                if (!head.word) { return false; }
                if (WORD_BLOCKS.has(head.word)) { return true; }
                at = head.at;
            }
            return false;
        }
    }
    return false;
}

/** What a sharp makes of a name's accidental letters. A flat gives way to it. */
const AFTER_A_SHARP: Record<string, string> = { '': 'is', is: 'isis', es: '', eses: 'es', s: '', ses: 's' };

/** '#' typed in music (rule 35): the sharp goes into the name of the note the caret is
 * on, or of the chord member; a thing with no name of its own to spell absorbs it. */
export function sharpPlan(before: string, offset: number): TypePlan | null {
    if (inStringOrComment(before, offset) || inWordBlock(before, offset)) { return null; }
    const found = noteAtCaret(before, offset, true);
    let nameAt: number;
    if (found) {
        if (found.slots.octave === null || before[found.start] === '<') {
            const what = before[found.start] === '<' ? 'a chord takes a sharp on its notes'
                : found.slots.shape ? 'a chord symbol writes its own sharps' : 'a rest has no pitch to sharpen';
            return { at: offset, del: 0, ins: '', caret: offset, what: `# -> ${what}`, hint: `Lily#: ${what}` };
        }
        nameAt = found.start;
    } else {
        const member = mayBeInChord(before, offset) ? chordMemberHit(before, offset) : null;
        if (!member) { return null; }
        nameAt = member.start;
    }
    const name = PITCH_LETTERS.exec(before.slice(nameAt, nameAt + 5));
    if (!name) { return null; }
    const accidental = name[0].slice(1);
    const written = AFTER_A_SHARP[accidental];
    if (written === undefined) {
        const what = 'a double sharp is as far as a name goes';
        return { at: offset, del: 0, ins: '', caret: offset, what: `# -> ${what}`, hint: `Lily#: ${what}` };
    }
    const at = nameAt + 1;
    return {
        at, del: accidental.length, ins: written,
        // At the end of the name the name is being typed, and the caret carries on past it.
        caret: offset === at + accidental.length ? at + written.length
            : stayPut(offset, at, accidental.length, written.length),
        what: `# -> ${before[nameAt]}${written}`,
    };
}

const SURROUND_CLOSE: Record<string, string> = { '(': ')', '[': ']', '<': '>' };

/** Whether a document change is VS Code surrounding one selection with a pair (rule
 * 34): two insertions, the open and its close, each one character. Asked only of a
 * change in two parts, and reads no text. `lo` and `hi` are the selection's ends in the
 * document as it was, which is what the changes' offsets are in. */
export function surroundChange(changes: readonly { text: string, rangeLength: number, rangeOffset: number }[])
    : { open: string, lo: number, hi: number } | null {
    if (changes.length !== 2 || changes[0].rangeLength !== 0 || changes[1].rangeLength !== 0) { return null; }
    const [a, b] = changes[0].rangeOffset < changes[1].rangeOffset ? [changes[0], changes[1]] : [changes[1], changes[0]];
    return SURROUND_CLOSE[a.text] === b.text && a.rangeOffset < b.rangeOffset
        ? { open: a.text, lo: a.rangeOffset, hi: b.rangeOffset } : null;
}

type NoteSpan = { start: number, end: number };

/** The note events [lo, hi) touches, in a selection that holds nothing else but bar
 * lines and space; null for any other selection. */
function selectedNotes(text: string, lo: number, hi: number): NoteSpan[] | null {
    const [blockStart, blockEnd] = blockBounds(text, lo);
    if (hi > blockEnd) { return null; }
    const notes: NoteSpan[] = [];
    let barrier = false;
    for (const event of musicEvents(text, walkStart(text, blockStart, lo), blockEnd)) {
        if (!event.note) { barrier = notes.length > 0; continue; }
        if (event.start >= hi) { break; }
        if (postEventEnd(text, event) <= lo) { continue; }
        if (barrier) { return null; }
        notes.push({ start: event.start, end: event.end });
    }
    if (notes.length === 0) { return null; }
    const onlyBars = /^[\s|:]*$/;
    const tail = postEventEnd(text, notes[notes.length - 1]);
    return onlyBars.test(text.slice(lo, Math.max(lo, notes[0].start))) && onlyBars.test(text.slice(tail, Math.max(tail, hi)))
        ? notes : null;
}

/** What a selection's mark comes to: the document rewritten and the caret, or why not. */
type Surrounded = { text: string, caret: number, close?: number } | { refused: string };

const carriesMark = (text: string, notes: NoteSpan[], kinds: PostEventKind[]) =>
    notes.some(n => postEventRun(text, coreEndOf(text, n)).some(e => kinds.includes(e.kind)));

/** The open and close marks written at their slots (a < b), the caret after the open. */
function twoMarks(text: string, a: number, open: string, b: number, close: string): Surrounded {
    return { text: text.slice(0, a) + open + text.slice(a, b) + close + text.slice(b), caret: a + 1, close: b + 2 };
}

function slurOver(text: string, notes: NoteSpan[]): Surrounded {
    if (carriesMark(text, notes, ['(', ')'])) { return { refused: 'these notes already carry a slur mark' }; }
    return twoMarks(text, postEventSlot(text, coreEndOf(text, notes[0]), '('), '(',
        postEventSlot(text, coreEndOf(text, notes[notes.length - 1]), ')'), ')');
}

function beamOver(text: string, notes: NoteSpan[]): Surrounded {
    const bar = measureEvents(text, notes[0].start);
    const at = notes.map(n => bar.findIndex(e => e.start === n.start));
    if (at.includes(-1)) { return { refused: 'a beam stays inside one bar' }; }
    // A rest is spanned but never begins or ends a beam (rule 20).
    let first = at[0];
    let last = at[at.length - 1];
    while (first < last && bar[first].rest) { first++; }
    while (last > first && bar[last].rest) { last--; }
    if (first === last) { return { refused: 'a beam needs two notes' }; }
    if (bar.slice(first, last + 1).some(e => !BEAMABLE.has(e.duration))) {
        return { refused: 'a beam takes eighths and shorter' };
    }
    if (carriesMark(text, bar.slice(first, last + 1), ['[', ']'])) { return { refused: 'these notes already carry a beam mark' }; }
    return twoMarks(text, postEventSlot(text, bar[first].core, '['), '[', postEventSlot(text, bar[last].core, ']'), ']');
}

/** The letter steps from the C of octave 0. A mark moves seven. */
const STEP_LETTERS = 'cdefgab';
function nearestPosition(reference: number, step: number): number {
    const base = Math.floor(reference / 7) * 7 + step;
    return [base - 7, base, base + 7].reduce((best, p) => (Math.abs(p - reference) < Math.abs(best - reference) ? p : best));
}
const netMarks = (marks: string) => [...marks].reduce((n, m) => n + (m === "'" ? 1 : -1), 0);

/** The next pitch the relative chain reads after `from`, past rests and bar lines: its
 * letter's step and where its marks are. null when a word, a degree chord, a shape
 * item or the block's end comes first: nothing is guessed about those. */
function nextPitch(text: string, from: number, end: number): { step: number, at: number, marksEnd: number } | null {
    for (const event of musicEvents(text, from, end)) {
        if (!event.note) { return null; }
        const slots = noteSlots(text, event.start, event.end);
        if (!slots || slots.shape) { return null; }
        let pitchAt = event.start;
        if (text[pitchAt] === '<') {
            pitchAt += text[pitchAt + 1] === '<' ? 2 : 1;
            while (isSpace(text[pitchAt])) { pitchAt++; }
        } else if (slots.octave === null) { continue; } // a rest or a slash: the chain goes on
        const pitch = PITCH_LETTERS.exec(text.slice(pitchAt, event.end));
        if (!pitch) { return null; }
        const at = pitchAt + pitch[0].length;
        let marksEnd = at;
        while (isOctaveMark(text[marksEnd])) { marksEnd++; }
        return { step: STEP_LETTERS.indexOf(text[pitchAt]), at, marksEnd };
    }
    return null;
}

function chordOver(text: string, notes: NoteSpan[]): Surrounded {
    const slots = notes.map(n => noteSlots(text, n.start, n.end));
    const plain = slots.every((s, i) => s && !s.shape && s.octave !== null && text[notes[i].start] !== '<');
    if (!plain) { return { refused: 'a chord is made of notes' }; }
    const read = slots as NoteSlots[];
    if (notes.some((n, i) => postEventsEnd(text, read[i].coreEnd) !== read[i].coreEnd)) {
        return { refused: 'these notes carry marks of their own' };
    }
    if (notes.some((n, i) => i > 0 && !/^\s*$/.test(text.slice(read[i - 1].coreEnd, n.start)))) {
        return { refused: 'a chord stays inside one bar' };
    }
    const lengths = read.map(s => text.slice(s.marksEnd, s.coreEnd));
    // What the first spells, the rest repeat or leave unsaid; anything else is a length a
    // chord cannot have, and it would change what the notes after it inherit.
    if (lengths.some((l, i) => i > 0 && l !== '' && l !== lengths[0])) {
        return { refused: 'the notes of a chord share one length' };
    }
    const members = notes.map((n, i) => text.slice(n.start, read[i].marksEnd)).join(' ');
    const first = notes[0];
    const last = read[read.length - 1];
    const chord = `<${members}>${lengths[0]}`;
    const written = (rest: string) => text.slice(0, first.start) + chord + rest;
    const caret = first.start + 1 + members.length;

    // The note after a chord is relative to its FIRST member (GRAMMAR, the anchor
    // model): keep it where it sounded after the last note selected.
    const mode = text.slice(0, first.start).match(/\boctave\s+(?:absolute|relative)\b/g);
    const next = mode?.[mode.length - 1].endsWith('absolute') ? null
        : nextPitch(text, last.coreEnd, blockBounds(text, first.start)[1]);
    if (next) {
        const start = STEP_LETTERS.indexOf(text[first.start]);
        let position = start;
        for (let i = 1; i < notes.length; i++) {
            position = nearestPosition(position, STEP_LETTERS.indexOf(text[notes[i].start]))
                + 7 * netMarks(text.slice(read[i].octave!, read[i].marksEnd));
        }
        const shift = (nearestPosition(position, next.step) - nearestPosition(start, next.step)) / 7;
        if (shift !== 0) {
            const net = netMarks(text.slice(next.at, next.marksEnd)) + shift;
            const marks = (net > 0 ? "'" : ',').repeat(Math.abs(net));
            return { text: written(text.slice(last.coreEnd, next.at) + marks + text.slice(next.marksEnd)), caret, close: caret + 1 };
        }
    }
    return { text: written(text.slice(last.coreEnd)), caret, close: caret + 1 };
}

/** One selected note: what the key does on that note (slurOpenPlan, beamOpenPlan,
 * chordOpenPlan), read on the text with the key typed there. */
function onOneNote(open: string, text: string, note: NoteSpan): Surrounded {
    if (open === '<') {
        const slots = noteSlots(text, note.start, note.end);
        if (!slots || slots.shape || slots.octave === null || text[note.start] === '<') {
            return { refused: 'a chord is made of notes' };
        }
    }
    const at = open === '<' ? note.start : note.end;
    const typed = text.slice(0, at) + open + text.slice(at);
    const plan = open === '(' ? slurOpenPlan(typed, at, false)
        : open === '[' ? beamOpenPlan(typed, at, false) : chordOpenPlan(typed, at);
    if (!plan || plan.caret === undefined) {
        return { refused: open === '(' ? 'a slur needs a note to go to' : 'a beam takes an eighth or shorter with one beside it' };
    }
    const c = composeFix(typed, plan.edits, plan.caret);
    return { text: typed.slice(0, c.lo) + c.out + typed.slice(c.hi), caret: c.lo + c.caretIn };
}

/** What the mark comes to on the selection [lo, hi) of `before`, the document without the
 * key; null when the selection is not music. `single` says what one note does. */
function markedSelection(open: string, before: string, lo: number, hi: number,
    single: (note: NoteSpan) => Surrounded): Surrounded | null {
    if (inSettingsBlock(before, lo) || inStringOrComment(before, lo) || inStringOrComment(before, hi)) { return null; }
    const notes = selectedNotes(before, lo, hi);
    if (!notes) { return null; }
    return notes.length === 1 ? single(notes[0])
        : open === '(' ? slurOver(before, notes)
            : open === '[' ? beamOver(before, notes) : chordOver(before, notes);
}

/** `text` rewritten as `written`: the one span that differs, one edit, one snippet, the caret
 * placed with it. Never past the caret on either side: `c e g` selected + '<' is already
 * `<c e g>`, nothing differs, and a span found at the end of the file would grow back from
 * there to reach the caret. */
function oneSpan(text: string, written: string, caret: number): Edit {
    let head = 0;
    while (head < text.length && head < caret && text[head] === written[head]) { head++; }
    let tail = 0;
    while (tail < text.length - head && tail < written.length - Math.max(head, caret)
        && text[text.length - 1 - tail] === written[written.length - 1 - tail]) { tail++; }
    return { at: head, del: text.length - head - tail, ins: written.slice(head, written.length - tail) };
}

/** Rule 34: VS Code has surrounded a selection with `open` and its close. `text` holds
 * the pair, `open` at `lo` and the close after the selection's old end `hi`. null: not
 * music, and the pair stands. */
export function surroundPlan(open: string, text: string, lo: number, hi: number): FixPlan | null {
    const before = text.slice(0, lo) + text.slice(lo + 1, hi + 1) + text.slice(hi + 2);
    const done = markedSelection(open, before, lo, hi, note => onOneNote(open, before, note));
    if (!done) { return null; }
    if ('refused' in done) {
        return {
            edits: [{ at: lo, del: 1 }, { at: hi + 1, del: 1 }],
            what: `${open} on a selection -> ${done.refused}`,
            hint: `Lily#: ${done.refused}`,
        };
    }
    return {
        edits: [oneSpan(text, done.text, done.caret)],
        caret: done.caret,
        what: `${open} on a selection -> written on its notes`,
    };
}

const OPEN_OF: Record<string, string> = { ')': '(', ']': '[', '>': '<' };

/** Whether a change's text is a key that closes what rule 34 can write. */
export const isSelectionClose = (t: string) => t === ')' || t === ']' || t === '>';

const netOf = (text: string, open: string, close: string) => {
    let net = 0;
    for (const c of text) { if (c === open) { net++; } else if (c === close) { net--; } }
    return net;
};

/** One selected note and a closing key: what the key does on that note (rules 11, 21),
 * reaching back for the note before, or for '>' the chord of that one note. A ')' with
 * nothing before it to open on would stand alone, so it is refused. */
function closeOnOneNote(close: string, text: string, note: NoteSpan): Surrounded {
    if (close === '>') {
        const chord = onOneNote('<', text, note);
        return 'refused' in chord ? chord : { ...chord, close: chord.caret + 1 };
    }
    const typed = text.slice(0, note.end) + close + text.slice(note.end);
    const plan = close === ')' ? slurClosePlan(typed, note.end) : beamClosePlan(typed, note.end);
    const refused = { refused: close === ')' ? 'a slur needs a note to come from' : 'a beam takes eighths and shorter, with one before it' };
    if (!plan) { return refused; }
    const caret = plan.caret ?? note.end + 1;
    const c = composeFix(typed, plan.edits, caret);
    const written = typed.slice(0, c.lo) + c.out + typed.slice(c.hi);
    const open = OPEN_OF[close];
    if (netOf(written, open, close) !== netOf(text, open, close)) { return refused; }
    const at = c.lo + c.caretIn;
    return { text: written, caret: at, close: at };
}

/** Rule 34's closing keys: VS Code has replaced the selection `selected`, which began at
 * `lo`, with the key, so `text` holds the key there and the notes are gone. They are written
 * back with the mark on them. null: not music, and the replacement stands. */
export function selectionClosePlan(close: string, text: string, lo: number, selected: string): FixPlan | null {
    const before = text.slice(0, lo) + selected + text.slice(lo + 1);
    const done = markedSelection(OPEN_OF[close], before, lo, lo + selected.length, note => closeOnOneNote(close, before, note));
    if (!done) { return null; }
    if ('refused' in done) {
        return {
            edits: [{ at: lo, del: 1, ins: selected }],
            caret: lo,
            select: selected.length,
            what: `${close} on a selection -> ${done.refused}`,
            hint: `Lily#: ${done.refused}`,
        };
    }
    const caret = done.close ?? done.caret;
    return {
        edits: [oneSpan(text, done.text, caret)],
        caret,
        what: `${close} on a selection -> written on its notes`,
    };
}

/** '<' typed: wrap the following note, or — against an existing '<' — promote
 * the measure's matching '>' to '>>'. */
export function chordOpenPlan(text: string, offset: number): FixPlan | null {
    const after = offset + 1;

    if (text[after] === '<' || text[offset - 1] === '<') {
        // A stray third '<' — leave it alone.
        if (text[offset - 1] === '<' && text[offset - 2] === '<') { return null; }
        if (text[after] === '<' && text[after + 1] === '<') { return null; }
        // Scan from past the pair, so the pair's own chars don't count as nesting.
        const bodyStart = text[after] === '<' ? after + 1 : after;
        const [, end] = measureBounds(text, bodyStart);
        const close = findClose(text, bodyStart, end);
        if (close < 0 || text[close + 1] === '>') { return null; } // unclosed, or already '>>'
        return { edits: [{ at: close + 1, ins: '>' }], what: '< doubled -> promoted the matching > to >>' };
    }

    // An unresolved '>' later in the measure means the user is re-opening an
    // existing chord — the bare '<' pairs with it, so add nothing.
    const [, mEnd] = measureBounds(text, after);
    if (hasUnresolvedClose(text, after, mEnd)) { return null; }

    const inside = wrapFromInside(text, offset, 1);
    if (inside) { return inside; }

    // '<' typed directly before a note: wrap that ONE note.
    const m = NOTE_TOKEN.exec(text.slice(after));
    if (!m) { return null; }
    const noteEnd = after + m[0].length;
    // A '>' already there means the note IS wrapped (a re-typed '<' in front
    // of `c>`); inserting another would double-close it.
    if (text[noteEnd] === '>') { return null; }
    // Caret between the note and the '>': typing ' e g' continues the chord.
    return { edits: [{ at: noteEnd, ins: '>' }], caret: noteEnd, what: `wrapped note -> <${m[0]}>` };
}

/** VS Code auto-closed a typed '<' into '<>'. When the measure ahead already
 * holds an unresolved '>', the user is re-opening an existing chord — keep just
 * the '<' and drop the auto-inserted '>' so the old close pairs with it. */
export function chordAutoClosePlan(text: string, offset: number): FixPlan | null {
    const closeAt = offset + 1; // the auto-inserted '>'
    const [, end] = measureBounds(text, closeAt + 1);
    if (!hasUnresolvedClose(text, closeAt + 1, end)) { return wrapFromInside(text, offset, 2); }
    return { edits: [{ at: closeAt, del: 1 }], what: 'unresolved > ahead -> dropped the auto-closed >' };
}

/** '<' typed INSIDE a plain note's core (rule 36): the note is wrapped as from just before
 * it. `typedLen` characters of the keystroke stand at `offset`. Only a character that can go
 * on being the note's lets this read anything: a '<' before a space or a bar line, the
 * usual one, pays for nothing. */
function wrapFromInside(text: string, offset: number, typedLen: number): FixPlan | null {
    const next = text[offset + typedLen];
    if (!(isWordChar(next) || isOctaveMark(next) || next === '.')) { return null; }
    const before = text.slice(0, offset) + text.slice(offset + typedLen);
    if (inStringOrComment(before, offset) || inWordBlock(before, offset)) { return null; }
    const found = noteAtCaret(before, offset);
    if (!found || found.slots.octave === null || before[found.start] === '<' || found.slots.shape) { return null; }
    if (offset <= found.start) { return null; }
    const { marksEnd } = found.slots;
    return {
        edits: [
            { at: offset, del: typedLen },
            { at: found.start, ins: '<' },
            { at: marksEnd <= offset ? marksEnd : marksEnd + typedLen, ins: '>' },
            // The span reaches one character past the keystroke. Ending right at it, a real VS Code
            // leaves the caret after the '>' (c|4; measured in Lab sessions/p1048/e2e, reason not
            // known), where the replay, which has no snippet, cannot see it.
            { at: offset + typedLen + 1 },
        ],
        caret: marksEnd + 1,
        what: '< typed inside a note -> wrapped it',
    };
}

/** One '<' of a '<<' deleted: demote the measure's matching '>>' to '>'. A
 * LONE '<' deleted is deliberately left alone — the orphaned '>' is how the
 * chord's range gets re-drawn (see the rules above). */
export function chordDeleteOpenPlan(text: string, oldText: string, offset: number): FixPlan | null {
    const wasPair = oldText[offset + 1] === '<' || oldText[offset - 1] === '<';
    if (!wasPair) { return null; }
    // The OLD text must have held exactly '<<' here (not '<<<').
    if (oldText[offset - 2] === '<'
        || (oldText[offset - 1] === '<' && oldText[offset + 1] === '<')
        || oldText[offset + 2] === '<') { return null; }
    // The remaining '<' sits at `offset` (the deletion closed the gap) or one
    // before it when the SECOND '<' of the pair was the deleted one.
    const remaining = text[offset] === '<' ? offset : offset - 1;
    if (text[remaining] !== '<') { return null; }
    const [, end] = measureBounds(text, remaining + 1);
    const close = findClose(text, remaining + 1, end);
    if (close < 0 || text[close + 1] !== '>') { return null; } // no close, or already single
    return { edits: [{ at: close, del: 1 }], what: '<< reduced -> demoted the matching >> to >' };
}

/** '>' typed. Against an existing '>' it promotes the measure's matching '<'
 * to '<<'. A lone '>' closing an unresolved '<' is left alone; a lone '>' with
 * nothing to close auto-opens — wrapping the pitch directly before it, or
 * forming an empty `<>`. */
export function chordClosePlan(text: string, offset: number): FixPlan | null {
    const after = offset + 1;
    if (text[after] === '>' || text[offset - 1] === '>') {
        // A stray third '>' — leave it alone.
        if (text[offset - 1] === '>' && text[offset - 2] === '>') { return null; }
        if (text[after] === '>' && text[after + 1] === '>') { return null; }
        // Scan from before the pair, so the pair's own chars don't count as nesting.
        const pairStart = text[offset - 1] === '>' ? offset - 1 : offset;
        const [pStart] = measureBounds(text, pairStart);
        const open = findOpen(text, pairStart, pStart);
        if (open < 0 || text[open - 1] === '<') { return null; } // unopened, or already '<<'
        return { edits: [{ at: open, ins: '<' }], what: '> doubled -> promoted the matching < to <<' };
    }
    // Lone '>': with an unresolved '<' before it, it IS that chord's close.
    const [start] = measureBounds(text, offset);
    if (findOpen(text, offset, start) >= 0) { return null; }
    // Otherwise auto-open: wrap the pitch token ending right at the '>' —
    // `c` + '>' -> `<c>` — or, with no note there, form an empty `<>`. The
    // boundary check keeps a word's tail (`time`) from posing as a pitch.
    const m = /(?:^|[^a-z])([a-g][a-z]*[',]*)$/.exec(text.slice(start, offset));
    const openAt = m ? offset - m[1].length : offset;
    return {
        edits: [{ at: openAt, ins: '<' }],
        what: m ? `> typed -> wrapped <${m[1]}>` : '> typed -> auto-opened <>',
    };
}

/** One '>' of a '>>' deleted: demote the measure's matching '<<' to '<'. A
 * LONE '>' deleted is deliberately left alone — the orphaned '<' is how the
 * chord's range gets re-drawn (see the rules above). */
export function chordDeleteClosePlan(text: string, oldText: string, offset: number): FixPlan | null {
    const wasPair = oldText[offset + 1] === '>' || oldText[offset - 1] === '>';
    if (!wasPair) { return null; }
    // The OLD text must have held exactly '>>' here (not '>>>').
    if (oldText[offset - 2] === '>'
        || (oldText[offset - 1] === '>' && oldText[offset + 1] === '>')
        || oldText[offset + 2] === '>') { return null; }
    const remaining = text[offset] === '>' ? offset : offset - 1;
    if (text[remaining] !== '>') { return null; }
    const [start] = measureBounds(text, remaining);
    const open = findOpen(text, remaining, start);
    if (open < 0 || text[open - 1] !== '<') { return null; } // no opener, or already single
    return { edits: [{ at: open - 1, del: 1 }], what: '>> reduced -> demoted the matching << to <' };
}

/** The whole note in the units a bar is counted in: a 128th with five dots is
 * still a whole number of them (4096 / 128 = 32 = 2^5). */
const WHOLE = 4096;

/** What an event of duration 1/`base` with `dots` dots lasts, in WHOLE units —
 * or NaN when it is not a duration (rule 32 then writes nothing). */
function durationUnits(base: number, dots: number): number {
    if (!DURATIONS.includes(String(base)) || dots > 5) { return NaN; }
    const plain = WHOLE / base;
    return plain * 2 - plain / (1 << dots);
}

/** The meter in force at `offset` (rule 32), in WHOLE units: the last `time N/D`
 * before it that stands at the top level or in a block the caret is inside, 4/4
 * when there is none — or NaN when that `time` stands in ANOTHER block (a part's
 * later section, say), whose reach the text alone cannot tell. */
function meterAt(text: string, offset: number): number {
    let depth = 0;
    let meter = WHOLE;
    let meterDepth = 0;      // the depth the last `time` stood at
    let closedBelow = false; // a block it stood in has closed since
    for (let i = 0; i < offset; i++) {
        const c = text[i];
        if (c === '"') {
            const close = text.indexOf('"', i + 1);
            if (close < 0) { break; }
            i = close;
        } else if (c === '/' && text[i + 1] === '/') {
            const nl = text.indexOf('\n', i);
            if (nl < 0) { break; }
            i = nl;
        } else if (c === '/' && text[i + 1] === '*') {
            const close = text.indexOf('*/', i + 2);
            if (close < 0) { break; }
            i = close + 1;
        } else if (c === '{') {
            depth++;
        } else if (c === '}') {
            depth--;
            if (depth < meterDepth) { closedBelow = true; }
        } else if (c === 't' && !isWordChar(text[i - 1]) && text.startsWith('time', i)) {
            const m = /^time\s+([0-9]+)\s*\/\s*([0-9]+)/.exec(text.slice(i, i + 24));
            if (!m) { continue; }
            const n = parseInt(m[1], 10), d = parseInt(m[2], 10);
            meter = DURATIONS.includes(String(d)) && n > 0 ? n * (WHOLE / d) : NaN;
            meterDepth = depth;
            closedBelow = false;
            i += m[0].length - 1;
        }
    }
    return closedBelow ? NaN : meter;
}

/** Each character of `text` from `from` to `to` that is code — strings and comments skipped —
 * handed to `visit` with its index; `visit` returns how many characters it consumed past it
 * (0 for none). */
function scanCode(text: string, from: number, to: number, visit: (i: number) => number): void {
    for (let i = from; i < to; i++) {
        const c = text[i];
        if (c === '"') {
            const close = text.indexOf('"', i + 1);
            if (close < 0) { return; }
            i = close;
        } else if (c === '/' && text[i + 1] === '/') {
            const nl = text.indexOf('\n', i);
            if (nl < 0) { return; }
            i = nl;
        } else if (c === '/' && text[i + 1] === '*') {
            const close = text.indexOf('*/', i + 2);
            if (close < 0) { return; }
            i = close + 1;
        } else {
            i += visit(i);
        }
    }
}

/** A `time N/D` starting at `i` — its meter in WHOLE units (NaN for a denominator that is no
 * duration) and its length — or null. */
function timeAt(text: string, i: number): { meter: number, length: number } | null {
    if (text[i] !== 't' || isWordChar(text[i - 1]) || !text.startsWith('time', i)) { return null; }
    const m = /^time\s+([0-9]+)\s*\/\s*([0-9]+)/.exec(text.slice(i, i + 24));
    if (!m) { return null; }
    const n = parseInt(m[1], 10), d = parseInt(m[2], 10);
    return { meter: DURATIONS.includes(String(d)) && n > 0 ? n * (WHOLE / d) : NaN, length: m[0].length };
}

/**
 * The meter of the bar the caret is in, inside a part's block of a top-level section
 * (`section G { chords prog { … | time 2/4 G | time 4/4 C | } bass { …▮ } }`) — by the
 * language's rule (GRAMMAR ChordRowTime; SectionMeterPlan): a section opens on its header's
 * `time`, else the score's, and a `time` at a bar's head in ANY of its blocks — a chords row
 * included — is the score's meter from that bar to the section's end, the first in document
 * order where two write one bar. `undefined` when the caret's block is not a section's.
 * Owner's report 2026-11-20: the bar line was not written in such a section — `meterAt`
 * found the chords row's `time` in a block already closed and could not say its reach.
 */
function sectionBarMeter(text: string, offset: number, blockStart: number): number | undefined {
    const open = blockStart - 1;
    // The section's `{`: the block enclosing the caret's.
    let parent = -1;
    for (let i = open - 1, depth = 0; i >= 0; i--) {
        if (text[i] === '}') { depth++; }
        else if (text[i] === '{') { if (depth === 0) { parent = i; break; } depth--; }
    }
    if (parent < 0) { return undefined; }
    const name = wordBefore(text, parent);
    if (!name.word || wordBefore(text, name.at).word !== 'section') { return undefined; }
    // The score's meter: the last top-level `time` before the section.
    let score = WHOLE, depth0 = 0;
    scanCode(text, 0, wordBefore(text, name.at).at, i => {
        const c = text[i];
        if (c === '{') { depth0++; } else if (c === '}') { depth0--; }
        else if (depth0 === 0) { const t = timeAt(text, i); if (t) { score = t.meter; return t.length - 1; } }
        return 0;
    });
    // The section's body: its header's `time`, and each block's changes by bar index.
    let header: number | undefined;
    const changes: { bar: number, at: number, meter: number }[] = [];
    let caretBar = -1, depth = 0, bar = 0, inOwn = false;
    scanCode(text, parent + 1, text.length, i => {
        const c = text[i];
        if (c === '{') {
            depth++;
            if (depth === 1) { bar = 0; inOwn = i === open; }
            return 0;
        }
        if (c === '}') {
            if (depth === 0) { return text.length; }   // the section's own close: stop
            depth--;
            return 0;
        }
        if (inOwn && depth >= 1 && i >= offset && caretBar < 0) { caretBar = bar; }
        if (depth >= 1 && c === '|') {
            // One bar line, however it is spelled (`|`, `||`, `:|:`, `|.`).
            let j = i;
            while (j + 1 < text.length && '|:.'.includes(text[j + 1])) { j++; }
            bar++;
            return j - i;
        }
        const t = timeAt(text, i);
        if (t) {
            if (depth === 0) { header = t.meter; }
            else if (!inOwn || i < offset) { changes.push({ bar, at: i, meter: t.meter }); }
            return t.length - 1;
        }
        return 0;
    });
    if (caretBar < 0) { caretBar = inOwn ? bar : 0; }
    let meter = header ?? score;
    // Bar by bar up to the caret's, the first written at a bar standing.
    const byBar = new Map<number, number>();
    for (const ch of changes.sort((a, b) => a.at - b.at)) {
        if (ch.bar <= caretBar && !byBar.has(ch.bar)) { byBar.set(ch.bar, ch.meter); }
    }
    for (const b of [...byBar.keys()].sort((x, y) => x - y)) { meter = byBar.get(b)!; }
    return meter;
}

/** A running duration: the base (4 for a quarter) and its dots. */
type Running = { base: number, dots: number };

/** One countable event of rule 32's walk: the duration it spells (none: it carries the
 * running one), whether it is a bare duration and whether it is an arpeggio. */
type CountedEvent = { end: number, base?: number, dots: number, bare: boolean, arpeggio: boolean };

/** The events of [from, to) as rule 32 counts them — or null at the first thing that is
 * not a countable event (a barrier, a note it cannot slot, a dot with no number). */
function countedEvents(text: string, from: number, to: number): CountedEvent[] | null {
    const out: CountedEvent[] = [];
    for (const event of musicEvents(text, from, to, true)) {
        if (!event.note) { return null; }
        if (isDigit(text[event.start])) {
            // A bare duration: its number and dots are all it is.
            let d = event.start;
            while (isDigit(text[d])) { d++; }
            let e = d;
            while (text[e] === '.') { e++; }
            out.push({ end: event.end, base: parseInt(text.slice(event.start, d), 10), dots: e - d, bare: true, arpeggio: false });
            continue;
        }
        const slots = noteSlots(text, event.start, event.end);
        if (!slots) { return null; }
        const digits = text.slice(slots.marksEnd, slots.digitsEnd);
        const dots = slots.coreEnd - slots.digitsEnd;
        if (!digits && dots > 0) { return null; }
        out.push({
            end: event.end, base: digits ? parseInt(digits, 10) : undefined, dots, bare: false,
            arpeggio: text.startsWith('<<', event.start),
        });
    }
    return out;
}

/** What `events` last, in WHOLE units, from the running duration `running` — which is
 * left where the last of them leaves it. NaN when one is not a duration. */
function lengthOf(events: CountedEvent[], running: Running): number {
    let sum = 0;
    for (const e of events) {
        if (e.base !== undefined) { running.base = e.base; running.dots = e.dots; }
        sum += durationUnits(running.base, running.dots);
    }
    return sum;
}

/** Where the bar holding `at` starts inside the block opening at `blockStart`: just after
 * the last '|' before it that stands IN that block — not inside a voice span's braces,
 * which hold bar lines of their own — or `blockStart`. Rule 32's walkStart. */
function barStartIn(text: string, blockStart: number, at: number): number {
    for (let i = at - 1, depth = 0; i >= blockStart; i--) {
        const c = text[i];
        if (c === '}') { depth++; }
        else if (c === '{') { depth--; }
        else if (c === '|' && depth === 0 && !inStringOrComment(text, i + 1)) { return i + 1; }
    }
    return blockStart;
}

/** The `}` matching the `{` at `open`, or -1 when it closes at or past `limit`. */
function closeOf(text: string, open: number, limit: number): number {
    for (let i = open + 1, depth = 0; i < limit; i++) {
        if (text[i] === '{') { depth++; }
        else if (text[i] === '}') {
            if (depth === 0) { return i; }
            depth--;
        }
    }
    return -1;
}

/** What the bar [from, to) lasts, in WHOLE units, counted from `running` — left where the
 * bar leaves it — or null when something in it cannot be counted. Its items are events
 * and CLOSED voice spans (`voice { … } { … }`): a span lasts what its first voice does,
 * whose timeline it is, and leaves the running duration where the FIRST voice ends —
 * MEASURED with lysc check (2026-10-15): `voice { c4 d } { e8 e e e } c c` is a full bar,
 * `voice { c8 d } { e4 } c c c` five eighths. A first voice written over bars (a '|' in
 * it) ends a bar inside the span, so the bar is counted from its last bar line on
 * (`voice { c1 | d2 } { e1 | f2 } c2` is full). `last` reports the events after the last
 * span, which the caller checks against the caret. */
function lengthOfBar(text: string, from: number, to: number, running: Running,
    last?: { events: CountedEvent[] }): number | null {
    let sum = 0;
    for (let pos = from; ;) {
        let brace = -1;
        for (let i = pos; i < to; i++) {
            if (text[i] === '{' && !inStringOrComment(text, i)) { brace = i; break; }
        }
        if (brace < 0) {
            const events = countedEvents(text, pos, to);
            if (!events) { return null; }
            if (last) { last.events = events; }
            return sum + lengthOf(events, running);
        }
        // A voice span, and nothing else: `voice {` or `voice name {`.
        const named = wordBefore(text, brace);
        const keyword = named.word === 'voice' ? named.at
            : named.word && wordBefore(text, named.at).word === 'voice' ? wordBefore(text, named.at).at : -1;
        if (keyword < 0) { return null; }
        const lead = countedEvents(text, pos, keyword);
        if (!lead) { return null; }
        sum += lengthOf(lead, running);
        // The span's blocks, each `{ … }` after an optional name.
        const blocks: [number, number][] = [];
        for (let open = brace; ;) {
            const close = closeOf(text, open, to);
            if (close < 0) { return null; }
            blocks.push([open + 1, close]);
            let q = close + 1;
            while (q < to && isSpace(text[q])) { q++; }
            let w = q;
            while (w < to && isWordChar(text[w])) { w++; }
            let n = w;
            while (n < to && isSpace(text[n])) { n++; }
            if (text[q] === '{') { open = q; continue; }
            if (w > q && text[n] === '{' && text.slice(q, w) !== 'voice') { open = n; continue; }
            pos = close + 1;
            break;
        }
        const [vStart, vEnd] = blocks[0];
        const voiceBar = barStartIn(text, vStart, vEnd);
        const voice = { ...running };
        if (voiceBar > vStart) {
            // The first voice crossed a bar line: the bar began inside the span.
            const earlier = lengthOfBar(text, vStart, voiceBar - 1, voice);
            if (earlier === null) { return null; }
            sum = 0;
        }
        const tail = lengthOfBar(text, voiceBar, vEnd, voice);
        if (tail === null) { return null; }
        sum += tail;
        running.base = voice.base;
        running.dots = voice.dots;
    }
}

/** The running duration in force at `at`, a bar line or a block's start inside the block
 * opening at `blockStart`: the last one spelled before it, read back a bar at a time —
 * the walk kept to bars, as walkStart explains, not the whole block per keystroke —
 * else `opening`, the one the block opens with. null when a bar back there cannot be
 * counted (its events could change the running value in ways the walk cannot see). */
function runningBefore(text: string, blockStart: number, at: number, opening: Running): Running | null {
    for (let from = at; from > blockStart;) {
        const prevStart = barStartIn(text, blockStart, from - 1);
        const probe: Running = { base: -1, dots: 0 };
        if (lengthOfBar(text, prevStart, from - 1, probe) === null) { return null; }
        if (probe.base !== -1) { return probe; }
        from = prevStart;
    }
    return { ...opening };
}

/** The identifier ending just before `end` (blanks skipped), and where it starts. */
function wordBefore(text: string, end: number): { word: string, at: number } {
    let q = end - 1;
    while (q >= 0 && isSpace(text[q])) { q--; }
    let s = q;
    while (s >= 0 && isWordChar(text[s])) { s--; }
    return { word: text.slice(s + 1, q + 1), at: s + 1 };
}

/** The `{` matching the `}` at `close`, or -1. */
function openOf(text: string, close: number): number {
    for (let i = close - 1, depth = 0; i >= 0; i--) {
        if (text[i] === '}') { depth++; }
        else if (text[i] === '{') {
            if (depth === 0) { return i; }
            depth--;
        }
    }
    return -1;
}

/** The voice span (GRAMMAR §5.1 VoiceBlock: `voice { … } { … }`, each block optionally
 * named) whose block opens at `open` — the `voice` keyword's offset, the blocks before
 * this one, and this one's index — or null when that block is not a voice's. */
function voiceSpanOf(text: string, open: number)
    : { keyword: number, before: { open: number, close: number }[], index: number } | null {
    const before: { open: number, close: number }[] = [];
    for (let p = open; ;) {
        const named = wordBefore(text, p);
        if (named.word === 'voice') { return { keyword: named.at, before, index: before.length }; }
        // A name (`voice sop {`, `} alt {`), then the keyword or the voice before it.
        let q = named.word ? named.at : p;
        if (named.word) {
            const kw = wordBefore(text, q);
            if (kw.word === 'voice') { return { keyword: kw.at, before, index: before.length }; }
        }
        q--;
        while (q >= 0 && isSpace(text[q])) { q--; }
        if (text[q] !== '}') { return null; }
        const prevOpen = openOf(text, q);
        if (prevOpen < 0) { return null; }
        before.unshift({ open: prevOpen, close: q });
        p = prevOpen;
    }
}

/** The words that open a `{ }` holding music that is NOT a run of bars of its own — a
 * tuplet's and a grace's body, a repeat's alternatives, and blocks of no music at all.
 * A block they open is not counted by rule 32 (a '|' does not belong inside it). */
const NOT_BARS = new Set(['grace', 'afterGrace', 'acciaccatura', 'appoggiatura',
    'repeat', 'tuplet', 'score', 'form', 'paper', 'layout']);

/** The words that open a block of settings, which holds no notes at all. (Keywords of Lily#
 * only — EditorWordTablesTests: `header`, `midi` and `markup` stood here until session 1295,
 * LilyPond's words, and a part named `midi` lost its smart typing.) */
const SETTINGS_BLOCKS = new Set(['paper', 'layout', 'fonts']);

/** Whether the caret is inside a block of settings (or a block nested in one): no rule
 * applies there and every key is typed as pressed. The session 1030 audit typed every
 * completion word where it is offered: `paper { size a5 }` lost its 5 — the `a` read as a
 * note and the digit as its duration (a3 became a32, a10 a1). */
export function inSettingsBlock(text: string, offset: number): boolean {
    // One walk back to the start, each unmatched '{' an enclosing block — never forward
    // (blockBounds would read to each block's end on every keystroke; walkStart says why
    // a keystroke must stay cheap).
    for (let i = offset - 1, depth = 0; i >= 0; i--) {
        const c = text[i];
        if (c === '}') { depth++; }
        else if (c === '{') {
            if (depth > 0) { depth--; }
            else {
                // `paper {`, and a named block or a score's change of one: `paper big {`
                // (until session 1419 the name hid the block, and `size a5` lost its 5 there).
                const named = wordBefore(text, i);
                if (SETTINGS_BLOCKS.has(named.word)
                    || (named.word !== '' && SETTINGS_BLOCKS.has(wordBefore(text, named.at).word))) { return true; }
            }
        }
    }
    return false;
}

/** Whether the block opening at `open` is a run of bars rule 32 may count: one named by
 * an identifier (`section A {`, a part's `rh {`, `part rh {`) that is not a NOT_BARS
 * word, and not a tuplet's or repeat's (whose `{` follows a number: `3/2 {`). */
function barsBlock(text: string, open: number): boolean {
    const named = wordBefore(text, open);
    if (!named.word || isDigit(named.word[0]) || NOT_BARS.has(named.word)) { return false; }
    // `tuplet 3/2 bare {`: the word after a ratio is no name.
    if (named.word === 'bare' && isDigit(wordBefore(text, named.at).word[0] ?? '')) { return false; }
    return !NOT_BARS.has(wordBefore(text, named.at).word);
}

/** Rule 32: the bar line a space typed at `offset` writes — `text` holding the space
 * there — or null. See the rule for when, and why so often not. In a voice span it
 * moves on instead: the first voice's first bar full writes `} { ` (the next voice),
 * and a later voice as long as the first writes `} ` (the span closes). */
export function autoBarlinePlan(text: string, offset: number): FixPlan | null {
    if (text[offset] !== ' ' || inStringOrComment(text, offset)) { return null; }
    // The end of what is being written: the rest of the line is blank or closes the block.
    let k = offset + 1;
    while (k < text.length && (text[k] === ' ' || text[k] === '\t')) { k++; }
    const closes = text[k] === '}';
    if (k < text.length && text[k] !== '\n' && text[k] !== '\r' && !closes) { return null; }
    const before = text.slice(0, offset) + text.slice(offset + 1);
    if (offset === 0 || isSpace(before[offset - 1])) { return null; }

    const [blockStart] = blockBounds(before, offset);
    const open = blockStart - 1;
    if (open < 0 || before[open] !== '{') { return null; }
    // A part's block in a section: the section's meter at the caret's bar, by the language's
    // rule (sectionBarMeter) — a chords row's `time` included. Elsewhere the last `time`.
    const meter = sectionBarMeter(before, offset, blockStart) ?? meterAt(before, offset);
    if (!Number.isFinite(meter)) { return null; }

    // What the block opens with: a voice's block the running duration in force where its
    // span opens (each voice of a span starts from there — MEASURED, lysc check 2026-10-15:
    // `c8 voice { d … } { e … }` counts both voices in eighths), any other a quarter.
    let opening: Running = { base: 4, dots: 0 };
    let barsFromBlock = true;     // the block's first bar is a whole bar of the meter
    const span = voiceSpanOf(before, open);
    if (span) {
        const [outerStart] = blockBounds(before, span.keyword);
        const spanBar = walkStart(before, outerStart, span.keyword);
        // The span must open on a bar line: mid-bar, its first bar is a remainder.
        const lead = countedEvents(before, spanBar, span.keyword);
        if (!lead || lead.length > 0) { return null; }
        if (spanBar === outerStart && before.lastIndexOf('partial', span.keyword) >= 0) { return null; }
        const atSpan = runningBefore(before, outerStart, spanBar, opening);
        if (!atSpan) { return null; }
        opening = atSpan;
    } else if (!barsBlock(before, open)) {
        return null;
    } else if (before.lastIndexOf('partial', offset) >= 0) {
        barsFromBlock = false;    // a pickup is shorter than the meter on purpose
    }

    const barStart = barStartIn(before, blockStart, offset);
    // A percent mark is its bar — `%` one bar, `%N` N bars, whole by the grammar — alone after
    // a bar line (a `break` may stand before it): the space after it writes the bar line, so
    // `%␣%␣%␣` leaves `% | % | % |`, the spelling the bar lines left out are read as.
    if (!span && barStart > blockStart && /^(?:break\s+)?%\d*$/.test(before.slice(barStart, offset).trim())) {
        return {
            edits: [{ at: offset + 1, ins: '| ' }], caret: offset + 3,
            what: 'space typed -> a percent mark is its bar: | written after it',
        };
    }
    // A '*' scales what it follows (`R1*2`, `c4*2/3`), which the walk passes over.
    if (before.slice(barStart, offset).includes('*')) { return null; }
    if (barStart === blockStart && !barsFromBlock) { return null; }
    const running = runningBefore(before, blockStart, barStart, opening);
    if (!running) { return null; }
    // The bar, a closed voice span in it counted as its first voice (lengthOfBar); `bar`
    // is what follows the last span, where the caret is.
    const tail = { events: [] as CountedEvent[] };
    const length = lengthOfBar(before, barStart, offset, running, tail);
    const bar = tail.events;
    if (length === null || bar.length === 0) { return null; }
    // The space ends the bar's last event — after its glued marks, nothing else.
    if (postEventsEnd(before, bar[bar.length - 1].end) !== offset) { return null; }
    // A bare duration repeats the event before it: with none before it in the block, or
    // after an arpeggio, it is LYS0016 — no count.
    const opensBlock = barStart === blockStart && !before.slice(barStart, offset).includes('{');
    if (bar[0].bare && opensBlock) { return null; }
    if (bar.some((e, n) => e.bare && n > 0 && bar[n - 1].arpeggio)) { return null; }
    const barFull = length === meter;

    const barline: FixPlan = {
        edits: [{ at: offset + 1, ins: '| ' }], caret: offset + 3,
        what: 'space typed -> the bar is full: | written after it',
    };
    if (!span) { return barFull ? barline : null; }
    if (span.index === 0) {
        // The first voice: its first bar full moves on to the next voice; a voice already
        // written over bars (a '|' in it) goes on bar by bar.
        if (!barFull) { return null; }
        if (before.slice(blockStart, offset).includes('|')) { return barline; }
        // `} { ` — a '}' already after the caret (VS Code closed the '{') closes the NEW voice.
        return {
            edits: [{ at: offset + 1, ins: '} { ' }], caret: offset + 5,
            what: 'space typed -> the first voice\'s bar is full: } { opened the next voice',
        };
    }
    // A later voice: as long as the first, the span closes; a bar of it full, a bar line.
    const first = span.before[0];
    const firstEvents = countedEvents(before, first.open + 1, first.close);
    const mine = countedEvents(before, blockStart, offset);
    if (!firstEvents || !mine || firstEvents.length === 0) { return null; }
    const firstLength = lengthOf(firstEvents, { ...opening });
    const myLength = lengthOf(mine, { ...opening });
    if (myLength === firstLength) {
        // `} ` — over the '}' already after the caret, if VS Code closed the '{'.
        const end = closes ? k + 1 : offset + 1;
        return {
            edits: [{ at: offset + 1, del: end - (offset + 1), ins: '} ' }], caret: offset + 3,
            what: 'space typed -> the voice is as long as the first: } closed the span',
        };
    }
    return barFull && myLength < firstLength ? barline : null;
}
