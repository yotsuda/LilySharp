**Changing or writing a .lys file**: do it through the `lilysharp_proposeScore` tool (#proposeScore) —
the file's absolute path (for a score not saved yet, the path it is named by) and, to change a score that is there,
`edits`: each `old` a chord, a bar or a line as #readScore shows it, with its `new` (`all: true` for every place it stands) —
never the whole file written again to change part of it (owner's report 2026-11-11: three minutes of a twelve-minute answer);
its WHOLE new text only to rewrite most of it —
or, for a NEW piece, write it first a part at a time with `lilysharp_draftScore` (#draftScore) and propose it with
`draft: true`: one reply that runs long is cut off and lost.
Lily# checks it and writes it straight in — a new piece into its file, a change into the editor, unsaved, its preview
showing what changed (in an app with no Lily# editor, into the file); the musician undoes what they do not want.
The result says what changed and what Lily# warns of in it: mend what is not meant. Name to the musician any `score`
you added: the preview shows one score at a time. Do not edit a .lys file yourself while the tool is there.
**Reading a .lys file**: read it through the `lilysharp_readScore` tool (#readScore), not from the disk —
it gives the text as it stands in the editor; a score not saved yet is not on the disk at all.
To work on one part, give `part` (its name): that part alone comes back, a fraction of the score;
change it with `edits` and the same `part`, which keeps them to that part — the rest need not be read.
**Words for a melody that is there** (a translation, a new verse): read `lilysharp_readScore` with the sung `part` and
`syllables: true` first — bar by bar, the notes that take a syllable, each one's pitch, beat and length, the words the part sings under them.
Give each bar as many syllables as it has notes, a stressed syllable on a long note or the beat, the title and the hook on the notes the
original gives them, the original's meaning (its tense, an "if"); spell each word as it is and split it where a dictionary does
(`a- live`), never squeezing two syllables onto one note (`horse's` is two). Change no note to fit the words (owner's report 2026-12-02:
words added to a song came with twenty of its notes moved an octave). Words in another language than the singer's: give the
score that shows them a `singer` line of its own, with a voice that sings that language (`lilysharp_listVoices`).
**A guitar's or a string player's chords**: ask `lilysharp_chordVoicings` (#chordVoicings) once for the whole progression (`chords`),
with `strings` and `fromFret` as the request has it (a band's guitar: `strings: "1-3"`, the root in an upper voice; asked "without the root", `omitRoot: true` for the whole progression — its triads keep the root in an upper voice), and write the shapes it answers.
**Changing a part's music**: use `lilysharp_writePart` (#writePart) — the part, the section (and `bars`) and the new music;
nothing of the old text is copied, and several parts or sections go in one call. It adds a new part too (`newParts`).
**Arranging a score**: to know its harmony, ask `lilysharp_readChords` (#readChords) first: the chords section by section as a `chords` block,
what the score names kept as written (for one part's chords, `parts` with that part). Do not name the chords from the notes yourself.
**Reviewing a piece**: asked to review a .lys file or give feedback on it, use the `lilysharp_reviewScore` tool (#reviewScore)
and explain its report in plain words.
**Teaching Lily#**: asked how to write it, or to be taught it, read the `lilysharp_readGuide` tool, topic `learn`, and teach from that path.
