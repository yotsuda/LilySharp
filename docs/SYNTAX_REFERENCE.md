# Lily# Syntax Reference

Complete reference for the `.lys` music notation language.

## Strings

Quoted text — a title, `@text("…")`, a label, a lyric syllable — follows **C#'s string
grammar**:

| Form | Example | Reads as |
|---|---|---|
| Regular `"…"` | `"say \"hi\""` | say "hi" |
| | `"a\\b"`, `"one\ntwo"`, `"\u00e9"` | a\b, a line break, é |
| Verbatim `@"…"` | `@"C:\music"` | C:\music (a backslash as written) |
| | `@"say ""hi"""` | say "hi" (`""` is one quote) |

A regular string decodes `\" \' \\ \0 \a \b \f \n \r \t \v`, `\uXXXX`, `\UXXXXXXXX` and
`\x` + 1–4 hex digits. Any other backslash is an error (LYS0036) — write `\\`, or use the
verbatim form, which is the easy spelling for text that is full of backslashes.

## Pitches

### Basic Pitch Names

| Pitch | Name |
|-------|------|
| `c` | C |
| `d` | D |
| `e` | E |
| `f` | F |
| `g` | G |
| `a` | A |
| `b` | B |

### Accidentals

| Suffix | Meaning | Example |
|--------|---------|---------|
| `is` | Sharp | `cis` = C# |
| `es` | Flat | `ees` = Eb |
| `isis` | Double sharp | `cisis` = C## |
| `eses` | Double flat | `deses` = Dbb |

Special forms: `ees` (Eb), `aes` (Ab), `bes` (Bb). LilyPond's contractions are accepted too: `es` = `ees`, `as` = `aes`, `eses` = `eeses`, `ases` = `aeses`.

#### Quarter tones

| Suffix | Meaning | Example |
|--------|---------|---------|
| `ih` | Quarter tone sharp | `cih` |
| `eh` | Quarter tone flat | `ceh`, `beh` |
| `isih` | Three quarter tones sharp | `cisih` |
| `eseh` | Three quarter tones flat | `ceseh` |

```
c'4 cih' cis' cisih' | d'4 deh' des' deseh' |
```

These are LilyPond's names. E and A take the full spelling — `eeh`, `aeh`, `eeseh`, `aeseh`;
the contractions stop at the semitones, so `eseh` alone is not a note. A quarter-tone note
prints its sign (the half sharp, the sharp-and-a-half, the reversed flat, the flat-and-a-half)
every time it is written, a tie's second note excepted. A plain note of the same letter later
in the bar is not given a natural by itself — write it `c'@courtesy`.

MIDI plays a quarter tone by pitch bend, 50 cents on the standard range, and moves the bent
notes to a spare channel so that the part's other notes stay in tune (when all sixteen
channels are taken, the bend is on the part's own). MusicXML writes `<alter>` ±0.5 / ±1.5
with `<accidental>` `quarter-sharp`, `three-quarters-sharp`, `quarter-flat` or
`three-quarters-flat`; the LilyPond export writes the same names. `lysc import` does not read
them back, and `lysc check --pitches` lists the note without its quarter tone.

They are transposed with the part (`pitch`, `transpose`). They are notes only: a `key`
tonic and a chord symbol take none, an ornament's accidental is `sharp`, `flat` or `natural`,
and a tab shows the fret of the note without its quarter tone.

Annotations:

```
a4@courtesy    // Courtesy (cautionary) accidental — parenthesized, left of the note
c4@editorial   // Editorial (suggestion) accidental — small, above the note (musica ficta)
<d f@editorial>4  // on one note of a chord: above the chord (two stack, the lower note's first)
d4@parenthesize  // The head in parentheses (with its accidental and dots) — a ghost note
<hh sn@parenthesize>8  // a drum in a chord takes its own marks too
<c e@parenthesize g>2   // one member's head;  <c e g>2@parenthesize — one pair round the chord
```

### Octave Marks

| Mark | Meaning |
|------|---------|
| `'` | One octave up |
| `''` | Two octaves up |
| `,` | One octave down |
| `,,` | Two octaves down |

Octaves are LilyPond's, in every part and for every instrument (owner's decision 2026-10-28):
`c` is C3, `c'` is middle C (C4), `c''` C5, `c,` C2. A fresh frame starts at F3, as LilyPond's
pitchless `\relative { … }` does, so a section's first note reads as if absolute. Each pitch takes the octave
closest to the previous note (an interval of a fourth or less); `'` and `,`
shift octaves on top of that. An `instrument` preset never moves octaves; `part X { octave N }` does.

> **Octave mode — relative (default) vs absolute.** By default Lily# resolves
> octaves *relative* to the previous note (the "nearest octave" rule above). It is
> compact, but a wide leap can leave the line an octave from where you meant it,
> and a repeated figure like `c c g g` can walk steadily downward. To write
> **fixed** octaves instead — bare `c` always means C3, as in LilyPond's `\fixed c` (unless the
> part says `octave N`), and `'` / `,` are absolute per-note offsets — put **`octave absolute`**
> at the top of your file (return to the default with `octave relative`):
>
> ```
> octave absolute
> c'' d'' e'' c''   // always C5 D5 E5 C5 — no drift, whatever the leaps
> ```
>
> A finished file can be switched either way without moving a note: the editor commands
> **Convert Octaves to Absolute** / **Convert Octaves to Relative**, or
> `lysc octave --absolute|--relative`, rewrite the directives and every note's marks.

```
c d e f g a b c   // C3 D3 E3 F3 G3 A3 B3 C4 — bare c after b is already C4
c' c,             // C5 C4 — marks shift from the nearest octave
```

Each **phrase body** evaluates in a fresh frame — the default octave, pitch
and duration — regardless of where the phrase is referenced, so a phrase
always means the same notes at every call site. What flows out is the
phrase's **anchor** — its first note's bare letter, shifted with the
reference's own marks — exactly like a chord: a note written after the
reference is relative to that anchor, never to how the body ends. A body that opens
with a `chord(…)` or `diagram(…)` item anchors on the item's lowest note, as the item itself hands on —
absolute, so the reference's marks do not move it.
**Section boundaries** also reset the frame.

## Durations

| Value | Name | Beats (in 4/4) |
|-------|------|-----------------|
| `1` | Whole | 4 |
| `2` | Half | 2 |
| `4` | Quarter | 1 |
| `8` | Eighth | 1/2 |
| `16` | Sixteenth | 1/4 |
| `32` | Thirty-second | 1/8 |
| `64` | Sixty-fourth | 1/16 |
| `128` | One-twenty-eighth | 1/32 |

### Dotted Notes

| Notation | Effect |
|----------|--------|
| `4.` | Dotted quarter (1.5 beats) |
| `2.` | Dotted half (3 beats) |
| `4..` | Double-dotted quarter (1.75 beats) |

### Default Duration

If no duration is specified, the previous note's duration is used:

```
c4 d e f   // All quarter notes
c8 d e f   // All eighth notes
```

### Bare Durations (repeat the previous event)

A duration standing **alone** repeats the previous note, chord or slash at the
new length — the same reading LilyPond gives an isolated duration:

```
bes8 8 8 8 8 8 8 8 |  // an eighth-note bass pump, written once
<c e g>4 4 2 |        // the chord again, quarter then half
c'4 r4 4              // rests are transparent: the last 4 is c' again
```

The bare number is a written duration, so it also sets the running default.
Rests and the empty chord `<>` are transparent to the run; an arpeggio breaks
it; a bare duration with nothing before it to repeat is an error (LYS0016).
The repeat keeps the original's absolute pitch (it is transparent to the
relative frame, like `q`) and takes only its own post-events.

A repeat that reaches back **across a barline** (`c4 d e f | 4 g f e`) is legal
but warns (LYS1031): a measure opening on a bare number is also what a dropped
pitch letter looks like (`4 g f e` meant as `a4 g f e`). Write the event itself
at the measure head when the repeat is meant; within-measure runs never warn,
and neither does a repeated slash (`/4 4 4 4 | 4 4 4 4`), which has no pitch letter to drop.

## Notes, Rests, and Chords

### Notes

```
c4         // C quarter note
fis8       // F# eighth note
bes2.      // Bb dotted half note
```

### Slash Notes (rhythm notation)

`/` in note position is a pitchless note drawn as a **slash head on the middle
staff line** — comping rhythm. Duration carry, stems and beams behave as on an
ordinary note; playback is silent. Combine with a one-line staff
(`staff comp as lines 1` in the score — the line count is a property of the
rendering, so the same part can keep five lines elsewhere) for a rhythm chart:

```
/4 / / / |            // four beat slashes
/8 8 /4 8 8 /4 |      // a comping figure (bare durations continue the run)
/4 4 g8 g /4 |        // ensemble kicks mix with pitched notes
```

`time 4/4`, `tuplet 3/2` and a chord entry's `c/g` keep their own `/` — only
the note position reads it as a slash.

### Rests

| Syntax | Meaning |
|--------|---------|
| `r4` | Quarter rest |
| `r2` | Half rest |
| `s4` | Spacer rest (invisible) |
| `R` | Full-measure rest — lasts its bar, whatever the meter |
| `R*3` | One rest over three bars (the count is printed above it) |
| `R1`, `R2.*4` | A full-measure rest of a written duration, as in LilyPond |
| `a4@rest` | Quarter rest placed where the note `a` would sit |

A full-measure rest written with no duration lasts the bar it opens: four quarters in 4/4,
five in 5/4, the pickup's length in a pickup bar. It is the one spelling for a 5/4 or 5/8 bar,
which no single note value fills (`R1` is four quarters; `R4*5` would be five bars). It must
open its bar, and there must be a bar to last — one after other music in the bar, or under
`time none`, is an error (LYS2016). It does not change the running duration: the note after
it takes the value the note before it had. `R | R | R` is three one-bar rests and `R*3` one
three-bar rest, as LilyPond engraves `R1 | R1 | R1` and `R1*3`. The LilyPond twin writes the
bar's own duration (`R1`, `R2.`, `R4*5`), and the MusicXML import writes every whole-measure
rest this way.

Under `time none` (senza misura) a part that is silent while another plays its cadenza writes
an empty bar — `|` alone, which is as long as the other parts' bar and draws nothing — or is
left out of the section; or it writes rests that add up to that bar (`r1 r1 |`, or the bar
rests `R1 R1 |` with their durations; a different total is LYS2004).

A rest normally finds its own height: on the middle line alone, up or down inside a
`voice { } { }` span, and out of the way of whatever the other voices are playing at
that moment. **Writing a pitch with `@rest` decides that height instead** — the rest
sits where that note would, and nothing moves it afterwards. Use it when two voices'
rests would otherwise land on top of each other, which is the one case the automatic
placement leaves alone:

```
octave absolute
part v { }
section Main {
  v {
    voice
    { g'8 g' g' r8 r2 | }
    { a,4@rest c r2 | }    // this rest sits at a — clear of the other voice's
    { c'4 c' f'2@rest | }  // and this one at f, on a staff line
    { r2 g | }
  }
}
form { ~Main }
score { staff ~v }
```

The pitch is only a height: it never sounds, never prints an accidental, and never
takes a ledger line of its own (a whole or half rest that lands off a staff line
carries a short one inside its own glyph, as it does anywhere else).

### Chords

Notes enclosed in angle brackets share a duration (written after the `>`):

```
<c e g>4       // C major triad, quarter note
<d fis a>2     // D major triad, half note
<c 3 5>4 |     // the same triad by scale DEGREES: root + 3rd + 5th of the key
<1 3 5>2       // degrees only — anchored on the key's tonic (C E G in C major)
<2 4 6>2 |     // the ii triad (D F A in C major); degrees follow the key
```

**Octaves — the anchor model.** Two rules: *a chord is read as its first note*, and
*a mark on a later member moves only that member.*

- The chord's **anchor** — where the chord *sits* — is where its first member **sounds**:
  the letter resolved nearest to the running frame, then its own `'` / `,`, exactly as a
  single note is read (or the key **tonic** when the chord is degrees-only). The note
  after the chord is relative to that anchor, just as after a single note, so editing a
  note two items back cannot move it: in `g1 | <c e g>1 | <f a c>1` the f reads the
  chord's c, and rewriting the `g1` as `f1` moves neither chord. A run of chords climbs
  or falls the way a run of single notes does — `<c e g> | <d f a> | <g b d> | <c e g>`
  ends an octave up, like `c d g c`; write `<g b d>,` to come back down; and
  `<c, e g> <c, e g>` falls an octave, like `c, c,` — write the mark once.
- Every other member sits at-or-above the anchor, so the written order doesn't matter
  (`<c e g>` = `<c g e>`); only the first slot does (`<g c e>` anchors on g).
  Degrees are fully order-independent (`<2 4 6>` = `<6 2 4>`).
- A `'` / `,` on the **first member** moves the whole chord and the frame with it —
  `<c' e g>` = C4 E4 G4, next bare `c` = C4 — the same as a mark **after the `>`**
  (before the duration): `<c e g>'4`. A `'` / `,` on a **later member** moves *that one
  note* from its stacked spot: `<c g,>` = C3 G2; `<c' e' g'>` = C4 E5 G5, a spread chord
  — the close chord an octave up is `<c' e g>`.
- A degree chord hands on the **tonic**, not the first degree written: the degrees are
  stacked upward from the tonic, so `<1 3 5> <5 7 2> <1 3 5>` returns to the same I.

```
<c e g>4       // C3 E3 G3
<c g,>4        // C3 G2 — a later member's ',' drops that one note
<c' e g>4      // C4 E4 G4 — the first member's mark moves the chord; next bare c = C4
<c e g>'4      // C4 E4 G4 — the same, written after the >
<c' e' g'>4    // C4 E5 G5 — each later mark counts from its stacked spot: a spread chord
```

**On a bowed string** (`instrument violin`, `viola`, `cello`, `contrabass`) a chord is a double
stop: two notes on neighbouring strings within the hand's reach. Three or four notes starting
at one moment warn (**LYS1055**, "cannot be bowed at once … keep two of its notes (a double
stop), or break the chord, the low notes first"), and so does a pair no two neighbouring
strings hold. A chord that is not bowed at once does not warn: one marked `@arpeggio` (rolled)
or `@snapPizz`, and every chord from a `@text("pizz.")` to the next `@text("arco")`. A bowed
triple or quadruple stop is otherwise written broken, as it is played — `grace { <g d'>8 } <b' g''>2`,
`acciaccatura { g16 d' } <b' g''>2`, in time as `<g d'>8 <b' g''>4.`, or as the arpeggio group
`<< g d' b' g'' >>2` — none of which warns.

### Arpeggios (`<< … >>`)

An arpeggio is a *written-out* broken chord: the members play in **sequence** and
**equally subdivide** the group's total duration (members carry no durations of their
own — a bare number is always a scale degree). Octaves follow the chord anchor model — the
note after the group reads the group's anchor (not its last member), and a mark after `>>`
moves the group and its anchor:

```
<< c e g >>         // c, then e and g stacked above it (E3, G3) — an ascending arpeggio
<< c g >>           // g is a fifth ABOVE c, exactly like the chord <c g>
<< c g e >>         // same pitches as << c e g >>, only the play order differs
<< c 3 5 >>         // by degrees: c e g
<< 8 5 3 1 >>       // degrees-only anchors on the TONIC: C4 G3 E3 C3 — descending, no marks
<< c e g >>'        // the whole group an octave up; the next bare note follows it there
```

Members may be **chords** or **rests**:

```
<< <c e> g >>       // a chord member, then g — an arpeggio of stacked members
<< c r e g >>       // the rest is a gap (an equal share of the total)
```

A member carries what a note carries — a script, a fingering, a dynamic, a string
number, a slur mark — written on the member. A mark written after `>>` belongs to the
group: a dynamic sounds from its first note, a chord name labels it, a diagram
(`@diagram(x32010)`, or a bare `@diagram`: the group's notes as fretted) stands over its first
note, under the name, a `@todo` rings its first note (with its memo), a string number is every
member's, and a tie or slur mark hangs on its **last** member.

```
<< c@accent e\3 g@finger(1) >>   // per-member marks
<< c( e g) >>                    // a slur over the group, on the members
<< c e g >>4\2 |                 // every member on the second string
<< c e g >>4~ g                  // the tie is the last member's
<< c e g >>4( d) |               // …and so is a bow started after '>>'
```

A **spaced dot** holds the member before it one more share of the total (not the 1.5×
of a duration dot — inside `<< >>` there is no duration for a dot to belong to). It is
written as its own token, never glued: `c.` would read as a duration dot and `3.` as a
decimal, and the parser reports both. Any whole-number ratio is written this way, and
the tuplet is spelled by the rule above from the total number of shares:

```
<< c . d >>4        // 2 : 1 in a quarter → tuplet 3/2 { c4 d8 }  (the swing figure)
<< c . . d >>4      // 3 : 1 → c8. d16, no bracket
<< c . d . e >>4    // 2 : 2 : 1 → a quintuplet of sixteenths, c and d as eighths
<< r . d >>4        // a rest holds shares too
<< c 3 . 5 >>       // after a degree, spaced
```

A member no single note can spell (five sixteenths) is written as tied notes.

Without a trailing duration the group takes the running duration and acts like one
note; a **duration after `>>`** sets the group's total. Either way the members split
it equally, becoming an automatic tuplet when needed. The tuplet is spelled the way
engraving convention spells it: the members take the plain note value that fills the
total **with the largest power of two not above their count**, and the bracket is that
count against it (Gould, *Behind Bars*). In a dotted total the frames are 3, 6, 12 …
and the nearest one is taken — compound metre's duplet and quadruplet:

```
<< c e g >>         // after c4: three in a quarter → eighths under 3:2
                    //   (the same picture as `tuplet 3/2 { c8 e g }`)
<< r c cis >>4      // an eighth rest, then two eighths, under 3:2
<< c e g >>2        // three in a half → quarters under 3:2
<< c e g a >>4      // four in a quarter → four plain sixteenths, no bracket
<< c d e f g >>4    // five in a quarter → sixteenths under 5:4 (six → 6:4, seven → 7:4)
<< c e >>4.         // two in a dotted quarter → eighths under 2:3 (a duplet)
<< c e g >>4.       // three in a dotted quarter → three plain eighths, no bracket
<< c e g a >>4.     // four in a dotted quarter → eighths under 4:3
```

The group must fit within one measure (otherwise it crosses the barline and the measure
overflows its meter).

> **Note:** this reuses `<< … >>`, which in LilyPond means simultaneous voices. Lily#
> writes parallel voices as `voice { … } { … }` (§ Voices), so `<< … >>` is free to
> mean an arpeggio here. A `\\` inside still reports the removed-polyphony hint.

## Articulations

Articulations are attached to notes with the `@` prefix. Names are resolved from
text, not reserved keywords, so a word like `tr` or `accent` stays usable as an
ordinary identifier (say, a phrase name) elsewhere:

```
c4@staccato    // Staccato
d4@accent      // Accent
e4@tenuto      // Tenuto
f4@marcato     // Marcato
g4@fermata     // Fermata
a4@portato     // Portato (tenuto + staccato)
```

A fermata holds the time half again, for every part (since 2026-11-23): its note — or rest —
keeps its written length, and the tempo is two thirds under it, in the MIDI, the preview and the
WAV. `@rit` and `@rall` slow the tempo over their line to 70% of the one it began at, and `@accel`
speeds it to 130%; the tempo comes back after the line (write a `tempo` there to stay slow).

Every annotation name is case-sensitive and has one spelling: a name of several words is
camelCase (`@upBow`, `@shortFermata`, `@reverseTurn`, `@laissezVibrer`, `@hammerOn`,
`@figuredBass`) whatever LilyPond spells it (`\upbow`, `\shortfermata`), and a one-word
name is lowercase (`@staccato`, `@pralltriller`). A name written in another case (`@hammeron`, `@Staccato`)
is an unknown annotation: it draws and exports nothing, and the warning (LYS1008) names
the spelling to write. The same holds for the VALUE words inside the parentheses, which
are all lowercase: `@notehead(triangle)`, `@bend(full)`, `@pluck(p)`, `@feather(right)`,
`@arpeggio(bracket)`, `@diagram(x32010)` (`x` and `o`), `@figuredBass(6 s)` —
`@notehead(TRIANGLE)` is refused with "write '@notehead(triangle)'". Free text keeps its
case (`@text("Dolce")`, `@mark("A")`), and so does a chord symbol, whose case is its
meaning (`@chord(Dm)`).

### Placement (`.up` / `.down`)

By default an articulation sits opposite the stem. Append `.up` or `.down` to force it
above or below the note:

```
c4@staccato.up     // staccato forced above
d4@accent.down     // accent forced below
```

### A mark over a run of notes

```
c8@staccato d e f@!staccato g4 a |     // four staccato eighths, then two plain quarters
c4@accent.up <e g> q b@!accent |       // an accent over each, the chords too
```

`@staccato`, `@staccatissimo`, `@tenuto`, `@accent` and `@marcato` may be written once for a
whole run: the mark on the first note and its end, `@!NAME`, on the **last** note (the shape
of `@8va … @!8va`). Every note and chord from the first to the last carries the mark — drawn
on each and played on each exactly as if each had been written `@NAME`; a forced side
(`.up` / `.down`) is the whole run's. A mark with no `@!NAME` after it is one note's, as
always. Rests inside the run carry nothing.

A run opens and closes in the same music: one part's music in one section, one phrase, or
one branch of `voice { } { }`. The end closes the nearest `@NAME` before it there, so marks
written earlier stay single notes' marks. An `@!staccato` with no `@staccato` before it is an
error (LYS4018). A run does not reach grace notes, or the notes of a phrase called between
its ends (a warning says so — write the run inside the phrase). LilyPond and MusicXML have
no such span: the exports write the mark on each note.

A **head style** runs the same way — a spoken passage's × heads, a bar of slashes:

```
c8@notehead(cross) d e f@!notehead g4 a |    // four × heads, then two ordinary notes
```

The style is written on the first note and the end, `@!notehead`, bare on the last; every note
and chord between them has that head (`cross` / `x`, `diamond`, `triangle`, `slash`,
`xcircle`). The rules are the run of marks' own. A note's own `@notehead(…)` inside the run
wins, and so does `@dead`. Only the page and the exported heads change — the notes sound as
written.

### Scoop, plop, fall, doit

The four jazz bends are short curves at the notehead:

```
c''4@scoop d''4@plop e''4@fall f''4@doit |
```

| Mark | Drawn |
|------|-------|
| `@scoop` | into the note from the left, rising from below |
| `@plop` | into the note from the left, falling from above |
| `@fall` | out of the note to the right, downward |
| `@doit` | out of the note to the right, upward |

A note may take one of each side (`c''4@scoop@fall`), and a chord takes one curve
(`<c'' e''>2@fall`). An instrument plays the note as it is; a **singer** sings the curve (a
trial, DiffSinger voices only — VOICEVOX sings flat): the scoop rises two semitones
into the note and the plop falls as far, over its first 0.15 s; the fall drops four semitones
and the doit rises as far, over its last 0.35 s (on a short note, at most a third and 40 % of
it). A singer's `@glissando` or `@slide` goes to the next sung note's pitch over the note's
second half — not before a rest or a breath. MusicXML writes all four (`<scoop>`, `<plop>`, `<falloff>`, `<doit>`) and reads
them back. The fall and the doit are LilyPond's `\bendAfter`, which the LilyPond export
writes; LilyPond has no scoop and no plop, so those two are Lily#'s own drawing and the
export drops them with a warning. All four, and a guitar's `@bend(…)`, need a note: on a rest
(`r4@scoop`) the mark is an error (**LYS4079**) and nothing is drawn. A grace note takes them
as a full-size note does (`grace { d''16@scoop } e''4`).

### Left to check (`@todo`)

`@todo` marks a note, rest or chord to come back to — a reading you are unsure of, a bar to
review. It draws nothing on the page and plays nothing: the compiler reports each one as
information, not a warning (LYS4026, `TODO: memo` — F8 and the Problems list reach it after
the real warnings), and the quick fix *Resolve this TODO* deletes it. A quoted argument is a
memo; a bare one is a key — a letter, then letters, digits, `_` and `-` — which a tool (an
OMR reader) links its own data to.

The preview shows the marks as red ink over the finished page: the marked head, rest or
chord wears a ring drawn as a hand draws one (one ring round a whole chord), and a memo
stands as a line of small red text, underlined, in the margin above the system, set off to
the side with more room, with a leader from the ring to the underline — one pen for all three
— and `.down` puts it below, as it goes by itself for the lower voice of a two-voice staff
(`.up` keeps it above). The preview's layout reserves each memo's place on the system's
silhouette, so a system moves down only where a memo needs more room than the page has
there — a memo that fits between the systems or in the margin moves nothing; this is the one
way a mark moves anything, and only in the preview: an export lays out as if no memo were
written, and draws none. Within that room the memo itself is set
where nothing else is drawn — it crosses to the note's other side where that side is clear,
climbs past a chord symbol, a dynamic, a ledgered note or an earlier memo otherwise, may stand
on the page's margin, and only at the page's edge may it lie over something; the memos of a
system are arranged together, the short ones first, so that no leader runs through another
memo's words and no memo stands across another's leader where any arrangement avoids it. The
preview always shows them; an export draws them only when asked (`lysc svg|png|pdf --todo`, or
the editor's Export, which asks when the score has any).

```
c'4 fis'8@todo("F# or F natural? the sharp is faint") e'8 g'2 |
r2@todo("bar 12 is only 7/8").down d'2 |
c'4@todo(o1203 "smudged") e'4@todo g'2 |
```

A chord chart has no notes, so a **chords-row symbol** takes the mark too, glued after the
symbol and after its shape group, and so does a no-chord `r`; the preview rings the symbol.
It and `@or` (below) are the only annotations a chords row accepts:

```
part melody { clef treble }
section A {
  melody { c'1 | a1 | f1 | g1 | }
  chords prog { C | Am7@todo("Am7 or C?") | F(133211)@todo(o12 "barre?") | r@todo |. }
}
form { ~A }
score { chords prog  staff melody }
```

#### A chord still undecided (`@or`)

A chords-row symbol may also carry the chords it might be instead: `F@or(Bm Dm)` — the
symbol written is the chord (it prints and plays), the candidates follow, space-separated.
It is written by a transcription that is unsure (Orecchiante) or by hand, and it is there to be
settled by ear:

- **Ctrl+Shift+Up** on the symbol brings the first candidate forward —
  `F@or(Bm Dm)` → `Bm@or(Dm F)` — and sounds that chord alone; **Ctrl+Shift+Down** turns the
  other way (`Dm@or(F Bm)`). On a symbol with an `@or` this comes before the shape step the
  keys take on a chord symbol. A shape written on the symbol goes with the chord it was.
- **Ctrl+Shift+PageUp / PageDown** turns the candidates the same way and plays the chord's bar
  instead: with a recording beside the chart, the recording's bar and the row together — the
  chord heard in the music; without one, the row's bar. (On a symbol with an `@or` this pair no
  longer walks the key's seventh chords.)
- **Alt+M** plays the bar: with a recording beside the chart, the recording's bar and the
  part the caret is in, together; without one, the part alone.
- The quick fixes **Keep F** and **Choose Bm** settle it and delete the `@or`; deleting the
  `@or` by hand settles it too. **Remove All @or** (the editor's and the preview's right-click
  menu, or the Command Palette) deletes every one in the file at once, each chord as written.
- The chord tried sounds as the row plays it — the row's sound and loudness, under its fader.

Nothing is printed or exported for it. The preview shows it the way a `@todo` is shown, in
grey, with the first candidate as the memo (`or Bm?`), and the compiler reports it as
information (LYS4082: `F or Bm, Dm?`), so F8 and the Problems list reach every chord left to
decide. A candidate that is not a chord symbol, or an `@or` anywhere but on a chords-row symbol,
is LYS4083. It may stand beside a `@todo` (`F@or(Bm)@todo("check the bass")`); the preview then
shows the todo's red ring, the candidate after its memo.

```
chords prog { C | F@or(Bm Dm) | G7@or(Bdim) | C |. }
```

It goes where any `@` goes — on an item with a place in time. A lyric syllable, a `key`,
`time` or `tempo`, and a form's section take none; a doubt about one of them is a `//` comment.

`lysc check --todo-as-error` fails while any is left; `--no-todo` stops reporting them.
When an OMR reader wrote the file, its side file `x.omr.json` (beside `x.lys`) may list
candidates for a keyed mark; each is a quick fix that writes it over the marked item,
the mark with it.

## Ornaments

```
c4@trill         // Trill
d4@mordent       // Mordent
e4@prall         // Inverted mordent (pralltriller)
f4@turn          // Turn
g4@reverseTurn   // Reverse (inverted) turn — LilyPond's \reverseturn
```

```
c2@trill(sharp)  // a trill with a small sharp over the sign
d2@turn(flat)    // …a turn with a flat; (natural) is the third word
```

An ornament takes its **accidental** in parentheses: `@trill(sharp)`, `@trill(flat)`,
`@trill(natural)`, and the same on `@turn`, `@reverseTurn`, `@mordent`, `@prall` and
`@pralltriller`. The small accidental is drawn above the ornament sign and says how the
ornament's auxiliary note is inflected (a trill to the sharpened upper note). Any other word
is reported (LYS1008) and the mark is ignored. The word stands against the parenthesis; a
slur that starts on an ornamented note is still `c4@trill( d e)`. Ornaments are not played,
so the accidental changes the page, MusicXML (`<accidental-mark>`) and the LilyPond export,
not the sound.

## Dynamics

Dynamics use `@` prefix (or `\` for LilyPond compatibility):

```
c4@ppp   // Pianississimo
c4@pp    // Pianissimo
c4@p     // Piano
c4@mp |  // Mezzo piano
c4@mf    // Mezzo forte
c4@f     // Forte
c4@ff    // Fortissimo
c4@fff | // Fortississimo
```

Beyond them `@pppp` and `@ppppp`, `@ffff` and `@fffff`. The accent dynamics are `@sf`, `@sfz`,
`@sffz`, `@fz`, `@rf`, `@rfz`, `@fp` and `@sfp`; no other word is one (`@sff` and `@sp` are
unknown annotations, LYS1008). Every one is printed, played, and written to MusicXML under its
own name. The LilyPond export writes each as `\name` — and LilyPond has no `\sffz` and no
`\rf`, so a `.ly` holding either does not compile as exported. In playback an accent dynamic is a level like the others: it holds
until the next dynamic, so write the level the music returns to (`c4@sfz d@p`).

Dynamics sit below the staff — and above it on a staff with a lyrics row directly under it
(`staff sop  lyrics words`), where the words have the space below, as vocal music is written.
Append `.up` / `.down` to force the side:

```
c4@f.up      // forte above the staff
d4@p.down    // piano below (the default on a staff with no lyrics under it)
```

A written side gives the mark's *line* its direction, as in LilyPond: the marks joined by a
running hairpin ride one line, and those after the written one that write no side follow it.
In `c4@ff.down@decresc d e f@p` the `p` closing the hairpin stands below with the `ff`; once the
hairpin has ended, the next mark is on the staff's own side again.

A **subito** dynamic adds `.subito`: the level prints with an italic *sub.* before it, stands where
the plain level would, and plays as the plain level (the LilyPond twin writes it with
`make-dynamic-script`):

```
g4@p.subito         // sub. p
c4@ff.subito.up     // sub. ff, above the staff: the side goes after .subito
```

An **editorial** dynamic — an editor's, not the composer's — adds `(editorial)`: the level prints
in parentheses, stands where the plain level would and plays as it. Every level takes it:

```
g4@p(editorial)       // (p)
c4@mf(editorial).up   // (mf), above the staff: the side goes after the parentheses
c4@sfz(editorial)     // (sfz)
```

The parentheses are italic text ones, two steps larger than text, a little off the letters — the
picture of LilyPond's manual (`make-dynamic-script`, which the twin writes; `\parenthesize` draws
small accidental parentheses instead). MusicXML keeps the level a `<dynamics>` element and writes
the two parentheses as `<words>` beside it in the same direction (its `dynamics` element has no
parentheses attribute), and reads the three back as one. The word must stand glued between the
parentheses: any other `(` after a level is the slur that starts on the note (`c4@p( d e)`). A
hairpin or `@niente` takes none (**LYS4076**), and `.subito` and `(editorial)` do not combine.

A note takes one dynamic: in `c4@f@sfz` the `f` is printed and the `sfz` is not, and the
second warns (LYS4022) — LilyPond keeps the first as well. A hairpin beside a dynamic is
fine (`c4@p@cresc`).

### Hairpins (Crescendo/Decrescendo)

```
c4@p @cresc d e f |
g4@f @decresc a b c |
```

A hairpin runs to the next dynamic (or the next hairpin) on its staff, or to `@!cresc` /
`@!decresc` / `@!dim`. Written after the start on one note, the end makes a hairpin as long as
that note; the written order decides:

```
g1@cresc@!cresc | a1 |                 // grows under the whole note
c4@cresc d e@!cresc@decresc f@!decresc |   // e ends the first and opens the second
```

#### Niente (al niente / dal niente)

`@niente` is the silent dynamic. A hairpin whose thin end touches it gets a small circle at
its tip and the word is not printed:

```
c4@mf@decresc d e f | g1@niente |     // decrescendo al niente: fades to nothing
c4@cresc d e f@!cresc | g1 |          // ends ON f (to its right edge) — no dynamic needed
c4@niente@cresc d e f | g1@f |        // crescendo dal niente: grows from nothing
c4@p@decresc d e@niente@cresc f | g1@f |   // both on one note share one circle
```

Alone, `@niente` prints the word *niente* in italic. At a hairpin's thick end (a crescendo
ending on it, a decrescendo starting from it) it warns (LYS4029) and the wedge is drawn
plain. A note struck at it plays at velocity 43, as softly as pppp, so it is still heard; in MusicXML it is the wedge's
`niente="yes"` or the `<n/>` dynamic, and LilyPond writes the hairpin with `circled-tip`.

A hairpin stands on the staff's own side, as a level does: below, and above a staff with a
lyrics row directly under it. `.up` / `.down` sends it to the other side (`c4@cresc.up`,
`c4@decresc.down`), and the level that ends it, writing no side, goes with it. A hairpin
starting on a note whose level writes a side keeps the staff's own (`c4@ff.down@decresc`: the
`ff` below, the hairpin above), as LilyPond reads a note's hairpin before its level. The `.ly`
twin writes `\dynamicUp` on such a staff and `^` / `_` for a written side; MusicXML writes
the placement.

On a `condensedStaff`, where two parts have different dynamics at one moment (`@mf` over `@p`,
a crescendo against a diminuendo), the upper part's level and hairpin stand above the staff and
the lower part's below (LilyPond's `\dynamicUp` on the upper voice). What the parts share is
printed once, and a written side is kept.

## Ties and Slurs

### Ties

Connect notes of the same pitch with `~`:

```
c4~ | c4 d e f   // C tied across barline
```

### Slurs

Connect different pitches with `(` and `)`:

```
c4( d e f) |      // Slur over four notes
c4( d) e( f) |    // Two separate slurs
```

A slur mark written INSIDE a chord's brackets, after one of its pitches, binds the bow to
that note head instead of the whole chord — LilyPond's `<c e( g>`:

```
<c e( g>4 <d f) a>      // from the e's head to the f's head
<c( e g>4 <d f a>)      // from the c's head to the second chord
```

The bow then leaves the head's inner edge and stays close to it, as LilyPond draws it. The
mark goes after a pitch member (after a scale degree or a drum name it is reported); a mark
after `>` is the chord's own.

### Dashed and dotted slurs and ties

`@slur(dashed)` on the note where a slur BEGINS draws that slur dashed; `@tie(dashed)` on the
note whose tie it is draws that tie dashed. `dotted` is the other word:

```
c4@slur(dashed)( d e f) |          // an editor's slur, or one for the second verse only
c2@tie(dashed)~ c2 |               // a tie some verses sing through
c4@slur(dotted)( e) g2@tie(dotted)~ | g1 |
<c e g>2@tie(dashed)~ <c e g>2 |   // after a chord: all its ties
```

The curve is the solid one's, cut into dashes as LilyPond's `\slurDashed` / `\slurDotted` /
`\tieDashed` / `\tieDotted` cut it; one annotation is one curve. It sounds as the solid one
does. MusicXML writes `line-type="dashed"` (or `dotted`) on the starting `<slur>` / `<tied>`,
the LilyPond twin `\once \slurDashed` before the note.

The word is `dashed` or `dotted`, or `solid` for the plain curve (anything else: **LYS4074**). With no slur beginning on the
note (`@slur`) or no tie (`@tie`) — a rest, or one note inside a chord's brackets, among them —
the annotation would draw nothing, and is an error (**LYS4075**). A phrasing slur takes the
word on its own opening mark, `@phrasingSlur(dashed)` — see below.

### Phrasing Slurs

A phrasing slur — the long curve over a musical sentence, LilyPond's `\(` … `\)` — is a span,
written like the other spans with a start and a `@!` end:

```
c4@phrasingSlur d( e) f | g( a) b c@!phrasingSlur |
```

It is drawn over the ordinary slurs inside it, and clears them the way LilyPond's does (it
is the only curve that avoids a slur; a slur never avoids another slur). One phrasing slur is
open per voice at a time — a second `@phrasingSlur` before the first is closed is ignored and
warned about, and **the end is required**: an unclosed one draws nothing and is an error
(LYS4018). A note that ends one phrase and begins the next carries both marks,
`e@!phrasingSlur@phrasingSlur`, and closes before it opens. `@phrasingSlur.up` /
`@phrasingSlur.down` fixes its side (LilyPond's `^\(` / `_\(`); otherwise it takes a slur's
rule.

A dashed or dotted phrasing slur says the word a slur's line does, on its opening mark; the
closing `@!phrasingSlur` is unchanged, and a bare `@phrasingSlur` is solid:

```
c4@phrasingSlur(dashed) d( e) f | g( a) b c@!phrasingSlur |   // the slurs inside stay solid
c4@phrasingSlur(dotted) d e f@!phrasingSlur |
c4@phrasingSlur(dashed).up d e f@!phrasingSlur |              // a side goes after the word
```

The curve is the solid one's, cut as a dashed slur is, and both halves of one that crosses a
line break are dashed. MusicXML writes `line-type` on the phrasing slur's `<slur>` (number 2),
out and back in; the LilyPond twin writes `\once \phrasingSlurDashed` / `\once
\phrasingSlurDotted` before the note. Another word is **LYS4074**, and the curve is drawn
solid. Only a word written against the `(` is the line: `c4@phrasingSlur( d e)` and
`c4@phrasingSlur(d e)` are, as they always were, a phrasing slur and a slur that begin on the
same note.

### Across a section boundary

A slur, a phrasing slur, a tie or a hairpin that is still open when a section ends is carried
into the section the form plays **next**, and must end there:

```
part vc {
  section C { g4 a b c( || }
  section D { d4) e f g~ || }
  section E { g'1 | }   // the frame reset at E: g' is the tied G
}
form { C D E }
score { staff vc }
```

The carry follows the form, play by play and part by part, so the same section can be followed
by different sections in different places (`form { C D C E }` carries C's slur into D the
first time and into E the second). Every form a score plays is checked. A span that breaks the
rule is not drawn (a hairpin is cut at the end of its own section) and is reported (**LYS4023**):

- carried into the next section and not ended there — a span may cross one boundary, not run
  through a whole section (warning);
- a `)` or `@!phrasingSlur` at a section's start with nothing carried in from the section played
  before it (warning);
- carried into a section the part plays nothing in — its bars there are padding (warning);
- a slur, phrasing slur or hairpin carried over a repeat sign (`|:` `:|` `:|:`), into or out
  of a volta ending, or over a jump mark (segno, coda, D.S., D.C., fine) — what is played before
  that section differs from pass to pass, so this is **an error**. One edge of a repeat is an
  ordinary boundary: out of its **last ending** into the section after the repeat
  (`|: A [1. B] :| [2. C] D` — a crescendo in `C` may land on `D`'s dynamic), because `D`
  follows `C` every time `C` is played. An ending that also plays on an earlier pass
  (`[1,3. B] :| [2. C]`) goes back, and nothing is carried out of it.

A **tie** may cross all of those. It is carried to the first note of every section that is
*played* after the tied note's section — the way the MIDI plays the form: the body again at
each pass, that pass's ending, whatever follows the block — and each of those notes must repeat
the tied pitch (otherwise LYS4007, as for any tie):

```
part vn {
  section I { c''1~ || }
  section A { c''1 | e1~ || }
  section B { e''1 | }
}
form { I |: A [1. B] :| [2. B] }
score { staff vn }
```

Where the section played next is also the one printed next, the tie is an ordinary arc (I into
A, A into the first ending). Where it is not — back to the `|:`, into a later ending — the tied
note gets a hanging tie and the note the music arrives at a repeat tie, drawn as if
`@laissezVibrer` / `@repeatTie` were written there (once, however many ties arrive at it). The
MIDI sustains the note on each pass the tie is carried on and re-attacks it on the others;
MusicXML writes the tie's start on the tied note and its stop on every note it reaches; the
LilyPond twin writes `\repeatTie`. Jumps (D.S., D.C.) are followed too: a tie at the end of
the section before a jump text is carried to every section the route plays next — the segno's
(or the piece's first) on the replay, the one after the `coda` sign when the replay leaves at
`to coda` — exactly where the MIDI sustains it (see Navigation marks). A jump text written in a
section's music, or inside a `|: … :|` block, is drawn and not followed by any of them.

Everything else a section starts from still resets at the boundary (the relative frame, the note
value, the meter, the key, the clef, overrides), so a tie's target states its octave. A span
opened in the last section and never closed is still the ordinary unclosed slur (LYS4010) or
phrasing slur (LYS4018). Text spanners, ottavas, pedals and trill spanners are paired as before.

### Restating: `key!`, `time!`, `clef!`

A `time`, `key` or `clef` that changes nothing **draws nothing**, wherever it is written. At a
section's start — in its header or before its first note — "nothing" means what was in force
when the section before it ended: the meter, the key and the clef reset at a section boundary,
so a section that continues in what the section before it left has to say so again, and
neither that restatement nor the boundary's reset is engraved. A different value is drawn as
usual.

To draw one that changes nothing — a courtesy key at a new movement, a clef restated after a
long rest — write `!` right after the keyword: `key! ees major`, `time! 3/4`, `clef! bass`
(a space before the `!` is allowed). It is drawn whether or not it changes anything. The `!`
goes after the keyword because after the value it is the dashed barline: `key ees major !` is
a key followed by a dashed bar.

A section's header `tempo` has the same rule: one that states again the tempo already standing —
the same words, count, unit, swing and `bare` as the last tempo before it — draws nothing and
sends nothing. `tempo! "Più mosso" 4 = 108` draws it anyway. A tempo of words alone
(`tempo "a tempo"`) and a tempo in the music are always drawn.

Unlike the key and the meter, **a tempo is not reset at a section**: it holds until the next
tempo is stated. With `tempo 4 = 100` in B's header, `form { A B A }` plays the returning A at
100 as well, and prints nothing there. A section that should go back to a tempo states it in
its own header — `section A { tempo "Andante" 4 = 88 … }` — and is then at that tempo wherever
the form plays it.

```
time 4/4
part m { clef treble }
section A { m { c4 d e f | time 3/4 key ees major c2. | key ees major c2. | } }  // 2nd key: nothing
section B { m { time 3/4 key ees major c2. | } }   // nothing drawn at B
section C { m { key! ees major c2. | } }           // E♭ major drawn again, and 4/4 (the reset)
form { A B C }
score { staff m }
```

The key compares its tonic too: `key g major` after `key e minor` is drawn. The LilyPond twin
writes what the page draws: it omits the same restatements (LilyPond engraves every `\time` and
`\key`), and writes `clef!` with `\set Staff.forceClef = ##t`. The MusicXML export likewise
writes no `<attributes>` for a restatement and writes them again for `key!`, `time!` and
`clef!`. This is what lets the MusicXML
import and the editor's Split Sections cut a section wherever the music in force is not the
file's.

The MusicXML import reads it back the same way. A `<key>`, `<time>` or `<clef>` that changes
nothing is in the file on purpose (MusicXML prints what `<attributes>` states), so it comes
back as `key!`, `time!` or `clef!`, and a section opens on its bar. One on a bar that opens a
system (`<print new-system="yes">` or `new-page`) is the courtesy one a line's head prints —
a writer copying the printed page restates the clef and key on every line — and is dropped. In
a piece with no rehearsal mark, a section also opens at every change of key, time or clef;
where there are marks, the sections are the marks'.

## Barlines

| Syntax | Type | Where |
|--------|------|-------|
| `\|` | Single barline | music, chord row, lyric row, form |
| `\|\|` | Double barline | music, chord row, lyric row, form |
| `\|.` | Final barline | music, chord row, lyric row, form |
| `!` | Dashed barline | music |
| `\|:` | Repeat start | music, chord row, form — not a phrase (LYS1034) |
| `:\|` | Repeat end (`:\|*3`: three times) | music, chord row, form — not a phrase |
| `:\|:` | Back-to-back repeat (`:\|` then `\|:`) | music, chord row, form — not a phrase |

The three repeat barlines change the order the music plays in. They belong to the score,
whichever part writes them — see [Volta Repeats](#volta-repeats) and
[Repeats in the music](#repeats-in-the-music).

The final barline is written, never added: a piece whose last bar does not end with `|.`
ends on a single barline. One part writing it is enough — every staff draws it.

### Line and Page Breaks

| Syntax | Effect | Where |
|--------|--------|-------|
| `break` | Force a system break here | music, form, a `chords` track (at a bar line) |
| `noBreak` | Forbid a system break here | music, form, a `chords` track (at a bar line) |
| `pageBreak` | Force a page break here (and the system break with it) | music, form, a `chords` track (at a bar line) |
| `noPageBreak` | Forbid a page break here | music, form, a `chords` track (at a bar line) |

**A break is the score's.** One written in any part — the first or the fifth, shown by the
score being drawn or not — or in a `chords` track breaks every score of the piece at that bar
line: a full score, a part sheet, a lead sheet. Write it once. Where one place writes
`break` and another `noBreak` at the same bar line — or `pageBreak` against `noPageBreak` —
the break wins and **LYS4077** warns at the `noBreak`, naming both places. A score's own
`paper { breaksOnly }` and `--set measuresPerSystem=N` decide as before. The `.ly` twin writes
each word where it stands; the words of a part or chords track the score does not show go in a
silent `\new Devnull` stream beside the staves.

In a `chords` track the four words stand **at a bar line**: after the bar's chords,
`C | F break | G |`, or before the next bar's, `C | F | break G |` — both break after the F
bar, as in a part's music. Inside a bar, with chords on both sides (`C break F |`), is an error
(**LYS1069**): the break that splits a bar is a part's music's. A `lyrics` track takes none of
the four (the word would be a syllable).

At a bar line — `c4 d e f break | …` or `… | break g1` — the break ends the system with that
bar. **Inside a bar, with notes on both sides of it** — `c4 d break e f |` — the bar itself is
broken across the two systems, as LilyPond's `\break` does: the first half ends the system
with no bar line, the second half opens the next with no bar line and no bar number (the bar
number counts bars, so the next full bar is numbered as if nothing had happened), and every
part, chord row, lyrics row and empty `| |` gap of the score is cut at the same beat. The bar
stays whole — and the break falls to the next bar line — where some part holds a note, chord
or rest **sounding across** the break, or a beam, tuplet or percent repeat runs across it, or
the bar is unmetered (`time none`), or it is a second break in the same bar; LYS1037 names the
part and the reason. Tie the note across the break (`c2~ break c2`) or move the break to a beat
nothing crosses. The `.ly` twin writes `\break` where it stands either way, so a book carrying
LYS1037 breaks differently in LilyPond.

## Key Signature

```
key c major      // C major (no accidentals)
key g major      // G major (1 sharp)
key f major      // F major (1 flat)
key a minor      // A minor (no accidentals)
key d minor      // D minor (1 flat)
key none         // no key signature at all
```

`key none` is for music with no key: no signature is printed on any page, and every accidental
stands at its note. It differs from writing no `key` line on a page for a transposing
instrument: a file with no key is in C major, so `score clarinet pitch transposed { … }` prints
a B♭ clarinet's part with the two sharps of D major — under `key none` it prints none. The word
stands wherever a key does (the top of the file, a section's head, a part header for that part
alone, the music) and takes nothing after it.

## Clef

```
clef treble      // Treble clef (G clef)
clef bass        // Bass clef (F clef)
clef alto        // Alto clef (C clef, line 3)
clef tenor       // Tenor clef (C clef, line 4)
```

A part header's `clef` takes eleven names: those four, `treble_8` (a treble clef sounding an
octave lower — the guitar's and the tenor voice's), `treble^8` (an octave higher), `bass_8`,
the three other C clefs `soprano` (line 1), `mezzosoprano` (line 2) and `baritone` (line 5),
and `percussion`. A `clef` written in the music, and the clef word of a score's
`staff bass NAME`, take `treble` `bass` `alto` `tenor` `treble_8` only; the error names both
lists. `clef baritone` is the C clef on the top line — a baritone singer's part is
`instrument baritone` (which brings `treble_8`) or `clef bass`. LilyPond's `varbaritone`,
`subbass` and `french` are not clef names here.

## Drums

`clef percussion` makes a drum part. It writes drum names instead of pitches, draws no key
signature, and plays on the General MIDI drum channel (10). A kit is usually two voices,
hands up and feet down:

```
part kit { clef percussion }
section Groove {
  kit {
    voice { hh8 hh hh hh hh hh hho hhc | }
          { bd4 r8 bd sn4 bd | }
  }
}
form { ~Groove }
score { staff kit }
```

The names are LilyPond's drum pitches, each with a short and a long spelling: `bd`
(`bassdrum`), `sn` (`snare`), `ss` (side stick), `hh` (hi-hat), `hho` / `hhc` (open /
closed — they draw their ○ / + themselves), `hhp` (pedal hi-hat), `tomh tommh tomml toml tomfh
tomfl` (toms from high to low), `cymc` (crash), `cymr` (ride), `rb` (ride bell), `cyms`
(splash), `cb` (cowbell), `tamb` (tambourine), and the Latin set (bongos `boh` `bol`, congas
`cgh` `cgl`, timbales `timh` `timl`, `agh` `agl` `cab` `mar` `wbh` `wbl` `tri` …). The table
is `DrumNameRegistry`. Durations, rests, chords (`<bd hh>4`), `repeat` and marks work as on
notes. A drum name is a drum note in any part, which is why a phrase cannot take one as its
name (LYS1030).

A top-level `drummap` re-tables drums for the file — staff position (−9 to 9, 0 the middle
line), notehead (`x cross diamond triangle slash xcircle default`), MIDI key (0–127) and
mark (`open stopped staccato tenuto`):

```
drummap { hh: position 6 notehead x midi 44  sn: notehead slash }
```

It changes the drums there are and cannot add one; an entry it cannot use warns (LYS0024).
The LilyPond export keeps LilyPond's own drum table and warns that the map is not exported.

### Drum charts: `drums { }`

A groove is easier to write as the patterns a drummer thinks in — a hi-hat line, a backbeat,
a kick — than as two voices. `drums { … }` takes those LINES, each a phrase or a `{ … }`
block, and plays them together:

```
phrase hats { hh8 8 8 8 8 8 hho hh | }
phrase back { r4 sn r sn@accent | }
phrase kick { bd4 r8 bd bd4 r | }
phrase fill { r2 tuplet 3/2 { sn8 sn sn  tomh tomml tomfh } | }
part kit { clef percussion }
section A { kit { drums { hats back kick }  drums { { hh4 hh r2 | } fill kick } } }
form { ~A }
score { staff kit }
```

The page draws the chart in two voices, as drum music is read: the hands' hits on stems up,
merged into chords where lines meet, and the feet's (`bd`, `bda`, `hhp`) on stems down. Write
`up` or `down` before a line to put the whole line on that side (`drums { hats  down
{ … } }`). Each line keeps its own durations, so a triplet fill is just a line with a `tuplet`.
Hits no drummer can play at once — three for the hands, three for the feet, or the closed and
the open hi-hat together — warn (LYS4030). A level written in two lines (or two voices of a
drum staff) at one moment prints once when it is the same; two different levels warn (LYS4033),
one drummer playing one level. Notes written straight into the chart instead of
in a line are an error (LYS0040). A line holding something a drum part does not (a pitched
note, a nested tuplet) leaves the chart drawn a voice a line. MIDI plays every line; the
LilyPond and MusicXML exports write each line as a voice.

In a drum part (and inside a chart) the completion list offers the file's own phrases first,
then a set of **stock patterns**, each one bar of 4/4: `hats8` `hats16` `hats4` `hatsOpen`
`shuffle` (ride), `back` `halfTime` `ghost` `flam` (snare), `fourFloor` `kick8` `kickSync` (bass drum),
`fillToms` `fillTriplet`. Accepting one writes its name and adds its `phrase NAME { … }` above
the file's first part, so its notes are yours to read and change. A flam is written
`acciaccatura { sn16 } sn4`, a ghost note `sn16@parenthesize` — a drum note in parentheses is
struck softly (two fifths of the stroke it would have been); a pitched note in parentheses
plays as written.

### Drum charts as steps: `steps { }`

The same chart can be written the way a step sequencer shows it — a row a drum, a character a
step:

```
part kit { clef percussion }
phrase beat {
  steps {
    hh "x.x. x.x. x.x. x.o."
    sn ".... x... ..g. x..f"
    bd "x... ..x. x.x. ...."
  }
}
section A { kit { beat | % | steps { hh "xxx xxx xxx xxx" bd "x.. x.. x.. x.." } | } }
form { ~A }
score { staff kit }
```

| Step | Means |
|---|---|
| `.` | nothing |
| `x` | a hit |
| `X` | a hit with an accent (`@accent`) |
| `g` | a ghost note (`@parenthesize`, struck softly) |
| `o` | the open hi-hat (`hho`) — on the `hh` row; elsewhere it warns (LYS0049) and plays as `x` |
| `f` | a flam (`acciaccatura { sn16 } sn`) |

A run of steps between spaces is **one beat**, and the spaces are required — four groups of
four are the sixteenths of a 4/4 bar, read at a glance where sixteen characters in a row are
easy to miscount. How many steps a beat has says how finely it splits: 1 is the whole beat, 2
eighths, 4 sixteenths, 8 thirty-seconds, 3 an eighth triplet, 6 a sixteenth triplet. Beats
may differ within a row (`"x.x. x.x. xxx x..."`) and rows may think in different grids
(`bd "x. .x x. .."`). `|` inside the string parts the bars, and every row writes the same bars
of the same beats.

A beat is a quarter. Write the beat after `steps` when it is not: `steps 4. { … }` for 6/8 and
12/8 (a dotted beat splits into 1, 3 or 6 — eighths are 3, with no triplet), `steps 8 { … }`
for beats of an eighth (7/8 in any grouping, sixteenths in twos), `steps 2 { … }` for 2/2. The
beat is the chart's own and not the meter's, so a phrase reads the same wherever it is played.
A chart that does not fill its bar is measured as any music is, and the warning says it in beats
(`the steps chart has 3 beats of a quarter, and this bar holds 4`); a chart counting quarters in
6/8 or 12/8, where three quarters may fill the bar, warns that the meter's beat is a dotted
quarter (LYS2024).

A hit lasts to the next hit of its beat or to the beat's end — drums do not ring on, so this
is only how the page writes it — and the steps before a beat's first hit are a rest. A beat
whose hits all sit on a coarser grid is written on it (`x..x..` is two eighths). Empty beats
are rests; an empty bar is one rest, and an empty half of a four-beat bar a half rest.

The chart is the `drums { }` chart of those lines, so it is drawn, played and exported exactly
as that chart is — hands up, feet down, hits merged into chords. What cannot be read is LYS0048,
and the message names the row, the bar, the beat and the step: `'y' is not a step (step 3 of
beat 1 of bar 2 in the hh row)`, `beat 2 of bar 1 in the sn row has 5 steps`, `the bd row has
2 bars and the hh row 1 bar`. Anything finer than steps (a nested tuplet, a hit held across a
beat) is written in a `drums { }` line.

The editor rewrites a chart either way (Ctrl+. on it): **Convert to Drum Steps** writes a
`drums { }` chart — phrase lines too — as rows, one row a drum in the order the drums first
appear, each beat split as finely as its hits need (one grid for the whole chart when one fits,
so the rows line up), the beat the meter's where the chart stands (`steps 4.` in 6/8). The hits
keep their drums, times and strengths; their lengths become steps' (to the next hit of the
beat). It is offered only where steps can write the chart: no `up`/`down` line, no mark but an
accent or a ghost, no hit off every grid. **Convert to Drum Lines** writes a steps chart as the
`drums { }` lines it stands for, note for note.

## Time Signature

```
time 4/4         // Common time
time 3/4         // Waltz time
time 6/8         // Compound duple
time 2/2         // Cut time
time 3+2+2/8     // Additive: prints 3+2+2 over 8, beams the eighths 3+2+2
time 7/8 (2+2+3) // Prints 7/8, beams the eighths 2+2+3
```

A meter's eighths are beamed by its beats. LilyPond's table groups 4/8, 5/8 (3+2) and 8/8
(3+3+2) and leaves 7/8 ungrouped, so its eighths stay unbeamed. To group them, write the
grouping: an **additive numerator** (`time 3+2+2/8`) prints the sum and groups by its terms;
a **grouping after the meter** (`time 7/8 (2+2+3)`) prints the plain signature and groups as
written. The terms add up to the numerator (LYS0041 otherwise). A `time` that only regroups the
meter in force — `time 7/8 (3+2+2)` after a `7/8 (2+2+3)`, or a plain `time 7/8` after one —
prints no signature and regroups the beams from there; a section that writes no `time` returns to
the file's grouping.

## Tempo

```
tempo 120             // Quarter = 120 BPM
tempo "Allegro" 4 = 120  // With text marking
tempo 120 swing       // + swing/shuffle feel equation beside the mark
tempo 120 swing 16    // sixteenth-note swing (double-beamed)
tempo swing           // the swing equation alone, no metronome mark
tempo "Tempo I" 4 = 92 bare  // played at 92, printed as the words alone
```

A last word `bare` plays the count and does not print it: the page shows the words with no
metronome equation and no parentheses, and the MIDI changes speed. It is the word a tuplet
takes for "no number, no bracket" (`tuplet 3/2 bare { … }`), and it works wherever a tempo
does — the top level, a section header, the music. It needs words and a count (`tempo 4 = 92
bare` would print nothing, `tempo "Tempo I" bare` has nothing to hide: LYS0044, a warning).
`tempo "Tempo I"` without a count stays what it was: words that leave the speed alone.

Adding `swing` (or `shuffle`) after the tempo draws the swing equation — two beamed
straight notes = a quarter and an eighth under a triplet `3` bracket, LilyPond's own
`\rhythm { 8[ 8] } = \rhythm { \tuplet 3/2 { 4 8 } }` — to the right of the metronome
mark (or of the marking, or alone when neither is written), the way shuffle charts are
headed. A trailing number picks the note value that swings: `swing` (= `swing 8`) for
eighths, `swing 16` for sixteenths (`16[ 16] = \tuplet 3/2 { 8 16 }`); any other number
is reported (LYS0034). The words are contextual, not reserved, so `swing` / `shuffle`
stay usable as your own names.

## Metadata

```
title "Sonata in C"
subtitle "K. 545"
composer "W.A. Mozart"
poet "Anonymous"
arranger "Arr. J. Smith"
copyright "© 2026 J. Smith"
```

The words are LilyPond's `\header` fields of the same names, and the page draws them
where LilyPond's title block does: the title centred; the subtitle centred on the line below
it, bold and a little smaller; the poet at the left end and the composer at the right end of
the next line, at text size; the arranger at the right end of the line under the composer, at
the same size (the left of that line is LilyPond's meter, which Lily# does not have). Each is
optional.

The **copyright** line is LilyPond's `\header copyright`, and it stands where LilyPond's page
footer puts it: centred at the **foot of the first page only**, at text size, its lowest ink
on the bottom margin. It takes its room from the page as a footer does — the systems of the
first page keep clear of it — and a later page has none. It is the MusicXML's `<rights>` and
the copyright notice of a .mid. LilyPond's other header fields — dedication, instrument, opus,
piece, subsubtitle, meter, tagline — have no header line in Lily# (docs/ROADMAP.md).

Each of the six may instead be written as **Markdown**, for a second line or a word in italic:
a fence whose opening line says the line's word after `md`.

````
title "Morning Song"

```md title
Morning Song\
*for two flutes*
```

```md composer
A. Composer\
1902–1971
```

```md copyright
Copyright 2026 **Somebody**
```
````

The fence is drawn where and as its line is — the title centred, at the title's size and bold;
the composer at the right margin; and so on — with what the Markdown adds: `*italic*`,
`**bold**` (a bold line stays bold), and lines ended by hand (`\` or two spaces at a line's end,
or a blank line). Each line is aligned as the place is, the lines a baseline-skip at that size
apart, and the header grows (or, for the copyright, the footer) and the music moves to make
room. With both written, as the title above, the page draws the fence and the plain string is
what MusicXML takes; a fence alone gives MusicXML and the .mid its words without the
formatting, the lines joined by a space. Inside `score { }` such a fence is that score's own
line and replaces the file's — its string and its fence. The opening line takes nothing more
(no `box`, `center`, margins, `start` or `end`), one fence a line (LYS4057); a heading, list, quote, code
block or image in it is warned (LYS4058) and drawn as plain lines.

### A text for the page

A paragraph for the page — a performance note, a dedication, practice instructions — is written
as Markdown between a line ```` ```md ```` and a line ```` ``` ````, at the top level:

````
title "Morning Song"

```md start
Keep the tempo **slow**; the left hand never rises above *piano*.
```

```md end xMargin 30mm box
Practise the right hand alone first.
```
````

With `start` on the opening line — or with no place word, which is the same — the text is
printed under the title, above the first system; with `end`, its counterpart,
under the last system — of the last page, however many pages the score has; a text the last
page has no room for takes a page of its own after it. It runs from the page's left margin
to its right one — the edges of the poet's and the composer's lines — unless the opening
line writes an `xMargin` (below). Nothing between the two fence lines is
Lily#. Inside `score { }` a fence is that score's own text and replaces the file's for the
same place.

A fence may stand at the top level (anywhere among the declarations — its place on the page is
said by `start` or `end`, not by where it is written; one place word a fence, LYS4057) or
directly inside `score { }`. Two fences for one
place print one under the other, in written order, and each has its own shape (below):

````
```md start box
# Performance note
Sing the consonants early.
```
```md start center
*for my choir*
```
````

is a boxed note with a centred dedication under it, both under the title. Two fences that
write no shape word are simply one text, the second its next paragraph (`xMargin 0` alone is
no shape word: it is what writing none is).

In a Markdown document, a Lily# example that itself holds a page text is fenced with FOUR
backticks, so that the three inside do not end it:

`````
````lys
title "Morning Song"
```md
Keep it slow.
```
part m { clef treble }
section A { m { c'1 | } }
score { staff m }
````
`````

What a page text draws:

| Markdown | On the page |
|---|---|
| paragraphs, `**bold**`, `*italic*`, a line ended by hand | as written, the lines broken to the text's width |
| `# Heading` | bold at the subtitle's size, a line of white above it |
| `## Heading` (deeper levels are drawn the same) | bold, one size smaller |
| `- item` | a bullet list: the bullet hangs before the item, and a long item's later lines stand under its words |
| `1. item` | a numbered list, counting on from the first item's number |
| a list indented under an item | a nested list, indented again (its bullet is a dash) |
| a blank line between items | the items stand a paragraph apart; with none they follow line by line |

````
```md
# Before you play

Keep it slow.

- Tune to the piano.
- The repeat is played both times:
  - first time *mf*
  - second time *p*

1. The right hand alone.
2. Both hands.
```
````

A table, a code block, a block quote, a rule, an image and HTML are read and not drawn yet,
and Lily# says so where they are written (LYS4058). A link's words are printed; the address is
not.

The opening line may go on to say how the text is set, in any order, each word once:

| Word | The text |
|---|---|
| `xMargin 20mm` | has that much white at its left and right, measured from the page's margins, inside the line width: it is set narrower and begins further right. With no `xMargin` (or `xMargin 0`) a text, with a frame or without, runs from margin to margin; `xMargin 15mm` sets it on the staff of a first system with the default indent |
| `xMargin 20mm 10mm` | the same, 20 mm at the left and 10 mm at the right |
| `yMargin 2` | has that much white above and below it — two staff spaces here. With no `yMargin` a text keeps 1; `yMargin 0` is LilyPond's own tight spacing |
| `yMargin 3 1` | the same, 3 above and 1 below |
| `center` | has each line centred in its width — between the page's margins, with no `xMargin` (the default is ragged right from the left edge); a heading is centred too, a list keeps its shape at the left edge |
| `box` | has a thin ruled frame around it, and stands in the frame's middle; the white above and below is outside the frame. The frame stands on the side margins' edges: with no `xMargin` from the page's left margin to its right one, as a text with no frame runs, so a boxed note and a plain paragraph share their edges |

A length is written as in `paper { }`: `20mm`, `2cm`, `0.5in`, or a bare number of staff
spaces. The text under the title and the `end` text each have their own words. The white above
and below counts as part of the text's height: under the title it moves the text and the music
by that much, and after the last system — where the page already keeps 12 staff spaces to the
text — it shows only once it is larger than what is there. A negative length, a word written
twice, a margin with no length, an `xMargin` that leaves the text less than about 18 mm
(10 staff spaces) or a `yMargin` over 50 staff spaces (about 88 mm) are errors (LYS4057).

## Text Fonts

The whole document in one face — that is the two generic families, bound together:

```
fonts {
  serif "Georgia"
  sans  "Georgia"
  embedded          // also subset-embed it in the PDF
}
```

⚠️ **`fonts` is plural, and takes a BLOCK.** There is no `font` keyword and no one-line
form; a bare value (`fonts "Georgia"`) is an error that quotes your face name back inside
the block to write instead. Completing `fonts` in the editor inserts the block pre-filled
with the faces already in use, so accepting it changes nothing until you edit a face.

Or a face per kind of text:

```
fonts {
  serif     "Georgia"                       // everything serif, unless overridden below
  sans      "Verdana"                       // chord symbols are the engine's one sans

  lyrics    "Charis SIL" "Noto Serif CJK JP"  // a fallback chain, most preferred first
  title     "Cormorant" size 3.8 bold       // a face, an absolute em, a weight
  chord     as sans                         // point a role at a bundled family
  marks     "Georgia"                       // a whole group at once
  tempo     "Playfair Display" italic       // ...and one member of it, overriding the group
  mark      step +1                         // one LilyPond font-size step larger
  numbers   step -1                         // the whole group one step smaller

  embedded
}
```

**The music font** — the glyphs rather than the text — is the `music` entry:

```
fonts {
  music "Bravura"                 // Emmentaler (LilyPond's own) when not written
  music "Petaluma" "Bravura"      // a per-glyph fallback chain, most preferred first
}
```

Bundled: Emmentaler, Bravura, Petaluma, Leland (the last three are SMuFL fonts; the
name is compared without regard to case). Another SMuFL font is found by its name — a score
never names a file — in, in order: the folders of the VS Code setting `lilysharp.fonts.folders`, the
folders of the environment variable `LILYSHARP_FONT_PATH` (separated by `;` on Windows, `:`
elsewhere; read by `lysc` too), where the SMuFL specification says its metadata lives, and
the system font folders. In a folder the font's `<name>_metadata.json` and `.otf` stand
directly or in a subfolder of its name. `music` takes quoted names only — a glyph's size
is its grob's (`layout { NoteHead.scale 1.2 }`), so `step`, `size`, `as` and a style on it
are errors. A name found nowhere **warns** (LYS8019, naming every place looked) and the
next name, or Emmentaler, is used. Each glyph comes from the first named font that has
it; one that none has (Leland lacks the figured-bass digits, for one) is drawn in
Emmentaler and the render warns once per glyph. The first font's own line thicknesses
(staff line, stem, ledger line, beam, bar lines) are used where `layout { }` and `--set` say
nothing; whatever they say wins. `lysc svg --set music=Bravura` lays a name over the
file's. The LilyPond twin stays in Emmentaler (LilyPond 2.26 reads no SMuFL font) and warns.

A **chord symbol** follows the music font too: its ♭ ♯ △ ° ø + are the font's own
chord-symbol glyphs where it has them, and under Petaluma its letters are set in Petaluma
Script, the handwritten face bundled beside it — unless `chord` (or `chords`, or the `sans`
family) names a face, or `chord as serif` / `as sans` says which family to follow.

An entry is a **key followed by attributes**, in any order, and it ends where the next key
begins — there is no separator. The attributes:

| Attribute | Meaning |
|---|---|
| `"Face"` … | the face, or a fallback chain when several |
| `as serif` / `as sans` | follow a generic family instead of naming a face |
| `step ±n` | size relative to the role's default, in LilyPond `font-size` steps (six steps double); the twin writes it as `\override Grob.font-size = #n` |
| `size n` | an absolute em in staff spaces (0.5..20) — not reproduced by the LilyPond twin, so prefer `step` |
| `bold` `italic` `regular` | weight and slant; `bold italic` combine, `regular` clears, the last word decides |

A written style **replaces** the engraving's own: `text bold` sets a text script bold and
upright, `tempo italic` sets the marking italic, not bold-italic. One entry takes `step` or
`size`, not both.

⚠️ **`chord serif` — a bare family word after a key — is refused**:
a bare word after a key is the next key, so that line opens an empty `serif` entry. Write
`chord as serif`. A generic family (`serif`, `sans`) takes quoted faces only; a size
or a style on it is an error.

**Size and style reach these roles**: `title subtitle composer poet instrument stanza chord
diagram tempo mark pedal navigation text dynamics partCombineText barNumbers tuplet volta ottava
bend tabTechnique clefOctave tab time` — every role, and for each one the drawing and the
reserved space read the plan together (the `lyrics` group reaches the syllables themselves,
which have no role of their own). `finger` and `figuredBass` are Emmentaler digit
runs: a `step` moves the glyph's font-size (its design, em and box together), and a style has
nothing to act on and **warns** (LYS8018). `tab step` moves the fret digit and everything
measured from it — its column, the bite out of the string line, the stem's near end, a tie's
clearance — and not the string spacing (as LilyPond's `TabNoteHead.font-size` leaves
`staff-space` alone). `time` is the compound numerator's `+` alone — the signature's digits
are Emmentaler glyphs — and its step widens the column the signature is booked at. A group
warns only when none of its roles follows.

**The narrower spelling wins**, in either source order and for each attribute on its own:
`role` beats `group` beats `serif`/`sans` beats the bundled face (size and style have no
family layer). So the `marks`/`tempo` pair above needs no special case, and `lyrics step -1`
with `stanza bold` gives small syllables under a small bold stanza number.

The keys, by group. A key is spelled as the source writes what it styles (`@chord` →
`chord`, `time 6/8` → `time`, a `tab` staff → `tab`); a key with no single source word names
the family (`pedal`, `navigation`, `dynamics`, `tabTechnique`) or the printed text (`stanza`,
`volta`, `clefOctave`).

| Group | Roles it covers |
|---|---|
| `header` | `title` `subtitle` `composer` `poet` `instrument` |
| `lyrics` | the syllables (no key of their own) and `stanza` |
| `chords` | `chord` `diagram` `figuredBass` |
| `marks` | `tempo` `mark` `pedal` `navigation` `text` `dynamics` `partCombineText` |
| `numbers` | `barNumbers` `finger` `tuplet` `volta` `ottava` `bend` `tabTechnique` |
| `notation` | `clefOctave` `time` `tab` |

**`diagram` sizes the whole chord diagram**, not only its "5fr" label. `fonts { diagram step +3 }`
draws the grid, the dots and the o/x marks about 1.4× larger, and `step +6` draws them twice
as large. With no entry, the diagram is LilyPond's default size: one staff space between
strings and between frets. Chord diagrams stand side by side over their notes. When a bar is
too narrow for its diagrams, the bar gets wider instead of the diagrams stacking (LilyPond's
`\textLengthOn`, which the `.ly` export writes on each diagram).

⚠️ **`notation` is not reached by a `serif`/`sans` binding.** The
octave digit under a `treble_8` clef, a compound time signature's `+`, and tab fret numbers are
notation that happens to be drawn as text — restyling them changes the notation rather
than the words — so they follow a face only when you name `notation` or the role itself.
A size or a style has no family layer, so for those the named entry is the only door:
`notation step +1` or `tab bold` is always deliberate.

**A named face is measured, not only drawn** (since 2026-08-18). The layout reserves space
with the same file the string is drawn in, so a title in a wide face gets a wide box.
Before this the reservation always used the bundled face, and on ordinary strings the drawn
width ran −2.05 to +3.61 staff spaces from the reserved one.

⚠️ **So a score that names a face lays out differently on a machine that does not have it**
— there the reservation falls back to the bundled face. LilyPond has the same exposure for
the same reason (its `font-name` goes to fontconfig), and it is why a missing face warns
rather than passing quietly. A score that names nothing is unaffected: the bundled faces
ship with the engine.

⚠️ **`embedded` does one thing**: it subsets the named faces into an exported PDF. It does
not change how anything is measured or drawn.

Unknown keys are an error (a binding that reaches nothing looks exactly like one that
works), a key bound twice in one block is a warning and the last wins, and `mono` is not a
key because no text in this engine is monospace.

A face this machine does not have is a **warning**, with or without `embedded` — whether a
font is installed is a property of the machine and not of the source, so a score that is
right on your box must not fail to compile on a runner that has no fonts.

**A named block is per-score.** `fonts NAME { … }` at the top level declares a reusable
block that binds nothing by itself; a score references it as `fonts NAME`, or overrides
part of it with `fonts NAME { lyrics "…" }`:

```
fonts house { serif "Georgia"  lyrics "Charis SIL" }

score  { fonts house  staff melody }
score parts { fonts house { lyrics "Noto Serif CJK JP" }  staff melody }
```

The reference **replaces** the file's unnamed default for that score, and the override
block reads as if its entries were written at the end of the named block — the same key
written again wins, with no duplicate warning across the two blocks. ⚠️ **The
narrower-spelling rule keeps winning whichever block a binding came from**: a house
block's `stanza` (a role) beats a score's `lyrics` (its group) — deliberately, so a
house style's role choices survive a score swapping the broad base. Override a role with
the same or a narrower key. An unknown reference name is an error naming the declared
blocks; a named block no score references is a warning; a second reference in one score
warns and the last wins.

## Paper

The page's dimensions — paper size, margins, indents, and the vertical spacing specs.
One block per file. Every default equals LilyPond's a4 default, so an absent block, an
empty one, and one that states the defaults all lay out identically:

```
paper {
  paperWidth 210mm
  paperHeight 297mm            // 0 = one content-driven page
  leftMargin 15mm  rightMargin 15mm
  topMargin 10mm  bottomMargin 10mm
  indent 15mm  shortIndent 0
  raggedRight                  // bare flag: lines keep their ideal width
  raggedBottom                 // bare flag: every page keeps its natural system spacing
                               // (default: only the last page does, as in LilyPond)
  breaksOnly                   // bare flag: break lines and pages only at break / pageBreak
  spacingIncrement 1.2         // horizontal note-spacing unit
  shortestDurationSpace 2      // the shortest note's space, in spacing increments
  staffSpace 1.757299mm        // the staff's size: the distance between two staff lines
  systemsPerPage 4             // exactly 4 systems on every page (or min/maxSystemsPerPage)
  measuresPerSystem 4          // exactly 4 bars on every system
  systemSystemSpacing { basicDistance 12  minimumDistance 8  padding 1  stretchability 60 }
  staffStaffSpacing   { basicDistance 9 }
}
```

**A bare number is staff spaces** — the unit everything else in this language is measured
in. A physical unit is a word **glued** to its number, one quantity: `210mm`, `29.7cm`,
`8.5in` (LilyPond spells the same thing `210\mm`). A spaced `210 mm` is an error naming
the glued spelling, and so is a unit in another case (`210MM` → "write 'mm'"). The conversion is the one the engine's defaults were computed with
(1 staff space = 5 TeX points), rounded the same way — so writing a default out **is**
the default, byte for byte.

**A whole page by name**: `size b5` sets the width, the height **and** the four
margins, scaled the way LilyPond's `set-paper-size` scales them — each margin default by
the size's ratio to a4, rounded to whole millimetres, so `size a4` is the identity and
`size b5` gives 13mm sides and 8mm top/bottom. The name is **bare** and lowercase, like
every closed vocabulary's values (`clef treble`, `tuning guitar`) — `size A4` is refused
with "write 'a4'"; quote only a name that carries a
space (`size "ansi a"`) — the lyric syllable's rule. The names are LilyPond's paper
table — `a0`…`a10`, `b0`…`b10`, `c0`…`c10`, `letter`, `legal`, `tabloid`, `ledger`, and
the rest — plus **`jisb5`** (182 × 257 mm), which is Lily#-own: ISO `b5` (176 × 250) is
not the Japanese B5, and Japanese sheet music commonly uses JIS B5. `size` reads at its
position like every other key — write it first, then refine
(`size b5  topMargin 12mm`).

The spacing blocks, each taking `basicDistance` / `minimumDistance` / `padding` /
`stretchability` lines (`stretchability` is unitless):

| Key | The pair it spaces |
|---|---|
| `systemSystemSpacing` | two consecutive systems |
| `scoreSystemSpacing` | a score boundary, then the next system |
| `markupSystemSpacing` | a title/markup, then the next system |
| `scoreMarkupSpacing` | a system, then the next title/markup |
| `markupMarkupSpacing` | consecutive titles/markups |
| `topSystemSpacing` | the page top and the first system |
| `lastBottomSpacing` | the last element and the page bottom |
| `staffStaffSpacing` | two staves of a group |
| `staffGroupStaffSpacing` | a group's staff and the next group's |
| `defaultStaffStaffSpacing` | ungrouped staves |
| `nonStaffRelatedStaffSpacing` | a lyrics/chord row and its own staff |
| `nonStaffUnrelatedStaffSpacing` | a lyrics/chord row and an unrelated staff |
| `nonStaffNonStaffSpacing` | two lyrics/chord rows |

⚠️ **The staff-spacing family lives here, not in `override`**, although LilyPond keeps it
on grobs (`StaffGrouper.staff-staff-spacing`): these quantities are applied score-wide in
one pass, and `paper { }` is the spelling whose meaning is score-wide — an override would
parse a scope (`once`, staff tags) and then silently not apply it.

**The staff's size, the page counts and the shortest note's space** (in the language since
2026-10-05; `lysc --set` takes the same keys):

- `staffSpace 1.5mm` — the distance between two staff lines on the paper (LilyPond's
  `set-global-staff-size`; the default 20pt staff is `1.757299mm`, `#(set-global-staff-size 17)`
  is `1.493704mm`). The page keeps its millimetres — the paper, the margins, the indents and
  every length written in mm / cm / in — so a smaller staff puts more music on the page, and
  the SVG, PNG and PDF keep the paper's size with the staff smaller on it. It needs its unit
  (a bare number would be staff spaces, the unit it sets) and applies to the whole block
  wherever it is written. Lengths written as bare numbers are staff spaces and scale with it.
- `systemsPerPage 4` — exactly 4 systems on every page: the lines are re-broken so the pages
  fill, as LilyPond's `systems-per-page` does. `minSystemsPerPage` / `maxSystemsPerPage` are a
  floor (not binding the last page) and a cap. One block may not write `systemsPerPage` beside
  either of the others; a later block (a score's, a `--set`) writing one clears the other.
  More systems than a page can hold are pressed together on it, with a warning.
- `measuresPerSystem 4` — exactly 4 bars on every system (the lead-sheet layout); written
  `break` / `pageBreak` give way, and a pickup counts as a bar. Lily#-own (LilyPond's spelling
  is a `\break` every N bars). Bars that cannot fit run past the margin, with a warning.
- `shortestDurationSpace 2` — the space the score's shortest note gets, in spacing increments
  (LilyPond's `SpacingSpanner.shortest-duration-space`); no unit.

There is deliberately **no algorithm switch** (line/page-breaking strategy is engine
tuning, not a dimension of the picture).

Unknown keys are an error, a key set twice in one block is a warning and the last wins,
and a second unnamed `paper { }` block warns like every repeated global setting.

**A named block is per-score**, the same shape as a named fonts block: declare
`paper wide { paperWidth 250mm }` at the top level, reference it as `paper wide` inside
a score, or override part of it there (`paper wide { topMargin 12mm }`). The reference
replaces the file's unnamed default for that score; a spacing block's unwritten lines
keep the named block's values. One file can then carry a wide conductor page and
default part pages.

## Mix

How loud each line sounds and where it stands between the speakers — the preview's sound and
the exported WAV, MP3 and MP4's, written in the file. The printed page does not read it.

```
part melody { clef treble }
part bass   { clef bass }
chords harmony { section A { C | } }
section A { melody { c'1 | }  bass { c1 | } }
form { ~A }

mix stage {
  melody          volume -3dB  pan 20L
  bass            volume +2dB
  chords harmony  volume -6dB
  voice melody    volume +1.5dB
  audio           volume -4dB
  score           volume -2dB  pan 10R
}

score { mix stage  chords harmony  staff melody  staff bass }
```

Every mix has a name, and a score sounds with the one it names among its items (`mix stage`).

A **row** is a line and its settings.

| Line | What sounds on it |
|------|-------------------|
| `melody` | The part's instrument (the unnamed part is `part`) |
| `chords harmony` | The chord track's sound (`chords` alone: the unnamed track) |
| `voice melody` | The voice that sings the part (`voice` alone: the unnamed part's) |
| `audio` | The recording beside the file (the mixer's AUDIO group) |
| `score` | The score's sound as a whole — its instruments and voices, everything but the recording (the mixer's SCORE group), on top of each line's own row |

| Setting | Value |
|---------|-------|
| `volume` | The fader, in dB over the written level: `0dB` changes nothing, `-6dB` is half, `+6dB` (the top) twice, `-60dB` (the bottom) is silence. Tenths are kept (`-2.5dB`). |
| `pan` | The place between the speakers: `1L`–`100L` toward the left, `1R`–`100R` toward the right (`100` is that speaker alone), `C` the middle. |
| `off` | The line does not sound. A word with no value; the line's `volume` and `pan` are kept for when it is turned on again. |
| `on` | The line sounds — also a part the score does not sound (one that is not among its staves), a voice it does not sing, and the instrument of a part it only sings. |

`on` and `off` are a part's, a chord track's and a voice's (not the recording's or the score's).
A line with neither is as the score has it: its own parts sound, the file's other parts do not.

```
part melody { clef treble }
part bass   { clef bass }
part guide  { clef treble }
section A { melody { c'1 | }  bass { c1 | }  guide { e'1 | } }
form { ~A }

mix practice {
  melody  volume -3dB
  bass    off             // muted, with its level kept
  guide   on              // sounds, though the score has no staff for it
}

score { mix practice  staff melody  staff bass }
```

The unit is glued to its number, as a paper length's is (`-3dB`, `20L`). A setting not written
leaves the line as it is. Rows are cut by their words, not by lines — a word that is no setting
opens the next row — so the whole mix may stand on one line: `mix stage { melody volume -3dB  bass pan 20R }`.

**A mix is per-score: each score names its own**, as it names a `paper` or a `layout`:

```
part melody { clef treble }
part bass   { clef bass }
section A { melody { c'1 | }  bass { c1 | } }
form { ~A }

mix stage    { melody volume -3dB  bass volume -4dB }
mix quiet    { melody volume -6dB }               // no score names it: fine

score        { staff melody  staff bass }                    // names no mix: sounds as written
score live   { mix stage  staff melody  staff bass }         // sounds with stage
score lesson { mix stage { bass volume +6dB }  staff bass }  // stage, its bass louder here
```

A score that names no mix sounds as written — every line at `0dB`, in the middle. A block
after the name lays its rows over that mix for the score alone: it changes the settings it
writes and leaves the others. A block with no name — `mix { … }` at the top level or in a
score — is an error (LYS9211): there is no mix of the file's own. A mix no score names is
fine; the preview's list and `lysc wav --mix NAME` can choose it. A mix is
shared by the file's scores: a row whose part a score does not play is nothing there, and a
row naming no line of the file is an error.

While a score sounds with a mix, the preview's mixer writes these rows — a fader is its
line's `volume`, the slider beside it its `pan`, the line's own button its `on` or `off` — and its list tries any other of the file's
mixes on the score shown. While it sounds with none, the faders are the listener's own until
**Save** writes them as a mix of a new name (`mix1`) and names it in the score. The SCORE group's
fader and knob are the `score` row; the Master fader and knob are the listener's own, written in no mix.
A `.mid` file does not read the mix; `lysc wav` applies it where a Node.js is found (it then plays through the editor's renderer), and `lysc wav --mix NAME` hears the mix of that name in place of the score's own.

`mix` is not a reserved word: a part may be named `mix` (`staff mix` renders it), and a
singer's setting is still spelled `mix.NAME`.

## Grace Notes

```
grace { d16 e } f4          // Grace notes before F
acciaccatura { a16 } b4     // Slashed grace (takes no time)
appoggiatura { c8 } d4 |    // Unslashed grace
c2 afterGrace { d16 e } f2 | // Grace notes AFTER the c, ending it
```

**`afterGrace { … }` is written after its main note** (LilyPond's `\afterGrace c2 { d16 e }`
puts the note inside). The run stands at 3/4 of the main note — LilyPond's
`afterGraceFraction` — so mid-bar it reads as the next note's grace and at the end of a bar
it sits before the bar line; in the MIDI the run sounds at the end of the main note, which
gives up the time. The main note is the note, chord or rest written just before (a tie or
slur mark between them is fine: `g1~ afterGrace { a16 b } | g4`, and the tie reaches past
the run); written anywhere else, the run is not engraved (LYS4020).

**A grace body is parsed as a full music block, and engraved almost as fully.** Its notes,
chords, rests and dots are drawn at the grace size, with what is written on them (below). What
is still not drawn, Lily# says so at what was written (LYS4020):

```
grace { <d@breath f>16 } c4   // a breathing sign on a chord member is not drawn   (LYS4020)
```

**Two annotations ARE carried, and the line between them and the rest is whether they want a
column of their own on the page:**

* `grace { d16@mark("A") } c4` — the rehearsal mark. It is not the note's mark: its grob
  belongs to the bar (LilyPond consists `Mark_engraver` in the `Score` context), so a grace
  note never had to carry it.
* `grace { a,16\2 } b,8` — the string number. It is not drawn at all; it is what the tab's
  fret resolver reads, so a grace note on a `tab` staff takes the string you asked for.

A grace body with at least one bare note keeps its grace; only the parts of the body that are
not bare notes go missing.

**A slur IS drawn wherever it is written in grace time**, as in LilyPond: inside the body
(`grace { d16( e16) } c4`), from a grace note to the main note (`grace { d16( } c4)`), or from
a main note into the body (`b4( grace { d16) } c4`). One that starts in the body bends down,
unless the voice fixes the side (`voice { … } { … }`).

**A tie IS drawn in grace time too**: it ties a grace note to the very next note — the next
grace note (`grace { d16~ d16 } c4`) or the main note (`grace { g16~ } g4`) — at the grace
notes' size, as LilyPond draws it.

**So is a stem-side script** — `@staccato`, `@staccatissimo`, `@accent`, `@marcato`, `@tenuto`,
`@portato` on a grace note is drawn small, on the grace note (`grace { d16@staccato } c4`),
and so are a fermata and an ornament (`@trill`, `@prall`, `@mordent`, `@turn`, …) above it,
and a bowing mark (`@upBow`, `@downBow` — a guitarist's up- and down-stroke are these two signs too; there is no `@upStroke` / `@downStroke`), `@flageolet` / `@harmonic`, `@stopped` and `@snapPizz`.
A dynamic there is drawn too, at full size (`grace { d16@f } c4`), and a text
(`@text("dolce")`), and a fingering (`grace { d16@finger(2) } c4`, small, as LilyPond
sets it), and a hairpin that starts there (`grace { d16@cresc } c4 e4@f` — the wedge opens at
the grace note), and an arpeggio on a grace chord (`grace { <d f a>16@arpeggio } e4`, full size,
the grace chord moving right to make room, as in LilyPond; `@arpeggio(bracket)` too), and a
glissando from a grace note (`grace { d16@glissando } a4`). A glissando INTO a grace note ends
there, as in LilyPond: `c4@glissando grace { g16 } a4` slides from the c to the grace g. A text
spanner can start or end on a grace note too (`grace { d16@rit } e4 f g@!rit`,
`c4@rit e grace { f16@!rit } g`), and so can a pedal bracket (`grace { d16@sustain } e4 f
g@!sustain`, `c4@sustain e grace { f16@!sustain } g`; `@sostenuto`, `@unaCorda` too) — it starts
or stops at the grace note, and the small grace head sets its height, as in LilyPond. A breathing
sign or caesura on the LAST grace note is drawn between the grace notes and the main note, which
moves right to make room (`grace { d16@breath } e4`, `grace { d16 e16@caesura } f4`); on an
inner grace note it stands between that grace note and the next, which move apart for it
(`grace { d16@breath e16 } f4`), and a breathing sign (not a caesura) ends the grace beam there,
so the grace notes after it take flags, as in LilyPond; before a grace rest it stands the same
way (`grace { d16@breath r16 e16 } f4`), and in an `afterGrace` too (`c2 afterGrace { d16@breath } e2`).
Before a grace spacer it stands the same way. One written on a chord's member is not drawn yet
(LYS4020 names it, and every other mark still dropped).
A trill spanner can start or stop on a grace note (`grace { d16@trillSpan } e4 f@!trillSpan g`),
and so can an ottava (`grace { d''16@8va } e''4 f''@!8va g'`). ⚠️ An `@!8va` written ON a
grace still ends the span before that grace (it keeps its written octave): a grace takes no time on
the bar's clock, so the end cannot fall between it and the note it leans on. An end on the note
BEFORE a grace (`e''4@!8va grace { f'16 } g'4`) leaves the grace outside the line.
A phrasing slur can start, stop or close on grace notes too (`grace { d16@phrasingSlur } e4 f
g@!phrasingSlur`, `grace { d16@phrasingSlur e16@!phrasingSlur } f4`), and a courtesy accidental is
drawn in parentheses on a grace note (`grace { fis16@courtesy } g4` — LilyPond's `fis?16`), and an
editorial one above it, at the size it has on any note (`grace { fis16@editorial } g4`). A half-tie
hangs off a grace note too (`grace { d16@laissezVibrer } e4`, `grace { d16@repeatTie } e4`), and the
grace notes make room for it as any note does. A grace head can be a dead note's cross
(`grace { d16@dead } e4`, or `@notehead(x)`) or another head style (`@notehead(diamond)`,
`(triangle)`, `(slash)`, `(xcircle)` — the grace notes are spaced by that head's own width), or stand
in parentheses (`grace { d16@parenthesize } e4`). A grace note's or grace chord's stem turns
where it writes a direction (`grace { d16@stemDown }`, `grace { d16@stemDown e16@stemDown }`,
`@stemUp` in a lower voice); when only some of a beamed group's notes turn, the beam has stems on
both sides (a knee), as in LilyPond (`grace { d16@stemDown e16 }`).

LilyPond draws all of the spellings above, so each warning says "not drawn yet", not "do not
write this".

## Tuplets

```
tuplet 3/2 { c8 d e }       // Triplet: 3 eighth notes in time of 2
tuplet 5/4 { c16 d e f g }  // Quintuplet
```

Nested tuplets are supported:

```
tuplet 3/2 {
  c8 d tuplet 3/2 { e16 f g } |
}
```

## Cue Notes

A cue quotes another instrument in small type. It is a **region**, not a mark on a note —
there is no `@cue` — because that is what it is in LilyPond too: `cue { … }` becomes a
`CueVoice` context, whose size is a property of the context and not of any note in it.

```
c4 d cue { e4 f } g4 |      // The two notes inside are cue-sized
c4 d cue bass { e4 f } g4 | // Read in the quoted instrument's clef
```

Naming a clef writes it before the region and restores the staff's own clef after it, so
the following notes are unaffected. Any clef name works: `treble`, `bass`, `alto`, `tenor`,
`treble_8`.

A cue is silent (since 2026-11-13): it is printed for the player's orientation and is not in
the MIDI, the WAV or the preview — the part it quotes plays those notes itself.

A cue is a **voice of its own**, which decides what may cross its edge:

```
c4 cue { e4( f) } g4 |      // A slur closing inside the cue
c4( cue { e4 f } g4) |      // A slur passing OVER the cue - both ends outside it
```

A slur or a tie with one end inside the cue and the other outside is rejected (**LYS4012**).
LilyPond cannot engrave such a span at all — it drops it, in one direction without even a
warning — so close the span inside the region, or move the note it reaches for out of it.
The same applies between **two cue regions written side by side** — `cue { … } cue { … }` is
two voices, not one — so `c4 cue { e4( f } cue { g4) }` is rejected for the same reason, even
though both ends of that slur are cue notes.

Two other shapes are closed while the feature is young: a `cue` nested in a `cue`
(**LYS4013**) and a `voice { … } { … }` span inside one (**LYS4014**).

## Changing Instrument

A player who doubles — flute and piccolo, clarinet and bass clarinet — stays one part, and the
part changes instrument in its music:

```
R1*2 | instrument piccolo c'''4 d''' e''' f''' |   // Plays and prints as the piccolo from here
R1 | instrument flute c''1 |                       // Back to the flute
instrument piccolo "Piccolo" "Picc." c'''1 |     // Names, long then short, as a part's
```

From the change to the end of the section, the part **sounds** the preset — its MIDI program and
its transposition (the piccolo an octave above what is written, a B♭ clarinet a tone below) — and
its notes are checked against that instrument's range. The page prints the instrument's name over
the next note or rest (the first quoted name, else the preset's). Like a `key` or a `clef` written
in the music, the change holds to the end of its section: the next section starts on the part's
own instrument, so a section played on the piccolo says so at its start.

The second quoted name is the **short name**, and the staff's later systems in the section are
headed by it — the rule a part's own short name follows (`part fl "Flute" "Fl."`): a short name
is printed only where it is written. So in a part that writes one, a change that writes none
leaves the later systems unnamed rather than under the flute the player has put down
(**LYS1078** warns); `instrument flute` with no names goes back to the part's own names.

In the ordinary book — typed as written, printed for the player — what is written is printed: the
notes, the key signature and the clef. Write `clef bass` yourself where the new instrument reads
another clef, and "to Picc." with `@text` in the rest before the change if you want it — it is
not printed for you.

Where the page moves the part away from its letters, it follows the instrument, key and all. A
part typed at concert pitch (`pitch concert`) and printed for its players is printed for the
instrument that plays it: a B♭ clarinet's sounding `c''` as `d''`, in D major in a piece in C; the
piccolo an octave under what it sounds. A part typed as written that a score prints at concert
pitch (`score full pitch concert`) is printed as the new instrument sounds. The MusicXML export
writes the change as `<sound><instrument-change>` with its program, names the instrument on each
note after it, and states the new transposition and key; the LilyPond export writes the name.

## Music of Some Passes Only

"2nd time only", "tacet 1st x": notes a player plays on some times through a repeat and not
on the others. `pass N { … }` is a **region**, like a cue:

```
|: c'4 d' pass 2 { e' f' } :|       // Plays c d (rest rest), then c d e f
|: c'2 pass 1 3 { d'2 } :|*3        // The d on the first and third times
|: c'4 d' pass 2 bare { e' f' } :|  // The same sound, and no text printed
```

The notes inside sound on the passes named and are a rest of their own length on the others,
so the bar keeps its time. A pass is the time through the repeat around the region — the
form's `|: … :|`, the music's `|: … :|`, `:|*N` — counted as a `verse N` of the lyrics is;
outside a repeat the music is played once, on pass 1, and a D.S. or D.C. return is the last
pass. This is not an ending: `[1. …]` is **skipped** on the other passes, a `pass` region is
**silent** on them.

The page prints the notes once, with an italic text over the first note or rest: "2nd time
only", "1st time only", "1st & 3rd time", "1st, 2nd & 4th time". `bare` prints none (write
your own `@text("tacet 1st x").up`). The region may span bar lines, and a beam, a tie or a
slur is drawn across its braces as if they were not there — though a tie across a brace is
not held in the sound: the note after the brace is struck again. Its dynamics and pedals hold on every
pass.

MusicXML writes the text as `<words>` and the passes on each note (`time-only="2"`); the
LilyPond twin writes the text. `pass` is a word only before a number, so a phrase may still be
named `pass`.

`pass 0` and `pass 2 2` are errors (**LYS1075**), and so is a `pass` inside a `pass`
(**LYS1076**). A region none of whose notes the music ever plays — `pass 2` with no repeat
around it, `pass 3` in a repeat played twice — is a warning (**LYS1077**).

## Repeats

### Volta Repeats

Volta repeats are written symbolically with `|: … :|` repeat barlines and volta
endings. This part is the `form`'s spelling, where a repeat goes round whole sections and
an ending names them — `[1. Section] [2. Section]`; a section's own music writes the same
signs round its bars ([Repeats in the music](#repeats-in-the-music)). The rules about passes
are the same in both.
With endings, **the numbers are the passes**: the repeat plays as many passes as the highest
number, and each pass from 1 up plays the ending that names it — `|: A [1-2. B] :| [3. C]` is
A B A B A C. A pass no ending names, or two name, is an error (**LYS1043**), and so is a count
beside endings (`|: A [1. B] :|*3 [2. C]`, **LYS1042**) — write the pass as a number instead
(owner's decision 2026-09-30). Without endings the body plays twice, or `|: A :|*N` N times.

```
part m { clef treble }
section A { m { c4 d e f | } }
section B { m { g2 g | } }
section C { m { a2 a | } }
form { |: A [1. ~B] :| [2. ~C] }
score { staff m }
```

An ending NAMES a section — the music lives in the section, and the bracket goes round
the reference. It may name several, played in order under one bracket:
`|: A [1. B C] :| [2. D]` plays A B C, then A D. Each is written as in the form body
(`[1. ~B C']` — `~` hides that play's label, a trailing mark shifts its octave). Endings
accept ranges and lists: `[1-2. B]`, `[1,3. B]`, `[1,3,5. B]` (a list as long as you like; a
range is two numbers). The bracket prints its passes as LilyPond
does — `[1-2.` prints "1. 2.", `[1-3.` "1.–3.", `[1,3.` "1. 3." (a run of three or more
passes as a range). The passes are written with `,` or `-` only — `[1.3. B]`, the printed
points, is an error (**LYS0037**) that names both spellings. The first ending is the last thing before
the `:|`; a third and later ending is written by repeating the same shape: `:| [3. D]`. (Left out there, the `:|` is read and drawn all the same: `[2. C] [3. D]` is a third pass.)

**Where an ending ends, how its bracket ends, and how far the bracket reaches** are three
separate settings (2026-09-28):

- **Range** — the `]` ends the ending. It may be left off only right before a `:|`:
  `|: A [1. B C :| [2. D]` — the `:|` closes it. Anywhere else a missing `]` is an ordinary
  syntax error ("Expected 'CloseBracket'"), an unclosed *last* ending included.
- **End shape** — `]` hooks the bracket's right end down ("the ending ends here"); `-]` leaves
  it straight, the open look: `|: A [1. B] :| [2. C D -]`. An ending its `:|` closes hooks.
- **Length** — `layout { voltaBracket all | line | N }` (see *Display switches*), or one
  ending's own `@voltaBracket(…)` glued to its `]` / `-]`, which wins:
  `|: A [1. B C]@voltaBracket(2) :| [2. D]`. `all` (the default) covers every bar of the
  ending, `line` stops at the end of the system the bracket starts in, and `N` covers the
  ending's first N bars (all of it when the ending is shorter; across a system break when N
  reaches past it). **A bracket cut short always ends straight**, whatever `]` / `-]` says.

| Written | Bracket |
|---|---|
| `[2. C D]` | over C D, right end hooked |
| `[2. C D -]` | over C D, right end straight |
| `[1. B C :\|` | over B C, hooked (the `:\|` closes it) |
| `[1. B C]@voltaBracket(1)` | over B's first bar only, straight |
| `[2. D]@voltaBracket(line)` | up to the end of the line it starts on (then straight) |

The page, the `.ly` twin (`VoltaBracket.edge-height` / `musical-length`) and MusicXML
(`<ending type="stop">` for a hook, `"discontinue"` for a straight end or at the cut) all
follow; MIDI is unaffected. A MusicXML file carries no system breaks, so `line` writes the
whole ending there.

A repeat needs music every pass plays: `|: [1. B] :| [2. C]` (nothing before the first
ending), `|: :|` and an empty run after a `:|:` are errors (**LYS1041**). Without endings, a bare `|: A :|` simply repeats the body (twice by
default, or `|: A :|*N` times).

An ending needs a repeat to be an ending *of*. An ending that no repeat opens —
`form { A [1. B] }` — draws no bracket and no number: it engraves as the plain
reference `B`, played once, and **LYS6008** warns that the `1.` prints nothing.
This is LilyPond's behaviour for the same shape. Note that it is the *tree* that
decides, not the reading order: in `|: A [1. D] :| [2. O]` the ending written after the
`:|` still belongs to that repeat, while in `|: A :| B [1. B]` it does not.

> Note: `repeat volta` / `alternative` are LilyPond's spellings, **not** Lily#'s — the
> parser refuses `repeat volta` with a hint to the symbolic form above, and `alternative`
> is an ordinary word. The percent mark `%` and `repeat tremolo` (see below) stay in the
> music because they abbreviate notes rather than reorder them.

#### One-sided repeat barlines

The two halves are **not** symmetric.

- A `:|` with no `|:` open **repeats from the end of the repeat before it, or from the
  beginning of the piece** — the ordinary reading of a one-sided end-repeat. It is not an
  error.
- A `|:` that no `:|` ever closes **is an error** (LYS4017): where the repeat ends
  is undefined. The `:|` may stand in a later section's music, or in the form.
- A `|:` in a section's music may be closed by a `:|` the form writes. The reverse does not
  hold: a form's `|: … :|` is bracketed, and opens and closes in the form.

A repeat barline belongs to the **score**, not to one part: it is drawn on every staff and
**played** on every staff, whichever part writes it.

> ⚠️ One gap, stated so nothing looks decided that is not: the LilyPond twin cannot
> express "repeat from the beginning" at all (`\bar ":|."` only draws the barline) —
> `lysc ly` warns when it emits one.

### Repeats in the music

A section's music writes the repeat barlines, the endings and the navigation marks where
the paper has them. No section is cut for a repeat or for a one-bar ending, and nothing
resets at a sign: the relative pitch, the duration, the key, the meter and the clef carry
straight through.

```
part mel { clef treble }
section A {
  chords prog { C | F |: G7 | [1. C :| [2. Am | C | ] }
  mel { c'4 e g e | f a c' a | g b d' b | c'1 | a1 | c1 | }
}
form { ~A }
score { chords prog  staff mel }
```

This plays C F G7 C, then G7 Am C. An ending in the music holds its bars: it opens on a bar
line, and runs to the `:|` that sends the pass back or to its `]` (`-]` and
`@voltaBracket(…)` as in the form — a chord row reads neither; the last ending closes
with `]`).

- **The sign is the score's.** It stands at a bar line counted from the section's head, and
  every part follows it — above, the chord row alone writes the repeat and the melody
  repeats with it. Each part writes its bars once, in printed order. A part may write the
  same sign too; `|:` against a plain `|` is no disagreement, but two parts writing
  different repeat barlines at the same bar line (`|:` against `:|`, `:|*2` against `:|*3`)
  is an error (**LYS1070**; the quick fixes write one part's sign into the other) — and so
  are two parts' endings opening on one bar line with different passes or lengths, and two
  parts' different navigation marks on one bar line. The
  editor's *Write Repeat Signs in Every Part* / *Keep Repeat Signs in One Part*
  commands do it for a whole file.
- **The pairs are read on the form.** The sections are laid out in the order the form prints
  them, with the form's own signs among them, and the form's rules are asked of that one
  column: a `|:` is closed by a later `:|` — in the same section, in a later one, or the
  form's (**LYS4017** when nothing closes it); repeats do not nest (**LYS1072**), also not a
  form's `|: A :|` round a section that opens its own; the endings' passes are each named
  once (**LYS1043**), take no `:|*N` beside them (**LYS1042**) and follow a body
  (**LYS1041**); an ending in no repeat is plain music (**LYS6008**). A file with no form is
  read in declaration order.
- **A sign stands on a bar line.** An ending that opens inside a bar, or a navigation mark
  with notes on both sides of it in its bar, is an error (**LYS1071**). A sign may *cut* a
  bar between two passes — a pickup inside a repeat, `|: g4 | c d e f | g a b :| g4 | c1 |`
  (with `partial 4`), reads `g a b` and the `g4` after the sign as one bar, with one number.
- **`|:` is a written bar line**, like `|`: `C | |: G` has an empty bar between the two, as
  `C | | G` has. Write one sign for each bar line of the paper — `C |: G`. At the head of a
  section's music `|:` closes nothing (`|: c d e f :|` is one bar).
- **A tie at a sign** goes to the note played next, as at a form's sign: into the second
  ending, or back to the head of the repeat (drawn there as a short arc into the note).
- **Words**: in a section with a repeat, a lyric `verse N` is the Nth pass of that repeat;
  a pass with no verse sings the last one written. A verse is sung only in the bars its pass
  plays: a first ending takes `verse 1`'s words, a second `verse 2`'s, a bar after the
  repeat `verse 1`'s — words in any other bar are printed and not sung. **LYS4080** warns of
  a verse that is missing, spare or doubled and of such words, with fixes.
- **A `phrase` takes no sign** (**LYS1034**): it is played wherever it is named, so the sign
  is written where it is played — `|: riff :|`.

Both spellings mean the same and may be mixed. Signs in the music follow a printed page bar
by bar; the form is the place when whole sections repeat or come back in another order. The
importers (`lysc import`) write a repeat in the form.

### Percent Repeats

Write the bars once, then one mark for each repetition, alone between bar lines: `%` repeats
the bar before it, `%N` the N bars before it. The mark is drawn where it is written — the
single `%` in its bar, the double `%` over the bar line of a `%2`, and for `%3` and up one
slash in the repetition's first bar with the others left empty, as LilyPond prints them.

```
c4 d e f | % | % | % |        // the bar four times
a2 b | c'2 d' | %2 | %2 |     // the two bars three times
```

Marks in a row repeat the same bars; a mark of another length right after them is an error
(LYS1048) — the bars a mark repeats are written bars. They must be whole bars of the meter
(LYS1049): a beat repeated is written out. A `break` may stand beside a mark
(`… | break % |`). Between two marks in a row the bar line may be left out: `c4 d e f | % % % |`
reads as `c4 d e f | % | % | % |`, the written spelling, which is what the tools write (in the
editor a space after a mark types the `| ` for you).

## Beaming

Beams are automatic for eighth notes and shorter. Manual beam control:

```
c8[ d e f]    // Beam these four notes together
c8[ d r e]    // A manual beam runs over a rest
r8[ c d e]    // …and may open (or close) on one
```

A rest a manual beam covers keeps its place under the beam: it draws no stem, but the beam
reaches it, so `r8[ c d e]` beams from the rest. Automatic beams still end at every rest —
only a written bracket spans one.

A **feathered beam** is `@feather(right)` (the beams spread to the right: accelerando) or
`@feather(left)` (ritardando) on the first note of a beam of sixteenths or shorter —
`c16@feather(right) d e f`. The fan is the beams spreading, so eighths, with one beam, stay a
plain beam. It is drawn only: the notes play evenly.

A bracket only joins: `c8[]` groups nothing and warns (LYS4016). Notes that each keep their
own flag are a sung part's, and a part property:

```
part soprano { clef treble  beaming syllabic }
section A { soprano { c''8 d'' e''( f'') g''8 a'' g''16( f'' e'' d'') | } }
```

With `beaming syllabic` an automatic beam joins only the notes sung on one syllable, and every
note that starts a syllable has its own flag — the traditional vocal style (above: flag, flag,
a beamed pair, flag, flag, a beamed four). A syllable's notes are read off the music, as
LilyPond reads a melisma: the notes of a slur after its first, and a note tied into. The
part's lyrics are not asked, so a melisma the words alone write (`_`) takes a slur, or a
manual `[ ]`, which still joins what it brackets. Inside one syllable the beams are the
meter's (a slur across a beat is beamed beat by beat). MusicXML's beams are the page's; the
LilyPond twin writes the staff with `autoBeaming = ##f` and every beam by hand. `syllabic` is
the property's only word: a part without it is beamed by the meter.

## Stem Direction

A stem points up or down automatically from the note's staff position. Force it with
`@stemUp` / `@stemDown`:

```
c''4@stemUp d''4@stemDown e''4   // first up, second down, third automatic
```

On a beamed note the beam's shared direction wins (a beam carries one direction for the
whole group).

## Voice Column Shift

In `voice { } { }`, the third and fourth voices stand a column aside when their notes meet
another voice's. `@shiftOff` keeps one note in the first column, so its head stands in line
with the voice above:

```
voice { c''4 } { ees''4 } { g'8@stemDown@shiftOff aes8@stemDown }
```

## Parallel Voices (Multi-Voice)

```
voice { c'2 d } { e2 f }
```

```
voice sop { c'2 d } alt { e2 f }     // named — binds lyrics sop / lyrics alt
```

`voice` opens the span **once**; each `{ … }` after it is one simultaneous voice on the
same staff. Repeating the keyword (`voice { … } voice { … }`) is an error (LYS0019): it
would open a *second* span, and two one-voice spans play one after the other rather than
together. A single voice is transparent and warns (LYS4011) unless it is named — a name
is what a `lyrics NAME { … }` block binds to.

(The LilyPond `<< … \\ … >>` form is **not** Lily# — the parser rejects it with a hint.)

## Named Music (Phrases)

Named music is declared with the `phrase` keyword. (The earlier `name = { … }`
and `let name = …` forms have been removed — the parser rejects them with a hint
to use `phrase`.)

### Phrase Declaration

```
phrase theme {
  c4 d e f | g2 g |
}
```

### Phrase Reference

```
theme              // Insert the phrase's music here (bare name)
```

## Sections and Parts

### Part Declaration

Header attributes are written bare (name then value), the same as the top-level commands:
`clef`, `key`, `octave`, `instrument`, `transpose`, `transposition`, `range`, `tuning`, `pitch`,
`pedal`, `beaming syllabic` (a sung part's beams — see Beaming), `midiInstrument "acoustic bass"` (a quoted General MIDI sound for playback,
overriding the instrument preset's) and `midiChannel 3` (the MIDI channel the part plays on in the `.mid`, the MIDI output
and the MusicXML, 1 to 16 as a DAW numbers them, 10 being the drum kit's; the parts that name none share out the channels
left). `time` and `tempo` are not part attributes — every
part shares them, so they go at the top level or in a section header:

```
part rightHand {
  clef treble
}

part leftHand {
  clef bass
  octave 2        // a clef only draws; octave N sets the register (default 3: a bare c is C3)
}
```

An `instrument` preset sets the clef, the transposition, the tuning and the MIDI
sound at once; a property the part writes itself replaces the preset's. Two of those are warned,
since they are most often slips: an `octave` below the default 3 where the preset already sounds
an octave or more below the page (`instrument bass octave 2` writes a bare `c` as C2 and plays
C1 — the octave is the WRITTEN register, LYS1050), and a `tuning` of another instrument's
strings (`instrument ukulele tuning guitar`, LYS1051; `instrument guitar tuning guitarDropD` is
an ordinary override and is not warned).

**`transpose`** moves notes and key signatures, on the page and in the sound alike. It takes a
number of semitones or a pitch:

```
transpose +2                                // the whole piece a tone up: C major prints, and plays, in D major
// transpose -1                             // or a semitone down: C major is B major
// transpose +6 flat                        // or a tritone up, in G♭ rather than F♯ (one per file: LYS7003)
part high { clef treble  transpose d }      // this part a tone up (LilyPond's \transpose c d)
part low  { clef treble  transpose bes, }   // this part a tone down; 'transpose bes' is a minor seventh UP
```

A number (−11…+11) is spelled in the key it lands in: the file's first `key` (C major without
one) moved, with as few accidentals as possible — from C major `+1` is D♭, `-1` B, `+6` F♯.
`sharp` / `flat` after it choose between twin keys (B / C♭, F♯ / G♭, D♭ / C♯ and their minors);
anywhere else the word changes nothing and is warned (LYS4081). A pitch is LilyPond's
`\transpose c PITCH`, the interval from `c` up to it.

At the top level `transpose` moves the whole piece: every part, its own `transpose` included,
the key signatures, the chord rows and the `@chord`s. On a score header
(`score high transpose +2 { … }`) it moves that score, outside the file's. A part's
`transpose` leaves a chords row where it is. It is not the way to write a transposing instrument, because nothing in it makes the
page and the sound differ: beside an `instrument` preset it is added on top of the preset's
transposition, and the page and the sound move together.

**`transposition PITCH`** leaves the page alone and says what the part sounds: the pitch a
written middle C sounds, named as an absolute pitch (`c'` is middle C) — LilyPond's
`\transposition`. It replaces the preset's transposition, it is not added to it.

| | sounds | |
|---|---|---|
| `transposition bes` | a tone lower | B♭ clarinet, trumpet, soprano saxophone |
| `transposition bes,` | a ninth lower | bass clarinet, tenor saxophone |
| `transposition a` | a minor third lower | clarinet in A |
| `transposition g` | a fourth lower | alto flute |
| `transposition f` | a fifth lower | horn in F, cor anglais |
| `transposition ees` | a sixth lower | alto saxophone |
| `transposition ees'` | a minor third higher | E♭ clarinet |
| `transposition c'` | as written | takes a preset's transposition away |

The octaves have markers too: `transposition 8va | 8vb | 15ma | 15mb` (`8vb` is `c`, `8va` is
`c''`). `instrument clarinet transposition 8vb` is no longer a B♭ instrument — it sounds an
octave below the page, and under `pitch concert` it is typed as it sounds and printed an octave
above, as the octave-only presets (`bass`, `piccolo`) are.

The interval between a transposing instrument's page and its sound comes from its preset
(`clarinet`, `clarinet-a`, `trumpet`, `horn`, `soprano-sax`, `alto-sax`, `tenor-sax`,
`baritone-sax`) or from its own `transposition`, and `pitch` (top level, part, score, staff)
chooses which of the two is typed and which is printed. A transposing instrument with no
preset is its family's preset and its own transposition:

```lilysharp
part bcl { instrument clarinet "Bass Clarinet"  transposition bes,  range d, bes'' }
part afl { instrument flute "Alto Flute"  transposition g  range g g''' }
```

A note the preset's instrument cannot sound is warned too (LYS1052): its SOUNDING pitch below
or above the instrument's range — a flute's B3, a soprano's D6. The pitch is what plays, so a
transposing instrument is judged by its sound (a B♭ clarinet's written E3 sounds D3, its lowest
note). The ranges are a professional player's, wide rather than comfortable. A part that writes
a `tuning` and no `instrument` is judged by its strings: the lowest open string to the 24th fret
of the highest, as it sounds (`tuning guitar` is E2–E6, `tuning bass` E1–G4).

**`range LOW HIGH`** states the part's own range: the lowest and the highest pitch it sounds,
as absolute pitches, the lower first (`range d, bes''` is D2 to B♭5). It replaces the preset's
range, and gives a part with no preset one — `part kids { range c' g' }` warns every note
outside C4–G4. A preset's range does not move with a `transposition` the part writes: the part
that states one states the other, as the bass clarinet above does.

### One part, no names

A piece with one part may leave the part and its chords unnamed — the score then names them
with the bare keyword. Its lyrics are named, as every lyrics track is (owner's decision
2026-12-01: parts, singer lines and score rows refer to a track by its name):

```
part {
  clef treble
  section A { c'4 d e f | g2 g | }
}
chords { section A { C | G } }
lyrics words { section A { Twin- kle twin- kle | lit- tle | } }

form { A }

score {
  chords
  staff
  lyrics words
}
```

An unnamed `part` must be the file's only part. With no `part` at all, music written straight into a section is the one
part's, and a bare `staff` renders it. A bare word right after `staff`, `tab`, `chords` or
`lyrics` is always a name. An unnamed `lyrics { … }` and a bare `lyrics` row are errors
(LYS4089), and so is a track named `language`, `sings` or `singer` — those are header words:
`lyrics words language japanese { … }`.

### Section with Parts

```
section Main {
  rightHand { c4 d e f | }
  leftHand { c2 c | }
}
```
**Same section name = same time.** Everything written under one name — each part's music,
a chord row, a lyrics track, in either grouping — plays at once over the same bars; a
section with another name comes when the form plays it. So a section's parts should be the
same length: when they are not, the compiler warns (LYS2007), naming the length each one
writes.

### Section-level key, meter, tempo, and pickup

A section may state its own `key`, `time`, `tempo`, or `partial` at the top of its body.
These apply to the **whole section** — they print on every part of it, and revert to the
score level at the next section (tempo persists):

```
section A {
  key g major
  time 3/4
  melody { g4 a b | }
}
```

In a file **grouped by part**, where each part holds its own inner sections, a section's key/
meter/tempo can be stated once in a standalone **header** — a `section` block with only
those settings — placed alongside the `part` blocks:

```
part melody { section A { c4 c g' g | } }
part bass   { section A { c2 e | } }
section A { key g major }       // applies to every part playing A
```

The editor command **Regroup (by part ⇄ by section)** rewrites a file from one grouping to
the other.

**Joining sections.** Sections declared one after another — a chart a transcription cut into
many short sections — can be made one: put the caret on `section A` (or select from one
section's head into another's) and choose **Join section A with B** / **Join sections A–C into
A** from the lightbulb, or **Join Sections** from the editor's right-click menu — or, in the
preview, right-click the bar line between two sections (the left half of a section's first bar,
or the right half of its last, as the score plays them) and choose **Join Sections Here**, where
inside a section **Split Section Here** stands. Each part's,
chord row's and lyrics track's music runs on in the first section, and every form that played
them in a row plays the first (`form { A B C }` becomes `form { A }`); a part a middle section
does not write is given that section's bars of rest (`R*N |`). What a section boundary reset
is written out at each join — the meter and key the later section opened in, the 4 its first
note took when it wrote no length, and the octave marks that keep its first pitch where it
sounded under relative octaves. Sections written by part — `part melody { section A { … }
section A2 { … } }`, as a new score is written, and a chords or lyrics track's — are joined in
every part and track that writes them, one after another there, with a top-level `section` of
the same names beside them; what Split Section Here wrote at the second half's head is taken
back off where it is what runs on (a meter, key or clef the first half changed to, the running
note value on its first note, its octave marks), so splitting a section and joining it again
gives the text back. Where an earlier section's last bar line meets a later one opening with
one, the two are one bar line — `| ` then `|: …` is `|: …`, `:|` then `|:` is `:|:` — so a
section opening with a repeat joins on (side by side they would close an empty bar). It is
refused, with the reason, where it cannot be done
faithfully: a later section's header with more than `time` / `key`
(a `partial`, a `tempo`), music ending inside a bar before a join, a meter, key or clef changed
inside an earlier section's music (written by part: one the later section does not state again
at its head), a chord row or words missing from a section before one that
has them, or a form that plays a later section anywhere but right after the earlier ones. The
rewrite is checked before it is applied — under every form every part sounds exactly as before
and the words fall on the same notes — and applied as one edit.

**Splitting a section where you choose.** Put the caret on a bar line inside a section (or just
after one, or on a `break` / `pageBreak` — the cut is the bar line before it, and the break stays
with the first half) and choose **Split section A here (after bar N)** from the lightbulb, or **Split Section
Here** from the editor's right-click menu: the section is cut at that bar in every part, chord
row and lyrics track, the bars after it become a new section declared right after it (its name
asked for; a free `A2`, `A3`, … offered), and every form plays the two where it played the one
(`form { A }` → `form { A A2 }`, `~A` → `~A ~A2`). What the new section would reset is written
out at its head — the section's header `time` / `key`, a meter, key or clef changed earlier in a
part's music, the running note value, the octave marks under relative octaves — and a run of bar
repeats (`| % | %`) cut in its middle opens the new section with the repeated bar written out. A
section written by part — `part melody { section A { … } }`, as a new score is written, and a chords
or lyrics track's `section A { … }` — is cut the same way: every part's and track's `A` at the same
bar, each second half written right after its first half in the same part (`section A { c'4 d e f |
g2 g | }` then `section A2 { c''2 d | e f }`), together with a top-level `section A` beside them;
a part whose `A` has nothing after that bar is refused, by name. It is refused, with the reason, for
an inline repeat (`|:`) in the section, words with no bar lines to cut by, a tie the new section
would break, or a name already taken; and checked before it is applied, as the join is.

**Splitting the other parts to match.** When one part has cut a section into several
(`part vn1 { section A { … 16 bars } section B { … 121 bars } }`) while the others still write
the whole passage in one `section A`, the section is not the same length everywhere
(LYS2007). The editor command **Split Sections to Match a Part** — also offered as that
warning's quick fix — cuts the other parts' `A`, and the section's chord rows and lyrics
tracks, at the same bars into the same sections, and every form plays `A B` where it played
`A` (`|: A :|` becomes `|: A B :|`). When two parts subdivide the section differently, it asks
which one to follow. It does not stop at that section: a part that still holds several of the
followed part's sections in one (the double bass writing all of `A`…`H` in `A` while the others
write `B`…`H`) is cut too, whichever section's warning it was started from, and the whole plan
is refused if any part of it is — a split that would leave a section long in one part is never
offered. Whatever is still not the same length afterwards is named in the plan. A section boundary resets the relative frame, the note value, the meter,
the key and the clef, so at each cut the new section's first note is given the octave marks
and the note value that keep it where it was, and the meter / key / clef in force are
restated. The rewrite is checked before it is offered — every part it cuts must sound exactly
as before (the MIDI, part by part) and write as many bars, and the warning must be gone — and
applied as one edit. A slur, phrasing slur, tie or hairpin running across a cut is kept as
written: every form plays the new section right after the one it was cut from, so the span is
carried into it ([Across a section boundary](#across-a-section-boundary)) — unless it is still
open at the end of that new section, which is reported. A manual beam, a pedal or any other
span running across a cut, a cut that falls mid-bar, or the section played as a repeat ending
(`[1. A]`) is reported instead, with where. It works on files grouped by part; regroup a file grouped by section first.

**Those four are the whole list.** A setting that belongs to ONE part — `clef`,
`instrument`, `transpose`, `octave` — is refused beside a section's part cells
(**LYS1035** for `clef` / `octave`, **LYS0030** for the other two), because written there it
belongs to no cell and nothing reads it. Put it on the part, or — for a clef — in the
music where the change happens:

```
part melody { clef bass }                       // the part's clef
section A { melody { clef bass c4 d e f | } }   // a change mid-piece
```

⚠️ **The position is the rule, not the keyword.** Where a section's body *is* a music
stream, the same `clef` is ordinary music and engraves: `part m { section A { clef bass c4 … } }`
(grouped by part) and `section A { clef bass c4 … }` (a single-part piece writing bare music) are
both correct. Only a section holding *cells* has nowhere to put a loose one.

### Structure (Playback Order)

```
form { Intro Main Main Coda }
```

A reused section prints the same section mark each time. Give an
occurrence its own display label with a string after the name; an empty
string suppresses the mark (like `~Name`):

```
form { Intro Main Main "Main (reprise)" Coda }
```

A label that every play of a section prints — text with spaces or a `'`, say — is written
once on the section's top-level declaration, so several forms need not repeat it. In a file
grouped by part the declaration's body may be empty:

```
section A2 "A'" { }

part p1 { section A2 { c d e r } }
part p2 { section A2 { e f g r } }

form { A2 }              // prints A'
form other { A2 "A''" }  // the reference's own label wins: prints A''
```

Only a top-level section takes a label: one on a section inside a part, a lyrics track or a
chords track is an error (**LYS0039**), because every part plays the same section. Two
top-level declarations that label one section differently warn (**LYS1045**), and the first
one wins.

**Hiding a label.** A section prints its name as a rehearsal label, and a `~` on the
form reference hides it for that play. A section that only carries STRUCTURE — one cut
to hold a repeat edge, say — is referenced with the tilde:

```
form { A |: B [1. ~B1] :| [2. ~B2] C }
```

The tilde belongs to the reference, never to the declaration: `section ~B1 { … }` is an
error (LYS0033). A label written on a `~` play is reported (LYS0012).

**Octave marks on a reference.** A section boundary reopens the relative frame at the
part's anchor (and reverts the octave mode), so a section written for one register plays
in that register wherever it is quoted. A trailing `'` or `,` on the REFERENCE moves the
frame that play opens in — one octave per mark, the same spelling a phrase reference
carries:

```
form { Intro Main ~Main' Coda }        // the reprise sounds an octave higher
```

An ending takes them too:

```
form { |: A [1. B' ] :| [2. C ] }
```

The shift belongs to the occurrence, never to the declaration: `~Main ~Main'` is one
section played at two octaves, and the reference after it is back at the part's anchor.
Both spellings take the marks (`Main'` and `~Main'` — the tilde hides the label, not the
music), and they mean the same thing under `octave absolute`, where they move the base a
bare letter is measured from.

Identifiers (sections, parts, phrases) may use any Unicode letters:

```
section イントロ { メロディ { 動機 } }
form { イントロ イントロ "イントロ(再現)" }
```

### Navigation marks

The form may carry repeat-navigation marks between sections. The *signs*
`segno` and `coda` engrave at the start of the following section (the jump
target); the *text* directives `fine`, `to coda`, `dc`/`ds` (optionally
`dc al fine`, `ds al coda`, …) engrave at the end of the section just played:

```
form {
  A segno
  B  to coda
  C  ds al coda
  coda  D
}
```

The MIDI **follows** a form's jump texts, the way a player reads them: `dc` goes back to the
beginning, `ds` to the item after the last `segno` before it; `al fine` plays to the first
`fine` in the replayed stretch and ends the piece there (nothing written after the jump
sounds); `al coda` plays to the first `to coda` in it, then goes on from the `coda` sign after
the jump; a bare `dc` / `ds` plays up to the jump and goes on after it. On the replayed stretch
a repeat block plays once, as its last pass (`|: A [1. B] :| [2. C]` replays A C), and a
one-sided `:|` rewinds nothing. The form above plays A B C B D. A `ds` with no `segno` before
it, and a mark written inside a `|: … :|` repeat, are drawn and not followed. A mark written
in a section's music is followed like the form's ([Navigation Marks](#navigation-marks)).
The page draws the marks where they stand, MusicXML writes each with its `<sound>` attribute,
and the LilyPond twin writes `\jump`, whose MIDI does not follow it.

## Render Block

A book that has music needs a score: one with sections and no `score` is an error
(**LYS6014**), and the editor's quick fix adds one with a staff for every part. A file
of phrases or part headers only, meant to be included, needs none.

Controls output layout. Each `staff partName` names the part to draw (a bare
name, no braces); the clef comes from the part declaration, not the render block.

A score's name is optional. The unnamed `score { … }` is the file's default: it writes to
the input file's name (`song.lys` → `song.svg`), and the preview shows it first, listed as
**(Default)** in its score picker. `score another { … }` writes `song-another.svg` and is
`another` in the picker and in `lysc --score`. A file has at most one unnamed score.

```
score {
  grandStaff {
    staff rightHand
    staff leftHand
  }
}

score right {
  staff rightHand
}
```

A score's name is a bare word, like a part's or a form's — a quoted string in Lily# is text
printed on the page, and a name of several words is written as one (`score guitarChart`).

### Tablature — `tab`

`tab NAME` draws a part as fret numbers. The part is written as ordinary notes at the pitch it
sounds; the tab is the score's reading of them.

```
octave absolute
part gtr { instrument guitar }
section A {
  gtr { e,4 a, d g | c'4\3 c'\2 e'@dead a@glissando | d'4 a'8@hammerOn( b') b'@pullOff( a') a'4@bend(full) | }
}
form { ~A }
score { staff gtr  tab gtr }
```

| | |
|---|---|
| Style | Beside a notation staff of the same part: fret numbers only. Alone: stems, flags, rests and the meter. `as numbers` / `as full` decides by hand. |
| Tuning | The part's `instrument` (`guitar` `bass` `bass5` `bass6` `ukulele` `mandolin` `banjo`, and the bowed strings), else the part's `tuning WORD`, else — for one score — the word before the part: `tab guitarDropD gtr`. No instrument: a guitar. `tab gtr tuning guitarDropD` is an error naming the two right spellings. |
| Dropped tunings | `part gtr { instrument guitar  tuning guitarDropD }` also moves the part's range (LYS1052) to the tuning's strings: its low D is in range. |
| A tuning of your own | The strings written out, quoted, where the tuning word stands: `part gtr { instrument guitar  tuning "d, a, d g a d'" }`, or for one tab `tab "d, a, d g a d'" gtr`. From the highest string number (normally the lowest string) to string 1, spaced; each an absolute pitch name as a note is written under `octave absolute`, at the pitch the string **sounds**; 4 to 8 strings; a re-entrant tuning as it is strung (`"g' c' e' a'"`). A bass part's strings are an octave below its written notes (`instrument bass  tuning "d,, a,, d, g,"`); a list with no string above `c` is fingered as a bass and wears no capo. The frets, `\N`, the range, the chord shapes and the diagrams follow the list. A list that spells no tuning is an error (**LYS4068**); a bass part's list written at its notes' pitch is warned with the list an octave down. LilyPond gets `stringTunings = \stringTuning <d, a, d g a d'>`. `layout { chordTuning … }` takes the words only. |
| Strings and frets | Chosen by the tab: low positions, the hand kept where it is, one string a chord note, frets 0–24 (a chord note left without a string — every string that plays it sounds another — is omitted from the tab and warned, **LYS5006**, as LilyPond's "No string for pitch"). A tie keeps its string (and the held note's number is dropped); a `@glissando` / `@slide` keeps both notes on one string where one can play both — a slide is one finger along one string, on a bass as on a guitar (2026-11-13) — and warns where none can (**LYS5005**: the tab then shows the strings it would without the slide); a slur does not. |
| `\N` | Asks for string N (1 = the highest): `c'4\3`; on chord members, `<e'\1 b\2>`. Two members on one string are LYS1063, one pitch twice without two strings LYS1064. A string the tuning lacks (`\7`), or one that cannot play the note, warns and is chosen again (**LYS5003**). |
| Out of the strings | A note below the lowest string or above fret 24 warns (**LYS5002**) and is left off the tab, in a chord too. A tab in another instrument's tuning names its octave: `tab bass5 melody as 8vb` (LYS5004 proposes it). |
| Capo | Under the file's `capo N` the frets count from the capo; a note below the capo on every string is LYS5002 and left off. A bass's tab ignores the capo. See *Chord Diagrams*. |
| One tab's capo | `tab gtr capo 2` (after the part and any `as …`; before `hidden` / `sounds`): that tab counts its frets from fret 2 instead of from the file's capo — `capo 0` is no capo on a tab of a capoed file; 0 to 11; a bass's tab too when it says so. Two guitars, one capoed, are `tab g1 capo 2` and `tab g2`. Only the tab's numbers change: the notes are written as they sound, the MIDI is the same, and the chord diagrams, the pressed chord names and "Capo N" at the head read the **file's** `capo N` — a tab whose own capo is not the file's, under a part that writes chord shapes, warns (**LYS4069**), since diagram and tab then show different frets. The item's capo is not printed; say it in the part's name (`instrument guitar "Guitar 1 (capo 2)"`). MusicXML writes it as the tab staff's `<capo>`, the LilyPond twin frets the tab from it. `staff gtr capo 2` is an error (**LYS4069**): a staff shows its notes as they sound and reads no capo. |
| Marks | Drawn on the tab: slurs, `@hammerOn` `@pullOff` `@tap`, `@bend(…)`, the `@glissando` / `@slide` line, `@arpeggio`, and `@dead` (a × for the number: a note's, one chord member's — `<c e@dead>4` — or every member's, `<c e>4@dead`). `@notehead(…)` changes the staff's head only. |

The tuning words are listed under `TuningName` in `GRAMMAR.md`.

### An alternative reading — `ossia`

`ossia NAME` draws a part as a small staff, with no clef and no meter, over the bars where that
part has notes. The part holds the alternative alone: music in the bars that have one, an empty
bar (`|`) everywhere else.

```
part solo { instrument violin }
part alt  { clef treble }
section A {
  solo { c''4 d e f | g4 a b c | c1 | }
  alt  { | g''8 a b c d2 | | }
}
form { ~A }
score { staff solo  ossia alt }
```

**Where it stands follows from where it is written: directly above the staff written BEFORE
it** — the nearest `staff`, `tab` or staff group before the item, a `lyrics` row between them
not counting. `staff ob  staff alto  ossia orn` is an ossia over the alto, between the two
staves; `staff ob  ossia orn  staff alto` is one over the oboe. Before any staff, it is the top
of the system. An ossia may not stand inside a group's braces (LYS6011); after the group, it
is above the whole group. This is LilyPond's `alignAboveContext`, which the twin writes.

A bar of the ossia part with only spacers, `r` rests or a bar rest `R` is not drawn (between
two bars of notes the ossia is one piece, and the rest is drawn on its lines). A clef word
places the notes — `ossia bass alt`, as `staff bass alt` — and no clef is drawn. **An ossia is
silent** in MIDI and audio: it is another reading, not another player; name the part as a bare
row as well (`staff solo  ossia alt  alt`) to hear it.

### Staff groups — `grandStaff`, `staffGroup`, `choirStaff`

Three ways to engrave several staves as one group. All three take `staff` items and
nothing else, and they differ only in what is drawn down the left edge:

| | left edge | bar lines | reads as |
|---|---|---|---|
| `grandStaff` | brace | drawn **through** the gap | one instrument on two staves (piano, harp) |
| `staffGroup` | bracket | drawn **through** the gap | one family (the woodwinds) |
| `choirStaff` | bracket | **not** drawn through — each staff keeps its own | independent lines (voices) |

```
score satb {
  choirStaff { staff sop  staff alt  staff ten  staff bas }
}

score winds {
  staffGroup { staff flute  staff oboe  staff clarinet }
}
```

Each is the LilyPond context of the same name, so a `.ly` export of the three is
`\new GrandStaff` / `\new StaffGroup` / `\new ChoirStaff`.

A note written `@cross` (`fis'8@cross`) is drawn on the **other** staff of its grand staff and
stays in its own voice — its beam and stem reach across (with no staff beside the part it stays
where it is: LYS4031). It is drawn where it is written, as LilyPond draws it: where it runs into
the other staff's own notes — a notehead, a stem, a beam, a rest — nothing is moved and a warning
at the note (**LYS4078**) names what it met; write the note on its own staff, turn the other
hand's stems away (`@stemUp` / `@stemDown`), or change the clef for the passage. The warning is
one a bar of the part (one for the whole part when more than five of its bars collide), comes
from `lysc check` and, in the editor, once the text has rested; a moved grace note is not judged.

⚠️ `staffGroup` reads in the other order on purpose, and is **not** a slip for
`groupStaff`. The other four `…Staff` items in a score body each *produce* a staff
(`condensedStaff` and `combinedStaff` put several parts on one) or are the established
name of one; a staff group produces a **group of staves**, and says so. LilyPond spells
its own contexts the same way for the same reason: of its seventeen staff contexts,
`StaffGroup` is the only one that is not a musical term.

A `condensedStaff` or `combinedStaff` takes its own name before its brace, after the clef word
when there is one: `condensedStaff "Tpts 1-2" "Tpts" { tp1 tp2 }` prints the first string left
of the first system and the second, the short name, left of each later one — the order of a
part's two names. One string names the first system alone; with none the staff is unnamed (it
does not take its parts' names). `combinedStaff bass "Vc. / Cb." { vc cb }`.

### This score's own header, and parts that only play

A `title` / `subtitle` / `composer` / `poet` / `arranger` / `copyright` inside a score restates the file's metadata for **that score
alone** — a part extract can be headed with the part's name while the full score keeps
the work's title. A **bare part name** renders that part to MIDI only: played, never
engraved, which is how a click track or a cue part rides along without appearing on the
page.

```
score winds {
  staffGroup { staff flute  staff oboe }
  title "Woodwinds"    // this score only
  click                // played, never engraved
}
```

A staff's display name is a quoted string (`staff flute "Piccolo"`) — a bare word after
`staff NAME` is always another score item (`staff flute click` is flute's staff plus the
`click` MIDI-only part), so position never changes what a word means. And a score of
nothing but bare names has nothing to engrave, which is the empty-body error.

A part may also carry a **short name**, a second string after its own: `part vn1 "Violin I" "Vn. I"`.
The first system prints the long name, every later system the short one, hanging into the left
margin as LilyPond's `shortInstrumentName` does (the twin writes it; MusicXML's
`part-abbreviation`). `staff ~vn1` silences both.

A clef word before the part puts that clef on this staff only (`staff bass melody`). Since a
clef word may also be a part's name, a file that declares a part named `bass` reads
`staff bass click` as **part bass's staff plus `click` played to MIDI only**, and warns
(**LYS1046**) with both plain spellings: `click staff bass`, or `clef bass` in part click.
`ossia` reads the same way, and `tab` does with its tuning words (LYS1044).

### This score's own page and faces

A score may write its own `fonts` / `paper` / `layout` block, which overrides the file's
unnamed default for that score alone — or reference a **named** block (declared at the
top level — see those sections) and override part of it in place:

```
fonts { music "Bravura" }                           // the file's default
paper wide  { paperWidth 250mm }
fonts house { serif "Georgia"  lyrics "Charis SIL" }

score       { paper wide  fonts house  staff melody }       // the conductor page
score parts { paper wide { topMargin 12mm }  staff melody } // same paper, wider top
score sketch { fonts { music "Petaluma" }  staff melody }   // the default, in Petaluma
```

A bare block reads as if its entries were written at the end of the file's unnamed
default. A reference replaces the default for that score alone; its override block reads
as if its entries were written at the end of the named block.

The display switches work the same way — `layout { barNumbers every 4 }` in a score, or
`layout chart` naming a top-level `layout chart { markTempo beside  barNumbers every 4 }`
block (see *Display switches* under Music Marks). The sound is named too, and only named:
`mix stage` in a score names a top-level `mix stage { … }`, and `mix stage { bass volume +3dB }`
changes part of it there — a mix has no unnamed default (see *Mix*).

### Which form a score plays (excerpts)

The unnamed `form { … }` is the file's default: every score that picks no form plays
it (and with no form at all the sections play in the order they are declared). A score
picks another with a `form` item — a named top-level form, or its own written in place:

```
form          { Intro Verse Outro }   // the default
form practice { Intro }

score              { staff melody }   // → song.svg, plays the default
score practice     { form practice  staff melody }        // → song-practice.svg
score reprise      { form { Verse Verse Outro }  staff melody }  // its own form
```

`form A` is always a **reference** to a form named `A` — to play the section `A` alone,
write `form { A }`. MIDI plays the form of the score it is made from: the preview plays
the score it shows, and `lysc midi` writes one file per score (`--score NAME` picks one).

## Override/Revert

Modify engraving properties. The vocabulary is four properties —
`NoteHead.transparent`, `Stem.transparent`, `NoteHead.color`, `Stem.color`. The syntax
accepts any `Grob.property`, but anything outside that list is refused (LYS1029, "not
supported in this version") rather than silently doing nothing; the list grows, and each
addition removes one error. All four take effect (`NoteColumn.force-hshift` left the
vocabulary 2026-08-23 — its implementation is disabled for the initial release, so it is
refused honestly until the per-voice implementation lands).

```
override NoteHead.color = red    // named colour, or a "#rrggbb" string
c4 d e f |
revert NoteHead.color

once override Stem.transparent = true
c4 d e f |       // 'once' applies to the next note only
```

## Lyrics

A track takes a name of its own: the name of a part or of a named voice is an error (LYS7008). A `lyrics` track is words alone: a score row prints it, and a `singer` line sings it.

What a track follows is **the score's to say**, by ORDER: a `lyrics NAME` row directly below
a staff is that staff's verse (a run of rows stacks as verses), and one verse written once is
placed under every staff of a chorale (`staff alt  lyrics verse`). `lyrics NAME on PART`
follows another part's or a named voice's melody; under another staff it draws **only the
words, at that melody's rhythm**, without engraving the melody — a part sheet carrying the
chorus words. `on` belongs to the row: a definition takes none, and `lyrics NAME on PART { … }`
is an error. Several tracks may follow one part (Japanese and English words, a parody). A row
with no staff above it and no `on` follows the part that names its track when exactly one does
(below), and is otherwise the even-spread lead-sheet row.

```
part melody
section Main {
  melody { c4 d e f | g2 g | }
  lyrics words {
    Hap- py birth- day |
    to you |
  }
}
form { Main }
score { staff melody  lyrics words }
```

Barlines in a lyrics block follow the music rule: every written `|` closes one
bar, the one that OPENS the run included — so `| きら | ひかる |` is one bar
longer than `きら | ひかる`, its first bar carrying no syllables. That leading
`|` is how a verse skips the rest bar the melody opens with.

**A reading** (ruby) is glued to the word it reads, in square brackets: `漢[かん]` prints 漢 and
sings かん — the preview's voice, `lysc wav --singer` and the `.mid`'s lyric events carry the
reading (a `.mid`'s words are as sung); the page, the MusicXML and the LilyPond export keep the
printed word (neither format has a reading). One syllable may carry several: `大[おお]空[ぞら]` prints 大空 and sings
おおぞら, and a stretch with no reading sings as written (`漢[かん]じ`). The brackets must
touch the word: a `[` after a space, a reading with no word before it, an empty or unclosed one
and a `]` on its own are an error on the syllable (LYS4036), which still prints as written;
a reading that is not kana is a warning (LYS4037). A kanji with no reading prints as always
and is not sung — the voice says so once. (VSQX, VOCALOID's format, takes the reading too.)

**Phonemes** fix a word a voice reads wrong — the doubled consonant of 발병, an English stress, a
Chinese word its tables do not know. Write the voice's own symbols last on the syllable, between
`[/` and `/]`, separated by `.`: `발 병[/pp.y.eo.NG/]` prints 병 and a DiffSinger voice sings
pp y eo NG. They follow a reading too: `漢[かん][/k.a.N/]`. The symbols are the voice's — another
singer may not know them, and says which one it lacks. Only the sung voice takes them, on the
syllable's note; VOICEVOX reads the word. An unclosed one, one that is not last, an
empty one (`[/pp..y/]`) or one with nothing before it is LYS4036. (A space ends the syllable:
`[/pp y/]` is unclosed — write the dots.)

**Expressions** say how the voice sings a word, for the singing engine only — the page draws
nothing. Glue them last on the syllable, after its reading and its phonemes: `ゆ@breathy`,
`漢[かん]@whisper`, `병[/pp.y.eo.NG/]@crisp`, several in a row `き@whisper@breathOut`; on a syllable
inside a word, before its hyphen: `Twin@crisp- kle`. On a verse, after its numbers, they cover every
syllable inside: `verse 2@whisper { … }`; on a lyrics block, glued to its keyword, they cover that
block (and no other block of the track): `lyrics@whisper words { … }`. The words: `breathy` `whisper` (breath), `tense` `relaxed`
(tension), `dark` `bright` (colour) — one of each at a time — and `breathOut` (the end fades into
breath), `crisp` (a clear, longer consonant), `kobushi`, which happen once (on a block, on every
syllable in it). The innermost word of a kind wins — block, then verse, then syllable — other
kinds stack, and `き@ord` sings that syllable without the blocks' words. Any case is read. The sung voice's note carries them (`"expressions"`); the page,
MusicXML, the LilyPond twin, the .mid and the VSQX do not. An unknown word, a note's mark on a
syllable (`ゆ@scoop` — write it on the note), an expression on a note (`c4@breathy` — write it on
the syllable), a word before a bracket, two of one kind or an amount is LYS4088. A syllable that
truly holds an `@` is quoted: `"a@b"`. For an exact amount, an engine's setting on the note:
`c4@sing(breathiness 6)`.

**The language of the words** is `japanese` unless the file says otherwise: `language english`
on a line of its own for the whole file, or on a track, `lyrics en language english { … }`
(the track's wins). The names are `japanese`, `english`,
`chinese`, `korean` and `latin`; another word is an error (LYS4038). The kana check is for Japanese words only.

**Latin is printed and checked, and no voice sings it yet.** A `singer` line on Latin words —
or on words in any language no voice installed on the machine sings — is not an error: where
it is played, that part's **instrument plays instead**, and the editor and `lysc wav --singer`
say so. Which lines have a singer depends on the machine, so the plain check does not say;
`lysc check --singer cantoria FILE` does, with a warning at each line nobody installed can sing
(`docs/CLI_REFERENCE.md`, *check*).

**Who sings** is a top-level line of its own: `singer "diffsinger/Qixuan" on melody sings verse`,
in that order. A score's `lyrics` row prints the words and sounds nothing; only a `singer` line
sings, whether the page shows the words or not. A name with a `/` is a voice. Each line is one
voice: several lines with the same words on one part sing it together.
`male` or `female` is that gender's default voice (each machine's setting, else the first installed
voice of that gender that sings the words' language), `singer sings verse` the part's own default
voice, and the gender before a name (`singer male "diffsinger/TIGER" sings verse`) leaves out of the
editor's offers the voices that say they are the other; another word there is an error (LYS4040).
Leave out `on PART` when the file has one part, or every score prints the words under one part. A
part sings one set of words in a scope (LYS4044): at the top level, or in one score, where a
`singer` line replaces the top level's lines of the same singer (or, with no name, for its part). A voice that cannot be had sings as the default voice of the part's
gender, said once. Between the quotes the editor offers the voices that sing the words' language;
on a `singer "…"`, `Ctrl+Shift+Up` / `Down` step through those voices and `Ctrl+Shift+PageUp` /
`PageDown` go to the first voice of another engine, the chosen voice heard in the preview.

**A part's own words** are named in its header, with no braces: it defines nothing.

```
part sop { instrument soprano  lyrics words }
part ten { instrument baritone lyrics mw }
singer female on sop        // sings the words the part names
```

With no name a `singer` line sings the track its part names; where the part names several that is
an error (LYS4054), and a name is written. Where the part names none, it sings the file's only
lyrics track; with several, it is an error (LYS4042) asking for `sings NAME`. A part may name several tracks, one statement each. A
track a part does not list, named on a `singer` line or on a row for that part, is warned about
(LYS4055), which catches a part printing one track and singing another. A part that lists no track
is not checked. Words themselves (`lyrics NAME { … }`) are not written inside a part (LYS4049).

**Words the file does not write**: `hum` and `solfege` are track names made from the notes, with no
`lyrics NAME { }` block. `singer female on sop sings hum` hums on ん; `singer female on alt sings solfege`
sings the note names, and the row `lyrics solfege` prints them under the notes (`lyrics hum` is an
error, LYS4050: there is nothing to print). Solfege is movable do, in the file's `language`.

**A syllable for every note**: a string where the words are named. `singer female on sop sings "la"`
sings every note on la, and the row `lyrics "la" on sop` prints it under each note. Any syllable can
be written (`"ラ"`, `"ル"`, `"ah"`, `"doo"`), in the script the voice sings; an empty string is an error.

**What a staff sounds** is the score's: `staff PART [hidden] [sounds voice|instrument|both]` (a `tab`
too). With no `sounds` a part a `singer` line sings is a voice, any other its instrument; two staves
of one part add up. `hidden` sounds the part and draws nothing. A part with no `staff` in the
score does not sound.
An `@breath` on a sung note is a breath: the singer stops a little early, and the next note starts on its beat; `@caesura` the same. Dynamics, accents and hairpins set how loud the voice is, and a grace note is sung on the syllable of its note.

**An elision** — two syllables under one note — is a `~` glued between them, as in LilyPond:
`Glo- ri~a in ex- cel- sis` sets "ri" and "a" on one note and prints them joined by an
undertie (ri‿a); `wa~o~a` joins three. It counts as one syllable and may carry its hyphen
(`ri~a-`). MusicXML writes it as two `<text>`s with an `<elision>` between them and reads
it back; the LilyPond twin writes the undertie. A singing voice is given the pair as one
syllable, and the VOCALOID export writes both syllables' phonemes on the note. A `~` with a space on either
side is the melisma below.

**Melismas** follow LilyPond's `\lyricsto`. A **slur** or a **tie** makes one on its own:
the syllable on the slur's first note is sung over every note up to the one that closes
it (and a tied note takes no syllable), so the next syllable lands after the slur.
`__` draws the extender line and takes **no** note; `_` takes one note without a
syllable, holding the previous one over it — and draws the extender line under it, as
LilyPond's `__ _` does (LilyPond's lone `_` draws none). A standalone `~` holds the previous
syllable over one note the same way **without** the line — the usual choice for a melisma
on a short note, and for Japanese, where each kana is its own syllable. **To hold a vowel,
write `_` (or `~`)**: a singing voice sings a note with no syllable of its own only where a
`_`, a `~`, a slur or a tie holds it, and rests on every other — the notes left after a bar's
last syllable, the bars the words do not write, a bar written empty (`| |`), a quoted blank
(owner's decision 2026-12-01; until then such notes carried the last vowel on):

```
part melody
section Main {
  melody { a'4 b8 a f2 | a4 b8 a f2 | }
  lyrics words {
    そ ら _ は |     // ら held over the next note, with a short line
    そ ら ~ は |     // the same, no line
  }
}
form { Main }
score { staff melody  lyrics words }
```

```
part melody
section Main {
  melody { c4( d e) f | c4 d e f | }
  lyrics words {
    la __ lu |       // lu on f
    la _ lu li |     // la on c, d held, lu on e, li on f
  }
}
form { Main }
score { staff melody  lyrics words }
```

**Verses** — the words for each time a section is sung — are written as `verse N { … }`
blocks: `verse 1 { syll syll | … }`. The number names the time through (a play of the section
in the form) and prints as the stanza number `1.` before the words. A list or a range covers
several times (`verse 1,3 { }`, `verse 1-2 { }`); a leading `~` keeps the words and hides the
number (`verse ~1 { }`). Where the words go follows from the form, and the number is never a
line: under a `|: B :|` repeat the section is printed once, so its verses stack under it in
order; a section the form sings again written out (`Verse Verse`) takes each verse at its own
printing, on the first line under the staff, with its number before it — `2.` before the
second printing's words. Words written with no `verse` are sung every time. The word `verse`
is contextual (a syllable elsewhere, and a legal track name). `[` and `]` mean nothing in a
lyrics block (the former verse spelling `[1. … ]` is not read).

```
part melody
section A { melody { c4 d e f | } }
section B {
  melody { g4 a b c | }
  lyrics words {
    verse 1 { up up up up | }
    verse 2 { down down down down | }
  }
}
form { A |: B :| }
score { staff melody  lyrics words }
```

## Music Marks

### Rehearsal Marks

```
c4@mark("A") d e f |
```

A `@mark` is the score's, not the note's: it stands at the bar its note is in, whichever
note carries it. One mark is engraved at a bar, so a `@mark` written at the bar a `form`
section's label opens is not printed — the label is — and the mark warns (LYS4021), as
LilyPond keeps the first `\mark` of a moment and discards the second. Drop the `@mark`, or
hide the label with `~Name` in the form (or `layout { sectionLabels none }`).

Written in one part, a `@mark` is on every score that shows the piece: once above the system
in a full score, and on the sheet of a part that does not write it (`score violin2 { staff
v2 }`) — as LilyPond's RehearsalMark is the Score's and prints in every extracted part. A
`tempo` written inside one part's music is the same. A tempo word's line — `@rit`, `@accel`,
`@rall`, `@textSpan("poco rit.")` — belongs to its staff in a score of several staves; on a
one-staff part sheet the line of a part the sheet does not show is printed too, over the
sheet's own notes, unless its part writes one in that bar. (The page only, for now: a part
sheet's LilyPond twin and MusicXML do not carry another part's mark or line.)

### Navigation Marks

A navigation mark is **bare**: it is written between the section names of a `form`, or at a
bar line of a section's music when the landmark falls inside a section
(`c4 d e f | segno g4 a b c' |`) — never as a note modifier (no `@`) and never in a
`phrase` (LYS1034). Either way it is the score's mark: every part follows it, and
the route reads the form's marks and the music's as one set. In the music it stands on a bar
line; with notes on both sides of it in its bar it is an error (LYS1071). In the form, a mark
stands at the section boundary it is written at. In both places a text (`fine`, `dc`, `ds`, `to coda`, the
`al` forms) hangs to the bar's left, at the end of the section just played; a sign (`segno`,
`coda`) sits to its right, at the start of the next — as LilyPond aligns `JumpScript` and
`SegnoMark`/`CodaMark`. A text after the last section is drawn at the final bar.

```
form { segno A B to coda C ds al coda coda D fine }
```

The words are how a `form` names the route: `form { A segno B to coda C ds al
coda coda D }`. A jump text in a form whose landmark is missing warns (LYS4025) and says what
the MIDI does instead: a `ds` with no `segno` before it is not followed, an `al fine` with no
`fine` on the replayed stretch replays to the jump and ends there, an `al coda` with no
`to coda` on it replays to the jump, and one with no `coda` after the jump resumes right
after it.

### Display switches — `layout { }`

```
layout {
  markTempo stacked        // the default: LilyPond's arrangement
  barNumbers lines         // the default: a number at the start of every line but the first
  accidentals default      // the default: the 18th-century style
  sectionLabels boxed      // the default: the section's name in a frame
  sectionLabelAlign center // the default: a mid-line name centred on its bar line
  partCombineText true     // the default: a combinedStaff prints a2 / Solo
  chordQualities symbols   // the default: C°, C+, Cø, C°7 — LilyPond's own
  minorChords upper        // the default: Am, Am7
  chordDiagrams written    // the default: a chord with a written or listed shape draws its diagram (`all`: EVERY chord)
  chordTuning guitar       // the default: chords no fretted part owns draw guitar diagrams (a fretted part: its own)
  voltaBracket all         // the default: an ending's bracket covers every bar of it
  Stem.thickness 1.3       // the default: the line thicknesses and stem length (below)
}
layout chart {
  markTempo beside         // the chart's: "[Chorus] ♩ = 132" on one line
  barNumbers every 4       // a number on every fourth bar, wherever it stands
  accidentals modern       // Kurt Stone's: cancelled in other octaves and the next measure
  sectionLabels plain      // the name with no frame (LilyPond's own picture)
  sectionLabelAlign left   // its left edge on the bar line, clear of the bar before
  partCombineText false    // no a2 / Solo words
  chordQualities words     // Cdim, Caug, Cm7(♭5), Cdim7, Cmaj7 — spelled out
  minorChords lower        // a, a7 — a lowercase root, no m
  chordDiagrams none       // no chord diagrams at all, even for written shapes
}
score  { staff melody }                 // the file's default
score parts { layout chart  staff melody }   // this score's own
```

The score-wide **display switches**: closed vocabularies that pick one of a few drawings,
with no unit and no grob scope. The block takes the two tiers `fonts` / `paper` take — one
unnamed block per file is the default, a named block is a per-score declaration a score
references (and may override in part: `layout chart { barNumbers none }` inside the score).
It is not an `override` (which reads a `once` / section scope a whole-score switch would
silently ignore) and not `paper` (a quantity with a unit — a length, `raggedRight` — is the
page's and stays there).

**The line thicknesses and the stem length** (2026-10-05) — the block's one family of
NUMBERS: how the score is engraved rather than which drawing it picks, score-wide like
LilyPond's `\layout { \context { \Score \override … } }`. The dotted keys name a grob and
its property, glued (`Stem.thickness`, not `Stem . thickness`); `lysc --set` takes the same
keys (`--set Stem.thickness=1.5`, and `LedgerLine.thickness=1.0,0.1` with a comma).

| Key | Default | Means |
|-----|---------|-------|
| `lineThickness` | 0.1 | the line every other one is a multiple of, in staff spaces |
| `StaffLine.thickness` | 1.0 | the staff's lines, in line thicknesses — and, as in LilyPond, every line stated in them follows: stems, ledger lines, ties, slurs, hairpins, brackets. The bar lines read `lineThickness` alone and stay |
| `LedgerLine.thickness` | 1.0 0.1 | ledger lines: staff line thicknesses, plus staff spaces |
| `LedgerLine.lengthFraction` | 0.25 | how far a ledger line reaches past its note head on each side, in that head's widths (a black head's ledger is 1.96 staff spaces long, at 0.4 it is 2.35). The notes are spaced as before, as in LilyPond |
| `Stem.thickness` | 1.3 | stems, in staff line thicknesses |
| `Stem.lengthFraction` | 1.0 | every stem's length, beamed or not, times this (a grace note's and a cue's keep their own) |
| `Beam.thickness` | 0.48 | beams, in staff spaces — the beams are placed for it, as LilyPond places them |
| `Beam.damping` | 1 | how much a beam's slope is flattened, as LilyPond's: the slope stays under 0.6 / this (staff spaces per staff space); 0 leaves it undamped, 10000 or more lays every beam flat |
| `Dots.padding` | one dot's width (0.45) | the gap between a note or rest and its first dot, in staff spaces; set, it is the same for a grace note's smaller dots. The notes make room for it, as in LilyPond |
| `Accidental.rightPadding` | 0.15 | the gap an accidental keeps from its note head beyond a fixed 0.2, in staff spaces (0.35 in all by default); chords' and two voices' accidentals too. The notes make room for it |
| `NoteHead.scale` | 1.0 | the note heads' size, a factor (1.15 is 15% larger). Everything that hangs on a head follows it, as in LilyPond: stems stand on its edge, ledger lines reach past it, dots, accidentals, ties and slurs keep their gaps from it, and the notes make room for it. A grace note's head keeps its own size; a cue's is both smaller and scaled. Stems, flags, beams, dots, accidentals and rests keep their size |
| `BarLine.thinThickness` | 1.9 | thin bar lines, in line thicknesses |
| `BarLine.thickThickness` | 6.0 | thick bar lines, in line thicknesses |
| `cueSize` | -4 | a `cue { }`'s size, as LilyPond's font-size step, -8 to 0: -4 is 0.63 of the staff's size (LilyPond's CueVoice), -3 is 0.71, -2 is 0.79 (about a Sibelius part's cue), -1 is 0.89. Everything the cue prints follows — heads, stems, flags, beams, rests, dots, accidentals and its clef |

Each takes a positive number with no unit (`LedgerLine.thickness` two, not both 0;
`Beam.damping`, `Dots.padding` and `Accidental.rightPadding` may be 0; `cueSize` is the one
written with a sign, `cueSize -2`). The
`.ly` twin writes them as those overrides (`\override Stem.thickness = #1.5`,
`line-thickness = 0.6\pt`; `NoteHead.scale 1.1` as
`\override NoteHead.font-size = #(magnification->font-size 1.1)`; `cueSize -2` as the
`\CueVoice` context's `fontSize = #-2` with its stems' and beams' `length-fraction`).

**`markTempo`** — a boxed section label (a `form` section's name, a `@mark`) and the metronome
mark standing at the **same bar** are arranged one of two ways. `stacked` is LilyPond's:
the label break-aligns to the key/clef column and the tempo to the meter column, each on
its own anchor, and where their inks meet the label stacks over the tempo. `beside` is the
chart's one line: the label's box stands at the line-start edge and the tempo sits to its
right, its digits on the label's own baseline — a Lily#-own arrangement, chosen as an
option (2026-09-02). A mid-line label is centred on its bar and a mid-measure `tempo` keeps
its note column under either. The `.ly` twin has no spelling for `beside` and warns; the
page is the reference. (The key names the pair it arranges, the mark and the tempo; the
font *group* that faces them is `fonts { marks "Georgia" }`.)

**`barNumbers`** — which bars carry a printed number, in LilyPond's own vocabulary.
`lines` (the default) is LilyPond's: the first bar of every line after the first. `none`
prints no numbers (`\remove Bar_number_engraver`). `every N` prints every bar whose number
is a multiple of N wherever it stands in the line, and **only** those — under `every 2` a
line opening on bar 3 opens with no number, exactly as LilyPond's
`every-nth-bar-number-visible` prints it. N is a whole number of at least 1 (`every 1`
numbers every bar, the first included). The twin writes the same LilyPond words into its
`\layout` block.

**`accidentals`** — which notes carry a printed accidental: LilyPond's `\accidentalStyle`
table, for the styles whose context is the staff.

| word | LilyPond | what it does |
|---|---|---|
| `default` | `default` | 18th-century: an alteration holds to the bar line, in its own octave |
| `modern` | `modern` | Kurt Stone's: also cancelled in other octaves and in the next measure, and no restore-natural |
| `modernCautionary` | `modern-cautionary` | `modern`, with the accidentals it **adds** printed in parentheses |
| `forget` | `forget` | nothing is remembered — every note is read against the key signature |
| `noReset` | `no-reset` | the bar line resets nothing; an accidental holds until overridden |

LilyPond's `voice`, `piano` and `choral` families name a Voice / GrandStaff / ChoirStaff
**context**, which a score-wide switch has no way to name, and its `neo-modern`,
`teaching` and dodecaphonic families need rules of a different kind — they are absent
rather than approximated, and a style the table does not hold is refused at the word. The
`.ly` twin writes `\accidentalStyle modern` at the head of each part's music, where the
function's own default context is the staff.


```
key d major
c'4 d e f | clef tenor fis,,1 |   // the F♯ in tenor clef is written with its ♯
```

**`sectionLabelAlign`** — where a mid-line section name stands on its bar line. `center` (the
default) centres it there, as LilyPond's `RehearsalMark` (the twin's `\mark`) is, so half of
it stands over the end of the bar before. `left` puts its left edge on the bar line —
LilyPond's own `SectionLabel` — so a mark over the last note before it (a bend's "full")
stands beside the name rather than under it. A name that opens a line stands alike either way.

**`sectionLabels`** — how a `form` section's name is drawn. `boxed` (the default) is the
frame Lily# has always drawn, and it is Lily#-own: LilyPond's `SectionLabel` grob draws the
bare string, and the twin reaches Lily#'s picture by writing `\mark \markup \box`. `plain`
drops the frame and engraves the name alone — which **is** LilyPond's own picture — and the
twin then writes `\mark \markup` with no `\box`; the label narrows by the frame's padding on
both sides and sits on its own baseline, so a neighbouring symbol moves in with it. `none`
engraves no section names at all — the part sheet's answer — and the twin then writes no
`\mark` either. It is a **display** switch: the form still plays the section, and MIDI /
MusicXML are untouched.

**`partCombineText`** — whether a `combinedStaff` prints `a2` / `Solo` / `Solo II`. `true`
is the default and LilyPond's; `false` is its `printPartCombineTexts = ##f`, which the twin
writes. With the words off no text item is made at all, so nothing is drawn and nothing is
reserved. The **combining** is unchanged — this switch is the words, not the merge.

**`chordQualities`** — *not* the same question as `chords NAME as names|roman`. That clause
says **which quantity** a row shows (the absolute chord, or its degree in the key) and is
written per row, because one score writes both at once — `chords prog as roman` above
`chords prog as names` is how a track is shown two ways. This key says how the **quality**
of whatever the row shows is spelled, for the whole score. The two compose: a degrees row
is unchanged by it, since a Roman degree already spells those qualities its own way.

How a chord's **quality** is spelled after the root. `symbols` is the **default** and is
LilyPond's own picture: the four qualities its exception table names print `C°`, `C+`,
`Cø`, `C°7`, and a major seventh prints its drawn triangle — with its number after it
(`C△7`, `C△9`, `C△13`; LilyPond prints the triangle alone for the seventh). Every
other quality keeps its word. `words` spells the qualities out
instead — `Cdim`, `Caug`, `Cm7(♭5)`, `Cdim7`, `Cmaj7` — the lead-sheet convention. How the rest of a name is built — the number, the
parentheses, `add`, 6/9 — is the same under both words: see *Chord Names*.

**`ottavaLine`** — how an ottava's line is drawn: `dashed` (the default and LilyPond's: dashes
and a hook at its end) or `wave` (a wavy line with no hook, as in old prints; the twin writes
`OttavaBracket.style = #'trill` and `edge-height = #'(0 . 0)`). It is the whole score's, and the
line's room follows its shape. `lysc --set ottavaLine=wave` takes it too.

**`restStyle`** — which quarter rest is drawn, LilyPond's `Rest.style`: `default` (the modern
one), `classical` (a mirrored eighth rest) or `z` (a z with a knob at each end, an old French
print's). The quarter rest alone changes — every other duration, and a multi-measure rest,
keeps its glyph — and the notes after it, its dots and a two-voice bar's rests are placed for
the chosen glyph's own box, as LilyPond places them (`z` is 1.125 wide and 1.64 tall against
the modern 0.95 by 2.81, so a lower voice's rest under a chord stands half a space higher). It
is the whole score's; the value, the MIDI and the MusicXML are unchanged. The twin writes
`\override Rest.style = #'z`; a SMuFL music font draws its own `restQuarterOld` /
`restQuarterZ`. `lysc --set restStyle=z` takes it too. LilyPond's mensural styles are not
offered.

**`headStyle`** — which half-note head is drawn: `default` (the modern one) or `old` (a
19th-century engraver's, after an 1879 print: a thick, steeply tilted oval whose hole is only a
thin slit). The half and the dotted half alone change; the whole note, the breve and a styled
head keep theirs. The old head stands in the modern head's box, with its stem at the same place,
so nothing on the page moves. It is the whole score's; the value, the MIDI and the MusicXML are
unchanged. Lily#'s own shape: LilyPond has no such head, so the twin writes nothing, and a SMuFL
music font draws the same outline. `lysc --set headStyle=old` takes it too.

**`clefStyle`** — which G and F clefs are drawn: `default` (the modern ones) or `old` (the same
19th-century engraver's: the G clef's lower curl smaller, the F clef's two dots close together
near its body, the small change F clef the same clef made smaller, as dark). The line-start clefs, the
change clefs and a cue's clef change; the C, percussion and tab clefs keep theirs, and an octave
clef's 8 stays where it is. Each old clef stands in the modern clef's box, so nothing on the page
moves. It is the whole score's; the MIDI and the MusicXML are unchanged. Lily#'s own shapes: the
twin writes nothing, and a SMuFL music font draws the same outlines. `lysc --set clefStyle=old`
takes it too.

**`tremoloBeams`** — how a two-note tremolo's beams (`repeat tremolo 12 { a64 b }`) meet its
stems: `gapped` (the default and LilyPond's: the beams stop short of the stems, so the figure
is not read as an ordinary beam) or `joined` (the beams reach both stems, as in old prints,
where the figure looks like two notes under a thick beam). A whole-note pair's beams then run
from one head to the other. It is the whole score's; the notes' values, the spacing, the MIDI
and the MusicXML are unchanged. The twin writes `\override Beam.gap = #0`.
`lysc --set tremoloBeams=joined` takes it too.

**`minorChords`** — whether a chord with a **minor third** prints an uppercase root with
its `m` (`upper`, the default and LilyPond's) or a lowercase root with the `m` dropped
(`lower` = LilyPond's `chordNameLowercaseMinor`, which the twin writes on the `ChordNames`
context). The test is the third, so a diminished chord lowercases too and a `sus` chord
never does; the slash **bass** keeps its capital, as LilyPond's does. Measured with both
keys set, Lily# spells `c°` `C+` `cø` `c°7` `a7/C` — character for character what LilyPond
prints for the same chords, and with the default vocabulary the chord row lands on
LilyPond's own distance from the staff to the digit. Neither key reaches MIDI or MusicXML —
a `<harmony>` carries the chord as data, and asks for the words.

**`chordDiagrams`** — WHICH chords of the score draw a **chord diagram**: `written` (the
default) — a chord with a shape, WRITTEN at it (`G(320003)`, `@chord(G 320003)`,
`diagram(x32010)`; *Chord Diagrams*) or LISTED in the file's `chordShapes { }` table, draws it,
and a name alone draws none; `all` — EVERY chord name draws a diagram, its written or listed
shape else the usual one; `none` — no diagram at all, written shapes included, so the same
source makes a piano score and a guitar score (an `@diagram(…)` is no exception). One word:
the tuning is `chordTuning`, the capo the top-level `capo N` and the shapes the top-level
`chordShapes { }`.

**`chordTuning`** — the tuning the chord diagrams of chords with NO fretted part draw on (a
chords row's, a piano's, a singer's): a tuning word — the words a tab's `tuning` takes
(`guitar`, `ukulele`, `mandolin`, `guitarDropD`, `bass`, …); `guitar` when unset. A fretted
part's chords take its own instrument (the part an `@chord`'s note is in, the staff a row
stands over) — see *Which tuning* under *Chord Diagrams*.

The **shape table** (`chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }`) and the
**capo** (`capo 3`) are the piece's data, written once at the top level, beside `time` and
`key` — see *Listed chords* and *A capo* under *Chord Diagrams*.

**`chordNames`** — what a chord name shows in a score with a capo: `shape` (the default) the
name of the shape the player presses (`C` for a sounding E♭ at capo 3), `sounding` the sounding
chord's name (`E♭`), `both` the sounding name with the pressed one in brackets (`E♭ (C)`).
Without a capo the three print the same name.

**`chordList`** — `true` puts the chords the score uses, each with its diagram, at the head
of the score under the title: every chord once in order of first appearance, in centred rows
of even counts — see *The chord list* under *Chord Diagrams*. `false` (the default) draws none.

**`compressRests`** — `true` engraves whole-bar rests written one after another (`R1 | R1 | R1`,
typically one per section of a part that sits out) as ONE rest with its count, as `R1*3` would
be. A run stops where something stands between two rests: a section label, a rehearsal mark, a
tempo or another mark, a volta, a bar line other than the plain one, a `break` / `noBreak`, a
key / time / clef change, or anything written on the later rest (`R1@p`); the first rest of a
run may carry its own `@fermata` or dynamic. In a score with several staves a bar joins the run
only where every staff rests. `false` (the default) keeps each written rest its own, as
LilyPond does — its `\compressMMRests` compresses one written `R1*N` but never joins rests
written apart, so the twin joins them with a small music function of its own.

**`voltaBracket`** — how far a form ending's volta bracket reaches: `all` (the default)
covers every bar of the ending; `line` stops at the end of the system the bracket starts in;
a whole number `N` covers the ending's first N bars (all of it when the ending is shorter,
continuing across a system break when N reaches past it). One ending overrides it with
`@voltaBracket(…)` after its `]`: `[1. B C]@voltaBracket(2)`. A bracket cut short always ends
straight — the hook means "the ending ends here" (see *Volta Repeats*). A bad value is the
ordinary layout error (`'Line' is not a value of 'voltaBracket'. Values are case-sensitive:
write 'line'.`); on an ending it is the ordinary annotation warning (LYS1008) and the layout's
value applies.

The keys are case-sensitive — `barnumbers` is refused with "write 'barNumbers'" — and so
are the value words. Neither
is a reserved word (`part markTempo { … }` compiles). An unknown key is an error, a key set
twice warns (the last wins), and a brace inside the block is refused.

### Text Spanners

A text spanner runs from its start to the `@!` that ends it, and **the end is required**:
a spanner nobody closes draws nothing at all — not its dashed line and not its word — and
says so (LYS4018). That is LilyPond's own answer (a `\startTextSpan` with no
`\stopTextSpan` is dropped, never shortened), and it is what makes the length on the page
always a length you wrote.

```
c4@rit d e f@!rit |                 // Ritardando over four notes
c4@accel d e f | g@!accel a b c |   // Accelerando over five
c4@rall d e f@!rall |               // Rallentando

c4@textSpan("poco rit.") d e f@!textSpan |   // any word you like
c4@textSpan d e f@!textSpan |                // no word: a bare dashed line
```

`@rit`, `@accel` and `@rall` are shorthand for `@textSpan("rit.")` and its siblings —
nothing else about them differs: they are printed, not played, and the MIDI's tempo changes
only at a `tempo`. **A spanner is closed by the name it was opened with**:
`@rit … @!rit`, `@textSpan("…") … @!textSpan` — `@rit … @!accel` is an error (LYS4032) whose
quick fix writes the right name. One spanner is open at a time in a voice, and a spanner does
not carry from one voice into another. (The guitar lines — `@palmMute`, `@letRing`, `@barre(N)`,
under *Guitar Bends, Lines and Technique Letters* — are text spanners of their own: each runs
beside the others and beside a `@rit`.) MusicXML writes a text spanner as its word and
`<dashes>`, from its note to the end of the note that carries the `@!`, and reads it back.

### Ottava Brackets

Like a text spanner, an ottava **must be closed** — an unclosed one draws no bracket at
all, and the notes under it are not transposed, and it says so (LYS4018). The four lines are written
by the label they print — `@8va` (an octave higher), `@8vb` (an octave lower), `@15ma`, `@15mb`
(two octaves) — and each is closed by the name it was opened with (LYS4032 otherwise): `@8va` …
`@!8va`. A new start while one is open changes the octavation, and the end then closes the last one.
(One spelling, the one the page prints.)

The end is written on the **last note under the line** (owner's decision 2026-10-28): in
`c4@8va d e f@!8va` all four notes are moved, and the bracket stops just after f. An end on
a bar's last note keeps the whole bar under the line. (LilyPond writes `\ottava #0` before the next
note instead; the LilyPond export does that.)

```
c4@8va d e f@!8va |                  // an octave higher
c4@8vb d e f@!8vb |                  // an octave lower
c4@15ma d e f@!15ma |                // two octaves higher
c4@15mb d e f@!15mb |                // two octaves lower
```

⚠️ There is no `@loco`: the end is the mark — LilyPond has no `loco` command either (the
word is in its glossary and nowhere else). Write the end, `@!8va` (the name the line opened with).

### Pedal Markings

Each pedal is **one span**, opened by its name and closed by `@!` — the same rule as a text
spanner and an ottava. A pedal nobody releases draws nothing at all, and says so (LYS4018).

A **pedal change** — release and press again on the same note, LilyPond's
`\sustainOff\sustainOn` — is simply the pedal's name again while it is down: a second
`@sustain` releases and re-engages, and the bracket draws its notch there. The span stays
open until the one `@!sustain` that ends it. (Both marks on one note, `@!sustain@sustain`,
mean the same and engrave the same.)

A pedal — or any span — that ends **when a block is over** takes its ending mark on the
block's closing brace: `repeat tremolo 12 { <fis b>64 dis' }@!sustain` lifts when the tremolo
has been played, `tuplet 3/2 { d8 e f }@!cresc` ends the crescendo with the tuplet. It is the
same as an empty chord after the block, `} <>@!sustain`, which takes no time. The same empty
chord holds the pedal through a LAST note: `a,1 <>@!sustain |` lifts as the note ends, where
`a,1@!sustain` lifts as it is struck and leaves the final chord dry. Only ending
marks (`@!…`) are written there; `}@f` is an error that says to write `} <>@f`.

The drawing is a part property: `part lh { clef bass pedal text }` picks "Ped. … *",
`pedal bracket` (what a part without the property draws) or `pedal mixed` (text at the
start, bracket for the hold).

The three pedals are told apart (2026-11-13). An unlabelled bracket reads as the damper pedal,
so the plain bracket is the **sustain** pedal's alone:

| part's `pedal` | `@sustain` | `@sostenuto` | `@unaCorda` |
|---|---|---|---|
| `bracket` (the default) | a bracket | "Sost. Ped." and then the bracket line | the words "una corda" … "tre corde" |
| `text` | "Ped." … "*" | "Sost. Ped." … "*" | "una corda" … "tre corde" |
| `mixed` | "Ped." and the line | "Sost. Ped." and the line | "una corda" and the line |

The default row's last two are LilyPond's own defaults for those pedals (`pedalSostenutoStyle
'mixed`, `pedalUnaCordaStyle 'text`) with LilyPond's strings; the twin sets the three styles so.
With two pedals down at once the words stand on rows of their own, the una corda nearest the
staff, clear of each other and of the lines. In the MIDI each pedal is its own controller —
sustain 64, sostenuto 66, una corda (soft) 67 — down and up at the onset of the note that
carries the mark. Inside a two-note tremolo (`repeat tremolo 12 { a64 b64@!sustain }`) the mark
is one change, where its note's head stands on the page: the first note's at the tremolo's
start, the second's at its half. MusicXML writes `<pedal type="start|sostenuto|stop">` with the `line` / `sign`
of the picture, and the una corda as its words with `<sound soft-pedal="yes|no"/>` (MusicXML's
`<pedal>` has no soft type).

```
c4@sustain d e f@!sustain |           // Sustain pedal
c4@sustain d e f | g4@sustain a b c@!sustain |   // pedal change on g
c4@sostenuto d@!sostenuto |           // Sostenuto pedal
c4@unaCorda d@!unaCorda |             // Una corda pedal
c4@unaCorda d@treCorde |              // the same release, written as the word it prints
```

### Trill Spanners

The end is written on the **last trilled note** (owner's decision 2026-10-28), and the wavy line
runs to the next note — to the bar line when that note ends its bar. A new `@trillSpan` ends the
one running, so a chain needs no `@!` between its trills.

```
c4@trillSpan d e@!trillSpan f |      // c, d and e trilled; the line stops before f
c4@trillSpan d e@trillSpan f@!trillSpan |   // two trills: c-d, then e-f
```

MusicXML writes the start as `<trill-mark/>` and `<wavy-line type="start"/>` on its note and the
end as `<wavy-line type="stop"/>` on the last trilled note, and reads both back.

## Glissando

```
c4@glissando d |      // Glissando from C to D
```

## Arpeggio

```
<c e g>4@arpeggio              // Arpeggiate chord: a wavy line left of it
<c e g>4@arpeggio(bracket)     // A bracket instead: the notes together, not rolled
<c e g>4@arpeggio(up)          // The wavy line with an arrow head at its top: roll upward
<c e g>4@arpeggio(down)        // ...with the arrow head at its bottom: roll downward
```

The arrowed arpeggio is the plain one with its top (or bottom) end an arrow head: the same
length, the same place, the same room in the bar — on a staff, on a tab, and on a single note.
A bracket is not rolled, so it takes no direction: `@arpeggio(bracket up)`, both directions, or
one written twice is reported (LYS1008) and the mark is ignored. LilyPond gets
`\once \override Arpeggio.arpeggio-direction = #UP` (what `\arpeggioArrowUp` sets, for that
chord alone); MusicXML gets `<arpeggiate direction="up"/>` on every note of the chord, and the
import reads it back.

### Across both staves of a grand staff

```
section A {
  rightHand { <c' e' g'>2@arpeggio(cross)  c''2@arpeggio(cross) | }
  leftHand  { <c e g>2                     <c, g, e>2 | }
}
score { grandStaff { staff rightHand  staff leftHand } }
```

`@arpeggio(cross)` is written on the **upper** staff's chord (or single note): **one** wavy
line runs from it down through the chord or note that begins at the same moment on the staff
directly below it in the same `grandStaff`. The lower staff writes nothing. The line stands
left of whichever of the two chords, with its accidentals, reaches further left, and both
columns keep the room for it.

`@arpeggio(cross bracket)` (the two words spaced, in either order) is one bracket across both
staves. `@arpeggio(cross up)` / `@arpeggio(cross down)` is the one wavy line with an arrow head
at its top, on the upper staff, or at its bottom, on the lower.

With nothing to run down to, the arpeggio is drawn on its own chord and a warning (LYS4064)
says why: the part is not in a `grandStaff`, it is the grand staff's lowest staff, or the
staff below begins nothing at that moment (a rest, a held note, another rhythm). A word other
than `up`, `down`, `bracket` and `cross`, or one of them twice, is reported (LYS1008) and the
mark is ignored.

Arpeggios are not played as a roll. LilyPond gets `connectArpeggios` (or
`connectChordBrackets`) set once at the chord with `\arpeggio` on both staves; MusicXML gets
`<arpeggiate>` on the notes of both staves with one `number`.

## Figured Bass

```
c4@figuredBass(6) d@figuredBass(6 4) e@figuredBass(5 3) |
```

A change of figure over one held note is a comma between the groups:

```
a2@figuredBass(4, 3) g2@figuredBass(6) | a2.@figuredBass(6 4, 5 3, 7) g4 |
```

The comma divides the note's length into equal parts, one group each: `(4, 3)` on a half note
is 4 on the first quarter and 3 on the second; three groups are thirds. A later group stands
at its moment inside the note, and the bar is spaced for it (as LilyPond spaces
`<4>4 <3>4` under `a2`). MusicXML gets one `<figured-bass>` a group, each with its
`<duration>`; the LilyPond twin writes figure-mode durations.

One annotation a note: a second `@figuredBass` on the same note is an error (**LYS1067**) —
write the comma form, not `a2@figuredBass(4)@figuredBass(3)`. The comma form on a grace note is
an error too (**LYS1068**: a grace note has no length to divide), and an empty part
(`@figuredBass(4,)`) is an unknown group (LYS1008).

## Chord Names

Written as they print — an UPPERCASE root, `#`/`b` (or `♯`/`♭`), a bare quality (`C`, `Am`,
`G7`, `F#m`, `Bb7/D`; altered tensions spell `+`/`-`, `Gm7-5`, or sit in parentheses,
`G7(b9, #11)`):

```
c4@chord(C) d@chord(Dm) e@chord(Em) f@chord(F) |
```

Every printed spelling of a quality is read as the one chord it names, and the page prints the
canonical name: `CΔ7`, `C△7`, `CM7`, `CMa7`, `CMaj7` are Cmaj7; `Cø7`, `CØ7`, `C07` are Cm7♭5;
`C°7`, `Co7` are Cdim7; `C+`, `C+7`, `C+maj7` augmented; `C-7`, `Cmi7`, `CMI7` are Cm7 (a `-`
straight after the root is the minor third; `C-5` is refused — write `C(b5)`); `C7no3` is
C7omit3. Inside the parentheses spaces and commas both separate: `C7(b9, #11)`, `Cm7(b5)`,
`C(add9)`, `C7(omit3)`, `Cm(maj7)`, `C7(alt)`; a bare number is the extension when the quality
has a seventh (`C7(9)` = C9, `Cmaj7(9)` = Cmaj9) and an added tone otherwise (`C(9)` = Cadd9,
`C6(9)` = C69). A `b`/`#` glued after a letter or digit inside the quality stays refused
(`C7b9`, `Cm7b5`): write `C7(b9)` or `C7-9`.

**How a symbol prints** — the common jazz spelling (owner's decision 2026-11-13; until then
LilyPond's Ignatzek names, which printed a chart's `C7(#9, b13)` as C7♯9add♭13). However it was
written, one tone set has one printed name, built by these rules:

| rule | written | prints |
|---|---|---|
| the highest unaltered extension names a seventh chord | `C9`, `C7(13)`, `C7add13`, `Cm7add11` | C9, C13, C13, Cm11 |
| …whatever is altered under it | `C13(b9)`, `C13(#11)`, `C9(#11)` | C13(♭9), C13(♯11), C9(♯11) |
| a major seventh: the triangle, then the number | `Cmaj7`, `Cmaj9`, `Cmaj13`, `Cm(maj7)` | C△7, C△9, C△13, Cm△7 |
| the alterations ♭5 ♯5 ♭9 ♯9 ♯11 ♭13, ascending, in one pair of parentheses | `C7(#9, b13)`, `C7-5`, `Bbmaj7(#11)`, `C7(b9, #11, b13)` | C7(♯9♭13), C7(♭5), B♭△7(♯11), C7(♭9♯11♭13) |
| `add` only without a seventh: bare after the root, in the parentheses elsewhere | `Cadd9`, `Cm(add9)`, `Cadd11`, `Cadd2` | Cadd9, Cm(add9), Cadd11, Cadd2 |
| a sixth with a ninth is the 6/9 chord | `F6(9)`, `F69`, `F6/9`, `F6/9/A` | F6/9, F6/9, F6/9, F6/9/A |
| unchanged: the signs, `alt`, the power chord, the sus names; an omission prints nothing | `Cdim`, `Caug`, `Cm7-5`, `Cdim7`, `C7alt`, `C5`, `C7sus4`, `C13sus4`, `C7omit3` | C°, C+, Cø, C°7, Calt, C5, C7sus4, C13sus4, C7 |

The 6/9's slash stands inside the raised run between two digits; a slash **bass** is a note
letter on the root's line (`F6/9/A`), so the two cannot be read for each other, and `F6/9` is
read back as `F69`. Under `chordQualities words` the triangle is the word (`Cmaj7`, `Cmaj9(♯11)`,
`Cm maj7`) and the signs are `dim`, `aug`, `m7(♭5)`, `dim7`; everything else is the same. The
notes a chord plays, its MusicXML `<harmony>` (kind and degrees) and its diagram are the tones'
and did not change; the LilyPond twin hands LilyPond the tones, and LilyPond prints **its own**
names there (C7♯9add♭13, C6add9, C△) — `chordNameExceptions` could carry the page's names only
as one hand-set markup per tone set, which would not be LilyPond's picture either.

A symbol that is no chord — refused, or a quality Lily# does not know — is warned wherever it
is written, with the fix: in an `@chord` it names nothing and is ignored (LYS1008); in a
`chords` row it prints as written and plays only its root (LYS1053).

An `@chord(…)` on a `<…>` chord names that chord, so a member that is not a tone of the name is
noted — as information, not a warning: a voicing may hold a tension its name leaves out
(`<c' f' g'>4@chord(C)`: "f is not a tone of C: the chord's notes spell Csus4", with a quick fix
that writes `@chord(Csus4)`; LYS1054). Tones the name has and the chord leaves out are not noted
(a voicing leaves out the fifth, the root), nor the notes of a single note's `@chord` — a melody
note is as often a passing tone as a chord tone.

A slash bass that is a chord tone is an inversion — the tone sounds once, below (`C/E` plays
E3 G3 C4 in the MIDI and the hover) — and one outside the chord is an added note under the
whole chord (`C/D`). The `.ly` twin writes LilyPond's `/` and `/+` accordingly; MusicXML
writes an assembled quality as its nearest kind plus `<degree>` elements.

The symbol is the FIRST word of the argument: the words after it are the shapes of its chord
diagram (`@chord(Cm7 x3x546)`, see *Chord Diagrams*). A space therefore separates words —
`@chord(C 7)` is C with a one-character shape (a warning), not C7 (write `@chord(C7)`) — except
inside the symbol's own parentheses, which are one word (`@chord(C7(b9, #11) x32310)`). A bare
`@chord` names the chord from the notes it sits on.

A chord symbol belongs to the beat, not to a note: it may sit on a rest, a spacer or a
multi-measure rest, and draws there exactly as on a note — the name at that moment, and its
diagram under it by the usual rules (*Chord Diagrams*). An intro over silence:

```
s1@chord(C) | s1@chord(G 320003) | r2@chord(Am) c'2 |
```

A bare `@chord` on a rest or a spacer has no notes to name, so it draws nothing and warns
(LYS1020): write the name.

In a `chords NAME { }` row the same symbols place themselves on the bar's beat
grid (no durations): one entry takes the bar, two in 4/4 are halves, and `.`
holds the previous chord one more beat:

```
chords prog { C | F G | C . . G7 | }
```

An entry may carry its chord diagram's shapes in parentheses glued to the symbol —
`F(133211)`, `F(133211 2010)`, `F(guitar 133211 ukulele 2010)`, `F/A(x03211)` — and only an
entry that writes one draws a diagram under its name (*Chord Diagrams*). On a sheet with no
staff the rows stack as LilyPond stacks a staffless system: the first row anchors the page and
each row under it is spaced by its own ink — a lyrics row stands 5.5 staff spaces under the
chord row's baseline and never closer than 0.5 to the names and their diagrams, so a diagram
pushes the words (and the grid's bar lines) down under it; on a chords-only grid the cell's
bar lines run down past the diagrams on that line instead; two chords rows stand inside one
unbroken grid, and a track placed twice on the same tuning (`chords prog` over
`chords prog as roman`) draws its diagrams under the last of its rows only — name, name,
diagram.

An entry may also be a **Roman degree of the key** at that bar, which is how a
progression is written once and follows the key:

```
chords prog { section A { Imaj7 | V7 | IIm7 | bVII | } }
```

In C that is `Cmaj7 G7 Dm7 B♭`; in E♭ the same source is `E♭maj7 B♭7 Fm7 D♭`. A degree is
an optional `b`/`#`, a numeral `I`–`VII`, the ordinary quality (`Imaj7`, `IIm7`, `V7`,
`VIIdim`, `Vaug`, `IIm7-5`), then an optional `/`: a numeral there is a secondary
function's target, read in the major key on that degree (`V7/V` = D7 in C, `IIm7/IV` =
Gm7, `VIIdim7/V` = F♯dim7), and a digit 1–7 with an optional `b`/`#` is the bass as the
key's scale degree (`I/3` = C/E, `V7/7` = G7/B, `IV/b7` = F/B♭). Both may stand together,
the bass last (`V7/V/#4` = D7/F♯). `as roman` prints a secondary as written and a slash
bass as its digit (a G/B written by name shows `V/7`).
Degrees and absolute names may not collide — a root is `A`–`G`, a numeral is `I` or `V` —
and both resolve to the same chord, so the written form and the displayed form stay
independent: a degree chart prints names by default and degrees under `as roman`.
⚠️ Use the ASCII `b`/`#`: the printed `♭ ♯ ° ø` are refused by the lexer, so write
`bVII` and `VIIdim`, not `♭VII` and `VII°`.

That fragment is the row's *contents*. Where it may sit depends on how the file is grouped:
inside the section whose bars it fills (`section A { chords prog { … } }`), or — in a
file grouped by part, where the parts carry their own sections — at the top level with the
sections named inside it (`chords prog { section A { … } }`). A **flat top-level track
in a file grouped by part is an error** (LYS2011 for chords, LYS4002 for lyrics): it has no
section to anchor to, so its bars would run from bar 0 across whatever the form plays,
and every section after the first would get nothing.

**In the MIDI**, a row the score places (`chords NAME` in the score) sounds on a track of its own, `NAME (chords)`, at 70% of the velocity in force; a row
no score places is silent. Each symbol sounds over exactly the span it prints over — `.`
holds it, `r` is silence, and every written symbol strikes again. A symbol names a chord
but voices none, so Lily# picks one voicing, the same everywhere: every tone takes its one
pitch from G3 up to (not including) G4, and a slash bass its pitch an octave below that —
`G7/B` sounds B2 G3 B3 D4 F4. Hovering the symbol in the editor lists those pitches.

**The row's sound.** The track plays the default sound (acoustic grand) unless the row names its
own, as a part header does: `midiInstrument "…"` — one of the General MIDI names — for the
preview, the .mid and the exports, and `sound "PLUGIN/SOUND"` for the VST3 sound Suonatore plays
it with. They stand at the head of a `chords` block, before any chord; write them once, in a
block of their own at the top level — the row's declaration, allowed in a file grouped by part
too:

```lys
chords prog { midiInstrument "string ensemble 1"  sound "HALion Sonic/Warm Pad" }

section A { chords prog { Eb | Fm | Gm | Cm | } }
```

The values are checked as a part header's are; a second block of the row that writes another
value is an error (LYS2025) — a row sounds one way. The row's fixed voicing suits a sound that
holds — a pad, an organ, strings; for a piano's or a guitar's accompaniment write a part, and let
`lilysharp_chordVoicings` choose its shapes.

**Joining bars in pairs.** A chart a transcription read at half the bar's length — `C | D |`
where the music has one bar of C and D — is mended by selecting its bars and choosing **Join
Bars in Pairs…** from the lightbulb (or **Lily#: Join Bars in Pairs** from the Command Palette).
The bars the selection touches are joined two by two from the first, each becoming half of the
joined bar, the chords keeping their place in time on the beat grid: `C | D |` → `C D`,
`C . F . | G |` → `C F G .`; an odd bar out is left as it is. A `%` is written out; a meter at a
pair's first bar opens the joined bar. A tempo is halved where everything it reaches is joined —
every tempo when the whole chart is; a section's own when its bars are all joined and every section
played after it says its own tempo. It is refused, with the reason, where the bars cannot be
joined faithfully: a second bar that opens silent after a chord (the `.` would hold that chord on),
a `time`, `key` or `tempo` that would stand inside the joined bar, a bar line in a pair other than
`|`, repeat signs, endings or navigation marks among the bars, a pickup, or a section that writes
anything beside the chords row. A `break` that would stand inside a joined bar is dropped. The
rewrite is checked before it is applied — every chord plays in its bar at half its place — and the
file beside a chart (`<name>.orecchiante.json`) has the same bars joined in the same edit.


### The strum's rhythm — `strokes` and `plays`

A placed row **holds** each chord over its slot — a keyboard's reading. A guitar's strum is a
`strokes` part: a rhythm of slashes and no pitch, which a row plays:

```
strokes rhythm { section A { 4 8 8 4 4 | % | % | % | } }
chords harmony { section A { D | A | Bm | G | } }
score { chords harmony plays rhythm  staff singer  lyrics words }
```

A strokes part holds its strokes as **values alone** (`4 8 8 4 4`, each a slash head — the part
has no other, so the `/` goes unwritten; `/4` still reads as itself), rests, ties, bar lines and
`%` (the bar before; `%N` the N bars before); a note, a chord, a drum or a `q` in it is an error
(LYS2021). `chords NAME plays STROKES` is how the row **sounds**: in the MIDI it strikes the chord
in force at every stroke, each held to the next stroke or the slot's end — and it draws nothing.
To print the strum, place the part: `strokes NAME` in the score draws it as a **one-line staff**
of slashes — no clef, key signature or name (`as lines 5` widens it, a string after the name
labels it) — and a chords row written above that item stands over it (`chords harmony plays
rhythm  strokes rhythm`). `lyrics NAME on STROKES` puts words under the strokes, one syllable
a stroke.

A row the score prints and does not sound ends with `silent`: `score { chords harmony silent
staff keys }` — a band score whose keyboard plays the chords already. It is heard nowhere (the
MIDI, the preview, the WAV) and its MusicXML harmonies are written as ever. A row cannot be
placed by the name `silent`.

### Chords for a transposing part — `for`

A track is the band's chords at **concert pitch**: it prints and plays as written, whatever the
file's `pitch` and whatever staff a row stands above. A track written for one transposing part
says so with `for` — it is then typed in that part's letters, the way its notes are (under its
`pitch`: by default as its player reads them), and sounds what those letters mean:

```
pitch written
part tp { instrument trumpet key g major }
chords tpc for tp { section A { G6 | C7 | } }      // the trumpeter's G6 — sounds F6
```

A score row prints the chords as one part's player reads them on that page: the part the row
names with its own `for`, else the track's. `score trumpet pitch transposed { chords prog for tp
staff tp }` names a concert `F6` as `G6`, spelled in the key the trumpet prints; on a sounding
page — a conductor's score — the same row prints `F6`. Without a `for` anywhere the row prints
what sounds. A row's `for` may name any part (`chords tpc for pn` puts the trumpeter's track
over the piano at concert pitch); the track's own `for` is stated once — two blocks naming
different parts are LYS7007, and a `for` that names no part is LYS7006. Ctrl+Shift+Up / Down on
the trumpet's typed `pitch` respells its track with its notes.

## Chord Diagrams

`@diagram(…)` draws a guitar chord diagram (a fret diagram) over its note. The argument is a
position string, one character per string from the lowest to the highest: a digit is the
fret (`0` or `o` open), `x` a muted string — and, for frets 10–15, a `-` on each side of each
two-digit fret (`@diagram(xx-10-12-13-11)`, *A shape* below); 4 to 8 strings. Anything else is not a diagram:
it warns as an unknown annotation and is ignored.

```
c4@diagram(x32010) d@diagram(xx0232) e@diagram(022100).down f |   // C, D, E (the E below)
```

A bare `@diagram` on a `<…>` chord draws **the chord's own notes**, as the part's strings fret
them (its `instrument` or `tuning`, else the guitar's): each note on a string of its own, the
fretted ones within four frets, the shape a player reaches for (no crossed strings, the lowest
position, the fewest fingers). A chord no hand can hold draws none, and a fretted part warns it
(LYS1055, naming a voicing of its notes that can be held). On a single note a bare `@diagram`
draws where that note is held, its lowest fret first (`c'1@diagram` is `xxxx1x` on a guitar), and
`Ctrl+Shift+Down` walks the other places (`xxx5xx`, `xx-10-xxx`, …). A shape written over a single
note that is not where the note is held — a chord's diagram over a melody note — is an
illustration, and its keys walk its chord's shapes instead.

**Right-click a `<…>` chord → *Add Guitar Diagram*** writes that shape out:
`<g b d' f'>1` becomes `<g b d' f'>1@diagram(xx5431)` (a bare `@diagram` there is the one
written out). The notes stay as they are; the shape shows in the source, and `Ctrl+Shift+Down` walks
it. On a fretted part, an `@diagram(SHAPE)` on a `<…>` chord whose shape does not sound the chord's
notes — notes edited after the shape was written — warns (LYS1057), and the quick fix writes the
chord's own shape. Every note moved alike (a capo, a transposing part) is not a difference.
On a single note in a part with a fretted instrument the light bulb (`Ctrl+.`) offers it too:
`c'1` → `c'1@diagram(xxxx1x)`, where the note is held.

```
<g b d' f'>1@diagram |   // G7 as xx5431
```

A diagram stands above its note whatever the stem; `.down` puts it below. The `.ly` twin
writes `\fret-diagram-terse`; MusicXML writes a `<frame>`, inside the `<harmony>` of an
`@chord(…)` on the same note. Its size is the `fonts` key `diagram` (see *Text Fonts*).
A shape that reaches past the 4th fret is drawn from its lowest fretted fret and labelled
`Nfr` (`x35343` is `3fr`), as LilyPond draws it.

### Diagrams under the chord names: a written shape

A chord draws a diagram UNDER its name only where its SHAPE is written — `G(320003)` in a
`chords` row, `@chord(G 320003)` on a note, or a `chord(G 320003)` item (`@chord(x32010)` and
`chord(x32010)`: the name read off the shape) — between the name and the staff, side by side,
and the bars widen to fit them. A run of the same item (`chord(G 320003)4` strum after strum)
prints its name and diagram once, where the chord changes, and again at the head of each system;
the repeats take no room. An `@diagram` does the same (`<f a c>4@chord@diagram` strum after
strum: the diagram where it changes, the `@chord` name on every chord). A
name alone (`G`, `@chord(G)`, a bare `@chord`) draws no diagram — save in a score whose
layout writes `all` (below). The editor writes shapes for you: `Ctrl+Shift+Down` on a chord adds
its usual shape (below).

**Every chord: `chordDiagrams all`.** In a score whose layout says `chordDiagrams all` EVERY
chord name draws a diagram — the `chords` rows' entries and every `@chord`, a bare `@chord` by
the name it derives: the shape written for the tuning when there is one, else the usual shape
(below). A chord with no shape at all on the tuning (C13 on the ukulele) draws none and warns
once per chord and tuning in the file (write its shape). Without `all` (`written`, the
default), only written and listed shapes draw; `none` draws no diagram at all.

```
layout uke   { chordTuning ukulele }
layout piano { chordDiagrams none }
layout book  { chordDiagrams all }
part melody { clef treble }
section A {
  melody { c'2@chord(Cm7) c'2@chord(Cm7 x3x546) | c'1 | }
  chords prog { C(x32010) F(133211 2010) | G(guitar 320003 ukulele 0232) Am | }
}
form { A }
score { chords prog  staff melody }                     // guitar diagrams: C F G, x3x546
score uke { layout uke  chords prog  staff melody }   // ukulele diagrams: F G
score piano { layout piano  chords prog  staff melody }  // none
score book { layout book  chords prog  staff melody }    // every chord: C F G Am, x35343 x3x546
```

**Listed chords: the shape table.** Between "only what is written" and "everything", the
piece can LIST the chords that draw: the top-level block `chordShapes { Cm7 x35343  G
section Chorus { C x35553 } }`, written once (the piece's data, not one edition's: every score
of the file reads it). Each entry is a chord symbol and the shape it draws, written as a row
writes them after its symbol (`F 133211 2010`, `F guitar 133211 ukulele 2010` — several shapes
route by string count or by a tuning word); a name alone (`G`) draws the usual shape. A listed
chord draws wherever it is named — in a `chords` row, in an `@chord`, a bare `@chord` by the
name it derives — and the shape it draws is decided strongest first: the shape WRITTEN at the
chord, the entry of the `section` the chord is written in, the song's entry, then (in an `all`
score) the usual shape. A `section NAME { … }` block's entries apply to the chords written in
that section — an `@chord`'s note, a row's bar, a by-part row's inner `section NAME { }` — and
the keyword keeps a section named `A` or `C` from reading as a chord; a phrase outside every
section takes the song's entries alone. An entry whose shapes fit no tuning the score draws on
is not used there (a table can carry a guitar shape and a ukulele shape as a row can). With
`chordDiagrams all` the listed shape wins and every other chord draws its usual shape; under
`none` the table stands and nothing draws.

```
chordShapes { C  F xx3211  section B { F 133211  G } }
section A { melody { c'1@chord(F) | c'1@chord(G) | }  chords prog { C | F | } }   // F xx3211, G none; C x32010, F xx3211
section B { melody { c'1@chord(F) | c'1@chord(G) | }  chords prog { C | F | } }   // F 133211, G 320003; C x32010, F 133211
```

A symbol that is no chord, a shape that is none, a shape before any symbol (the row's LYS1038
words) and a chord listed twice in one scope (the last wins) are warnings and the rest of the
table stands; a section nothing declares warns (its entries apply nowhere); a table shape that
disagrees with its chord is LYS1039 (below) — checked on the guitar, on each fretted instrument
the parts play and on each `chordTuning` a layout writes. A brace where none belongs, a
`section` with no name or block and a `section` inside a section refuse the whole table
(LYS1060); `chordShapes` with no block is LYS1059; a second block is LYS4005 and the last wins.
A chord listed by name alone that has no shape at all on the tuning (C13 on the ukulele) warns
as in an `all` score. The editor treats a listed chord as an `all` score treats every chord: the
hover shows the shape the name draws (`guitar: xx3211 (layout)`), and the step counts from it.
Inside the block, `Ctrl+Space` offers the chords the file names that the table does not list
yet, then the key's chords, then `section`.

**A capo.** The top-level line `capo 3` puts a capo on the third fret, for the whole piece (it
is the piece's data, like `time` and `key`: the shapes written in the music are pressed shapes,
and a `chord(…)` item's sound must not change with the edition — so the capo is no layout
key). The music still writes the SOUNDING chords — a row's `Eb`, `@chord(Eb)` — and everything
a player reads follows the capo:

- every shape is the shape PRESSED above the capo, drawn capo-relative: `Eb(x32010)` is the C
  shape; the usual shape of a chord is its pressed chord's (`Eb` at capo 3 draws `x32010`
  under `all`); the table's shapes are pressed shapes; a written shape is checked (LYS1039)
  as pressed above the capo — the warning speaks in sounding names ("'320003' sounds A C♯ E
  with the capo on fret 2, which is A, not G … write diagram(A 320003), or diagram(G 133211) for
  G under the capo") and offers the symbol's own pressed shape as the fix that keeps it;
- the printed NAME is the pressed chord's: `C` for `Eb`, `G` for `Bb`, spelled in the key that
  many semitones below the key at the bar (the key's own letter, else a natural, else the key's
  side of the accidental: in E major at capo 3, the pressed key is D♭, so a sounding `G#m`
  prints `Fm`; at the tritone the sharp side, F♯). `chordNames sounding` prints the sounding
  names instead, `chordNames both` both — `E♭m7 (Cm7)`, each name with its own raised quality.
  A Roman degree is the sounding key's and is not moved;
- "Capo 3" stands at the score's head, on the header's instrument line (the middle of the
  poet / composer row) — in every score that prints diagrams (`chordDiagrams` not `none`) or
  pressed names (`chordNames shape` or `both`); a score of sounding names with no diagrams
  shows the capo nowhere, so it prints no line;
- a `chord(Eb x32010)` item's strings sound three semitones higher (E♭ major), on the staff,
  in the MIDI and in the twin — in every score;
- a **tab** counts its frets from the capo: 0 is the capo, as on the diagram above it. Notes
  are written at the pitch they sound, like the chords (the staff and the MIDI are what is
  written), so under `capo 2` a sounding `fis,` is fret 0 of the sixth string, and
  `diagram(D x32010)` prints x32010 on the tab too. A note below the capo on every string —
  an open low `e,` under `capo 2` — cannot be played with the capo on: it is warned by name
  (LYS5002: "E2 cannot be played with the capo on fret 2 …") and left off the tab, in a chord
  as alone. MusicXML's `<fret>`s are the same numbers (beside its `<capo>`), and the LilyPond
  twin transposes its `TabStaff` by the capo. A bass's tab ignores the capo.

The capo is the file's — one for every fretted part of the piece. A part cannot take one of its
own (`part g { capo 2 }` is refused as an unknown property): two guitars, one capoed, are not
written yet (docs/ROADMAP.md).

`capo 0` is refused (leave the line out), as is a fret above 11, a word, or a second value
(LYS1058); a second `capo` line is LYS4005 and the last wins. The `.ly` twin writes the pressed
chords into `\chordmode` (LilyPond then prints the same names) and `instrument = "Capo 3"` in
its `\header`; under `chordNames sounding` it writes the sounding chords, and `both` it cannot
spell (it names the sounding chord and warns). MusicXML's `<harmony>` stays the sounding chord,
its `<frame>` the pressed shape. On the `capo` line `Ctrl+Shift+Up` / `Down` step the fret.

**The chord list.** `layout { chordList true }` puts every chord the score names at its head,
under the title rows and above the first system — the songbook's "chords used" row: each
chord once, in order of first appearance across the `chords` rows and the `@chord`s (a bare
`@chord` by the name it derives, a degree by the chord it resolves to), as the name the score
prints (a capo's pressed name) over the diagram it draws there. A chord that draws no diagram
in the score shows its usual shape in the list — the list is where a shape is looked up — on
the layout's `chordTuning`, else the guitar; under `chordDiagrams none` the names stand alone. The
cells stand 3 staff spaces apart in the fewest rows that fit the line with as nearly equal
counts as those rows allow (16 chords where 12 would fit a row make two rows of 8), and each
row is centred on the page. The `.ly` twin writes the rows as `\markup` lines of
`\center-column { "NAME" \fret-diagram-terse … }` before the score, the names as plain text.

```
layout { chordList true }
section A { melody { c'1 | c'1 | c'1 | }  chords prog { C | F(xx3211) | G | } }   // the head: C x32010, F xx3211, G 320003
```

**The capo suggestion.** On a new top-level line, after `capo ` the completion lists the frets
0 to 7 ranked by how many of the file's chords would be played with a barre there (on their
usual shapes, on the first `chordTuning` a layout writes, else the guitar; fewest first —
`capo 3: 0 barre chords of 3`, `capo 0: 2 barre chords of 3 (F 133211, Bb x13331)`), and
hovering the `capo` line shows the same ranking. Pick a fret and write it: there is no
`capo auto`.

**Which tuning.** A diagram draws on ONE tuning, strongest first:

1. the instrument of the PART, when it is fretted (its `tuning`, else its `instrument`
   preset's — the tuning its tab would use: guitar, ukulele, mandolin, bass, banjo, …; the
   bowed strings, a piano, a voice fret nothing): for an `@chord` or a `chord(…)` item, the part
   it is written in; for a `chords` row, the staff the row stands directly above in the score (a
   tab staff: its own tuning) — a guitar part's chords draw guitar diagrams in every score, so
   the shape drawn is the one played;
2. else the score's `layout { chordTuning TUNING }` — the chords no fretted part owns: a
   piano's, a voice's, a lead-sheet row's (a ukulele edition of a lead sheet);
3. else the guitar.

`chordDiagrams none` draws no diagram at all, written shapes included, whatever the parts. Until
2026-10-31 the score's word came first, and a guitar part's `chord(F 133211)` under a ukulele
word played the guitar shape and drew the ukulele's F.

**A shape** is one character per string from the LOW string: `x` muted, `o` or `0` open, a
digit the fret. For frets 10 to 15, put a `-` on each side of each two-digit fret:
`Cm(8xx88-11)`, `Cm(xx-10-12-13-11)`, `@chord(Cm 8-10-10-888)`, `@diagram(x-15-13-12-13-x)`.
A shape holding `-` is read in SEGMENTS, the parts between the dashes: a segment of exactly
two digits is ONE fret, 10–15; any other segment is one character per string. So the
chord-chart spelling with a `-` between every string reads the same (`x-x-10-12-13-11`,
`x-3-5-5-4-3` is `x35543`). ⚠️ A two-digit segment is always one fret: frets 10, 9, 9 are
`10-9-9` — `10-99` is fret 99 and warns, as does `09` (write `0-9`). Lower case only; a
leading, trailing or doubled `-` and a fret above 15 warn, naming the fix. An unnamed shape
goes to the tuning with as MANY STRINGS as it has — characters, a two-digit fret counting one
(`8xx88-11` is six) — `F(133211 2010)` and `F(1-3-3-2-1-1 2-0-1-0)` are the guitar's and
the ukulele's; a shape the diagram's tuning cannot take is simply not used. The editor writes
a shape one character per string when every fret is 9 or less, else with a `-` only around
the two-digit frets (and between two lone single digits: `10-9-9`). When a file uses two
tunings of one string count, a tuning word binds the next shape by name:
`F(guitar 133211 guitarDropD 333211)` (the words of `chordDiagrams`) — it applies only where
that tuning is the diagram's. `@chord` takes the same words after its symbol:
`@chord(F guitar 133211 ukulele 2010)`. A written shape is checked against its chord symbol
(below, LYS1039).

- **The word says what is seen** (owner's decision 2026-10-31): `chord` shows the NAME (and the
  diagram of a shape written with it), `diagram` the DIAGRAM only. With `@` it marks the note it
  is on; without `@` it is an item that sounds (*Chords from a shape* below). Every combination is
  one word, but one — on a `<…>` chord, `@chord@diagram` reads the name and the fingering both
  off its notes:

  | Written | Name | Diagram | Sounds |
  |---|---|---|---|
  | `c1@chord(F)` | ✓ | | |
  | `c1@chord(F 133211)` | ✓ | ✓ | |
  | `c1@chord(x32010)` | ✓ read off the shape (C) | ✓ | |
  | `<f a c>1@chord` | ✓ read off the notes | | |
  | `c1@diagram(133211)` | | ✓ | |
  | `<f a c>1@diagram` | | ✓ the notes, fretted | |
  | `<f a c>1@chord@diagram` | ✓ read off the notes | ✓ the notes, fretted | |
  | `chord(F)4` | ✓ | | ✓ F A C, close |
  | `chord(F 133211)4` | ✓ | ✓ | ✓ the shape's strings |
  | `diagram(133211)4`, `diagram(F 133211)4` | | ✓ | ✓ the shape's strings |

- **To learn a shape's name, play it**: `chord(x32010)4` sounds the shape and prints the name its
  notes spell (C). Hovering a symbol-less `diagram(x32010)` names it too, and the quick fix
  (Ctrl+.) writes the name in — `diagram(C x32010)` (recorded, not printed) or `chord(C x32010)`
  (printed).
- A bare `@chord` beside an `@diagram(x32010)` asks in two words what `@chord(C x32010)` says in
  one: it draws both, but warns (LYS1056) naming that spelling, with the name read off the shape.
  Not on a `<…>` chord: there the bare `@chord` names the chord's notes, and `@diagram(SHAPE)` is
  one way to hold them (`<f a c>1@chord@diagram(xx321x)`).
- A bare `@chord` on a chord names it from its notes; it writes no shape, so draws no diagram
  (in an `all` score, the usual shape of the chord it names). On a single note it has nothing to
  name and warns (LYS1020).
- `@chord` takes no `.up`/`.down`: the diagram is always above, under its name.
- `@diagram(x32010)` is not a chord symbol: it draws with no name, in every score but a
  `chordDiagrams none` one. On a part with a
  fretted instrument its shape must have that instrument's string count (LYS1038).

**The usual shape** — what `Ctrl+Shift+Down` writes first on a chord with none, what the
hover offers, and what an `all` score draws for a name alone — is LilyPond's predefined shape for the tuning (its tables for the guitar: 136
chords and 17 ninth chords; the ukulele: 306; the mandolin: 204 — less nine, below — C `x32010`, F `133211`,
Cm7 `x35343`, ukulele C `0003`, F `2010`; a table serves only the tuning it was made for, and
holds no slash chord), else the first shape of Lily#'s order (below); without a stretch when
there is one (F11 in open G, `333047`, has only stretch shapes). A chord no rule can voice
(C13 on the ukulele's four strings) has no usual shape: write it.

**Warnings (LYS1038)** — about WRITTEN shapes; the shape is not used and the name still draws:
a shape of the wrong length (`@chord(C 7)`: one character, which no tuning has strings for; a
named shape whose tuning has another count), a word that is neither a shape nor a tuning word
(`@chord(C m7)`), two unnamed shapes of one length (name the tuning each is for), a tuning
given two shapes, a miswritten dash-separated shape (`x-x-16-12-13-11`, `x--3-5-5-4-3`, a
leading or trailing `-`, a two-digit segment that is no fret: `10-99-988`, `8xx88-09`), a shape in upper case (`X-3-5-5-4-3`: values are case-sensitive).
A symbol-less shape whose notes name no chord draws with no name and warns: write the
chord name first (`@chord(NAME 808081)`), or use `@diagram(808081)` for a diagram with no
name. A name with no shape is not warned about — save in an `all` score,
where a chord with no shape at all on the score's tuning (none written, no usual shape) warns
ONCE per chord and tuning in the file, at its first appearance, naming the fix (write the
shape); a Roman degree, a bare `@chord` and a symbol-less shape are not checked there (their
chord is the page's to resolve). An unknown chord symbol keeps `@chord`'s own warning (LYS1008).

**The check (LYS1039)** — a WRITTEN shape that disagrees with the symbol it is written for
(`@chord(SYMBOL shape)`, a row's `SYMBOL(shape)`) warns; the shape still draws. The notes it
sounds are each unmuted string's open pitch plus its fret, and two rules are asked (looser
than Lily#'s order, below, so every shape of that order passes):

1. a note that is not a chord tone (for X/Y, X's tones plus Y): `@chord(C x02210)` —
   *'x02210' sounds A C E, which is Am, not C (A is not a tone of C) - write @chord(Am x02210)
   or another shape*; the chord the notes do name is suggested (a slash chord when its root is
   not the lowest note), else the foreign notes are listed;
2. a required tone missing — every tone but the ROOT and the PERFECT FIFTH (the 3rd, the 7th,
   an altered fifth such as m7-5's, the tensions); for X/Y, Y when it is neither X's root nor
   its perfect fifth (`@chord(C/F# x32010)` lacks F♯): `@chord(C7 x3201x)` — *'x3201x' for C7
   lacks B♭ (the 7th) - fret B♭ or write another shape*.

The bass is not checked: an inversion (`@chord(C 032010)`, LilyPond's own C7 `032310`) is an
ordinary shape. One warning per shape lists every problem. A shape is checked on the tuning it is routed to
in each score that draws it (the part's instrument, else the layout, else the guitar); a shape
no score uses (a four-string shape in a guitar-only score) is not — it is warned as unused
(LYS1038: *'0232' is a 4-string shape, but the scores here draw this chord's diagram on
 guitar (6 strings)*) — and a shape under `chordDiagrams none` is neither. A symbol-less shape (`diagram(x32010)`, its name comes from the shape),
`@diagram` and a Roman degree in a row (its chord is the key's at its bar) are not checked.
The notes are named as the chord spells them; any other in the key its root suggests.
Nine of LilyPond's predefined shapes would warn and are left out of Lily#'s tables — seven
sound a note outside their chord (guitar D♯m/E♭m `xx4341`, Faug `xx1443`, Baug `x3200x`;
ukulele Bsus2 `5122`; mandolin C♯aug/D♭aug `x630`), two lack the diminished fifth (mandolin
C♯dim7/D♭dim7 `3210`, only B♭ and E): those chords take the first shape of Lily#'s order (the
ukulele's Bsus2 has none). Every other predefined shape passes.

**Lily#'s order.** For the usual shape of the chords LilyPond's tables lack, and for the
editor's `Ctrl+Shift+Down`/`Up` (which rewrites a chord's shape to the next / previous: the
usual shape first, then this order), Lily# lists a chord's shapes on every tuning.
A shape assigns each string muted or a fret. A shape is VALID when:

- **V1.** at least 3 strings sound; frets 0..15;
- **V2.** only chord tones sound — the pitch classes of the chord; for a slash chord X/Y, X's
  tones plus Y;
- **V3.** every REQUIRED tone sounds: all of the chord's tones except the perfect fifth,
  which may be omitted; altered fifths (dim, aug, m7-5, 7-5, 7+5) are required; for X/Y, Y is
  required;
- **V4.** the LOWEST-PITCHED sounding note is the root (for X/Y: Y) — asked only on a tuning
  whose strings rise in pitch; on a re-entrant tuning (the ukulele's high G, a banjo's drone)
  the lowest string is not the lowest note, so V4 is not asked and the other rules alone list
  the shapes — which puts LilyPond's own ukulele shape first for every chord tried (C `0003`
  of 39 shapes, Am `2000` of 38, F `2010` of 23, G7 `0212` of 19);
- **V5.** span: among fretted strings (fret > 0), max − min ≤ 3 (four frets); open strings
  are not counted. A shape with max − min = 4 (five frets) is a STRETCH shape — hard to play,
  so left out of the usual order (the octave pair walks them too, below);
- **V6.** at most 4 fingers: one per fretted string, except that if the lowest fretted fret f
  is used on two or more strings and every string between its first and last use is fretted
  at ≥ f (none open or muted), those strings at f count as ONE finger (barre).

The order lists the MAXIMAL valid shapes — valid, and no muted string can be given any fret
0..15 with the result still valid (every playable shape is one of them with strings muted) —
by (a) POSITION = the lowest fretted fret, 0 if none, ascending; (b) FINGER COUNT (V6's),
ascending; (c) the frets from the LOWEST string, muted = −1, lexicographic ascending. On
standard tuning C has 38 (`x32010` first), Cm7 33, D 36. With stretch shapes (V5 at
max − min ≤ 4) there are more — C 57, Cm7 52, D 64 — and the maximal shapes are those of that
wider rule (G7's `35340x` is maximal without stretch, but grows into `353407` with it). The
editor's `Ctrl+Shift+Up`/`Down` step through the order without stretch shapes, and a written
stretch shape steps to the next (previous) shape by where it would sort; `Ctrl+Shift+PageUp`/`PageDown`
with the caret on a shape step through the order with them (2026-11-30), and the status bar marks
one — `Cm7: shape 8 of 53 (8xx546, stretch)`. The two pairs walk ONE line: the PageUp/PageDown
order is the Up/Down one with the stretch shapes stepped in where they sort (G7's `35340x` stays
in it beside `353407`), so a walk can change pairs anywhere. The order is the editor's, NOT the language's: no
source names a shape by its place in it, so it may be improved without moving any book's
diagram.

**Stepping.** `Ctrl+Shift+Down` on a chord — an `@chord(G)` or a row entry `G` — with no shape
writes the usual shape (`@chord(G 320003)`, `G(320003)`) and the diagram appears; further Downs
walk the order — frets 10–15 included, a `-` around each two-digit fret (Cm goes on past
`8xx888` to `8xx88-11` … `x-15-13-x-13-15`, its 29th); `Up` back AT the usual shape removes it again (the diagram goes, a row's
empty `( )` with it); `Up` on a name alone does nothing. With several shapes written, the
one for the chord's tuning steps and the others stay — unless the caret is ON one of them
(2026-10-31): then that one steps, on its own tuning (the word before it, else the scores', the
part's or the guitar's with its string count), and the status bar names it —
`@chord(C x32010 0003)` with the caret on `0003` reads `C (ukulele): shape 2 of 39 (0403)`.
A shape no tuning here has the strings of keeps the first rule, and the status bar says to write
its tuning before it. The chord's tuning is the rule above read in
the FIRST score that renders the chord (for a row, the first score placing it); when another
score draws it on another tuning, the status bar says so. When that first score writes
`chordDiagrams all`, a name alone already SHOWS the usual shape, so the step counts from it:
`Down` on the name writes the NEXT shape after the usual one, and `Up` at the usual shape —
written or not — does nothing (the status bar says why). The same where the file's
`chordShapes { }` lists the chord (*Listed chords*): the name alone shows the table's shape, `Down` writes
the shape after it, and `Up` at the written table shape removes it (the page keeps showing it).

An **inversion** — a slash chord whose bass is one of the chord's own tones, as `Dm/A` — walks the
chord's other shapes as well (2026-11-11): its own shapes, the written bass lowest, keep their places and the
first of them is still the usual shape; the shapes of `Dm` with D or F lowest stand among them, each after
the shapes of its position. In a band the bass plays the bass note, and the guitar the chord's tones. None of
them is warned under the slash chord's name. A bass that is no tone of the chord (`C/D`) is the reason for
its slash, and stays in every shape.

A `diagram(…)` item with **no symbol** steps too (2026-10-31): `diagram(x32010)` walks the order
of the chord the shape sounds on the part's tuning (x32010 is C; above a capo, the pressed
shape's sounding chord), and only the shape is rewritten, no symbol added. The status bar names
the chord (`C: shape 2 of N`). `Up` at its first shape keeps it. A shape whose notes name no
chord is not stepped, and the status bar says to write its symbol. A symbol-less
`@chord(x32010)` steps the same way, with the caret on the word or the shape, and so does an
`@diagram(133211)` on a single note or a rest (F: *shape 2 of 29*). On a `<…>` chord,
`@diagram(SHAPE)` walks the other ways to hold that chord's own notes instead (*fingering 2 of 3*).
A bare `@diagram` there already draws the first of them: `Down` writes that one out (the page stays as it is; the source shows the shape), and `Up`
at the first written one takes the shape away again — back to the bare mark, which follows the
notes.
`Ctrl+Shift+PageUp`/`PageDown` still places an `@diagram` (`.up` / `.down`).

**A `chords` row entry on `Ctrl+Shift+PageUp`/`PageDown`** (2026-10-31) walks the SEVENTH chords of
the key in force instead of the shape: in C major `Cmaj7` → `Dm7` → `Em7` → `Fmaj7` → `G7` →
`Am7` → `Bm7-5`, stopping at I and at VII, from the degree the symbol's root stands on (`C`, `C7`
and `Cmaj7` all stand on I; the status bar says `Dm7: IIm7 of c major (2 of 7)`). A minor key walks
its natural-minor sevenths; with no `key` written, C major. A shape the entry wrote goes with the
old chord. A root outside the key, or a Roman degree, steps nothing and says why. A named
`@chord(…)`, `chord(…)` or `diagram(…)` walks the same way (2026-11-03) — unless the caret is ON
one of its shapes (2026-11-30): then the pair steps that shape like `Ctrl+Shift+Up`/`Down`, but
through the order WITH stretch shapes (`@chord(Cm7 xx5546)` → `@chord(Cm7 8xx546)`, *shape 8 of 53
(8xx546, stretch)*); on its name it still walks the sevenths. A shape with no name steps the
same way with the caret on it; elsewhere on it the pair moves nothing.

**Hover** a `@chord` or a `chords` row entry with no shape: one line says how to add a diagram
and what it would be — `Ctrl+Shift+↓ adds a chord diagram (guitar: 320003)`; in an `all` score,
the usual shape it draws instead — `guitar: 320003 (default) — shape 1 of N`; for a chord the
layout table lists, the table's shape — `guitar: xx3211 (layout)`. With a shape
written: the shape each tuning its scores draw on shows — `guitar: x3x546 (written)`,
`ukulele: no diagram` — and the stepping tuning's line also says where the shape stands in the
editor's order — `shape n of N (M with stretch)` (`Ctrl+Shift+Up`/`Down` walk the first order,
`Ctrl+Shift+PageUp`/`PageDown` on the shape the second), or `stretch shape n of M` for a stretch shape.

**Exports.** Under a `chords` row some entry of which draws a diagram the `.ly` twin writes a
`FretBoards` context over the same chord music — each drawn shape (written, or the layout
table's) as a one-shape table set on that chord, a silent `s` for every chord with none
(LilyPond would compute a diagram for it), `stringTunings` for a tuning other than the
guitar's — so LilyPond stacks the diagrams under the `ChordNames` line as the page does; a row
none of whose chords draws gets no context. In an `all` score every row gets the context and
every chord its one-shape table (the usual shape, with LilyPond's fingers when it is theirs) —
not LilyPond's own tables, which would draw a shape of LilyPond's where they hold none. An
`@chord`'s diagram is the note's `\fret-diagram-terse` markup under its name. MusicXML nests an
`@chord`'s diagram's `<frame>` in its `<harmony>` (a `chords` row is not exported to MusicXML
yet, nor is a bare `@chord`'s name); on a rest or a spacer the `<harmony>` stands before the
rest, at its moment. A diagram does not sound in the MIDI.

### Chords that sound — `chord(…)` and `diagram(…)`

`chord(SYMBOL SHAPE)` and `diagram(SYMBOL SHAPE)` are music items that WRITE THE NOTES of a
chord: each unmuted string's open pitch plus its fret, as a chord on the staff, every note with
its string number. The word says what is seen (2026-10-31): `chord(…)` prints the chord's NAME
over its diagram, `diagram(…)` the diagram alone (its symbol is data — the shape is checked
against it, and the step keys walk its shapes). Either takes what a `<…>` chord takes after it —
duration, dots, tremolo, ties, slurs, beams, articulations, dynamics, a bare duration or `q`
repeating it, a tuplet or a grace body around it.

```
chord(C x32013)1 |                 // C3 E3 G3 C4 G4 on a guitar, a whole note; the name C and its diagram
diagram(C x32013)1 |               // the same notes and diagram, no name
chord(x32010)2                     // no symbol: the shape gives the notes, and the name they spell (C)
chord(G)4 chord(D)4 |              // no shape: G B D, then D F# A, close, on any part
diagram(C xx-10-12-13-12)2.~ diagram(C xx-10-12-13-12)4 |  // frets 10-15 in the dash form; dots, tie as on <…>
```

- **The words** are an `@chord(…)` argument's: a symbol then a shape, a shape alone, or a symbol
  alone; either shape form, a tuning word binding a shape to one tuning
  (`chord(F guitar 133211 ukulele 2010)`). Every shape warning applies (LYS1038: length, dashes,
  case), and a shape that disagrees with its symbol warns (LYS1039, the fix written `chord(X shape)`).
- **No shape** (`chord(F)`, `diagram(F)`): `chord(F)` plays the chord's notes as the completion
  writes them — close, root up, the root by middle C as the staff draws it (written G3 to F♯4; an
  octave lower on a `treble_8` or `bass_8` staff, so a guitar's F is F3 A3 C4) — with no string
  numbers, on every part: it shows a name and no diagram, so it plays no shape — and draws none,
  even in a `chordDiagrams all` score (a diagram is a score's, the notes are the part's). On a
  bass staff the root stands by that staff's foot instead; an octave goes up while the chord is
  below the instrument's range (a ukulele's G is G4 B4 D5) or, on a fretted part, while no hand
  holds it. `diagram(F)` plays and draws the usual shape (*The usual shape* above), pressed above a
  capo — its part's fretted instrument's, else the guitar's: it plays the shape it shows. A shape written badly, or only for another instrument,
  does not fall back: it warns (LYS1040) and keeps its time as a SPACER, so the bar still adds up.
- **Strum after strum** (`chord(F 133211)4` four times), the name and the diagram stand where the
  chord CHANGES, and again at the head of each system; the repeats take no room in their bar. Any
  other chord in the voice between — an `@chord`, another shape — starts again. An `@diagram` that
  draws the same shape as the diagram before it in the voice (an item's or another `@diagram`'s)
  is a repeat too; an `@chord(NAME SHAPE)`'s diagram stands with its name every time.
  Write every strum the same; the page thins them, and the twin makes the same choice on
  LilyPond's own line breaks.
- **The tuning** is the PART's: its fretted instrument (its `tuning`, else its `instrument`
  preset's — the tuning its tab frets on), else the standard guitar. The shape gives SOUNDING
  pitches, and every part writes them where they sound: a guitar part (`treble_8`, whose clef
  draws them an octave up, as LilyPond's does) writes and plays x32013 as C3 E3 G3 C4 G4. The ukulele's re-entrant G string sounds where
  it is (`diagram(C 0003)` = G4 C4 E4 C5).
- **Absolute.** Octave marks, the relative frame and `octave absolute` do not move the item;
  marks after its `)` are an error (LYS0035) and ignored — write a shape higher on the neck.
- **The frame after it** is its LOWEST sounding note (as a `<…>` chord hands on its anchor): in
  relative mode the next note is read from it; absolute mode changes nothing. A phrase that
  opens with the item hands the same note on after its reference (not moved by the
  reference's marks).
- **In `<< >>`** the item is SPREAD: its notes, lowest first, each one member of the broken
  chord — `<< diagram(C x32010) >>2` plays the five strings in turn under 5:4, and
  `<< c diagram(G 320003) e >>` plays c, G's six strings, then e. A share dot after it holds its
  last note, a `(` after it starts the bow on its first; first in the group, it is the root.
- **Spelling:** a note that is a tone of the symbol (or its slash bass) is spelled as the chord
  spells it — Cm7's E♭ and B♭, never D♯ and A♯; any other note in the key.
- **String numbers:** every note carries its string, so a `tab` of the part shows exactly the
  shape; a muted string gives no note.
- **Its diagram and name.** The item draws its shape's diagram over the staff and in the twin —
  `chordDiagrams none` turns it off with every other diagram; `chord(…)` prints its name over it.
  A bare `@chord` on a `diagram(…)` item names the item's symbol and draws its shape once (the
  usual diagram rules: the diagram's tuning is the part's instrument, else the layout, else the
  guitar); an `@chord(Other …)` or `@diagram(…)` on either item is its own.
- **Exports.** The MIDI plays the notes; MusicXML writes the chord with each note's
  `<technical><string>` (a `chord(…)` item's name and diagram as its `<harmony>` and `<frame>`);
  the `.ly` twin writes the notes out as a chord, lowest first, each with its string number
  (`<c\5 e\4 g\3 c'\2 g'\1>1`), and `\omit StringNumber` on the staff.
- **Editor.** Hover lists the notes it sounds on each tuning that plays it —
  `guitar: x32013 — C3 E3 G3 C4 G4 — shape n of N`; `Ctrl+Shift+Up`/`Down` on the item steps its
  shape through the order above on the PART's tuning (from `diagram(C)`, Down writes the usual shape),
  sounding each. Up at the usual shape takes the item's shape away — `chord(F 133211)` →
  `chord(F)`, the name alone, played close; `diagram(Cmaj7 x32000)` → `diagram(Cmaj7)`, which still
  draws and plays the usual shape — and stops a shape with no symbol (`diagram(x32010)`); inside `chord(` and
  `diagram(` the completion offers the chord symbols `@chord(` does. Hover on a symbol-less item
  names its chord (*this shape is **C***), and the quick fix writes the name in. Right-click →
  *Convert to Chord Notes <…>* writes the item out as the `<…>` chord it plays, with its octave
  marks and string numbers — a `chord(…)` item's name kept as a bare `@chord` (`chord(F)1` →
  `<f a c>1@chord`; `@chord(F)` only when the notes would name it otherwise), no diagram; the
  file must sound the same afterwards, or nothing changes. The way back is right-click on the `<…>`
  chord → *Convert to Chord Symbol chord(…)*: named by its `@chord(NAME)`, else from its notes;
  `chord(NAME)` when its close voicing is the notes, else `chord(NAME SHAPE)` with the shape a hand
  holds them by (on a fretted part, or when a diagram was drawn); its `@chord`/`@diagram` marks go,
  the rest stays, and the file must sound the same. *Add Guitar Diagram* on the `<…>` chord keeps
  the notes and adds their shape instead (*Chord diagrams* above).
- `chord` and `diagram` are reserved in music only: a phrase cannot be named either (a part can).

## Harmonics

`@harmonic` on a note or on a whole chord is the small circle over it (`@flageolet` is the same
mark). Two more spellings write the two harmonics a player actually fingers.

**Artificial harmonic** — `@harmonic` on a *member* of a chord. `<c' f'@harmonic>4` is the
stopped note and the note touched above it: the touched member is drawn with the open diamond
head (at every duration, with no dot of its own), the other member stays an ordinary note, and
no circle is drawn. This is LilyPond's `<c' f'\harmonic>`. For the three standard harmonics the
sound is one pitch — the diamond a perfect fourth above the stopped note sounds two octaves above
it, a perfect fifth above sounds an octave and a fifth above it, a major third above two octaves
and a third — and for any other interval the two notes sound as written. MusicXML writes the
diamond and `<harmonic><artificial/>` with `<touching-pitch/>` and `<base-pitch/>` on the two
notes. On a tab the touched note's fret stands in angle brackets.

```
<c' f'@harmonic>4  <d' a'@harmonic>4  <c' f'@harmonic>4. r8 |
```

**Natural harmonic at a fret** — `@harmonic(12)`, on a fretted instrument's part. Write the open
string the harmonic is played on and the fret it is touched at; the staff shows what it sounds,
with the harmonic head, and the tab shows the fret in angle brackets on that string.

| Fret | Sounds, above the open string |
|---|---|
| 12 | an octave |
| 7, 19 | an octave and a fifth |
| 5, 24 | two octaves |
| 4, 9, 16 | two octaves and a major third |
| 3 | two octaves and a fifth |

```
octave absolute
part gtr { instrument guitar }
section A { gtr { e,4@harmonic(12) a,4@harmonic(7) d2@harmonic(5) | } }
form { A }
score { staff gtr  tab gtr }
```

On a guitar that line sounds E3, E4 and D5 and its tab reads ⟨12⟩ ⟨7⟩ ⟨5⟩ on strings 6, 5 and 4.
The open string is the part's tuning's — a tuning written out included — and under a file
`capo N` it is the capo's, written as it sounds (`fis,4@harmonic(12)` under `capo 2`). Where two
strings are open at one pitch, write the string: `d'4\1@harmonic(12)`. A note after it in
relative octave mode is read from the note written. MIDI plays the sounding pitch; the `.ly`
twin writes LilyPond's `\harmonicByFret #12 e,4\6`; MusicXML writes the sounding pitch, the
diamond, `<harmonic><natural/><sounding-pitch/>` and, on the tab staff, `<string>` and `<fret>`.

Errors: a fret that is not one of the nine (LYS4070); a part that is not a fretted instrument's
(LYS4071); a chord or a chord member instead of a single note (LYS4072 — harmonics on several
strings at once are written in voices); a note that is not an open string (LYS4073). Only a
number glued inside the parentheses is a fret: `e'4@harmonic(d' c')` is still the circle and a
slur.

## Guitar Bends, Lines and Technique Letters

`@bend(half|full|N)` draws a bend-up: a rising arrow off the note's right, labelled in
steps. `half` is one semitone, `full` two, and `N` is 1–12 semitones (`@bend(3)` prints
`1½`). It is drawn on the staff and on the tab and is silent in MIDI; MusicXML writes it as
`<bend><bend-alter>`, and the `.ly` twin drops it with a warning that says why: LilyPond's bend
spanner (`\^`) runs from one written note to another, and `@bend` is one note and an amount (the
same for its `@release`).

`@release` lets a bend back. On the bent note itself it is up and back within the note — the
arrow up with its amount, then an arrow down; on the note right after a bent one it is the arrow
down to that note (the next note of the same voice — a rest or another note between them breaks
the pair). A `@release` with no bend before it is an error (LYS4067). MusicXML writes it as a
`<bend>` with `<release/>`.

```
a'4@bend(full)@release r4  a'4@bend(full) a'4@release |
```

Three lines mark a run of a guitar's notes. Each is written on the first note and closed, by
its own name, on the **last** note it covers:

| Written | Printed | Played |
|---|---|---|
| `e,8@palmMute e, e, e,@!palmMute` | P.M. and a dashed line ending in a hook | each note half its length |
| `e,8@letRing b, e g@!letRing` | *let ring* and the same line | each note sounds to the end of the run's last note (or until its pitch is struck again) |
| `b,8@barre(7) fis b d'@!barre` | CVII and the same line — `@barre(7 half)` prints ½CVII | unchanged |

The lines stand above the staff, and above a tab that stands alone; a tab beside its staff
repeats none of them. They are independent: a palm mute runs under a barre, and either beside a
`@rit`. A barre's fret is 1 to 24. A `@barre(N)` with no `@!barre` after it — or with another
`@barre` before any end — is one note's barre: its label alone. A palm mute or a let ring that
is never closed is an error (LYS4018); a barre with no fret, a fret out of range or another word
is LYS4065. LilyPond has no command for any of the three: the `.ly` twin writes each as a text
spanner with its word and a hook (one such spanner at a time in a LilyPond voice), and MusicXML
as the word and a dashed `<bracket>`.

`@vibrato` on a fretted instrument's note (a guitar, a bass, a ukulele, a banjo, a mandolin)
draws the wavy line above the note, on the staff and the tab, for the note's length; the sound
is unchanged. It takes no numbers there (LYS4066) — on any other part `@vibrato` is the singer's
mark, heard and not drawn. MusicXML writes a `<wavy-line>`; the twin a trill spanner with no *tr*.

```
e'2@vibrato b4@vibrato g4 |
```

`@hammerOn`, `@pullOff` and `@tap` print the tab letters H, P and T, small and italic,
opposite the stem; `.up` / `.down` force the side. They are drawn on a `tab` staff as well.
The `.ly` twin writes each as a text script (`-\markup { \italic "H" }`); MusicXML writes
`<hammer-on>` / `<pull-off>` from the previous note, and `<tap/>`.

```
c4@hammerOn d@pullOff e@tap f@bend(full) |
```

## Checks — `check`

A `check` line turns a check on for the file — a pragma, as `#pragma warning` is in C#. It
changes nothing that is drawn, played or exported; what the check finds is information (a blue
squiggle), never an error, because the rules are a style's.

```
part s { instrument soprano }
part a { instrument alto }
part t { instrument tenor }
part b { instrument voice-bass }

check voiceLeading s a t b      // the voices, highest first
```

`check voiceLeading` is for four-part (SATB) writing — hymns, chorales, harmony exercises. It
compares the parts named, by their sounding pitches:

- **Parallel fifths and octaves** (LYS3002): two voices a fifth (or an octave, or a unison)
  apart that both move to the same interval again — contrary motion included (a fifth to a
  twelfth). A voice that holds or repeats its note does not count.
- **Crossed voices** (LYS3003): a lower voice above the one over it.
- **Spacing** (LYS3004): neighbouring upper voices more than an octave apart, or the lowest two
  more than a twelfth.
- **Overlapping voices** (LYS3005): a voice moving past where its neighbour just was — the lower
  above the upper's last note, or the upper below the lower's.
- **Hidden fifths and octaves** (LYS3006): the outer voices moving the same way into a fifth or an
  octave while the top voice leaps (a step into it is the allowed case).

A rest breaks the line. A hymn written two voices to a staff is named by its staves:

```
part upper { clef treble }
part lower { clef bass }
check voiceLeading upper lower
section A {
  upper { voice sop { e'4 f' g' a' | } alt { c'4 c' e' f' | } }   // or: <c' e'>4 <c' f'> …
  lower { voice ten { g4 a c' c' | } bas { c4 f, c d | } }
}
```

The branches of a part's `voice { } { }` are its voices, the first one highest, called by the
branch's name when it has one (else `upper/1`, `upper/2`); a part most of whose notes are chords
gives its voices from the chord's top note down. One note written where two voices sing it (a
unison) is shared, and two voices moving on the same written notes are not parallels. A part
of one voice with an occasional chord (divisi) stays one voice, read by its top note (the lowest
voice of all by its bottom one). A check Lily# does not have, a part the file does not declare,
a part named twice or fewer than two parts is an error (LYS3001). Renaming a part renames it on
the `check` line too.

## Comments

```
// This is a line comment
/* This is a
   block comment */
```

## Reserved Words

The following words are keywords. A **part or section name may still be any of them**
except the structural ones (2026-10-03): the words that open a block of their own where a
name could stand — `voice` `lyrics` `chords` `strokes` `section` `part` `phrase` `form` `score` `tab`
`staff` `ossia` `grandStaff` `staffGroup` `choirStaff` `condensedStaff` `combinedStaff`
`layout` `paper` `fonts` `grace` `acciaccatura` `appoggiatura` `afterGrace` `cue` — plus the section
settings and item-head directives `key` `time` `tempo` `partial` `override` `revert` `once`
`using` `title` `subtitle` `composer` `poet` `arranger` `copyright`, and the words a form body reads as items of
its own, `segno` `fine` `coda` `dc` `ds` `al` `to` `break` `noBreak` `pageBreak`
`noPageBreak` (a section is named by the same rule). Everything else names a part: `part p`,
`part bass`, `part percussion`, `part q`, `part c` all compile (the list is
`SyntaxFacts.PartNameReservedVocabulary`, and the error for a reserved name prints it).
A **phrase name** is narrower, because a phrase is referenced *bare in a music stream*:
an identifier, the four clef words `treble` `bass` `alto` `tenor`, or a dynamic word
`ppp` `pp` `p` `mp` `mf` `ff` `fff` (a bare `p` in music was an error, so it now plays the
phrase). Any other keyword — and `f`, which is the note F — is refused at the declaration
(LYS1030). A variable name is an identifier.

| Group | Words |
|-------|-------|
| Structure | `section` `form` `using` `tab` `ossia` `transpose` `octave` `pitch` `instrument` `percussion` `drummap` |
| Score / layout | `score` `part` `strokes` `staff` `grandStaff` `staffGroup` `choirStaff` `condensedStaff` `combinedStaff` `voice` `phrase` `repeat` `break` `noBreak` `pageBreak` `noPageBreak` `partial` `embedded` `fonts` `paper` `layout` |
| Metadata | `title` `subtitle` `composer` `poet` `arranger` `copyright` `tempo` `time` `key` `clef` |
| Modes | `major` `minor` `ionian` `dorian` `phrygian` `lydian` `mixolydian` `aeolian` `locrian` |
| Clef names | `treble` `bass` `alto` `tenor` `treble_8` `bass_8` `soprano` `mezzosoprano` `baritone` |
| Notation | `tuplet` `grace` `acciaccatura` `appoggiatura` `afterGrace` `cue` `lyrics` `chords` `tuning` |
| Overrides | `override` `revert` `once` |
| Navigation (form block) | `segno` `fine` `coda` `dc` `ds` `al` `to` |
| Dynamics | `ppp` `pp` `p` `mp` `mf` `f` `ff` `fff` |

⚠️ The `fonts { }` keys (`serif` `header` `stanza` `chord` `barNumbers` …) are **not**
reserved words — they are read inside that block only, against the role vocabulary, so
they stay free as part / section / phrase names. Several of them (`title`, `lyrics`,
`chords`, `tempo`, `instrument`, `tuplet`, `time`, `tab`) are reserved for other reasons and
appear above. The `paper { }` keys and units (`paperWidth`, `mm`, `basicDistance`, …)
are free the same way.

⚠️ Measured word by word against `Lexer.GetKeywordKind` on 2026-08-16, by asking whether
each can name a part. Five words this table listed are **not** reserved and name a part
fine — `include`, `let`, `use`, `chordnames`, `tabStaff` — and the sixteen added above are.
`structure` and `render` left the language when they became `form` and `score`.

Notes:

- Single letters `a`–`g` are pitch names; `r`/`R` are rests, `s` is a spacer rest.
- **Reserved in music only:** `q` (repeats the previous chord), `chord` and `diagram` (chords
  that sound, `chord(C x32010)`, `diagram(C x32010)`) and the drum-kit names (`bd`, `sn`, `hh`, …). A music
  stream reads them as music items, so a **phrase** cannot be named any of them (LYS1030); a
  part, a section or a `fonts` key still can (`part chord { … }` compiles).
- **`tab X Y` reads a declared part first** (2026-10-03): with a part named `bass` in the
  file, `tab bass click` is part `bass`'s tab plus `click` played to MIDI only — the same
  bare-part-name item that follows a staff — and LYS1044 says so when `bass` is a tuning
  word too. With no such part — or with the same word twice, `tab bass bass` — it is the
  `bass` tuning over the part. For the tuning over a part that shares a tuning
  word's name, write the synonym: `tab bass4 click`.
- Articulation, ornament, dynamic-text and mark **names** (`staccato`, `tr`, `mordent`,
  `cresc`, `dim`, `segno`, …) are resolved from the `@name` text and are **not** reserved
  as identifiers — `tr`, `acc`, `ten`, `dim` etc. remain usable as your own names.
- **Keyword spelling is exact, including case.** `Lexer.GetKeywordKind` matches whole
  strings and the lexer has no case-folding path at all, so `grandstaff` is not a spelling
  of `grandStaff` — it is an ordinary identifier, and names a part fine (measured). Written
  where a keyword belongs it is refused exactly like any other unknown word.
