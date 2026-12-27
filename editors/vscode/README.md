# Lily# Studio

**Lily# Studio** is the editor for **Lily#**, a music notation language: write sheet music as
plain text and watch it engrave beside you. A `.lys` file gets a
live score preview that plays back, and the editor gets completion, diagnostics,
formatting and navigation over it — the compiler and its language server are bundled, so
there is nothing else to install.

**From a recording to a score** — Lily# Studio reads an MP3 into a score with the sung melody and its words, the chords, the bass and the drums, and plays each part of the recording alone. Click the picture to watch it on YouTube (1:45, with sound):

[![Lily# Studio in VS Code: the words of a song in the source, and the same words under the notes of the score read from its recording](https://raw.githubusercontent.com/yotsuda/LilySharp/master/site/videos/from-a-recording.png)](https://youtu.be/o6m6mSmoqFs)

Music in the video: [“Waiting Takes Time”](https://www.joshwoodward.com/song/WaitingTakesTime) by Josh Woodward, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

## Start here: File > New File… → Lily# Score…

**File > New File… → *Lily# Score…*** is the door to everything: it asks where the piece
starts. (The walkthrough *Get started with Lily#*, on VS Code's Welcome page, has it as a button.)

- **Blank** — from the New Score template, which you can make your own (the ⚙ beside it).
- **Compose with AI…** — Copilot's chat writes a new piece from what you describe.
- **Audio (MP3, WAV, …)…** — a song written down from a recording by Orecchiante: the tempo, bar
  lines and sections, the chords, the sung melody with its words, the bass and the drums, the
  recording playing beside it. The words come from a timed lyrics file: your own `.lrc` beside the
  recording, or one fetched from [LRCLIB](https://lrclib.net), asked first. LRCLIB is the only site
  anything goes to, and it gets only the song's title and artist (the recording's tags, else its
  file name), its length in seconds, the words you type to search for it, and Orecchiante's name
  and version.
- **Scan (PDF, image)…** — printed music read by Calamo.
- **MusicXML, MIDI or ABC…** — a file from another program, brought in.

## About

The layout engine is in part a **port of LilyPond**, the GNU music typesetter: beam
quanting, slur and tie scoring, skylines, springs and page breaking are modified
translations of LilyPond's own algorithms rather than independent approximations. So the
engraving is derived from LilyPond's — without LilyPond, or anything else, having to be
installed. The language, by contrast, is deliberately not LilyPond's.

**Version 0.21.0** — the bundled language server and the `lysc` compiler carry the
same number. See the [changelog](https://github.com/yotsuda/LilySharp/blob/master/editors/vscode/CHANGELOG.md) for what is in this release.

## Features

### The preview

- **Live, beside the file**: it opens by itself (`lilysharp.preview.openWithScore`; `Ctrl+K V` by
  hand), redraws as you type, and follows whichever `.lys` is in front — the lock in its title
  bar keeps it on one file. Its pages stand apart as sheets of paper.
- **Score and editor in step**: click a note or a bar to put the caret there; move the caret
  and its note lights. Right-click a note or a bar and choose *Ask AI in Chat…* to hand it to
  the chat as a hint; to hint several bars, select them in the editor.
- **The header**, from the left: the score to show, Export (PDF, PNG, SVG; MP3, WAV and an MP4 of
  the pages with each note lit, as the preview plays it; the words as a timed `.lrc`, VOCALOID `.vsqx`;
  MIDI, MusicXML, LilyPond `.ly`) and ✨ Ask AI; ⏮ ▶ ⏸ ⏹ and Repeat, with the bar and the time it stands at; the Tempo key and the mixer; the pages; Range.
  On a narrow pane the header's groups wrap onto the next row.
- **Range**: each part's lowest (▼) and highest (▲) note, spelled as written, with the bar it
  stands in — click to find it on the score — and its **tessitura**, where it spends four-fifths
  of its sounding time, over a small chart of the time on each semitone.

### Playback and practice

- **▶ plays the score** from the A flag (click a bar to move it), or with A-B on (`Shift+click` a
  bar for B), **the bars A to B**, every part sounding there. The
  notes playing light as they sound. Hold `Alt+P` to hear the note under the caret; `Alt+M`
  plays its bar.
- **The Tempo key** (a metronome, before the mixer's): the **tempo** on a fader, 50–200% (a double-click: 100%); the **count-in**, one
  bar of clicks before the music comes in; the **metronome**, a click on every beat, the bar's first louder. The key stays lit while any of them is changed.
- **The mixer** (three faders, beside it): **each part on or off** — sing yours against the others —, its fader and pan, the file's mixes. A change while playing goes on from the same place — and so does an edit of the score itself, heard at once (a `midiInstrument` rewritten changes the sound without a restart).

(The sound — a SoundFont, or your own MIDI instruments — is under [Sound](#sound) below.)

### AI

Uses the language models VS Code offers — GitHub Copilot's, or another provider's.

- **✨ Ask AI in Chat (`Ctrl+I`)**: the preview's ✨, Ctrl+I and the right-click menus open
  Copilot's chat with the file — or the note or bar right-clicked, or the editor's selection — in its input — say what to change and send. The chat reads the score as it
  stands, and its change goes into the score at once, as one unsaved edit (`Ctrl+Z` undoes it): over
  the score, *AI changed:* names each place — ▶ plays it — with **Before** (the score as it was) and
  **Undo**, the notes added in green. A change that would break the score goes back to the chat.
- **Compose with AI** (File > New File… → *Lily# Score…* → *Compose with AI…*, or just ask
  in Copilot's chat): the chat composes a new piece into a new, unsaved score named after its
  title — never over the score that is open. Pick a strong model in the chat's model menu.
- **Lily#: Rewrite with AI…** (the command palette): Lily#'s own, without the chat — say what to change ("add a bass
  line", "make bar 5 a fill") and the AI rewrites the score. The text selected in the editor is a
  hint of where to look; the whole score stays open to change. Every answer is compiled
  and checked first, then shown **before** anything is written: the score as it is and as it
  would be, what changed in green, the AI's note on what it did, ▶ to hear it, *Ask Again…* to
  refine it, Accept or Reject.
- **Ghost Completion** (off by default, `lilysharp.ai.ghostCompletion`): the next bar suggested
  as you type, after a bar line — compiled first, shown only when valid.
- *Lily#: Select AI Model…* picks the model for each (`lilysharp.ai.editModel`,
  `lilysharp.ai.ghostModel`); left empty, a large model edits and a fast one completes.
- **Claude Code**: where it is installed, Lily# asks once whether to add its MCP server (Lily#'s tools) to it; nothing is added
  without your saying so. **Lily#: Add the MCP Server to Claude Code** in the Command Palette adds it
  at any time, **Lily#: Remove the MCP Server from Claude Code** takes it off again. The server runs
  from a copy in `%LOCALAPPDATA%\LilySharp\mcp` (so an open Claude Code never stops the extension
  from updating); removing it, or uninstalling the extension, deletes that copy. To know whether to ask, Lily# runs
  `claude --version` and `claude mcp get lilysharp` when it starts — they only read; once the server is added, the
  copy is brought up to each new version of Lily# without asking.

### Scans (Beta)

With the separate **Calamo** extension (`yotsuda.calamo`, Windows x64),
*Lily#: Convert Image/PDF to Lily# (.lys)…* reads a scan or a PDF of printed music into a
`.lys`, marks with `@todo` what it was unsure of, and shows the page beside the score.
*Fix OMR Marks with AI…* proposes a fix for each marked bar, checked against the scan;
*Edit Bars Beside the Scan* edits them by hand in the same panel.

### More commands

The editor's right-click menu shows, at its top, what acts on the thing under the caret — *Split
Section Here* on a bar line or a `break`, *Join Sections* on a section's head or a selection across
sections, the chord conversions on a chord; *Go to the Same Bar in Another Part…* stands right under Go to Definition / Go to References — and gathers the rest by purpose:

- **Lily#: Sections** — Join Sections, Split Section Here, Split Sections to Match a Part, Extract
  Phrase from Section, Regroup (by part ⇄ by section)

In the preview, right-click a bar line: inside a section, *Split Section Here*; on the bar line
between two sections (the left half of a section's first bar, the right half of its last),
*Join Sections Here*, which joins the section before it with the one after it. Both work on
sections written inside a part (`part melody { section A { … } }`, as a new score is written).

To mend a chart read at half the bar's length, select its bars and choose *Join Bars in Pairs…*
from the lightbulb: `C | D |` becomes `C D`, and the recording's bars in `<name>.orecchiante.json`
are joined with them, so the recording still plays with the chart bar for bar.


- **Lily#: Parts & Tracks** — Add Chord Track…, Write a Harmony Part…, Write a Singer's Notes Out
  as a Part, Write Repeat Signs in Every Part, Keep Repeat Signs in One Part
- **Lily#: Notation** — Convert Octaves to Absolute / Relative, Respell Notes to Key…, Guess Section Key…
- **Lily#: Clean Up** (when the file has any) — Resolve All TODOs, Remove All @or, Remove All String Numbers
- **Lily#: Scan** (with a scan beside the file) — Fix OMR Marks with AI…, Edit Bars Beside the Scan, Show Original Scan

The preview's right-click menu groups its own: the selection, playback, the section (*Split Section
Here* on the bar line nearer the pointer), the marks (TODOs, `@or`) and the view. New Score (from a
template you can make your own: *Edit New Score Template*) and Import MusicXML, MIDI or ABC… are in the
Command Palette; File > New File… has one entry, *Lily# Score…*, which asks where the piece
starts: Blank (⚙ edits the template) or Compose with AI…, or from a recording, a scan, or MusicXML,
MIDI or ABC. Every command, with examples:
[the editor commands](https://yotsuda.github.io/LilySharp/commands.html).

### Writing

| Feature | Description |
|---------|-------------|
| **Syntax Highlighting** | Full semantic highlighting for pitches, dynamics, articulations |
| **Diagnostics** | Real-time error and warning display |
| **Code Completion** | Auto-complete for keywords, pitches, durations, dynamics |
| **Hover Information** | Documentation on hover for syntax elements |
| **Caret status line** | With the caret on a note or a chord, the status bar says where it stands and what it is — `bar 12 · beat 2 + 1/2 · D4 sounds C4` (the part, the bar the page prints, the beat, the written pitches and, on a transposing part, what they sound). With the caret on a setting, it says what the setting does — a clef's middle line (and that it moves no note), a key's sharps or flats and relative key, an `octave` (the written register), a `transposition` (written C4 sounds C3), a `tuning`'s strings by number (a re-entrant one named), a `midiInstrument`'s GM number and family, an `instrument` preset's defaults, a staff group, a bar line (`:\|*3` plays 3 times), a section a `form` names (its bars, and which of the times the form names it this one is), a page size, a `time` (`6/8`: 2 beats of a dotted quarter), a `tempo` (how long a beat lasts; a marking alone is only printed), a dynamic (its meaning and the MIDI velocity it plays at) and the common articulations and marks (`@staccato`, `@fermata`, `@rit` …) — in the status bar rather than a hover, so the text stays in view |
| **Document Outline** | Navigate score structure in the outline view |
| **Go to Definition** | Jump to variable declarations (F12) |
| **Find References** | Find all uses of a variable (Shift+F12) |
| **Rename Symbol** | Rename variables across document (F2) |
| **Code Folding** | Collapse music blocks and structures |
| **Document Formatting** | Auto-format with configurable indentation |
| **Code Actions** | Quick fixes and refactoring suggestions |
| **Signature Help** | Parameter hints while typing keywords |
| **Staves into a Group** | Select two or more `staff` rows in a `score`, press `Ctrl+Space` and pick `grandStaff`, `staffGroup`, `choirStaff`, `condensedStaff` or `combinedStaff`: the rows move inside it |
| **Typing Aids** | An octave mark, duration digit, dot, `\` or `@` typed anywhere on a note lands in its slot on that note, and `#` writes the sharp into its name (`c4` → `cis4`); a digit always leaves a valid duration (`c1` + `2` → `c2`, `c4` + `6` → `c64`; 5, 7, 9 and 0 leave the note unchanged); on a note inside a chord's brackets a digit, dot, slur or beam is the whole chord's; selected notes take `(`, `[` and `<` on the notes (`c4( d e)`, `c8[ d e]`, `<c d e>4`); chords, slurs, beams and ties keep their two ends paired. Works per cursor with several cursors. Turn it all off with `"lilysharp.editing.typingAids": false` |
| **A Page's Text** | The text between ```` ```md ```` and its closing fence (printed under the title, or with `end` under the last system) is coloured and edited as Markdown: headings, bold, italic and lists in their colours, Toggle Comment and brackets as in a `.md` file, Enter on a list item begins the next one (and ends the list on an empty item), and `*`, `_` or a backtick typed over a selection surrounds it. The opening line's words (`end`, `box`, `center`, `xMargin 20mm`, `yMargin 2`) are completed and coloured |
| **Document Highlight** | Highlight all occurrences of selected variable |
| **Split Sections to Match a Part** | One part has cut a section into several (`vn1: section A` + `section B`) while the others still write it whole: cuts the others at the same bars into the same sections (chord rows and lyrics tracks too) and makes the forms play `A B` where they played `A`. Palette command, and a quick fix on the "not the same length" warning. One confirmation shows the plan; it is checked first (every cut part sounds and counts as before) and applied as one edit. A tie, slur or other span across a cut, or a cut mid-bar, is reported instead. Files grouped by part |
| **Section CodeLens** | Over a section's first declaration: its length, who writes it (parts, chord rows, lyrics tracks — by name, or counted when many) — or each length with who writes it when they disagree — and how often each form names it. A later declaration shows a line only when its length differs from what most of the others write. Click to list everything that writes it |

### Stepping and Audition

| Key | What it does |
|-----|--------------|
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **note** | Moves it to the next note of the key in force, spelled as the signature spells it: `key c major` walks the white keys (`c` → `d` → `e` → `f`), `key f major` steps `a` → `bes` → `c`, `key g major` `e` → `fis` → `g`. A minor key walks its signature and its leading tone too (`key a minor`: `g` → `gis` → `a`), a church mode its own signature, `key custom …` the notes it writes. A note off the key steps to the nearest note of the key that way (`key c major`: `cis` Up → `d`, Down → `c`). The note keeps its pitch: when the new letter would land in another octave (`b'` → `c''`; in relative octaves `f b` → `f c'`) the octave marks are corrected. Inside `< >` / `<< >>` only the member under the caret moves; on the chord's `>` or its duration the chord **inverts**: Up raises its lowest member an octave (`<c' e' g'>` → `<c'' e' g'>`), Down lowers its highest, and the other members keep their pitches (`Ctrl+Shift+PageUp` / `PageDown` there move the whole chord: `<c' e' g'>'`). With a selection, every note in it steps. A scale degree or a quarter tone moves by octave only |
| `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` on a **note** | Adds one `'` (Up) or `,` (Down) after the pitch — or takes away one of the other mark if the note has it. Inside `< >` / `<< >>` only the member under the caret moves; on the chord's `>` or its duration, the marks after the bracket move the whole chord. With a selection, every note in it steps. It is a plain mark edit: in relative octave mode the notes after it follow |
| `Ctrl+Shift+Down` / `Ctrl+Shift+Up` on a **chord** — an `@chord(…)` or a `chords` row entry | A chord draws a diagram only where its shape is written or the file's `chordShapes { }` lists it — unless the score's layout says `chordDiagrams all`, where every chord draws, its usual shape when none is written; there Down on a name alone writes the NEXT shape and Up at the usual shape does nothing. On a name alone, Down writes its usual shape — LilyPond's predefined one, else Lily#'s first — and the diagram appears: `@chord(Cm7)` → `@chord(Cm7 x35343)`, `G` → `G(320003)`. Further Downs (and Ups) walk Lily#'s shapes, frets 10–15 included — written with a `-` on each side of a two-digit fret (`@chord(Cm 8xx888)` → `@chord(Cm 8xx88-11)`; frets 10, 9, 9 are `10-9-9`), and one character per string whenever every fret is 9 or less; Up back at the usual shape removes it, and the diagram goes; Up on a name alone does nothing. With several shapes written (`F(133211 2010)`) the one for the chord's tuning steps. A shape with muted strings steps from the shape it mutes. The status bar says where it is (`Cm7: shape 4 of 33 (x3x546)`). Stretch shapes — fretted frets five apart, hard to play — are left out; a stretch shape already written steps to the shapes that sort around it. With the caret on a shape, `Ctrl+Shift+PageUp` / `PageDown` step it through the same shapes with the five-fret stretch ones stepped in among them, so the two pairs can be mixed anywhere (`@chord(Cm7 xx5546)` → `@chord(Cm7 8xx546)`; the status bar says `Cm7: shape 8 of 53 (8xx546, stretch)`). Hover a chord with no shape to see what Down would write |
| Either pair on a **`tempo`** — the caret anywhere from `tempo` to its last value | `Ctrl+Shift+Up` / `Ctrl+Shift+Down` change the metronome number by 1, `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` by 10 (`tempo "Allegro" 4 = 120` → `130`). Only the number of beats per minute steps, never the beat unit or a `swing 16`; it stops at 1. A tempo with no number (`tempo "Allegro"`, `tempo swing`) steps nothing, and the status bar says so |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`key`** — the caret anywhere from `key` to its mode | Moves it a fifth round the circle, one sharp more (Up) or one flat more (Down): `key c major` → `key g major` → `key d major`, Down → `key f major`. The mode stays (`a minor` → `e minor`, `d dorian` → `a dorian`); it stops at seven sharps or flats; flats are written the file's way (`ees` / `es`). Only the signature changes, not the notes after it. `key custom …` steps nothing |
| `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` on a **`key`** | PageUp switches to the **parallel** key — the same tonic, the other mode (`key c major` ⇄ `key c minor`); PageDown to the **relative** key — the same signature, the other mode (`key c major` ⇄ `key a minor`, `key g minor` ⇄ `key bes major`). Major and minor only; a church mode (`dorian` …) says so. Only the signature changes, not the notes |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`clef`** | Steps it one clef at a time in the order `Ctrl+Space` lists them, `treble` at the top: `treble` `treble^8` `treble_8` · `soprano` `mezzosoprano` `alto` `tenor` `baritone` · `bass` `bass_8` · `percussion`. Down goes down the list, Up back up; it stops at either end. `Ctrl+Shift+PageUp` / `PageDown` jump a group to its usual clef — `treble` ⇄ `alto` ⇄ `bass` ⇄ `percussion`. Works on a part header's `clef` (`part lh { clef bass }`, all eleven), on a `clef` inside music, and on a score row's clef word — `condensedStaff alto { … }`, `combinedStaff bass { … }`, `staff bass gt` — (the five these take: `treble` `treble_8` `alto` `tenor` `bass`). Only the clef changes, not the notes |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **dynamic** — the caret after its `@` | Steps it a level, `pp` → `p` → `mp` → `mf` → `f` → `ff` (`ppppp` to `fffff`; `Ctrl+Shift+PageUp` / `PageDown` do the same). On `@cresc` / `@decresc` / `@dim`, Up writes `@cresc` and Down `@decresc` — a second press stays. The accent dynamics step among themselves, `@fp` → `@sfp` → `@rf` → `@rfz` → `@sf` → `@fz` → `@sfz` → `@sffz`, stopping at either end |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on an **articulation** — the caret after its `@` | Steps it along its group (either pair), Up towards the up-bow, the hammer-on, the longer, the stronger, the one above; it stops at either end: `@downBow` → `@upBow`, `@pullOff` → `@hammerOn`, `@staccatissimo` → `@staccato` → `@portato` → `@tenuto`, `@accent` → `@marcato`, `@shortFermata` → `@fermata` → `@longFermata`, `@mordent` → `@prall`, `@reverseTurn` → `@turn`, `@pralltriller` → `@trill` → `@trillSpan` (stepping back deletes its `@!trillSpan`), `@heel` → `@toe`, `@scoop` → `@plop`, `@fall` → `@doit`, `@breath` → `@caesura`, `@stemDown` → `@stemUp`, `@15mb` → `@8vb` → `@8va` → `@15ma`, `@rall` → `@rit` → `@accel` (Down goes back). Related marks are a key apart even where the order means little: `@unaCorda` → `@sostenuto` → `@sustain`, `@editorial` → `@courtesy`, `@repeatTie` → `@laissezVibrer`, `@flageolet` → `@harmonic`, `@arpeggio` → `@arpeggio(bracket)` — a span's `@!` end changes with its start, and on the end (`@!accel`) the keys step the start and the end together. A span start that nothing closes (`@rit` with no `@!`) gets its end when it steps: `@!accel` on the last note of its bar, or of the next bar when it stands on that last note itself. An argument from a list steps too: `@notehead(…)`, `@pluck(…)` and `@figuredBass(…)` down the list `Ctrl+Space` shows, `@mark("A")` to the next letter (or number) Up, `@finger(…)` and `@bend(…)` Up the larger, `@feather(…)` Up to `right`. A `.up` / `.down` stays. On `@tap` and the other marks in no group the keys step the note, member or chord they are written on — as on any `@` with nothing of its own to step: a bare `@chord` on `<c' e' g'>` inverts the chord, as from its `>` |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`time`** | Steps the beats by 1 (`time 3/4` → `time 4/4`, never below 1); `Ctrl+Shift+PageUp` / `PageDown` walk the common meters by the length of the bar — `3/8` `2/4` `6/8` `3/4` `2/2` `4/4` `9/8` `12/8`, so `6/8` ⇄ `3/4` and `2/2` ⇄ `4/4` are one press apart; a meter off the list steps to the next longer or shorter one. An additive meter (`3+2/8`) and `time none` step nothing |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a part's **`octave N`** | Steps N by 1, 0 to 8 (either pair) — every bare note of the part moves with it |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on an **`octave absolute`** / **`octave relative`** — the file's or one inside music | Up runs *Lily#: Convert Octaves to Absolute*, Down *Convert Octaves to Relative* (either pair): the whole file is rewritten into that mode, every note keeping its pitch, and the file's `octave` line stays, naming the new mode (one undo restores it). To change the word alone, type it |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a typed **`pitch written`** / **`pitch concert`** — the file's line or a part header's | Down writes `concert`, Up `written` (either pair), and the music it governs is rewritten so the piece sounds as before: a bass or a piccolo moves by the octaves it transposes, a part that does not transpose stays, and a B♭ trumpet or an E♭ saxophone is respelled — its notes and its keys moved by the interval between its page and its sound. Typed as its player reads it, a part with no key of its own gets the file's key moved the same way (`key g major` for a trumpet in an F major piece); back at concert pitch that key goes again. A part that shares a section's key with the others keeps its letters under its own `pitch` (switched on its own header, the step is refused), and the status bar says why. Nothing changes when the rewrite would not sound note for note the same |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on an entry of a **`fonts { }`** block — the caret anywhere from its key to its last name | Writes the next (Down) / previous (Up) font for that key, down the list as `Ctrl+Space` shows it (either pair). On **`music`**: the music fonts this machine can engrave in — Emmentaler, the bundled SMuFL fonts (Bravura, Leland, Petaluma), then the SMuFL fonts found in `lilysharp.fonts.folders`, `LILYSHARP_FONT_PATH` and the SMuFL folders. On a text key (**`bend "TeX Gyre Heros"`**, `serif`, `lyrics` …): the faces its completion offers, in the same order. On a fallback list (`music "Bravura" "Leland"`) the name under the caret steps. It stops at either end; the status bar says where it is |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`size`** / **`step`** in a `fonts { }` block — the caret from the word to its number | Up makes it larger. `size` (staff spaces, 0.5 to 20) moves by 0.1 (`lyrics size 2.2` → `2.3`), and `Ctrl+Shift+PageUp` / `PageDown` by 1; `step` (font-size steps, −12 to +12) moves by 1 on either pair, written signed (`+2`, `0`, `-1`) |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a part's **`midiInstrument "…"`** | Steps through the 128 General MIDI names one program at a time, read as a list with program 1 at the top: Down goes down it (`"acoustic grand"` → `"bright acoustic"`), Up back up; `Ctrl+Shift+PageUp` / `PageDown` jump a family of eight (piano, chromatic percussion, organ, guitar …). The new instrument sounds through the open preview: a guitar, a plucked bass, a violin, viola, cello, contrabass or banjo strums its open strings as a `tuning` does (a bass's apart), any other one note in its program. Typing or completing the name sounds it too, once it is one of the 128 — the caret passing over it does not |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a score's **`grandStaff`** / **`staffGroup`** / **`choirStaff`** / **`condensedStaff`** / **`combinedStaff`** — the caret on the word | Writes the next (Down) or previous (Up) in the order `Ctrl+Space` lists them: `grandStaff` (a brace, bar lines through), `staffGroup` (a bracket, bar lines through), `choirStaff` (a bracket, bar lines per staff), `condensedStaff` (the parts on one staff), `combinedStaff` (two parts on one staff, merged) — the last only when there are exactly two parts, else the walk passes it by and the status bar says so; it stops at either end. `Ctrl+Shift+PageDown` / `PageUp` jump between the two families — the bracketed groups and the one-staff kinds — to each one's usual kind: `grandStaff` ⇄ `condensedStaff`. Between the groups, and between the two one-staff kinds, only the word changes. Into `condensedStaff` / `combinedStaff` the `staff` rows become bare names (`choirStaff { staff s staff a }` → `condensedStaff { s a }`, the line breaks kept) — the staves' common clef going after the keyword once (`staff treble s staff treble a` → `condensedStaff treble { s a }`); staves of different clefs, a nested group or a lyrics row stay a group — and out of them each name becomes a `staff` row again, a written clef going onto each |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a score's **`staff`** / **`tab`** row — the caret on the word | Switches it to the other: `staff gt` ⇄ `tab gt` (either pair). A staff's clef word and a tab's tuning word go (`staff bass gt` → `tab gt`); the rest of the row stays. A `staff` inside a group stays a staff — a group holds no tab |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on the **part a score row names** — `staff melody`'s `melody`, a `tab`'s part, a name in `condensedStaff { … }` / `combinedStaff { … }` | Writes the file's next (Down) or previous (Up) part, in the order the parts are declared (a `part NAME` header or a section's `NAME { … }`); it stops at either end (either pair). The status bar says which of how many |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on the number of a staff row's **`as lines N`** | One line more (Up) or fewer (Down), 1 to 5 (either pair): `staff melody as lines 1` → `2` |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a staff row's **`as` selector** — `lines`, `removeEmpty`, `pitch` — or on a `removeEmpty` / `pitch` value | On the word: the next (Down) or previous (Up) selector in the order `Ctrl+Space` lists them, written with its first value (`as lines 1` → `as removeEmpty true` → `as pitch transposed`); one the row already writes is passed by, and an ossia takes no `pitch`. On a value: `removeEmpty` `true` `all` `false`, `pitch` `transposed` `concert`. It stops at either end (either pair) |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **section a `form` names** (`A`, `~A`), or the **part after `on`** in a `singer` line or a score's `lyrics` row | The file's next (Down) or previous (Up) section in the order declared — a `~` stays — or, for `on`, the next part (then the named voices); it stops at either end |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`language`** — the word or its name, on the file or on a lyrics track | Goes through `japanese`, `english`, `chinese` and `korean`, Down the next, stopping at either end (either pair) |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` with a note's **length selected** (`c'4` with the `4` selected) | A longer (Up) or shorter (Down) note value, the dots kept, on a note, a rest or a chord; the new length stays selected, so the keys go on stepping it. A caret there still steps the pitch |
| `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` on a **`chords` row entry**, a named **`@chord(…)`** or a named **`diagram(…)`** / **`chord(…)`** item | Walks the seventh chords of the key in force instead of the shape: in C major `Cmaj7` → `Dm7` → `Em7` → `Fmaj7` → `G7` → `Am7` → `Bm7-5`, stopping at I and at VII, from the degree the name's root stands on (`C`, `C7` and `Cmaj7` all stand on I); the status bar says `Dm7: IIm7 of c major (2 of 7)`, and the new chord sounds. A minor key walks its natural-minor sevenths; with no `key`, C major. A shape written on it goes with the old chord; a shape with no name (`@chord(x32010)`, `diagram(x32010)`) moves nothing on this pair. A root outside the key, or a Roman degree, steps nothing and says why. With the caret ON a shape of an `@chord(…)` or an item (not a row entry), named or not, this pair steps that shape instead, through the shapes with a five-fret stretch too |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` with a **chord name selected** (a `chords` entry, an `@chord(…)`'s name) | The next (Down) or previous (Up) quality: (major) `m` `7` `maj7` `m7` `6` `m6` `9` `m9` `sus2` `sus4` `7sus4` `dim` `dim7` `m7b5` `aug` — the root and a `/bass` kept. A name with an alteration list or a written shape is left alone. A caret there still steps the diagram's shape |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **bar line** | The next (Down) or previous (Up) bar line, stopping at either end: `\|` (single) `\|\|` (double) `\|:` `:\|` `:\|:` (the repeat signs) `\|.` (final) `!` (dotted). Every one ends the bar; a repeat sign changes the playing order as well, for every part. In a `phrase` the walk is the looks alone — `\|` `\|\|` `\|.` `!` — since a phrase takes no repeat sign. A caret touching a note and a bar line steps the note. In a `form { }` the walk is the same list, the order its `Ctrl+Space` lists them in; a `\|` there is a plain divider, drawing nothing. A `\|:` wants its `:\|` (the form says so until it is written); a `:\|*3` stepped away loses its count. On the count itself (the `3` of `:\|*3`) the keys play the repeat once more or once fewer, from 2 |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **navigation mark** in a form — `segno`, `dc al fine` … | Steps it among its kin in the order `Ctrl+Space` lists them, Down the next, stopping at either end: `segno` ⇄ `coda`, `to coda` ⇄ `fine`, and `dc` `ds` `dc al fine` `dc al coda` `ds al fine` `ds al coda` |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **music keyword** — `grace`, `acciaccatura`, `appoggiatura`, `break`, `pageBreak`, `noBreak`, `noPageBreak` | Steps it among its kin, stopping at either end: Down `grace` → `acciaccatura` → `appoggiatura` (the order `Ctrl+Space` lists them), Up `break` → `pageBreak` and `noBreak` → `noPageBreak`. The music it governs stays |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **number in the music** | A `tuplet`'s ratio walks the usual ones, Up for more notes: `2/3` `3/2` `4/3` `5/4` `6/4` `7/4` `9/8`. A `repeat tremolo N`'s strokes and a rest's `R1*N` bars step by one, from 1. A `partial`'s length walks the note values, Up for a longer pickup (`partial 4` → `2`), its dots kept (either pair) |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **percent mark** (`%`, `%N`) | Repeats one bar more (Up) or fewer (Down): `%` → `%2` → `%3`, and back to `%`, the spelling of one bar (either pair; 1 to 64) |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a part's **`instrument`** preset | The next (Down) or previous (Up) preset in the order `Ctrl+Space` lists them (`instrument alto-sax`, a display name after it kept); the new preset sounds in its own program — a preset with strings (`guitar`, `bass`, `ukulele`, `violin`, `banjo` …) strums its open strings as a `tuning` does, a piano hand (`piano-right`, `piano-left`) sounds a Cmaj7, any other one note — and typing or completing it sounds it too |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **value word** right after its keyword | The next (Down) or previous (Up) value in the order `Ctrl+Space` lists them, stopping at either end: a part's `transposition` (`8va` …) and `pedal`; `pitch` — how notes are typed at the top of the file and in a part header, how a page prints in a score header; a layout's `markTempo`, `barNumbers` (`every N` gains a `4`), `accidentals`, `sectionLabels`, `partCombineText`, `chordQualities`, `minorChords`, `chordDiagrams`, `chordTuning`, `chordNames`, `chordList`, `compressRests`, `sectionLabelAlign`, `voltaBracket`; a `paper` `size` (`a4` → the next page); a score row's `chords … as roman` / `names`, `tab … as numbers` / `full`; a fonts entry's `as serif` / `sans`. A word the list lacks is left to fix by hand |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **number in a `layout { }`** | A line thickness or stem length (`Stem.thickness 1.3`, `lineThickness 0.1`, `LedgerLine.thickness 1.0 0.1` …) steps by a small step, `Ctrl+Shift+PageUp` / `PageDown` by a large one — sized to the key (0.1 and 0.5 for `Stem.thickness`, 0.01 and 0.05 for `lineThickness`), never under its least, the status bar naming the default. `voltaBracket N` and `barNumbers every N` step by one, four on the PageUp / PageDown pair |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on the file's **`capo N`** line | The fret, by one, 1 to 11 (either pair); after `capo ` the completion ranks the frets by their barre chords, and the hover shows the same ranking |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a part's **`tuning`** | Steps through the tunings in the order `Ctrl+Space` lists them, family by family — the guitars (`guitar` … `guitarAsus4`), the basses (`bass`, `bassDropD`, `bass5`, `bass6`), `violin` `viola` `cello`, the banjos, the ukuleles: Down goes down the list (`bass` → `bassDropD`), Up back up; `Ctrl+Shift+PageDown` / `PageUp` jump a family (Up first goes to the first of its own). A second spelling (`bass4`, `doubleBass`, `mandolin`) steps from its tuning's place. The status bar names the open strings, and they sound one after another, string after string as a strum — from the highest-numbered string, so a re-entrant ukulele's high 4th-string G comes before its 3rd-string C; a bass's strings sound apart, each stopping as the next one sounds, since a low chord is muddy; typing or completing the word sounds them too, the caret passing over it does not |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a **`transpose`** (a part's or the top-level one) | Moves the target a semitone (`transpose d` → `ees`), spelled so the transposed key has the fewest sharps or flats (from the file's first `key`; a tie goes to the flat); the status bar says how far (`up 3 semitones`) and, with a key, what it becomes. `Ctrl+Shift+PageUp` / `PageDown` add or take an octave mark (`d` → `d'`) |
| Either pair on a **`transpose N`** (a number of semitones) | Steps it a semitone (`transpose +1` → `transpose +2`; −11 to +11, a `sharp` / `flat` after it kept) and the status bar names the key the piece lands in (`transpose +1: key c major -> des major`). The `+1` the completion leaves selected steps too: a selection that lies within one steppable thing (a tempo's number, a dynamic) steps that thing. The top-level `transpose N` moves the whole piece — every part, its own `transpose` included, the key signatures and the chord rows — the karaoke move |
| `Ctrl+Shift+Up` / `Ctrl+Shift+Down` **anywhere else** | Nothing on Windows and macOS (VS Code binds these keys to nothing in the editor there); on Linux, VS Code's own *Add Cursor Above / Below*, which these keys are the second binding of |
| `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` **anywhere else** | VS Code's own *Move Editor Left / Right in Group* on Windows and Linux; nothing on macOS |

The chord's tuning is the diagram's: the part's instrument when it is fretted (for a `chords` row,
the staff it stands above), else the score's `layout { chordTuning TUNING }`, else the
guitar — read in the first score that renders the chord; the status bar says when another
score draws it on another tuning.

With a preview open, edits sound through the preview's synth: the step's result, the
note (or chord, or `@chord` shape) the caret lands on when you move it — once per
note, not on every arrow-key repeat — and a note as you type it, once its pitch and
octave marks are in. Switch this off with `"lilysharp.playback.audition": false`; `Alt+P`
and `Alt+M` keep working either way. Nothing sounds while no preview is open.

### Sound

The preview's synth is a **SoundFont synthesizer** (spessasynth_core, in an audio worklet):
each part plays the General MIDI instrument its `midiInstrument` or preset names, as the
exported MIDI does — drums on the drum channel, a quarter tone as a pitch bend — and the
step keys and the caret strike the part's instrument too. By default it plays the General
MIDI bank your computer already has (Windows' `gm.dls`, macOS's DLS bank; simple tones on
Linux); `"lilysharp.playback.soundFont"` names an `.sf2`, `.sf3` or `.dls` of your own
(**Lily#: Choose Sound Font…**) and takes effect in open previews. Lily# brings the **Lily# Sound Font
(MuseScore General)** extension with it, and with that installed the default is its
MuseScore_General instead of the computer's bank — a fuller sound, and the same on every system.
It is a separate extension so that it is downloaded once, not with every update; remove it if you
do not want it, and Lily# plays the computer's bank. For other free fonts to download — from near
the default to clearly different — and how to set one up, see
[Sound fonts](https://yotsuda.github.io/LilySharp/editor.html#soundfonts) on the Lily# site
(**Choose Sound Font… → Find More Sound Fonts…** opens it). While no font is loaded the
preview plays plain oscillator tones instead. The sound is allowed to start only once you have
clicked or typed in the preview itself (the browser's autoplay rule); the status bar says so
when a strike comes first.

**VST3 instruments.** A part may name the VST3 sound it is played with —
`part violin { midiInstrument "violin"  sound "HALion Sonic/Solo Violin" }` — and with the free
**Suonatore** extension installed, the preview's ▶ plays those parts through your VST3
instruments (its host starts as the preview opens; until it is ready the sound font plays, and
the playing goes over to it the moment it is). An eighth-note lamp on ▶, and one on each such
part's line in the mixer, says how the sounds stand. Completion offers the sounds you have, the
step keys walk them and the caret auditions them; a chord row names its own
(`chords prog { sound "…" }`); playing-technique words (`@pizz` … `@arco`, `@conSord`, `@tech("…")`)
and an `expression "PLUGIN/SOUND" { … }` map — or a Cubase `.expressionmap` — call up the
library's articulations; and WAV, MP3 and MP4 exports take the instruments' own sound. Where
Suonatore does not play the file, the part's `midiInstrument` sounds as before. See
[Instruments](https://yotsuda.github.io/LilySharp/instruments.html) on the Lily# site.

**Singing voices.** A `singer` line sings a part's words with a voice on this computer, through
the free **Cantoria** extension. Where no voice is installed, **Download a Voice…** fetches one
that sings on any computer with nothing else to install (the walkthrough *Have Lily# sing a score*
leads the way, from the extension to a first song). To sing Japanese for the first time, choose
NIT SONG070 F001 there: about 5 MB, no engine to install, no GPU (a work you publish with it credits
it, CC BY 3.0). DiffSinger, VOICEVOX and UTAU voicebanks are the engines of your own.

**Your own instruments.** `"lilysharp.playback.MIDIOutput"` names a MIDI output port of your
machine (**Lily#: Choose MIDI Output…** lists them), and the Play button, `Alt+P` / `Alt+M` and
the auditions go there instead of the preview's synth: on Windows the *Microsoft GS Wavetable
Synth* plays with no setup, and a virtual port — loopMIDI on Windows, an IAC bus on a Mac, the
ALSA sequencer on Linux — carries the notes into a DAW or a VST host. Each part keeps its
channel and sends its General MIDI program, as the exported MIDI does; the drums are on
channel 10; the follow-along highlight runs as before. A port that is not there makes the
preview play its own synth, with the reason in the status bar. When both settings are set, the
port wins: the sound font plays only while no port is named or the named port is not there.
(Reached through each system's own MIDI API; tried so far on Windows.)

To use other keys, open **Keyboard Shortcuts** (`Ctrl+K Ctrl+S`), search for
`lilysharp.stepSemitoneUp` / `lilysharp.stepSemitoneDown` (a note of the key; the ids keep an earlier name) or `lilysharp.stepUp` /
`lilysharp.stepDown` (octave), and bind them where you like — and, on Linux, if you want
`Ctrl+Shift+Up/Down` back as plain *Add Cursor Above / Below*, remove the two bindings there
(Mac: the defaults are the same keys — the Control key — not yet tried on a Mac).

### Semantic Token Colors

Lily# Studio colours what it knows the meaning of, in every theme:

- **Pitches** (`c`, `d`, `e` …): teal
- **Articulations** (`@staccato`, `@accent`): yellow
- **Dynamics** (`@p`, `@f`, `@ff`): purple
- **Parts**: blue, **sections**: orange, **phrases**: lavender

Change them with `editor.semanticTokenColorCustomizations` (the token types are `pitch`,
`articulation`, `dynamic`, `part`, `section` and `phrase`).

## Requirements

None. Each platform's package bundles its own .NET runtime, so nothing has to be
installed alongside it — install the extension, open a `.lys` file, and the language
server starts.

(Building from source needs the .NET 10 SDK and Node.js 18+.)

## Installation

### From VS Code

Open the Extensions view (`Ctrl+Shift+X` / `Cmd+Shift+X`), search for **Lily#**, and
install **Lily# Studio** (`yotsuda.lilysharp`). Then open any `.lys` file. VS Code picks the package
built for your platform; nothing else is needed.

### From a `.vsix`

Download the `.vsix` from
[Releases](https://github.com/yotsuda/LilySharp/releases), then Extensions view →
`…` → *Install from VSIX…*, or:

```bash
code --install-extension lilysharp-*.vsix
```

### From Source

1. Build the LSP server:
   ```bash
   cd ../..
   dotnet build LilySharp.Lsp
   ```

2. Build the extension:
   ```bash
   npm install
   npm run compile
   ```

3. Option A - Development:
   - Open VS Code in this folder
   - Press F5 to launch Extension Development Host

4. Option B - Install locally:
   ```bash
   # Create VSIX package
   npx @vscode/vsce package
   
   # Install the generated .vsix file
   code --install-extension lilysharp-*.vsix
   ```

### Configuration

A server you build yourself is named in `settings.json` (it is not in the Settings screen):

```json
{
    "lilysharp.developer.languageServer": "/path/to/lilysharp-lsp"
}
```

If not set, the extension uses the server bundled with it, else `lilysharp-lsp` in PATH.

## Usage

1. Create a file with `.lys` extension
2. Start typing Lily# notation
3. Use `Ctrl+Space` for completion suggestions
4. Hover over elements for documentation
5. Press `Ctrl+Shift+O` to jump to a symbol, or open the **Outline** view in the Explorer sidebar for the score structure
6. Use `F12` to go to variable definition
7. Use `Shift+Alt+F` to format document
8. The preview opens beside the file by itself (`lilysharp.preview.openWithScore`; `Ctrl+K V` opens it by hand) and follows whichever `.lys` is in front — the lock in its title bar keeps it on one file. Then **hold `Alt+P`** to hear the note under the caret, or press `Alt+M` to play the measure the caret is in (the preview panel is the synth — a sound font, see [Sound](#sound)); the preview's ▶ plays the score, or the bars selected on it, and the practice menu beside ⏹ slows it, loops it and mutes parts
9. Press `Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a note to move it to the next note of the key (`Ctrl+Shift+PageUp` / `PageDown`: an octave), or on `@chord(Cm7)` (or a chords-row `Cm7`) to add a chord diagram and try the next shape — see [Stepping and Audition](#stepping-and-audition)

## Example

```lilysharp
title "Example"
tempo 120
time 4/4
key c major

// A reusable phrase, referenced by its bare name.
phrase theme { c4 d e f | g2 g | }

part melody { clef treble }
section Main { melody { theme } }
form { Main }
score { staff melody }
```

## Troubleshooting

### Language server not starting

1. Check the Output panel (View → Output → Lily# Language Server) — the first lines
   name the server it chose and how it launched it.
2. Enable tracing: set `lilysharp.trace.server` to `verbose`
3. **Built from source?** A plain `dotnet publish` is framework-dependent, so that
   server runs via `dotnet` and needs the .NET 10 runtime on `PATH`
   (`dotnet --list-runtimes` should list a `Microsoft.NETCore.App 10.*`). Released
   packages are self-contained and do not. Check `lilysharp.developer.languageServer` if you set it.

### No syntax highlighting

1. Ensure file has `.lys` extension
2. Check that the extension is activated (look for Lily# in status bar)

## Development

### Build

```bash
npm install
npm run compile
```

### Watch Mode

```bash
npm run watch
```

### Debug

1. Open this folder in VS Code
2. Press F5 to launch Extension Development Host
3. Set breakpoints in TypeScript files

## License

GPL-3.0-or-later. The extension bundles the Lily# language server and the `lysc` compiler,
the Emmentaler music font (GPL/OFL dual license), the Bravura, Petaluma and Leland SMuFL fonts
(OFL), the TeX Gyre text fonts (GUST Font License), the spessasynth SoundFont synthesizer
(Apache-2.0) and MIT-licensed libraries; see [LICENSE](https://github.com/yotsuda/LilySharp/blob/master/LICENSE) and
[THIRD-PARTY-NOTICES](https://github.com/yotsuda/LilySharp/blob/master/THIRD-PARTY-NOTICES.md)
in the repository.

**Corresponding source.** This extension and the language server and compiler it bundles are
built from <https://github.com/yotsuda/LilySharp>; the complete corresponding
source for a published version is the tagged commit it was built from.

**LilyPond.** Lily# is an independent project, not affiliated with or endorsed by
the LilyPond project. Parts of its engraving engine are ported from LilyPond (GPL
v3 or later) and carry its copyright notices; the full list is in
[LILYPOND-ATTRIBUTION](https://github.com/yotsuda/LilySharp/blob/master/LILYPOND-ATTRIBUTION.md).