# Singing the lyrics — the preview's voice through Cantoria

The preview plays every part through a sound font (`docs/playback-design.md`); a part that
carries lyrics sounds as the instrument its preset names, and the words are only read. The
owner asked (2026-11-08, session 1124) that the preview sing them. This page records what was
found, what was decided, and the design: Lily# resolves the sung part to a score in seconds,
a separate engine turns it into a voice, and the editor plays that voice beside the synth.
LILYSHARP-OWN throughout — LilyPond writes no sound.

The score spellings here (`lyrics NAME sings PART`) were replaced on 2026-11-10:
`docs/lyrics-singer-design.md` and `GRAMMAR.md` say what is written now.

## 1. What was found (2026-11-08)

- **OpenUtau** (MIT, C#) has the best open singing stack — its DiffSinger inference is C# over
  ONNX Runtime — but no command line: it renders from its GUI only (a CLI pull request,
  #2162, is unmerged), and it ships no voice. Not a backend today.
- **NEUTRINO** (Tau, v3.2.x; closed-source freeware; Japanese) has one: a MusicXML goes
  through `musicXMLtoLabel` to Sinsy labels, a resident `neutrino_server` renders them, and
  `neutrino_client` talks to it. It needs hiragana or katakana on every note, `ー` for a
  melisma, inserts a bar of rest when the score opens on a note, and ignores slurs, dynamics
  and tempo marks. A warm render is about a tenth of real time on this machine (RTX 5070 Ti),
  a cold one 3–50 s (the CUDA kernel cache). Its EULA forbids voice-conversion use; it is
  invoked, never included.
- **Cantoria** (`C:\MyProj\cantoria`, Apache-2.0, the owner's) was started for this: a
  `.NET` library with one contract — a *sung score* in, mono audio out (`ISinger`) — a CLI
  (`cantoria sing score.json -o out.wav`), and a `neutrino` backend that sings today; a
  `diffsinger` backend (in-process ONNX, after OpenUtau) is planned. It ships no voice. **A
  separate repository on purpose** (owner's decision 2026-11-08): Lily# is GPL-3.0 and
  Cantoria Apache-2.0, so Lily# may use Cantoria, Cantoria must never depend on Lily#, and
  any other notation program may use it.

## 2. The division of labour

- **Lily# knows the music.** Which note each syllable stands on is already answered once for
  every file (`Svg.Collector.SungSyllables`: the page's placement, used by the MIDI's lyric
  events and the MusicXML's `<lyric>`), and the notes' seconds are the playback's
  (`MidiExporter` with the tempo map, as `lilysharp/playback` flattens them). The sung score
  is one more reading of the same two answers — no counting of its own (the 2026-11-04
  lesson: a file that counted syllables itself drifted from the page).
- **Cantoria knows the voice.** Phonemes, pitch curves, the engine's quirks (NEUTRINO's
  lead-in bar, its `ー`, its label format) stay there, behind the score contract. Lily#
  never sees a label or a model.
- **The editor plays both.** The webview owns the clock (the AudioContext); the voice is an
  `AudioBuffer` started at the playback's zero, through the same limiter as the synth.

## 3. The sung score (Cantoria's contract, as Lily# fills it)

```json
{ "sampleRate": 48000, "language": "ja",
  "notes": [ { "start": 0.0, "duration": 0.682, "pitch": 60, "lyric": "ゆ" },
             { "start": 0.682, "duration": 0.227, "pitch": 62, "melisma": true },
             { "start": 0.909, "duration": 0.682, "pitch": 60, "lyric": "き", "breath": true } ] }
```

- **Seconds, not ticks**: tempo, meter, repeats and the practice speed are resolved before
  the engine sees anything. Gaps are rests. `pitch` is MIDI (fractional for a quarter tone).
- **A lead of 0.3 s before the score's 0** (`VOICE_LEAD_S`, `SungScoreJson.Lead`; session 1147):
  every note is sent 0.3 s later than the score says, and the WAV's 0.3 s is the score's 0. The
  room is for the first syllable's consonant, which a singer places BEFORE the beat: rendered
  from the score's 0 it was cut away — NEUTRINO's さ at 0 had its s from −0.103 to +0.011 s, and
  the 11 ms left sounded as た (owner's report 2026-11-08). Inside the score a consonant lies in
  the previous syllable or a rest and was never cut; only the piece's first syllable was. The
  page keeps `lead` with each voice and measures `pre`, how much sound the lead holds (the
  first sample over 0.02, `soundStart`): a Play from the score's 0 with no count-in starts the
  instruments `pre` later and the voice from its consonant (`withVoiceLead`; a count-in gives
  the room itself; a start inside the score, or on a MIDI output, pulls nothing). An export
  moves the whole file — notes, lit notes, the count-in's lead, the voices — by `pre`;
  `lysc wav --singer` the same (`WavRenderer.RenderWithVoices`, "Voice lead: 0.10 s" in its
  notes). Cantoria is not changed: the lead is a rest to it.
  ⚠️ Rounded at the note's ENDS (`start` and `start + duration` each rounded, the duration
  their difference), never start and duration apart: sixteenths at 132 are repeating
  decimals, and the engine refuses notes that overlap — 雪やこんこ's melody was refused with
  "note 22 at 6.364 s starts before note 21 ends (6.364 s)" until session 1144
  (`singerCore.cantoriaScore`, `Audio.SungScoreJson`; Cantoria's `ScoreJson.Read` also trims
  an overlap under a millisecond as a caller's rounding).
- **A syllable, not phonemes**, in the language's own script. `lyric` is the page's text
  with no connector (the hyphen and the extender are `LyricItem.ConnectorType`, not text);
  an elision (`ろ~う`, printed ろ‿う) is one note's syllable and a Japanese voice is sent both
  kana with the tie taken out (`ろう`; 2026-11-13 — sent as printed it was "not kana", as the
  VSQX's was until the same day); another language's elision goes as written.
- **`melisma: true`** on a note that carries the previous syllable's vowel on: a note the words
  HOLD — a `_` or a detached `~` holder, a slur's notes after its first, the end of a tie that
  the MIDI did not merge, a grace note. A note with no syllable that nothing holds is not sung
  (owner's decision 2026-12-01, §4: to hold a vowel, write `_`; `__` draws a line and holds
  nothing by itself). A chord in a sung part sings its top note.
- **`breath: true`** on the last note before a rest (a gap in the part), on a note marked
  `@breath`, and on the part's last note — where a singer breathes; the engine shapes the phrase
  end. An `@breath` with a sung note right after it takes the room out of its own note (a quarter
  of a second, at most a third of the note), so the next note still starts on its beat. `@caesura`
  sings the same way, in silence. A syllable a hyphen joins to the next carries `hyphen: true`, so an
  English voice can look the word up whole (session 1190). An `@breath` with a note right after it is also `inhale: true`
  (owner's decisions 2026-11-09, session 1184: an audible breath there, none before a rest, and none
  made from noise): NEUTRINO then gets no rest and sings its own `br` phoneme from the breath mark,
  the model choosing its length; DiffSinger puts the voice's `AP` in the gap, as at any breath.
- **`level` / `levelEnd`** on a note: its loudness as a factor on the sung audio, from the velocity
  the instruments play at on the square law of their volume (1 for a part with no marking).
  Measured 2026-11-09: NEUTRINO reads a dynamic in its MusicXML and sings no louder, pp and ff alike,
  so Cantoria scales what was sung (`SungLevels`). A hairpin swells across its notes to the next
  level written, or two dynamics on when none follows; the MIDI does not ramp it.
- **Grace notes are sung**: a leading grace takes the syllable of its note and the note carries the
  vowel on; an `afterGrace` run carries the vowel of the note before it.
- **Which parts sing**: every part a placed lyrics row sings (the same set the MIDI gives
  lyric events to), one voice per (part, lyrics track); verses sing on their own pass as the
  MIDI already does (`SingLyrics`' pass rule). A part with no words is not a voice.
  **A sung part is a singer, whatever its `instrument` or `midiInstrument` says** (owner's
  decision 2026-11-08: "if the score sings the part, the voice sounds"): its instrument is the
  **stand-in** — what the `.mid` plays, and what the preview plays while there is no voice (no
  engine, syllables not kana, not rendered yet, the menu's ♪ switched off). A singer that names
  no instrument and no preset stands in with the General MIDI choir (`GeneralMidi.ChoirAahs`,
  `MidiExporter.SplitIntoPartTracks`), not LilyPond's acoustic grand. **One sound a staff**
  (owner's decision 2026-11-08, evening): the words belong to the staff they are printed
  under. A staff row with a lyrics row under it that sings its part is a singer's staff — the
  voice; a staff row of the same part with no words under it is an instrument's — so
  `staff melody  staff melody  lyrics verse sings melody  staff melody` sounds the melody
  both ways, once each, while `staff melody  lyrics verse sings melody` is voice alone. A
  lyrics row belongs to the nearest staff of its part above it (the page draws it there), else
  the first such staff below. **A row that sings a part no staff shows makes that part an
  unseen singer** (owner's decision 2026-11-09, 雪やこんこ: `staff m2  lyrics verse sings
  melody` — "the melody's notes are not drawn, and the song must be sung"): the page already
  places such a row by the melody's rhythm (`MeasureCollector.CollectMelodyFor`, LilyPond's
  `\lyricsto` over a NullVoice) and now keeps that melody on the model
  (`MultiStaffScore.RowMelodies`); `SungSyllables` puts the syllables on its notes, the MIDI
  export sounds the part beside the parts the score engraves (`SungStaves.UnseenSungParts`,
  the stand-in sound — so the `.mid` carries it too), and `SungStaves` lists it as sung and
  not played, after the staves. The preview then sings it with nothing to light; the practice
  menu shows `♪ melody` and no italic `melody`. Until then the words of a part no staff
  showed gave no voice. The MusicXML has no part to write those words on and leaves them out.
  `Svg.Collector.SungStaves` reads all this off the score's rows for `lilysharp/playback`
  (`Sung`, `Played`); the preview lets the voice stand in for the instrument only where the
  part is sung and not played.
- **Words are sung where a voice is asked for** (owner's decision 2026-11-10, session 1217):
  a `singer` reaching them, or the part's `instrument` being a voice (`InstrumentDefaults.IsVoice`:
  soprano, alto, tenor, baritone, voice-bass); `Music.LyricSinger.SungReaderOf` is the one reading.
  A clef asks for nothing. Other words are printed only: `SungVoices` gives them no voice and the
  engine is not run; `SungStaves` lists the staff as played and the part in `PrintedWords`, which
  the editor says once on Play; the part sounds as any part does, its instrument, else the piano (owner's decision 2026-11-10: the choir stand-in is for a voice asked for, as words alone do not ask for one). A part no
  staff shows with no voice asked for sounds the same way. The reasons: what is heard is said by
  the score and not by the machine, words printed over an instrument keep the instrument, and
  no render runs for words nobody asked to hear.
- **Language**: a fact of the words (session 1167): `language NAME` on the file or a lyrics
  track, `japanese` when nothing is written (`Music.LyricLanguage`); the voice's `Language` is
  its first words' tag, and only Japanese words are checked for kana. Otherwise the score is
  passed as it is and the engine answers that it cannot sing it (NEUTRINO: kanji, romaji).
  **Latin letters under a Japanese voice** (Orecchiante's request 29, 2026-11-27; owner: "Ah failed
  the voice — let the voice side sing it", then "put the error on the lyrics line"): a syllable with
  no reading is sung as kana when each of its elision halves is kana or a word of a small table
  (`Music.LatinKana`, Orecchiante's `Kana.Sung`: ah → あぁ, oh → おぅ, yeah → いぇー, baby → べいびー …;
  the marks around a word dropped, full-width letters folded, `Oh~yeah` → おぅいぇー on one note),
  said once (`SungVoices.SungAsKana`, a notice of no place). A reading still wins. Any other
  syllable with no reading that is not kana (a word not in the table, a kanji) is NOT SUNG: the
  voice rests on its note and on the notes it holds, and sings the rest — the whole part used to go
  to the engine, which refused it, and the part fell back to its instrument. The file says where:
  LYS4087, an error at the syllable (`Semantics.UnsungSyllableValidator`, words a singer line sings
  in Japanese). A reading that is not kana is still handed to the voice as written (LYS4037).
  `lysc timeline`'s `sung` follows: it is what is sung (`Ah` there is あぁ).
- **Singer** (session 1168): `singer "…"` on the part, the track or the score's row, the nearest
  winning (`Music.LyricSinger`, `SungVoice.Singer`). Lily# carries the string; the Cantoria
  extension resolves it (`resolveSinger`: the named voice when installed, else the default voice of
  the gender, with a sentence when that was not asked for), and the resolved voice is the cache
  key's. The gender (`SungVoice.Gender`, owner's decision session 1187) is what the singer's word
  says, else the part's preset, else its clef. The two default voices are the settings
  `cantoria.general.defaultFemaleVoice` and `cantoria.general.defaultMaleVoice`. Between the quotes the
  editor asks the server for the words' language (`lilysharp/singerSlot`) and offers the voices
  that sing it (`singerChoices`); a voice not saying what it sings is
  left out. `lysc wav --singer` sings a written `engine/name` and takes a role as the default. The editor shows the
  engine's sentence once per score and plays the instruments alone.
- **A pitch move as a bend** (Cantoria's request 2, 2026-11-22; session 1375, a trial — Cantoria's
  own and the owner's ears not yet): the jazz bends the page already draws are sung —
  `@scoop` / `@plop` into the head (±200 cents over the first 0.15 s, at most 30 % of the note),
  `@fall` / `@doit` out of the end (∓400 cents, the LilyPond twin's `\bendAfter #-4`, over the
  last 0.35 s, at most 40 %), `@glissando` / `@slide` on to the next sung note's pitch over the
  note's second half (not past a breath or a rest: a phrase's last note slides nowhere; a fall
  written with it wins). `MidiNote.Glide` → `SungNote.Glide` → `SungVoices.Bend` after the
  singer line's `up`/`octave` placed the notes (a harmony slides to its own next pitch) → the
  score's `"bend": [[s, cents], …]`, no point past the note's written duration (the two ends
  round apart by a millionth at some tempos — `SungBendTests` sweeps 40 to 200). WHY no new
  syntax: the marks are written for the page already, and a singer reading a lead sheet sings
  them; a `\bendAfter` amount is not written in Lily# (one size). Measured on diffsinger/Nishiren
  (Lab `sessions/p1375/ph`, `pitch.ps1`): the fall goes 69 → 65 by the note's end, the scoop
  starts 1.6 semitones under, the slide is 2.4 above E three quarters of the way to G.
- **Phonemes on a syllable** (Cantoria's request 1, 2026-11-22; session 1375 — the shape was left
  to Lily#): `병[/pp.y.eo.NG/]`, glued last, after the word or its reading. It rides the reading's
  path (`LyricReading.Phonemes` → `LyricSyllableReader` → `SungSyllables` → `LyricEvent.Phonemes`
  → `SungNote.Phonemes`) and is the score's `"phonemes": "pp y eo NG"` beside the `lyric`, which
  stays (Cantoria names the note by it). WHY THESE CHOICES: ⑴ on the syllable and not on the
  `singer` line — the fix is of a word, where the word is written, as the reading is; a voice
  that does not know a symbol says so by the note (Cantoria's `has no sound for … its phonemes
  are written …`), so switching singers is told, not hidden; ⑵ `.` between the symbols, as a
  space ends a syllable, and `[/ /]` as Cantoria proposed (a phonemic transcription's slashes);
  ⑶ last on the syllable, so a reading and the phonemes stack (`漢[かん][/k.a.N/]`: NEUTRINO and
  VOICEVOX read かん, DiffSinger sings k a N); ⑷ on the syllable's note only — a melisma or a
  vowel sung again after a breath has its own tick, which the table is not keyed by; ⑸ no file
  but the sung score writes them (the VSQX's symbols are VOCALOID's, not the voice's). ⚠️ `[//]`
  is a line comment, not an empty bracket (`//`).
- **Expressions on a syllable** (Cantoria's request 4, 2026-12-01; the owner's idea of 2026-11-29):
  `ゆ@breathy`, `漢[かん]@whisper`, `き@whisper@breathOut`, glued LAST, after the reading and the
  phonemes; on a verse, `verse 2@whisper { … }`; on a lyrics block, glued to its keyword,
  `lyrics@whisper words { … }` (owner's decision 2026-12-01). Nine words (`Music.LyricExpressions`): breathy
  whisper (breath), tense relaxed (tension), dark bright (colour), breathOut crisp kobushi (once);
  and `@ord`, Lily#'s own, which takes the blocks' words off one syllable. They ride the phonemes'
  path (`LyricReading.Parse` → `LyricSyllableReader`, which resolves the track block's and the
  verse's words with the syllable's → `SungSyllables` → `LyricEvent.Expressions` → `SungNote.Expressions`) and are the
  score's `"expressions": ["whisper", "breathOut"]` on the syllable's note — the editor's DTO `Ex`,
  `cantoriaScore` splits it, so the voice's key changes with them. WHY THESE CHOICES: ⑴ on the
  WORD, not the note — the note's `@` is what the page draws (`@scoop`, `@vibrato`), the voice's
  colour of a word is the word's, as its phonemes are; one thing has one place, so each place
  refuses the other's with "write it on the note / on the syllable" (LYS4088); ⑵ three reaches,
  all visible — the syllable, the verse's braces, the lyrics block's braces — and nothing carried
  on past them (an AI writer loses a state opened far away; Cantoria's §3): a track written in
  several blocks has each block's words for that block alone; ⑶ resolved HERE, not by the engine:
  on each axis the innermost wins (block < verse < syllable), `@ord` drops both blocks' words,
  other axes stack, and a once-word on a block is sung on every syllable in it, as an axis word
  is (one rule for a block's words); the words are sent in the vocabulary's order, so the same
  words written in another order are the same score (and the same render). The block's words
  sit on the KEYWORD, not after the name — the parser makes `lyrics@whisper` one token, so the
  name, `language` and the brace keep the slots every reader finds them by
  (`LyricsBlockSyntax.Expressions` reads them; `lyrics@whisper language { }` is still a track
  named language); ⑷ on the syllable's note only, as the phonemes — Cantoria spreads them over
  the melisma; a vowel sung again after a breath is still the syllable (Cantoria's answer,
  2026-12-01): it keeps the words of an axis (a whisper goes on), crisp and kobushi stay on the
  first note (the vowel has no consonant; a kobushi turns once), and breathOut — the END of the
  syllable fading into breath — moves to the last vowel sung again (with none, it stays on the
  syllable's note; Cantoria cannot tell a vowel sung again from a new syllable); ⑸ any case is read (Cantoria's
  contract), the canonical spelling sent; ⑹ no page, MusicXML, LilyPond, .mid or VSQX writes them
  (the page may later print a vocal score's small italics; not yet). A lyric that truly holds an
  `@` is quoted: `"a@b"`.
- **What the engine says, as data** (Lily#'s request 3 to Cantoria, 2026-11-30; Cantoria's
  `docs/design.md` §4.1 holds the kinds): the editor reads the `said` of a voice sung and the
  `problem` of a failure (Cantoria's `SingError`) — a `kind`, the `notes` by their place in the
  score sent (the voice's notes, one for one: `cantoriaScore`), its fields, the `message`. Never
  the sentence's wording: `singerCore.ts` (`singerFailureCause` by kind, `unsungSyllable` and
  `silentSyllables` by `notes`, `missingWrittenPhoneme` by `written`). A kind Lily# has no words
  for shows its `message`; Lily#'s own give-up is an `engine-timeout` of its own making. Core's
  `lysc wav --singer` reads the same data off `cantoria sing … --json`'s one stdout line
  (`Audio.EngineSaid`, `Audio.SingerFailure` by kind; Cantoria's reply of 2026-12-01, §8), and a
  DiffSinger voice with no vocoder is `no-vocoder`. Only Cantoria's `plan` still answers in
  sentences (its reasons, `unsingableIn`), where a vocoder's want is known by its words.
- **Kanji with a reading** (owner's decision 2026-11-08, session 1138): the reading is glued to
  the word in the syllable — `漢[かん]` prints 漢 and sings かん, `大[おお]空[ぞら]` prints 大空
  and sings おおぞら (`Music.LyricReading`; GRAMMAR.md `LyricText`). One row, one place: the file
  that prints the kanji says how it is sung, and nothing is counted twice — the page's syllable
  carries the printed word, `SungSyllables` reads the sung word off the same token by its source
  offset, `LyricEvent.Sung` carries it to `SungVoices`. The MusicXML `<text>` and the LilyPond
  twin keep the PRINTED word (neither format has a reading); the VSQX sings the reading, and the
  `.mid`'s lyric events carry it too since 2026-11-12 (owner's decision: a .mid's words are as
  sung, `lyrics-singer-design.md` §16 — until then they printed the kanji, as a karaoke display
  shows the words as written). No ruby is printed (the
  page is unchanged; LilyPond prints none). A malformed reading is LYS4036, one that is not kana
  LYS4037; a kanji with no reading is still the engine's one sentence.

## 4. The server: `lilysharp/sung`

- **Params**: `textDocument`, `renderName` (the score, as `lilysharp/playback`).
- **Answer**: `Voices[]` — `{ Part, Track, Language, Notes[] }` with `Notes` in the contract's
  shape (`T`, `D`, `P`, `L`, `M`, `B`, and `S` the source offset so the voice's notes can be
  told apart in the playback list) — and `Error`.
- **How it is built** (`LilySharp.Core/Midi/SungVoices.cs`, session 1125): the same
  `MidiExporter.Export` the playback uses, and the same clock (`MidiClock.SecondsOf`, which
  `ScorePlayback.Of` now reads too). The lyric events carry the part that sings them
  (`LyricEvent.Part`, written by `SingLyrics`; the events all land on the first part track), so
  a voice is a part's events over that part's notes. The rules, as built:
  - At each onset the highest note of the voice the words stand on most (a chord sings its
    top; a part in two voices sings the one its syllables are on); grace notes and drums are
    not sung; a note is cut where the next begins.
  - A note whose onset carries words takes them. **A note with no words is sung only where the
    words HOLD the syllable before over it** (owner's decision 2026-12-01: "伸ばしたいときは _
    を書かないといけない、という方がわかりやすい" — to hold a vowel you write `_`): a `_` or a
    detached `~` takes its note and holds; a slur's or a tie's busy notes after a syllable (or
    after a `_`) are held, as the page's lyric rule gives them no syllable
    (`LyricsCollector.BuildNoteIndices`); a grace note carries the vowel on, as before. Every
    other note with no words is the voice's REST: the notes left after a bar's last syllable,
    the bars the words do not write (`ほ え ほ え |` and nothing after), a bar the words write
    empty (`| |`), a quoted blank (`""`), a section with no words (the Coda of 2026-11-12,
    which until now needed a rule of its own). A held note is sung only right after the sung
    note (or across a staccato's cut, below): a note after a rest with no words is not sung,
    a `_` after a rest included (measured, Lab `sessions/p1125/e2e/held.lys`).
    WHY: until 2026-12-01 a note with no words that began where the sung note before it ended
    was its melisma — the lyric events could not tell a `_` from nothing written — so a phrase
    whose words ran out held the last vowel up to the next rest: the owner's
    `ほ え ほ え | | | |` sang え through three empty bars, and a blank and words that simply end
    did the same. HOW: the page's lyric collector files a held note for every note it holds
    (`LyricCollector.Collect`'s `holds`, `MultiStaffScore.HeldLyrics`, drawn by nothing, each
    carrying the position of what holds it), `SingLyrics` writes a `Held` lyric event there on
    the passes its verse is sung on (never written to a .mid), and `SungVoices` sings a note
    with no words only on such an event, so a verse's holds are that verse's pass only. A
    `_` at the start of a section's words holds the syllable of the section before (a chorus
    opening on `_`). On the page nothing holds across a bar written empty: a `_` after it holds
    nothing, as after a blank. A wordless bar of a sung section is the voice's silence
    (lyrics-singer-design.md §8: the instrument stays off there); a section with no sung note
    at all goes to the instrument (`SungVoices.Unsung`). Nets: `SungVoicesTests` (the bars and
    blanks of 2026-12-01, `TheNotesLeftAfterABarsLastSyllable_AreNotSung`,
    `ABarTheWordsDoNotWriteAtAll_IsNotSung`, `SlurredNotes_AreStillTheSyllablesMelisma`,
    `ATiedNote_IsStillHeld`, `AHoldAcrossABarLine_IsStillSung`, `ASlurAfterTheWordsRunOut_IsNotSung`)
    and `SingerPlaceTests.AVowelIsNotCarriedIntoASectionThatSingsNoWord`.
  - A breath after the last note before a gap, and after the last note.
  - ⚠️ **A phrase never begins with a note that has no syllable** (owner, 2026-11-13, the choir
    `kaze.lys`: NEUTRINO answers "Failed to load phrase data" to such a phrase and the whole part
    falls back to its instrument). A phrase ends at a note that carries `breath` — the last
    note before a silence, a note marked `@breath` or `@caesura`. A held note right after one
    (a writer may hold a syllable through a breath: `Ah __` under `c'2.( | d'2.@breath | e'2.)`)
    **sings the vowel of the syllable it holds again**, as a syllable and not as a melisma, and
    the notes after it are its melisma. Japanese: the vowel of the last mora (か → あ, きょ → お,
    そっ and ラー the vowel before the mark; **ん is held as ん**); a syllable that is not kana,
    and every other language: the same syllable text again, the engine having no other word
    for it (`SungVoices.VowelOf`). Why this and not dropping the breath or the note: the
    breath is written and the note is the singer's; the vowel is what a singer sings there.
    The page is not touched. The silences that count: an `@breath` / `@caesura` (the room
    comes out of the marked note) and a note cut short by an articulation — a staccato inside
    a hold. For the second the export says of each note whether a REST stands before it
    (`MidiNote.FollowsNote`, from the exporter's own tie memory): until this rule the rest of a
    hold after a staccato note was not sung at all, the cut reading as a rest. **A rest stays
    what it was**: a note after a rest with no words is not sung, held or not (the rule above) —
    a hold through a rest was the fault of 2026-11-12 (a Coda sung "u— u—"). A writer who wants
    the vowel after a rest writes the syllable again. A blank lyric event of a file's own before
    any word holds
    nothing and is not sung. Nets: `SungVoicesTests` (`AHeldNoteAfterABreath…`,
    `…AfterAStaccatoNote…`, `NoPhraseOfTheChoir_BeginsWithoutASyllable`).
  - **A part on a condensed staff sings the words it sings on a staff of its own** (the cause
    of the same report). A `singer` line on a part that has no staff of its own reads its
    words off a staff added for it (`LyricSinger.WithSungWords`). Where a `condensedStaff
    { sop alt }` showed the part too, the page's collector junked the later part's key and
    meter changes from the PART's one entry — the added staff's as well — after the words had
    been placed by item index: in every bar that opens with a change the words stood one
    note late (the alto's and the bass's of a vocal score: the first note of three sections
    wordless, the last word of the bar lost). `MeasureCollector` now hands a part's own staff
    its voices as they stood before that junk; a written `condensedStaff { sop alt }  staff
    alt` keeps its key signatures and meters too.
  - The first words at an onset win: a second row on the same part (the verse printed twice,
    a translation) is not a second voice.
  - `Warnings`: the syllables that are not kana (hiragana, katakana, the long-vowel mark), which
    the Japanese voice will not sing; the notes are still in the list. `WarningAt` is the
    source offset of the note under the first of them, and the answer says it in words too
    (`WarningPlace`, "line 229 (section Verse3, bar 11)" — the line, the section and the bar
    as WRITTEN in the part's block, `Audio.SingerFailure.PlaceOf`; not the page's bar number,
    which a repeat and a pickup move). `SingerStart` / `SingerEnd` are where the voice's
    `singer` line is written.
- **When the engine fails on a voice it agreed to sing** (owner, 2026-11-13: "show such
  errors readably in VS Code"). Before: `lysc wav` printed `alt is not sung (Failed to load
  phrase data); its instrument plays`, and the editor a line of the status bar for eight
  seconds — `the voice of alt was not sung — … (see Lily# Extension output)` — and the red
  microphone. Now one sentence, the same in both (`Audio.SingerFailure.Sentence`,
  `singerCore.singerFailureText` — ⚠️ two copies of a small table, each with its net): WHICH
  voice and singer line (`alt (singer female "neutrino/REINA" on alt, line 54)`), WHAT
  happened in plain words where the engine's message is one Lily# knows, WHERE to look first
  when the voice has a syllable that is not kana, and the engine's own message verbatim at
  the end, for searching. The table is small on purpose — NEUTRINO's "Failed to load phrase
  data", an engine that did not start, one that took too long, one that is not running; any
  other message is shown as it is after "The engine said:". In the editor it is a **warning
  on the `singer` line in the Problems panel** (`voiceDiagnostics`, source `Lily# singer`;
  on the voice's first note when no line of the file asks for the voice), with the not-kana
  note as its related place; it stays until that voice is sung, or the score sings the voice
  no more (`singerCore.VoiceProblems`). The not-kana warning itself is a warning on its note.
  The status bar says only that the part is not sung and where the reason is.
- **The practice menu**: speed scales the seconds (a voice cannot be resampled without a
  pitch change, so a speed change re-renders), muted parts drop their voice, the loop and the
  count-in move it with the notes — all in the editor, on the list the server gave, as the
  notes are handled now (`playbackCore.ts` `practised`).

## 5. The editor

- **The engine is the Cantoria extension** (`yotsuda.cantoria`, owner's decision 2026-11-08,
  session 1127 — the shape the OMR reader took: a separate extension that carries the program,
  holds its own settings, and is called through its API). It holds the voice
  (`cantoria.defaultVoice`) and NEUTRINO's folder (`cantoria.neutrino.installFolder`), with pickers and a
  **Check Setup**; its `activate` returns `{ version, apiVersion: 1, status(), sing(score),
  release() }` (its README, "For extension authors"; `singerCore.cantoriaApiOf` checks the
  shape). Lily# finds it with `vscode.extensions.getExtension`, activates it (no process
  starts), and asks `sing` per voice; the extension keeps one resident `cantoria serve` and
  the WAVs under its own storage. Installed or removed later, `extensions.onDidChange` makes
  Lily# look again. Without it the lyrics are not sung and nothing is said.
- **No setting names a program here** (2026-11-26, the owner's decision). `lilysharp.playback.singer`
  named a `cantoria` program to run as one resident `cantoria serve` per extension host
  (`SingerProcess`, JSON lines on stdin/stdout; the protocol is Cantoria's `docs/design.md` §4.1),
  past the extension and so past its settings (the voices folder, NEUTRINO's, the GPU): set by
  mistake, the voices went missing. It doubled Cantoria's own `cantoria.developer.program` — the extension
  running a developer's build with its settings — and went away with `SingerProcess`. The one
  `VoiceBackend` behind the `VoiceRenderer` is the extension's (`CantoriaExtensionBackend`), whose cache key takes the backend's
  voice name (`voiceName()`: the extension's setting now), so a changed
  voice sings anew.
- **The voice takes the instrument's place** (owner's decision 2026-11-08, later the same
  day: hearing both together, then "that is unnatural — one sound a part"; a `singerReplacesPart`
  setting existed for a day in between). While a part's voice plays, its notes leave the
  instruments' list (`played` in `startPlayback`, and the list the MIDI port gets); the
  highlight follows the whole list. No voice yet, or the ♪ off: the instrument — the
  stand-in of §3 — plays.
- **Rendered ahead, not at Play.** When the preview fetches its note list after a compile
  (`refreshPlayback`), the extension asks `lilysharp/sung`, hashes each voice's score with
  the voice name and the speed, and renders what the cache (a Map of hash → wav path, the
  files under the temp folder) does not hold. Play uses what is ready; a voice still
  rendering is skipped this time and the status bar says `Voice: rendering…` (the shape the
  sound font's loading has: never a Play that waits).
- **The webview plays the buffer.** The host reads the WAV and posts its bytes
  (`voice` message: part, bytes, the score's offset of the buffer's first sample — 0); the
  page decodes once (`decodeAudioData`), and `startPlayback` starts `AudioBufferSourceNode`s
  at `t0` through the limiter, where `playbackCore.voiceCues` says (session 1132): the whole
  piece from `offset` into the buffer (a seek, Play from Here), to the buffer's end; a selected
  stretch cut to the score's times it plays (`playSpanWindow`'s `pieces` — one piece, or several
  when the loop closed a repeat up), so the voice stops where the stretch ends; a loop with one
  cue per round laid out (`loopRounds`), so each round sings the stretch again; and after a
  count-in the voice waits for the music instead of running its lead ahead of it. Stop stops
  them all.
- **The practice menu lists each voice** beside the parts, as `words sings part` (`part` for words with no name, the microphone telling it from the instrument's button; session 1217) (owner's request
  2026-11-08): on, the part is sung; off, its instrument plays in the voice's place — a switch
  between the two sounds, never both. `Practice.voicesOff`, read by `sungTracks()`; the host
  lists the voices from `lilysharp/sung` when an engine is there (`requestParts`). The part's
  own toggle is the instrument's alone (session 1164, owner's report: the part off and its voice
  on gave silence — `startPlayback` returned on an empty note list before the voices started;
  it plays a list with no note when a voice sings, the end being the voices', and the export's
  `singJobs` no longer drops a muted part's voice). Until then the part's toggle silenced the
  voice too. **What sounds is what is on, each on its own** (session 1165, owner's report: the
  default score with `melody`, `♪ melody` and `m2` all on played no melody instrument — the
  voice still took the instrument's place): the instruments whose buttons are on, plus the
  voices whose notes are on. The score's intent is the **default**: a part the score only sings
  (`Sung` and not `Played` — a singer's staff with no staff without words; `partsData.sungOnly`)
  has its instrument button off, the voice on; pressed, `Practice.instrumentsOn` names it and
  both sound (Play: `instrumentSounds`; exports: `singJobs` silences a sung-only part's track
  unless `instrumentsOn`). The stand-in survives: a sung-only part's instrument plays while its
  voice is not there (not ready, failed, or its fader at 0); with its `♪` switched off and its
  button off nothing sounds, and this replaces the session-1129 reading of `♪` off above as
  "its instrument plays". A part the score plays keeps its
  instrument on by default, and a voice turned on for it (`voicesOn`) sounds beside it. **Every singable lyrics of the file is listed** (owner's
  request 2026-11-09, session 1163: "whatever score is selected, show every part and every
  singable lyrics"): `lilysharp/sung` with `allLyrics` adds, to the score's rows, a row for each
  lyrics track the score does not place, singing the track's default part (`LyricBindings.
  TargetOf`, or the file's one part), over that part's melody (`MidiExporter.AllParts`, the
  unseen-singer machinery of session 1151); `SungVoiceDto.InScore` says which voices the score
  sings itself (`SungStaves`). The menu lists the score's own first (on unless `voicesOff`),
  then the others in italics (off unless `Practice.voicesOn`); pressed, the host renders the
  voice at once and it sings in the part's instrument's place (the instrument sounds beside a
  voice only where the score both sings and plays the part — two staves). One voice a part
  still: two tracks on one part give one voice, the first words at an onset winning. The fader to its right (owner's request 2026-11-09,
  docs/playback-design.md "A fader beside each part") is the voice's gain: a `GainNode` in the
  page (`startVoices`), `VoiceTrack.gain` into `mixIn` in the exports (`singJobs` reads the
  mix's `voice PART` row — `voiceMix`, `mixGain`; `Practice.voiceLevels` was removed 2026-12-01,
  the fader writing the row since 2026-11-28); at 0 the voice is as switched off.
- **The pane says where the voices stand** (owner's request 2026-11-08, session 1141): a small
  **microphone over the corner of ▶** — hidden with no voice; grey and pulsing while the engine
  sings (`preparing`); blue when every voice is decoded and a Play will use it (`ready`); the
  error colour when one will not be sung (`failed`, the engine's sentence in the title) — and a
  microphone on the lower right of each `♪` toggle, the same drawing and the same colours (session 1217; grey with none prepared). The first shape was a `♪` button beside ⏹;
  the owner's look (session 1142): it looked like a button and was none, and a note does not
  say *singing* when the instruments are notes too — so a status, not a button, over the Play
  it speaks of, drawn as what sings. The host posts `voiceState`
  (`preparing` before the engine is asked, `failed` with the reason); `ready` is the page's
  own, when `setVoice` has decoded the WAV, so it means playable; a speed change starts the
  cycle again. One badge for all voices: `playbackCore.voiceBadge` (failed if any, else
  preparing if any, else ready). Each time the host asks `lilysharp/sung` it also posts
  `voiceParts`, the parts the score sings now, and the page drops the voices and states of any
  other — so a score or a text with no lyrics shows no microphone (owner's report, session 1143:
  it stayed on). Another document or another score (`followVoices`: `voiceDocs`, `uri\nrender`)
  empties the page's voices as the preview turns to it (`updatePreviewContent`) and again ahead
  of its notes (`clearVoices` before `playbackData`, in order): the voices are kept by part
  name, and a Play right after a tab switch sang the previous file's `melody` over the new notes
  (owner's report, session 1145). The emptying leaves a nameless `preparing` placeholder, so the
  microphone turns grey, not blue or gone, until `voiceParts` names the new voices (owner's
  report, session 1146: it stayed blue), and the new voices are asked for at once. A Play still
  never waits: the badge says why the instrument stood in.
- **When the voice is prepared** (owner's request 2026-11-08, session 1148: the microphone said
  ready over a voice of the old words, pulsed while nothing was being sung, and "if the voice
  can be prepared as soon as the lyrics are edited, better — unless the whole machine slows").
  The host's `prepareVoices(panel, uri, reason)` runs after **every render** (`edit`), at Play
  (`play`) and at a speed change (`speed`): it asks `lilysharp/sung`, posts `voiceParts`, and
  for each part compares the key its score and the engine's voice would give
  (`VoiceRenderer.key`, no engine call) with the key of the voice the page holds
  (`postedVoices`). Equal: nothing. Different: the page drops the old voice (a Play meanwhile
  plays the instrument, not the old words) and the part is shown **`waiting`** — a grey, still
  microphone, a fourth state between none and `preparing` — and the render is queued
  (`singerCore.PrepareQueue`, one job per preview and part, the newest text winning, one in
  flight): at once after a Play, a speed change or a turn to another document, or when the
  engine has the voice already; after `PREPARE_IDLE_MS` = 1.5 s of rest when the text was
  edited — typing restarts the clock, so the engine never works under the keystrokes and sings
  each phrase at most once per pause; and not before Play with
  `lilysharp.playback.prepareSinging` = `onPlay` (for the CPU's DiffSinger, where every pause
  would cost seconds; the default is `afterEdit`). A voice of an older text still being sung is
  let go of as soon as a newer text is queued (owner's decision 2026-11-10): the engine finishes
  the phrase it is on, keeps what it sang, and goes on; a Play over the text already being sung
  changes nothing. `preparing` (pulsing) is posted only when the
  engine is actually asked; `PREPARE_TIMEOUT_MS` = 120 s without an answer is `failed`. When
  the server cannot answer (a syntax error) the voices the page has stay as they are and the
  nameless placeholder of a turn is settled (`voiceSettled`), so nothing pulses over nothing;
  with no engine everything is dropped. A part the score sings no more (its lyrics row
  commented out) is forgotten on the host too (`sungParts`, the last `voiceParts`): the
  engine's answer to the earlier text, had it still been singing, lands nowhere — it used to
  arrive after the page had emptied and light the microphone again (owner's report, session
  1152). The host checks the same before it posts `preparing` too (session 1160: a switch to a
  file with no lyrics while the engine was being asked — the `preparing` landed after the empty
  `voiceParts` and pulsed for ever), and the page keeps the last `voiceParts` (`sungNow`) and
  refuses a `voiceState` or a `voice` of any other part, so a file with no lyrics shows no
  microphone whatever arrives late. The nameless placeholder itself expires after 10 s
  (`PLACEHOLDER_MS`, session 1161: Untitled-9.lys, no lyrics, opened with the microphone
  pulsing for ever — the server answers in milliseconds, so an older placeholder is a lost
  answer, not a slow one; the page says so in the output channel). `prepareVoices` writes one
  line per ask in the output channel (`singer: prepare (edit) file: no sung part`), and makes
  the page's key agree with its own first (`followVoices`), so a render that corrected the
  score's name cannot leave the placeholder unanswered. **The actual cause** (session 1162,
  read off the owner's output channel, where every ask ended in `no sung part`): the badge's
  own `display: inline-flex` beat the `hidden` attribute, so from session 1142 on the badge
  never hid and kept the look of its last state — the pulsing placeholder — on a file with no
  lyrics; `.voice-badge[hidden] { display: none }` as the other panels have, and the state
  attribute is removed when there is nothing to say. Nets: `test/singerCore.test.ts` (the queue, the mode),
  `test/playbackCore.test.ts` (the badge's `waiting`).
- **MIDI out** (`lilysharp.playback.MIDIOutput` set): the port plays the instruments, the
  voice plays here, started from the server's wall-clock zero (`midiStarted`'s `t0Ms`). The
  alignment is the round trip's jitter, some tens of milliseconds; acceptable for a preview,
  noted here.
- **Export** (built 2026-11-08, session 1131): `singJobs` in the host asks `lilysharp/sung`
  for each file's score, has the engine sing every part the score sings (not muted, its ♪
  on) at the practice speed, and hands the WAVs to the render as `AudioJob.Voices`
  (`VoiceTrack`: the file, where it starts — the count-in's lead, `exportPlan` — and its
  length); where the score does not also play the part, its notes leave the instruments'
  list (a video still lights them: `AudioJob.Lit`). `renderAudioFiles` reads each WAV
  (`decodeWav`: 16-bit PCM and the other PCM widths, channels averaged), resamples it to
  `WAV_SAMPLE_RATE` and adds it to both channels from its offset (`mixIn`, the file grown when
  the voice outlasts the notes) before `fileLevel`; a video's length counts the voices
  (`fileSeconds`). So a WAV, an MP3 and an MP4 carry the voice as Play does. No engine, or a
  voice that fails: the instruments, and a line in the output channel. **Both doors** sing
  (session 1153, owner's report "the MP4 export carries no voice"): the preview's Export
  button (`exportMedia`) and the Explorer's / palette's folder export (`exportBatch.ts`,
  `deps.singJobs`), which had rendered the instruments alone since session 1131; for a file
  not open, `lilysharp/sung` takes its `path` as `lilysharp/export` does. The engine's WAV
  begins `VOICE_LEAD_S` before the score's 0, so a voice with no count-in starts at a negative
  offset: `mixIn` leaves that much of its head out and starts the rest at 0 (it moved the whole
  voice to 0 from session 1147 to 1153 — 0.3 s late).
- **`lysc wav --singer <cantoria> [--voice engine/name]`** (built 2026-11-08, session 1137;
  `LILYSHARP_SINGER` names the program once, as `LILYSHARP_SOUNDFONT` names the font): the
  command line's offline render, the same rules in Core. `ScoreExport.SingTheSungParts` reads
  the voices off the export's MIDI and clock (`SungVoices`, `MidiClock`) and the sung and played
  parts off the score's rows (`SungStaves`); each sung part's score goes as Cantoria's JSON
  (`Audio.SungScoreJson`, the shape `singerCore.cantoriaScore` sends) to the engine —
  `Audio.CantoriaProgram`, one `cantoria sing score.json -o voice.wav` per voice, a separate
  process and nothing linked (§6); the WAV is read back (`Audio.WavReader`: PCM 8–32 and float,
  channels averaged) and `WavRenderer.Render` adds it to both channels from the score's zero,
  resampled by linear interpolation at the engine's own level, the file grown when the voice
  outlasts the notes, as the editor's `mixIn` does. Where the score does not also play the
  part, its notes leave the MIDI before the synth plays it. A voice the engine cannot sing
  leaves the instrument and a warning (`melody (singer …, line 5) is not sung: …. Its instrument
  plays instead. The engine said: …`, §4 "When the engine fails"); the voice's kana warning
  comes along, with where its first syllable stands. A file with no `score` block has no sung staff, so nothing
  is sung there, as in the preview. Each voice is one `cantoria sing`, so NEUTRINO's cold
  start is paid once per sung part; `serve` would save nothing (its engines are one server per
  voice too). Nets: `WavExportTests` with a stand-in engine (`FakeSinger`).

## 6. Licensing boundaries

- Lily# **invokes** Cantoria as a separate process and links nothing: no dependency in a
  csproj or package.json, nothing new in THIRD-PARTY-NOTICES. The setting names the exe as
  `lilysharp.playback.soundFont` names a font; the user installs both.
- Nothing of NEUTRINO or of any voice is read, copied or shipped by Lily#. Cantoria's
  README and THIRD-PARTY-NOTICES carry that side.
- Should a backend ever be linked in-process (Cantoria.Core as a NuGet package), Apache-2.0
  is GPLv3-compatible: a notice entry and the NOTICE file's lines, nothing else.

## 7. Stages, and the owner's questions

> The stages below are the first release's. What follows them — the second engine, languages,
> expression, the choir, more engines and platforms — and the short-term order of work is
> `docs/singing-roadmap.md` (2026-11-08).

1. **Cantoria `serve`** (the resident JSON-lines process) — done 2026-11-08 in the
   Cantoria repo (its `docs/design.md` §4).
2. **The server's `lilysharp/sung`** — done 2026-11-08 (session 1125): `SungVoices`,
   `MidiClock`, `LyricEvent.Part`, the request and its DTOs; nets `SungVoicesTests` (the
   held note, the slur, the chord's top, the words running out, the kana warning, two parts,
   two rows on one part) and `SungRequestTests` (the voice's seconds are the playback's).
   End to end: the owner's `雪やこんこ.lys` through Core to Cantoria's JSON and NEUTRINO's WAV
   (Lab `sessions/p1125/e2e`).
3. **The editor** — done 2026-11-08 (session 1126), as §5 says, with these notes (and, 2026-11-11, the bar under Play: counted on what the engine says it has to sing ANEW — Cantoria's `onProgress` / `serve`'s `progress` lines, `SingProgress`, `voiceBar` / `voiceRound` / `voiceToldFraction` in playbackCore — not on the score's length, and only on the voices sung in this showing of the bar; an engine that says nothing keeps the estimate): the host
   renders when the preview fetches its notes (`requestPlayback`) and when its tempo changes
   (`practiceState`); a voice is keyed by its score at the speed and the voice name
   (`singerCore.voiceKey`) and the WAV named by the key under the temp folder
   (`lilysharp-voice/`); the page plays it from `voiceOrigin` (the score time of the played
   list's 0: 0 for a plain Play, the stretch's start for a span, null for a loop or a candidate's
   notes, where the voice stays out — on the PREVIEW; the candidate panel, which plays itself
   since 2026-11-11, sings its own: `lilysharp/sung` with the candidate's `Text`, the voices the
   renderer holds or the engine's store answers within `CANDIDATE_VOICE_WAIT_MS`, a part to be
   sung anew played by its instrument until its voice lands — then cut in at the next note it
   sings, no rest waited for (owner's report on the first build, which did: `voiceEntries`,
   `nextVoiceEntry`, `voiceEntryEarly`; faded in over 30 ms), the instrument's later strikes left out
   (`Player.silence`); `singing.ts candidateVoices` and the panel page's `startVoices` /
   `joinVoice`. The preview does the same since the same day (its own `joinVoice`, asked when a
   `voice` is decoded: a whole-piece Play on the synth only — not a stretch, a loop, the MIDI
   output or the plain tones. A score edited under the Play (`playEdited`) is the usual case of a voice landing mid-Play — the singer or a word changed — and its voice is cut in where it still fits: every note it sings begins with a note of its part in the list played (`voiceFitsPlay`); the voice that was singing stops there (`voiceKey` on its sources)) and after a
   count-in (`countInFix`); a span's voice was cut
   where the stretch ends only by the instruments' end timer — the buffer played on to the piece's
   end if the stretch was shorter, until session 1132 (§5, `voiceCues`). Nets:
   `test/singerCore.test.ts` (the score, the key, the wire, the manifest); the engine itself was
   driven from node against the real `cantoria serve` (Lab `sessions/p1126/probe-singer.js`).
   The real VS Code is the owner's to check (MANUAL-CHECKS §3.7). Session 1127 (owner's
   decision): the engine became the **Cantoria extension** (`yotsuda.cantoria`, in the
   Cantoria repository's `editors/vscode`, packed by its `tools/pack-extension.ps1`), and
   Lily#'s `singerVoice` setting and **Choose Singing Voice…** went away — the voice is
   Cantoria's; `lilysharp.playback.singer` stayed as the developer's override (until 2026-11-26,
   when it went away: Cantoria's `cantoria.developer.program` does the same with the extension's settings).
4. **Export mixing** — done 2026-11-08 (session 1131, §5 "Export"; nets `test/voiceMix.test.ts`).
   **A span's voice stopping at the span's end, the voice in a loop, and the count-in's lead** —
   done 2026-11-08 (session 1132: `voiceCues`, `playSpanWindow.pieces`, `loopRounds`; nets in
   `test/playbackCore.test.ts`). **`lysc wav --singer`** — done 2026-11-08 (session 1137, §5).
   Then MIDI-out alignment if the jitter is heard (`docs/singing-roadmap.md` §3).

Open for the owner before stage 3 (as decided since):
- **Kana for kanji lyrics**: a second track (`lyrics ja sings melody { … }` kept hidden), a
  reading in the syllable, or kana-only for now (the engine's sentence). **Decided 2026-11-08
  (session 1138): a reading in the syllable, `漢[かん]` (§3); the `.mid` keeps the kanji; no
  ruby is printed.**
- **A choir**: several parts with words sing the same voice each, or only the first.
- **Replace or double** the part's instrument (the setting's default). **Replace (session 1129).**

## 8. Where things are

| What | Where |
|---|---|
| The engine, its contract, the backends | `C:\MyProj\cantoria` — `README.md`, `docs/design.md`, `src/Cantoria.Core` (`SungScore`, `ISinger`, `Neutrino/`), `src/Cantoria.Cli` |
| Which note a syllable stands on | `LilySharp.Core/Svg/Collector/SungSyllables.cs`; the MIDI's events `MidiExporter.SingLyrics`; the MusicXML's `MusicXmlExporter` (`syllabic`, `extend`) |
| The connector and the holders | `Svg/Model/LyricItem.cs` (`ConnectorType`), `Svg/Collector/LyricSyllableReader.cs` (`Marker`) |
| The seconds | `LilySharp.Core/Playback/ScorePlayback.cs` (`ScorePlayback.Of`, `SecondsAt`) |
| The preview's clock, Play, the limiter, MIDI out | `editors/vscode/src/previewHtml.ts` (`startPlayback`, `midiStarted`), `src/webview/previewSynth.ts` |
| The practice menu on a list | `editors/vscode/src/webview/playbackCore.ts` (`practised`) |
| The offline render | `editors/vscode/src/audioRender.ts`, `audioRenderCore.ts` |
| The probes of 2026-11-08 | Lab `sessions/p1124/utau/` (MIDI and MusicXML exports, NEUTRINO's labels and WAVs, the first Cantoria WAV) |
