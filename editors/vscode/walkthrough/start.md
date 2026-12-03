# Get started with Lily#

Lily# is a music notation language: you write the music as text, and the preview beside it
engraves it as sheet music and plays it.

## The screen

| Left: the text | Right: the preview |
|---|---|
| The `.lys` file — notes, words, chords, written as text | The score, engraved as you type. **▶** plays it, the notes lighting as they sound |

Click a note in the preview and the caret goes to it in the text; move the caret, and its note
lights in the preview. If the preview is not open, press `Ctrl+K V`.

## What a score looks like

```lys
title "A first tune"
time 4/4
part melody { clef treble }
section A {
  melody { c'4 d' e' f' | g'2 g' | }
}
form { A }
score { staff melody }
```

`c'4` is a C, the quarter note above middle C; `|` ends a bar. Parts are the players, sections
the pieces of the song, `form` the order they are played in, and `score` what is printed.

## Where a piece starts

**New Score…** — also *File > New File… → Lily# Score (.lys)…*:

| Start | What you get |
|---|---|
| **Blank** | A score from the New Score template, which you can make your own (the ⚙ beside it) |
| **Compose with AI…** | Copilot's chat writes a new piece from what you describe |
| **Audio (MP3, WAV, …)…** | A song written down from a recording by Orecchiante: the chords, the sung melody and its words, the bass and the drums, the recording playing beside it |
| **Scan (PDF, image)…** | Printed music read by Calamo |
| **MusicXML, MIDI or ABC…** | A file from another program, brought in |

## Learning it

- **The lessons**: in any `.lys`, type `lesson` on a new line and pick one of the twelve. Each is a
  score with a step or two to try, then `NEXT` names the next.
- **While you type**, `Ctrl+Space` lists what can come next, and hovering a word explains it.
- **The whole guide** is on the site: [yotsuda.github.io/LilySharp](https://yotsuda.github.io/LilySharp/).
