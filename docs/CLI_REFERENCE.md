# Lily# CLI Reference

The `lysc` command-line tool compiles `.lys` files to various output formats.

## Installation

```bash
# Build from source
dotnet build LilySharp.Cli -c Release

# Run directly
dotnet run --project LilySharp.Cli -- <command> [options] <input>
```

## Global Options

These are read before the command, so they work with every command below.

| Option | Description |
|--------|-------------|
| `-h, --help` | Show help (global, or for one command) |
| `-V, --version` | Show version |
| `--batch <list>` | Run the command over every file in `<list>`, in ONE process (`-` = stdin) |
| `-j, --parallel <n>` | Engrave `n` files of the batch at once (`0` = one per processor) |
| `--verbose, --debug` | Print full stack traces on error |

### `--batch` - many files, one process

Most of what a single `lysc` run costs is starting up. Measured on an idle machine
(ReadyToRun build, median of 7): a **one-bar** file takes 1352 ms through `lysc svg` and
245 ms through `lysc check`, while a real three-page book takes 2390 ms — about a second
of engraving and the rest fixed. `--batch` pays that once for the whole list.

```bash
lysc svg --batch books.txt            # each book -> its own .svg
lysc check --batch books.txt          # syntax-check a whole corpus
dir /b/s *.lys | lysc ly --batch -    # take the list from a pipe
```

The list is one file per line. Blank lines and lines starting with `#` are skipped, and a
**TAB** separates an input from the folder its outputs go to (a tab, not a space, so that
filenames containing spaces still work). The names are fixed as always (see
[Output File Naming](#output-file-naming)); a line's folder wins over a batch-wide `-d`:

```
score.lys                             # -> score.svg (beside it)
suite.lys<TAB>out                     # -> out/suite.svg, out/suite-<name>.svg
```

Measured speed-up, same machine, `svg -n`, outputs verified byte-identical to the
one-process-per-file runs:

| Population | Per process | One batch | Speed-up |
|---|---|---|---|
| 120 small fixture books | 995 ms/book | 45 ms/book | **22.2x** |
| 40 books from a real bass-tab corpus | 1149 ms/book | 231 ms/book | **5.0x** |

The saving is the same ~950 ms per book either way; the ratio differs because a big book
spends more of its time actually engraving.

### `-j, --parallel <n>` - engrave several at once

Sequential by default. `-j 0` uses one worker per processor. Each file's report is still
printed as one block, so the output stays readable.

```bash
lysc svg --batch books.txt -j 0        # one per processor
lysc ly --batch books.txt -j 0
```

⚠️ **It buys much less than the core count suggests, and for `svg` it is usually the wrong
tool.** Measured, 200 books, 16 processors:

| Command | `-j 1` | `-j 0` | Wall | CPU |
|---|---|---|---|---|
| `check` | 0.6 s | 0.7 s | 1.0x | nothing to overlap — parsing is already ~3 ms/book |
| `ly` | 8.5 s | 3.8 s | **2.2x** | 6.5 → 24.1 s |
| `svg` | 9.7 s | 7.6 s | **1.3x** | 9.1 → 37.6 s |

Rendering serialises on a process-wide lock (HarfBuzz shaping is not thread-safe, so the
font is locked for the duration of each shaping call), which is why `svg` gains little
while spending five times the CPU. **On a machine you are also working on, prefer several
`lysc --batch` processes over one `--batch -j N`** — separate processes have separate locks,
and that is where the scaling actually is: a 597-book two-sided corpus comparison takes
11.1 minutes as one process per book, and 2.6 minutes as ten `--batch` processes.

⚠️ **Not available for `pdf`.** PdfSharpCore allows one font resolver per process and each
document re-points it at its own faces before drawing; sequentially that is correct (and
tested), concurrently a document would embed another's faces. `lysc pdf --batch … -j 2`
refuses rather than producing a file that is wrong under load. Split the list across
processes if you need parallel PDF.

Notes:

- `-d <folder>` sends every book's outputs to one folder; the list's TAB column does it per
  book.
- Paths in the list resolve against the **working directory**, exactly as a path typed on
  the command line does — not against the list file's own directory.
- A file that fails does not stop the rest. The run's exit code is non-zero if any file
  failed, and the closing line reports how many did.

## Commands

### svg - Export to SVG

```bash
lysc svg [options] <input.lys>
```

Writes every score: `score.svg` for the unnamed one, `score-<name>.svg` for each other
([Output File Naming](#output-file-naming)).

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder; made if missing) |
| `--score <name>` | Write only the named score |
| `-n, --no-embed-font` | Don't embed Emmentaler font (smaller file, requires font installed) |
| `--combined` | Stack every score into ONE `score.svg` (like a `\book`) |
| `--todo` | Draw the `@todo` marks as the editor's preview shows them — red rings and memos, on the room the preview opens for the memos (a lesson's tasks on a picture) |
| `--set <KEY=VALUE>` | Override a `paper` or `layout` value for this run, over what the file says (repeatable; see [Paper and layout settings](#paper-and-layout-settings---set)) |
| `-h, --help` | Show help |

`--combined` and `--score` are mutually exclusive.

**Examples:**
```bash
lysc svg score.lys                    # Creates score.svg (+ score-<name>.svg)
lysc svg -d out score.lys             # The same, into out/
lysc svg --no-embed-font score.lys    # Without embedded font
lysc svg --score tab score.lys        # Only score-tab.svg
lysc svg --combined multi-movement.lys # Every score stacked into one
lysc svg --todo lesson.lys             # With the @todo rings and memos
```

### pdf - Export to PDF

```bash
lysc pdf [options] <input.lys>
```

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score |
| `--todo` | Draw the `@todo` marks as the editor's preview shows them — red rings and memos, on the room the preview opens for the memos (a lesson's tasks on a picture) |
| `--set <KEY=VALUE>` | Override a `paper` or `layout` value for this run, over what the file says (repeatable; see [Paper and layout settings](#paper-and-layout-settings---set)) |
| `-h, --help` | Show help |

**Examples:**
```bash
lysc pdf score.lys                    # Creates score.pdf (+ score-<name>.pdf)
lysc pdf -d out score.lys             # The same, into out/
```

The same score writes the same bytes, except for the creation date, which is the
clock. Set `SOURCE_DATE_EPOCH` (seconds since 1970, the reproducible-builds
convention) to make that a fixed moment too — then two runs are byte-identical and
can be compared.

### png - Export to PNG

```bash
lysc png [options] <input.lys>
```

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score |
| `--scale <factor>` | Scale factor for resolution (default: 2.0 = 192 DPI) |
| `--crop` | Crop each page to its ink instead of keeping the page box |
| `--todo` | Draw the `@todo` marks as the editor's preview shows them — red rings and memos, on the room the preview opens for the memos (a lesson's tasks on a picture) |
| `--set <KEY=VALUE>` | Override a `paper` or `layout` value for this run, over what the file says (repeatable; see [Paper and layout settings](#paper-and-layout-settings---set)) |
| `-h, --help` | Show help |

A score of more than one page writes `NAME-page1.png`, `NAME-page2.png`, … (LilyPond's
own naming), where `NAME` is the score's fixed name.

A score that fits one page is cut a bottom margin under its last system — a picture for a web
page wants no empty paper under the music. The SVG is cut the same way; the PDF keeps the whole
paper. `--crop` cuts further, to the ink on every side.

**Scale Values:**
| Scale | DPI | Use Case |
|-------|-----|----------|
| 1.0 | 96 | Screen display |
| 2.0 | 192 | High-quality screen (default) |
| 3.0 | 288 | Print quality |

**Examples:**
```bash
lysc png score.lys                    # Creates score.png at 2x scale
lysc png --scale 3.0 score.lys       # High DPI output
lysc png --scale 1.0 score.lys       # Standard DPI
```

#### Paper and layout settings (`--set`)

`svg`, `png`, `pdf` and `boxes` take `--set KEY=VALUE`, as many as needed: a `paper` or
`layout` entry ([SYNTAX_REFERENCE](SYNTAX_REFERENCE.md) — Paper, and Display switches)
given for this run and laid over what the file says (its `paper { }` / `layout { }` and the
score's `paper NAME` / `layout NAME`). The `.lys` is not changed — the same music can be
engraved with other spacing, margins, paper, staff size or line thicknesses (an OMR
reader's training data does exactly that).

| Spelling | Means |
|----------|-------|
| `spacingIncrement=1.6`, `leftMargin=20mm`, `size=a5`, `systemsPerPage=4`, `staffSpace=1.4mm` | a paper key and its value, as written in `paper { }` |
| `staffStaffSpacing.basicDistance=9` | a sub-key of a spacing block |
| `raggedRight`, `raggedRight=true`, `raggedRight=false` | a flag on, or off (off undoes the file's) |
| `Stem.thickness=1.5`, `lineThickness=0.12`, `barNumbers=none`, `restStyle=z` | a layout key and its value, as written in `layout { }` |
| `LedgerLine.thickness=1.0,0.1` | two numbers, with a comma for the space |
| `music=Bravura` | the music font, laid over the file's `fonts { music "…" }` (one name) |

A key or value the block would refuse is an error, with the block's message. A setting
wins over the file — `staffSpace` too, though it is laid under the file's paper so the
file's millimetres are read through it — and a `systemsPerPage` setting clears the file's
`min-`/`maxSystemsPerPage` (and the other way round).

The keys that came in for training data are the page's (`staffSpace`, `systemsPerPage`,
`minSystemsPerPage`, `maxSystemsPerPage`, `measuresPerSystem`, `shortestDurationSpace`) and
the engraving style's (`lineThickness`, `StaffLine.thickness`, `LedgerLine.thickness`,
`LedgerLine.lengthFraction`, `Stem.thickness`, `Stem.lengthFraction`, `Beam.thickness`,
`Beam.damping`, `Dots.padding`, `Accidental.rightPadding`, `NoteHead.scale`, `BarLine.thinThickness`,
`BarLine.thickThickness`, `cueSize`) and the shapes' (`ottavaLine`, `restStyle`, `headStyle`, `clefStyle`, `tremoloBeams`) — the language
documents what each means. Two notes for a reader
of the pictures:

- Under `staffSpace` the SVG's `width`, the PNG's pixels and the PDF page keep the paper's
  size, with the staff smaller on them: a PNG has `10 × --scale × staffSpaceMm / 1.757299`
  pixels to a staff space (`boxes` writes `staffSpaceMm`). Line thickness keeps its
  proportion to the staff — LilyPond thickens a small staff's lines slightly, which
  `lineThickness` can do — and the one Emmentaler is scaled where LilyPond swaps in the cut
  for that size.
- More systems than a page can hold are placed anyway and pressed together on the page, and
  the command says so: `warning: page 1 is over-full by 11.3 staff spaces: its systems were
  pressed together to fit it` (LilyPond's "compressing over-full page"). Bars that cannot
  fit the system `measuresPerSystem` (or a written `break`) gives them run past the right
  margin, as in LilyPond, and are named too: `warning: system 1 (page 1) is over-full by
  7.7 staff spaces: its bars run past the right margin` — a PNG cuts that ink off. A reader
  that needs every page uncluttered should drop the pages and systems these name.

```bash
lysc png --set spacingIncrement=1.6 --set staffStaffSpacing.basicDistance=9 song.lys
lysc svg --set raggedRight=false --set leftMargin=25mm song.lys
lysc png --set shortestDurationSpace=3 --set systemsPerPage=4 --set staffSpace=1.4mm song.lys
lysc png --set lineThickness=0.13 --set Stem.thickness=1.6 --set Beam.thickness=0.52 song.lys
lysc png --set restStyle=z song.lys
```

### boxes - Every drawn symbol's box, as JSON

```bash
lysc boxes [options] <input.lys>
```

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score |
| `--set <KEY=VALUE>` | Override a `paper` or `layout` value for this run (repeatable; see [Paper and layout settings](#paper-and-layout-settings---set)) |
| `-h, --help` | Show help |

Writes `<input>.boxes.json` (and `<input>-<name>.boxes.json` for each other score): every
symbol the SVG and the PNG draw, page by page, for an OMR reader's training truth — read
from Lily# rather than guessed back out of the SVG. Same collection, layout and renderer as
`svg` / `png`, and the same `--set`, so the boxes are those pictures' symbols.

```json
{ "version": 1, "unit": "staffSpace", "staffSpaceMm": 1.757299, "musicFont": "Emmentaler", "pages": [
  { "page": 1, "width": 119.5016, "height": 169.0094,
    "symbols": [
      { "kind": "notehead", "glyph": "NoteheadBlack", "codepoint": 57598,
        "box": [25.5614, 11.2221, 26.9364, 12.3471], "pos": 60, "staff": 0 },
      { "kind": "tie", "box": [...], "pos": 71, "staff": 0, "ends": [x0, y0, x1, y1] },
      { "kind": "lyricText", "text": "la", "box": [...], "pos": 120, "staff": -1 } ],
    "bars": [ { "bar": 1, "box": [23.5614, 10.2846, 45.2224, 14.2846] } ] } ] }
```

- **Coordinates** are page staff spaces, origin top-left, Y down — one SVG unit, and
  `10 × --scale` PNG pixels (times `staffSpaceMm / 1.757299` under `--set staffSpace=…`,
  since the PNG keeps the paper's size). A box is the INK: a glyph's or a text's outline as the PNG draws
  it, a line's or a beam's stroked shape, a curve's sampled outline.
- **`kind`**: a music glyph's comes from its glyph (`notehead`, `rest`, `accidental`, `clef`,
  `flag`, `dot`, `articulation`, `timeSignature`, … — `glyph` for one with no class), a
  text's from its role (`lyricText`, `chordName`, `tuplet`, `tabFret`, `title`, …), and lines
  and shapes are named by the renderer: `staffLine` (tab strings too), `ledgerLine`, `stem`,
  `beam`, `barLine` (a repeat sign's dots included), `tie`, `slur`, `hairpin`,
  `tupletBracket`, `percentRepeat`, `graceSlash`. Anything else keeps its primitive's name
  (`line`, `rect`, `quad`, `ellipse`, `circle`, `curve`).
- **`musicFont`** is the music font the glyphs were drawn in (`fonts { music … }`; Emmentaler
  when none is named), for a reader that trains on several fonts' pictures.
- **`glyph`** is Lily#'s name for a music glyph (`U+XXXX` where it has none) — the same name
  in every music font, so a glyph's `kind` does not depend on the font — and **`codepoint`**
  its slot in the font it was drawn from. A glyph the score's font lacks, drawn from another,
  says which in **`font`** (e.g. Leland's figured-bass digits: `"font": "Emmentaler"`).
- **`pos`** is the source offset the symbol was drawn under (the SVG's `data-pos`, −1 for
  none); **`staff`** the staff it was drawn on — for what hangs on a note outside the staff
  (dynamics, scripts and fermatas, fingering, tuplets, arpeggios, ottava, figured bass, text
  and text spanners) the staff of that note — and −1 for what belongs to no one staff (lyrics,
  chord names, marks, tempo, bar numbers, titles, voltas, span bar lines, the pedal); **`todo`**
  the `@todo` key of its item.
- **`bars`**: each bar of each system with the number the page prints, from the system's top
  staff line to its bottom one.

The layout warnings of `svg` / `png` (an over-full page or system) are printed here too.

### midi - Export to MIDI

```bash
lysc midi [options] <input.lys>
```

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score's form |
| `--order "A B A"` | Play these sections in this order instead of the score's form (as `timeline`) |
| `--tempo <bpm>` | Start at this tempo; later changes keep their proportions (as `timeline`) |
| `--tempo-map` | Write the piece's time for a DAW instead, as `<input>.tempo.mid` (below) |
| `--reaper-script` | Write the same time as a REAPER script, `<input>.reaper.lua` (below) |
| `-h, --help` | Show help |

**`--tempo-map`: the piece's time for a DAW.** One track and no notes: the tempo as Lily# plays
it (the written tempos, an `@rit`'s steps, a fermata's hold), the meters — a pickup, and any other
bar whose length is not its meter's, as a bar of its own length, the meter back at the next bar
line, so a DAW counts the bars as Lily# does — the keys, and a marker (meta 0x06) at each section
as the form plays it, with `End` at the end. Imported into a DAW, its timeline runs as the score
does (docs/daw-tempo-map-design.md). The editor's Export writes the same when MIDI is chosen and
"Tempo map for a DAW" picked.

**`--reaper-script`: the same time as a REAPER script.** A ReaScript (Lua, UTF-8) that writes the
tempo map into the project open in REAPER: run it there (Actions › ReaScript › Run…, or hand it to
the running REAPER with `reaper.exe -nonewinst <file>`). REAPER's MIDI File Import dialog leaves the
tempo map and the markers off; the script needs no dialog. Every place is in quarter notes, timed by
REAPER's own map as the script builds it. The project's tempo and meter markers are replaced; the
section markers a Lily# script added before are replaced, and every other marker is kept — so run it
again after the score changed. One Undo takes it back. (Editor: Export → MIDI → "Tempo map as a
REAPER script".)

One file holds one form, so every score writes its form to a file of its own. Scores that
share a form (`score`, `score tab`) write the same music under their own names.
A file with no `score` block writes its primary form and names the others in a warning.

**The words and who sings them.** Each part is a track. A part's words are lyric events (meta
0x05, UTF-8) on that part's track, one a note, as they are SUNG: `は[わ]` writes わ, and a score
that prints several rows under one tune (the words, a singer's words, the note names) writes the
one a voice sings. A `singer` line that sings other notes than its part's (`singer carol on lead
up 3`, `octave -1`) is a track of its own after that part, named as the singer is (else
`lead#2`), on the part's channel and sound, with its notes and its words. A track a voice sings
carries the voice as its instrument name (meta 0x04): `diffsinger/Qixuan`, or `female` where the
line says only that. What a voice's `with …` and `@vibrato` say is not written: a .mid has no
place for it. The sung sound itself is `lysc wav --singer`.

**Examples:**
```bash
lysc midi score.lys                   # Creates score.mid (+ score-<name>.mid)
lysc midi -d out score.lys            # The same, into out/
lysc midi --score movement2 suite.lys # One named movement: suite-movement2.mid
lysc midi --tempo-map score.lys       # score.tempo.mid: the tempo, meters and sections for a DAW
lysc midi --reaper-script score.lys   # score.reaper.lua: the same, written into REAPER's open project
```

### wav - Render to sound (WAV)

```bash
lysc wav --soundfont <file> [options] <input.lys>
```

Plays each score through a sound font and writes the sound: 16-bit stereo PCM at 44.1 kHz,
the last notes left to ring out. No sound font comes with Lily#: name one (GeneralUser GS is
one) with `--soundfont`, or once in the `LILYSHARP_SOUNDFONT` environment variable.

**The sound is the editor's.** `lysc wav` hands the notes the preview plays to the editor's own
renderer — the preview's synth, with the file's [`mix`](SYNTAX_REFERENCE.md): each line's
`volume` and `pan`, a sung voice placed by its `voice` row, the `score` row on the score's sound — so the file is
what the editor's Export as WAV writes with no preview open. It reads a SoundFont 2 (`.sf2`), a
compressed `.sf3` (MuseScore's) and a DLS bank (Windows' `gm.dls`). `--mix NAME` hears a named
mix in place of the score's own; a name no mix of the file has is an error.

That renderer is a script, `lysc-render.js`, which stands beside lysc (in the VS Code
extension, in the `out` folder next to lysc's `server` folder) and runs under **Node.js 18 or
later**: `node` on the PATH, or the one `--node` or the `LILYSHARP_NODE` environment variable
names — VS Code's own executable serves (`--node "…\Microsoft VS Code\Code.exe"`). A Node.js
that is named and not there is an error; it is never passed over for another.

**With no Node.js** (or no script beside lysc), the file is still written: through a built-in
synth (MeltySynth, playing the MIDI `lysc midi` writes) — a simpler sound, **no mix**, a
SoundFont 2 only — and lysc says so in one line on stderr. `--mix`, an `.sf3` and a DLS bank
are then refused, with the reason.

With `--singer`, the lyrics are sung. The parts a `singer` line sings (`singer on melody sings verse`) are given, with their syllables and seconds,
to a [`cantoria`](https://github.com/yotsuda/cantoria) program (a separate Apache-2.0 project
that drives the singing engines installed on the machine: DiffSinger, Sinsy, UTAU or VOICEVOX; Lily#
bundles none of it), and each voice is mixed into the file from the score's zero **in the
instrument's place**, as the preview and its Export sing (`docs/singing-design.md` §3, §5). A
part the score also **plays**, on a staff with no words under it, sounds both ways. Where the
engine cannot sing a part — no engine set up — its instrument plays and a warning says why. A
Japanese voice sings a few words in Latin letters as kana (`Ah` as あぁ) and rests on a syllable
it cannot sing (a warning names them; `lysc check` says where, LYS4087). `--voice` names the engine's voice as `engine/name` (`diffsinger/Qixuan`,
`diffsinger/TIGER`); without it the program's default sings. Where the engines and voices are is
Cantoria's own configuration (its environment variables or `cantoria.json`).

Before anything is sung, the program is asked **who would sing each `singer` line on this
machine** (`cantoria plan`). The voice it answers is the one sung with — so a line that says a
gender alone (`singer male on bass`) is sung by that gender's voice, and a line naming a voice
that is not installed by the one that stands in, which a warning says. A line **no installed
voice can sing** — Latin words, where no voice sings Latin — is a warning, the export goes on,
and that part's **instrument plays** (for the whole part, or for the sections only that line
sings):

```
  warning: singer female on alto sings la: No installed voice can sing this line: no installed voice sings Latin (la); installed voices sing ja, en, zh, ko. The part's instrument plays instead.
```

A voice the plan found and the engine then fails to sing is the warning it always was. A
`cantoria` from before `plan` says so in one warning and sings as before. `lysc check --singer`
asks the same without rendering.

**Options:**
| Option | Description |
|--------|-------------|
| `--soundfont <file>` | The sound font to play through (default: `LILYSHARP_SOUNDFONT`) |
| `--mix <name>` | Hear this named mix instead of the score's own (needs the editor's renderer) |
| `--node <file>` | The Node.js to render with (default: `LILYSHARP_NODE`, then the PATH's `node`) |
| `--singer <program>` | The `cantoria` program that sings the lyrics (default: `LILYSHARP_SINGER`; none: the instruments alone) |
| `--voice <engine/name>` | Its voice (default: the program's) |
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score's form |
| `--order "A B A"` | Play these sections in this order instead of the score's form (as `timeline`) |
| `--tempo <bpm>` | Start at this tempo; later changes keep their proportions (as `timeline`) |
| `-h, --help` | Show help |

One file holds one form, as for `midi`.

**Examples:**
```bash
lysc wav --soundfont GeneralUser.sf2 score.lys           # Creates score.wav (+ score-<name>.wav)
lysc wav --soundfont GeneralUser.sf2 -d out score.lys    # The same, into out/
lysc wav --soundfont MuseScore_General.sf3 --mix stage song.lys   # The mix named stage, through an .sf3
lysc wav --soundfont GeneralUser.sf2 --singer cantoria --voice diffsinger/Qixuan song.lys   # The lyrics sung
```

### xml - Export to MusicXML

```bash
lysc xml [options] <input.lys>
```

Exports to MusicXML 4.0 partwise format, compatible with Finale, Sibelius, MuseScore, and other notation software.

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score's form |
| `-h, --help` | Show help |

The same one-file-one-form rule as `midi` above.

**Examples:**
```bash
lysc xml score.lys                    # Creates score.xml (+ score-<name>.xml)
lysc xml -d out score.lys             # The same, into out/
```

### ly - Export to LilyPond

```bash
lysc ly [options] <input.lys>
```

Writes a LilyPond `.ly` twin of the score — the file used to compare Lily#'s engraving
against real LilyPond. The octave marks you wrote are preserved verbatim: an
`octave absolute` source is wrapped in `\fixed c'`, a relative one in `\relative c'`, so
the pitches stay identical in LilyPond.

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score |
| `--pin-fonts` | Write a `\paper` block pinning `property-defaults.fonts.serif` / `.sans` to LilyPond's bundled faces |
| `-h, --help` | Show help |

The same one-file-one-form rule as `midi` above.

The twin writes no `\paper` block by default. LilyPond 2.26 replaces the serif and sans
faces with generic names under its **svg backend only**, and fontconfig then picks a
machine-dependent font, so text widths measured from a twin's svg drift from its pdf.
`--pin-fonts` writes the two lines the LP-fidelity probes carry for that reason — use it
when you measure a twin through `lilypond -dbackend=svg`, not when you print it.

**Examples:**
```bash
lysc ly score.lys                     # Creates score.ly (+ score-<name>.ly)
lysc ly -d out score.lys              # The same, into out/
lysc ly --pin-fonts score.lys         # A twin to measure through the svg backend
```

### vsqx - Export to VOCALOID

```bash
lysc vsqx [options] <input.lys>
```

Writes a VOCALOID4 sequence, `song.vsqx`. The first part carrying lyrics becomes the
vocal track (Piapro Studio and VOCALOID4+ import this directly): kana lyrics get VOCALOID
phonemes, ties merge, and rests become gaps.

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `-h, --help` | Show help |

**Examples:**
```bash
lysc vsqx song.lys                    # Creates song.vsqx
```

### lrc - Export the words as a timed lyrics file

```bash
lysc lrc [options] <input.lys>
```

Writes every score's words as an LRC file: `song.lrc` for the unnamed score and
`song-<name>.lrc` for each other one. A line of the file is a line of the `lyrics` block as
written — at most about four bars, ending at the next bar line no word runs over, and a section
the form plays begins a line; a line breaks at the breath before it where the voice rests in the
bar before, so a pickup goes with its phrase — stamped with the second its first syllable is sung at the score's
tempo (`[00:12.34]`): a lyrics card any player shows, a stamped empty line where the voice rests two bars or more (an interlude, an outro). `--syllables` stamps each syllable too
(`<00:12.34>`, the enhanced LRC karaoke players light word by word). The words are as printed — a reading's word, not its kana — in the order the form sings them, a
verse on its own pass; Japanese and Chinese are written without spaces, a half-width space where the voice rests an eighth or more. The file's `title`
becomes the `[ti:]` tag. A chart with a recording beside it is timed by the score here; the
editor's Export writes it on the recording's seconds, and asks whether to follow the preview's
speed and count-in where it changes them.

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `--score <name>` | Write only the named score |
| `--words <name>` | The part's words to write: `PART`, or `PART/TRACK` where the part sings several (default: the first sung) |
| `--syllables` | Stamp each syllable too (enhanced LRC, for karaoke players) |
| `-h, --help` | Show help |

**Examples:**
```bash
lysc lrc song.lys                     # Creates song.lrc
lysc lrc --words vocal/english song.lys
```

### import - Import MusicXML, MIDI or ABC

```bash
lysc import [options] <input.(xml|musicxml|mxl|mid|abc)>
```

Reads a MusicXML score (or an `.mxl` zip) and writes an idiomatic Lily# source file,
`song.lys`, that renders the same music. Import is an opinionated, non-unique mapping: the result is a
faithful **starting point to edit**, not a byte round-trip. Anything not representable is
reported, never emitted wrong.

**A Standard MIDI File** (`.mid`, told by its header, not its name) is read through the same
writer. A .mid is a performance and not a page, so more of the result is a reading:

- **Kept as stated**: the notes, the meters, the tempos, the key signatures, and each track's
  name, sound (`midiInstrument`), words (`lyrics`) and — where the file names it as Lily#'s own
  .mid does — the voice that sings it (`singer`). Channel 10 is a drum part.
- **Rhythm**: onsets and ends go to the nearer of a sixteenth's grid and an eighth triplet's;
  a beat with a triplet point in it is a `tuplet 3/2 { }`. A written file comes back as it was;
  a played one is quantized, and the report counts the notes that moved. Nothing shorter than a
  sixteenth survives.
- **Voices**: a part is one voice, and a second where notes overlap (a held bass under a tune);
  what overlaps past two is written with the upper voice, and counted in the report.
- **Spelling, key, clef**: letters and accidentals from the key signature; with no key stated,
  the major key whose scale holds most of the notes (said in the report); bass clef for a part
  that lies under middle C.
- **A pickup**: a file that opens with one bar of a shorter meter before its own (`1/4`, then
  `3/4`) is read as a `partial` — the way a .mid says an upbeat, and the way Lily# writes its own.
- **Not read**: dynamics from velocities, the pedal, pitch bends, repeats (a .mid is played
  out: the result is one section).

**ABC notation** (`.abc`, ABC 2.1, told by what it holds: a field such as `X:` first and a `K:`
line) is read through the same writer. A file of several tunes (a tune book, `X:` by `X:`) gives
a `.lys` per tune — a Lily# file is one piece — in a folder named after the file:
`reels.abc` → `reels/001-speed-the-plough.lys`, `reels/002-….lys` (the `X:` number and the
title; field lines before the first tune hold for every tune). A tune that cannot be read is
named and skipped, and the exit code is then 1. Its header (`T:` `C:` `M:` `L:` `Q:` `K:` with modes), notes, chords, ties,
slurs, tuplets, grace notes, broken rhythms, repeats and endings, decorations and dynamics, chord
names, words (`w:`) and voices (`V:`, one staff each) come back; `P:`, `W:`, `s:`, macros and
voice overlays (`&`) are reported and left out. The whole list is in `docs/abc-import-design.md`.

**Options:**
| Option | Description |
|--------|-------------|
| `-d, --out-dir <folder>` | Write into this folder (default: the input's folder) |
| `-r, --relative` | Emit relative-octave notes (default: absolute) |
| `-h, --help` | Show help |

**Examples:**
```bash
lysc import song.xml                  # Creates song.lys
lysc import -d books song.mxl         # From a compressed MusicXML, into books/
lysc import --relative song.xml       # Relative-octave output
lysc import song.mid                  # From a MIDI file
lysc import tune.abc                  # From ABC notation
lysc import reels.abc                 # A tune book: reels/001-speed-the-plough.lys, ...
```

### octave - Convert between absolute and relative octaves

```bash
lysc octave (--absolute | --relative) [options] <input.lys>
```

Rewrites a whole file into the other octave mode, keeping every note at the pitch it sounds
now. The `octave absolute` / `octave relative` directives are replaced (one file-level
`octave absolute`, or none for relative) and each note's `'` / `,` marks are recomputed;
nothing else in the file changes. In absolute mode a chord's or arpeggio's group mark
(`<c e g>'`) is folded into its members. The result is compiled and compared note by note
with the original before anything is written.

A file is left alone, with the reason printed, when it has syntax errors or pulls in another
file with `using`. A section the form leaves out, or a phrase no score plays, is converted
all the same: each begins a fresh frame, so its notes mean the same played or not — it is
played once, for the conversion alone, by a form of every section and a score of every part.

**Options:**
| Option | Description |
|--------|-------------|
| `-a, --absolute` | Convert to `octave absolute` (bare `c` = C3, as in LilyPond, or the part's `octave N`) |
| `-r, --relative` | Convert to relative octaves (the default mode) |
| `-i, --in-place` | Overwrite the input |
| `-d, --out-dir <folder>` | Write `song.lys` into this folder |
| `-h, --help` | Show help |

Without `-i` or `-d` the result goes to stdout.

**Examples:**
```bash
lysc octave --absolute song.lys              # Prints the absolute version
lysc octave --relative -i song.lys           # Converts in place
lysc octave --absolute -d absolute song.lys  # Writes absolute/song.lys
```

### harmonize - Suggest a chord track

```bash
lysc harmonize <input.lys>
```

Reads the melody and key and prints a `chords harmony { … }` part — one diatonic chord per
measure — to stdout. A starting point to drop into your section (referenced with
`staff <melody> with chords harmony`) and edit.

**Options:**
| Option | Description |
|--------|-------------|
| `-h, --help` | Show help |

**Examples:**
```bash
lysc harmonize song.lys               # Prints a chords part
```

### shape - A chord name's default diagram

```bash
lysc shape <chord>... [--tuning <name>]
```

Prints the chord diagram the editor writes first on a chord with none — the first shape
Ctrl+Shift+Up / Down gives: LilyPond's predefined one, else the first of Lily#'s order — one line
a name: the name, a tab, the shape (`xx0232`; a fret past 9 is written `-10-`). Names are read as a
`chords` row reads them (`D`, `Am7`, `Bm7(b5)`, `D/F#`). The shape is empty when the name is not
a chord a row reads, or nothing plays it. For a program that writes charts (Orecchiante puts it on a
converted chart's first chord; the extension tells it where lysc is in `LILYSHARP_LYSC_PATH`).

**Options:**
| Option | Description |
|--------|-------------|
| `--tuning <name>` | The strings (default `guitar`): any tuning a `chordTuning` line takes, e.g. `ukulele`, `guitarDropD` |
| `-h, --help` | Show help |

Exit code 0 whatever the names; 1 for no name or an unknown tuning.

**Examples:**
```bash
lysc shape D Am7 D/F#                 # D<TAB>xx0232, Am7<TAB>x02010, D/F#<TAB>xx4232
lysc shape C --tuning ukulele         # C<TAB>0003
```

### timeline - A song as it is played, as JSON

```bash
lysc timeline <input.lys> [--score <name>] [--order "A B A"] [--tempo <bpm>]
```

For a program that keeps time with a song — Shosa dances to it. The JSON is an agreement: its
version is the `protocol` of `lysc --version --json` (`{"version": "0.16.0", "protocol": 1}`),
raised only when a field changes its meaning or goes away; a new field does not raise it, so a
reader ignores what it does not know.

A **beat** is the lower number of the time in force (a quarter in 3/4, an eighth in 6/8), counted
from 0 at the start of what is played, an upbeat included.

`timeline` prints (camelCase):

| Field | |
|-------|-|
| `error` | Why the song could not be read, for the person who asked; `null` when it was |
| `tempo` | Beats a minute at the start |
| `beatsPerBar`, `beatUnit` | The first time |
| `sections` | Every section the song has, played or not |
| `plays` | The sections as they are played, each `{name, beats, pickup}`; `pickup` is the beats before its first bar line (0 when it starts on a bar) |
| `scores` | The song's scores, `""` for the unnamed one |
| `tempos` | `{beat, bpm}`, the first at beat 0, each in the beat of the time there |
| `meters` | `{beat, beatsPerBar, beatUnit}`, the first at beat 0 |
| `sung` | What Lily# sings, as the preview and `lysc wav --singer` sing it (its lines, its sections, its verse): a voice each, `{part, singer, syllables}` in the order their parts first sing; `[]` where nobody sings |
| `strums` | What a hand strums (Shosa's request 9, 2026-12-15): a part each, `{part, row, tuning, capo, strokes}` in the order they first strum; `[]` where nothing is strummed |

In `sung`, `part` is the part a voice sings the notes of — the `PART` of `singer … on PART`, also for a
singer the score prints on a staff of her own — and `singer` her name (`singer alice …`), or `null`.
Each syllable is `[beat, beats, text]` in the order sung: `beats` is how long the voice sounds it — a
syllable held over several notes (a slur, `__`, `_`) lasts to the end of its last note, a rest ends
it, and an `@breath` takes its room out of it. `text` is what the voice is handed: the reading of a
`漢[かん]` (かん), the syllable as written in any other language. A syllable the next one goes on the
word of — a hyphen after it in the words, `Lit- tle` or `sun -- shine` — has a fourth element `true`
(`[2, 1, "Lit", true]`), and its text keeps no hyphen; a syllable that ends its word has three.
Two singers on one part are two voices.

A part strums where it plays `chord(…)` or `diagram(…)` items (their `q` and bare values too) — `part`
is that part and `row` is `null` — and where a chord row `plays` a strokes part (`chords harmony plays
rhythm`): `part` is the strokes part and `row` the row's name. `tuning` is the open strings' MIDI
pitches, lowest first (a fretted instrument's tuning, else the guitar's); `capo` is the file's capo
fret (0 for none; a bass wears none). Each stroke is `[beat, beats, shape, way]` in the order struck:
`shape` is held as `lysc shape` writes it (`x32010`, `-10-` past fret 9), its frets counted from the
capo — an item's written shape, else its chord's usual one; a row's chord in the shape the score
draws for it, else its usual one — or `null` where the tuning has none. `way` is `"down"` for
`@downBow`, `"up"` for `@upBow` (on the item, its `q` or bare value, or the stroke), else `null`. A
tie strums nothing again; a `<< diagram(…) >>` is picked, not strummed.

The piece ends at its last bar line, though a fermata or a held note sounds past it, and a closing
rest stops short of it.

**Options:**
| Option | Description |
|--------|-------------|
| `--score <name>` | One of the song's scores (its default without) |
| `--order "A B A"` | Play these sections in this order instead of the score's form (below) |
| `--tempo <bpm>` | Start at this tempo; later changes keep their proportions (below) |

### notes - Every note as it is played, as JSON

```bash
lysc notes <input.lys> [--score <name>] [--order "A B A"] [--tempo <bpm>]
```

Takes what `timeline` takes, under the same agreement (`protocol`), and counts beats as it does.
`notes` prints `{error, notes}`: every note sounded, in the order they start (at once: by pitch), each
`[beat, beats, pitch, velocity, timbre, program, channel]` — pitch a MIDI number (`.5` is a quarter
tone), velocity 1–127, timbre the preview's family (0 piano … 8 voice; 9 the drum kit, whose pitch is
the General MIDI drum), program the General MIDI instrument of its part (−1 when the part names
none), channel 0–15 (9 the drums).

A song that cannot be read — no file, an error in it, no section — still prints the JSON, with its
reason in `error`, and exit code 0. Exit code 1 is for a wrong command line (no file named, a
`--tempo` that is not a number above 0).

**Options** (`timeline`'s and `notes`'; the last two are `midi`'s and `wav`'s too):
| Option | Description |
|--------|-------------|
| `--score <name>` | One of the song's scores (its default without) |
| `--order "A B A"` | Play these sections in this order instead of the score's form. Names the song has no section of are left out; none left is an `error`. The order is played as a form written in the file would be |
| `--tempo <bpm>` | Start at this tempo; a song that changes tempo keeps its proportions, and no beat moves |

**Examples:**
```bash
lysc timeline song.lys                          # {"error":null,"tempo":120,...}
lysc notes song.lys --order "Verse Chorus Chorus"
lysc midi song.lys --order "A A B" --tempo 96   # song.mid in that order, at 96
lysc --version --json                           # {"version":"0.21.0","protocol":1,"linkVersion":2}
```

The VS Code extension gives another extension the lysc it bundles:
`vscode.extensions.getExtension('yotsuda.lilysharp').exports.lyscPath` (undefined when there is none).

### link - The song a DAW or Suonatore plays, as JSON

```bash
lysc link <input.lys> [--score <name>] [--order "A B A"] [--tempo <bpm>]
```

Prints the song the extension's exports give a companion (`song(uri, { score })`, docs/daw-link-design.md
§4), for a program that plays it without the editor — Suonatore renders a section through its VST host
from it. The JSON is that song's own shape, its names as they are (PascalCase), with the version of the
shape before it: `{LinkVersion, Parts, Tempo, Meters, Markers, End, TempoKey, Mix, Error}`. Every part
of the file — the score's first, then the others with `InScore` false — with its `Notes` in quarter notes
from the start (repeats played out), its `Channel`, `Program`, `Sound` (the part's `sound "PLUGIN/SOUND"`)
and expression map; the tempo map a DAW is made to run by; the score's `Mix`. The file is read as the
editor reads one it does not have open: its `using`s, then the staves its singers need.

`--order` and `--tempo` mean what they mean to `wav`: `lysc link theme.lys --order Opening` is the
Opening section alone, from quarter 0. `LinkVersion` is the extensions' `linkVersion` (also in
`lysc --version --json`); it goes up only when the shape changes in a way a reader would misread.
A song that cannot be read — no file, an error in it, a score or a section it has not — still prints
the JSON, with its reason in `Error`, and exit code 0; exit code 1 is for a wrong command line. Every
letter outside ASCII is escaped (`\uXXXX`).

**Options:**
| Option | Description |
|--------|-------------|
| `--score <name>` | One of the song's scores (its default without); a name it has not is an `Error` |
| `--order "A B A"` | Play these sections in this order instead of the score's form, as `wav` does |
| `--tempo <bpm>` | Start at this tempo; later changes keep their proportions |

**Example:**
```bash
lysc link theme.lys --order Opening           # {"LinkVersion":2,"Parts":[...],...}
```

### mcp - Lily#'s tools for a language model, over MCP

```bash
lysc mcp
```

Serves Lily#'s tools for a language model as an MCP server on standard input and output (JSON-RPC 2.0,
one message a line), for Claude Code, Codex, Gemini CLI or a desktop chat: the guides
(`lilysharp_readGuide`), reading a score with what Lily# finds in it (`lilysharp_readScore`), its chords
(`lilysharp_readChords`), the voicings a player can hold (`lilysharp_chordVoicings`), the review
(`lilysharp_reviewScore`), a new piece's free name and its draft (`lilysharp_checkName`,
`lilysharp_draftScore`), and writing a score (`lilysharp_proposeScore`, a part's music by place with
`lilysharp_writePart`), checked first as the editor checks it, and the singing voices Cantoria has here
(`lilysharp_listVoices`, asking `cantoria voices --json` — on the PATH, else in the Cantoria extension of
VS Code). Their descriptions and answers are
the ones Copilot's chat is given in the editor (docs/ai-tools-design.md). A score is read from the disk,
as saved, and what the check lets through is written there — there is no panel to decide on. The
extension's *Add the MCP Server to Claude Code* registers it; by hand:

```bash
claude mcp add --scope user lilysharp -- <path of lysc> mcp
```

### check - Syntax Check

```bash
lysc check [options] <input.lys>
```

Validates syntax without producing output. Reports errors with line and column numbers.

**Who would sing it here (`--singer`).** The check knows nothing of what is installed, so that
it says the same on every machine. With `--singer` (or `LILYSHARP_SINGER`, as `lysc wav` reads
it) it also asks a [`cantoria`](https://github.com/yotsuda/cantoria) program who would sing each
`singer` line **on this machine**, without singing — once for every score's sung voices, or for
`--score`'s. A line no installed voice can sing is a **warning at that line**, in the shape of
the compiler's own; the lines that have a singer are listed with their voice, and with a note
where that is not the voice asked for:

```
song.lys(19,1): warning: No installed voice can sing this line: no installed voice sings Latin (la); installed voices sing ja, en, zh, ko. The part's instrument plays instead.
Singers:
  line 18: singer "diffsinger/Qixuan" on melody sings ja -> diffsinger/Qixuan
```

These warnings do not change the exit code: the file is right, and the part plays on its
instrument (in `lysc wav --singer` and in the editor). Where the engines are is Cantoria's own
configuration, as for `wav`. A program that is missing, fails, or is from before `cantoria plan`
is one line (`Singers: not asked (…)`), and the check's own result stands.

**Options:**
| Option | Description |
|--------|-------------|
| `-p, --pitches` | Also print each note's resolved absolute pitch (written → resolved), so relative-octave mistakes are visible before rendering |
| `--todo-as-error` | Report each `@todo` mark (LYS4026) as an error, so the check fails while any is left |
| `--no-todo` | Do not report `@todo` marks (a malformed or repeated one is still reported) |
| `--singer <program>` | The `cantoria` program asked who would sing each `singer` line here (default: `LILYSHARP_SINGER`; none: not asked) |
| `--voice <engine/name>` | The voice of the lines that name none, as `lysc wav --voice` |
| `--score <name>` | Ask after the named score's singers only |
| `-h, --help` | Show help |

**Exit Codes:**
| Code | Meaning |
|------|---------|
| 0 | No errors |
| 1 | Syntax errors found (or a `@todo` left, with `--todo-as-error`) |

**Examples:**
```bash
lysc check score.lys
# Output: No errors. (12 measures, 48 notes)
lysc check score.lys --pitches    # also print each note's resolved absolute pitch
lysc check score.lys --todo-as-error    # fail while a @todo mark is left
lysc check --singer cantoria song.lys   # also: which singer lines have a voice on this machine
```

### review - Review a Piece as Music

```bash
lysc review <input.lys>
```

Says what the piece is, what works, the compiler's errors and warnings, and what to look at: each point with why it matters and when it does not apply. The points are counts, not judgements: the style of the piece decides. What the report holds is in `docs/review-tool-design.md`.

**Options:**
| Option | Description |
|--------|-------------|
| `--json` | Print the report as JSON |
| `--focus <theme>` | The points of one theme alone: `key`, `rhythm`, `form`, `parts` or `notation` |
| `--audience <who>` | Given back in the JSON, for an AI that explains it: `beginner`, `intermediate` or `advanced` |
| `-h, --help` | Show help |

**Exit Codes:**
| Code | Meaning |
|------|---------|
| 0 | The score compiles, whatever the review found |
| 1 | The score does not compile, or the file cannot be read |

**Examples:**
```bash
lysc review score.lys
lysc review score.lys --focus key
lysc review --batch books.txt --json
```

### layout - Layout Summary

```bash
lysc layout [--all] <input.lys>
```

Prints a plain-text summary of the engine's layout decisions to stdout: the staves,
the meter (with any mid-piece changes), the system count, the page count with the
number of systems on each page, which bars landed in each system, and where the line
breaker split the music. This exposes the facts a source file does not reveal — where
breaks actually fell, how the bars are distributed, how the systems fell onto pages —
so you can verify the layout without rendering an image. (For resolved pitches, use
`check --pitches`.)

**Options:**
| Option | Description |
|--------|-------------|
| `--all` | Report every score block (default: first only) |
| `-h, --help` | Show help |

By default the first score block is reported; `--all` reports every score block.

Consecutive systems with the same bar count collapse into one line, so a long
score (real songs run to 100+ bars) stays a few lines; irregular systems (e.g. a
short final line) print on their own. Explicit `break`s are listed separately
(summarized when there are many) so you can confirm the author's breaks landed.

**Example:**
```bash
lysc layout score.lys
# score demo
#   staves: treble, bass  |  time 4/4  |  10 systems, 40 bars
#   pages: 2  |  systems per page: 6, 4
#   system 1: bars 1-4     (4 bars)
#   systems 2-3: 5 bars each (bars 5-14)
#   systems 4-5: 4 bars each (bars 15-22)
#   systems 6-8: 5 bars each (bars 23-37)
#   system 9: bars 38-39   (2 bars)
#   system 10: bar 40      (1 bar)
#   forced breaks after bar: 37, 39
```

## Output File Naming

An output is always named for its book; no option names a file. Every score is written
unless `--score` picks one, and `-d <folder>` chooses where (default: the input's folder):

| The score in `song.lys` | Output (`svg`; the others the same with their extension) |
|---|---|
| `score { … }` — the unnamed score, the file's default | `song.svg` |
| `score tab { … }` — a named score | `song-tab.svg` |
| `score coda { form coda … }` — a named score playing another form | `song-coda.svg` |
| no `score` block at all | `song.svg` |

Two scores that would get one name (two unnamed `score`) are refused rather than
written over each other — give one a name. `--score NAME` picks a named score; the unnamed one
is written whenever `--score` is left out.

## Font Requirements

SVG output embeds the Emmentaler music font by default. For PNG and PDF output, the font files must be in one of these locations:

1. `fonts/` directory next to the executable
2. `../fonts/` relative to the executable
3. The `--no-embed-font` flag (SVG only) produces smaller files but requires the Emmentaler font to be installed on the viewing system
