# Changelog

All notable changes to the Lily# VS Code extension are documented here.

## Unreleased

- `[recording]` **New Score… offers Audio on a Mac too, and asks to install Orecchiante in a dialog.** Without Orecchiante, a Mac showed no Audio in New Score…, the palette or the right-click, though Orecchiante reads there; and the offer to install it was a corner notice easily missed. Now it is a dialog, and once Orecchiante is in, the conversion goes on to choosing the recording.
- `[export]` **`lysc xml` stops a hairpin where the page does** when the other voice plays the phrase holding its end twice; it stopped at the second playing, a bar late.
- `[engraving]` **A harmonic's brackets round a TAB number inside `cue { }` are a cue's height**; they kept an ordinary number's height round the smaller digit.
- `[engraving]` **A TAB beam stands where LilyPond's does**: a beamed cue was placed as an ordinary beam, and a sixteenth's second beam line stood at a five-line staff's distance from the first.
- `[engraving]` **A TAB stem inside `cue { }` is a cue's stem**, shorter and with a small flag; it was drawn at the ordinary length.
- `[engraving]` **A TAB fret number inside `cue { }` is a cue's size**, its grace notes too; they were drawn at the ordinary size while the staff above drew the cue small.
- `[playback]` **Under a top-level `time none` every note of a bar plays**: a bar longer than four beats lost its last notes in silence.
- `[check]` **A part with a `tuning` and no `instrument` gets the range warning from its strings**: a note no string has was said only on a TAB staff.
- `[engraving]` **A TAB note above the 24th fret is left out of the TAB**, as one below the lowest string is; it was drawn at a fret past 24 on the lowest string, and in a chord it pushed out a note the strings do play.
- `[engraving]` **A TAB grace note below the lowest string is left out of the TAB**, as a main note is; it was drawn as `0` on the lowest string.
- `[check]` **A chord with a note below the lowest string gets the range warning only**, no longer also "cannot be fingered" with advice to leave notes out.
- `[import]` **Importing MusicXML keeps a grace note's string number and fingering**, and exporting writes a grace chord's string numbers: they were dropped, and the file's TAB put the chord's notes on one string.
- `[import]` **Importing MusicXML reports frets that differ from the strings'**: a TAB fretted in another tuning, or counted from the nut under a capo, used to come in with other numbers in silence.
- `[import]` **Importing MusicXML tunes a guitar to its TAB's strings**: a notation staff naming the standard strings beside a TAB in drop D dropped the TAB's low D. A string retuning partway through is now reported.

- `[import]` **Importing MusicXML keeps the TAB staff and the capo**: a guitar's TAB came back as a plain staff, and a capo was dropped.

- `[playback]` **In a grand staff, an `@sfz` with grace notes strikes the other hand's note of its beat**, and a grace's own `@sfz` sounds at its full strength in the left hand.

- `[engraving]` **Two parts of a condensed staff writing one `@niente@cresc … @f` show one circled hairpin and one f**: a second, uncircled hairpin and a second f were drawn. Exported MusicXML gives the later part's wedge its niente too.

- `[export]` **Exported MusicXML stops a condensed staff's part's wedge at a repeat sign**, where Lily# lets no line cross: it ran on to that part's level in the next section.

- `[import]` **Importing MusicXML keeps the side of a grace note's dynamic** (one placed below over lyrics came back above) **and of a hairpin cut at a repeat sign** (started again in the next section, it came back on the staff's own side).

- `[preview]` **The score holds still while a line plays in a view too low for the page's first line under the page's head**, as with the mixer open beside it: the view went up and down with every note of that line, back to the page's top and down to the line again. The line is now brought into view once, and the view moves again only for the next line. A part soloed or muted while it plays — or the speed, or a flag moved — no longer sends the view back to the page's top: the playback that goes on keeps the view's place, and the header's bar no longer shows the A flag's bar for a moment.

- `[import]` **Importing MusicXML keeps a grace note's own marks** (accent, staccato, fermata, a scoop or fall, an ornament, a dynamic): a grace note came back bare.

- `[import]` **Importing MusicXML keeps a dynamic written on the note itself** (in its `<notations>`, not in a direction): it was dropped with no word.

- `[import]` **Importing MusicXML keeps the side a file puts on a dynamic itself**: a `<dynamics placement="above">` came back on the staff's own side, as only the side of its direction was read.

## 0.21.0

**Before you update:** this Lily# sings only with **Cantoria 0.8.0** or newer, which no longer drives NEUTRINO (`[singing]` below); VS Code updates Cantoria by itself, and an older one is asked to update. Some numbers read silently before are now errors (LYS0050, LYS7003, LYS0015; `[lang]` below).

- `[ai]` **Adding the MCP server to Claude Code works from a folder whose path holds `&` or `%`**: on Windows `claude` is now found on PATH and run without a shell, or, as npm's `claude.cmd`, with every argument escaped for cmd (a path with `&` ended the command there).

- `[editor]` **The caret on a chord of a phrase two parts play sounds one part's chord**, not both parts' pitches struck together.

- `[playback]` **A `tempo` written inside an `@rit` / `@accel` line ends the line there and stands; a pedal released on a second ending's first note is released** (it stayed down to the end). **Notes of one pitch that overlap on one channel**, and **a tie between a note and its quarter-tone neighbour**, sound as LilyPond plays them.

- `[lang]` **A second `transpose` or `pitch` at the top level or in one score's header is LYS7003**; **`q` passes over an empty chord `<>`**; **a number glued to a drum in a chord is LYS0015**; **manual beams do not nest** (`c8[ d[ e] f]` beams c to e, and LYS4016 says so).

- `[engraving]` **Ties between `@cross` chords stand on the staff the chords moved to.** `[tab]` **A chord note no free string can play is left out of the tab (LYS5006).** When the parts a score does not show cannot be read, **LYS4090** says the score lacks their marks.

- `[lang]` **A number Lily# cannot read is an error, not its place's default.** Full-width digits (`c４`) are no number, one too large is LYS0050, and a written 0 in a count or a ratio (`R1*0`, `:|*0`, `tuplet 3/0`, `time 4/0` …) is refused with "at least 1", as `partial 8*0` was. They were read as a quarter, one bar, two plays or a length of nothing, with nothing said.

- `[engraving]` **Under `accidentals modern`, `modernCautionary` and `noReset`, what one voice showed holds for the staff's other voices to the bar line**, as under `default`: the lower voice's `f'` after the upper voice's `fis'` prints its natural.

- `[editor]` **The Markdown preview draws its `lily#` fences two at a time**, not all at once.

- `[ai]` **Lily#'s MCP server reads and writes `.lys` files only**: a `file` of another kind is turned away before it is read, and a proposal is written only to a `.lys` file.

- `[singing]` **NEUTRINO is gone; Japanese starts with NIT SONG070 F001.** Cantoria no longer sings through NEUTRINO: its terms, revised on 11 December 2026, restrict its use from other products. The no-voice notices, the walkthrough's *Get a singing voice* and its page, the README and the site's singing page no longer name it, and *Choose NEUTRINO Folder…* is gone from the buttons; to sing Japanese for the first time, they say, choose NIT SONG070 F001 in *Cantoria: Download a Voice…* (about 5 MB, no engine, no GPU; a published work credits it, CC BY 3.0). The examples of a voice, in the docs, the AI's guides and the messages, name `diffsinger/Qixuan` where they named `neutrino/MERROW`, and the site's songs a voice that still sings. A failure only NEUTRINO reported (`phrase-failed`) is no longer explained. Lily# now needs Cantoria 0.8.0 or newer, the first without NEUTRINO: an older one is asked to update.

- `[singing]` **Choose UTAU Folder… stands among the engines' folders.** Where no voice is installed, or none sings the words' language, the editor's buttons — and the walkthrough's *Get a singing voice* — now offer Cantoria's *Choose UTAU Voicebanks Folder…* beside DiffSinger and VOICEVOX, in the alphabet's order; for English, Chinese and Korean it stands beside the DiffSinger folder, since a voicebank made for that language sings it.

## 0.20.0

- `[audio]` **The stems give a part with a VST3 `sound` in that sound, where Suonatore can draw it.** Hanamichi and Shosa take the score's sound from the stems, so a part written with `sound "HALion Sonic/…"` played there in the sound font. Now the stems API has `setStemRenderer`: a companion extension (Suonatore) that is set draws the parts it wants, and each is a part stem as before (same name, the score's seconds, `at` 0). A part it cannot draw — the plugin not found, the sound not there, it failed — is drawn in the sound font as before, with the reason in the stems' `notes`. While the stems are on the audio's seconds, the sound font still draws every part. The shape is unchanged (`stemsVersion: 2`); `onProgress` may also carry the renderer's own word (`text`) while it loads its sounds and draws.
- `[ai]` **Lily#'s MCP server runs from a copy of its own, so an open Claude Code no longer stops the extension from updating.** Registered from the extension's folder, the server a Claude Code had started held that folder, and updating the extension failed with "Please restart VS Code before reinstalling" even with VS Code closed. Now the server folder is copied to `%LOCALAPPDATA%\LilySharp\mcp` and registered from there; at each start it is brought up to the installed version without a word (a file still in use is set aside and replaced), and a registration of the extension's folder moves there by itself. *Lily#: Remove the MCP Server from Claude Code* deletes the copy, and uninstalling the extension takes it off Claude Code's list and deletes it too (what a Claude Code still open is running stays until it is closed).
- `[editor]` **File > New File… names Lily#'s entry *Lily# Score…*** (it was *Lily# Score (.lys)…*), as Soro's *Soro Book* and Kakiwari's *Kakiwari Deck* are named.
- `[editor]` **Remove Unused Parts.** The right-click menu's Clean Up (and the Command Palette) removes the parts no score shows — a trial `part hoge {}`, or the lines of a song Orecchiante wrote down that you do not want — with their music in every section, the `singer … on` lines on them, their rows in every mix and the comment lines right above each. A part something else still names (a `check voiceLeading`, a chord track's `for`, a row's `plays`, a score row of the words it lists) is kept. It shows in the menu only when the file has a part no score names; one undo puts it all back. A file with no score of its own is left alone, since files that read it with `using` may show its parts.
- `[ai]` **Lily#'s MCP server is added to Claude Code only when you say so, and can be taken off again.** The extension now starts with VS Code (the language server still only when a score is open), so right after the install — or at the first start after Claude Code is installed — and five seconds on, where Claude Code is installed and has no `lilysharp` server, Lily# asks once: *Add*, *Not Now* (asked again after the next update; closing the notice is the same) or *Don't Ask Again*. Once added, an update of the extension registers its new lysc by itself, as before; a lysc registered from elsewhere (a build of your own) is left alone. If it is taken off Claude Code's list from outside (`claude mcp remove`, Claude Code set up anew), Lily# notices at the next start and asks again, once. The new command *Lily#: Remove the MCP Server from Claude Code* (the Command Palette) takes it off Claude Code's list and is not asked about again. Before it registers the server, Lily# starts it once, as Soro does: a server that does not start is not registered (Claude Code would say of it only that the connection was closed), and the message says what it said instead. The messages after adding are those of Soro's and Kakiwari's, and the line for another AI app now goes to the Lily# output channel instead of a button.
- `[export]` **The button beside Open File after an export is named for the system's file manager, as VS Code names it:** *Reveal in File Explorer* on Windows, *Reveal in Finder* on macOS, *Open Containing Folder* on Linux (where the folder opens, with no file picked out). It read *Reveal in Explorer* everywhere.
- `[playback]` **The notes lit while the preview plays keep out from under its open windows.** With the tempo panel, the mixer or the Range panel open, the score follows the notes in the biggest part of the view the windows leave free — below them, as they open under the header — and a page turned puts its top there. When that part is too small (under a third of the view, or under 120 px across or high), the whole view is used, as before.
- `[playback]` **The metronome has a volume fader.** The preview's tempo panel has a second row under Tempo, METRONOME: a fader like the mixer's (-inf to +6dB, double-click for 0dB), its level, and the Metronome key, which moved there from the Tempo row so it sits under Count-in. The level is the count-in's clicks' too (at -inf the bar is still counted, silently), it is the listener's like the tempo (written in no mix, kept by Reset Listening), and the WAV, MP3 and MP4 exports sound at it.
- `[editor]` **A step key held down is one undo step**: a tempo, a note's pitch, a chord diagram, a part's `sound`, a singer — any value spun with Ctrl+Shift+Up / Down (or the octave pair) held goes back with one Undo to where it was before the key went down. Presses less than 0.6 s apart on the text the last one left count as one held key (the keyboard waits about half a second before it repeats).
- `[ai]` **The command that registers Lily#'s MCP server with Claude Code is named for what it does:** *Lily#: Add the MCP Server to Claude Code* (it was *Set Up AI Tools for Claude Code*). Its ID is `lilysharp.addMcpServer` (it was `lilysharp.setUpAiTools`), and its messages speak of the MCP server.
- `[playback]` **Play pressed while Suonatore still loads the VST3 sounds goes over to them.** When Suonatore became the player before the preview had started playing, the preview played its sound font to the end, even after the lamp over Play showed the sounds ready. Now Suonatore plays from the A flag as soon as the notes are back, and each part switches to its VST3 sound when that sound is ready.
- `[audio]` **The audio beside a chart is called Audio inside the extension too, so two command IDs and a setting have new names.** `lilysharp.attachRecording` is now `lilysharp.attachAudio`, `lilysharp.convertRecording` is `lilysharp.convertAudio`, and the setting `lilysharp.recordings.fetchLyrics` is `lilysharp.audio.fetchLyrics`: a key binding or a settings.json line with an old name does nothing now. The tempo panel's Timing reads **Audio | Score**, and copying a chart offers **No audio**. For companion extensions, the stems API is `stemsVersion: 2` (`withoutAudio`, and `'audio'` / `'audioPart'` as the timeline and the stem kinds) and the link API is `linkVersion: 2` (`audio()`, `LinkAudio`, and a mixer line of kind `audio`); the old names are not read.

## 0.19.0

- `[language]` **A lyrics track always has a name**: the `lyrics` snippet writes `lyrics words { … }` (the placeholder was `verse`), and an unnamed `lyrics { … }`, a bare `lyrics` row in a score or a track named `language`, `sings` or `singer` is an error saying to name it.
- `[language]` **`shift N` and `repeat percent` / `repeat unfold` are no longer recognised, and their quick fixes are gone.** Write `transpose N`, and a percent repeat as the mark after the bars (`c4 d e f | % |`); the old words get the error any unknown word gets there (after `repeat`, "Unknown repeat type"). A `voice` opened inside another now points to `voice { … } { … }`, and a lyrics section written twice to `section B { verse 1 { … } verse 2 { … } }`.
- `[language]` **A colon after an attribute (`clef: treble`), a quoted score name (`score "tab"`), a second `as` in a staff row and a navigation mark written with `@` (`c4@segno`) are no longer recognised specially, and their quick fixes are gone.** Write `clef treble`, `score tab`, one `as` before every selector (`as pitch transposed lines 1`) and the bare mark (`segno`); each gets the error that shape gets anywhere.
- `[language]` **A score named like a form, `indent` on a ```` ```md ```` line and a brace inside `layout { }` get no special words any more**, and typing the retired short spellings `ho`, `po` or `lv` after `@` no longer finds `hammerOn`, `pullOff` or `laissezVibrer` — type the name. A lone `voice { … }` and a voice span inside a `cue` now name the current form, `voice { … } { … }`.
- `[preview]` **A mix writes the score as a whole: `score volume -3dB pan 10L`, the mixer's Score fader and knob** — written as a line's are (kept by Save while no mix is heard), following the mix chosen, and heard in the WAV, MP3 and MP4 exports on the score's sound before the recording comes in. **The Master fader and pan are the listener's own and no longer written** — the `master` row is gone; Reset Listening puts the Master back to 0dB and the middle. `score` is offered among a mix's lines, hovered and coloured.
- `[singing]` **To hold a vowel, write `_`: a note with no syllable that nothing holds is not sung.** A note with no syllable of its own is sung only where a `_`, a `~`, a slur or a tie holds the syllable before over it; everywhere else the voice rests. Until now any such note right after a sung one carried the last vowel on: under `ほ え ほ え | | | |` the voice sang え through the three bars the words wrote empty, and so it did through a quoted blank `""`, through the notes left after a bar's last syllable, and through the bars after words that end before the music does (`ほ え ほ え |` and nothing more). All of these now rest, and the next syllable begins a new phrase. A `_` or `~` still holds across bar lines (`あ _ _ _ | _ _ |`), a slur's and a tie's notes are still the syllable's, and grace notes sing as before. In a verse, a hold or a rest is that verse's pass only.
- `[companions]` **Older companions are told to update and are not used: Orecchiante 0.18.0, Cantoria 0.7.0 and Calamo 0.6.0 or newer.** An Orecchiante under 0.18.0 no longer converts after its update is declined, and the recording is no longer copied beside a chart in another folder; a Cantoria under 0.7.0 (before Download a Voice… took the words' language) does not sing, the lyrics left to the part's instrument, and its update is offered once a session; a Calamo under 0.6.0 does not read a scan, check a save or check the AI's fixes. Older side files are not read: a `.orecchiante.json` with no `orecchiante` format number is refused, and a bar of an `.omr.json` with no `staff` is not drawn on the scan. A reader's mark listed with no `confidence` stays information in the Problems panel, as a mark written by hand does.
- `[settings]` **`lilysharp.preview.autoRefresh`, `preview.refreshDelay`, `import.relativeOctave`, `editing.stretchChordShapes`, `ai.omrFixImages`, `ai.omrFixVerify` and `ai.omrFixBatch` are no longer read from `settings.json`**; their built-in behaviour holds: the preview follows the text (100 ms at most), an import writes absolute octaves, Ctrl+Shift+Up / Down on a chord skip stretch shapes (PageUp / PageDown on its shape walk them, below), and **Fix OMR Marks with AI…** shows the scan, checks its fixes when the reader can, and asks first above 25 bars.
- `[editor]` **A walkthrough to start with: *Get started with Lily#*,** on VS Code's Welcome page — a song to open and hear, a singing voice for it (**Lily#: Download a Singing Voice…**, new: Cantoria installed first where it is not, then its Download a Voice), a song written down from a recording (New Score beside it, for a blank score, a scan or a MusicXML file), Compose with AI, the twelve lessons and your own VST3 instruments, each a button that works with nothing open. With Suonatore installed, its button says how to use it rather than offering it again. The first songs say at their top how to have them sung: until a voice is set up, an instrument plays the tune. The README's *Start here* names File > New File… → *Lily# Score (.lys)…*, the same door.
- `[editor]` **The first song: in VS Code's language before any voice is installed** (an English editor opened ふるさと), **and whole with no GPU where its voice is Sinsy, UTAU or VOICEVOX**, which a processor sings at once — the opening alone stays for a DiffSinger or NEUTRINO voice there. The first songs have their chords above the tune.
- `[export]` **The Export dialog's types stand by use, with short names.** The pages to read and print (PDF, PNG, SVG), the sound and the video (MP3, WAV, MP4), the words and the singing (LRC, VOCALOID), then the files for other programs (MIDI, MusicXML, LilyPond) — the most used first in each, and the dialog still opens on PDF. Each name is the format and its kind (*MP3 audio*, *MusicXML file*), so the one wanted is found at a glance; only a format few know says what it is for: *LRC lyrics (timed, for music players)*, *VOCALOID sequence (for Piapro Studio)*.
- `[export]` **Export as LRC: the words as a timed lyrics file.** The Export dialog's new type writes the score's words, a line of the file a line of the `lyrics` block as written — at most about four bars, and a section the form plays begins a line — each line stamped with the second it is sung: a lyrics card any player shows, a stamped empty line where the voice rests two bars or more (an interlude, an outro). Where a part sings several tracks, or several parts sing, it asks which; a chart with a recording beside it is written on the recording's seconds, so the file goes beside the song; and where the preview plays at another speed or with a count-in, it asks whether the file follows that or the score's own tempo.
- `[language]` **A part names the VST3 sound Suonatore plays it with: `part violin { midiInstrument "violin"  sound "HALion Sonic/Solo Violin" }`.** `"PLUGIN/SOUND"` is an instrument and one of its saved sounds, `"PLUGIN"` alone the instrument's first state, written as a singer line's voice is. Suonatore, a companion extension, reads it and plays the part in that instrument where it plays the file; nothing else reads it — the page and the .mid never, and the preview and the exports, where Suonatore does not play the file, sound the part's `midiInstrument` as before. The step keys on the value walk the instrument's saved sounds, asked of Suonatore.
- `[language]` **Playing-technique words: `c4@pizz d e f@arco`, `c1@conSord` … `c1@senzaSord`, `@colLegno`, `@sulPont`, `@sulTasto`, `@flautando`, `@flz`, `@ordinario`.** Each prints its word above the staff (pizz., arco, col legno, sul pont., sul tasto, flautando, con sord., senza sord., flz., ord.; `.down` puts it below) on the page, in the LilyPond file and in MusicXML, and holds from its note until another of its line or the word that ends it: `@arco` ends pizz., col legno, sul pont., sul tasto and flautando; `@ordinario` those and flz.; `@senzaSord` the mute. `c4@tech("Leg Agile")` names a technique a sample library has and these words do not: it prints nothing, and holds until another `@tech` or `@!tech`. An expression map plays them all (below); the .mid and the preview's sound font play the notes as before.
- `[language]` **An expression map says how a VST3 sound plays the score's techniques: `expression "HALion Sonic/Solo Violin" { dynamics cc 11  natural key C0  legato key C#0  staccato key 26 vel 100  pizz key F0  pizz + conSord key F0 key F#0  "Leg Agile" cc 32 40 }`.** A top-level item for one sound (`"PLUGIN/SOUND"`) or for every sound of an instrument (`"PLUGIN"`); a part takes the map for its `sound`. A row is techniques — `natural`, `legato` (under a slur), `tremolo` (its restrikes joined into one note), an articulation's name, a technique word, a library's own in quotes as `@tech("…")` names it — joined by `+` where they are on together, and what calls the sound up: `key N` or `key NOTE` with `vel V` (a keyswitch; note names read with C3 = 60, as Steinberg's instruments show them), `cc N V`, `program P`, `channel C`. `dynamics cc N` plays the dynamics as a curve on that controller (velocity alone by default). Each note plays the sound whose techniques are all on, the one with the most. `from "FILE.expressionmap"` reads a Cubase expression map, looked for as a `using`'s file is, its articulations matched to the techniques by Cubase 15's technique ID or by their names; the block's rows replace or add to them, and the lightbulb on it writes the file's sounds out as Lily#'s own rows. A common map can stand in the library, brought with `using`. Suonatore alone reads it — the page, the .mid and the preview do not. Errors: no quoted sound (LYS9212), a row Lily# cannot read (LYS9213); a row written twice warns (LYS9214). The editor completes, colours and explains it.
- `[language]` **A chord row names its own sound: `chords prog { midiInstrument "string ensemble 1"  sound "HALion Sonic/Warm Pad" }`.** At the head of a `chords` block, before any chord, as a part header writes them — once, in a block of their own at the top level (allowed in a file grouped by part too). The row's track, `prog (chords)`, plays the General MIDI sound in the preview, the .mid and the exports (the default sound, acoustic grand, as before where none is written), and Suonatore is given the VST3 sound with it. The values are checked as a part header's are; a second block of the row that writes another value is an error (LYS2025). The editor offers the two words at a block's head, the General MIDI names after `midiInstrument`, and the step keys walk them as on a part.
- `[singing]` **A first voice is downloaded: Download a Voice… where no voice can sing the score, and first in the walkthrough.** The guide that says no voice is installed, or none sings the words' language, has a button for Cantoria's Download a Voice…, right after How to Install a Voice: it fetches a voice whose terms allow it and sets its folder, and, told the words' language, stars the voice this computer sings it fast with (on a machine with no GPU, a 5 MB Japanese voice Cantoria's own Sinsy sings, with nothing else to install). Not offered for Korean, which no voice Cantoria fetches sings yet. *Have Lily# sing a score* now says "Get a singing voice", with Download a Voice first and an engine of your own after it; its page names Sinsy and UTAU voicebanks — which Cantoria sings itself, Japanese and, with a voicebank made for it, English, Chinese or Korean — beside DiffSinger, NEUTRINO and VOICEVOX, and the guides name UTAU voicebanks too.
- `[recording]` **Turning the recording off in the mixer no longer sings the voices again.** A chart with a recording beside it plays on the recording's bars whether the recording is heard or not, as a silent one does: off is a mute, and the voices sung on its bars go on. An export with the recording off is on its bars too, without it. To hear the score at its own tempo instead, choose **Timing: Score** in the tempo panel (shown for a chart with a recording, while none of it is heard; kept for that recording) — the voices are sung again for it.
- `[playback]` **A note the caret lands on, typed or stepped, sounds in its part's VST3 instrument** where the part writes `sound "PLUGIN/SOUND"` and Suonatore's instruments are up for the score (it registers through the exports' new `setAuditioner`). They are not started for it: otherwise the preview's sound font sounds it, as before.
- `[playback]` **The caret on a part's `midiInstrument` or `sound "…"` sounds what it is set to** (before, a `midiInstrument` sounded only when it changed): a `sound` in its VST3 instrument, in what suits it, where Suonatore's instruments are up — and nothing where they are not. A `tuning` and an `instrument` still sound only when they change.
- `[ai]` **The chat reads a sung part's notes as words must fit them** — `lilysharp_readScore` with `part` and `syllables: true`: bar by bar, in each section as written, the notes that take a syllable (a tied note or one inside a slur takes none), each one's pitch, beat and how long its syllable lasts, with the syllables of each lyrics track the part sings under them, `·` where a note has none. For a translation or a new verse: the instructions now say to read it first, to keep the stresses, the hook and the meaning, to spell and split words as they are, and to change no note for the words.
- `[preview]` **An eighth-note lamp in Play's upper right says how the VST3 sounds stand** — the instruments' mirror of the voices' microphone below: unlit while their player sleeps, amber and blinking while it loads the sounds (a bar along Play's top, how many of how many), blue while it plays them, red when it could not start. Nothing shows for a start under 0.7 s, or for a score with no VST3 sound. The same lamp sits on each VST3 part's line in the mixer, lit by that part's own sound where the player tells it — loading (a bar running along the line), ready, failed, or waiting unlit for the parts before it; the link's `PlayerStartProgress` carries `part` and `state`.
- `[api]` `[playback]` **The preview's Play can play the file in a DAW: the link's `setDawPlayer`.** Where a player is set for the file (Suonatore, linking Lily# to REAPER, Cubase or its own VST3 host), Play plays it there from the A flag, the notes lit where it plays; Stop stops it, Pause pauses it and Pause again goes on from there. With A-B on it plays the bars once and stops at B, round and round only with the loop button in; turning the loop button or moving a flag while it plays tells it the new bars. Play's tooltip names the player, and the mixer says that the DAW's own mixer sets what is heard while these faders set the exports and the score's mix. A player that can record itself (`capture`) gives the WAV, MP3 and MP4 exports their sound.
- `[api]` **`soundFont()` and the stems' `voicesOnly`** — the preview's sound font, so that a DAW's Suonatore plays the parts with the same sound, and the sung voices rendered alone, for a player that plays the parts itself.
- `[editor]` **A plug button offers Suonatore where it can play your instruments.** Where a DAW (REAPER or Cubase — looked for where Windows says it was installed, a folder of your own choosing too) or a VST3 instrument is installed and Suonatore is not, a `.lys` shows a plug button that offers to install it, naming every DAW found (*Cubase or REAPER*); writing a part's `sound` offers it once (or asks no more). The site's new [Instruments](https://yotsuda.github.io/LilySharp/instruments.html) page says how.
- `[editor]` **A `using` is looked for beside its file, then in the library**: the folders `lilysharp.library.folders` names, then Documents\Lily#\Library — so a common file (an expression map, a set of chord shapes) is written once and read by every book. The path is written whole, its extension too, and typing it lists the files beside the book and in the library.
- `[preview]` **A voice's fader at the bottom is silence.** A sung part with its voice faded out used to be played by its instrument in the voice's place; now it is silent, as a part's fader at the bottom is — in the preview and in the WAV, MP3 and MP4 exports.
- `[singing]` **A voice cut off by a loop's turn or the A-B bars ends a little early, faded**, so the next round no longer begins with the cut syllable's consonant (bars 1–3 looped sang セ for レ from the second round on).
- `[preview]` **A zoomed preview scrolls to its right margin**, and **the preview keeps the scrollbar's room**, so a score about as tall as the pane no longer shakes as the scrollbar comes and goes.
- `[editor]` **Pitch written / concert respells a part that holds its own sections** (`part sax { section A { … } }`), and back; it refused such a part.
- `[export]` **A WAV or an MP3 has the player's own sound when one plays the file** — the VST3 instruments where Suonatore plays them, or the DAW's — as an MP4 already has: the player plays the score from its start to its end and the file is what it records, at the player's own rate (Suonatore's request). As with the MP4, the notes are as written: the practice menu's tempo and parts do not apply.
- `[link]` **`recording`: the recording beside a chart, for a player that plays to it** — where the preview plays on the recording's bars, the bars that time the notes (the score's bar lines in quarter notes and the recording's second at each), whether the recording is heard, its fader, and a WAV of it as the preview sounds it (its octave, its parts as switched). So that Suonatore's own player plays a chart with a recording on the recording's bars, with the recording, as the preview and the exports do.
- `[link]` **`shownScore` and `onDidChangeShownScore`: the score the preview shows** — for a player that plays as the preview does, so that Suonatore's own player sings `score english` when the preview shows it, not the first score's words.
- `[playback]` **Suonatore's host starts as the preview opens, for a score with VST3 sounds** — as the voices are prepared; the link's new `setPlayerStarter`. Play before it is ready plays the sound font at once, and the moment the host is there the playing goes over to it, from where it is. A host closed by hand is started again by Play, or by opening the preview anew; one that cannot start leaves the sound font, and says why.
- `[playback]` **`onDidChangeStems` also comes when a voice is sung for the preview** (200 ms after; not for one taken from the engine's cache), so a caller takes the voice then instead of asking again and again (Suonatore's request).
- `[playback]` **Suonatore's own player can play as the preview's mixer is set** — the link's new `heard` (with `onDidChangeHeard`) says every line on or off, its level and place, and the sung parts whose instrument plays beside the voice, read by the rule the preview and the exports read the mixer by; the song stays what the score says, and a DAW's mixer stays the DAW's. A bar heard alone (Alt+M) and an AI change's ▶ are played by that player too when one plays the file, so a part's VST3 `sound` is heard there. With no player, the status bar says once that the sound font plays a part's `midiInstrument` in place of its VST3 sound.
- `[singing]` **Each score sings the words it shows**: a `singer` line with no `sings` sings the words the score prints under its part — the English score the English words. Where no voice installed can sing a line (a Japanese voice given English words), a warning stands on its `singer` line in the Problems panel, with the way out: a `singer` line in that score with a voice of the words' language. A voice decoded after the preview turned to another score is dropped, not sung there.
- `[ai]` **A chat's change to a score goes into it at once, and the preview shows what changed** — the proposal panel (Accept / Reject) is gone for the chat; Ask AI (Ctrl+I) keeps its own. The change is one edit in the editor, unsaved: Ctrl+Z undoes it. Over the score a strip says *AI changed:* with a button for each place — **▶ B bars 3–5** plays that stretch, every part; a score the change added has a button that shows it — and **Before** (the score as it was, the notes taken away in red), **Undo** and **×**. The notes added are green, as the OMR bar fixes paint theirs. It all goes at the next edit. Only what would break the score sends a change back — it does not compile, or brings a bar that does not add up or a syllable with no note (in whichever score sings it) — so a score's own notes out of range no longer stop words being added; a range or another warning is told to the chat after.
- `[ai]` **Set Up AI Tools for Claude Code** (the command palette): Lily#'s tools — the guides, reading a score and its chords, the voicings a player can hold, the review, a new piece's name and draft, writing a score, checked first, and the singing voices — for Claude Code, served by the extension's own `lysc mcp` and registered at the user's level; a new Claude Code session has them. Registered again by itself when an update of the extension moves `lysc`. The message after it offers the server's command line, for another AI app. Copilot's chat reads the same guides and scores and gets the same answers, now from the language server, which checks its proposals too: a change Claude Code proposes is written into the file, there being no panel there. The singing voices are listed by Cantoria's own program (`cantoria voices --json`), which reads the folders Cantoria's extension writes into its `cantoria.json` from its next version.
- `[editor]` **Ctrl+click on a `using`'s path opens the file in an editor** — beside the book or in the library, in a tab of its own — where it showed the file in the system's file explorer (the tab's own menu still does that). A path that names no file says where it was looked for.
- `[preview]` **A preview that cannot sound yet says so on itself: "Click the preview once to hear its sound".** The browser lets a page's audio start only after a click or a key in that page — the editor's keys do not count — so the step keys and the other auditions were silent in a preview never clicked, with only an 8-second word in the status bar. And a click that does not wake the sound now replaces it, as Play does, instead of leaving the auditions silent.
- `[preview]` **The band is as loud whichever sound font plays it, so the sung voices keep their place over it.** Sound fonts differ in level by more than 10 dB: with Timbres of Heaven, a font that plays about 12 dB hotter than the default MuseScore_General, the voices sank some 4 dB under the band where they had stood 6 dB over it. Each font is now measured once — a few General MIDI sounds of a band at velocity 90 — and brought to the default font's level (at most 18 dB either way), in the preview and in the WAV, MP3 and MP4 exports alike; the measure is kept for the font file, so it is not taken again at the next load. The default font sounds exactly as before, and the mixer's faders are unchanged. The output channel says each preview's font level (`Preview synth level: … dB, to the default font's`).
- `[preview]` **Reset All is Reset Listening**, at the right end of the MASTER row, level with the window's right edge, wherever the mixer's groups are folded and with a recording or without: what you hear back to what the file says — no solo, the Master at 0dB and in the middle, the Score's Play and All as they start, the recording off with its parts, faders, pans and octave as recorded, the score's own mix chosen again after another was tried, and, while no mix is heard (`(Default)`), the faders, pans and lines turned on or off that were not saved. A named mix's faders are the file's: Ctrl+Z undoes them. The mixer button lights exactly while what you hear differs from what the file says (it no longer counts a named mix's own moves), and Reset Listening can be pressed exactly then.
- `[preview]` **Save with no mix heard (`(Default)`) writes only what differs from the score as written**: a line's volume only where it is not 0dB, its pan only where it is not C, its on/off only where the score has it otherwise — a fader moved and moved back writes no row. Duplicate still copies the mix heard exactly as written.
- `[preview]` **The voices' microphone is a lamp in the Play key**, at its lower right inside the key, in place of a disc over its corner: dark while nothing is sung yet, amber blinking while the voices are being sung, blue when they are ready, red when one will not be sung. A voice's line in the mixer shows the same lamp.
- `[preview]` **The header's keys in a new order: the score with its Export and Ask AI, playing and where it stands, the tempo and the mixer, the pages, then Range.**
- `[preview]` **Tempo, Count-in and Metronome have a panel of their own**, opened by a new key in the preview's header (a metronome, before the mixer's): the same fader, 50–200% (a double-click puts back 100%), and the same two keys. The key stays lit while the tempo is not 100% or Count-in or Metronome is on, the panel closed too, and the tempo (while it is not 100%) stands over the key's metronome — no longer on the bar and time display. The mixer is the mix alone, and its Reset Listening does not touch the tempo, Count-in or Metronome.
- `[language]` **Expressions of the voice on the words — `ゆ@breathy`, `き@whisper@breathOut`, `verse 2@whisper { … }`, `lyrics@whisper words { … }` — are sung** (Cantoria's request 4): the preview's voice sends them to the singing engine on the syllable's note, and a changed word sings again. After an `@` glued to a syllable, a verse's number or the `lyrics` keyword the ten words are offered with what each does, and they are coloured; a note's mark there, or an expression on a note, is an error saying where it goes.
- `[language]` **`layout { headStyle old }`** draws the half-note heads as a 19th-century engraving does: a thick, steeply tilted oval with a thin slit. The key is in the `layout` list, its two words (`default`, `old`) are offered after it, and both are coloured.
- `[language]` **`layout { clefStyle old }`** draws the G and F clefs as the same engraving does: a smaller lower curl on the G clef, the F clef's dots close together, the small change F clef the same clef made smaller, as dark. The key is in the `layout` list, its two words (`default`, `old`) are offered after it, and both are coloured.
- `[editor]` **Split Section Here works on sections written inside a part** (`part melody { section A { … } }`, as a new score is written) — every part's section A is cut at the same bar, its second half written right after it in the same part (`section A2 { … }`), and a chords or lyrics track's `section A` with them. A part whose section A has nothing after that bar is named, and nothing is changed. The bar line before a last bar with no bar line of its own (`| e f }`) cuts too.
- `[preview]` **Join Sections Here on the preview's right-click, on the bar line between two sections** — the left half of a section's first bar, or the right half of its last, as the score plays them — where Split Section Here is not offered; inside a section only Split is. It joins the section before the line with the one after it (a refusal names the two, "Join Sections A and B"), and works on sections written inside a part too: the New Score template split after bar 2 and joined again is the file it was. A later section opening with a repeat `|:` joins on: the earlier one's closing `|` and its `|:` become one bar line (`:|` then `|:`, `:|:`).
- `[editor]` **On a chord's shape, Ctrl+Shift+PageUp / PageDown walk the shapes with a five-fret stretch too; Ctrl+Shift+Up / Down keep to the usual shapes.** With the caret on the shape of an `@chord(…)`, `chord(…)` or `diagram(…)` — `@chord(Cm7 xx5546)` → `@chord(Cm7 8xx546)` — and the status bar marks one: `Cm7: shape 8 of 53 (8xx546, stretch)`. The two pairs walk one line, Up / Down skipping its stretch shapes, so they can be mixed anywhere. On the chord's name the pair still walks the key's seventh chords, and on a `chords` row entry it always does.
- `[preview]` **The preview's header and mixer look like a DAW's.** The header is a dark metal deck in both colour schemes: keys with a face that sink when pressed and light their icon (Play green while it plays, Pause amber, Repeat and the mixer blue), and the bar and time on a lit display; the score's name is lit blue, as the mixer's names are. The Range panel wears the mixer's metal too: the parts' names blue, the pitches and the tessitura on the display's cyan, the chart's bars lit. Both panels close with a key of the deck in place of the small ×, drawn as the panel going back up into the header. In the mixer the faders have a metal cap in a slot with a printed scale, and every pan is a knob — drag it up or down (or sideways; Shift for fine steps), double-click for `C`, the arrow keys as before — with an arc lit from the middle to where it points. The mixer's Recording group is now **Audio**, as a DAW names a track that plays a sound file, and a mix writes its row as `audio` (it was `recording`, which is no longer read: write `audio volume -4dB`). The commands say the same word: **Convert Audio to Lily# (.lys)… (Preview)**, **Attach Audio…**, the New Score menu's **Audio (MP3, WAV, …)…**, **Locate Audio…**, and the settings section **Audio**; their command ids are unchanged.
- `[preview]` **The header and the mixer can be walnut: `lilysharp.preview.deck`.** `black` (the default) is the metal deck; `walnut` makes the panels wood, the keys and the displays staying black; `walnutCheeks` keeps the metal between walnut cheeks at the two ends. In every skin a key that cannot be pressed, a part not heard and a fader not in use stay solid, only darker — the panel no longer shows through them. It takes effect at once in open previews.
- `[preview]` **An error about the file beside the chart names its line, and the name is a link.** The mixer's Audio group says, for instance, `1-01 My Life.orecchiante.json:2: no "orecchiante" format number` (a missing format number at the file's first item, where it is written); clicking the name opens the file with that line selected in the middle of the editor. The message wraps to the panel's width and no longer breaks the file's name in two. The mixer and the Range panel are as tall as the room under the header (they stopped at 60% of the preview, and with Score and Audio both open the mixer cut Octave off), and Octave's label and its − / + keys are drawn as the rest of the mixer.
- `[preview]` **A page gone to shows a margin above it, as the first page does.** The header's page keys, the page number and a page turned while it plays put the page under the dark band of the pane (the gap between pages, up to the first page's), where only the first page had one; the page number still says the page shown.
- `[preview]` **Stop stops where it is; Play, or Stop pressed again, goes back to the A flag.** The header keeps the bar and the time a Stop left (it went back to the A flag at once); stopped there, Stop takes the header and the view back to the flag, as a DAW's Stop pressed again does — so Stop can be pressed while stopped only then. Play still plays from the A flag, and moving the flag shows its place.
- `[preview]` **Click the header's bar and time to see that place in the score.** Playing, the view goes back to the notes sounding and follows them again (as the Follow button does); paused, to the bar it stopped in; stopped, to the A flag, where Play starts — the flag stays where it is. The bar gone to is lit in the bars' pale blue and stays lit until Play, Stop or the A flag moves.
- `[preview]` **The faders run on a desk's law.** The dB marks were evenly spaced; now, as on a mixing desk, the levels near `0dB` get the most travel (`0dB` at about four fifths of the way up) and the quiet end is close together, with the scale printed where each level stands. The text still gets whole dB; the arrow keys move a fader by 1 dB, PageUp / PageDown by 6. The tempo's fader goes up to 200% (it stopped at 150%), and the practice tempo shows in amber over the header's Tempo key while it is not 100% — following the fader as it is dragged. The Score group's fader and the recording's parts now read in dB too (they said percent).
- `[preview]` **A pan for the whole score, and one for each part of a recording.** The Score group's head has a knob that moves the score's sound — its instruments and voices — left or right as one, the recording staying where it is (handy for hearing the score on one side and the recording on the other). Each of the recording's parts (vocal, guitar, piano, other, bass, drums) has a knob of its own. The score's is written as a mix's `score` row, the recording's parts' are the listener's own and put back by Reset Listening; both are heard in the WAV, MP3 and MP4 exported from the preview; neither reaches the MIDI output or a DAW.
- `[preview]` **Select This Bar and Clear Selection are gone from the preview's right-click menu.** Right-click a note or a bar and choose Ask AI in Chat… to hint it, or select the bars in the editor.
- `[api]` **The song a DAW plays, on the extension's exports** (`linkVersion` 1, docs/daw-link-design.md §4): `song(uri, { score })` gives every part of the file — muted as the score hears it: a part the score does not sound (unless its `mix` turns it on), or one its `mix` turns off — as its notes in quarter notes — the same notes, channels and sounds as the exported `.mid` — with the tempo map a DAW is made to run by and a key of it, for the open document as it stands or a file on the disk; `onDidChangeSong` tells a change a moment after the edits rest. For the extension that links Lily# to a DAW. `follow(uri, { playing, q, bpm })` makes the file's preview light the notes where the DAW plays — an edit while it follows goes on with the new notes.
- `[export]` **A tempo map for a DAW.** Export as MIDI now asks what the file should hold: the whole piece, as before, or **Tempo map for a DAW** — the tempo as the preview plays it (rit. and fermatas in), the meters with every bar as Lily# counts it (a pickup as a short bar), the keys and a marker at each section, no notes — written as `NAME.tempo.mid`. Import it into a DAW and its bars and tempo match the score's (in REAPER, tick "Import MIDI tempo map" and "Import MIDI markers/cues" in its import dialog). A third choice, **Tempo map as a REAPER script**, writes `NAME.reaper.lua`: run it in REAPER (Actions › ReaScript › Run…) and it writes the tempo map and the section markers into the open project with no import dialog — run it again after an edit, and only the markers it wrote are replaced. The whole piece's `.mid` now carries the same meters — a short bar inside the piece as a bar of its own length, so a DAW's bars do not slip after it — and a marker at each section.
- `[language]` **A part can name its MIDI channel: `part lead { midiChannel 3 }`.** 1 to 16 as a DAW numbers them (10 is the drum kit's). The part plays on that channel in the exported `.mid`, through the MIDI output and in the MusicXML, so a DAW's track set up for a channel hears the part meant for it; the parts that name none share out the channels left. Two parts on one channel with two sounds, a pitched part on channel 10, and a drum part naming another channel are warned. Completed, explained on hover and coloured in the editor.
- `[playback]` **A DAW follows the MIDI output.** Playing through `lilysharp.playback.MIDIOutput` now sends the song position, Start / Continue / Stop and the MIDI clock (24 a quarter note), following the score's tempo changes, the practice tempo and the count-in — set a DAW to follow an external clock on that port (a loopMIDI or IAC port) and it plays along from the same bar, its tempo-synced effects in time. Not sent for a loop, an A-B repeat or a bar played alone; the new setting `lilysharp.playback.MIDIClock` turns it off.
- `[playback]` **The MIDI output keeps the written velocities.** A part's fader and the file's `mix` went out as scaled note velocities, which change a sampled instrument's timbre, and `pan` did not go out at all. Each part's level now goes as its channel's volume (CC 7, 100 as written) and its `pan` as CC 10, and a fader or a `mix` value changed while it plays is sent at once without starting the playback again.
- `[editor]` **Remove Unused Mixes.** The right-click menu's Clean Up (and the Command Palette) removes the named `mix` blocks no score names — the trials the mixer's Save and Duplicate leave behind — with the comment lines right above each. It shows in the menu only when the file has such a mix; one undo puts them back. A file with no score of its own is left alone, since files that read it with `using` may name its mixes.
- `[editor]` **The step keys on a mix's `volume` stop at -40dB, then silence.** Ctrl+Shift+Down / PageDown stop on `-40dB`, near the foot of the mixer's fader, and the next press is `-60dB` (silent); Up from silence comes back to `-40dB`. They used to walk `-41dB` … `-59dB` a decibel at a time.
- `[preview]` **The mixer follows a held step key.** Holding Ctrl+Shift+Up / Down (or PageUp / PageDown) on a mix row's `volume` or `pan` spun the number in the text, but the mixer's fader stayed where it was and jumped when the key was let go. The fader, the pan and the sound now follow each step as it is written, without waiting for the text to rest and without adding to the preview's redraw.
- `[preview]` **The mixer's faders move in decibels.** A line's fader (and the master's and the recording's) stands on whole dB — silence at the bottom, then `-40dB` up to `+6dB` (spaced as a desk's, below) — as one press of the step keys on a `volume`. It moved in whole percents of the level, which crammed `-40dB` … `-20dB` into the bottom tenth, wrote levels such as `-2.9dB`, and could not stand on `-39dB` at all: a row's `volume -39dB` showed as `-40dB`. The number beside a fader says the text's level, tenths included (`-3.5dB` stands on the notch beside it).
- `[cli]` **`lysc wav` sounds as the editor does, and reads the score's mix.** The command line's WAV was played through a simpler built-in synth: it did not sound like the preview or the file exported from it, a score's `mix` was not applied, and only a SoundFont 2 could be read. `lysc wav` now renders through the editor's own renderer — the notes the preview plays, the preview's synth, each line's `volume` and `pan`, a sung voice placed by its `voice` row — and reads a compressed `.sf3` and a DLS bank (Windows' `gm.dls`) too. `--mix NAME` hears the mix of that name in place of the score's own. The renderer is a script beside lysc (`lysc-render.js`) that runs under Node.js 18 or later: `node` on the PATH, or the one `--node` or the `LILYSHARP_NODE` environment variable names (VS Code's own executable serves). With no Node.js the file is written through the built-in synth as before and lysc says so in one line; `--mix`, an `.sf3` and a DLS bank are then refused, with the reason.
- `[lang]` **A mix is written in the file and named by the score: `mix stage { melody volume -3dB pan 20L  bass volume +2dB }`.** How loud each line sounds and where it stands between the speakers, in the preview and in the WAV, MP3 and MP4 exported from it; the printed page and a `.mid` file do not read it (`lysc wav` does, where it plays through the editor's renderer). A row is a line — a part's name, `chords NAME` (a chord track), `voice PART` (the voice that sings the part), `audio` (the recording beside the file), `score` (the score as a whole, everything but the recording) — and its settings: `volume`, in dB over the written level (`0dB` as written, `-6dB` half, `+6dB` twice and the top, `-60dB` silence), and `pan` (`20L`, `20R`, `C` for the middle). Every mix has a name. A score sounds with the one it names among its items (`score live { mix stage  staff melody  tab bass }`), or changes it in part there, for that score alone (`mix stage { bass volume +6dB }`); a score that names no mix sounds as written. A block with no name is an error (LYS9211). `mix` is not a reserved word: a part may still be named mix.
- `[preview]` **The mixer's faders write the score's mix, and each line has a pan.** A fader reads in dB (`0dB` where 100% was, `+6dB` at the top, silent at the bottom); the knob beside it is the line's `pan`. A double-click puts back `0dB`, or `C`. The **Mix** group heads the mixer with a list: `(Default)` — no mix, the score as written — and the file's mixes, the score's own marked "— this score". Choosing another entry tries it on the score shown, whose text does not change; **Use in This Score** writes `mix NAME` into the score, or for `(Default)` takes the score's `mix` item away. While a mix is heard, a fader or pan writes its number into that mix's block as it is dragged — the number in the text follows the hand, where an editor shows the file — and one Undo takes the whole drag back. While none is heard, the faders and pans are the listener's own: heard at once, written nowhere, and kept until the score or the file is switched. **Save** then writes them as a mix under the first free name (`mix1`, `mix2`…) and writes `mix mix1` into the score shown, so the score sounds with it. While a mix is heard the same button is **Duplicate**: it writes a copy of that mix under its name counted on (`stage` → `stage2`) and tries the copy, leaving the score's text as it is. Neither asks for a name — rename it in the text. An export from the preview sounds as the preview does. Solo, the mutes and the tempo stay the listener's own — they are not saved, and **Reset Listening** puts them back, with the faders and pans moved while no mix is heard, and leaves a mix written in the file alone. A mix that stands in a file read with `using` is changed there: the mixer says so and puts the fader back.
- `[lang]` `[preview]` **A mix keeps which lines sound: `on` and `off`.** A row may say `off` — the line does not sound, its `volume` and `pan` kept — or `on` — it sounds, in every score that sounds with the mix: also a part the score has no staff for, a voice it does not sing, and the instrument of a part it only sings. `mix stage { melody volume -3dB  bass off  guide on }`. A line with neither is as the score has it. The words take no value and belong to a part's, a chord track's and a voice's row (not the recording's or the score's); a part named `on` or `off` cannot be a mix's row. While a score sounds with a mix, the mixer's line buttons are these words: pressing one writes `off` or `on` into the mix, or takes the word away where the line is as the score has it again — several lines at once (Shift+click, As scored) as one Undo. Solo, All and the group's Play stay the listener's own. With no mix heard the buttons are the listener's as before, and **Save** writes them with the faders. The exports and `lysc wav` sound the mix's lines the same way. In the editor the words complete, explain themselves on hover, and the step keys set them: <kbd>Ctrl+Shift+Up</kbd> (or <kbd>PageUp</kbd>) writes `on`, <kbd>Ctrl+Shift+Down</kbd> (or <kbd>PageDown</kbd>) `off` — at either end they stop and say so, never turning round.
- `[editor]` **The step keys change a mix's `volume` and `pan`.** With the caret on a row's level or place — or on the word `volume` or `pan` — <kbd>Ctrl+Shift+Up</kbd> / <kbd>Down</kbd> move a volume by 1 dB and <kbd>Ctrl+Shift+PageUp</kbd> / <kbd>PageDown</kbd> by 6 dB (half or twice the level), stopping at the fader's ends (`-60dB`, silent, and `+6dB`); a pan moves by 1 and by 10 as the mixer's slider does — Up toward the right speaker, Down toward the left, through `C`. The status bar says what changed (`bass volume -3dB -> -2dB`), and the open mixer's fader follows.
- `[preview]` **The mixer follows the text's mixes.** A `mix` block written, renamed or deleted in the text, a score's `mix NAME` added or taken away, a row's `volume` or `pan` typed: the open mixer's list and its faders and pans show it once the typing rests, as the header's length does. It used to show them only when opened again.
- `[preview]` **The mixer keeps its width when Score or Audio is folded.** Folding a group let the panel narrow to its heads, and opening it widened the panel again: the tempo's slider, the Mix list, Play and the groups' faders changed length or place at every fold. The panel is now as wide folded as opened, and everything in the heads stays where it is; only the folded group's lines go.
- `[editor]` **A mix completes, explains itself and is coloured.** Inside a mix's block the list offers the lines the file has — its parts, `chords`, `voice`, `audio`, `score` — after a line its settings, after `volume` levels with what each comes to (`-6dB`: 50% of the written level) and after `pan` places (`C`, `20L`, `20R`…). After `mix` at the top level it offers `NAME { }` and `NAME { … }` — a row for every part at `0dB` — each starting with a free name (`mix1`) to keep or type over; among a score's items, the file's mixes by name. Hovering over a score's `mix` says which mix it sounds with and lists its rows; over a row's word, what the line is and what its level comes to; over a block with no name, that it needs one. The block's words are coloured as a setting block's are, and a part's name in a row only when the file has that part.
- `[preview]` **A part's fader is its volume.** The mixer's fader beside a part scaled the strength its notes were struck with: a part turned down changed its tone too, and 200% stopped where a note was already struck at full strength. It is the part's level now — at -6dB half as loud, at +6dB twice, its reverb with it, and the part sounds as it did, only quieter or louder — in the preview and in the WAV, MP3 and MP4 exported from it. Each part plays on a channel of its own there: in a score of more than fifteen pitched parts no two share one (a quarter tone in one bent the other), two drum parts have a fader each, and the metronome's click keeps its level whatever the drums' fader says. A fader is heard while it is dragged — a part's, a voice's, the score's and the recording's — and letting it go no longer starts the notes again (bringing a part to silence, or back from it, still does). Through a MIDI output a fader still scales the notes' strength, when it is let go.
- `[editor]` **Saving an included file no longer fails now and then.** While the language server read a `using`'d file, a save of that file at the same instant could be refused (a sharing violation). The server now reads includes without holding anyone off them.
- `[engraving]` **A `%` in one voice no longer hides the other voice's notes.** In `voice { c''1 | % | } { c'2 d'2 | e'1 | }` the repeat sign took the staff's whole bar, and the second voice's e' was not drawn (it sounded, and the exports had it). A `%` beside another voice's own music is now drawn written out — the bar again, as notes — as one part's `%` already is on a `condensedStaff`; where every voice writes `%`, the sign stands. A `%` inside a phrase the voice plays is read the same way (`voice { riff } { … }` with `phrase riff { c''1 | % | }`), on a `condensedStaff` too, and the phrase keeps its sign wherever it is played with no other music beside it. And on a `condensedStaff`, a `%` beside a `%2` that is written out is written out with it (its sign stood over the second of the two bars, hiding it).
- `[export]` `[import]` **MusicXML: a `%` on a piano's grand staff is its hand's, and one voice's `%` is not the staff's.** With `%` in the right hand only, `lysc xml` wrote the "repeat the bar before" sign for the whole part — a reader repeated the left hand's bar too, over the notes it really plays, and `lysc import` brought `lh { c1 | d1 | }` back as `c1 | % |`. A `%` in the left hand only was not written as a sign at all. The sign now names its staff, `lysc import` reads the staff a sign names, and in `voice { } { }` the sign is written only where every voice writes it (one voice's `%` used to stand over what the other voice plays).
- `[import]` **`lysc import` reads a measure-repeat sign as `%`.** A MusicXML file's "repeat the bar before" sign — what `lysc xml` writes for `%` and `%2` — came in as the bars written out again, with every mark of the bar (a *rit.*, an accent, a fermata) on each repetition, where the page prints them once. It is `%` now, or `%N` over N bars, whatever another program left behind the sign. The bars are still written out where a mark cannot say it: in a part of several voices, across a section's edge, on a bar that opens with a key, time or clef change, or over a pickup.
- `[export]` **MusicXML places a dynamic that ends a hairpin from the section before on the hairpin's side.** A hairpin written `.up` (or `.down`) that runs into the next section is ended there by a level the page draws on the same side; the MusicXML said the staff's own side for it, and `lysc import` read the file back with a `.down` nobody wrote. A part's line of dynamics now runs through its sections in the file as it does on the page.
- `[export]` **MusicXML keeps a key change written inside a bar where it is.** `c'2 key d major fis'2 |` wrote the new key at the next bar's head, a bar late — and not at all in a piece's last bar, or from the second voice of a `voice { } { }`. It stands in the bar at its beat now, as the page draws it; on a grand staff a key only one hand writes names that hand's staff. A key or time written right after an instrument change at a bar's head was lost the same way in a last bar, and is written. `lysc import` reads a key inside a bar back before its note (it read it at the bar's head, over the notes before it).
- `[export]` **The LilyPond file ends a hairpin that another voice ends.** On a staff of two voices, a hairpin with nothing after it in its own voice ends at the other voice's next dynamic or hairpin, and the page draws it so; the `.ly` wrote no end, and LilyPond said "unterminated crescendo" and drew none. It writes `\!` now, on the hairpin's own voice's note at that moment (`\after` the time into a note that sounds through it).
- `[engraving]` **A grace note's fret number stands under its small note.** Where a tab staff stands below a staff, the small number of a grace note was drawn half a head left of the grace note above it; it is centred under it now, as a full number is under a full note. On a tab staff alone the grace number stands that much further from the note before it, and a slur, a bend or a letter on it follows.
- `[recording]` **On a Mac, an m4a recording plays beside its chart.** An m4a, mp4 or aac — what the iPhone's Voice Memos and Apple Music write — is decoded by macOS's own AudioToolbox, so the preview plays it with the score as it does on Windows, where it used to say "read on Windows only". A wma is still read on Windows alone, and "Convert Recording to Lily# (.lys)…" is no longer offered for a wma on a Mac, where Orecchiante does not read one. Not yet tried on a real Mac.
- `[singing]` **A Japanese voice sings `Ah`, `Oh~yeah`, `la` and `baby`, and rests on a syllable it cannot sing.** A word in Latin letters with no reading that a Japanese song often sings is sung as kana (`Ah` as あぁ), said once; a reading you write (`Ah[あー]`) still wins. Any other syllable it cannot sing — a word not in that list, a kanji with no reading — is an error in the Problems panel at the syllable (LYS4087), and the voice rests on that note and sings the rest, where one such syllable used to leave the whole part to its instrument.
- `[editor]` **`paper big { size a5 }` keeps its 5.** In a named `paper`, `layout` or `fonts` block — and where a score changes part of one (`score { paper big { size a5 } … }`) — smart typing took a letter and the digit after it for a note and its duration, as it once did in every such block. A named block is typed as pressed now, as an unnamed one is.
- `[editor]` **A scale step over a whole selected line keeps every note's octave, at once.** In relative octaves, <kbd>Ctrl+Shift+Down</kbd> on `c' d e f | e d c r | …` selected took seconds and came back with thousands of `'`. Every note now steps to the scale tone below where it was — `b c d e | d c b r | …` — in a few milliseconds.

## 0.18.0

- `[preview]` **An edit is heard while it plays.** Change the score during playback and it plays on from where it is with the change — the whole score, A to B, or round and round with Repeat (which waited for its next round). Rewriting a `midiInstrument` (or an instrument) does not even restart: the ringing notes ring on and the part takes its new sound at once. An edit that changes nothing heard, a comment, leaves the playback alone.
- `[preview]` **Reset All** in the mixer, where *Faders 100%* was, puts the whole panel back as it starts: the tempo at 100%, no Metronome or Count-in, the parts as scored, no solo, every fader at 100%, the recording off, its parts on and its octave as recorded — and the mixer button no longer looks pressed.
- `[preview]` **The transport buttons are drawn as icons.** Rewind, Play, Stop and the first and last page stand as tall as Pause and Repeat, centred in the header, rather than as smaller text glyphs below the middle; the mixer button's three faders stand further apart, so they stay apart at a small size.
- **The bundled lysc says where a sung word goes on.** In `lysc timeline`'s `sung`, a syllable with a hyphen after it (`Lit- tle`) is marked, so Shosa can write the words whole.
- `[editor]` **Find More Sound Fonts…** at the foot of *Lily#: Choose Sound Font…* opens a guide on the Lily# site: free fonts to download, from near the default to clearly different (GeneralUser GS, Timbres of Heaven…), with their sizes and licences, and how to set one up.
- `[preview]` **A sound font set while a preview is open is the one it plays, and the score and its voices stay.** Setting `lilysharp.playback.soundFont` (MuseScore 4's *MS Basic.sf3*, say) left an open preview on "Loading preview…", or silent, and its sung voices gone until the preview was closed: the page, reloaded for the new font, was not drawn again, was sent no voices, and loaded the font it had before instead, which it was no longer allowed to read.
- `[preview]` **Play works again when the preview's audio stops answering.** A preview whose audio stayed asleep played nothing while the notes lit, and only reopening the preview cured it; Play now starts the audio afresh, and says so while it is blocked.
- `[editor]` **`key none`, `time none` and `key custom` are coloured as keywords**, as `key c major` is.
- `[preview]` **The mixer lists the file's parts in one order, as the Recording group lists a recording's.** Whichever score is shown, every part stands in the same place, its fader beside it: what is sung first (its voice just under it), then guitars, keyboards, the other parts (chords rows first), bass, drums — the order of a separated recording's vocals, guitar, piano, other, bass, drums. Within each, the order the `.lys` first names them. It follows the text as you type. The staves of a score keep the order you wrote.
- `[engraving]` **A dead note's head on a tab staff stands where it should after a score in another music font.** Once a score in a SMuFL font (Bravura, Leland…) had been engraved, the cross heads of dead notes on tab staves in every later score were centred by that font's head width, slightly off, until the editor was restarted.
- `[preview]` **A bar played by a phrase's name is lit when the caret is on that name, and only then.** A bar written as the name of a phrase (`beatA |`, `riff |`) stayed lit in the preview wherever the caret was below the phrase: a drum part of such bars stayed lit as you moved through the file. A click on the bar goes to the name; a click on a note still goes into the phrase.

- `[editor]` **`steps` in a drum part's completion list** writes a drum chart as steps — a row a drum, a character a step (`hh "x.x. x.x. x.x. x.x."`), and an unreadable step is underlined where it stands, with its row, bar and beat named. Ctrl+. on a drum chart rewrites it either way: **Convert to Drum Steps** writes a `drums { }` chart (phrase lines too) as steps — a row a drum, each beat as fine as its hits need, the beat the meter's — keeping every hit's drum, time and strength; **Convert to Drum Lines** writes steps back as the notes they stand for.

- `[scan]` **A score read from a scan is checked against it when you save, by default**: `lilysharp.scans.verifyOnSave` is on, where it was off and nothing else ran the check, so the marks of bars already corrected stayed until the setting was found. Only a save you make (Ctrl+S, the menu, Save All) checks — not an auto save (`files.autoSave`), which would start a check of seconds at every pause in the typing. A score with no scan beside it, or no reader with `verify`, is never checked.

- `[settings]` **The settings stand under their headings, each label plain**: the Settings editor showed every one as "Lilysharp › Playback: Midi Output" and the like, a label it makes from the key. Now each heading — Preview, Playback, Export, Editing, AI, Recordings, Scans, Music Fonts — holds labels that read alike (Sound Font, MIDI Output, Audition, Typing Aids, Fetch Lyrics, Folders…). Nine settings have new names, and a value set under an old one is to be set again: `lilysharp.preview.openWithScore` (was `preview.openOnOpen`), `lilysharp.playback.audition` (was `audition.enabled`), `lilysharp.playback.MIDIOutput` (was `playback.midiOutput`), `lilysharp.playback.prepareSinging` (was `playback.singerPrepare`), `lilysharp.editing.typingAids` (was `typingAids.enabled`), `lilysharp.editing.flatSpelling` (was `completion.flatSpelling`), `lilysharp.scans.verifyOnSave` (was `omr.verifyOnSave`), `lilysharp.fonts.folders` (was `fontPaths`), and `lilysharp.export.videoEncoder` (was `export.ffmpegPath`, shown as "Ffmpeg Path"; its description names ffmpeg). `lilysharp.playback.soundFont` is unchanged: Shosa and Hanamichi play their songs with it too. The settings written in settings.json by hand only take the same form: `lilysharp.developer.languageServer` (was `serverPath`) and `lilysharp.editing.stretchChordShapes` (was `chordShapes.includeStretch`). **`lilysharp.playback.singer` is gone**: it ran a `cantoria` program here, past the Cantoria extension and its settings (a voice set there went missing), and doubled Cantoria's own `cantoria.program`, which runs a developer's build with them.

- `[recording]` **Convert Recording to Lily# (.lys)… can fetch the song's words.** With Orecchiante 0.18.0 or later, a recording with no words beside it (`<name>.lrc`) first asks whether to fetch them from LRCLIB (lrclib.net). Only the song's title, artist and length are sent, and only when you choose to. The words found are named before the chart is written, with **Choose Another…** for a cover or a live take. When nothing is found, the songs LRCLIB has are listed to choose from — each with its album and its length against the recording's — and **Search with Other Words…** looks again by any words of the title, artist or album, as often as you like. You can also choose a file of your own (`.lrc`, or a `.txt` with one line per line), or convert without words. The chart then has the words under the sung line (Japanese and English words for now). **Never Ask**, or the setting `lilysharp.recordings.fetchLyrics`, stops the question.

- `[preview]` **Following the music turns the page.** When the notes playing come to the first line of a page, the top of that page goes to the top of the preview — where the page buttons put it, its heading and all — and the view stays there while it plays, even through an edit.

- `[preview]` **A phrase used in many bars lights the copy in the bar that plays.** The follow-along picked a phrase's copy by counting its copies across the page, and a note drawn in two pieces far apart (a drum note whose dot the other voices push away) counted twice: a later bar's notes lit an earlier bar's, and the view jumped there and back. It now picks the copy in the note's own measure.

- `[preview]` **Following the music no longer shakes the view up and down.** When a line fits the view, the preview now moves by the whole line (with its chord names, words and the notes high over or low under the staves) rather than by the notes sounding: a voice that leaps from note to note, over bass and drums, used to move it up and down at every note.

- `[editor]` **Arrange an Accompaniment… writes a score's own band from its chords.** Right-click a `.lys` — one read from a recording, say — and name the instruments and the style, or leave it to a band (piano, bass, drums). Copilot's chat writes the parts into the same file, keeping the parts it has, and shows them beside the score to play and accept. Accepted, the recording under the score goes **silent**: its bars still time the score and the voices, but it is not heard, nor in the exports and stems. The mixer's Recording button says *(silent)* and turns it on again; the export's message says when it was left out. The recording's file keeps this as `"silent": true`.

- `[editor]` **From a song to a dance: the steps, and the next one said.** **Lily#: From a Song to a Dance (Steps)** opens a walkthrough of four steps — write a song (Compose with AI…, or Write a Song over These Chords…), have a voice sing it, put a dance on it with Shosa's *Add a Dance…*, and export the dance as a video — each with its buttons; Shosa is offered where it is not installed. When you accept a chat's change that gives a score its first `singer` line, Lily# says that the next step is a dance, with *Add a Dance…* (or *Install Shosa*) and *Show the Steps*. Write a Song over These Chords… run with no score open now asks for one.

- `[editor]` **Write a Song over These Chords… adds a sung part to a score.** Right-click a `.lys` that has chords and no voice — one read from a recording, say — and say what song you want, or leave it to the AI. Copilot's chat writes a melody, its words and the line that sings them into the same file, over the music that is there, and shows the change beside the score to play and accept. The recording keeps playing under the song. The chat's `lilysharp_writePart` tool can now write a new part's words with its notes, place a part first (a voice above the band), and add the `singer` line that sings it.

- `[editor]` **One Lily# entry in File > New File…: *Lily# Score (.lys)…*.** It asks where the piece starts: **Start fresh** — *Blank* (chosen already, so Enter alone opens the template; its ⚙ edits the template) or *Compose with AI…* (Copilot's chat) — or **From music you have** — a recording (MP3, WAV, …), a scan (PDF, image), or MusicXML, MIDI or ABC. It replaces the three entries *Lily# Score (.lys)*, *Lily# Score, Composed with Copilot…* and *Lily# Score from File…*. In the palette, *Compose with Copilot…* is now **Compose with AI…**, as Lily#'s other AI commands are named; it still composes in Copilot's chat, with the model picked there.

- `[engraving]` **A short octave line continued onto a new system stays off the clef.** A continued line repeats its sign in parentheses, "(8va)"; when the piece on the new system is too short for that, it now prints the plain "8va" just after the clef, as LilyPond does — the wider "(8va)" was pushed left over the clef and the whole line stood a staff space higher. The space between staves is now kept for a continued line as it is drawn.

- `[engraving]` **An octave line ends where LilyPond ends it.** A `@!8va` (or 8vb, 15ma…) written on a bar of whole-bar rest (`R1`, `R1*2`) now hooks just after the last note before the rest, as LilyPond does — it ran into the rest's bar, and over `R1*2` rose above the bar count; a rest alone on the next line gets no piece. A line broken across systems runs to the end of the first one (it stopped short of the last bar line) and starts the next one just after the clef (it began over the clef). The stems of grace and cue notes begin at their own small heads' point, as the plain notes' now do.

- `[engraving]` **A stem begins where LilyPond begins it, inside the head.** A plain head's stem started 0.15 of a staff space from the head's centre (a black head) or at the centre itself (a half head); it now starts at the font's own point, 0.1862 and 0.259, as LilyPond's does — so every beamed stem is the length LilyPond draws, no longer 0.03 longer. A SMuFL font's heads use its own stem anchors.

- `[engraving]` **A trill line stopping just before a repeat sign in the middle of a line reaches the sign.** It ended 0.19 of a staff space short of the `.|:` (the plain bar line that is not drawn there), and so sometimes drew one wave fewer than LilyPond.

- `[review]` **The review reads a big band, a blues and a modulation better** (the chat's review and `lysc review`). Parts that strike with a higher part — a section's second alto, the trombones under their lead — play the harmony and are no longer each called "the melody" or held to a melody's rhythm (their wrong notes are still told). In a piece that swings, the blues scale's fourth (B♭ over F7 in F) is no wrong note. A piece whose written key changes is heard stretch by stretch: "D major → E major" where the notes of both keys summed were "A major". A section in `key none` is heard in no key, and a piece that begins or ends in one is no longer told it ends off its tonic.

- `[singing]` **A singer sings the jazz bends and a glissando** (a trial, Cantoria's request 2; DiffSinger voices only — NEUTRINO and VOICEVOX sing flat). `@scoop` rises two semitones into the note and `@plop` falls into it; `@fall` drops four semitones at its end and `@doit` rises as far; `@glissando` or `@slide` goes on to the next sung note's pitch over the note's second half. An instrument still plays the note plain.

- `[lang]` **Phonemes on a syllable, for a word a voice reads wrong** (Cantoria's request 1). Write the voice's own symbols last on the syllable, separated by dots: `병[/pp.y.eo.NG/]` prints 병, and a DiffSinger voice sings pp y eo NG — the doubled consonant of 발병 its rules miss, an English stress, a Chinese word its tables do not know. After a reading too: `漢[かん][/k.a.N/]` (NEUTRINO and VOICEVOX read かん). The symbols are the voice's own; a singer that lacks one says which. The page and the exported files print the word.

- `[engraving]` **A bar that opens with a note moved to the other staff is spaced as LilyPond spaces it.** When the first note of a bar is moved up (or down) with `@cross`, that voice no longer has a say in the room before the bar line — the other voices' distance stands alone, as in LilyPond — and a staff whose notes in the bar are all moved away counts as silent there. A grand staff with such a bar opens it up to 0.3 of a staff space differently.

- `[engraving]` **A repeat sign in the middle of a line stands where a plain bar line would.** The plain bar line ending the bar before a `|:` was never drawn — the boundary is the one `.|:` — but its room (0.19 of a staff space) was still kept, so the `.|:` and the bar after it stood that much too far right. They now stand where LilyPond puts them; a line ending just before a `|:` keeps its closing bar line as before.

- `[engraving]` **A line that opens with a repeat sign opens a little closer beside a silent staff, too.** The narrower bar beside a staff with no note and no rest in it now holds at the start of a line as well, where a `|:` opens the line and a down stem follows it: 0.095 with one silent staff of two, as in LilyPond.

- **The chat's check of a new piece no longer calls an accompaniment's chord tone a slip, a short piece asked for too short, or a band's guitar staff the chords row again.**
- **The chat's review no longer calls a Picardy third or a last chorus lifted a step a mistake**, and speaks to the reader it is asked for.
- **The chat can write some bars of a section that holds a two-voice passage.**
- **The preview plays rit., rall., accel. and fermatas**: the tempo slows or quickens over the line, and a fermata holds every part.
- **`chords harmony silent` in a score prints a chords row without sounding it**; completion offers `silent` after the row.
- **A piece composed in the chat no longer opens a part in a key of eight flats** (a clarinet in A over D♭ major reads E major), and the chat is told its parts were respelled for their players.
- **The chat's chord reading names a chord tied over the bar line by the bar it sounds in.**
- **`instrument piccolo` in the music changes the player's instrument.** The preview plays the new sound and pitch from there and prints the name over the change; completion offers the presets after `instrument`.
- **`pass 2 { … }` plays music on some times through a repeat only.** The notes rest on the other passes and print once under "2nd time only"; completion offers `pass`, and hovering it says which passes it sounds on.
- **An ending may follow a two-voice passage that closes its bar** (`voice { … | } { … | } [1. …`), without an extra `|`.
- **A cadenza (`time none` in a section's header) exports to LilyPond in time.** Every bar after it used to be a beat off in LilyPond's engraving.
- **The chords of a section the form leaves out are no longer printed over the first bars.** An excerpt score (`form practice`) shows its own sections' chords alone.
- **An 8va or 15ma in a cadenza (`time none`) covers its whole run.** It ended after the first beat, the rest drawn on many ledger lines.
- **A trill's written-out termination (`afterGrace`) is drawn after `@trill(flat)`.** Any `@name(…)` mark on the main note made the run disappear from the preview.
- **A fermata within the piece no longer rings over the next bar.** Its note sounded on into the next harmony; it now stops where the music goes on, and a closing fermata still rings longer.
- **A transposed part no longer reads a key of eight sharps or flats.** A clarinet in A over D♭ major showed F♭ major (eight flats); it now shows E major, its notes spelled in it.
- **A part in another key keeps its key signature in an exported .mid.** `part a { key d major }` in a piece in C was read back in C by other programs; the part's track now says D.
- **`key none`, `time none` and `key custom` are coloured as one keyword.** The word after `key` or `time` was left plain, though `major` and `minor` are coloured.
- **A script written before a full-bar rest no longer sounds on the next note.** `<>@accent R1 | d''1` played the d'' accented, though the accent is drawn over the rest.
- **A tuplet bracket no longer runs through a note moved with `@cross`.** It reaches the moved note on the other staff, as LilyPond draws it.
- **`paper { raggedRight }` fills the lines before the last one.** Seven bars of which five fit on a line were set 3+4; they are now set 5+2, as LilyPond sets them.
- **A rest moved with `@cross` inside a beam across the staves clears the other staff's notes.** `c8[ r8@cross g'8@cross c8]` in the left hand always put the rest under the beam; above the right hand's held `e''` it now stands over the staff, as in LilyPond.
- **A rest left behind by grace notes moved with `@cross` takes room.** Text written above it no longer prints through it.
- **A tuplet bracket stays on its own staff over a rest moved with `@cross`.** The moved rest no longer pushes the bracket away from its notes.
- **A slur over grace notes moved with `@cross` no longer sags.** The grace notes on the other staff pulled the slur under them deeper than LilyPond draws it.
- **A rest moved with `@cross` inside a `[ ]` beam stays where it belongs.** The beam on the left hand's staff no longer lifts the moved rest on the right hand's staff.
- **A dynamic or text on a note moved with `@cross` follows the note.** `g4@cross@p` in the left hand prints the p under the right hand's staff, by the note, instead of under the left hand's.
- **A script on a rest centres on the rest and clears it.** A fermata on a rest stood a little right of it, and under a rest the other voice pushed down it could print across the rest.
- **A rest with `@cross` moves to the other staff.** `r4@cross` in the left hand is drawn on the right hand's staff, as a note with `@cross` is, clear of that staff's notes; the preview used to leave it where it was.
- **A rest beside a chord held from an earlier beat no longer moves too far.** Where a voice holds a chord whose stem points the rest's way, the rest went past the whole chord; LilyPond clears only the head at the stem's root. Grace rests after such a chord and rests beside a chord moved with `@cross` went too far the same way.
- **A rest no longer stands half a space too close to the other voice's note.** When a rest was moved off another voice's notes, it could stop one step short of where LilyPond puts it (over `c'''`, or over `a'`), and an 8va bracket or trill over it with it.
- **A grace's dynamic, and a script on one note of a chord, now sound.** `grace { e''16@f }` was drawn and not played, and the accent of `<e''@accent g''>4` was drawn over the chord and not heard. The MusicXML export writes that accent on its note.
- **The preview no longer keeps what an edit changed.** Deleting a `~` before a bar line could leave the next bar's natural on the preview, a click on a bar not written yet could type into the place it had before an edit above it, and a note typed among a section's phrase references could come out in the wrong octave — until the next edit elsewhere.
- **Typing previews as quickly as changing a note.** A space, a `~`, an accidental, a dynamic or a script, a note added or removed, or a bar rewritten to text of another length used to make the preview read the rest of the score again on that keystroke.
- **Join Bars in Pairs.** Select the bars of a chords row read at half the bar's length and the lightbulb joins them two by two (`C | D |` → `C D`, and `C | C |` → `C`), the chords keeping their place in time and the tempo halved where everything it reaches is joined. The recording's bars in `<name>.orecchiante.json` are joined in the same edit, so the recording still plays with the chart bar for bar.
- **The bundled lysc says what is sung, syllable by syllable.** `lysc timeline` has a new field `sung`: each voice's part, singer and syllables with their beats, as the preview sings them — what Shosa moves a dancer's mouth to.
- **A `break` inside a tuplet that opens a bar no longer breaks the line before that bar.** The line breaks at the end of the bar instead, and the Problems panel says why (LYS1037).
- **A chart with a line break inside a bar previews as quickly as any other.** Each keystroke used to collect the whole score twice from the top.

## 0.17.1

- **An export with a recording part soloed has the recording.** With the score on and the recording's vocals soloed (its button out), the preview played the vocals but the WAV, MP3 or MP4 left the recording out; the exports now take the recording as Play does. (0.17.0 reached the Marketplace for Windows x64 only; what is new in 0.17 is below.)

## 0.17.0

- **A singer line that sings nothing says how to fix it.** `singer on melody` over named lyrics the part does not name now says to write `lyrics words` in the part's header or `sings words` on the line (LYS4042).
- **Other extensions can play a score's sound one part at a time.** The extension's exports carry `renderStems` — a score's parts (each through the preview's sound font), its sung voices and the recording beside it (with its parts), each a file with the second it starts on, on the recording's seconds when there is one — `onDidChangeStems`, told when the score's sound may have changed, and `writeAudio`, which writes a mix made of them as an MP3 or a WAV. Shosa mixes a song with them as it dances. The stems come in the order the score stacks its rows, each voice after its part.
- **The recording is no longer stretched to the chart's tempo.** With the recording sounding with the score, it plays at the practice tempo alone — at 100 % untouched — and the score's notes follow it bar by bar; a tempo written anew no longer moves the recording. An export at 100 % with no count-in is on the recording's own seconds: it was 0.07 % long (a five-minute song 0.2 s) and began 34 ms late.
- **MP3 exports start on time.** The file now carries the encoder's delay (a LAME tag), so players that read it — ffmpeg, browsers, most players — give back the sound from its first sample; every MP3 export began 25 ms late.
- **The singing voice follows the recording.** Sung with the recording, a voice is sung on the recording's seconds, each bar as the band played it, in the preview and the exports; it was sung at the written tempo and drifted (1.5 s by bar 39 in one song). Turning the recording on or off sings the voice again.
- **Stem tremolos are played stroke by stroke.** `<c e g>2.:8` plays six eighths in the preview and the exports instead of one held chord; `@portato` on it draws the arc over one dot a stroke and plays each stroke portato.
- **Bar fixes shows the errors and the warnings.** Each row of the panel beside the scan now shows the compiler's errors (red, ✖) and warnings (⚠) on the bar its Draft holds — your edit, the AI's bar, or the bar as it stands, as the Problems panel has them — so an `@stuck` typed for `@struck` is said there instead of silently ignored, and an error no longer hides in the row's plain text. Warnings fail no check.
- **An arpeggio leaves out an `@struck` member.** `<gis cis' gis'@struck>2.@arpeggio` draws the wavy line beside the held notes only, not the small head.
- **Other extensions can read songs through the bundled lysc.** The extension's exports carry `lyscPath`, the lysc beside its server, which now prints a song's sections, tempos and notes as played (`lysc timeline`, `lysc notes`) — what Shosa dances to.
- **Dettato is now Orecchiante.** The recording reader was renamed (another project published under its old name): Lily# looks for the `yotsuda.orecchiante` extension, 0.11.0 or newer, reads and writes the file beside a chart as `<stem>.orecchiante.json`, and names a converted chart `song (Orecchiante).lys`. A `.dettato.json` is no longer read — convert the recording again. For a reader named by hand, the variable is `LILYSHARP_ORECCHIANTE_PATH`.
- **A hairpin with no end is flagged.** A `@cresc` that no level, hairpin or `@!cresc` follows is drawn to the next bar line as before, and the Problems panel now says where to write its end.
- **Roman degrees follow the file's key.** A `chords … as roman` row no longer reads a part's own header key.

- **A combined staff follows LilyPond's part combiner with hairpins.** Two parts whose hairpins differ on the same notes are drawn as two voices, each with its own wedge, instead of "a2" with one; where the parts are apart, the upper part's dynamics stand above the staff.

- **`q` keeps an `@struck` member.** `<c' e' g'@struck>2 q2` draws the small head on the q too and strikes it again in the preview; the step keys' line now says what `@struck` and `@dead` ask of the player.

- **Two new warnings.** A script on an empty chord before a spacer (`c''2 <>@accent s4`) marks no note there and goes on to the next one (LYS4085); a tie that reaches an `@struck` member is drawn but does not sound (LYS4086).

- **Fixed: on a `combinedStaff` a hairpin stood on the wrong notes, or was drawn twice.** A hairpin, a `@rit … @!rit` line, an ottava bracket and a pedal of a part stand on the notes they are written on wherever the two parts are merged — in a "Solo II" bar, after a mid-bar entrance — and a hairpin both parts write in a unison is drawn once. An end written on a rest under the other part's solo stops the line on that beat.

- **Fixed: a drum chart drew a hairpin beside its levels, or twice.** Where both lines of a `drums { … }` chart write `@p … @f` and a `@cresc` between them, the wedge stands between the one printed *p* and *f* now, and the same hairpin written in both lines is drawn once.

- **Fixed: a slash or a repeated value inside a tuplet lost its figures and its `@cross`.** `tuplet 3/2 { /4@figuredBass(6) / / }` and `tuplet 3/2 { 4@cross 4 4 }` draw the figure and move the note to the other staff now, as they do outside a tuplet.

- **Fixed: a drum did not play its hairpins.** `sn4@p@cresc sn sn sn@f` struck three hits at *p* and jumped to *f*; a drum part swells and fades now as every part does, in the preview and in every export that sounds.

- **Fixed: a chord repetition `q` played none of its own marks.** `<c' e'>4@p q q@f q` sounded all four chords at *p*, and `q@accent` / `q@staccato` did nothing to the sound. A `q` plays its dynamic and its scripts now as the chord written out does.

- **A chord member struck and let go: `@struck`.** `<c e g@struck>2` draws the g as a small black head on the chord's stem — the note struck with the chord and let go while the rest is held, as old piano prints write it. It sounds a quarter at most, and in a tremolo at the first stroke only (`repeat tremolo 24 { <gis cis' gis'@struck>64 gis'64 }`). The `@` completion offers it; written where no chord is held under it, it is an error (LYS4084).

- **Fixed: an ottava bracket closed at a bar line ran on to the bar line.** `f'' <>@!8va | g'1`, or an `@8vb` starting the next bar, hooked at the bar's end instead of just after the last note under the bracket, as `f''@!8va` does and LilyPond draws it.

- **Fixed: a pedal bracket, a text spanner or an ottava ended on an empty chord at the very end of a piece was not drawn.** `fis4.@sustain b4. <>@!sustain |` as the last bar (or `repeat tremolo 12 { … }@!sustain` there) drew no pedal bracket at all, and `c4@rit d e f <>@!rit |` drew neither the word nor its line. The line is drawn to the closing bar line now.

- **A dynamic, a text and a fermata on an empty chord after the last note are printed.** `c1@decresc <>@pp |` prints its *pp*, `<>@text("fine")` its word, and `<>@fermata` stands over the closing bar line, centred on it (a repeat's `:|.` too).

- **Fixed: `<>@!8va` and `<>@!trillSpan` reached one note too far.** The end is where the empty chord stands; a trill ended that way at a piece's end was not drawn at all.

- **Fixed: in a drum chart, a hairpin beside a tuplet took the wrong end.** A dynamic or a hairpin on the second or third hit of a tuplet in a `drums { … }` chart was timed at the tuplet's first hit, so a crescendo in the other line could run past the `f` that ends it. The chart is drawn as the same lines written in `voice { } { }` are.

- **Fixed: MusicXML export left out everything written on a single drum note.** A dynamic, a hairpin, an accent, a fermata or a text on a drum note (`sn4@f sn@cresc sn sn@!cresc`) was not in the exported file; only drum chords and rests carried theirs. They are written now as a pitched note's are.

- **Fixed: a pedal mark inside a tremolo was played at every repetition.** `repeat tremolo 8 { e32@sustain g }` changed the pedal seven times after pressing it. It is one change now, where the mark's note head stands: at the tremolo's start for the first note, at its half for the second.

- **An ending mark on a block's closing brace: `repeat tremolo 12 { … }@!sustain`.** The pedal lifts when the tremolo is over; `tuplet 3/2 { d8 e f }@!cresc` ends the crescendo where the tuplet ends. Typing `@!` against a `}` offers the spans that are open, the one to close first. Any other mark there (`}@f`) is an error that says to write it on an empty chord after the block: `} <>@f`.

- **`layout { tremoloBeams joined }`** draws a two-note tremolo as an old print does, its beams reaching both stems. The default, `gapped`, keeps them off the stems as before. The key is in the `layout` list, its two words are offered after it, and both are coloured.

- **Fixed: a whole-note tremolo's beams ran into the accidentals of its second chord** when that chord had two or more accidentals side by side.

- **A beat repeat: a figure shorter than a bar, repeated inside the bar.** Write the figure in braces, then one `%` a repetition: `c4 { d8 e } % %` is one bar of 4/4, the figure three times. The preview draws a beat slash for each `%` (one slash for eighths, two for sixteenths, the double slash with dots for a figure of mixed values) and plays the figure again. Braces with no `%` after them are an error (LYS1074). Hovering a figure's `%` says how many times the figure is heard.

- **Fixed: the practice panel kept another chart's recording.** Going from a chart with a recording to one with none, the score changed and the panel's Recording group stayed — the first chart's recording, its parts and its Octave, which Play would then have sounded under the wrong score. The second chart's "no recording" reached the page before the first chart's recording, still being read from disk. The chart shown last now decides.

- **Have Lily# sing a score: the steps are in the editor.** **Lily#: Set Up a Singing Voice**, and the first button of every message that says no voice can sing, opened a page of the website. They now open a walkthrough inside VS Code: install the Cantoria extension, set up one engine (the steps for DiffSinger, NEUTRINO and VOICEVOX beside buttons that choose each one's folder), check that a voice is ready, and open a first song to play. Each step is checked off as it is done. What it links is only an address that does not move: each engine's own site by its domain, a project by its repository. The new **Lily#: Open a First Song to Sing** opens that song by itself.
- **The steps say Upgrade when Cantoria is not the newest.** With Cantoria installed, the first step of *Have Lily# sing a score* was checked off whatever its version. Opening the steps now asks the gallery this VS Code installs from for Cantoria's newest version (only the extension's name is sent, and only when Cantoria is installed), and while the one installed is older the first step is *Upgrade the Cantoria extension*, its button *Upgrade Cantoria*. The new version sings once the extensions are restarted, which the message after the upgrade offers. Offline, or with a gallery that does not list Cantoria, the step is as before.
- **Each first song has a boxed note, and its words are sung as they are said.** Under the title of every first song stands a note in the song's own language: something about the song, how its words are written, and two things to try. The words that are not sung as written carry their reading: は[わ] in ふるさと, 长[chang] and 地[di] in 送别, 넘[너] 어[머], 님[니] 은[믄] and 십[심] 리[니] in 아리랑.
- **The first song is one your voices sing, and one you know.** *Open a First Song* opened the same Japanese song whatever was installed, so a voice that sings no Japanese played it on the instrument. It now asks Cantoria what the installed voices sing and opens a song in the editor's own language where a voice sings it, else in Japanese, English, Chinese or Korean, whichever one does: ふるさと, *Twinkle, Twinkle, Little Star*, 送别 or 아리랑, each under its title and sung to the end of its first verse, all in the public domain. With no voice installed yet it is the Japanese one.
- **A short first song where there is no GPU.** The whole song is half a minute, which a voice on a processor takes minutes to sing. *Open a First Song* now opens the whole song on a computer with an NVIDIA GPU and the song's opening alone elsewhere, and the step links both: *the whole song* and *the short one* (also **Lily#: Open a First Song to Sing (the Whole Song)** and **(the Short One)** in the command palette). The Japanese song carries a boxed note about the song and two things to try.

- **Fixed: a voice sung on a computer with no GPU was given up after two minutes.** With no NVIDIA GPU, NEUTRINO sings on the processor — on a laptop with Intel graphics a 36-second part took two to four minutes — and every such voice was given up after 120 seconds ("the engine gave no answer in 120 s"), its part played on its instrument. A voice is now given up only when the engine has said nothing for two minutes and what is left to sing at the pace it was last timed, three times over (a processor's pace until it is timed); the clock starts again whenever the engine is heard of, so a voice waiting behind another is not given up on. A voice given up is let go of, so the engine does not go on singing it. With the matching Cantoria, an edit mid-song lets go of the older text at once instead of after it is sung. Where there is no GPU, NEUTRINO's package with the tuning tool sings faster, and `lilysharp.playback.singerPrepare` set to `onPlay` sings only when ▶ is pressed.

- **A singer line names one voice.** `singer "neutrino/MERROW+diffsinger/TIGER" on lead` reached Cantoria as it stood and was sung by both voices; Cantoria no longer joins voices by `+`, and the line is now an error that says what to write: a `singer` line for each voice.

- **The scan and recording pickers offer each kind.** *Convert Image/PDF to Lily# (.lys)…*, *Convert Recording to Lily# (.lys)…*, *Attach Recording…* and *Locate Recording…* open their file picker with every kind first and then each alone — PNG, JPEG, BMP, TIFF, PDF; WAV, MP3, M4A, MP4, AAC, FLAC, WMA for Dettato (what it says it reads); WAV, MP3, FLAC, OGG and, on Windows, M4A, MP4, AAC, WMA for a recording beside a chart — as *Import MusicXML, MIDI or ABC…* does.

- **Import ABC notation.** *Import MusicXML, MIDI or ABC…* (the command was *Import MusicXML or MIDI…*) reads an `.abc` file too — from the file picker, or a right-click on an `.abc` in the Explorer. A tune comes back with its title, meter, key (modes too), tempo, repeats and endings, chord names, ties, slurs, triplets, grace notes, decorations and dynamics, words (`w:`, verse by verse) and voices (`V:`, a staff each). A file of several tunes becomes a `.lys` per tune in a folder named after it (`reels.abc` → `reels/001-speed-the-plough.lys`, …); the first tune opens, and the message offers Reveal Folder. What it leaves out — the order of the parts (`P:`), words after the tune (`W:`), macros, voice overlays (`&`) — is listed in the warning.

- **A score from another file, from File > New File….** *Lily# Score from File (MusicXML, MIDI, ABC, Scan, Recording)…* joins *Lily# Score (.lys)* and *Lily# Score, Composed with Copilot…* in File > New File… and the Welcome page's *New File…*, so a score can be started with no `.lys` open. It asks what to make the score from — MusicXML, MIDI or ABC, an image or PDF, or a recording — and runs the same command as the palette's *Import MusicXML, MIDI or ABC…*, *Convert Image/PDF to Lily# (.lys)…* or *Convert Recording to Lily# (.lys)…*. The image/PDF command now reads *(Preview)*, like the recording one, instead of *(Beta)*.

- **A syllable for every note: `sings "la"`.** A string where a singer line or a score's lyrics row names its words is a syllable put on every note: `singer female on sop sings "la"` sings the part on la, and `lyrics "la" on sop` prints it under each note. Any syllable can be written — `"ラ"`, `"ル"`, `"ah"`, `"doo"` — in the script the voice sings, with no `lyrics { }` block. The lists after `sings` and after a row's `lyrics` offer the usual ones in the file's language.

- **A DiffSinger voice with no vocoder says so, with the way to one.** A DiffSinger voice that brings no vocoder of its own (no `dsvocoder` folder) cannot sing until a vocoder folder is chosen in Cantoria. Taking such a voice from the `singer` list was silent — its sample was not heard, and only the output channel said why — and a score that named one played the part's instrument with a note that pointed at the install page. Both now say that the voice has no vocoder, with two buttons: How to Install a Voice (the DiffSinger steps) and Choose Vocoder Folder….

- **Fixed: an ottava bracket over two voices ended short of the last note.** Where the lower voice stands a second under the upper — its heads set a head's width aside — `voice { c''2 d''2 } { b'2@8vb c''2@!8vb }` ended the bracket over the upper voice's note, 1.4 short of the lower voice's last head. The bracket now runs from the staff's first note of its first moment to after the staff's last note of its last, each where it is drawn, as LilyPond's does.

- **Fixed: a staccato dot on the stem's side stood beside the stem.** A staccato or staccatissimo at the end of its note's stem — every lone dot of a second voice (`voice { … } { c''2@staccato }`), of an upper voice, and one written to that side (`c''4@staccato.down`) — was centred on the note head, half a head beside the stem it stands under. It is centred on the stem, as LilyPond sets it; with another mark on the note (`@staccato@tenuto`, an accent, a fermata) it stays on the head.

- **Faster: the preview follows the keys.** After a keystroke the preview used to wait a fixed tenth of a second for the next one before it drew. It now waits as long as the last few updates of that score took — about a fiftieth of a second on a score of a few pages — and the tenth of a second is only the longest it waits, on a score too long to be drawn between two keystrokes and for the first moments after the preview opens. Measured in VS Code: from a keystroke to the finished picture 140 ms before, 65–85 ms now (less once the language server has warmed up); typing ten notes a second, every note is now drawn as it is typed, where every other one was.

- **Faster: the preview after a keystroke, most of all in a long score.** After every update the preview's page read the whole score again — to find the note under the caret, the caret's bar and the A-B flags — though the keystroke had changed one page of it. It now keeps what it read of a page for as long as that page stands. And a keystroke that makes the text longer (nearly every one) no longer has the browser restyle every note written after the caret. Measured in VS Code on a 1000-bar score of 16 pages, the page's work for a keystroke went from 45 ms to 24 ms; on scores of three and six pages, from 13 ms to 10–12 ms.

- **Fixed: on Windows the editor could not read what a `using` names.** A score with `using "parts.lys"` was told LYS0028 "cannot read", and everything the included file declares was missing from the preview, the playback and the Problems panel. VS Code names a file on a Windows drive with the drive's colon encoded (`file:///c%3A/…`), and the language server took that for a path that is nowhere. The same mistake kept it from finding a scan's side file (`x.omr.json` beside `x.lys`): the reader's unsure marks were not raised to warnings, and its candidates were not offered as quick fixes.

- **Fixed: Change with AI and Ask AI in Chat, from the preview, lost the selection in the editor.** Right-click a note, a bar or a selection on the score and pick Change … with AI or Ask AI in Chat: the notes are selected in the editor first. The score's text was opened for that in the preview's own group — a tab over the preview, moved back to the editors a moment later — and the selection was made on the tab that was about to close, so the editor that stayed showed none. The text is now shown where it already is.

- **Fixed: the status bar named the wrong bar for a note in a file with `using`.** With the caret on a note the status bar says where it stands — `m · bar 3 · beat 2 · F4`. In a file that includes another, the bar was counted in the file's own text alone: a note after a section the included file writes was said to be in bar 1. It is now counted in the piece the preview draws — and so are the bar a `@todo` is listed under and the bars Ask AI in Chat names, which were wrong the same way.

- **Fixed: Ask AI in Chat named the wrong part after a section's setting.** With bars picked, the chat's input names where they stand — `(section A, part vn1, bars 3–4)`. A cell written after a section's `key`, `time`, `tempo` or `partial` (`section A { key d major  vn1 { … } }`) was named by the setting's word (`part key`), and a `strokes` block counted as a part. Smart typing also no longer goes quiet inside a part named `header`, `midi` or `markup`.

- **Fixed: a wrong LYS2009 on a chord chart's bar in another meter.** In a score of chord rows alone, `time 3/4 E . F` at a bar's head — or `E . F` in a section whose header says `time 3/4` — was counted on the score's 4/4: "3 chord slot(s) in a 4/4 bar fit no beat", and F was drawn two thirds of the way through the bar. The bar is now read in its own meter; F stands on the third beat.

- **Shift+click puts B after the bar**: the B flag now goes to the bar line right of the bar Shift+clicked, so that bar is in the range — click M5, Shift+click M8, and the range is M5–M8 — as a click puts its own bar in for A. (It went to the bar's left line; a Shift+click in the margin right of a line's last bar line, which set B there, is gone — Shift+click the line's last bar.)

- **Shift+click on B's bar line takes B away**: with A-B on, a Shift+click on the range's last bar turns A-B off.

- **A flag dragged to the pane's edge scrolls the score smoothly**: held near the top or bottom of the preview, or taken past it, the score now scrolls on by itself frame after frame — faster the further out — and the flag follows the bars passing under the pointer. It scrolled only as the mouse moved, 14 px a move. (A release outside the preview is not heard there: the drag ends when the pointer comes back.)

- **A click past B chooses that bar**: with A-B on, clicking a bar after B now puts A on that bar and B after it — the bar alone. Until now the two flags changed places as a drag does, so A went to where B had been (choosing M10–M11 and clicking M21 left A on M11, a system above). A Shift+click before A, which means to move B, does the same the other way: that bar alone.

- **Fixed: Split Section Here refused a section with words written as empty bars.** Words laid out as `| | | |` to be filled in (as Dettato writes them) were taken for words with no bar lines, so every cut in such a section — at the end of a `| break` line, or anywhere — was refused. They are cut by their bars now. At the end of a section's last line the refusal now says that the section ends there, with nothing after it to make a new section of.

- **Go to the Same Bar reaches the words**: *Go to the Same Bar in Another Part…* (and the next / previous part) now lists the lyrics tracks of the section beside its parts and chord rows — its bars are the words' bars — and from the words it goes back to the music.

- **The right-click menus, reorganised**: the editor's menu shows at its top only what acts on the thing under the caret — *Split Section Here* on a bar line or a `break` / `pageBreak`, *Join Sections* on a section's head or a selection across sections, the chord conversions on a chord — then *Ask AI in Chat…* (*Go to the Same Bar in Another Part…* stands right under Go to Definition / Go to References), and the rest in five submenus by purpose: **Sections**, **Parts & Tracks**, **Notation**, **Clean Up** (only when the file has TODOs, `@or` or string numbers; *Resolve All TODOs* is now in the editor too) and **Scan** (only with a scan). The preview's menu has five groups: the selection, playback, the section (*Split Section Here* on the bar line nearer the pointer), the marks and the view. Some names are shorter: *Step Up in the Key*, *Step Up an Octave*, *Join Sections*, *Split Section Here*, *Remove All @or*; *Ask AI…* is now *Rewrite with AI…*, telling it apart from *Ask AI in Chat…*.

- **Split Section Here**: with the caret on a bar line inside a section, or on a `break` / `pageBreak`, the lightbulb offers *Split section A here (after bar N)*; the editor's right-click menu has *Split Section Here*. It asks the new section's name (a free `A2`, … offered), cuts every part, chord row and lyrics track at that bar, and the forms play both halves where they played the section. The piece sounds exactly as before (checked before it is applied; refused with the reason where it cannot be, such as a tie across the bar line).

- **Join Sections**: two or more sections declared one after another become one — with the caret on `section A`, the lightbulb offers *Join section A with B*; with a selection across several, *Join sections A–C into A*; the editor's right-click menu has *Join Sections* too. Each part, chord row and lyrics track runs on in the first section, the forms play it where they played the sections in a row, and the piece sounds exactly as before (checked before it is applied; refused with the reason where it cannot be).

- **Ctrl+Shift+PageUp / PageDown on an `@or` plays the chord in its bar**: the candidates turn as with Ctrl+Shift+Up / Down, and instead of the chord alone the bar plays — with a recording beside the chart, the recording's bar and the chords row together, so a candidate is heard in the music; without one, the row's bar. Up / Down stay the quick comparison, the chord alone.

- **Fixed: some `@or` chords did not turn.** On a row line after a comment line (as Dettato writes one at a row's head), Ctrl+Shift+Up on a chord with an `@or` — `D | D | A | G/B@or(Bm)` — stepped its diagram shape instead: the comment counted as part of the line's first chord, which reached over the whole line and was taken for the chord under the caret. Every `@or` now turns where the caret is.

- **Remove All @or**: one command (the editor's and the preview's right-click menu, and the Command Palette) deletes every `@or(…)` in the file, each chord staying as written; a `@todo` beside one stays.
- **The chord an `@or` rotation sounds is the row's**: Ctrl+Shift+Up / Down on `F@or(Bm Dm)` played the chord on a guitar at the audition's loudness, while Play sounds the chords row on its own sound (a piano by default) and softer. The chord tried now sounds as the row plays it — its sound, its loudness, and the row's fader in the practice panel.

- **Fixed: Alt+M at the end of a line played nothing.** With the caret after a line's last `|` — on its `break`, or at the line's end — Play Current Measure took what lay between that bar line and the next one: on a block's last line (a chords row's last line, before its `}`) nothing at all, elsewhere the next line's first bar. It now plays the bar the caret follows. And a bar played before Play was ever pressed now follows the practice menu (its tempo, the parts turned off) as Play does.
- **The A and B flags stand in front of everything**: a flag on the bar a section opens was hidden behind the section's mark. The flags are now drawn last on the page, over the marks — and a flag slides to the bar line it goes to — dragged, or set by a click on a bar (A Here, a range called up) — along its line or across to another system (it passed by the page's top as it slid, with that change, and to another system it jumped).
- **Try the chords a symbol may be (`@or`)**: on a chord symbol written `F@or(Bm Dm)`, Ctrl+Shift+Up brings the next candidate into its place (`Bm@or(Dm F)`) and sounds that chord alone, so you hear one against the other in a moment; Ctrl+Shift+Down turns the other way. The preview shows the symbol ringed in grey with its first candidate (`or Bm?`); the quick fixes *Keep F* and *Choose Bm* settle it and remove the `@or`. Nothing prints.
- **Alt+M plays the bar with the recording**: with a recording beside the chart, Play Current Measure plays the recording's bar together with the part the caret is in, bar line to bar line. Without a recording it plays the part alone, as before.
- **S means "listen to this"**: a soloed line now sounds even when it is muted — by its own name or by its group's All (or the recording's button) turned off. With the score's All off and the recording playing, S on the score's bass plays that bass alone; S on the recording's bass too, and you hear the two basses side by side. Letting S go puts the line back as it was.
- **The practice panel remembers its groups per file**: which of Score and Recording are folded is kept for each chart in the workspace, and comes back when the panel opens on that chart again — after another file, or the preview closed and opened. The first time it opens on a chart, both are folded to their one line of main controls.
- **While the text cannot be read, the last version that could plays on**: typing leaves the text unreadable for a moment at a time (`d,8\` before its `3`, a brace not closed yet). The preview no longer stops or refuses there: a loop goes on as it was, Play pressed meanwhile plays the last version that could be read, and an audition (Alt+M) does too — and while it sounds, ▶'s edge turns amber (its tooltip says why). Once the text reads again, the edge goes back to blue and the next round plays the new notes. With the recording on, it no longer loops on alone while the page looks stopped.
- **Fixed: a part typed into a looping section never joined the loop.** While a bar went round, typing `bass {` into its section — the brace not closed yet — took the preview out of playing (▶ and ⏹ as if stopped) though the old rounds went on sounding, so the part, once written out, was never heard until Play was pressed again. Text that does not play yet now leaves the loop going as it was; the next round after the part is complete plays it.
- **Play is lit while it plays**: ▶ stays pressable while playing (pressed, it plays again from the A flag), so it now shows the state instead — lit (pressed in) while the music plays, ⏸ lit while paused, neither when stopped. Its tooltip says what a press does while playing.
- **Fixed: the preview broke while a bar was being typed at a section's end.** Adding a bass line under a chord chart, a note typed after the last `|` (`… | g1 | d,4`) put the chords of every later section over the last few bars, and Play ran them early. The bar being written is now a whole bar — what is typed, then silence — and the rest of the score stays in place.
- **A count-in before every round**: with Count-in and Repeat on, each round of the loop starts with a bar of clicks, as the first one does — a breath between rounds, then in on the count. The recording plays on through the count as it does through the first (the bars before A; silence before its start). Turning Count-in on or off while it goes round takes effect from the next round.
- **Fixed: with Repeat on (A-B off), Play started from the top, not from the A flag.** The first round now starts at A's bar — with Count-in on, a count of that bar first — and the rounds after it go from the top. And through any count-in the header now shows A's time; with Repeat off it showed the seconds before A ticking up.
- **A-B repeat**: the practice menu's Loop becomes two things — **Repeat** (round and round), a button in the preview's header after ⏹, and **A-B** (the bars A to B, both included), set on the score itself: a click on a bar is A, a Shift+click B. A-B alone plays the bars once and stops; with Repeat it goes round. The bars are played as printed: a repeat sign inside them is not taken. The A flag always stands (at the top at first). The whole score round and round now goes as it plays, its repeats kept. "Play the selected bars" is retired. A and B stand on the score as orange flags on their bar lines, the bars between tinted; drag a flag and it slides from bar line to bar line as the pointer passes halfway to the next one (the flag held is drawn bolder, and a dashed line and a faint flag follow the pointer); dragged past the other flag, the two swap — the flag held becomes the other letter and the bars between them are the range. Right-click a section's heading (or any of its bars) for This Section as A-B. While a loop goes round, an edit of the score sounds from the next round: the round playing ends as it was, the next one has the new notes (a bar looped while it is written by ear). The range is not kept.
- **A bar clicked past B, A-B on, takes A and B the way a dragged flag does**: A goes to the old B's bar line and B after the bar clicked (M5–M8, a click on M9: M9 alone). While it plays, a click lays out the new bars and plays them (it went on looping the old ones, or ran on past B).
- **Fixed: A-B over a section's first bars went round in the whole section, the voice singing on past B.** The light of the form's section name (lit in the editor while it plays) lasts its section, and it stretched the A-B window to the section's end: the instruments stopped at B and the sung voice went on. A light now counts by where it begins and is cut at the stretch's end.
- **Shift+click on a bar sets the B flag**: a click on a bar sets A (where Play starts), a Shift+click sets B on the bar's right bar line (the bar is in the range) and turns A-B on. B at or before A: that bar alone. The score no longer selects bars by Shift+click or Shift+drag; select in the editor.
- **Practice and the mixer in one panel**: the toolbar's practice button opens one panel of groups — **Tempo** (one line: the tempo slider — a double-click is 100% — then Metronome and Count-in), **Score** and **Recording**. Score and Recording are folded or opened by a click on their names, remembered; folded, each keeps its buttons and fader in its one line, and the recording's Octave stays in sight too. The mixer in it holds the score's parts and the recording's. Each line has its name (pressed in while it sounds; a click mutes it, as before), **S** (solo: while any line is soloed, only the soloed ones sound — the score's parts and voices and the recording's parts alike) and its fader. Each group has a head with two buttons: its on/off — the score's **Play**, the recording's button (its file's name): released, the group is silent and each part keeps its own on or off, so pressed in again the same parts sound — and **All** (every part of the group on, or every one off); then the group's fader. **As scored** (was *Reset parts*) puts the score's parts back to what the selected score plays; **Faders 100%** (was *Reset faders*) puts back every fader of both groups; it stands at the right of the recording's Octave line, or beside As scored when the chart has no recording. Under the recording's head stands its **Octave** (− 0 +: a bass line heard an octave up), kept per recording. The recording's Speed, Semitones, Cents and *Pitch with speed* are gone: the Tempo slider slows the score and the recording together, and the recording follows the score's `transpose`. The recording's own panel is gone.
- **Play, Pause and Stop, from the A flag**: the A flag always stands on the score — at the top at first — and Play always plays from it (with A-B on, A to B), stopped, playing or paused alike; a click on a bar takes it there. Pause holds where it plays and goes on from there when pressed again; Stop goes back to A, and the header says A's time — with the bar over it, "12 / 118": the bar playing, or A's bar while stopped, and the last bar printed. The two lines' "/" stand one over the other. Space, with the preview in focus, plays (stopped) or pauses (playing or paused). ⏮ takes the A flag back to the top (playing, it plays from there). Play brings the view to the A flag, then follows what plays. With every part of the score off and the recording alone, the bar playing is still lit. The editor's caret no longer decides where Play starts, and *Play from Here* has left the right-click menu: click the bar, then Play.
- **While it plays, the editor lights the rests, the form's section names and the words too**: beside the notes sounding, each rest is lit in the text while it lasts, the section's name in `form { … }` while that section plays, and each syllable of the lyrics while its note sounds. The score in the preview lights the notes as before.
- **The recording's parts, each on or off**: when the file beside the chart names the recording's parts (Dettato 0.7.0 writes drums, bass, other and vocals beside the chart), each has its line under the Recording line of the practice panel, with a toggle and a fader: hear the bass alone, or everything but the singing. The lines are in the order vocals, guitar, piano, other, bass, drums (a part with another name comes after them). All of them on and at 100%, the recording itself plays; any off, the others play together, at the same speed, pitch and place. The lines are as many as the file names. As scored and Faders 100% put them back too, and an export mixes them in as they sound. A chart moved or copied to another folder keeps finding them.
- **Export as WAV, MP3 or MP4 with the recording**: while the recording sounds with the score (the practice menu's Recording line on, its bars placed), the preview's Export — and the Explorer's, for a file a preview shows — mixes it in as Play sounds it: the notes on the recording's bars, the recording at its speed, pitch and fader, after the count-in. The Lily# output channel says each file written with it, or why it was left out.
- **Fixed: a click on a chord row's bar lit another bar on the line.** A bar of one chord held no stretch of text, so the caret in it was in no bar and the preview lit the next bar on the line that had one — a bar of two chords. Every bar of a chord row now spans its text, from its first chord to the bar line closing it, and the bar line of the one-line staff under a chord chart goes to that `|`.
- **"Key: D" over a score of tab, and over a one-line staff written alone**: a score whose staves show no key signature — tab staves, one-line staves, with or without chord rows — prints the key in words over the first bar and each change, as the chord chart's one-line staff already did. `score { staff m as lines 1 }` alone printed none; a score of tab printed none at all.
- **Play lights a `%` bar's `%`, for the whole bar** — in a part and in a chord row alike: the notes (or chord names) of the bar it repeats lit instead, as though the music had jumped back. The editor's highlight follows (the `%` in the text), and an MP4 lights the `%` too.
- **A chart copied in VS Code takes its recording along**: copying a `.lys` in the Explorer (to another folder, or beside itself) or saving it under another name (File > Save As) writes the file beside it, `<name>.dettato.json`, beside the copy — its way to the recording written from the new place. Copying a `.dettato.json` brings its chart along the same way, and so does moving or renaming one (a chart moved or renamed already took its file along). Charts of the same text with different recordings are asked about. A copy made outside VS Code is not followed.
- **The Tempo slider resets on a double-click**, to 100 % (the volume faders already went back to 100 %).
- **An MP4 lights the chord names as they sound**, in every score: a chart of chords alone made a video in which nothing lit.
- **Fixed: an MP4's picture stopped before its sound** — by the length of the last picture (half a second for a song, more where a recording rings on). It now lasts to the end.
- **A score of chords and lyrics rows alone draws a one-line staff under them**: the line, its bar lines and the meter — the empty bars too, which were blank. It stands above the first lyrics row, else at the bottom.
- **Play lights the text being played**: while the preview plays, the editor highlights the notes sounding now — each note, chord, drum stroke and chord symbol, in every part at once — as the preview lights them on the score. It goes dark when the playback stops, and after an edit until the next Play (the notes are those of the text as it was). `lilysharp.playback.highlightSource` turns it off.
- **Importing MusicXML keeps a transposing instrument's transposition**: a B♭ clarinet, a saxophone or a horn comes in with `transposition bes` (or `ees`, `f`, `bes,` …) in its header and plays at the right pitch; it was imported at written pitch with a warning.
- **Exporting MusicXML: a key written in one part's header stays in that part.** With `part a { key d major }` in a file in F major, every part was exported in D major; the other parts now keep the file's key, as the preview shows them.
- **`key none`**: no key signature on any page — a transposing instrument's part included, which printed C major transposed (two sharps for a B♭ clarinet) when the file wrote no key. After `key` the list offers `none` below the tonics, and the status bar says what it does.
- **A transposing instrument that has no preset**: `part bcl { instrument clarinet "Bass Clarinet"  transposition bes,  range d, bes'' }`. `transposition` now takes a pitch — what a written middle C sounds (`bes` a tone down, `bes,` a ninth down, `g` an alto flute, `f` a cor anglais, `c'` none) — beside the octave markers, and the new `range LOW HIGH` states the lowest and highest pitch the part sounds, for the out-of-range warning (also for a part with no instrument: `range c' g'`). The status bar says what a written C4 sounds while the caret is on the `transposition`.
- **A repeat written in the music shows its count**: `|: c'1 | d'1 :|*4` prints "4×" over the closing repeat bar, as a form's `:|*4` does.
- **Fixed: "Fine" printed twice** when two parts wrote the same navigation mark on one bar line (as *Write Repeat Signs in Every Part* does), or when one part was drawn on a staff and on a tab. It is printed once.
- **Fixed: the signs a chords row writes are printed**: the "4×" of a row's `:|*4` and its `fine` / `segno` … were played but missing from the preview.
- **A staff of several parts takes a name**: `condensedStaff "Tpts 1-2" "Tpts" { tp1 tp2 }` (and `combinedStaff …`) prints the first string left of the first system and the second, the short name, left of the later ones. After the keyword the list offers `"name"` below the clefs. `Ctrl+Shift+Up` / `Down` on the keyword keeps the name between `condensedStaff` and `combinedStaff`; turning the staff into a group drops it (a group prints its staves' names) and the status bar says so.
- **A head style over a run of notes**: `c'8@notehead(cross) d' e' f'@!notehead` gives every note from the first to the last the × head (or `diamond`, `triangle`, `slash`, `xcircle`), where the annotation had to be written on each note. After `@!` the list offers `notehead`; an end with no opening is underlined with what to write.
- **Importing MusicXML says a guitar part is a guitar's, and keeps its vibrato**: a part with a tab staff, or whose staff names its strings, comes in with `instrument guitar` (a bass, a ukulele, a banjo; a `tuning` for other strings) in its header, and the wavy line over one of its notes as `@vibrato`. The vibrato was dropped.
- **Playback: an `@sfz` or the loud first note of an `@fp` written in one hand of a piano's grand staff is played by both hands** — on the notes the other hand starts at that moment. It sounded in the hand it was written in only.
- **Exporting MusicXML from a `condensedStaff`: each part's hairpins are its own.** A part's crescendo stops at that part's next dynamic, not where the other part of the staff writes one, and a hairpin both parts wrote is in both parts (it was missing from the second).
- **A fingering written in a later voice is drawn**: in `voice { d''2 e''2 } { b'2 c''2@finger(2) }` the lower voice's 2 was missing from the preview. It is printed below its note (a third voice's above), under that note's staccato or accent.
- **A hairpin and a dynamic of a voice set aside by a collision** (two voices a second or a unison apart) **stand on that voice's notes as drawn**, not a note head's width to the left — and so do its articulations, its `@rit` / `@textSpan` line and its trill line.
- **Importing MusicXML keeps palm mutes, let rings and barres** (`@palmMute … @!palmMute`, `@letRing`, `@barre(7)`): they came in as plain text with no line.
- **With two voices on a staff, each voice's dynamics and hairpins keep to their own line.** A side one voice wrote (`@f.up`, `@p.down`) no longer moves the other voice's marks: the lower voice's `@p` beside the upper voice's `@f.up` stays below instead of being printed over it.
- **Importing MusicXML keeps the side of a dynamic and of a hairpin**: one set above the staff comes in as `@f.up` (it came in below), and over lyrics one set below as `@p.down`.
- **Repeat signs, endings and navigation marks can be written in a section's music** — `|: c4 d e f | [1. g2 g :| [2. g2 c ]`, `segno`, `ds al coda` — and every part follows them, in the preview and in playback. They were an error outside the `form` (LYS1034); a `phrase` still takes none. The language reference has the rules (*Repeats in the music*).
  - **Completion offers them in the music**: the repeat bars, `[1. :|` / `[2. ]` and the ten navigation marks, after the notes — not inside a `phrase`. A bar typed as far as `|` or `:` is replaced, not doubled.
  - **Lily#: Write Repeat Signs in Every Part** / **Keep Repeat Signs in One Part** (Command Palette and the editor's context menu): one part's repeat barlines, volta endings (`[1.` … `]` around the same bars) and navigation marks written at the same bar lines of every other part, or taken back to one. They tell how many were written and where one could not be (a bar line inside a phrase, an `R1*4`, a `%`).
  - **Lily#: Go to the Same Bar in the Next / Previous Part** (Ctrl+Alt+PgDn / Ctrl+Alt+PgUp) and **… in Another Part…**: the caret moves to the same bar of another part's music.
  - **`Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a bar line of the music walk the repeat signs too**: `|` `||` `|:` `:|` `:|:` `|.` `!`, the form's order (a phrase's bar lines keep `|` `||` `|.` `!`).
  - **Quick fixes** where two parts write different repeat barlines at one bar line (LYS1070): write the other part's sign here, write this sign there, or make this one a plain `|` — and the same for two parts' endings or navigation marks that differ there; and for a lyric verse a repeat lacks, has to spare or has twice, and for words written in a bar the verse's pass does not play — move them to the verse sung there, or empty the bar (LYS4080).

- **Write a repeat sign in every part, or keep it in one.** A `|:` or `:|` written in one part of a section is the whole score's, so the other parts need none — but a part read on its own then shows no repeat. *Lily#: Write Repeat Signs in Every Part* (palette, or the editor's right-click menu, wherever the caret is) writes each sign on the same bar line of the other parts and chords rows; *Lily#: Keep Repeat Signs in One Part* takes them back. A place that cannot take one — the bar is inside a phrase, or another typed bar line stands there — is left and listed in the Lily# output. Nothing is underlined and nothing happens while you type.
- **Go to the same bar in another part.** With the caret in a bar of a part (or of a chords row), *Lily#: Go to the Same Bar in the Next Part* (Ctrl+Alt+PageDown) moves it to that bar as the next part of the same section writes it, and *… in the Previous Part* (Ctrl+Alt+PageUp) the other way, round and round the section's parts and chords rows. *… in Another Part…* (also in the editor's right-click menu) asks which one. The same bar of two parts can stand many lines apart, and finding it by counting bar lines was the work.
- `[engraving]` `[check]` **A chord track's pickup bar is read on the beats it has.** Three chords over three beats of pickup in 4/4 — `partial 4*3` and `chords harmony { C7 F G7 | }` — were warned off the grid (LYS2009, "3 chord slot(s) in a 4/4 bar"), sounded and went to MusicXML a third of a whole bar apart, and the second chord of `C7 F |` over two beats of pickup neither sounded nor was written to MusicXML. A pickup is now a bar of its own beats — the meter's last ones — for the page, the check, the sound, the MusicXML and the LilyPond export alike: as many slots as it has beats stand one a beat, and a count that fits none of them (two or four slots over three beats) is warned as a pickup's. The picture changes only for a pickup of an uneven meter (three eighths of pickup in 5/8: two chords now stand on the eighth and the quarter).
- **A lead sheet's metronome counts from its bar lines.** A score of chord rows alone had no bar lines to play by, so the preview's metronome counted whole bars from the first beat: after a pickup every accent fell before its bar line. The rows' bar lines are now the piece's.
- `[engraving]` **A phrase's hairpin played twice in a row no longer overlaps itself.** A phrase that starts a hairpin and does not end it — `phrase riff { c'4@cresc d' e' f' }` — played twice, `riff | riff | c'1@f`, drew the first playing's hairpin on to the f, through the second's, the two wedges one over the other. The first now ends where the second starts, as the same bars written out without the phrase always did; `lysc xml` writes the two wedges one after the other. A section the form plays twice is unchanged: each playing draws its own hairpin.
- **MusicXML: a later voice's dynamics and hairpins stay that voice's.** `lysc xml` writes a bar's directions at its head, and nothing said which voice a mark of the second voice of a `voice { } { }` was: read back by `lysc import`, `voice { g'2@f a } { c2@p d }` came in as `g'2@fp` with nothing on the lower voice, and the lower voice's hairpin under `voice { c''1@cresc } { c'2@decresc c'2@!decresc }` landed on the upper voice's note (`c''1@cresc@decresc`). A later voice's `<direction>` now names its `<voice>` (the left hand's count on from 5, as its notes do); `lysc import` marks a note of the voice a direction names, in any program's file; and a `<wedge type="stop">` ends the wedge of its `number`, where it ended the latest one open on its staff.
- **MusicXML: a hairpin stops where the page ends it.** `lysc xml` kept one open hairpin for the whole file, and any dynamic, any other hairpin and any `@!cresc` closed it — whichever voice, or part, wrote it. Under `voice { c''1@cresc } { c'2@decresc c'2@!decresc } | … c''1@f` the upper voice's crescendo, drawn to the next bar's f, stopped at the lower voice's decrescendo with no length; a hairpin carried into the next section was closed by a dynamic of the part written between; and a hairpin nothing ends was left open in the file. Each `<wedge>` now starts and stops where the page draws its hairpin — at its own voice's end first, then its staff's next dynamic, and at its bar's line when nothing ends it. Two voices' hairpins are numbered apart (the second voice's is `number="3"`, a grand staff's lower hand counts 2 and 4), so two at one time no longer share a number.
- `[engraving]` **A hairpin that ends at the other voice's dynamic ends on its beat.** With no end in its own voice a hairpin takes the staff's next dynamic, hairpin or `@!cresc`, whichever voice wrote it — and "next" was counted in notes, not in beats. Where the two voices move in different rhythms that picked the wrong end: over `c'2 c'2@f` the upper voice's `c''8 c'' c'' c''@cresc c''2` missed the f and ran its hairpin to the bar's end, the f pushed under it; a dynamic the other voice wrote on an earlier beat could be taken for the end, which drew a hairpin of no length; and a dynamic on the following beat was missed when it had the same number in its voice as the hairpin's note. The end is now the first one after the hairpin's start in time. The same on a `condensedStaff`: of two parts' dynamics, the one on the earlier beat ends a part's hairpin.
- `[engraving]` **A hairpin belongs to the voice it is written in.** In a staff of two voices (`voice { … } { … }`) a hairpin was read on the staff's first voice, whichever voice wrote it. One written in the lower voice ended on the upper voice's note of the same number — `r4@cresc r r@!cresc r` under `c''8 c'' c''4 c''2` stopped a beat early, and under a single whole note it ran to the bar's end — it was closed by a dynamic of the other voice though its own end stood further on, and two voices' hairpins over the same beats were drawn on one line, a `<` through a `>`. A hairpin now ends at its own voice's next dynamic, hairpin or `@!cresc`, starts and ends on its own voice's notes and rests, keeps its distance from its own voice's stems, and two voices' hairpins stand one under the other, each with its own voice's dynamics on its line — as LilyPond engraves them (measured against LilyPond 2.26.0 on twelve shapes). With no end in its own voice a hairpin still takes the staff's next dynamic, whichever voice wrote it; on a `condensedStaff`, whose parts share one printed copy of a dynamic, it always does. A dynamic of one voice and a hairpin of the other that start on the same note are now stacked in LilyPond's order, the dynamic by the staff and the hairpin under it.
- `[engraving]` **A rest moved off the staff is seen by what stands beside it.** A grace rest stands clear above the staff over its main note (`e''4 grace { r16 } e''4`), and in a staff of two voices each voice's rests are pushed out past the other voice. The page drew such a rest where it belongs but placed the marks around it as if it were still inside the staff: an `@8va` written on a grace rest printed its "8va" through the rest, and so did a trill, a `@text`, a fermata or a dynamic on the note after it. They now clear the rest as in LilyPond. A dynamic, a hairpin, an octave line or a trill line written over a voice's own rests also keeps its full distance from them (a `@p` under a lower voice's rest stood 0.14 of a staff space too close, an `@8va` or `@trillSpan` over an upper voice's rests 0.04).
- `[engraving]` **A bar opens a little closer beside a staff that is silent in it.** After a bar line, a note with a down stem stands a touch further from the line (up to 0.19 of a staff space) — and every staff of the system has a say in that distance. A staff with no note and no rest in the bar (spacers, a full-bar `R1`, a percent repeat's bar, or nothing before a clef change inside the bar) asked for the same extra room as the staves that play; in LilyPond it asks for none, so the bar opens narrower by that staff's share: 0.095 with one silent staff of two, 0.13 with two of three. Lily# now spaces these bars as LilyPond does.
- **MusicXML: a grace chord's arpeggio and head marks, a grace rest's marks, and `@pluck`.** `grace { <d'' f''>16@arpeggio }` (wavy, arrowed or bracket), a grace chord's `@dead`, `@notehead(…)` and `@parenthesize` (a member's own or the chord's), and the dynamic, words, pedal, octave line, hairpin or text spanner written on a grace rest were drawn on the page and missing from `lysc xml` — a span started on a grace rest left its stop alone in the file. `@pluck(p)` was written on no note; it is now the note's `<technical><pluck>`, and `lysc import` reads it back.
- **MusicXML: text spanners and trill spanners are written, and read back.** `c4@rit d e f@!rit`, `@accel`, `@rall`, `@textSpan("poco rit.")` and `c4@trillSpan d e@!trillSpan` were drawn on the page and missing from `lysc xml`, on a note of any size and without a word of warning. A text spanner is now its word and a `<dashes>` line from its note to the end of the note that carries the `@!`; a trill spanner is `<trill-mark/>` and `<wavy-line type="start"/>` on its note and `<wavy-line type="stop"/>` on the last trilled note. Two voices' lines, and a grand staff's two hands', are numbered apart. A text spanner nobody closes — which the page does not draw (LYS4018) — is not written; a trill nobody ends runs to the part's last note, as on the page. `lysc import` reads both back by the name they opened with, and a dashed line another program never stops comes in as its words (`@text("rit.").up`).
- **MusicXML: a grace note keeps its other marks too.** A dynamic (`grace { d''16@f }`), a hairpin, a `@text`, a pedal or an ottava that starts on a grace note, a fingering, a tab letter (`@tap`, `@hammerOn`), `@laissezVibrer` / `@repeatTie`, the head marks (`@dead`, `@notehead(cross)`, `@parenthesize`), a `@breath` or `@caesura` and a `@glissando` were drawn on the page and missing from `lysc xml`; they are now written as on a full-size note. A pedal or ottava started on a grace note used to leave its end alone in the file (a stop with no start), and a glissando into a grace note ended on the main note past it. `@dead` on a full-size note now writes its cross notehead as well.
- `[engraving]` **Voices a second apart beside other staves are spaced as LilyPond spaces them.** Where two voices of a staff stand a second apart, one head is shifted a head width and the notes are set a little wider for it — by the shift averaged over the voices that span the two columns. LilyPond averages over the voices of the whole system; Lily# averaged over the staff's own, so beside a second staff in the same rhythm every beat was 0.22 staff spaces too wide, beside two more voices 0.33, and where both hands of a piano part had such a second each hand added its own half and the beat was 0.65 too wide. The average is now the system's (measured against LilyPond 2.26.0 on twelve shapes, rests, tab staves and notes moved by `@cross` among them).
- **A grand staff's shared dynamic reaches both voices of a hand.** Where two voices of one hand wrote different dynamics at the same moment (`voice { c''1@p | … } { e'1@f | … }`) and the other hand then wrote one for both (`@mf`), the softer voice played under it — it was moved by the louder voice's distance from the new level. Each voice now comes to the level shared.
- **An `@sfz` inside a hairpin is struck at its own loudness.** An accent dynamic (`@sf`, `@sfz`, `@fz`, `@sffz`, `@rf`, `@rfz`) kept the step it made over the level it was written in, so in a crescendo from piano an `@sfz` half-way to forte played louder than `@fff`, and near the top every one of them was the loudest note MIDI has. It is now read at the level the hairpin has come to — its own loudness, or a little over the level where that is louder, as outside a hairpin. The same for a dynamic shared from the other hand of a grand staff or another voice of the staff: an `@sfz` in a left hand under the right hand's `@pp` was softened with the level and is its own loudness again.
- `[engraving]` **No restoring natural on a staff that never showed the note.** A voice that plays `cisis'` and then `cis'` owes the natural before the sharp — but when `@cross` puts the two on different staves, neither staff showed the double sharp, and the ♮♯ read as a correction of nothing. Such a sharp (flat, quarter tone) is now bare, on the staff the note moved to and on the staff the other note moved away from, as LilyPond prints it.
- `[engraving]` **A note moved by `@cross` keeps its accidental clear of the note before it.** On the staff it lands on, a moved note's accidental took no room from the column before it: in close notes a sharp touched the head before it and a ♮♯ ran into its stem. The staff now spaces the moved note's ink like its own, and the gap opens as LilyPond's does.
- `[engraving]` **A note moved by `@cross` takes the restoring natural of the staff it is drawn on.** After a `cisis''` on the upper staff, a `cis''4@cross` moved onto it printed a bare sharp; it now prints the natural first (♮♯), as a second voice's does and as LilyPond does — for flats and quarter tones alike.
- `[engraving]` **Accidentals of one note name are seated as LilyPond seats them.** Two voices on one line with different signs (`cisis'` over `cis'` on the same beat) put the sharp nearest the notes and the double sharp outside it; the higher alteration now stands nearest, a natural before either, with the two boxes 0.2 apart. In a chord, a note name's signs in different octaves now share one column whatever the signs are (`<cis' ces''>`), and the column stands where the octave that needs most room needs it.
- `[engraving]` **A repetition repeats the quarter tone.** `<cih' e'>4 q` and `cih'4 4` printed a natural on the repetition: `q` and a bare duration copied the note without its quarter tone, and the page read the plain note. They are the note again, quarter tone and all.
- `[engraving]` **A pedal cut at a repeat keeps no room in the next section.** A pedal pressed in one section and released past a repeat sign is an error (LYS4023) and its bracket is cut at the end of its own section — but the page still held a line open under the staff through the next section, to the release, and those systems stood further apart for a bracket that is not drawn.
- **MusicXML: a grace note keeps its marks.** `grace { d''16@staccato }`, an `@accent`, a `@fermata`, a `@trill` or a bowing mark on a grace note, grace chord or grace rest were drawn on the page and missing from `lysc xml`; they are now written on the grace `<note>` exactly as on a full-size note. A mark the page does not draw in grace time stays out of the file.
- **The editor's chord hover shows quarter tones.** `<c' eeh' gis'>` hovered as C4 E4 G♯4; a member's quarter tone is now part of its name (E𝄳4), and an arpeggio's notes show the sign instead of the raw letters ("E♭d4").
- `lysc ly` no longer says `@bend … dropped` of a bend written on a rest, which the error (LYS4079) already refuses.
- `[engraving]` **The restoring natural is owed across a staff's voices.** With two voices on a staff, the second voice's `cis'` after the first voice's `cisis'` in the same bar printed a bare sharp, and its `cih'` after a `cis'` a bare quarter sharp; they now print the natural first (♮♯), as they already did inside one voice and as LilyPond does — on a single note and on a chord member alike.
- **An accent inside a hairpin no longer ends it.** `c''4@p@cresc d''@accent e'' f'' | g''1@f` played the accented note, then fell back to piano for the rest of the crescendo: the louder note was taken for the level the hairpin was going to. A hairpin moves the level, and a note keeps what its own marks add to it — an `@accent`, a `@marcato`, an `@sfz`, the attack of an `@fp` is struck that much over where the hairpin has come, and the hairpin goes on through it to the level written after it. For an instrument and for a singer alike.
- **Two voices on a staff share its dynamics in playback**: with `voice { … } { … }`, a dynamic written in one voice now reaches the other from the moment it is written (the second voice used to play from its first note at the level the first voice ended on).
- **Playback follows a hairpin on every instrument**: the notes under `@cresc`, `@decresc` or `@dim` are struck louder or softer one after another — up to the next level written, or two dynamics on when none follows — where only a singer used to swell and an instrument jumped at the next mark. Both hands of a piano's grand staff share the hairpin.
- **An accent dynamic is one note's in playback**: `@sf`, `@sfz`, `@fz`, `@sffz`, `@rf` and `@rfz` accent their note and leave the level as it stood (the notes after an `@sfz` used to stay as loud until the next mark), and `@fp` / `@sfp` leave the level at piano.
- **The score review reads jazz, choral and contemporary scores more fairly**: a tone of the chord the `chords` row names, a passing note, a cross-head (spoken) note and a passage marked `unis.` are no longer told as wrong notes or part-writing faults; dissonance in most of the parts is told once, as the piece's language to weigh; a chamber group with piano and percussion is not read as a band, and an ending that broadens is not a change of tempo.
- **One Markdown fence in completion, its place chosen on its first line**: on an empty line (or after a backtick) the list now has one item, ```` ```md ```` — the ```` ```md end ```` item is gone. Taking it writes the opening line, an empty line and the closing fence, leaves the caret after `md ` and opens the list there at once: `start` (under the title, above the first system — what a fence with no word means too), `end` (under the last system), `title`, `subtitle`, `composer`, `poet`, `arranger`, `copyright`, then `box`, `center`, `xMargin`, `yMargin`. Choosing a place word moves the caret down onto the empty line, where the text is written; a shape word stays on the line for more. Moving on with no word leaves a plain ```` ```md ````. `start` is coloured as `end`, and hovering a word of the opening line says what it does.
- **A header line written as Markdown**: after ```` ```md ```` and a space, completion now offers the six header places first — `title`, `subtitle`, `composer`, `poet`, `arranger`, `copyright` — then `end`, then `box`, `center`, `xMargin`, `yMargin`. Once a place is on the line no other place is offered; after a header place nothing more (it takes no shape), and after a shape word no header place. The six words are coloured on the opening line as `end` is, and the body stays Markdown. Such a fence is that header line with italic, bold and line breaks, drawn where the line is.
- **`arranger` and `copyright`**: two header lines beside `composer` — the arranger right-aligned under the composer, the copyright centred at the foot of the first page. Completion offers both where it offers `composer` (at the top level and in a `score { }`, each dropped at the top level once written, a quoted string after the word), hovering one says where the page prints it, and both are coloured as the other header words. Hovering `title`, `subtitle`, `composer` or `poet` now says where each is printed too.
- **The Problems view reports a cross-staff note that runs into the other staff's notes** (LYS4078): a note written `@cross` is drawn where it is written, and where it lands on the other hand's beam, notehead, stem or rest the note is underlined with what it met and the ways out (drop `@cross`, turn the other hand's stems with `@stemUp` / `@stemDown`, change the clef). One warning a bar of the part, and one for the whole part when more than five of its bars collide. It needs the page laid out, so it appears about two seconds after you stop typing, not with the other warnings, and typing is not slowed by it.
- **The bar under Play no longer stays away while voices are being sung**: opening a file with several singers could leave the microphone pulsing with no bar, when a second look at the text replaced the first while the engine was already singing for it. The bar is counted on what the engine says of that voice, whichever look asked for it.
- **When the singing engine fails on a part, the Problems panel says which `singer` line, why, and where to look.** Until now the engine's own words ("Failed to load phrase data") passed through the status bar for eight seconds and named no line of the file. Now a warning stands on the voice's `singer` line (click it in the Problems panel to go there): the part and its line, what happened in plain words when the message is one Lily# knows (NEUTRINO's phrase error, an engine that did not start, took too long or is not running), where to look first when a syllable is not kana, and the engine's message as it gave it at the end — an unknown message is shown as it is, after "The engine said:". The warning goes when the voice is sung. A syllable that is not kana is a warning on its note, with its line, section and bar. Also fixed with it: a choir part shown on a `condensedStaff` was sent to the engine with words missing (the cause of that message on a vocal score's alto), a held syllable after a breath now sings its vowel again instead of starting a phrase with no syllable, and `ろ~う` is sung as ろう.
- **`break`, `noBreak`, `pageBreak` and `noPageBreak` in a `chords { }` track.** The four words may now be written at a bar line of a chords track (`C | F break | G |`, or `C | F | break G |`), and completion offers them there after the chords — not inside a bar that already has chords on both sides of the caret, where the word is an error (LYS1069). They are coloured as in music, and Ctrl+Shift+Up / Down trades `break` with `pageBreak` and `noBreak` with `noPageBreak` in a chords track as it does in a part's music. A `break` written in any part or chords track now breaks the preview's score — also one the score does not show — and a `break` against another part's `noBreak` at the same bar line is underlined at the `noBreak` (LYS4077: the break wins).
- **A page's text is coloured as Markdown, and edited as Markdown.** Between ```` ```md ```` and its closing fence the editor now shows headings, bold and italic, list markers, links and code as VS Code colours them in a `.md` file — until now a text's braces, quotes and `//` were coloured as Lily#, and a word like `a` or `key` as a note or a keyword. On the opening line the backticks, `md` (or `markdown`), the words `end`, `box`, `center`, `xMargin` and `yMargin`, and a length with its unit have their colours. The text is Markdown to the editor as well: Toggle Comment writes `<!-- -->`, a bracket matches as Markdown's, and Lily#'s typing aids rest (a digit, an apostrophe or a space typed in prose stays as typed — no bar line, no duration moved). Two aids of its own, off with `lilysharp.typingAids.enabled` like the others: **Enter on a list item begins the next one** (`- ` again, or the next number with its `.` or `)`; what stood right of the caret goes with it), and Enter on an item with no words ends the list — a nested item first becomes an item of the list around it; and **`*`, `_` or a backtick typed over a selection surrounds it**, the words left selected, so a second `*` makes `**bold**`. A fence of four backticks holds a text that writes three. The colours begin only where a text may stand, at the top level and directly inside `score { }`: three backticks in a section's music are coloured as before. Known limits: a `score` whose `{` is on a later line does not colour its text; Markdown completion in the text, and a click on the text in the preview going to its source, are not there yet.
- **Ctrl+Shift+Up / Down on a length in a `paper { }` block** moves it, and the preview follows: the page (`paperWidth`, `paperHeight`), the four margins, `indent`, `shortIndent`, `spacingIncrement`, and a spacing block's `basicDistance`, `minimumDistance` and `padding`, with the caret on the number or on its key. The steps are those of a text's `xMargin`: a millimetre a press for `mm` (`0.1` for `cm`, `0.05` for `in`, a tenth of a staff space for a bare number), and five millimetres (`0.5cm`, `0.25in`, one staff space) on Ctrl+Shift+PageUp / PageDown; `staffSpace` moves a tenth of that (`0.1mm`). The unit stays as written. It stops at 0, before margins that would leave the page no line or no height, and before a width on which a fenced text's `xMargin` would be refused (LYS4057); the status bar says the line's width. On a spacing block's key with several lengths it asks for the caret on one. `size` walks the pages as before.
- **After `xMargin` or `yMargin` on a text's opening line the list offers lengths.** Taking `xMargin` from the list after ```` ```md ```` writes it with its space and opens the list again on `5mm`, `10mm`, `15mm`, `20mm`, `25mm`, `30mm`, `40mm`, `50mm`, smallest first; `yMargin` opens it on `0`, `1`, `2`, `3`, `4` (staff spaces) and `5mm`, `10mm`, `15mm`. After the first length the same list stands under the remaining words, for the second length (the right side's, or the white below), and after two lengths it is gone. While a number is typed the list is that number with each unit (`20` gives `20mm`, `20cm`, `20in`) and the listed lengths that begin with it.
- **Ctrl+Shift+Up / Down on an `xMargin` or `yMargin` length of a text's opening line** makes the white larger or smaller, and the preview follows: a millimetre a press for `mm` (`0.1` for `cm`, `0.05` for `in`, a tenth of a staff space for a bare number), and five millimetres (`0.5cm`, `0.25in`, one staff space) on Ctrl+Shift+PageUp / PageDown. With two lengths the one under the caret moves; with the caret on the word itself, the first. It stops at 0; an `xMargin` stops before it would leave the text less than its least width on that paper (the status bar says the width the text has), a `yMargin` at 50 staff spaces. A number in the text between the fences is prose and is not stepped.
- **The words that shape a page's text are offered on the fence's opening line.** After ```` ```md ```` and a space the list is `end`, `box` (a ruled frame around the text), `center` (each line centred), `xMargin` (white at the sides: `xMargin 20mm`, or `xMargin 20mm 10mm` for left and right) and `yMargin` (white above and below: `yMargin 2`, or `yMargin 3 1`; a text keeps 1 staff space with none written, and `yMargin 0` is the tight spacing); after each word, the ones not on the line yet. A word that is not one of them, a word written twice, a margin with no length or a negative one, an `xMargin` that leaves the text too narrow and a `yMargin` over 50 staff spaces are underlined (LYS4057), and the preview shows the text as set.
- **The page's text, the Markdown fence, is offered in completion.** On an empty line at the top level, or directly inside `score { }`, the list ends with ```` ```md ```` (printed under the title) and ```` ```md end ```` (under the last system); each writes the opening line, an empty line with the caret, and the closing fence. Type `md`, `markdown` or `text` to find them, or a backtick: the list opens at the first one. After ```` ```md ```` and a space, `end` is offered. A fence that already closes below gets its opening line alone. Between the fences nothing is offered any more (the keywords used to come up at every space of the text), and no fence is offered in a section, a part, lyrics, a string or a comment.
- **`layout { restStyle z }`** draws the quarter rest as an old French print does, a z with a knob at each end; `classical` draws a mirrored eighth rest. The key is in the `layout` list, its three words (`default`, `classical`, `z`) are offered after it, and both are coloured.
- **Ctrl+Shift+Up / Down on `@slur(dashed)`, `@tie(dashed)` or `@phrasingSlur(dashed)`** walks the line with the caret on the name or on the word, so the preview shows each: Down goes `solid`, `dashed`, `dotted`, and Up back to `solid` at the top. On a bare `@slur`, `@tie` or `@phrasingSlur`, Up writes `(solid)` out and Down `(dashed)`. `solid` is offered with the other two.
- **A dashed or dotted phrasing slur, `@phrasingSlur(dashed)`**: inside `@phrasingSlur(` the words `dashed` and `dotted` are offered, another word is underlined (LYS4074), `.up` / `.down` are offered after the `)`, and Ctrl+Shift+Up / Down trades the two words as on a slur.


- **Notation the evaluation asked for is offered as you type**: inside `@figuredBass(` the last row is `4, 3`, the change of figure over one held note (a comma divides the note into equal parts); two `@figuredBass` on one note are underlined with that form. After `@` the list has `slur` and `tie`, and inside `@slur(` / `@tie(` the words `dashed` and `dotted`; one written where no slur or tie begins is underlined with where to write it. Inside a dynamic's parentheses (`@p(`) the word is `editorial`. A part header offers `beaming`, and after it `syllabic` — a sung part's beams.

- **Guitar marks are quick to type**: while a `@palmMute`, `@letRing`, `@barre(…)`, `@textSpan`, ottava, pedal or trill span is open, `@` offers its end first (`!palmMute`; the innermost first when one runs inside another) and `@!` lists the open ones before every other name; after a `@bend(…)` — on the bent note or the note after it — `release` is the first row; inside `@barre(` the frets and `half` are offered; inside `@harmonic(` the frets a natural harmonic is written at — 12, 7, 5, 4, 9, 3 — and a miswritten one (a fret that is none, a note that is no open string, a part with no strings) is underlined with what to write; inside `@arpeggio(` the words are `up`, `down`, `bracket`, `cross`; after a part's `tuning` the last row writes a tuning out, `"e, a, d g b e'"`, to type your own strings over; after `tab NAME` the list has `capo`, the tab's own capo.

- **A singer line no installed voice can sing is said, and its instrument plays**: Latin words (`language latin`), or any language none of the installed voices sings. A notification says why — *a singer line is not sung: no installed voice sings Latin (la); installed voices sing ja, en, zh, ko. The part's instrument plays instead.* — once a session for each reason, with **How to Install a Voice**; the Lily# output has a line each time, and the voice's line in the practice menu says *not sung* with the reason. The line never goes to the engine (Cantoria is asked who would sing first, where it can say; an older Cantoria is read by what its voices say they sing), so the part plays on its instrument in Play, in an exported WAV / MP3 / MP4 and in a proposal's Play. `lysc check --singer cantoria` says the same from the command line.
- **…and where another line of the same part does sing, that line's sections play on the instrument**: a verse line that sings and a chorus line nobody installed can sing (or a voice the engine failed) left the chorus silent, in Play, in an exported WAV / MP3 / MP4 and in a proposal's Play. The instrument now plays the sections whose every singer is missing.
- **Guitar tablature**: under the file's `capo N` a tab counts its frets from the capo, as the chord diagrams do, and a note below the capo is underlined by name; a glissando's two notes stay on one string; `@notehead(diamond)` on one note of a chord draws that head; `chordShapes { A7(b9) x02323 }` is read; a retuned guitar's low string is in range; `\7` on six strings and `tab g tuning …` are told what to write.
- **Leftovers of the same evaluation**: `bare` is now really offered after a tempo's feel word (`tempo "Swing" 4 = 120 swing `, beside `8` and `16`). The step keys on the opening of a run of marks rename its end with it (`@staccato … @!staccato` to `@tenuto … @!tenuto`), so no stray end is left. A plain `@arpeggio` on a single note is drawn in the preview. The related places of a warning about a singer's staff open the singer's line, not a line past the file's end.
- **`bare` after a tempo's count**: `tempo "Tempo I" 4 = 92 bare` plays the count and prints the words alone. The word is offered after the count and after `swing` / `shuffle`, and coloured as a keyword there.
- **A mark over a run of notes**: `c'8@staccato d' e' f'@!staccato`. After `@!` the list offers `staccato`, `staccatissimo`, `tenuto`, `accent` and `marcato` beside the spans; an end with no opening is underlined with what to write.
- **An accidental on an ornament**: inside `@trill(`, `@turn(`, `@mordent(`, `@prall(` the list offers `sharp`, `flat`, `natural`; another word is underlined with the three.
- **An arpeggio across both staves**: `<c' e' g'>2@arpeggio(cross)` on a grand staff's upper chord. The `@` list offers `arpeggio(cross)`, and inside `@arpeggio(` the list offers `cross` and `bracket`; one with no chord below it to run down to is underlined with the reason.
- **New words in the lists and the colours**: the instruments `timpani`, `organ-right`, `organ-left`, `organ-pedal`, and the language `latin`.
- **Sharper messages**: `@ped`, `@atempo`, `@dolce`, `\times 2/3` and a mark on a phrase's name (`theme@mf`) each name what to write; a key changed in only some parts of a section is flagged; `riff | % |` is no longer an error.
- **Import MusicXML or MIDI…**: the import command takes a `.mid` too (the file picker, and a right-click on a `.mid` in the Explorer). Tracks become parts with their names, sounds and words, drums a drum part; a played file is quantized to sixteenths and triplet eighths, and the warning lists what was read into it.
- **No false "parts will not align" under a drum chord**: a bar of `<bd hh>4` chords was counted three times its length.
- **Export as MIDI writes the singers**: each part's words on its own track, once a note and as sung (`は[わ]` is わ); a harmony singer (`up 3`, `octave -1`) as a track of its own with its notes and words; the voice's name on the track it sings.
- **How to Install a Voice**: where the editor says no singing voice is installed — the notice, and the first line of the list after `singer "` — the first button opens the steps for each engine: what to download, where to unpack it, which Cantoria command to run. **Lily#: Set Up a Singing Voice** opens them from the command palette. It took the place of "Get NEUTRINO", which led to one engine's site.
- **A score with `indent 0` shows the part names on its first system** (it showed the short names from the second system on, and none on the first).
- **`up` / `down`, `octave` and `in` on a singer line in any order**: after any of them the list offers the ones not yet written, and the sections not yet named while an `in` is open.
- **Ctrl+Shift+↑ / ↓ after a singer line's `on` writes a part**: on `singer alice female "diffsinger/Nishiren" on ▮`, with no part yet, either key writes the file's first part, and the keys step it from there — no list to open.
- **The text over a voice the score does not sing is short too**: who sings what on which part, and "(not in this score)" — the sentence about pressing it is gone.
- **The part before the words on a singer line**: `singer alice female on lead` is a whole line (it sings the words the part names), and `… on lead sings ` lists the words that part names, with their language. After the voice the list offers `on` first; a voice taken from the list goes on to ` on ` and the parts. The older order still works, and its lists are as they were.
- **A part may sing other words in other sections**: a verse in Japanese (`… japanese sings on lead in Verse`) and a chorus in English (`… sings on lead in Chorus`) play as written, each voice in its own language; it was an error.
- **A singer says a language as it says a gender**: `singer alice female japanese sings on lead` — the list of voices after it holds the ones that sing Japanese, and of a part's several lyrics the line sings the ones in that language (the file's, with none written), so it need not name them. The languages are offered beside the genders and after one.
- **A named singer's line is a singer line to the editor**: on `singer alice female sings ▮` the list of words had no `solfege` or `hum`, and the other steps of the line (`sings`, `on`, the part, `up` / `down` / `octave` / `in`), the list of voices, the step keys on the gender and the voice, the settings after `with` and their audition did not know a line that begins with the singer's own name. They do now, a name such as ようこ included.
- **A section with no words is not sung on the vowel before it**: a Coda with notes and no words, right after the last chorus, was sung "u— u—" — the chorus's last syllable held on. A voice carries a vowel only as far as its section, or into a section that has words of its own; the wordless one is played by the part's instrument.
- **After `staff` and after `lyrics` in a score the list holds the singers the file names**, beside the parts and the tracks: `staff carol` is the staff of what carol sings, `lyrics carol` her words. A score with singer lines of its own now prints a singer with the words those lines say.
- **The text over a voice's button in the practice menu is short**: who sings what on which part (`carol (SEVEN) sings words on lead`), and no more — "its voice, on or off (the part button beside it is its instrument)" is gone.
- **The practice menu calls a named singer by her name**: `singer carol female "neutrino/SEVEN" sings …` is the line "carol" in the metronome's menu, not "SEVEN"; hovering says the voice (`carol (SEVEN) sings words on lead`). A line that names nobody goes by its voice, as before.
- **`singer` is offered on a new line of a score, under a staff or a row too**: the list under `lyrics words` or `staff lead` held every item but that one.
- **A singer's name is coloured as a part's name is**: on her own line, and in a score's `staff carol` and `lyrics carol`. A name no singer and no part has stays plain beside its error.
- **A harmony can be written out as a part, for a voice and for an instrument**: on a named singer's line the light bulb offers "Write carol's notes out as a part"; "Lily#: Write a Harmony Part…" in the command palette asks which part, how far (a third, a sixth … above or below along the key, an octave), which sections and the new part's name. The part is written beside the one it follows, to be mended by hand where the interval is not the note.
- **A singer has a name, and a score prints what the singer sings**: `singer carol female sings on lead up 3 in Chorus`, then `staff carol` in a score — the preview shows carol's staff under the lead (the Chorus a third above along the key, rests where she does not sing) — and `lyrics carol` for her words under it. `score carol { staff carol  lyrics carol }` is her own sheet. Play sings the staves the score shows.
- **Ctrl+wheel on the preview zooms about the pointer**: the place under the mouse stays under it. On a lower page of a long score the view slid back toward the pages before.
- **Where nobody sings a section, the part's instrument plays it**: a part with a singer line is a voice, its instrument off — so `singer … in Chorus` alone left the verses silent. A section none of the part's voices sings is now played on its instrument, in the preview, in an exported WAV / MP3 / MP4, in a proposal's Play and in `lysc wav --singer`.
- **A video of a one-page score is that page, not the sheet**: an MP4 of a short song was the whole paper, white above and below the music. A score of one page now takes the page's own shape, cut under its music as the PNG is (the SVG already was); a score of several pages keeps the paper's.
- **"Name these words on the part"**: the part's own `lyrics NAME` is the standard place to say whose words they are — `part lead { instrument soprano  lyrics words }`, after which `singer female sings on lead` needs no name. On a singer line or a lyrics block's head whose part does not say it, the lightbulb writes it into the part's header; in a file written by part, with the header's properties before the first section. Files that say it only by a score's row or a singer line's `on` work as before.
- **`with transpose 3` is refused and no longer sung**: it harmonised by semitones, out of the key. Red where it is written, with what to write instead (`up 3`, `octave -1`); the list after `with` does not offer it, also with a Cantoria that still does.
- **`transpose 3` on a singer line is an error, not the piece's transposition**: without `with`, the rest of the line was read as the file's own `transpose`, in silence. The message says what to write: `up 3`, `down 6`, `octave -1`.
- **Who sings which sections, and a harmony, are written on the singer lines**: `singer "a/b" sings words on lead in Verse Bridge` sings only in those sections; `… up 3 in Chorus` comes in a third above, along the key, in the Chorus; `… octave -1` an octave below. Several lines on one part sing together — this section A sings, this one B, here C comes in above — and Lily# moves the notes, so every engine sings it alike. `up` / `down` take 2 to 15, a note outside the scale is answered with the scale's own note. The editor lists the words, their numbers and the sections after the part, and Ctrl+Shift+↑ / ↓ move the numbers. NEUTRINO's `transpose` setting is no longer offered: it moved every note by semitones whatever the key.
- **The number after `with transpose` steps with Ctrl+Shift+↑ / ↓, and the setting is sung**: `transpose` is also one of Lily#'s own words, and the singer line stopped at `with` — an error, and the notes of the whole piece moved by the number instead. A setting may now be named by any word.
- **After `with transpose ` the values are listed**: from the least to the most the voice takes — every semitone for `transpose`, about a dozen round steps for `breathiness`, `gender` and the rest — opening at the value that changes nothing. Choosing a setting's name opens the list by itself; inside a note's `@sing(…)` the numbers stand before `default` and `to`. Ctrl+Shift+↑ / ↓ move the number finer from there.
- **The list after `with` says whose settings it is**: each line of it carries the engine of the voice the singer line sings with (`neutrino`, `diffsinger`). A line that names no voice is listed the settings of the voice that sings it — found by the words' language and the part too, as the score's own voice is.
- **A singer line's `with` and its settings are listed alone**: after `singer "…" sings words on lead ` the list is `with`, and after `with ` the settings the voice takes. `part`, `section`, `title` and the rest of the file level's words stood over them; the same was true of the music's words inside a note's `@sing(…)`.
- **Ctrl+Shift+↑ on a singer line's `male` writes `female`, and ↓ on `female` writes `male`**: on `singer male sings words on lead`. The keys stop at either end. On a line that names a voice the keys on that word used to step the voice; in the name they still do.
- **A score takes a text, written as Markdown**: at the top level, the lines between ```` ```md ```` and ```` ``` ```` are printed under the title — paragraphs, `**bold**`, `*italic*` — and ```` ```md end ```` prints them under the last system. Nothing between the fences is Lily#, so a brace or `//` there is only text. The lines break by themselves, Japanese between its characters. Inside `score { }` a fence replaces the file's text for that score, and an empty one leaves it out. Spaced as LilyPond spaces a markup before and after a score (measured on 2.26.0); `fonts { md … }` sets its face and size. A heading, a list, a table, a code block and an image are read and not drawn yet, and say so where they are written (LYS4058), as does a text written in a section.
- **The step keys on an inversion reach every way to hold the chord**: on `Dm/A`, Ctrl+Shift+Down goes through Dm's shapes with D or F lowest too, not only those with A lowest — in a band the bass plays the bass note. `C/D`, whose bass is no tone of the chord, keeps D in every shape.
- **Ctrl+Shift+Down walks a chord's shapes up the neck, and Up comes back**: the usual low shape is the top of the list. On a name with no shape, Down writes the usual shape; Up at the usual shape takes it away. It was the other way round, and the other way round from a chord's qualities and a value word, where Down was already the next one. Notes, tempos and the rest step as before.
- **A proposal's Play sounds in the proposal itself**: it no longer needs the preview — open, or clicked once since the window loaded — to be heard. The panel loads the sound font for itself while it is open, and with none (Linux with no font set) plays the plain tones the preview falls back on. With a MIDI output chosen, the port plays it, asked by the panel's host: no preview is needed for that either, and a port that is not there is said, the panel's own sound playing instead.
- **How a voice sings can be written on its singer line**: `singer "…" sings words on lead with breathiness 3 gender -0.2` — after `with`, a name and a value each, no commas. The names are the voice's own engine's: a DiffSinger voice takes what its model was trained with (breathiness, tension, energy, voicing as a change on what the voice does by itself; gender; velocity). After `with` the list shows what the line's voice takes, each with its range; a name the voice does not take is left out of the singing and said in a warning. Write nothing and the voice sings as it does. Needs a Cantoria newer than 0.4.0.
- **A setting the voice does not take is marked where it is written**: a name the line's voice does not have, a value out of its range, a name that is none of the setting's, on a note a setting that is one value for the voice or a glide of one that is one value a phrase — a warning under the word, a moment after you stop typing, with what the voice does take. A NEUTRINO voice's `transpose` may be written on a note too: it steps where a phrase begins.
- **The numbers of how a voice sings step under Ctrl+Shift+↑ / ↓**: on `with breathiness 3` or `@sing(breathiness 3)` the number moves by one of its last written place (3 → 4, 0.2 → 0.3; ten of them with PageUp / PageDown), the sign following across 0, and the voice is sung anew. A NEUTRINO voice's two settings are listed too: `transpose` (sung as if the key were shifted) and `support` (another NEUTRINO voice, its names in the list).
- **A singer line's settings are heard**: put the caret in the line's `with …`, or step one of its numbers, and the voice says its short phrase as the line has it sing (`with transpose 3` is heard three semitones up). Only the last of the values a step runs through is sung; nothing is said while the score plays.
- **…and inside the music, on a note**: `c4@sing(breathiness 6)` holds from that note on, as a dynamic does, until the next one for that name; `@sing(breathiness default)` gives it back to the singer line's value; `g2@sing(breathiness to 9)` arrives at 9 with that note, gliding from where the value before was written — across notes and rests alike. The same names as after `with`, no commas. Inside `@sing(` the list shows the settings that can change inside the music, and `default` and `to` where a value goes.
- **`@vibrato` on a sung note — a trial**: a DiffSinger voice sings the note with a vibrato, 25 cents each way unless `@vibrato(40)` says how far, at the voice engine's pace unless `@vibrato(40, 6)` says how many swings a second. It is heard, not drawn; the other engines, the instruments and the MIDI ignore it. Needs a Cantoria newer than 0.4.0.
- **The bar of a voice being prepared begins empty and is full when the voice is ready**: it was counted on the whole score and on every voice of it, though the engine keeps each phrase it sang — after an edit it sings one phrase, and the bar stood a tenth full when the voice landed, or began half full because another voice was there already. It now counts what has to be sung anew, by the engine's own word (a Cantoria newer than 0.4.0; with an older one the bar is the estimate it was, but no longer counts the voices that were ready).
- **A chosen voice's phrase no longer comes out over the song**: a voice taken for a `singer` before the preview had been clicked said nothing (a page's sound waits for a click on it), and its phrase was then heard at the next Play, on top of the score. A phrase that cannot sound when the voice is chosen is now dropped; the status bar still says to click the preview once.
- **Ctrl+Shift+↑ / ↓ on a `singer` line's `sings` switch its lyrics**: with the caret on `sings` or on the name after it (`singer "…" sings words on lead`), Down is the next of the file's lyrics and Up the one before, then `hum` and `solfege`; the voice and the part stay, and the preview sings the new words. On the voice's name the same keys still walk the voices.
- **Taking a voice for a top-level `singer` goes on to its words**: the name is closed, ` sings ` is written after it, and the list opens again with the file's lyrics; the lyrics taken write ` on ` and open the list of parts. The whole line — `singer` → a voice → the lyrics → the part — is taken from lists, with no word typed between. The voice is heard as before. A `singer` line that already has its `sings`, and one in a score or a part, keep the caret in the name.
- **A hairpin carried over a line break stands in its own system**: the piece after the break was placed from where the staff stood in the system before. Under a chord-name row, whose height differs from system to system, a crescendo's second piece was drawn through the chord name (and into the lyrics above) instead of on the line of the dynamic ending it. A text spanner carried over a break is mended with it.
- **A score scrolled away while it plays stays where you put it**: the view follows the notes sounding until you scroll — by dragging, the wheel, the scroll bar or a key; before, it jumped back the moment the drag was dropped. From your first scroll the view is yours, and a small **Follow** button shows at the foot of the score, with an arrow towards the music once it is out of sight: it scrolls back and follows again. The next Play follows again too. In the preview and in a proposal's panel.
- **A voice that is ready while the score plays comes in at once**: Play never waited for a voice still being sung — its part played on its instrument, to the end. Now the voice takes over at the next note it sings, the instrument giving way there and the other parts playing on. On a selected stretch or a loop, on a MIDI output, or with no sound font, the next Play sings as before. A **singer changed while the score plays** takes over the same way: the new voice comes in at its next note and the one that was singing stops there — it used to sing on to the end of the Play.
- **A proposal's Play sings**: with a singing voice set up (the Cantoria extension), the words of the proposed score are sung in the proposal panel as the preview sings them. A proposal that leaves the sung part as it is has its voice at once; one that changes its notes or words starts on its instrument while the voice is sung, and the voice comes in at the next note it sings once it is ready (the panel says so). On a MIDI output the instruments play alone.
- **A proposal opens over the score's preview**, a tab in the preview's column, where a preview is open — it used to open a column of its own beside it. Its Play still sounds through the preview underneath.
- **The grammar Copilot reads begins with its contents**, a line a part, and says that a change to a score needs only the parts that hold what the score itself does not show — to add a strings pad, Copilot had read all fourteen parts, over a minute of a three-minute answer.
- **`#readChords` names a part's chords from every part's notes**: a guitar that leaves the root to the bass is read as D7, not as the F♯dim its own three notes spell; the part asked decides which bars are answered. Where no part sounds a root, the name is as heard, and a diminished triad is offered its other reading (a dominant seventh without its root).
- **`#readChords`, read for a part, lists each chord as the part writes it** (`Bb = <bes, f bes d' f'>`, 11 places): the text Copilot's edits replace, so the part need not be read again to find it.
- **`#chordVoicings` says where on the neck a progression lies** ("These shapes lie in frets 2–6: the low positions"), and how to ask for a higher position — asked for high chords with no fret named, Copilot wrote low ones and called them high.
- **`#chordVoicings` says when a progression's shape lies outside the register asked**, on that chord's line, and prefers a shape inside it; where the register holds none on those strings, it says so once and what to ask instead.
- **A better default sound: Lily# brings the Lily# Sound Font (MuseScore General) extension with it** and plays through its MuseScore_General sound font instead of the computer's General MIDI bank. The font is an extension of its own, so that it is downloaded once and not with every update; remove it if you do not want it, and Lily# plays the computer's bank as before.
- **`#writePart` writes music by place**: Copilot names the part and the section — and the bars, if not all of them — and gives the new music, without copying the old; several parts or sections go in one call, a singing part's words with its notes, and a new part with its staff in the scores. All of it is placed or none, with every problem said at once; a new warning goes back to Copilot once before you are shown the change with it. You accept or reject it beside the score, as any proposal.
- **Copilot's edits can keep to one part**: `#proposeScore` takes `part` beside `edits`, and then changes that part's text alone — the same chord in another part is left, so Copilot need not read the whole score to make sure. `#readChords` says to read one part (`parts`) when one part is being rewritten.
- **A proposal's Play says why it is silent**: the preview plays it, and a preview not clicked since it opened may not sound. The panel now says to click the preview once, at every silent press; before, only the status bar said so, once.
- **Add Chord Track keeps the chords you name**: an `@chord(…)` on a note, or the chord an `@diagram(…)` shape sounds, stands in the track it writes, where it used to be read from the notes alone ("from the melody only" still harmonizes anew). The command and `#readChords` read a score the same way.
- **`#readChords` reads a score's chord progression**, section by section as a `chords` block, with the form and each part's range — for Copilot to arrange from, instead of naming the chords from the notes itself. A chord the score names stands as written (a `chords` row, an `@chord(…)`, the chord an `@diagram(…)` shape sounds); the rest is read from the notes, and the answer marks which is which. `parts` reads some parts alone.
- **Copilot changes a score by edits, not by writing the file again**: `#proposeScore` takes `edits` — a chord, a bar or a line as `#readScore` shows it, and what replaces it; `all: true` changes every place it stands. Revoicing eight chords in thirty places of a 435-line score was the whole file written again, three minutes of a twelve-minute answer.
- **`#readScore` reads one part alone, and a long score in pages**: `part: "gtr"` answers that part's block, its music in each section and the phrases it calls; a longer reading comes in pages small enough to be read in the answer, where a 12 KB score went to a temp file and was read back piece by piece.
- **`#chordVoicings` answers a progression one shape a chord**, the same wherever the chord comes, in a few frets and full where it can be; and asked without the root (`omitRoot`), a triad — two notes without it — keeps its root in an upper voice on the upper three strings, as a band's guitar plays it, while seventh and ninth chords leave it out: one call answers a song of both.
- **`#chordVoicings` takes a progression**, shapes without the root and shapes from a fret up; its diagrams are written as `@diagram( )` reads them.
- **A staff with lyrics under it shows its dynamics and hairpins above it**, where the words leave room. `.down` after `@` sends a mark back below, with the marks after it on its line, and `.up` / `.down` are offered on a hairpin as on a level.
- **Ctrl+Shift+Up and Down on a chord diagram also offer the guitar's four highest strings**, inversions included, as a band's guitar plays them (`xx2553` for C, `xx3231` for Dm). A shape another one offered already holds is not offered again (A minor's upper-string shapes all are), and the default diagram is the same.
- **#chordVoicings takes the strings to play** (`strings: "1-4"`): a band's clean guitar finds its chords on the upper strings, inversions included.
- **Copilot's composing hears when a band's electric guitar strikes its chords on the low strings**, and the guide puts a clean guitar's chords on the upper strings.
- **Copilot's composing hears of notes outside the key that lead nowhere**, and of variations shorter than their theme. Until now only the review told of the first.
- **An MP4 takes the shape of its paper**: a score on wide paper makes a wide video, 1920 × 1080 for 16:9, where it made an upright one with white above and below. A4 upright stays 1240 × 1754.
- **A note struck at `@niente` is heard in the preview**: it plays as softly as `@pppp`. A last chord written `@decresc … @niente` made no sound.
- **A panel dragged to the edge of the preview keeps its layout**: the practice and range panels narrowed as they neared the right edge, and what was in them wrapped.
- **The step keys walk a `language`**: on the word `language` or on its name, at the top of a file or on a lyrics track, Ctrl+Shift+Up and Down go through japanese, english, chinese and korean.
- **A click in the editor is silent while the piece plays**: the caret landing on a note or a `singer` no longer sounds the note or says the voice's phrase over it. Typing and the step keys sound as before.
- **The samples of voices are sung again**, so that VOICEVOX's male voices are heard as the Cantoria of this date sings them.
- **The practice menu's voice lines follow the text**: rewriting a `singer` line left the open menu showing the old voice until it was closed and opened again.
- **A voice being sung for an older text gives way to the newer one**: the engine finishes the phrase it is on and goes on to the new text, keeping what it has sung, where it used to finish the whole voice first. Pressing Play starts the new text without its rest. Needs the Cantoria extension of this date or later; an earlier one finishes the voice as before.
- **A voice's sample is sung in the octave its `singer` line says**: high on a `singer female` line, low on a `singer male` line. On a line that says neither it follows the voice's gender, and a voice that says none is heard low.
- **One lyrics track sung on several parts is a voice on each**, also where the score prints it under only some of them: a choir of four sang as one, and the practice menu listed one.
- **Each voice's line in the practice menu shows a progress bar while it is being sung**, as the Play button does.
- **A `singer` line is coloured whatever its voice is called**: a name with a `/` (`"neutrino/NAKUMO"`) left the whole line plain. `singer`, `sings` and `on` take the colour of `form` and `score`, `male` and `female` the colour of a value.
- **`@shiftOff`** is offered after `@`: it keeps a note of a third or later voice in the first column.
- **Each voice's line in the practice menu carries the Play button's microphone**: grey with nothing prepared, pulsing while it is sung, blue when ready, in the error colour when it cannot be. The marks `…` and `✓` are gone.
- **The practice menu names who sings**: a voice's line reads `MERROW`, `MERROW + TIGER`, or `MERROW (sop)` when one voice sings several parts. Hovering says what it sings. Words no `singer` line sings have no line.
- **The `singer` list says when no voice is installed**: its first line says what is missing (Cantoria, or an engine), and taking it installs Cantoria or offers the folders of NEUTRINO, DiffSinger and VOICEVOX. A notification says the same once a session. Voices installed and none singing the words' language: it says what they sing and what would sing it.
- **Only a `singer` line sings**: on Play the status bar says once which parts' words are printed only, and how to write the line. Completion takes `singer`, then the voices, `sings`, the words, `on` and the part.
- **The composing guide says who sings, for any song**: how a `singer` line is written, and how to ask `#listVoices` for the names this machine has.

## 0.16.0

- **A staff with no notes yet shows its bars**: beside a chord track, an empty part's staff draws the track's bar lines, and the empty bars that end a track are drawn.
- **The icon's clef is LilyPond's**: the treble clef is now drawn from Emmentaler, and the icon is sharper at 256 pixels.
- **The scan reader is now Calamo** (`yotsuda.calamo`, formerly Lily# Scan Import): the offer to install it, and its update, name it so.
- **Lily# offers to install Cantoria** when a voice is asked for and the extension is not there (the `singer` list, hearing a voice, the step keys, or Play on a score naming a singer), once a session. Lyrics alone say nothing.
- **`treble^8` stands above `treble`** in the clef list and on Ctrl+Shift+Up. The list still opens on `treble`.
- **Choosing `singer` leaves the gender open**: it writes the word and a space, and the list that opens holds `female`, `male` and the voices.
- **#listVoices**: Copilot's chat can ask which singing voices this machine has, by provider, gender or language, before writing a `singer`.
- **An English voice says "Hello, how are you?"** when chosen, five syllables on the notes of the Japanese phrase.
- **A voice heard from just past its closing quote says the words' language**: on an English line it says hello wherever on the `singer` the caret is.
- **Several voices can sing one part**: `singer "neutrino/MERROW","diffsinger/TIGER"`. After a comma the voices are offered again, and the completion and the step keys change only the name the caret is on.
- **`singer ` completes before any quote**: the space after the word opens `male`, `female` and the voices that sing the words; a voice goes in with its quotes.
- **VOICEVOX voices**: a running VOICEVOX's singing voices are offered on Japanese lyrics, each heard by its own sample.
- **The preview sings the words the score names**: with two lyrics tracks on one part, the one the score places sings, in its own singer.
- **A red microphone says why**: hovering it shows the error at once, a line for each part, and the words appear even if it turns red under a resting pointer.
- **A DiffSinger voice sings English**: a voice with an English dictionary is offered on English lyrics as well as Japanese ones, sings a word written in syllables as one word, and says "hello" when chosen on an English line.- **A score can say who sings, and the editor knows who can**: `singer "…"` on a part, a lyrics track or a score's row; between the quotes the completion offers only the installed voices that sing the words' language. A lyrics head goes on after any clause: `lyrics words sings sop ` offers `singer` and `language`, and taking `singer` opens the list of voices at once. On a `singer "…"`, Ctrl+Shift+Up / Down step through all the voices, by name, and Ctrl+Shift+PageUp / PageDown go to the first voice of another engine; the chosen voice says a short phrase in the preview, kept on disk so it comes at once the next time. The caret or a selection arriving on a `singer` hears its voice the same way. Up goes up the list and Down down it, and neither the voices nor the providers go round. `singer male "…"` and `singer female "…"` leave out of the list and the keys the voices that say they are the other gender. `singer male` with no name lets each machine pick the voice. A thin bar under Play, running in to the microphone, shows how far the voices are while the engine sings them (an estimate: the engine says nothing until a voice is done).
- **The language of the lyrics completes**: `language ` at the top of a file and in a lyrics track's head offers `japanese`, `english`, `chinese` and `korean`.
- **A voice sings alone, and an instrument can sing along**: the part's button is the instrument's and the `♪` is the voice's, each on its own — what sounds is what is on. A part the score only sings has its instrument off by default (the voice sings; the instrument stands in while the voice is not ready); press its button and both sound. With the part off and its `♪` on, Play and the exports give the voice by itself (they gave silence).
- **The practice menu lists every singable lyrics of the file**: whatever score is shown, a `♪ part` row for every lyrics track that can sing — the score's own first (on), then, in italics, the ones the score does not sing (off until pressed; pressed, the voice sings in the part's instrument's place, in Play and in the exports). *Reset parts* turns them off again.
- **No microphone on a file with no lyrics**: the microphone never actually hid — its style beat the hidden attribute — so it kept the look of its last state, the grey pulsing of a voice being named, on every file with no lyrics. It hides now. Also: a late word about a part the score does not sing is dropped on both sides, the grey placeholder gives up after ten seconds, and the Lily# Extension output says what each ask for the voices found.
- **The practice menu follows a change of score**: with the menu open, switching the score (or the file the preview follows) kept the last score's parts in the list; the list is rebuilt for the score shown.
- **Two resets under the practice menu's parts**: *Reset parts* puts the part selection back to the score shown (nothing muted, the parts it leaves out off, every voice sung — the toggles are kept by name across files, so this is also the way back from a part silenced in another file), *Reset faders* puts every fader at 100 %.
- **A volume fader beside each part in the practice menu**: to the right of every part, sung voice and left-out part, a slider from 0 to 200 % (a note's velocity stops at 127). It shapes Play, the MIDI output and the WAV, MP3 and MP4 exports alike (the export's message says "alt at 50%"); an instrument's slider scales its notes' velocity, a voice's its level in the mix, and 0 silences it. A slider that is not at 100 % shows its number beside it, and a double-click puts it back to 100 %.
- **The practice menu lists every part of the file, whatever the score shows**: the parts the score leaves out are listed in italics, off until pressed, for the first (default) score too — they were listed only while another score was shown.
- **The Explorer's Export as WAV, MP3 and MP4 sing**: the right-click (and palette) export of one or more files wrote the instruments alone while the preview's Export button sang; both carry the voice now, for files the editor never opened too. And a voice with no count-in came in 0.3 s late in every export since the first consonant's room was added; it is on time.
- **The microphone goes when the lyrics row goes**: with the row commented out while the engine was still singing it, the engine's late answer lit the microphone again; a voice of a part the score sings no more is dropped now.
- **A melody the score does not draw is sung**: with `score { staff m2  lyrics verse sings melody }` the page shows the accompaniment and the words only, and Play now sings the melody (the practice menu lists `♪ melody`; its instrument stands in until the voice is ready). The melody used to be silent there.
- **Play Current Measure (Alt+M) sings the measure**: with a sung part, Alt+M played the bar's instruments but sang the piece's first bar; the voice is now cut to the bar, as a Play with bars selected cuts it.
- **The sung voice follows your edits, and the microphone tells the truth**: after each edit the preview learns which parts' voices are of the old words and drops them (a Play meanwhile plays the instrument, never the old words); the microphone over ▶ is grey and still while a voice is not sung yet, pulses only while the engine is actually singing, and turns blue when the voice is ready. The engine is asked about a second and a half after you stop typing — never under the keystrokes, and at most once per pause — or at once at Play; a voice it sang before comes back at once (an undo). A new setting, `lilysharp.playback.singerPrepare`, can leave the singing to Play (`onPlay`) for a slow engine. A syntax error leaves the voices as they were, an engine that does not answer in two minutes is reported, and the microphone no longer pulses for ever over nothing.
- **The first syllable's consonant is sung whole**: a singer places a word's consonant before the beat, and the voice rendered from the score's very start had it cut off — かえるのうた's opening さ sang as た. The score now goes to the engine with 0.3 s of room before its first note, and a Play from the top lets the instruments wait the few hundredths of a second the consonant takes (a count-in already makes room); WAV, MP3 and MP4 exports begin that much earlier for the same reason.
- **Switching files no longer sings the previous one**: a Play right after a tab switch (or a change of score) sang the last file's voice over the new notes when the parts shared a name; the voices are dropped the moment the preview turns to the other file, the microphone goes grey (preparing) and the new file's voice is asked for at once, so a Play meanwhile plays the instruments and the voice joins once the microphone is blue.
- **A part whose notes touch is sung**: the score handed to the singing engine rounded each note's start and length apart, so at tempos whose sixteenths are repeating decimals (132) the next note began a ten-thousandth before the last one ended, and the engine refused the part ("note 22 at 6.364 s: starts before note 21 ends") — 雪やこんこ played its melody on the instrument. The ends are rounded now, so touching notes stay touching; `lysc wav --singer` the same.
- **The preview says where the sung voice stands**: a small microphone over the corner of ▶, grey and pulsing while the engine sings the lyrics, blue when the voice is ready for Play, red when a part will not be sung (the reason in its tooltip); the practice menu's `♪ part` toggles carry the same sign (`…`, `✓`, `⚠`). Nothing is shown when the score has no sung voice. A click on it is a click on ▶.
- **A reading in the lyrics is coloured**: the kana of `漢[かん]` as a string, its brackets as punctuation (the language's new reading syntax: the page prints the word, the voice sings the reading).
- **The sung voice follows the selected bars, the loop and the count-in**: it stops where the selected stretch ends instead of singing on to the end of the piece, each round of a loop sings the stretch again (the loop played the instruments alone), and after a count-in it comes in with the instruments.
- **Export as WAV, MP3 and MP4 carry the sung voice**: with the Cantoria extension installed, the exports sing every part the score sings, as Play does — at the practice menu's tempo, after its count-in, the voice in the instrument's place where the score does not also play the part (a video still lights those notes).
- **The practice menu lists the sung lyrics and the parts the score leaves out**: beside the parts, a toggle per sung voice (`♪ part` — on, the part is sung; off, its instrument plays in the voice's place); after them, in italics, the file's parts the score does not sound, off until pressed, so a part left out of the score can be heard against it. The exports and the header's length leave those out unless the menu turned them on.
- **The preview sings the lyrics**: with the **Cantoria Singing Voice** extension installed (`yotsuda.cantoria` — a separate project that carries the engine and drives your own NEUTRINO; it holds the voice and NEUTRINO's folder), Play sings every part a lyrics row sings — kana on each syllable — in time with the other parts, in the part's instrument's place (a staff with its words under it is a singer's: its instrument stands in while there is no voice, and a singer naming no instrument stands in with the General MIDI choir — in the `.mid` too; a staff of the same part with no words under it plays the instrument, so a part shown twice can sound both ways). The voice is rendered when the preview fetches its notes and kept; a Play that comes first plays the instruments. A loop, an AI candidate's notes and the exports are not sung yet. For developers, `lilysharp.playback.singer` names a `cantoria` program to run instead.
- **A score block's title is its own in the MusicXML export**: with several scores in a file, the title and composer of the last `score X { title "…" }` no longer reach the other scores' files; a score that restates neither keeps the file's header.
- **A chord row's bar is read in the meter of that bar**: a `time` written inside a section's music moves the bar's length and its slot grid from there, in the preview, the sound, the MusicXML and the LilyPond export alike. `G . A` under a 3/4 bar no longer warns LYS2009 or sounds a beat late.
- **A flat chord track in a book with no form follows its sections' pickup and meter** in the LilyPond export.
- **A chord row longer than the music goes on in the preview and the MusicXML**: the staves are padded with empty bars up to the row, as the sound already played them.
- **A grace run with `@cross` on every note is drawn on the other staff** of a grand staff, as LilyPond does; a run with `@cross` on only some notes is reported (LYS4020) and stays put.

## 0.15.0

- **Two voices' grace notes at one moment stand in one column**: each stood against its own note, and a second between them drew the heads on top of each other.
- **A beam keeps clear of a beam that starts after it**: two overlapping beams could run through each other. A note's own `@stemUp` / `@stemDown` in `voice { } { }` turns its beam.
- **A rest under a note a cross-staff beam moved to its staff clears the head, not the stem**: it went down to the beam and pushed the staves apart.
- **The preview answers a keystroke faster on a long score**: a 1000-bar score's floor went from 118 to 44 ms with beams and fingerings, 36 to 30 ms plain.
- **No more editing with the mouse in the preview**: dragging a note or a tempo, and the padlock, are gone; put the caret on the note and press `Ctrl+Shift+Up` / `Down` in the editor. A click on the preview still goes to its source.
- **A slur over notes moved with `@cross` stays by its own notes**: a staccato, dot or accidental on a moved note pushed it far below the staff.
- **A note moved with `@cross` shares the dot column of the staff it lands on**: two dots a second apart stood in the same space.
- **A beam keeps clear of the notes `@cross` moved onto its staff**: it could run through their heads.
- **A beam whose notes all moved with `@cross` is drawn as on that staff**: a concave beam came out sloped.
- **A note moved with `@cross` makes room for the heads where it lands**: a second's two heads overlapped and a unison hid one.
- **A `key`, `tempo`, `octave` or `override` in a tuplet takes effect**: each was dropped without a word.
- **A phrase, a `cue` or a `<< >>` in a tuplet is drawn**: the page left their notes out while the playback had them.
- **A `voice { } { }` in a tuplet is an error** (LYS1066): the page left its notes out. Write a tuplet inside each voice.
- **Voices at one moment share one dot column**: with three or more voices dots could land on one another, and a dotted rest's dot stood apart.
- **Nested tuplets stack as in LilyPond**: the outer clears the inner's bracket and number, where a fixed step let them cross. A single-note tuplet draws its number alone.
- **A tuplet of the same ratio over the same notes as the tuplet around it is drawn once**, as in LilyPond.
- **A `time` or `partial` in a tuplet is an error** (LYS1065): both were dropped without a word. Write it before the tuplet.
- **Two voices' clefs at one moment draw one**: the last one heard, where both were drawn on top of each other.
- **A tie crosses a clef change**: `c'1~ | clef bass c'1` drew no tie and warned that the pitches differed.
- **MusicXML import keeps a clef where it stands**: one inside a bar was read at the bar's head, and a change on one staff of a grand staff was lost.
- **The MusicXML export writes a clef where it stands in the bar**, not at the next bar's head.
- **A clef is the staff's, whichever voice writes it**: a `clef` in `voice { } { }` moved only its own voice, and one inside `tuplet { }` was dropped.
- **`@sfp`, as in LilyPond**: completion offers it, and `Ctrl+Shift+Up` / `Down` steps it among the accents, after `@fp`. MusicXML import joins `sf` and `p` set side by side into it.
- **`partial 8*5`, as in LilyPond**: a pickup no one note value spells. MusicXML import writes it.
- **A hairpin closed with `@!cresc` no longer answers for the next dynamic**: `c@f d@cresc e@!cresc | g@p` warned that the crescendo led to something softer.
- **A quoted blank lyric syllable (`""`, `" "`) takes its note and prints nothing**, so the next word stands on the next note. The MIDI export sings `verse 1,3 { }` on every play it covers.
- **A quoted lyric syllable is its words**: `"-"`, `"~"`, `"_"`, `"|"` and `"la-"` print those characters, and `"a"-` no longer prints its quotes.
- **A grace note takes no lyric syllable**, so the words of its bar no longer stand a note early.
- **The MusicXML and MIDI exports put each syllable where the page does**: `verse N { }` was written as the words "verse" and "N", a by-part track wrote nothing, and words past the last bar were lost. The MIDI sings `verse N` on the Nth pass of a repeat. A track the score does not place is no longer exported.
- **MusicXML import keeps each syllable on its note, and every sung part's words**: a note with no syllable is held with `~`, a slur over notes with their own syllables becomes a phrasing slur, and a syllable of several words is quoted. The MusicXML export puts each syllable where the page does.
- **MusicXML import declares a pickup with `partial`**, so bar numbers start after it and its parts carry no warning. The check no longer calls a voice opening on bar lines an overfull pickup, and a piece's short last bar may complete the pickup in another section.
- **MusicXML export keeps a tuplet pickup in one bar.**
- **`g1@cresc@!cresc` is a hairpin as long as its note**: the end written after the start spans that note, and `@!cresc@decresc` still ends one hairpin and opens the next.
- **A hairpin runs up to the hairpin that follows it**: `c@cresc d e@decresc f` drew no crescendo at all.
- **MusicXML import keeps the file's lines and notes**: hairpins end where they stop, a pedal ending in `discontinue` is released, an "una corda" with no "tre corde" stays words, a line over a repeat sign ends before it and starts again after it, grace notes at a bar's end lead to the next bar, and a tie on some of a chord's notes stays on those notes. A slur or a tie Lily# cannot write (between two voices, a tie over other notes or between two spellings) is dropped and the import report says so.
- **MusicXML export writes every voice's marks, once**: a later voice's dynamics, hairpins, pedals, octave lines and words were lost, a `repeat tremolo` wrote its marks on every pass, and a hairpin ending with `@!cresc` stopped a note early.
- **`tuplet 3/2 bare { … }` draws a tuplet with no number and no bracket**, the notes, beams and sound the same; `Ctrl+Shift+Up` / `Down` on the word `tuplet` write and take away `bare`. Completion offers `bare` after the ratio, and `tuplet bare` among the music items. In the LilyPond and MusicXML exports too, and read back from MusicXML.
- **A score's own `transpose` moves all of it**: `score x transpose d` moved its notes and key while its chord names, `@chord`s and sound stayed, and the MusicXML export moved nothing. A named `diagram(…)` item draws the moved chord. The LilyPond export's chord names too.
- **`Ctrl+Shift+PageUp` / `PageDown` on a named `@chord(…)` or `diagram(…)` walks the seventh chords of the key**, as on a `chords` row entry: in C major `@chord(Cmaj7)` → `@chord(Dm7)`, and a named `diagram(…)` or `chord(…)` item the same; a shape with no name moves nothing on this pair, an `@chord(x32010)` as a `diagram(x32010)`.
- **A click on a chord's note goes to that note**: the upper half of a lower note used to go to the note above it.
- **The Range and practice panels come to the front when clicked or opened**: the practice menu always stood in front.
- **The practice menu stays open beside the score**, as the Range panel does: its × and its button close it, no longer a click outside or Esc.
- **The Range and practice panels drag up behind the header**, which stays whole, keeping as much in sight under it as at the other edges.
- **The metronome button matches the Range button** in the preview's header: the same size, a solid icon, pressed in while its menu is open, and no ▼.
- **Two notes of a chord on one string warn** (LYS1063): the tab drew both on one line.
- `[engraving]` **One pitch twice in a chord warns** (LYS1064), and beside a second it is drawn as one head: in `<a b b>` a b lay on the a.
- **The typing aids read `es`, `as`, `eses` and `ases` as notes**: they were typed as pressed.
- **A beam typed at the head of a bar**: `c8 d | e|` + `[` is `c8 d | e[| f]`. The note's length was not read from the bars before it.
- **Typing on `chord(F#)`**: a digit or a dot on the word `chord` or `diagram` is its length: `c|hord(F#)` + `8` is `c|hord(F#)8`. In the parentheses keys are typed as pressed.
- **A slur reaching the next line no longer indents it**: `c4( |` with its `)` on the next line pushed that line right.
- **`<` and `[` inside a note no longer split it**: `c|is4` + `<` is `<cis|>4`. `[` on a quarter or a rest changes nothing and says why, where `c[4` and `c4[]` were an error and a mark that drew nothing.
- **Selected staves go into a group**: select `staff` rows in a `score`, press Ctrl+Space and pick `grandStaff`, `staffGroup`, `choirStaff`, `condensedStaff` or `combinedStaff`.
- **`#` writes the sharp**: typed on a note it goes into the name, `c4` to `cis4`, and against a flat it cancels one. `c#`, `bb4` and `ab4` now say which pitch was meant, and Ctrl+. writes it.
- **`cb` warns in a part with no drums**: it is a cowbell, and C flat written that way used to pass in silence. Ctrl+. writes `ces`.
- **Typing in a chord**: on a note inside the brackets a digit, a dot, `(` and `[` are the whole chord's: `<c e g|>` + `4` is `<c e g|>4`. They used to write `<c e g4>`, which does not compile. A digit after a space is still a scale degree.
- **Selected notes take the mark**: `(`, `[` and `<`, or `)`, `]` and `>`, over selected notes write `c4( d e)`, `c8[ d e]` and `<c d e>4`, not `(c4 d e)`, where no slur was drawn. One undo takes it back, and the note after a new chord keeps its pitch.
- **Ask Copilot's chat how to write Lily#**: it teaches a stage at a time, from the most useful operations to the advanced, in your language.
- **Composing in the chat**: a compiler warning the AI's last revision brings goes back to it once more.
- **Composing in the chat**: a hymn's parallel fifths and octaves go back to the AI, and a piece with no dynamics is told; an alto and tenor moving with the soprano are left alone.
- **Closing a preview stops its playback on the MIDI output**: the output went on sounding after the preview was closed.
- **The sustain pedal sounds**: `@sustain` plays in the preview, MIDI out and the exports, on all the staves of a grand staff. It was only drawn until now.
- **Composing in the chat**: a melody that only breaks chords in one note value goes back to the AI once more.
- **Composing in the chat**: notes before the first level are told. A section with its label hidden (`~A`) is read as played by the review and the checks. An intro or a coda may keep the accompaniment's figure.
- **Composing in the chat**: the checks on a tune's rhythm leave out an intro, an outro or a coda, so a short ending no longer hides a tune poured into one rhythm.
- **Composing in the chat**: the AI is told to write the pedal under a piano's broken chords and a quiet tune. A last chord's fermata no longer counts as one bar more in the review and the checks.
- **Composing in the chat**: a mistake the AI's last revision makes goes back to it once more before the piece is written. A piano with no level until its last section is told so, and a left hand near the right is no longer called "into the melody" when a flute or a singer has the tune.
- **Composing in the chat**: a piece that only goes round its form to fill the time goes back to the AI, flute and piano as well as a band, and the review no longer praises it for its length. The guide says what a variation keeps of its theme.

### A chord track written at the top level plays

- `chords prog { C | G7 | }` outside any section played nothing, and every part started that many bars late. It now sounds from bar 1, as the page draws it.

### Ask Copilot's chat to review a piece

- **`#reviewScore`** reviews the score open in the editor, as music. The chat says what the piece does well, then what to look at: where it is, why it matters, and when it would not apply, in plain words for a beginner. It changes nothing unless you agree to a fix.
- The review reads the key too: a forgotten key signature, a note outside the key that leads nowhere, and a chromatic passing note spelled against its direction. It reads the chord symbols too: what a chord outside the key is doing there, and a question when one seems to have no job.
- **Lily#: Review Score** does it with no AI: the points go in the Problems panel, each saying why it matters and when it is fine, until the score changes.
### An ottava's line can be a wave

- **`layout { ottavaLine wave }`** draws an ottava's line as a wave with no hook, as in old prints. The default stays dashes and a hook.

### A tie on one note of a chord

- `<c f d~>8. <c f d>16` ties the d alone: the other notes sound again.

### An ottava no longer prints through the title

- A first system's "8va" now stands clear under the title, and an "8vb" under the last staff has its room on the page.

### A rest no longer stands on the next system's stems

- A rest that another voice pushed out of the staff now keeps the system below clear of it.
- A score of one staff prints its part's short name from the second system on.

### What the check still finds is said by Lily# itself

- **A piece the chat writes with points left from the check brings up a notification** with their
  count and **Show Log**, which lists them, whether or not the chat tells you. The check also tells
  a piano under singers that only holds, and takes a section named chorus for the chorus however
  often the form plays it, and tells a tune standing under its own chords. Compose with AI's guide
  writes a named style's rhythm first (a bossa nova's two bars among them, `4. 4. 4 | r4 4 r8 4. |`,
  and a guitar alone with its tune over the fingers and the thumb under them). The check no longer
  takes a guitar's thumb for the tune.
- **A new piece with eight or more chords no hand can hold goes back to the chat** until it can be
  played, where it was written in with a warning.
- **A tied stroke sounds once.** A chords row playing a `strokes` part no longer strikes again where
  a stroke's tie lands.
- **The preview's loop plays a chords row's strokes as written.** It kept only each chord's first
  stroke and closed up the time.

### A written-out verse says its number once

- **The preview prints a verse's number where the verse begins**, written out or stacked, not again
  at the head of each line it runs on to; words with no `verse` have no number.
- **Copilot's chat is told to call `lilysharp_proposeScore` directly**, not through a canvas
  action, which asked "Allow tool call?" for nothing. Compose with AI's check also tells four-bar
  phrases that keep one rhythm for each bar's place, and a chorus sung three times unchanged; a
  song's lines cut to one count of notes a bar, and a chorus opening on another section's first bar;
  a choir's parts in octaves or crossing, an inner part of leaps, and voices singing bars with no
  words. Copilot's chat is turned down when two singers double each other for a fifth or more of
  what they sing.

### Chord diagrams clear the staff under them

- **A lead sheet with diagrams and section labels goes on to a second page** instead of being
  pressed onto one, where each diagram ran into the staff below it.

### A tune against its chords is turned down

- **Copilot's chat is turned down every time its tune stands against its chords** — eight notes
  or more held on the beat a semitone from the harmony — as it is for a bar that does not add up;
  it had kept twelve "as colour". Compose with AI's check also tells a tune whose every phrase has
  one rhythm, or ends the same way, a song's chorus that opens with the verse's phrase, a peak
  spent in the first phrase, sections closing on one lick, and a song too short for its words.

### A word lost from the page is turned down

- **Copilot's chat is turned down every time its piece drops a syllable** (LYS4001: a syllable with
  no note to sing it on), as it is for a bar that does not add up: the words are asked to be given
  as many notes as they have syllables. Until now the warning was told once and the piece written
  with the word missing. Compose with AI's check also tells a singer who never breathes (16 bars
  or more in a row without a rest).

### A piece composed in the chat opens once, finished

- **No candidate panel over a piece the chat just composed.** Copilot's chat sometimes proposes
  its new piece a second time, unasked, right after Lily# wrote it into the editor; the file was
  no longer empty, so the second proposal opened the candidate panel beside the piece. Now a
  proposal for a piece the chat itself just wrote, while its text is as written and nothing has
  been said in the chat since (the Copilot session log says), is written into the editor again
  in its place: only the final piece opens. A change asked for in the chat afterwards is still
  proposed on the panel.

### Verses are `verse N { … }`

- **A verse's words are `verse 2 { … }` inside the lyrics**, not `[2. … ]` (which read like a
  form's repeat ending and is an error now, LYS4003). The lyrics-body completion offers
  `verse 1 { }`, `verse 2 { }`, `verse 1-2 { }` and `verse ~1 { }`, and the `verse N {` head
  is coloured. The preview prints a written-out second verse on the first line under the
  staff with `2.` before it, instead of an empty first line over the words.
- **Copilot's chat knows the spelling**: the grammar guide it reads answers "add a second
  verse" with `verse N { … }` and "make the chords strum" with `strokes` and `plays`, and
  Compose with AI's recipe for a song to sing and play writes its verses that way.

### A chord row strums: `strokes` and `plays`

- **`strokes` is a keyword and a score item**: `strokes rhythm { section A { 4 8 8 4 4 | % | }
  }` declares a strum's rhythm (values alone, no pitch — a note in it is LYS2021), `chords
  harmony plays rhythm` makes the preview's playback strike the chords at the strokes, `strokes
  rhythm` in the score draws them as a one-line staff, and `lyrics NAME sings rhythm` puts words
  under them. The
  top-level completion offers the `strokes` snippet, the score completion the `strokes` item,
  and `strokes` is coloured as a keyword (`plays`, like `sings` and `for`, stays a plain word).
- **`score { strokes ▮` offers the strokes parts** (`rhythm`), as `chords NAME plays ▮` does; and
  after a chords row's name the list carries `plays`, which re-opens onto them.
- **The strokes part after `plays` is coloured** as a part reference when it resolves
  (`chords harmony plays rhythm` had `harmony` coloured and `rhythm` plain).

### The chord-diagram grammar: one key, one question

- **`capo 3` and `chordShapes { … }` are top-level lines now**, the piece's own data (the
  grammar settled on 2026-10-31), and the layout's `chordDiagrams` takes one word — `written`
  (the default), `none` or `all` — with **`chordTuning TUNING`** beside it for the chords no
  fretted part owns. A book in the old spelling (`chordDiagrams guitar capo 3 all { … }`) gets
  the ordinary wrong-word error — no backward compatibility, and no rewrite for it.
- **`chord` and `diagram` — the shape-chord items `chord(F 133211)4`, `diagram(F 133211)4` — are
  in the music completion** (Ctrl+Space inside a part's music); the parentheses open on the
  chord symbols.
- **The preview lights a `chord(…)` / `diagram(…)` item's notes with the caret anywhere on the
  item** — inside its parentheses and on its duration too; only its word lit them before.
- **Ctrl+Shift+PageUp / PageDown on a `chords` row entry walks the key's seventh chords**: in C
  major `Cmaj7` → `Dm7` → `Em7` → `Fmaj7` → `G7` → `Am7` → `Bm7-5`, stopping at I and at VII,
  from the degree the name's root stands on; the status bar says `Dm7: IIm7 of c major (2 of 7)`.
  Ctrl+Shift+Up / Down keep writing and stepping the shape. A minor key walks its own; a name
  outside the key stays and says so.
- **`@diagram` completes as the bare word**: it used to glue `(x32010)` on. Bare, the mark
  draws the chord's own fingering; a shape is typed in, or Ctrl+Shift+Up writes one out.
- **The preview's right-click resolves `@todo` marks**: on a bar that holds one, *Resolve This
  TODO (remove @todo)* takes the bar's marks out; off the staves, *Resolve All TODOs* takes every
  mark of the file out — the editor's quick fix, from the page.
- **A `chord(…)` / `diagram(…)` item is a chord to the typing aids**: the space after the item
  that fills its bar writes the bar line (`chord(Cmaj7)1` + space → `chord(Cmaj7)1 | `; the word
  stopped the count before), a digit at its ends is its duration and one inside the parentheses
  the shape's, a slur, tie, beam or `@` typed on it goes to its end, and the `(` of `chord(` is
  the item's own, not a slur's.
- **Ctrl+Shift+Up / Down on an `@diagram(…)` keep walking with the caret just past its `)`** —
  where the editor leaves the caret after Up wrote the shape into a bare `@diagram`; the second
  press did nothing there.
- **`capo` and `chordShapes` are completed at the top level**; after `capo ` the completion
  ranks the frets by their barre chords as before, the hover on the `capo` line shows the
  ranking, and Ctrl+Shift+Up / Down step the fret. Inside `chordShapes { }` the completion
  offers the chords the file names, then the key's, then `section`. `chordDiagrams`' and
  `chordTuning`'s words are completed, coloured and stepped like the other layout words.

### Cues, tuplets and chord diagrams

- **`layout { cueSize -2 }`** chooses a cue's size (LilyPond's font-size step, -8 to 0; -4 is the
  default 0.63, -2 is 0.79). Completed, described on hover and stepped with Ctrl+Shift+Up / Down
  (two steps on PageUp / PageDown) like the other layout numbers.
- **Rests inside `cue { }` are drawn at the cue's size**; a grace rest's dot is a grace dot.
- **An octave line ending inside a tuplet stops after its own note**; **a tuplet under a chord
  diagram stays by its beam**, the diagram above it and the chord name above both.

### Section names and bends

- **`layout { sectionLabelAlign left }`** puts a mid-line section name's left edge on its bar line,
  clear of the bar before; `center` (the default) keeps it centred. Completed, coloured and stepped
  with Ctrl+Shift+Up / Down like the other layout words.
- **A guitar bend's "full" no longer runs into the section name or tempo above it**, and a bend on a
  bar's last note widens the bar so it ends before the bar line.
- **Drums: the same level in both lines prints once; `@f` against `@p` at one moment is warned** (LYS4033).
- **A voice of a `voice { } { }` span that runs past the first is warned** (LYS2019), and a piece
  composed in Copilot's chat is sent back for it — it would play on after the song ends.
- **Copilot's chat reads a .lys file through `#readScore`**, attached or named: the score as it stands
  in the editor, unsaved changes and all, with no "Allow reading file outside of workspace?" — and
  what Lily# warns of in it, the spot on a long line quoted, so nothing is counted in a terminal.
- **LYS2019 stands where the extra bars begin**: "Bar 57 starts here", or inside the phrase there.
- **A voice that runs past the others is drawn**: the staff runs on to its end, and the other
  parts are shown as empty bars there. The section's CodeLens and LYS2007 say those parts are short.
- ⚠️ **A chord from a shape: `chord(F 133211)1` prints its name and diagram, `diagram(F 133211)1`
  the diagram alone**, and both sound the shape. Both words are coloured as keywords;
  Ctrl+Shift+Up/Down steps the shape and completion offers chord symbols inside the parentheses.
  With no shape written, `chord(F)1` plays F A C close, on any part; `diagram(F)1` on a guitar plays and draws the usual shape.
  Strum after strum, the name and diagram stand where the chord changes and at each system's head.
- **Right-click a `chord(…)` or `diagram(…)` item → "Convert to Chord Notes <…>"** writes it out
  as the chord it plays, with its octave marks and string numbers: `diagram(133211)4` becomes
  `<f,\6 c\5 f'\4 a'\3 c'\2 f''\1>4` (a `chord(…)` item keeps its name as a bare `@chord`:
  `chord(F)1` → `<f a c>1@chord`); the file sounds the same, or nothing changes. Also in the light
  bulb and the command palette.
- **Add Guitar Diagram and Convert to Chord Notes work from the light bulb (Ctrl+.)**: they refused
  with "put the caret on a chord" there, since the document was looked up by a differently
  spelled URI (`c:` against `c%3A`). Split Sections to Match had the same fault.
- **Right-click a `<…>` chord → "Add Guitar Diagram"** adds `@diagram(SHAPE)`:
  `<g b d' f'>1@diagram(xx5431)`. With the caret on the shape, Ctrl+Shift+Up/Down walks the other
  ways to hold the same notes. When the notes are edited away from the shape, LYS1057 warns and
  the quick fix writes the chord's own. On a guitar part's single note the light bulb offers it
  too: `c'1` → `c'1@diagram(xxxx1x)`.
- ⚠️ **A guitar part's chord diagrams are always the guitar's**, whatever the score's
  `chordDiagrams`; that word now chooses the instrument for a piano's or a lead sheet's chords.
- **`<f a c>4@chord@diagram` strum after strum draws the diagram once**, where it changes and at
  each system's head, as `chord(F 133211)4` does; the name prints every time.
- **`<< c e g >>@diagram` is drawn** over the group's first note (it warned LYS4008).
- **LYS1055 / LYS1057 check a part written in two voices** in a file whose scores name their own forms.
- **Right-click a `<…>` chord → "Convert to Chord Symbol chord(…)"** goes back the other way:
  `<f,\6 c\5 f'\4 a'\3 c'\2 f''\1>1@chord(F)` → `chord(F 133211)1`, named from the notes when no
  `@chord(NAME)` says it. The file sounds the same, or nothing changes.
- **Ctrl+Shift+Up/Down steps a shape with no symbol** (`diagram(x32010)`, `@chord(x32010)`, `@diagram(133211)` on a note) through the
  other shapes of the chord it sounds. x32010 is C, and only the shape changes.
- **With shapes for two instruments written** (`@chord(C x32010 0003)`), Ctrl+Shift+Up/Down steps
  the one under the caret on its own instrument, and the status bar names it.
- **Hovering a `diagram(…)` item with no symbol names its chord**, and the quick fix (Ctrl+.)
  writes the name in (`diagram(x02210)` → `diagram(Am x02210)`), or shows it too (`chord(Am x02210)`).
- **`@diagram(x32010)@chord` warns** (LYS1056): its name and diagram are drawn apart. It points to
  `@chord(C x32010)`, or `chord(x32010)` in place of the note.
- **#chordVoicings**: Copilot's chat can ask which voicings of a chord a player can hold on a
  guitar, bass, ukulele or bowed string, in a register. It answers as Lily# chords with their
  diagrams (`<c g bes ees' g'>`, `x35343`), and for a bowed string the double stops. Given the
  part's sound (`sound`, its `midiInstrument`), a distorted one is answered power chords first —
  the root and its fifth, the octave above — and Compose with AI's check names a part on a
  distorted sound striking full chords.
- **A chord its player cannot hold is warned** (LYS1055). In a violin, viola, cello or double bass
  part, completion's chord rows write a double stop.
- **A drum chart of phrase words no longer keeps its whole staff lit in the preview**: the
  caret anywhere below the phrases used to light every `drums { hats back kick } |` bar after
  it, and a click on such a bar jumped to the phrase. The caret in the chart lights that bar, a
  click goes to the chart; the notes still go to their phrase.
- **A drum note sounds its drum when selected**: a hi-hat, kick, snare… heard on the kit's
  channel, the drums of a `<…>` together, a `drums { }` chart's hits too — it was silent.
- **New warnings**:
  - A key past seven sharps or flats (LYS4034), with the key that sounds the same.
  - A hairpin leading the other way from its next level (LYS4035).
  - A piece composed in the chat whose drawn key is D♭ or A♭ is asked for C♯ or G♯ minor when it is
    in minor.
- **A chat proposal with a note its instrument cannot play goes back every time** (LYS1052), as a
  bar that does not add up does.
- **Rejecting a chat proposal closes its panel**, as Ask AI's Reject does, and the chat says what the
  rejected proposal changed before asking what to do instead.
- **A chat proposal whose bars do not add up goes back even when the score already had them wrong**:
  a drum line cut by 2 of its 18 extra bars was shown before, its warnings fewer than the score's.
- **Every value in a `layout { }` steps with Ctrl+Shift+Up / Down**: the line thicknesses and stem length
  by a small step, PageUp / PageDown by a large one; `voltaBracket N` and `barNumbers every N` by a bar,
  four on PageUp / PageDown; a capo's fret; `voltaBracket` and `chordDiagrams`' words. The pre-filled
  `layout` block lists its keys alphabetically.

### Span ends — BREAKING

- **A span is closed by the name it was opened with** — `@8va … @!8va`, `@rit … @!rit`. A
  different name (`@8va … @!15ma`) is an error with a quick fix that writes the right one.
- **The `@!cresc` that ends a hairpin follows it**: Ctrl+Shift+Down on `@cresc` writes `@decresc` and its `@!decresc`, Up back.
- **An unclosed span is underlined whole** (`@accel`, `@textSpan("…")`), not its `@` alone.
- **Ctrl+Shift+Up / Down on `@rit` steps it** — `@rall` → `@rit` → `@accel`, Up the faster — and the
  `@!rit` that ends it changes with it.
- **Ctrl+Shift+Up / Down on `@8va` steps it** through `@15mb` `@8vb` `@8va` `@15ma`, and the `@!8va`
  that closes it changes with it.
- **An ottava's and a trill's `@!` goes on the last note the line covers** — `c4@8va d e f@!8va`
  moves f too, `c4@trillSpan d e@!trillSpan f` trills c, d, e. It went on the next note before.
- **An ottava is written by its label only** — `@8va` `@8vb` `@15ma` `@15mb`; `@ottava`, `@ottava(bassa)`,
  `@quindicesima` are retired (unknown annotations now) and gone from completion.
- **The trill span is `@trillSpan … @!trillSpan`** (was `@startTrillSpan` / `@stopTrillSpan`):
  `@!` completion offers it, the open one first.

### AI

- **Compose with AI plans the music, not only the chords**: the plan fills in every heading — form
  and length, key, harmony, the theme written out in notes with a rhythm of its own, each phrase's
  first, highest and last notes (the second phrase of a pair starting as the first, ending on I
  where the first stopped on V), one climax, each section's accompaniment figure, the dynamics,
  the devices of the character asked for, the ending — and the piece is held to it before it is
  sent. A piece fits one printed page (about 16 to 32 bars) unless a length is asked for; it was
  32 to 64, and the extra bars were filler.
- **Compose with AI knows more kinds of music, and how to set words**: a solo instrument with piano
  (the solo above the piano, where it sings), a pop song (verse, chorus, its hook), rock (a riff),
  gospel (call and response, rich chords, the "amen" ending), and a song's words — one syllable a
  note, Japanese one mora a note written apart (`き ら き ら`: Lily# does not split kana), the
  stress or pitch accent with the melody, a line of words a phrase of music.
- **A composed melody is held to more rhythm**: the part that carries the tune — the one a lyrics
  track sings, the solo beside a piano, a solo piano's right hand — is sent back for a revision when
  60% of its notes are one value (an accompaniment still at 80%). The guide also says a section in
  the relative key writes no `key` line (it printed the same signature again), and a left hand's
  broken chord stays within a twelfth.
- **A reply fenced as ```` ```Lily# ```` is read**: the fence comes off whatever its language tag
  (the `#` stayed as the file's first line, and the piece went back as one that does not compile),
  and a composed piece writes no `composer` line unless asked (two wrote `composer "OpenAI"`).
- **A pop song's tune syncopates**: the guide asks for a syncopation in at least half the bars of
  the sung line — a note that comes off the beat and rings across the next one, or a phrase's last
  note an eighth early, tied over the bar line — with examples in notes.
- **A song's words are written whole first, and the notes fitted to them**: the plan writes each
  line as the sentence it is and counts its sung units before the phrase is written, so no word is
  cut to fit the notes (a song sang 燃やす as `も や`) and every line ends on a whole word. The
  guide says it for any language — the sung unit (a syllable; a mora in Japanese), the words' own
  stress, pitch accent or tones.
- **A melody of one bar's rhythm is sent back**: when half or more of the melody's bars (8 at
  least) share one rhythm — a song sang `r8 x8 x8 x8~ x4 x4` in 24 of its 26 bars, a breath at every
  bar line in the middle of words — the AI is told to let the rhythm follow the words and the
  phrase.
- **A piece composed through Copilot's Auto names the model that answered**: its first line said
  `copilot/auto`; it now reads `copilot/gpt-6-luna, via Auto` (several models in order when the
  revisions went to more than one), from GitHub Copilot Chat's log — the API does not say. Without
  that log it says `copilot/auto` as before.
- **A returning section is named again, not copied**: Compose with AI's plan writes a section that
  comes back as it was once and plays it again from the form (`form { A B A Coda }`); a return that
  changes is a section of its own, and the plan says what changes.
- **A revision cut off shows the version before it**: when the connection breaks while the AI is
  revising a candidate that still has warnings, the candidate before the revision opens, its caption
  saying the last revision was cut off.
- **A composed piece's repair asks for the whole piece again**: a warning or an error in a composed
  piece went back asking for "the corrected edits, each `<old>` copied from the file" — the
  composer answered with bare `<old>`/`<new>`, which was read as the file, the rounds ran out, and
  the music checks never saw the piece. It now asks for the whole corrected piece in `<file>`.
- **A section mark the AI wrote stays readable in its candidate**: its white box was painted green
  with the changes (and orange while playing), hiding its name; the box keeps its white, its
  outline and name turn green.
- **Copilot's chat proposes a score, and you decide on the score**: Lily# gives the chat a tool,
  `lilysharp_proposeScore` (#proposeScore), and asks it to write or change a .lys through it. The
  proposal is compiled first — one with errors goes back to the chat, never shown — then opens in
  the AI candidate panel beside the score as it stands, to play and to Accept (into the editor, one
  Ctrl+Z, not saved — you save when you want to) or Reject; the chat is told which. What to change
  is said in the chat — there is no Ask Again — and the panel stays open after a Reject, the chat's
  next proposal drawn into it; a message sent before deciding is told to the chat as such. A new
  piece (the file empty) does not go to the panel at all: checked as music once, it is written
  straight into the editor, not saved — what to change is said in the chat afterwards, a bar named
  there if need be.
  Compose with AI in Chat proposes its piece this way. A new piece is checked as music once
  before it is shown (the same check as Compose with AI's): what it finds goes back to the chat,
  and the next proposal is shown whatever it did with it. The file's opening comments are kept
  where a proposal leaves them out.
- **Copilot's chat can ask for the Lily# guide**: a third tool, `lilysharp_readGuide` (#readGuide),
  gives the grammar or the composing guide — the instructions files Copilot is given with a .lys in
  hand — so a piece asked for in the chat with no .lys open is written knowing Lily#. The composing
  guide comes with how a new piece begins — its first lines, the steps to propose it, a starting
  point drawn at random — which topic "start" gives alone; Compose with AI in Chat's request is now
  the request and where to read that, no more. A new piece proposed for a file not there opens as
  an unsaved score named by its path.
- **Copilot's chat reads a scan, and leaves its mending to the panel beside the scan**: asked to turn
  images or a PDF of sheet music into a score, the chat runs Lily#'s OMR reader (`lilysharp_readScan`,
  #readScan — the same read as Convert Image/PDF to Lily#, its offers, progress and messages). Asked to
  fix a scanned score's misreadings, it does not rewrite them: it opens the bars named beside the scan
  (`lilysharp_fixScanBars`, #fixScanBars) — one bar marked @todo has the AI's reading asked for at once —
  or tells the musician to right-click the bar on the score and choose Edit Bars Beside the Scan.
- **Copilot knows Lily# is here**: a third instructions file, a few lines with every request, says
  that a piece asked for as a score, no other format named, is written in Lily# — read with
  #readGuide, proposed with #proposeScore — and to leave it aside for anything else. In a folder with
  no .lys, the chat answered a hymn in prose.
- **Copilot's chat reads a score as it stands in the editor**: a second tool,
  `lilysharp_readScore` (#readScore), gives the chat a .lys as the editor holds it, saved or not —
  the chat's agent reads the disk, where an unsaved score is not and a saved one may be behind.
- **Ask AI is Copilot's chat — the preview's ✨, Ctrl+I and the right-click menus**: they open
  Copilot's chat (they started Lily#'s own Ask AI, which stays in the command palette as
  *Lily#: Ask AI…*); the button sinks when pressed. Ask AI in Chat puts the place the request is about in Copilot's chat input — unsent,
  for you to finish and send: the file alone, or with the notes or bars picked their lines,
  section, part and bars (`C:\songs\Dusk.lys, lines 5–7 (section A, part vn1, bars 1–3): `) — the
  file by its whole path, so two scores of one name in two folders are not taken for each other. The picked
  notes become the editor's selection, which the chat takes in. An unsaved score is named by its
  whole path, with #readScore to read it.
- **Compose with AI in Chat**: a menu of its own (File > New File… and the command palette) that
  asks what to compose, picks its file — Composed.lys, or the first ComposedN.lys free, beside the
  active file — and hands the request to Copilot's chat agent, which reads how to begin (the first
  lines, `octave absolute` and `pitch concert`; a starting point drawn at random) and the composing
  guide from #readGuide. Nothing opens before the piece comes: the proposal opens it, unsaved, and
  Ctrl+S keeps it there. In the chat agent, where the model's thinking and its tries are seen and a stronger model can be
  picked. The chat is given the grammar and the composing guide; Lily#'s own checks do not run there
  (yet). Compose with AI stays as it was. The request names the bundled `lysc` to check the piece
  with until it reports nothing; the composing guide is an instructions file of its own (with the
  grammar, 103.7 KB, it was too large for the agent to read at once, and was read in pieces found
  by search); and the guide says to write no `composer` line unasked (a chat piece signed itself
  `composer "Lily#"`).
- **A new piece starts in absolute octaves, in Copilot's chat too**: the composing guide — which the
  chat is given as well — says to put `octave absolute` at the top before anything else; a piece
  composed in the chat was written as absolute in a relative file, and its pitches flew off.
- **Each composed piece is given a starting point drawn at random**: a key, a meter, a form and a way
  to open, to take or leave — six "dramatic string quartets" had all come out D minor, 4/4, A–B–A,
  opening on the same five notes. Whatever the request itself says (a key, a meter, a form, a length,
  a style) comes first. Its meter is 4/4 most of the time and 3/4 seldom, and a band's music — rock,
  pop — keeps its 4/4 whatever is drawn.
- **A composed piece is given room, and leave to be itself**: about 24 to 32 bars is suggested
  (a quartet of four 4-bar sections, 16 bars, had no room to say anything and its dynamics turned
  every four bars), phrases often 8 bars — and the guide and the prompt now say its ways are a
  composer's habits, not rules: any may be broken where the piece is better for it, and the AI is
  asked to write a piece it would enjoy hearing. The check that sends a sketch back keeps its floor
  of 16 bars.
- **Every part carries its own dynamics**: a composed piece whose dynamic levels are in some parts
  and not others is sent back (each player reads only their own staff) — a quartet's were all in the
  first violin. An `@sf` is not a level; a piano hand rides on the other's; a drum part needs none.
- **The character runs through the piece**: the composing guide says each device of the character
  asked for comes back in more than one section, growing to the climax — a quartet's tremolo and
  sforzando were all in two bars of its middle section.
- **The accompanying parts do not stop together bar after bar**: the composing guide says a rest in
  one part is covered by another — a quartet's three lower strings rested together on beat 4 of
  every bar, leaving the tune alone there.
- **The composing guide is its own document, sent only when composing**: what makes a new piece
  music (form, theme, phrases, the kinds of music, the setting of words) moved from the grammar to
  `docs/COMPOSE_FOR_LLM.md`, bundled beside it. Compose with AI sends both; Ask AI, which edits a
  score, is sent the grammar alone — some 3 000 tokens less a request, and the guide can grow
  without weighing on it. Copilot's chat is given both. The composer's plan headings now say only
  what to decide, the guide why and how — said once, not twice.
- **A composed piece's character is written into it**: the plan names each device of the character
  asked for with how it is written and the bars it is in (for "dramatic": `@sf`, `@p.subito`, a
  tremolo `d'2:32`, the parts in unison at the climax), and the piece is checked for them before it
  is sent — a "dramatic" quartet had planned its character and written none of it.
- **A model too small for the instructions is not sent them**: Ask AI and Compose with AI check the
  chosen model's input limit first — the Lily# grammar with the instructions is some 30 000 tokens,
  and a model listed on this machine reads 12 000 — and say so, with Select AI Model a click away.
- **A composed song's words are drawn**: a lyrics track the score did not show (`lyrics words sings
  lead` in every section, no `lyrics words` row) gets its row, under the staff it sings, before the
  piece opens.
- **A composed piece shows its newest version that renders, its warnings marked `@todo`**: when
  the rounds run out, a later version with warnings wins over an earlier one without (the music
  check's revision, the better piece, lost to the draft before it for three bars a beat long), and
  each line a warning is about carries a `@todo` with the warning's words — tried a line at a time,
  so a line that takes no mark (a lyric line) is left as it is.
- **A composed piece gets one round more**: four in all, so the revision the music check asks for —
  the better piece in a trial, its phrases ending on long notes — can still have its slips (three
  bars a beat long) repaired instead of being dropped for the first draft.
- **A request the AI ended with no answer says so, and offers Try Again**: Copilot's "Response
  contained no choices." (a model that ran 2 min 44 s and sent nothing back) now reads as what
  happened, and the request can be asked again at once.
- **A broken connection says so, and offers Try Again**: Compose with AI and Ask AI tell when the
  connection to the AI broke off ("after 2 min 24 s") instead of the network's own English, and Try
  Again opens the box with the request as it was — to send again, or to ask for a shorter piece.
- **Composing is in File > New File…**, as "Lily# Score, Composed with Copilot…" (composing in Copilot's chat) beside "Lily#
  Score (.lys)": where a piece is begun. Lily#'s own Compose with AI, without the chat, left that
  menu and the editor's right-click menu; it stays in the command palette and starts the language
  server itself when no score is open yet.
- **Copilot's Auto, picked by name, no longer fails every request when it hands one to a model VS
  Code keeps for itself** ("Model gpt-5.6-luna is only available to VS Code core"): the request goes
  on to the automatic pick, as it already did when the model was chosen automatically.
- **A model VS Code keeps for itself is no longer offered once it has refused**: "Lily#: Select AI
  Model" and the automatic pick leave it out, across restarts, until VS Code updates (what it keeps
  for itself can change with a release). There is no way to know it before it refuses once.
- **Select AI Model names every feature its first choice serves**: "Ask (Ctrl+I), Compose and Fix OMR
  Marks with AI…" — Compose with AI uses that model too, and was left out.

### Scan

- **Every picture of Edit Bars Beside the Scan has its caption**: "now — in the file" over the bar as
  the .lys has it, "scan — page N" over the scan; the Draft's ("original / your edit / AI proposal")
  was the only one. The Draft's says **original** when it shows the bar as the file has it — alone as
  among the three (it said "the bar as it stands").
- **A coloured note head is drawn over its stem**: the red, green and blue heads of Edit Bars Beside
  the Scan had the black stem across them.

### Step keys

- **Related marks are a Ctrl+Shift+Up / Down away**, even where the order means little: the pedals (`@unaCorda` `@sostenuto` `@sustain`, the `@!`
  end following), `@editorial` / `@courtesy`, `@repeatTie` / `@laissezVibrer`, `@flageolet` /
  `@harmonic`, `@arpeggio` / `@arpeggio(bracket)`, and the accent dynamics (`@fp` … `@sffz`).
- **An argument from a list steps**: `@notehead(x)` → `@notehead(cross)` …, `@finger(3)` → `@finger(4)`,
  `@pluck(…)`, `@bend(…)`, `@feather(…)` — the values `Ctrl+Space` offers there.
- **The trills step shortest to longest**: `@pralltriller` → `@trill` → `@trillSpan` (was `@trill` →
  `@pralltriller`). Stepping to `@trillSpan` writes its `@!trillSpan` on the bar's last note; stepping back
  deletes it.
- **The keys work on an `@!` end too**: on `@!accel` Ctrl+Shift+Down writes `@rit` and `@!rit` — the
  start and its end step together (text spans, ottavas, pedals, hairpins, trill spans).
- **A span nothing closes is closed when it steps**: `@rit` with no `@!rit`, stepped to `@accel`, gets
  `@!accel` on the last note of its bar (of the next bar when it stands on that last note) — text
  spans, ottavas, pedals and trill spans.
- **A figured bass, a rehearsal mark and a navigation mark step**: `@figuredBass(6)` → `@figuredBass(6 4)`
  … (the figures `Ctrl+Space` offers), `@mark("A")` → `@mark("B")` (a letter or a number, Up the next),
  and in a form `segno` ⇄ `coda`, `to coda` ⇄ `fine`, `dc` → `ds` → `dc al fine` → `dc al coda` →
  `ds al fine` → `ds al coda`.
- **`grace` / `acciaccatura` / `appoggiatura` step among themselves**, and `break` ⇄ `pageBreak`,
  `noBreak` ⇄ `noPageBreak`.

### Checks

- **Voice-leading check for four-part writing.** Write `check voiceLeading s a t b` (the voices,
  highest first) and the editor marks parallel fifths and octaves, crossed and overlapping
  voices, voices too far apart, and hidden fifths and octaves, in blue — information, not errors: the score, the sound and the exports are
  unchanged. Completion offers `check`, `voiceLeading` and the parts; hover says what it checks.
  A hymn on two staves works too (`check voiceLeading upper lower`): each staff's `voice { } { }`
  branches, or its chords, are its two voices.

### Octaves — BREAKING

- **Octaves are LilyPond's, for every instrument.**
  - `c` is C3 and `c'` is middle C, and a section starts on F3, as a pitchless `\relative` does.
  - Writing `instrument bass` (or any preset) no longer moves the notes; `octave N` in a part still does.
  - A guitar or `treble_8` part is written as it sounds.
  - Files written before this change may sound an octave off.
  - The hover, completion and status line of `instrument` no longer list an octave.
- **Lesson 1** uses the cello for a new step 3: adding the instrument changes the clef, and
  Ctrl+Shift+PageDown brings the tune down into the cello's staff.
- **Compose with AI** writes the piece at concert pitch and opens it in written pitch:
  - a bass is re-marked to its own octave;
  - a trumpet or a saxophone is respelled in its player's key (`key g major` for a B♭ trumpet in an
    F major piece).
- **Compose with AI picks a specific model.** The automatic choice skips models that only VS Code
  itself may use, and Copilot's "Auto".
- **The status bar explains `pitch`** when the caret is on it: written versus concert.
- **Ctrl+Shift+Up / Down on `pitch written` / `pitch concert` rewrites the score**, so it still
  sounds the same:
  - a bass or a piccolo moves by its octave;
  - a trumpet or a saxophone is respelled, in its player's key when typed as it is read.
  - A part that shares a section's key with the others keeps its letters under its own `pitch`.

### Preview

- **A caesura on a low grace note no longer breaks the preview** — `grace { d'16@caesura e16 } c1`
  stopped the render with a Not-a-Number error; it draws now, as a breath there always did.
- **A long instrument name is no longer cut at the paper's left edge** — "Electric Guitar" on the first
  system, "E. Bass" on the next ones: the indent grows just enough to keep it on the paper.
- **An OMR reader's red frame keeps off the `@todo` memos** — its top (bottom) edge ran through a
  memo set over (under) the staff; the edge now breaks round the memo's words, and the frame keeps its size.
- **A `@todo` memo stays clear of the tempo** — it dropped onto the tempo (and other marks over the
  staff) once the preview drew the score a second time, after a save for one.

### Playback

- **p, mf, f … play closer together, as in LilyPond.** The dynamics take LilyPond's levels (pp 62,
  p 70, mf 86, f 95, ff 102); they ran pp 35 to ff 110, and the SoundFont player made p to f some 11 dB
  (now about 5). A note with no dynamic plays a little louder than before (90, LilyPond's default).
- **Export as WAV.** The preview's Export, the command palette and the Explorer's *Lily#: Export*
  submenu write the score as sound: its MIDI played through a SoundFont 2 (`.sf2`), as `lysc wav`
  does. The preview's sound font is used when it is an `.sf2`; otherwise the export asks for one
  (an `.sf2` used before, or a file) and leaves the preview's font as it is — the WAV renderer
  cannot read `.sf3` or the system's `.dls` bank.

### Chords

- **A chord's name is checked against its notes.** On `<c' f' g'>1@chord(C)` the F gets a blue
  information squiggle — "f is not a tone of C: the chord's notes spell Csus4", the note as
  written — and the lightbulb
  offers *Name the chord Csus4*. Information, not a warning: a voicing may hold a tension its name
  leaves out on purpose. A tone the chord leaves out is not noted, nor a melody note's `@chord`.

### Scan import

- **The pictures beside the scan keep their bar in the frame.** Zoomed out with Ctrl+wheel, the bar
  stays whole in view (it could be scrolled away and lost); zoomed in, the view stays on the bar, so
  zooming back in always returns to it. The zoom goes from a tenth to six times the bar's width.
- **Fix OMR Marks with AI tells the model how to read a bar, point by point**: what sounds together
  (one stem, one chord) and what one after another, with each voice lined up across the bar; ties,
  slurs and beams opened and closed where the page has them, into and out of the bar; each note in
  the voice its stem points to; the pitch from the ledger lines, the clef and the bar's accidentals
  (a Lily# name is the pitch itself, whatever the key); the tuplet numbers, dots, rests and grace
  notes a reader confuses; and the bars around it — a tie or a slur coming in, the voices kept, the
  other parts' rhythm as a check.
- **A bar the reader merged with its neighbour is fixed as two bars.** When the reader misses a
  barline, its box for the bar spans both and the line holds both bars' music; the bar's picture
  then shows two bars. Fix OMR Marks with AI now matches the text to the bars in the picture —
  one of them, or each as a bar of its own on the line — and is told when the box is about twice
  as wide as the bars beside it on the system.
- **Write the missing bar line.** The lightbulb on such a bar (*a bar line looks to be missing*)
  writes `|` after each bar of the meter, and Edit Bars Beside the Scan has the same as a button on
  the row: the line goes into the field and is checked like an edit you typed. Not offered where a
  note is held across the bar's end.
- **Edit Bars Beside the Scan shows every bar on the line**, in the scan and in the draft (it
  showed the first one alone, so a bar line you added left the second bar out of sight), and its
  pictures zoom with Ctrl+wheel about the pointer and scroll with a drag.

- **The scan view's head opens the marks' bars beside the scan**: its button is *Edit N Bars
  Beside the Scan…* (it was *Fix N marks with AI…*), for the bars of the marks the slider shows —
  a row's Ask AI is the AI. The preview's and the scan view's right-click no longer offer Fix OMR
  Marks with AI… (the editor's menu, the palette and the lightbulb still do).
- **A bar beside the scan is cropped from where it is written now.** Edit Bars Beside the Scan and
  Fix OMR Marks with AI found a bar's picture by the line the reader wrote it on, so once a line was
  added or deleted above it they showed the bar before or after it. The bars are now followed
  through every edit from when the .lys opens — with the scan view open or not — and over a save,
  as the scan view already followed them while it was open (it now also keeps them over a save
  and a reopened file).
- **Switch the draft between original, your edit and AI proposal.** An answer that came while you
  were editing a row could be seen only by throwing your edit away. Now labels over the draft's
  picture — *original* (the bar as it stands), *your edit*, *AI proposal*, those the row has —
  switch it, the one shown in bold; your edit is kept while another is shown, checked and drawn
  again when it comes back. The links *undo my edit* and *use the AI's* are gone.
- **Ask AI starts from the line the draft shows.** Your edit, the AI's proposal (asked again) or the
  original: the model gets it as the line to rewrite (the reader's text for reference) with the
  compiler's words on it; its answer takes the draft, and *your edit* brings yours back.
- **What the AI said is shown with your edit too, marked "AI:"** — an answer that came while your
  edit is in the draft is read in the row's head (it was hidden until you switched).
- **The preview's right-click menu is in three groups**: what changes the music (Ask AI…, Select
  Chord, Select This Bar, Clear Selection, Edit Bars Beside the Scan), playback, and the view — it
  was five, most of them holding one item.
- **Select Chord in the preview.** Right-click a note of a chord: *Select Chord* puts the caret
  just after the chord's `>` — where its octave marks and decorations are written. A caret there,
  on its `<`, or in what is written right after the `>` (duration, `@` marks) now lights the whole
  chord in the preview (it lit one note, or nothing), as Ctrl+Shift+Up / Down move it whole there.
- **The field beside the scan completes as the editor does.** Typing a word or a trigger character
  (`@`, `\`, a space) opens the editor's completion under the caret, Ctrl+Space too — worked out on
  the file with the bar as you are typing it, so the key, the meter and the part count. Up and Down
  choose, Enter or Tab put it in, Escape closes the list. A snippet goes in with its defaults.
- **A row asking the AI shows it**: a turning ring and a pulsing *asking the AI…* beside the row's
  note and in its Draft, until the answer comes.

### Chords for a transposing part — BREAKING

- **A chord track can say which part it is for**: `chords tpc for tp { G6 | C7 }` is typed the
  way the trumpet's notes are — as its player reads them — and sounds F6 and B♭7. A track with no
  `for` is the band's chords at concert pitch: changing `pitch` never moves it.
- **A score row prints one part's reading**: `chords prog for tp` above the trumpet's part names
  the chords as the trumpeter reads them. The staff a row stands above no longer decides this —
  a row without `for` prints the chords as written.
- Ctrl+Space offers `for` and then the parts; Ctrl+Shift+Up / Down on the trumpet's `pitch`
  respells its chord track along with its notes.

### Tablature

- **A tab for another instrument can say its octave**: `tab bass5 melody as 8vb` draws the
  guitar's line on a five-string bass an octave lower; `as 8va` an octave higher (a bass line
  on a ukulele). Only the tab moves.
- When many notes of such a tab are off the strings, the editor names the octave that puts
  them all on, and Ctrl+. writes it.

### Editing

- **`@!` completes the span ends.** After `@!` the list offers what ends a span — `rit`, `ottava`,
  `8va`, `sustain`, `phrasingSlur`, `cresc` … — with the span still open before the caret first
  and selected; typing `!` after `@` opens it, and the list after `@` has a `!` row that does the
  same. The position used to offer the note names.
- **Nothing in a `paper`, `layout` or `fonts` block is rewritten as you type.** `paper { size a5 }`
  lost its 5 (the `a` was read as a note and the digit as its duration; `a3` became `a32`).
- **Ctrl+Shift+PageUp / PageDown on a mark places it.** On an articulation, a dynamic level,
  `@text(…)`, `@diagram(…)` or `@todo(…)`, PageUp raises the mark — `.down` → none → `.up` —
  and PageDown lowers it, stopping at the ends. Ctrl+Shift+Up / Down still step its name
  (`@downBow` → `@upBow`) or its level (`@p` → `@mf`); the octave pair used to do the same.
- **The list after `@` is in alphabetical order** (`!` first), not grouped by family — find
  `sustain` under s, not after the ornaments and the dynamics. After `@!` the open span still
  comes first, the rest alphabetical.
- **A digit right after `@` begins the annotation's name**: `c'4@8` now types `@8`, and `@8va`,
  `@8vb`, `@15ma` and `@15mb` complete. The digit used to change the note's duration (`c'8@`), so
  the printed ottava spellings never reached the completion list.
- **In a minor key, Ctrl+Shift+Up / Down walk the key signature** — its natural minor: in A minor
  the notes of C major, `g` → `a`. The leading tone was a stop of its own (`g` → `gis` →
  `a`), a press more at every step past it, though `g` is the far commoner note in minor-key
  music; a `gis` is written. A church mode walks its own signature, as before.
- **Ctrl+Space offers `instrument` in every part**: in a nameless `part { }` and in one with a
  short name (`part flute "Flute" "Fl." { }`) it listed notes instead. Picking `instrument` opens
  the list of instruments at once.

### Ask AI

- **The automatic model is never Copilot's "Auto".** Auto hands each request to a model of Copilot's
  choosing under another model's name — it was picked for its input limit, and "via
  copilot/claude-fable-5.1" answered as something else (the composer it signed was "OpenAI", then
  "Auto"). Picked by name it is still used, shown as `copilot/auto`, and gives the composer no name.
- **The composer knows who it is.** Compose with AI tells the model its name as VS Code lists it, so
  "fill in the composer" writes that name, not a guess ("OpenAI" came back from a model never told);
  no composer line is added unasked. *Lily# AI Exchange* names the model each request went to
  (name, vendor, id, family, version).
- **A composed piano piece is written for the piano.** A left hand's steady figure (broken chords,
  a root-and-fifth beat) is no longer sent back as "one note value" — told so, the AI broke good left
  hands into meaningless dotted notes and rests; hands an octave apart, or a right hand whose middle
  is over G5, go back instead. The AI plans how the character asked for is heard (for "cool": a
  driving rhythm, syncopation, octaves and chords on the beat) and is told how two hands fill the
  keyboard.
- **A composed piano piece's right hand sounds where it was planned, and its staves are not
  labelled 右手 / 左手.** The AI is warned that Lily#'s octaves are not LilyPond's (in
  `piano-right` middle C is the bare `c`), plans each register as it will write it, and names the
  parts by the instrument — a solo piano none. A right hand whose middle is over A5, or a staff
  named by its hand, goes back to it.
- **Compose with AI asks the model as a composer.** It is told it writes a whole piece for players,
  plans it first where you do not see it (key, form and length, each phrase's chords and cadence,
  the theme, each part's register, the ending), and writes it in absolute octaves from each part's
  own `c`. The grammar no longer shows three 8-bar pieces to copy, and a draft shorter than 16 bars,
  one that does not come back to its home key, or one that stops off its tonic goes back to it.
- **What the AI is sent and answers is logged word for word** in the Output panel's *Lily# AI
  Exchange* (the grammar left out), for Ask AI and Compose with AI alike.
- **A composed piano piece keeps its hands where a pianist's are.** A left hand that lives under F2
  (one came back between E1 and G2), or a right hand over D6, goes back to the AI to move it; and the
  AI is told where the two hands lie, and that the left hand's bare `c` is C3.
- **A composed piece's preface quotes what the AI first said of it** — not the word of a repair the
  person never asked for ("The AI: I reviewed the bar lengths …").
- **The AI writes a part as its instrument alone** — `part vc "Cello" { instrument cello }`, no
  `clef` or `octave` beside it, since the preset brings both (and the sound and range); `clef` and
  `octave` only where no preset fits. Parts already in the file are left as they are.
- **A note out of range is easier for the AI to fix.** The repair names each such note as the AI
  wrote it and the note to write instead (`c,8`: write it an octave higher, `c8`) — it had only the
  sounding pitch ("this note sounds C1"), and an electric bass written in absolute octaves came back
  thirteen times wrong. The grammar's ranges spell out that a bass's lowest note is written `e,`.
- **The AI's word comes right under the request** in the candidate's head, the warnings after it.
- **Accept on an unsaved score no longer says "the document was closed".** VS Code gives the name
  `Untitled-1` out again, and a move remembered for an earlier `Untitled-1` that was saved sent the
  Accept to that old file. An open document is now taken by its own name first, and a name given out
  again forgets its old move. A file no editor shows is opened again rather than refused.
- **The AI is told each instrument's range.** Ask AI and Compose with AI carry a table of every
  instrument preset's range — as it sounds, and as written in that part — and the rule to keep every
  note of a part with an `instrument` inside it (asked for guitar diagrams, the AI had written the
  guitar down to C2, and the warnings filled the candidate's head).
- **The candidate's head holds a long list.** Its words — the request, what is left to fix, the AI's
  note — are held to a few lines and scroll for the rest, the After / Before buttons beside them.
- **A composed piece opens in relative octaves.** Compose with AI… had the piece in `octave absolute`,
  as the AI writes it; it is now converted before it opens — by Lily#, not by the AI, the result
  compiled and every note compared — and left as it came only if it cannot be.
- **Ask Again revises the candidate.** The AI's answer to Ask Again was applied to the file as
  it was before the candidate, so a change to what the candidate added — chords for the piece it
  had just written — quoted text the file did not have, and failed. Now it answers against the
  file as its candidate left it, and Accept writes the candidate and the revision as one change.
- **Compose with AI…** (command palette, right-click in a `.lys` editor) writes a new piece into a
  new score from a description — say the instruments, the length and the character. The AI is
  shown how a piece for players is written (an `instrument` for every part, a `staffGroup` for
  an ensemble, contrasting sections, melody against accompaniment, varied rhythm, articulations
  and dynamics, with a short string quartet as the example), and once it compiles, the piece is
  checked as music: parts with no instrument (they play a piano), an ensemble braced as a piano,
  a part of one note value, every part in the same rhythm. What is found goes back to the AI for
  one revision of the whole piece. The same check follows a whole new file asked for with Ctrl+I.
  A band piece always has its whole rhythm section — drums, an electric bass, a guitar or
  keyboards, whichever were named ("guitar and drums" brings a bass) — and keeps one tempo. One
  staff only when it is asked for (a lead sheet, a melody alone, a solo): a jazz piece is a combo,
  and a jazz lead sheet, asked for, is one melody staff under a chords row with jazz changes.
  A composed piece always has a title of its own that fits it (asked for, checked, and asked
  for alone if it still does not come). Nothing opens while the AI works; the piece opens in an editor of its own, headed by comments
  that keep what was asked and what the AI says about the piece.
- **The candidate's buttons come back after a failure.** When the language server restarted while
  a candidate was being asked about again, or while Accept wrote it, the panel was left with
  Accept, Ask Again and Reject greyed out. Now an Ask Again that fails, finds no valid candidate
  or is cancelled returns to the candidate shown, its buttons armed and the reason under them;
  an Accept that could not reach the server says nothing was written, and Accept tries again.
- **A new piece in place of the score can be asked for.** "Discard the score and compose a
  string quartet" failed: the model was allowed only edits quoting the old score, and copied
  none exactly. A request that replaces the score is now answered with the whole new file. When
  no valid candidate comes, the message says why the last try was turned down (each one is in
  the log, Show Log).

### Chords

- **Add Chord Track… reads the chords the parts play.** It reads the score the preview shows —
  only that score's parts, so a score made for it chooses what is read (a score of the melody's
  staff alone harmonizes the melody). The notes sounding together are read beat by beat:
  sevenths, diminished and suspended chords, a slash chord from the lowest note; a chord changes
  on a beat only where that fits clearly better, at a bar line most easily. Where a line sounds
  alone, a chord is chosen for it, one a bar: the key's first, one outside it where the notes
  spell it (B♭ D F under C major is B♭), a seventh chord (IIm7, IIIm7, V7 …) where its seventh
  is played, a bass line's downbeat as the root — and chosen with its neighbours, a root falling
  a fifth preferred (a D alone before a G7 is the ii). One pick sets how rich the chosen chords
  are: *Plain* (triads only), *Standard* (the V resolving written V7, A7 → Dm a secondary
  dominant too) or *Rich* (the ii of a ii–V a minor seventh as well); the last pick is selected.
  The track is placed above that score's top staff, a row of its own (`as roman` after it shows
  the degrees); a second reading is a track of its own (`harmony2`). Until now the command wrote
  one diatonic triad a bar from the melody alone.

### Practice

- **A count-in** in the practice menu: one bar of clicks before the music comes in, the first
  louder, in the meter of the bar where it starts. A pickup sounds over the count's last beats,
  and Play from Here inside a bar comes in on that beat — "1, 2", and in on 3 — as a player
  counts in. Every Play counts in — the whole score, the bars selected, the loop's first round —
  while a tempo change, the loop's next round and a click to seek go on at once.

### Getting started

- **A new score and lesson 1 introduce the keys from the first line**: the New Score template
  says Ctrl+Space lists what you can write (and starts lesson 1), and what each pair of step
  keys does — Ctrl+Shift+Up/Down the next note of the key, Ctrl+Shift+PageUp/PageDown an octave.
  Lesson 1's head lists the three, and its step 3 has you try both pairs on the first note
  before anything else asks for them; the step keys used to come first in step 4, on a
  dynamic, and PageUp/PageDown not until lesson 2.

### The preview

- **Play from Here on a bar too**: right-clicking a bar (between its notes, or a rest) offers
  *Play from Here* as right-clicking a note does, and plays from the bar's first note.

### The scan view

- **The head stays whole when the scan is zoomed and scrolled**: it is fixed across the top of
  the view, the pages starting under it. Zoomed wider than the pane and scrolled sideways, the
  head used to slide off to the left with the pages, which showed through beside it.

### The AI candidate panel

- **After and Before keep the view**: switching between them leaves the sheets where they
  are, at the same place on the same page. It used to jump to the first change, or to the top
  of the first page when the side shown had none.
- **Ctrl+wheel zooms** both sides alike about the point under the pointer, from a quarter to
  four times the fit the panel opens at.
- **Drag the sheets to scroll them**, as in the preview: a click on a note still plays from it
  and a click on a bar still selects it. A drag no longer selects the notes it crosses (the
  boxes it left over them).
- **Text after Accept** (it was *Replacement text*) is the whole file as Accept leaves it, not
  the replaced stretch alone: the changes are green in it (what was dropped struck red), so the
  text around them places them, and it opens at the first change, in the middle of its box.
- **The text under the sheets, opened, keeps the buttons in view**: it takes at most about a third
  of the panel and scrolls inside — its own scroll bar and the mouse wheel reach its last line;
  the sheets above give up the room. A long one used to push Accept, Ask Again… and the rest
  below the panel, and could not be read to its end.

### Completion

- **`transpose` and `transposition` open their values**: completing either word leaves the
  caret after it with the suggestions open. After `transpose` — at the top, in a part, on a
  score — the target pitches from c, nearest first, up and down, each with its interval
  (`d` up a major second, `bes,` down a major second, … `c'` and `c,` an octave). After
  `transposition` in a part, its four markers `8va` `8vb` `15ma` `15mb`, each saying how the
  part sounds. Any other pitch can still be typed.

### Reading a scan

- **The progress of a reading says more**: the notification names the step (opening the
  pages, finding the staves, reading page N of M, checking the reading against the pages,
  writing the score), the time so far — told again every second, so a long step is seen to be
  running — and, once the pages have a pace, about how long the step has left. The check on
  save shows its time in the status bar too. A reader that names its steps page by page (asked
  of the OMR) is followed page by page through the staves as well.

## 0.14.0

### The extension is Lily# Studio

The extension is now called **Lily# Studio** — the editor for Lily#, as MuseScore Studio is
MuseScore's. Only the name it goes by changes: it is the same extension (`yotsuda.lilysharp`,
updated in place), the language is still Lily#, the commands still begin *Lily#:*, and the
settings keep their `lilysharp.*` keys.

### Settings to set again

Three settings were renamed or merged, and their old keys are no longer read — after updating,
choose again:

- **The AI model** for Ask AI… and Fix OMR Marks with AI… — `lilysharp.ai.model` and
  `lilysharp.ai.omrFixModel` are now one, `lilysharp.ai.editModel` (*Lily#: Select AI Model…*).
- **The MIDI output** — `lilysharp.playback.output` is now `lilysharp.playback.midiOutput`
  (*Lily#: Choose MIDI Output…*).

`lilysharp.preview.highlightTodos` is gone: the preview always shows the `@todo` marks. In files,
two language changes can read differently — a relative chord is read as its first note, and the
tuning words of several words are camelCase (`guitarDropD`); the product changelog's *Breaking
changes* has both.

**Scan Import 0.4.0 or newer** is asked for: Fix OMR Marks with AI checks its proposals with the
reader's `omr verify --candidate --bars` and reads its `readings`, both new in 0.4.0. An older
reader is offered its update when a scan is read.

### Fixed

- **A loop of a score with a chord row plays in time**: the chord row's chord sounds its members
  from one place, so the loop took its second and third for a repeat's notes, closed up the time
  they sounded in, and every note of the score fell on one moment, round after round. A note is
  now its place, its copy and its pitch, and only a stretch nothing kept plays through is closed
  up. A round also ends at the score's closing bar line, or with a fermata held past it — it had
  run a guessed bar past the end.
- **▶ plays the whole bars a selection lights**: a selection made from a note in bar 1 to a
  note in bar 4 lit four bars but played from that note to that one, so a loop of it skipped
  the first bar's beats before the note and the last bar's after it. A round is now whole bars,
  from the first bar's start to the next bar's, a rest at either end included.
- **A loop goes round on the beat**: each round was restarted at a page timer, which the browser
  holds to a second on the MIDI output. The rounds are now laid out ahead, ten minutes of them,
  and the player's own clock times every one. The output channel says so when a loop starts
  (*loop: 102 rounds of 5.926 s*).
- **A repeated note no longer goes silent at a practice tempo**: stretched to 120% or 150%, a
  note's end and the same pitch's next start differed in the last bit, the end was sent after
  the start, and the second note was cut at once (a C5 eighth after a C5 eighth). Both players —
  the preview's and the MIDI output — time their events to the microsecond.
- **The notes playing on the MIDI output light one by one again**: the page sounds nothing
  itself then, and the browser slowed its timers to one a second — in a bar of eighth notes
  one in four lit, and stayed lit. The extension now keeps the highlight's beat from its side,
  every 50 ms, while the preview plays.

### The preview's header keeps its buttons whole

- **The preview's tooltips are readable**: its buttons, panels and the tessitura chart show
  their tips in VS Code's hover font and colours, not the browser's small title tip — and so
  does the AI candidate panel.
- **A pickup keeps the metronome on the bar lines**: the accents followed the meter from the
  piece's start, a pickup's beat short — the pickup's beat was accented and every bar's second.
  They stand on the bar lines now, and so do a loop's rounds.
- **A narrow preview wraps the header instead of squeezing it**: the buttons keep their size,
  and the header's groups — the score and Export, the AI and Range, the transport, the pages —
  each move to the next row as one. A separator left at a row's edge is not drawn.
- **Export is an icon** (an arrow rising out of a tray), as big as the others.

### Play the bars selected, round and round

- **▶ with bars selected on the score plays them**, every part sounding there, from where the
  bars first play.
- **A practice menu drops down from beside ⏹** (a metronome and ▾):
  - the **tempo** on a slider, 50–150% (the button then says *80%*; *Reset* beside it puts it back),
    set where the slider is let go;
  - the **loop**: the selected bars — or the whole score — round and round, going through the
    music as written once (the score's repeats inside it are not taken). *Play from Here* in the
    menu still plays from the note, once;
  - the **metronome**: a wood block on every beat, the bar's first louder. The beats are the
    meter's; a pickup no meter change marks shifts the accents;
  - the **parts**: one toggle a part, one under another, pressed in while it sounds and grey while it is silent — a chord row is a part of its own.

  The button stays pressed in while anything differs from the score as written, and a change
  while playing goes on from the same place.
- **The score's length stands beside it** (*3:42*): how long the score plays, repeats and tempo
  changes included, updated with every edit.

### Each part's range, in the preview

- **The Range panel shows each part's tessitura** — where it spends four-fifths of its sounding
  time (*G4–E5*), what tires a singer more than the top note — over a small chart of the time on
  each semitone from the lowest note to the highest: the tessitura's bars full and underlined,
  the rest faint, each column naming its note and share on hover.
- **Range in the preview's header** — an icon as big as ✨, a double-headed arrow just left of an
  eighth note; a toggle that stays pressed in while on — opens a panel over the score: each part's lowest (▼) and
  highest (▲) note, spelled as written, with the bar it stands in — to check a part's range, and
  for a singer to find the top note at once. A click shows the note on the score and puts the
  editor's caret on it; a pitch written in several places says how many (*2/3*) and goes on to
  the next with each click. It follows the score picked in the header and every edit while open.
  The pitches are the sounding ones, with C4 for middle C.

### The preview's AI menu says what it will change, everywhere on the score

- **The right-click menu offers the AI wherever you click**, naming the place it hints at when
  there is one: *Ask AI, the Selection as a Hint…* (a score selection), *Ask AI, This Note as a
  Hint…*, *Ask AI, This Bar as a Hint…*, and off the staves plain *Ask AI…* — as Ctrl+I on an
  empty line does in the editor. A place is only a hint of where to look: the whole score stays
  open to change, so the menu no longer says *the Whole Score*. The editor's command (Ctrl+I) is
  *Ask AI…*.
- **Several bars can be selected on the score, AI or not**: Shift+click a bar (or a note) extends
  the selection from the last place clicked, Shift+drag across bars selects them, *Select This
  Bar* in the menu starts one, and Esc or *Clear Selection* clears it. A plain drag still scrolls.
- **A score selection lights its bars in pale blue**, not its notes: the editor's text is not
  selected, and lit notes read as if it were.
- **✨ (Ask AI) stands in the preview's header all the time**, the emoji alone: with a selection
  on the score it asks about that, else about the text selected in the editor, else about the
  whole score; Ctrl+I in the preview does the same. It replaces the purple *Transform with AI*
  button that floated over the score only while a selection stood. Its tooltip and the input box
  say what a selection means, in a few words: the tooltip *Ask AI (Ctrl+I)*, or *Ask AI, the
  selected bars as a hint* with bars selected; the box *3 bars selected — a hint for the AI.
  What should it change?*, and with nothing selected just *What should the AI change?* The box's
  title is *Lily# — Ask AI*.

### The AI says what it did

- **A candidate comes with a word from the AI** — 💬 under your request in the candidate panel:
  what it changed and why, a sentence or two, in the language you asked in. It rides in its own
  `<note>` beside the music, so it never reaches the file.
- **One notification while the AI works**, not two in a row: its title names the model
  (*Lily#: Ask AI via copilot/claude-fable-5.1*), and its message says the step — reading the
  score, generating, repairing, validating, rendering — then quotes your request (shortened past
  60 characters).
- **Ask Again's candidate replaces the last one where it stands**: it used to open a new pane
  beside the candidate panel each round.
- **An untitled score saved while its candidate is shown keeps it**: Accept writes into the saved
  file and Play plays on its preview — both looked for the untitled document, gone with the
  save, so Accept failed and Play did nothing.
- **An Accept that writes nothing leaves the candidate decidable**: the panel says why and its
  buttons come back; they stayed greyed out with the transform already over.
- **What the AI changed is painted green on the candidate's score**, the green of the OMR fix
  panel — only the notes it really changed: a stretch it rewrote is compared with the original
  word by word, and the notes it copied through are left black. It used to light every note of
  the stretch, in a faint orange glow.
- **The candidate's *Replacement text* shows its changes** as the OMR fix panel does: what the AI
  wrote in green, what it dropped struck through in red.
- **Play lights the notes sounding on the candidate's score**, in orange as the preview does, and
  keeps the newest in view — After or Before, whichever pane is playing.

### The AI reads the whole file and answers with edits

- **The file goes to the AI whole, up to the model's input limit** (less the grammar and a
  reserve) — it used to be cut at 12,000 characters, to its head and the bars around the
  selection. A file too long for the model is still sent in part, and the input box says so:
  *the AI reads its head and the bars around the selection*.
- **A change outside the selection comes back as edits** — each an old text copied from the file
  and what replaces it — not as the whole file written out. Long scores answer faster and
  cheaper, a slip in copying the untouched music can no longer become a change, and a file sent
  in part no longer comes back without the parts the model never saw. An edit whose old text is
  not in the file (or is in it twice) is sent back to the AI to fix, like a candidate that does
  not compile.
- **The candidate panel lights each edit's notes alone**; the music between two edits (a new
  part's line at the top and its score row at the bottom) is no longer lit, nor judged for
  errors or octaves as if the AI had written it.
- With nothing selected the file is sent once, not twice.
- **The AI works in absolute octaves.** A file in relative octaves — no `octave` line, or
  top-level ones the last of which says `relative`, on whatever line they stand — is sent
  converted to `octave absolute` (each of those lines says `absolute` where it stands, and
  gets its own text back on Accept), where every pitch says where it sounds — the relative chain,
  each note nearest the one before and every section starting afresh, was the AI's most common
  slip. The candidate panel shows and plays that text; Accept brings the change back to the
  file's relative octaves, and the notes after an edit are re-marked so they still sound where
  they did. Measured on 516 books: 129 convert; 123 come back byte-identical when nothing is
  changed, 6 with an equivalent spelling (`<f aes c>,` as `<f, aes c>`). A file already in
  absolute octaves, one that switches mode inside its music, and one that cannot be converted
  exactly are sent as they are; a candidate that cannot be
  brought back is offered in absolute octaves or not at all.
- **Everyday requests get the construct made for them.** The language description the AI reads
  (docs/GRAMMAR_FOR_LLM.md) has a new *Common requests* section — add chords (a chord track
  with its score row, not `@chord(…)` on every note, as it used to answer), add lyrics, add a
  bass line or a part, a second voice on the staff, guitar tab, repeats and endings, transpose,
  triplets, dynamics, meter and tempo — each with a whole example the compiler checks clean,
  and a warning that every section restarts its octave chain. It also gained the named voices
  and the four annotations it lacked (`@harmonic`, `@stopped`, `@snapPizz`, `@pluck`), and lost
  the notes about MusicXML and LilyPond export the AI never needs.

### Ghost Completion shows

- **It no longer picks a model VS Code keeps for itself.** Its automatic choice — a small model,
  known by its name — took `copilot-dictation-cleanup-nano`, VS Code's own dictation clean-up,
  which refuses every extension ("only available to VS Code core"): every request failed in 5 ms
  and nothing ever showed. Such models are left out of every choice (and of *Select AI Model…*),
  and one that refuses so is dropped for the session, the next request taking another.
- **It keeps showing after an automatic bar line.** Asking again there replaced VS Code's first
  request, and the second waited on the cancelled first's answer — nothing, unlogged; it now asks
  afresh. A cancelled request is logged too.
- **A "bar" that is words is refused**: a comment compiles, so `// Next measure |` and the file's
  opening comment had been offered as the next bar.
- **The status bar says what it is doing**: *asking <model>…* while the model works, then *the
  next bar is shown — Tab to accept*, or why there is none (cancelled, does not compile, no
  model, the model's error).
- **It offers the next bar where bars are written**: after a bar line with only the block's
  closing `}` after the caret (`m { c4 d e f | }`) — it used to ask only at the very end of a
  line, so a part written on one line never got a suggestion — and right after the bar line the
  typing aids write for you, which VS Code did not ask about by itself.

### A shorter Settings screen, and your own New Score template

- **The settings come in five groups** — Preview, Playback, Editing, AI, Scans and Fonts — and
  13 instead of 23. Nine tuning values left the Settings screen but still work written in
  `settings.json`: `preview.autoRefresh` / `refreshDelay`, `chordShapes.includeStretch`,
  `import.relativeOctave`, `ai.omrFixImages` / `omrFixVerify` / `omrFixBatch`, and `serverPath`
  / `trace.server` for a server you build yourself.
- **The preview always shows the `@todo` marks**; `preview.highlightTodos` is gone. Instead,
  **exporting an SVG, PNG or PDF of a score that has `@todo` marks asks whether to draw them**
  (as `lysc … --todo` does).
- **Lily#: Edit New Score Template** opens the template New Score starts from — a copy of the
  built-in one the first time — to make it yours (a `paper { size letter }`, your name as the
  composer, the parts you always write); **Lily#: Reset New Score Template** goes back.
- Descriptions name today's commands: *Ask AI…* (it was *Transform Selection*), *Accept All*.
- **Two AI models, not three: `lilysharp.ai.editModel`** for the features that change the music —
  Ask AI… and Fix OMR Marks with AI… — and `ai.ghostModel` for Ghost Completion, which needs a
  fast one. `lilysharp.ai.model` and `ai.omrFixModel` are gone and no longer read: pick again with
  *Lily#: Select AI Model…*, whose entries are now *Ask AI… (Ctrl+I) and Fix OMR Marks with AI…*
  and *Ghost Completion*.
- **`lilysharp.playback.output` is now `lilysharp.playback.midiOutput`** ("Playback: Midi Output"):
  it names a MIDI port, not an audio output. The old key is no longer read — choose the port again
  with *Lily#: Choose MIDI Output…*. Its and the sound font's *Choose…* links now stand last in
  their descriptions, just above the box.

### The preview shows its pages as sheets

- **The pages stand apart**: the server leaves a gap of 2.5 staff spaces between two pages of
  the preview (each page its own white sheet), and the pane shows dark through it and around the
  score — dark grey (#2b2b2b) around white pages; under the dark scheme, whose pages are black,
  mid grey (#3c3c3c). The AI candidate panel shows its pages the same way. Exports keep their
  pages edge to edge.
- **Export PDF writes pages of the paper's real size** — A4 is 595 × 842 pt; it was 753 × 1050,
  the music 1.2 times too large.
- **A short score shows its whole page**: a score that fits one page used to be cut under its
  music, an A4-wide strip; the preview and Export PDF now show the paper. Export PNG and Export
  SVG still cut it under the music, for a picture on a web page.

### The AI candidate panel shows that a button was pressed

- **A button sinks while pressed**, and a decision greys Accept, Ask Again and Reject at once
  while the footer says what is happening: *Writing it into the file…*, *Type what to change in
  the box at the top of the window…* then *Asking the AI again: "…"*, or why nothing was written.
  The words take one line between the buttons and never move them; playing says nothing (only
  what keeps it from playing).
- **A bar of the candidate's score can be selected** — click it beside its notes; it is lit pale
  blue — and Play (or Space) starts from it, at its first note. A click on a note still plays
  from that note, and a click off the bars clears the selection.
- **Iterate… is now Ask Again…** — tell the AI what to change about this candidate and it answers
  with a new one; its box is titled *ask the AI again*.
- **Reject closes the panel** (the status bar says the file is unchanged); it used to leave the
  candidate standing, as if nothing had been clicked.

### Fix OMR marks: every row's Accept in the primary colour

- **Each row's Accept is drawn as Accept All is**, in the button colour, whether or not the row is
  ready; it used to take that colour only on a ready row.

### Remove All String Numbers

- **Lily#: Remove All String Numbers** (right-click menu and the command palette) removes every
  `\1` … `\9` from the file, so the tab chooses every string itself — for a book brought over
  from LilyPond, which needed most of them written. One undo puts them all back.

### Hear an AI candidate before accepting it

- **▶ Play in the candidate panel** (or Space) plays the pane shown — the candidate (After) or
  the music as it stands (Before) — through the file's preview, with its sound font or MIDI
  output; ■ Stop stops it, and Accept, Iterate or Reject do too. With no preview open the panel
  says to open one.
- **A click on a note plays from it**, in either pane (a click on a rest or a mark, from the
  note before it).
- **Iterate's question, closed or left empty, goes back to the candidate** to be decided again;
  it used to end the transform and drop the candidate unapplied.

### Ctrl+I on an empty line works on the whole score

- **With nothing selected and the caret on an empty line, Ctrl+I transforms the whole file** —
  the input box says so (*transform the whole score with AI*), and so does the progress
  notification. It used to stop with "select some notation". On a line of music it still takes
  that line, and a selection still takes the selection.

### Ctrl+I shows that it is working

- **A notification follows the AI transform's steps** — *asking copilot/…*, *generating…*,
  *validating candidate…*, *rendering candidate…*, with a Cancel button — and closes when the
  candidate panel opens. Until now only a small status-bar spinner said anything, so it was not
  clear the instruction had been taken. The range is no longer shaded while the AI works: its
  change need not stay inside it.

### The status bar says where a note stands

- **On a note or a chord: the part, the bar the page prints, the beat and the pitches** —
  `bar 12 · beat 2 + 1/2 · D4`; on a transposing part what it sounds too (`D4 sounds C4` on a
  clarinet, `E2 sounds E1` on a bass).
- **On a `time`, a `tempo`, a dynamic or an articulation: what it means** — `time 6/8: 2 beats
  of a dotted quarter`, `tempo 4 = 90: … a quarter lasts 0.67 s` (a marking alone is only
  printed), `@mf: mezzo-forte - moderately loud · plays at velocity …`, `@staccato: short,
  detached`, `@rit … @!rit`.
- **On a section a `form` names: its length and which time this is** — `section A: 8 bars ·
  the 2nd of 3 times this form names it`.

### Two slips against an instrument preset are warned

- **`instrument bass octave 2`** (LYS1050): the octave is the written register, and the preset
  already plays an octave below the page — the part would sound two octaves low.
- **`instrument ukulele tuning guitar`** (LYS1051): a tuning of another instrument's strings.

### The instrument completion says what each preset sets

- **After `instrument `, each preset in the list shows its defaults** — beside the name its
  instrument (`alto-sax`: *Alto Saxophone*), and in the details pane one line each: the clef, the
  MIDI sound, the octave (a bare c is written C3), the tuning with its open strings, the
  transposition (written C3 sounds C2) — what every preset has first, so each stays on its line
  from one candidate to the next and the presets can be compared before one is picked.

### A stringed midiInstrument strums

- **`midiInstrument "acoustic guitar (steel)"`, `"slap bass 1"`, `"cello"`, `"banjo"` …** sound
  their open strings as a `tuning` does (a bass's one at a time) when stepped, typed or
  completed; an instrument without strings keeps its one note.

### A repeat's count steps

- **On the `3` of `:|*3`, Ctrl+Shift+Up / Down play the repeat once more or once fewer**, down
  to 2 (what `:|` alone plays).

### A tuning's strum keeps its time

- **The open strings sound one after another even with the preview behind another tab** — a
  completed or typed `tuning` sounded one string, then the rest at once as a chord: each string
  was a timer in the preview page, and a hidden page fires its timers about once a second. The
  strings are timed on the audio clock now (and, through a MIDI output, by the extension).
- **A bass's strings sound one at a time** — `tuning bass…` and `instrument bass…` strike each
  string as the one before stops, at the same pace as a guitar's strum, instead of building a
  low, muddy chord.

### The status bar says what the setting under the caret does

- **Rest the caret on a setting and the status bar explains it in one line** — `clef bass:
  middle line D3 · a clef moves no note`, `key d minor: 1 flat (B♭) · the relative major is F`,
  `octave 3: a bare c is written C3`, `transposition 8vb: … written C4 sounds C3`, `tuning
  ukulele: 4 G4 · 3 C4 · 2 E4 · 1 A4 - re-entrant`, a `midiInstrument`'s GM number and family,
  an `instrument` preset's defaults, a staff group, a bar line (`:|*3` plays 3 times), a page
  size. In the status bar, not a hover, so nothing covers the text.

### Hovering an instrument preset lists what it sets

- **`instrument bass` hovers as its defaults** — `clef bass`, `octave 3` (a bare `c` is written
  C3), the transposition with both pitches (written C3 sounds C2), `tuning bass` with its open
  strings, and the `midiInstrument` sound. A property the part writes itself strikes the line
  it replaces.

### Tuning words are camelCase

- **`banjoOpenD`, `guitarDropD`, `tenorUkulele`, …** — the 19 tuning words of several words are
  camelCase now, in completion, highlighting and Ctrl+Shift+Up / Down; the old `banjoopend`
  spellings are unknown (breaking).

### A dashed bar line in a score of two or more staves

- **`!` is drawn when the score has two or more staves** — it vanished from every staff before
  (one staff drew it); in a `staffGroup` it runs across the staves.

### Ctrl+Shift+Up / Down pick a font and a MIDI instrument

- **On a section a `form` names, and the part a lyrics track `sings`, they switch to the file's
  next / previous one**, in the order declared.
- **With a note's length selected they step the length** (Up longer, dots kept), and **with a chord
  name selected its quality** (`C` → `Cm` → `C7` …, root and bass kept). The selection stays on the
  new text; a caret keeps stepping the pitch and the diagram's shape as before.
- **On a bar line they switch its look**: `|` → `||` → `|.` → `!` (the repeat bar lines left alone),
  in the music; in a `form { }` the form's signs — `|` (a plain divider there) `||` `|:` `:|` `:|:`
  `|.` `!` — the order the form's completion now lists them in, right after the section names.
- **On a number in the music they step it**: a `tuplet`'s ratio through the usual ones (`3/2` →
  `4/3` → `5/4` …), a `repeat tremolo N` and a rest's `R1*N` by one, a `partial`'s length through
  the note values (Up longer).
- **On a part's `instrument` preset they step the presets**, and the new one sounds (typed or
  completed too): a preset with strings strums its open strings as a `tuning` does (a ukulele's
  high G first), a piano hand sounds a Cmaj7 (open and low in the left hand), any other one note.
- **On a value word right after its keyword they step its values**, in the order `Ctrl+Space`
  lists them: `transposition`, `pedal`, `pitch` (a file's, a part's, a score's), every layout word
  (`barNumbers`, with `every N`'s number, `accidentals`, `sectionLabels`, `markTempo`, the chord
  words …), a `paper` `size`, `chords … as` / `tab … as`, a fonts entry's `as serif` / `sans`.

- **On an entry of a `fonts { }` block, `Ctrl+Shift+Down` / `Ctrl+Shift+Up` write the next /
  previous font for its key** (down / up the list as `Ctrl+Space` shows it), so the fonts can be
  tried one press at a time: on `music` the music
  fonts this machine has — Emmentaler, Bravura, Leland, Petaluma, then any SMuFL font in
  `lilysharp.fontPaths`, `LILYSHARP_FONT_PATH` or the SMuFL folders; on a text key (`bend`,
  `serif`, `lyrics` …) the faces its completion offers.
- **On a `size` / `step` in a `fonts { }` block they change its number**: `size` by 0.1 staff
  space (PageUp / PageDown: by 1), `step` by one font-size step; Up is larger.
- **On a part's `midiInstrument "…"` they step through the 128 General MIDI names** — Down down
  the list (program 1 at the top), Up back up; `Ctrl+Shift+PageUp` / `PageDown`: a family of eight
  at a time — **and the new instrument
  sounds** — also when the name is typed or completed (the caret passing over it stays silent).
- **On a part's `tuning` they step through the tunings** — Down down the list `Ctrl+Space` shows,
  Up back up; `Ctrl+Shift+PageDown` / `PageUp`: a family at a time — guitars, basses, violin /
  viola / cello, banjos, ukuleles — **and the open
  strings sound, string after string from the highest-numbered** (a ukulele's high 4th-string G
  first, then C E A), typed or completed words too.
- **On a `clef`, `Ctrl+Shift+Up` / `Down` now step one clef at a time, in the order `Ctrl+Space`
  lists them** — `treble` at the top, Down down the list, Up back up — and **`Ctrl+Shift+PageUp` /
  `PageDown` jump a group** to its usual clef (`treble` ⇄ `alto` ⇄ `bass` ⇄ `percussion`). Before,
  Up / Down walked only `bass` `tenor` `alto` `treble` and PageUp / PageDown moved `treble` / `bass`
  an octave.
- **On a score's `grandStaff` / `staffGroup` / `choirStaff` / `condensedStaff` / `combinedStaff`,
  `Ctrl+Shift+Up` / `Down` switch it** in the order `Ctrl+Space` lists them (Down down the list),
  keeping the staves inside — into and out of the one-staff kinds the `staff` rows and the bare
  names are rewritten; `combinedStaff` is offered only to two parts, the number it takes.
  `Ctrl+Shift+PageDown` / `PageUp` jump between the bracketed groups and the one-staff kinds
  (`grandStaff` ⇄ `condensedStaff`).
- **On a score's `staff` / `tab` row they switch the one to the other** (`staff gt` ⇄ `tab gt`).
- **On the part a score row names (`staff melody`'s `melody`) they switch to the file's next /
  previous part**, in the order the parts are declared.
- **A score row's clef word steps like a clef** — the `alto` of `condensedStaff alto { … }`, a
  `combinedStaff`'s, a `staff bass gt`'s — through the five a clef inside music takes.
- **A second `as` in a staff row is one clear error with a quick fix** (LYS0042):
  `staff melody as pitch transposed as lines 1` says *one 'as' takes every selector after it* on
  the extra word — instead of three unrelated errors — and the fix deletes it.
- **On a staff row's `as lines N` they change the line count** (`as lines 1` → `2`, 1 to 5), **and
  on its `as` selector word they switch the selector** — `lines` / `removeEmpty` / `pitch`, each with
  its first value, the ones the row already writes passed by — and the `removeEmpty` / `pitch` values.
- **On a percent mark, `Ctrl+Shift+Up` / `Down` change the bars it repeats**: `%` → `%2` → `%3`,
  and back to `%`.
- **Completing `condensedStaff` / `combinedStaff` in front of a written group body puts it onto one
  staff**: `▮ { staff treble melody  staff treble p2 }` becomes `condensedStaff treble { melody p2 }`
  (the `staff` words go, the common clef is written once; staves of different clefs keep the body).
- **Completing `condensedStaff` / `combinedStaff` opens the clefs at once**: `{ }` (no clef — the
  first part's) and `treble` `treble_8` `alto` `tenor` `bass`; each writes its braces and opens the
  part names inside.
- **`tuning` completes its words**: `Ctrl+Space` right after `tuning` in a part header lists the
  tunings, family by family, each with its open strings; picking `tuning` from the property list
  opens that list at once.

### Fix OMR marks with AI

- **Lily#: Fix OMR Marks with AI…** rewrites the bars an OMR reader marked as doubtful (`@todo`),
  one request a bar, only when you run it: pick the bars (the least sure first, the ones below
  the scan view's slider checked, the estimate in the title), and review every proposal in the
  *Bar fixes* panel beside the scan's crop of the bar and the score as it is — with the model's
  reason and the gates it passed (compiles without a new error, fills its meter). Each bar has
  **Accept** — written into the `.lys` at once (its own Ctrl+Z), and the row leaves the panel —
  and **Discard**, which drops the row; **Accept All (N)** writes, as one edit, the rows that are
  ready (the AI's bars that pass every gate, and your edits that compile and fill their bar; their
  Accept is the highlighted one), and **Discard All** closes the panel writing nothing more. The
  panel closes by itself when its last row goes. A click on a bar shows it in the editor, its
  line lit light blue (the caret at its start, nothing selected); under the pictures the two
  lines are compared piece by piece (what goes struck through in red, what comes in green), and
  the pictures paint the same notes the same colours; a `@todo` is shown as the bare word; a bar
  with no proposal to write (the model read it as right, gave none, or gave one that did not
  pass) is accepted as "remove its `@todo`", the notes left as they are; the marks go with the
  lines. A bar the model cannot read stays marked and says why. The model is the one *Lily#:
  Select AI Model…* names for it (`lilysharp.ai.omrFixModel`); more than
  `lilysharp.ai.omrFixBatch` bars (25) asks first; the *Lily# AI* output channel keeps a line a
  bar.
- **The model is shown the scan of each bar** — the crop of the page the reader read, with a
  little margin — not only the text (`lilysharp.ai.omrFixImages`, on; a model that takes no
  image is sent the text alone, and the output channel says so). Two more doors to the same
  command: **Fix this bar with AI…** among a `@todo`'s quick fixes (that one bar, no list), and
  **Fix N marks with AI…** in the scan view's head, N being the marks its slider shows.
- **The reader checks each proposal against the scan before it is shown** — a third gate,
  *verify*, beside *compile* and *length*: `omr verify` compares the bar as proposed with the
  page (a reader that reports `verify-bars`; `lilysharp.ai.omrFixVerify`, on; a few seconds a
  bar). A proposal the scan contradicts is shown with *verify ✗* and its reason, and *Accept
  All* leaves it alone. The reader's other readings of a doubtful bar (`readings` in
  `x.omr.json`) go to the model as hints.
- **The bar to write can be edited in the panel**: a click on the text under the proposal opens
  it; as you type, the proposal's picture is drawn again with its notes coloured, and the gates
  (compile, length, and the scan's verify when the reader can) are run on your line. *use the
  model's* puts the answer back. A row with no proposal shows the bar as it stands, to be written
  by hand the same way; a click on a note of the picture puts the caret on that note's text.
  Under the pictures a note that keeps its name is compared character by character: `a16` →
  `a,16` greens the `,` alone and strikes nothing in `a16`, `b4` → `b'8` strikes the `4` and
  greens the `'8` (the pictures still colour the whole note).
- **Lily#: Edit Bars Beside the Scan** opens the bars on the selected lines (the caret's line
  when nothing is selected, up to 30) in the same panel without the AI: **Now**, **Scan** and
  **Draft**, the last the bar to click and edit, its picture and gates following the typing;
  each row's *Accept* writes it. In the editor's menu of a `.lys` with a scan. On a bar with no
  mark the check box beside *Accept* reads `add @todo` (the mark goes on its first note), on one
  with a mark `keep @todo`. Rows written by their own Accept leave the panel and more bars can
  still be added to it.
- **The AI answers a row at a time in the background.** Each row has *Ask AI*; while it waits
  ("waiting for the AI… / asking the AI…", with *cancel*) the other rows can be edited and
  accepted, and the answer replaces that row alone. A row edited meanwhile keeps the edit (*use
  the AI's* brings the answer in); asked from a row being edited, the AI gets the edit as the
  person's attempt and the words beside `keep/add @todo` as their note. *Fix OMR Marks with AI…*
  opens the panel at once, its rows waiting, and fills it as the answers come (no notification,
  no lock on the editor's lines). A second command on the same file adds its bars to the open
  panel instead of replacing it; closing the panel stops the AI.
- **Both commands are in the preview's and the scan view's context menu**, on the bar
  right-clicked: *Fix OMR Marks with AI…* sends that bar alone (a bar with no `@todo` offers *Edit
  Bars Beside the Scan* instead), *Edit Bars Beside the Scan* opens it. In the preview (and the
  editor) they are offered only for a `.lys` with a scan beside it (`x.omr.json`).
- **Transform Selection with AI… in the preview's context menu** — Ctrl+I's transform from the
  score: on the notes selected on the score (shift-click), else on the note right-clicked, else
  on the notes of the bar right-clicked.
- **A bar can be accepted and stay marked**: `keep @todo` beside *Accept* writes the bar with a
  `@todo` still on it, at the note nearest the old mark (the reader's key kept), and the words
  typed beside it as its memo — for a proposal that is better but not right yet. The pictures
  go *Now*, *Scan*, *Draft*, so the scan sits beside the bar it is compared with. The panel is
  *Bar fixes* and its columns the same whichever command opened it; each Draft says over its
  picture where it came from (*AI proposal*, *AI proposal, edited*, *your edit*, *waiting for
  the AI…*, *the bar as it stands*).
  The model is told the page decides: the meter is a check on a reading, the reader's note and
  the compiler's messages say where to look, not what to write, and a bar is never padded with
  spacer rests or dots to make the count come out.
- **`lysc` ships inside the extension**, beside the language server (`server/`, 0.4 MB, the same
  runtime). The OMR reader engraves with it to check a scan against the text — after an import,
  on save (`lilysharp.omr.verifyOnSave`) and as the AI fix's *verify* gate — and found none on a
  machine without `lysc` on its PATH, so all three checks were skipped with no more than a line
  in the output.

### The caret's bar

- **A caret before a bar's first note lights that bar in the preview** — on `voice {`,
  `tuplet 3/2 {`, `break` or the indentation of the line the bar starts on; before, the bar lit
  only once the caret reached its first note.

### Chord symbols as a chart prints them

- **A chord symbol may be written in any of its printed spellings** — `CΔ7`, `Cø7`, `C°7`,
  `C+7`, `C-7`, `CM7`, `Cmi7`, `C7no3`, `B♭7`, and the parenthesized alteration list with
  spaces or commas inside (`C7(b9, #11)`, `Cm7(b5)`, `C(add9)`, `Cm(maj7)`, `C7(9)` = C9) —
  in a chords row, an `@chord(…)` and a `chord(…)` item; the preview prints the canonical name.
  `C-5` and a glued `b`/`#` inside the quality (`C7b9`) are refused, and the Problems view
  names the fixes (`C(b5)`; `C7(b9)` or `C7-9`).
- **The hover and the playback treat a slash bass that is a chord tone as an inversion**: `C/E`
  sounds E3 G3 C4 (the E once, below), a bass outside the chord (`C/D`) sounds under the whole
  chord.

### `@cross` with no other staff

- **The Problems view reports an `@cross` whose part has no staff beside it** (LYS4031), and
  says to write `@dead` or `@notehead(cross)` for an x head.

### A chord symbol, figured bass and a chord diagram on a grace note

- **`@chord`, `@figuredBass` and `@diagram` on a grace note are drawn in the preview** — the
  name over the grace, the figures under it, the diagram at full size — and the Problems view
  no longer says they are not engraved.

### `@todo` on a grace note

- **A `@todo` on a grace note, chord or rest is ringed and its memo set in the preview**, as a
  full-size note's is (below for `.down`); the Problems view no longer says it is not engraved.

### A space after a percent mark writes its bar line

- **Type `%` and a space, and the `|` is written for you** (`| % | `) — a percent mark is its
  bar (`%N` its N bars), so the space after one alone in its bar writes the bar line as it does
  after the note that fills a bar; `%␣%␣%␣` leaves `% | % | % |`. (The compiler now also reads
  `% % %` with the bar lines left out as that same spelling.) A `break` may stand before the
  mark; a mark with music before it in the bar, or at the start of a block, writes nothing.

### Play through a MIDI output — your DAW, a VST host, or Windows' own synth

- **`lilysharp.playback.output` names a MIDI output port of this machine** (**Lily#: Choose MIDI
  Output…** lists them, and the setting's description links to it), and the Play button,
  `Alt+P` / `Alt+M` and the auditions sound there instead of the preview's synth. On Windows the
  *Microsoft GS Wavetable Synth* plays with no setup; a virtual port (loopMIDI on Windows, an IAC
  bus on a Mac, the ALSA sequencer on Linux) carries the notes into a DAW, a VST host or a
  hardware synth. Each part keeps its channel and sends its General MIDI program (its
  `midiInstrument` or preset), the drums on channel 10, a quarter tone as a pitch bend — the
  same events the exported MIDI holds — and the follow-along highlight runs from the clock the
  language server answers with. A port that is not there, or a machine without one, makes the
  preview play its own synth for that Play, with the reason in the status bar. The ports are
  reached through each system's own API (winmm, CoreMIDI, the ALSA sequencer); tried so far on
  Windows.

### Ctrl+Shift+Up / Down convert the octaves from an `octave relative` / `octave absolute`

- **On an `octave absolute` / `octave relative`** — the file's or one inside music —
  `Ctrl+Shift+Up` runs *Convert Octaves to Absolute* and `Ctrl+Shift+Down` *Convert Octaves to
  Relative* (`Ctrl+Shift+PageUp` / `PageDown` do the same): the whole file is rewritten into that
  mode, every note keeping its pitch. To change the word alone, type it.
- **A `@todo` memo on the lower voice goes below the staff by itself** — the stems-down voice
  of `voice { } { }`, or the second part of a `combinedStaff` — where that voice is read, with
  no `.down` to write; `.up` keeps it above. The upper voice's, and a single voice's, stay above.
- **Convert Octaves to Relative keeps the file's `octave` line**, rewriting it to `octave relative`
  (it used to remove the line, relative being the default — so the key's Down made it vanish). A
  file whose only directives stood inside music gets the line at the top, after the header; a file
  that never wrote one is left as it is.

## 0.13.0

### Ctrl+Shift+Up / Down step a note to the next note of the key; the octave moves to PageUp / PageDown

- **`Ctrl+Shift+Up` / `Ctrl+Shift+Down` now move a note to the next note of the key in force**,
  spelled as the signature spells it: `key c major` walks the white keys (`c` → `d` → `e`),
  `key f major` steps `a` → `bes` → `c`, `key g major` `e` → `fis` → `g`. A minor key walks its
  signature and its leading tone (`key a minor`: `g` → `gis` → `a`), a church mode its own, `key custom …` the notes it writes; a
  note off the key steps to the nearest note of it that way (`key c major`: `cis` Up → `d`,
  Down → `c`). The note keeps its pitch: where the new letter would land in another octave the
  octave marks are corrected (`b'` → `c''`; in relative octaves `f b` → `f c'`). A chord member
  moves alone; on the chord's `>` or its duration the chord inverts — Up raises its lowest member an octave (`<c' e' g'>` → `<c'' e' g'>`), Down lowers its highest, the others keeping their pitches (PageUp / PageDown there still move the whole chord, `<c' e' g'>'`); a selection moves every note in it. The
  flats are written the file's way (`ees` / `aes`, or `es` / `as` where the file writes those).
  On an `@chord` or a chords-row entry the keys step the shape as before. **Breaking:** the
  octave step moved to **`Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown`** (same command ids,
  `lilysharp.stepUp` / `lilysharp.stepDown`; the new pair's ids are `lilysharp.stepSemitoneUp` /
  `lilysharp.stepSemitoneDown`, named when the step was a semitone). Off a note, those keys keep
  VS Code's own *Move Editor Left / Right in Group*.

### Ctrl+Shift+Up / Down step a dynamic, an articulation, a time, a part's octave and a transpose

- **On a dynamic** (the caret after its `@`) either pair steps it a level, `pp` → `p` → `mp` →
  `mf` → `f` → `ff` (`ppppp` to `fffff`). On `@cresc` / `@decresc` / `@dim`, Up writes `@cresc`
  and Down `@decresc` — the same keys, nothing new to remember.
- **On an articulation** (the caret after its `@`) either pair steps it along its group — Up
  towards the up-bow, the hammer-on, the longer, the stronger, the one above — and stops at
  either end: `@downBow` → `@upBow`, `@pullOff` → `@hammerOn`, `@staccatissimo` → `@staccato` →
  `@portato` → `@tenuto`, `@accent` → `@marcato`, `@shortFermata` → `@fermata` → `@longFermata`,
  `@mordent` → `@prall`, `@reverseTurn` → `@turn`, `@trill` → `@pralltriller`, `@heel` → `@toe`,
  `@scoop` → `@plop`, `@fall` → `@doit`, `@breath` → `@caesura`, `@stemDown` → `@stemUp`; Down
  goes back. The status bar lists the group from the top down (`upBow / downBow`), the way the
  keys go. A `.up` / `.down` stays. A mark in no group (`@tap`, `@harmonic`), a dynamic on no ladder (`@sfz`) and a
  bare `@chord` on a `<…>` chord step the note, member or chord they are written on instead —
  `<c' e' g'>@chord` inverts the chord, as from its `>` (owner's request 2026-10-17).
- **On a `time`** `Ctrl+Shift+Up` / `Down` step the beats by 1 (`3/4` → `4/4`), and
  `Ctrl+Shift+PageUp` / `PageDown` walk the common meters by the length of the bar,
  `3/8` `2/4` `6/8` `3/4` `2/2` `4/4` `9/8` `12/8` (`6/8` ⇄ `3/4` is one press).
- **On a part's `octave N`** either pair steps N by 1, 0 to 8; the part's bare notes move with it.
- **On a `transpose`** `Ctrl+Shift+Up` / `Down` move the target a semitone, spelled so the
  transposed key has the fewest sharps or flats (from the file's first `key`), and the status bar
  says how far; `Ctrl+Shift+PageUp` / `PageDown` add or take an octave mark. `transpose` still
  takes a pitch, not a number of semitones — a number would leave the spelling open.
- **On the file's `shift`** either pair steps it a semitone (`shift +1` → `shift +2`, −11 to
  +11) and the status bar names the key the piece lands in (`shift +1: key c major -> des
  major`). A top-level `shift N` is new in Lily# itself: it moves the whole piece — every
  part, its own `transpose` included, the key signatures and the chord rows — the karaoke
  move; see the compiler's changelog. The `+1` the completion leaves selected steps too: a
  selection with no note in it that lies within one steppable thing (a tempo's number, a
  dynamic, the shift) now steps that thing instead of doing nothing.

- **A new score's first lines point at the step keys**: File ▸ New File… ▸ Lily# Score now says
  to put the caret on a note, the tempo, the key or the clef and press `Ctrl+Shift+Up` / `Down`
  or `Ctrl+Shift+PageUp` / `PageDown`. The preview's `Ctrl+K V` hint is gone from it.

- **Lesson 1 practises the step keys, and the other lessons drop their `Ctrl+K V` line**: step 4,
  after writing `@mf`, has you press `Ctrl+Shift+Up` on it (`f`) and `Ctrl+Shift+Down` twice
  (`mp`). The preview opens by itself, so lessons 2-12 no longer start with `// Preview: Ctrl+K V`;
  lesson 1 still says how to bring it back.

- **Fixed: a digit typed in an additive `time` went to a duration**: in `time 2+|/2`, typing `3`
  wrote `time 2+/32` — the `/2` was read as a slash note. An additive meter, whole (`3+2/8`) or
  half typed, is now a meter to the typing aids, and the digit is typed as pressed.

- **A click on a mark in the preview — a fermata, a dynamic, an `@chord` — puts the caret after
  its `@`**, so `Ctrl+Shift+Up` then steps the mark (`@fermata` → `@longFermata`) and not the
  note it is written on: the click used to land just before the `@`, which is the note's own
  place, and the step moved its pitch. A note, a bar and a title land where they did.

- **Convert Image/PDF to Lily# (.lys)… asks for the Scan Import extension before the file
  dialog** when the reader is not installed, instead of after you had chosen the files — and the
  Explorer's right-click on an image or a PDF offers it the same way on Windows, where it used
  to show only once the reader was installed.
- **A Scan Import older than this Lily# is written for is offered its update** when a scan is
  read (Lily#'s own floor, 0.3.0 today; keeping the extension current is VS Code's auto-update,
  which Lily# does not repeat), and the read goes on with the old one if you decline. A reader
  speaking an older protocol gets the same *Update Scan Import* button instead of a bare error.
  The reader is the extension's, or the one `LILYSHARP_OMR_PATH` names: the third place Lily#
  used to look in — a copy under its own storage, from the download plan the extension replaced,
  never written since — is gone, so no copy there can stay old outside the Marketplace's updates.

### Ctrl+Shift+Up / Down step a clef

- **On a `clef`, `Ctrl+Shift+Up` steps to the clef for higher notes and `Ctrl+Shift+Down` to the
  clef for lower ones** — `clef bass` → `clef tenor` → `clef alto` → `clef treble`, stopping at
  either end — a part header's `clef` (`part lh { clef bass }`) or a `clef` inside music. Any
  other clef steps from where it sorts (`clef treble_8`: Up → `alto`, Down → `tenor`).
  `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` move `treble` and `bass` an octave
  (`treble_8` ⇄ `treble` ⇄ `treble^8`, `bass_8` ⇄ `bass`; inside music only `treble` ⇄
  `treble_8`). Only the clef changes, not the notes after it.

### Ctrl+Shift+Up / Down walk a key round the circle of fifths

- **On a `key`, `Ctrl+Shift+Up` adds a sharp and `Ctrl+Shift+Down` a flat** — the key a fifth up
  or down: `key c major` → `key g major` → `key d major`; Down → `key f major`. The mode stays
  (`a minor` → `e minor`, `d dorian` → `a dorian`), the walk stops at seven sharps or flats, and
  flats are written the file's way (`ees` / `es`). Only the signature changes, not the notes after
  it. `key custom …` steps nothing.
- **On a `key`, `Ctrl+Shift+PageUp` switches to the parallel key and `Ctrl+Shift+PageDown` to the
  relative key** — `key c major` ⇄ `key c minor` (the same tonic), `key c major` ⇄ `key a minor`
  (the same signature). Major and minor only; a church mode says so.

### The step keys change a tempo: by 1, or by 10

- **On a `tempo`, `Ctrl+Shift+Up` / `Ctrl+Shift+Down` change the metronome number by 1, and
  `Ctrl+Shift+PageUp` / `Ctrl+Shift+PageDown` by 10** — the caret anywhere from `tempo` to its
  last value (`tempo "Allegro" 4 = 120` → `130`). Only the beats per minute step, never the beat
  unit or a `swing 16`; the number stops at 1. A tempo with no number (`tempo "Allegro"`,
  `tempo swing`) steps nothing, and the status bar says so.

### Guess Section Key reads the chord names too

- **Lily#: Guess Section Key… now reads a section's chord rows as well as its notes** — a
  `chords { }` row written in the section, or a chord track's `section` — each chord weighted by
  how long it sounds in the bar, and the last chord taken as the section's ending. A section of
  chords alone is guessed too. On the sections in our test books that write both a key and a chord
  row, the written key came first in 48 of 64, where the notes alone gave 38.

### A space after the note that fills a bar writes the bar line

- **Type `c d e r` and a space, and the `|` is written for you** (`c d e r | `) — when that note
  brings the bar to exactly the meter, at the end of what you are writing. Durations carry from
  the bars before as the compiler carries them, and the meter is the `time` in force. Where the
  bar cannot be counted for sure (a tuplet, grace or voice block, a pickup, a multi-bar rest) it
  writes nothing. Typing `|` and a space yourself right after is absorbed, one Ctrl+Z takes the
  bar line back, and `lilysharp.typingAids.enabled` turns it off with the other typing aids.
  Bare durations count (`c8 8 8 8 8 8 8 8`). In `voice { } { }` it moves on instead: the first
  voice's first bar full writes `} { ` (the next voice), and a later voice as long as the first
  writes `} ` (the span closes). No bar line is written inside a tuplet, a grace or a repeat.
  A closed voice span counts in the bar it stands in, as long as its first voice
  (`voice { c d } { d e } c2` + space writes the `|`).

### The preview keeps the caret's bar lit

- **The bar the editor's caret is in stays lit on the preview**, as the scan view lights it:
  each staff's bar from its first note to the bar line closing it (every printed copy), and it
  follows the caret and the edits.

### The preview frames what the scan boxes, part for part

- **The red dashed frame the preview draws for an OMR reader's mark is round the same thing as
  the reader's box on the scan**: the bar of the one part the mark is on; for a bar whose music
  does not fill its time, the bars of the parts that are off (two, where the reader boxed two);
  for a mark on the bar's stems or tuplets, every part (owner's request 2026-10-17: "なるべく
  ピンポイントに", and the same region on both). Until now the preview framed the whole system's
  bar, every part, whatever the mark. The frame follows the bars' lines in the `.lys` through
  the edits, as the hover between the two views does, so a section played twice frames both
  copies; a `@todo` the scan does not know (written by hand) frames the staff's bar it is written
  in.
- **And the scan frames such a mark part by part too**: a mark over two parts' bars is two
  frames on the scan, one per part-bar, where the reader drew one box round both (owner's
  report 2026-10-17: "破線の大きさが揃わない"). The frames share the mark's key, so the slider
  and a resolve take them together, and the slider's count stays a count of marks.
- **The preview's frame is as tall as the scan's**: two staff spaces above the staff's top line
  and two below its bottom one, the box the reader draws on the scan, instead of the staff's
  lines exactly (owner's request 2026-10-17: the roomier frame is the easier to see).

### The scan and the preview are cut alike at the top, and both show their title at the top

- **With *Scroll with the preview* on, the two panes are cut off alike at their top edge**
  (owner's request 2026-10-17): the bar at the top of the one you scroll is put at the top of
  the other with the same share of it out of sight — half a bar hidden here is half a bar hidden
  there — instead of a little below the edge whatever the cut.
- **Scrolling either view all the way up takes the other all the way up too** (same day). Each
  used to put the other's first bar at its top edge, which pushed the title — the score's on the
  preview, the page's head on the scan — out of sight.

### A mark on the scan is a dashed red frame, and the bar under it is still a bar

- **The red frame round a mark on Show Original Scan is dashed, as the preview's frame round a
  flagged bar is** (the same red, the same dashes; owner's request 2026-10-17). It is only a
  frame now: the mouse over it tints the bar under it blue, as anywhere else on the bar, and a
  click goes to that bar. Until now the frame was solid, filled red under the mouse, and its
  click went to the `@todo` itself; the memo and the reader's confidence still show as its
  tooltip, and the editor's caret on the `@todo` still lights its frame.

### Ctrl+wheel zooms the scan

- **Show Original Scan zooms with Ctrl+wheel**, as the score preview does (25% to 400% in steps
  of 10%; owner's request 2026-10-17). 100% is a page as wide as the pane; the point under the
  mouse stays under it, the zoom shows for a moment at the bottom right, and each scan keeps its
  own zoom while it is open. The bars and marks on the pages scale with them.
- **The scan's right-click menu is *Fit Width* and *Reset Zoom (1:1)***, as the preview's, in
  place of the webview's own Cut, Copy and Paste, which had nothing to act on (same day). Fit
  Width is 100%, a page as wide as the pane; 1:1 shows the page at the size it was read at, one
  pixel of the scan to one on the screen (within 400%). Both are in the Command Palette too
  while the scan is the active panel.

### The scan view scrolls when you drag a page

- **Show Original Scan scrolls when you drag a page** with the left mouse button, as the score
  preview does (an open hand over the pages, a closed one while they move; owner's request
  2026-10-17). A press becomes a drag only once the mouse has moved a few pixels, so a click on a
  bar or a red mark still goes to the music, and the click that ends a drag does nothing. The
  head line, its checkbox and slider, the scroll bars and touch work as before.

### The scan view's head stays put

- **The line at the top of Show Original Scan — what was read, *Scroll with the preview*, the
  *Marks below* slider — stays in view while the pages scroll under it** (owner's request
  2026-10-17). The scan's own scrolling (the bar it reports to the preview, the bar the preview
  asks for, the caret's bar coming into view) counts the top of the view from under that line.

### The scan view and the preview light each other's bar under the mouse

- **With Show Original Scan beside the preview, the bar under the mouse lights on both**: hover a
  bar of the preview and the scan lights that bar of that part; hover a bar of the scan and the
  preview lights it (each printed copy, where a section is played again).

### A line that opens on a `%4` keeps its four bars alike

- **A multi-bar percent (`%3` and up) that opens a justified line stands evenly**: its first bar,
  after the clef and the key, used to stretch with the key's width as well, so with five or six
  sharps it came out nearly twice as long as the others and the sign stood off the middle.

### A click on a preview opens its closed score again

- **With the `.lys` closed and its preview still open, a click on the preview opens the `.lys`
  again** and puts the caret on what was clicked (a note, a bar). It opens in the group that
  still has a tab of it, else the leftmost group without a preview, else a new group left of the
  preview. An untitled score that was closed is gone and is not reopened.

### Click a bar in the preview to go to it

- **A click on a bar in the score preview puts the editor's caret at the start of that bar**: its
  first note, rest or chord, in the staff you clicked. A click beside a staff (a lyric line, a
  chord name) goes to the nearest staff of that bar, and the bar under the mouse is tinted. A
  click on a note still goes to the note, a drag still scrolls, and during playback a click on a
  bar plays from there.
- **The scan view (Show Original Scan) and the preview light a bar alike**: the staff alone, in
  the same blue, with no frame — on the scan the bar the caret is in and the bar under the mouse,
  where the scan used to tint the box two spaces past the staff and frame the caret's bar.

### A clef change in mid-line writes the key's sharps and flats out

- After a clef change in the middle of a line, a note its key alters carries the key's ?/?
  (once a bar and note name, until the line ends) — in the preview as on the page.

### The percent repeat: `| % |` after the bars

- **`c4 d e f | % | % | % |`** — a percent repeat is the bars once and a mark a repetition after
  them (`%2` for two bars). The mark is coloured, its hover says how many bars it repeats and how
  many times they sound, and a mark that repeats nothing is underlined with the reason.
- **`repeat percent` / `repeat unfold` are errors with a quick fix** that rewrites the item as
  marks — or writes the music out, for an unfold or a beat. `repeat` now offers `tremolo` alone.

### A clef change on a condensed staff moves every part

- **A `clef` written by one part of a `condensedStaff` changes the staff for all of them**, and
  now the other parts' notes follow it too: they used to stay where the old clef put them.

### A quick fix for LilyPond's script shorthands

- **`c4-.` → `c4@staccato`** in one step: the error on a LilyPond shorthand (`-.` `->` `--` `-^`
  `-_` `-!`) now offers to write the annotation it names, glued to the note.

### Join a part's rests: `layout { compressRests true }`

- **`compressRests true`** engraves whole-bar rests written one after another (`R1 | R1 | R1`,
  typically one per section a part sits out) as one rest with its count, as `R1*3` would be. A
  run stops at a section label, a mark or tempo, a volta, a special bar line, a written break, a
  key/time/clef change, or a dynamic or fermata on the later rest. Completion, colouring and the
  layout snippet know the key.

### A clef for a condensed or combined staff

- **`condensedStaff bass { vla vc }`** (and `combinedStaff bass { … }`) draws the shared staff in
  the clef written before the brace, as `staff bass x` does for one part; without one the staff
  keeps its first part's clef. The twin writes the same `\clef`, and completion still offers the
  part names inside the braces.

### A shared staff places every part under its clef

- **`condensedStaff { vla vc }` and `combinedStaff { … }` drew a later part's notes where its own
  clef would put them**: the cello's C3 landed on the alto staff's B3 space instead of under the
  staff. Every part now reads its pitches under the staff's one clef (the first part's), as
  LilyPond does.

### Short instrument names

- **`part vn1 "Violin I" "Vn. I"`**: a second string on the part is its short name, printed at the
  staff's left from the second system on (LilyPond's `shortInstrumentName`, which the twin writes;
  MusicXML's `part-abbreviation`). Like LilyPond with its default short indent, the short name
  hangs into the left margin. `staff ~vn1` silences both names. A later system no longer prints
  the long name when a paper's `shortIndent` is set.
### Subito dynamics

- **`@p.subito`** prints the dynamic with an italic *sub.* before it and plays it as the plain
  dynamic. The level stands where the plain one would; the word hangs to its left, as LilyPond's
  `make-dynamic-script` draws it (which the twin writes). A side goes after it: `@ff.subito.up`.
  MusicXML writes the words and the dynamic in one direction. The editor offers `.subito` after a
  dynamic.
### One octave rule for both modes (breaking)

- **In `octave absolute`, an `instrument` preset now sets the part's base octave, as it always did
  in relative mode**: `instrument bass` makes a bare `c` C3, `flute` C5. Until now absolute mode
  ignored the preset (bare `c` was C4 whatever the instrument) while `octave N` moved it — so the
  same part sat an octave apart depending on the mode. **Existing files written in absolute mode
  with a preset whose octave is not 4 (viola, cello, bass/contrabass/bass5/bass6, piano-left,
  bassoon, trombone, voice-bass: 3; tuba: 2; flute, piccolo: 5) move by
  that octave**; add `octave 4` to the part to keep their notes where they were.
### Clearer errors for five common slips

- **LilyPond's script shorthands** (`c4-.` `->` `--` `-^` `-_` `-!`) are now one error each that
  names the Lily# annotation (`@staccato`, `@accent`, …), instead of two or three unrelated ones —
  and `a-!` no longer closes the bar with a dashed barline.
- **A second `(` while a slur is open is ignored and named**, and the `)` after it closes the first
  slur — as LilyPond draws it ("already have slur"). Lily# used to draw the inner slur and drop the
  outer one. A grace run's own slur inside a slurred passage is unaffected. A slur mark written
  after a barline (`g1 |)`) is now named where it stands.
- **`octave absolute` in a `part` declaration** says where the mode goes (the top of the file, or
  a part's music in a section), instead of "'absolute' is not an octave number".
- **An unknown instrument preset suggests the one meant**: `voice-alto` → `alto` (only the bass
  voice is `voice-bass`, since `bass` is the bass guitar), `violn` → `violin`.
- **Repeated slashes across a barline** (`/4 4 4 4 | 4 4 4 4 |`) no longer warn LYS1031: a slash
  has no pitch letter to have dropped.
### D.S. / D.C. / Fine clear the notes under the staff

- **A jump instruction under the staff ("D.S. al Coda", "D.C.", "Fine") now drops below the bottom
  staff's own ink** — a low note, its ledger lines, an accent under it, a dynamic — keeping LilyPond's
  outside-staff padding, where it used to hang at one fixed depth and could print through them.
### Reopening the scan

- **A `.lys` read from a scan has a button in the editor's title bar that opens the scan
  again** (*Show Original Scan*, until now only in the Command Palette — closing the scan's tab
  left no visible way back). The scan is found through the `x.omr.json` the reader wrote beside
  `x.lys`, so keep the two together when moving or renaming the file.
### A resolved `@todo` leaves the scan view

- **Deleting a `@todo` from the `.lys` takes its red frame off the scanned page** (shortly after the
  edit), and an undo brings it back. Marks the reader kept out of the `.lys` (the faint dashed
  ones) are not affected.
### The scan view's slider filters the preview too

- **Moving *Marks below* in the scan view hides and shows the same `@todo` marks in the score
  preview** — their rings, memos and leaders, and the red dashed frame of a bar whose marks are
  all hidden; the notes they ring stay. Closing the scan view shows them all again.
### A `@todo` ring round a moved rest

- **A rest marked `@todo` is ringed where it is drawn.** A rest moved up or down by its voice
  (`voice { r4.@todo … } { … }`), by another voice's notes, or by its written pitch
  (`g''4@rest`) used to be ringed at the middle line, beside the rest.
### Drag the preview to scroll

- **The score preview scrolls when you drag the sheet** with the left mouse button (an open hand
  over the sheet, a closed one while it moves). A click on a note still jumps to the editor —
  a press becomes a drag only once the mouse has moved a few pixels, and the click that ends a
  drag does nothing. Shift-click still selects, and touch, the scroll bars and the toolbar work
  as before.
### Grace notes after a note: `afterGrace`

- **`c2 afterGrace { d16 e }` writes grace notes AFTER the note before them** — LilyPond's
  `\afterGrace c2 { d16 e }`, which the twin writes. The run stands at 3/4 of the main note, as
  LilyPond places it: mid-bar it reads as the next note's grace, at the end of a bar it sits
  before the bar line. A tie over it reaches the next note (`g1~ afterGrace { a16 b } | g4`), it
  works inside a tuplet, and the MIDI sounds the run at the end of the main note. MusicXML marks
  the run `steal-time-previous="25"`. Written with no note before it, it is not engraved and
  Lily# says so (LYS4020). `afterGrace` cannot name a part.
### A part cannot be named `as`

- **`part as` is refused at the declaration**, naming the reserved words. In a score `as` opens a
  staff's drawing words (`staff m as lines 1`), and a bare `staff as …` is the unnamed part drawn
  so — a part named `as` could never be placed, and the score used to say "a bare 'staff' renders
  the unnamed part" about a file that named one.

### Ending a hairpin with no dynamic

- **`@!cresc`, `@!decresc` and `@!dim` end a hairpin on their note** — LilyPond's `\!`, which
  the twin writes. The wedge reaches that note's right edge, or the bar line when the note opens
  its bar, as LilyPond draws it. Until now a hairpin could only end at the next dynamic or
  hairpin, and `@!cresc` was refused.

### Additive meters beam by their terms

- **`time 3+2+2/8` beams its eighths 3 + 2 + 2** (and `2+2+3/8` 2 + 2 + 3): an additive
  numerator is the beat structure, as LilyPond reads the twin's `\time #'((3 2 2) . 8)`. Until
  now the page drew the additive meter and left every eighth unbeamed. A plain `time 7/8` still
  beams nothing — LilyPond's table has no grouping for it either.
- **`time 7/8 (2+2+3)`: a beat grouping after the meter.** The signature prints 7/8 and the
  eighths beam 2 + 2 + 3 — LilyPond's `\time 2,2,3 7/8`, which the twin writes. The terms add
  up to the numerator (LYS0041 otherwise). A `time` that only regroups the meter in force prints
  no signature again and regroups the beams from there; a section that writes no `time` returns
  to the file's grouping.

### Chord names on a transposing part

- **A chords row over a staff printed for a transposing player names the chords that player
  reads.** The row is sounding pitch (it belongs to no instrument, and the MIDI plays it so);
  over a B♭ trumpet's part (`score trumpet pitch transposed { chords prog  staff tp }`, or a
  `staff tp as pitch transposed` in a sounding score) concert `F6 B♭7 B°7` prints `G6 C7 C♯°7`,
  spelled in the key the staff prints — the capo's pressed-name road. Until now the trumpet read
  G major under concert names. A row over a sounding staff, or over none, is unchanged.
  The LilyPond twin writes the row under the same `\transpose`; MusicXML writes a transposing
  part's harmonies in its written pitch, as it writes its notes (a reader adds the part's
  `<transpose>` to both).

### `@todo` is information, not a warning

- **A `@todo` mark (LYS4026) is now reported as information**, not as a warning: a mark left to
  check is not a problem in the music. It still lists in the Problems view, and F8 / Shift+F8
  still reach it — after the real warnings, since VS Code orders them by severity. In the editor
  it underlines in blue. `lysc check` prints it as `info:`; `--todo-as-error` and `--no-todo` are
  unchanged. A malformed `@todo(…)` (LYS4027) and a key written twice (LYS4028) stay warnings.
- **The OMR reader's marks it is unsure of are warnings.** Where an `x.omr.json` beside the score
  gives a mark a `confidence` below 0.6 (or none), the mark is a warning; the rest stay
  information. F8 then walks the doubtful readings — a wrong note, a bar's length — before the
  ties and slurs the reader was surer of.
- **The scan view draws a mark by how sure the reader is**: an outline only, darker and a little
  heavier the less sure (1 to 2.5 px, so it does not cover the heads under it); a slider at the top (*Marks below 0.80*, with how many show) hides the surer
  ones, and starts where the reader's own threshold left the `.lys`. Marks the reader kept out of
  the `.lys` (`inSource: false`) draw as faint dashes. The import's message counts them
  ("+40 quiet").

### Scan import (Beta)

- **The OMR reader comes as its own extension, *Lily# Scan Import (Beta)*** (`yotsuda.lilysharp-omr`,
  Windows x64). Lily# finds the reader it carries — after `LILYSHARP_OMR_PATH`, before the global
  storage — and *Convert Image/PDF to Lily# (.lys)… (Beta)* offers to install it when no reader is found. The
  command is in the palette on Windows, before any `.lys` is opened; the Explorer's right-click
  item appears once Lily# is running and a reader is installed, and goes when it is removed, with no
  reload.
- **Import checks what it read right away**: a reader that has `omr verify` engraves the score and
  compares it with the scan while reading (`omr read --verify`), so the first look already carries
  the comparison's marks. `.bmp` scans are offered too.
- The first import says once that the reader is a Beta and where its marks are.
- **The scan view's tab names the original** — `Scan: score.pdf`, `Scan: page1.jpg, page2.jpg`, `Scan: page1.jpg +2` — instead of the `.lys`; hovering a page shows which file and page it is (`score.pdf p.3`).

## 0.12.0

### Lessons

- **Twelve lessons inside the editor.** At the top level of a `.lys` file, Ctrl+Space offers
  `lesson-01-completion`; typing `lesson` lists all twelve. Each one replaces the file (it asks
  first) with a short, playable score that teaches one step: the completion list and the
  preview, notes and octaves, rhythm, keys, expression, form and repeats, lyrics, chords,
  piano, drums (patterns picked from the completion list), a band, and a jazz chart (slashes
  on a one-line staff under chord symbols, in Petaluma). Lessons are kept per language and
  follow the editor's display language where a translation exists (English for now). The New
  Score file points to them, and the same lessons are on the site's Learn pages.

### Language

- **Drum charts: `drums { hats  back  kick }`.** A kit part written as the patterns a drummer
  thinks in, each line a phrase or a block, all played together; the preview draws the hands'
  hits stems up and the feet's stems down. In a drum part, Ctrl+Space also offers fourteen
  stock one-bar patterns (hi-hats, a ride shuffle, backbeat, half time, ghost notes, a flam,
  four on the floor, fills…), each showing its drum grid; picking one writes its phrase.
- **A head in parentheses: `@parenthesize`** — a drummer's ghost note, or any note — offered by
  the `@` completion; on a chord one pair encloses it, on a member that head alone.
- **One staff can print in its player's key**: `staff tp as pitch transposed` (or `concert`).
- **A chord symbol takes `@todo`.** In a `chords` row the mark is glued after the symbol (and
  after its shape group): `Am7@todo("Am7 or C?")`, `F(133211)@todo(o12 "barre?")`, and `r@todo`
  on a no-chord slot. A chord chart has no notes, so a doubt about a chord had nowhere to go.
  It is reported like a note's mark (LYS4026, Resolve this TODO), completed after `G@`, and the
  preview rings the symbol and sets the memo, with room reserved for it. It is the only mark a
  chords row takes; any other is LYS1028.

### Breaking changes

- **A score without `pitch` prints the parts as they are written**, and a page says
  `pitch transposed` where it said `written` (`written` stays where notes are typed). The
  product changelog has the details.
- **An `instrument` preset prints a real name ("Alto Saxophone"), and only beside another
  instrument**: a one-staff score loses the preset's word as its label. Write `part X "Name"` to
  keep one.
- **A block's name is optional, and a score has one name, a bare word.** `form { … }` is the
  file's default form, `score { … }` its default score (the picker shows it as `(Default)` and
  draws it first), `part { … }` its one part, `chords { … }` and `lyrics { … }` its unnamed
  tracks, named bare in a score (`staff`, `tab`, `chords`, `lyrics`). `score "tab"` and
  `score tab "both"` are LYS0038, with a quick fix that writes the word; `score tab` exports to
  `<file>-tab`, the unnamed score to `<file>`. A score picks its form inside (`form NAME` or
  `form { … }`); `score main` and `form main` are plain names no more. The `form` and `score`
  snippets write the unnamed block first, and `form |` inside a score lists the file's forms.
- **A book with sections and no `score` block is an error** (LYS6014), with a quick fix that
  appends the score — every chord track as a row, a staff per part, every lyrics track. It used
  to draw the first part alone.
- **`staff bass click` beside a part named `bass` is that part's staff, with `click` played to
  MIDI only**, as `tab bass click` reads; LYS1046 names the spellings when a word is both a part
  and a clef.

### Music fonts (SMuFL)

- **`fonts { music "…" }` names the music font** — Bravura, Petaluma and Leland are bundled
  beside Emmentaler, and several names are a per-glyph fallback chain. The key completes with
  its quotes and the bundled names, the grammar colours it, and the preview draws the named
  font (it declares Bravura, Petaluma, Leland and Petaluma Script beside the text faces).
- **`lilysharp.fontPaths`** (machine-overridable) lists the folders this machine keeps SMuFL
  fonts in — a font's metadata and program directly in a folder or in a subfolder of its name
  — searched before the standard SMuFL locations; `LILYSHARP_FONT_PATH` is read too. A score
  names its font only, never a path. Changing the folders redraws the open previews.
- **Under Petaluma the text is Petaluma Script**: the header, chord symbols, rehearsal marks and
  section labels, tempo and navigation words, `@text`, dynamic and pedal words and instrument
  names, unless the score names their face; the lyrics keep the engraving face.

### Playback

- **The preview plays a sound font.** The Play button, Alt+P / Alt+M and the auditions sound
  through a SoundFont synthesizer (spessasynth_lib, in an audio worklet) instead of the old
  oscillator tones: each part plays the General MIDI instrument its `midiInstrument` or preset
  names, as the exported MIDI does, with drums on the drum channel and a quarter tone as a
  pitch bend. By default it plays the General MIDI bank your OS ships for its own synth
  (Windows' `gm.dls`, macOS's `gs_instruments.dls`) — no font is bundled; where the OS has
  none (Linux), the oscillator tones play. `lilysharp.playback.soundFont` names an `.sf2`,
  `.sf3` or `.dls` of your own for fuller instruments; it takes effect in open previews.
  **Lily#: Choose Sound Font…** (also a link in the setting's description) picks the default
  or a file of yours through a file dialog, and remembers the last five fonts used, listed for
  a pick (a font whose file is not there now is left out; 🗑 takes one off the list). The
  list is kept on this computer, not in the settings. The site's editor page names three free General
  MIDI fonts (MuseScore_General, FluidR3Mono_GM, GeneralUser GS) and how to set one up.
- **A dense score no longer breaks up.** The old player built every note's oscillator the
  moment Play was pressed and summed the voices with no ceiling, so four voices already
  clipped and a long piece dropped out. The synth is now fed a quarter of a second ahead of
  the clock (longer while the preview is hidden), the output goes through a limiter, Stop
  silences what was queued, and the follow-along highlight walks the onsets once instead of
  scanning the piece every tick.

### Editor

- **The preview opens by itself and follows the file in front.** Opening a `.lys` (or New
  Score) opens the preview beside it (`lilysharp.preview.openOnOpen`); switching to another
  `.lys` turns the same preview to it, each keeping its zoom and scroll. The lock in the
  preview's title bar keeps it on one file.
- **A phrase says what it holds**: hovering its name shows its length, how often the file
  plays it and its source — a drum phrase as a grid, a row per drum.
- **A tied note sounds as its part plays it**: landing on or stepping the second note of a tie
  struck the default piano at the written pitch; it now takes the part's instrument and
  transposition.
- **Guess Section Key…** (editor context menu and the command palette). It reads the notes of
  the section at the caret — or of every section a selection touches, or the one a `form`
  reference names — across all its parts, and lists the likely keys best first, only those scoring within 0.3 of the best and at most five (duration-weighted
  pitch classes against the Krumhansl–Kessler profiles, plus a nudge for the key whose tonic the
  section ends on; the tonic is spelled as the written accidentals spell it, `fis` or `ges`).
  The key picked is written as the one the section starts in: a key already stated there is
  rewritten, otherwise it goes into the section's header (a file grouped by part with no
  top-level `section` gets `section A { key … }`). Escape changes nothing.
  After a key is picked, the notes spelled against it are offered for respelling (below).
- **Respell Notes to Key…** (editor context menu and the command palette). Notes written before
  the key was known come out spelled the wrong way round — `fis` where G♭ major wants `ges`, or
  `fis` and `ges` both in one section. The command lists the respellings that put the section
  at the caret (or every section a selection touches) in the key it starts in — the guessed
  key when it states none — as `fis → ges · 5 notes`, all checked; the checked ones are
  applied. A note in the key's scale takes the scale's spelling; a note outside it is left
  alone when the section writes it one way, and unified to the spelling written most when it
  writes it several (a tie goes to the key's way: the raised sixth and seventh in minor, sharps
  in a sharp key, flats in a flat key). Notes after a key change inside the section are left
  alone. Every note keeps its pitch: octave marks are recomputed for relative music and for
  `b` ⇄ `ces`, and the rewrite is checked note by note or refused.
- **`midiInstrument` completes with its quotes and its names.** Picking the property writes
  `midiInstrument ""` with the caret between the quotes and lists LilyPond's 128 General MIDI
  names there, in GM order with their family; a name typed part-way (`"electric gui`) is
  replaced whole, spaces and parentheses included, and before any quote the names bring
  their own.
- **A `lily#` fence may hold a whole book**: the preview draws the book's default score instead
  of refusing a fence with more than one score. A fence with no score is still refused.
- **A section's label is declared once** — `section A2 "A'" { }` at the top level — and the
  forms stop repeating it (LYS1045 when two declarations disagree, LYS0039 inside a part).

### Fixes

- **`@mp|` (any dynamic level) offers `.up` / `.down` on Ctrl+Space**, as `@staccato|` did:
  the placement completion knew the articulations only. A hairpin (`@cresc`) still offers none,
  since it is always below the staff.
- **A `@todo`'s warning underlines what it says, not the whole mark.** `@todo("check this")`
  underlines `check this` (a key when there is no memo, the word `todo` when there is
  neither): a note to yourself is not a mistake. "Resolve this TODO" (Ctrl+.) still answers
  anywhere on the mark and deletes all of it.
- **The preview checks the source offsets of a page it updated in place.** After reusing the
  unchanged systems of a changed page, it reads every offset back against the page it was
  sent; a page that disagrees is replaced whole, and the output channel says
  `STALE OFFSETS on page N`. A stale offset made the caret or a selection light the wrong
  note until the preview was reopened.
- **A `@todo` memo in a score with a numeric meter (3/4, 6/8, …) no longer stops the
  preview.** Placing the memo measured every glyph on the page by its design box, which the
  time-signature digits do not have; the picture failed to render at all (4/4, drawn as the
  C glyph, was not affected).
- **Petaluma Script is kerned in the preview.** The bundled WOFF2s are now the OTFs wrapped
  unchanged; the old conversion carried no GPOS or kern table, so a section label overran its
  box and every chord symbol was a little wide.
- **SixLabors.ImageSharp is not in the VSIX any more** — a PdfSharpCore dependency Lily# never
  used, carrying five advisories.
- **A member of `<…>` sounds its whole chord** when stepped (Ctrl+Shift+↑/↓) or landed on — one
  sound, with the member moved — where it struck the member alone; arrowing across the members
  strikes it once.
- **The preview says when its sound is blocked.** A step or an audition struck before the
  preview has been clicked or typed in once (the browser's autoplay rule) now puts *click the
  preview once to enable its sound* in the status bar, and the preview keeps one synth for its
  life and resumes it from that first click; it used to stay silent with no word.
- **A `@todo` is shown as red ink over the page.** The preview rings the marked head, rest or
  chord with a ring drawn as a hand draws one (one ring round a whole chord) instead of filling
  it red, and a memo stands as a line of small red text, underlined, in the margin above the
  system — `.down` below — set off to the side with more room, with a leader from the ring
  to the underline, all in one pen. The preview's layout reserves each memo's place on the
  system's silhouette, so a system moves down only where a memo needs more room than the
  page has there (a memo that fits between the systems or in the margin moves nothing);
  within that room the memo is set where nothing else is drawn, crossing to
  the note's other side where that is clear and climbing past a chord symbol, a dynamic, a
  ledgered note or an earlier memo otherwise, and a system's memos are arranged together so
  that no leader runs through another memo's words where any arrangement avoids it.
  `lilysharp.preview.highlightTodos` off hides them, and an export draws none unless asked
  (`lysc svg|png|pdf --todo`) — without them it is the page the book would have without its
  memos.
- **`@todo` in the preview, fixed where it was wrong**: a memo stands in its own staff's margin
  (and in the gap between two staves when it is wider than a bar), not over the whole system; a
  tab note's ring goes round its fret number; a `@todo` in a `drums { }` line or on a slash
  note is drawn; the underline sits alike under Latin and Japanese words.
- **Regroup keeps the comments** it used to drop.
- **Drums in the preview**: a drum chord draws once, a drum in a chord takes its own marks, a
  flam is drawn and played, a drum note's own script and drum notes inside `tuplet { }` are
  drawn, and a bare duration repeating a drum keeps its mark.
- **A fallback music font's glyphs show** (Leland's slash heads were missing), and so do a
  grace's or a cue's design of the music font.
- **Two new warnings**: a chord shape no score can draw (LYS1038), and a tie on the last note
  of a `repeat percent` body (LYS4007).
- **`todo` completes into its quotes**: `todo("")` with the caret between the quotes, like
  `text` and `mark`; it used to write the bare word.
- **`.down` completes after a memo**: after `@todo("…")`, `@text("…")` or `@diagram(…)`, a `.`
  (or completion right after the `)`) offers `.up` and `.down`, the side that moves the mark
  first; the `.` opens a list nowhere else.

## 0.11.0

### Breaking changes

- **Strings follow C#'s grammar.** `"…"` decodes C#'s escapes (`\"`, `\\`, `\n`, `\uXXXX`…) and
  any other backslash is an error (LYS0036); `@"…"` is verbatim (`""` is a quote). Both forms
  are coloured, escapes included, and an escaped quote no longer ends the string's colour.
- **A navigation mark is written in the `form` and nowhere else** (LYS1034). `segno`, `coda`,
  `fine`, `to coda`, `dc`, `ds` and their `al` forms in a section's music are errors, and the
  music completion no longer offers them; write them between the section names in the `form`.

### Marks left to check (`@todo`) and scanned originals

- **`@todo` marks a note, rest or chord to come back to** (`c4@todo`, `c4@todo("F♯ or F♮?")`).
  Each is listed in Problems (LYS4026), the preview draws its head red
  (`lilysharp.preview.highlightTodos` turns that off), and the quick fixes *Resolve this TODO* /
  *Resolve all N TODOs* delete them. When an OMR reader wrote the file, the readings its
  `x.omr.json` offers for a mark are quick fixes too.
- **Lily#: Show Original Scan.** On a `.lys` an OMR reader wrote, the scanned pages open beside
  the score with the marks the reader was unsure of boxed in red. A click on a mark goes to its
  `@todo`, a click on a bar to the line it is written on, and the caret lights its mark or bar —
  through any edit since. With *Scroll with the preview* on, the scan and the preview scroll
  together bar by bar.
- **The AI transform sees the marks it is asked about.** For each `@todo` in the selection the
  prompt carries its memo and, from an OMR reader, how sure the reader was and the readings it
  offers; a mark it resolves loses its `@todo`.
- **Check on save against the scan** (`lilysharp.omr.verifyOnSave`, off by default). Saving a
  `.lys` an OMR reader wrote has the reader engrave it again and compare it with the scan; the
  scan view and the quick fixes pick up what it finds. Needs a reader with `omr verify`.

### Chord diagrams

- **Completion and colours inside a chord-shape table.** Inside the table the completion offers
  the chords the file names that the table does not list yet, then the key's, and `section` —
  then the file's section names after it. The table is coloured — `section NAME`, the tuning
  words and the shapes — and its closing brace no longer ends the layout block's colours (the
  keys after a table used to go plain).
- **A `chord(…)` item reads each score's capo.** Its hover lists each score's capo when the
  scores playing the part differ, and names the notes it sounds under the capo (it used to read
  the first score's capo, and under any capo named the notes as if there were none). The item's
  shape check reads each score's capo too.

### Fixes

- **The preview's Export button writes the selected score's own form** to MIDI, MusicXML
  and LilyPond source. With the picker on `score practice` whose `form practice` starts at
  section B, the .mid began with section A (the file's primary form); it now begins at B,
  as `lysc midi --score practice` does.
- **The preview's Export button and the Explorer's batch export write what `lysc` writes.** The
  button's PDF or PNG of a score whose name no longer matched drew the file's scoreless picture,
  and its SVG could leave the font out; a MIDI or LilyPond export's warnings now reach the editor.
- **The preview plays the score it shows.** With a score of one part picked, Play and the
  audition keys sounded every part of the file; they now sound that score's parts and form.
- **An edit in a section the form plays again reaches every play in the preview.** Stepping a
  `chord(…)`'s shape (Ctrl+Shift+↑) or typing a note in a section played six times redrew only
  the first play.
- **The preview follows a section header written below the part.** A key, `partial`, `time` or
  `tempo` typed into such a header left the preview on the old header until the music was
  touched.
- **A half-typed `key` no longer stops the preview,** and a click on a line's key signature goes
  where the key was set after any edit.
- **The outline and breadcrumbs work in a book with a custom key** (`key custom fis cis` made
  them fail for the whole book).

## 0.10.0

### Breaking changes

- **An unclosed last ending is a syntax error.** `:| [2. C D E` no longer holds C alone;
  write `[2. C -]` for the open (straight-ended) bracket, `[2. C]` for a hooked one. The
  `]` may still be left off right before a `:|`. New: `layout { voltaBracket all|line|N }`
  and an ending's own `[1. B C]@voltaBracket(2)` say how far the bracket reaches (a cut
  bracket ends straight) — completed and explained on hover, and `-]` is coloured.
- **Old form-ending spellings removed.** `|: A [1. D] [2. O] :|` and the bracketless
  `:| 2. O` get the ordinary syntax errors and no longer render as endings; write
  `|: A [1. D] :| [2. O]`. Diagnostics LYS1010 / LYS1011 are retired.
- **Figured bass is written `@figuredBass(…)`** (was `@fig(…)`); the figures inside are
  unchanged. `@fig(6)` now warns as an unknown annotation. Typing `@fig` still finds the new
  name in the completion list.
- **A chord diagram is written `@diagram(x32010)`** (was `@frame(…)`).
- **`fonts { }` keys renamed** to the words the source uses: `chord`, `diagram`, `finger`,
  `barNumbers`, `partCombineText`, `time`, `tab` (were `chordName`, `fretFrame`,
  `fingering`, `barNumber`, `partCombine`, `meter`, `tabFret`); `lyricText` is gone —
  `lyrics` binds the syllables.
- **`layout { marks … }` is `layout { markTempo … }`.**
- **`@ho` / `@po` are no longer offered** — they drew nothing. Typing `ho` or `po` in the
  completion list finds `hammerOn` / `pullOff`.
- **Names are case-sensitive** — annotations and `fonts` / `layout` / `paper` keys. A
  wrong-case spelling (`@hammeron`, `barnumbers`) is refused, and the diagnostic names the
  right one.
- **`@upBow`, `@downBow`, `@shortFermata`, `@longFermata`, `@reverseTurn`** (were all
  lowercase): a name of several words is camelCase.
- **Value words are lowercase only** — `@notehead(triangle)`, `@diagram(x32010)`,
  `size a4`, `210mm`; `@notehead(TRIANGLE)` or `size A4` is refused with the spelling.
- **`@chord(C 7)` is C followed by a shape, not C7** — the words after the chord symbol are
  its chord diagram's shapes; write `@chord(C7)`.

### Chord diagrams

- **A chord whose shape is written draws a diagram under its name** — `@chord(Cm7 x3x546)`
  on a note, `F(133211)` or `F(133211 2010)` (a shape per string count) or
  `F(guitar 133211 ukulele 2010)` in a `chords` row, `@chord(x32010)`. A name alone draws
  none.
- **On the part's instrument**: the score's `layout { chordDiagrams TUNING }` (`guitar`,
  `ukulele`, `mandolin`, `guitardropd`, … — the tab tuning words; `none` turns diagrams off),
  else the part's fretted instrument (for a row, the staff it stands above), else the guitar.
  Completion offers the key and its words, and the grammar colours them.
- **`chordDiagrams all` (or `chordDiagrams guitar all`) draws every chord** — each chord name
  its written shape, else the usual one; a chord with no shape on the tuning warns once. After
  a tuning word the completion offers `all`, and the grammar colours it. In such a score the
  hover of a name alone shows the diagram it draws — `guitar: 320003 (default) — shape 1 of N`
  — and `Ctrl+Shift+Up` on it writes the NEXT shape (the usual one is already drawn), while
  `Down` at the usual shape does nothing; the status bar says so.
- **A shape table in the layout lists the chords that draw**: `layout { chordDiagrams guitar {
  Cm7 x35343  G  section Chorus { C x35553 } } }` — each listed chord draws wherever it is
  named (the table's shape, or the usual one for a name alone; a `section NAME { … }` block's
  entries apply in that section; a shape written at the chord still wins). The hover of a
  listed name shows the shape it draws — `guitar: xx3211 (layout)` — and `Ctrl+Shift+Up` /
  `Down` count from it as in an `all` score. A bad symbol or shape in the table, a chord
  listed twice and a section nothing declares are warnings at the word.
- **A capo: `chordDiagrams guitar capo 3`** — the shapes, the names (`chordNames shape |
  sounding | both`, a new key) and "Capo 3" at the score's head follow the capo, and the
  hover, `Ctrl+Shift+Up`/`Down` and the shape check read the pressed chord. **The capo
  suggestion**: after `capo ` the completion lists the frets 0–7 ranked by how many of the
  file's chords would take a barre there (`capo 3: 0 barre chords of 3` first, `capo 0: 2
  barre chords of 3 (F 133211, Bb x13331)`), and hovering `capo` or its fret shows the same
  ranking. `capo`, `chordNames` and their words are completed and coloured.
- **The chord list: `layout { chordList true }`** — every chord the score uses, with its
  diagram, under the title in centred rows; completed and coloured.
- **`Ctrl+Shift+Up`/`Down` step on a ukulele part too**: past LilyPond's ukulele table the
  shapes come from Lily#'s order, which on the re-entrant ukulele drops the "root lowest" rule
  and opens on LilyPond's own shape for every chord tried; the hover counts them (`ukulele:
  0003 (written) — shape 1 of 39`).
- **Hover** a chord with no shape to see how to add one: `Ctrl+Shift+↑ adds a chord diagram
  (guitar: 320003)`. With a shape written, the hover shows the shape each tuning draws —
  `guitar: x3x546 (written)`, `ukulele: no diagram` — and where it stands in the editor's
  order. A written shape that cannot be used is a warning (LYS1038) that names the fix.
- **A written shape that disagrees with its chord symbol is a warning (LYS1039)** — a note
  outside the chord, or a missing 3rd, 7th, altered fifth or tension (the root and the perfect
  fifth may go; the bass is not checked) — naming the chord the shape does play:
  `'x02210' sounds A C E, which is Am, not C (A is not a tone of C) - write @chord(Am x02210) or
  another shape`. The usual shapes `Ctrl+Shift+Up` writes first all pass: nine of LilyPond's
  that would warn (guitar D♯m `xx4341`, Faug, Baug; ukulele Bsus2; mandolin C♯aug and C♯dim7)
  are replaced by the first shape of Lily#'s order.
- **Frets 10–15: a shape writes a two-digit fret with a `-` on each side** —
  `@chord(Cm xx-10-12-13-11)`, `Cm(8xx88-11)`, `@diagram(8-10-10-888)`; a `-` between every
  string (`x-x-10-12-13-11`, the common chord-chart notation) reads the same. Between dashes,
  exactly two digits are one fret, so frets 10, 9, 9 are `10-9-9`. A shape routes by its
  string count (`8xx88-11` is six); one without `-` is one character per string as before.
  `Ctrl+Shift+Up` / `Down` now walk into frets 10–15 too (Cm goes on past `8xx888` to
  `8xx88-11`), writing a `-` only around the two-digit frets and only when a fret needs it;
  the hover spells shapes the same way. A miswritten one (`x-x-16-…`, `x--3-…`, `10-99-…`,
  `X-3-…`) is a warning that names the fix.
- Chord-symbol completion inside `@chord(…)` works as before on the first word.
- **`chord(C x32013)1` writes a shape's notes** on the staff (and the tab, with string
  numbers), on the part's instrument. Hover it to see the notes it sounds —
  `guitar: x32013 — C3 E3 G3 C4 G4`; `Ctrl+Shift+Up` / `Down` on it steps its shape (and
  sounds it) as on an `@chord`, from `chord(C)` Up writes the usual shape, and Down stops
  there; inside `chord(` the completion offers the chord symbols; `chord` is coloured as a
  keyword. `chord(C)` with no shape warns (LYS1040).

### Editor

- **`Ctrl+Shift+Up` / `Ctrl+Shift+Down` step what the caret is on**: a note gains or loses
  one octave mark (`'` / `,`; a chord member alone, or the whole chord from its `>`; every
  note of a selection); on a chord — an `@chord` or a `chords` row entry — Up on a name alone
  writes its usual shape (LilyPond's predefined one, else Lily#'s first) and the diagram
  appears (`@chord(Cm7)` → `@chord(Cm7 x35343)`, `G` → `G(320003)`), further Ups walk Lily#'s
  shapes, and Down back at the usual shape removes it again. With several shapes the one for
  the chord's tuning steps. The status bar says `Cm7: shape 4 of 33 (…)`. On nothing
  steppable the keys do nothing on Windows and macOS, and are VS Code's *Add Cursor Above /
  Below* on Linux (their second binding there). One undo step for all cursors.
- **Stretch shapes are left out by default** — a shape whose fretted frets lie five apart
  is hard to play. `lilysharp.chordShapes.includeStretch` (default off) lets the step walk
  them too; a stretch shape already written steps to the shapes that sort around it. The
  hover says where a written shape stands, with both counts: `shape 1 of 33 (… with
  stretch)`. The usual shape of a chord LilyPond's table lacks is the first shape without a
  stretch, and a stretch shape only when it has no other.
- **Audition as you edit** (with a preview open): the note, chord or `@chord` shape the
  caret lands on, a note as you type it, and the result of a step sound through the preview's
  synth, with the pitches the compiler plays. `lilysharp.audition.enabled` (default on)
  switches it off; `Alt+P` / `Alt+M` are unaffected.
- **Lily#: Split Sections to Match a Part** (command palette, right-click menu, and a quick fix
  on the "not the same length everywhere" warning): when one part has cut a section into
  several and the others still write it whole, the others are cut at the same bars into the
  same sections — chord rows and lyrics tracks too — and the forms play the new sections where
  they played the old one. If the parts subdivide it differently, a picker asks which to
  follow; then one confirmation shows the plan, and **Apply** makes it one edit (one undo).
  The server checks the result first: every cut part sounds and counts exactly as before. The
  plan covers every part still holding the followed sections in one (from the A warning or the
  B warning alike) and is refused whole — no partial split is offered. A slur, phrasing slur,
  tie or hairpin across a cut is kept (it is carried into the new section) unless it is still
  open at that section's end; a beam, pedal or other span across a cut, or a cut mid-bar, is
  shown as the reason nothing changed. Files grouped by part.
- **A slur, phrasing slur, tie or hairpin may run into the next section** the form plays, and
  must end there; the Problems list says where one does not (LYS4023) — carried through a
  whole section, closing nothing carried in, carried into a section the part does not play
  (warnings), or — a slur, phrasing slur or hairpin — carried over a repeat sign, volta edge or
  jump (an error). Every form a score plays is checked, not only the first score's.
- **A tie may cross any repeat sign or ending**: it reaches the first note of every section
  played next (the body again, the next ending), and the preview draws the arc where that note
  is printed next and a hanging tie plus an automatic repeat tie where it is not; playback
  sustains the note on those passes. A target on another pitch is flagged (LYS4007).
- **A digit typed on a note always leaves a valid duration** (1 2 4 8 16 32 64 128): it
  extends the digits there only when that makes one (`c1|` + `6` → `c16`) and replaces them
  otherwise — `c1|` + `2` is now `c2`, no longer `c12` (a 128th is pasted, or typed with the
  aids off, or `8` typed after a `12`). A `3` or `6` that extends into nothing completes to
  32 or 64 (`c4|` + `6` → `c64`). `5`, `7`, `9` and `0` leave the note unchanged, with a
  status-bar hint, instead of writing `c45`.
- **Slash notes take the typing aids**: a digit replaces the duration (`/4|` + `8` → `/8`,
  was `/48`); dots, ties, slurs and beams land on them as on a note.
- **Several cursors**: an octave mark, digit, dot, `\` or `@` typed with several cursors is
  applied at each cursor on its own note, in one undo step (it used to be typed as pressed
  everywhere). A selection is still replaced by the key, as anywhere in VS Code.
- **`lilysharp.typingAids.enabled`** (default on) turns all the typing aids off: every key
  types exactly as pressed.

### Form endings

- **An ending may hold several sections**: `|: A [1. B C] :| [2. D]` — one bracket over B
  and C in the preview, both played on the first pass. Rename, go to definition and the
  undefined-section check see every section in an ending. **Split Sections** turns a section
  played as an ending into a two-section ending instead of refusing.
- **A repeat needs a body**: `|: [1. B] :| [2. C]` and `|: :|` are errors (LYS1041).

### Fixes

- **A tie into the next section sounds as one note in the preview's playback** in a book of
  more than one part (it was played twice).
- **An `@chord` on a rest or a spacer draws in the preview** (`r1@chord(C x32013)`,
  `s1@chord(G)` drew nothing): the name at that moment and its diagram, as on a note. The step,
  the hover and the audition work on it as on a note's. A bare `@chord` there warns — write
  the name.
- **The Problems list's "Did you mean …?" names only a close typo** — within a third of the
  name's length in edits (`@glisando` → `@glissando`, `@tenuot` → `@tenuto`); a one- or
  two-letter name only for a swapped pair (`@fs` → `@sf`). `@ho` no longer suggests `@sf`.
- **A stray dot after an annotation (`@finger.3`) gets the ordinary message**, without the
  hint for an older Lily# spelling.
- **Repeat ties and hanging ties draw in the preview on every staff and in every voice**
  (`@laissezVibrer`, `@repeatTie`, and the automatic repeat tie of a tie carried over a
  repeat were drawn only in the first voice of the first staff); a lower voice's curves down.
  A tab staff draws none, as in LilyPond.

## 0.9.0

### Breaking changes

- **In relative octaves, the note after a chord or an arpeggio reads the chord.** 0.8.0
  read it from the note before the chord, so editing a note two items back could move a
  later chord by an octave. The chord now hands on its anchor (its first member's bare
  letter, or the tonic for a degrees-only chord), as it did before 0.8.0. A note right after a
  chord or `<< >>` can land an octave away from where 0.8.0 put it, without a warning.

### AI

- **Copilot now knows the Lily# grammar.** The extension contributes the language spec as a
  Copilot instructions file for `.lys` files, so Copilot Chat, agent mode and inline chat
  (`Ctrl+I` from Copilot's own menus) answer in Lily# instead of guessing LilyPond. Lily#'s own
  *Transform Selection with AI* and ghost completion already sent it. Copilot's as-you-type
  inline suggestions still do not read instructions files — that is Copilot's rule, not
  something an extension can change.
- **Ghost Completion no longer does nothing when switched on.** It is an inline suggestion,
  and the extension's own default `"[lilysharp]": { "editor.inlineSuggest.enabled": false }`
  (there because Copilot's completion stalled every keystroke in a score) kept VS Code from
  ever asking for it. Switching `lilysharp.ai.ghostCompletion` on now offers, once, to turn
  inline suggestions on for `.lys` files only and to keep Copilot's own completions off there
  (`github.copilot.enable`), so the stall does not come back. Nothing is written without the
  click.
- **The AI features no longer take whichever model comes first.** That was `gpt-4o-mini` on a
  Copilot account — the smallest model on offer, writing a language it has never seen. With
  no choice made, Lily# now passes over the small models (mini, nano, lite, haiku, flash) and
  takes the one with the largest input; **Lily#: Select AI Model…** picks one for good
  (`lilysharp.ai.model`). Ghost Completion has its own model, `lilysharp.ai.ghostModel`, and
  its automatic choice is the other way round — a SMALL model: it answers as you type, and a
  large one (2–3 s a bar) was cancelled by VS Code every time before it could show.
- **Transform Selection tells the model what the compiler knows.** The model saw the selected
  text alone — no key, meter, part or neighbouring bars, and none of the file's problems. It
  now also gets the file with the selection marked (the whole file when it fits, else its head
  and a window around the selection) and the compiler's current errors and warnings, those in
  the selection first — so "fix this bar" knows what is wrong with it. A candidate that
  compiles but ADDS warnings (a bar that no longer fills its meter is a warning in Lily#) is
  sent back for repair like a broken one; if the repairs run out it is still shown, with the
  new warnings named above the score.
- **Transform Selection can change the file around the selection.** A harmony in a new part
  needs a `part` line, a block in the section and a score row — none of it inside the
  selection — so the model could only answer with `voice { }` or with the music unchanged.
  It may now return the whole file (`<file>…</file>`); the edit applied is the span where it
  differs, and the before/after score lights that span. A reply that changes nothing is sent
  back instead of being offered for acceptance.
- **Transform Selection checks the octaves.** An octave slip is valid Lily# and draws no
  diagnostic, so a harmony line an octave or two off compiled cleanly. The candidate's notes
  are now resolved by the compiler; any that land more than an octave outside the register of
  the notes they replace are named back to the model with the pitch they actually are. The
  model fixes them, or confirms the register by returning the same candidate; a candidate
  still questioned says so above the score.
- **Ghost Completion logs what happened** to each suggestion in the *Lily# Extension* output
  (asked, shown, refused as not compiling, cancelled) with the model and the time taken — its
  ghost text and Copilot's look the same in the editor. A suggestion that opens with a
  barline no longer leaves an empty bar.

### Editor

- **Convert Octaves to Absolute / Convert Octaves to Relative** (right-click menu and
  command palette) rewrite the whole file into the other octave mode, keeping every note at
  the pitch it sounds. The result is checked note by note before it replaces the text, and
  one undo restores the file.
- **Convert Layout (part-major ⇄ section-major) is now Regroup (by part ⇄ by section).**
  Same command, plainer names: a file grouped by part writes `part bass { section A { … } }`,
  one grouped by section writes `section A { bass { … } }`. Its command id is now
  `lilysharp.regroup` (was `lilysharp.convertLayout`): a keybinding set on the old id needs
  setting again.

## 0.8.0

### Breaking changes

The extension bundles the compiler, so these change what a `.lys` file means. Three are refused
with the spelling to write instead; **the first two change a book without any message**, so check
for them by eye. The repository's
[CHANGELOG](https://github.com/yotsuda/LilySharp/blob/master/CHANGELOG.md) carries the reasoning.

- **A clef no longer moves pitch** — a part's bare letters start from its `octave N`, else its
  `instrument` preset's octave, else 4, never its clef. A bass part that relied on `clef bass` to
  read `c` as C3 now writes `clef bass octave 3`. A score's `staff bass x` now draws the bass clef
  it names.
- **A slur or a tie holds its lyric syllable, as in LilyPond** — under `lyrics … sings`, the notes
  inside a slur (after its first) and a note a tie arrives at take no syllable: `c4( d e) f` with
  `la __ lu` puts `lu` on f. `__` is the extender line and takes no note; `_` still takes one.
  When a lyric line then runs out of notes, the warning says which slur or tie held them and what
  to write instead (`@phrasingSlur` for a phrasing-only slur; drop a `~` written for a tied note).
- **An instrument preset has one name** — fourteen second names are gone: `uke`,
  `acoustic-guitar`, `electric-guitar`, `bass-guitar`, `electric-bass`, `5-string-bass`,
  `6-string-bass`, `double-bass`, `french-horn`, `piano-treble`, `piano-bass`, `voice-soprano`,
  `voice-alto`, `voice-tenor`. Write `ukulele`, `guitar`, `bass`, `bass5`, `bass6`,
  `contrabass`, `horn`, `piano-right`, `piano-left`, `soprano`, `alto`, `tenor`, and name the
  sound with `midiInstrument`.
- **A section's label is hidden only at the form reference** — `section ~A { … }` is refused
  (LYS0033); write `form main { … ~A … }`. A `~` on a reference always hides.
- **`volta` and `alternative` are ordinary words** — a part, section or phrase may carry either
  name. LilyPond's `\alternative { … }` after a `repeat` is now an error (an undefined name),
  where it used to be accepted and dropped by everything but the `.mid`.

### Language

- **Phrasing slurs: `@phrasingSlur` … `@!phrasingSlur`** — LilyPond's `\(` … `\)`, drawn over
  and clear of the slurs inside, with `.up` / `.down`.
- **`eses` and `ases` are E double flat and A double flat**, as in LilyPond.

### Added

- **`midiInstrument "…"`** in a part header names the part's General MIDI sound (LilyPond's 128
  names, completed and checked); the `.mid` now gives every part its own track, channel and
  sound, and the preview plays the same timbre.
- **A string number that cannot fret its note is reported (LYS5003)**, where it used to be
  ignored in silence.

### Editor

- **The preview re-engraves only what a keystroke changed** and receives only the pages that
  changed; the Problems panel shares the preview's work instead of compiling the book again.
- **The language server starts in about half the time.**
- **A CodeLens over each section's first declaration** — `Section A · 2 bars · melody, chords 'harmony'
  · 2× in form main` (counted by kind when many write it: `11 parts, 1 chord row`), or
  `Section A · ⚠ 9 bars in flute, 8 bars in the other 11 · …` when they disagree, and `in no form`
  for a section nothing plays. A section is one span of time however many parts write it; a
  later declaration of it gets a line only when its length differs from what most of the
  others write (`⚠ Section A · 11 bars here (1 bar longer) · 10 bars in 10 parts`); in a
  section-major book that line stands over the odd block itself. A click lists everything that writes it.
- **Convert Layout no longer drops a cell written twice.** When a part, chord row or lyrics track
  writes the same section in two declarations, the other layout has room for only one of them;
  the command now leaves the file unchanged and names the cell instead of silently keeping the
  later one.
- **A section written at different lengths is one problem, not one per part** — grouped by bar
  count, placed on the odd one out, and with every part and track listed under it as a link. Its
  quick fix pads all the shorter ones at once.

### Engraving

Ties, laissez-vibrer and repeat ties, beams, tremolos, lyric extenders, accidental stacking,
ledger lines, clef octave digits, marks, `rit.`/`accel.` spanners, grace notes and the start of a
bar are now drawn and spaced by LilyPond's own arithmetic, each measured against LilyPond 2.26.0.
A tremolo on a beamed note is drawn at last, and `to coda` is drawn as the coda sign. The full
list is in the repository's CHANGELOG.

## 0.7.0

### Breaking changes

The extension bundles the compiler, so these change what a `.lys` file means. Each is refused
with the spelling to write instead (the first compiles and prints differently), and the
repository's [CHANGELOG](https://github.com/yotsuda/LilySharp/blob/master/CHANGELOG.md) carries
the reasoning.

- **Chord qualities print LilyPond's symbols by default** — `C°`, `C+`, `Cø`, `C°7` and a drawn
  triangle for a major seventh; `layout { chordQualities words }` brings back `Cdim`, `Caug`,
  `Cm7♭5`, `Cdim7`, `Cmaj7`.
- **`removeEmpty` moves from the part header to the score's staff item** —
  `staff lh as removeEmpty all`.
- **A font entry follows a generic family with `as`** — `fonts { chordName as serif }`.
- **`paper { topSystemPadding }` is retired** — `topSystemSpacing { padding N }` does the job.
- **A MIDI-only score row is a bare part name**; its `instrument` / `octave` options did nothing.
- **The drum name `hhs` is gone** — it drew and played a pedal hi-hat; write `hhp`, or `cyms`
  for a splash cymbal.
- **`@feather` takes `right` or `left` only** — `accel` / `rit` inside it are retired.
- **The tunings `standard` and `uke` are gone** — write `guitar` and `ukulele`.
- **A section's opening pickup is written in the section header only** —
  `section A { partial 4 … }`; a `partial` in a part's first bar is refused. Later in the
  music it still shortens the bar it stands in, written in every part.

### Language

- **`layout { }` gathers the score-wide display switches** — `marks`, `barNumbers`,
  `accidentals`, `sectionLabels`, `partCombineText`, `chordQualities`, `minorChords` — as a
  file default or a named block a score references. Completed and coloured inside the block.
- **A `fonts { }` entry carries a size and a style** — `mark "Charis SIL" step +1 bold`.
- **A `break` inside a bar splits the bar across two systems**, `paper { raggedBottom }` keeps
  every page at its natural spacing, `time none` is engraved, and `partial` may stand at a bar's
  start in a part's music mid-section (a section's opening pickup stays in its header).
- **LilyPond's whole drum and tuning tables** — the Latin percussion, and tunings such as
  `guitardropd`, `guitardadgad`, `guitar7`, `violin`, `mandolin`, `banjoopeng`; `mandolin` and
  `banjo` presets, and a bowed preset frets its tab on its own strings.
- **Staff groups nest**, at any depth, and hold `condensedStaff` / `combinedStaff` members.
- **A spaced dot inside `<< … >>` holds the member before it one more share** — `<< c . d >>4`
  is the swing figure (`tuplet 3/2 { c4 d8 }`), `<< c . . d >>4` is `c8. d16`. Written as its
  own token, never glued.
- **A `<< … >>` member carries scripts, fingering, dynamics, string numbers and slur marks**
  (`<< c@accent e\3 g( a) >>`); a string number on the group is every member's, and a tie or
  slur mark after `>>` hangs on the last member. String numbers on a group used to be dropped
  in silence.

### Added

- **A ```` ```lily# ```` fence in a Markdown file draws its score** in VS
  Code's built-in Markdown preview, the way a ```` ```mermaid ```` fence draws a diagram. A
  fence writes exactly one `score { }` and is laid out as a snippet — one page as tall as the
  music and as wide as its widest system. Opening a Markdown file costs nothing: the language
  server starts only when a score is opened or a fence needs drawing.
- **Right-click `.lys` files in the Explorer to export them** — a *Lily#: Export* submenu (PDF,
  SVG, PNG, LilyPond, MusicXML, MIDI, VOCALOID) writes every score of every selected file into
  one folder, named as `lysc --all` names them.
- **A quick fix pads a short section voice, chord row or lyrics cell with bar lines** on its
  LYS2007 warning; quick fixes now read every diagnostic the Problems panel shows.
- **The completion popup names every construct the grammar takes** — sixteen spellings no list
  offered, each compiled where it is offered — and reads the construct it is in: a chords or
  lyrics track's body, a silent section, a score header with options and a staff row at any
  length each get their own list. A scaffold that writes a part or form name takes one that
  exists (or, for `form`, one that is free), and a `fonts` entry offers `step` and `size` first.

### Engraving

- **A chord symbol is raised and sized where LilyPond sets it**, and under the default
  `symbols` a major seventh is LilyPond's drawn triangle.
- **A feathered beam fans** — `@feather(right)` / `@feather(left)` used to draw a plain beam.
- **A tab's strings are chosen by planning the whole phrase's fingering**, not one note at a
  time; a written `\N` always wins.
- **Braces, brackets, the system-start bar and the staff lines' ends stand where LilyPond puts
  them**, and a part-combine `a2` / `Solo` label is placed as LilyPond places it.
- **An arpeggio in a dotted total is spelled as compound metre spells it** — `<< c e >>4.`
  is a 2:3 duplet of eighths, `<< c e g a >>4.` a 4:3 quadruplet, instead of dotted
  members. See the repository's
  [CHANGELOG](https://github.com/yotsuda/LilySharp/blob/master/CHANGELOG.md) for the rule.

## 0.6.0

### Language

The extension bundles the compiler, so these change what a `.lys` file means. Each is
diagnosed rather than silent, and the repository's
[CHANGELOG](https://github.com/yotsuda/LilySharp/blob/master/CHANGELOG.md) carries the
reasoning behind each one.

- **`nobreak` is renamed `noBreak`** — the break family is LilyPond's spelling minus the
  backslash. The old lowercase word is no longer a keyword.
- **`@invertedturn` is renamed `@reverseturn`** — LilyPond's name for the ornament; the old
  one was MusicXML's. Completion and highlighting follow.
- **`tocoda` is gone; write `to coda`** — one spelling per navigation instruction. The
  run-together word is an ordinary name now.
- **A chord row has no `s`; a `.` at a bar's head is the silent slot** — `| . C |` is "no
  chord, then C", `| |` an empty bar, `r` prints N.C. An `s` in a `chords` block is reported
  with the spellings that replace it.
- **`pageBreak` / `noPageBreak`** — the page-break pair beside `break` / `noBreak`, in a
  section's music or in a `form`; `pageBreak` breaks the system too, as LilyPond's
  `\pageBreak` does. Both are offered by the completion where `break` is.
- **A score row's `sings` is that row's own melody** — `lyrics verse sings alt` under the alto
  staff is the alto's verse, whatever the definition said, so a chorale writes its words once
  and places them under every staff.

### Added

- **`lilysharp.preview.theme`** — the score preview's color scheme: follow VS Code's theme
  (the default, and what the preview always did), always light (the printed page), or
  always dark (the page inverted). A change reaches every open preview at once.
- **The key's chords are offered in a section's music, and accepting one writes its notes.**
  In C major the list carries `C`, `Cmaj7`, `Dm`, `Dm7` … and the degrees `I`, `IIm7`, `V7` …
  beside the pitch letters; choosing `C` inserts `<c e g>`, `IIm7` inserts `<d f a c>`, in
  the spelling of the key in force at the caret (`F#m` in D major is `<fis a cis>`). The
  `flatSpelling` setting applies to these notes as it does to the pitch rows. This row had
  been lost; it is back with a test that compiles every offered chord.
- **A form's completion carries the whole form vocabulary, in a writer's order.** Sections,
  silent sections, then the repeat block — `|:`, `:|`, `:|:`, `:|*N` — the endings
  `[1. ]` `[2. ]` `[3. ]` `[1-2. ]`, the navigation marks, the engraved barlines `||` `|.`
  `!`, `break` / `noBreak` and `_"…"`. The list used to sort by label, which buried the
  repeat bars under the section names, and lacked `:|:`, the count, the barlines and the
  breaks. A repeat bar typed as far as `|` is replaced by the item rather than appended to
  (`||:` no more). Every plain item is compiled in a form by a test.
- **A section-major section's body offers its header directives.** After the part cells,
  `partial`, `key`, `time`, `tempo` and `override` — the directives a `section A { … }` takes
  beside its cells, which the list did not carry (the part-major header already had them).
- **The music list no longer offers `partial`.** A pickup is a section directive
  (`section A { partial 4 … }`); written inside a part's music it is `LYS1024`, and the row
  had been teaching that. The test behind the list now runs the semantic validators too,
  not just the parser, which is how this one got through.
- **The music list no longer offers `|: :|`.** Repeat structure is form-only (`LYS1034`), so
  the two volta snippets that still stood in a section's completion taught a spelling the
  compiler refuses; they are gone, and a test now compiles every plain item the list offers.
- **The music list reads in the key's order.** On Ctrl+Space the pitches come in scale order
  from the tonic (`d e fis g a b cis` in D major), then the chord names root by root — triad,
  7th, sus4, sus2 — then the degrees in the same shape (`I Imaj7 Isus4 Isus2 IIm IIm7 …`).
- **Completing `pitch` re-opens the popup on `written` / `concert`** — at the top level, in a
  part header and on a score header alike, the same motion `octave`, `key` and `time` have.
  The top-level item used to insert a snippet choice; the part-header item inserted the bare
  word and stopped. The two words are read from the compiler.
- **Completing `repeat` re-opens the popup on `unfold` / `percent` / `tremolo`**, and picking a
  kind finishes the construct — count and braced body, caret inside. The item used to commit
  to `repeat unfold 2 { }` (`percent` in drum music) with the other kinds named only in its
  description.
- **A typed `[` closes on the FOLLOWING note, as `(` does.** `c8|` + `[` gives `c8[ d] e f`;
  widening the beam is dragging one `]` forward. It used to run to the last beamable note of
  the measure (`c8[ d e f]`). `]` mirrors it — the `[` goes after the beamable note before —
  and a beam already ending there is extended by one note, as a slur is.
- **Smart `(` and `[` see a tab's string number.** In `c\3 d` the typed mark found no note
  ahead — the walk ended the note at `c` and read `\3` as a wall — and did nothing. The
  `\N` is the note's own annotation, as the compiler reads it, so `c|\3 d` + `(` gives
  `c\3( d)` and `[` likewise.
- **A typed `\` opens the note's tab string number in its slot.** Pressed anywhere on a
  note it goes directly after the core, and the caret goes with it, ready for the digit —
  `|a4( d)` + `\` gives `a4\|( d)`. A digit typed on a note whose `\` is still waiting for
  it is the string number, not a duration. On a note that already has a `\N`, `\` inserts
  nothing and selects the N, so `\` + digit changes the string. Inside a chord the `\` is the
  member's the caret is on (`<c| e>4` + `\` gives `<c\| e>4`), as is a typed `@`; a rest
  takes it as typed.
- **After `\` the completion offers the tab string numbers `1`–`6` and nothing else.** It
  used to offer the LilyPond dynamic names (`ppp` … `cresc`, `dim`), every one of which the
  compiler refuses (`@p`, not `\p`); only a digit follows a backslash.
- **The smart keys write a note's marks in one order**, whatever order they were pressed
  in: string number, `@` annotations, `]`, `)`, `(`, `[`, `~` — from the note outward by
  how much music each mark spans, what ends on the note before what begins on it, brackets
  nested with the slur outside the beam, and the tie last, beside the note it joins. So
  `c8([ d e f])`, `d4)( e`, `a,4\4~` and `c4)~ c`, and `\4~` or `)~` can be searched for.
  The marks used to land wherever the earlier keystrokes had left the note's end. Text in
  another order is read as before and is not rewritten; a new mark on such a note goes
  after the last one that ranks at or below it. A typed `@` follows the same table: on a
  note it goes after the string number and the annotations already there, before the
  marks, with the caret after it and the name list opened there (`c4~|` + `@` gives
  `c4@|~`). A digit or an octave mark typed among a note's marks is typed on the note too:
  `c8\8(|[` + `4` gives `c4\8([`, the caret staying put.

### Fixed

- **The smart keys no longer slow the editor down in a long score.** Every mark a smart key
  places — `' , . \ @ ( ) [ ] ~` and the digits — is decided by reading the music around
  the caret, and that reading began at the start of the enclosing block on every keystroke,
  testing each character with a regex on the way: at the end of a 1000-bar block a key cost
  8–25 ms before anything was typed, and the one-order rule (above) had tripled the work per
  note. The reading now starts at the nearest barline before the caret — a barline cannot
  sit inside a note, a chord or an annotation, so the walk sees the same events — and the
  character tests are comparisons. The same keys cost 0.2–1 ms there; `npm run bench` in
  `editors/vscode` prints the figures for the repository's 1000-bar books. What each key
  writes is unchanged, and two new tests pin the one reader that has to look into the
  previous bar (`c4 | d` + `)` gives `c4( | d)`).
- **Moving the caret no longer costs the whole score.** Three things ran on every arrow
  key: the extension rebuilt the document's text to find the caret's token (now it reads
  the caret's line); the preview searched every drawn element for the note to light and
  cleared the last one with another search of the whole page (now both come from an index
  built once per render, and a held key paints only the position the caret has reached);
  and the language server, asked which names to highlight, walked the syntax tree five
  times before knowing whether the caret was on a name at all (the name lists are now
  built once per edit).
- **The preview redraws only the page an edit changed.** Every render used to replace the
  whole SVG, and on a five-page song that parse, layout and paint took about half a
  second in the editor's own window after each keystroke. The pages are now compared as
  text: a changed page is parsed again, a page whose drawing is the same but whose source
  offsets moved (everything after the edit) keeps its elements and has the offsets
  re-stamped, and untouched pages are left alone — about a fifth of the time, with the
  same picture as the full replacement (checked element for element in a browser).
  Within a changed page the same goes system by system: the preview's SVG now wraps each
  system, and each page's overlays (slurs, lyrics, dynamics, marks), in a group of its own,
  and only the group the edit touched is parsed again. Exported SVG is unchanged. Each
  system is also drawn in a frame of its own (its coordinates start at its top, and a
  transform puts it on the page), so a system that only moved down the page — every system
  below an edit that changed a height — keeps its elements and gets its transform set
  And the pages whose drawing changed are reconciled together, group by group and across
  the pages: every system is matched by content, kept where it is, moved by its transform,
  or carried to the page the breaker moved it to; only a system whose drawing changed (the
  edited one) and the pages' overlays are parsed (`reconciled N (groups kept K, moved M,
  carried C, parsed P)` on the update line).
- **The Lily# output channel now times each preview update**: the round trip to the
  language server on the `Got response` line, and a `PREVIEW update:` line from the page
  saying what it swapped (pages kept, re-stamped, updated by group, replaced) and how long
  the swap and the re-fit took. When an update feels slow, these two lines say which side
  to look at. The `Got response` line now also splits the round trip where the server's
  clock says it went — to server, queued, expand, lock, render, back, and how long the
  last diagnostics pass took — so a stall (the same one-system edit answered in 140 ms
  once and 3.8 s the next time, in one user log) is attributed to transport, the
  server's queue, an older render still running, or the editor's own event loop, and
  not read as engine time.
- **A bar inserted or deleted mid-score no longer re-prices every bar after it.** The
  per-bar spacing memo read the previous score bar by bar at the same index, so a bar added
  in the middle shifted every later one out of its slot and the whole tail was rebuilt (3
  of 112 bars reused on a 3-page bass book, against 110 for the same bar added at the end).
  The memo now looks where the tail went. The picture is unchanged; two tests pin the
  reuse counts for an insertion and a deletion.
- **Inline suggestions (ghost text) are off in Lily# files by default.** Measured with the
  extension host profiler on a real book (2026-09-04): with GitHub Copilot installed, every
  keystroke in a `.lys` file spent one to two seconds inside Copilot's inline-completion
  prompt building — the extension host, where every extension's messages pass, was
  blocked for that long, and the preview's request and answer sat behind it while the
  engine itself took under 100 ms. Lily# has completion of its own, so
  `"[lilysharp]": { "editor.inlineSuggest.enabled": false }` is now the extension's
  default; a user who wants ghost text in scores can turn it back on in their settings,
  which win over this default. The `Got response` line's `host lag max` is the number
  that shows whether something else in the extension host is in the way.
- **...and no longer lays every system after it out again.** The per-system memos
  (spacing, skylines, beams, ties, slurs, lyric bands) keyed each system on its first bar
  NUMBER, so a bar inserted or deleted mid-score put every later system under a number
  the memo had never seen and the whole tail was recomputed — the layout stage of such a
  keystroke cost three to four times that of the same bar added at the end. A system
  found under other numbers with the same music is now served with its numbers re-stamped.
  This pays where the systems after the edit are still the same bars — a book that pins
  its lines with `break`, as tab books do; under the automatic line breaker a bar inserted
  into a uniform book spills one bar into every later line, and those lines are new
  music. Separately, deleting a bar of BEAMED notes used to invalidate every later bar
  outright (the beam identity is numbered in score order), which had silently defeated
  every memo — spacing included — on such a keystroke; the key now folds the grouping,
  not the number. The picture is unchanged; the reuse counts are pinned for an insertion,
  a deletion and a chain of edits.
- **A chord track's bars are no longer checked as if they held durations.** A per-section
  `chords` track had each `s` / `r` slot priced as a quarter rest, so a 2/4 row spelled
  `s | C#m | …` reported every such bar as too short. A chord row divides its bars on the
  beat grid and keeps only its own grid diagnostics.

### Engraving

- **On a lead sheet, the volta bracket stands on the chord row and both ending labels stand
  on the bracket.** A chord row used to float the bracket a band too high, and a second
  ending's label could land under it, level with the symbols. The bracket now hangs off the
  staff and clears the row's symbols by LilyPond's padding; the labels clear the line exactly.
- **A `|:` that opens the piece is printed.** LilyPond's default drops the automatic repeat
  bar at the start of a piece; in Lily# a `|:` is always one the writer wrote, and lead
  sheets print it. The LilyPond twin carries `printInitialRepeatBar = ##t` so both pages agree.
- **A `|:` that opens a line stands where LilyPond's does, and the first note keeps its
  distance from it.** The bar is the last column of the clef/key/meter group and the first
  note stands 1.3 off its ink; it used to be spaced as if the bar were not there.
- **A rehearsal mark or section name mid-line is centred on its bar line**, as LilyPond
  centres it; the box used to hang off the bar to the right.
- **A hand-written slur from a grace note to its main note is drawn.** `grace { g16( } a8)`
  draws the bow `appoggiatura { g16 } a8` has always drawn — LilyPond's own pair of slur
  events. The `(` goes on the last grace note and the `)` on the main note; other placements
  are still reported as not engraved, and an unclosed `(` is reported unpaired.
- **The number of systems is chosen by the page's score, as LilyPond chooses it** — the line
  breaker's best count is only where the choice starts. On a 286-book bass corpus the system
  breaks matching LilyPond rose from 356 to 388 pairs. Known: two or three books now merge or
  split a line LilyPond does not (`Alone Again`, `Livin' It Up`); their bar widths are next.
- **A full-notation tab's stems, beams and flags are in its skyline**, so a tempo mark above
  the tab clears an up-beam in the first bar instead of printing through it.
- **The blank bars of a `repeat percent` over three or more bars print nothing on a tab**;
  the tab drew a whole rest in each.
- **A dotted chord on an `as numbers` tab draws no augmentation dot.**
- **What a `repeat percent` body writes prints once** — no slur, tie, script or dynamic
  under the percent signs.
- **A pedal bracket under a system keeps the next system away** — it joins the page's
  silhouette, so a bracket under one system no longer prints through the marks above the
  next.

## 0.5.0

### Language

The extension bundles the compiler, so these change what a `.lys` file means. Each is
diagnosed rather than silent, and the repository's
[CHANGELOG](https://github.com/yotsuda/LilySharp/blob/master/CHANGELOG.md) carries the
reasoning behind each one.

- **Repeat structure is written in a `form { … }` and nowhere else** (`LYS1034`). A repeat
  bar (`|:` `:|` `:|:`) or a volta ending (`[1. … ]`) written in music is an error.
  `repeat percent`, `repeat unfold` and `tremolo` stay in the music — they abbreviate notes
  rather than change the playing order.
- **Every span has to be closed, and `@!X` is how** — `@rit … @!rit`, `@ottava … @!ottava`,
  `@sustain … @!sustain`. An unclosed span draws nothing at all, which is LilyPond's own
  answer, and is an error (`LYS4018`).
- **`@loco`, `@sustainOn`, `@sustainOff`, `@sostenutoOn` and `@sostenutoOff` are retired.**
  The direction moved out of the name and into the `!`. `@treCorde` stays, because unlike
  the others it is a word the page actually prints.
- **A part setting (`clef`, `octave`, `instrument`, `transpose`) written beside a section's
  part cells is refused** (`LYS1035`, `LYS0030`) — it belonged to no cell, so nothing read
  it. **A `form` that plays a section declared only as a header is refused** (`LYS1036`).
- **A phrase reference's interval argument is removed.** `Melody'(3)` no longer plays the
  phrase a third up; the octave marks `Melody'` and `Melody,` are unchanged.
- **A percent repeat prints the sign its body's length earns**, and **a tab staff's style
  follows the score** — `tab NAME` with no `as` clause is `as numbers` beside a notation
  staff and `as full` when it stands alone.

### Added

- **A section reference carries octave marks** — `~B'`, `~B,`, `[1. B']` — the same
  spelling a phrase reference already had.
- **`section ~A { … }` declares that the section prints no rehearsal letter**, so a section
  cut solely to carry a repeat edge is silent without saying so at every reference.
- **A form can spell a third volta ending** (`[3. … ]`).

### Fixed

- **Clicking a tie or a slur in the preview jumps to the character that wrote it.** Ordinary
  bows carried no source address, so a caret on `~` used to light up the note in front of it.
  A `~` now cites its `~`, a slur its `(`, and a laissez-vibrer or repeat tie the annotation
  that draws it.

- **A note that opens an indented line is clickable, and a diagnostic on one names its
  column.** Both addresses included the whitespace in front of the note, so a click on the
  first note of an indented line resolved to nothing.

- **Clicking the clef or the key signature jumps to its source line from any staff line, not
  just the top one.** The prefix repeats at the head of every system, but only the first
  system's copy was clickable. Each repeat now carries the position of whatever put it in
  force there, so a line showing a change jumps to the change.

- **A rehearsal letter written inside an inline ending, a tuplet, a repeat or a cue is
  printed.** One chart wrote A, B, C and D and printed only A — the other three stood inside
  a `[2. … ]` and drew nothing, with no diagnostic. A letter that is written and still not
  printed now says where (`LYS4019`).

- **A `@rit` in a repeated section draws the same length both times.** From one written mark
  the first playing covered six bars and the second one, because the spanner was being ended
  by the next playing of itself. The hairpin had the same defect.

- **An `@rit` / `@accel` no longer prints on top of the chord row or the lyric row above its
  staff**, and one above a system's top staff reserves the room it is drawn in. The staff now
  reserves the room the spanner occupies, measured against LilyPond.

- **A lyrics row no longer prints inside the tab staff above it** — one quantity, how tall
  this staff is, was written in three places and two of them answered with the score's
  nominal four staff spaces.

- **A tab staff no longer repeats the markup the notation staff beside it already carries**,
  and the switch is `as numbers` vs `as full` rather than "is it a tab" — so a `@text` on a
  standalone tab appears, and an `@accent` on a numbers tab does not.

- **A TAB technique letter no longer prints on top of its own notehead.** `@tap` (T),
  `@hammeron` (H), `@pulloff` (P) and `@pluck`'s finger letter reserved a symmetric box
  around their anchor while the letter is drawn with its baseline there, so one landing
  below its note grew upward into the head. The room reserved is now the letter's own ink,
  which also gets `@pluck`'s descender right.

- **Grace notes carry what is written inside them.** A grace body is now walked like ordinary
  music, so a chord, a rest, a dot, a phrase reference and a tuplet's notes inside one are
  engraved, heard and exported instead of being dropped in silence. What is still dropped
  says so (`LYS4020`).

- **The chord completion inside `chords { }` lists the names first and the degrees after,**
  instead of interleaving them degree by degree. It now reads all seven names (`C Dm Em F G
  Am Bdim`, each with its 7th and suspensions) and then all seven degrees (`I IIm IIIm IV V
  VIm VIIdim`).

- **"Reveal in Explorer" after an export opens the file's own folder again when the path
  contains a space.** `explorer.exe` reads the raw command line rather than a parsed argv,
  and Node quotes any argument containing a space, so the `/select` switch ended up inside
  the quotes and Explorer fell back to Documents.

## 0.4.0

First Marketplace release — 0.3.0 was tagged and shipped as GitHub binaries only, so
this is the first version installable from the extension page. It is also the first
release with breaking changes to the language; the four below are all diagnosed, so a
0.3.0 file tells you what to change rather than failing silently.

### Breaking changes

- **A chord is written the way it prints.** `Am`, `G7`, `F#m`, `Bb7`, `Gm7-5`,
  `Cmaj7/E` — an uppercase root, optional `#`/`b`, and a bare quality. The lowercase
  `:` entry (`a:m`, `g2:7`) and its per-chord durations are gone: a bar's entries now
  divide it on the beat grid the beams already use, and `.` holds the previous chord
  one more beat. The case *is* the grammar, which is why `R` never collides with a
  rest and every altered tension spells `+`/`-` (`m7-5`, not `m7b5`, so `Bb5` stays
  B-flat's power chord). Diagnostic: `LYS1028`.
- **The `$` sigil is gone.** `$theme` no longer marks a phrase reference; a bare name
  is one. Drum vocabulary and `q` are refused as phrase *names* at the declaration
  (`LYS1030`) rather than being disambiguated by a sigil at every use.
- **A staff's display name must be quoted.** `staff flute "Flute"`. A trailing bare
  word is now always a part reference, so `staff flute click` plays the click track
  instead of silently relabelling the flute.
- **`NoteColumn.force-hshift` now errors** (`LYS1029`) instead of being accepted and
  ignored. In exchange, `NoteHead.color` and `Stem.color` are supported — a correctly
  coloured score used to ship with an error and a non-zero exit.

### New

- **`paper` blocks.** The page's dimensions come from the source. `size b5` (or
  `jisb5`, `letter`, …) sets width, height and all four margins, each margin scaled
  from a4 the way LilyPond's `set-paper-size` scales it.
- **Named `fonts` and `paper` blocks.** Declare `fonts house { … }` or
  `paper wide { … }` once at the top level, reference it per score, and override part
  of it in place — one file can carry a wide conductor page and default part pages.
- **MusicXML round-trip.** Import carries the source's page across as a `paper` block;
  export now emits a form's custom text.

### Engraving

- Lyrics: syllables align on their own voice's notehead, melisma spans reserve the
  range they occupy, a word crossing a barline is spaced as one, and a row standing
  below a multi-staff system clears the staff above it on every system.
- Lead sheets: every line opens with a bar, no bar runs through a word, stanza
  numbers anchor clear of the opening bar, and the grid row prints the meter.
- Pedal brackets and bar numbers hang from their own staff rather than the system.

### Performance

- Typing in a score with lyrics is markedly faster: the loose-line chain caches its
  prefix, verse skylines share one store with the measure layouts, and the lyric band
  joins the per-system memo.

### Packaging

- One VSIX per platform, each carrying its own .NET runtime and native rendering, so
  the extension needs nothing installed but VS Code.

## 0.3.0

First public release.

### Language support

- Semantic syntax highlighting for pitches, dynamics, and articulations
- Real-time diagnostics (errors and warnings as you type)
- Code completion for keywords, pitches, durations, dynamics, and `@`-annotations
- Hover documentation, signature help, and document highlight
- Document outline, go-to-definition (F12), find references (Shift+F12), and rename (F2)
- Code folding, document formatting, and quick-fix code actions

### Live score preview

- Rendered score preview that refreshes as you edit
- Click a note in the preview to jump to its source in the editor
- MIDI playback with note-by-note highlighting

### Engraving

- LilyPond-faithful layout: beaming, multi-articulation stacking, fingering,
  accel./rit. text spanners, dynamics and expressive text, volta brackets,
  and multi-staff scores

### Packaging

- Self-contained language server — each platform build bundles its own .NET
  runtime and native rendering, so nothing else needs to be installed
