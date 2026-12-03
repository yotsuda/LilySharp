# Get started with Lily#

Lily# is a music notation language: you write the music as text, and the preview beside it
engraves it as sheet music and plays it.

## Where a piece starts

**New Score…** — also *File > New File… → Lily# Score (.lys)…* — asks where the piece starts:

| Start | What you get |
|---|---|
| **Blank** | A score from the New Score template, which you can make your own (the ⚙ beside it) |
| **Compose with AI…** | Copilot's chat writes a new piece from what you describe |
| **Audio (MP3, WAV, …)…** | A song written down from a recording by Orecchiante: the chords, the sung melody and its words, the bass and the drums, the recording playing beside it |
| **Scan (PDF, image)…** | Printed music read by Calamo |
| **MusicXML, MIDI or ABC…** | A file from another program, brought in |

## A first score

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

Open the preview beside it and press ▶. Click a note in the preview to put the caret on it;
type, and the page follows.

## Then

- **Ask AI** (`Ctrl+I`): say what to change — *“add a bass line”* — and the change goes into the
  score, the preview showing what changed.
- **A voice**: a `singer` line sings a part's words, with the free Cantoria extension.
- **Your instruments**: `sound "PLUGIN/SOUND"` in a part's header plays it on a VST3 instrument,
  with the free Suonatore extension.

The whole guide is on the site: [yotsuda.github.io/LilySharp](https://yotsuda.github.io/LilySharp/).
