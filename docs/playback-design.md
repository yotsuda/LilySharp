# The preview's sound — the SoundFont synth, and the road to a VST

The preview's Play button, Alt+P / Alt+M and the auditions (the step keys, the caret, a typed
note) sound through the preview webview. Until session 901 (2026-10-11) the webview voiced
every note with a WebAudio oscillator — ten hand-tuned patches — which the owner called "a poor
sound", and a dense score stuttered and dropped out. This page records what plays now, how the
events are scheduled, where the sound font comes from, and stage B (session 911, 2026-10-18):
the language server sending MIDI to a port of the machine — a DAW or a VST host — instead of
hosting a VST ourselves. LILYSHARP-OWN throughout — LilyPond writes a `.mid` and plays nothing.

## 1. What plays, and where

- **The server flattens the score** (`lilysharp/playback`, `LilySharpLanguageServer.GetPlayback`):
  the same `MidiExporter` model the `.mid` export writes, with the tempo map applied, one
  `PlaybackNote` per note in seconds — pitch (fractional for a quarter tone), velocity, the
  source position and printed-copy ordinal for the follow-along highlight, the oscillator
  patches' timbre family `I`, and since session 901 the **channel `C` and General MIDI program
  `G`** the `.mid` plays the note with (`MidiExporter.SplitIntoPartTracks` gives each part a
  track, a channel and a program: its `midiInstrument`, else its preset's, else 0; drums are
  channel 9). So the preview sounds the instruments the export does, and a part keeps one
  sound.
- **The webview owns the AudioContext and the UI** (the page script in `previewHtml.ts`,
  `getPreviewHtml`): one context for the page's life, resumed from the first click or key in
  the preview (the browser's autoplay policy; the editor's keys do not count — the status bar
  says "click the preview once" when a strike finds it suspended).
- **The synth is spessasynth_core** (4.3.x, Apache-2.0: a SoundFont2/3/DLS synthesizer with
  full generator and modulator support, pitch wheel, GM drums on channel 9) in an
  AudioWorklet of Lily#'s own (since session 1423; spessasynth_lib's worklet until then:
  `docs/mix-engine-design.md` §8.6, 6a). The page's half (`src/webview/previewSynth.ts`,
  exposed as `window.LysSynth`; it speaks to the worklet through `synthLink.ts`) is bundled
  by `esbuild.js` into `out/synth/preview-synth.js`, the worklet's processor
  (`synthProcessor.ts`, the synth in it, its lines mixed by `mixCore.ts`) into
  `out/synth/lys-synth-processor.js` beside it. The page loads both by webview URI, so the CSP names the extension's
  resources for `script-src` (a worklet module answers to it), `'wasm-unsafe-eval'` for the
  processor's Vorbis decoder, `blob:` for the fallback that re-adds the processor from its
  text when the host refuses a cross-origin worklet module, and `connect-src` for the sound
  font's `fetch()`.
- **The pure half is `src/webview/playbackCore.ts`** — the events, the lookahead and the
  highlight cursor — driven by `test/playbackCore.test.ts` under node, where no WebAudio
  exists.
- **The oscillator patches stay as the fallback**: no bundle, no sound font configured or
  bundled, a font that failed to load, or a Play struck while the font is still loading. They
  now go through a limiter too (§3).

## 2. The events (`toEvents`)

- Notes before the offset (a seek, Play from Here) are dropped whole; the rest are timed from
  the offset.
- Each pitched channel gets one program change at the start, the first program seen on it.
  The drum channel gets none.
- A note is a `noteOn` at its onset and a `noteOff` at onset + duration (30 ms at least, as the
  server already clamps). A re-strike of the same key at the instant the previous one ends is
  ordered off-then-on.
- **A quarter tone** is the key below the pitch plus the wheel bent up by the fraction (4096
  per semitone at the synth's default ±2 range), centred again at the note's end — the shape
  the `.mid` export writes. One wheel per channel: a quarter tone sounding against a plain
  note on the same channel bends both. The export has the same limit; a per-note tuning
  (MIDI Tuning Standard, which spessasynth supports) is the fix if a book ever needs it.
- Velocity 1..127, keys 0..127.
- **The sustain pedal** (`@sustain`) is an entry of the list with `P` -1, a controller and no note: see
  `docs/pedal-playback-design.md`. At one instant a lift comes first and a press just before the notes.

## 3. Why it stuttered, and the scheduling now

The owner's report (2026-10-11): "with many simultaneous voices the sound breaks up and gets
unstable". Two causes, both in the old `startPlayback`:

- **No ceiling on the sum.** One voice peaked at 0.9 × up to 1.3, through a master gain of
  0.25: four full-velocity voices already exceeded 1.0, and the clipping read as distortion and
  dropouts.
- **Every node of the piece built up front.** One Oscillator and one Gain per note, for the
  whole piece, created and scheduled the moment Play was pressed: a long or dense piece put
  thousands of live nodes on the audio thread.

Now:

- **One worklet, fed a little ahead of the clock.** `Lookahead.take` hands the player the
  events whose time falls within the horizon — 0.25 s while the page is visible, pumped every
  50 ms; 1.5 s while it is hidden, where the browser fires a timer about once a second
  (`Player.pump`). The synth holds a few hundred milliseconds of events, never the piece; its
  own voice cap and voice stealing bound the polyphony.
- **A limiter on the output**: the synth's output goes through a gain (0.9) and a
  `DynamicsCompressor` (threshold −10 dB, ratio 12, 2 ms attack) before the destination; the
  oscillator fallback got the same pair.
- **Stop drains the queue.** The synth keeps a time-ordered queue that `stopAll` does not
  empty (`spessasynth_core`, `processMessage`), so a Stop sends `stopAll(true)` now and an All
  Sound Off plus a centred wheel on every channel used, timed just after the last event already
  handed out; the next Play starts no earlier than that (`PreviewSynth.play`, `quietAt`).
- **The highlight walks the onsets once.** `SoundingCursor.at(elapsed)` keeps a cursor into
  the onset order and the set of notes still ringing, so a 50 ms tick costs the notes that
  started since plus the active ones — the old tick scanned the whole list.

## 4. The sound font

- **Where it comes from**: `lilysharp.playback.soundFont` (machine-overridable) names an
  `.sf2`, `.sf3` or `.dls` on this machine; empty, the font of the Lily# Sound Font extension
  (`packagedSoundFont`: MuseScore_General, a package of its own that Lily# brings as a pack
  member — owner's decision 2026-11-11, `editors/vscode-soundfont`), else the
  General MIDI bank the OS ships (`osSoundFonts`: Windows' `gm.dls`, macOS's
  `gs_instruments.dls`). (Until 2026-11-11 a developer's build read a font under its own
  `media/soundfont/` first; that is gone, so a developer's machine takes the road a user's does.) A missing file is logged and the default used. Changing the
  setting re-roots the open previews' webviews and swaps the font in place
  (`previewResourceRoots`, `synthUrls`, the `setSoundFont` message). No font at all: the
  oscillator patches, and the output channel says so (`Preview synth none`). The setting's
  description links to **Lily#: Choose Sound Font…** (`chooseSoundFont`), a picker: the
  bundled font, the General MIDI bank the OS ships for its own synth where present
  (Windows' `gm.dls`, macOS's `gs_instruments.dls` — Roland GS, DLS, small and dated; read
  in place, never copied), the current file, or a file dialog filtered to the three formats.
- **Which one — DECIDED 2026-10-12 (owner): none is bundled; REVISED 2026-11-11: MuseScore_General
  comes as an extension of its own** (a thin sound makes the whole product look thin; a font in
  this package would be downloaded again at every update). What follows is the 2026-10-12 state,
  which is what plays where the Sound Font extension is not installed. "Windows ships one, small as it
  is; whoever wants better installs it — document the recommended fonts and the steps." So the
  default is the OS's bank (Windows' `gm.dls`: 3.4 MB, 235 presets with the GS drum kits,
  parsed by spessasynth_core 4.3.22 in 45 ms — measured), simple tones on Linux, and
  `site/editor-body.html` `#soundfonts` names the three below with their publishers' links and
  the steps (Choose Sound Font… → Browse). `media/soundfont/` is in `.gitignore` and
  `.vscodeignore`. The three considered for bundling, now the recommendations:
  - *MuseScore_General.sf3* (MuseScore 3's default; S. Christian Collins' adaptation of
    FluidR3Mono; MIT; 39.9 MB as SF3) — fuller, stereo.
  - *FluidR3Mono_GM.sf3* (MuseScore 2's default; Michael Cowgill's mono conversion of Frank
    Wen's FluidR3; MIT; 14.5 MB as SF3) — lighter.
  - *GeneralUser GS* (S. Christian Collins; its own permissive licence; ~30 MB as SF2) — a
    third option spessasynth is tuned against.
  Bundling one would have meant its licence beside it and a THIRD-PARTY-NOTICES entry (all
  three permit it; 15–40 MB more per VSIX was a size question, not a licence one). Not
  bundling also leaves fetching on first use unbuilt — the user downloads from the publisher.
- **Loading** happens at page boot (a suspended context parses a bank fine), so the first Play
  does not wait; the output channel logs `Preview synth ready: N MB in M ms`. Each preview
  keeps its own synth and bank (the panels retain their context when hidden).
- **A sound font's level — DECIDED 2026-12-01 (owner): the band is as loud whichever font
  plays it.** Fonts differ in level by much more than taste: the same band of this repo's
  `site/songs/Zunda-to-Metan-no-Jikoshokai.lys` measured, in the preview, -23.0 dB (RMS p50)
  with MuseScore_General, -25.9 with Windows' `gm.dls` and -13.1 with Timbres of Heaven (XGM)
  4.00(G) — and a sung voice, whose WAV comes at the engine's level whatever the font, went from
  about 6 dB over the band to 4 dB under it when the owner chose Timbres of Heaven (owner's
  report 2026-12-01, "the voices are very quiet"). So each font is measured once: a reference
  of a few General MIDI sounds — acoustic grand, electric piano, strings, nylon guitar, finger
  bass, the kit — each a second alone at velocity 90 in the middle register, rendered offline
  by the exports' synth and its RMS averaged in dB (`fontLevelCore.ts`, `fontLevel.ts`). The
  gain is the default font's level minus the font's, to a tenth of a dB and within ±18 dB:
  MuseScore_General's level is the constant `DEFAULT_FONT_LEVEL_DB` (-29.59 dB), so its gain is
  0 dB and the default sound is unchanged (Timbres of Heaven: -11.6 dB; `gm.dls`: +2.5 dB). It
  is kept per font file — path, size and time, and the reference's version — in the
  extension's storage (`font-levels.json`), so a font is measured once, not at every load (a
  first measure of a 420 MB font takes about half a second after the file is read). It is
  applied to the band alone, before the voices meet it: on the preview's synth output before
  its limiter (`PreviewSynth.setLevel`, the extension's `synthLevel` message at each page load
  and at a new font), and on the band's render in the WAV, MP3 and MP4 exports and `lysc wav`
  (`renderAudioFiles`, which measures the bank it has read). The mixer's faders, the score and
  master buses and the voices are untouched. Measured after: the preview's band -22.7 dB with
  Timbres of Heaven, -23.0 with MuseScore_General, -23.4 with `gm.dls`, the voices at -16.9
  over all three; an export, the band within 0.9 dB between the two fonts. Not covered: a stem
  (`renderPartSound`, the synth's own level by design) and the AI candidate panel's own synth.

## 5. The auditions

- The step keys, the caret landing on a note and a typed note (`stepAudition.ts` →
  `playPitches`) and Alt+P / Alt+M (`playAtCursor` → the note list) strike the synth on
  **channel 15**, which a score's parts take only past fourteen pitched sounds, with the
  **part's program**: the server's `lilysharp/step` and `lilysharp/auditionAt` answer `Program`
  beside `Timbre` (`NoteStepper.Voice`, read off the export's track per source position —
  `SoundIndex.Program`), and a note from the list carries `G`. A sound no part claims
  (`Program` −1: a voicing on a rest sounds the guitar preset's program; a note the export
  cannot place sounds the timbre family's nearest GM voice, `FAMILY_PROGRAM`). The drum
  family (timbre 9) strikes the drum channel. A note the export filed no onset under — the
  target of a tie, a note in music no form plays — sounds its written pitch in the voice of
  the part whose music holds it (`SoundIndex.PartVoice`, `Written`), so the caret on
  `a~ | a` strikes the flute's a and not a piano's (owner's report 2026-10-11) — shifted as
  the part's struck notes are (`SoundIndex.PartShift`: the most common exported − written over
  the positions both the export and the collector filed, which composes the preset's
  transposition, `transpose`, the concert-pitch input and the clef's octave without
  re-deriving them), so a guitar's tied note sounds its octave below and a clarinet's its two
  semitones (the same report: an octave high, wrong on a transposing instrument).
- A held key re-arms a watchdog as before; the strike is a `noteOn` and the release a
  `noteOff`, so the font's own release plays.

## 6. Limits, and MIDI out (stage B — owner's decision 2026-10-18, session 911)

- **Latency and polyphony are the worklet's**: a 128-sample quantum at the context's rate, and
  spessasynth's voice cap. Fine for playback and auditions; not a performance instrument.
- **One wheel per channel** (§2).
- **No VST, by design — REVERSED by the owner 2026-11-28 (session 1412): plugins are to sound inside Lily#, by a native host process of its own; the plan is `docs/mix-engine-design.md` §5. What follows is the 2026-10-18 reasoning, and MIDI out stays.** Hosting VST3 or CLAP in-process needs native code, an audio device,
  a window for the plugin's editor (the language server is headless and a VS Code extension
  cannot own a native window) and per-OS packaging — MuseScore 4's scale of work. The road to
  a user's own instruments is **MIDI out from the language server**, below. Web MIDI from the
  webview is not the route — VS Code is not expected to grant it the `midi` permission.
- **Offline rendering — `lysc wav`, built 2026-10-20 (session 916)**: the `.mid` export's MIDI
  played through MeltySynth (pure C#, MIT) in Core (`Audio/WavRenderer.cs`), 16-bit stereo at
  44.1 kHz with a 2 s tail, written a block at a time. Since nothing is bundled, the user names
  the font (`--soundfont`, or `LILYSHARP_SOUNDFONT`). ⚠️ NOT the preview's font set: MeltySynth
  reads SoundFont 2 only — neither the `.sf3` the recommendations list first nor the OS's DLS
  bank the preview defaults to — so those are refused with that sentence before the synth is
  asked; GeneralUser GS (`.sf2`) is the recommendation that works for both.
  **`--singer <cantoria>` (2026-11-08, session 1137)** sings the parts the score sings and
  mixes each voice in from the score's zero in the instrument's place — `docs/singing-design.md` §5.
  **The editor's doors since 2026-10-28 (session 1030)**: the preview's Export, the palette and the
  Explorer's submenu send `wav` with `SoundFont` on `lilysharp/export`. The font is the preview's
  when it is an `.sf2` (the WAV then sounds as the preview does); otherwise the extension asks
  (`wavSoundFont`: the `.sf2` files of the sound font history, or a file dialog) and records the
  answer in the history, leaving `lilysharp.playback.soundFont` alone. The server refuses a
  missing or unreadable font before it makes a folder or begins a file.

- **The parts the score does not sound** (owner's request 2026-11-08) ride in `lilysharp/playback`'s
  list after the score's tracks, named in `Extra`: the file's every part in the score's form,
  less the score's own, each on a channel the score's tracks leave free (the `.mid` export is
  untouched). The "every part" export is the shown score's with `MidiExporter.AllParts`
  (session 1154, owner's report: only the score's parts were listed — the list had come from
  an export with no score named, which falls to the file's first score, so it was empty
  whenever the first, default score was the one shown). The practice menu lists them after the parts, in italics, off until pressed
  (`Practice.extraOn`; `practiceNotes` / `exportNotes` take `extra`), so a part left out of
  the score can be heard against it. The sung lyrics are listed there too (`♪ part`: sung,
  or played by the part's instrument instead — `Practice.voicesOff`; docs/singing-design.md
  §5; a sung part's instrument is its stand-in, "choir aahs" when it names none). The
  header's length and the exports leave the extra parts out unless the menu turned them on.

- **A fader beside each part** (owner's request 2026-11-09, session 1155): to the right of every
  toggle — the score's parts, the `♪ part` voices, the italic extras — a range of 0 to 200 %
  (`LEVEL_MAX`; 100 % for a day, session 1157 raised it at the owner's request — a velocity
  stops at 127, a voice's gain goes to 2). Under the list, two resets (session 1157): **Reset
  parts** puts the selection back to the score shown (nothing muted, the parts it leaves out
  off, every voice sung — the lists are by name across files, so it is also the way out of a
  part silenced in another file) and **Reset faders** puts every fader at 100 %; each is live
  only while there is something to put back. The number beside a fader shows while it is not at
  100 %, and a double-click on one is 100 %. The Parts list follows the score shown while the
  menu is open (session 1158, owner's report: it kept the last score's parts after a switch):
  `updateContent` carries `scoreKey` (`uri\nrender`), and the page asks `requestParts` again
  when it differs from the key the list was built for — not on every render, since a parts
  list costs the server a playback export, so a part added by an edit shows on the next opening.
  An instrument's level scales its notes' VELOCITY (`Practice.levels`, by track name;
  `practiceNotes`, `velocityAt`: rounded, never below 1 while above 0, 0 silences the part as a
  mute would), so one rule reaches the preview's synth, the MIDI output and every export
  through `exportPlan`; a voice's level (`Practice.voiceLevels`, by part) is a gain on its WAV
  — a `GainNode` before the voices' output in the page, `VoiceTrack.gain` into `mixIn` in the
  exports, and at 0 the voice is as switched off (its instrument stands in). The number follows
  the thumb, the sound changes when it is let go (`change`, as the tempo's slider); 100 % is "as
  written" and is not kept, so the menu's pressed look and `practiceSummary` ("alt at 50%, the
  voice of sop at 70%") say only what differs. Velocity, not a channel volume (CC 7): parts may
  share a channel, and a velocity rides along wherever the notes go. **Since session 1414 (2026-11-28) that holds for a MIDI port and the plain tones only. Where the synth is our own — the preview's sound font synth, and the files rendered through it — a fader is its part's LEVEL**: the notes keep their velocity and carry the level (`PlaybackNote.A`, `practiceNotes`' `lines`), each track takes a channel of its own (`linesOf` / `onLines`: pitched lines from 0 past each kit's channel and the auditions', a track's drum notes on a kit's channel past the sixteen — 25, 41, … — and 9 left to the metronome), and the channel is given the level as its gain (`toEvents`' `gain` event → spessasynth's channel `gain`, which scales the sound and its reverb send alike and reaches sounding notes at once). Measured: the same sound at 100 % (−135 dB apart), −6.0 dB at 50 % for that part alone, in the browser too (Lab `sessions/p1414/lines`, `/browser`). docs/mix-engine-design.md §3, §6. **Since 2026-11-28 a fader writes its line's row of the file's mix, and on 2026-12-01 `Practice.levels` / `voiceLevels`, `levelOf` and `LEVEL_MAX` were removed**: a line's level is its mix row's gain alone (`Practice.mix`, `mixGain`) — the velocity and line rules above are unchanged, and `practiceSummary` no longer names levels.

### MIDI out

Closing the preview whose Play the output is sounding stops it (`midiPlaybackPanel`, owner's request 2026-11-02): the server plays on a thread of its own, and a closed page takes nothing with it. Closing another preview leaves it playing, and a hidden preview goes on.

`lilysharp.playback.MIDIOutput` names a MIDI output port of the machine (empty: the preview's own
synth, §1–§5 unchanged); **Lily#: Choose MIDI Output…** lists what the machine has, and the
setting's description links to it. Windows then plays through the Microsoft GS Wavetable Synth
with no setup, and a virtual port — loopMIDI on Windows, an IAC bus on a Mac, the ALSA
sequencer's own graph on Linux — carries the stream to a DAW, Cantabile, Carla or any VST host,
where the user's instruments are. **With both settings set, the port wins**: the webview's one
test (`midiOutput` non-empty, `previewHtml.ts` `startPlayback` / the strike) sends the sound to
the server, and the sound font plays only while no port is named or the named port is not there
(the fallback below).

- **Who decides what, and who holds the port.** The webview still decides WHAT plays — the
  note list it fetched (`lilysharp/playback`), the offset (Play from the highlighted note, a
  seek, Alt+M's measure), an audition's pitches — and **the server is the port**:
  `lilysharp/midiOut/play` takes the list and the offset, `/stop` stops, `/strike` and
  `/release` are the auditions, `/ports` is the picker's list
  (`LilySharpLanguageServer.MidiOut.cs`, DTOs in `MidiOut/MidiOutDtos.cs`). The list is passed,
  not recomputed, so what sounds and what the highlight follows are one list, and the measure
  Alt+M cuts out plays as it does on the synth here. Every request names the port, so a changed
  setting takes effect on the next sound; the host sends the requests one after another
  (`midiOutRequest`), because the server dispatches concurrently and a Stop must not overtake
  the Play it follows.
- **For a DAW (owner's request 2026-11-28, `docs/mix-engine-design.md` §0 — the first step toward
  DAW-led playback).** ⑴ **The lines' levels are CCs, not velocities**: on a port the page marks the
  notes as it does for its own synth's lines (`practiced`'s `lines`: `A` the fader times the mix's
  gain, `X` the mix's place) and `MidiOutEvents.From` sends each channel's CC 7 (`VolumeOf` =
  100·√gain — GM's (v/127)² law, 100 as written, top 127 = +4.2 dB) and CC 10 (`PanOf`) at the start;
  the notes keep their written velocity (a sampled instrument's velocity is its timbre). A fader or a
  mix row moved while the port plays is `lilysharp/midiOut/levels` at once (`applyLevels`' MIDI
  branch, `midiLevelsTold`) — no new plan unless a line goes silent or comes back. ⑵ **The clock**:
  the playback answer's beats carry their place in quarters (`PlaybackBeat.Q`); the page hands
  them, on the time of the list it plays (`midiClockMap`: ÷ the speed, − a stretch's start, + the
  count-in), with `lilysharp/midiOut/play`; `MidiOutEvents.Clock` sends the Song Position Pointer at
  the first sixteenth at or after the offset, Start (from the top) or Continue, 24 Timing Clocks a
  quarter read straight between the beats, and Stop at the end — and at a stop. Not for a loop, an
  A-B or a stretch played alone (the list jumps back or starts by its own rule), nor with
  `lilysharp.playback.MIDIClock` off. The ports send the system messages: winmm as they are,
  CoreMIDI with their own lengths, ALSA as its SONGPOS / START / CONTINUE / STOP / CLOCK events
  (Mac and Linux not run). Measured into loopMIDI in a real VS Code (Lab `sessions/p1426/midi-clock`):
  quarters of 500 ms, then 1000 ms where the tempo halves; the notes on the clock's quarters;
  velocities as written; the count-in's bar before Start; CC 7 71 / CC 10 51 for `volume -6dB pan
  20L`, then 50 with the fader at 50 %.
- **The events are the same.** `MidiOutEvents.From` is the server-side twin of `toEvents`
  (§2): each pitched channel's program once at the start, a quarter tone as the key below bent
  up by the wheel and centred after, at one instant a note's off before its re-strike and the
  programs and bends before the notes — so a DAW hears what the preview's synth hears. The
  nets mirror `test/playbackCore.test.ts` case for case (`MidiOutTests`).
- **The clock.** `MidiOutPlayer` runs one playback thread: it sleeps to about 2 ms before each
  event and spins the rest (a timer's grain is 1–16 ms, and a note 10 ms late is heard); on
  Windows the timer period is raised to 1 ms for the playback (`timeBeginPeriod`, as every MIDI
  player does). The play's answer carries the wall-clock time (Unix ms) of the playback's zero,
  and the webview's follow-along highlight runs from it — `Date.now()` is the same clock, so no
  estimate of the round trip is needed (`followAlong` takes a clock function: the audio
  context's for the synth here, this for the port). A stop wakes the thread at once and sends
  every channel the playback touched All Notes Off, All Sound Off and a centred wheel; the
  server does the same on its way down (`Program.cs`), so a window reload leaves nothing ringing
  on a DAW.
- **The ports, OS by OS, through P/Invoke only** — no package, no native binary of ours,
  nothing for THIRD-PARTY-NOTICES. (The RtMidi bindings on NuGet date from 2023, cover Windows
  and Mac only and carry Serilog; the one maintained pure-managed library reaches Linux through
  rawmidi, which does not see the software synths. Each OS's own API is a hundred lines.)
  `WinMmPort` (winmm, `midiOut*`); `CoreMidiPort` (CoreMIDI: one client and output port, a
  destination by display name, the packet list built by `MIDIPacketListInit` / `Add` so its
  layout — which differs between Intel and Apple silicon — is never spelled); `AlsaSeqPort` (the
  ALSA **sequencer**, not rawmidi: FluidSynth, TiMidity and a DAW's input are sequencer
  clients; a port is `client: port`; libasound2 must be installed, else the list is empty).
  ⚠️ **Windows is verified on the machine** — `MidiOutTests.TheMachinesOwnSynth_…` opens the GS
  synth, plays and closes it, on every Windows run; **the Mac and Linux ports are written
  against the documented API and not yet run** (MANUAL-CHECKS §3.5).
- **Failures are answers.** A port that is not there (unplugged, renamed, another machine's
  setting) comes back as `Error`; the status bar says so once per port, the output channel every
  time, and the preview plays its own synth for that Play. Nothing throws across the wire.
- **What stays as it was.** Nothing sounds while no preview is open (the webview is still the
  conductor; the auditions are its); one wheel per channel; the audition strikes on channel 16
  (15 0-based) and the drums on 10 (9). A part's own channel (`midiChannel`, to pin a DAW
  template) is the next step if a book needs it.

## 7. Where things are

| What | Where |
|---|---|
| The note list, channel and program | `LilySharp.Core/Playback/ScorePlayback.cs` (`ScorePlayback.Of`; the request is `GetPlayback` in `LilySharp.Lsp/LilySharpLanguageServer.Playback.cs`), `LilySharp.Core/Playback/PlaybackAnswer.cs` (`PlaybackNote`) |
| The audition's program | `LilySharp.Core/Editing/NoteStepper.cs` (`Voice`, `SoundIndex.Program`), `LilySharpLanguageServer.Step.cs` |
| The events, the lookahead, the highlight cursor | `editors/vscode/src/webview/playbackCore.ts` (+ `test/playbackCore.test.ts`) |
| The synth, the player, the font loading | `editors/vscode/src/webview/previewSynth.ts` → `out/synth/preview-synth.js` |
| The page: context, Play/Stop, follow-along, auditions, oscillator fallback | `editors/vscode/src/previewHtml.ts`, the page script's "Playback and audition" section |
| The URLs, the roots, the setting, the CSP | `extension.ts`: `synthRoot`, `soundFontFile`, `previewResourceRoots`, `synthUrls`; `previewHtml.ts`: `getPreviewHtml` |
| The bundle | `editors/vscode/esbuild.js` (`copyWorkletProcessor`, the second context) |
| The font | none bundled — `soundFontFile` / `osSoundFonts` in `extension.ts`; the advice for users: `site/editor-body.html` `#soundfonts` |
| MIDI out: the ports, the events, the player | `LilySharp.Lsp/MidiOut/` — `MidiOutPorts` (+ `WinMmPort`, `CoreMidiPort`, `AlsaSeqPort`), `MidiOutEvents`, `MidiOutPlayer`; the requests `LilySharpLanguageServer.MidiOut.cs`, the DTOs `MidiOut/MidiOutDtos.cs`; the close on exit `Program.cs` |
| MIDI out: the setting, the picker, the relay, the page | `extension.ts`: `midiOutputSetting`, `chooseMidiOutput`, `midiOutRequest`, `reportMidiOutError`, the `midiPlay` / `midiStop` / `midiStrike` / `midiRelease` messages; the page script's (`previewHtml.ts`) `setMidiOutput`, `midiStarted`, `startPlayback`'s port branch, `holdNotes` / `stopHeldNote` |
| The nets | `PlaybackRequestTests`, `StepRequestTests.TheAudition_NamesTheProgramThePartPlays`, `MidiOutTests`, `test/playbackCore.test.ts`, `test/midiOutputSetting.test.ts`, `test/webviewScript.test.ts` (the page script still parses) |
