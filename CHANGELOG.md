# Changelog

Notable changes to Lily# are recorded here, newest first. Release notes are taken
from this file: the topmost section is the version being tagged, and the release
workflow attaches that section to the GitHub Release verbatim.

## Unreleased

- `[recording]` **New Score… offers Audio on a Mac too, and asks to install Orecchiante in a dialog.** Orecchiante reads recordings on macOS, but without it installed a Mac showed no *Audio (MP3, WAV, …)…* in File → New File… → Lily# Score…, and no *Convert Audio to Lily# (.lys)…* in the palette or the right-click, so the offer to install it never came. Now they show on Windows and macOS alike. The offer itself was a notice in the corner, shown as the New Score picker closed and easily missed, so choosing Audio seemed to do nothing; now it is a dialog that says what Orecchiante does, and once it is installed the conversion goes on to choosing the recording, without the menu chosen again.
- `[export]` **`lysc xml` stops a hairpin where the page does when the other voice plays a phrase twice.** In `voice { riff riff } { c'2@cresc c'2 | c'1 | }`, where the page ends the crescendo at the first riff's `f`, the document stopped it at the second riff's, a bar later.
- `[engraving]` **A harmonic's brackets round a TAB number inside `cue { }` are a cue's height.** The cue's number was drawn small, but its brackets (and a fret's parentheses where a tie is cut by the line's end) kept an ordinary number's height. Now they span the smaller number, as LilyPond's do.
- `[cli]` **`lysc link` prints the song a DAW or Suonatore plays, as JSON.** It is what the extension's exports give a companion (`song()`), for a program that plays a piece without the editor: every part's notes in quarter notes, its channel, program and `sound`, the tempo map and the score's mix, with `LinkVersion` before it. `--score`, `--order` and `--tempo` mean what they mean to `lysc wav`, so `lysc link theme.lys --order Opening` is one section; a song that cannot be read says why in `Error`, with exit code 0. `lysc --version --json` also gives `linkVersion`.
- `[engraving]` **A TAB beam stands where LilyPond's does.** A beamed cue on the TAB was placed as an ordinary beam; now it is placed with the cue's shorter stems and thinner beam, as on the staff above. A TAB sixteenth's second beam line stood 0.81 staff spaces from the first, the gap of a five-line staff; now it is the TAB's own 0.72 (a cue's 0.80), as LilyPond draws it. And the room a beam keeps from its outer notes is now LilyPond's on the TAB's wider lines, so some sixteenth groups on the outer strings stand up to two-thirds of a staff space further from them than before.
- `[engraving]` **A TAB stem inside `cue { }` is a cue's stem.** The TAB drew a cue note's stem at an ordinary note's length, starting where an ordinary number ends, with an ordinary flag. Now it is shortened by the cue's size as on the staff above (on the outer strings it reaches the middle of the TAB, as LilyPond's does), starts at the smaller number's edge, and its flag is a cue's. In `lysc ly` the TAB's cue voice also gets the cue's thinner beam, the one the page draws.
- `[engraving]` **A TAB fret number written inside `cue { }` is a cue's size.** The staff above drew the cue's heads small, but the TAB drew its numbers at an ordinary note's size, and a grace note inside the cue at an ordinary grace's. Now both follow the cue's size (`layout { cueSize }`), as LilyPond's do; the numbers keep their place. In `lysc ly` the TAB staff reads the cue as a small TAB voice: it read the staff's cue, which LilyPond drew as note heads, with the cue clef, on the TAB's lines.
- `[playback]` **Under a top-level `time none` every note of a bar plays.** The playback read the file's `time none` as 4/4, so a bar of six quarters lost its last two, and a five-beat bar its fifth, with no warning, while the page drew them all. Now a section under it plays unmetered, as the page draws it, and each bar starts where the one before ends. A `time none` in a section header or in the music already played whole.
- `[engraving]` **A TAB note above the 24th fret of the highest string is left out of the TAB**, as one below the lowest string is. It was drawn on the lowest string at a fret past 24 (an `f'''` on a guitar at 49), a grace note too, and in a chord it took the first string from a member that string does play, dropping that one (LYS5006). LYS5002 now says the note was omitted, and LYS1055 leaves such a chord to the range warning; `lysc xml` writes such a grace with no fret.
- `[check]` **A part tuned with no instrument is judged by its strings.** A part that wrote `tuning guitar` (or a list of open strings) and no `instrument` had no range, so a note no string has was said only by a TAB staff's LYS5002, and in a book with no TAB by nothing. Now LYS1052 measures it from the lowest open string to the 24th fret of the highest, as it sounds: E2-E6 for `tuning guitar`, E1-G4 for `tuning bass`, the presets' ranges on their strings.
- `[engraving]` **A TAB grace note below the lowest string draws no fret number.** A main note there is left out of the TAB (LYS5002 says so), but a grace note was drawn as `0` on the lowest string, a note that string does not play, and a grace chord `<d, a,>16` on a guitar drew a second `0` beside the A string's. Now the grace is left out as the main note is, and a grace chord keeps the members a string gives.
- `[check]` **A chord with a note below the lowest string is warned once, for its range.** LYS1055 said such a chord could not be fingered ("leave notes out"), or on a bowed string could not be bowed at once, beside the range warning; but no hand or voicing reaches a note no string has, and the fix is its octave. Now only the range warning (LYS1052) speaks.
- `[import]` **A grace note's string, fingering and fret are read, and a grace chord's members' strings are written.** `lysc import` read no grace note's `<technical>`, so `grace { b16\3 }` came back as `grace { b16 }` and its fret was not compared with the one its string gives; and `lysc xml` wrote no string for a grace chord's members, so the file's TAB put `<b\3 d'\2>16` both on string 2. Now both come back, the strings outside the brackets paired as a full-size chord's; and a grace note below the lowest string is written with no fret, as a note is (it was at fret 0, which no string gives).
- `[import]` **`lysc import` says where the file's frets are not the ones its strings give.** Lily# frets a TAB note from its pitch, its string and the capo, and the file's `<fret>` was not read, so a TAB whose frets were another tuning's (a TAB that names no strings, fretted in drop D) or counted from the nut under a capo came in with other numbers, in silence. Now one warning a part names the first bar where they differ, and says when the file counts from the nut.
- `[import]` **`lysc import` tunes a part to its TAB's strings, and says a retuning.** Where a notation staff named other strings than the TAB beside it, the first staff's stood: the standard strings beside a TAB in drop D dropped every low D from the TAB. Now the TAB's strings are the part's and the other staff's are said. A staff retuned in the course of the piece keeps its first strings, as a part has one tuning, and the retuning is said; it was left in silence.
- `[import]` **`lysc import` writes the score's TAB staff back, and the file's capo.** A TAB staff beside the notation staff, or a part on a TAB staff alone, came back as `staff x`, the TAB lost; now the score says `tab x` under the staff, or `tab x` alone. And `<capo>` was not read, so a book with `capo 2` came back with none and its frets counted from the nut. A second, different capo is said and left (a file has one).

- `[playback]` **In a grand staff, an `@sfz` with grace notes strikes the other hand's note of its beat.** The beat was read where the notes sound — a grace from the beat, its note a little after — so `grace { e'16 } d'4@sfz` in the right hand struck no left-hand note of that beat, and a grace's stroke struck the other hand's grace instead of its note. A left-hand `grace { e16@sfz }` under the right hand's `@p` sounds at the sforzando's own strength (it was moved down with the shared level, to 84).

- `[engraving]` **Two parts of a `condensedStaff` writing one `@niente@cresc … @f` print one circled hairpin and one f.** The later part's niente was taken for a level printed twice before the two hairpins were compared, so its hairpin had no circle and was drawn as a second one, uncircled, under a second f. In `lysc xml` the later part's wedge says `niente="yes"` too, with no bare `<n/>` beside it.

- `[export]` **`lysc xml` stops a `condensedStaff` part's wedge where the section rule cuts it.** Such a wedge runs to its own part's next level, not to the other part's the page ends the hairpin at; it was not judged at a section's edge, so in `|: A :| B` it ran over the repeat sign to its level in B. It stops at its section's end now when no line may cross there, as the page's hairpins do.

- `[import]` **`lysc import` gives a grace note's dynamic the side its line would not.** A level in a grace note's own `<notations>` was written `.up` whenever placed above and never `.down`, so over lyrics a level placed below came back above. A grace note is now a moment of its voice's line, as on the page.

- `[import]` **A hairpin `lysc import` cuts at a repeat sign starts again on the side it stood.** Cut at the section's edge and started again on the next section's first note, it took the staff's side, and the level that ends it went with it.

- `[editor]` **The preview holds still while a line plays in a view too low for the page's first line under the page's head** (the mixer open beside the score, a small window): the view went back to the page's top and down to the line again with every note. The line is brought into view once, and the view moves again only for the next line. A part soloed or muted while it plays (or the speed, or a flag moved) no longer sends the view back to the page's top: the playback that goes on keeps the view's place.

- `[import]` **`lysc import` reads a grace note's own marks.** A grace note came back bare: the accent, staccato, tenuto, fermata, scoop or fall that `lysc xml` writes in its notations — and another program's ornament or dynamic there — were all dropped, so `grace { e''16@accent }` went out and came back as `grace { e''16 }`. They are read now, a grace chord's said once on the chord.

- `[import]` **`lysc import` reads a dynamic written on the note itself.** MusicXML has two places for a level: a `<direction>` at its moment, or the note's own `<notations>`. The second was not read at all, so such an `f` or `sfz` was dropped with no word. It marks its note now, with the side it says; on a chord's later head it is the chord's, unless the chord has one already.

- `[import]` **`lysc import` reads the side a MusicXML file puts on a dynamic itself.** A file may say `placement` on the `<dynamics>` element and not only on its `<direction>`; that side was not read, so an `f` placed above came back as the staff's own side. It is read now, and where both say a side, the dynamic's own is the one kept (`@f.up` / `@f.down` as before, only where it is not the side the mark gets unsaid).

## 0.21.0

**Before you update:** this Lily# sings only with **Cantoria 0.8.0** or newer, which no longer drives NEUTRINO (`[singing]` below); an older Cantoria is asked to update and does not sing. And some numbers read silently before are now errors: full-width digits (`c４`), a number too large to read (LYS0050), and a written 0 in a count or a ratio (`R1*0`, `tuplet 3/0`, `time 4/0` …); a second `transpose` or `pitch` at the top level or in one score's header (LYS7003); a number glued to a drum in a chord (LYS0015).

- `[lsp]` **StreamJsonRpc 2.26.154**, which takes MessagePack 2.5.307: the 2.5.302 it took carried a known advisory (GHSA-qhrr-8q5h-9q3h). The language server speaks JSON and never ran MessagePack's code; the build no longer warns.

- `[lsp]` **The language server says it counts positions in UTF-16** (`positionEncoding`, LSP 3.17), the encoding it always used and every client must accept, so a client that would rather have UTF-8 knows it is not given it.

- `[editor]` **The pages of the extension take their script nonce from the system's cryptographic generator** (`Math.random` made four of them), and a test holds that text a file writes — a title, a part, words, a text mark — is text in the SVG the preview shows, never an element or an attribute.

- `[ai]` **The editor adds its MCP server to Claude Code from a folder whose path holds `&` or `%`**: on Windows `claude` is found on PATH and run without a shell, or as a `claude.cmd` shim with every argument escaped for cmd. The two commands it runs before asking (`claude --version`, `claude mcp get`) only read, and the extension README says so.

- `[editor]` **The caret on a chord of a phrase two parts play sounds one part's chord**, the part that plays it first: with one part under its own `transpose`, both parts' pitches were struck as one chord.

- `[playback]` **A pedal pressed in a first ending and released on the second ending's first note is released**: the jump over the first ending pressed it again at that very note, and the pedal stayed down to the end.

- `[playback]` **A `tempo` written inside an `@rit` / `@rall` / `@accel` line ends the line there and stands**, as one written where the line ends already did: the line's steps were written over it, and its own tempo given back at its end.

- `[midi]` **Notes of one pitch that overlap on one channel are written as LilyPond writes them:** starting together they are one note to the later end, and a note struck while another of its pitch sounds stops that one and sounds to the later end. Each wrote its own on and off, so in `voice { c'2 } { c'4 c'4 }` the first quarter's off ended the half note.

- `[midi]` **A tie joins the same pitch, quarter tone included:** `c'~ cih'` sounds two notes, the second bent (the c' was held, unbent, through the c quarter-sharp). **A part bent on its own channel** (when every channel is taken) **writes each bend where the notes change it in time**, not in the order its voices were listed.

- `[engraving]` **Ties between chords moved with `@cross` stand on the staff the chords moved to**, as a moved note's tie does (they were drawn at the voice's own staff, and their room reserved there).

- `[tab]` **A chord note no free string can play is left out of the tab and warned (LYS5006)**, as LilyPond's "No string for pitch": with more playable notes than strings, the last one was put past fret 24 or on a string already sounding another note.

- `[engraving]` **When Lily# cannot read the parts a score does not show, it says so (LYS4090)**: the score then lacks the rehearsal marks, tempos, repeats and voltas they write, and nothing said why.

- `[lang]` **A second `transpose` or `pitch` at the top level, or in one score's header, is an error (LYS7003)**, as one in a part header was: the first won and the second said nothing.

- `[lang]` **`q` passes over an empty chord `<>` to the chord before it**, as a bare duration does and as LilyPond's `q` does: `<c' e g>4 <>@f q` repeats the C chord (it repeated the empty chord and sounded nothing).

- `[lang]` **A number glued to a drum in a chord is a duration written inside the brackets (LYS0015), as on a pitch**: `<bd4 sn>` read the 4 as the opening scale degree of a degree chord.

- `[engraving]` **Manual beams do not nest, as in LilyPond:** a `[` while a beam is open is dropped and the next `]` ends the open beam, so `c8[ d[ e] f]` beams c to e, and LYS4016 says so for the inner `[` and the extra `]`. The inner pair alone was beamed and nothing was said; across a bar line both pairs were beamed over the same notes.

- `[lang]` **A number Lily# cannot read is an error, not its place's default.** A number written in full-width digits (`c４`) is no number (it was read as a quarter); one too large for a whole number is LYS0050 (it was read as a quarter, a count of 1, a tuplet of 3/2). A written 0 where the music is multiplied or divided — `R1*0`, `:|*0`, `repeat unfold 0`, `tuplet 0/2`, `tuplet 3/0`, `time 4/0`, `time 0/4` — is refused with "at least 1", as `partial 8*0` and `%0` were: they were one bar, two plays, no ratio, a length of nothing.

- `[engraving]` **Under `accidentals modern`, `modernCautionary` and `noReset`, what one voice showed holds for the staff's other voices to the bar line**, as under `default`: the lower voice's `f'` after the upper voice's `fis'` prints its natural (it printed nothing and read as f-sharp). `forget` remembers nothing and is unchanged.

- `[engraving]` **Two bars that differ only in a caesura against a breathing sign, a cue note, a note moved with `@cross` or a rest written at a place are beamed each as written.** The second could take the first one's beams.

- `[midi]` **`q'` and a bare duration after it keep to the MIDI range**, and say so when they leave it (they wrote keys past 127 — a file a player may refuse). **A grace chord of scale degrees or of drums sounds them** (it kept its time and sounded nothing). **A tempo slower than about 3.6 beats a minute is held at the slowest a MIDI file can say, and said** (it wrapped round to another tempo).

- `[export]` **The MusicXML export says what it could not write as written:** lengths that need more than a million divisions of a quarter are cut to the division below, and the export's warnings say so (nothing did).

- `[ai]` **`lysc mcp` reads and writes `.lys` files only.** A `file` of any other kind is turned away before it is read, and a proposal is written only to a `.lys` file: a model told to by something it read could have read any file whole, or written a score over a settings file.

- `[editor]` **A Markdown preview draws its `lily#` fences two at a time** (a document of many fences asked the language server for all of them at once).

- `[singing]` **NEUTRINO is gone; Japanese starts with NIT SONG070 F001** (Download a Voice: about 5 MB, no engine, no GPU; CC BY 3.0). Cantoria no longer sings through NEUTRINO, whose terms, revised on 11 December 2026, restrict its use from other products: the notices, the walkthrough, the docs and the site no longer name it, the examples of a voice name `diffsinger/Qixuan`, and the site's songs a voice that still sings. Lily# now needs Cantoria 0.8.0 or newer, the first without NEUTRINO: an older one is asked to update.

- `[audio]` **A chord row sounds the guitar diagram it shows.** Where the score draws a diagram under a row's chord (`chordDiagrams all`, a written shape such as `B7(x21202)`, the chordShapes table), the row — held, or struck at the strokes it `plays` — sounds that diagram's strings: each open string with the capo and its fret, a muted one silent. It sounded the chord's tones close, as a keyboard voices them, so G drawn as 320003 sounded G B D. A row with no diagram sounds as before.

- `[cli]` **`lysc timeline` gives the strums: `strums`, a part each, `{part, row, tuning, capo, strokes}`, each stroke `[beat, beats, shape, way]`.** A part's `chord(…)` / `diagram(…)` items (their `q` and bare values too) and a chord row's chords at the strokes of the strokes part it `plays` are strummed: the shape held as `lysc shape` writes it, counted from the capo (a name alone in its usual shape, a row's chord in the shape the score draws), and the way, `"down"` for `@downBow`, `"up"` for `@upBow`, else `null`. A dancer holds and strums them (Shosa's request 9). The protocol stays 1.

- `[singing]` **The editor offers Cantoria's *Choose UTAU Voicebanks Folder…*** beside the other engines' folders where no voice sings the score.

## 0.20.0

- `[editor]` **Remove Unused Parts** (the right-click menu's Clean Up): the parts no score shows go, with their music in every section, the `singer` lines on them, their rows in every mix and the comment lines right above; a part something else still names is kept, and one undo puts it all back.
- `[audio]` **The stems give a part with a VST3 `sound` in that sound, where Suonatore can draw it**, so Hanamichi's and Shosa's videos sound as the preview does; a part it cannot draw is drawn in the sound font, with the reason in the stems' notes.
- `[ai]` **The editor asks once before adding Lily#'s MCP server to Claude Code**, and nothing is added without a yes; *Lily#: Remove the MCP Server from Claude Code* takes it off again. The server runs from a copy of its own in `%LOCALAPPDATA%\LilySharp\mcp`, so an open Claude Code no longer stops the extension from updating, and uninstalling the extension takes it away.
- `[editor]` **File > New File… names Lily#'s entry *Lily# Score…*** (it was *Lily# Score (.lys)…*).
- `[export]` **The button beside Open File after an export reads Reveal in File Explorer on Windows, Reveal in Finder on macOS and Open Containing Folder on Linux** (it read Reveal in Explorer everywhere).
- `[playback]` **The notes lit while the preview plays keep out from under its open windows:** with the tempo panel, the mixer or the Range panel open, the score follows the notes in the part of the view those windows leave free.
- `[playback]` **The metronome has a volume fader** in the preview's tempo panel, on a row of its own under Tempo, with the Metronome key now under Count-in. It sets the count-in's clicks too, and the exports sound at it.
- `[editor]` **A step key held down is one undo step**: a tempo, a note's pitch, a chord diagram or any value spun with the key held goes back with one Undo to where it was before the key went down, not a value at a time.
- `[ai]` **The command that registers Lily#'s MCP server with Claude Code is named for what it does:** *Lily#: Add the MCP Server to Claude Code* (it was *Set Up AI Tools for Claude Code*).
- `[playback]` **Play pressed while Suonatore still loads the VST3 sounds goes over to them** instead of playing the sound font to the end (it did so when Suonatore became the player before the preview had started playing).
- `[audio]` **The audio beside a chart is called Audio inside too.** The editor's commands `lilysharp.attachAudio` and `lilysharp.convertAudio` and its setting `lilysharp.audio.fetchLyrics` replace the `…Recording` / `recordings` names (an old name in a key binding or settings.json does nothing now); the language server's request is `lilysharp/decodeAudio`, and a mixer line's kind is `audio`. Companion extensions read the stems API as `stemsVersion: 2` and the link API as `linkVersion: 2`.

## 0.19.0

- `[lang]` **A lyrics track always has a name: `lyrics words { … }`, placed by `lyrics words` in a score.** The unnamed `lyrics { … }` and a score's bare `lyrics` row are errors (LYS4089), and so is a track named `language`, `sings` or `singer` — those are the header's words (`lyrics words language japanese { … }`). A `singer` line with no `sings` sings the track its part names, else the file's only lyrics track; with several it is an error (LYS4042) asking for `sings NAME`. The unnamed part and chords are unchanged.
- `[lang]` **`shift N` and `repeat percent` / `repeat unfold` are no longer recognised.** Write `transpose N`, and a percent repeat as the mark after the bars (`c4 d e f | % |`). The old words get the error any unknown word gets there — after `repeat`, "Unknown repeat type", naming `tremolo` — and their quick fixes are gone. Two messages now name the current form: a `voice` opened inside another (`voice { … } { … }`) and a lyrics section written twice (`section B { verse 1 { … } verse 2 { … } }`).
- `[lang]` **A colon after an attribute (`clef: treble`), a quoted score name (`score "tab"`), a second `as` in a staff row and a navigation mark written with `@` (`c4@segno`) are no longer recognised specially.** Write `clef treble`, `score tab`, one `as` before every selector (`as pitch transposed lines 1`) and the bare mark (`segno`). Each gets the error that shape gets anywhere, an `@` mark draws nothing, and the two quick fixes are gone.
- `[lang]` **A score named like a form, `indent` on a ```` ```md ```` line and a brace inside `layout { }` get no special words any more.** A score's name never picked its form, and the warning that said so is gone (write `form NAME` in the score); `indent` is an unknown word of the line like any other (write `xMargin`); a brace in a layout is refused without pointing at `chordShapes { }`. A lone `voice { … }` and a voice span inside a `cue` now name the current form, `voice { … } { … }`.
- `[lang]` **A mix writes the score as a whole: `score volume -3dB pan 10L`** — its instruments and voices, everything but the recording, on top of each line's own row, in the preview and in every export (`lysc wav` too); like `audio`, it takes no `on` / `off`. **The `master` row is gone**: the preview's Master is the listener's own and is written in no mix.
- `[cli]` **`-o` / `--output` and `--all` are unknown options to the commands that write files, and a second file name is an unexpected argument**, as any other is. An output is named for its book in the folder `-d` names, every score written unless `--score` picks one; `lysc layout --all` is unchanged.
- `[companions]` **Older companions and their old side files are no longer read: Orecchiante 0.18.0, Cantoria 0.7.0 and Calamo 0.6.0 are the oldest the editor runs**, an older one told to update. `lysc check --singer` and `lysc wav --singer` no longer single out a cantoria from before `plan`: a `cantoria plan` that fails is said in its own words, or by its exit code. MusicXML import no longer reads a fermata nested in `<articulations>`, as Lily#'s own exports wrote it before its `<notations>` place; a file with one there loses that fermata. An `.omr.json` mark listed with no `confidence` is information, not a warning.
- `[singing]` **To hold a vowel, write `_`: a note with no syllable that nothing holds is not sung.** A note with no syllable of its own is sung only where a `_`, a `~`, a slur or a tie holds the syllable before over it; everywhere else the voice rests. Until now any such note right after a sung one carried the last vowel on: under `ほ え ほ え | | | |` the voice sang え through the three bars the words wrote empty, and so it did through a quoted blank `""`, through the notes left after a bar's last syllable, and through the bars after words that end before the music does (`ほ え ほ え |` and nothing more). All of these now rest, and the next syllable begins a new phrase. A `_` or `~` still holds across bar lines (`あ _ _ _ | _ _ |`), a slur's and a tie's notes are still the syllable's, and grace notes sing as before. In a verse, a hold or a rest is that verse's pass only.
- `[export]` `[cli]` **The words as a timed lyrics file: Export as LRC, and `lysc lrc`.** A line of the `.lrc` is a line of the `lyrics` block as written — at most about four bars, and a section the form plays begins a line, breaking at the breath before it where the voice rests in the bar before (a pickup goes with its phrase) — stamped with the second its first syllable is sung (`[00:12.34]`): a lyrics card any player shows, a stamped empty line where the voice rests two bars or more (an interlude, an outro). `lysc lrc --syllables` stamps each syllable too (`<00:12.34>`, the enhanced LRC karaoke players light word by word). The words are as printed — a reading's word, not its kana — in the order the form sings them, a verse on its own pass, Japanese and Chinese without spaces but where the voice rests (a half-width space), and the file's `title` is the `[ti:]` tag. Where a part sings several tracks, or several parts sing, the editor asks which (`lysc lrc --words PART/TRACK`). The editor's Export writes a chart with a recording beside it on the recording's seconds, so the file goes beside the song, and where the preview plays at another speed or with a count-in it asks whether the file follows that or the score's own tempo; `lysc lrc` times by the score.
- `[language]` **A `using` is looked for beside its file, then in the library**: the folders the editor's `lilysharp.library.folders` names, then Documents\Lily#\Library — so a common file (an expression map, a set of chord shapes) is written once and read by every book. The path is written whole, its extension too (`using "halion-sonic.lys"`).
- `[language]` **A part names the VST3 sound Suonatore plays it with: `part violin { midiInstrument "violin"  sound "HALion Sonic/Solo Violin" }`.** `"PLUGIN/SOUND"` is an instrument and one of its saved sounds, `"PLUGIN"` alone the instrument's first state, written as a singer line's voice is. Suonatore, a companion extension, reads it and plays the part in that instrument where it plays the file; nothing else reads it — the page and the .mid never, and the preview and the exports, where Suonatore does not play the file, sound the part's `midiInstrument` as before. The step keys on the value walk the instrument's saved sounds, asked of Suonatore.
- `[language]` **Playing-technique words: `c4@pizz d e f@arco`, `c1@conSord` … `c1@senzaSord`, `@colLegno`, `@sulPont`, `@sulTasto`, `@flautando`, `@flz`, `@ordinario`.** Each prints its word above the staff (pizz., arco, col legno, sul pont., sul tasto, flautando, con sord., senza sord., flz., ord.; `.down` puts it below) on the page, in the LilyPond file and in MusicXML, and holds from its note until another of its line or the word that ends it: `@arco` ends pizz., col legno, sul pont., sul tasto and flautando; `@ordinario` those and flz.; `@senzaSord` the mute. `c4@tech("Leg Agile")` names a technique a sample library has and these words do not: it prints nothing, and holds until another `@tech` or `@!tech`. An expression map plays them all (below); the .mid and the preview's sound font play the notes as before.
- `[language]` **An expression map says how a VST3 sound plays the score's techniques: `expression "HALion Sonic/Solo Violin" { dynamics cc 11  natural key C0  legato key C#0  staccato key 26 vel 100  pizz key F0  pizz + conSord key F0 key F#0  "Leg Agile" cc 32 40 }`.** A top-level item for one sound (`"PLUGIN/SOUND"`) or for every sound of an instrument (`"PLUGIN"`); a part takes the map for its `sound`. A row is techniques — `natural`, `legato` (under a slur), `tremolo` (its restrikes joined into one note), an articulation's name, a technique word, a library's own in quotes as `@tech("…")` names it — joined by `+` where they are on together, and what calls the sound up: `key N` or `key NOTE` with `vel V` (a keyswitch; note names read with C3 = 60, as Steinberg's instruments show them), `cc N V`, `program P`, `channel C`. `dynamics cc N` plays the dynamics as a curve on that controller (velocity alone by default). Each note plays the sound whose techniques are all on, the one with the most. `from "FILE.expressionmap"` reads a Cubase expression map, looked for as a `using`'s file is, its articulations matched to the techniques by Cubase 15's technique ID or by their names; the block's rows replace or add to them, and the lightbulb on it writes the file's sounds out as Lily#'s own rows. A common map can stand in the library, brought with `using`. Suonatore alone reads it — the page, the .mid and the preview do not. Errors: no quoted sound (LYS9212), a row Lily# cannot read (LYS9213); a row written twice warns (LYS9214). The editor completes, colours and explains it.
- `[language]` **A chord row names its own sound: `chords prog { midiInstrument "string ensemble 1"  sound "HALion Sonic/Warm Pad" }`.** At the head of a `chords` block, before any chord, as a part header writes them — once, in a block of their own at the top level (allowed in a file grouped by part too). The row's track, `prog (chords)`, plays the General MIDI sound in the preview, the .mid and the exports (the default sound, acoustic grand, as before where none is written), and Suonatore is given the VST3 sound with it. The values are checked as a part header's are; a second block of the row that writes another value is an error (LYS2025). The editor offers the two words at a block's head, the General MIDI names after `midiInstrument`, and the step keys walk them as on a part.
- `[cli]` **`lysc mcp` serves Lily#'s tools for a language model as an MCP server on stdio** — the guides (`lilysharp_readGuide`), reading a score with what Lily# finds in it (`lilysharp_readScore`), its chords (`lilysharp_readChords`), the voicings a player can hold (`lilysharp_chordVoicings`), the review (`lilysharp_reviewScore`), a new piece's free name and its draft (`lilysharp_checkName`, `lilysharp_draftScore`), writing a score (`lilysharp_proposeScore`, a part's music by place with `lilysharp_writePart`), and the singing voices Cantoria has here (`lilysharp_listVoices`, from `cantoria voices --json`), with the same descriptions and the same answers Copilot's chat is given, for Claude Code, Codex, Gemini CLI or a desktop chat. A score is read from the disk; what Lily#'s check lets through — it compiles, its bars add up, its players can play it, and a new piece is checked as music once — is written there, there being no panel to decide on. Register it as a stdio server: `claude mcp add --scope user lilysharp -- <path of lysc> mcp`.
- `[cli]` **`lilysharp_readScore` reads a sung part's notes as words must fit them** (`part` and `syllables: true`, in `lysc mcp` and Copilot's chat alike): bar by bar, in each section as written, the notes that take a syllable as Lily# sings and prints the words — a tied note or one inside a slur takes none — each one's pitch, beat and how long its syllable lasts, with the syllables of each lyrics track the part sings under them.
- `[language]` **A `singer` line that names no words sings the words the score shows under its part.** A score printing only the English words under the melody sang the Japanese ones, the part's first track; now each score sings what it prints. Of several rows under the part, the one in the line's own language where it says one (`singer female english on vn`), else the topmost; a score that shows no words under the part sings as before. A line with `sings NAME` is as written.
- `[cli]` **`lilysharp_proposeScore` and `lilysharp_writePart` write a change to a score straight in, and say what it changed**: sent back only for what would break it — it does not compile, or brings a bar that does not add up or a syllable with no note (in every score that sings it) that the score did not have — so a score's own slips stop nothing; a note out of range or another warning is told after. The answer names each place changed, by section and bar (`B bars 3–5`, `words in B bar 2`, a new score), for the musician to check. A new piece keeps the checks it had.
- `[cli]` **`lysc wav` brings the sound font to the default font's level**, as the editor's preview and exports now do: a font that plays hotter or quieter than MuseScore_General (measured on a few General MIDI sounds of a band, at most 18 dB either way) no longer moves the band against the sung voices. With the default font the file is as before.
- `[lang]` **Expressions of the voice are written on the words: `ゆ@breathy`, `漢[かん]@whisper`, `き@whisper@breathOut`, for a whole verse `verse 2@whisper { … }`, and for a whole lyrics block, on its keyword, `lyrics@whisper words { … }`** (Cantoria's request 4) — `breathy` `whisper`, `tense` `relaxed`, `dark` `bright` (one of each at a time), `breathOut` `crisp` `kobushi`, and `き@ord` to sing one syllable without the blocks' words. Glued last on a syllable, after the reading and the phonemes; the innermost word of a kind wins (block, verse, syllable), and a block's words cover only its own braces. The sung voice puts `"expressions"` on the syllable's note — a vowel sung again after a breath keeps the voice's words, and the last one takes the `breathOut`; the page, MusicXML, the LilyPond twin, the .mid and the VSQX are unchanged. An unknown word, a note's mark on a syllable (`ゆ@scoop`) or an expression on a note (`c4@breathy`) is an error (LYS4088) saying where it goes. An `@` in a lyric was printed as written until now; to print one, quote the syllable (`"a@b"`).
- `[engraving]` **`layout { headStyle old }`**: the half-note head of a 19th-century engraving — a thick, steeply tilted oval whose hole is only a thin slit, after an 1879 Schirmer print (Calamo request 34). The half and the dotted half alone change, drawn into the modern head's box so nothing moves; the whole note keeps its head, and the value, the MIDI and the MusicXML are unchanged. Lily#'s own shape, in no font: the LilyPond twin writes nothing for it, and a SMuFL music font draws the same outline. `default`, the modern head, stays the default; `lysc --set headStyle=old` takes it too.
- `[engraving]` **`layout { clefStyle old }`**: the G and F clefs of the same 19th-century engraving — the G clef's lower curl smaller, the F clef's dots close together near its body, the small change F clef the same clef made smaller, as dark (Calamo request 34). The line-start, change and cue clefs change; the C, percussion and tab clefs do not, and an octave clef's 8 stays where it is. Each old clef stands in the modern one's box, so nothing moves; the MIDI and MusicXML are unchanged. Lily#'s own shapes: the LilyPond twin writes nothing, and a SMuFL music font draws the same outlines. `lysc --set clefStyle=old` takes it too.
- `[editor]` **Split Section Here cuts a section written by part** (`part melody { section A { … } }`, the New Score template's shape; a chords or lyrics track's `section A { … }` likewise): every part's and track's `A` at the same bar, each second half declared right after its first in the same part, a top-level `section A` beside them cut with them, and the forms playing `A A2` — with the same meter, key, clef, note value and octave marks carried, and the same check that the piece sounds as before. A part whose `A` has nothing after the cut is refused, by name. A last bar closed by the brace rather than a bar line (`| e f }`) can be cut off too.
- `[editor]` **Join Sections joins sections written by part, and the preview offers it on the bar line between two sections** (*Join Sections Here*: the left half of a section's first bar, the right half of its last, where Split Section Here is not offered): every part's and track's sections one after another joined into the first, a top-level `section` of the same names with them, and what Split Section Here restated at the second half's head — a meter, key or clef the first half changed to, the running note value, the octave marks — taken back off where it is what runs on, so a split joined again gives the text back. The preview's bar boxes carry the section each bar is played in (`data-sn`). A later section opening with a repeat `|:` joins on: the earlier one's closing `|` and its `|:` become one bar line (`:|` then `|:`, `:|:`).
- `[editor]` **On a chord's shape, <kbd>Ctrl+Shift+PageUp</kbd> / <kbd>PageDown</kbd> walk the shapes with a five-fret stretch too; <kbd>Ctrl+Shift+Up</kbd> / <kbd>Down</kbd> keep to the usual shapes.** With the caret on a shape of an `@chord(…)`, `chord(…)` or `diagram(…)` — `@chord(Cm7 xx5546)` → `@chord(Cm7 8xx546)` — the status bar marking one (`Cm7: shape 8 of 53 (8xx546, stretch)`), the two pairs walking one line; on the chord's name the pair still walks the key's seventh chords, and on a `chords` row entry it always does. The language server's `lilysharp/step` and `lilysharp/auditionAt` no longer read `includeStretch`.
- `[preview]` **Every part's notes light as the music passes them, sounding or not.** A part turned off in the preview's mixer, or one the score leaves out, used to light nothing of its own; now the notes of every part light in the score and in the editor where the music is, as they do when a DAW plays the score (a part muted there cannot be known to Lily#). What lights no longer depends on what sounds.
- `[cli]` **`lysc midi --tempo-map` writes the piece's time for a DAW** (`<input>.tempo.mid`): one track and no notes — the tempo as Lily# plays it (the written tempos, an `@rit`'s steps, a fermata's hold), the meters with a pickup and any other short bar as a bar of its own length (so a DAW counts the bars as Lily# does), the keys, and a marker at each section as the form plays it, `End` at the end. Imported into a DAW, its timeline runs as the score does — the ground for DAW-led playback (docs/daw-tempo-map-design.md). Measured in REAPER: its bar lines fall on Lily#'s to the half millisecond. REAPER's MIDI File Import dialog leaves "Import MIDI tempo map" and "Import MIDI markers/cues" off: tick both.
- `[cli]` **`lysc midi --reaper-script` writes the tempo map as a REAPER script** (`<input>.reaper.lua`): run it in REAPER (Actions › ReaScript › Run…) and the open project's tempo and meter markers become the score's, with a marker at each section — no import dialog. Every place is in quarter notes, timed by REAPER's own map. Run it again after the score changed: the section markers it added before are replaced and every other marker is kept. One Undo takes it back. Checked in REAPER 7.86: the same tempo map and bar lines as importing the `.tempo.mid`.
- `[midi]` **A written `.mid` counts the bars as Lily# does, and marks the sections.** A short bar inside the piece (a section's own pickup, an ending's bar) is written as a bar of its own length, the meter back at the next bar line — a DAW bars from the meters alone, and REAPER put every bar after such a bar one bar late. Each section's start as played is a marker (meta 0x06), which a DAW can show on its timeline.
- `[lang]` **A part can name its MIDI channel: `part lead { midiChannel 3 }`.** 1 to 16 as a DAW numbers them (10 is the drum kit's). The part plays on that channel in the `.mid` and in the MusicXML's `<midi-channel>` (and through the editor's MIDI output); the parts that name none share out the channels left, the kit's stepped over. Warned: two parts on one channel with two sounds (a channel holds one program), a pitched part on channel 10 (a General MIDI synth plays it as drums), a part of drums alone naming another channel (its kit stays on 10). A value outside 1–16 is an error. The LilyPond twin writes nothing for it: LilyPond has no per-staff channel.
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
- `[singing]` **A Japanese voice sings `Ah`, `Oh~yeah`, `la` and `baby`, and rests on a syllable it cannot sing.** A word in Latin letters with no reading that a Japanese song often sings — ah, oh, ooh, yeah, wow, hey, la, na, da, baby, love, you, my… — is sung as kana (`Ah` as あぁ, `Oh~yeah` as おぅいぇー), and the voice says once which words it sang so; a reading you write (`Ah[あー]`) still wins. Any other syllable it cannot sing — a word not in that list, a kanji with no reading — is now an error at the syllable (LYS4087, "write its reading, e.g. Wheee[かな]"), and the voice rests on that note and sings the rest. Until now one such syllable made the engine refuse the whole part, which fell back to its instrument, and why was only in the output's log. English words need `language english` (the words are Japanese unless a line says otherwise).
- `[editor]` **`paper big { size a5 }` keeps its 5.** In a named `paper`, `layout` or `fonts` block — and where a score changes part of one (`score { paper big { size a5 } … }`) — smart typing took a letter and the digit after it for a note and its duration, as it once did in every such block. A named block is typed as pressed now, as an unnamed one is.
- `[editor]` **A scale step over a whole selected line keeps every note's octave, at once.** In relative octaves, <kbd>Ctrl+Shift+Down</kbd> on `c' d e f | e d c r | …` selected took seconds and came back with thousands of `'`: each note's marks were corrected together, round after round, from a reading where the notes before it were still wrong, and the corrections compounded. Each stepped note now gets its marks from one reading of the score that holds every note before it where it will sound — `b c d e | d c b r | …`, in a few milliseconds.

## 0.18.0

- `[settings]` **Nine settings have new names: a value set under an old name is to be set again.** The Settings editor now lists them under headings — Preview, Playback, Export, Editing, AI, Recordings, Scans, Music Fonts — with plain labels. `lilysharp.preview.openWithScore` (was `preview.openOnOpen`), `lilysharp.playback.audition` (was `audition.enabled`), `lilysharp.playback.MIDIOutput` (was `playback.midiOutput`), `lilysharp.playback.prepareSinging` (was `playback.singerPrepare`), `lilysharp.editing.typingAids` (was `typingAids.enabled`), `lilysharp.editing.flatSpelling` (was `completion.flatSpelling`), `lilysharp.scans.verifyOnSave` (was `omr.verifyOnSave`), `lilysharp.fonts.folders` (was `fontPaths`), and `lilysharp.export.videoEncoder` (was `export.ffmpegPath`). `lilysharp.playback.soundFont` is unchanged. The hand-written ones take the same form: `lilysharp.developer.languageServer` (was `serverPath`) and `lilysharp.editing.stretchChordShapes` (was `chordShapes.includeStretch`). `lilysharp.playback.singer` is gone: Cantoria's own `cantoria.program` runs a developer's build.
- `[preview]` **The mixer lists the file's parts in one order, as the Recording group lists a recording's.** Whichever score is shown, every part stands in the same place, its fader beside it: what is sung first (its voice just under it), then guitars, keyboards, the other parts (chords rows first), bass, drums — the order of a separated recording's vocals, guitar, piano, other, bass, drums. Within each, the order the `.lys` first names them. It follows the text as you type. The staves of a score keep the order you wrote.
- `[engraving]` **A dead note's head on a tab staff stands where it should after a score in another music font.** Once a score in a SMuFL font (Bravura, Leland…) had been engraved, the cross heads of dead notes on tab staves in every later score were centred by that font's head width, slightly off, until the editor was restarted.
- `[preview]` **A bar played by a phrase's name is lit when the caret is on that name, and only then.** A bar written as the name of a phrase (`beatA |`, `riff |`) stayed lit in the preview wherever the caret was below the phrase: a drum part of such bars stayed lit as you moved through the file. A click on the bar goes to the name; a click on a note still goes into the phrase.
- `[lang]` **Drums can be written as steps: `steps { hh "x.x. x.x. x.x. x.x." sn ".... x... .... x..." bd "x... ..x. x.x. ...." }`.** A row a drum, a character a step — `.` nothing, `x` a hit, `X` an accent, `g` a ghost note, `o` the open hi-hat, `f` a flam — and a run of steps between spaces one beat (four are sixteenths, three a triplet), `|` between bars. Nothing is counted: no rest has to fill a bar, and the rows line up by eye. A beat is a quarter; `steps 4. { … }` writes 6/8, `steps 8 { … }` beats of an eighth. The chart is drawn, played and exported exactly as the `drums { }` chart of the same lines, and what cannot be read is named by row, bar, beat and step (LYS0048). A bar of the wrong length is said in beats ("the steps chart has 3 beats of a quarter, and this bar holds 4"), and a chart counting quarters in 6/8 or 12/8 warns that the beat there is a dotted quarter (LYS2024). See SYNTAX_REFERENCE, "Drum charts as steps".
- `[midi]` **A drum note in parentheses is played as a ghost note.** `sn16@parenthesize` (and a steps chart's `g`) is struck at two fifths of the stroke it would have been; it played at full strength. A pitched note in parentheses still plays as written.
- `[editor]` **Write a Song over These Chords… adds a sung part to a score.** Right-click a `.lys` that has chords and no voice — one read from a recording, say — and say what song you want, or leave it to the AI. Copilot's chat writes a melody, its words and the line that sings them into the same file, over the music that is there, and shows the change beside the score to play and accept. The recording keeps playing under the song. The chat's `lilysharp_writePart` tool can now write a new part's words with its notes, place a part first (a voice above the band), and add the `singer` line that sings it.
- `[editor]` **Installing the Lily# Sound Font extension installs Lily# Studio with it.** The sound font plays only through Lily#, and it could be installed alone, doing nothing.
- `[editor]` **One Lily# entry in File > New File…: *Lily# Score (.lys)…*.** It asks where the piece starts: **Start fresh** — *Blank* (chosen already, so Enter alone opens the template; its ⚙ edits the template) or *Compose with AI…* (Copilot's chat) — or **From music you have** — a recording (MP3, WAV, …), a scan (PDF, image), or MusicXML, MIDI or ABC. It replaces the three entries *Lily# Score (.lys)*, *Lily# Score, Composed with Copilot…* and *Lily# Score from File…*. In the palette, *Compose with Copilot…* is now **Compose with AI…**, as Lily#'s other AI commands are named; it still composes in Copilot's chat, with the model picked there.
- `[editor]` **Arrange an Accompaniment… writes a score's own band from its chords.** Right-click a `.lys` — one read from a recording, say — and name the instruments and the style, or leave it to a band (piano, bass, drums). Copilot's chat writes the parts into the same file, keeping the parts it has, and shows them beside the score to play and accept. Accepted, the recording under the score goes **silent**: its bars still time the score and the voices, but it is not heard, nor in the exports and stems. The mixer's Recording button says *(silent)* and turns it on again.
- `[editor]` **From a song to a dance: the steps, and the next one said.** **Lily#: From a Song to a Dance (Steps)** opens a walkthrough of four steps — write a song, have a voice sing it, put a dance on it with Shosa's *Add a Dance…*, and export the dance as a video — each with its buttons. When you accept a chat's change that gives a score its first `singer` line, Lily# says that the next step is a dance.
- `[recording]` **Convert Recording to Lily# (.lys)… can fetch the song's words.** With Orecchiante 0.18.0 or later, a recording with no words beside it first asks whether to fetch them from LRCLIB (lrclib.net); only the song's title, artist and length are sent, and only when you choose to. The words found are named, with **Choose Another…** for a cover or a live take; when nothing is found, the songs LRCLIB has are listed to choose from, and **Search with Other Words…** looks again. You can also choose a file of your own, or convert without words. The chart then has the words under the sung line (Japanese and English words for now).
- `[scan]` **A score read from a scan is checked against it when you save, by default** (`lilysharp.scans.verifyOnSave` is on). Only a save you make checks, not an auto save.
- `[preview]` **Following the music turns the page**, and no longer shakes the view up and down: a line that fits the view is followed by the whole line, not note by note. A phrase used in many bars lights the copy in the bar that plays.
- `[preview]` **An edit is heard while it plays.** Change the score during playback and it plays on from where it is with the change — the whole score, A to B, or round and round with Repeat (which waited for its next round). Rewriting a `midiInstrument` (or an instrument) does not even restart: the ringing notes ring on and the part takes its new sound at once. An edit that changes nothing heard, a comment, leaves the playback alone.
- `[preview]` **Reset All** in the mixer, where *Faders 100%* was, puts the whole panel back as it starts: the tempo at 100%, no Metronome or Count-in, the parts as scored, no solo, every fader at 100%, the recording off, its parts on and its octave as recorded — and the mixer button no longer looks pressed.
- `[preview]` **The transport buttons are drawn as icons.** Rewind, Play, Stop and the first and last page stand as tall as Pause and Repeat, centred in the header, rather than as smaller text glyphs below the middle; the mixer button's three faders stand further apart, so they stay apart at a small size.
- `[cli]` **`lysc timeline`'s `sung` says where a word goes on** (Shosa's request 8). A syllable with a hyphen after it in the words (`Lit- tle`, `sun -- shine`) has a fourth element `true` — `[58, 0.5, "Lit", true]` — so a reader can put the word back together; its text still has no hyphen. A new element: the `protocol` stays 1.
- `[editor]` **Find More Sound Fonts…** at the foot of *Lily#: Choose Sound Font…* opens a guide on the Lily# site: free fonts to download, from near the default to clearly different (GeneralUser GS, Timbres of Heaven…), with their sizes and licences, and how to set one up.
- `[preview]` **A sound font set while a preview is open is the one it plays, and the score and its voices stay.** Setting `lilysharp.playback.soundFont` (MuseScore 4's *MS Basic.sf3*, say) left an open preview on "Loading preview…", or silent, and its sung voices gone until the preview was closed: the page, reloaded for the new font, was not drawn again, was sent no voices, and loaded the font it had before instead, which it was no longer allowed to read.
- `[preview]` **Play works again when the preview's audio stops answering.** A preview whose audio stayed asleep played nothing while the notes lit, and only reopening the preview cured it; Play now starts the audio afresh, and says so while it is blocked.
- `[editor]` **`key none`, `time none` and `key custom` are coloured as keywords**, as `key c major` is.
- `[engraving]` **Grace notes of two voices a second apart share their column.** When one voice's grace note is moved aside to clear the other's (a second between them), both now stand in one column as in LilyPond, the moved one beside it; each voice used to hang its grace notes off its own main note, so they could stand more than a staff space apart, and the main note after a moved grace note could sit on top of it.
- `[engraving]` **Grace notes in two voices of one staff that start at different times are spaced as in LilyPond.** When one voice's grace notes run on past a grace note of the other voice (two sixteenths beside an eighth), the other voice's grace note no longer widens the space between them; the beat no longer stands about a quarter of a staff space too far right.
- `[engraving]` **Grace notes that start after another staff's (or voice's) grace notes are flagged, not beamed.** When grace notes before one beat start later than the grace notes in another staff or voice — two sixteenths under two eighths — LilyPond draws them with flags, and so does Lily# now, with the room the flags need; a gap between grace notes of different staves that no staff's notes span takes LilyPond's plain grace spacing, and a group that opens on an invisible grace note (`s16`) no longer pulls the whole beat in.
- `[engraving]` **Grace notes at the same moment in several staves line up.** When two staves (a piano's hands, a staff and its tablature) both have grace notes before the same beat, grace notes that fall at the same point now stand in one column across the staves, spaced from both staves together, as in LilyPond; each staff used to hang its own grace notes off its own main note, so they could stand a little apart, and an eighth grace over two sixteenths stood at neither of them.
- `[engraving]` **Grace notes in one staff of several are spaced as in LilyPond.** When only one staff (or one voice) has grace notes before a beat, the space before them follows that staff alone; the notes of the other staves no longer widen or narrow it (by up to about a fifth of a staff space).
- `[engraving]` **Pedal words and grace notes.** A "Ped." or "*" written on a grace note stands under that grace note, as in LilyPond, not under the note after it; a pedal change on a grace note is one "*Ped.". A grace note between two pedal words now starts a new line of words, so the second word no longer drops to the first one's height.
- `[engraving]` **Re-pressing the una corda prints nothing.** When a note releases and re-engages the soft pedal (`@treCorde@unaCorda`), nothing is printed under it, as in LilyPond; Lily# printed "tre corde" and "una corda" there, over the "una corda" before them, and pushed a sustain "Ped." on the same note further down.
- `[engraving]` **Lyric hyphens and extender lines have rounded corners.** Each hyphen dash and each extender line is drawn as a small box with rounded corners, as LilyPond draws them; they were lines cut square at the ends. Their place, length and thickness are unchanged. In `lysc boxes` they are now `rect`s, the name of the shape they are.
- `[engraving]` **Text spanner, ottava, glissando and volta lines end round, and a dashed line begins and ends with a dash.** "rit.", "poco …", palm mute, let ring, 8va / 8vb lines, glissandos and volta brackets are drawn with round ends as LilyPond draws them, and a dashed line's dashes are spaced to fit its length, so it no longer ends in a gap or a cut dash. An 8va line's dashes are about one staff space apart, as in LilyPond (they were twice that). A volta's hooks keep their length.
- `[engraving]` **Tuplet brackets have round line ends.** Like the pedal brackets, the hooks and the line either side of the number end in round caps, as LilyPond draws them; each hook used to stop a little short of LilyPond's.
- `[engraving]` **Pedal brackets have round line ends.** The bracket's line, hooks and change notches end in round caps half a line wide, as LilyPond draws them; they were cut square at their points, so each hook stopped a little short. `lysc boxes` now gives a round-ended line's box as LilyPond does (the ends' box widened by half the line), which a slanted line overshot.
- `[engraving]` **The space between words keeps its place when text is stacked.** A space in a text mark ("Sost. Ped.", "una corda", a tempo or text script with several words) was treated as empty, so a stem or another mark could slip into the gap below or above the words' line; now it holds the line, as LilyPond does.
- `[engraving]` **A pedal word or bracket no longer drops for the next note's ledger line.** The room under a note's column ran up to the next note and so took in the ledger line hanging left of a low next note; a "*Ped." (or a bracket end) above it was pushed down. Ledger lines belong to the staff, not to a note, and LilyPond does not read them there.
- `[engraving]` **`pedal text` words line up as LilyPond sets them.** A "*" on the note right after its "Ped." now stands on the same line as that "Ped." (they were solved one by one, so either could sit lower), and a pedal change prints "*Ped." as one word centred on its note, on the same line as the words around it — the "Ped." used to stay centred with the "*" set apart to its left, and could drop a whole line below the previous "Ped.". The same holds for the sostenuto's "*Sost. Ped.".
- `[engraving]` **The line of a `pedal mixed` sustain starts closer to its "Ped.".** It began a sixth of a staff space further right than LilyPond's — the gap was still measured for the wider serif "Ped." used before the pedal glyphs; it now starts a staff space after the glyphs, as LilyPond draws it.
- `[playback]` **A-B repeat plays the bars you flagged after a section's last bar with no `|`.** When a part's last bar in a section ended without a closing `|` (`… | a, d`), the sound lost the bar line there, so every later bar was numbered one lower: A-B on bar 57 played bar 58, and the metronome and a recording lined up bar by bar were a bar off from there. The bar line now stands, as the page draws it.
- `[engraving]` **A staccatissimo inside the staff sits in a space.** Like a staccato, the wedge is now moved off the staff lines into the nearest space, as LilyPond does; it used to be pushed above (or below) the staff instead, up to a staff space too far out on short stems and grace notes.
- `[engraving]` **The space around a cue no longer bends to the stems.** The gap into and out of a `cue { }` took the small correction for stems pointing different ways, as if the cue and the notes around it were one voice, which left the note after a beamed cue up to a quarter of a staff space off; now those two gaps are spaced as LilyPond spaces a cue voice's edges.
- `[engraving]` **Cue notes get a beam of their own.** Eighths written just before or after a `cue { }` were beamed together with the cue's eighths into one full-size beam; now the plain notes and the cue notes are beamed separately, as LilyPond beams a cue voice.

- `[engraving]` **A short octave line continued onto a new system stays off the clef.** A continued line repeats its sign in parentheses, "(8va)"; when the piece on the new system is too short for that, it now prints the plain "8va" just after the clef, as LilyPond does — the wider "(8va)" was pushed left over the clef and the whole line stood a staff space higher. The space between staves is now kept for a continued line as it is drawn.

- `[engraving]` **An octave line ends where LilyPond ends it.** A `@!8va` (or 8vb, 15ma…) written on a bar of whole-bar rest (`R1`, `R1*2`) now hooks just after the last note before the rest, as LilyPond does — it ran into the rest's bar, and over `R1*2` rose above the bar count; a rest alone on the next line gets no piece. A line broken across systems runs to the end of the first one (it stopped short of the last bar line) and starts the next one just after the clef (it began over the clef). The stems of grace and cue notes begin at their own small heads' point, as the plain notes' now do.

- `[engraving]` **A stem begins where LilyPond begins it, inside the head.** A plain head's stem started 0.15 of a staff space from the head's centre (a black head) or at the centre itself (a half head); it now starts at the font's own point, 0.1862 and 0.259, as LilyPond's does — so every beamed stem is the length LilyPond draws, no longer 0.03 longer. A SMuFL font's heads use its own stem anchors.

- `[engraving]` **A trill line stopping just before a repeat sign in the middle of a line reaches the sign.** It ended 0.19 of a staff space short of the `.|:` (the plain bar line that is not drawn there), and so sometimes drew one wave fewer than LilyPond.

- `[engraving]` **The staves make room for a dynamic where its hairpin's line puts it.** A dynamic on a running hairpin is drawn on the hairpin's line, but its room was kept where it would stand alone, so a `pp` that a beam had pushed down could run into the staff below.
- `[engraving]` **A multi-bar rest ends where a rit. starts and where it stops.** In a part sheet, `R1*3` ran through another part's rit., and the rit. was pushed onto the bar after the rest; the rest is now split there, as LilyPond does.
- `[engraving]` **A verse number stands where its verse begins, in the middle of a line too.** When one section's verse 1 began on the line where the previous section's verse ran on, "1." and "2." stood at the line's start under the earlier words.
- `[engraving]` **Tablature: a slide runs between its fret digits, on their strings**, not at the notation staff's heights. On a numbers-only tab, a `@pluck` letter and a `@vibrato` wave stand by the digits (inside a voice span they stood up under the notation staff), and a fretted `@vibrato` wave no longer keeps room for a "tr" it does not draw (it stood a space off its notes).
- `[lang]` **A chord shape in a phrase is checked against the tunings of the parts that play it.** A phrase only a standard guitar plays was warned (LYS1039) against another part's drop D.
- `[lang]` **An empty bar under `time none` is as long as the other parts' bar.** It was weighed as a bar of the last meter, and the parts were warned that their bars differ.
- `[export]` **MusicXML writes a pedal change where the sustain is taken again.** An `@sustain` while the pedal was down was written as a second start with no stop.

- `[review]` **`lysc review` reads a big band, a blues and a modulation better.** Parts that strike with a higher part — a section's second alto, the trombones under their lead — play the harmony and are no longer each called "the melody" or held to a melody's rhythm (their wrong notes are still told). In a piece that swings, the blues scale's fourth (B♭ over F7 in F) is no wrong note. A piece whose written key changes is "Heard in" stretch by stretch: "D major → E major" where the notes of both keys summed were "A major". A section in `key none` is heard in no key, and a piece that begins or ends in one is no longer told it ends off its tonic.

- `[singing]` **A singer sings the jazz bends and a glissando** (a trial, Cantoria's request 2; DiffSinger voices only — NEUTRINO and VOICEVOX sing flat). `@scoop` rises two semitones into the note and `@plop` falls into it; `@fall` drops four semitones at its end and `@doit` rises as far; `@glissando` or `@slide` goes on to the next sung note's pitch over the note's second half. An instrument still plays the note plain.

- `[lang]` **Phonemes on a syllable, for a word a voice reads wrong** (Cantoria's request 1). Write the voice's own symbols last on the syllable, separated by dots: `병[/pp.y.eo.NG/]` prints 병, and a DiffSinger voice sings pp y eo NG — the doubled consonant of 발병 its rules miss, an English stress, a Chinese word its tables do not know. After a reading too: `漢[かん][/k.a.N/]` (NEUTRINO and VOICEVOX read かん). The symbols are the voice's own; a singer that lacks one says which. The page and the exported files print the word.

- `[engraving]` **A bar that opens with a note moved to the other staff is spaced as LilyPond spaces it.** When the first note of a bar is moved up (or down) with `@cross`, that voice no longer has a say in the room before the bar line — the other voices' distance stands alone, as in LilyPond — and a staff whose notes in the bar are all moved away counts as silent there. A grand staff with such a bar opens it up to 0.3 of a staff space differently.

- `[engraving]` **A repeat sign in the middle of a line stands where a plain bar line would.** The plain bar line ending the bar before a `|:` was never drawn — the boundary is the one `.|:` — but its room (0.19 of a staff space) was still kept, so the `.|:` and the bar after it stood that much too far right. They now stand where LilyPond puts them; a line ending just before a `|:` keeps its closing bar line as before.

- `[engraving]` **A line that opens with a repeat sign opens a little closer beside a silent staff, too.** The narrower bar beside a staff with no note and no rest in it now holds at the start of a line as well, where a `|:` opens the line and a down stem follows it: 0.095 with one silent staff of two, as in LilyPond.

- **Fixed: the chat's check of a new piece sent back three things that were not mistakes** (`[editor]`). A tune's note outside the key that an "oom-pah" accompaniment's chord has a beat later, over the bass struck on the beat, is the chord's, not a slip. A piece asked for as short ("a short …", 「短い…」) is no longer told to be longer. A band's guitar, beside a bass, is no longer told to drop its staff of written-out chords for the chords row.

- **Fixed: the chat's review called a Picardy third and a last chorus lifted a step "ends in another key"** (`[editor]`). A minor piece closing in its own major, and a last section a half or whole step up in the same mode, are closes, not a mistake; a piece ending a fifth away is still told. The review now speaks to the reader it is asked for (`audience: advanced` was still told "you may be a beginner"), and its "as played" length says a section played again is counted again rather than "repeats counted".

- **Fixed: the chat could not write some bars of a section with a two-voice passage** (`[editor]`). Any `bars` of such a section was refused as "a group with bar lines inside it"; a `voice { } { }` passage is now as many bars as its first voice, the bars around it can be written, and the passage itself taken whole.

- **rit., rall., accel. and the fermata are played** (`[playback]`). They were drawn only, and a fermata rang its own note while the other parts went on. `@rit` … `@!rit` (and `@rall`) now slows the tempo over the line to 70% of the one it began at, `@accel` speeds it to 130%, and the tempo comes back after the line — a `tempo` written there stands. A fermata holds the time half again for every part, its note as written. The MIDI, the preview and the WAV all hear it.

- **A chords row can be printed and not sounded: `chords harmony silent`** (`[language]` `[playback]`). In a band score the row sounded beside the keyboard that plays the same chords, and nothing could silence it. `silent` at the end of a score's chords row prints it and sounds nothing; its MusicXML harmonies are written as ever.

- **Fixed: a piece composed in the chat could open with a part in a key of eight flats, and the chat's next changes missed** (`[editor]`). Opening a concert-pitch piece as its players read it, a clarinet in A over D♭ major was given `key fes major`; it now reads E major, its notes spelled in it, as the page prints such a part. And the chat is told that its parts were respelled, so it copies the text of its next changes from the score as it reads it, not from its own draft.

- **Fixed: the chat's chord reading named a chord struck before the bar by the bar it was struck in** (`[editor]`). `<g b d'>2. <cis' e' a'>4~ | <cis' e' a'>1` listed the A chord as "G" for the chat to replace; a chord is now the chord of the bar it sounds through.

- **A player can change instrument: `instrument piccolo` in the music** (`[language]` `[playback]` `[engraving]` `[export]`). It was an error, and a flute player who took the piccolo needed a second part and staff. To the end of the section — as a `key` or a `clef` written in the music holds — the part sounds the preset (its MIDI program and its transposition) and is checked against its range, and the page prints "Piccolo" over the next note. Named as a part is, `instrument piccolo "Piccolo" "Picc."`, it heads the later systems "Picc."; a part that writes a short name and a change that writes none leaves them unnamed, with a warning (LYS1078). In the ordinary book the notes, the clef and the key are printed as written; where a page moves a part away from its letters it follows the instrument, key and all — a part typed at concert pitch is printed for the instrument that plays it, and a concert score prints the new instrument as it sounds. The preview and a written .mid change the program there; MusicXML writes an `<instrument-change>` with its program, the new `<transpose>` and key; the LilyPond export writes the name.

- **Music of some passes only: `pass 2 { … }`** (`[language]` `[playback]` `[engraving]` `[export]`). "2nd time only" was a text alone, and the notes sounded every time through the repeat. `|: c'4 d' pass 2 { e' f' } :|` now plays the e' f' the second time only — a rest of their length the first time — and prints "2nd time only" over the e'. A pass is the time through the repeat around the region, as a `verse N` counts it; `pass 1 3 { … }` names two ("1st & 3rd time"), `pass 2 bare { … }` prints no text. MusicXML writes the text and `time-only` on the notes; the LilyPond export writes the text. `pass 0` or a pass named twice (LYS1075) and a region inside another (LYS1076) are errors; a region the music never plays — `pass 2` with no repeat around it — is a warning (LYS1077). `pass` is a word only before a number: a phrase named `pass` is still called by its name.

- **Fixed: an ending right after a `voice { } { }` span was refused** (`[check]`). `voice { e''4 f'' g'' a'' | } { c''2 c'' | } [1. …` said "The ending '[1.' opens inside a bar", though every voice of the span closed its bar; a `|` had to be added after the span. The span's bar line is now the ending's.

- **Fixed: a section that opens with `time none` shifted every bar after it in the LilyPond export** (`[export]`). Each bar of the cadenza went out with `\partial`, and LilyPond carried the displaced position on: "mid-measure time signature without \partial", "bar check failed", and every later bar a beat off. A section header's `time none` is now written as a cadenza with no `\partial`, as one written in the music already was.

- **Fixed: the chords of a section the form does not play were crammed into the first bars** (`[engraving]`). With `form { A B }` and a section C written for later, C's chord symbols were printed over A's first bars beside A's own; an excerpt score (`score practice { form practice … }`) printed every other section's chords over its own. A section the form leaves out now prints no chords. The MIDI, MusicXML and LilyPond export were right.

- **Fixed: an 8va or 15ma in a passage under `time none` ended after its first beat** (`[engraving]`). In a cadenza, `a'''8@15ma bes''' cis'''' d'''' a''''4 a''''4@!15ma` drew the bracket over the first two notes and the rest at their sounding pitch, on seven ledger lines. The marks of an unmetered passage now stand where their notes do, and the octavation covers the run up to the note its end is written on, as in metered music.

- **Fixed: an `afterGrace` run was not drawn after a note with a mark in parentheses** (`[engraving]`). `g''2@trill(flat) afterGrace { fis''16 g'' } a''2` — a trill with its accidental and its termination — drew the trill and no termination; `@text("…")` or any other `@name(…)` on the main note did the same. The MIDI and the MusicXML had the run. It is drawn now.

- **Fixed: a fermata within the piece rang over the next bar** (`[playback]`). The held note sounded half again its length while the music after it went on at once, so the chord rang over the next harmony and a repeated pitch was struck again while still sounding. A fermata's note now rings until the next note of any part begins; one that nothing follows still rings half again its length.

- **Fixed: a transposed part could print in a key of eight flats** (`[engraving]` `[export]`). A clarinet in A over a piece in D♭ major read F♭ major — eight flats, a double flat in the signature. A transposed part whose key would have eight or more sharps or flats now takes the same sound spelled the other way — E major — with its notes spelled in it, on the page and in the MusicXML; where the music goes back to a key the instrument reads well, so does the spelling. Seven (C♯ or C♭ major) is left as it is. The LilyPond export keeps LilyPond's own `\transpose`.

- **Fixed: a part in another key had no key signature in a written .mid** (`[export]`). A .mid stated the piece's key alone, so a program reading `part a { key d major }` in a file in C spelled the part in C, and a part that stays in C while another part's music changes to G was read in G. A part whose key is not the piece's now states its own on its track, through repeats as played; a transposing part that sounds in the piece's key (a clarinet written in D) states none. `lysc import` of a .mid takes the piece's key from the first track that states one, so a part's own no longer replaces it.

- **Fixed: a script written before a full-bar rest sounded on the next bar's first note** (`[playback]`). In `c''1 | <>@accent R1 | d''1 |` the page draws the accent over the rest and the MusicXML export writes it on the rest, but the MIDI accented the d''. A full-bar rest now takes the empty chord's scripts as a rest `r` does, and sounds none of them.

- **A tuplet bracket reaches a note moved with `@cross` on the staff it stands on** (`[engraving]`). In `rh { tuplet 3/2 { c''4@cross c'' c'' } }` the bracket ran through the moved head, read as if it had stayed on the treble; it now goes under that note's stem, into the left hand's staff, flat, as LilyPond draws it. A rest moved with `@cross` still leaves the bracket on its own staff.

- **Fixed: with `paper { raggedRight }` the lines were balanced instead of filled** (`[engraving]`). Seven bars of which five fit on a line were set 3+4; the last line of a ragged-right score now costs nothing, so the lines before it are filled as far as they go — 5+2, as LilyPond sets them.

- **Fixed: a rest moved with `@cross` inside a beam across the staves always went under the beam** (`[engraving]`). In `lh { c8[ r8@cross g'8@cross c8] }` the rest stood at −6.5 spaces on the treble whatever the treble held. LilyPond lets the beam push it first and the treble's notes after: under `e''2` it stands above the staff at +4.0, under `a'2` at +2.5, and only under an empty treble at −6.5. Lily# now does the same.

- **Fixed: a rest left behind by a grace run moved with `@cross` took no room** (`[engraving]`). In `grace { r16 e'16@cross }` the rest stays on its own staff, but nothing there knew it: an `@text(…).up` over it was printed through it. It now clears the rest as over any grace rest.

- **A tuplet bracket stays on its own staff when one of its notes is a rest moved with `@cross`** (`[engraving]`). `tuplet 3/2 { c'8 r8@cross c'8 }` in the left hand brackets the left hand's notes where it would without the rest; the moved rest used to push the bracket down by its height on the other staff. LilyPond carries the bracket over to the moved rest, through the other staff's notes; Lily# deliberately does not, and the LilyPond export keeps LilyPond's picture.

- **Fixed: a slur over a grace run moved with `@cross` bowed too deep** (`[engraving]`). In `lh { c4( grace { e'16@cross } c4) }` the slur under the bass was pulled half a space lower by the grace note standing on the treble; it now bows as LilyPond's does, as if the run were not under it.

- **Fixed: a rest moved with `@cross` inside a bracketed beam was pushed by the beam as if it had stayed** (`[engraving]`). In `lh { c'8[ r8@cross c'8 c'8] c2 }` the beam under the bass lifted the rest on the treble to +2.0 spaces; LilyPond leaves it at −1.0, where the treble's notes put it.

- **Fixed: a dynamic or an `@text` on a note or rest moved with `@cross` hung off its old staff** (`[engraving]`). `lh { c4 g4@cross@p c2 }` printed the p under the bass, where the g used to be; LilyPond hangs it under the treble, by the g. A dynamic that a running hairpin carries stays with its hairpin.

- **Fixed: a script on a rest centred as if on a note head, and could run into a rest another voice pushed aside** (`[engraving]`). A fermata on a quarter rest stood 0.175 spaces right of the rest's middle; it now centres on the rest, as in LilyPond. Under a rest moved down by the other voice's notes, `r4@fermata.down` printed across the rest at −3.22 spaces where LilyPond puts it clear at −3.74, and an accent under an eighth rest likewise.

- **A rest that writes `@cross` moves to the other staff** (`[engraving]`). `lh { c4 r4@cross c2 }` draws the rest on the treble, as a note with `@cross` moves, and as the LilyPond export and the MusicXML export already did; the page used to leave it on the bass in silence. It sits where that staff's notes leave it room, as LilyPond places it, and the staves make room for it. In a grace run that moves to the other staff (every note with `@cross`), a rest moves with it when it writes `@cross` too.

- **Fixed: a rest beside a chord held from an earlier beat moved too far** (`[engraving]`). LilyPond moves a rest off such a chord by one head only, the one at the stem's root; Lily# cleared every head of the chord. When the chord's stem pointed the rest's way, the rest went past heads LilyPond lets it sit beside: in `voice { e''2 r4 e''4 } { c'1 } { <g' d''>2. r4 }` the rest stood at 4.0 spaces where LilyPond puts it at 2.0. The same for a grace rest after a chord stemmed up, and a rest beside a chord `@cross` moved onto its staff.

- **Fixed: a rest of one voice could stand half a space too close to the other voice's note** (`[engraving]`). Moving a rest off the notes of another voice took a note head as half a space tall each way, where the drawn head reaches 0.545; when the clearance came out exactly on a half space, the rest stopped one step short. A rest over `c'''` stood at 6.5 spaces where LilyPond puts it at 7.0, and a rest over `a'` stayed on its line where LilyPond lifts it a space. An 8va bracket or a trill over such a rest rises with it.

- **Fixed: a grace's dynamic, and a script on one note of a chord, now sound** (`[playback]`, `[export]`). `grace { e''16@f }` was drawn and not played: the notes after it stayed at the level before. A script written on one note of a chord (`<e''@accent g''>4`), drawn over the chord as the chord's own, now sounds on the chord (each kind once), and the MusicXML writes it on that note, as it already did for a grace chord.

- **Fixed: the preview could keep what an edit had changed** (`[editor]`). Deleting a `~` before a bar line could leave the next bar's natural on the preview (and typing one, leave it off); after an edit that changed the length of the text above it, a click on a bar a part has not written yet typed into the old place; and a note typed among a section's phrase references could come out in the octave of the bars recorded before it. Each was the preview reusing the previous keystroke's work where it no longer applied; a fresh render was always right.

- **Typing previews as quickly as changing a note** (`[editor]`). A space typed or deleted, a `~`, an accidental, a dynamic or a script typed, a note added or removed, or a bar rewritten to text of another length made the preview read the whole rest of the score again on that keystroke; it now picks up from the part the edit did not touch, as it already did when a note's letter changed.

- **Join Bars in Pairs** (`[editor]`, Orecchiante's request 21). A chart a transcription read at half the bar's length is mended in one step: select its bars and the lightbulb joins them two by two, each becoming half of the joined bar, the chords keeping their place in time (`C | D |` → `C D`, `C . F . | G |` → `C F G .`); a pair whose second bar opens on the chord the first ends on holds it (`C | C |` → `C`, `A | A E/G# |` → `A . . E/G#`, Orecchiante's request 22). The tempo is halved where everything it reaches is joined. The file beside the chart, `<name>.orecchiante.json`, has the same bars joined in the same edit, so the recording still plays with the chart bar for bar; a chart and a file that did not line up before are asked about. Refused with the reason where the bars cannot be joined faithfully.

- **`lysc timeline` says what is sung, syllable by syllable** (`[cli]`, Shosa's request 6). A new field `sung` gives each voice Lily# sings — its part, its singer's name, and every syllable as `[beat, beats, text]` in the timeline's beats, as the preview and `lysc wav --singer` sing it (the singer lines, their sections, the reading of a `漢[かん]`, a melisma held to its last note) — so a dancing character can move her mouth to the song. A new field: the `protocol` stays 1.

- **Fixed: a `break` inside a tuplet that opens a bar broke the line before that bar** (`[engraving]`, `[diagnostics]`). `c''1 | tuplet 3/2 { c4 e break g } e2 |` ended the line after the first bar and said nothing. A bar cannot be split inside a tuplet, so the line now breaks at the end of the bar the `break` stands in and LYS1037 says why — as it always did in a score's first bar.

- **A chart with a line break inside a bar previews as quickly as any other** (`[editor]`). Every keystroke on such a chart collected the whole score twice — once to find the bars to split, once to split them — from the top; both now pick up from the part of the score the edit did not touch, as every other chart does.

## 0.17.1

0.17.0 reached the Marketplace for Windows (x64) alone before its release was stopped; 0.17.1 is that release for every platform, with one fix. **What is new since 0.16.0 — and the breaking changes — is under 0.17.0 below.**

- **Fixed: an export left out the recording when one of its parts was soloed with its button out** (`[export]`, owner's report 2026-11-20). A chart with the score on and the recording's vocals soloed played the vocals in the preview, but the WAV, MP3 or MP4 had the score alone: the exports took the recording only while its button was in. They now take it as Play does — on, one of its parts soloed, or its All pressed in — and the singing voice follows the recording's bars in the same cases.

## 0.17.0

**Breaking changes.** A file that compiled under 0.16.0 can stop here, each with the diagnostic that says so:

- `singer "a+b" on lead` — two voices joined by `+` in one string — is an error (**LYS4039**). Write a `singer` line for each voice.
- A lyrics track may not have the name of a part or of a named voice (`lyrics sop` beside `part sop`): it is an error (**LYS7008**), where the name used to bind the words to that staff. Give the track its own name and say who sings it — `part sop { lyrics words }`, or a score's row `lyrics words on sop`.
- A scoop, plop, fall, doit or bend on a rest is an error (**LYS4079**), and nothing is drawn.
- The recording reader is Orecchiante (`yotsuda.orecchiante` 0.11.0 or newer); the file beside a chart is `<stem>.orecchiante.json`, and `.dettato.json` is no longer read.

And one that sounds different: a recording beside a chart is no longer stretched to the score's written tempo — the score's notes follow the recording bar by bar.

- **LYS4042 says how to give a singer line its words** (`[diagnostics]`). `singer on melody`, where the part names no lyrics and every lyrics of the file has a name, sang nothing and said only "This file has no unnamed lyrics to sing." — a chart that joined its words to the part by a score's row alone (`lyrics words on melody`) had no way out said. It now goes on: name the words on the part, `part melody { lyrics words }`, or on the line, `singer on melody sings words`, with the file's lyrics listed where there are several; a file with no lyrics at all is told so.

- **A score's sound one stem at a time, for another extension to mix** (`[editor]`, `[playback]`, docs/stems-api-design.md; owner's decisions 2026-11-20). Shosa refers to the `.lys` as it dances and puts a mixer in its preview: the extension's exports carry `renderStems` (each part of the score through the preview's sound font as a float WAV kept by its notes, each sung voice, the recording beside the chart and its parts as their own files, each with the second it starts on, on the recording's seconds when its bars are placed), `onDidChangeStems` and `writeAudio`, which writes the mix Shosa makes. The stems come in the order the score stacks its rows (Shosa's request 5: `lilysharp/playback` and the export's playbacks carry `Rows`, the names the score's rows show top to bottom), each voice right after its part; the API's `writeAudio` writes the mix as an MP3 (with its LAME tag) or a WAV. The mix is made in Shosa's page, not here: the extension host has no MP3 or FLAC decoder, and Media Foundation decoded a song's MP3 16.5 ms early where ffmpeg and Chromium agree to the sample.

- **The recording beside a chart is on its own seconds, and the singing voice follows it** (`[playback]`, `[export]`, `[editor]`, Shosa's requests 3 and 4). With the recording sounding with the score, the recording plays at the practice tempo alone — it was stretched by the score's written tempo over its own (`warpFit`, 0.07 % in one song: an export 0.2 s long over five minutes, a dance on the recording's seconds 245 ms off by the end; owner's decision 2026-11-20). The voice is sung on the recording's seconds bar by bar, in the preview and the exports, as the score's notes are; it was sung at the written tempo (1.49 s off by bar 39). The export's MP3 carries a LAME tag with the encoder's delay — every MP3 export began 1105 samples (25.1 ms) late — and the recording untouched skips the export's limiter, whose look-ahead held it 6 ms back: an export at 100 % with no count-in is now sample for sample on the recording's seconds (measured with ffmpeg and Chromium, docs/recording-design.md §7).

- **A stem tremolo is played stroke by stroke, and `@portato` on it is the arc over one dot a stroke** (`[playback]`, `[engraving]`, `[export]`, Calamo's request 33). `<fis b dis' fis'>2.:8` sounded one held chord, as LilyPond's MIDI does; every `:8` / `:16` / `:32` now strikes the note once a stroke (six eighths here, `c2:16` eight sixteenths), each shaped by the note's marks — a struck member sounds once, a tie goes on from the last stroke. `<fis b dis' fis'>2.:8@portato` drew one portato sign under the chord; it is now the old prints' arc with one dot a stroke under it, over the stem's tip whatever the stem (`.down` puts it under the note), and each stroke is played portato (Kücken Op.47-3 bars 73, 78-79). MusicXML writes `<detached-legato/>` as before; the `.ly` draws the arc and the dots as a markup. The `.ly` also writes a chord's stem tremolo, which it dropped (`<fis' b'>2.:8` came out `<fis' b'>2.`).

- **The Bar fixes panel shows the compiler's errors and warnings** (`[editor]`). Each row beside the scan says the errors (red, ✖) and warnings (⚠) on the bar its Draft holds — the person's edit, the AI's bar, or the bar as it stands, as the Problems panel has them. `<e, e@stuck>64` was checked and drawn with the `@stuck` silently ignored, and an edit's error stood in the row's plain text ("Your edit: …"), easy to miss; the row now says LYS1008 in the warning colour and an error in red. Warnings fail no gate.

- **An arpeggio leaves out an `@struck` member** (`[engraving]`, `[export]`, Calamo's request 32). `<gis cis' gis'@struck>2.@arpeggio` ran the wavy line up beside the small head too, as LilyPond's plain `\arpeggio` does, and MusicXML put `<arpeggiate>` on it. The struck note is struck with the chord and let go, outside the roll, so the line (or `@arpeggio(bracket)`, and its ends in MusicXML) now covers the held members only, as old prints draw it (Kücken Op.47-3 bar 70). The `.ly` sets `Arpeggio.positions` from the full-size heads. A chord with no struck member is unchanged.

- **`lysc timeline` and `lysc notes`: a song as it is played, as JSON** (`[export]`, Shosa's request). `timeline` gives the tempo, the time, the sections and how long each is as it is played (an upbeat said apart), with every change of tempo and time on a beat; `notes` gives every note sounded as `[beat, beats, pitch, velocity, timbre, program, channel]`. For a program that keeps time with a song: a song that cannot be read is an `error` in the JSON, and `lysc --version --json` says the version of the shape (`protocol` 1). `--order "A B A"` plays the sections in that order instead of the score's form and `--tempo N` starts at N beats a minute, keeping the song's proportions; `lysc midi` and `lysc wav` take both. The extension gives other extensions the lysc it bundles (`exports.lyscPath`).

- **Dettato is now Orecchiante** (`[editor]`). The recording reader's new name: extension `yotsuda.orecchiante` (0.11.0 or newer), the file beside a chart `<stem>.orecchiante.json` (format key `"orecchiante"`), a converted chart `song (Orecchiante).lys`. `.dettato.json` is no longer read.

- **A hairpin nothing ends is a warning** (`[language]`, LYS4018 at warning strength). `c'4@p d'@cresc e' f' | g'1 |` — no level, hairpin or `@!cresc` after it in its staff — is still drawn to the next bar line, and now says so with where to write its end. LilyPond warns "unterminated crescendo" and draws nothing.

- **A `@!rit` on a combined staff's rest under the other part's long note stops on its beat** (`[engraving]`), as a hairpin's stop there has since 2026-11-19; it ran to the bar's end.

- **A chord row's Roman degrees are read in the file's key** (`[engraving]`). `chords prog as roman` beside a part whose header says `key d major` read C G7 Am F as "VII IV7 Vm III" under `key c major`; a row is one track and reads the file's key and the sections' changes wherever it stands ("I V7 VIm IV").

- **A combined staff keeps the parts apart where their hairpins differ, and part one's dynamics stand above** (`[engraving]`, owner's decision "match LilyPond"). `combinedStaff { fl1 fl2 }` with `d'@cresc` in one part and `d'@decresc` in the other on the same notes stayed "a2" and drew only the first part's wedge. As in LilyPond's `\partCombine`, a hairpin is now a spanner the parts must share to be merged: where one part's is open and the other's is not, or they differ, the parts are two voices (and a solo does not begin while the soloist's hairpin runs). Where the parts are apart, part one's levels and hairpins stand above the staff and part two's below, where both used to stand below, one under the other.

- **`q` repeats an `@struck` member as struck** (`[engraving]`, `[playback]`, `[export]`). `<c' e' g'@struck>2 q2` drew the q's g' as a full head, left it out of the MIDI and wrote it a held note in MusicXML; a `q` or a bare duration after the chord now draws the small head again (as LilyPond's `q` does), strikes it again for a quarter at most, and writes it as the chord does. A beamed stem standing on the small head begins at its own attachment, as an unbeamed one does. On a tab the struck member's fret number is smaller (magstep −2 of the others, LilyPond's size) and centred where LilyPond centres it.

- **A script before a spacer goes on to the next note, and says so** (`[export]`, `[playback]`, `[language]`). `c''2 <>@accent s4 d''4` draws the accent on the d''; MIDI accented it too, but MusicXML wrote it on the spacer's invisible rest, where nobody sees it. A spacer is no note, so every output now gives the script to the next note, and a warning (LYS4085) says so where it is written. A level, words or a line at a spacer's moment (`<>@p s4`, `<>@sustain s4`) is the ordinary way to place one between notes and is left as it was.

- **The LilyPond file draws the closing fermata** (`[export]`). A piece ending `c''1 <>@fermata |` has its fermata over the closing bar line on the page; the `.ly` wrote `<>-\fermata`, which LilyPond draws nowhere at the final moment. It writes LilyPond's own spelling now, `\textEndMark \markup { \musicglyph "scripts.ufermata" }` centred on the bar line (below the staff for `@fermata.down`) — once a score, over the top staff.

- **A tie from an `@struck` member is a warning** (`[language]`, LYS4086). `<c e g@struck>2~` draws the tie from the small head too, as LilyPond does, but the member is let go: the tie does not sound and MusicXML does not tie it. Tie the held members, `<c~ e~ g@struck>`.

- **Fixed: a grace note played none of its marks** (`[playback]`). `grace { e''16@accent }` sounded at the plain velocity and `grace { e''16@staccato }` at its full grace length, though the page draws both. A grace note, chord or flam stroke now plays the accent, staccato, tenuto, marcato and the other scripts drawn on it, as a full-size note does.

- **Fixed: on a `combinedStaff` a hairpin stood on the wrong notes, or was drawn twice** (`[engraving]`). The two ends of a hairpin, a text spanner (`@rit … @!rit`), an ottava bracket and a pedal kept the place they had in their own part, which on the combined staff is another voice's note or none: part two's `@p … @cresc … @f` in a bar it plays alone ("Solo II") began under the *p* at the bar's head, a part entering mid-bar (`r2 g'4@cresc g'@f` after the other part's `c''2 r2`) began its hairpin on the other part's note, and a hairpin both parts write in a unison ("a2") was drawn twice, one under the other. They go where the combiner engraves their note now, as the levels and the articulations always did; the same mark of both parts on one merged column is one mark. A `@rit … @!rit` or an ottava whose part changes between the two voices of the staff on the way (written where the parts play apart, ended in a bar the part plays alone) is one line from its first note to its last; it used to run on to the end of that bar. A start on a rest the combiner engraves for nobody (the partner's rest under a solo) is dropped with the rest, as a level there is. An end written on such a rest (`r2 r2@!cresc` under the other part's solo) stops the hairpin or the `@rit` line on that beat, where the soloist has a note there; it used to run to the end of the bar. A part's `@!cresc` ends that part's hairpin wherever the part is engraved, before a level further on in the voice the hairpin began in. And in a unison the second part's `@!cresc` no longer ends an earlier hairpin of that part at the end of the bar, across the unison's own hairpin — the earlier one ends where the unison's begins. A part's hairpin and that part's next one meet tip to tip wherever the part is engraved by then (they overlapped by a note head where the next stood in the other voice of the staff, or was the unison's) and at one height (each rode its own voice's line, as much as a staff space apart), as LilyPond draws them. In MusicXML the second part's hairpin in a unison is written again (the page prints the unison's once, and the document had lost the second part's since the marks began to move).

- **Fixed: MusicXML and MIDI left out the scripts written on an empty chord** (`[export]`, `[playback]`). `c''2 <>@accent d''2` draws the accent on the d'' (as LilyPond does), but the MusicXML had no accent anywhere and the d'' sounded unaccented; a fermata, a staccato, a trill, a bowing mark the same. They are now the next note's in both, and in its part only — an empty chord ending a section's block gives them to that part's first note of the next section, as the page draws them. A grace or a rest that begins at the empty chord's moment takes them, as the page and LilyPond draw them: `c''2 <>@accent grace { e''16 } d''2` accents the grace, and `<>@accent r4 d''4` accents nothing. At the end of a piece `<>@fermata` is written over the closing bar line (`<barline><fermata/>`), where the page stands it, and `lysc import` reads it back as that empty chord after the last note (a fermata over a bar line within the piece is still left out). And a note's own fermata is now a child of `<notations>` as MusicXML has it, no longer inside `<articulations>`, where a reader keeping to the schema found none (Lily#'s own import reads both).

- **Fixed: on a `combinedStaff`, a hairpin ran past its part's next one where the voice changes parts mid-bar** (`[engraving]`). Where one voice carries part two's first half bar and part one's second (`fl1 { R1 | r2 c''2@decresc }`, `fl2 { e'4 f'@cresc e' f' | e'4@decresc f' r2 }`), part two's crescendo ran past its own decrescendo on the first beat to part one's on the third, the two wedges over each other. A hairpin now ends at the earliest end in its voice.

- **A hairpin's reach stays in its section** (`[playback]`). A crescendo or a decrescendo with no level written after it goes two dynamics, and what it reached stood on until a level was written — through every section after it: with no level written anywhere, `form { A B A }` of an A that opens a crescendo climbed through B and the second A on top of the first, 90 … 104 | 106 110 114 118, every play of it higher. Now the next section opens at the level last written: a hairpin is carried into the section played next only to end there (as the page draws it), and one that does not is cut where its own section's music ends. Levels written stand on into the next section as before, and the tempo is not touched.

- **On a `combinedStaff`, a unison's hairpin and part two's next one meet; an end on a rest under the other part's long note stops on its beat** (`[engraving]`). After a hairpin both parts write in a unison, part two's next hairpin, where the parts play apart, now follows the unison's tip to tip on one line — unless part one ends the unison's hairpin itself (a level, a hairpin or a stop of its own), when it runs on to that end as before. And `r2 r2@!cresc` under the other part's `c''1` ran the hairpin to the end of the bar; it now stops on the third beat, half way along the long note. In MusicXML part one's wedge in the first case stops where the page ends it.

- **Fixed: a hairpin beginning where another ended started from the old level** (`[playback]`). `e'4@p f' e'@cresc f' | c'4 d'@decresc e' f' | g'1@p` climbed 70 75 81, fell back to 70 on the decrescendo's first note and went on down to 63 on the *p*. A hairpin with no level written at its start now begins from what the one before it reached (70 75 81 86 81 75 70), two crescendos on end go two dynamics each, and a level written again in the number already standing (`@p … @decresc … @p`) is a level: the hairpin stops there and the note sounds at it. A singer follows the same rule.

- **Fixed: a drum chart drew a hairpin beside its levels, or twice** (`[engraving]`). Where both lines of a `drums { … }` chart write the level (`{ hh4@p … hh@f } { bd4@p@cresc … bd@f }`) one *p* and one *f* are printed — one drummer's — but the hairpin of the line whose levels were the dropped copies ran under them on a line of its own, from note to note, and where both lines wrote the hairpin both wedges were drawn. A drum staff's hairpin stands between the printed levels now, whichever line writes it, and the same hairpin over the same beats in two lines is one wedge. A pitched staff still engraves each voice's.

- **Fixed: a slash or a repeated value inside a tuplet lost its figures and its `@cross`** (`[engraving]`). `tuplet 3/2 { /4@figuredBass(6) / / }` drew no figure, and so did a bare value there (`c'4 tuplet 3/2 { 4@figuredBass(6) 4 4 }`); a `/4@cross` or `4@cross` in a tuplet stayed on its own staff when no other note of the book was moved. Both are read now as they are outside a tuplet — a note, a chord and a `q` in a tuplet always were. The LilyPond, MusicXML and MIDI exports were right already.

- **Fixed: a drum did not play its hairpins** (`[playback]`). `sn4@p@cresc sn sn sn@f` struck the first three hits at *p* and jumped to *f* on the fourth, where any other part's notes climb through a crescendo: no drum note — a single hit, a drum chord, their bare values, a `q` — carried the hairpin into the playback. A drum part swells and fades now as every part does, in the MIDI, the WAV and the preview, and a hairpin in one line of a `drums { … }` chart ends at the moment the other line writes its level, a tuplet's hit included.

- **Fixed: a chord repetition `q` played none of its own marks** (`[playback]`). `<c' e'>4@p q q@f q` sounded all four chords at *p* — the *f* was printed under the third and never played, for it or for anything after it — and `q@accent`, `q@staccato` and the other scripts did nothing to the sound. A `q` reads its dynamic and its scripts now exactly as the chord written out does (a bare value after a chord always did).

- **A chord member struck and let go: `@struck`** (`[language]`). `<c e g@struck>2` strikes the g with the chord and lets it go while c and e are held — the small black head old piano prints hang on a chord's stem. The page draws that member as a quarter's black head at the cue size on the chord's stem, with no dot of its own (on a second, where it stands on the stem's far side, the chord's dot stands right of the small head, as LilyPond places it); it sounds a quarter at most (or as long as the chord, where that is shorter), and in a tremolo at the first stroke only: `repeat tremolo 24 { <gis cis' gis'@struck>64 gis'64 }` strikes the gis' once, at the head, and then alternates the chord and the note. The LilyPond twin writes the picture (`\tweak font-size`, `duration-log`, `Dots.stencil`), MusicXML a sounding note of the cue size (`<type size="cue">`, never a `<cue/>`), which `lysc import` reads back as `@struck`; the chord's own marks stay on its first `<note>` when the struck member is written first. It is a chord member's mark: on a single note, on a whole chord, or on every member there is nothing held under it, and that is an error (LYS4084) that leaves the note as written. A `cue { }` is something else — another instrument's notes, silent (Calamo request 31).

- **Fixed: an ottava bracket closed at a bar line ran on to the bar line** (`[engraving]`). `c''4@8va d'' e'' f'' <>@!8va | g'1` — or an `@8vb` starting on the next bar's first note — drew the bracket's hook at the end of the bar, a staff space and more past the last note under it, while `f''@!8va` hooked just after the note. Both hook just after the last note's head now, as LilyPond draws them; so does a bracket cut at its section's end.

- **Fixed: a pedal bracket, a text spanner or an ottava ended on an empty chord at the very end of a piece was not drawn** (`[engraving]`). `fis4.@sustain b4. <>@!sustain |` as the last bar — or `repeat tremolo 12 { … }@!sustain` there, which reads the same — drew no pedal bracket at all; `c4@rit d e f <>@!rit |` drew neither the word nor its line, and an ottava ended that way collapsed onto its first note. The line is drawn to the closing bar line now, as LilyPond draws it. With music after it nothing changes (the end stands on the next bar's head).

- **A dynamic, a text and a fermata on an empty chord after the last note are printed** (`[engraving]`). `c1@decresc <>@pp |` ends the piece with its hairpin running to a printed *pp*; `… f4 <>@text("fine") |` prints the word at the bar's end; `… f4 <>@fermata |` draws the fermata over the closing bar line, centred on it — on a repeat's `:|.` too, dots and thick line together (`@fermata.down` under it). None of them was drawn before, and LilyPond prints none (it has no note there to hang them on) — here Lily# draws what was written. Any other script on that empty chord (an accent, a staccato) marks no note and is still not drawn.

- **Fixed: `<>@!8va` and `<>@!trillSpan` reached one note too far** (`[engraving]`). An ottava's or a trill's end is written on the last note it covers, and on an empty chord it covers nothing more. `f' <>@!8va | g'1` drew the g an octave down, under the bracket, and `e'2 <>@!trillSpan | g'1` ran the wavy line over the g; as a piece's last thing the trill — its *tr* and its line — was not drawn at all. Both end where the empty chord stands.

- **Fixed: in a drum chart, a hairpin beside a tuplet took the wrong end** (`[engraving]`). A dynamic or a hairpin written on the second or third hit of a tuplet in a `drums { … }` chart was timed at the tuplet's first hit. In `drums { { hh2 hh8@cresc hh hh4 } { bd2 tuplet 3/2 { bd4 bd@f bd } } }` the crescendo did not end at the f and ran to the bar line; a crescendo starting on a tuplet's later hit could end on a dynamic written before it. The chart is drawn now as the same lines written in `voice { } { }` always were.

- **Fixed: MusicXML left out everything written on a single drum note** (`[export]`). `sn4@f sn@cresc sn sn@!cresc` was exported with no dynamic and no wedge, and an accent, a fermata, a staccato or a `@text("…")` on a drum note was missing too — only a drum chord (`<sn hh>4@f`) and a rest carried theirs, so a drum part usually arrived in another program with no dynamics at all. A drum note's marks are written now as a pitched note's are, in a `voice { } { }` span, a tuplet and a `drums { … }` chart alike.

- **Fixed: a pedal mark inside a tremolo was played at every repetition** (`[playback]`). `repeat tremolo 8 { e32@sustain g }` pressed the pedal and then changed it seven times, once a repetition, and a lift written on the second note (`{ e32 g@!sustain }`) came one stroke after the tremolo began. The mark is one change now, as the page draws one sign, where its note's head stands: the first note's at the tremolo's start, the second's at its half — LilyPond's moment too. To lift when the tremolo is over, write the mark on the block's brace: `}@!sustain` (Calamo request 29).

- **`layout { tremoloBeams gapped | joined }`** (`[language]`, `[engraving]`). `joined` draws a two-note tremolo (`repeat tremolo 12 { a64 b }`) as an old print does, its beams reaching both stems; `gapped`, the beams kept off the stems, stays the default, so a file that does not write the key is drawn as before. The notes' values, the spacing, MIDI and MusicXML are the same under both. `lysc --set tremoloBeams=joined` takes it too, and `lysc ly` writes LilyPond's `\override Beam.gap = #0` (Calamo request 28).

- **Fixed: a whole-note tremolo's beams ran into the accidentals of its second chord** (`[engraving]`). In `repeat tremolo 16 { c''32 <dis'' fis''> }` the beams must end before the chord's accidentals; with two or more accidentals standing side by side they ended 1.29 too far right, since one accidental's width was taken for all of them. They end where LilyPond 2.26.0 ends them now. A note or a chord with one accidental was already right.

- **An ending mark on a block's closing brace: `repeat tremolo 12 { … }@!sustain`** (`[language]`). The pedal lifts when the tremolo is over; `tuplet 3/2 { d8 e f }@!cresc` ends the crescendo where the tuplet ends. What the mark ends, ends where the block ends — the same as an empty chord written after the block, `} <>@!sustain`, on the page, in the sound, in `lysc ly` and in MusicXML. Any block of music that closes with a brace takes it, with no space before the `@`. Only ending marks (`@!…`) are written there: `}@f` and `}@sustain` are errors that say to write `} <>@f` (it was "'@' is not something a music block can hold" for all of them). Calamo request 29.

- **A beat repeat: a figure shorter than a bar, repeated inside the bar** (`[language]`, `[engraving]`). Write the figure in braces, then one `%` a repetition: `c4 { d8 e } % %` is one bar of 4/4, the figure three times. Each `%` is as long as the figure and is drawn as the beat slash — as many slashes as the figure's notes have beams (one for eighths, two for sixteenths), the double slash with dots when its notes are of different values — and it sounds the figure again. A figure written out before the braces is ordinary music (`d8 e { d8 e } % %`). The figure and its marks count toward their bar like notes; whole bars are still repeated by `| % |`. `lysc ly` writes `\repeat percent N { … }`, MusicXML and MIDI carry the notes of every repetition. Braces with no `%` after them are an error (LYS1074); `%2` after braces is too (it counts bars). The beat repeat had been taken out with `repeat percent` on 2026-10-14; a 19th-century piano print brought it back.

- **Fixed: the space after bold or italic words in a fenced text was lost in the preview** (`[engraving]`). `**The tune is older than the words.** It is…` was set "words.It" in the editor's preview and in any browser, while the PNG and the PDF kept the space: the next words were written as an SVG text that began with the space, which a browser drops. No drawn text begins with a space now, and the next word stands where the layout put it.

- **Fixed: a reading in Chinese or Korean words was told it is not kana** (`[language]`). `长[chang]` under `lyrics words language chinese`, or `넘[너]` under `language korean`, got the warning LYS4037, "a Japanese voice sings hiragana or katakana". The warning is for Japanese words alone now; in another language a reading is what that language's voices read.

- **Fixed: a line end inside a Korean sentence of a fenced text printed no space** (`[engraving]`). Korean is written with spaces between its words, and a sentence written over two lines lost the one at the line end: `그중` and `가장` on two lines printed 그중가장, as two lines of Japanese or Chinese rightly join. A line end beside a Hangul syllable is a space now.

- **Fixed: a hairpin that ends where another voice's hairpin begins** (`[engraving]`). In `voice { c''8 c'' c''@cresc c'' c''2 } { c'2 c'2@decresc }` the upper voice writes nothing after its crescendo, so it ends where the lower voice's decrescendo begins. The two were drawn back to back around that note's centre, as one voice's `<` `>` pair is — but on two lines of different heights, and on a `condensedStaff` across the staff, one above it and one below. Each is now drawn as its own voice's hairpin: the first runs to the right edge of its voice's note there (a rest's left edge; the other voice's note where its own holds a longer one), and the second opens at its own column on the line below, as LilyPond draws the same bars with `\!` written at that moment.

- **Have Lily# sing a score: the steps are in the editor** (`[editor]`). **Lily#: Set Up a Singing Voice**, and the first button of every message that says no voice can sing, opened a page of the website. They now open a walkthrough inside VS Code: install the Cantoria extension, set up one engine (the steps for DiffSinger, NEUTRINO and VOICEVOX beside buttons that choose each one's folder), check that a voice is ready, and open a first song to play. Each step is checked off as it is done. What it links is only an address that does not move: each engine's own site by its domain, a project by its repository. The new **Lily#: Open a First Song to Sing** opens that song by itself.

- **Fixed: a voice sung on a computer with no GPU was given up after two minutes** (`[editor]` `[playback]`). With no NVIDIA GPU, NEUTRINO sings on the processor — on a laptop with Intel graphics a 36-second part took two to four minutes — and the editor gave every such voice up after 120 seconds ("the engine gave no answer in 120 s") and played the part's instrument. A voice is now given up only when the engine has said nothing for two minutes and what is left to sing at the pace it was last timed, three times over (a processor's pace until it is timed); the clock starts again whenever the engine is heard of, so a voice waiting behind another is not given up on. A voice given up is let go of, so the engine does not go on singing it. With the matching Cantoria, an edit mid-song lets go of the older text at once instead of after it is sung. The page on singing says to take NEUTRINO's package with the tuning tool where there is no GPU, and how `lilysharp.playback.singerPrepare: onPlay` sings only when ▶ is pressed.

- **A singer line names one voice** (`[language]`). `singer "neutrino/MERROW+diffsinger/TIGER" on lead` was never part of the language, but the string went to Cantoria as it stood, and Cantoria sang both voices. Cantoria no longer joins voices by `+`, and the line is now an error (LYS4039) that says what to write: a `singer` line for each voice, which is how two voices have always sung one part together — and each line takes its own `up 3`, `octave` and `in SECTION`.

- **Import ABC notation** (`[cli]` `[editor]`). `lysc import tune.abc` and the editor's *Import MusicXML, MIDI or ABC…* read ABC 2.1 through the same writer as MusicXML and MIDI — a tune book as a `.lys` per tune, in a folder named after the file (`reels/001-speed-the-plough.lys`) — each tune with its header (`T:` `C:` `M:` `L:` `Q:` `K:`, modes too), notes, chords, ties, slurs, tuplets, grace notes, broken rhythms, repeats and endings, decorations and dynamics, chord names, words (`w:`) and voices (`V:`, a staff each). What it leaves out is listed in the import's report (`docs/abc-import-design.md`).

- **An import writes back-to-back repeats as one barline** (`[cli]` `[editor]`). Where a repeat closes and the next opens at once, the imported `form` reads `|: ~Sec1 :|: ~Sec2 :|`, not `|: ~Sec1 :| |: ~Sec2 :|` — from ABC and MusicXML alike. The two play and print the same.

- **A score from another file, from File > New File…** (`[editor]`). *Lily# Score from File (MusicXML, MIDI, ABC, Scan, Recording)…* joins *Lily# Score (.lys)* there (and in the Welcome page's *New File…*); it asks what to read — MusicXML, MIDI or ABC, an image or PDF, or a recording — and runs that reader's command. *Convert Image/PDF to Lily# (.lys)…* now reads *(Preview)* instead of *(Beta)*.

- **A syllable for every note: `sings "la"`** (`[language]` `[playback]` `[engraving]` `[editor]`). A string where a singer line or a score's lyrics row names its words is a syllable put on every note: `singer female on sop sings "la"` sings the part on la, and `lyrics "la" on sop` prints it under each note. Any syllable can be written — `"ラ"`, `"ル"`, `"ah"`, `"doo"` — in the script the voice sings, with no `lyrics { }` block and no new reserved name (`hum` and `solfege` stay as they are). The lists after `sings` and after a row's `lyrics` offer the usual ones in the file's language. An empty string is an error.

- **A DiffSinger voice with no vocoder says so, with the way to one** (`[editor]`). A DiffSinger voice that brings no vocoder of its own (no `dsvocoder` folder) cannot sing until a vocoder folder is chosen in Cantoria. Taking such a voice from the `singer` list was silent — its sample was not heard, and only the output channel said why — and a score that named one played the part's instrument with a note that pointed at the install page. Both now say that the voice has no vocoder, with two buttons: How to Install a Voice (the DiffSinger steps) and Choose Vocoder Folder….

- **Fixed: an ottava bracket over two voices ended short of the last note** (`[engraving]`). In a staff of two voices the bracket's ends were read off one voice's notes. Where the lower voice stands a second under the upper — its heads set a head's width aside — `voice { c''2 d''2 } { b'2@8vb c''2@!8vb }` ended the bracket over the upper voice's note, 1.4 short of the lower voice's last head. The bracket now runs from the staff's first note of its first moment to after the staff's last note of its last, each where it is drawn, as LilyPond's does.

- **Fixed: a staccato dot on the stem's side stood beside the stem** (`[engraving]`). A staccato or staccatissimo at the end of its note's stem — every lone dot of a second voice (`voice { … } { c''2@staccato }`), of an upper voice, and one written to that side (`c''4@staccato.down`) — was centred on the note head, half a head beside the stem it stands under. It is centred on the stem, as LilyPond sets it. With another mark on the note (`@staccato@tenuto`, an accent, a fermata) it stays on the head, and a whole note's stays on the head too. A dynamic under such a dot takes the room the dot leaves.

- **Fixed: on Windows the editor could not read what a `using` names** (`[editor]`). A score opened in VS Code with `using "parts.lys"` was told LYS0028 "cannot read", and everything the included file declares was missing from the preview, the playback and the Problems panel — `lysc` read the same files. VS Code names a file on a Windows drive with the drive's colon encoded (`file:///c%3A/…`), and the language server took that for a path that is nowhere. The same mistake kept it from finding a scan's side file (`x.omr.json` beside `x.lys`): the reader's unsure marks were not raised to warnings, and its candidates were not offered as quick fixes. The path is now read in one place, whichever way the drive is written.

- **Fixed: Change with AI and Ask AI in Chat, from the preview, lost the selection in the editor** (`[editor]`). Right-click a note, a bar or a selection on the score and pick Change … with AI or Ask AI in Chat: the notes are selected in the editor first. The score's text was opened for that in the preview's own group — a tab over the preview, moved back to the editors a moment later — and the selection was made on the tab that was about to close, so the editor that stayed showed none. The text is now shown where it already is.

- **Fixed: the status bar named the wrong bar for a note in a file with `using`** (`[editor]`). With the caret on a note the status bar says where it stands — `m · bar 3 · beat 2 · F4`. In a file that includes another, the bar was counted in the file's own text alone: a note after a section the included file writes was said to be in bar 1. It is now counted in the piece the preview draws — and so are the bar a `@todo` is listed under and the bars Ask AI in Chat names, which were wrong the same way.

- **Fixed: Ask AI in Chat named the wrong part after a section's setting** (`[editor]`). With bars picked, the chat's input names where they stand — `(section A, part vn1, bars 3–4)`. A cell written after a section's `key`, `time`, `tempo` or `partial` (`section A { key d major  vn1 { … } }`) was named by the setting's word (`part key`), and a `strokes` block counted as a part. The cell is now named by the word before its brace, and what cannot be a part is the language's own list. Smart typing also no longer goes quiet inside a part named `header`, `midi` or `markup` — LilyPond's block words, which Lily# does not have.

- **Fixed: on a chord chart, a bar's slots were counted on the score's meter under a `time` of the row or of the section** (`[engraving]` `[check]`). In a score of chord rows alone, `C | D | time 3/4 E . F |` — or `E . F` in a section whose header says `time 3/4` — warned "3 chord slot(s) in a 4/4 bar fit no beat" (LYS2009) and drew F two thirds of the way through the bar. The bar is read in its own meter, as the sound and the MusicXML already read it: F stands on the third beat and nothing is warned. A score with a staff was right.

- **Added: Split Section Here** (`[editor]`). A section cut in two at a bar line the writer chooses — every part, chord row and lyrics track at the same bar — the rest a new section declared after it, and every form playing both where it played the one. The new section is given back what it would reset (the header's meter and key, a meter / key / clef changed in a part's music, the running note value, the relative octave), a run of bar repeats cut in its middle is written out at the cut, and the rewrite is checked to sound as before. On the Lab copies of two Dettato charts, 225 of 230 bar lines cut; the rest are refused with the reason (a tie over the bar line, a bar line left out).

- **Added: Join Sections** (`[editor]`). Sections declared one after another, played in a row by every form, become one section: each part's, chord row's and lyrics track's music runs on in the first, and the forms play it where they played them (`form { A B C }` → `form { A }`). At each join what the section boundary reset is written out — the meter and key the later section opened in, the note value its first note took, the octave marks that keep its first pitch under relative octaves — and a part a middle section did not write rests its bars. The rewrite is checked before it is applied (every part sounds as before under every form, the words fall on the same notes, no new error) and refused with the reason otherwise. Joining all 14 sections of a Dettato chart with bass, and all 18 of a chords-only one, sounds as before.

- **Added: `@or`, a chord still undecided** (`[language]` `[editor]`). A chords-row symbol may carry the chords it might be instead: `F@or(Bm Dm)`. The symbol written is the chord — it prints and plays; the candidates change nothing on paper or in the sound. The compiler reports each one as information (LYS4082, `F or Bm, Dm?`), so F8 reaches every chord left to decide; a candidate that is not a chord symbol, or an `@or` off a chords row, is LYS4083. In the editor, Ctrl+Shift+Up / Down rotates the candidates through the symbol's place and sounds the chord that came forward; the preview shows it as a grey ring with the first candidate as its memo (`or Bm?`); quick fixes keep one and remove the mark. It may stand beside a `@todo`. Written by Dettato where a transcription is unsure (its request 17).
- **Changed: a bar is as long as the longest part writes it** (`[export]` `[check]`). Where one part's `|` closes a bar short (`… | d,4 |`) and another part writes that bar whole (its notes, or an empty bar `| |`, which in Lily# is a whole bar of silence), the bar is whole: the short part is silent to the bar's end. The sound already played it so; now `lysc ly` fills the short part out (`d,4 s2.`) where it wrote `\partial 4` and broke LilyPond's bar check against the other part, and the MusicXML carries the short part to the bar's end. A part that does not write the section at all leaves the bar as short as the others write it. Where the whole bar is an empty bar, the check now says so on it ("is an empty bar, a whole bar … the bar is played whole"), since that is easy to miss.
- **Fixed: chords over a short bar in the MusicXML, and under a chord track written by part in the sound** (`[export]` `[playback]`). In a bar its `|` closes short (`… | d,4 |`), a chord row's `D A` wrote the A at the meter's half-bar — past the end of the one-beat measure; it now stands halfway through the bar, as the page draws it. A chord track written by part (`chords h { section B { … } }`) now sounds over such a bar as one written in the section does.
- **Fixed: a bar line left out doubled the metronome where a recording plays along** (`[playback]`). `e'1 e'` with no `|` between is two bars, every note kept (LYS2017 says so); the page draws two, but the sound stood one bar line for them and counted the section a bar short, so it padded a bar too many — the next sections a bar late, and with the recording lined up bar by bar, the two bars' eight beats laid over one of its bars: the clicks at twice the tempo. The two bars now have their bar lines and the section its length, and the length check counts them as two (it said "13 bars" for 14).
- **Fixed: `lysc ly` lost the beat after a short bar** (`[export]`). A bar its `|` closes short (`… | g1 | d,4 |`, the bar line being the bar) went out as `d,4 |`; LilyPond's `|` is only a check, so it reported "bar check failed" and ran everything after it off by the rest of the bar. The bar is now written with a `\partial` before it (`\partial 4 d,4 |`), the chord row's bar and the silent bars of the other parts there are as short, and a bar still being written at a section's end (`… | g1 | d,4` with bars after it, or before a section that opens with no pickup) is filled out to a whole bar (`d,4 s2.`), as the page and the sound read them. Where the next section's pickup completes a section's short last bar, the chord row's bar there is as short too (`g2.`, where it wrote `g1`).
- **Fixed: a bar closed short by its `|` was a whole bar under the chord row in the sound** (`[playback]`). `… | g1 | d,4 |` is a one-beat bar (the bar line is the bar); the page draws the row's chord over that beat and the next chords after it, but the sound held the chord a whole bar and played every later chord of the section late, its last one cut. A chord row's bar now lasts as long as the music's bar there, its chords spread over it as the page spreads them.
- **Fixed: a bar still being written at a section's end broke the rest of the score** (`[engraving]` `[playback]`). Writing a bass line by hand under a chord chart, `… | g1 | d,4` with the `|` not typed yet put every later section's chords over the last few bars: the part's bar was never closed, so the section was not padded and nothing after it found its bars, and the sound ran the next sections early. A bar left open — music after the part's last bar line — is now a whole bar, the music written and the rest of it silent, wherever bars follow it; a bar left open for the next section's pickup (`partial`) still waits for it, and a bar closed short by its `|` stays short.
- **Fixed: a crescendo running through a `%` bar started again inside it** (`[playback]`). `c''4@p d'' e''@cresc f'' | % | g''1@f` grew, then dropped back to piano on the repeated bar's third beat and grew again. A `%` bar now sounds its notes and none of the bar's dynamics — as the page prints the sign and no dynamic there, and the MusicXML writes none — so the crescendo runs on through it to the forte. A bar whose own hairpin closes inside it repeats at the level it reached.
- **Fixed: two voices with hairpins of their own followed one of them** (`[playback]`). In `voice { … } { … }`, a crescendo in the upper voice over a decrescendo in the lower one sounded both getting softer — the part read its hairpins as one. Where several voices write their own, each now plays its own; a voice that writes none follows the hairpin as before.
- **Fixed: `lysc ly` split a chord row's bar on the score's beats, not the bar's own** (`[export]`). In a 4/4 score, a 6/8 section's dotted-quarter pickup `C G` went out as `c8 g4` and a 5/8 bar's `C G` as two equal halves; the page, the sound and the MusicXML put them on the bar's own beats (half a dotted quarter each; 3/8 then 1/4). The `.ly` now does too.
- **The key in words over a score of tab** (`[engraving]`): "Key: D" over the first bar and each change, where every staff shows no signature — tab staves and one-line staves, chord rows aside — and now also over a one-line staff written alone (`score { staff m as lines 1 }`, which printed none).
- **Fixed: a part written for a section's first bars only lost the chord rows' bar lines after it.** With a bass line added under a chord chart for its first bars, the bars the part leaves out had no bar line in the playback: the metronome stopped accenting them, and a recording played with the score rushed through them (the play position jumped). The part is padded with silence to the section's bars as before; the rows' bar lines now stand over the silence.
- **The WAV, MP3 and MP4 exports carry the recording, and an MP4 lights the chord names.** With the recording sounding with the score (the practice menu's Recording line), an export from the preview mixes it in as Play sounds it — the score's notes moved onto the recording's bars, at the recording's speed and pitch and its fader's level, after the count-in. A chord row's chord names light in an MP4 as they sound, in every score; a chart of chords alone made a still picture. An MP4's last picture now lasts to the end of its sound (the video stopped up to a few seconds early).
- **`lysc shape`: a chord name's default diagram.** `lysc shape D Am7 D/F#` prints `D	xx0232` and so on, one line a name — the shape the editor's Ctrl+Shift+Up / Down writes first on a chord with none — on the guitar, or on `--tuning ukulele` and any other tuning a `chordTuning` line takes. A name that is not a chord prints an empty shape. Convert Recording to Lily# tells Dettato where the bundled lysc is (`LILYSHARP_LYSC_PATH`), so a converted chart can carry its first chord's diagram.
- **Convert Recording asks where to write the chart, and the recording stays where it is.** The folder is asked every time (the recording's offered first); the file beside the chart names the way to the recording — its file name beside it, `../Music/x.mp3` from the chart's folder, its whole path on another drive — and nothing is copied (an older Dettato than 0.3.0 still gets the copy). Attach Recording… writes the way too. A recording that cannot be found is said, with "Locate Recording…"; one moved or renamed in VS Code is followed by every chart that names it, and a chart moved to another folder takes its file along with the way written anew.
- **Playing a recording with its chart: the pace is the bars' median.** The recording's overall speed came from the span of all its bars over the score's, so one bar read wrong or a long gap between songs moved the whole; it is now the median of each bar's own ratio. The recording also follows the chart's own `transpose` (the file's and the score's), by pitch alone, on top of the panel's; the panel's settings are kept per recording.

- **`transpose` takes a number, and the top-level `transpose` moves the whole piece; `shift` is retired.** `transpose +2`, `transpose -1`, `transpose +6 flat` — a number of semitones, −11 to +11 — is spelled in the key it lands in: the file's first `key` (C major without one) moved, with as few accidentals as possible (from C major `+1` is D♭ major, `-1` B major, `+6` F♯ major). `sharp` or `flat` after the number chooses between twin keys — B / C♭, F♯ / G♭, D♭ / C♯ and their minors — and anywhere else is warned as changing nothing (LYS4081). The number is written wherever `transpose` is: the top level, a part header (spelled from the file's first key) and a score header (spelled from the key the file's transpose lands in); the pitch form (`transpose d`, `transpose bes,`) stays. **At the top level, `transpose` now moves the whole piece**: every part, its own `transpose` included, the key signatures, the chord rows, `@chord`s and `diagram(…)` items, by one interval, so names spell as the notes do. Until now it was only the default of the parts that wrote none and left the chord rows where they were; `shift N` did the whole-piece move, and is now refused at the word (LYS0047) with a quick fix that writes `transpose N`. Ctrl+Shift+Up / Down step a number (keeping its `sharp` / `flat`); completion offers `+1`, `-1` … before the pitches. A top-level or score header's value that is neither form (`transpose banana`) is now refused, as a part header's was.

- **Page: a score of rows alone stands on a one-line staff.** A `score { chords prog }` or `score { chords prog  lyrics words }` drew its rows with bar lines but nothing under them, and a line of empty bars was a blank line. It now draws a one-line staff — the line, the bar lines, the meter at its head, nothing on it — as `part l { }` placed `staff l as lines 1` would: above the first lyrics row, else at the bottom, the rows in the order written. There is no setting to leave it out. The words and the chords still space the bars. MusicXML gives the row's part one staff line; the LilyPond export writes the staff as a `RhythmicStaff`.
- **Page: a part with no music beside a form-less chords row draws its endings once.** With `part l { }` and `chords prog { C | A | [1. A7] [2. ] }` (no sections), the second ending's bracket was drawn twice, once a bar early: the part read the row's endings and bar lines as its own music.
- **Page: two endings that meet at a plain bar line are drawn apart.** The first's closing hook and the second's opening one stood on the same bar line and read as one stroke (as LilyPond draws them); the first now stops half a staff space short. At a `:|` they were apart already and stay as they were.
- **A chords row's `]` closes its bar.** `| A | [1. A7] [2. ]` drew both brackets over A7's bar and gave the second ending no bar at all: a row's bars were closed by bar lines only. An ending's `]` with no bar line after it now closes the bar it stands in — and `[2. ]` holding nothing is one empty bar — on the page, in the sound, in MusicXML and in the LilyPond export. `[2. F ] |` reads as it always did.
- **Playback: a fermata before a repeat is sung once.** A fermata rings half again its value, past its bar — and when the bar after it opened a repeat (`B |: Safety :|` with `e''1@fermata` closing B), the second pass started with the fermata's tail played again, its word sung again with it. The same ring closing a repeat's body was tied into the body's first note when that was the same pitch, which then went unstruck on the second pass. A repeat now starts with the notes written at its start.
- **Playback: a part's key is its own.** With `part a { key d major }` in a file in C major, every part's scale-degree chords (`<d 3 5>`) were played in D major — the last part header to state a key was every part's — and a `key` one part's music changed went on into the next part's block of the section. The page drew each part in its own key. The sound now reads the key as the page does: the part's last block of the section's, else the section header's, else the part header's, else the file's. The key signature a written `.mid` states is the file's own (it was the last part header's); a file that states no key takes its first part's.
- **Importing MusicXML: a transposing part printed in its own key keeps it in its header.** A score that prints a B♭ clarinet in D major beside a flute in C came in with `key d major` written into the clarinet's music at its first bar — drawn rightly, and warned about (LYS2023, a key some parts change and others do not) in the file just imported. The file's key is now the first non-transposing part's, and a part that opens in another has it as its own: `part clarinet { clef treble transposition bes key d major }`. A part with no signature beside a part in a key is `key none` in its header the same way.
- **Importing MusicXML keeps a transposing part's transposition.** A `<transpose>` that is not whole octaves — a B♭ clarinet's, an alto saxophone's, a horn's — was a warning ("imported at written pitch") and a part that played a tone, a sixth or a fifth high. It is the part header's `transposition` now, as the pitch a written middle C sounds: `transposition bes`, `ees`, `f`, `bes,` (one and two octaves keep `8vb` / `15mb`; three, which had no word, is `c,,`). A bass the file writes at its sounding pitch — a TAB staff with no `<transpose>` — is declared `instrument bass transposition c'` and its vibrato read; it was left undeclared because the header could not say "none".
- **`lysc xml`: a part header's `key` is that part's alone.** `key f major` beside `part a { key d major }` exported BOTH parts in D major: the last part to write a key in its header gave every part its key. Each part now opens its sections in its own header's key — the file's when it writes none — as the page and the LilyPond twin always did; a section's own key still stands for that section in every part. This is also what keeps a `key none` written in one part's header out of the others.
- **`key none`: no key signature, on a transposed page too.** A file that writes no key is in C major, so a B♭ clarinet's part printed by `score … pitch transposed` carried the two sharps of D major even in atonal music. `key none` — at the top of the file, at a section's head, in a part header, in the music — prints no signature on any page and every accidental at its note; under `transpose` and `shift` the notes move and the signature stays empty. MusicXML writes an empty `<key/>` and reads one back as `key none` (it was dropped with a warning); `lysc review` says "no key" and does not guess one.
- **`transposition` takes a pitch: a transposing instrument with no preset can be declared.** `transposition bes,` says a written middle C sounds B♭2 — the pitch LilyPond's `\transposition` takes, named absolutely (`c'` is middle C): `bes` a B♭ instrument, `bes,` a bass clarinet, `g` an alto flute, `f` a cor anglais, `ees'` an E♭ clarinet, `c'` none. Until now the property took the four octave markers alone, so `part bcl { instrument clarinet transposition bes, }` could not be written and such a part was typed at the pitch it sounds. Playback, `pitch concert` input, a `score … pitch transposed` page and its key signature, MusicXML's `<transpose>` and the LilyPond twin all follow, as they follow a preset's transposition. The markers stay (`8vb` is `c`).
- **`range LOW HIGH` in a part header: the part's own range.** The lowest and the highest pitch the part sounds (`range d, bes''`, D2–B♭5) replace the preset's range for the out-of-range warning (LYS1052), and a part with no preset can have one (`part kids { range c' g' }`). A preset's range does not move with a `transposition` the part writes; the warning there names `range`.
- **A repeat written in the music says its count: `|: c'1 | d'1 :|*4` prints "4×" over the bar it closes** `[engraving]`, as a form's `|: A :|*4` does — once a score, whichever parts write the sign, and on a score that does not draw the part that wrote it. Nothing on the page said four (the playback and MusicXML's `times="4"` already did).
- **Fixed: a navigation mark two parts both write was printed twice** `[engraving]`. `fine` (or `segno`, `coda`, `dc` …) on the same bar line of two parts — what *Write Repeat Signs in Every Part* writes — printed "Fine" twice, one above the other — and so did one part drawn on a staff and on a tab (`score { staff bass  tab bass }`), whose `segno` or `coda` stood twice over the system. A mark is the score's and is printed once at its bar.
- **Fixed: a chords row's `:|*N` count and navigation marks were not printed** `[engraving]`. A `chords` row may write the score's signs (`chords prog { |: C | G :|*4 Am fine | }`); its repeat bars were drawn and its signs were played, but "4×" and "Fine" were missing from the page. They stand where a part's would.
- **A `condensedStaff` or `combinedStaff` takes a name: `condensedStaff "Tpts 1-2" "Tpts" { tp1 tp2 }`.** One or two strings before the brace, after the clef word when there is one (`combinedStaff bass "Vc. / Cb." { vc cb }`): the first is printed left of the first system and the second, the short name, left of each later one — the order of a part's two names. A staff of several parts had no place to write its name, so a big band's score showed none beside its section staves. With no string the staff stays unnamed, as before. The `.ly` writes `instrumentName` / `shortInstrumentName`; MusicXML keeps the parts as parts and does not carry the staff's name.
- **A head style over a run of notes: `c'8@notehead(cross) d' e' f'@!notehead`.** The style is written on the first note and a bare `@!notehead` on the last; every note and chord between them has that head, as if each had been written `@notehead(cross)` — a spoken passage no longer writes the annotation on every note. It follows the rules of a run of marks (`@staccato … @!staccato`): the end closes the nearest opening in its own music, an end with no opening is an error (LYS4018), rests, grace notes and a called phrase are not covered, and a note's own `@notehead(…)` inside the run wins. The `.ly` and the MusicXML write the head on each note; the sound is not changed, and `lysc review` reads the covered × heads as unpitched.
- **`lysc ly`: the end of a run of marks is no longer reported as dropped.** `@!staccato` (and the new `@!notehead`) said "dropped (out of scope)" although the run's mark was written on each of its notes.
- **`lysc import` says a fretted part is one, and reads its vibrato.** A MusicXML part with a TAB staff, or whose staff names its open strings (`<staff-tuning>`), comes in with its instrument in the part header: `instrument guitar` (or `bass`, `bass5`, `bass6`, `ukulele`, `banjo`) when the strings are exactly that preset's, a `tuning` — a word such as `guitarDropD`, or the list of strings, `tuning "c, g, d g a d'"` — for any other, and a guitar (a bass on four lines) for a TAB staff that names no strings. On such a part a wavy line started and stopped on one note with no trill-mark is `@vibrato`, which is how `lysc xml` writes a fretted part's: it was not read, since no imported part was fretted and on any other part the mark is a singer's. The General MIDI sound decides nothing; the bowed strings' tunings declare nothing (a mandolin's are the violin's); and a bass the file writes at the pitch it sounds — with no `<transpose>` the header can state — is left as it was, because a bass's preset and tunings carry its octave. The preset brings what it brings to a written part: its sound and its range check.
- **Playback: an `@sfz` or the attack of an `@fp` in one hand of a grand staff strikes both hands.** The hands of a `grandStaff` share their dynamics, but an accent dynamic (`@sf`, `@sfz`, `@fz`, `@sffz`, `@rf`, `@rfz`) and the loud first note of an `@fp` / `@sfp` sounded in the hand they were written in only: under the right hand's `@sfz` the left hand's chord played at the level standing, and under an `@fp` it was already piano. The other hand's notes that start at that moment are now struck too — a hand holding a note or resting there plays on as it was, and a hand that writes its own accent dynamic at that moment plays its own. In the preview's playback, `lysc midi` and `lysc wav`; the page and MusicXML are unchanged.
- **`lysc xml`: on a `condensedStaff`, each part's hairpins are its own.** Two parts on a condensed staff are one staff of the page and two parts of the MusicXML document, and the document followed the page: under `a { c''2.@cresc c''4@f }` over `b { e'4 e'4@mf e'2 }` part a's crescendo stopped on the second beat, where part b writes its mf, and a hairpin both parts wrote — printed once on the page — was missing from the later part altogether, its p and f with nothing between. A part's wedge now stops at that part's own next dynamic, hairpin or `@!cresc` (its own voice's first, then another voice's of the part; with none, at its bar line), and each part writes the hairpin both wrote. The page is unchanged.
- `[engraving]` **A fingering written in a later voice is drawn.** In `voice { d''2 e''2 } { b'2 c''2@finger(2) }` the lower voice's 2 was not printed and nothing said so: only the staff's first voice had its fingerings laid out. Every voice's are now, where LilyPond puts them: a note's digit follows its voice (the second voice's goes below the staff, a third voice's above), a chord's digits are split above and below as in a single voice, and each is centred on its own head — the head as drawn, when the voices meet at a second — clear of its own voice's beam and slur. A digit below a note now also takes its place among that note's other marks: under the staccato and the accent, with a bow or a fermata outside it (a chord's lower digits used to be printed without regard to them). A tab staff beside a notation staff prints no voice's fingerings, as before for the first voice.
- **`lysc xml`: the bars a `%` repeats say none of their dynamics again.** The repeated bars are written out with their notes, and their levels were written again while their hairpins were not: `c4@p d e@cresc f | % | c1@f` said a p in the middle of the crescendo that runs through the repeated bar. A repetition now says no level and no niente, as the page — which draws the sign there — prints none.
- `[engraving]` **A hairpin and a dynamic of a voice shifted beside another stand on the shifted notes.** Where two voices meet at a second or a unison, one voice's heads are set a head's width aside — and that voice's hairpin and dynamics still read the place the notes were moved from: in `voice { c''2 d''2 } { b'2@cresc c''2@f }` the lower voice's crescendo opened 1.38 staff spaces left of its own note, its f stood under the upper voice's note, and both sat 0.74 lower than they need to, pushed down by a stem the f should not have been under. They now stand on the notes as drawn, where LilyPond puts them; a hairpin ended by `@!cresc` on such a note runs to that note's right edge. So do that voice's articulations (its accent and fermata were centred under the other voice's note), its text spanner (`@rit … @!rit`: the word and the end of the dashed line) and the start of its trill line.
- **`lysc import` reads the guitar lines.** A palm mute, a let ring and a barre go to MusicXML as their words and a dashed bracket, and the bracket was not read back: `e4@palmMute g a b@!palmMute` returned as `e4@text("P.M.").up` with no line, and `@barre(7)` as `@text("CVII").up`. The words "P.M.", "let ring" and a barre's label ("CVII", "½CV") with a bracket running from them are now `@palmMute`, `@letRing` and `@barre(7)` / `@barre(5 half)`, each ended on the note its bracket stops after; a barre's label with no bracket is the barre on its one note. A palm mute or a let ring a file never closes stays the words, and two lines opened on one note (`e4@palmMute@letRing`) each find their own end — the second one's end used to be dropped, for a dashed text line and an octave line starting on one note too.
- `[engraving]` **A voice's dynamics and hairpins keep to their own line.** With two voices on a staff, the side one voice wrote reached the other voice's marks: in `voice { e''4@f.up … } { b'4@p … }` the lower voice's p rode up onto the f and was printed over it, and in `voice { e''2@cresc.up g''@f } { b'2@p.down c''@mf }` the lower voice's `.down` broke the upper voice's line, so the f that ends the hairpin dropped below the staff onto the mf. Each voice's marks now follow that voice's line alone, as LilyPond's do: the f and the hairpin above, the p and the mf below. `lysc xml` writes the same sides (it had a third reading, by the order the voices are written).
- **`lysc import` keeps the side of a dynamic and of a hairpin.** A direction's `placement` was not read, so `@f.up` written by `lysc xml` came back as `@f`, and another program's dynamics set above the staff came in below it. A level or a hairpin whose placement is not where Lily# would put it unsaid now says `.up` or `.down`; the ones the staff's own side or the line they ride already gives (below, above over lyrics, the level ending an `@f.up@decresc`) say nothing, and a direction with no placement says nothing.
- **A file with no `form` plays every part together.** A book written part by part — `part mel { section A { … } }` `part bas { section A { … } }` — with no `form` played its sections one declaration after another in the MIDI and the preview's playback, so the second part began when the first had ended (the bass's first note eight beats late in a two-bar tune). It plays as the page prints it and as `form { A B … }` over the section names in declaration order would: each section once, every part's copy together.
- **A form's third ending is a third pass, with or without its `:|`.** `form { |: A [1. B] :| [2. C] [3. D] }` — the `:|` before `[3.` left out — played A B A C and then D once, drew no bracket over D and warned that no repeat opens the ending (LYS6008), while the same music written in a section played three passes. It is three passes in a form too, the same as `[2. C] :| [3. D]` on the page (the repeat bar at the end of C, the bracket "3."), in the MIDI, in MusicXML and in the LilyPond twin, and the warning is gone for it. An ending with a section between it and the repeat (`:| [2. C] E [3. D]`) is still no repeat's. Written in a section's music — `[1. d1 :| [2. e1 | ] [3. f1 | ]` — the three passes were already played; the page and MusicXML now have the repeat bar at the end of the second ending there too, and for a `chords` row's endings (`[1. G :| [2. Am ] | [3. F ] |`).
- **A replayed bar sounds as it is printed at its place.** A dynamic changed inside a form's `|: … :|` was carried back to the head of the next pass in the MIDI and the preview's playback — `form { |: A :| }` over `c1 | d1@ff |` played the second `c` ff — where a `dc`, a `ds`, a one-sided `:|` and the same repeat written in the music all played the head at its own level. Every repeat and jump now does; write the dynamic at the head of the repeat when the second pass should differ. A pedal held over a repeat sign (LYS4023) is lifted there, and a pedal the piece ends under is lifted at the end in a book with repeats in its music too. (Every book is now played by one reader of its signs; 1265 of 1268 exports of the 1041 books it was measured on are byte-identical, the other three losing one redundant meter event.)
- `[check]` **Repeat signs, endings and navigation marks are written in a section's music.** `|:` `:|` `:|:` `:|*N`, `[1. … :|` `[2. … ]` and `segno` `coda` `fine` `to coda` `dc` `ds` go where the paper has them — in a part's bars or in a `chords` row — as well as in the `form`: `section A { m { |: c4 d e f | [1. g2 g :| [2. g2 c ] } }`. No section is cut for a repeat or a one-bar ending, and the relative pitch, duration, key, meter and clef carry through the signs. (Since 2026-08-31 the signs, and since 2026-10-04 the marks, were an error outside a form, LYS1034, because a `|:` in the music repeated one part in the MIDI while the page drew the score's repeat.) What it means:
  - **The sign is the score's**: every part repeats, whichever part writes it — a repeat written in the chord row alone repeats the melody — on the page, in the MIDI, in MusicXML and in the LilyPond twin. Two parts writing different repeat barlines at one bar line is an error (LYS1070, with quick fixes); so are two parts' endings there with different passes or lengths, and two parts' different navigation marks. A `segno` or `coda` that opens a section stands on its first bar line (it stood one bar late for the page's ties and the jump checks).
  - **Pairs are read on the form**: a `|:` may be closed by a `:|` in a later section or by the form's. Repeats do not nest (LYS1072); the endings' passes follow the form's rules (LYS1041–1043, LYS6008); an unclosed `|:` is LYS4017 as before.
  - **A sign stands on a bar line**: an ending opening inside a bar, or a mark with notes on both sides of it, is LYS1071. A bar a sign cuts between two passes (a pickup inside a repeat, `g a b :| g4 |`) is one bar.
  - **Ties** over a sign reach the note played next (into the second ending, back to the repeat's head), and **words**: in a section with a repeat a lyric `verse N` is the Nth pass; a pass with no verse sings the last one written (also for a form's repeat, which sang nothing there before), and a verse is sung only in the bars its pass plays — a first ending takes `verse 1`'s words, a bar after the repeat is played once. LYS4080 warns of a missing, spare or doubled verse and of words in a bar the verse's pass does not play (printed, not sung), with quick fixes.
  - **A jump's landmark may be in either place**: a form's `ds` finds a `segno` the music writes, and a `ds` in the music is warned when nothing writes its landmark (LYS4025).
  - **A `phrase` still takes none** (LYS1034, now about phrases alone): the sign is written where the phrase is played, `|: riff :|`.
  - `|:` is a written bar line like `|`: `C | |: G` has an empty bar between the two — write one sign per bar line, `C |: G`. A chord row now counts its bars this way everywhere (some readers counted `C | |: G` as two bars, others as three).
  - The importers still write repeats in the form.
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
- **A slur left open only by the last playing says so.** A slur or a phrasing slur that one section opens and the next closes is closed and drawn every time the pair is played — but when the form ends on the opening section again (`form { A B A }`), its last playing runs into the end of the music, and the report said "no slur is drawn" at a mark whose slur is on the page. LYS4010 and LYS4018 now begin "in its last playing only (the earlier ones are closed and drawn)", as a pedal's, a text spanner's and an ottava's report does.
- **A grand staff's shared dynamic reaches both voices of a hand.** Where two voices of one hand wrote different dynamics at the same moment (`voice { c''1@p | … } { e'1@f | … }`) and the other hand then wrote one for both (`@mf`), the softer voice played under it — it was moved by the louder voice's distance from the new level. Each voice now comes to the level shared.
- **An `@sfz` inside a hairpin is struck at its own loudness.** An accent dynamic (`@sf`, `@sfz`, `@fz`, `@sffz`, `@rf`, `@rfz`) kept the step it made over the level it was written in, so in a crescendo from piano an `@sfz` half-way to forte played louder than `@fff`, and near the top every one of them was the loudest note MIDI has. It is now read at the level the hairpin has come to — its own loudness, or a little over the level where that is louder, as outside a hairpin. The same for a dynamic shared from the other hand of a grand staff or another voice of the staff: an `@sfz` in a left hand under the right hand's `@pp` was softened with the level and is its own loudness again.
- `[engraving]` **No restoring natural on a staff that never showed the note.** A voice that plays `cisis'` and then `cis'` owes the natural before the sharp — but when `@cross` puts the two on different staves, neither staff showed the double sharp, and the ♮♯ read as a correction of nothing. Such a sharp (flat, quarter tone) is now bare, on the staff the note moved to and on the staff the other note moved away from, as LilyPond prints it.
- **LYS4018 says when only the last playing is left open.** A pedal, text spanner or ottava that one section opens and the next closes is closed every time the pair is played — but when the form ends on the opening section again (`form { A B A }`), its last playing runs into the end of the music. The error said "no bracket is drawn" beside the earlier playings' drawn brackets; it now begins "in its last playing only (the earlier ones are closed and drawn)".
- `[engraving]` **A note moved by `@cross` keeps its accidental clear of the note before it.** On the staff it lands on, a moved note's accidental took no room from the column before it: in close notes a sharp touched the head before it and a ♮♯ ran into its stem. The staff now spaces the moved note's ink like its own, and the gap opens as LilyPond's does.
- `[engraving]` **A note moved by `@cross` takes the restoring natural of the staff it is drawn on.** After a `cisis''` on the upper staff, a `cis''4@cross` moved onto it printed a bare sharp; it now prints the natural first (♮♯), as a second voice's does and as LilyPond does — for flats and quarter tones alike.
- **MusicXML import says when it rounds a grace note's alteration.** An `<alter>` Lily# has no name for (0.25, 0.75 …) was rounded with a warning on a full-size note and with no word on a grace note; the grace note now gets the same warning.
- `[engraving]` **Accidentals of one note name are seated as LilyPond seats them.** Two voices on one line with different signs (`cisis'` over `cis'` on the same beat) put the sharp nearest the notes and the double sharp outside it; the higher alteration now stands nearest, a natural before either, with the two boxes 0.2 apart. In a chord, a note name's signs in different octaves now share one column whatever the signs are (`<cis' ces''>`), and the column stands where the octave that needs most room needs it.
- `[engraving]` **A repetition repeats the quarter tone.** `<cih' e'>4 q` and `cih'4 4` printed a natural on the repetition: `q` and a bare duration copied the note without its quarter tone, and the page read the plain note. They are the note again, quarter tone and all.
- `[engraving]` **A pedal cut at a repeat keeps no room in the next section.** A pedal pressed in one section and released past a repeat sign is an error (LYS4023) and its bracket is cut at the end of its own section — but the page still held a line open under the staff through the next section, to the release, and those systems stood further apart for a bracket that is not drawn.
- **MusicXML: a grace note keeps its marks.** `grace { d''16@staccato }`, an `@accent`, a `@fermata`, a `@trill` or a bowing mark on a grace note, grace chord or grace rest were drawn on the page and missing from `lysc xml`; they are now written on the grace `<note>` exactly as on a full-size note. A mark the page does not draw in grace time stays out of the file.
- **The editor's chord hover shows quarter tones.** `<c' eeh' gis'>` hovered as C4 E4 G♯4; a member's quarter tone is now part of its name (E𝄳4), and an arpeggio's notes show the sign instead of the raw letters ("E♭d4").
- `lysc ly` no longer says `@bend … dropped` of a bend written on a rest, which the error (LYS4079) already refuses.
- `[engraving]` **The restoring natural is owed across a staff's voices.** With two voices on a staff, the second voice's `cis'` after the first voice's `cisis'` in the same bar printed a bare sharp, and its `cih'` after a `cis'` a bare quarter sharp; they now print the natural first (♮♯), as they already did inside one voice and as LilyPond does — on a single note and on a chord member alike.
- **An accent inside a hairpin no longer ends it.** `c''4@p@cresc d''@accent e'' f'' | g''1@f` played the accented note, then fell back to piano for the rest of the crescendo: the louder note was taken for the level the hairpin was going to. A hairpin moves the level, and a note keeps what its own marks add to it — an `@accent`, a `@marcato`, an `@sfz`, the attack of an `@fp` is struck that much over where the hairpin has come, and the hairpin goes on through it to the level written after it. For an instrument and for a singer alike.
- **The voices of a span share the part's dynamics in playback.** Under `voice { c''1@p | d''1@f | } { c'1 | d'1 | }` the lower voice played both bars forte: the voices are played one after another, and the second one opened at the level the first had ended on. A note now sounds at the last dynamic written in any voice of the span at or before its own moment — its own voice's where several write one at once — and the level that stands after the span is the last one written in it.
- **An instrument plays a hairpin.** `c''4@p@cresc d'' e'' f'' | g''1@f` played its first four notes at piano and jumped to forte; each note is now struck at the level the hairpin has reached, in `lysc midi`, `lysc wav` and the preview alike. The rule is the one a singer already followed: from the hairpin's first note to the first level written after it when that lies the hairpin's way, or two dynamics on when none does — and what it reached then stands until a level is written. A hairpin is its part's: every voice of the part follows it, and both hands of a `grandStaff` share it as they share their levels. A note is struck once, so a single held note does not swell (a singer's does).
- `[engraving]` **A quarter tone in one voice holds for the staff's other voices.** With two voices on a staff, the second voice's `c'` after the first voice's `cih'` (or `ceh'`) in the same bar printed no natural and read as another quarter tone; it now prints one, as it already did after a sharp or a flat, on a single note and on a chord member alike. A tie no longer joins `cih'~ c'`, two different pitches, and that `c'` prints its natural. The generated `solfege` track names a quarter-tone note by its letter, where it used to leave the note without a word.
- `[engraving]` **A courtesy accidental is the note's own.** `cis'4 cis'@courtesy` in C major printed a parenthesised natural on the second C sharp: where the bar's memory had left the note's sign out, `@courtesy` and `@editorial` forced the key's sign for the step instead of the note's. They now print what the note is — the sharp — as LilyPond does.
- **`lysc layout` names bars by the numbers the page prints.** With a pickup (the page's bar 0) every bar in the report was one over the printed number, and bars under `time none` pushed the ones after them further; the system lines, the forced breaks and the meter changes now carry the page's numbers. The bar counts are unchanged.
- **`lysc layout` names a meter change by the page's bar, and a `key` that restates the file's key is no key change.** After a bar a section boundary splits (a short last bar completed by the next section's pickup — one bar on the page), the report's `time 3/4 -> 4/4 (bar N)` counted the two halves as two bars and named every later change a bar late; it now uses the bar labels its system lines use. And in a section whose header states no key, one part's `key g major` under the file's `key g major` was told "Part 'a' changes key here, and 'b' of this section does not" (LYS2023): such a section begins in the file's key (C major when the file writes none), so the restatement changes nothing and is not reported.
- **A multi-bar rest across another part's meter change.** `R1*8` beside a part that writes `time 3/4` at the fourth bar was told "Measure N of part 'a' lasts 3/4 but part 'b' has 1" once for every bar after the change; it is now said once, at the rest — the meter changes inside it at measure 4, and the bare `R*8` is the rest whose bars follow the meter. A valued rest that starts exactly on the other part's change with the right value (`R1*3 | R2.*5`) is no longer told "Measure duration 3/4 is less than time signature 4/4". In MusicXML a `<multiple-rest>` no longer runs across the change: `R*8` (and `R1*8`) is written as a run of 3, the new `<time>`, and a run of 5.
- `[engraving]` **A quarter tone is remembered like any other accidental.** After `cih'4` the `c'` of the same bar printed no natural, so it read as a second quarter sharp; it now prints one (and `ceh'4 c'` likewise). The bar's memory holds the quarter tone itself: a `cis'` after `cih'` prints its sharp, a repeated `cih'` no longer prints its sign again, and a step back down inside the sharps or flats (`cis'4 cih'`, `cisih'4 cis'`, `ces'4 ceh'`) puts the restoring natural first, as `cisis'4 cis'` always did — all as LilyPond 2.26 engraves them. A `@courtesy` or `@editorial` on a quarter tone that shows no sign prints the quarter tone's own, not the key's.
- **Pedals on two staves in the live preview.** With `@sustain … @!sustain` in two parts of one score (two pianos, piano and vibraphone), the preview gave a pedal bracket the source position of another staff's pedal — a click on it went to the wrong `@sustain` — and deleting one staff's release could leave the room of its bracket on the systems it had crossed until the next full render. Each staff's brackets are now counted on their own everywhere, as the page already drew them. The exported SVG, PNG and PDF were right and do not change.
- **MusicXML keeps the quarter tones of chords and grace notes.** `<cih' eeh'>2`, the `q` that repeats it, `grace { aeh'16 }` and a grace chord went out as the plain letters; they now carry the half `<alter>` and the quarter-tone `<accidental>` a single note always did, and come back through `lysc import`.
- **An accent dynamic is one note's in playback.** `@sf`, `@sfz`, `@fz`, `@sffz`, `@rf` and `@rfz` accent the note they are written on and leave the level as it stood: the notes after an `@sfz` in a piano passage played at the sforzato's loudness until the next mark (as LilyPond's MIDI does). The accent sounds over the level it is written in, `@sf` sounds as `@sfz` (it was louder than `@fffff`), and `@fp` / `@sfp` strike their note loud and leave the level at piano. The MIDI, the WAV and the preview change for scores that use these marks; the page does not.
- **Quarter tones in `lysc check --pitches` and `lysc import`.** The resolved-pitch report named `cih'` "C4"; it now names the quarter tone, a `+` (a quarter sharp higher) or a `d` (a quarter flat lower) after the accidental — `cih'` C+4, `cisih'` C#+4, `ceh'` Cd4, `ceseh'` Cbd4 — and a chord such as `<c' cih'>` is no longer warned to hold the same note twice. `lysc import` rounded a MusicXML quarter tone with no word (`<alter>0.5</alter>` came back as `c`, `1.5` as `cisis`); it now writes `cih`, `ceh`, `cisih`, `ceseh`, and an alteration with no Lily# name (0.25) is rounded with a warning that names it.
- **A scoop needs a note, and a grace note's scoop can be seen.** `r4@scoop` (and `@plop`, `@fall`, `@doit`, `@bend(…)` on any rest) passed `lysc check` and drew its curve in front of the rest; it is now an error (LYS4079) and nothing is drawn or written to MusicXML and LilyPond. On a grace note (`grace { d''16@scoop } e''4`) the scoop or plop was drawn on top of the note before the run, or of the time signature, because the run kept no room for it — it now does — and MusicXML writes a grace note's `<scoop>`, `<plop>`, `<falloff>` and `<doit>`, which it had left out.
- **The LilyPond twin of `@sffz` and `@rf` compiles.** LilyPond has no `\sffz` and no `\rf`, so a twin that used either stopped at "unknown escaped string"; they are now written as `#(make-dynamic-script "sffz")`, the way LilyPond declares its own levels, and LilyPond draws them.
- **A phrase named `eb`, `bb` or `cB` can be called.** A word that looks like an English flat is no pitch here (the flats are `ees`, `bes`), yet a phrase declared under such a name was answered "'eb' is not a valid note — did you mean the pitch 'ees'?" at every call. The declared phrase is now played; the hint is kept for a word nothing declares, and is said once where there had been two errors.
- **Evaluation 4, `lysc review` on jazz, choral and contemporary scores:** a big band chart had twelve of its horns told "a wrong note?", a chamber piece of seconds and clusters eight of its parts, and both were "a band piece" that should keep one tempo.
  - **A tone of the chord the row names is no wrong note.** The major seventh of `Fmaj7` over its root, the `#9` of `D7(#9)` over its third: where a `chords` row sounds, a melody note that is one of its chord's tones is not counted as standing a semitone from the harmony.
  - **A passing note is let pass.** A quarter come to by step and left by step, between two notes that sit in the harmony (B C♯ D over a held D), is the "passing one, short and moving on by step" the finding's own words allow.
  - **A cross head is no pitch.** A note written `@notehead(cross)` or `@dead` — a spoken word, a key click — is not heard against the harmony, nor the harmony against it.
  - **One line in several parts is said once**, of all of them (four saxes on one riff were four findings).
  - **Dissonance in most of the parts is a language.** Three lines or more that each hold such notes, with no one part under all of them, are told once, as a choice to weigh (`[style]`), not part by part as mistakes.
  - **A piano and percussion among winds and strings are no band.** With no bass and nothing electric, drums and a chord instrument make a band while the other parts are two at most; an ensemble is not asked for an electric bass and one tempo.
  - **An ending that broadens is no change of tempo.** A slower `tempo` within the last four bars of a piece of sixteen or more is the ending's.
  - **A passage marked `unis.` is one line.** From a note marked `@text("unis.")` (or "unison", "a 2") until the two voices part, their unisons and octaves are not counted as parallels or as "two parts singing one line".
- **Evaluation 4, diagnostics that were wrong:**
  - **A pedal's release is judged on its own staff.** With a pedal in two parts, the second part's `@!sustain` was told "this '@!' closes nothing, so nothing is drawn; no pedal is down in this voice" (LYS4018) beside its own drawn, closed bracket: the check paired the pedal marks of every staff together, where the page pairs each staff's alone. The same mistake hid a real one — a pedal one staff never releases was taken as lifted by another staff's release — and that is now reported.
  - **A hairpin ends at its `@niente`.** `c''2@mp@decresc~ c''4 r4@niente | c''1@f` was told `@decresc leads to @f, louder than the @mp it starts from` (LYS4035): the `@f` after the niente is a new level, not where the hairpin leads. Likewise a `@niente@cresc` starts from nothing, not from the level written before it.
  - **Under `pitch concert` an `octave` below the instrument's is no slip.** `pitch concert` with `part ba { instrument bass  octave 2 }` was told "octave 2 writes a bare c as C2, which sounds C1 … written from octave 3" (LYS1050). The notes are typed as they sound there, so the bare c is the C2 it sounds. The warning is said of a part typed at written pitch only (the part's own `pitch`, else the file's).
  - **A key that restates the section header's is no key change.** Under a header's `key b minor`, one part's own `key b minor` was told "Part 'a' changes key here, and 'b' of this section does not" (LYS2023). The header had already moved every part; only a key that differs from it is a change.
  - **A name that reads as music says so, once.** `part a1` was "Music cannot go at the top level", `part as1` "Expected a name, found 'as', a reserved word" with some twenty errors behind it, and `voice s1 {` "Expected 'OpenBrace', found 'RestS'": a note, a rest or a drum name followed by a number is that note with a duration, and none of the messages said the name had been split. One error a name now says what it reads as — "'a1' cannot be a name: it reads as the note 'a' with the duration 1 … alto1, bari1, sop1" (LYS0045) — and the name is then read as written in the part's cells and in the score, so nothing follows it. The language is unchanged: `a1`, `b1`, `as1`, `s1`, `r2`, `hc1` still cannot be names.
  - **Each bar of a bare `R*N` takes the score's meter there.** Beside a part that changes the meter inside the run (`time 5/8 … | time 7/8 … | time 3/4 …`), `R*3` kept the first bar's length in every bar: LYS2004 "Measure N of part 'a' lasts 7/8 but part 'b' has 5/8" for every part and bar (90 in one score), an eighth rest drawn in the 7/8 and 3/4 bars with no time signature on that staff, and MusicXML and the LilyPond twin short the same way. The run is now the bars `R | R | R` is — on the page, in the bar check, in the MIDI, in MusicXML and in the twin. A run that writes its value (`R1*3`) still says its bars' length itself.
  - **`time 2/4+3/8` says that a meter has one denominator, and what to write.** It was "'+' is not something a section can hold" (LYS0030), "Invalid duration '3'" (LYS1004) and "A bare duration repeats…" (LYS0016). Now one error at the `time` (LYS0046) names the same bar in one denominator — `time 7/8 (4+3)`, or `time 2+3/4` for 2/4+3/4 — and the bars under it are measured as that bar, so nothing follows.
  - **An unknown `instrument` names the nearest presets and lists them all.** "use a known preset (e.g. violin, cello, piano-right)" named three and no place to find the rest. `bass-clarinet` is now told "The nearest presets are 'clarinet', 'clarinet-a'", `alto-flute` "'flute'", `vibraphone` "No preset is near it"; every preset is listed, with where they are described (docs/GRAMMAR_FOR_LLM.md, "Instrument ranges") and the quoted name an instrument without a preset takes (`instrument "Bass Clarinet"`). A preset in other capitals is suggested as itself (`Violin` answered "Did you mean 'viola'?"). No preset is added.
  - **A crescendo in the last ending may land on the next section's dynamic.** `|: A [1. ~E1] :| [2. ~E2] B` with `@f@cresc` in `E2` and `@ff` opening `B` was an error — "a hairpin would be carried … over a repeat sign, a volta ending or a jump … a hairpin may not cross there" (LYS4023) — and the hairpin was cut. The last ending plays on the last pass only and `B` follows it every time, so that boundary is an ordinary one: the hairpin (and a slur, a phrasing slur) is drawn into `B` and exported as drawn. Out of an ending that goes back, and out of a body that closes on `:|`, it is refused as before.
- **Evaluation 4, the exports — and a bar count the conductor's score and a part's sheet did not share:**
  - **A part that rests through a section rests through its short last bar too.** A section may end on the first half of a bar the next section's pickup completes (`… | r2. |` in 4/4, then a section under `partial 4`). A part with nothing in that section was given a full bar of silence there. On the page that staff could no longer be told the bar is split, and when it was the score's first staff nobody was: the full score of a choral piece counted 69 bars where its soprano's sheet counted 67, so the two were numbered apart from the first such bar on. The silence is as long as the bar it stands in now, and a score and its sheets count the same bars. No picture of a book that has no such part moves (1268 pages compared). `[engraving]` for a score with such a part: its bar numbers.
  - **The LilyPond export of such a piece engraves with LilyPond's clock in step.** The bar line a part writes after the first half is written as nothing (it is no bar check to LilyPond: "bar check failed at: 3/4"), in the lyric lines too, and the silent part's spacer is the half bar's length — it was a full bar, which ran that staff, and with it LilyPond's one clock, a beat late for every such section: a repeat sign in mid-bar, a label printed twice and "mid-measure time signature" at each later meter change. The choral score's twin went from 24 LilyPond warnings to none of these.
  - **A bar a part writes empty under `time none` is as long as the part that fills it makes it**, in the LilyPond export: `cl { | | }` beside a flute's cadenza was a spacer of the last meter, and under `\cadenzaOn` nothing evens the staves out, so every staff reached the next `\time` at a different moment. Also under a section header's `time none`, which was not measured at all. One LilyPond warning is left where a bar rest (`R`) directly follows the unmetered bars (LilyPond starts no measure there).
  - **MusicXML of a part sheet keeps the score's section labels and tempos.** A sheet of any part but the book's first had no rehearsal mark at all (they were written on the first declared part, which the sheet then dropped) and none of the tempos another part's music states — an alto's sheet lacked the "Broadly ♩ = 84" the trumpet writes. Every part after the first opened at the tempo the parts before it had left running (`tempo "Slower" 4 = 80` in the first part's second bar was the second part's opening tempo).
  - **MusicXML: the parts stand in the score's order** — its staves from the top — where they stood in the order the book declares them.
  - **MusicXML: the marks on an empty chord are written.** `<>@f@text("tutti") lick`, the documented way to mark a phrase call, wrote no `<dynamics>` and no `<words>`.
  - **MusicXML writes `@fall` (`<falloff>`), `@doit`, `@breath` (`<breath-mark>`) and `@caesura`**, and reads the four back, with `<scoop>` and `<plop>`; `@upBow` / `@downBow` are `<up-bow>` / `<down-bow>`; a feathered beam says `fan="accel"` or `fan="rit"`.
  - **VOCALOID (`.vsqx`): a note with several morae has all their phonemes.** A word with a reading (`君[きみ]`) or kana written together under one note (`ゆめ`) was written as its first mora alone (`k' i`, `j M`).
- **```` ```md start ````: the text under the title has a name** (owner's decision 2026-11-14), the counterpart of ```` ```md end ````. It is the place a fence with no place word already takes — under the title, above the first system — and changes nothing else: a bare ```` ```md ```` means what it meant, and the page, the exports and the LilyPond twin are the same with either. `start` takes `box`, `center`, `xMargin` and `yMargin` as a bare fence does; with `end`, or with a header place such as `title`, it is an error (LYS4057: one place a fence). In the editor the Markdown fence is one completion item, and its place is chosen on its first line (the extension's changelog).

- **The title block is placed as LilyPond places it; a header line's own lines stand a little closer than the next row** (owner's decisions 2026-11-14). The **subtitle** is set at LilyPond's size, `\large` — one font-size step over the text, 2.47 staff spaces; it was 2.77 (two steps), which stood it a little lower and taller than LilyPond's. A **header line written as Markdown with several lines** (```` ```md title ```` …) now steps its lines by its own size and the row under it: their white is three quarters of the white LilyPond's 3.5-staff-space skip leaves between the line and the next row, measured between the fonts' ascender and descender (a line of small letters steps as one with capitals). Under a title with a subtitle the lines stand 4.11 apart where they stood 4.76, and the subtitle 3.5 under the title's last line, so the title's lines read as one block and the subtitle as the next thing — it was the other way round (4.76 inside, 3.26 to the subtitle). A composer's lines over an arranger stand 3.175 apart (3.0 until now). **The row under such a line** is set 3.5 under its LAST line, as it would be under a one-line row; it was stacked against the line's ink with 0.5 of white. The 0.5 white kept between two rows (owner's decision 2026-09-26) stays, for a row made larger with `fonts { }`; at the default sizes it moves nothing. Measured against LilyPond 2.26.0 on seven books (a title alone; with a subtitle; a poet and a composer; a composer and an arranger; a page text under the title; a copyright; all six lines) and on a showcase with a two-line title and a two-line composer: every baseline and the first staff within 0.002. The LilyPond export writes the step and, for a line with a row under it, the column's reach, so LilyPond sets the next row where Lily# does. A page with no subtitle and no header line of several lines is unchanged (no snapshot of the suite moved); a subtitle's smaller letters move only what stands under them when it is the header's last row, and a page with a several-line header line moves by its new steps.
- **`arranger "…"` and `copyright "…"`: two more header lines** (owner's decision 2026-11-13), written as `title` / `subtitle` / `composer` / `poet` are — at the top level, and inside `score { }` for that score alone. They are LilyPond's `\header arranger` and `\header copyright`, drawn where LilyPond draws them. The **arranger** stands right-aligned on the line under the composer, at the composer's size, one baseline-skip (3.5 staff spaces) under it — under the title when there is no composer line; the left of that line, LilyPond's meter, stays empty. The **copyright** is centred at the **foot of the first page only**, at text size (2.2), its lowest ink on the bottom margin, and it takes its room from the page as LilyPond's footer does: the systems of that page keep clear of it by its height. Measured against LilyPond 2.26.0 (a4): the arranger's baseline 22.764 from the paper's top under a title, subtitle and composer, the copyright's 162.866 ("Copyright 2026 Somebody"; 163.286 in capitals), and the last staff of a justified first page 2.075 higher over it (158.699 against 160.774) — Lily# within 0.002 of each. The LilyPond export writes `arranger = …` and `copyright = …` in its `\header`; MusicXML writes `<creator type="arranger">` and `<rights>`, and importing MusicXML reads them back; the `.mid` opens its first track with a copyright notice. As words they are reserved: a part or section can no longer be named `arranger` or `copyright` (the error says so, as for `composer`). A file that writes neither draws as before. The text for the page no longer has to stand in for a copyright line.
- **The six header lines may be written as Markdown** (owner's decisions 2026-11-13): ```` ```md title ````, ```` ```md subtitle ````, ```` ```md composer ````, ```` ```md poet ````, ```` ```md arranger ````, ```` ```md copyright ```` — a place word on the fence's opening line, as `end` is. The fence is drawn where and as its line is — the title centred at its size and bold, the composer at the right margin, the copyright at the first page's foot — with what the Markdown adds: `*italic*` (bold italic in the title), `**bold**`, and several lines (`\` or two spaces at a line's end), each aligned as the place is and a baseline-skip at that size apart (4.76 staff spaces for the title, 3 for the composer). The header grows and the music moves down; a two-line copyright is a taller footer and page 1 has that much less room. With `title "…"` written too, the page draws the fence and the string is what MusicXML takes; a fence alone gives MusicXML (and the `.mid` its copyright notice) its words with the formatting stripped. In a `score { }` such a fence is that score's own line, replacing the file's — its string and its fence (a score's `title "…"` takes the file's fence away too). The opening line takes nothing more: `box`, `center`, a margin or `end` beside a header place is an error saying what the place takes, as is a second place word or a second fence for one header line (LYS4057); a heading, list, quote, code block or image in such a fence is warned (LYS4058) and drawn as plain lines. The LilyPond export writes each as `\markup` in its `\header` (`\center-column` / `\right-column` for several lines, `\italic` / `\bold`): measured against LilyPond 2.26.0, the title's two lines 12.263 / 17.022 against 12.264 / 17.023, the composer's 3.000 apart as LilyPond's, the copyright's baseline 162.866 to the digit. A file with no such fence draws as before.
- **A cross-staff note that runs into the other staff's notes is a warning (LYS4078)** (owner's decision 2026-11-13): a left hand's `fis'8@cross a'@cross` drawn on the right hand's staff went through the right hand's eighth beam and stood against its half note, and nothing said so. The page still draws what is written — LilyPond 2.26 engraves the same picture, and a cross-staff note's collisions are the writer's to avoid — but `lysc check` and the editor's Problems now underline the note and name what it met on the laid-out page (a notehead, a rest, a beam, a stem, a flag, an accidental or a dot of the other staff's own notes; the note's own beam and stem, and marks outside the staves, do not count) and the ways out: write the note on its own staff (drop `@cross`), turn the other hand's stems away (`@stemUp` / `@stemDown`), or change the clef for the passage. One warning a bar of a part, at the bar's first such note, counting the others ("2 of this bar's 3 notes …"); a part with more than five such bars in a score gets one warning, at the first, that counts the bars. Inks that merely touch (less than 0.1 staff space into each other) are not reported, and a moved grace note is not judged. It needs the score laid out, so it is not among the checks run on every keystroke: `lysc check` lays out each score that moves a note once more for it, and the editor shows it after the text has rested about two seconds. The output commands (`svg`, `png`, …) do not print it. No picture changes.
- **A choir's alto and bass were handed to the singing engine with words missing, and NEUTRINO refused them** (owner's report 2026-11-13: "alt is not sung (Failed to load phrase data); its instrument plays", on a vocal score):
  - **A part on a `condensedStaff` sings the words it sings on a staff of its own.** In a score that shows `condensedStaff { sop alt }`, a `singer` line on the alto (or on the bass of `{ ten bas }`) lost the first word of every section that opens with a key or a meter change, the rest of that bar's words stood one note late and its last word was gone — so a phrase began on a note with no syllable. The page had the same fault for a score that shows a part twice, `condensedStaff { sop alt }  staff alt`: the part's own staff drew no key signature and no meter where a section changed them, and the words under it stood a note late. The other scores of the same file were sung correctly.
  - **A phrase never begins with a note that has no syllable.** A held syllable may run through a breath (`Ah __` over notes with an `@breath` or an `@caesura` inside): the note after the breath now sings the vowel of the syllable again — Japanese the last mora's vowel (か → あ, きょ → お, ん stays ん), other languages the same syllable — where it was sent as a continuation with nothing to continue. The rest of a held syllable after a staccato note is sung too (it was dropped, the cut reading as a rest). A note after a rest with no words is still not sung.
  - **An elision is sung by a Japanese voice**: `ろ~う` (printed ろ‿う) is sent as ろう, both kana on the one note; it was sent with its tie and warned "not kana".
  - **`lysc wav --singer` says which line, what happened and where**: `alt (singer female "neutrino/REINA" on alt, line 54) is not sung: NEUTRINO could not make a phrase out of the notes it was given (…). Its instrument plays instead. The engine said: Failed to load phrase data` — the engine's own words last, and a message Lily# does not know shown as it is. The "not kana" warning names the line, section and bar of the first such syllable.
- **`break`, `noBreak`, `pageBreak` and `noPageBreak` may be written in a `chords` track, and a break written in any part breaks the score** (owner's decisions 2026-11-13):
  - **In a `chords NAME { … }` track** the four words stand at a bar line and mean what they mean in a part's music, a break after the bar: after the bar's chords (`C | F break | G |`) or before the next bar's (`C | F | break G |`). A lead sheet's line and page breaks can now be written where its chords are; until now the words were an error there (LYS1028) and only a `form` could carry them. Inside a bar, with chords on both sides (`C break F |`), is an error that says where to write it (**LYS1069**) — the break that splits a bar is a part's music's. A `lyrics` track takes none of them.
  - **A break written in any part is honoured.** The page read `break` / `pageBreak` (and `noBreak` / `noPageBreak`) from the score's first staff alone, and one written in a second or third part was dropped without a word (found by evaluation 4's chamber piece). Every part's are read now, and every chords track's — those of a part or track the score being drawn does not show too, so a full score, a part sheet and a lead sheet of one piece break at the same bar lines. **This moves the pages of a file that has such a word in a part other than its first**: it now breaks there.
  - **`break` in one place and `noBreak` in another at the same bar line** (or `pageBreak` against `noPageBreak`): the break wins, and a warning at the `noBreak` names both places (**LYS4077**).
  - `lysc layout` lists the breaks, and the LilyPond export writes each word once: a part's in its music, a placed chords track's in its `\chordmode`, and those of a part or track the score does not show in a silent `\new Devnull` stream beside the staves. `paper { breaksOnly }` and `--set measuresPerSystem=N` decide as before. MusicXML (which writes no system breaks) and the MIDI are unchanged. A part the score does not show that writes one of the four words is now read with it for that score's bar lines as well, as a part with a repeat always was (its `||` or `|.` reaches the score).

- **Found writing four more large scores (evaluation 4)** — three decisions of the owner's (2026-11-13) and the engraving that followed:
  - **Chord symbols print in the common jazz spelling** (owner's decision; until now LilyPond's Ignatzek names). The highest unaltered extension names a seventh chord (`C13(b9)` prints C13(♭9), not C7♭9add13; `C7add13` prints C13); a major seventh is the triangle and its number (C△7, C△9, C△13 — C△ until now); the alterations ♭5 ♯5 ♭9 ♯9 ♯11 ♭13 stand in ascending order in one pair of parentheses (`C7(#9, b13)` prints C7(♯9♭13), not C7♯9add♭13; `C7-9` prints C7(♭9); `Bbmaj7(#11)` prints B♭△7(♯11)); `add` is said only of a chord with no seventh (Cadd9, Cm(add9), `Cadd2` prints Cadd2, not Csus2add3); a sixth with a ninth is the 6/9 chord (`F6(9)` prints F6/9, not F6add9 — its slash stands in the raised run, a slash bass is a note letter: F6/9/A — and `F6/9` is read back). `C°`, `C+`, `Cø`, `C°7`, `Calt`, `C5` and the sus names are unchanged; under `chordQualities words` the half-diminished seventh is Cm7(♭5). One rule set names the registered qualities and the assembled ones. The notes a chord plays, its MusicXML kind and degrees and its diagram did not change (the kind's `text` is the new suffix); the LilyPond export still prints LilyPond's own names.
  - **A slide stays on one string on a bass tab too** (owner's decision, the one change to the frozen bass fingering): both notes of a `@slide` / `@glissando` are fretted on one string wherever a string plays both — on a five-string bass `d,8@slide f,4` was the B string's 3 to the E string's 1 in one bar and 3 to 6 in an identical one. A slide no string can hold keeps the strings it had and warns (**LYS5005**), on guitar and bass. A bass tab with no slide is unchanged, note for note.
  - **Una corda and sostenuto are told apart from the sustain pedal** (owner's decision): under the default `pedal bracket` all three drew the same unlabelled bracket. The bracket is now the sustain pedal's alone; an `@unaCorda` span prints "una corda" … "tre corde" and a `@sostenuto` span "Sost. Ped." and then its line (LilyPond's own defaults and strings for the two), on rows that clear each other and the lines when several pedals are down. `pedal text` and `pedal mixed` style all three alike, as before. **The MIDI plays all three** — sostenuto on controller 66 and una corda on 67 were not played at all (sustain stays 64) — MusicXML writes the una corda's `<sound soft-pedal="yes|no"/>` beside its words and the sostenuto's own line and sign, and the LilyPond export sets the three pedal styles to the page's.
  - **A chords row between two staves no longer sends the lower staff's lines into the upper staff**: in `score { staff v  chords h  staff g }` the guitar's let ring, barre and palm-mute lines — and a `@rit`, a text written `.up`, a fermata — were drawn over the row, inside the staff above, while the room made for them under the row stood empty. They stand between their own staff and the row. And two such lines over the same notes (a barre and a let ring) were given the room of one, so a chords row over the staff was printed through the upper line, at the top of a score too; the row now clears both.
  - **A hairpin above a staff clears a high slur**: on a sung part, where the dynamics stand above the staff, a crescendo over an up-stemmed triplet was drawn through the phrasing slur over the same notes. The slur climbs over the triplet's number, and the room kept for it was the room of a slur that did not, 1.5 staff-spaces lower — so everything placed outside the staff on that side (a hairpin, a dynamic, a text, a mark, and below the staff under a down-stemmed triplet too) was placed against the low one, and so was the distance to the next staff. The slur that is reserved is the slur that is drawn. A score with no slur over a tuplet number on the slur's side is unchanged.
  - **A dead grace note is a cross on the tab**: `grace { g16@dead b@dead }` printed 0 0 (a `@notehead(cross)` grace keeps its number, as a full-size note does).
  - **`@scoop` and `@plop` have room before the note**: the curve was drawn and never spaced for, so a rest before a scooped note stood inside it and a scoop on a line's first note ran into the time signature ("C" read as cut time). The note's column keeps the curve's room — after a rest, a note, a bar line and the time signature. (Lily#'s own marks: LilyPond has no scoop or plop.)
  - **`@fall` and `@doit` are not drawn into what follows on a tight line**: the curve keeps a shortest length, and where the line was compressed it ran into the rest or the head after it, and through the scoop of the next note. The note keeps that shortest curve clear, and a fall before a scooped or plopped note ends before the scoop. Where the line is not tight nothing moves (LilyPond keeps no room for its `\bendAfter`; this is the room its natural spacing already has).
  - **`condensedStaff`: the lower part's grace notes keep their stems down when the upper part has a `voice { } { }` somewhere**: the grace stems (and the dot column's and the grace's own reading of the voice) still went by the staff's voice count, so every grace of the second part pointed up for the whole piece.
  - **A `cue { }` is silent.** The part that only reads a cue played it, with its own sound — in the MIDI, the WAV, the preview and a sung voice — and a pitched cue written in a drum part (the horn figure a drummer reads) turned the kit's track into a piano's. A cue takes its time and sounds nothing; its dynamics and pedals are the quoted player's and change nothing in the part. MusicXML marks its notes and rests as cue notes (`<cue/>`, `<type size="cue">`), where it wrote them as the part's own, full size.
  - **More than fifteen pitched parts: the parts of one instrument share a MIDI channel.** Sixteen channels hold fifteen pitched sounds beside the kit; the sixteenth part on took a channel by chance, so a big band's bass played with the first alto's sound (or the alto with the bass's). Every different sound now gets a channel first, the channels left over go to the parts in order, and a part that finds none shares its own instrument's (two altos, four trumpets, the piano's two hands) — no channel is given two sounds while the sounds fit, and nothing is warned. A score of more than fifteen DIFFERENT sounds plays the nearest two as one, and one warning names the parts. Up to fifteen pitched parts nothing changes. The preview plays the same channels. (A second MIDI port was weighed and left: a player that reads one port would mix both.)
  - **`condensedStaff`: the marks stay on their notes in a bar that opens with a key, meter or clef change.** The staff takes one change at a moment, so the lower part's copy is taken out of its bar — and its dynamics, articulations, `@text`, hairpin ends, tuplet brackets, arpeggios and grace notes, addressed by their place in the bar, stood one note late: in every section whose header states a key, the alto's `@p` was under its second note and its `@staccato` on the third. A change only the lower part writes moved the UPPER part's marks one note early. Slurs, ties and beams were never affected.
  - **A tempo written before the piece's first note is the opening tempo.** `tempo "Slower" 4 = 80` at the head of a part's first bar, in a file that says `tempo 120`: the MIDI started at 80, the page printed ♩ = 120, and MusicXML opened at 120 and never said 80. It replaces the file's mark — words and count — as the first section's header tempo always did, on the page and in MusicXML.

- **Found writing four more large scores (evaluation 4)** (a big-band chart, a choral piece with piano, a chamber piece, a rock song) — the page's text:
  - **A ```` ```md end ```` text is printed on a score of two pages or more**: it was drawn only where the title is, on page 1, so a longer score printed its closing text on no page and said nothing. It stands under the last system of the last page, in the SVG, the PDF and the PNG, with or without a written `pageBreak`, the file's text or a score's own. A closing text the last page has no room for — it and the last system are taller than the paper — now takes a page of its own after the music, where it used to press that system up into the top margin; a text taller than the paper itself still runs off its page (a text is not broken over pages), and the warning says that it is the text.
  - **Two fences for one place may have different shapes**: ```` ```md box ```` with a note and, under it, ```` ```md center ```` with a dedication. Each fence is a block set as its own opening line says (`box`, `center`, `xMargin`, `yMargin`), the blocks stand in written order with the upper one's white below and the lower one's white above between them, and the LilyPond export writes each. A shape word on a second fence was an error (LYS4057). Two fences that write no shape word are one text as before, the second its next paragraph (a fence that writes only `xMargin 0` is such a fence too: it is what writing none is); a plain fence after a shaped one is now a plain block under it, no longer a paragraph inside the first one's box.
  - **No wide gap after a bold or italic Japanese run in a page text**: kana and kanji are not in the bundled text face, and a run of them in one style was drawn as one string by the machine's face — under a face with narrow kana it ended short of where the next piece began (2.9 staff spaces of white after seven bold characters). Each such character is now set at its own em square, in the PNG, the PDF and the SVG (one `<text>` a character), so a change of style leaves no gap; a face with narrow kana shows them evenly a little apart instead.
  - **A boxed text stands in the middle of its frame**: the frame was ruled around the line's box, which has two thirds of its height over the baseline, so one line of text — Japanese or capitals — had about 1.1 staff spaces of white over it and 1.7 under and looked high. The frame is now centred on the line's optical middle (0.37 em over the baseline): the same frame in the same place against the title and the music, the text 0.31 staff spaces lower in it. Several lines, a heading first or a list last are centred the same way, and the LilyPond export draws the same frame. A line of lower-case letters alone stands a little low of its ink's middle.
  - **A page text runs from the page's left margin to its right one** (owner's decision 2026-11-14): with no `xMargin` written, a ```` ```md ```` text and a ```` ```md box ```` frame — under the title or ```` ```md end ```` — stand on the page's margins, the edges of the poet's and the composer's lines, and a `center` text is centred under the title. To set a text on the staff instead, write the margin: `xMargin 15mm` is the first system's default indent.
  - **A swing tempo's equation no longer overprints the text under the title**: on a score of several staves the triplet bracket of `tempo … swing` stood over the first system without room — the systems were priced for the page with the metronome mark but not its swing equation, and the equation's own height left out the bracket's "3". The first system now clears whatever stands over it (a page text, the title) by the whole equation.
  - **Docs**: `docs/GRAMMAR_FOR_LLM.md` has a section *A text for the page* (where a fence may stand, the opening line's words, what is drawn, two fences, four backticks around a Lily# example in a Markdown file); its *Paper* section gives `staffSpace` (the staff's size), `systemsPerPage` and `measuresPerSystem` with an example — it said "There is no staff-size key"; its *Tablature* section no longer calls `@vibrato` a singer's mark on a fretted part.
  - **`<< … >>` under `octave absolute` is absolute**: `<< fis' a' d'' >>` drew fis' a'' d'''' — the members after the first were stacked on it as in relative mode, and their own marks counted from there. Every member is where it is written now, as a `<…>` chord's are, on the page, in MIDI, in MusicXML and in the LilyPond twin; the marks after `>>` move each. ⚠️ An absolute file that wrote its groups for the old reading (`<< c' e g >>` meaning C4 E4 G4) now sounds what it says (C4 E3 G3).
  - **`condensedStaff { sop alt }` keeps the lower part's stems down when the upper part has a `voice { } { }` somewhere**: one divisi bar in the first part made the second part the staff's third voice for the whole piece — stems up with the first part's, unison beams doubled, its rests above the staff. The voice directions go by part now (LilyPond's `<< \sop \\ \alt >>`), and a part's own `voice { } { }` is numbered from one again while it lasts.
  - **A group with no staff on a system prints no name there**: a `grandStaff` whose staves were all hidden (`removeEmpty all`) still drew its name, on top of the neighbouring staff's ("Marimba" over "Flute").
  - **Another part's rehearsal mark, tempo or double bar splits a compressed rest**: on a part sheet `R*13` was one "13" with the mark another part wrote at its fifth bar printed at the rest's end. The rest is cut at a rehearsal mark, a section label, a tempo, a segno/coda/D.S. mark, a volta's ends and a bar line other than the plain one, whoever wrote it — LilyPond's picture (4, the mark, 4, the tempo, 3, the double bar, 2).
  - **A pedal bracket continued after a system break stays under its own staff**: the continued portion was drawn under the whole system (on a lower staff's hairpin).
  - **`pedal mixed`: the line begins after its own word**: the line of `@sostenuto` and `@unaCorda` began at the sustain glyphs' clearance, through the right half of "Sost. Ped." and "una corda". Each line begins a staff space after its word, as LilyPond's does.
  - **A repeat played more than twice says so**: `|: A :|*4` prints "4×" over the closing repeat bar (its right edge on the bar line, stacked with the other marks above the staff), and MusicXML's backward repeat carries `times="4"`. It was engraved as an ordinary repeat. LilyPond prints nothing for `\repeat volta 4`, so the twin's page has no count.
  - **Tab: a repeated chord keeps its strings**: `<bes,\6 f\5 bes\4>4 q` (and a bare duration) was 8-8-8 and then x-1-3-3 — the copy lost the string numbers and was fretted afresh. `q@dead` / `4@dead` mute the copy (an ordinary chord was drawn), and a tie into or out of a chord hides the held fret numbers on the tab as a tie between two notes does (in parentheses after a line break).
  - **Tab: steadier frets**: a bar before a `%` is fretted as before the same bar written out (the `%` bar was read as a rest, and the same open-string bar came out 0 0 0 0 0 5 2 5); the two notes of a `@pullOff` / `@hammerOn` are put on one string; a `@finger` is not printed again over a tab whose staff stands beside it.

- `[engraving]` **A page's text draws headings and lists**: in a ```` ```md ```` text, `# Heading` is bold at the subtitle's size and `## Heading` bold one size smaller (deeper levels are drawn as `##`), with a line of white over a heading and a little under it; `- item` is a bullet list and `1. item` a numbered one. The marker hangs before the item and a long item's later lines stand under its words, not under the marker; a list indented under an item is nested, indented again, with a dash for its bullet; a numbered list counts on from the number its first item writes; items with no blank line between them follow line by line, and with one they stand a paragraph apart, as do two paragraphs of one item. Japanese in an item breaks between characters as in a paragraph. With `xMargin` and `box` a list wraps to the narrower width; with `center` a heading is centred and a list keeps its shape at the left edge. SVG, PDF, PNG and the preview draw them, the page makes room for them, and the LilyPond twin writes them (`\fontsize`, `\bold`, a marker box and `\hspace`). Until now both were read and reported as not drawn (LYS4058); the warning stays for tables, code blocks, block quotes, rules, images and HTML.

- `[engraving]` **A page's text takes margins, a centre and a box**: more words on the fence's opening line, after `md` and the optional `end`, in any order — ```` ```md box ````, ```` ```md end center ````, ```` ```md xMargin 20mm ````, ```` ```md xMargin 20mm 10mm yMargin 3 1 box ````. `xMargin LEFT [RIGHT]` is white at the text's left and right inside the line width (one length is both sides; `mm`, `cm`, `in` or bare staff spaces, as `paper { }` writes a length): the text is set that much narrower and begins that much further right. `yMargin TOP [BOTTOM]` is the white above and below the text (one length is both). **A text now keeps one staff space of white above and below by default** — a plain text stands that much further under the composer's line and that much further over the first system than LilyPond's own spacing puts a markup; `yMargin 0` is LilyPond's spacing, and at most 50 staff spaces are taken. The margin is part of the text's height on the page: where a fixed distance already holds more white (the 12 staff spaces from the last staff to an `end` text) nothing moves until the margin outgrows it. `center` centres each line in the text's width. `box` rules a thin frame around the whole text — LilyPond's `\box`, with a padding of one staff space so that a paragraph does not touch the rule; the frame stands on the side margins' edges, the text is set inside it, and the margin above and below is outside the frame, so the title, the systems and the page's foot keep clear of it. The text under the title and the `end` text each have their own words, at the top level and in a score's fence. SVG, PDF, PNG and the preview draw them; the LilyPond twin writes `\hspace`, `\fill-line`, `\box` and `\with-dimension`. A word that is none of these, a word written twice, a margin with no length, a negative length, an `xMargin` that leaves the text less than 10 staff spaces, or a `yMargin` over 50 are LYS4057. **Fixed** on the way: `lysc ly` wrote the file's text for a score that has a fence of its own; and in a PNG, a character the text's face lacks (Japanese, say) was drawn in the weight it was first seen in — the kana a regular paragraph shared with a bold heading above it came out bold.

- `[engraving]` **`layout { restStyle classical | z }`**: the quarter rest of an old print. `classical` draws it as a mirrored eighth rest, `z` as a z with a knob at each end (old French prints); `default`, the modern rest, stays the default. They are LilyPond's `Rest.style` words and its glyphs (`rests.2classical`, `rests.2z`), and only the quarter rest changes. The notes after the rest, its dots and a two-voice bar's rests are placed for the chosen glyph's own box, as LilyPond places them. The rest's value, the MIDI and the MusicXML are unchanged. `lysc --set restStyle=z` takes it too, the twin writes `\override Rest.style = #'z`, and a SMuFL music font draws its own `restQuarterOld` / `restQuarterZ` (OMR request 26).

- **Notation the evaluation asked for** (grammar evaluation 3: a string quartet, a guitar piece, a musical-theatre number and a Baroque cantata; spellings approved 2026-11-13):
  - **A change of figure over one held bass**: `a2@figuredBass(4, 3)`. A comma divides the note's length into equal parts, one figure group each — 4 on the first quarter, 3 on the second; `@figuredBass(6 4, 5 3)` is two stacked groups, two commas are thirds. The later group stands at its moment inside the note and the bar is spaced for it, as LilyPond spaces `<4>4 <3>4` under `a2`. MusicXML gets one `<figured-bass>` a group with its `<duration>` (and reads them back as the comma form); the LilyPond twin writes figure-mode durations. Two `@figuredBass` on one note stay an error (LYS1067), which now names this form; the comma form on a grace note is LYS1068. **Changed**: a comma inside `@figuredBass(…)` used to say nothing (`6, 4` was `6 4`).
  - **Dashed and dotted slurs and ties**: `c4@slur(dashed)( d e f)` on the note where the slur begins, `c2@tie(dashed)~ c2` on the note whose tie it is (after a chord, all its ties); `dotted` is the other word, and `solid` writes the plain curve. The curve is the solid one's, cut into as many dashes as LilyPond's `\slurDashed` / `\slurDotted` / `\tieDashed` / `\tieDotted` draw, set evenly along the curve (LilyPond's crowd at the two ends). It sounds as the solid one. MusicXML carries `line-type` on the starting `<slur>` / `<tied>`, out and back in; the LilyPond twin writes `\once \slurDashed`. Another word is LYS4074; a note where no slur or tie begins is LYS4075. **A phrasing slur takes the same word on its opening mark**: `c4@phrasingSlur(dashed) d( e) f | g( a) b c@!phrasingSlur |`, `@phrasingSlur(dotted)`, a side after it (`@phrasingSlur(dashed).up`); the closing `@!phrasingSlur` is unchanged and the slurs inside stay solid. It is cut as a dashed slur is (LilyPond's `\phrasingSlurDashed` has the slur's dash-definition), on both sides of a line break; MusicXML carries `line-type` on the phrasing slur's `<slur>` (number 2), out and back in, and the twin writes `\once \phrasingSlurDashed` / `\once \phrasingSlurDotted`. Only a word written against the `(` is read: `c4@phrasingSlur( d e)` is still a phrasing slur and a slur.
  - **Editorial dynamics**: `@p(editorial)` prints the level in parentheses, "(p)", for every level (`@mf(editorial)`, `@sfz(editorial)`, with a side `@f(editorial).up`). The level stands where the plain one does, between italic text parentheses — the picture of LilyPond's manual, not `\parenthesize`'s small ones — and sounds as the plain level. The twin writes `make-dynamic-script`; MusicXML writes the level as `<dynamics>` with the two parentheses as `<words>` beside it (the `dynamics` element has no parentheses attribute) and reads them back as one. A hairpin or a niente takes none (LYS4076); any other `(` after a level is still a slur.
  - **Syllabic beaming for a sung part**: `part soprano { clef treble beaming syllabic }`. An automatic beam joins only the notes sung on one syllable and every note that starts a syllable keeps its own flag — the traditional vocal style. A syllable's notes are read off the music as LilyPond reads a melisma: the notes of a slur after its first, and a note tied into (the lyrics are not asked; a melisma written only as `_` takes a slur or a manual beam). A manual `[ ]` still joins what it brackets. MusicXML's beams follow; the LilyPond twin turns automatic beaming off on the staff and writes every beam by hand. The warning for an empty `c8[]` (LYS4016) now points here.
  - **Score-wide marks on part sheets**: a rehearsal mark (`@mark("A")`) and a tempo written inside ONE part's music are now printed by every score of the piece — on the sheet of a part that does not write them (`score violin2 { staff v2 }`) they were missing unless that part also wrote a repeat or a navigation mark. A `@rit` / `@accel` / `@rall` / `@textSpan("poco rit.")` of a part the sheet does not show is printed on a one-staff part sheet too, over that part's own notes, unless the part writes its own in that bar. The full score is as it was: the mark and the tempo once above the system, the rit. on the staff that writes it. (The page only: a part sheet's LilyPond twin and MusicXML carry the tempo as before, not yet the other part's mark or rit.)

- **Guitar marks the evaluation asked for** (grammar evaluation 3, a guitar piece; spellings approved 2026-11-13):
  - **Palm mute, let ring, barre**: `e,8@palmMute e, e, e,@!palmMute`, `@letRing … @!letRing`, `b,8@barre(7) fis b d'@!barre` (`@barre(7 half)` prints ½CVII). Each is its word — P.M., *let ring*, C and the fret as a Roman numeral — a dashed line to the last note it covers, and a hook at the end, above the staff and above a tab that stands alone. They are lines of their own: a palm mute runs under a barre and beside a `@rit`, each closed by its own name. A `@barre(N)` with no `@!barre` is one note's label; a barre with no fret or a fret outside 1–24 is an error (LYS4065). A palm mute plays each note half its length, a let ring holds each note to the end of the run; MusicXML takes them as words and a dashed bracket, the LilyPond twin as text spanners with a hook.
  - **`@vibrato` on a fretted instrument** draws the wavy line over the note, on the staff and the tab (a guitar, bass, ukulele, banjo or mandolin part; no numbers there, LYS4066). On other parts it is the singer's mark, as before.
  - **`@release`** lets a bend back: `a'4@bend(full)@release` is up and back within the note, `a'4@bend(full) a'4@release` the arrow down to the next note. With no bend before it it is an error (LYS4067). A bend and its release now reach MusicXML (`<bend>`, `<release/>`).
  - A pick stroke is written `@downBow` / `@upBow` — the same signs; no `@downStroke` was added.
  - **A tuning of your own**: write the open strings out, quoted, where a tuning word stands — `part gtr { instrument guitar  tuning "d, a, d g a d'" }` (DADGAD), or for one tab `tab "d, a, d g a d'" gtr`. From the highest string number (normally the lowest string) to string 1, each an absolute pitch name as a note is written, at the pitch the string sounds; 4 to 8 strings; a re-entrant tuning as it is strung (`"g' c' e' a'"`). The frets, the string numbers `\N`, the range checks (LYS5002, LYS5003, LYS1052), the part's chord shapes and diagrams (a shape of 8 characters is now a shape) and the LilyPond twin (`stringTunings = \stringTuning <…>`) follow the list. A bass part's strings are an octave below its written notes (`"d,, a,, d, g,"`), and a list with no string above `c` is fingered as a bass. A list that spells no tuning is an error (LYS4068) — until now a quoted value after `tuning` was taken in silence and the part fretted as a guitar.
  - **A tab's own capo**: `tab gtr capo 2` counts that tab's frets from fret 2 instead of from the file's `capo N` (`capo 0`: no capo on a tab of a capoed file; 0 to 11) — two guitars, one capoed, are `tab g1 capo 2` and `tab g2`. Only the tab's numbers change: the notes are written as they sound, the MIDI is the same, and the chord diagrams, the pressed chord names and "Capo N" at the head stay the file's (a tab whose own capo differs under a part that writes chord shapes warns, LYS4069). MusicXML writes the tab staff's `<capo>`, the LilyPond twin frets the tab from it. `staff gtr capo 2` is an error (LYS4069) that names the two spellings that do something: a staff shows its notes as they sound.
  - **Arrowed arpeggio**: `<c e g>2@arpeggio(up)` / `@arpeggio(down)` is the wavy line ending in an arrow head, at its top or its bottom — LilyPond's `\arpeggioArrowUp` / `\arpeggioArrowDown`, the same length and place as the plain line, on a staff, a tab and a single note; `@arpeggio(cross up)` / `(cross down)` puts the arrow on the one line through a grand staff. A bracket takes no direction (LYS1008). MusicXML takes it as `<arpeggiate direction="up|down">` and gives it back on import; the LilyPond twin sets `Arpeggio.arpeggio-direction` for that chord. (No arpeggio is rolled in the MIDI, so the arrow changes no sound.)
  - **Artificial harmonic**: `@harmonic` on a member of a chord — `<c' f'@harmonic>4` — draws that member with the open diamond head (LilyPond's `<c' f'\harmonic>`: open at every duration, at the stem's side, centred on a whole note, undotted), and no circle. For the three standard harmonics MIDI sounds the one pitch: the diamond a fourth above the stopped note two octaves above it, a fifth above an octave and a fifth, a major third above two octaves and a third; any other pair sounds as written. MusicXML writes the diamond and `<harmonic><artificial/>` on both notes, the twin `\harmonic`, and a tab the touched fret in angle brackets. `@harmonic` on a note or a whole chord stays the circle.
  - **Natural harmonic at a fret**: `e,4@harmonic(12)` on a fretted part — the open string's own note and the fret it is touched at (12, 7, 19, 5, 24, 4, 9, 16 or 3). The staff shows what it sounds with the harmonic head, the tab `⟨12⟩` on that string, and MIDI plays it; the twin is LilyPond's `\harmonicByFret #12 e,4\6`, MusicXML `<harmonic><natural/>` with the string and fret. A fret that is none (LYS4070), a part with no strings (LYS4071), a chord (LYS4072) and a note that is no open string of the part's tuning (LYS4073; under a `capo N` the capo's strings) are errors. A harmonic above the fretted range is not warned as an octave slip.
  - **The `.ly` twin says why it drops a bend**: `@bend(full)` and `@release` are named with the reason — LilyPond's bend spanner runs between two written notes — where it said "out of scope" and "not mapped".

- **A `singer` line nobody installed can sing is said, and its instrument plays**: a piece with `language latin` and `singer female on alto sings la` played with no voice on the alto, and nothing said why — no installed voice sings Latin. The compiler still knows nothing of what is installed (a plain `lysc check` says the same on every machine); Cantoria knows, and is asked where the user names it:
  - **`lysc check --singer <cantoria>`** (or `LILYSHARP_SINGER`; `--score NAME`, `--voice`) asks `cantoria plan` who would sing each singer line on this machine, without singing. A line with no singer is a warning at that line — `song.lys(19,1): warning: No installed voice can sing this line: no installed voice sings Latin (la); installed voices sing ja, en, zh, ko. The part's instrument plays instead.` — and the lines that have one are listed with their voice (`Singers:`), with a note where it is not the voice asked for. The exit code is the check's own.
  - **`lysc wav --singer`** asks the same before singing: such a line is one warning, the export goes on, and the part's instrument plays — for the whole part, or for the sections only that line sings. The voice the plan answers is the one sung with, so a line that says a gender alone is now sung by that gender's voice (it was the program's default, with a warning). A `cantoria` from before `plan` says so and sings as before.
  - **The editor** says it in a notification, once a session for each reason, with *How to Install a Voice* (it was a line of the status bar, gone in eight seconds), and never hands such a line to the engine: its part plays on its instrument, in Play, in an exported WAV / MP3 / MP4 and in a proposal's Play.
  - **In a part with several singer lines, the sections of the line that is not sung play on the instrument too** (the editor): with `singer aya … in Verse` sung and `singer bea … in Chorus` not — or a lead that sings and a harmony line nobody can sing alone in a section — the chorus was silent in Play and in the editor's exports, the verse's voice having taken the instrument's place. The playback's notes now say whose each section is (`W`, the voices' keys, in a part with several lines), and the editor leaves to the instrument a section all of whose singers are missing here — the answer `lysc wav --singer` already gave. A voice the engine failed to sing is treated the same.
- **Found writing four more large scores to try the grammar** (a string quartet, a guitar piece, a musical-theatre number, a cantata):
  - **A chords row no longer stretches a bar a section boundary splits (MIDI)**: `section X { m { c'4 d' e' | } chords h { C | } }` before `section Y { partial 4 … }` in 4/4 played the row's bar four beats long, so everything after it sounded a beat late (the page, and the same file without the row, were right). Where the parts end inside the row's last bar, the parts say how long the bar is, and the row's chord stops there.
  - **A `%` in one part of a `condensedStaff` no longer erases the other part's notes**: the sign took the staff's whole bar, the other part's slur and tuplet bracket left over an empty bar. Such a mark is written out — the bars it repeats, as notes — and the sign is drawn where every part of the staff that plays the section repeats the bar. (`combinedStaff` the same.)
  - **A `time` one part writes reaches a part that rests `R*N` before it**: the part was asked for the change N−1 bars late — "Measure duration 1/2 is less than time signature 5/8" on a correct bar, and in the MIDI and the LilyPond twin a bare `R` as long as the old meter's bar, every later note late and the next section's meter never stated. Also after a part's `%` bars.
  - **A part absent from a section with a `time none` bar rests every bar of it**: its unmetered padding bar was never closed, so the part was a bar short — every later bar a bar early, the staff ending early, and the words under another staff reported as having no note (LYS4001). MusicXML and the LilyPond twin rest that bar as long as it is played (they wrote a whole rest beside five quarters).
  - **A singer's staff rests bar for bar as her part is barred**: `singer tom … in Y` printed with `staff tom` rested the other sections as a count of whole bars, so a `time 2/4` inside one was not on his staff (four beats long in the MIDI, 4/4 never restored), and the short bar before a `partial` was a whole bar and a false LYS2022. A section with a meter change or a short bar is copied bar by bar; any other is still `R*N`.
  - **A section declared twice gathers the parts of both bodies**: `section A { p { … } }` and, further down, `section A { q { … } }` drew q as empty bars and said nothing, while the MIDI, the MusicXML and the LilyPond twin played q. The page gathers too (the same part written twice in one section is still LYS7001).
  - **A figured-bass sharp on a row of its own is a figure**: `@figuredBass(7 #)`, `(5 #)`, `(7 5 #)` printed 7, 5 and 7/5 with no sharp and no warning, in MusicXML and the LilyPond twin too. `#` with no digit after it is the sharp alone at any row (`<figure>` with only a `<prefix>`, `<7 _+>`), and reads back from MusicXML. A figure group that is not read (`6+`, `b7`, `6 b`, `7!` …) is told what is: the accepted vocabulary, which GRAMMAR_FOR_LLM.md now writes down.
  - **`@vibrato` on a part nobody sings warns** (LYS1008): it is a singer's mark, performed by a singing voice, and on an instrument it was accepted and did nothing; the message names `@text("vib.")` for the word on the page. `@slide`, undocumented, is the glissando's line under a guitarist's name: documented, and the LilyPond twin writes it (it wrote nothing).
  - **A tab under a capo counts its frets from the capo**: with `capo 2`, `diagram(D x32010)` drew x32010 and the tab under it x54232, and an open low E printed fret 0 — behind the capo — under "Capo 2". Notes are written at the pitch they sound, like the chords (the staff and the MIDI are what is written); the tab's 0 is now the capo, as the diagram's is, in MusicXML too (whose `<capo>` the tab's part now carries) and in the LilyPond twin (it transposes the `TabStaff`; a tab shift that is not a whole octave used to be a warning there). A note below the capo on every string is said by name — `E2 cannot be played with the capo on fret 2 …` (LYS5002) — and left off the tab. A bass's tab ignores the capo. The capo is the file's; one of a part's own is on the roadmap.
  - **A chord member below the tab's lowest string is left off the tab**, as LYS5002 says and as a single note is: it was printed as fret 0 of the lowest string, over the member that string plays.
  - **A retuned part's range is its own strings** (LYS1052): `instrument guitar  tuning guitarDropD` warned that its open sixth string, D2, was below the range of the Guitar. The low end is the tuning's lowest string, and the top moves with its highest.
  - **A glissando keeps its two notes on one string** in a tab, where one string plays both: `cis'4@glissando fis'` was fretted on two strings, the slide's line drawn between them. A written `\N` still decides; notes with no slide are chosen as before. (A slur does not hold a string: owner's decision 2026-10-25.)
  - **`@notehead(…)` on a chord member** styles that head: `<c' f'@notehead(diamond)>2` — a stopped note and the touched fourth over it — drew two ordinary heads. MusicXML writes the member's `<notehead>` (and a chord's own, which it left out), the LilyPond twin a `\tweak style`.
  - **`chordShapes` takes a parenthesised alteration**: `chordShapes { A7(b9) x02323 }` was refused at the parentheses (LYS9103) that a chords row and `chord()` take.
  - **Messages**: `\7` on a six-string tab is told there is no such string, with the tuning's count (LYS5003; it passed in silence). `tab g tuning guitarDropD` is told where a tab's tuning stands (`tab guitarDropD g`, or the part's `tuning`) instead of "Undefined part: 'tuning'". A table shape that fails on another part's tuning (`G 320003` beside a drop-D part: "sounds F G B D, which is G7/F") names that part and tuning, and the entry that keeps the shape to one instrument (`G guitar 320003`); a shape is warned once, on the first tuning it fails on.
  - **A tempo stated again is printed once**: "Più mosso" written in the headers of two sections one after the other was printed twice. A section header's `tempo` that states again the tempo standing (the same words, count, unit, swing and `bare`) draws nothing and sends nothing — the page, the MIDI, MusicXML and the LilyPond twin — as a `key`, `time` or `clef` that changes nothing; `tempo! …` draws it anyway. A tempo of words alone and a tempo in the music are always drawn.
  - **Two parts of a `condensedStaff` with different dynamics take a side each**: `@mf` in one part over `@p` in the other at the same moment were printed on one spot ("mpf"), and a crescendo through a diminuendo. The upper part's level and hairpin stand above the staff, the lower part's below — LilyPond's `\dynamicUp` on the upper voice. What the two share is still printed once, and a side the writer chose is kept.
  - **A second `@figuredBass` on one note is an error** (LYS1067): `a2@figuredBass(4)@figuredBass(3)` drew both groups on one spot, and MusicXML and the LilyPond twin kept the first alone. The message says how a change of figure over a held bass is written — two tied notes with a figure each, `a4@figuredBass(4)~ a4@figuredBass(3)`. (A figure at the middle of a note is not drawn: ROADMAP.)
  - **Four marks printed on others**: words above a staff (`@text("Vamp (repeat till ready)").up`, a word over a cue) were printed through the names of the chords row over it, and a "pp" under one staff over the "arco" on the staff beneath — words above a staff were reserved as a small box at their middle; a bend's "½" stood inside the chord diagram over it (the bend-up was in no profile the row is spaced off); a form's "D.C. al Fine" was printed through the figures under the continuo's last note. Each stands clear.
  - **`lysc review` counts the page's bars, follows the form's jumps and asks the instrument**: a 61-bar quartet was "78 bars" and `c''1 | R*3 | c''1 |` three — the bar lines it counts lacked the ones inside an `R*N` and held ones no bar has (below); where a form plays a section again the count says it is the played one. A da capo piece (`form { Recit A fine B dc al fine }`) is "Form: Recit A B Recit A" and ends at the Fine, where it was told that it ends in B's key. A part that rests under a direction or a meter change (`r1@text("JON (spoken): …").up`, `time 2/4 R`) does not "begin" there ("no level until A" with `@mp` on its first note); a closing chord is the last one, not the one a fermata holds before it; a chorus under a soloist the score stacks over it (the women under a baritone) does not "cross" him; an acoustic guitar's, ukulele's, banjo's or mandolin's open chords are not "mud" (a distorted guitar's low thirds still are); an ossia part and a staff of cues are not asked for an instrument or dynamics, nor a harpsichord for dynamics; a pianist whose staff restates the chords row is not told what "a guitarist reads".
  - **A part with a `repeat tremolo` hears another part's `time`** (MIDI, MusicXML, the LilyPond twin): the tremolo turned the part's bars away from the meters other parts write, so its bars were cut to the old meter. And **an empty bar under `time none`** beside another part's cadenza is as long as that cadenza (it cost a bar of the meter before, a bar line inside the cadenza).
  - **The documents say what the four writers could not find**: GRAMMAR_FOR_LLM.md has a *Tablature* section (asking for a tab, tunings and dropped tunings, how strings are chosen, `\N`, the capo, LYS5002 / LYS5003, which marks a tab draws), where an `ossia` is written and where it then stands (above the staff written before it), an elision in the words (`ri~a`), the eleven clef words and what `clef baritone` is, chords on a bowed string (LYS1055 and the broken spellings that are clean), silence under `time none`, differing dynamics on a `condensedStaff`, a tuplet at a bar line, and that `@dead` is a single note's mark. SYNTAX_REFERENCE.md and GRAMMAR.md say the same, and both now have LYS1067.
  - **`@dead` on a chord mutes it**: `<c' e'@dead>4` and `<c' e'>4@dead` drew ordinary heads and fret numbers and said nothing. A member's `@dead` is that member's cross head and its × on a tab; the chord's is every member's. The LilyPond twin writes `<c' \deadNote e'>4` (it wrote a post-event LilyPond refuses). `@notehead(cross)` still leaves the tab's number, as LilyPond's `\override NoteHead.style` does.
  - **An ossia is silent** (MIDI, audio): the alternative reading sounded together with the staff it is an alternative to. A part the score shows only as an `ossia` no longer plays; the bare row plays it where that is wanted (`staff solo  ossia alt  alt`). **A bar rest `R` in an ossia part** outside the bars the ossia prints is not drawn (it floated over the staff below with no lines under it). **`ossia bass alt`** places the ossia's notes under the bass clef, as `staff bass alt` does — the clef word was read and had no effect.
  - **A VOCALOID file sings an elision whole**: `きょ~う` under one note was written with the first syllable's phonemes alone (`k' o`); the note carries both (`k' o M`), and its lyric is the two syllables without the undertie.
  - **`c8[]` is said** (LYS4016): a manual beam opened and closed on one note groups nothing, and the note was beamed with its neighbours without a word. The message says what a manual beam is (`c8[ d8 e8]`).
  - **A rolled or plucked triple stop no longer warns** (LYS1055): a bowed string's chord of three or four notes marked `@arpeggio` or `@snapPizz`, or standing after `@text("pizz.")` (until `@text("arco")`), is not bowed at once and is playable as written. A plain one still warns, and the message names `@arpeggio`.
  - **A tab's arpeggio line stands clear of the rest before it**: on a tab drawn with its rhythm, a quarter rest ran into the wavy line of the chord after it (the line is set from the note column, the tab's rest and digits half a head right of it). The column before keeps the difference.
  - **A text spanner's label stands under the chord row over it**: `b4@textSpan("CVII") … b'@!textSpan`, a span ending on its highest note, printed the label into the chord diagram (or the chord name) above the staff — the room kept for it stopped at that note's left edge, the line ends over its centre. It clears the row by what any other mark does.
  - **`lysc png` on an empty file** writes its blank image and exits 0, as `svg`, `midi`, `xml` and `ly` write their empty files; it printed "Error: Dispose first (with SeparatePages set)".
- **Leftovers of the same evaluation**:
  - **A VOCALOID file has one voice**: a part with `voice { } { }` went to `.vsqx` with the second voice's notes after the first's — a held note a bar long — and every later note that much late. The line is the voice the words stand on (the first, or the named voice a `lyrics … on NAME` row sings), as the voice Cantoria sings is. (The other exports were checked for the empty bar after a voice span: VSQX had it, through the MusicXML it is built on.)
  - **The LilyPond twin has the empty bar after a voice span too**: `voice { c'1 | } { e'1 | } | d'1` wrote no spacer for the bar the second bar line opens, a bar short of the page — the last of the three exports to get it.
  - **The bar line after a drum chart confirms the bar its lines closed**: `drums { { cymr4 cymr cymr cymr | } { r4 hhp r hhp | } } | % |` is the three bars the same chart of one-bar phrases is. The section was counted a bar too long (LYS2007) and every other part padded by a bar; a chart drawn a voice a line drew the empty bar too. A `voice { … | } { … | } |` span is unchanged: its bar lines are the staff's own.
  - **`bare` is offered after a tempo's feel word**: `tempo "Swing" 4 = 120 swing ` lists `bare` beside `8` and `16` (not after `tempo swing`, which has no count to hide).
  - **Stepping the opening of a run of marks renames its end**: on `c'8@staccato d' e' f'@!staccato` the step keys make `@tenuto … @!tenuto` in one edit, where `@!staccato` was left ending nothing. A run's opening steps along the marks that may run (staccatissimo, staccato, tenuto; accent, marcato); the end follows its opening and is not stepped.
  - **A hidden tempo count comes back from MusicXML**: words with a sound and no metronome are read as `tempo "Tempo I" 4 = 92 bare`, where they were `tempo 92` and a `@text` (the count comes back as the quarter's). Italic words with a sound stay text.
  - **A lead sheet's LilyPond file plays a hidden count**: its timing track wrote `\tempo "Tempo I"` alone; it writes the count with `tempoHideNote`, at the opening and at a section's head.
  - **A cross-staff arpeggio comes back from MusicXML**: the shared `number` on both staves is read as `@arpeggio(cross)` on the upper staff and nothing below, where it was a plain `@arpeggio` on each.
  - **A plain `@arpeggio` on a single note is drawn**: the wavy line (or, with `(bracket)`, the bracket) one head tall, as LilyPond draws it — it drew nothing and said nothing. MusicXML writes and reads it.
  - **The notes of a warning about a singer's staff point into the file**: LYS2007's "note:" lines about `the staff of singer 'carol'` pointed at lines past the file's end (the part Lily# writes after it); they point at the singer's name on the line that made it.
  - **The bar line after a voice span is a bar of silence in the MIDI**: in `voice { c'1 | } { e'1 | } | d'1 |` the span's own bar line and the one after it are a pair, an empty bar on the page — and the MIDI played none, so the part sounded a bar ahead of its page and of the other parts from there. It rests that bar. A drum chart, a phrase and a plain `| |` were right and are unchanged.
  - **A tempo's words go to MusicXML with its count, and come back**: `tempo "Andante" 4 = 88` was exported as the metronome alone; it is the words and the metronome in one direction, at the opening, at a section's head and in the music. Read back — from Lily#'s file or another program's "Andante ♩ = 88" — it is `tempo "Andante" 4 = 88`, where the words came back as a `@text` (the count comes back as the quarter's). Italic words stay text.
  - **An arpeggio bracket comes back from MusicXML**: `<non-arpeggiate>` is read as `@arpeggio(bracket)` on its chord, and one bracket through both staves as `@arpeggio(cross bracket)` on the upper staff and nothing below. It was not read.
  - **The bar line after a voice span is a bar in MusicXML**: `voice { c'1 | } { e'1 | } | d'1 | g'1 |` was written as three measures for the page's four; the empty bar is a measure of rest, as a plain `| |` is, and the file read back has the page's bars. The other way round, the bar line after a phrase that ends in its own (`phrase p { c'1 | }`, then `p | d'1 |`) confirms that bar: a bar of rest the page does not draw was written after it.
  - **A tempo of words alone goes to MusicXML, and comes back**: `tempo "Largo"` and `tempo "a tempo"` — at the opening, at a section's head and in the music — wrote nothing. They are bold words above the staff with no metronome and no sound, and such words are read back as `tempo "Largo"` (from another program's file too; plain or italic words stay `@text`).
  - **A single note's arpeggio bracket goes to MusicXML, and comes back**: `c'2@arpeggio(bracket)` wrote nothing; the note carries both ends of the bracket (`<non-arpeggiate>` top and bottom), and reads back as written. The same for a chord of one note and for `@arpeggio(cross bracket)` with nothing below it.
- **A pickup survives a .mid**: Lily# writes an upbeat as a short bar of its own before the meter (`1/4`, then `3/4`), as a .mid says one, and `lysc import` reads such an opening as `partial`. A piece with an upbeat came back with every bar line a beat early.
- **Four things those scores asked for**:
  - **A tempo whose count is played and not printed**: `tempo "Tempo I" 4 = 92 bare` sounds at 92 and prints the words alone — no metronome equation, no parentheses — at the top level, in a section header and in the music. `bare` is the word a tuplet takes for "no number, no bracket". It needs words and a count (LYS0044, a warning, otherwise). LilyPond gets `tempoHideNote`, MusicXML the words with the sound.
  - **A mark over a run of notes**: `c'8@staccato d' e' f'@!staccato` — the end on the last note, as `@8va … @!8va` — puts the mark on every note and chord from the first to the last, drawn and played on each as if written there. For `@staccato`, `@staccatissimo`, `@tenuto`, `@accent`, `@marcato`; a mark with no end stays one note's. Rests carry nothing; a run closes in the music it opens in (one part in one section, a phrase, a voice), and an end with no opening is an error (LYS4018). MIDI, MusicXML and LilyPond get the mark on each note.
  - **An accidental on an ornament**: `c''2@trill(sharp)`, `@trill(flat)`, `@trill(natural)` draw the small accidental above the sign; the same on `@turn`, `@reverseTurn`, `@mordent`, `@prall`, `@pralltriller`. Another word is reported with the three (LYS1008). MusicXML writes and reads it as the ornament's `<accidental-mark>`; LilyPond gets a small markup over the ornament. Ornaments are not played, so the sound is as before.
  - **An arpeggio across both staves of a grand staff**: `<c' e' g'>2@arpeggio(cross)` on the upper staff's chord (or single note) draws one wavy line down through the chord or note that begins at the same moment on the staff below it in the same `grandStaff`; the lower staff writes nothing. The line stands left of both chords' accidentals and follows the distance between the staves. `@arpeggio(cross bracket)` is one bracket across both. With nothing to run down to — no grand staff, no staff below, or a rest, a held note or another rhythm there — it is drawn on its own chord and a warning says which (LYS4064). LilyPond gets `connectArpeggios` set once at the chord and `\arpeggio` on both staves; MusicXML gets `<arpeggiate>` on the notes of both staves with one number. The sound is as before (arpeggios are not rolled).
- **Found writing four large scores to try the grammar** (an orchestral movement, a piano piece, a band chart, an anthem):
  - **A group of one staff still places its staff**: `score { staffGroup { staff fl }  staffGroup { staff vn  staff vc } }` neither drew nor played the flute, and said nothing. The staff stands ungrouped (a bracket needs two staves, as in LilyPond).
  - **A bare `R` lasts the pickup the other parts play**: `partial 4 … b { R | … }` beside a part's upbeat warned "lasts 1/4 but part 'b' has 1".
  - **A phrase in a section with a pickup is judged as its notes written out are**: `partial 4  m { up d'2. | }`, the phrase opening with the upbeat, warned that the "pickup" was too long (LYS2002); a second phrase after it was held to the pickup too; and a phrase ending the section with the rest of the pickup was a short bar (LYS2001).
  - **A percent mark after a bar that is a phrase**: `riff | % | % |`, the one-bar phrase the composing guide asks for, was "This bar is 0 long, and '%' repeats it". It repeats the bar. Two phrases before one mark with no bar line between them say so (LYS1049), and two drum charts there make the section a bar longer than its other parts, which is now said (LYS2007) — it was counted as one bar and only a later section's words were warned of.
  - **The words of a section the form does not play are not set**: they stood from bar 1, over the words sung there, and were warned of.
  - **A singer's staff rests a pickup as its part does**: a section the singer does not sing, opening with a pickup, was written `R*5` — four quarter rests, then empty bars. It is `R | R*4`.
  - **A key changed in only some parts of a section is said** (LYS2023, a warning): a `key` in the music is that part's alone, so a change written in one part of twelve left eleven in the old key in silence.
  - **A mark on a phrase's name says what to write**: `theme@mf` answered "'@' is not something a music block can hold" and "Undefined variable or phrase: 'mf'". It names the empty chord that carries the mark: `<>@mf theme`.
  - **Messages that name the spelling**: `@ped`, `@atempo` and a word such as `@dolce` say `@sustain`, `tempo "a tempo"` and `@text("dolce")`; `\times 2/3` says `tuplet 3/2 { … }`; an unclosed `@8va` says its end goes on the last note the bracket covers (it said "the first note back at written pitch", against the grammar). The grammar for AI writers now has nested groups, the pedal carried across sections, words-only tempos and fingering on a single note, which worked and were not written down.
  - **`instrument timpani`, `organ-right`, `organ-left`, `organ-pedal`, and `language latin`**: the timpani and the organ had a clef and a quoted sound and no range check; Latin words were refused as no language. (No voice Cantoria drives sings Latin yet: it is for the page.)
  - **Three marks drawn through others**: "D.S. al Coda" under a system stood on the sustain pedal's bracket; a dynamic under a stemless note with tremolo strokes (`d1:32@pp`) was printed on the strokes; a fermata on a `chord(…)` item was drawn through the chord row above it. Each stands clear. An ottava bracket ending on a dotted or open note now hooks past the dot, as LilyPond's does (it ended a head's width early).
  - **Smaller things the same scores met**: a `condensedStaff` printed a dynamic both its parts write twice (and drew their shared hairpin twice over) — once now; a part silent in a section went to MusicXML with full-bar rests in the section's short bars, so the file came back with "parts will not align" — it rests as long as the others play; `barNumbers every N` printed "0" over a pickup; `lysc review` called a choir with a church organ a band and did not count a written `@breath` as a place to breathe; a warning named a singer's staff by its internal name (`carol__0`); a run of one stray character (`--------`) was an error a character; and "D.S. al Coda" stood on a text-style pedal's release star.
  - **A section's last bar is of the meter its music writes**: a 3/4 section whose music goes into `time 4/4` and ends three beats into a bar "ended on a whole bar" (LYS2022), and the pickup it left room for was refused.
- **A MIDI file is imported**: `lysc import song.mid`, and the editor's **Import MusicXML or MIDI…** (the command palette, or a right-click on a `.mid` in the Explorer). The notes, meters, tempos and key signatures are kept as stated, with each track's name, sound (`midiInstrument`), words (`lyrics`) and — as Lily#'s own .mid names it — its voice (`singer`); channel 10 is a drum part. A .mid is a performance, so the rest is a reading, said in the report where it changes the music: onsets and ends go to sixteenths and triplet eighths (a played file is quantized), a part is two voices at most, and the spelling, the clefs and a key the file does not state are worked out. Dynamics, the pedal, pitch bends, pickups and repeats are not read.
- **A .mid states its keys and its hyphens**: key-signature events on the first track (the major of each key), and a syllable that goes on in the next ends in a hyphen (`Morn-` `ing`).
- **A drum chord is one item in the bar count**: `<bd hh>4 <bd hh>4 <bd hh>4 <bd hh>4` beside another part's whole bar warned that the kit's measure "lasts 3" — the chord's members, drum notes themselves, were counted beside their chord.
- **A .mid says who sings, and writes each word once**: the words were lyric events on the first track whichever part sang them, every lyrics row of the score wrote its own (a score with the words, a singer's words and the note names under one tune wrote three and four words on a note), a word with a reading wrote what is printed (`は[わ]` wrote は), a singer's harmony (`singer carol on lead up 3`, `octave -1`) was no note at all, and nothing said which voice sings. Each part's words are now on its own track, one a note, as sung; a singer who sings other notes than the part's is a track of its own, named as the singer is, with its notes and words; and a track a voice sings carries the voice as its instrument name (meta 0x04). A staff made of a singer's lines is named as the singer. Playback is unchanged — only the written file is. `with …` settings and `@vibrato` are not written (a .mid has no place for them).
- `[editor]` **How to Install a Voice**: where the editor says no singing voice is installed (the notice, and the first line of the list after `singer "`), the first button opens the steps for each engine on the site — what to download, where to unpack it, which Cantoria command to run — and **Lily#: Set Up a Singing Voice** does from the command palette. It took the place of "Get NEUTRINO", which led to one engine's site. The site's "Install a voice" is now those steps, VOICEVOX first, with the vocoder a DiffSinger voice may need.
- **`indent 0` still names the parts on the first system**: a score on a video's paper (`paper { indent 0 }`) printed the short names from the second system on and no name on the first — `indent 0` was read as "no long names" while `shortIndent 0` printed the short ones. The long names are printed, as LilyPond prints them, and the first system is indented as far as keeps them on the paper (not at all where they fit the margin). A score that names no part is as it was.
- **A singer's voice is hers on every line that sings its language**: `singer emi female "a/b" on alt in A` beside `singer emi female on sop down 3 in B` sang the second with the default female voice — the gender written again stood in for the voice. The voice goes with the name; a line in another language (a Japanese verse, an English chorus) does not take it, for a voice is a voice of a language, and a line with no gender takes the singer's.
- **What cannot be so of one singer is said** (warnings): lines of one name with two genders, or two voices in one language (LYS4062), and a language the line's words are not in — `singer taro english on him` where his words are Japanese (LYS4063).
- **`sings hum` and `sings solfege` are not asked of the part**: on a part that names its words they warned that the part "does not list lyrics 'hum'" and said to add it, which is an error. Words made from the notes are no track for a part to list; `lyrics solfege` under such a staff is silent too.
- **What of the part a singer sings is said in any order**: `singer yui female on lead in Chorus up 3` was refused — `up` / `down`, `octave` and `in` had to come in that order. Each is said once, in whatever order. A slip of order elsewhere is said as what it is: `singer alice "a/b" female on lead` says the gender comes before the voice's name, a second gender or language says a line has one, and an `on` or `sings` after the place words says where it belongs.
- **A named singer's line in a score replaces that singer alone**: a score's own singer lines took the place of every top-level line for their part, so changing one singer there (alice sings the note names in the practice score) meant writing the others again. The file's other singers go on. A line with no name replaces every line for its part, as before.
- **Three faults found writing scores to try the singer grammar**: on the staff a score prints for her, a singer who sings a verse in Japanese and a chorus in English sang both as the first language — she sings each in its own; `with breathiness 2 in Chorus` made `in` a setting of the voice and sang every section — a place word after `with` is an error (LYS4059); `singer aya` and nothing more was "music at the top level" — it is a singer line that lacks its part (LYS4041).
- `[editor]` **The step keys after a singer line's `on` write a part where there is none**, the first the file declares; and a singer line whose `on` ends its line no longer takes the next line's first word for its part.
- **A singer line says its part before its words, and `sings` only where the words must be named**: `singer alice female on lead in Verse` — the part's own words, or the ones in the singer's language — and `singer carol female on lead sings en up 3 in Chorus` to name them. Twice in a day the first was written and refused for its missing `sings`; it is the standard now. The older order, `singer … sings WORDS on PART`, is read as it was. A line with neither `on` nor `sings` is LYS4041.
- **A part may sing other words in other sections**: `singer alice female japanese sings on lead in Verse` beside `singer bob male sings on lead in Chorus` — a verse in Japanese and a chorus in English — was refused ("lead already sings jp"). One part sings one set of words in a section; each track's singer lines are their own voices, in their own language. Two sets of words in one section are still LYS4044, and the message says which section.
- **Of a part's several lyrics, a singer line that names none sings the ones in its language**: with `part lead { lyrics en  lyrics jp }`, `singer alice female sings on lead` was an error (which words?). It sings the one track in the singer's language — the file's, or the line's own, said as the gender is: `singer alice female japanese sings on lead`. The language narrows the voices the editor offers too. None or several tracks in that language is still LYS4054, and says the language it looked for.
- **A singer line that forgot its `sings` says so, once**: `singer alice female on lead in Verse` was read as music at the top level — eight errors, one underlining the comment above it, and three more at the score's singer staves. It is one error at the word where `sings` belongs.
- **`lyrics carol` for a singer who sings the note names prints the note names**: with `singer carol … sings solfege …`, the row of her words under her staff was empty — no track is written for words made from the notes.
- **A row under a singer's staff is not warned about**: `lyrics solfege` under `staff alice` said that "part alice__2" did not list it — the part Lily# makes of her lines, which the writer neither wrote nor can add a track to. Any row may stand under such a staff.
- **A section with no words is not sung on the vowel before it**: a Coda with notes and no words, right after the last chorus, was sung "u— u—" — the chorus's last syllable held on. A voice carries a vowel only as far as its section, or into a section that has words of its own; the wordless one is played by the part's instrument.
- **A score with singer lines of its own prints a singer by those lines**: a Japanese score that says `singer alice … sings jp …` printed alice's staff with the English words of the top level's lines. Her staff is made of the lines the score reads — its own, and the file's for the parts it writes none for.
- `[editor]` **A harmony can be written out as a part, for a voice and for an instrument**: on a named singer's line the light bulb offers "Write carol's notes out as a part" — a part called as the singer is, beside the part she sings, with her words as a track of her own, and her lines made one line that sings it; a score that printed her goes on printing her. "Lily#: Write a Harmony Part…" does the same for any part: it asks how far (a third, a sixth … above or below along the key, an octave), which sections and the new part's name, and writes it beside the part it follows, with a staff in the scores that show it. The notes are the ones a score prints for a singer; write them out where a third is not the note, and mend them.
- **A singer has a name, and a score prints what the singer sings**: `singer carol female sings on lead up 3 in Chorus` names the singer, and a score names her where it names a part or a track. `staff carol` is the staff of what she sings — the lead's notes of the Chorus a third above along the key, whole bars of rest where she does not sing — and `lyrics carol` the words she sings: `score { staff lead  lyrics words  staff carol }` puts her harmony under the lead, `score carol { staff carol  lyrics carol }` is her own sheet. A score prints what it says: the staff, the words, or both. The harmony's notes are written nowhere: the singer line knows them. Lines of one name are one singer, the voice said on one of them. A singer an octave down throughout is written in the treble clef an octave down. Such a score sings what it shows; the MIDI, the MusicXML and the LilyPond twin carry the staff too. A singer may not have a part's name (LYS4061), but for the part that is her own notes written out. What cannot be made is said at the score's item (LYS4060): a singer the score's own singer lines leave out, a line on one voice of a part, a moved line whose music calls a phrase.
- `[editor]` **The step keys walk a chord's shapes the other way**: Down is the next shape (up the neck), Up the one before; the hover says `Ctrl+Shift+↓ adds a chord diagram`.
- **Where nobody sings a section, the part's instrument plays it**: a part with a singer line is a voice, its instrument off — so `singer … in Chorus` alone left the verses silent. A section none of the part's voices sings is now played on its instrument, in the preview, in an exported WAV / MP3 / MP4, in a proposal's Play and in `lysc wav --singer`.
- **A video of a one-page score is that page, not the sheet**: an MP4 of a short song was the whole paper, white above and below the music. A score of one page now takes the page's own shape, cut under its music as the PNG is (the SVG already was); a score of several pages keeps the paper's.
- `[editor]` **"Name these words on the part"**: the part's own `lyrics NAME` is the standard place to say whose words they are — `part lead { instrument soprano  lyrics words }`, after which `singer female sings on lead` needs no name. On a singer line or a lyrics block's head whose part does not say it, the lightbulb writes it into the part's header; in a file written by part, with the header's properties before the first section. Files that say it only by a score's row or a singer line's `on` work as before.
- **`with transpose N` on a singer line is an error**, whatever engine sings: it moved the voice by semitones, out of the key (NEUTRINO's own transpose). The message says what to write — `up 3`, `down 6`, `octave -1` — and the setting reaches no voice, so an older Cantoria does not sing it either.
- **A singer line is the whole of its line**: `singer … on lead transpose 3` ended the singer line at `lead` and read the rest as the file's `transpose` — every note of the piece moved, and nothing was said. What else stands on a top-level singer line is now an error at the word (LYS4059), with what to write instead (`up 3`, `octave -1`); the settings list says the same of `with transpose`.
- **Who sings which sections, and a harmony, are written on the singer lines**: `singer "a/b" sings words on lead in Verse Bridge` sings only in those sections; `… up 3 in Chorus` comes in a third above, along the key, in the Chorus; `… octave -1` an octave below. Several lines on one part sing together — this section A sings, this one B, here C comes in above — and Lily# moves the notes, so every engine sings it alike. `up` / `down` take 2 to 15, a note outside the scale is answered with the scale's own note. The editor lists the words, their numbers and the sections after the part, and Ctrl+Shift+↑ / ↓ move the numbers. NEUTRINO's `transpose` setting is no longer offered: it moved every note by semitones whatever the key.
- **`with transpose 3` on a singer line is the voice's setting**: `transpose` is also Lily#'s own word, and the line took only plain names after `with` — it ended there with an error, and the rest was read as the file's `transpose`, which moved every note. Any word may now name a setting (the names are the engine's), so NEUTRINO's `transpose` is sung as written and its number steps under Ctrl+Shift+↑ / ↓.
- `[editor]` **A setting's number is begun from a list**: after `with transpose ` (and inside `@sing(transpose `) the editor lists values across what the voice takes — every semitone for `transpose`, about a dozen round steps for the others — opening at the one that changes nothing. Taking a setting's name from the list opens it. The step keys move the number finer from there.
- `[editor]` **A singer line's settings are listed alone**: after `singer "…" sings words on lead ` the list is `with`, and after `with ` the settings the voice takes — the file level's words (`part`, `section`, `title` …) no longer stand over them. The same inside a note's `@sing(…)`, where the music block's words stood among the settings.
- `[editor]` **The step keys on a singer line's `male` / `female` change it**: on `singer male sings words on lead`, Ctrl+Shift+↑ writes `female` and ↓ on `female` writes `male`; they stop there and do not go round. Also on a line that names a voice after it, where the keys on that word stepped the voice; in the name they still do.
- `[engraving]` **A score takes a text, written as Markdown**: at the top level, the lines between ```` ```md ```` and ```` ``` ```` are printed under the title — paragraphs, `**bold**`, `*italic*` — and ```` ```md end ```` prints them under the last system. Nothing between the fences is Lily#, so a brace or `//` there is only text. The lines break by themselves, Japanese between its characters. Inside `score { }` a fence replaces the file's text for that score, and an empty one leaves it out. Spaced as LilyPond spaces a markup before and after a score (measured on 2.26.0); `fonts { md … }` sets its face and size. A heading, a list, a table, a code block and an image are read and not drawn yet, and say so where they are written (LYS4058), as does a text written in a section.
- **The chat's chord tool answers what a band's guitar is asked for** (`lilysharp_chordVoicings`): `omitRoot: true` gives shapes without the root, which the bass plays; `fromFret` (as 5) gives shapes up the neck with no open string; `chords` takes a whole progression and answers one voicing each, the hand moving little between them. The answer names the tones it read the symbol as (`Bbmaj` is B♭ major seventh), writes each diagram as `@diagram( )` reads it (`diagram(xx-12-10-x-10)`), and puts a shape strummed across a muted string after the others, saying so.
- `[engraving]` **A staff with lyrics under it draws its dynamics and hairpins above it**, as vocal music is written: the words have the space below the staff to themselves. It is the staff with a `lyrics` row directly under it in the score; every other staff keeps them below. `@f.down` and `@cresc.down` send a mark back below, and a hairpin now takes `.up` / `.down` as a level does (`@cresc.up` was an error). A written side acts as LilyPond's `^` / `_` does, on any staff: it gives the mark's line its direction, and the marks after it on that line that write no side follow — in `c4@f.up@decresc … g@p` the `p` closing the hairpin now stands above with the `f`. The `.ly` writes `\dynamicUp` on such a staff, and MusicXML the placement it draws.
- `[engraving]` **Two voices' dynamics above one note stand as LilyPond's do**: the one whose letters start further left by the staff, the other close over it. They stood the other way round, two spaces apart.
- `[engraving]` **A hairpin stops at a dynamic written on the other side of the staff** (`c4@f.up@decresc`): it ran on to the note under it.
- `[editor]` **How a voice sings can be written on its singer line**: `singer "…" sings words on lead with breathiness 3 gender -0.2` — after `with`, a name and a value each, no commas, by the names the voice's own engine takes (a DiffSinger voice: breathiness, tension, energy, voicing, gender, velocity, as its model has them). The editor lists what the line's voice takes, with each one's range; a name the voice does not take is left out of the singing and said. Needs a Cantoria newer than 0.4.0.
- `[editor]` **A setting the voice does not take is marked where it is written** (the VS Code extension asks the voice's engine what it takes): a name it does not have, a value out of range, a setting that cannot change inside the music.
- `[editor]` **The numbers of how a voice sings step under the step keys**: on a singer line's `with breathiness 3` or a note's `@sing(breathiness 3)`, Ctrl+Shift+↑ / ↓ move the number by one of its last written place (3 → 4, 0.2 → 0.3), ten of them on the octave pair; the sign follows across 0.
- `[editor]` **A singer line's settings are heard**: with the caret in the line's `with …`, and at each step of one of its numbers, the voice says its short phrase as the line has it sing (`with transpose 3` is heard three semitones up) — as a note or a voice is heard when it is clicked. Only the last of the values a step runs through is sung; not while the score plays. (VS Code extension, with Cantoria.)
- `[editor]` **…and inside the music, on a note**: `c4@sing(breathiness 6)` holds from that note on, as a dynamic does; `@sing(breathiness default)` gives it back to the singer line's value; `g2@sing(breathiness to 9)` arrives at the value with that note, gliding from the one before. The same names as after `with`, no commas; the editor lists the ones that can change inside the music.
- `[editor]` **The step keys on a `singer` line's `sings` walk the file's lyrics**: on `singer "…" sings words on lead`, with the caret on `sings` or on the name after it, Down is the next of the file's lyrics and Up the one before, then `hum` and `solfege`; the voice and the `on PART` stay. A line that sings the unnamed words (`sings on lead`) is given a name.
- `[editor]` **A `singer` line is written from lists**: the words taken after `sings` write ` on ` and open the list of parts (in the VS Code extension the voice taken before them writes ` sings ` and opens the list of lyrics). A line that already names its part keeps it when the words alone are changed.
- `[engraving]` **A hairpin carried over a line break stands in its own system**: the piece after the break was placed from where the staff stood in the system before. Under a chord-name row, whose height differs from system to system, a crescendo's second piece was drawn through the chord name (and into the lyrics above) instead of on the line of the dynamic ending it. A text spanner (`@text` … with a line) carried over a break was read the same way, and is mended with it.
- **A section opening on a `partial` right after a whole bar is warned about** (LYS2022): the pickup is a short bar of its own in the middle of the piece. A pickup opening the piece, or completing a bar the section before leaves open, is as before.
- **The chord voicing tool takes the strings to play** (`strings: "1-4"`, 1 the highest): only shapes on those strings are answered, and the root need not be lowest, as a band's bass plays it. Without it the list is as before.
- **A band's electric guitar striking its chords on the low strings is told** (`voicing.band-low-chords`): the low strings are the bass's. A power chord may stay low, and a guitar outside a band is not read.
- **A piece heard in the relative key, and ending on its tonic, is told about its `key` line**, not its ending (`key.relative`): a scan of a piece in E minor read as `key g major` was told to end on G.
- **Reviewing a piece is sharper in two places**: a note outside the key reached by a semitone and left by a tone (`d cis b` in A minor) is asked about, and a bass struck again on its own note counts as one chord. Variations shorter than their theme are told (`form.variation-short`). The notes outside the key are now told to the composing AI as well.
- **An MP4 takes the shape of its paper**: a score on wide paper makes a wide video, 1920 × 1080 for 16:9, where it made an upright one with white above and below. A4 upright stays 1240 × 1754.
- `[midi]` **A note struck at `@niente` is heard**: it plays as `@pppp` (velocity 43), in both hands of a grand staff. At velocity 1, a last chord written `@decresc … @niente` made no sound. The page does not change.
- **`@shiftOff` keeps a note in its voice group's first column** (LilyPond's `\once \shiftOff`): in `voice { } { }`, a third voice's head can stand under the voice above instead of a column aside. A score that does not write it does not change.
- `[lang]` **Lyrics and singers have a new grammar** (docs/lyrics-singer-design.md). A `lyrics` track is words alone: `lyrics NAME [language L] { … }`. A score's `lyrics NAME [on PART]` row prints them, under the staff directly above it or at another part's rhythm with `on`. A top-level line sings them: `singer [S] sings [NAME] [on PART]`, where `S` is `"engine/name"` (several with commas), `male`, `female`, a gender and a name, or nothing for the part's default voice. Only that line sings, whether or not the page shows the words. `staff PART [hidden] [sounds voice|instrument|both]` says how a part sounds in that score; a part with no `staff` does not sound. The old spellings are gone: `lyrics w sings m`, `lyrics w singer "x"`, a part's `singer`, the role names (`"soprano"`). A row directly under a staff that names no part is now that staff's verse, not an even-spread row.
- `[singing]` **A sung part with no sound of its own stands in with the choir**, in the `.mid` too; a part with no singer plays its instrument, the piano when none is named.
- **Converting between octave modes reaches a section written inside a part** that no form plays. Such a file was refused.
- `[lang]` **Each `singer` line is one voice**: several lines with the same words on one part sing it together, and `singer "a","b"` with commas is gone. Different words on one part are refused in one scope (LYS4044); the same voice twice is warned about (LYS4053).
- `[engraving]` **Dynamics between the staves of a `staffGroup` or `grandStaff` keep clear of the bar line running through them**, as LilyPond's do. Free text (`@text`) does not take part, in LilyPond either.
- `[engraving]` **Lyrics between the staves of a `staffGroup` or `grandStaff` keep clear of the bar line running through them**, as LilyPond's do: a wide first or last syllable of a bar no longer touches it. A `choirStaff`, which draws no bar there, and the lyrics under a group's last staff do not change.
- `[engraving]` **One lyrics track placed more than once in a score keeps every placement**: a staff's verse and a row of the same track both print, two rows each take their own melody's rhythm into the spacing, and the `.ly` stands each row where it is written. A score placing a track once does not change.
- `[lang]` **`lyrics w on PART` works for every part name**: `on s`, `on a`, `on bass` and the like were silently ignored.
- `[singing]` **One lyrics track sung on several parts is a voice on each, however the score prints it**: on a row that folds under no staff, on two rows, or with a part on a tab or a condensed or combined staff, the other parts' voices were lost.
- `[lang]` **A part can name its own words**: `part sop { lyrics words }`. Then `singer female sings on sop` needs no name, and a row with no staff above it follows that part. A `singer` line or a row giving a part a track it does not list is warned about (LYS4055); leaving the name out where the part names several is refused (LYS4054). A file that does not use it does not change.
- `[lang]` **A `singer` line can stand inside a score**, where it replaces the top level's lines for its part, so that one score sings Japanese words and another English ones.
- `[lang]` **A voice can hum or sing the note names with no words written**: `singer female sings hum on sop`, `singer female sings solfege on alt`, and `lyrics solfege` prints the names under the notes. Movable do, in the file's `language` (Japanese, English, Chinese, Korean), one name a note.
- `[lang]` **Inside a staff group, a lyrics row with its own `on` can stand anywhere**, on a band of its own at that part's rhythm, as a LilyPond `Lyrics` context between the staves does (it was LYS6012). A row with no `on` still needs a plain staff directly above it. The same words on the same part twice in one group are warned about (LYS6015). One track on two parts now keeps each row's own rhythm.
- `[lang]` **A lyrics track can no longer have the name of a part or of a named voice** (LYS7008). A track's name only names it. `lyrics sop` beside `voice sop` and `lyrics p1` beside `part p1` used to bind by the name, under that staff only.

## 0.16.0

- `[engraving]` **A clef change in mid-line no longer writes the key's accidentals out**, as LilyPond and the engraving convention have it: the key still holds, and its sharps and flats are not restated until the line's next key signature. The signs gone, the bars they stood in are narrower.
- `[engraving]` **In a two-staff `grandStaff`, `@cross` goes to the other hand** whatever stands beside the piano (a song's left hand went to the voice's staff). Among more than two staves otherwise, the last staff's note goes to the staff above it instead of round to the top.
- `[editor]` **The scan reader is now Calamo** (`yotsuda.calamo`, formerly Lily# Scan Import).
- `[singing]` **The singing extension is now Cantoria** (`yotsuda.cantoria`, formerly Cantilena).
- `[editor]` **Lily# offers to install Cantoria** when a voice is asked for and the extension is not there, once a session.
- `[editor]` **`treble^8` stands above `treble`** in the clef list and on Ctrl+Shift+Up, so Up never lowers a treble clef an octave. The list still opens on `treble`.
- `[editor]` **Choosing `singer` leaves the gender open.** It writes the word and a space, and the list that opens holds `female`, `male` and the voices.
- `[editor]` **#listVoices**: Copilot's chat can ask which singing voices this machine has, by provider, gender or language, before writing a `singer`.
- `[editor]` **An English voice says "Hello, how are you?"** when chosen, five syllables on the notes of the Japanese phrase.
- `[editor]` **A voice heard from just past its closing quote says the words' language.** A voice of several languages said its first one's phrase there.
- `[singing]` **Several voices can sing one part.** Write them with commas: `singer "neutrino/MERROW","diffsinger/TIGER"`. The part stays one part, its voices sung and laid together by Cantoria.
- `[editor]` **`singer ` completes before any quote.** Right after the word, the list holds `male`, `female` and the voices that sing the words; a name goes in with its quotes.
- `[singing]` **VOICEVOX sings.** With Cantoria's new engine, a running VOICEVOX's singing voices are offered on Japanese lyrics as `voicevox/name-style`.
- `[singing]` **The preview sings the words the score names.** A second lyrics track of a part no longer takes the place of the one the score places, with its singer. An English word a voice's dictionary lacks is now sung from its spelling.
- `[editor]` **A red microphone says why.** Hovering the preview's microphone when a voice failed shows the error at once, a line for each part.
- `[singing]` **A DiffSinger voice sings English.** Words written in syllables reach the engine marked as one word, so a voice with an English dictionary (`dsdict-en.yaml`) sings `Twin- kle` as the word it is; completion and the step keys offer such a voice on English lyrics too, and it says "hello" when chosen there. A word its dictionary lacks stays silent and is logged.- `[lyrics]` **A kanji word sings by its reading: `漢[かん]`.** A reading glued to a syllable in square brackets is what the voice sings — the preview's voice and `lysc wav --singer` sing かん, the page prints 漢 as before; `大[おお]空[ぞら]` prints 大空 and sings おおぞら, and a stretch with no reading sings as written. The MusicXML, the LilyPond export and the `.mid`'s lyric events keep the printed word (neither format has a reading); the VSQX export, which needs kana, takes the reading. A `[` after a space, a reading with no word before it, an empty or unclosed one or a `]` on its own is an error on the syllable (LYS4036), which still prints as written; a reading that is not kana is a warning (LYS4037). A kanji without a reading prints and is not sung, as before. No ruby is printed.
- `[lyrics]` **`[` means nothing in a lyrics block.** The pre-November verse spelling `[1. … ]` was still read as a verse with an error (LYS4003); that reading is gone, so `[` and `]` are words like any other there, and the code is free. (A verse is `verse N { … }`.)
- `[editor]` **The practice menu lists every singable lyrics of the file.** Whatever score is shown, a `♪ part` row for every lyrics track that can sing: the score's own first (on), then in italics the ones the score does not sing, off until pressed — pressed, the voice sings in the part's instrument's place, in Play and in the exports.
- `[editor]` **Two resets under the practice menu's parts.** *Reset parts* puts the part selection back to the score shown (nothing muted, the parts it leaves out off, every voice sung; the toggles are kept by name across files, so this is also the way back from a part silenced in another file), *Reset faders* puts every fader at 100 %.
- `[editor]` **A volume fader beside each part in the practice menu.** To the right of every part, sung voice and left-out part, a slider from 0 to 200 % (a note's velocity stops at 127) that shapes Play, the MIDI output and the WAV, MP3 and MP4 exports alike: an instrument's slider scales its notes' velocity, a voice's its level in the mix, and 0 silences it. The export's message says what differs ("alt at 50%").
- `[editor]` **The practice menu lists every part of the file, whatever the score shows.** The parts the score leaves out are listed in italics, off until pressed, for the first (default) score too; they were listed only while another score was shown.
- `[editor]` **The Explorer's Export as WAV, MP3 and MP4 sing.** The folder export of one or more files wrote the instruments alone while the preview's Export button sang; both carry the voice now, for files the editor never opened too. A voice with no count-in also came in 0.3 s late in every export since the first consonant's room was added; it is on time.
- `[lyrics]` **A score can say who sings.** `singer "neutrino/MERROW"` (a voice) or `singer "soprano"` (a role) on a part, on a lyrics track or on a score's lyrics row, the nearest winning; `sings`, `language` and `singer` come in any order. With no singer the part's instrument or clef says male or female, and the listener's default voice of that gender sings (Cantoria's `cantoria.defaultFemaleVoice` and `cantoria.defaultMaleVoice`); a singer that cannot be had sings as that default, said once. `lysc wav --singer` sings a written voice and takes a role as the default voice, with a warning. An empty name is an error (LYS4039). `singer male "…"` or `singer female "…"` says which voices the editor offers for it (another word is LYS4040). `singer male` with no name lets each machine pick: the voice `cantoria.voices` casts to it, else the first installed voice of that gender for the words' language. Two score rows of one track, each with its own `sings` and `singer`, sing with their own singers. A singer breathes at `@breath`: the room comes out of the marked note, and the next one starts on its beat. Before a note the breath is heard, before a rest it is silence. `@caesura` too, in silence. Dynamics, accents and hairpins are heard in the voice, and grace notes are sung.
- `[lyrics]` **Lyrics say what language they are in.** `language english` on a line of its own for the file, or on a track: `lyrics en language english sings melody { … }` (`sings` and `language` in either order, the track's winning). The names are `japanese`, `english`, `chinese` and `korean`; another word is an error (LYS4038), and nothing written is Japanese, as before. The sung score carries it, and the kana check is for Japanese words only.
- `[lyrics]` **A lyrics row that sings a part no staff shows sings it.** `score { staff m2  lyrics verse sings melody }` draws the accompaniment and the words, nothing of the melody; the melody is now an unseen singer: the preview sings it with the singing engine (the practice menu lists `♪ melody`), `lysc wav --singer` sings it, and the `.mid` plays it with the singer's stand-in sound. Until now such a row printed its words and the melody was silent. The MusicXML has no part to put those words on and leaves them out, as before.
- `[editor]` **The sung voice follows your edits, and the microphone tells the truth.** After each edit the preview drops the voices whose words or notes changed (a Play meanwhile plays the instrument, never the old words); the microphone over ▶ is grey and still while a voice is not sung yet, pulses only while the engine is actually singing, and is blue when the voice is ready. The engine is asked about a second and a half after you stop typing, never under the keystrokes, or at once at Play; `lilysharp.playback.singerPrepare` = `onPlay` leaves the singing to Play for a slow engine. A syntax error leaves the voices as they were; an engine silent for two minutes is reported.
- `[cli]` **`lysc wav --singer` keeps the first syllable's consonant.** The score goes to the engine with 0.3 s of room before its first note (a singer places a consonant before the beat, and rendered from the score's start it was cut: さ sang as た); where the voice sounds before the beat, the file begins that much earlier and says so (`Voice lead: 0.10 s`).
- `[cli]` **`lysc wav --singer <cantoria>` sings the lyrics.** The parts the score sings — a staff with its words under it — are handed to a [`cantoria`](https://github.com/yotsuda/cantoria) program (the engine the preview sings through; Lily# bundles none of it) and each voice is mixed into the WAV from the score's zero in the instrument's place, as the preview's Export does; a part the score also plays on a staff without words sounds both ways. `--voice engine/name` picks the voice (`neutrino/MERROW`, `diffsinger/TIGER`), `LILYSHARP_SINGER` names the program once. A part the engine cannot sing — no engine set up, syllables that are not kana — keeps its instrument, with a warning saying why. Without `--singer` the command is unchanged.
- `[editor]` **The sung voice follows the selected bars, the loop and the count-in.** A Play with bars selected sang on past them to the end of the piece, and the loop played the instruments alone; now the voice stops where the selected stretch ends, each round of a loop sings the stretch again (a repeat the loop closes up is skipped in the voice too), and after a count-in the voice comes in with the instruments instead of a count's length ahead of them.
- `[editor]` **Export as WAV, MP3 and MP4 carry the sung voice.** With the Cantoria extension installed, the exports sing every part the score sings, as Play does — at the practice menu's tempo, after its count-in, the voice in the instrument's place where the score does not also play the part (a video still lights those notes). A voice that cannot be sung leaves the instrument, with a line in the Lily# output channel.
- `[midi]` **A staff with its words under it is a singer's.** The part's sound there is the voice where the preview can sing (below), and its instrument stands in elsewhere — in the `.mid`, and in the preview while there is no voice: the named `midiInstrument`, else the preset's sound, else — new — the General MIDI choir ("choir aahs") rather than the acoustic grand. One sound a staff: a staff of the same part with no words under it plays the instrument, so `staff melody  staff melody  lyrics verse sings melody` sounds the melody both ways, once each, and `staff melody  lyrics verse sings melody` is voice alone.
- `[editor]` **The practice menu lists the sung lyrics and the parts the score leaves out.** Beside the parts, each sung voice has a toggle (`♪ part`): on, the part is sung; off, its instrument plays in the voice's place. After them, in italics, the file's parts the score does not sound: off until pressed, so a part left out of the score can be heard against it (`lilysharp/playback` now carries them after the score's tracks, named in `Extra`, each on a free channel; the exports and the header's length leave them out unless the menu turned them on).
- `[editor]` **The preview sings the lyrics.** With the **Cantoria Singing Voice** extension installed (`yotsuda.cantoria` — [Cantoria](https://github.com/yotsuda/cantoria), a separate Apache-2.0 project that carries the engine and drives your own NEUTRINO; it holds the voice and NEUTRINO's folder), Play sings every part a lyrics row sings — hiragana or katakana on each syllable — in time with the other parts, in the part's instrument's place. The voice is rendered when the preview fetches its notes, ahead of Play, and kept, so the same music is sung once; a Play that comes before it plays the instruments. A loop, a candidate's notes and the exports are not sung yet. Nothing is bundled in Lily#: the engine and its voices are the user's, as a sound font is; for developers, `lilysharp.playback.singer` names a `cantoria` program to run instead. (The server's side is `lilysharp/sung`: the words on their notes in seconds, one voice per sung part.)
- `[musicxml]` **A score block's title is its own.** The MusicXML of a file with several scores carried the title and composer of whichever `score X { title "…" }` came last in the file, for every score: the default score of a song whose second score restated its header was exported under the second score's title. Now a score block's `title` / `composer` reach only that score's MusicXML, and a score that restates neither keeps the file's, as the page already drew it.
- `[editor]` **Each step of composing in the chat is told by the answer before it.** The composing guide ends with the first step alone: the piece's title and `lilysharp_checkName`, nothing else. The name's answer then asks for the plan alone and the draft begun, and each `lilysharp_draftScore` answer asks for the next section alone, naming it where the form is written, or for the proposal once the piece is whole or mended. Told the whole way at the start, a choir piece was composed whole in thought before a word of it was written, and its reply was cut off three times over. The guide, the steps and each step's answer also say it plainly: answer each reply within five minutes, thinking included (about 30,000 tokens of it), since a long think can be cut off by the connection and the whole reply lost. The cut came at ten and a half minutes with Claude Sonnet 5.5; the guide names no time for it, which may be another model's or connection's.
- `[guide]` **The plan is the piece's shape; each section's detail comes just before it is written.** The composing guide's plan keeps its headings, but its harmony is each section's progression in a line, its phrases how they pair, its words what each section says and the chorus's first line. The chords bar by bar, each phrase's notes and each line of the words are the section's notes, written in the reply that drafts that section. Asked for all of it up front, a choir piece was composed whole in thought before its plan, ten minutes of thinking twice running, its reply all but cut off.
- `[check]` **A choir's tune is its top voice.** With three voices or more singing words, the readings of a melody (its rhythm, its leaps, its phrases) take the highest voice alone: a mixed choir's tenor and bass, humming whole notes under the verse and the bass leaping by its roots, were told "the same rhythm in 7 of 8 bars" and "only 9% of its moves are steps" as the melody. A duet's two singers are both still its tune.
- `[editor]` **A piece composed in Copilot's chat is written a part at a time.** The chat writes its plan in one reply, then the piece into a draft with the new `lilysharp_draftScore` tool, a section at a time, and proposes it whole with `lilysharp_proposeScore` and `draft: true`. The draft is never shown nor checked until then: the finished piece opens in the editor as before, with no panel to accept. What the check sends back is mended in the draft, not written again whole. A choir piece written in one reply, its plan and all its notes, ran past ten minutes and was cut off by the connection three times over, nothing kept. The chat is also told that its thinking counts toward a reply: drafted so, the same piece was written in two minutes, but its model first thought for ten minutes, the whole piece composed in its head, seconds short of the cut.
- `[check]` **The chorus named again with a number opens as the chorus does.** "The chorus opens with another section's first phrase" now lets be a section named as the chorus is with a number after it (B and B2, Chorus and Chorus2): a choir's last chorus, B2, louder over a fuller piano, was told the chorus opened with its phrase.
- `[check]` **A chord wider than a hand reaches is said.** The review now tells a piano hand's chord struck wider than a tenth, its first one named as written, and asks whether its top note is an octave too high: a theme and variations' left hand struck F♯1 F♯2 A♯3, written `<fis,, fis, ais>` for `ais,`, and the review said nothing. A rolled chord (`@arpeggio`) is let be, and so are two voices of a staff struck together, which may be two hands (the end of Chopin's E minor prelude). The composing guide says a chord one hand strikes lies within an octave, a ninth at most, and that in absolute octaves each note of a chord says its own octave.
- `[check]` **A note that reaches its neighbour a note later leads there, and a note outside the key is named as written.** "Notes outside the key that lead nowhere" looked only at the notes just before and after: a flute-and-cello duo's F♯ over the cello's D, the third of a secondary dominant stepping onto A before it reached G (`fis a g`), was told a slip. A semitone neighbour one note later now counts. And the finding names the note as the page writes it, where it used to spell it by the key signature: that F♯ in D minor was told "G♭5". A transposed part's note, whose written name is not its sound, is still spelled by the key.
- `[check]` **A wind player breathes, and a broken-chord accompaniment keeps its one value.** The review's "sings N bars in a row without a rest" now hears winds and brass too, told together in one finding: two wind quintets' clarinets rocked in eighths from the first bar to the last, their horns and bassoons over 20 bars with no rest, against the guide's "no part plays every bar". And a part that is not the melody and moves mostly by leap, a broken chord as a piano's left hand plays, is no longer told "91% of its notes are eighth notes": the pastorale's cradle was told so twice, and its "fine when" was the music's whole character.
- `[check]` **A section where a part sings a tune is its own figure.** "The same figure in every section" left out a section with no bar owning half of it, and called the rest "every section": a wind quintet's horn, holding notes in four sections and singing the theme in the fifth, and its flute, holding notes and taking the theme in the last variation, were told the same figure throughout. Such a section now counts as a figure of its own. The composing guide tells winds and brass to keep to keys their players read: a clarinet in B♭ reads two sharps more than it sounds, a horn in F one more, so a quintet in F♯ major wrote its clarinet in eight sharps.
- `[check]` **A broken chord is the harmony around a note, and a section played again has its rhythm counted once.** The review's "notes outside the key that lead nowhere" now hears a note's pitch in the harmony of its beat and of the bass it stands over while that bass holds, not only at its instant: a song's B♯ in a G♯7 the piano broke over the dotted quarter, and the piano's second B♯ a beat later over the same held bass, were told slips. And "N of its bars have the same rhythm" counts each section once, as the section-by-section reading already did: a song whose chorus came back after each verse, as the composing guide asks, was told 25 of 48 bars, its chorus counted at every playing.
- `[check]` **A piece written to swing is read in jazz's language.** In a piece with a `tempo … swing`, its blue notes — the home key's minor third, diminished fifth and minor seventh — are the key's own to the review's "notes outside the key that lead nowhere", and a blue note held in the tune is no "note a semitone from the harmony"; nor is a walking line's chromatic approach (a note of a quarter or less moving straight on by a semitone) the harmony a tune is heard against. A jazz trio's blues composed by the guide had its D and G over E7 and its bass's approaches told as wrong notes. A piece that does not swing is read as before.
- `[editor]` **Export as WAV sounds as the preview plays.** The file is rendered by the preview's own synth (spessasynth) through the preview's sound font, from the notes Play sounds — so the default `gm.dls`, a `.sf3` such as MuseScore_General and a `.dls` now export, where the export used to refuse every font but a `.sf2` and render through another synth. Only where the preview has no font (Linux with none set) does the export ask for one. The file's loudest sample is put at −1 dBFS. The language server's `lilysharp/export` takes `playbackOnly` with `wav`: it names each score's file as before and answers its notes instead of writing it. `lysc wav` is unchanged.
- `[editor]` **Export as MP3**, beside Export as WAV in the preview's save dialog, the command palette and the Explorer's submenu: the same sound, encoded at 192 kbps by lamejs (LGPL-3.0, bundled; its licence text ships as `LICENSE-LGPL-3.0.txt`). `lilysharp/export` takes `mp3` with `playbackOnly` only — the command line has no encoder.
- `[ai]` **The composing guide says how a tune grows, chords move, a countermelody sings, a key changes, an orchestra sounds, and a piece holds together.** New in `docs/COMPOSE_FOR_LLM.md`: the tune made of its motif, with one feature that makes it remembered; chords coloured past the first phrase (secondary dominants, borrowed chords, a deceptive cadence), the accompaniment's chord changing with a melody's note from outside the key (a trial's flute A♮ had clashed over the piano's F minor), a pop loop, a blues and a hymn kept in their own idiom; a countermelody as a second tune, not a harmony part; a key change prepared and placed where the piece turns, the way home heard arriving; an orchestra written where each instrument sounds well; the contrast made of the theme, and the coda recalling the opening. The plan's KEY, HARMONY and PARTS headings ask for each.
- `[ai]` **A piece composed in Copilot's chat is planned before its first note.** The plan Compose with AI asked for — the form and its bars, the key, every phrase's chords, the theme written out in notes, each phrase's start, peak and end, the climax, each part's role and register, the dynamics, the character's devices, the words, the ending — had never been asked of the chat, though the composing guide spoke of "the plan". Its headings are now in the guide, on the first page the chat reads, and the steps ask for it in the reply before any note.
- `[ai]` **One composer: Copilot's chat.** *Compose with AI…*, Lily#'s own composer without the chat, is gone — it and *Compose with AI in Chat…* were hard to tell apart. The chat's, where the model is picked and its thinking seen, is now **Compose with Copilot…** in the command palette, and *Lily# Score, Composed with Copilot…* in File › New File… as before. *Lily#: Select AI Model…* still chooses the model of Ask AI and the scan fixes; the chat's model is chosen in the chat.
- `[ai]` **A piece composed in Copilot's chat goes into a new `.lys`, never over the score that is open.** Asked to compose with a score open, the chat took that score for the file it was given and proposed the new piece over it. The composing guide, the always-on instructions and `lilysharp_proposeScore`'s description now say a new piece is a new file, named after its title (`lilysharp_checkName`); and the tool turns down a new piece — one whose header names a request — sent to a file holding another score, saying to propose it to a new file. An empty `.lys`, and the piece's own file when it is revised, still take it.
- `[editor]` **WAV, MP3 and MP4 exports play under the preview's practice menu**, the loop aside: its tempo, the parts switched off, the metronome and the count-in, as Play sounds the whole piece (the same practiceNotes and countIn). The export's message says so ("played through gm.dls, at 80%, with the metronome"); a file no preview shows plays as written. An MP4's pictures follow — a count-in shows the first page with nothing lit, and the notes light at the practice tempo — so `lilysharp/export` with `playbackOnly` now answers each score's parts, beats and name beside its notes, and a new `lilysharp/videoFrames` draws a video's pictures for the notes the editor will sound.
- `[editor]` **Export as MP4 Video**: the score's pages with each note lit orange while it sounds, and the preview's sound. The first page shows until a note printed on the next one starts, then the picture turns to that page; a section the form plays twice is lit where it is printed that time. The server draws the pictures (`LilySharp.Core.Export.ScoreVideo`, which `tools/lys-to-mp4` now runs too) and the editor joins them to the sound with **ffmpeg, which Lily# does not bundle**: the one on the `PATH`, or the program `lilysharp.export.ffmpegPath` names; without it the export says how to install it. In the preview's save dialog, the command palette and the Explorer's submenu.
- `[midi]` `[musicxml]` `[ly]` **A chord row's bar is read in the meter of that bar.** A `time` written inside a section's music moves the bar's length and its slot grid from there. The MIDI, the MusicXML and the LilyPond twin read every bar of a row — a flat `chords X { … }` at the top of the file or a row written in the section — in the meter the section opened with, so under a `time 3/4` the row sounded a beat long a bar and `G . A` put A at beat 3⅔. The three now ask one place for the score's meter at each bar.
- `[engraving]` `[check]` **A chord row's slots are gridded on the meter of their bar.** The page gridded every bar of a row on the score's opening meter and only then fitted the bar to the music's length, so `G . A` under a 3/4 section was warned off the grid (LYS2009) though it stood on the beats, and under 5/8 the `[3,2]` groups were not the grid at all.
- `[engraving]` `[musicxml]` **A chord row's bars past the music are drawn and exported.** A top-level `chords X { … }` longer than the music was cut at the music's last bar on the page beside a staff (a lead sheet drew it whole), left out of the MusicXML, and played and written by the MIDI and the LilyPond export anyway. The staves are now padded with empty bars up to the row — bars of the score's meter, restated where the music left it — and the MusicXML gets their measures; the four outputs agree.
- `[engraving]` **A grace run every note of which writes `@cross` is drawn on the other staff.** `grace { d'8@cross } c''1` in a grand staff's right hand stands its grace on the left hand's staff, read under that staff's clef, with its stem, flag, beam and accidental — as LilyPond's `\change Staff` inside `\grace` draws it (and as the LilyPond export already wrote it). It was the last mark a grace note did not carry (LYS4020). A run some of whose notes write `@cross` still moves nothing, and LYS4020 now says to write it on every note or on none.
- `[ly]` **A flat chord track in a book with no form follows its sections.** `lysc ly` wrote the track's bars whole at the head, in the home meter and with no pickup (`s1 | c1 | g1*2/3 a1*1/3 |` where the sections say `s4 | c1 | g2 a4 |`), and skipped a section the row wrote no cell for; each declared section now takes the bars it prints, in declaration order, as the page and the sound do.

## 0.15.0

- `[engraving]` **Two voices' grace notes at one moment stand in one column.** Each voice's graces stood against its own note, so the lower voice's grace stood 1.4 spaces before the note where the upper's needed 1.9, and a second between the voices drew the two heads on top of each other. They now share one column per grace moment, step aside for a second as two voices' notes do, and pack their accidentals together, as in LilyPond.
- `[engraving]` **A beam keeps clear of a beam that starts after it.** Two overlapping beams of a staff could run through each other; the earlier now moves clear of the later, as in LilyPond. Two that start together still cross, and a beam across the staves is never avoided but avoids the plain beams of either staff. In `voice { } { }` a note's own `@stemUp` or `@stemDown` now turns its beam, where the voice's side used to win.
- `[engraving]` **A rest under a note a cross-staff beam moved to its staff clears the head, not the stem.** The rest went down to the beam between the staves, six spaces below the middle line, and pushed the staves apart; it now stands clear of the head alone, as in LilyPond.
- `[lsp]` **A keystroke on a long score is answered faster.** On a 1000-bar score the floor went from 118 to 44 ms with beams and fingerings, 98 to 63 ms with a bar inserted, 36 to 30 ms plain and 67 to 52 ms with two voices and bows; over 518 real books, 3.69 to 3.59 ms a keystroke. No page changes.
- `[engraving]` **A slur over notes moved with `@cross` no longer dodges their marks on the wrong staff.** The staccatos, tenutos, dots and accidentals of the moved notes were read as if they stood on the slur's own staff, so `c4( g@cross@staccato b@cross c)` drew its bow four spaces below the staff, around marks that were not there. They are now read where they are drawn, and the bow hugs the two c's as in LilyPond.
- `[engraving]` **A note moved with `@cross` shares the dot column of the staff it lands on.** Its dots were placed as if it stood alone, so a dotted note a second away from a dotted note of the other staff put both dots in the same space, side by side. The dots now take one set of rows and one column, as two voices on one staff do — the staff's own dots too, which may give up their space or move right for it — as in LilyPond. A chord whose stem the writer turned also places its dots by that stem.
- `[engraving]` **A beam keeps clear of the notes `@cross` moved onto its staff.** The other staff's notes were invisible to it, so a beam could run through their heads. It now avoids them as it avoids another voice's notes, as in LilyPond — a beam across the staves too, where another voice moved a note onto the staff its own notes went to.
- `[engraving]` **A whole note does not push the staves apart in the knee test of an `@cross` beam.** The estimate of the distance between the staves gave whole notes a stem, so a beam could knee across staves where LilyPond keeps every stem one way.
- `[engraving]` **A beam whose notes all moved with `@cross` is that staff's beam.** It was scored as a beam across the staves, which skips the flattening of a concave beam and resists any slope: `d''8 c'' f'' e''` moved to the upper staff came out sloped. It is now quanted against the staff its notes stand on and comes out as it would there, as in LilyPond.
- `[engraving]` **A note moved with `@cross` makes room for the heads where it lands.** It was drawn on top of the other staff's notes: a second's two heads overlapped and a unison hid one of them. The heads now step aside as two voices on one staff do, and the spacing leaves room for them, as in LilyPond. A unison with stems the opposite way shares one head.
- `[engraving]` **A drum chord of different head shapes attaches them to one stem.** `<cb sn>` and `<hh cymc>` drew every head from one left edge with a plain head's width. Each head now stands at its own attachment, the stem at the widest head's, and the next column and the dots read the real heads, as in LilyPond. A whole-note chord is still a little off.
- **`lysc ly` writes a drum part played through phrases.** `drums { hats beat }` and a bare `kit { hats }` went out as pitched music, with every drum note dropped and only the rests left. They are now in `\drummode` on a `DrumStaff`, a voice a line.
- `[engraving]` **An up voice's dots clear the later up voices' stems.** With three or more voices, a dot could stand on the third voice's stem; the column now moves past it, as in LilyPond. A dotted rest's dot is also spaced on its own row, not always the same one, which can change line breaks in drum charts.
- `[engraving]` **A voice of rests counts in the spacing.** Beside rests, on the same staff or another, a note's stem correction applied in full; LilyPond averages it with the rests' voice. Some columns and bar lines move by about 0.1 spaces.
- `[engraving]` **A `key`, `tempo`, `octave` or `override` in a tuplet takes effect.** Written inside `tuplet { }`, each was dropped without a word (`revert` and `once` too), and the notes after a key or an octave mode stood in the old one. They now stand at their note's moment, as outside a tuplet.
- `[engraving]` **A phrase, a `cue` or a `<< >>` in a tuplet is drawn.** The page left their notes out without a word, while the playback and MusicXML had them. A phrase named in a tuplet now also counts toward its bar and is not checked as a short bar of its own.
- **A `voice { } { }` in a tuplet is an error (LYS1066).** The page left its notes out without a word, while the playback and MusicXML had them, and LilyPond draws no number for it. Write a tuplet inside each voice: `voice { tuplet 3/2 { … } } { tuplet 3/2 { … } }`. A phrase holding a voice span counts too.
- `[engraving]` **Voices at one moment share one dot column.** With three or more voices, dots could land on one another; a dotted rest's dot stood apart from the notes' in its column, up to 1.66 spaces away. Every dot of a moment now stands on one configuration at one X, as in LilyPond. A dotted whole rest's dot takes LilyPond's row beside other voices.
- `[engraving]` **A tuplet bracket clears an unbeamed note's flag**, which stands 0.025 past its stem's end, as in LilyPond.
- `[engraving]` **Nested tuplets stack as in LilyPond.** The outer stood a fixed step from where it would have been alone, so numbers could swap and brackets cross; it now clears the inner's bracket and number. A single-note tuplet draws its number alone, where a stub of bracket crossed it.
- `[engraving]` **A tuplet the same as the one around it is drawn once.** `tuplet 3/2 { tuplet 3/2 { c8 d e } }` drew two numbers, one above the other; LilyPond takes the two as one tuplet. A different ratio or a different span stays two.
- **A `time` or `partial` in a tuplet is an error (LYS1065).** Both were dropped without a word. Write it before the tuplet.
- `[engraving]` **Two voices' clefs at one moment draw one.** When voices of a staff wrote different `clef`s at the same moment, both were drawn on top of each other. The last one heard stands, as in LilyPond.
- `[engraving]` **A tie crosses a clef change.** `c'1~ | clef bass c'1` drew no tie and warned that the pitches differed; it is the same pitch, and LilyPond draws the tie from the first head. A tied head after the clef repeats no accidental. Another spelling (`cis'~ des'`) is still no tie.
- **`lysc import` keeps a clef where it stands.** One inside a bar was read at the bar's head, and a change on one staff of a grand staff was lost. A clef that music cannot spell (`soprano` after the start) is left out and reported, where it made an error.
- **`lysc xml` writes a clef where it stands in the bar.** A clef after the bar's first notes waited for the next bar's head; it is now an `<attributes>` at its moment in the note stream, with its staff's `number` on a grand staff or beside a tab.
- `[engraving]` **A clef is the staff's, whichever voice writes it.** A `clef` in `voice { } { }` moved only the voice that wrote it, and one inside `tuplet { }` was dropped, with the notes after it in the old clef. It now holds for every voice from its moment, is drawn there with its room paid for, and opens the next line. A `key` a lower voice writes at a bar head now governs the upper voice's note there too.
- `[engraving]` **`@sfp`, as in LilyPond.** `sf` and `p` side by side could not be written: a note prints one dynamic, so one was lost. `lysc import` now joins `sf`+`p` into `@sfp` and `f`+`p` into `@fp`, and a source's own `<sfp/>` comes through. In the LilyPond and MusicXML exports too; `Ctrl+Shift+Up` / `Down` steps it among the accents, after `@fp`.
- **`partial 8*5`, as in LilyPond.** A pickup no one note value spells (five eighths) can be declared, and `lysc import` writes it, where such a bar came back bare with a warning.
- **A hairpin closed with `@!cresc` no longer answers for the next dynamic.** `c@f d@cresc e@!cresc | g@p` warned that the crescendo led to something softer, a line later. The next level is judged only on the note the hairpin ends on, and a tuplet's braces no longer split a voice's line for this check.
- **`lysc import` keeps the last of several dynamics that fall on one note at different moments** (no note of their staff stood between them), and reports the others; a note prints one. A dynamic set for a staff with no note in its bar stands on the note at its moment, no longer back on that staff's last note a bar earlier.
- `[engraving]` **A quoted blank takes its note.** `""` and `" "` took none, so the next word stood a note early; as in LilyPond, they now leave that note unsung and print nothing, and a row keeps their share of the bar.
- **`lysc midi` sings `verse 1,3 { }` on every play it covers**, not only the first.
- `[engraving]` **A quoted syllable is its words and nothing else.** `"-"`, `"~"`, `"_"`, `"|"` acted as the marks they spell and `"la-"` lost its hyphen; they now print those characters and take a note. `"a"-` printed its quotes; a hyphen after the closing quote is now the connector, as after a bare word.
- `[engraving]` **A grace note takes no syllable.** It took one, so every word of the bar stood a note early; and a slur or tie that opens on a grace note no longer holds the main note after it.
- **`lysc xml` and `lysc midi` read a syllable's note off the page.** Each had a count of its own. `verse N { }` was written as the words "verse" and "N", a by-part track wrote nothing, a bar with more syllables than notes pushed the next bar's words along, and words past the last bar were lost. The MIDI sings a top-level track too, plain words on every pass of a repeat and `verse N` on the Nth. A track the score does not place is no longer in these files, as it is not on the page; an unbound row's words stand on the staff above.
- **`lysc import` keeps each syllable on its note.** A note with no syllable was skipped, so the next syllable fell on it; a slur over notes with their own syllables held them, so each fell a note later; and a source's "1. Rau" came back as two syllables. Such a note is now held with `~`, such a slur is written as a phrasing slur, and a syllable of several words is quoted. A verse's number in its syllable is dropped where the rows print one. On the real songs measured, the syllables that come back on their own note go from 84% to 99%.
- **`lysc import` keeps every sung part's words and more of them.** Only the first sung part's words were written; a lower voice's were lost, and now stand under the first voice at the same moment, with a line in the report; an elision (`E‿o`) and a syllable's extender line come through.
- **`lysc xml` puts a syllable where the page does.** A slur held nothing, a later voice's notes took syllables, every track went on the section's first part, a verse lost its number in a section without verse 1, and a tie carried over a section edge took a syllable.
- **`lysc import` declares a pickup.** A short first bar came back bare, with a warning on every part and the bar numbers one too high. It now writes `partial`, and so does a later bar the source calls implicit or that makes up one bar with the short bar before it (a bar split around a repeat sign), which opens a section of its own.
- **A piece's short last bar may complete the pickup in another section.** It was exempt only when both stood in one section, so `~Pickup |: ~Body :| ~Close` warned on a bar that is right.
- **A voice opening on bar lines has passed the pickup.** `voice { c4 | d1 | e1 | } { | | g1 | }` drew the `g1` where it belongs, but the check called it an overfull pickup and counted a bar too many.
- **`lysc xml` keeps a tuplet pickup in one bar**, where its third note stood in a bar of its own, and a voice silent through a pickup rests for the pickup's length, not a whole bar.
- `[engraving]` **`g1@cresc@!cresc` is a hairpin as long as its note.** The end was read before the start, so the wedge ran on to the next dynamic, with no warning. The written order now decides: after the start, the end makes a hairpin under that one note, up to the next note or the bar line; before it, `@!cresc@decresc`, it ends the hairpin before and opens another. In the LilyPond and MusicXML exports too.
- `[engraving]` **A hairpin runs up to the hairpin that follows it.** `c@cresc d e@decresc f` drew no crescendo at all, and a hairpin met later in another bar stopped short at that bar's line. Both now run to the next hairpin's note, as LilyPond draws them.
- **`lysc import` keeps a MusicXML file's lines where they were, and the book it writes checks clean.** A wedge ended at the next dynamic, however far off, because its stop was not read; now it ends where it stops. A wedge after a word in the same direction was lost. A pedal ending in `discontinue` was never released. An "una corda" with no "tre corde" is kept as the words on the page. An octave line ends in the voice it opened in. A line over a repeat sign or an ending ends before it and starts again after it, and the report says so.
- **`lysc import` writes no slur it cannot pair.** Each end used to be written where it stood, so a slur from one voice to another went unclosed or met an unrelated end further on and drew a wrong curve. Ends are now paired along the music's time. A slur between two voices has no spelling in Lily#, so it is dropped and the report says so.
- **`lysc import` keeps the grace notes at a bar's end, and the ties on part of a chord.** Grace notes written before a bar line were lost with their bar; they now lead to the next bar's note. A tie on some heads of a chord tied them all or none, by the first head; it now stands on those heads (`<c' e'~>`).
- **`lysc import` writes no tie Lily# cannot draw.** A `~` whose other end was in another voice, past other notes of its voice, or on another spelling of the pitch met a note it could not join, and the check blamed the book. Such a tie is dropped and the report says so.
- **`lysc xml` writes every voice's marks, once.** A later voice's dynamics, hairpins, pedals, octave lines and words were lost; a `repeat tremolo` wrote the marks in its body on every pass; a hairpin ended by the next one had no stop; and a hairpin ending with `@!cresc` stopped at the start of its last note instead of its end.
- **A slur and a tie on an arpeggio keep the note after them.** `<b d'>4@arpeggio(~ <b d'>4)` read `(~ <b d'>4)` as the arpeggio's argument, so the next note vanished into an unknown mark and the bar came short. `lysc import` writes this spelling. A `(` glued to `~`, `@` or `[` now opens the slur, for every mark whose argument is optional.
- **A tuplet in the MIDI ends on its beat.** Each note was rounded to a tick on its own, so 7 16ths in a quarter took 483 ticks of 480 and the part ran later at every group, or earlier with a 9. Notes now stand at the tick nearest their written moment and the group ends exactly where it was written. Plain note values are unchanged.
- **`lysc xml` says every duration exactly.** A MusicXML file stated 24 divisions to the quarter whatever it held, so a quintuplet's 16th (2.4) was cut to 2 and each note of the group stood earlier than written. The file now states the divisions its own durations need (24 when that is enough), and a tremolo of 64ths folds into its notation as the others do.
- **`lysc xml` writes each score's own parts.** A book of two scores wrote the same file under two names, every part of the book in both. Each file now holds the parts its score engraves, with a lead sheet's chord row.
- `[engraving]` **`@cross` moves the note.** A note written `@cross` is now drawn on the other staff, read under that staff's clef, as the grammar always said. A beam joins the two staves, with a knee where the gap is wide; its tie, its slur, its script and a glissando to it go with it. The `.ly` twin writes `\change Staff`. Only books that write `@cross` on a score with another staff change. The staff it left no longer makes room for it. A rest on that staff moves clear of it, and accidentals are read on the staff a note is drawn on. A beam between the staves clears what stands on either. Not yet: notes sharing a position with it on that staff, and MusicXML, which still writes the note on its own part's staff. An accidental on a moved note takes the room it takes at home: the columns are spaced in the system's frame, and a stem reaches as far as its beam across the staves. A bar line the voice has already left behind (the next bar's first note stands on another staff) takes the bare duration's space. At the end of a line that space includes the bar line itself.
- `[engraving]` **Two voices on one note draw one dot.** `voice { d4. } { d4. }` drew a dot on either side of the line; now the upper voice's alone, as LilyPond does. Two voices' dots also share one column, as LilyPond's do: `voice { d4. } { e4. }` puts its dots on two rows, not one. No book in the tracked corpus or the owner's writes these shapes, so no existing page moves.
- **Importing a grand staff with cross-staff notes.** A voice belonged to whichever staff its last note was written on, so a left hand ending on a note in the right hand's staff took the whole hand up, sometimes leaving one staff with a bass clef in the middle of its music. A voice now sits where most of its notes are, and a note on the other staff comes in as `@cross`. `lysc xml` writes `@cross` as the note's `<staff>`, so it survives the trip both ways. A `<forward>` naming no voice after a `<backup>` no longer overflows the voice just finished: the next voice to write takes the gap, and stands on its beat. A tuplet bracket with no time modification no longer writes a stray `}` that unmade the whole file. A two-note tremolo comes in as `repeat tremolo N { a b }`, where it used to be two notes each the whole span long. A voice blank in a bar closed by `||` or `|.` keeps that bar, and a voice that starts mid-bar stands on its beat, where both used to put its notes early. A pedal comes in drawn as the source draws it (`Ped.` and `*`, a bracket, or both, as the part's `pedal` style), and its release stays with the hand that pressed it. `lysc xml` writes both back: a pedal's `line` and `sign`, a `repeat tremolo` as `<tremolo type="start|stop">` where it was its notes spelled out, and a stem tremolo (`c2:16`), which it used to drop.

### Copilot's chat teaches Lily#

- Asked how to write `.lys`, the chat teaches from a path of its own (`docs/LEARN_FOR_LLM.md`): the most useful operations first, then notes, form, words, chords, piano, drums, a band and the page, a stage at a time, with the lesson for each. Its examples compile.

### The pedal sounds

- `@sustain` plays: in the `.mid`, the WAV, the preview and MIDI out, as real pedal events, the notes keeping their written lengths. On a grand staff it holds all the staves; it lifts at the onset of the note `@!sustain` is written on. It was only drawn until now. `@sostenuto` and `@unaCorda` still only draw.

### The chat's composing checks

- A compiler warning the chat's last revision brings goes back to it once more before the piece is written. Told of a choir's parallels, it is no longer told it may hold a note to avoid them, and the guide's hymn has its bass sing the words.
- A choir is told of its parallel fifths and octaves with no `check voiceLeading` line, and its inner voices moving with the soprano over the bass are no longer told to find a rhythm of their own. Two parts or more with no dynamic level are told. The guide says a line opening on a weak syllable opens on an upbeat.
- A melody in one note value and in leaps is told it is no tune, and a revision that keeps it goes back once more before the piece is written.
- A player's notes before the first level are said, where the section does write one: a piano's left hand alone in bar 1, the first level in bar 2, opened louder than the piece's climax. A form's `~A` is played: the review's form, a drop in level and the key a piece begins and ends in read it now. The one-figure finding says an intro or a coda may keep the figure.
- The bars of a piece are counted to its closing bar line: a last chord's fermata no longer makes a bar more in the review, the length finding or the count of a form going round. The guide tells a piano piece to hold its broken chords and a quiet tune in the pedal.
- The readings of a tune's rhythm leave out a section named as a frame (intro, outro, coda and the like): a few bars of coda no longer take a tune poured into one rhythm under the check's share.
- A mistake the chat's last revision makes (a tune written across a compound meter's beats, say) goes back to it once more, and only that, before the piece is written.
- A piano's two hands are one player for its levels: a level in either is the piano's, and a piano with none until its last section is told. A section where a part only rests no longer counts as where it begins.
- `piano.left-reaches-melody` speaks only where the right hand has the tune, not beside a flute's or a singer's.
- The review reads a solo part's own lower voices as harmony, a key past seven accidentals by its notes, and leaves a mode out of its key checks. A tempo is reported in the unit it is written in (`♩. = 96`).
- A form going round is said beyond a band: with no words, a section played three times or more and over half the bars played being repeats (`form.played-three-times`). A rondo's refrain is left alone. The review no longer praises such a piece for its return or its length.
- The composing guide says that a section plays twice at most, and what a variation keeps of its theme.

### A chord track written at the top level plays

- `chords prog { C | G7 | }` outside any section, in a file written by section, draws from bar 1. It played nothing, and every part started that many bars late. It now sounds under the bars the page draws it over: a pickup, a section's own meter and key, and a repeat's every pass included. It takes no time, and the MusicXML and `lysc ly` carry it the same way (`lysc ly` wrote a pickup as a whole bar, three beats late, and a 3/4 bar on a 4/4 grid).

### Review a piece

- The composing checks now say which check made each finding, and which parts and bars it is about (`CompositionChecks.Findings`).
- `ScoreReview.Json` reports on a score: its facts, what it does well, the compiler's errors and warnings, and the findings, each with why it matters and when it does not apply. The language server answers it as `lilysharp/reviewScore`, and VS Code's chat as `#reviewScore`.
- The review also reads the key (`KeyChecks`): the key the notes are heard in against the key written (a forgotten key signature), notes outside the key that lead nowhere, and a chromatic passing note spelled against its direction. It lists the chords a row or `@chord(…)` writes, with their degrees and, outside the scale, their roles (a secondary dominant, a borrowed chord, the Neapolitan), and asks about a chord that fits no role or does not go where its role leads.
- **`lysc review`** prints the review, or with `--json` the report. `--focus` keeps one theme. It fails only on a score that does not compile.

### An ottava's line can be a wave

- `[lang]` **`layout { ottavaLine dashed | wave }`**: `wave` draws an ottava's line as an old print does, a wave with no hook. `dashed`, with its hook,
  stays the default. `lysc --set ottavaLine=wave` takes it too, and the twin writes LilyPond's `style` and `edge-height` (OMR request 17).

### A tie on one note of a chord

- **`<c f d~>8. <c f d>16` ties the d alone**, and the c and the f sound again, on the page, in the sound, in MusicXML
  and in the LilyPond twin, as LilyPond's chord_body reads it. A chord takes its ties on its members or on the whole chord (OMR request 16).

### An ottava no longer prints through the title

- `[engraving]` **The page reserves a system's ottava.** Its label, line and hook were on the system's silhouette
  but not in the extent the title's and the page's springs read, so a first system's "8va" printed through the
  title, as LilyPond 2.26.0 does not, and an "8vb" under the last staff had no room in the page's height (OMR request 18).

### A rest pushed out of the staff keeps the next system clear

- `[layout]` **The page spaces systems by a rest where it was pushed to.** The staff's own silhouette
  read the push and the system's did not, so a rest another voice pushed under the staff could stand
  on a stem of the system below, and one pushed above could reach past the page's top spring. On
  `dot-cross-voice-spacing` the first staff moves from 10.28 to 13.27, LilyPond 2.26.0 at 13.77. Owner's
  report 2026-11-01, Cafe-no-Midori.
- `[layout]` **A score of one staff prints its part's short name** from the second system on, as a
  score of two staves and LilyPond do. Its own road took the long name alone.

### A guitar's thumb is not its tune

- `[check]` **A voice under another voice's chords is their bass.** The composition checks read a
  guitar's thumb as the part's line: "98% half notes" on the thumb the guide gives, and "a chord
  reaches over the tune". **A tune's note between chords in its own voice** is measured from the
  chords' top, not their low strings, so it is no longer told it leapt. Answering these took a
  piece's tune away. Owner's review 2026-11-01, Ameagari-no-Cafe.
- `[docs]` **The composing guide's guitar alone has its tune**, a third voice above the chords, in
  between the strokes and held over the bar line. A dynamic goes in one voice only. Four notes struck
  at once at most, the hand within a few frets.
- `[chat]` **A new piece with eight or more chords no hand can hold goes back** every time it is
  proposed after its first check. A solo guitar's 14 were written in, the chat calling them hard to
  hold. Owner's decision 2026-11-01, Ameagari-no-Terrace.

### The preview's loop keeps every stroke

- `[preview]` **A loop no longer drops a chord's later strokes.** A chords row that plays a strokes
  part sounds each stroke from the chord's one place, which the loop took for a repeat's notes: only
  each chord's first stroke was left and the time closed up, four bars going round in two. Each
  stroke now carries its number (`MidiNote.Strike`), and a real repeat is still played once.

### A tied stroke is not struck again

- `[midi]` **A chords row that plays a strokes part no longer strikes at a tie's end.** `4 4. 4 8~ |
  4 4. 4. |` struck the chord on the next bar's downbeat as well, because the `~` after a stroke was
  never read as that stroke's tie. The stroke now sounds on through the tie into the same chord
  (`Am7 | Am7 |`), and stops at a different one, which waits for its own stroke. A rest between a
  tie and the next stroke breaks the tie. Owner's page 2026-11-01, a bossa nova's tied batida.
- `[docs]` **The composing guide's bossa nova is the owner's batida**, 1, 4, 7 of the first bar and
  3, 6 of the second, as chords and as `strokes` (`4. 4. 4 | r4 4 r8 4. |`). **A guitar alone** has
  its own example: the thumb in one voice and the fingers on three neighbouring strings in the other.

### Composition checks: the tune's shape across a song

- `[check]` **One rhythm in nearly every phrase is said** — two-bar phrases (else four), counted
  from each section's first bar, three quarters of them in one rhythm: "10 of its 12 2-bar phrases
  have the same rhythm — one formula poured into every phrase". The bar-by-bar readings missed a
  two-bar formula, which splits into two bar rhythms of half the bars each. Owner's review
  2026-11-01: a song's every phrase in `8 8 4 2 | 4 2 r4`.
- `[check]` **A song's chorus with no opening of its own**: the section the form plays most
  opening with another section's first phrase note for note. And **a peak spent early**: the
  tune's highest note in its first phrase and never passed, or the chorus staying below the
  sections before it (level with them is fine). Both for a tune a lyrics track sings.
- `[check]` **Phrases that all end the same way** (where the phrases themselves vary): three
  quarters of the two-bar phrases with their last two notes at the same places and the same rest
  after — "10 of its 10 phrases end the same way". **Sections closing on one figure**: the first
  four notes of the last bar the same intervals in most sections of a song. **A short song is told
  its length** though it is one part: a lead sheet was let off as a head played round, but a
  song's words run out (24 bars, 69 seconds).
- `[editor]` **A tune held against its chords eight times or more is turned down from Copilot's
  chat every time**, as a bar that does not add up is; the chat had kept twelve "as colour".
- `[docs]` The composing guide's song with words: the chorus's hook is written first — two bars
  with the song's highest note and a rhythm of its own — then the verse, lower, in another rhythm.
  A song to sing and play yourself gives its verse and chorus eight bars each, two lines of words.

### Composition checks: a singer who never breathes, a word lost from the page

- `[check]` **A voice part singing 16 bars or more in a row without a rest is said** (a voice
  preset — soprano, alto, tenor, baritone, voice-bass — or any part a lyrics track sings): "sings
  48 bars in a row without a rest (bars 5–52, as the form plays them) — a singer breathes". A bar is
  sung through when the part's notes cover it with no gap. Owner's review 2026-11-01: a song to
  sing and play yourself sang its 48 bars from the first note to the last without one.
- `[editor]` **A syllable with no note to sing it on (LYS4001) is turned down from Copilot's chat
  every time**, as a bar that does not add up is: the chorus's last word was left off the page, the
  warning told once and the piece written.
- `[docs]` The composing guide's song to sing and play yourself: the bridge is a change (a chord
  the verse and chorus do not use, a tune of its own, or another strum), and the singer breathes.

### A written-out verse says its number once

- `[render]` A `verse N { … }` prints its number where the verse begins, written out or stacked, not
  again at each line it runs on to, as LilyPond's `\set stanza` does. Words with no `verse` beside
  numbered verses have no number (they printed "1." on a system the verses end on).
- `[check]` **Four-bar phrases keeping one rhythm for each bar's place** (three quarters of the
  bars, where whole phrases differ), and **a song's chorus sung three times or more, the last as
  the first**. Owner's review 2026-11-01 (風の道).
- `[check]` **A song's lines cut to one count of notes** (3, 3, 5, 2 a phrase, whatever the rhythm)
  and **a chorus whose first bar is another section's**, an octave apart or none. Owner's review
  2026-11-01 (あしたの窓).
- `[check]` **The singers of a choir**: two parts in octaves or unison, a lower part above the one
  over it, an inner part going from chord tone to chord tone, and voices singing bars with no
  words. Owner's reviews 2026-11-01 (風のひかり, 夢の先へ). The composing guide gains a paragraph on a
  chorus for a school choir, piano part included.
- `[docs]` The composing guide: a style named is its rhythm first, with a tango's and reggae's
  figures and a bossa nova's two-bar bass, its batida and its tempo (owner's review 2026-11-01,
  the figures read from a jazz teaching page he pointed to); over a chords row, the batida as a
  `strokes` part the row plays.
- `[check]` **A tune under its own chords** is said: a part in voices, another voice's chord reaching
  over the tune in half its bars (a solo guitar's bossa nova, 2026-11-01).
- `[check]` **A last chord with its singers out of order** is said (a soprano under the alto).
- `[check]` **A piano under singers that only holds** is said, and a section named chorus (sabi,
  refrain, hook) is the chorus however often the form plays it: a Verse sung twice was read as the
  chorus over a Chorus and a FinalChorus sung once each.
- `[editor]` What the check still finds when the chat's piece is written goes to the extension's log,
  with a notification, whether or not the chat tells it.
- `[editor]` **Singers doubling each other for a fifth or more of what they sing are turned down
  from Copilot's chat every time** (short of four fifths, which may be a piece in unison).
- `[docs]` The composing guide: a long note is its chord's own tone, or resolves to one, and falls
  on a word that carries the meaning. Copilot's chat calls `lilysharp_proposeScore` directly.

### A chord row's diagrams no longer pressed into the staff under them

- `[render]` The page breaker prices a section label, rehearsal mark or tempo stacked over a row
  the system opens with where it is stacked: resting on the staff it stood inside the row's band
  and cost its line nothing, so a page was chosen that the chain could not hold (13 staff spaces
  over), and the compression pressed each diagram into its staff. Owner's report 2026-11-01.

### A piece composed in Copilot's chat opens once, finished

- `[editor]` A proposal for a piece the chat itself just wrote, while the text is as written and
  the musician has said nothing since (by the Copilot session log; by the text alone in a chat
  that keeps none), is written into the editor again in its place — no candidate panel over the
  piece just composed. Owner's report 2026-11-01: the chat revised its new piece unasked, and
  the panel opened beside it.

### A chord row strums: `strokes` and `plays`

- `[grammar]` **`strokes NAME { … }` is a part that holds a rhythm and no pitch** — `strokes
  rhythm { section A { 4 8 8 4 4 | % | % | % | } }`: values alone, each a slash head (the part has
  no other, so the `/` goes unwritten; `/4` still reads as itself), rests, ties, bar lines and
  `%`. A note, a chord, a drum or a `q` in it is an error (LYS2021). Owner's design 2026-11-01: a
  song to sing and play yourself whose chords sounded on beat 1 only.
- `[midi]` **`chords NAME plays STROKES` is how the row sounds**: the chord in force is struck at
  every stroke, each held to the next stroke or the slot's end, on the row's own track; it draws
  nothing. A row without `plays` holds each chord over its slot as before (a keyboard's reading).
- `[score]` **`strokes NAME`** draws the strokes as a one-line staff — no clef, key signature or
  name (`as lines 5` widens it, a string after the name labels it); a chords row written above
  it stands over it. The LilyPond twin writes the staff with `line-count = #1` and
  `\improvisationOn`.
- `[lyrics]` **`lyrics NAME sings STROKES`** puts words under the strokes, one syllable a stroke —
  a verse whose tune is not written out.
- `[check]` A strokes part is no part to the composition checks: it is not asked for an
  instrument. The lead-sheet guide (COMPOSE_FOR_LLM) now asks for the strum in every such song.
- `[render]` **A by-part `strokes` (or `part`) written above a by-section `section A { … }`
  no longer hides the section's other parts**: its inner `section A` cell was taken as the
  section's body, and the singer's cell under the root-level `section A` was never walked. A
  root-level body now outranks a by-part cell as the section's representative.

- `[editor]` `score { strokes ▮` and `chords NAME plays ▮` offer the document's strokes parts;
  `chords NAME ▮` offers `plays` (owner's request 2026-11-01). The strokes part after `plays`
  is coloured as a part reference when it resolves (owner's report, the same day).

### Verses are `verse N { … }`, and the number is a label, not a line

- `[grammar]` **A verse is written `verse 2 { How I won- der | what you are | }`** — the words
  for the second time the section is sung; `verse 1,3 { }` and `verse 1-2 { }` cover several
  times, `verse ~1 { }` hides the number. The word is contextual (a syllable elsewhere, and a
  legal track name). Owner's design 2026-11-01: the former `[2. … ]` read like a form's
  repeat ending; it is an error now (LYS4003), still read as the verse it meant.
- `[render]` **Where a verse's words go follows from the form, and the number never chooses
  the line**: under `|: B :|` the verses stack under the one printing, in order, each with
  its number; a section the form sings again written out (`Verse Verse`) prints each verse
  at its own printing on the FIRST line, with its number before the words — `2.` before the
  second printing's, mid-line when both printings share a system. Until now the second
  printing drew an empty first line and its words on the second (帰り道の灯り, bars 13–20).
- `[editor]` The lyrics-body completion offers `verse 1 { }`, `verse 2 { }`, `verse 1-2 { }`
  and `verse ~1 { }`; the `verse N {` head is coloured in a lyrics block.
- `[docs]` The guides Copilot's chat reads answer "add a second verse" and "make the chords
  strum" in *Common requests* (`docs/GRAMMAR_FOR_LLM.md`), and the composing guide's
  song-to-sing-and-play recipe writes its verses as `verse N { … }` in one track.

### A section label over a leading chord row clears the verses above it

- `[render]` **A label (Verse, Chorus, a rehearsal mark, a tempo) stacked over the chord row
  that opens a system no longer prints through the lyrics of the system above**: the previous
  system's verses are solved into the room between the systems with the leading row as a
  chain element, and that element knew the row's symbols and diagrams only — the label the
  outside-staff pass had stacked over them was invisible to it, so a second verse was let down
  onto the label wherever the room allowed (owner's report 2026-11-01, 帰り道の灯り: every
  mid-line label cut through verse 2). The chain now prices the label where it will rest on
  the row, and when the solve moves the row, the label moves with it instead of floating where
  the row was.

### Hairpins back to back meet with a gap

- `[render]` **A crescendo ending on the note a decrescendo starts on no longer runs through it**:
  `d''8@!cresc@decresc` drew the crescendo to the note's right edge, across the decrescendo's
  open end. As in LilyPond (hairpin.cc, adjacent spanners), each now stops a third of the bound
  padding short of the note column's centre, the two open ends two thirds of a space apart. A
  niente pair keeps its shared circle; a dynamic text on the note stays the bound.

### A tuplet that sounds no note value is warned

- `[check]` **LYS2020: a tuplet whose notes sound a length no note value writes** — `tuplet 3/2
  { g8 }` is 1/12 of a whole note — is warned at the bracket: "the notes inside a 3/2 bracket add
  up to 3 of one value played in the time of 2 (three eighths, or a quarter and an eighth) — a note
  the bracket covers may have been left outside it". Counted where the bar is counted, nested
  tuplets each on their own, once per tuplet. A scan read `ees''4 tuplet 3/2 { g''8 }` for a
  bracket over a quarter and an eighth; only the bar's 13/12 was named before.

### The twin draws a short final bar's line without a bar check

- `[lilypond]` **A short final bar completing the pickup ends with `\bar "|"` in the twin**: Lily#
  holds `partial 4 … | e'2. |` correct (pickup + final bar = one bar) and draws the bar line;
  LilyPond has no such rule, so the `|` there was a bar check that failed ("bar check failed at:
  3/4") and drew nothing. The glyph draws the same line and asserts no count — as the twin already
  writes a `|` under \cadenzaOn. A voice span in that bar counts as its longest voice; a bar
  holding a phrase word or a repeat mark is left as it was.

### The preview lights a drum chart's bar where the chart is written

- `[editor]` **A drum chart of phrase words no longer keeps its whole staff lit**: a kit of
  `drums { hats back kick } |` bars stayed lit in the preview whatever the caret did, and a click
  on a Dr bar jumped to a phrase at the top of the file. The chart's hits carry the phrase bodies'
  positions, so each bar's written stretch ran from the phrases down to its own bar line, and the
  caret anywhere between lit every bar after it. A bar is now written where its chart is
  (`Measure.WrittenStart`): the caret in the chart lights that bar alone, a click on it goes to
  the chart, and the notes themselves still point into the phrase bodies.

### Composition checks: a section's rhythm, an accompaniment's figure, the length's wording

- `[editor]` **Compose with AI's check reads the melody's rhythm section by section**: where the
  whole piece's count passes because other sections vary, a section whose bars run three quarters
  in one rhythm (four bars or more) is named — "in Verse 8 of its 8 bars have the same rhythm".
- `[editor]` **An accompaniment playing one figure in every section is said** (a bass, a piano's
  hand, any part that is not the melody): each section's commonest bar read as its rhythm and its
  intervals from the bar's first note, so a figure moved along the chords counts as one; in all but
  one section of six or more too. The drums' kick-and-snare rule gains the same "all but one of six"
  tier.
- `[editor]` **`#chordVoicings` answers no voicing that sounds one pitch on two strings**: the
  diagrams' G shape 35503x (its fourth string at the fifth fret and its open third string both G3)
  used to come back as `<g, d g g d'>`, and the doubled note read as a mistake on the page.
- `[editor]` **`#chordVoicings` takes the part's sound, and on a distorted one answers power chords
  first**: a new input `sound` (the part's `midiInstrument`). On an overdriven or distortion guitar a
  full chord blurs, so the root and its fifth, with the octave above — two or three notes, the
  deepest root and lowest position first — lead the list and the full shapes follow; a chord with
  no perfect fifth over its root (dim, aug) or over another bass has none, and the answer says so.
  Before, an overdriven guitar took the tool's first E5 shape, `<e, e b e' b'>`, for a whole piece.
- `[editor]` **Full chords on a distorted sound are said**: a part whose `midiInstrument` distorts,
  striking four notes or more in half of its chords (eight or more), is told to strike two or three
  and leave the full chord to a clean sound.
- `[editor]` **One chord progression under the whole piece is said**: the lowest note sounding at
  each bar's start, read section by section; when every section (or all but one of six or more)
  walks the same loop of two chords or more, from any of its chords, the finding names the loop and
  asks for a progression of the chorus's or the bridge's own — unless the music is built on one, a
  blues or a vamp.
- `[editor]` **Levels set, not shaped, are said**: no crescendo or decrescendo anywhere and three
  sections or more opening on a `.subito` level — the drop finding's own escape, written into
  every section to quiet it.
- `[editor]` **The octave-slip finding reads each voice as its own line**: a chorus tune in one
  voice over the same guitar's chords in another was told of slips between the two. MIDI notes
  now carry their voice (`MidiNote.Voice`).
- `[editor]` **A tune over its own part's chords is read as the tune**: every melody reading (the
  bars a tune is played in, its note values, its rhythm, its steps, its bar shapes, its clashes,
  its endings) reads the part's line voice — of a `voice { } { }` part, the voice with the most
  single notes — and, in a band's instrumental, only the bars that voice plays a line in. A chorus
  hook in the first voice over power chords in the second was told "a tune in 0 of the 76 bars",
  "only 19% of its moves are steps" and "65% quarter notes" (the riff's chord-and-rest eighths
  counted as the melody's). The part's own chords now count as harmony its tune sounds against.
- `[editor]` **"A tune is played in only…" counts a chord struck where the tune rests as the
  tune's bar** (`<g, d>4 b'4 d''2`, what the finding itself asks for: single notes at least two,
  the chords no more than half of them), and asks for a tune in a third of the bars, not half — a
  piece built as the finding advises, riff under the verses and the tune in the choruses and a
  solo, had 32 of its 68 bars with a tune and was still told.
- `[editor]` **A staff that restates the chords row is said**: a chord instrument whose bars are
  block chords of the row's chord sounding there, in four fifths of its bars (eight or more), is
  told to drop the staff (the row with its diagrams is what a guitarist reads) or to write what
  the player plays. A song to sing and play yourself had a guitar staff of five-note strums under
  its chords row.
- `[lang]` **`instrument baritone`**: a voice preset for the untrained man's voice, G2–G4, read in
  the tenor's octave-down treble clef — a tenor's C5 let a song to sing and play yourself go where
  the singer cannot. The range check (LYS1052) holds it; the ranges table in GRAMMAR_FOR_LLM lists it.
- `[ai]` **The composing guide says how a song to sing and play yourself is written** (弾き語り,
  "chords and lyrics"): `instrument alto` (F3–F5) for a woman's song and when no voice is named,
  `instrument baritone` (G2–G4) for a man's — the range check then holds the tune — a lead sheet's shape (`score { chords NAME  staff singer  lyrics words }`, no
  guitar staff), the row in every section, and always the diagrams: `layout { chordDiagrams all
  chordList true }`, a shape written at a chord with no usual one.
- `[editor]` **A guitar striking its chords under its own tune is said**: in a band, a fretted part
  whose one voice strikes chords twice or more in a bar while another plays a line, in half its
  tune's bars (four or more), is told one player's hands cannot — let the chords rest while the
  hook plays, or give the tune a second guitar part. A chord struck once where the tune rests is
  left alone.
- `[editor]` **The length finding says how not to lengthen**: a section that returns is named again
  in the form, and that counts; a copy under a new name with a few bars altered is not length.

### Rows-only sheets stack like LilyPond's

- `[render]` **A sheet with no staff — `score { chords prog  lyrics verse }` — makes its first
  row the alignment's anchor and spaces every row under it by its own ink and spacing**, as
  LilyPond does for a staffless system (page-layout-problem.cc's append_system corner case,
  measured on 2.26.0: `audit/lp-geometry/probes/staffless-fretboards.ly`). The lyrics line
  stands 5.5 staff spaces under the chord line (the Lyrics context's ideal) and never closer
  than 0.5 to the chord line's ink — names **and diagrams**. A written shape's diagram
  (`Dm7(xx0211)`) used to print through the words: the two rows were stacked by a flat 0.6
  band gap that read neither row's ink. The grid's bar lines count as the lyric row's ink, so
  the diagram keeps its 0.5 off the bar tops.
- `[render]` **A chords-only grid's cell encloses the diagram**: on a line whose chords draw
  diagrams the bar lines run down past the diagrams' feet, with the same room under them the
  tallest name's ink has over it; lines without a diagram keep the four-space cell. The
  meter is centred in the cell. (Owner's decision over LilyPond's picture of a FretBoards
  line hanging under a bar-less ChordNames line.)
- `[render]` **A chords-only grid with two chords rows is one grid**: the bar lines run
  unbroken from the first row's cell top to the last row's cell bottom (`chords prog` over
  `chords prog as roman`), and the meter is centred in that span. **A track placed twice on the same tuning draws its diagrams once**, under the LAST
  of its rows — name, name, diagram; the rows above print the names alone (a row over a
  differently tuned part is a different diagram and still draws).
- `[render]` **The words of a lyrics grid stand centred between the bar ends**: the four-space
  cell is split so the row's tallest ink has the same room over it as its deepest ink has
  under it. A kana row (ink 0.88 em up, 0.12 down) used to sit high in its cells; a Latin
  row moves by a few hundredths.

### The chord-diagram grammar: one key, one question

- `[lang]` **The capo and the chord-shape table are the piece's own lines**, written once at
  the top level beside `time` and `key`: **`capo 3`** (1–11; every pressed shape in the file,
  the printed names and a `diagram(…)` item's sound follow it, in every score) and
  **`chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }`** (the shape each chord draws
  wherever it is named). Until now both were words of the layout's `chordDiagrams` key, so a
  named `layout` had to copy the table, two scores could sound one item under two capos, and a
  chord sheet with a capo and pressed names but no diagrams could not be written.
- `[lang]` **`layout { chordDiagrams written | none | all }`** answers one question — which
  chords draw a diagram: those with a written or listed shape (the default), none at all, or
  every chord — and **`layout { chordTuning TUNING }`** is the tuning a chord with no fretted
  part draws on (a chords row's, a piano's; `guitar` when unset). The old
  `chordDiagrams guitar capo 3 all { … }` is a wrong word of the key like any other — no
  backward compatibility, by the owner's rule, and no machinery for it (an error that named the
  new spelling, with a quick fix that wrote it, lived for a few hours the same day).
  A `capo` line with no fret, a fret of 0 or above 11 is LYS1058; `chordShapes` with no block
  LYS1059, a broken table LYS1060; a second `capo` or `chordShapes` is LYS4005 and the last wins.
- `[render]` **"Capo N" prints at the score's head only where the score shows the capo** —
  diagrams, or pressed names (`chordNames shape | both`); a score of sounding names with no
  diagrams prints no line. The LilyPond twin's `instrument = "Capo N"` follows.
- `[lang]` **The table's shapes are checked** (LYS1039) on the guitar, on each fretted
  instrument the parts play and on each `chordTuning` a layout writes.

### Cues, tuplets and chord diagrams

- `[lang]` **`layout { cueSize N }`** chooses a `cue { }`'s size as LilyPond's font-size step, -8 to
  0: -4 (the default, LilyPond's CueVoice) is 0.63 of the staff's size, -2 is 0.79, about a
  Sibelius part's cue. Everything the cue prints follows — heads, stems, flags, beams, rests, dots,
  accidentals and its clef — and the LilyPond twin writes the `\CueVoice` context's `fontSize`.
  `lysc --set cueSize=-2` takes it too.
- `[render]` **A rest inside `cue { }` is drawn at the cue's size**, and spaced and boxed for it; it
  was full size while the notes around it were small. A whole-bar `R` keeps its size, as LilyPond's.
- `[render]` **A grace rest's dot is a grace dot** (font-size -3), as LilyPond draws it; it was full size.
- `[render]` **An octave line ending inside a tuplet stops after its own note**: `tuplet 3/2 { d'''8@!15ma
  c''8 b'8 }` went on transposing c'' and b'.
- `[render]` **A tuplet under a chord's diagram stays by its beam**: the diagram clears the bracket and the
  chord name clears the diagram, as LilyPond stacks them. The tuplet's number used to climb over the
  diagram, and the bracket could run through the name.

### Section names and bends

- `[lang]` **`layout { sectionLabelAlign center | left }`** says where a mid-line section name
  stands on its bar line. `center` (the default, the page as before) centres it, as LilyPond's
  RehearsalMark is; `left` puts its left edge on the bar line, LilyPond's own SectionLabel, so a
  mark over the last note of the bar before stands beside it. The LilyPond twin writes the same.
- `[render]` **A guitar bend's arrow and amount are ink the marks above the staff clear**: a
  section name or a tempo over a bend's "full" now stands above it instead of on it.
- `[render]` **A bend on a bar's last note gets its room**: the bar widens so the arrow and its
  amount end before the bar line, with room for a section name beside them.
- `[render]` **A drum staff's level written in both voices at one moment prints once** (`@ff` on the
  hands' line and the feet's used to print "ff" twice).
- `[lang]` **Two different levels in a drum staff's voices at one moment warn** (LYS4033): `@f` on
  one line and `@p` on another — one drummer plays one level.
- `[lang]` **A voice that runs past its span's first voice warns** (LYS2019): a `voice { } { }` span's
  later voice, or a `drums { }` chart's later line, written longer than the first. It warns at
  the bar where the extra bars begin.
- `[render]` **A voice span is as long as its longest voice**: the extra bars of a later voice are
  drawn. The first voice is padded with empty bars, the section runs on with it, and the other
  parts are padded with empty bars (LYS2007 and the section's CodeLens say they are short). This
  holds on the page, in the LilyPond and MusicXML exports and in the MIDI. Before, those bars were
  heard after the song ended and drawn nowhere.
- `[lang]` **A bare `@diagram` on a `<…>` chord draws the chord's own notes as fretted**
  (`<g b d' f'>1@diagram` draws xx5431). The fingering is found on the part's strings: no crossed
  strings, the lowest position, the fewest fingers. The `.ly` twin draws the same shape.
- `[lang]` ⚠️ **A chord from a shape has two words: the word says what is seen**
  (docs/chord-syntax-design.md).
  - `chord(F 133211)1` sounds the shape and prints its NAME, with the diagram of the shape
    written. Before, `chord(…)` printed neither. `chord(x02210)` names itself from its notes (Am).
  - `diagram(F 133211)1` sounds the shape and draws its diagram, with no name.
  - Both draw on the page, in the twin and in the MusicXML (`<harmony>` and `<frame>` for
    `chord(…)`); `chordDiagrams none` turns the diagrams off, and an `@chord` or `@diagram` on
    the item draws only one.
  - `chord` and `diagram` are both reserved in music: a phrase cannot be named either.
  - With no shape written the item still sounds. `chord(F)1` plays F A C close by middle C, on
    any part (on a guitar's staff, F3 A3 C4, in the middle of the staff as drawn).
    `diagram(F)1` on a guitar, bass, ukulele or banjo plays and draws the instrument's usual
    shape (pressed above a capo). Before, it was a silent spacer that warned (LYS1040). A shape
    written badly, or only for another instrument, still warns.
  - Ctrl+Shift+Up/Down steps either item's shape, and completion inside the parentheses offers
    the chord symbols.
  - Spread in `<< >>`, the item draws its diagram once, over its first note, on the page and
    in the twin. Before, it drew one over every note.
  - Strum after strum, the diagram and the name stand where the chord changes, and again at the
    head of each system: `chord(F 133211)4` four times prints one F and one diagram, not four. Any
    other chord in between (an `@chord`, an `@diagram`, another shape) starts again. A repeat takes
    no room in its bar, so a strummed line is as tight as one without diagrams. The twin makes the
    same choice on LilyPond's own line breaks.
- `[editor]` **Right-click a `chord(…)` or `diagram(…)` item → "Convert to Chord Notes <…>".** The item
  becomes the `<…>` chord it plays — its notes lowest first, with string numbers and the octave
  marks the frame there needs: `diagram(133211)4` → `<f,\6 c\5 f'\4 a'\3 c'\2 f''\1>4`. A
  `chord(…)` item's name stays as a bare `@chord` (`chord(F)1` → `<f a c>1@chord`; the symbol
  goes into the mark only when the notes would name the chord otherwise); the diagram does not.
  The file must sound the same afterwards, or nothing changes. Not inside `<< >>`.
- `[page]` **On a rows-only sheet the section label clears the tempo under it.** The boxed "A"
  printed on the "♩ = 100" of a chords-and-lyrics sheet whenever no chord stood under the
  tempo to lift it (a wide first syllable pushes the first chord off its column): the tempo's
  quiet base on a text row stood under the five-line top-line guard of the outside-staff pass,
  so the pass never saw it. A text row's guard is its refpoint now.
- `[editor]` **Ctrl+Shift+PageUp / PageDown on a `chords` row entry walks the key's seventh
  chords** (`Cmaj7` → `Dm7` → `Em7` … `Bm7-5` in C major, stopping at I and at VII, from the
  degree the name's root stands on); Ctrl+Shift+Up / Down keep stepping the shape.
- `[cli]` **`lysc percent` is gone** — the book rewriter for the old `repeat percent` /
  `repeat unfold` (0.13.0). Backward compatibility has no tools here; the editor's quick fix on
  LYS1047 still rewrites an item where it stands.
- `[lang]` **`<< c e g >>4@todo` marks the group**: the mark rings the group's first note in
  the preview, with its memo and `.down`, and the editor's list and quick fixes name it as
  the group's. It was the one mark of the group's that was refused (LYS4008).
- `[page]` **A diagram over a `<< >>` group leaves the group evenly spaced**: `<< diagram(G 320003) >>1`
  spread its first gap to twice the others, the diagram's box pushing the second note away. The
  box is the group's now — cleared by the column after the group, the group's own gaps
  stretching alike — for a spread `diagram(…)` member, the group's `@diagram` and its
  `@chord(NAME SHAPE)`.
- `[page]` **`chordDiagrams none` draws no `@diagram` either**: it drew one there while every other
  diagram stayed off. The same in the `.ly` twin and MusicXML.
- `[lang]` **A chord item with no shape, reviewed** (owner's review):
  - `diagram(F)` plays the shape it draws on every part; a piano part voiced it close under a
    guitar diagram it did not play.
  - `chord(F)` draws no diagram in a `chordDiagrams … all` score: it sounds close, and a diagram is
    a score's while the notes are the part's.
  - The close voicing stays in the instrument's range (a ukulele's G is G4 B4 D5, not G3), stands
    by a bass staff's foot on a bass staff, and on a fretted part goes up an octave until a hand
    can hold it (a bass's F is F2 A2 C3, not F1 A1 C2).
- `[editor]` **Ctrl+Shift+Down at a `chord(…)` or `diagram(…)` item's usual shape takes the shape
  away**: `chord(F 133211)` → `chord(F)`, as `@chord(F 133211)` → `@chord(F)`, and
  `diagram(Cmaj7 x32000)` → `diagram(Cmaj7)`, whose name alone still draws and plays the usual
  shape. A shape with no symbol (`diagram(x32010)`) stays.
- `[lang]` **`<f a c>1@chord@diagram(xx321x)` is not warned** (LYS1056 was): the bare `@chord` names
  the chord's notes and the shape is one way to hold them — what Ctrl+Shift+Up writes from a bare
  `@diagram`. LYS1056 stays for a single note, where the name is read off the shape.
- `[page]` **An `@diagram` beside a chord name stands under the name**: `<f a c>1@chord@diagram`
  drew the diagram over the F, now as `@chord(F 133211)` does — name, then diagram, then staff.
- `[editor]` **Right-click a `<…>` chord → "Add Guitar Diagram".** The chord stays and gains
  `@diagram(SHAPE)`, the shape a bare `@diagram` draws: `<g b d' f'>1` → `<g b d' f'>1@diagram(xx5431)`.
  With the caret on the shape, Ctrl+Shift+Up/Down walks the other ways to hold the same notes
  (a bare `@diagram` shows the first: Up writes it out, Down at the first goes back to bare)
  (*fingering 2 of 3*), the notes unchanged.
- ⚠️ `[lang]` **A chord diagram takes its part's instrument first**: a guitar part's chords draw
  guitar diagrams in every score, and `layout { chordDiagrams ukulele }` now speaks for the chords
  no fretted part owns — a piano's, a voice's, a lead-sheet row's. Under `chordDiagrams ukulele
  all` a guitar part's `chord(F 133211)` played the guitar shape and drew the ukulele's F.
  `chordDiagrams none` still draws nothing.
- `[page]` **An `@diagram` strum after strum stands where the diagram changes**, as a `chord(…)`
  item's does: `<f a c>4@chord@diagram` four times draws the diagram once (and again at each
  system's head); the `@chord` name prints on every chord. The same shape as the voice's diagram
  before it — an item's or another `@diagram`'s — is a repeat. The LilyPond twin makes the same choice.
- `[page]` **An `@diagram` after a `<< >>` group is drawn**, over its first note and under its
  name, as the LilyPond twin already drew it; a bare one draws the group's notes as fretted. It
  warned (LYS4008) and drew nothing.
- `[lang]` **A part written in two voices is checked in a file whose scores name their own forms**:
  LYS1055 and LYS1057 said nothing there, the notes being filed under "voice1"/"voice2" instead
  of the part.
- `[editor]` **"Add Guitar Diagram" on a single note** (light bulb, Ctrl+.), in a part with a
  fretted instrument: `c'1` → `c'1@diagram(xxxx1x)`, where the note is held.
- `[editor]` **Right-click a `<…>` chord → "Convert to Chord Symbol chord(…)"**, the way back from
  Convert to Chord Notes: `<f,\6 c\5 f'\4 a'\3 c'\2 f''\1>1@chord(F)` → `chord(F 133211)1`. The
  name is the chord's `@chord(NAME)`, else read off its notes; the shape goes in when the close
  voicing `chord(F)` plays is not the notes (on a fretted part) or a diagram was drawn; the
  `@chord`/`@diagram` marks go, the rest stays. The file must sound the same, or nothing changes.
- `[lang]` **A diagram that no longer sounds its chord warns** (LYS1057): on a fretted part, an
  `@diagram(SHAPE)` on a `<…>` chord whose shape is not the chord's notes — edited since the shape
  was written. The quick fix writes the chord's own shape. A capo or a transposing part, every note
  moved alike, is not a difference.
- `[editor]` **The diagram steps and Add Guitar Diagram work in a file whose scores each name their
  own form**: they read the notes off the MIDI, which plays nothing there, and refused ("not
  played in any score"). They read the page now — and so do the chord checks, LYS1055 and LYS1057,
  which were silent there, and Convert to Chord Notes's "sounds the same" check, which passed
  without comparing anything.
- `[page]` **A bare `@diagram` on a single note draws where the note is held**: `c'1@diagram` is
  `xxxx1x` on a guitar (it was unknown, and drew nothing). Ctrl+Shift+Up/Down walks the other places
  — `xxx5xx`, `xx-10-xxx` — and Down at the first goes back to the bare mark. A chord's shape over a
  single note still walks its chord's shapes.
- `[editor]` **Ctrl+Shift+Up/Down steps a shape with no symbol** — a `diagram(x32010)` item, an `@chord(x32010)` (which used to step the note it is on), and an `@diagram(133211)` on a single note or a rest — through the shapes of the chord it spells. On a `<…>` chord, `@diagram(SHAPE)` walks the ways to hold that chord's notes instead.
  It walks the other shapes of the chord the shape sounds, rewriting the shape only: x32010 is C,
  and the status bar says *C: shape 2 of …*. Down at the first shape keeps it.
- `[editor]` **Hovering a `diagram(…)` item with no symbol names its chord** (*this shape is
  **Am***), and the quick fix (Ctrl+.) writes the name in: `diagram(Am x02210)`, or shows it too:
  `chord(Am x02210)`. A player who found a shape by ear learns what it is.
- `[editor]` **Ctrl+Shift+Up/Down steps the shape under the caret.** In `@chord(C x32010 0003)` the
  caret on `0003` walks the ukulele's shapes, even where the first score draws guitar diagrams.
  The status bar names the instrument: *C (ukulele): shape 2 of 39 (0403)*.
- `[lang]` **The name comes with `@chord`, the picture alone with `@diagram`.**
  - `@chord(C)` is a name, `@chord(C x32010)` a name over its diagram, `@chord(x32010)` the name
    read off the shape over it, `@diagram(x32010)` a diagram alone. To learn a shape's name, play
    it: `chord(x32010)1`.
  - A bare `@chord` beside an `@diagram(x32010)`, whose name and diagram were drawn apart, warns
    (LYS1056) and names the one word that says both: `@chord(C x32010)`, or `chord(x32010)` in
    place of the note.
  - A bare `@chord` on a single note warns (LYS1020): there is no chord to name, and nothing was
    drawn or said.
  - An `@diagram` shape whose string count is not its part's fretted instrument's warns
    (LYS1038). `@diagram(0x32010)` on a guitar drew seven strings in silence.
- `[lang]` **A chord its player cannot hold warns** (LYS1055).
  - On a guitar, bass, ukulele or banjo, it warns when no string per note within a hand's reach
    (four frets) fits the chord. The warning names a voicing of the same notes that can be held,
    as a chord diagram writes it (`3x3430`).
  - On a violin, viola, cello or double bass, a chord of three notes or more warns: a bow sounds
    two strings at once. So does a double stop off its neighbouring strings.
  - In a bowed part, completion's chord rows write a double stop: the first two notes of the
    chord (`Cmaj7` writes `<c e>`). Lesson 1's step 5 says so.
- `[ai]` **Composing in the chat asks which voicings a player can hold**: a new tool,
  `lilysharp_chordVoicings` (#chordVoicings). Give it a chord symbol, an instrument and a
  register; it answers the voicings, commonest first, as Lily# chords with their diagrams. A
  bowed string's answers are double stops (language server request `lilysharp/chordVoicings`).
- `[lang]` **A key past seven sharps or flats warns** (LYS4034), naming the key that sounds the
  same: `key des minor` (eight flats, every A a B𝄫) → `key cis minor`.
- `[lang]` **A hairpin whose next level goes the other way warns** (LYS4035): `@decresc` leading to
  a louder level than it starts from, `@cresc` to a softer one.
- `[ai]` **A drawn D♭ or A♭ asks for its minor as C♯ or G♯ minor**.
- `[lang]` **LYS2007 says where a longer part runs on**: when one part writes more bars than the
  others, the warning gives the line and column where its first extra bar begins. Before, a line
  of 57 phrase names did not say which one was the 58th.
- `[ai]` **The composition checks tell two more things**:
  - A drop of two levels or more between two phrases a part plays one after the other, inside a
    section. A phrase played again keeps the levels written in it.
  - A drum part whose crashes mostly come in off the bars the other parts' phrases begin on.
  - A section that plays an earlier one again, note for note in every part, with only its levels
    and marks changed. This is caught even when the copy is written out in phrases with new names,
    and when a bar or two differ (nine bars in ten the same).
  - A drum part playing one bar sixteen times running, with no fill or crash between.
  - A tune in long notes now counts as a tune: one or two single notes a bar, running on. Before,
    such bars were counted as no tune at all.
  - A natural out of the key written with an accidental the key does not use, such as the leading
    tone B written `ces` in C minor. The grammar for LLMs now says that a note's name is its
    pitch: the key never changes it.
  - When a band's only part over the bass is told it has no tune, or that nobody plays the chords,
    it is also told to share the two: chords under the verse, the tune in the chorus. Before, each
    finding pushed it to the other end.
  - A last bar where one part runs on while the others hold their final note.
- `[render]` **A drum part's bars are counted by its notes**: the page's bar count had counted only
  a drum part's bar lines, so a drum part longer than the others was cut to their length.

### Span ends — BREAKING

- `[lang]` **A span is closed by the name it was opened with**: `@8va … @!8va`, `@rit … @!rit`,
  `@15mb … @!15mb`. Any name of the family used to close
  any start (`@8va … @!15ma`, `@rit … @!accel`), as LilyPond's one stop does; that is now an error,
  LYS4032, whose quick fix writes the opening name. The drawing is unchanged. An unclosed span is
  told its own end; MusicXML import writes it. Ctrl+Shift+Up / Down on `@8va` steps the printed
  spellings (15mb, 8vb, 8va, 15ma) and renames the `@!8va` that closes it.
- `[lang]` **An ottava is written by the label it prints, and by nothing else**: `@8va` `@8vb` `@15ma`
  `@15mb`. The Italian words `@ottava` / `@quindicesima` and their `(bassa)` forms are retired:
  they are unknown annotations (LYS1008) like any other unknown name, and draw nothing. MusicXML
  import writes the labels, and MusicXML export now writes an `@8va` line at all (it read only the
  words). The LilyPond twin still writes `\ottava #n`.
- `[lang]` **An ottava's and a trill's `@!` stands on the LAST note the line covers**: `c4@8va d e
  f@!8va` moves f too and the bracket stops after it; `c4@trillSpan d e@!trillSpan f` trills c, d
  and e and the wave stops before f. Until now the end went on the first note OUTSIDE the line, as
  LilyPond's `\ottava #0` and `\stopTrillSpan` do; written that way the line is now a note longer. A
  chain of trills needs no `@!` between them (a new start ends the one running). Text spans,
  hairpins and phrasing slurs already ended this way; a pedal's `@!` is still the note it is lifted
  at. The LilyPond twin writes `\ottava #0` / `<>\stopTrillSpan` after the note (inside a grace that
  follows it), MusicXML writes the octave-shift stop at the note's end and reads it back onto the
  note before it, and the upper staff of a grand staff now names its directions' `<staff>`. Drawn
  against LilyPond: an 8va ending on a bar's last note now stops just after that note's head, as
  LilyPond's does (it used to stop at the bar line).
- `[lang]` **The trill span is `@trillSpan … @!trillSpan`**, opened and closed by one name like every
  other span. LilyPond's `@startTrillSpan` / `@stopTrillSpan` are no longer accepted: they draw
  nothing, as any unknown annotation (LYS1008). The LilyPond twin still writes `\startTrillSpan` /
  `\stopTrillSpan`.

### Drawing

- `[render]` **A text spanner's line reaches the note its `@!` stands on**: `@accel … f@!accel` ends over
  f's head (the column's centre less 0.25), as LilyPond's does; it stopped 0.25 short of f before.

### Checks

- `[lang]` **`check` — a pragma that turns a check on.** `check voiceLeading s a t b` compares the
  parts named, highest voice first, for four-part writing: parallel fifths and octaves (LYS3002),
  crossed voices (LYS3003), voices too far apart (LYS3004), overlapping voices (LYS3005) and
  hidden fifths and octaves in the outer voices (LYS3006) — information, by the sounding
  pitches. Nothing drawn, played or exported changes. A check Lily# does not have, an undeclared
  part, a part twice or fewer than two parts is LYS3001. `check` is no keyword (a part may be
  named so). A part may be several voices — a hymn's two staves with two voices each: the
  branches of its `voice { } { }` (first highest, called by their names), or its chords' notes
  from the top; a unison written once is shared, not parallel. docs/voice-leading-design.md.
- `[editor]` Completion offers `check`, the checks after it and the parts not named yet; the
  line has a hover, and renaming a part renames it there.

### Octaves — BREAKING

- `[language]` **Lily#'s octaves are LilyPond's, in every part and for every instrument** (owner's
  decision 2026-10-28). Breaking: a file written before this sounds and draws an octave off where its
  marks relied on the old rules.
  - `octave absolute`: a bare `c` is C3 and `c'` middle C, as in `\fixed c`; it was C4.
  - Relative: a section's or phrase's fresh frame starts at F3, as a pitchless `\relative` does; it
    started at C4.
  - No `instrument` preset moves an octave (`instrument bass` used to anchor at 3, `flute` at 5), so
    writing `instrument bass` into a scanned part no longer moves its notes. `part X { octave N }`
    still moves a part's base, explicitly.
  - An octave clef (`treble_8`, a guitar) is written at sounding pitch, as in LilyPond: the clef's 8
    draws it an octave up, and the twin writes no `\transpose`.
  - Under `pitch concert`, an octave-only transposer (bass, piccolo, guitar) is typed as it sounds.
  - `[lsp]` The `instrument` hover, completion and status line list no octave (every part is at 3).
- `[editor]` **The step keys on a typed `pitch written` / `pitch concert` rewrite the music it
  governs** (the file's line, or a part header's), so the piece sounds and prints as before
  (`OctaveModeConverter.SwitchTypedPitch`):
  - an octave-only transposer moves by its octaves;
  - a chromatic transposer (a B♭ trumpet, an E♭ saxophone) is **respelled** by the interval between its
    page and its sound, as `\transpose` spells — every note, and every key in its music or header.
    Turned into its player's letters, a part with no key of its own gets the file's key moved the
    same way (`part tp { instrument trumpet key g major }` in an F major piece); back at concert
    pitch, a header key that is now the file's goes;
  - a part that shares a section's key with the others cannot be respelled alone: it keeps its
    letters under its own `pitch` (or, switched on its own header, the step is refused);
  - nothing changes when the result would not sound note for note the same.
- The repository's scores, lessons, site examples and tests are re-marked to sound and draw as before:
  every pitch is moved by what the legacy build played (`OctaveModeConverter.MigrateFromLegacy`).
  `samples/` is not touched.
- `[midi]` `[musicxml]` **The note after a phrase reference is read from the phrase's anchor in the
  F3 frame** (the page already did this). For a body opening on g, a or b, the MIDI and MusicXML read
  it from C, an octave below the page.
- `[import]` MusicXML import writes LilyPond's octaves: C4 is `c'` in `octave absolute`.
- `[cli]` `lysc octave --absolute` help: a bare `c` is C3.
- `[ai]` A piece composed with AI is written under `pitch concert` and opened without it: an
  octave-only transposer is re-marked to its written octave, and a chromatic transposer is respelled
  in its player's key (keeping a part-level `pitch concert` only under a shared section key). The prompt states LilyPond's octaves and asks for no `octave N` crutch.
  A leftover `octave N` is dropped on open.

### Preview

- **A caesura over a low beamed grace no longer stops the render** (`grace { d'16@caesura e16 } c1`:
  "Function does not accept floating point Not-a-Number values"). The sign stands at the top line,
  out of the grace's reach, and the missing rod between them was summed as −∞ into the run's
  rod, so the run could close without end and its beam was quanted on NaN. The gap's floor there
  is the spring's own minimum now; a breath was spared only because it ends the beam.
- **An instrument name wider than the paper's margin stays on the paper.** LilyPond lets a name too
  wide for its 15mm indent overflow into the margin, and past the paper's edge when the margin is too
  narrow ("Electric Guitar" first, "E. Bass" on later systems). LILYSHARP-OWN: the indent (and the
  short indent) grows until the widest long (short) name stops a staff space short of the edge; a
  name LilyPond keeps on the paper leaves both as LilyPond sets them.
- `[editor]` **The red frame round a bar an OMR reader flagged no longer runs through a `@todo` memo.**
  The frame stands two staff spaces over and under the staff, where a memo is set; the edge that
  would cross a memo now breaks round it, a quarter space clear, and the frame keeps its size.
- `[editor]` **A `@todo` memo no longer drops onto a tempo after the next render.** The memo is set
  where nothing else is drawn, by what the page records as it draws; the overlays (tempo and other
  marks, ties, slurs, bar numbers) replayed from the last render wrote their text past that record,
  so from the second render on (a save) the memo found the tempo's place empty. On a page with memos
  they are drawn live now, as the systems already were.

### Playback

- `[midi]` **The dynamics play at LilyPond's levels** (`ly/midi-init.ly` absolute-volume-alist): pp 62,
  p 70, mp 77, mf 86, f 95, ff 102, fff 108 (they were pp 35, p 50, mp 65, mf 80, f 95, ff 110, fff 120
  — twice LilyPond's spread, which a SoundFont player, squaring the velocity, made some 11 dB from p
  to f), sf 1.00 → 127; a note with no dynamic plays at LilyPond's default 0.71 → 90 (was 80).
- `[editor]` **Export as WAV** from the preview, the command palette and the Explorer's submenu —
  `lysc wav`'s sound, through the preview's sound font when it is a SoundFont 2 (`.sf2`), else
  through an `.sf2` the export asks for. The language server's `lilysharp/export` takes `wav` with
  a `SoundFont`, and refuses a missing font, an `.sf3` or a DLS bank before it writes anything.

### MusicXML import

- `[import]` **A bar a voice has nothing in no longer becomes `r1`.** A further voice of a staff writes
  an empty bar (a spacer of its bar — the source draws no rest there), and the staff's only or first
  voice a bar rest `R`, which lasts its bar in any meter: in 6/8 the `r1` was four beats in a bar of
  three, and every such bar overflowed (homr.musicxml: 24 overflowing bars and a misaligned pair of
  parts gone). A further voice that stops short of its bar (notes for half the bar, no `<forward>`
  after them) is filled out with spacers to the measure's longest voice: `<cis b,>4. s4.`.

### Chords

- `[language]` **A chord's name is checked against its notes** (LYS1054, information): a member of a
  `<…>` chord that is not a tone of the `@chord(…)` written on it is noted, with the chord the notes
  spell and a quick fix that writes it (`<c' f' g'>1@chord(C)`: "f is not a tone of C: the chord's
  notes spell Csus4", the note as written). Tones left out are not noted, nor a single note's `@chord`.

### Scan import

- `[editor]` **The pictures beside the scan keep their bar in the frame** as they zoom and scroll.
- `[editor]` **Fix OMR Marks with AI reads a bar point by point**: the prompt says what sounds
  together, how ties, slurs and beams join, which voice a note is in, how its pitch is read, which
  symbols a reader confuses, and what the bars around it say.
- `[editor]` **Fix OMR Marks with AI handles a missed barline**: a bar box spanning two bars is
  measured against its neighbours and named to the AI, which writes the line's music as the bars
  the picture shows.
- `[editor]` **Write the missing bar line**: a quick fix on a bar whose length is a whole number of
  bars of its meter writes `|` where each bar ends (not where a note is held across), and Edit Bars
  Beside the Scan offers it on the row. The panel shows every bar a line holds, and its pictures
  zoom with Ctrl+wheel and scroll with a drag. `[lsp]` `lilysharp/missingBarLines`.
- `[editor]` **The scan view's head button is Edit N Bars Beside the Scan…** (it was Fix N marks with
  AI…), and the preview's and the scan view's right-click no longer offer Fix OMR Marks with AI…; a
  row asking the AI shows a turning ring and a pulsing word; *original* / *your edit* / *AI proposal*
  over the draft switch it, and Ask AI starts from the line the draft shows; what the AI said
  shows in the row's head marked "AI:", with your edit in the draft too. `[editor]` the preview's right-click on a chord's note has *Select
  Chord* (the caret past its `>`), and a caret on a chord as a whole lights all of it; the field completes as the editor does (`[lsp]` `lilysharp/completeText`:
  the completion of a text held outside any editor, each item made plain for a field). A bar beside the scan is cropped from
  the line it is written on now (it went by the reader's line numbers, wrong once a line was added
  or deleted above it).

### Chords for a transposing part — BREAKING

- `[lang]` **`chords NAME for PART { … }`** types a chord track in PART's letters — under PART's
  `pitch`, so a B♭ trumpet's player's letters by default — and it sounds what they mean
  (`chords tpc for tp { G6 }` sounds F6). A track with no `for` is sounding pitch and prints as
  written: no `pitch` moves it (owner's decision 2026-10-28, `Semantics.ChordTrackPitch`).
- `[lang]` **A score row's `chords NAME for PART`** prints the row as PART's player reads it on
  that page, over the track's own `for`. **The staff a row stands above no longer moves its
  names**: `score trumpet pitch transposed { chords prog  staff tp }` now prints the concert
  chords; write `chords prog for tp` for the trumpeter's.
- `[lang]` LYS7006 (a `for` that names no part) and LYS7007 (two blocks of one track for
  different parts).
- `[editor]` Ctrl+Shift+Up / Down on a typed `pitch` respells a track `for` a chromatic
  transposer with its notes (root and slash bass), and Compose with AI does the same on open.
- `[editor]` Completion offers `for` after a track's name (definition and score row) and the
  parts after it; the part after `for` is coloured, and a body after `for PART {` still
  completes chords.
- `[midi]` `[musicxml]` `[ly]` A `for` track plays, exports and transposes from what its letters
  sound. MusicXML puts a row's harmonies on the part it is for, else on a part that does not
  transpose where the score has one.

### Tablature

- `[lang]` **A tab says the octave it is played in**: `tab bass5 melody as 8vb` frets a guitar
  line an octave lower on a five-string bass (`8vb` `15mb` `8va` `15ma`, after the one `as`,
  beside `numbers | full`). Only the frets move — not the MIDI, the staff or the part.
- `[lang]` LYS5004: a tab in its own tuning that leaves a quarter or more of its notes off the
  strings, where an octave or two would put every one on, names the word; the quick fix writes
  it. The tab never picks an octave by itself.
- `[ly]` The twin frets a tab on the item's own tuning (`tab bass5 melody`), not the part's, and
  with its octave.
- `[editor]` Completion offers the octave words after `as`, and the other selector after one.

### Editing

- `[editor]` After `@!` completion offers the span ends (`MusicMarkItem.ParseSpanEndName`'s
  names), the span open before the caret first; `!` is a trigger character there and nowhere else.
  The list right after `@` offers `!` too, which writes it and opens those names.
- `[editor]` Smart typing leaves a `paper`, `layout`, `fonts`, `header`, `midi` or `markup` block
  alone: `paper { size a5 }` lost its 5 to the duration rule.
- `[editor]` The octave step pair (Ctrl+Shift+PageUp / PageDown) on a mark that takes `.up` /
  `.down` — an articulation, a dynamic level, `@text` / `@diagram` / `@todo` — steps its placement
  (`.down`, none, `.up`) instead of its name or level, which stay on the semitone pair.
- `[editor]` The `@` list is sorted alphabetically (lower-cased, as VS Code compares), `!` first,
  instead of by family; the `@!` list keeps the open span first.
- `[editor]` A digit typed right after `@` (or `@!`) begins the annotation's name, so `@8va`,
  `@8vb`, `@15ma` and `@15mb` complete; smart typing used to take it as the note's duration
  (`c'4@` + `8` → `c'8@`).

- `[editor]` **A minor key's step keys walk its key signature** (the natural minor: A minor
  walks the notes of C major); the leading tone is no longer a stop of its own.
- `[lsp]` **The part properties complete in a nameless `part { }` and in a part with a short
  name** (`part flute "Flute" "Fl." { }`): both bodies got the music completions instead, so
  `instrument` was not offered (the block scan read only the named part with one quoted name).

### Ask AI

- `[editor]` **The automatic AI model passes over Copilot's "Auto"** (id `auto`, which routes each
  request and reports another model's family); chosen by name it is labelled `copilot/auto`.
- `[editor]` **Compose with AI tells the model its own name** (`LanguageModelChat.name`), for a
  composer line when one is asked for; the exchange log records the model each request went to.
- `[editor]` **Composing for the piano.** The composition check leaves a piano's left hand out of the
  one-note-value finding, adds hands whose tessituras stand more than an octave apart, and lowers the
  right hand's ceiling to G5; the composer's plan names the devices that make the character asked
  for, and GRAMMAR_FOR_LLM says how a piano piece's two hands fill the keyboard.
- `[editor]` **Composing: LilyPond's octaves, and staves named by the hand.** The composer's prompt
  and GRAMMAR_FOR_LLM say that Lily#'s absolute octaves are not LilyPond's (`c'` is not middle C in a
  part anchored at C4) and that a staff is named by its instrument — a solo piano names no part; the
  plan gives each register as it will be written. The composition check's right hand now goes back
  over A5 (it was D6), and a part labelled "Right hand", "L.H.", 右手 or 左手 is a finding.
- `[editor]` **Compose with AI composes.** Its own system prompt casts the model as a composer, has it
  plan the piece in a `<plan>` block that is read by no one (key, form of 32 to 64 bars in 4- and
  8-bar phrases, chords and cadences, theme, registers, ending) before the `<note>` and the `<file>`,
  and names each part's bare `c` for absolute octaves. GRAMMAR_FOR_LLM's "Compose a piece" shows no
  whole piece any more (its three 8-bar pieces were composed after, length and tempo changes
  included) and says what a piece needs; the composition check adds a piece under 16 bars, one that
  ends in another key than it began, and one whose last chord is not over its tonic.
- `[editor]` **The AI's exchanges are logged** (Output → *Lily# AI Exchange*): every message sent and
  every reply, word for word, the grammar replaced by its length.
- `[editor]` **A composed piece's piano hands stay in their register.** The composition check finds a
  left hand whose sounding middle is under F2, or a right hand's over D6 (`instrument piano-left` /
  `piano-right`, or two staves braced with no instrument), for the AI to revise; the grammar says where
  the hands lie and that `piano-left` writes a bare `c` as C3, `piano-right` as C4.
- `[editor]` **A composed piece's preface quotes the AI's first answer**, not a repair's word.
- `[language]` **The grammar for the AI: a part names its `instrument` and writes no `clef` or `octave`
  beside it** — the preset brings both; its own skeleton and the "add a bass line" example now do so.
- `[editor]` **A note out of its instrument's range is named to the AI as written, with the note to
  write** in the repair (`c,8` → `c8`), and the grammar's ranges say how `instrument bass` writes its
  low E; the candidate's head shows the AI's word right under the request, the warnings after it.
- `[editor]` **Accept on an unsaved score finds it** (a reused `Untitled-1` had pointed at an old saved file).
- `[language]` **The grammar for the AI has the instruments' ranges**: a table generated from the
  range LYS1052 warns by (the written ends found by the compiler), with the rule to keep a part with an
  `instrument` inside it. `[editor]` The candidate's head scrolls a long list.
- `[editor]` **A composed piece opens in relative octaves**, converted by the server before it opens.
  `[lsp]` `lilysharp/convertOctaves` takes a `Text` in place of an open document.
- `[editor]` **Ask Again revises the candidate shown** (it was answered against the file as it was
  before the candidate, so changing what the candidate added failed).
- `[editor]` **Compose with AI…**: a new piece in a new score from a description, written with
  instruments, an ensemble's bracket, contrasting sections and textures, and checked as music once
  it compiles (no instrument, a piano's brace for an ensemble, one note value, one rhythm for
  every part) — what is found goes back to the AI for a revision. `[language]` the AI grammar's
  *Common requests* gains *Compose a piece*, with a string quartet, a band and a jazz lead sheet as
  its examples; a band piece is checked for drums, an electric bass and a chord instrument, and for
  one tempo.
- `[editor]` **The AI candidate's Accept / Ask Again / Reject come back after a failure** (the
  language server restarting mid-request left them greyed out): the panel returns to the
  candidate shown, the reason under its buttons.
- `[editor]` **Ask AI can write a new piece in place of the score** (the whole new file, not
  edits quoting the old one, which failed), and a failed request says why its last try was
  turned down.

### Chords

- `[editor]` **Add Chord Track reads the chords the parts play**: the notes of the score the
  preview shows, beat by beat — sevenths, diminished and suspended chords, slash chords —
  changing where that fits clearly better. Where a line sounds alone, the chord it spells is
  chosen — the key's first, a seventh where its seventh is played — together with the chords
  around it (V → I, ii → V); one pick sets how rich (Plain, Standard, Rich). A score of the
  melody's staff alone harmonizes the melody. The track goes above that score's top staff, a row
  of its own. It wrote one diatonic triad a bar from the melody, the accompaniment unread.

### Practice

- `[editor]` **A count-in in the preview's practice menu**: one bar of clicks before the music,
  in the meter where it starts (a pickup over the count's last beats).

### Getting started

- `[editor]` **The New Score template and lesson 1 introduce Ctrl+Space and both pairs of step
  keys from the start**; lesson 1's step 3 tries them on the first note.

### Chord rows

- `[language]` **A chords-row entry that is no chord is warned (LYS1053)**: `C7b9`, `C-5` or a
  misspelled quality printed as written and played its root alone, with nothing said, where the
  same symbol in an `@chord` was warned. The row still prints and plays it so; the warning says
  so and names the fix (`C7(b9)` or `C7-9`, `C(b5)`). None of the 1,014 books of the repository
  and the corpus has one.

### The preview

- `[editor]` **The preview's Play from Here is on a bar's right-click too**, playing from its first note.

### The scan view

- `[editor]` **The scan view's head stays whole when the pages are zoomed and scrolled
  sideways** (it slid off to the left with them).

### The AI candidate panel

- `[editor]` **The AI candidate panel keeps its view when After and Before are switched, zooms
  with Ctrl+wheel and scrolls when the sheets are dragged** (without selecting the notes it
  crosses); under them, **Text after Accept** shows the whole file with the changes marked,
  opens at the first change, keeps the buttons in view and scrolls inside.

### Completion

- `[editor]` **`transpose` and `transposition` open their values once completed**: the target
  pitches from c, up and down, each with its interval; and the four octave markers.

### Reading a scan

- `[editor]` **The progress of a scan's reading says more**: the step (finding the staves,
  reading page N of M, checking the reading against the pages, writing the score), the time so
  far, told again every second, and about how long the step has left once the pages have a
  pace. The check on save shows its time in the status bar.

### Tremolos

- `[engraving]` **A tie or slur on a two-note tremolo's notes keeps the tremolo**:
  `repeat tremolo 3 { g''16 b'16~ } <b' g''>4` prints two dotted quarters joined by the
  tremolo's beams, the b' tied into the chord, as LilyPond does. The `~` was counted as a third
  note of the body, so the tremolo was written out as six beamed sixteenths, and the first b'
  was tied to the g'' after it (warning LYS4007). Found by the OMR on a piano piece.

## 0.14.0

### Breaking changes

Two changes can make a file you wrote for 0.13 read differently:

- **A chord in relative mode is read as its first note** (below, *A chord is read as its first
  note*): its first member is placed as a single note would be, and the next note counts from
  it. A chord whose first member carries `'` or `,` may now sound an octave away from where it
  did (`<c' e' g'>` is now the spread C5 E6 G6; the close chord an octave up is `<c' e g>`).
  Nothing warns — listen to, or look at, the chords that carry marks.
- **Tuning words of several words are camelCase** (below, *Language*): `guitarDropD`, not
  `guitardropd`. The old spelling is now `Unknown tuning 'guitardropd'. tuning names are
  case-sensitive; known: …`, an error that lists the spellings.

What prints differently with no change to the file: a bass tab's strings (a new planner, fitted
to the owner's fingering), a slurred pair on a tab no longer kept on one string, a one-page
score's PDF and preview keeping the whole paper, and a PDF page the paper's own size.

### The VS Code extension is Lily# Studio

The editor is now called **Lily# Studio**; the language, its compiler `lysc` and the commands'
*Lily#:* prefix keep their names, and the Marketplace identifier (`yotsuda.lilysharp`) and the
settings' keys are unchanged, so it updates in place.

### Engraving

- **One part on two staves under two clefs places its notes under each staff's own clef.**
  With `staff melody` and `staff bass melody`, the part's notes were placed once, under the clef
  the first staff that writes one names, and the other staff drew those places under its own:
  the treble staff's C5 stood two octaves up, and a `clef` change that is none under the bass clef
  (or a section's return to the part's clef) went missing from the treble staff. The part was
  already collected once per staff; each collection now takes its own staff's clef, and each
  staff draws its own — no extra work for any score.
- **A score that fits one page keeps the whole paper in the PDF and the preview.** Lily# used to
  cut a lone page under its music in every output (LILYSHARP-OWN; LilyPond always engraves onto
  the paper), so an eight-bar song printed as an A4-wide strip. The PDF and the preview now show
  the paper, as LilyPond does; the pictures — PNG and SVG, made for a web page — are still cut
  under the music, and `lysc boxes`, read with them, keeps their page. Nothing moves on the page.
- **A PDF page is the paper's own size**: an A4 book is 595 × 842 pt (Letter, 612 × 792). It
  was 753 × 1050 pt — the staff drawn at 6 pt a staff space, 1.2 times LilyPond's 4.98 (the
  option's comment called 6 pt "~1.7 mm"; it is 2.1 mm), and an 18 pt border added round the
  paper, whose margins the layout already holds. Printed at 100% a page now measures what its
  `paper { }` says.
- **The preview's pages stand apart**: the interactive SVG leaves a 2.5-staff-space gap between
  two pages, each page its own white sheet (exports keep their pages edge to edge).
- **A slur no longer keeps a tab's notes on one string; a tie still does** (the owner's
  decision, reversing 2026-09-14): a sung line's slur is a melisma, not a legato on the
  instrument — さくらさくら's slurred E–C eighths had slid four frets up one string. Both
  planners; the frozen bass fingering changes with it, approved by the owner. Dropping it alone
  raised the strings left to write over the owner's books from 6,925 to 7,208 (they often keep
  a slurred pair on one string); the bass planner's other costs, refitted without it, bring them
  back to 6,918.
- **The `.ly` twin opens on one key.** A file key followed by a part header's key, or by the
  first section's own opening key, was written as two `\key`s at one moment; LilyPond keeps the
  first and discards the rest, so the twin printed the file's key where the page prints the later
  one (test/key-opening-override: D major for A major). The earlier ones are left out now, as the
  file's tempo already was.
- **The bass planner does not follow an open string with an open lower one** (the owner's
  muting rule: the higher string rings on and, with no finger down, the left hand must stop to
  mute it; a stopped lower note mutes it by itself, and upward the right hand does). D then A is
  the A string's 5th then the E string's 5th; an open E before the low B's open string becomes
  the B string's 5th (La Isla Bonita bars 23–24, as the owner fingered it). Over the owner's books
  the pair falls from 250 to 52 (the books themselves: 90), and the strings left to write from
  6,948 to 6,925. The frozen fingering changes with it, approved by the owner.
- **A bass tab's strings are chosen by a planner fitted to the owner's fingering, and frozen.**
  The owner fingered 267 bass books by hand in LilyPond; LilyPond's own string for every one of
  their 119,448 tab notes was read back (an unmarked note is always its highest string, the
  lowest fret). The new `BassFingeringPlanner` plays those books with a median of 19 strings left
  to write per book where the previous planner left 45 and LilyPond 96 (85.7% of the notes as
  fingered, from 74.1%), and keeps every fingering the owner stated before (the bass cases of
  `TabFingeringExpectationTests` and `TabStringNumberTests`; the two it had missed now pass).
  It favours the middle strings and the 2nd–6th positions, stops the D and G rather than playing
  them open, keeps a repeated note on its string, and after a fall lets the hand go anywhere.
  **Its output is frozen**: `BassFingeringGoldenTests` holds its every string over 400 generated
  bass lines, so a reviewed tab cannot change under a user between versions; a change needs the
  owner's approval and a line here. Guitars and the other fretted instruments keep the general
  planner. Tests that measure tab layout against LilyPond twins now write their strings, so they
  measure layout and not fingering.
- **A mark at a line's start clears the key signature.** A section label (or any mark above the
  staff) over a key whose accidentals stand above the top line — A major's G♯ reaches 1.9 over
  it — touched them: the line-start key was in the systems' skylines but not in the staff's own
  profile, which the marks stand on. It is now, as the clef and the meter beside it already
  were, and the label stands where LilyPond 2.26.0 puts it (the box's bottom 2.38 over the top
  line).
- **A dashed bar line (`!`) is drawn in a score of two or more staves.** The staves' bar lines
  are folded into one per boundary, and the dashed one had no rank — it tied with "no bar line",
  which won, so it vanished from every staff (one staff never folds, and drew it). It now ranks
  above the plain bar and below the double, and spans the staves of a `staffGroup`.

### Language

- **An `octave` that lowers a transposing preset twice is warned (LYS1050)**: `instrument bass
  octave 2` writes a bare `c` as C2, and the preset plays it an octave lower still, C1. The
  warning names both pitches and the preset's own octave.
- **`instrument contrabass5`, the five-string contrabass**: the contrabass's clef, octave and
  sound, strung B0 E1 A1 D2 G2 (`tuning bass5`), its range down to B0.
- **A note the part's `instrument` cannot sound is warned (LYS1052)**: a flute's B3, a soprano's
  D6 — by the pitch it SOUNDS, so a B♭ clarinet's written E3 (D3, its lowest note) passes and its
  written D3 does not. Every preset has a range (`InstrumentDefaults.SoundingRange`, a
  professional player's); read off the notes the MIDI export plays, and only for a book that
  names a preset.
- **A `tuning` of another instrument than the part's preset is warned (LYS1051)**: `instrument
  ukulele tuning guitar` frets on the guitar's strings. An override within the family
  (`instrument guitar tuning guitarDropD`) is not warned.
- **The tuning words of several words are camelCase**, like every other name of several words:
  `guitarDropD`, `guitarOpenG`, `guitarDadgad`, `bassDropD`, `doubleBass`, `banjoOpenD`,
  `banjoDoubleC`, `ukuleleD`, `tenorUkulele`, `baritoneUkulele` and the rest (19 in all; one-word
  ones such as `guitar`, `bass5` and `ukulele` are unchanged). The old all-lowercase spellings
  (`banjoopend`) are unknown tunings now — **breaking**, with no migration message.
- **A second `as` in a staff or ossia row is LYS0042**, one error on that word
  (`staff melody as pitch transposed as lines 1`: one `as` takes every selector, so write
  `as pitch transposed lines 1`); the selectors after it still read, where the row used to give
  three unrelated errors. The editor offers a quick fix that deletes the extra `as`.

### Editor

- **`lilysharp/playback` names each note's track and the meter's beats**: `PlaybackNote.N` indexes
  the new `Parts` (the track names), and `Beats` is one entry per beat of the meter in force, the
  bar's first marked — for the preview's part switches and metronome. The bars are where the bar
  lines stand as the music plays (`MidiFile.BarTicks`, every part's, repeats unfolded), so a
  pickup's beats count back from its bar line and none is a bar's first. `BarEnd` is where the
  music's last bar ends — its closing bar line, where the beats stop (a fermata's hold past it is
  not clicked).
- **Each part's range** (`lilysharp/ranges`, `PartRanges`): the lowest and highest note of every
  part of the score shown, spelled as written (`B♭4`, C4 = middle C), with every place each is
  written, the share of the sounding time on each semitone between them and the tessitura (the
  10th to the 90th percentile of that time) — read off the notes Play sounds, so transpositions, repeats and phrases count; a
  part's chord row and the drums are left out. The preview's *Range* panel shows it.
- **Picking a score row's lyrics track goes on to its part**: `lyrics ▮` writes `words sings `
  and opens the part list (unless the row already says `sings`).
- **Remove All String Numbers** (`lilysharp/removeStringNumbers`, `StringNumberRemover`): every
  written `\N` goes — found by the parser, so one in a string or a comment stays — and a mark
  that stood apart (`a' \2 b`) takes its space with it.
- **A score named like a block keyword completes as a score**: in `score chords { … }` a
  `lyrics words ▮` row offers `sings`, then the parts, where it offered chord names (the
  name was read as a `chords` track's).
- **Part lists include a bare `part NAME`** (and one with a display name): `sings`, `staff`,
  the section cells and the other part lists read only `part NAME {` before.
- **The status bar says where the note under the caret stands**: its part, the bar the page
  prints, the beat (`2 + 1/2` between beats; a pickup's from where its bar would start) and its
  written pitches, with what they sound on a transposing part (`D4 sounds C4`) —
  `NoteStepper.DescribeNote` over `NotePlaces`, cached per document version. On a section a
  `form` names, its bars and which of the form's references to it this is. On a `time` the beat
  it is felt in, on a `tempo` how long a beat lasts, on a dynamic its meaning and MIDI velocity,
  on the common articulations and marks what they ask of the player.
- **The `instrument` completion shows each preset's defaults**: in short as its detail
  (`clef bass · 8vb · tuning bass`), and one line each — clef, octave, transposition, tuning, MIDI
  sound — as its documentation.
- **A stringed `midiInstrument` strums its open strings** when it sounds (the guitars, the
  plucked basses — apart — the violin, viola, cello, contrabass and banjo); others one note.
- **The step keys on a repeat's count** (the `3` of `:|*3`) play it once more or once fewer, from 2.
- **The status bar says what the setting under the caret does** (`lilysharp/caretInfo`,
  `NoteStepper.Describe`): a clef, a key, an `octave`, a `transposition`, a `tuning`, a
  `midiInstrument`, an `instrument` preset, a staff group, a bar line, a page size — one line
  each, where a hover would cover the text being edited.
- **Hovering a part's `instrument` preset lists the defaults it sets**: clef, octave, transposition
  (the written and the sounding pitch, so `octave` and `transposition` cannot be read as one
  shift), tuning and MIDI sound, the line a property of the part replaces struck through. The name
  printed beside the staff is left out.
- **`Ctrl+Shift+Up` / `Ctrl+Shift+Down` on a `fonts { }` entry step its font**: `music` through
  the music fonts this machine can engrave in (Emmentaler, the bundled SMuFL fonts, then the
  user's), a text key (`bend "TeX Gyre Heros"`) through the faces its completion offers, and a
  `size` / `step` its number (`size 2.2` → `2.3`). **On a
  part's `midiInstrument "…"` they step the General MIDI name, and the new instrument sounds** —
  typed or completed names sound too. On a part's `tuning` they step the tuning, family by
  family, and its open strings sound string after string (a ukulele's high G first; a bass's one
  at a time, each stopping as the next sounds — a low chord is muddy). `Ctrl+Space` after `tuning` in a part header lists the
  tunings with their open strings; completing `condensedStaff` / `combinedStaff` opens the clefs
  (and the brace with none), then the part names — or, in front of a written group body, puts
  its `staff` rows onto one staff (`condensedStaff treble { melody p2 }`). On a `clef` Up / Down now step one clef at a time in the
  order `Ctrl+Space` lists them (`treble` at the top), and PageUp / PageDown jump a group (`treble`
  ⇄ `alto` ⇄ `bass` ⇄ `percussion`), a score row's clef word too (`condensedStaff alto { … }`). On a percent mark they step the bars it repeats (`%` → `%2`
  → `%3`), and on a score's `grandStaff` / `staffGroup` / `choirStaff` /
  `condensedStaff` / `combinedStaff` the kind of group (rewriting the body into or out of the
  one-staff kinds; `combinedStaff` only for two parts; PageUp / PageDown jump between the two
  families, `grandStaff` ⇄ `condensedStaff`), on a
  `staff` / `tab` row the one to the other, and on the part a row names (`staff melody`) the
  file's next or previous part, on a `form`'s section the next section, on a `sings` the next
  part; on a bar line its look (`|` `||` `|.` `!`), in the music, and in a `form` its own signs
  (`|` `||` `|:` `:|` `:|:` `|.` `!`, the form's completion now in that order); with a note's length selected the length, with a chord name selected its quality; on a `tuplet`'s ratio, a `repeat tremolo N`, an `R1*N` and a
  `partial` their numbers; on a part's `instrument` the preset (and it sounds — a preset with strings strums them as a
  `tuning` does, a piano hand sounds a Cmaj7); on a value
  word right after its keyword its values (`transposition`, `pedal`, `pitch`, the layout words,
  `paper` `size`, `chords … as`, `tab … as`, a fonts `as`); on a staff row's `as lines N` the line count, on its `as`
  selector word the selector (`lines` / `removeEmpty` / `pitch`), on a `removeEmpty` / `pitch`
  value the value.
- **Lily#: Fix OMR Marks with AI…** rewrites the bars an OMR reader marked as doubtful (`@todo`),
  one request a bar, only when you run it: pick the bars (the least sure first, the ones below the
  scan view's slider checked, the estimate in the title), then review every proposal in the *Bar
  fixes* panel beside the scan's crop of the bar and the score as it is, with the model's reason
  and the gates it passed (compiles without a new error, fills its meter). Nothing is written until
  asked: a bar's *Accept* writes it at once (its own Ctrl+Z) and its *Discard* drops it, each row leaving
  the panel; *Accept All* writes the ready rows (the AI's bars that pass every gate, your edits
  that compile and fill their bar) as one edit, *Discard All* closes the panel; a click on a bar
  shows it in the editor, lit light blue, and a bar the model read as right can be accepted to
  remove its `@todo` alone; the marks go with the lines. A bar the
  model cannot read stays marked and says why (`docs/omr-ai-fix-design.md`, M1; the model is
  `lilysharp.ai.omrFixModel`, a batch `lilysharp.ai.omrFixBatch` bars). The model is shown the
  scan of each bar, the crop of the page the reader read (`lilysharp.ai.omrFixImages`; a model
  that takes no image gets the text alone), and the same command is among a `@todo`'s quick
  fixes (*Fix this bar with AI…*) and in the scan view's head (*Fix N marks with AI…*) (M2).
  A reader that reports `verify-bars` compares each proposal with the scan before it is shown
  (the third gate, *verify*; `lilysharp.ai.omrFixVerify`), and its other readings of a bar
  (`readings`) go to the model as hints (M3).
  The bar to write can be edited in the panel, its picture and gates following the typing (a
  row with no proposal too); **Lily#: Edit Bars Beside the Scan** opens the selected bars in the
  same panel without the AI (*Now*, *Scan*, *Draft*). Both are in the preview's and the scan view's
  context menu, on the bar right-clicked. The AI now answers a row at a time in the background
  (*Ask AI* on each row, *cancel*; the panel opens at once and fills in; a row edited meanwhile
  keeps the edit), and a second command on the same file adds its bars to the open panel.
  A bar can be taken and stay marked (`keep @todo`: a `@todo` at the note nearest the old mark,
  its key kept, the typed words as its memo); the pictures go *Now*, *Scan*, *Draft* (one panel, *Bar fixes*,
  whichever command opened it; each Draft says where it came from: the AI, the AI's edited, yours);
  and the model is told the page decides — the meter is a check, the reader's note and the
  compiler point where to look, and a bar is never padded with spacer rests or dots.
- **The VSIX carries `lysc` beside the language server** (`server/`, sharing its runtime: 0.4 MB
  more). The OMR reader engraves with it to check a scan against the text (after an import, on
  save, the AI fix's *verify* gate); on a machine without `lysc` on its PATH it found none and
  all three checks were skipped. `publish-marketplace.ps1`, `release.yml` and
  `deploy-extension.ps1` publish it.

### Grace notes

- `[language]` **LYS4020 on a grace note's mark now says what is true.** Nearly every mark a
  note carries is drawn on a grace note too (scripts, dynamics, texts, fingerings, spanners,
  head styles, stem directions, breaths, diagrams, plucks); the one left is `@cross`, which
  does not move a grace note to the neighbouring staff. The warning for it read "a grace note
  is not a measure item, so there is no column for it to hang off", a sentence from before
  grace notes were measure items; it now says the grace note stays on its own staff with what
  it carries.

### Chord symbols as a chart prints them

- `[language]` **A chord symbol may be written in any of its printed spellings**, in a chords
  row, an `@chord(…)` and a `chord(…)` item alike: `CΔ7` / `C△7` / `CM7` / `CMa7` / `CMaj7`
  (maj7), `Cø7` / `CØ7` / `C07` (m7♭5), `C°7` / `Co7` (dim7), `C+7` / `C+maj7` (augmented),
  `C-7` / `Cmi7` / `CMI7` (m7 — a `-` straight after the root is the minor third), `C7no3`
  (omit3), and the glyphs `♭` / `♯` wherever `b` / `#` are written (`B♭7/D♭`). Every spelling
  is read as the one chord it names and the page prints the canonical name (`Cø7` prints as
  LilyPond's `Cø` under the default vocabulary, as `Cm7-5` always did). `C-5` is refused and
  names `C(b5)`; a `b` / `#` glued after a letter inside the quality (`C7b9`) stays refused and
  now names both fixes, `C7(b9)` and `C7-9`.
- `[language]` **The parenthesized alteration list**: `C7(b9, #11)`, `Cm7(b5)`, `C(add9)`,
  `C7(omit3)`, `C7(sus4)`, `Cm(maj7)`, `C7(alt)`, `C7(b9)/E` — spaces or commas inside, the
  `(` glued to the symbol. A bare number in it is the extension when the quality has a seventh
  (`C7(9)` = C9, `C7(13)` = C13, `Cmaj7(9)` = Cmaj9) and an added tone otherwise (`C(9)` =
  Cadd9, `C6(9)` = C69). In a chords row the diagram's shapes follow in a second group
  (`C7(b9)(x32310)`); in `@chord(…)` the list is part of the symbol word
  (`@chord(C7(b9, #11) x32310)`). A roman degree takes the same spellings (`IIø7`, `V7(b9)`).
- `[midi]` **A slash bass that is a chord tone is an inversion**: the tone sounds once, below
  — `C/E` plays E3 G3 C4 (it used to sound E4 again inside the window) — while a bass outside
  the chord is an added note under the whole chord (`C/D`). This is LilyPond's own reading of
  `/`; the `.ly` twin now writes `/+` for the added bass (LilyPond realizes and prints both
  the same). The editor's hover lists the same notes.
- `[musicxml]` **An assembled quality exports as its nearest kind plus `<degree>` elements**
  (`C7♭9` is `dominant` + 9 add −1, `C9sus4` is `suspended-fourth` + 7 and 9, `C7omit3` is
  `dominant` − 3, with the printed suffix as the kind's `text`), and the importer reads
  `<degree>` back into the alteration list (`@chord(C7(b9,#11))`). The importer also writes
  `m7-5` for `half-diminished` (it wrote `m7b5`, which the entry grammar refuses) and knows
  `augmented-seventh`, the 11th and 13th kinds and `power`.

### Trill lines over a line break

- `[engraving]` **A trill line's continuation on the next system prints its "tr" again**, centred
  on the first note it covers there, as LilyPond's does (its left-broken bound keeps the "tr").
  Until now the continuation was the wave alone, from the system's start.
- `[engraving]` **A trill line that ends where another starts stops before the next "tr"**
  (LilyPond's adjust-on-neighbor): the second trill no longer rides a level above the first's
  continuation when the wave's last element reached under its "tr" — found by the OMR on a
  piano piece's left hand, where the lifted "tr" ran into the right hand's beams.
- `[engraving]` **The continuation's "tr" clears the note under it as the first "tr" does**: its
  glyph counts toward the line's height (LilyPond's: the glyph's flat profile a staff space
  under the line), so a continuation opening over a high note stands where LilyPond stands it
  (0.04 higher than before on the OMR's piece; exact now).

### Scripts in two-voice music

- `[engraving]` **An articulation of one voice stands clear of the other voice's rest** sounding
  at its note: a lower voice's `a8@portato.up` under the upper voice's `r4` now sits above the
  rest, where it was printed through it (the dash across the rest, the dot inside its ink).
  LilyPond prints the collision — its scripts see only their own voice — so this is Lily#'s own
  rule: the rest stays where the voice puts it, the mark floats. Found by the OMR on a piano
  piece's right hand.

### `@cross` with no other staff

- **An `@cross` on a part that no score draws beside another staff is a warning (LYS4031)**:
  `@cross` moves the note to the other staff of a grand staff, and on a single staff it did
  nothing in silence. The message names the x-head spellings (`@dead`, `@notehead(cross)`) —
  the mistake the owner's own lead sheet had made.

### A chord symbol, figured bass and a chord diagram on a grace note

- `[engraving]` **A grace note takes a chord symbol** (`grace { d8@chord(D) } e4@chord(E)`): the
  name stands over the grace column as LilyPond's ChordNames context stands it, and the
  neighbouring names keep their usual gap on either side — the run makes the room (a wide name
  on the grace pushes the main note out, as in LilyPond). A bare `@chord` on a grace chord
  names its notes, and `@chord(x32010)` draws its diagram there. `lysc check` stops reporting
  it as not engraved (LYS4020). The twin writes the run into the part's `\chordmode` stream
  (`c4 \grace { d8 } e4`), and MusicXML its `<harmony>` before the grace `<note>`.
- `[engraving]` **A grace note takes figured bass** (`grace { d,8@figuredBass(6) }`): the figures
  stand under the grace column at its X, in the staff's figure row. The twin writes the group
  as `\grace { <6>8 }` in the `\figuremode` stream, with a warning that LilyPond keeps the
  figure before it sounding at the grace (the two stack there); MusicXML its `<figured-bass>`.
- `[engraving]` **A grace note takes a chord diagram** (`grace { d8@diagram(x32010) }`): drawn at
  full size where it stands off a full-size note, and the diagrams stand side by side as
  everywhere else — the run widens for the box, before and after it.

### `@todo` on a grace note

- **A `@todo` written on a grace note, chord or rest is a mark like any other**: the preview
  rings the grace's small head and sets the memo (below for `.down`), `lysc check` stops
  reporting it as not engraved (LYS4020), and an export is the page without it, as for every
  mark. `lysc svg|png|pdf --todo` draws it too.

### Site

- The scan page lists what the reader reads and does not yet, as the Marketplace README does,
  and has the places for its two videos; the home page's three ways in.

### `lysc wav` renders a score to sound

- **`lysc wav --soundfont <file.sf2> score.lys` writes `score.wav`**: the MIDI `lysc midi`
  writes, played through the SoundFont you name (16-bit stereo, 44.1 kHz, two seconds after the
  last note). No sound font comes with Lily#, so name one with `--soundfont` or once in
  `LILYSHARP_SOUNDFONT`. It must be a SoundFont 2 (`.sf2` — GeneralUser GS is one); a compressed
  `.sf3` and Windows' `gm.dls` are refused with that sentence. The synthesizer is MeltySynth
  (MIT, in THIRD-PARTY-NOTICES).

### Lower staves, second voices and tuplets: spanners, arpeggios and accidentals where they belong

- **A slur or tie takes the room LilyPond gives it.** Its outline for spacing is now built as
  LilyPond builds it (the curve cut into short pieces, each widened by the pen), so a lyric line
  under a slur, a text over its end and the gap between systems match LilyPond — a melisma's
  syllables under a slur stood 0.13 staff space too high, a text over a slur's end 0.02 too low.
  A script over a tie now stands up to 0.01 staff space higher than before.

- **A lower staff's `@rit`, trill line and ottava are bound by its own notes.** On a grand staff
  the left hand's `@rit`, `@startTrillSpan` and `@ottava(bassa)` started (and ended) at the right
  hand's note of the same number in the bar, and an 8vb's continuation "(8vb)" could stand over
  the wrong staff of the next system. A second voice's `@arpeggio` stood before the first voice's
  item of the same number; it now stands before its own chord.
- **A rolled chord inside a `tuplet` draws its arpeggio** (it drew none, silently).
- **A mark inside a tuplet reads its own note's moment**, not the tuplet's first: an `@!ottava`
  on a tuplet's second note ended the octavation before the first, which was drawn at its
  sounding pitch.
- **A trill line starting near the end of the first system draws its "tr" and its wave** there
  (the first system's edge was read without its indent, and the piece was dropped).
- **An accidental holds for every voice of its staff to the bar line**, as in LilyPond: the lower
  voice's `f'` after the upper voice's `fes'` prints its natural. A voice's own reminders are
  kept. And a head drawn on the line or space an ottava's other side used, in another octave and
  with another alteration, prints its accidental (LilyPond remembers by pitch and prints none).
  The OMR's report of 2026-10-20 found all of these.
- **A glissando across a line break is drawn as LilyPond draws it.** Its later piece stood
  against the first system — above it, at the page's left edge. Now each piece stands on its
  own system and every piece takes its share of one continuous slope, as if the systems stood
  in a row (they were horizontals at the start and at the target pitch). A later piece that
  spans no musical time — the target is the next system's first note — is not drawn.
- **An ottava bracket stands outside what its staff holds.** A lower staff's 8va was not counted
  when the staves were spaced, so it printed through the upper staff's lower voice; now the
  staves stand apart for it. An 8vb under the staff was never stacked against what is there
  already, and its label printed into a tuplet's number and its dashes over the tuplet's
  bracket; now it stands below both, and below the dynamics and hairpins. An ottava that stops
  inside a bar ends after its own staff's last covered note: on a grand staff the other
  staff's notes could stand in for it, and the hook was drawn past the next note — which a
  reader takes as still under the line. A free text below the staff (`@text`) stands below an
  8vb rather than over its dashes. An ottava over a note too short for its label slides the
  label left, as LilyPond does, so the hook stands after "8va" rather than on it. A grace note
  an ottava starts on is spaced as the note it is drawn as (`c'''4 grace { d'''16@ottava } e'''4`
  was spaced as though the grace still stood an octave up, with its ledger lines), so the
  bracket over it stands where LilyPond puts it, clear of the previous note's ledger line.
- **A grace note's accidental holds for the staff too:** the lower voice's `grace { b'16 }` after
  the upper voice's `bes'` prints its natural, as an ordinary note already did. So does a
  `condensedStaff`: the second part's `f'` after the first part's `fes'` prints its natural.
- **A beam rises clear of another voice's stem.** In `voice { b,8 g' g, a' } { b,8. a16 g4 }
  { d,2 }` the third voice's half note, set beside the first voice's head, ran its stem up into
  the first voice's beam and read as one more note of the group. The beam now clears that stem
  (and an unbeamed note's flag), as LilyPond's does: it rose for the other voice's notes but not
  for a stem without a beam of its own. The other voice's notes are also measured where they are
  drawn, after being set aside, not at their column.
- **A beam across a bar line keeps clear of what is under it**, as a beam inside a bar always
  did: `r8 c'8[ | d'8]` over another voice's note ran straight through its head (such a beam
  avoided nothing at all, not even its own voice's accidentals or a clef change). And **a beam
  clears another voice's sharp or flat**, not only its notes and stems.
- **A grace note can be tied.** `grace { g16~ } g4` ties the grace note into its main note,
  and `grace { d'16~ d'16 }` ties two grace notes, drawn at the grace notes' size and place as
  LilyPond draws them (LYS4020 said the `~` was dropped). **A grace note takes a staccato,
  staccatissimo, accent, marcato, tenuto or portato** — drawn small, as LilyPond draws it, where
  it was dropped before, and a fermata or an ornament (`@trill`, `@prall`, `@mordent`,
  `@turn`, …) above it, a dynamic (`grace { d16@f } e4`, full size) and a text
  (`@text("dolce")`), and **a fingering** (`grace { d16@finger(2) } e4`, small, centred on the
  grace note, over a beamed grace's stem), and **a hairpin can start on a grace note**
  (`grace { d16@cresc } e4 f4 g4@f` — the wedge opens at the grace note, or just after a
  dynamic written on it), and **a grace chord takes an arpeggio**
  (`grace { <d f a>16@arpeggio } e4`, or the bracket) — full size, with room made for it; it was
  drawn over the grace notes before, while a warning said it was dropped. **A glissando can start
  on a grace note** (`grace { d16@glissando } a4`), and **one written into a grace note ends at
  it**, as LilyPond draws it — `c4@glissando grace { g16 } a4` ran over the grace note to the a.
  **A text spanner can start or end on a grace note** (`grace { d16@rit } …`); an `@!rit` written
  on a grace note was dropped, which left its spanner unclosed (an error) and undrawn. **So can a
  pedal bracket** (`grace { d16@sustain } e4 f4 g4@!sustain`, `@sostenuto`, `@unaCorda` too): it
  starts or stops at the grace note, and the small grace head sets its height, as in LilyPond.
  Before, the grace's mark was dropped and no bracket was drawn at all. **A bowing mark on a grace
  note is drawn** too (`grace { d16@upBow }`, `@downBow`, `@flageolet`, `@stopped`, `@snapPizz`),
  small, over the grace note, and so is the organ's heel or toe (`grace { d16@heel }`,
  `@toe.down`). **The heel and the toe each keep one shape on either side of the note**, as in
  LilyPond: `@heel.down` and an `@toe` above drew the other shape. **A fall or doit on a grace
  note is drawn** (`grace { d16@fall } e4`, `@doit`): it leaves the small grace head (or its dot)
  and ends before the next note, a grace or the main one, at full size. A fall on a main note
  followed by grace notes now ends before the first grace, as in LilyPond; it ran on to the main
  note after them. **The thumb position (`@thumb`) is placed as LilyPond places it**: LilyPond's
  `\thumb` is a fingering, so it stands above the note whatever the stem (below with
  `@thumb.down`), half a staff space clear of the staff, the head or a beam; before, it went on
  the side opposite the stem, as a staccato does. On a grace note it is drawn too, small. With
  other marks on the same note it stacks as in LilyPond: over an accent, staccato or harmonic
  circle, under a bowing mark, trill or fermata (it used to stand through them).
  **A trill spanner can start or stop on a grace note**
  (`grace { d16@startTrillSpan } e4 f4 g4@stopTrillSpan`); a high grace's stem lifts the line,
  as in LilyPond. **So can an ottava** (`grace { d''16@ottava } e''4 f''4 g'4@!ottava`); an `@!ottava`
  written on a grace ends the bracket before it, as LilyPond's `\ottava #0` there does.
  **A phrasing slur can start, stop or close on grace notes** (`grace { d16@phrasingSlur } e4 f4
  g4@!phrasingSlur`); one inside a grace body keeps its two grace notes apart by its minimum length.
  **A courtesy accidental is drawn in parentheses on a grace note** (`grace { fis16@courtesy } g4`).
  A reduced courtesy accidental (a grace's, a cue's) assembles its parentheses from its own small
  font's shapes; the right one stood a little short before.
  **An editorial accidental is drawn on a grace note** (`grace { fis16@editorial } g4`), above it
  and at its usual size. An editorial accidental now stands as high as LilyPond puts it: clear of
  the staff by LilyPond's outside-staff padding, not tucked against it — a quarter of a staff
  space higher than before over a note inside the staff.
  **An editorial accidental on one note of a chord is drawn** (`<d f@editorial>4`), over the
  chord; it drew nothing before, and said nothing. Two of them in one chord stack, the lower
  note's nearer the staff.
  **A half-tie is drawn on a grace note** (`grace { d16@laissezVibrer } e4`,
  `grace { d16@repeatTie } e4`), off the small head, and the notes around it make room for it as
  they do for a full-size one.
  **A grace note can be a dead note or stand in parentheses** (`grace { d16@dead } e4`,
  `grace { d16@notehead(x) } e4`, `grace { d16@parenthesize } e4`): the cross and the parentheses
  come at the grace's size. **A grace head can take the other head styles too**
  (`grace { d16@notehead(diamond) } e4`, triangle, slash, xcircle), and the grace notes are spaced
  by that head's own width.
  **A grace note's stem can be turned** (`grace { d16@stemDown } e4`,
  `grace { d16@stemDown e16@stemDown } f4`, `@stemUp` in a lower voice): written on every grace note
  of the group, the whole group turns, beam and flags included, spaced as LilyPond spaces it.
  Written on only some of them, each of those stems turns and the beam takes stems on both sides
  (a knee), placed, stacked and spaced as LilyPond does it. A lower voice's grace note that
  opens a bar stands as far from the bar line as in LilyPond (it was a few thousandths of a staff
  space off: the bar line's correction read a full-size stem instead of the grace's). A slur over or inside such a knee
  clears the stems that reach through the beam, as in LilyPond — it sat up to a staff space and a
  half too close.
  **A grace beam over notes of different values draws its short beams** (`grace { d16 e8 f16 }`,
  `grace { d8. e16 }`): the extra beam of a sixteenth beside an eighth is a short stub, on the
  side LilyPond puts it; before, it was left out. A tuplet inside the grace notes
  (`grace { d16 tuplet 3/2 { e8 f16 } g16 }`) moves that stub as in LilyPond too.
  **The slur of an acciaccatura or appoggiatura of two or more notes starts on the first grace
  note** (`acciaccatura { e16 f } d4`), as in LilyPond; it started on the last.
  **A kneed beam of sixteenths or shorter is placed as LilyPond places it**: a stem that reaches
  through the beam's stack to its far line is scored at that line; without it a kneed pair of
  sixteenths stood almost a staff space off at one end.
  **A breathing sign or caesura on the last grace note is drawn** (`grace { d16@breath } e4`):
  it stands between the grace notes and the main note, which moves right to make room, as in
  LilyPond. **On an inner grace note it is drawn too** (`grace { d16@breath e16 } f4`): it stands
  between the two grace notes, which move apart to make room, and a breathing sign ends the grace
  beam there, so the grace notes after it take flags — as in LilyPond (a caesura does not). Before
  a grace rest it is drawn the same way (`grace { d16@breath r16 e16 } f4`), and in an
  `afterGrace` (`c2 afterGrace { d16@breath } e2`).
  **An `afterGrace` is spaced as LilyPond spaces it** (`c2 afterGrace { d16 } e2`): the main
  note keeps its whole value for spacing, the grace notes stand closer to the note after them,
  and that note is no longer pushed away — the bar was over two staff spaces too wide.
  **A spacer inside a grace run takes LilyPond's room** (`grace { d16 s16 e16 }`): the grace
  notes around it stood about 0.8 staff space too far apart, and a run that opens on a spacer
  stood a little too far from the note before it. A breathing sign before a grace spacer is
  drawn too.
  **A caesura no longer breaks an automatic beam** (`d16@caesura e16 f8`): one beam runs across
  it, as in LilyPond, where it split the beam and stood the caesura half a space too far off. A
  breathing sign still ends the beam, as LilyPond's does.
  A hairpin running over a
  grace note also stands where LilyPond puts it — it read the grace note's stem as a full-size
  down stem and sat a quarter space too low.
- **A hairpin sits where LilyPond puts it when a note under it is what holds it down.** Lily#
  measured the wedge's outline a hair short at both ends, so a crescendo stood a little high and
  a decrescendo a little low over a low note (a few thousandths of a space; now exact).
- **A trill line keeps the music around it at a distance.** A trill over the lower staff of
  a grand staff that runs on to the next line now opens the staves as one that ends on its
  own line does (it was drawn through the right hand's beams). And a trill or an ottava
  bracket over (or under) a line is counted when the lines are spaced: a trill could print into
  the low notes of the line above.
- **Past an ottava line, a note keeps its accidental where it is drawn.** In G major,
  `ges,,,16` under an 8vb and `ges,,,8` after it drew the second G-flat on another line with
  no flat, where nothing had flattened that line: it read as G. It now prints its flat.
  (LilyPond remembers the pitch and prints none; Lily# goes by what the reader sees, as it
  already did for a note on the same line.)

### A chord is read as its first note

- **In relative mode a chord's anchor is where its first member sounds** — the letter nearest
  the note before, then its own `'`/`,` — exactly as a single note is read; the other members
  stack at or above it and the note after the chord is relative to it. So `<c' e g>` is C5 E5
  G5 and the next bare `c` is C5, the same as `<c e g>'`; `g2 <c,, f>` is C1 F1 under G2 (it
  was C1 **F3**: the anchor was the first member's *bare* letter, its mark local to it, and
  lowering the root could raise the rest — the owner's report). A later member's mark still
  moves that note only, from its stacked spot: `<c g,>` = C4 G3, and `<c' e' g'>` is now the
  spread C5 E6 G6 (the close chord an octave up is `<c' e g>`). A pasted `<c, e g> <c, e g>`
  falls an octave, as `c, c,` does. Arpeggios (`<< >>`) read their root the same way; the page,
  MIDI, MusicXML, the LilyPond twin, the octave converter and the MusicXML importer agree.
  (Owner's decision 2026-10-18: one rule for notes and chords, no exception to learn.)

### The bar line between percent marks may be left out

- **`c4 d e f | % % % |` reads as `c4 d e f | % | % | % |`** — between two percent marks in a
  row the bar line may be left out; the written spelling is the canonical one (the page draws
  the bar line, `lysc percent` and the quick fix write it), the short one is for the hand. Only
  between two marks with nothing but space between them, after a bar line: `% break %` and
  `c4 % %` say to write the bar lines, as before (LYS1048). In the editor a space typed after a
  mark writes the `| ` for you, as it does after the note that fills a bar, so `%␣%␣%␣` leaves
  the written spelling.

### A one-line staff draws no clef change

- **A `clef` written in the music of an `as lines 1` staff draws nothing and takes no room** —
  the staff engraves no clef at the line start (LilyPond's RhythmicStaff has no Clef_engraver),
  and now none mid-piece either; it still moves the clef the notes after it are placed by. It
  drew the small change clef, with its 8, and paid the clef's column. A five-line staff beside
  it keeps its own change. (Found by session 910's one-to-five-line sweep.)

### Editor

- **The preview plays through a MIDI output port when `lilysharp.playback.output` names one** —
  Windows' GS Wavetable Synth, or a loopMIDI / IAC bus into a DAW or a VST host — the language
  server sending the same note events the `.mid` export holds, each part on its channel with its
  program, the auditions too (`lilysharp/midiOut/*`; *Lily#: Choose MIDI Output…* lists the
  ports; `docs/playback-design.md` §6). Reached through each system's own MIDI API, with no new
  dependency; tried so far on Windows.
- **A `@todo` memo on the lower voice goes below the staff by itself** (the stems-down voice of
  `voice { } { }`, or the second part of a `combinedStaff`), where that voice is read; `.up`
  keeps it above. `lysc svg|png|pdf --todo` draws it there too.
- **The octavation digit of `bass_8` / `treble_8` / `treble^8` clears the drawn lines of a
  reduced staff**, not the five-line frame: on `as lines 2` the `8` stood a space too low
  (the line count never reached the digit's drawer).
- **Converting to relative octaves keeps the file's `octave` line.** *Convert Octaves to
  Relative* and `lysc octave --relative` now rewrite the file's first `octave` directive to
  `octave relative` instead of removing it (relative being the default); a file whose only
  directives stood inside music gets the line at the top, after the header, and a file that
  never wrote one is left as it is. The switches inside music still go, as they did. Found
  through the editor's step keys, where Down on `octave absolute` made the line vanish.

## 0.13.0

### `shift +1` moves the whole piece a semitone

- **A top-level `shift N` moves the whole piece N semitones up (or down, `shift -2`)** — the
  karaoke move, or a band chart "half a step up": every part, its own `transpose` and a
  transposing instrument's shift included, the key signatures and the chord rows, on the page,
  in the MIDI, in the MusicXML and in the LilyPond export; drum notes stay. The number is spelled
  as a key, not a count: the file's first `key` moved that far, kept within five flats to six
  sharps — C major `shift +1` is D♭ major (c→des), `shift -1` B major, G major `shift -1` F♯
  major — and notes, signatures and chord names all follow that one spelling. A chord shape
  written for the old key is the old chord's, so under a shift a row's diagrams draw each
  chord's usual shape on its new root instead (a capo stays your own `chordDiagrams … capo N`).
  `@chord` annotations on notes are not moved. −11 to +11; 12 or more is refused (an octave is
  the part's `octave N`). In the editor, `Ctrl+Shift+Up` / `Down` on the `shift` line step it a
  semitone and the status bar names the key it lands in. The top-level `transpose <pitch>`
  stays what it was: the default of the parts that write none.

### A rest run is its length in whole bars of the meter

- **`R4*5` in 5/4 is one bar's rest, and `R4*40` eight bars of it** — a run `R<dur>*N` is
  dur × N of silence in whole bars of the meter, as LilyPond reads it (`R1*3` in 3/4 is four
  bars). It was N bars of dur: `R4*5` drew five quarter rests under LYS2001, and `R4*40` left
  32 empty bars after it. A run that is not whole bars (`R4*3` in 5/4) is still N rests of
  its value, and the bar check says so. (Found by the OMR, 2026-10-16.)
- **LilyPond's fraction on a run, `R1*5/4`, is named for what it is** — Lily# reads it as the
  run `R1*5` and the slash note `/4`, and drew the two without a word until the slash overflowed
  its bar. A slash glued to a run's count is now an error (LYS2018) that says the spelling Lily#
  has for the same silence, `write 'R4*5'`, and the editor offers to write it. The fraction is not
  added to the grammar: one spelling per instruction, and `/` is the slash note's.
- **A hairpin on a lower staff opens at its own note** — on a grand staff, a left hand's
  crescendo under a resting right hand opened at the right hand's column of the same index,
  or at the bar's start when the right hand had fewer items. (Found by the OMR, 2026-10-14.)
- **The count over a multi-measure rest is in the page's silhouette** — a "4" over the
  first system no longer touches the title, and a staff above a run keeps clear of its number.
  (Found by the OMR, 2026-10-16.)
- **A pedal bracket stands clear of a hairpin opening on its release note** — the bracket's
  outline is half a pen wider than its line at each end, as LilyPond's is, so the hook under a
  wedge's tip is pushed down by the outside-staff padding instead of touching it. (Found by the
  OMR, 2026-10-14.)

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

### A tie on a note in a space above or below the staff is no longer short

- **A tie on a single note in a space outside the staff (d‴ over the treble, E2 under the
  bass) arches over the heads like a tie on a ledger note**, instead of sitting short beside
  them. LilyPond keeps it beside the heads to clear a line that is not drawn there. Chords keep
  LilyPond's ties.

### A `%` bar on a full line keeps its width

- **A one-bar `%` no longer shrinks when its line is squeezed.** It keeps LilyPond's
  minimum — an empty bar's plus a bar's duration space — so a `%` closing a full line of
  whole notes is as wide as LilyPond draws it.

### A tie between slash heads no longer runs into the slash

- **A tie between slash notes (`/4~ /4`) starts and ends clear of the slanted heads** — on a
  one-line rhythm staff it used to start inside the first slash. LilyPond draws the same
  overlap; Lily# now reads the slash's own outline.

### Multi-bar percent repeats draw the standard sign

- **`%3` and longer draw one sign at the middle of the repeated bars** — on the middle bar line
  for an even count, in the middle bar for an odd one — with one slash a bar up to four
  (`%8` keeps four), and **every repeat of 2 bars or more prints its count above the sign**.
  This is the 1-, 2- and 4-bar repeat sign of SMuFL fonts, MuseScore and Dorico; LilyPond's
  single slash in the first bar is no longer drawn. The repeated bars never break across a
  line.

### Secondary dominants in Roman numerals: `V7/V`, and the bass as a digit

- **A degree entry reads `/` + a numeral as a secondary function** — `V7/V` is D7 in C,
  `IIm7/IV` Gm7, `VIIdim7/V` F♯dim7, `V7/bVII` F7 — and **`/` + a digit as the bass**, the
  key's scale degree (`I/3` = C/E, `V7/7` = G7/B, `IV/b7` = F/B♭; `V7/V/#4` = D7/F♯).
  `as roman` prints a secondary as written and a slash bass as its digit. ⚠️ Until now `/` +
  a numeral was the bass (`V7/VII` was G7/B; it now means F♯7). No book in the repository or
  the owner's corpus wrote one.

### Roman numerals follow the key back after a modulated section

- **`chords … as roman` reads a section in the file's key again after a section that wrote
  its own `key`.** The boundary always put the staff back in the home key, but the degrees
  stayed in the other one (a section in C after one in F printed C as V).

### A lyric extender that ends before a line break stays on its line

- **A melisma that ends before a line break no longer draws its extender line to the end of
  the line, nor a short stub on the next line before the next syllable.** It ends at the last
  held note, as LilyPond draws it (`la _ _ _ | lu` over `c4 d e f | break g1`). A melisma held
  across the break (a tie onto the next line) draws its two pieces as LilyPond does: the first
  runs to the end bar line, the second starts under the first held note of the next line and
  ends just past the last one, no longer running on to the next syllable.

### A clef change in mid-line writes the key's sharps and flats out

- **After a clef change in the middle of a line, a note its key alters carries the key's
  sharp or flat**, once a bar and note name, until the line ends: the key signature at the
  line's start stands on the old clef's lines, so the F♯ of D major in a tenor-clef passage was
  left for the player to find on the wrong line. Nothing changes where the clef opens a line
  (the key signature is drawn in it there), in the line's own clef, or for a note the key
  leaves alone; a bar line still resets the accidentals. LilyPond adds nothing here. None of
  the 334 books in the owner's corpus or the repository's books changes.

### The percent repeat is written where it is drawn

- **A percent repeat is the bars once, then one mark a repetition after them:**
  `c4 d e f | % | % | % |` is the bar four times, `a2 b | c'2 d' | %2 | %2 |` the two bars
  three times. `%N` repeats the N bars written just before it, stands alone between bar lines
  (a `break` may stand beside it), and is drawn where it is written — the `%` sign, the double
  `%` over a `%2`'s bar line, the multi-bar sign for `%3` and up (below). A mark that repeats nothing is
  **LYS1048**, bars a mark repeats that are not whole bars **LYS1049**.
- **`repeat percent N { … }` and `repeat unfold N { … }` are gone (LYS1047).** The editor's
  quick fix rewrites the item, and the new **`lysc percent <book>`** rewrites a whole book;
  an unfold, or a percent repeat of less than whole bars (LilyPond's beat repeat), is
  written out. Measured on 334 books: 472 repeats became marks and 5 were written out, and
  every one plays byte-identically and draws identically except those 5. `repeat tremolo`
  stays.
- The bars of a percent repeat are written bars now, so they are checked like any other —
  the last place where bars closed by themselves where the beats filled, inside a repeat,
  is gone.

### Playback keeps the parts together after a miscounted bar

- **A bar of the wrong length no longer pushes the rest of a part out of step.** At each bar
  line the playback (preview and `lysc midi`) starts the next bar where the bar grid says it
  starts, as the page does: a short bar is filled with silence, a bar with too much in it is cut
  at the bar line (a note sounding across it is shortened; one starting after it is not played).
  A section's first bar is evened out only when its parts disagree about it — a pickup every
  part writes, or half a bar the next section completes, plays as before.
- **The bar lines are the bars.** A written bar with too much in it stays one bar on the page:
  the music that starts after its end is not drawn (nor played), so the bars after it stay
  under the other parts' bars — `g4 g c,8 f1 c1 | e1` used to make `c1` a bar of its own and
  push `e1` out of the score. LYS2002 now says so. The bars no longer close by themselves where
  the beats run out, with one exception: a span within a quarter of a bar of two or more whole
  bars with no `|` inside (15/8 in 4/4, or music written without bar lines at all) is a bar
  line left out — it is drawn and played in bars of the meter with every note kept, and is an
  **error, LYS2017**, until the `|` is written — as is a `time` written after music in a bar.
  A phrase's music — a phrase inside a phrase too — is held to the bar it plays in like any
  other. An `R1*N` still closes its bars where the beats fill.
- **A bar line inside a `cue { }` closes its bar for the bar checks too**, as it always did on
  the page: `cue { f'1( | gis'1) } |` was checked as one bar of 2/1.
- **The hands of a grand staff share their dynamics in playback.** A dynamic written in either
  staff of a `grandStaff` sounds in both from its moment on, as a piano score's one dynamic
  between the staves means; a hand's own dynamic at the same moment wins, and an accent stays
  above the shared level. The closing `@pp` chord of `samples/nocturne.lys` sounded under a left
  hand that wrote no dynamic and played at the default level. A `staffGroup` or `choirStaff`
  keeps one level per part.
- **The empty chord `<>` takes no time in playback**, as on the page: `c4 <>@sfz d` sounded the
  `d` a beat late.

### A clef change on a condensed staff moves every part

- **A `clef` written by one part of a `condensedStaff` changes the staff for all of them**, and
  now the other parts' notes follow it too: they used to stay where the old clef put them (the
  viola's E5 one ledger line above a staff that had turned to the bass clef).

### A quick fix for LilyPond's script shorthands

- **`c4-.` → `c4@staccato`** in one step: the error on a LilyPond shorthand (`-.` `->` `--` `-^`
  `-_` `-!`) now offers to write the annotation it names, glued to the note.

### Join a part's rests: `layout { compressRests true }`

- **`compressRests true`** engraves whole-bar rests written one after another (`R1 | R1 | R1`,
  typically one per section a part sits out) as one rest with its count, as `R1*3` would be. A
  run stops at a section label, a mark or tempo, a volta, a special bar line, a written break, a
  key/time/clef change, or a dynamic or fermata on the later rest. LilyPond's `\compressMMRests`
  never joins rests written apart, so the twin joins them with its own music function and draws
  the same page.

### A clef for a condensed or combined staff

- **`condensedStaff bass { vla vc }`** (and `combinedStaff bass { … }`) draws the shared staff in
  the clef written before the brace, as `staff bass x` does for one part; without one the staff
  keeps its first part's clef. The twin writes the same `\clef`. A part named like a clef still
  works inside the braces (`condensedStaff { bass vc }`).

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
  dynamic. The level stands where the plain one would, under its note, and the word hangs to its
  left. LilyPond has no subito: the twin's `make-dynamic-script` centres the whole text on the
  note, so its p stands further right. A side goes after it: `@ff.subito.up`.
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
  piano, drums (patterns picked from the completion list), a band, and a jazz chart (slashes on a one-line staff under chord symbols, in Petaluma). Lessons are kept per language and follow the editor's display language
  where a translation exists (English for now). The New Score file points to them.

### Language

- **Drum charts: `drums { hats  back  kick }`.** A kit part can be written as the patterns a
  drummer thinks in — each line a phrase or a `{ … }` block, all played together — and the page
  draws them as drum music is read: the hands' hits merged into chords on stems up, the feet's
  (`bd`, `bda`, `hhp`) on stems down; `up` or `down` before a line moves the whole line. A line
  keeps its own rhythm, so a triplet fill is a line with a `tuplet`. Hits no drummer can play
  at once (three for the hands or the feet, the closed and the open hi-hat together) warn
  (LYS4030); notes written straight into the chart are an error (LYS0040). The editor offers
  `drums` in a drum part and colors its words. MIDI plays every line; the LilyPond and
  MusicXML exports write a voice a line.

- **A head in parentheses: `@parenthesize`.** LilyPond's `\parenthesize` — a drummer's ghost note
  (`sn16@parenthesize`), or any note: the parentheses enclose the head with its accidental and
  dots, at half size, and take no room, exactly where LilyPond 2.26 puts them. On a chord
  (`<c e g>2@parenthesize`) one pair encloses the chord; on a member (`<c e@parenthesize g>`)
  that head alone. Exported as `\parenthesize` and as MusicXML's `parentheses="yes"`.

- **Stock drum patterns in the completion list.** In a drum part, after the file's own phrases,
  the list offers fourteen one-bar patterns — hi-hats in eighths, sixteenths and quarters, open
  off-beats, a ride shuffle, backbeat, half time, ghost notes, a flam, four on the floor, two
  kicks and two fills — each showing its drum grid. Accepting one writes its name and adds its `phrase`
  declaration above the first part, so the notes stay in the file to be changed.
- **One staff can print in its player's key.** `staff tp as pitch transposed` prints that staff's
  transposing part for its player (`as pitch concert`: as it sounds), over the score's own
  `pitch` — a sounding full score with the trumpet in its key. It chains with `lines` and
  `removeEmpty` after the one `as`; an `ossia` refuses it, since it prints as its staff.

- **A chord symbol takes `@todo`.** In a `chords` row the mark is glued after the symbol (and
  after its shape group): `Am7@todo("Am7 or C?")`, `F(133211)@todo(o12 "barre?")`, and `r@todo`
  on a no-chord slot. A chord chart has no notes, so a doubt about a chord had nowhere to go.
  It is reported like a note's mark (LYS4026, Resolve this TODO), completed after `G@`, and the
  preview rings the symbol and sets the memo, with room reserved for it. It is the only mark a
  chords row takes; any other is LYS1028.

### Breaking changes

- **A lone staff no longer prints its `instrument` preset's word.** A one-staff score whose part
  names a preset used to print the word ("cello"); it now prints no label, and a score of two or
  more instruments prints the preset's real name ("Alto Saxophone", "Clarinet in A") — see
  Engraving. Write `part X "Name"` (or `staff X "Name"`) to keep a label. No diagnostic.
- **A score without `pitch` prints the parts as they are written.** `pitch` now means the same
  thing at every level — which pitch the notes are in, what sounds (`concert`) or what a
  transposing instrument's player reads (`written`) — and a score that writes none inherits it.
  Under a top-level `pitch concert` the plain `score { … }` used to print each transposing part
  for its player; it is now a sounding score, and a player's part says so:
  `score trumpet pitch transposed { staff tp }`. A file without `pitch` prints as before, and
  playback does not change.
- **A page's `pitch` says `transposed`, not `written`.** One keyword, and the word says which
  question it answers: where notes are typed (the top level, a part header) `pitch written` or
  `concert`; where a page prints (a score header, a staff's `as pitch`) `pitch transposed` or
  `concert`. `written` on a score or a staff, and `transposed` where notes are typed, are
  refused with the fix.

- **A block's name is optional, and the unnamed block is the file's default.** `form { … }` is
  the file's default form (a second unnamed one is LYS1016), `score { … }` its default score,
  `part { … }` its one part (only in a file with no other part, LYS1007), `chords { … }` and
  `lyrics { … }` its unnamed chord and lyrics tracks — a `lyrics` block may stand inside a
  section again, and one with no `sings` sings the file's one part. A score names them bare:
  `staff`, `tab`, `chords`, `lyrics`. `form main { … }` and `score main { … }` read as two names
  that were one (the score's word named the form); `main` is no one's name now, and the
  nameless-chords error LYS0032 retires. Every tracked book was rewritten; a file on the old
  spelling changes `form main {` to `form {` and `score main` to `score`.
- **A score has one name, a bare word, and picks its form inside.** `score tab { … }` is the
  score named `tab`, written to `<input>-tab.svg`; the unnamed score writes `<input>.svg`.
  `score "tab"` and `score tab "both"` are LYS0038, with the word to write (the editor's quick
  fix writes it). Inside a score, `form NAME` plays a top-level form and `form { … }` its own;
  an unknown form, a section written where a form belongs, a second form item and a named form
  inside the score are LYS1018, and a named score that picks nothing while a form of its name
  exists is warned — that was the old spelling. A bare `fonts { … }`, `paper { … }` or
  `layout { … }` inside a score lays its entries over the file's defaults. With nothing picked
  (`lysc` without `--score`, the preview's first picture) the unnamed score is drawn, else the
  first; the picker shows the unnamed one as `(Default)`. Two unnamed scores are LYS6001.
- **A book with sections and no `score` block is an error** (LYS6014). It used to draw its first
  part alone and drop the rest in silence. The message names a score to write — every chord
  track as a row, a staff per part in declaration order, every lyrics track — and the editor's
  quick fix appends it. A file with no sections (a library of phrases included with `using`)
  is not reported.
- **`staff bass click` beside a part named `bass` is that part's staff, with `click` played to
  MIDI only** — as `tab bass click` has read since 0.11.0. It used to draw part `click` on a
  bass clef and not draw part `bass` at all, with no diagnostic. LYS1046 (a warning) names the
  plain spellings when the word is both a part and a clef: `click staff bass`, or `clef bass`
  in part click's header. A file with no part of that name reads as before.
- **A section's label is declared once, at the top level.** `section A2 "A'" { }` says the text
  every form reference prints (`form { A2 }` prints A'), so several forms no longer repeat it;
  a reference's own label still wins and a `~` reference still hides it. Two top-level
  declarations labelling one section differently are LYS1045 (the first wins). Inside a part,
  a lyrics track or a chords track the label is LYS0039 — every part plays the same section.

### Music fonts (SMuFL)

- **`fonts { music "…" }` names the music font.** Bravura, Petaluma and Leland (all SIL OFL) are
  bundled beside Emmentaler, LilyPond's own and still the default. Several names are a
  per-glyph fallback chain (`music "Petaluma" "Bravura"`): a glyph the first font lacks is drawn
  from the next, else from Emmentaler, and the fallback is said once per glyph. A name found
  nowhere warns (LYS8019) with every place looked and stays in the chain. `lysc … --set
  music=NAME` lays one name over the file's. A font that is not bundled is found in the
  machine's own folders — the editor's `lilysharp.fontPaths` setting and the
  `LILYSHARP_FONT_PATH` environment variable, which `lysc` reads too — and in the standard
  SMuFL locations; a score names its font only, never a path, so a book moves between machines.
  The LilyPond twin warns that LilyPond reads no SMuFL font; its page is unchanged.
- **A SMuFL font is engraved out of its own metadata**: glyph boxes, advances and stem anchors;
  its `engravingDefaults` for the line thicknesses the score did not write (a written
  `lineThickness` still wins); its own GPOS kerning for dynamic letters and time-signature
  digits; its one brace scaled to the span; its quarter-tone accidentals; its chord-symbol
  glyphs (♭ ♯ ° ø + △ in the font's own hand). Where a SMuFL font's conventions differ from
  Emmentaler's the page follows the font: scripts centred by their boxes, wiggles repeated by
  their `repeatOffset`, the arpeggio stood up, fingering and figured-bass digits at their
  reading size, a numbered meter's rows centred by the digits' own boxes — and stacked outward
  from the middle line when the digits are taller than two staff spaces, as Petaluma's are —
  the multi-measure rest's count placed by its ink, "To ⊕" centred by the sign's box, "Ped."
  with one period, a ledger line stopping short of the accidental's own box, a down flag's stem
  lengthened so the longer SMuFL flag keeps LilyPond's clearance from the head, and the
  dynamics (`p m f r s z n`) as the font's own glyphs. This SMuFL work moves no Emmentaler page
  (every svg of the 998-book corpus compared).
- **Under Petaluma, the text is Petaluma Script.** Petaluma is a handwritten jazz font, and its
  companion face (bundled, OFL) now sets the title, subtitle, composer and poet, chord symbols,
  rehearsal marks and section labels, tempo and navigation words, `@text` and the text
  spanners, dynamic and pedal words, instrument names and part-combine labels — unless the
  score names their face. The lyrics keep the engraving face. The PDF embeds it, an embedding
  SVG carries its WOFF2, the preview declares it.
- **`boxes.json` names a glyph alike in every music font** — its SMuFL name, with the code point
  drawn, the music font at the top, and the font a fallback glyph came from. The installed-font
  warning (LYS8003) and the PDF's embedding do not see the `music` entry: it names no text face.

### Engraving

- **Quarter-tone accidentals are LilyPond's glyphs, and take their room.** The three-quarter
  sharp was drawn as a makam sharp and the quarter-tone flats as slashed flats; LilyPond draws
  `sharp.slashslash.stemstemstem` and the mirrored flats, and so does Lily# now. All four signs
  also had no box, so the accidental column reserved nothing and the sign was drawn over its
  note head (in a chord, over its neighbour's); they now stagger in a chord as LilyPond 2.26's do.
- **A line-start label clears the clef the staff actually draws.** Over a percussion, soprano,
  mezzo-soprano or `bass_8` staff, a rehearsal or section label at the start of a line stacked
  over an imagined treble clef and stood well over a space too high (2.21 over a percussion
  staff where LilyPond puts it 0.85). It now reads the drawn clef, as LilyPond does.
- **An `instrument` preset prints a real name, and only beside another instrument.** The label
  used to be the preset word itself — "alto-sax", "piano-right", a lower-case "cello" — on
  every staff, a score of one staff included. A preset now prints its name ("Alto Saxophone",
  "Cello"; a bare name is its family's common member, "Clarinet", and the others name their
  key, "Clarinet in A") under the rule a part name already followed: only when the score has
  two or more instruments. A grand staff is one instrument and prints a name its staves share
  once, across the brace (the piano's two hands: "Piano"); each staff of a staffGroup or
  choirStaff is its own. A label you write (`instrument bass "Bass"`, `part bs "Bass"`) prints
  as before, and MusicXML still names a solo part after its preset (`print-object="no"`).

- **A staff of fewer than five lines (`as lines N`) is engraved on its own lines.** The
  five-line staff had been written into nearly every reader: the ledger lines (a one-line
  staff's d' carried one ledger where LilyPond draws three), the bar lines (twice LilyPond's
  height on one line), the vertical spacing (the five-line band stood in for the staff's ink,
  so a one-line staff stood 11.1 under a treble staff where LilyPond puts it 9.6), ties, slurs,
  tuplet brackets, beam quanting, dynamics, trills, ottava brackets, a fermata or a text on a
  multi-measure rest, figured bass, part-combine labels, rehearsal and metronome marks, and
  the outside-staff stacking. Each now reads the lines its staff draws, measured against
  LilyPond 2.26.0 on one-, two- and three-line staves; a five-line staff, a tab and a text row
  are unchanged. A one-line staff seeds no clef (it prints none), a system of such staves
  spaces its meter from the left edge, and a boxed label at a clefless line start is centred on
  the staff's edge, as LilyPond's fallback to the invisible staff bar puts it. The twin writes
  `line-positions` for a two- or four-line staff so LilyPond draws the lines where Lily# does.
- **Two staves' bands may overlap where their ink does not.** The gap between two elements was
  floored at zero between their frames — on a reduced staff the five-line band — where LilyPond
  aligns on skylines alone. A chords row over a one-line staff now stands where LilyPond's does,
  and a note head is seeded into the skylines as the glyph the page draws (a rhythm slash
  reaches ±1.05, not a round head's ±0.545; a chords row over slashes stood half a space low).
- **A staff's own `@chord` symbols are a line of the staff pair's run, as the twin's
  `ChordNames` is.** The page kept a band of its own shape for them: a lower staff under a
  figured-bass staff with attached chords stood 6.02 below the upper (LilyPond 5.57, now 5.52).
  A book with the symbols on a chords track and the same book with them attached are one
  picture now.
- **A staff-attached chord symbol is rodded across bare columns to the next symbol and to the
  bar edge.** `Csus2 Csus4 | Cmaj7` over four quarters had its second symbol shoved off its note
  and over the bar line; the springs between share the room and the notes stay evenly spaced.
- **The page breaker prices a line as LilyPond's does**: a staff pair's floor without its ties
  and tuplet brackets (a low tie between two staves made the line taller to the breaker than to
  LilyPond; two corpus books now split as their twins do), a flag by its glyph's box, a volta
  bracket not at all. A lyrics or chord-name row empty on a system is removed from it, as
  LilyPond's `remove-empty` does, so the line is priced as its staves alone — a tab with a
  lyrics row whose words start on line 11 went from 5/5/10/10/10 systems a page to 10/10/10/10.
- **`time 4/4 break` breaks at the bar line.** A `break` written after the signature a bar opens
  with was read as mid-bar and deferred to the end of that bar, so the page broke a bar late.
- **A condensed staff packs its parts' accidentals into one column**, as a staff of two voices
  does; the pinned part's flat was drawn inside the other part's note head.
- **A section label the face cannot spell is framed around the ideographic em box.**
  `form { Introduction "ほえほえ" }` drew its box as a sliver through the kana, which come from
  a fallback face the layout never measured.

### Diagnostics

- **A chord shape no score can draw warns** (LYS1038). `G(xx543)` is a five-string shape; in a
  file whose scores draw guitar diagrams it drew nothing and said nothing, because a file may
  carry shapes for several instruments and each score takes its own. It now says which strings
  the scores draw ("a 5-string shape, but the scores here draw this chord's diagram on guitar
  (6 strings)"), in a row and in an `@chord`, and the same for a shape named for a tuning no
  score draws. A file with a score for each instrument, or one under
  `chordDiagrams none`, says nothing.

- **A tie on the last note of a `repeat percent` body warns** (LYS4007): the repetition is the
  sign alone, so the tie reaches no note. LilyPond says "unterminated tie"; Lily# said nothing.
  The message names `@laissezVibrer` for a note meant to ring.

### Command line

- **`lysc svg|png|pdf --todo` draws the `@todo` marks** as the editor's preview shows them: the
  red rings and the memos, on the room the preview opens for the memos. Without it an export is
  as it was. The site's lesson pictures use it, so each task is ringed where the lesson says.

### MIDI, MusicXML and the LilyPond twin

- **The twin compresses `R1*N` as the page does.** It never wrote `\compressMMRests`, so
  LilyPond expanded every multi-measure rest into N bars of whole rests with no count. Each `R`
  now carries `\once \set Score.skipBars = ##t`, the very mapping `\compressMMRests` makes —
  on the rest itself, because the Score-wide property also swallowed the bar lines inside a
  percent repeat's repetitions. Over the user's corpus the twin's and the page's system
  signatures went from 429 to 463 of 491 scores matching.
- **A part named `r`, `s`, `q` or `R` gets another variable name in the twin** — they are
  note-mode words, and LilyPond refused the file ("unexpected RESTNAME").
- **A script clears a slash head, and the top line of a two- or four-line staff.** `/4@accent`
  stood inside the slash (read as a plain head, half its height), and on two or four lines the
  accent sat on the top line (the staff was read as LilyPond's, not as drawn).
- **On a two-line staff the repeat dots stand in the space between the lines**, not on them: they
  were found on LilyPond's two lines a space apart and drawn on Lily#'s, two spaces apart.
- **A slash note carries no ledger line.** On a two-line staff a ledger was drawn through each
  slash's centre — the pair's gap, where a pitched head does carry one.
- **A glyph a music font lacks is drawn in the SVG and the preview, not only in the PNG and PDF.**
  Under Leland the slash heads (and figured-bass digits) are Emmentaler's, but the page's
  `.music` rule overrode their face and the browser drew nothing; the face now goes in a style.
  So does a grace note's or a cue's smaller Emmentaler design, which the browser had been
  drawing from the full-size one.
- **A slash note's `@todo` is ringed in the preview.** `/4@todo("…")` was counted by the
  diagnostics and dropped from the page without a word.
- **A slash note's middle-line pitch follows every clef in the twin.** A percussion, soprano,
  mezzo-soprano, baritone or `bass_8` staff's slashes went out as treble's b', six positions
  above the line with ledgers.

### Fixes

- **A memo's underline sits alike under Latin and Japanese words.** It hung a third of a space too
  low under Japanese (measured from the fallback face's whole descent) and too close under Latin
  words without descenders. It now sits a fixed distance under the glyphs' own ink — a
  descender takes it down — and Japanese is taken to stand on the baseline.

- **A `@todo` memo stands in its own staff's margin.** In the preview a memo on a lower staff
  went up over the whole system; it now stands over its own staff (under it for `.down`),
  between it and its neighbour, and the gap between the two staves opens for it when it has to.
  A memo wider than a bar in a grand staff (or any group whose bar lines run through the gap)
  still climbed over the whole system: the bar lines through the gap, and the line joining the
  staves at the system's start, counted as ink it had to clear. The memo now stands in the gap
  across them (`lysc svg|png|pdf --todo` too — Lesson 9's memo on the Learn pages).

- **A `@todo` on a tab note rings its fret number.** The ring was the size of a notehead and
  stood where the notation staff's head would be, so a fret number (two digits above all) stuck
  out of it. It now goes round the digits as drawn — a chord's on all its strings.

- **A `@todo` in a drum chart line is drawn.** `r@todo("…")` (or one on a hit) inside a `drums { }`
  line drew no ring: the chart rebuilds its rests when it merges the lines, and the merged
  notes did not carry the mark either. Both do now, and a rest's other marks ride along.

- **Regroup keeps the comments.** Converting between by-part and by-section dropped every comment
  after the last block (a lesson's TRY and NEXT lines), every comment on a part or between the
  blocks, and those around a part's music in a section. They survive now: one around a cell moves
  inside it with its music, one on a part or a section stands above that block. A line comment
  after a part's setting no longer swallows the next setting when they are joined.

- **A drum chord draws once.** `<bd hh>4` drew the chord and then each of its drums again as a
  note of its own, so the bar overflowed into the next. It is one chord now.

- **A drum chord is written to MusicXML.** `<bd hh>4` (and `<bd hh>8 8`) wrote nothing and took no
  time, leaving the bar short; a chord mixing pitches and drums lost its drums. Each drum is an
  unpitched note now, with its head and marks.

- **A drum in a chord takes its own marks.** `<hh sn@parenthesize>` and `<hh sn@accent>` were a
  syntax error ("Expected 'CloseAngle'"); the snare's parentheses or accent are its own now, on the
  page, in the LilyPond twin (`<hh \parenthesize sn>`) and in MusicXML.

- **A flam is drawn and played.** `acciaccatura { sn16 } sn4` drew no grace note (LYS4020 called
  the body empty), played a single stroke and wrote no grace to MusicXML: a grace body did not
  take drum notes. It now does, in a plain drum line and in a `drums { }` chart alike.

- **A drum note's own script is drawn.** `sn4@accent` in a drum part drew no accent (nor any
  other script written on the drum note): only the automatic `+`/`○` of `hhc`/`hho` came
  through. The LilyPond export wrote them; the page now draws them too.

- **Drum notes inside `tuplet { }` are drawn.** `tuplet 3/2 { sn8 sn sn }` in a drum part drew nothing
  and took no time on the page, with no warning (the MIDI played it); a triplet fill now prints with
  its bracket, and an open or closed hi-hat in it keeps its mark.

- **A bare duration repeating a drum keeps its mark.** In `hho8 8` the second note played the open
  hi-hat but printed without its "○"; it now wears it (and a repeated `hhc` its "+"), in a tuplet too.

- **`@mp|` (any dynamic level) offers `.up` / `.down` on Ctrl+Space**, as `@staccato|` did:
  the placement completion knew the articulations only. A hairpin (`@cresc`) still offers none,
  since it is always below the staff.
- **A `@todo`'s warning underlines what it says, not the whole mark.** `@todo("check this")`
  underlines `check this` (a key when there is no memo, the word `todo` when there is
  neither): a note to yourself is not a mistake. "Resolve this TODO" (Ctrl+.) still answers
  anywhere on the mark and deletes all of it.
- **A `@todo` memo in a score with a numeric meter (3/4, 6/8, …) no longer stops the
  preview.** Placing the memo measured every glyph on the page by its design box, which the
  time-signature digits do not have; the picture failed to render at all (4/4, drawn as the
  C glyph, was not affected).
- **PDF: two documents with different `fonts { }` for one face no longer share the first one's
  answer.** PdfSharpCore caches what a family name resolved to for the life of the process, so
  in a host that renders book after book (the language server, `lysc pdf --batch`)
  `title "Georgia" embedded` followed by `title "Georgia"` embedded Georgia on the second page
  too, and `title "Verdana"` followed by `title "Verdana" embedded` lost the embedding. A page
  now asks the resolver for the answer it wants, not the name. Every PDF of the corpus
  (1387) is byte-identical to before.
- **The bundled Petaluma WOFF2s are the OTFs wrapped unchanged.** The preview and an embedding
  SVG drew Petaluma Script unkerned — the WOFF2 was a TrueType conversion carrying no GPOS,
  GSUB or kern table — so a section label overran its box while Lily#'s own PNG and PDF, drawn
  from the OTF, were right.
- **SixLabors.ImageSharp is in no output any more.** It is PdfSharpCore's dependency for raster
  images, which Lily#'s PDFs never draw (vectors and embedded fonts only), and it carried five
  advisories fixable only in a version whose licence a GPL binary cannot take; it is excluded
  from every bin, publish, archive and VSIX, and the PDFs are byte-identical.

### Playback (VS Code preview)

- **The preview plays a sound font** (spessasynth_lib in an audio worklet; the oscillator
  tones remain the fallback). Each part plays the General MIDI instrument its
  `midiInstrument` or preset names — the `lilysharp/playback` notes now carry the channel and
  the program the `.mid` export plays them with, and `lilysharp/step` / `lilysharp/auditionAt`
  answer the part's program beside the timbre, so the step keys and the caret strike the
  part's instrument too. By default it plays the OS's own General MIDI bank (Windows'
  `gm.dls`, macOS's DLS bank; no font is bundled — the oscillator tones where there is none);
  `lilysharp.playback.soundFont` names a font of your own, and **Lily#: Choose Sound Font…**
  (linked from the setting) picks the default or a file through a dialog, and lists the last
  five fonts used for a pick (one whose file is missing is left out; 🗑 removes one). The site's editor
  page names three free General MIDI fonts and how to set one up.
- **A dense score no longer breaks up**: events go to the synth a quarter of a second ahead of
  the clock instead of every note's oscillator being built up front, the output is limited,
  and Stop silences what was queued. Design: `docs/playback-design.md`.

### Editor

- **A tied note sounds as its part plays it.** Landing on, or stepping, the second note of a tie
  (`a~ | a`) struck the default piano at the written pitch — an octave high on a guitar, a step
  off on a clarinet. It now takes the part's instrument and the same transposition as the part's
  struck notes.
- **The preview checks the offsets of a page it updated in place.** The caret or a selection
  could light the wrong note until the preview was reopened (a stale source offset in the page).
  A page whose offsets disagree with what the server sent is now replaced whole, and the output
  channel says `STALE OFFSETS on page N`.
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

- **The preview opens by itself and follows the file in front.** Opening a `.lys` file (or
  New Score) opens the preview beside it, the caret staying in the editor —
  `lilysharp.preview.openOnOpen`, on by default; not on a tab switch, in a diff, or for a file
  whose preview was closed this session. Switching to another `.lys` turns the same preview to
  it instead of adding a tab, each file keeping its own zoom and scroll; while it plays it
  waits for the music to stop. The lock in the preview's title bar keeps it on one file — to
  compare two, lock one and switch to the other: its preview opens in a new group beside the
  locked one — and bringing a locked preview forward brings its
  file's tab forward in the other group. A `.lys` opened into a preview's group moves to a
  group of scores (a new one left of the preview when there is none) instead of covering it. Lesson 1's STEP 0 says so.
- **A phrase says what it holds.** Hovering a phrase's name — where it is played or declared —
  shows its length, how often the file plays it and its source; a drum phrase adds its kit pieces
  and a grid of its hits, one row per drum — the chart a pattern written in durations does not line
  up. The completion list carries the same: each phrase item
  names its pieces and length, the grid in its documentation, and in a drum part the phrases are
  offered first, hi-hat before snare before bass drum.

- **`midiInstrument` completes with its quotes and its names**: the property item writes
  `midiInstrument ""` and re-opens the popup between the quotes with LilyPond's 128 General
  MIDI names in GM order (`lilysharp/completion`, the `AfterMidiInstrument` context); a name
  typed part-way is replaced whole, spaces and parentheses included.
- **A `lily#` fence in Markdown may hold a whole book.** It draws the book's default score
  instead of refusing a fence with more than one score; a fence with no score is still refused
  (LYS6014).
- **The `form` and `score` snippets write the unnamed block first**, `form |` inside a score
  lists the file's forms, and the `fonts` block's completion offers `music` with its quotes and
  the bundled font names. The grammar colours `music` as a fonts key.
- **A changed `lilysharp.fontPaths` redraws the open previews** — a music font found in a new
  folder changes the picture.
- **A member of `<…>` sounds its whole chord.** Stepping a member with Ctrl+Shift+↑/↓, or
  landing the caret on one, now sounds the chord with that member moved — one sound, as the
  player hears it — where it struck the member alone; arrowing across the members strikes it
  once. A member of a `<< … >>` keeps sounding at its own position.
- **The preview says when its sound is blocked.** The preview's synth may not run until the
  preview itself has been clicked or typed in once (the browser's autoplay rule; the editor's
  keys do not count). The audition now keeps one synth for the preview's life, resumes it from
  the first click or key there, and when a step or an audition is struck while it is still
  blocked the status bar says *click the preview once to enable its sound*; it used to stay
  silent with no word.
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
  (`lysc svg|png|pdf --todo`, under Command line) — without them it is the page the book would
  have without its memos.
- **`todo` completes into its quotes.** Picking `todo` from the `@` completion writes
  `todo("")` with the caret between the quotes, as `text`, `mark` and `textSpan` do; it used to
  write the bare word and leave the parens and quotes to type. An empty memo compiles.
- **`.down` completes after a memo.** After `@todo("…")`, `@text("…")` or `@diagram(…)`, typing
  `.` (or asking for completion right after the `)`) offers `.up` and `.down`, the side that
  moves the mark first — `.down` for a memo or a diagram, `.up` for text — as `@fermata.`
  already did. The `.` opens the list only there; after a dotted note it stays quiet.

## 0.11.0

### Breaking changes

- **A navigation mark is written in the `form` and nowhere else** (`LYS1034`, the rule the
  repeat barlines already follow). `segno`, `coda`, `fine`, `to coda`, `dc`, `ds` and the
  `al` forms written in a section's music are refused: the route a jump takes is read off the
  form alone, so a mark there was drawn and never followed, and a `segno` there was no target
  for the form's `ds`. Write the mark between the section names, cutting the section where
  the mark falls inside it (`~` hides the label). The mid-measure warning (LYS4003) retires
  with the spelling, and the music completion no longer offers the words.
- **`tab X Y` reads a declared part first.** With a part named `bass` in the file,
  `tab bass click` is now part `bass`'s tab plus `click` played to MIDI only — the bare
  part-name item that already follows a staff — where it used to be the `bass` *tuning* over
  part `click` (a big-band book's bass tab silently drew the click track, and nothing said
  so). A new warning, LYS1044, names the synonym to write for the tuning when the word is
  both (`tab bass4 click`). A file with no part of that name reads as before.
- **A part or section may be named almost any word.** `part p`, `part bass`,
  `part percussion`, `part q`, `part c` all compile; only the structural keywords — the
  words that open a block of their own (`voice`, `staff`, `section`, `grace`, …), the
  section settings (`key`, `time`, `tempo`, …) and the form's own words (`segno`, `break`,
  …) — are refused, and the error now lists them. A form references a section by the same
  rule, so a section named `p` or `bass` plays.
  A **phrase** may be named for a dynamic word (`phrase p { … }`, played by a bare `p`,
  which was an error); a phrase named for any other keyword, or for `f` (the note F), is
  LYS1030 at the declaration, since a bare reference could never reach it.

- **An ending's numbers are its passes.** `|: A [1. B] :|*3 [2. C]` is now an error
  (LYS1042): the count said three passes where the numbers said two, and the page printed
  "1." "2." while it played A B A C A C — a C followed by a return no bar line shows (LilyPond
  reads the same shape as "1. 2." "3.", A B A B A C). Write each pass as a number:
  `|: A [1-2. B] :| [3. C]`. A pass no ending names, or two name (`[1. B] :| [3. C]`,
  `[1-2. B] :| [2. C]`), is an error too (LYS1043). A repeat without endings keeps
  `|: A :|*N`. A bracket now prints its passes as LilyPond does — `[1-2.` prints "1. 2.",
  `[1-3.` "1.–3.", `[1,3.` "1. 3." — where it printed the written "1-2.". A last ending that
  plays a pass before the last (`|: A [1,3. B] :| [2. C]`, `[2-3. C]`) now ends in the repeat
  bar its return needs, on the page and in MusicXML, as LilyPond draws it; only the MIDI
  returned there before.
- **Strings follow C#'s grammar.** A regular `"…"` decodes C#'s escapes — `\"`, `\\`, `\n`,
  `\t`, `\uXXXX` and the rest — and any other backslash is an error (LYS0036); the new
  verbatim `@"…"` takes a backslash as written, with `""` for a quote. Until now no escape
  was decoded anywhere: `@text("say \"hi\"")` printed `say \"hi\`, and the LilyPond twin
  doubled the backslashes. A backslash written for its own sake (`"\^{~}3"`) is now LYS0036
  — write `"\\^{~}3"` or `@"\^{~}3"`. The MusicXML import writes values back in the same
  escapes, and the editor colours both forms and marks an invalid escape.

### Chord diagrams

- **Completion inside a chord-shape table.** Inside `layout { chordDiagrams … { … } }` the
  editor's completion offers the chords the file names that the table does not list yet, then
  the key's, and `section` (then the file's section names); until now it offered the notes of a
  music block there.
- **The `.ly` twin prints `chordNames both`.** Under a capo with `chordNames both`, each name is
  set by a small `chordNameFunction` that names the sounding chord and then, in brackets, the
  pressed one, so LilyPond prints `E♭m7 (Cm7)` as Lily# does; the twin used to leave those
  names unspelled and warn.
- **A phrase that opens with a `chord(…)` item hands its lowest note on.** After the phrase's
  reference the next note reads the item's lowest note, as after the item itself (the
  reference's marks do not move it); it used to anchor on the body's next note, so editing the
  phrase moved the music after it.
- **`chord(…)` in `<< >>` is spread.** `<< chord(C x32010) >>2` plays the shape's notes one
  after another, lowest first, dividing the half into five (5:4) — a written-out broken chord
  of a guitar shape — and mixed with other members (`<< c chord(G 320003) e >>`) its notes
  take their places in the sequence. Each note is absolute with its string number; first in
  the group, the shape is the root (the next note reads from its lowest note). A share dot
  after it holds its last note, a `(` after it starts the bow on its first. The page, MIDI,
  MusicXML and the LilyPond twin (`\tuplet 5/4 { c8\5 e8\4 … }`) agree. It used to be a syntax
  error. The chord-track harmonizer also counts a shape's (and a degree chord's) notes now —
  a bar of them used to read as a rest.

### Form endings

- **An ending's list runs past two numbers.** `|: A [1,3,5. B] :| [2,4. C]` plays B on passes
  1, 3 and 5 and C on 2 and 4; the bracket prints "1. 3. 5.", MusicXML writes
  `number="1,3,5"` and the LilyPond twin `\volta 1,3,5`. The same holds for an ending in the
  music. A list stopped at two numbers, and `[1,3,5.` was a string of syntax errors.

### Navigation marks

- **The MIDI follows a form's jump texts.** `form main { A segno B to coda C ds al coda
  coda D }` now plays A B C B D, as a player reads it: `dc` goes back to the beginning,
  `ds` to after the last `segno` before it; `al fine` plays to the first `fine` of the
  replayed stretch and ends the piece there; `al coda` plays to its `to coda` and goes on
  from the `coda` sign after the jump; a bare `dc` / `ds` plays up to the jump and goes on.
  On the replay a repeat block plays once, as its last pass, and a one-sided `:|` rewinds
  nothing. The replay puts back the state the piece had at its target (the beginning, or
  the segno), as a one-sided `:|` already did. A `ds` with no `segno` before it, and a mark
  written in a section's music, are drawn and not followed, as every mark was until now.
  The page, MusicXML (`<sound dalsegno="segno">` …) and the LilyPond twin (`\jump`) are
  unchanged.
- **A tie is carried along the route the jump texts give.** The page, MusicXML and the
  LilyPond twin carried a tie at the end of a section to the sections played next — back to a
  `|:`, into a later ending — but stopped at a `dc` / `ds`: in `I segno A fine B ds al fine`
  the tie that ends B reached nothing, while the MIDI sustained it into A on the replay. All
  three now follow the same route the MIDI plays (a repeat tie on A's first note, a hanging tie
  on B's), a target on another pitch is LYS4007 as every carried tie's is, and a bar a section
  boundary splits is judged by the neighbours the route gives (`A to coda B dc al coda coda C`:
  C follows A, so A's short last bar and C's short first bar are one bar).
- **A jump text whose landmark is missing says so** (`LYS4025`). A `ds` with no `segno`
  before it, an `al fine` with no `fine` on the replayed stretch, an `al coda` with no
  `to coda` on it or no `coda` after the jump — each of these had a silent fallback (the
  jump not followed; the replay running to the jump; the piece resuming right after it)
  and now warns at the jump text, with the fallback the MIDI takes spelled out. The page
  and the exports are unchanged.

### Spans across a section boundary

- **A restatement draws nothing; `key!`, `time!`, `clef!` draw it anyway.** A `time`, `key` or
  `clef` that changes nothing (the key with its tonic) is no longer engraved, and the LilyPond
  twin omits it too. At a section's start it is compared with what the section before it left
  in force, so neither the restatement nor the boundary's reset is drawn — until now that
  printed a second, identical signature. A `!` right after the keyword (`key! ees major`,
  `time! 3/4`, `clef! bass`) draws it whether or not it changes anything; the twin writes a
  forced clef with `\set Staff.forceClef = ##t`, and the MusicXML export states a forced one's
  `<attributes>` again. The VS Code grammar colours the `!` with its keyword. A `!` after the
  value is still the dashed barline. A different value is drawn as before. The MusicXML import now cuts a section at every
  rehearsal mark a slur or hairpin does not run through — a mark where the meter or key had to
  be restated was left inside the section before it.
- **The MusicXML import keeps a restated key, time or clef, and cuts a section there.** A
  `<key>`, `<time>` or `<clef>` that changes nothing was dropped, so `key!` exported to
  MusicXML came back without its `!`. It now comes back as `key!`, `time!` or `clef!` and opens
  a section — except on a bar that opens a system (`<print new-system="yes">`), where it is the
  courtesy one a line's head prints. A piece with no rehearsal mark is also cut at every change
  of key, time or clef; where there are marks, the sections are the marks'.
- **`R` with no duration is a full-measure rest in any meter.** It lasts the bar it opens —
  five quarters in 5/4, the pickup's length in a pickup — so a 5/4 or 5/8 bar rest can be
  written at last (`R1` is four quarters, and no single note value is five). `R*3` is one
  three-bar rest; `R | R | R` stays three. It leaves the running duration alone, must open its
  bar (LYS2016, also under `time none`), and `R1`, `R2.*4` keep their meaning. The LilyPond
  twin writes `R1`, `R2.` or `R4*5`; MusicXML writes the bar's length (no `<type>` where no
  note value spells it); the MusicXML import writes every whole-measure rest as `R` / `R*N`.
  An `R` with no duration used to take the running duration.

### Marks left to check (`@todo`)

- **`@todo` marks a note, rest or chord to come back to** — `c4@todo`, `c4@todo("F♯ or F♮?")`,
  `c4@todo(o12)`, `c4@todo(o12 "memo")`. It draws nothing and plays nothing. The compiler
  reports each one (LYS4026, `TODO: memo`), the preview draws the marked head red
  (`lilysharp.preview.highlightTodos` turns that off), and the quick fix *Resolve this TODO*
  deletes it (*Resolve all N TODOs* deletes every one in the file). A quoted argument is the
  memo, a bare word the key — what a tool such as an OMR reader links its own data to; the
  SVG carries it as `data-todo` on the head. `lysc check --todo-as-error` fails while any is
  left, `--no-todo` stops reporting them. A malformed argument is LYS4027, a key written
  twice LYS4028. When an OMR reader wrote the file, the candidates its side file
  `x.omr.json` lists for a keyed mark are quick fixes that write the item over it.
- **Where a mark is on the page.** The language server lists a file's marks
  (`lilysharp/todos`: key, memo, where each is written, the bar number the page prints for it
  and its part), and the preview's page carries an invisible box over every bar of every
  system with that bar's number (`<rect class="bar-box" data-bar="12">`) — what an editor lines
  the page up with a scanned original by. Exported SVG is unchanged. `lilysharp/placeAt` answers
  the printed bar and part of the item at a caret.
- **Lily#: Show Original Scan.** On a `.lys` an OMR reader wrote (its `x.omr.json` beside it),
  the pages it read open beside the score with the marks it was unsure of boxed in red. A click
  on a mark goes to its `@todo`, a click on a bar to the line it is written on, and the caret
  lights its mark's box, else its bar's — through any edit since: a mark is found by its key, a
  bar by the line the reader wrote it on, carried along as lines are added or removed. Importing
  from an image opens it in place of the annotated page. With *Scroll with the preview* on, the
  scan and the score preview scroll together bar by bar (a bar the page splits in two — one the
  reader wrote too long — keeps the scan on the bar it came from), and the preview frames the
  bars that carry a mark.
- **The AI transform sees the marks it is asked about.** For each `@todo` in the selection the
  prompt lists the item, its memo and — when an OMR reader wrote the file — how sure the reader
  was and the readings it offers (`x.omr.json`), so "fix the doubtful notes" chooses among them
  by what fits the music; a mark it resolves loses its `@todo`, the others keep theirs.
- **Check on save against the scan** (`lilysharp.omr.verifyOnSave`, off by default). Saving a
  `.lys` an OMR reader wrote has the reader engrave it again and compare it with the scanned
  pages; the scan view and the quick fixes pick up what it finds. The `.lys` is not touched.
  Needs a reader with `omr verify` (asked only when its `--version --json` lists it). In the
  scan view, a box whose mark is not in the text goes to its bar's line.
- **`paper { }` sets the staff's size and the page counts.** `staffSpace 1.5mm` is the
  distance between two staff lines on the paper, as LilyPond's `set-global-staff-size`: the
  page keeps its millimetres and every output its size, so a smaller staff puts more music on
  the same page. `systemsPerPage`, `minSystemsPerPage` and `maxSystemsPerPage` fix, floor and
  cap a page's systems with LilyPond's meaning (the lines are re-broken so the pages fill),
  `measuresPerSystem` puts exactly N bars on every system (the lead-sheet layout), and
  `shortestDurationSpace` sets the shortest note's space. Completion offers them.
- **`layout { }` sets the line thicknesses, the ledger lines' length, the stem length, how
  steep beams may be, how far dots and accidentals stand from their notes and how large the
  note heads are.**
  `lineThickness`, `StaffLine.thickness`, `LedgerLine.thickness`, `LedgerLine.lengthFraction`,
  `Stem.thickness`, `Stem.lengthFraction`, `Beam.thickness`, `Beam.damping`, `Dots.padding`,
  `Accidental.rightPadding`, `NoteHead.scale`, `BarLine.thinThickness` and `BarLine.thickThickness`, each a
  number in LilyPond's units (`layout { Stem.thickness 1.5 }`), score-wide, and per score
  through a named block. The layout follows them as LilyPond's does — a thicker beam, a longer
  stem or another damping moves the beams where LilyPond moves them, wider dot and accidental
  gaps move the notes apart, larger heads carry their stems, ledger lines, dots and ties with
  them and the notes make room, a longer ledger line moves nothing — and the `.ly` twin writes
  them as LilyPond's overrides.
  Completion offers them with their defaults.
- **`lysc svg|png|pdf|boxes --set KEY=VALUE` overrides a `paper` or `layout` value for one
  run.** Any entry of either block — `spacingIncrement=1.6`, `leftMargin=20mm`,
  `staffStaffSpacing.basicDistance=9`, `systemsPerPage=4`, `Stem.thickness=1.5`, a flag on or
  `=false` — laid over what the file says, which stays as it is; repeat it as needed. A key or
  value the block would refuse is an error with the block's message.
- **`lysc boxes` writes every drawn symbol's box as JSON.** Page by page, each symbol the SVG
  and the PNG draw — its kind (`notehead`, `stem`, `staffLine`, `beam`, `tie`, `lyricText`,
  …), its ink box in staff spaces, its source offset and its staff (for a dynamic, a script, a
  fingering or a tuplet, the staff of the note it hangs on) — and each bar's printed
  number and box. The same layout and `--set` as `svg` / `png`, so an OMR reader can take its
  training truth from Lily# instead of guessing it back out of the SVG.
- **A page that cannot hold its systems is compressed onto the paper, and said so.** As in
  LilyPond, the overflow is taken out of the gaps so the systems overlap on the page instead
  of running off its bottom, and `svg` / `png` / `pdf` print
  `warning: page N is over-full by X staff spaces`. A system whose bars run past the right
  margin (fixed breaks that ask too much of a line) is named the same way.
- **`paper { breaksOnly }` breaks lines and pages only where the music says.** Every bar line
  other than a written `break` / `pageBreak` is closed to both (a plain `break` is then not a
  page break either), so a score copied from a page — an OMR reader writes the original's
  breaks and this flag — keeps its systems and pages where the original had them. A line that
  cannot hold its bars is squeezed, as in LilyPond with the same permissions.

### Niente (`@niente`)

- **`@niente`, the silent dynamic.** A hairpin's thin end that touches it is drawn as a small
  circle — `c4@mf@decresc … g1@niente` fades *al niente*, `c4@niente@cresc …` grows *dal
  niente*, and a decrescendo to and a crescendo from the same note share one circle — and the
  word is not printed. Alone it prints *niente* in italic; at a hairpin's loud end it warns
  (LYS4029). MIDI plays it at velocity 1; MusicXML writes the wedge's `niente="yes"` (or `<n/>`)
  and reads both back; the LilyPond twin writes `\!` and `-\tweak circled-tip ##t`, and draws
  the same circles.

### Fixes

- **A hairpin ended by a dynamic in the same bar as the next hairpin is drawn.** In
  `c4@p@cresc d@f e@decresc f` neither hairpin was drawn: a later hairpin mark in the same bar
  took the end from the dynamic before it. LilyPond draws both, and now Lily# does.

- **Flat key signatures stand where LilyPond puts them.** Every flat (and double flat) in a key
  signature was drawn 0.12 staff spaces left of LilyPond's — at the start of each line, in a
  change and at a line end alike — because the flat's ink reaches left of its glyph origin and
  the key was placed by the origin; the signature's ink now starts at the edge of its column, as
  in LilyPond. Nothing else on the line moves.
- **At a line end, every staff's courtesy key and meter stand in one column.** Where the staves
  change key differently — a transposed part over a concert one — each staff's cancellation,
  new signature and new meter now line up across the system, as LilyPond lays them out: a
  staff whose change was narrower drew its meter early, up to two staff spaces left of the
  others'.
- **A score that fits one page only by leaving no room under its last system takes two, as in
  LilyPond.** A page that fits is laid out by the same page spacing as every other page now, and
  that spacing keeps the bottom distance under the last system that LilyPond keeps; a score just
  that much too tall (13 one-staff systems on A4, say) was drawn on one page cut to its music and
  is now 12 systems and 1, as LilyPond lays it out. Every other one-page score is where it was.
- **A staff hidden on a system takes its rests and its lyrics with it.** A voice staff written
  `as removeEmpty` that rested through a system had its whole-bar rests drawn on the staff
  below it (the piano's right hand), and a lyrics row under a voice hidden on the first system
  hung under the last staff of every system after it. Both now follow the voice: nothing is
  drawn where the staff is hidden, and the words stand under the voice where it is shown.
- **MusicXML: an octave clef's octave is in the pitches.** A `treble_8` part (a guitar, a tenor)
  is written as MusicXML reads it — each pitch under the clef, so the `b` on the middle line is
  B3, which is where the page draws it and what it sounds — and `<transpose>` states only the
  instrument's own shift. The file used to keep the pitches as on the plain clef and restate the
  clef's octave in `<transpose>`: it sounded right, but MuseScore drew the staff and fretted the
  TAB an octave high. Import reads a file the same way, so a Lily# file written before this change brings an octave-clef part back written an octave higher with a `transposition 8vb` (sounding the same).
- **MusicXML: a staff drawn with other than five lines says so** (`as lines N` →
  `<staff-lines>`), and the notes of a one-line staff stand on its line; a one-line
  percussion staff used to open with five.
- **The second voice of a bar after a meter change measures the new meter.** After `time 4/4`
  ... `time 12/8`, a `voice { } { }` bar cut its lower voice at the old bar's length (its last
  note vanished) and turned the upper voice's later stems down; both voices now keep the bar.
- **A flag takes the room of its own shape.** The space a flag claimed above or below its staff
  was a fixed box, flat at the stem's tip and wider and shorter than any real flag. It is now
  the flag glyph's outline, as in LilyPond: a down-stem flag rising toward the next staff no
  longer holds the staves 1.87 apart (1.96 for a sixteenth) where its curve leaves room, and
  marks, lyrics and the page's top margin settle a few hundredths closer over flagged notes.
  A rest likewise takes its outline rather than the box around it: an eighth or sixteenth rest
  pushed out of the staff reaches down only at its stem's foot, so a neighbouring stem in the
  next staff no longer holds the staves apart (1.96 for a sixteenth).
- **A clef change after a note above the staff stands where LilyPond puts it.** The space before
  a mid-measure clef, key or meter change was priced as if the previous note's ink filled every
  height. LilyPond measures it by shape: a clef only clears what stands at its own height, so
  after a high note with its stem down the clef comes 0.59 closer, and a dotted note's dot no
  longer pushes the change away. A key or meter change is unaffected, since its spacing box
  reaches every neighbour's height. And after a lone flagged eighth, a clef or key change now
  keeps LilyPond's breathing room past the flag (0.18 / 0.13 more). On the far side, a sharp or
  flat on the note after a mid-measure clef no longer pushes it away when it stands above or below
  the clef: it tucks under the clef as in LilyPond, 1.05 closer. And on a line that is stretched
  or squeezed, the two sides of the change now give the way LilyPond's do: the space after a clef
  widens with the line (after a key or meter change it stays put), and on a tight line a key
  change stops at the note before it instead of being drawn over it. A clef written just before
  a grace note now stands where LilyPond puts it, between the note before and the grace, with
  both gaps shrunk the way a grace's approach is (it stood 1.31 closer to the grace). A clef
  written just AFTER a grace note now stands after the grace — the grace was drawn to the right
  of the clef — and the grace keeps the clef it was written in.
- **A line that ends in a courtesy for a key with no signature.** When the next line opens in
  C major or A minor, the end-of-line courtesy is a cancellation with no signature after it —
  or nothing at all, from C major to A minor — and the group was still spaced as
  "cancellation, gap, signature". A cancellation standing last left one staff space of white
  before the line's end instead of half; a courtesy meter after it stood 1.65 from the last
  natural instead of 1.25; and after a key change that prints nothing the meter was drawn a
  staff space past the room made for it, off the end of its staff line. All three now follow
  LilyPond, which skips an empty member of the group: the cancellation reads its own distance
  to whatever prints next, and a silent key change leaves the meter where the bar line puts it.
  A tab-only score, which prints no key, had the same fault in its line's width.
- **A lyrics row that misses its voice is said.** Under a staff whose part names its voices
  (`voice sop { … } voice alt { … }`), a row spelled `lyrics allt` binds to nothing: it is the
  even-spread lead-sheet row, drawn off the alto's rhythm, and nothing said so. A new warning,
  LYS6013, names the part's voices and the two ways to bind the row — name the track after the
  voice, or write `sings VOICE`. The page is drawn as before; a row under a part with no named
  voice, or one that says what it `sings`, is not warned about.
- **Words follow the voice they sing.** `lyrics en sings alt`, where `alt` is a named voice,
  was accepted and placed under the staff, then set at the part's first voice: only a track
  NAMED after the voice reached it, so a second verse or language under one voice had no
  spelling. A track that sings a voice now follows it, as a verse under the staff and as a
  row standing elsewhere. And in a score of two or more staves even the name did not bind —
  `voice alt { … }` + `lyrics alt { … }` stood at the first voice's rhythm there (a one-staff
  score was right); both roads now give the voice's rhythm.
- **A short chord name reserves only its own width.** The chord-name line's readers put a
  floor of two staff spaces under every symbol's width (a "C" is 1.89 wide) while the spacing
  priced the ink, so a one-letter name could hold its line off a neighbour the name never
  reached. The floor is gone — LilyPond's ChordName has none — and one width serves every
  reader. One book in a thousand moves, by 0.04 staff spaces.
- **`lysc svg --combined` stacks what did draw.** A book whose chord row failed to parse
  (the retired `a:m` spelling, say) has a grid score with nothing on it; the plain command
  wrote the staff score anyway, but `--combined` threw an index error and wrote nothing. An
  empty score is now no movement in the stack — no title, no blank band — and the other
  scores are written, with the errors reported as before.
- **A tie joins two heads of the same pitch, not two heads on the same line.** `<c e>2~ <c ees>2`
  tied the e into the e♭ beside the c; now only the c is tied, as LilyPond ties it (one tie),
  and a tie into a head of another alteration or spelling (`cis~ c`, `fis~ ges`) is left
  unterminated with its warning. The MIDI and the MusicXML already paired ties by pitch.
- **The preview follows a section header written below the part.** With the parts first
  and the headers after them (`section A { key g major }` under `part melody { section A
  { … } }`), a change to the header — another key, a `partial`, `time` or `tempo` typed in —
  left the editor's preview on the old header until the music itself was touched: the
  incremental collect reused the bars it had already walked, having read only the section
  cell being played, not the header the registry hands every part. Every declaration of
  the name is read now; a header above the part costs nothing it did not before.
- **A chord grid's pickup cell is a short cell.** On a chords-only or chords-and-lyrics
  sheet the one-beat upbeat (`partial 4`) was as wide as the full bars beside it — the grid's
  minimum cell width applied to it whole. It is now held to its share of that width (a
  quarter, for one beat of 4/4), as a pickup bar is shorter on a staff; the chord's own
  width is still reserved, so a short cell never cuts its symbol.
- **A chord grid draws the meter that returns after a `time none` section.** A section
  with `time none` draws no meter, as on a staff; the next metered section opens with its
  meter again on a staff but drew nothing on a grid. The grid now draws it there too.
- **A mid-line bar number on a lead sheet stands beside the chord names.** With
  `barNumbers every N` a number inside the line took a staff's height — padding above the top
  staff line — under the chord row, and on a row carrying chord diagrams it printed through
  the fingering digits. Where the chord row's span — its first symbol to its last — covers the
  number, LilyPond sets the number on the chord row, 1.0 over the symbols' baseline, and so
  does Lily# now, including the bar after a mid-line `|:` or a key change, whose own chord
  stands far from the bar line; a number outside the row's span keeps the staff, and
  line-start numbers are unchanged. A mid-line number's left edge now stands where LilyPond's
  does, on the bar line's anchor: 0.095 into a plain bar (it stood at the bar's right edge),
  0.545 into a `|:` (it stood at the glyph's left).
- **A chord grid prints a section's tempo.** On a chords-only or chords-and-lyrics sheet a
  section header's `tempo` (`section Chorus { tempo 4 = 90 … }`) drew nothing — only the
  file's tempo was printed — while the MIDI and the `.ly` twin carried it. The grid now prints
  the metronome mark at the section's first bar, as a staff does; a first section's tempo is
  the piece's opening tempo, as it already was over a staff.
- **A chord grid's `.ly` twin carries its tempo and its section names.** A rows-only score's
  twin wrote the header tempo and the `form`'s section boxes into a part variable its
  `\score` never placed, so LilyPond printed neither (the amazing-grace grid's twin had no
  ♩ = 84 and no "Verse"). They now ride the sheet's silent timing track, where LilyPond
  engraves them over the chord line.
- **A chord grid's tempo mark rests on the row, not on a staff it has not got.** On a
  chords-only or chords-and-lyrics sheet the header's metronome mark took a staff's resting
  height (0.8 over a staff line's edge) above a row with no staff line, so over a short chord
  it stood higher than over a tall one; it now rests 0.8 over the row's own baseline and
  clears the chord under it by LilyPond's 0.46, the same on every chord, and on a chords-only
  grid it clears the grid's bar lines and meter by that padding.
- **A chord grid's section name clears its symbols by LilyPond's padding.** Above a chord
  or lyric row the box now stands 0.46 over the symbols under it (or over the grid's bar
  lines where nothing else is under it), where it kept a staff's 0.8 from a staff line the
  row has not got, and on a chords-and-lyrics sheet the chords under it were not seen at all.
- **A chord grid's section names stand above the row.** On a chords-only (or lyrics-only)
  sheet the `form`'s section boxes were set on the chord line itself, level with the
  symbols, which moved aside for them; with the grid's meters on that same line the boxes
  crowded the signatures. The boxes now stand in their own band above the row, as they do
  over a staff and as LilyPond sets a mark over a chord line, and the symbols stay put.
- **A chord grid shows its meter changes.** A chords-only (or lyrics-only) sheet drew the
  meter once, at the top of the first line; a section header's `time 3/2` lengthened its bars
  and showed nothing. The grid now engraves the change where a staff would — after the bar
  line where it falls, in the prefix of a line it opens, and as the courtesy at the end of the
  line before — and a section header that opens the piece sets the meter the first line shows.
- **A chord or lyric row's bars follow a section's longer meter.** A section header's
  `time 3/2` on a 4/4 book left a row's bars at 4/4 — a chords-only sheet drew them a whole
  short and its `.ly` twin's clock disagreed with its own chord stream (a bar check failure);
  with a staff the row's chords stood on the 4/4 grid inside the 3/2 bar. A row's bar is now
  as long as the music's at that index either way, and its chords and syllables keep their
  share of it (a pickup, the shorter case, already did).
- **A chord grid's section label stands clear of the meter.** On a staffless sheet whose
  grid row carries the chord symbols, the section's box is set on the symbols' line — and
  that row engraves the meter at the line start, so the box was printed over it (`Verse`
  across the 3/4 of a chords-only `score`). The box now opens where the first bar's bar line
  would stand, 1.0 past the meter, the column it already took on a line opening with `|:`; a
  sheet whose grid runs in the lyric row, and a continuation line, keep the box at the edge.
- **Tab fret numbers are set in the regular weight by default.** They were bold on a staff
  of fewer than six strings (a six-string staff's lighter face had already gone regular);
  now every tab staff is regular, and `fonts { tab bold }` brings the bold face back. The
  `.ly` twin keeps LilyPond's own bold TabNoteHead, as it keeps LilyPond's digit size.
- **A condensed staff takes one meter, one key and one clef at a moment.** Every part of a
  `condensedStaff { a b }` walked its own music, so a section header's `time 12/8` was drawn
  once per part, side by side, and two parts' `key` changes at one bar were drawn on top of
  each other (an owner's string arrangement, at a 12/8 section of its condensed score). The
  first part's change now stands; a later part's equal change is dropped in silence, and a
  different one is not applied and warns (LYS4024) — the rule LilyPond's staff applies to
  simultaneous key events.
- **A lead sheet with no staff takes its pickup.** A score of chord or lyric rows alone
  (`score grid { chords prog }`) drew a section header's `partial` as a whole bar — the
  pickup as wide as the others, numbered 1, so the second system of `samples/amazing-grace`'s
  grid began at 8 where the staff's began at 7 — and its LilyPond twin failed a bar check
  there. The rows now take the header's `partial` and `time` as a staff does, and the
  pickup bar counts as one.
- **The LilyPond twin of a lead sheet keeps the page's bars.** A score of rows and no
  staff (`score words { lyrics v1 lyrics v2 }`) gave LilyPond no music to count by, so a
  pickup or a change of meter failed its bar checks ("bar check failed at: 1/4" at the
  chorale's `The4 |`) and its line breaks fell a beat off the page's. The twin now carries
  the page's bar lengths in a silent `\new Devnull` timing track — the pickup as a
  `\time` of its length, since a `\partial` in a staff-less score trips LilyPond's spacing
  — and compiles clean.
- **The LilyPond twin of a lead sheet compiles without warnings in two more shapes.** A
  by-part chord track (`chords prog { section Bridge { … } }`) under a section whose header
  changes the meter wrote its bars in the score's meter (`d1:m` under a 3/4 bridge), and
  LilyPond's bar check failed there; the bars now take the section's, and so do the
  silent bars that pad a row shorter than its section. A file-level `tempo`
  beside a `tempo` in the first played section's header put two tempo events at one moment,
  and LilyPond discarded the section's with a warning; the twin now writes the section's
  alone, which is what the page shows and the MIDI plays.
- **The same score is the same PDF.** Two PDFs of one score differed in their embedded
  subset font names (a random six-letter tag each, `/RFYOHX+Emmentaler-20`) and in the
  trailer's document ID, so no two runs could be compared; both are now derived from the
  file itself. The creation date stays the clock unless `SOURCE_DATE_EPOCH` is set
  (seconds since 1970, the reproducible-builds convention), in which case it is that
  moment and the whole file is reproducible.
- **A MIDI file's conductor track says each thing once, and every track runs to the end.**
  A meter change was written once per part (a five-part book carried `6/4` five times at
  one tick), the file opened with two tempo events at tick 0 (the default 120 and the
  book's own), a restated tempo was written again, and each track's end-of-track stood at
  its own last event — the conductor's in the middle of the piece. One event per moment
  now, a tempo only when it changes, and every track ends where the music ends, as
  LilyPond's MIDI does.
- **The command line, the preview's Export button and the Explorer's batch export write
  one file.** The three had their own exporter settings and had drifted: the button's
  PDF or PNG of a score whose name no longer matched drew the file's scoreless picture
  where its SVG and the preview draw the first score; the button's SVG left the font out
  when the bundled font folder was not found where `lysc svg` embeds it. One home now
  writes every format for every door, and a MIDI or LilyPond export's warnings (a note
  beyond the keyboard) reach the editor's reply as they reach the console.
- **The preview's Export button writes the selected score's own form.** With the picker
  on `score practice { tab bass }` and `form practice { B C … }`, Export to MIDI, MusicXML
  or LilyPond wrote the file's primary form — the .mid began with section A, which the
  practice form never plays — while the parts and the page were the practice score's.
  The three now take the score's form, as `lysc midi --score practice` always did; the
  Explorer's batch export already did.
- **Bars inside a compressed multi-measure rest carry no bar number.** Under
  `barNumbers every N` the bars `R1*3` folds away were numbered anyway, and their numbers
  stood at the rest's end on top of the next bar's ("16" over "17"). As in LilyPond, a number
  is made only where a bar line stands: `c1 | R1*2 | d1 |` numbers 1, 2 and 4.
- **Clef changes written at one moment fold into the last of them.** Two `cue treble { … }`
  regions back to back on an alto part — one per bar — drew the alto restore and the next
  region's treble cue clef on top of each other at the bar line; `clef treble clef bass c4`
  drew both too. LilyPond's clef engraver compares once per moment, so only the last clef
  set is drawn, and nothing when it restores the clef in force. A lone change is untouched.
- **A shape that disagrees with its symbol under a capo is told so in sounding names.** The
  check (LYS1039) ran in the pressed frame and printed the written symbol beside the pressed
  recognition, so `chord(G 320003)` under `capo 2` said "'320003' sounds G B D, which is G, not
  G … write chord(G 320003)". It now reads "'320003' sounds A C♯ E with the capo on fret 2,
  which is A, not G (…) - write chord(A 320003), or chord(G 133211) for G under the capo, or
  another shape" — the shape as it sounds, the capo named once, and the symbol's own pressed
  shape offered as the fix that keeps it. A chords row and a `chordDiagrams` table read the
  same way. What is checked has not changed.
- **The `.ly` twin ends a verse's last extender, and writes no bar check in a cadenza.** A
  melisma at the end of a lyric line (`star _ |`, a slur running to the last notes) was written
  `star1 __` with nothing after it, which LilyPond reports as "unterminated extender" and
  draws nothing; an empty syllable now stands where the page's extender ends (the note after
  the melisma's last, or that last note itself at the end of the part), so LilyPond draws the
  line and says nothing. The same empty syllable now ends an extender in the middle of a line
  whose next syllable comes later than the melisma's end (`hill __ | Sing`: in this
  duration-carrying `\lyricmode` form a `\skip` between the extender and the next syllable
  made LilyPond drop the line in silence), and a bare `__` on a note that holds nothing (the
  chorale's `ring __ |`, `fall. __ |` — seven "unterminated extender" warnings) ends after
  that note, where the page draws its stub. In a `time none`
  passage the lyric, inline-chord and figured-bass lines wrote a `|` LilyPond's `\cadenzaOn`
  cannot check ("bar check failed"); they write none there.
- **`@ottava(8va)` and `@ottava(1)` are told the ottava spellings.** The family takes no such
  argument; the unknown-annotation warning (LYS1008) now names the four — `@ottava` (8va),
  `@ottava(bassa)` (8vb), `@quindicesima` (15ma), `@quindicesima(bassa)` (15mb) — and the
  `@!ottava` that closes them, instead of nothing or a guess.
- **A `time` at the head of a section that states the home meter the section reopens at is
  written once in the `.ly` twin.** After a section that changed the meter, the next section
  reopens at the home, and a `time` restating that home at its head was written beside the
  restore — `\time #'((3 2) . 8)` twice, two signatures in LilyPond where the page draws one.
- **A `time` or `key` written inside a phrase reaches the section after the phrase in the
  `.ly` twin.** The page and the MusicXML already read a phrase body inline — a `time 3/4`
  in it leaves the section in 3/4, and the next section, stating no meter, reopens at the
  home 4/4. The twin carried only the body's last note value out, so it wrote no `\time 4/4`
  (or `\key c \major`) at the next section and LilyPond read that section in the phrase's
  meter and key, failing its bar check. One book of the reference corpus changes
  (`test/keysig-change`: `\key g \major` restated at its B and C).
- **A bar a section boundary splits is one bar in the MusicXML's numbering, as on the
  page.** A section opening with the rest of the bar the section before it left short — the
  shape a repeat sign or a volta bracket standing mid-bar is written in, `|: A [1. B] :| [2. C]`
  — now gives that first bar the number of the bar it completes, as an implicit measure
  (readers display no number on it), and numbers on from there: 1, 2, 2, 3 where the export
  wrote 1, 2, 3, 4. Three of the 1,199 exports in the reference corpus change
  (`Disco Inferno`), in their `number` and `implicit` attributes only.
- **A section's declared pickup that completes the short bar before it is that bar's other
  half.** `section A { … c'2 | }` followed by `section B { partial 2  … d'2 | … }`: the upbeat
  finishes the incomplete bar it follows, so the page and the MusicXML number the two as one
  bar — 1 2 2 3, as LilyPond numbers a mid-piece `\partial` after an incomplete bar — where
  they counted the pickup as a bar of its own (1 2 3 4). A pickup after a full bar, or after
  a bar full under its own meter, is still a bar of its own. No book on disk is written this
  way (the reference corpus and the owner's books: 0 of 1,199 exports).
- **MusicXML measure numbers no longer skip one after a `voice { } { }` span that ends on a
  bar line.** The empty measure that bar line opened was never written but kept its number,
  so the bar after the span came out as 4 after 1, 2. Ten of the 1,199 exports in the
  reference corpus change, in their `number` attributes only.
- **MusicXML measure numbers no longer skip one after a pickup.** A part that opens with a
  pickup (bar 0) resumed its count at the wrong place when its next section began: a book
  whose first section is the pickup alone exported measures 0, 2, 3, and `Greensleeves` went
  from 8 to 10 at its second section. The count now follows the last written bar, as the
  page numbers it. Fifteen of the 1,199 exports in the reference corpus change, in their
  `number` attributes only.
- **The MusicXML spends a pickup at the bar line that closes it, as the page, the MIDI and
  the `.ly` twin do.** A pickup shorter than declared — `partial 2  c4 | d4 e f g |` — ran
  on across its `|` in the MusicXML and closed in the middle of the next bar, so the `d4`
  came out as a bar of its own and `e f g` as another, where the page draws `d4 e f g` as one
  bar. A pickup with no bar line written after it still closes itself at the declared
  length. (No book in the corpus has the shape.)
- **The bar check reads the section headers as the page does.** Two headers of one name
  (`section A { partial 4 }` … `section A { partial 2 }`): the page, the MIDI, the MusicXML
  and the `.ly` twin take the first, and the bar check took the last, judging the section's
  first bar against a pickup nothing else used. A directives-only cell under a part
  (`part m { section A { time 3/4 } }`) is A's header for every part; the check read its
  `time` as the document's and flagged the 4/4 bars of the sections after it. One registry
  now serves all five readers. (No book in the corpus has either shape.)
- **The bar check reads a pickup written across a section boundary as one pickup.** A one-bar
  section whose header says `partial 2` and whose body is `r8` with no bar line, followed by a
  section opening with the other three eighths, was warned twice ("Pickup measure duration 1/8
  is less than the declared partial 1/2", then "first measure is shorter than the meter") where
  the page, the MIDI, the MusicXML and the `.ly` twin all read one half-bar pickup. The check
  now asks the next section to finish the pickup, as it already asked it to finish a short
  last bar. A successor that does not finish it keeps both warnings.
- **A standalone section header beside a by-section body of the same name is one section.**
  `section P { partial 2 }` written beside `section P { melody { r8 } }` made the page walk the
  header alone — the part came out as a silent whole bar and the `r8` never played — while the
  MIDI, the MusicXML and the `.ly` twin played it. The page now plays the body under the header's
  settings, in either order of declaration. (A by-part book, `part m { section P { … } }`, was
  never affected.)
- **A `time` inside a pickup bar changes the meter of the bars that follow; it no longer
  rewrites the pickup.** `partial 4 time 3/4 c4 d e f g a b` is a one-beat pickup and two full
  3/4 bars. The page used to stretch the pickup to a whole bar of the new meter and then fall
  back to the old one (the MIDI, the MusicXML and the `.ly` twin always read it the new way).
- **The bar check resumes after a document-level `time none` is followed by a document-level
  `time N/M`.** One top-level `time none` used to leave the whole document unchecked.
- **A section boundary restates the score meter when the meter changed, not when the bar
  length did.** A section that ended in 2/2 against a 4/4 score drew nothing at the next
  section (1 == 1), where the `.ly` twin wrote `\time 4/4` and LilyPond printed it; and a
  pickup still open at the boundary (`section Body_1 { partial 2 }` whose body is `r8`) drew
  a 4/4 of the same meter inside the pickup bar. The page now asks the pair, as the twin and
  the MIDI always did. One of the 998 books on hand changes, by that one signature.
- **A dynamic stays in the part it is written in, in the MIDI.** `@p` on one part's note
  quietened whichever part the exporter played next — the other part of the same section,
  or the first part of the next section — because one running velocity was shared by all
  the parts. Each part now carries its own, as LilyPond's Dynamic_performer does per voice:
  a part's `@p` stands into its later sections and no further; a part never marked plays
  at the default; a chord row accompanies at 70% of the default rather than of whatever the
  previous part left. Sixteen of the 998 books on hand sound differently, by velocity alone.
- **The LilyPond twin writes figured bass, note-head styles and a chord member's own marks.**
  `@figuredBass` becomes a FiguredBass context under the staff (a `\figuremode` stream read
  off the page, `<6 4>`, `6+`, `6-`, `6!`; a held `_` is written blank and said so);
  `@notehead(x|diamond|triangle|slash|xcircle)` becomes `\once \override NoteHead.style`; a
  chord member's string number and script stay on that member (`<a,\2 d>`, `<c-. e-.>`). All
  were "dropped (out of scope)", and a `@chord` or `@figuredBass` in a phrase was reported
  dropped while the twin printed it. The repository's twin warnings go from 8,910 to 801 (800
  are two benchmark books with no score).
- **`@text` stands beyond the dynamics, as in LilyPond.** A text is placed after the dynamics
  and hairpins of its side (LilyPond's TextScript priority 450 against their 250), so
  `c'4@text("dolce") d'@p` seats the p by the staff and the text under it; the p used to be
  pushed below the text. Above the staff the same.
- **The MIDI rests through every bar of `R1*N`.** It sounded one bar of `R1*3` where the page
  draws three, so everything after it came in two bars early.

- **A slur written in a grace body is drawn.** `grace { d'16( e'16) } c'4`, a slur from an
  earlier grace note to the main note (`grace { f16( g16 } a8)`) and one from a main note into
  the body (`c'4( grace { e'16) } d'4`) were reported as not drawn (LYS4020) and left off the
  page; they are now ordinary slurs at the grace notes' own place and size, bending down when
  they start in the body, as LilyPond draws them. In the upper voice of a `voice { } { }`
  the voice's side wins, for these and for an acciaccatura's or appoggiatura's slur, which
  was always drawn below.
- **The slur of an acciaccatura or appoggiatura is shaped as LilyPond shapes it.** The bow
  from a grace note to its main note (and a hand-written `grace { g16( } a8)`) was drawn
  from fixed clearances; it is now laid out as an ordinary slur. It reaches under the main
  note's head rather than stopping at its stem, clears what lies between, and ends on the
  head when the main note is beamed with the notes before it.
- **A rest in a grace body stands clear of the note before it, and a slur clears the rest.**
  `c'4 grace { r16 d'16 } e'4` drew the grace rest on the middle line, where it ran into the
  held note above it, and a slur over the run passed through the rest. As in LilyPond, the
  rest now moves up off the note that still sounds at the grace's moment (two spaces over
  an `e`, five over an `e'`), and the slur arches over it. A slur over a single flagged
  grace note (`a4( grace { b16 } c'4)`) now clears its stem as drawn; it sat half a space
  low.
- **A slash note stays off the tab, in MusicXML and in the warnings.** Beside a `tab`, the
  MusicXML wrote each `/4` onto the TAB staff as a note with a display pitch, which readers
  fretted — MuseScore drew a "7" per slash where the page's tab is empty. The TAB staff now
  keeps the slash's time as a gap (`<forward>`), on a TAB-only staff too. The tab leaves a
  slash out as before, but no longer warns LYS5002 ("likely an octave too low") once per
  slash: a slash has no pitch. And every note on a two-staff part now names its `<voice>` —
  the first staff's is 1 — where it was left to the reader beside the second staff's 5.
- **A slash note on a tab staff is rhythm.** A tab that draws stems (`tab gt`) drew nothing
  for a slash but ran the beam over its place, so a group opening with slashes began in
  mid-air. A slash now draws its stem and beam there, with no fret number, its stem starting
  at the middle string as the slash stands on a staff's middle line. On the
  MusicXML's TAB staff, where a stem cannot stand without a note, a group with slashes is
  beamed over its fretted notes alone (one left alone is a flag).
- **MusicXML import reads octave lines and pedals, and marks each staff's own notes.**
  `<octave-shift>` and `<pedal>` were not read, so every `@ottava`, `@quindicesima` and
  `@sustain` was lost on import; they come back as the marks and their `@!` ends (a pedal
  stop ends the pedal that is down). A stop written after a bar's last note — where most
  programs write it — closes on the next note, the first one outside the line. In a part on
  two staves a dynamic, a text or a line now marks a note of its own staff: the left hand's
  `@f` used to come back on the right hand's note at the same beat.
- **Staff labels survive a MusicXML round trip.** The import now writes a part's printed
  `<part-name>` back as the staff's label (`staff pianoRH "Piano"`, on the first staff of a
  split grand staff); it used to drop every label. The export marks the name of a staff the
  page labels nothing `print-object="no"` — it writes the part's id there, which a reader
  printed and the import would now bring back.
- **Staff groups survive a MusicXML round trip.** `staffGroup` and `choirStaff` wrote no
  `<part-group>`, so a reader drew their staves unbracketed; every group is now written — a
  `staffGroup` a bracket with its bar lines through, a `choirStaff` one without, a
  `grandStaff` kept as two parts a brace — nested as written. The import reads them back
  (brace → `grandStaff`, bracket → `staffGroup`, or `choirStaff` when the bar lines stop at
  each staff), nested; it read none and every group came back as unrelated staves. A part
  whose name is a Lily# word — "Soprano", "S", "A" — is imported under an index name
  (`part1`): `part soprano` and `part s` do not parse, and the imported book failed to.
- **MusicXML carries the page's beams.** `lysc xml` wrote no `<beam>`, so a reader beamed by
  its own rule — MuseScore ran nine eighths of a 7/4 bar under one beam where the page beams
  by the beat. Each note now carries the page's beam levels (begin / continue / end and
  hooks).
- **A repeat around `voice { } { }` draws its voices.** `repeat percent 3 { voice { … } { … } | }`
  drew its first bar empty before the % signs, and `repeat unfold` lost both voices on
  every pass: the music gather took nothing from a voice block standing inside a repeat.
  A repeat written inside each voice was not affected.
- **A MusicXML grand staff is one part.** `grandStaff { staff rh  staff lh }` was two
  unrelated parts; it is now one part on two staves (`<staves>2`, a numbered clef each, the
  lower hand's notes on staff 2, its slurs, hairpins and octave lines numbered apart from the
  upper hand's), as a piano part is written. Importing it splits it back
  into two parts as before. Only a plain two-staff brace of two parts is merged; other
  groups stay separate parts. When the two staves are labelled apart
  (`staff rh "Right"  staff lh "Left"`), they stay two parts under a brace `<part-group>`,
  so both labels survive.
- **MusicXML names parts and sections as the page does.** A part's `<part-name>` is the
  label the page gives its staff (`part vo "Vocal"`, `staff rh "Right"`) rather than its id,
  and each section label the page draws is a `<rehearsal>` at the section's first bar
  (framed, or unframed under `layout { sectionLabels plain }`). The open and closed hi-hat
  (`hho`, `hhc`) and the other drums that carry a mark of their own write it too
  (`<open/>`, `<stopped/>`).
- **MusicXML says what the page draws, and no more, at the head of a part.** A drum part
  (`clef percussion`) carries no `<key>` — the page draws none, and MuseScore put the
  piece's sharps on the drum staff. A piece that states no tempo opens with a bare
  `<sound tempo="120">` for playback instead of a ♩ = 120 `<metronome>` the page never
  printed. A 4/4 is written `symbol="common"` and a 2/2 `symbol="cut"`, the C the page draws
  for them.
- **MusicXML carries a top-level lyrics track.** `lyrics words sings vo { … }`, placed by
  the score's `lyrics words`, reached the page but not the file — only lyrics written inside
  a section or part block did. Its syllables are now `<lyric>`s on the notes the page sets
  them under, with their hyphens (`begin` / `middle` / `end`) and extenders. A track the
  score does not place stays out, as it does on the page.
- **MusicXML carries the tab staff.** `lysc xml` left a score's `tab` out entirely. A part
  shown as `staff gt  tab gt` is now one part on two staves — notation, and a TAB staff
  (`<clef>` TAB, `<staff-details>` with the lines and open strings) holding the same notes
  with each one's `<string>` and `<fret>`; a part shown as `tab gt` alone is a TAB staff.
  The strings are the ones the page prints (a written `\N`, and the page's own fingering);
  a grace note is fretted as the page frets it, its written `\N` included; a note below
  the fretboard, which the page hides, has no fret. Importing such a file reads
  the TAB staff as the copy it is, not as a second staff of music.
- **MusicXML `repeat percent` is a complete measure repeat.** The `<measure-repeat>` start
  now sits on the first repetition and names its length (1 for `%`, 2 for `%%`), and the
  stop sits on the first bar after the run — also when that bar restates a clef, key or
  meter, or opens the next section, where it used to be dropped. A two-bar body is now a
  `%%` in the file too, where it was only written out.
- **Two notes of one staff with another staff's note between them keep their distance on a
  compressed line.** In a piano book, `tuplet 3/2 { e'8 f' g' }` over Alberti eighths puts
  a left-hand column between the f' and the g', and on an eight-bar line the g' was drawn
  1.1 spaces after the f' — the heads touching (owner's report, the dogfood sonatina).
  LilyPond raises a minimum distance (a rod) between every pair of columns whose ink can
  reach each other, not only neighbours; Lily# raised it only for a column with an
  accidental. Every column is walked now, and the gap holds at the rod, 1.6 for two eighths,
  as LilyPond holds it. The line itself is still laid out eight bars wide where LilyPond
  breaks the page into one system more — the line breaker's cost of a crammed line does not
  yet feel these rods — so the bar reads tight, but nothing overlaps.
- **The bar check lets a `voice { } { }` span end mid-bar.** `voice { d2 } { d4. d8 } d8 c
  bes a |` is one full 4/4 bar whose lower voice sounds for its first half, and the page
  draws it so; the check held the lower voice's chunk to the meter and warned LYS2001
  "Measure duration 1/2 is less than time signature 4/4" (owner's report). A later voice
  now ends either with the span or with the bar (writing the rest of the bar itself, as a
  voice over the same bar may): a voice that stops short of the span's end is still a short
  bar, one that stops between the span's end and the bar's (`{ d4. d }`, 3/4) is told so
  and offered both, and one that runs past the meter is still overfull.
- **A fermata on a full-measure rest stands over the rest.** `R@fermata` (and `R1*4@fermata`)
  is LilyPond's multi-measure-rest script: centred on the rest symbol, which stands at the
  bar's centre, and clear of its bar count. It stood at the bar's start, where a note would
  be — one and a half spaces left of the rest (owner's report). Measured against LilyPond
  2.26.0: the fermata's origin is the rest's centre to four decimals, 2.526 over the staff
  middle; over an `R1*4` Lily# lands 0.046 higher than LilyPond, from the count number's box.
- **Text on a multi-measure rest stands over it, as in LilyPond.** `R1*4@text("tacet")` (and
  `R1@text(…)`) is LilyPond's multi-measure-rest text: above the staff by default, centred on
  the rest, clear of its bar count. It printed below the staff at the bar's left edge, like
  text on a note; `.down` still puts it below, centred. The bar count itself stands 0.05 higher,
  0.4 over the staff line's ink as LilyPond puts it, where it stood 0.4 over the line's centre.
- **An ending written with its printed points is one clear error.** `[1.3. B]` (for
  `[1,3. B]`) stopped `lysc check` with "The input string '' was not in a correct format." and no
  diagnostic at all; it is now LYS0037, naming `[1,3.` and `[1-3.`, in the form and in the
  music alike. An ending whose number is missing (`[. B]`, as while typing one) and a repeat
  whose one list skips a pass (`|: A [1,3. B] :|`) no longer crash the check or the preview
  either — the first is the parser's one error, the second the usual LYS1043.
- **A click on a line's key signature goes where the key was set, after any edit.** When a key
  change typed into one section made a later section go back to the book's key, the preview's
  later lines kept pointing a click at the old declaration until the whole book was redrawn.
- **The editor's outline works in a book with a custom key.** `key custom fis cis` made the
  document outline (and the breadcrumbs that read it) fail for the whole book.
- **A rest in a grace group no longer breaks the page.** `c'4 grace { r16 d'16 } e'4@staccato`
  (a script on the note after a grace group with a rest in it) and `c'4( grace { r16 d'16 }
  e'4)` (a slur over one) are valid, and the page threw on both.
- **A duration that is no note value is reported, not a crash.** `c'3` (or digits read as
  durations while a line is typed) is LYS1004; several of them in a bar made every output —
  the check included — throw an arithmetic overflow instead of showing the error.
- **A `key` with nothing after it yet no longer breaks the preview.** The half-typed `key`
  (on the way to `key f major`) threw out of the page's collector, so the preview stopped
  at that keystroke; it is now just the parser's error.
- **Bars of multi-measure rest are as wide as LilyPond makes them.** A rest opening a line
  was spaced as if a bar line stood before it rather than the clef and time signature, so its
  bar came out narrower than LilyPond's (0.8 of a staff space for a treble staff in 4/4); a rest
  after a double or repeat bar line was spaced wider by the difference between that bar line
  and a single one. Inside the bar, a dynamic or chord written on the rest stands where
  LilyPond puts it (about 0.03 further right).
- **Ornaments and a few articulations sit where LilyPond puts them.** A script was set off its
  note by one fixed box — and every ornament by the same stand-in box — so a mordent stood
  about a sixth of a staff space too low, and a turn or trill a few hundredths. A script now
  clears the note head over the head's width and the stem across its whole width by its own
  outline, as LilyPond does.
- **Tab fret numbers are a little smaller.** The default is now 2.8 (it was 3.0): at 3.0 a
  number stood heavier than the note heads above it and all but touched the neighbouring
  strings. It is still larger than LilyPond's. `fonts { tab size 3 }` brings the old size back
  for one book.
- **A note just after a bar line no longer keeps room for an accidental that misses the bar
  line.** A sharp on a low F (below the staff) or a high one (above it) stands under or over
  the bar line, and LilyPond sets the note where it would set it with no accidental; Lily# put
  the accidental's whole width in front, about 1 staff space more. The bar line and the note
  are now kept apart as LilyPond keeps them, shape against shape.
- **Articulations on a tab staff sit where LilyPond puts them.** A turn, fermata, staccato or
  accent on a tab was set a fixed distance from the fret number, the stem or the staff edge,
  up to a staff space from LilyPond's place. It is now placed the way LilyPond places any
  script — clear of the stem that points its way and of the fret number, with its padding
  scaled by the tab's wider line spacing, and a staccato rounded into a space between strings.
- **A sloped tuplet bracket's ends and its gap for the number follow the slope.** The ends
  reached past the notes level and the line broke a fixed width around the number; both now
  run along the bracket as LilyPond draws it, and the gap is the number's width plus one staff
  space.
- **A tuplet bracket on a tab staff starts and ends at its stems.** The bracket's bounds were
  read with the notation staff's notehead geometry, so on a tab — where the stem stands at the
  fret digit's centre — each hook stood half a digit or more off the notes it bounds
  (bohemian-rhapsody.lys, score "tab2", bar 25). The bounds are now the tab stems' edges (or a
  digit's ink where the stem points away), the hooks reach 0.2 × the tab's line spacing past
  them and stand 0.7 × it tall, as LilyPond scales them by the TabStaff's `staff-space`, and
  the bracket takes the side the strings' stems point to. Its height is read off the tab too:
  the line stands LilyPond's padding (1.1) past the tab stems' tips and the fret digits,
  where it used to run through the stems of a down-stemmed triplet (bar 42 of the same score).
  A bracket around another tuplet now clears the inner one's bracket and number; a script
  under the bracket (a turn) is cleared; a covering beam on the bracket's side is followed;
  when the stems split evenly the side is LilyPond's (the head reaching deeper past the
  staff); and a beamed note counts its beam's direction. A tab triplet whose beam hides its
  bracket puts its number one padding off the beam, where it used to sit on it.
- **A whole-bar `R1` on a tab staff is one whole rest, hanging from the upper central
  string.** The tab drew the bar's own rest under the whole-bar symbol as well, and the symbol
  itself stood half a string high — its middle and staff positions were read in notation
  spaces on strings 1.5 apart, through the notation staff's line table — so a 4/4 bar showed
  what looked like a whole rest beside a half rest (bohemian-rhapsody.lys, score "tab", bars
  8–12). The symbol now takes the tab's own line spacing and string positions, as LilyPond's
  `church_rest` scales by the TabStaff's `staff-space`; the count of a longer run stands above
  the tab's top string, and its H-bar scales the same way.
- **An edit in a section the form plays again reaches every play in the preview.** Stepping a
  `chord(…)`'s shape (Ctrl+Shift+↑) in a section played six times redrew the first play's
  diagram and kept the other five; typing a note there did the same. The incremental render
  adopted its previous walk of the replayed section as if the edit lay past it — a replayed
  measure cites the form's position, its notes the section's — and now walks those plays
  again. A full render (`lysc`, the exports) was never affected.
- **The preview plays the score it shows.** With `score main "p2" { staff p2 }` picked, Play
  (and the audition keys) sounded every part of the file, p1 included; the request now names the
  picked score and the MIDI sounds that score's parts and form. The same rule reaches every
  `.mid`: a score's file (`song-p2.mid`, the preview's MIDI export, `lysc midi`) carries the
  parts that score engraves plus its bare MIDI-only rows (`click`), the way a `chords` row it
  does not place is already silent; a file with no `score` block still sounds every part. The
  timeline is untouched — a section the picked score's parts sit out still takes its bars — and
  the words of a part that does not sound leave with its notes. The capo a `chord(…)` sounds
  under is that score's too (`layout … chordDiagrams guitar capo N`); it was the first score's
  whichever score was written. The shape check (LYS1039) reads each score's capo the same way:
  `chord(Eb x32010)` in a book with a capo-3 score and an open one warns, since the open score
  sounds C — it used to read the first score's capo alone.
- **MusicXML says where the capo is.** Under `chordDiagrams … capo N` the `<frame>`s were
  the pressed shapes but the document never said so; every part that carries a frame now
  opens with `<staff-details><capo>N</capo></staff-details>`.
- **MusicXML keeps every part's bars aligned across the sections.** A part with no block
  for a played section now gets that section's bars as silence, under the section's meter
  and pickup, as the page and the `.ly` twin already did — its next section no longer
  follows its previous one directly — and a `chords` row over such a part keeps its
  symbols on those bars. A second part writing a section that states its own `time` now
  states it too, and no part repeats its clef at a section it did not change it in.
- **A note's `@text("…")` and `@mark("…")` reach MusicXML.** Both were dropped on export; the
  text is now a `<words>` direction at the note (below, or above with `.up`), the rehearsal
  mark a `<rehearsal>`. A text on a multi-measure rest stands on the run's first bar.
- **A chord row clears the raised "7" and the ♭ of the chord names under it.** The room a
  staff keeps above itself for its own `@chord` names was a flat cap height over the highest
  note anywhere in the system, so a `chords` row's finger numbers printed into a Cm⁷ below,
  and a high note in another bar pushed the row away for nothing. The room is now the names'
  own ink, measured where they stand.
- **A voice's side reaches its ties, slurs and half-ties under a written stem direction, and
  in a combined staff.** Inside `voice { } { }` a note with `@stemUp` / `@stemDown` lost the
  voice's direction for everything but the stem, so its `@laissezVibrer` / `@repeatTie`, tie
  and slur curved by pitch; on a `combinedStaff` the "one" and "two" voices never had it. They
  now follow `\voiceOne` / `\voiceTwo` as in LilyPond (the stem alone obeys the annotation).
- **The `.ly` twin's `voltaBracket N` counts the ending's own bars.** LilyPond's
  `VoltaBracket.musical-length` was written as N bars of the meter the ending opens in, so a
  `time` change inside the ending (or a bar shorter than its meter) ended the twin's bracket
  on a different bar from the page's. It is now the length of the first N bars themselves,
  summed across an ending of several sections.
- **The endings of a run a form-level `:|:` opens are endings to every reader.** In
  `form main { A :|: B [1. C] :| [2. D] }` the MIDI, MusicXML and the `.ly` twin already
  played and wrote C and D as the run's endings; the page played them so too but drew no
  bracket, and the checker warned (LYS6008) that no repeat opened them. The page now draws
  the brackets (a staffless score too, which also drew none of its form-level repeat bars),
  and the warning is kept for an ending nothing opened (`A :|: B :| A [1. B]`).
- **A staffless score draws the bracket of a `~` ending.** `|: A [1. ~D] :| [2. ~O]` in a
  score of chord or lyric rows only drew no ending: the tilde hides the section's label, not
  the bracket, as it has on a staff since 0.6.
- **A form ending's range or list — `[1-2. B]`, `[1,3. B]` — plays on the passes it names.**
  The MIDI played the first written ending on pass 1, the second on pass 2, and played the
  body as many times as there were endings, so `form main { |: A [1-2. B] :| [3. C] }` sounded
  A B A C (the same music written inline sounded A B A B A C). The tie carried along the played
  order and the split-bar exemption at a section boundary read the form the same way; all three
  now read the numbers, as the MusicXML `<ending number="1,2">` already did. The `.ly` twin
  writes such endings with their `\volta 1,2 { … }`, and Split Sections counts a `[1,3. B]`
  play twice. A pass past every number replays the last ending, as it always has inline
  (`|: A [1. B] :|*3 [2. C]` plays C on passes 2 and 3).

## 0.10.0

### Breaking changes

- **An ending's range, end shape and length are three separate settings.** The `]` ends an
  ending; it may be left off only right before a `:|` (`|: A [1. B C :| [2. D]` — the `:|`
  closes it, and its bracket now hooks). An **unclosed last ending is now a syntax error**
  ("Expected 'CloseBracket'"): `:| [2. C D E` used to hold C alone and draw an open
  bracket, with D E playing after the repeat. Write `[2. C -]` for that open look — `-]` ends
  an ending with a straight right end, `]` hooks it down — and move D E out of the brackets.
  The length is new: `layout { voltaBracket all|line|N }` (`all`, the default, covers the
  whole ending; `line` stops at the end of the system the bracket starts in; `N` covers its
  first N bars), and one ending overrides it with `[1. B C]@voltaBracket(2)`. A bracket cut
  short always ends straight. The `.ly` twin now draws what the page draws — a hooked last
  ending re-sets LilyPond's hook, `-]` zeroes it, N sets `VoltaBracket.musical-length`, `line`
  drops the later pieces — and MusicXML writes `<ending type="stop">` for a hook and
  `"discontinue"` for a straight end or at the cut (a closed last ending was always
  `"discontinue"` before). Completion and hover know the key, the annotation and `-]`.
- **The old form-ending spellings are gone.** `|: A [1. D] [2. O] :|` (the repeat bar after
  both endings) and the bracketless `:| 2. O` / `|: A | 1. D :| 2. O` were refused (LYS1010,
  LYS1011) but still built endings, so they kept rendering. They now get the ordinary
  errors — the first ending must be followed by its `:|` ("Expected 'RepeatEndBar'"), and a
  bare `2.` is a stray form item (LYS0030) — and nothing is engraved as an ending. Write
  `|: A [1. D] :| [2. O]`. LYS1010 and LYS1011 are retired.
- **Figured bass is written `@figuredBass(…)`.** The abbreviation `@fig(…)` told a reader
  nothing; the new name is the term itself and matches the `fonts { figuredBass … }` role.
  The figures are written as before (`c4@figuredBass(6 4)`). `@fig(6)` is now an unknown
  annotation — it warns and draws nothing.
- **A chord diagram is written `@diagram(x32010)`.** It was `@frame(…)`, MusicXML's element
  name, which no player uses; guitarists call it a chord diagram. The position string and
  `.down` are unchanged. `@frame(…)` is now an unknown annotation.
- **`fonts { }` keys are spelled as the source writes what they style.** `chordName` →
  `chord`, `fretFrame` → `diagram`, `fingering` → `finger`, `barNumber` → `barNumbers`,
  `partCombine` → `partCombineText`, `meter` → `time`, `tabFret` → `tab`. `lyricText` is
  gone: `lyrics` binds the syllables (with the stanza numbers), and `lyrics "X"  stanza "Y"`
  still sets the two apart. An old key is refused as unknown (LYS8004), and the message
  lists the keys.
- **`layout { marks stacked|beside }` is `layout { markTempo stacked|beside }`.** It
  arranges a boxed label and the metronome mark at the same bar; `marks` read like the
  `fonts` group of the same name. The old key is refused (LYS9101).
- **`@ho` and `@po` warn as unknown annotations.** They were retired before 0.3.0, but the
  checker still accepted them, so `c4@ho` compiled without a word and drew no H — nor did
  the `.ly` twin or MusicXML carry it. Write `@hammerOn` / `@pullOff`.
- **Names are case-sensitive.** Every annotation name and every `fonts` / `layout` /
  `paper` key (and the fonts words `as step size bold italic regular serif sans`) has one
  spelling: `@hammeron`, `@Staccato`, `@FiguredBass(6)` and `barnumbers` used to be read,
  and are now refused as unknown — nothing drawn or exported — with the right spelling in
  the message (`Names are case-sensitive: write '@hammerOn'.`).
- **A name of several words is camelCase, even where LilyPond's is not.** `@upbow`,
  `@downbow`, `@shortfermata`, `@longfermata` and `@reverseturn` are now `@upBow`,
  `@downBow`, `@shortFermata`, `@longFermata` and `@reverseTurn`, like `@laissezVibrer` and
  `@hammerOn` beside them. The old spellings are told the new one. The `.ly` twin still
  writes LilyPond's `\upbow`.
- **Value words are case-sensitive too.** The words inside an annotation's parentheses
  (`@notehead(triangle)`, `@bend(full)`, `@pluck(p)`, `@feather(right)`,
  `@arpeggio(bracket)`, the `x` / `o` of `@diagram(x32010)`, the `s` / `f` / `n` of
  `@figuredBass(6 s)`), paper size names (`size a4`) and units (`210mm`) are lowercase
  only; `@notehead(TRIANGLE)`, `size A4` and `210MM` are refused with the spelling to
  write. Free text (`@text("Dolce")`) and chord symbols (`@chord(Dm)`) keep their case.
- **`@chord`'s argument is read as words: `@chord(C 7)` is C followed by a shape, not C7.**
  The words after the symbol are its chord diagram's shapes (below), so a space no longer joins
  the symbol back together — write `@chord(C7)`. `@chord(C 7)` names C and warns (LYS1038) that
  `7` is a shape no tuning has strings for; `@chord(C m7)` warns that `m7` is neither a shape
  nor a tuning. No book in the repository or the test corpora wrote a spaced `@chord(…)`.

### Chord diagrams

- **A chord whose shape is written draws a chord diagram under its name**: `c4@chord(Cm7 x3x546)`
  on a note, `F(133211)` in a `chords` row (over a staff, or on a lead sheet with no staff),
  `@chord(x32010)` (the name derived from its notes) — between the name and the staff, side by
  side, with the row's spacing and the bars widened for them. A name alone (`@chord(G)`, a row's
  `G`) draws none. A shape is one character per string from the low string (`x` muted, `o` or
  `0` open, a digit the fret); it goes to the tuning with as many strings, so one chord can
  carry several: `F(133211 2010)`; a tuning word binds a shape by name when two tunings have
  the same string count: `F(guitar 133211 guitardropd 333211)`. `@diagram(…)` is unchanged and
  always draws.
- **Frets 10–15: a shape writes a two-digit fret with a `-` on each side** — `8xx88-11`,
  `xx-10-12-13-11`, `8-10-10-888`: `@chord(Cm xx-10-12-13-11)`, `@chord(8-10-10-888)` (named
  from its frets), `Cm(8xx88-11)`, `@diagram(x-15-13-12-13-x)`. A shape holding `-` is read in
  segments (the parts between the dashes): exactly two digits are ONE fret, 10–15; any other
  segment is one character per string — so the chord-chart spelling with a `-` between every
  string reads the same (`x-x-10-12-13-11`, `F(1-3-3-2-1-1 2-0-1-0)`). Frets 10, 9, 9 are
  `10-9-9`: a `99` segment is fret 99 and `09` no fret, and both warn naming the split. A shape
  routes by its string count (`8xx88-11` is six); one without `-` is one character per string,
  as before. Lower case only; a leading, trailing or doubled `-`, a fret above 15 and an
  upper-case shape warn (LYS1038 / the case fix), naming the fix. The page, the twin (terse
  markup and `FretBoards` tables) and MusicXML carry the two-digit frets. The editor's step now
  walks shapes at frets 10–15 too (it used to skip them) and writes a `-` only around the
  two-digit frets (and between two lone single digits: `10-9-9`), and only when a fret needs it.
- **The diagram's tuning** is the score's `layout { chordDiagrams TUNING }` — a tuning word,
  the ones a tab's `tuning` takes (`guitar`, `ukulele`, `mandolin`, `guitardropd`, …) — else
  the instrument of the part when it is fretted (the part an `@chord`'s note is in; for a row,
  the staff it stands directly above), else the guitar. `chordDiagrams none` draws no diagram
  at all, so one source makes a piano score and a guitar score, or a guitar score and a
  ukulele score.
- **`chordDiagrams all` draws a diagram for EVERY chord.** The scope word `all`, after the
  tuning (`chordDiagrams guitar all`, `chordDiagrams ukulele all`) or alone (`chordDiagrams all`:
  the tuning as when unset), makes every chord name in the score draw one — the `chords` rows'
  entries and every `@chord`, a bare `@chord` by the name it derives: the shape written for the
  tuning, else the usual shape (below). A chord with no shape at all on the tuning (C13 on the
  ukulele) draws none and warns once per chord and tuning (write its shape). `none all`, `all
  guitar` (the tuning comes first) and a word written twice are errors. Without `all`, only
  written shapes draw, as before. The twin writes a `FretBoards` entry for every chord of such a
  score (one-shape tables, so LilyPond draws exactly the page's shape) and the `@chord` markup
  for every name; MusicXML a `<frame>` for every drawn diagram.
- **A shape table in the layout lists the chords that draw.** After the `chordDiagrams` words,
  a table in braces — `layout { chordDiagrams guitar { Cm7 x35343  G  section Chorus { C x35553
  } } }` — names the chords that draw a diagram wherever they are named (a `chords` row, an
  `@chord`, a bare `@chord` by the name it derives) and the shape each draws, written as a row
  writes shapes after its symbol (`F 133211 2010`, `F guitar 133211 ukulele 2010`); a name
  alone draws the usual shape. A `section NAME { … }` block's entries apply to the chords
  written in that section (an `@chord`'s note, a row's bar, a by-part row's inner section), the
  rest to the whole score. Strongest first: the shape written at the chord, the section's entry,
  the song's, then — under `all` — the usual shape. The table follows `all` (`chordDiagrams all
  { F xx3211 }`) or stands alone (`chordDiagrams { C }`); `none` takes none. A symbol that is no
  chord, a bad shape, a shape before any symbol and a chord listed twice (the last wins) are
  warnings and the rest of the table stands; a section nothing declares warns; a table shape
  that disagrees with its chord is LYS1039; a chord listed alone with no shape on the tuning
  warns as in an `all` score. The twin's `FretBoards` context now appears under a row when some
  entry DRAWS (written or listed) and is left out when none does — a row with a written shape
  whose symbol is a degree or does not parse used to get a context of silent slots; MusicXML
  nests the listed shape's `<frame>`.
- **A capo: `chordDiagrams guitar capo 3`.** The music still writes the sounding chords (`Eb`,
  `@chord(Eb)`), and everything a player reads follows the capo: every shape is the shape
  PRESSED above it (`Eb(x32010)` is the C shape, and LYS1039 checks it against the pressed
  chord; the usual shape is the pressed chord's; the table's shapes are pressed shapes); the
  printed name is the pressed chord's — `C` for `Eb`, `G` for `Bb` — spelled in the key that
  many semitones below the key at the bar (in E major at capo 3 a sounding `G#m` prints `Fm`);
  "Capo 3" stands at the score's head on the header's instrument line; a `chord(Eb x32010)`
  item sounds three semitones higher. `capo 0`, a fret above 11, `none capo 3` and `all capo 3`
  (the capo comes first) are errors. New key **`chordNames shape | sounding | both`**: what a
  name shows under the capo — the pressed chord's (default), the sounding chord's, or both,
  `E♭m7 (Cm7)`, each name with its own raised quality. The `.ly` twin writes the pressed chords
  into `\chordmode` and `instrument = "Capo 3"` in its `\header` (under `sounding` the sounding
  chords; `both` it cannot spell, and warns); MusicXML's `<harmony>` stays the sounding chord,
  its `<frame>` the pressed shape; the MIDI plays the sounding music.
- **The chord list: `layout { chordList true }`.** Every chord the score names — its `chords`
  rows and every `@chord` — once, in order of first appearance, at the head of the score under
  the title, each as the name the score prints over the diagram it draws there (a chord that
  draws none in the score shows its usual shape; `chordDiagrams none` lists the names alone;
  under a capo the pressed names and shapes). The cells stand in the fewest rows that fit the
  line with as nearly equal counts as those rows allow (16 chords where 12 fit a row make 8 +
  8), each row centred on the page. The `.ly` twin writes the rows as `\markup` lines of
  `\center-column { "NAME" \fret-diagram-terse … }` before the score.
- **The ukulele's shapes beyond LilyPond's table.** Lily#'s order now lists shapes on the
  re-entrant tunings too (the ukulele's high G, a banjo's drone) — the same rules less "the
  lowest note is the root", which the lowest string cannot promise there. Measured: with that,
  the order opens on LilyPond's own ukulele shape for every chord tried (C `0003` of 39, Am
  `2000` of 38, F `2010` of 23, G7 `0212` of 19). So a chord the ukulele table lacks now has a
  usual shape (Cmaj9 `4203`), `Ctrl+Shift+Up`/`Down` steps on a ukulele part, and the hover
  counts the order there; a chord no rule can voice on four strings (C13) still has none.
- **Warnings (LYS1038)** about written shapes: a shape of the wrong length, a word that is
  neither a shape nor a tuning, two unnamed shapes of one length, a tuning given two shapes; a
  symbol-less `@chord` whose shape is miswritten (`@chord(x3a010)`) now gets that warning rather
  than "unknown annotation". A name with no shape is not warned about (save in a
  `chordDiagrams … all` score, above).
- **A written shape is checked against its symbol (LYS1039).** `@chord(C x02210)` warns
  *'x02210' sounds A C E, which is Am, not C (A is not a tone of C) - write `@chord(Am x02210)` or
  another shape*; `@chord(C7 x3201x)` *lacks B♭ (the 7th) - fret B♭ or write another shape* —
  one warning per shape listing every problem, in `@chord` and in rows, on the tuning each score
  routes the shape to (a shape no score uses is not checked). Two rules: only chord tones (for
  X/Y, plus Y), and every tone but the root and the perfect fifth (for X/Y, a Y that is
  neither). The bass is not checked — an inversion is an ordinary shape. A symbol-less
  `@chord(x32010)`, `@diagram` and a Roman degree in a row are not checked.
- **Nine of LilyPond's predefined shapes are left out** of Lily#'s tables because they would
  warn — seven sound a note outside their chord (guitar D♯m/E♭m `xx4341`, Faug `xx1443`, Baug
  `x3200x`; ukulele Bsus2 `5122`; mandolin C♯aug/D♭aug `x630`), two lack the diminished fifth
  (mandolin C♯dim7/D♭dim7 `3210`, only B♭ and E). Those chords take the first shape of Lily#'s
  order instead (the ukulele's Bsus2 has no usual shape), on the page and in the `.ly` twin.
  Every other predefined shape passes the check.
- **The editor writes the shapes** (see the VS Code extension's changelog): `Ctrl+Shift+Up` on
  a chord adds its usual shape — LilyPond's predefined one (the guitar's 136 and 17 ninth
  chords, the ukulele's 306, the mandolin's 204, less the nine above: C `x32010`, F `133211`, Cm7 `x35343`; ukulele
  C `0003`), else the first of Lily#'s order (at least three strings, chord tones only, the
  root lowest, a span of four frets, four fingers — *Chord Diagrams* in the syntax reference).
- **A diagram reaching past the 4th fret is shifted as LilyPond shifts it.** `x35343` is drawn
  from the 3rd fret with a `3fr` label; the grid used to stay at the nut and drop its 5th-fret
  dots. A shape spanning five frets draws five rows.
- **The twin and MusicXML carry them**: under a `chords` row with a written shape the `.ly`
  twin writes a `FretBoards` context over the same chord music (each written shape as a
  one-shape table, a silent slot for every chord without one, `stringTunings` for a tuning
  other than the guitar's); an `@chord`'s diagram is the note's `\fret-diagram-terse`, under
  the name.
  MusicXML nests an `@chord`'s `<frame>` — with `<first-fret>` when shifted — in its
  `<harmony>` (MusicXML does not export `chords` rows yet). The MIDI is unchanged.
- **`chord(SYMBOL SHAPE)` writes a shape's notes.** `chord(C x32013)1` is a chord of each
  string's open pitch plus its fret — C3 E3 G3 C4 G4 on a guitar — on the tuning of the part
  that plays it (its fretted instrument, else the guitar), every note with its string number so
  a `tab` shows the shape. The pitches are absolute (octave marks after the `)` are an error,
  LYS0035) and written the way the part writes a sounding pitch (a guitar part an octave up);
  the note after it reads its lowest note. It takes a chord's tail (duration, dots, ties,
  slurs, beams, scripts, dynamics, tuplets, grace). Chord tones are spelled from the symbol
  (Cm7's E♭ and B♭). It draws no name itself; a bare `@chord` on it names the item and draws
  its shape. The shape is required: `chord(C)` warns (LYS1040) and keeps its time as a spacer.
  The MIDI plays it, MusicXML writes each note's `<string>`, the `.ly` twin writes the chord
  out with `\5`…`\1`. `chord` is now reserved in music — a phrase cannot be named it (none in
  the repo's or the Lab corpora's 1,206 books was).

### Editor

- **Split Sections to Match a Part.** When one part of a file grouped by part has cut a
  section into several (`vn1: section A` of 16 bars + `section B` of 121) while the others
  still write the passage in one `section A` of 137 — the "not the same length everywhere"
  warning (LYS2007) — the new editor command, also that warning's quick fix, cuts the other
  parts' `A` (and the section's chord rows and lyrics tracks) at the same bars into the same
  sections and makes every form play `A B` where it played `A`, inside repeats too. When two
  parts subdivide the section differently it asks which to follow. It carries on to every
  section still split differently — a part holding several of the followed part's sections in
  one (a double bass with all of `A`…`H` in `A`) is cut too, from whichever warning it was
  started — and refuses the whole plan if any part of it is refused, so no split that leaves
  a section long in one part is offered; anything still not the same length is named. At each cut the new
  section's first note gets the octave marks and the note value the section boundary would
  otherwise reset, and the meter, key and clef in force are restated. The rewrite is compiled
  and checked before it is offered — every part it cuts sounds exactly as before (MIDI, part
  by part) and writes as many bars, the warning is gone, no error is new — and one
  confirmation shows the plan (*Follow vn1: A 16 + B 121 bars. Split A in vn2, va, vc and cb
  after bar 16 → A, B. Form main: A → A B.*). A slur, phrasing slur, tie or hairpin across a
  cut is kept — carried into the new section, which every form plays next — unless it is still
  open at that section's end. A manual beam, a pedal or other span across a cut, a cut that
  falls mid-bar, or the section played as a repeat ending is reported with where, and nothing
  changes. A file grouped by section is not supported yet (regroup it by part first).
- **Typing aids: a digit typed on a note, rest, chord or slash note always leaves a valid
  duration** (1 2 4 8 16 32 64 128). It extends the digits there only when that makes a
  duration (`c1|` + `6` → `c16`) and replaces them otherwise: `c1|` + `2` is now `c2`, no
  longer `c12` (a 128th is pasted, typed with the aids off, or finished by typing `8` after a
  `12`). A `3` or `6` that extends into nothing completes to 32 or 64 (`c4|` + `6` → `c64`).
  `5`, `7`, `9` and `0` leave the note unchanged, with a status-bar hint, where they used to
  write `c45`. Slash notes take the aids too (`/4|` + `8` → `/8`, was `/48`). With several
  cursors, an octave mark, digit, dot, `\` or `@` is applied at each cursor on its own note,
  in one undo step. A new setting, `lilysharp.typingAids.enabled` (default on), turns every
  typing aid off.

### Form endings

- **An ending may hold several sections.** `form main { |: A [1. B C] :| [2. D] }` plays
  A B C, then A D: the sections play in order under one bracket, which spans all of them.
  Each is written as in the form body (`[1. ~B C']`), ranges and lists stay (`[1-2. B C]`),
  and the MIDI, MusicXML (one `<ending>` from the first section to the last) and the
  LilyPond twin (one `\alternative` branch) follow. A slur may run from one section of an
  ending into the next. Without its `]` an ending runs up to the `:|` after it (see the
  breaking change on unclosed endings above). Split Sections now splits a section
  played as an ending (`[1. A]` → `[1. A B]`) instead of refusing. An undeclared section
  named in an ending is now reported as undefined (it was dropped in silence).
- **A repeat needs a body.** `|: [1. B] :| [2. C]` (nothing before the first ending),
  `|: :|` and an empty run after `:|:` are errors (**LYS1041**) — they compiled in silence.

### Spans across a section boundary

- **A slur, phrasing slur, tie or hairpin may run from one section into the next.** One still
  open when a section ends is carried into the section the form plays next and must end there
  (`section C { … f( || } section D { g4) … }`). It is checked per form, per part and per
  play, in every form a score plays — so `form main { C D C E }` carries C's slur into D the
  first time and into E the second — and a span that breaks the rule draws nothing (a hairpin
  is cut at its own section's end) and is reported, **LYS4023**: carried in and not ended in
  that next section, a close at a section's start with nothing carried in, or carried into a
  section the part plays nothing in (warnings); a slur, phrasing slur or hairpin carried over a
  repeat sign, into or out of a volta ending, or over a jump mark (an error). Until now such a
  span was paired silently in printed order, over whole sections and repeats, and a reordered
  form drew it between the wrong notes. The running state a section starts from (octaves, note
  value, meter, key, clef, overrides) still resets at the boundary.
- **A tie may cross any repeat sign or ending.** It is carried to the first note of every
  section PLAYED after its own — the order the MIDI plays: the body again at each pass, that
  pass's ending, what follows the block — and each such note must repeat the tied pitch
  (LYS4007 otherwise). Where the section played next is also printed next the tie is an arc, as
  before; where it is not (back to `|:`, into a later ending) the tied note gets a hanging tie
  and the target an automatic repeat tie — drawn once, and not doubled where `@repeatTie` is
  written. The MIDI sustains the note on the passes the tie is carried on, MusicXML writes the
  stop on every note it reaches, and the LilyPond twin writes `\repeatTie`.
- **Other scores' forms are checked.** An unpaired slur, phrasing slur or tie in a form only a
  second score plays is now reported too, naming the form (`(in form 'other')`); only the first
  score's form was checked before.

### Fixes

- **A tuplet — and everything else tied to a bar — in a lower voice of a later bar lands
  in its own bar.** In
  `voice { … } { tuplet 3/2 { … } … }` written anywhere but the first bar, the tuplet in voice
  2 (or 3, …) drew no bracket, and a `3` bracket appeared under the same voice's notes in an
  earlier bar — the bracket was counted from the start of the `voice` block instead of the
  start of the piece. The same miscount put everything else written in those voices that
  belongs to a bar in an earlier bar: a `<< >>` group's automatic bracket, dynamic, chord name
  and articulations; an `override` / `once override` / `revert` (so a colour set in bar 2's
  lower voice coloured bar 1's too); a `tempo` change; a `segno` / `coda` / `fine` and the
  other navigation marks; an inline volta `[1. … ]`; and the signs of `repeat percent`. The
  MIDI, the MusicXML `<time-modification>`/`<tuplet>` and the `.ly` twin's `\tuplet` were
  already right.
- **The MusicXML no longer adds an empty bar after `voice { … } { … } |`.** The bar line
  after a `voice` block was read as a second, empty bar, so each such bar was followed by a
  whole-bar rest (a two-bar piece exported four measures). A `||`, `:|` or `|.` written there
  now marks the block's last bar; `voice { … } { … } | |` still writes one empty bar.

- **A tie into the next section sounds and exports as one note in a book of several parts.**
  The MIDI kept one tie memory for the whole score, and every other part's block of the section
  overwrote it, so `c~ ||` into the next section's `c` played twice; the MusicXML forgot the
  open tie at every section boundary and wrote a `<tie type="start">` with no stop. The page
  drew the tie all along.

- **A section label, mark or volta bracket stands clear of a repeat tie or hanging tie.** A
  half-tie (`@repeatTie`, `@laissezVibrer`, and the automatic repeat tie a tie carried over a
  repeat draws) was in no vertical skyline, so the label at a second ending or at a section
  opened by `@repeatTie` was drawn on top of the tie. It is now inside-staff ink like any tie,
  as in LilyPond, and what stands above the staff is placed over it.

- **Repeat ties and hanging ties draw on every staff and in every voice.** `@laissezVibrer`,
  `@repeatTie` and the automatic repeat tie of a tie carried over a repeat were drawn only in
  the first voice of the first staff: in a second part, a piano's lower staff or a lower voice
  the room was kept but no tie was drawn. A lower voice's half-tie now curves down and an upper
  voice's up, like its ordinary ties (a written `.up`/`.down` still decides). A tab staff draws
  none, as in LilyPond (a tab used to draw one when it was the score's first staff). The
  MusicXML now writes them too, in every part and voice: `@laissezVibrer` as
  `<tied type="let-ring"/>` (on every note of a chord that carries it), `@repeatTie` as a tie
  stop; neither was exported before.

- **An `@chord` on a rest or a spacer draws.** `r1@chord(C x32013)`, `s1@chord(G)` drew
  nothing — neither the name nor the diagram, and said nothing — while `r1@diagram(…)` drew. A
  chord symbol belongs to the beat, not to a note: on a rest, a spacer or a multi-measure rest
  it now draws exactly as on a note (the name at that moment, the diagram under it by the usual
  rules), in the `.ly` twin's chord names and as a MusicXML `<harmony>` before the rest. A bare
  `@chord` there has no notes to name: it warns (LYS1020), naming the fix — write the name.

- **"Did you mean …?" is offered only for a close typo.** An unknown annotation is compared
  with the known names allowing a third of its length in edits (at most two; a swap of two
  adjacent letters is one), and a one- or two-letter name gets a suggestion only for a swapped
  pair (`@fs` → `@sf`). `c4@ho` said *did you mean `'@sf'`?*; it now says only that `@ho` is
  unknown. `@glisando`, `@acent` and `@tenuot` are still pointed at `@glissando`, `@accent`
  and `@tenuto`.
- **The stray-dot error no longer names an old annotation spelling.** `c4@finger.3` gets the
  ordinary *This '.' belongs to nothing* (LYS0023) and `@finger`'s own *takes its argument in
  parentheses*; the dot message used to add *write `@finger(3)` and `@chord(c)`, not `@finger.3`
  and `@chord.c`*, a hint for an older Lily# spelling.

## 0.9.0

### Breaking changes

- **`lysc` names its outputs for the book and writes every score.** `lysc svg song.lys`
  writes `song.svg` for the main score and `song-<alias>.svg` for each other one
  (`score main "tab"` → `song-tab.svg`), and so do `pdf`, `png`, `midi`, `xml` and `ly`.
  It used to write only the first score, and `pdf`/`png` could not write the others at all
  — 92 of 332 bass books declare two to four scores. `-d <folder>` chooses where they go
  (default: the input's folder, made if missing); `--score <name>` still writes one, under
  the same fixed name. **`-o/--output`, the output argument and `--all` are gone**, so a
  file can no longer be given a name that says nothing about its book; an old script that
  uses them is told what to write instead. In a `--batch` list the TAB column now names a
  folder, and `-d` applies to the whole batch. `import` writes `<input>.lys` the same way.
  Two scores that would get one name (two unlabelled `score main`) are refused rather than
  written over each other.
- **In relative octaves, the note after a chord or an arpeggio reads the chord.** 0.8.0 let
  a chord pass through the chain, so the note after it was relative to the note *before*
  the chord: in `g1 | <c e g>1 | <f a c>1`, rewriting the `g1` as `f1` moved the second
  chord an octave while the first stayed put. The chord now hands on its anchor — the first
  member's bare letter (a mark on that member moves only that note), or the tonic for a
  degrees-only chord — shifted by any mark after the `>`, as it did before 0.8.0. A note right after a chord or `<< >>` can therefore land an octave away from where
  0.8.0 put it; nothing warns, so check such spots by ear or by the page. MIDI, MusicXML and
  the LilyPond twin follow the same rule.

### Engraving

- **A numbers-only tab is spaced by its hidden stems, as in LilyPond.** LilyPond's default
  tab draws no stems, but they are still there, zero-length, and they still take part in
  the optical spacing corrections from a half note up: a quarter moving to a higher string
  gets a quarter staff space more room, one moving lower a quarter less, and the gaps into
  and out of a bar line shift by up to 0.05. Lily# gave those stems nothing, which left
  every staff + tab bar end 0.02 short of LilyPond. Of 332 bass books 194 move by a few
  hundredths; none breaks its lines differently.

- **The first note after a bar line gets LilyPond's room when the staves differ.** LilyPond
  gives a down stem just after a bar line a little extra room, and it works this out once
  for each staff, measuring every staff's first notes against that staff's bar line before
  averaging the results. Lily# measured each staff's own notes only, so a staff + tab bar
  that opened on a down stem stood up to 0.014 too wide, and on a system opening with a
  repeat sign a down stem on one staff earned only half its room. Of 332 bass books 142
  move by hundredths; none breaks its lines differently.

- **A tab chord is spaced by the fret on the stem's far side, as in LilyPond.** A chord
  pairing a two-digit fret with a one-digit one took the wider fret's room after it; LilyPond
  reads the fret opposite the stem, so such a chord could stand up to half a staff space too
  far from the next note. No book in the repository or corpora changes.

- **Fret diagrams are LilyPond's size, stand side by side, and can be resized.** A chord
  diagram used to be drawn at about half LilyPond's size and was hard to read. It now has
  one staff space between strings and between frets, as in LilyPond. `fonts { fretFrame
  step ±n }` scales the whole diagram: `step +6` doubles it. Neighbouring diagrams no
  longer overprint each other. They sit side by side, and a bar too narrow for them gets
  wider. The `.ly` export writes the same size and spacing.

- **A fret diagram stands over its chord.** `@frame(…)` took the side opposite the stem
  like a staccato, so a low chord's diagram hung under the staff; it is above now, and
  `@frame(…).down` puts it below.

- **A note takes one dynamic.** In `c4@f@sfz` only the `f` is printed now, and the `sfz`
  warns (LYS4022) — LilyPond keeps the first of two as well. The page used to stack both.
  No book in the repository or corpora writes two.

- **An ottava that starts or stops inside a bar covers exactly the notes it spans.** An
  `@!ottava` on the last note of a bar used to leave the whole bar at written pitch and
  end the bracket at the bar before; an `@ottava` in the middle of a bar moved the notes
  before it too. Now, as in LilyPond, the octavation begins and ends at the note, and a
  bracket that stops inside a bar ends just after the last note it covers. 3 books in the
  repository change, among them the website's spanner example.

- **A beam runs across a clef or key change, and clears it.** As in LilyPond, eighths on
  both sides of a mid-measure `clef` or `key` are beamed together, and the beam is placed
  clear of the new clef or signature; Lily# used to break the beam in two at the change.
  2 books in the repository change (LilyPond's own loose-column regression input, whose
  beam now matches LilyPond's to the hundredth).

- **A key change in a score of drum or tab staves alone takes no room.** Neither staff
  prints a key signature, as in LilyPond, but the change still pushed the next bar's notes
  up to eight staff spaces right. Beside a pitched staff it keeps the room that staff's
  signature needs. No book in the repository or corpora changes.

- **The room a fermata or ornament takes in the note spacing is the room LilyPond gives
  it.** A lower voice's fermata was reserved on voice 1's note with the same number, above
  the staff, and a beamed note's fermata was reserved beside its own stem rather than above
  the beam's reach — each could push the next note 0.47 staff spaces right where LilyPond
  does not, and a lower voice's grace note 0.37 left. No book in the repository or corpora
  changes.

- **In a `voice { } { }` span every articulation follows its voice.** Voice 1's marks go
  above and voice 2's below, whatever the mark's own habit — as LilyPond's `\voiceOne` /
  `\voiceTwo` set them; an explicit `.up` / `.down` still wins. Voice 1's staccato and
  accent used to sit between the voices, voice 2's fermata, trill and bow marks stood over
  voice 1, and a drum kit's closed hi-hat `+` in the lower voice landed on the cymbal
  above. Of 94 books with a voice span, 1 changes (one snapshot).

- **A drum staff prints no key signature.** LilyPond's DrumStaff has no key engraver, as a
  tab staff has none; Lily# excluded only the tab staff, so a keyed score printed its
  signature — and its key changes — on the drum staff of every system, and a drum-only
  score reserved room for one.

- **A pedal bracket that crosses a line break is drawn on both lines.** The whole bracket
  was drawn on the line it starts on, with the release read from the next line's
  coordinates: a stub two staff spaces long closed by a hook, and nothing on the next
  line. Now, as in LilyPond, it runs hook-less to the end of the line and continues from
  the start of the next one, and a pedal change on the first note of a line is notched
  there. Of the 25 books with pedals in the repository and corpora, 13 change (the
  nocturne sample among them); no snapshot does.

- **A pedal written on a member of a `<< >>` group lands on that member.** Every member's
  mark was anchored at the start of its bar, so a pedal change on the third group of a
  12/8 bar landed on beat one and the bracket lost whole bars.

- **A slur may open right after `@ottava`.** `e8@ottava( d c b)` read the slur's whole run,
  its `@!ottava` included, as `@ottava`'s argument, and the notes vanished from the bar.
  For the names whose argument is optional (`@ottava`, `@quindicesima`, `@arpeggio`, a bare
  `@chord`) a `(` followed by a space now opens the slur; the argument is still written
  against the parenthesis (`@ottava(bassa)`).

- **The swing equation is LilyPond's.** `tempo 122 swing` drew two beamed eighths "=" a
  beamed dotted eighth and eighth under a "3" — a figure that is not a triplet — at a
  small size of its own. It now draws what LilyPond's `\rhythm { 8[ 8] } = \rhythm
  { \tuplet 3/2 { 4 8 } }` draws: a quarter and a flagged eighth under a tuplet bracket,
  at `\rhythm`'s size, measured from LilyPond to 0.01 staff space (`swing 16`:
  `16[ 16] = \tuplet 3/2 { 8 16 }`). The bracket rises above the metronome mark, so the
  mark is spaced a little higher, as LilyPond's is. **`tempo swing` with no number now
  prints the equation alone** (it printed nothing), and after a marking with no number
  (`tempo "Medium" shuffle`) it follows the marking. A swung value other than 8 or 16
  (`swing 4`) is reported, LYS0034. The LilyPond twin writes the same `\rhythm` markup.

- **Section labels and rehearsal marks are set in the regular weight, not bold**, and a
  label with a descender ("Bridge") keeps half the gap under it and has as much frame
  above its capitals as below its baseline, so its letters sit centred in the frame
  with the descender hanging into the lower half. Regular is also what the LilyPond twin draws; the section-label
  page ledger point moves to within 0.0001 of LilyPond. A score's `fonts { mark … }` style
  still wins. 236 snapshots change (the labels only; no book changes its systems).

- **A section label's frame stands the same distance off the text on all four sides.** The
  frame's height wrapped the text's ink but its width wrapped the advance, so the side
  margins also carried the letters' side bearings and read wider than the top and bottom
  ones. Both now wrap the ink, and the text is centred by its ink. Rehearsal-mark boxes
  follow the same rule. A deliberate departure from LilyPond, whose box takes a text's
  width from the advance. 236 snapshots change (the frames, and what is spaced against
  them); no book changes its number of systems.

- **A chords row no longer drops "D.S. al Coda" under the system.** A jump text (and any
  below-staff mark) under a book with chord names hung the chord row's depth — about 5.4
  staff spaces — further below the bottom staff than LilyPond places it. The system's
  bottom and the lyric lines are now measured from the same staff the mark is.

- **`to coda` is drawn "To 𝄌" again, clear of the next section's label.** The departure had
  been the bare coda sign, as LilyPond's `\codaMark` draws it, which read as the coda itself.
  It now stands 1.0 staff space left of the label's box, whatever the label's width; it used
  to stand a fixed 4.0 left of the label's centre, so a wide label like "Bridge" covered it.
  The sign no longer overlaps the "o" of "To": it stands 0.3 staff space past the word
  (not a whole word space), its centre on the middle of the word's ink, and at the same
  size as the coda sign at the arrival (it was drawn at 0.8 of it). The `.ly` export writes the words again.

- **A beamed grace group on a lower staff stays on its heads.** Every system is spaced against
  its own staves, so a lower staff stands at a different depth below the system top from one
  system to the next; the grace's beam and its stems were drawn at ONE score-wide depth while
  the heads followed their system, so on the other systems the beam floated above or below the
  heads, further the more that system's spacing differed. The grace now reads its own system's
  staff. Of 942 books, 1 changes (its grace beams only).

- **The first system is indented as LilyPond indents it — 15 mm — whether or not a staff
  names an instrument.** Lily# used to indent only a score whose staves carried names and
  set every other first system flush left, so every nameless book's first line differed from
  LilyPond's. A `paper { indent … }` is honoured as written (0 included), and `size` scales
  the indent with the side margins, as LilyPond's `set-paper-size` does. Every nameless book
  moves its first system right by 8.54 staff spaces (213 snapshots; no snapshot changes its
  number of systems).

- **A natural clears a down stem.** LilyPond places accidentals against the note heads AND
  their stems; a down stem reaches below its head, where a natural's lower-right stroke meets
  it, so a natural on a stem-down note stands 0.0117 staff space further left. Flats, sharps
  and the doubles are unaffected. Among the LilyPond twins, *Universe* now breaks into the
  same 33 systems.

- **Line breaking prices a line's edges.** A line that opens on a meter or key change
  engraves it in its prefix, and the line before it prints the courtesy signatures after its
  last bar line; a score's first line is indented for its instrument names. The line breaker
  now reserves all three, as the layout does, so it no longer packs a line the layout must
  squeeze harder than it priced.

- **A tab staff's notes are spaced as LilyPond spaces them.** LilyPond takes one spacing
  wish per voice and averages them, a TabVoice's included, and a tab voice's wish reads its
  fret digit where a staff's reads a notehead — with no stem correction when the tab prints
  numbers only. Lily# priced the tab voice as a copy of the staff's, so a staff+tab system
  was spaced as the staff alone: 0.29 staff space wide on the first sixteenth of a dotted
  pair, 0.23 before the bar line. The tab's wish now reads LilyPond's own digit (the size
  the digits are drawn at is unchanged, and still keeps them apart), and on a measured bass
  line every gap between notes matches LilyPond to four places. Every book with a tab moves
  a little — 276 of 942 in the sweep, 37 snapshots; against the LilyPond twins of the tab
  corpus, 419 of 457 scores now break into systems the same way (413 before), and the
  three tab-slur geometry points recorded as caused by the digit size are exact.

- **A dotted eighth that starts off the beat is not beamed to the eighth after the beat.**
  LilyPond asks whether an automatic beam ends at a new note twice — first with the shortest
  note the beam held before it, then with the new note counted — and the first question can
  close it: in 4/4 a lone dotted eighth has no beaming exception, so the beat ends the beam,
  and `r16 g8. g8` keeps both flags. Lily# asked only the second question and joined them
  over the beat. 9 of 942 books in the sweep change; none of the snapshots does.

- **An accidental makes room only where its own ink reaches.** Spacing pads each note
  column's outline by a small margin above and below, as LilyPond does, but LilyPond adds the
  accidentals afterwards from their bare shapes; Lily# padded them with the rest, so a natural
  held its neighbour away even when it stood clear of that neighbour's head. A dotted-eighth
  bass line in Universe now compresses to within 0.012 of LilyPond's width where it was 0.14
  wide. 42 of 942 books in the sweep move slightly; 2 snapshots.

### MIDI, MusicXML and the LilyPond twin

- **An instrument named with a display label keeps its preset in the MIDI.** For
  `instrument bass5 "bass"` the MIDI read the value as one unknown preset, `bass5"bass"`, so
  it played the part without the bass's octave-down sound, and in relative mode from middle
  C's anchor instead of the preset's: an octave away from the page. It now plays like
  `instrument bass5`. One of the 332 bass books writes an instrument this way.

- **An octave-clef staff stands where the page does in the twin.** Under `treble_8` Lily#
  draws `g` where treble draws it and it sounds an octave down; the twin handed LilyPond
  the written pitch, which LilyPond's `treble_8` then drew an octave higher. The staff now
  gets the sounding pitch, as the tab already did. 22 books use an octave clef.

- **Fret diagrams reach the twin** as `\fret-diagram-terse` markups, over the chord (a
  chord member's diagram belongs to the chord there — LilyPond takes no text script on one
  note head).

- **The LilyPond twin reads `tab bass as full` as the tab of part `bass`.** It took the
  first plain name after `tab` — and `bass` reads as a clef word — so it wrote a tab staff
  of a part called `full`, in guitar tuning, with the road-map marks piled on one moment.
  2 books in the repository and corpora wrote their tab that way.

- **A chord row's bars in the twin follow the music's meter.** A chord row under a `time
  7/8` bar was written as a whole 4/4 bar, and LilyPond's bar check failed there.

- **A dynamic's `.up` / `.down` reaches the twin** as LilyPond's `^` / `_`.

- **A pedal change is written as the pedal again.** A second `@sustain` while the pedal is
  down already engraved as a pedal change; it is now the documented spelling (`g4@sustain`),
  with `@!sustain@sustain` kept as the same thing written out. The LilyPond twin writes it
  as `\sustainOff\sustainOn` — a bare second `\sustainOn` drew no notch in LilyPond's
  bracket — and likewise for `@sostenuto` and `@unaCorda`. The nocturne sample uses it.

- **No false warning after a phrase reference in `octave absolute`.** The export warned that
  "a note follows the phrase reference … check that stretch by hand", which is a relative-
  mode difference; in absolute mode the reference is inlined and the stretch is exact.

- **A keyed book with a drum part exports a twin LilyPond accepts.** The drum part's
  `\drummode` block carried `\key f \major`, where LilyPond reads the tonic as a drum name
  and refuses the file. A drum part now writes no key (its staff has none on the page
  either).

- **A part named after a LilyPond keyword or command gets another variable name.** A part
  called `drums` became `drums = \drummode { … }` and `{ \drums }` — `\drums` is a LilyPond
  keyword, and the file was refused. Such a name now steps aside the way a duplicate does
  (`drumsVarTwo`), and so does one that would shadow a command the twin itself writes
  (`bar`, `mark`, `break`, …). No book on disk has either shape.

- **The twin of a named score engraves that score's staves.** `lysc ly --score NAME` and
  `lysc ly --all` wrote every score's twin with the file's FIRST `score` — its staves, its
  `fonts` and `layout` plans, its instrument names — and only the form followed the name. Two
  scores on one form therefore came out the same: a tab book's `score main "tab" { tab … }`
  twin had no TabStaff, and a chords-only `score main "grid"` carried the melody and the
  lyrics of the first. Each twin now reads its own score, and so does the preview's
  export-all. The single export from the preview still writes the primary form; `.mid` and
  `.xml`, which take the form's music and no staves, are unchanged. Of 942 books, 86 write a
  different twin for a second or later score; no first score's twin changes.

- **A `chords { }` row sounds in the MIDI.** A row the score places (`chords NAME`, or
  `staff … with chords NAME`) plays on a track of its own, `NAME (chords)`, after every part's
  track (so no part changes channel) and at 70% of the velocity in force; a row no score places
  stays silent. Each symbol sounds over exactly the span the page prints it over — `.` holds
  it, `r` (N.C.) is silence, every written symbol strikes again — and a section's pickup
  shortens the row's first bar as it does the parts'. A symbol voices no octave, so Lily# uses
  one voicing everywhere: every tone from G3 up to G4, a slash bass an octave below
  (`G7/B` = B2 G3 B3 D4 F4; a quality Lily# does not know sounds its root). A chords-only
  section now takes its bars. **A chord row no longer delays the parts:** the rows' bar lines
  used to count as empty bars, so a section with a chord row could run long — *Greensleeves*
  played 13,200 ticks of silence between its verse and chorus. Of 942 books, 24 gain a chord
  track; the parts' notes change in 2 (those two delays), and nothing else moves.

- **A section's pickup shortens every part's first bar in the MIDI.** The first part played
  spent the `partial`, so every other part opened with a full bar and could run the section
  long: *partial.lys* (`partial 2`, a melody and an empty second part) played its second
  section 960 ticks late. Of 942 books, that one changes.

### Editor

- **Convert a file between absolute and relative octaves without moving a note.** The editor
  commands **Convert Octaves to Absolute** / **Convert Octaves to Relative** and
  `lysc octave --absolute|--relative` rewrite the `octave` directives and every note's
  `'` / `,` marks, and nothing else. The compiler itself decides what each mark must become —
  phrases, section references, chords, arpeggios, scale degrees and instrument anchors are
  all read the way the page reads them — and the result is compiled and compared note by
  note before it is written. A file with a note no score plays is left alone, since nothing
  says what octave that note means. All 419 books of the corpora and samples that compile
  with every note played convert both ways, and their MIDI is byte-identical before and after.

- **A file is "grouped by part" or "grouped by section".** These used to be "part-major"
  and "section-major" layouts, a term borrowed from matrix storage that says little to a
  musician (and "layout" is also a keyword). A file grouped by part writes
  `part bass { section A { … } }`; one grouped by section writes `section A { bass { … } }`.
  The editor command Convert Layout is now **Regroup (by part ⇄ by section)**, and the
  diagnostics and docs use the new names. Nothing about the files changes.

- **Regroup indents the closing brace of a cell that spans lines.** It was written at column
  0, so `section B { … }` inside a part seemed to close the part itself. It now closes under
  the line that opened it.

- **Punctuation in lyrics is text.** A `;` or `?` written against a syllable (`gent- ly;`,
  `are you?`) was reported as a stray character — an error — though the syllable kept it
  and the page printed it. Inside a `lyrics { }` body it is now simply part of the word.

- **A lyric track may sing a part named `bass` (or `treble`, `alto`, `tenor`).**
  `lyrics words sings bass { … }` was a parse error, though those four words are legal part
  names everywhere else and the score row `lyrics words sings bass` already accepted it.

- **A pedal's warnings speak of the pedal.** An unreleased `@sustain` was told to write
  `@!rit`, and a stray `@!sustain` said "no text spanner is open".

- **Each piece of a tempo mark clicks to its own token in the preview.** Clicking the note
  or "= 120" lands on `tempo |120` (the note on a written unit, `tempo |4 = 120`), clicking
  the swing equation on `tempo 120 |swing`, and the marking on its text; a caret lights
  only its own piece (the `16` of `swing 16` lights the equation). The whole mark used to
  carry one offset, so the swing jumped to the number and a caret on the number lit the
  swing as well.

- **After a tempo's number, completion offers the feel words.** `tempo 100 ` (or Ctrl+Space
  with the caret still on the 100) offers `swing`, `shuffle` and their sixteenth forms; it
  offered nothing before. Inside music (`c4 tempo 96 `) they lead the list and the notes
  stay in it, since a note may follow there instead. After the feel word
  (`tempo 120 swing `, `tempo swing `, or with the caret still on the word) completion
  offers `8` and `16`. `tempo ` itself now also
  offers `swing` and `shuffle` alone — the equation with no metronome mark.

- **The preview draws text in the faces the layout measured.** The preview loaded only the
  music font, so on a machine without TeX Gyre installed every title, lyric, tempo, chord
  name and label fell back to the browser's own serif and sans — narrower than what the
  layout had spaced them for (a section label's frame read too wide around its text). The
  preview and the AI-candidate view now load TeX Gyre Schola and Heros from the fonts the
  extension already ships with its language server.

- **A finding is reported once.** A validator that reads the collected score sees a section
  once per time the form plays it, and reported the same warning once per play — a lyric
  overflow in a chorus the form plays twice appeared twice in the Problems panel and in
  `lysc check`. Identical diagnostics (same place, code and message) are now reported once.

- **Hovering a chord shows its chord symbol, its degree and its pitches.** A chord, a `<< >>`
  arpeggio or a `q` — or any note inside one — hovers as the symbol a bare `@chord` on it would
  print, read by the same code, so the hover and the page agree; then its Roman-numeral degree
  in the key in force (what `as roman` prints); then the pitches it sounds, a chord's lowest
  first and an arpeggio's in the order they play. In C major `<d f a>` is `Dm (IIm) D4 F4 A4`,
  and `<f d a>` is `Dm/F (IIm/IV) F4 A4 D5`, which shows that the first member written is the
  bass. A chord whose notes name no chord still lists its pitches. A `chords { }` entry hovers
  the same way, with the pitches the MIDI plays for it (below) — `G7/B` is
  `G7/B (V7/VII) B2 G3 B3 D4 F4`, the slash bass first.

- **The completion popup in the music is narrow again.** VS Code widens it to its widest
  row's detail, and a handful of long explanations (`<< >>`, `cue`, `partial`, the page
  breaks, the diatonic chord rows) stretched it over the preview beside the editor — over
  the bars being typed. Each row's detail is now a short label (a chord row shows the notes
  it inserts); the explanation moved to the row's documentation, shown in the details panel.

## 0.8.0

Every part gets its own MIDI track and sound, phrasing slurs arrive, and a long run of engraving
work brings ties, beams, lyrics, marks and spacing onto LilyPond's own arithmetic, each change
measured against LilyPond 2.26.0. The editor's preview now re-engraves only what a keystroke
changed. Five things a 0.7.0 book could write now read or print differently or are refused;
they come first. Three are refused with a message; **two change a book without one**, so check
for them by eye: **a clef no longer moves pitch** (a bass part that relied on `clef bass` to read
bare letters an octave down now needs `octave 3`), and **a slur or tie holds its lyric syllable**
(a lyrics line that gave the notes inside a slur syllables of their own now shifts).

### Breaking changes

- **`volta` and `alternative` are ordinary words.** Neither is reserved any more, so a part,
  section or phrase may carry either name. LilyPond's `\repeat volta` is still refused where it
  is written — LYS0006 points at the form's `|: A [1. B] :| [2. C]` — by the word, not by a
  keyword. LilyPond's `\alternative { … }` after a `repeat unfold` / `percent` / `tremolo`,
  which the parser used to accept and every reader but the `.mid` dropped in silence, is now an
  ordinary error (an undefined name).

- **An instrument preset has one name.** Fourteen presets were second names for another —
  identical in clef, octave, tuning, transposition and, measured byte for byte, in the `.mid` —
  and are gone: `uke` (write `ukulele`), `acoustic-guitar` and `electric-guitar` (`guitar`),
  `bass-guitar` and `electric-bass` (`bass`), `5-string-bass` and `6-string-bass` (`bass5`,
  `bass6`), `double-bass` (`contrabass`), `french-horn` (`horn`), `piano-treble` and `piano-bass`
  (`piano-right`, `piano-left`), and `voice-soprano`, `voice-alto`, `voice-tenor` (`soprano`,
  `alto`, `tenor`; `voice-bass` stays, since `bass` is the bass guitar). Each is refused as an
  unknown preset ("Unknown instrument preset 'electric-guitar'"). The sound a name used to
  suggest — an electric guitar, a steel-string acoustic — is now written with `midiInstrument`
  (below).

- **A clef no longer moves pitch.** The octave a part's bare letters start from is its
  `octave N`, else its `instrument` preset's octave, else 4 — never its clef. Until now
  `part x { clef bass }` read a bare `c` as C3, and a mid-music `clef bass` or `cue bass { }`
  re-anchored the notes after it at octave 3 while keeping the previous letter, so the result
  depended on the note before the clef. A clef anywhere — part header, mid-music, cue, or a
  score's `staff bass x` — now only changes how the staff is drawn, as LilyPond's `\clef` never
  moves `\relative`, and the LilyPond twin writes the source's own octave marks. To keep a bass
  part's register, write `clef bass octave 3` (or use an `instrument` preset). A score's
  `staff bass x` also draws the bass clef it names; it was silently ignored before.

- **A section's label is hidden only at the form reference.** `section ~A { … }` is an error
  (LYS0033) that names the spelling to use instead: write the `~` on the reference,
  `form main { |: B [1. ~A] :| [2. C] }`. Until now the declaration's tilde flipped the
  section's label default, so a `~A` reference to it SHOWED the label; in part-major layout
  every part declared its own copy of the section, and one of them could flip it alone. A `~`
  on a reference now always hides, and a form line says on its own which plays are labelled.

- **A slur or a tie holds its lyric syllable, as in LilyPond.** Under `lyrics … sings`, the
  notes inside a slur (after its first) and a note a tie arrives at take no syllable of their
  own: the syllable on the first note is sung over them, left-aligned, with its extender to
  the last one. `c4( d e) f` with `la __ lu` now puts `lu` on f; it used to go on e. `__` is
  the extender line only and takes no note (it used to take one); `_` still takes one. A book
  that spelled a slur's notes out with markers (`la __ ~ ~ lu`) now writes them the
  LilyPond way (`la __ lu`).

### Added

- **A slur can start or end on one note of a chord.** Write the mark after the pitch inside
  the brackets — `<c e( g>4 <d f) a>` — and the bow joins those two note heads instead of the
  whole chords, as LilyPond's `<c e( g>` does: it leaves the head's inner edge, stays close to
  it and does not climb over the chord. A mark after `>` still belongs to the chord. The `.ly`
  twin writes the mark on the member and MusicXML puts the slur on that note. A mark with no
  pitch before it inside the brackets is reported.

- **`eses` and `ases` are E double flat and A double flat**, as in LilyPond, alongside
  `eeses` / `aeses` — the double-flat forms of the `es` / `as` contractions already accepted.
  They used to be read as undefined names; `key ases major` works too.

- **The `.mid` gives every part its own track, channel and General MIDI sound.** Until now
  every part of every book went into one track on channel 1 with no program change, so any MIDI
  player sounded the whole score as a piano. A part's sound comes from its `instrument` preset
  — `violin` plays "violin", `guitar` "acoustic guitar (nylon)", `bass` "electric bass
  (finger)", `horn` "french horn", a voice "choir aahs" — and `midiInstrument "…"` in the part
  header names any of LilyPond's 128 General MIDI sounds by LilyPond's own name:
  `part gtr { instrument guitar  midiInstrument "electric guitar (clean)" }`. A part with
  neither plays "acoustic grand", LilyPond's default. Drums stay on channel 10. Past fifteen
  pitched parts a part shares the channel of an earlier part with the same sound, and the export
  warns when there is none. An unknown name is refused with the list. The LilyPond twin writes
  the sound as the staff's `midiInstrument`, the MusicXML as the part's `<midi-instrument>`, and
  the editor's preview plays its timbre from the same sound (which also stops it reading
  `piano-bass` as a bass guitar).

- **A string number that cannot fret its note is now reported (LYS5003).** `c'4\1` on a guitar
  — the first string cannot play c' — was ignored and the string chosen again in silence; it
  still is (LilyPond does the same), but Lily# now says so, once per note or chord member, as
  LilyPond does ("Requested string for pitch requires negative fret"). A `\N` that stopped
  fitting after a transposition or an octave change is the usual cause.

- **Phrasing slurs: `@phrasingSlur` … `@!phrasingSlur`** — LilyPond's `\(` … `\)`, the long
  curve over a musical sentence. It is drawn over the slurs inside it and clears them as
  LilyPond does (its taller shape and its avoidance of the enclosed slurs measured against
  LilyPond 2.26 to the SVG's two decimals). Like every span it must be closed (LYS4018);
  `.up` / `.down` fixes its side. It survives a `combinedStaff`. The LilyPond twin writes `\(`
  `\)`, and MusicXML a `<slur>` numbered apart from the ordinary slurs — and on import any
  `<slur>` numbered other than 1 is read back as a phrasing slur, since a voice cannot hold two
  ordinary slurs at once.

### Editor

- **A CodeLens over a section's first declaration shows the section as a whole.** A section is
  one span of time however many parts, chord rows and lyrics tracks write it; its first
  declaration now carries a line saying so and naming who writes it —
  `Section A · 2 bars · melody, chords 'harmony' · 2× in form main`, counted by kind when there
  are many (`8 bars · 11 parts, 1 chord row`), each length with who writes it when they disagree
  (`⚠ 9 bars in flute, 8 bars in the other 11`), and `in no form` for a section nothing plays. A
  later declaration gets a line only when it is the odd one out — measured against the length
  most of the section's parts and chord rows write, so ten parts at 10 bars and one at 11 mark
  the one (`⚠ Section A · 11 bars here (1 bar longer) · 10 bars in 10 parts`), not the ten; on
  a tie, the shorter. A part-major book is not lined with copies of the same line. In a
  section-major book the odd one's line stands over its own block (`chords prog { … }`) rather
  than over the section's name. A click lists everything that writes it in the references peek. The
  counts are the bar checker's own, so the lens and LYS2007 agree.
- **Convert Layout no longer drops a cell written twice.** The other layout has room for one
  text per part and section, so a part (or chord row, or lyrics track) that writes the same
  section in two declarations — or two declarations of a section stating different directives
  (`key g major` in one, `key d major` in the other) — came out with the later text only and the earlier gone without a word. The command
  now leaves the file unchanged and says which cell is written twice. A section spread over
  several declarations whose cells do not collide still merges into one.
- **The tutorial says what a section name means.** A new "One Section Name, One Span of Time"
  section shows parts and chord rows each listing their sections, and the mistake of giving
  the accompaniment a name of its own (`section AChords`), which plays it *after* `A` instead
  of with it.
- **The preview receives only the pages a keystroke changed.** The language server used to
  answer every preview request with the whole SVG document — on a 1000-bar book 3.6–12 MB of
  JSON per keystroke, serialized, parsed, keyed, cloned into the preview page and split there
  again, of which one page (200–700 KB) had changed. The answer is now page-wise: the client says
  which picture its preview holds, and the server replies with the pages that changed, tells it
  which pages are the same and which only moved their source offsets (with the edit window to
  move them by), and the preview keeps or shifts those in place. A single-page score now gets the
  same page wrapper as a multi-page one in the preview, so it takes the page-wise path too where
  it used to replace the whole picture on every keystroke. Exported SVG files are unchanged.

- **The Problems panel no longer collects the book a second time.** A keystroke starts two
  computations over the same text — the preview's incremental compile and, behind it, the
  validation pass that fills the panel — and the pass used to open with a full collect of the
  whole book of its own, on top of the one the preview had just finished. It now borrows the
  preview's collect when the preview has rendered the current text (and the default score, which
  is the one the panel's collector-backed warnings are asked of), and collects for itself only
  when there is nothing to borrow. Measured on a 1000-bar book, the pass went from 139 ms to
  98 ms; what it says does not change. The check for a shadowed plain lyric verse (LYS4004)
  then stopped collecting the book a third time for itself — on a book with no lyrics at all
  it was 46 of the validators' 110 ms — and reads the same collect; it now also sees a
  shadowed verse under any staff the score draws, not only the first part's. The cross-part
  bar check then stopped splitting every bar of a section that has only one voice into a
  count it never compared, and stopped gathering the book's phrase table a second time — on
  a one-part 1000-bar book that was 58 of the bar validator's 69 ms, and 12 of its 15 ms on
  the plain one; what it reports does not change (759 books, identical).
- **A keystroke's collect no longer gathers the bars it adopts.** The preview's incremental
  collect resumes at a recorded bar boundary and adopts everything before it, but to find that
  boundary it first gathered the whole part's flat list of music sites — a walk of the entire
  block on every keystroke, 9,000 sites on a plain 1000-bar book and 33,000 on the fingered one,
  even when every bar was adopted. Each recorded boundary now remembers where its site stands
  in the block (its slot path), a resumed collect enters the walk right there, and the sites
  before it are never gathered. Measured on an unchanged-tree keystroke (Debug, min of 5): the
  collect went from 17 to 14 ms on the plain book and from 35 to 22 ms on the fingered one, the
  gather's whole cost; the whole keystroke from 24 to 21 and 56 to 40 ms. The two-voice book,
  whose block is one `<< \\ >>` span, is unchanged. What the collect produces does not change:
  a resume from every recorded boundary of every net book still equals the full collect, and
  the seeked walk is the full walk's remainder site by site.
- **A keystroke no longer lays out the first system's beams twice.** The page's first Y is
  read off the first system's silhouette before the per-system loop, and that read used to
  build the silhouette directly — quanting the edge staff's beams on every keystroke — while
  the loop's own copy of the same system came from the per-system memo. The up-front read now
  goes through the same memo entry. Measured on an edit at the last bar (Release, tiered
  compilation off, min of 6): 3.1 ms and 3.0 MB of a 21.7 ms keystroke on the plain 1000-bar
  book, 3.7 ms and 4.4 MB on the fingered one. The picture does not change: the memo hands
  back the very silhouette the loop reads. The system-count loop that follows — LilyPond's
  "try more systems than the ideal", which prices some seventy line counts on a 200-system
  book every keystroke — then stopped stacking each candidate's lines twice (once for the
  page-count bound, once for the page DP) and constructing a fresh page accumulator per line
  inside the DP: 13.0 MB → 7.7 MB per keystroke on the same books, the loop's time 6.1 → 5.7
  ms. Every count is priced by the same numbers as before.
- **A keystroke solves the note collisions of the bars it changed, not the whole staff twice.**
  On a staff with two or more voices the collision pass — which voice a second pushes aside,
  which head a unison merges away, where a dot column goes — ran over every bar of the staff
  twice per keystroke: once for the spacing floor, in a memo keyed on a voice list that every
  edit replaces, and once more for the picture, with no memo at all. It is now solved a bar at
  a time on first ask; the spacing side asks only for the bars it re-springs, and the picture's
  tables are filed from the per-system memo, which serves the unchanged systems (re-stamped when
  a bar was inserted before them). Counted on an edit at the last bar of the two-voice 1000-bar
  book: 2,000 bars and 6,000 columns solved per keystroke before, 3 bars and 8 columns after
  (15 MB less per keystroke). Nothing moves: a bar's answer reads that bar of every voice and
  nothing else, and every book of the incremental net still equals its full compile.
- **A keystroke detects the beams of the bar it changed, not of the whole staff.** The layout
  detects each staff's beam groups a second time after the collect (on the bars with their stem
  directions baked in), and its memos for that answer were keyed on the staff and voice objects
  an edit replaces — so every keystroke walked every bar again: on the plain 1000-bar book, 1,000
  bars and 2,000 groups per keystroke, at any edit position, while the collect's own detection of
  the same bars was already replaying all 1,000 from its per-bar memo. The layout now has a per-bar
  memo of the same kind, kept with the rest of the session's geometry, and replays the bars a
  previous keystroke detected with their groups pointed at the live notes; only the edited bar is
  detected. Counted on the plain and the fingered 1000-bar books (Release, tiered compilation off,
  min of 6): 1,000 bars walked per keystroke before, 0 after (999 replayed, 1 detected in a real
  session); the detection step 2.8 → 0.3 ms and 2.8 → 0.8 MB, 3.4 → 0.3 ms and 4.1 → 0.8 MB; the
  preliminary annotation pass it sits in 4.4 → 1.7 ms and 5.9 → 2.7 ms. A staff with two or more
  voices is unchanged (its detection is the per-voice fan the memo does not serve). The picture
  does not change: a replayed bar's groups equal a live detection's on every field the quanter and
  the seeds read, the notes they point at are the live ones, and every book of the incremental net
  — including two chained edits and a bar inserted before the beams — still equals its full compile.
- **A book with no fingering and no script no longer pays for the pass that places them.** The
  annotation pass runs twice per keystroke, and each run opened by folding a map of every beamed
  note in the score, two more per-bar maps and a probe of every system's fingering memo — before
  discovering there was nothing to place. Counted on a plain 1000-bar book (Release, tiered
  compilation off, min of 6): 8,000 beam members folded and 200 memo units probed per pass for an
  empty answer, 0.44 ms and 1.4 MB a pass, 0.87 ms and 2.9 MB a keystroke. The pass now asks first
  whether any note carries a digit, which is one read per note and no allocation. On a book that
  DOES carry digits, the beam map a rebuilt system needs is now built from that system's own beams
  rather than from the whole score's: with the memo serving 199 systems of 200, the whole-score fold
  was being paid for the one system that changed — 0.23 ms and 0.8 MB a pass on the fingered
  1000-bar book, 0.50 ms and 1.7 MB a keystroke with the rest. Nothing moves: a system's own beams
  are the ones its memo key is already built from, and every book of the incremental net — including
  a beamed, fingered one edited twice — still equals its full compile.
- **The installed extension's language server starts in about half the time.** The server is now
  precompiled to native (ReadyToRun) in the published build, which the Marketplace VSIXs never were
  — the development deploy and the downloadable release archives have been precompiled for some
  time, so this closes a gap where the copy users install was the slow one. The server pays a JIT warm-up once per process and the process starts
  on every activation. Measured on a grand-staff sample, min of five cold starts, driving the real
  server over its own protocol in the shape the Marketplace ships: 152 ms to initialize, 283 more to
  the first diagnostics and 521 for the first picture, 958 ms in all — while the SAME render takes
  2.7 ms once the server is warm. That factor of roughly two hundred is warm-up, not the score. With
  the change: 531 ms. Warm performance is unchanged, as expected. The VSIX grows by 13 MB; a blanket
  precompile would have cost 41 MB and saved no further time, because 28 MB of it is one imaging
  dependency the startup path never touches, so that one is excluded. No environment variable
  substitutes for this: the two that make the JIT work harder up front measured 59% and 81% WORSE,
  so the cost is the amount of JIT work rather than the quality of the code it first produces.
- **One measure map for the whole annotation pass, not nine.** The map from a bar to the system it
  fell on is a pure function of the laid-out systems, and almost everyone in the pass built a private
  copy: the pass's own staff-Y resolver, its pedal lookup, both outside-staff stackers, the walk that
  places fingerings and scripts, and the script engraver — and the above-staff stacker built it twice
  inside one call, its own remark calling that "the same map the core builds (cheap)". Counted per
  keystroke (Release, tiered compilation off; the pass runs twice per keystroke): 14 whole-score
  builds on a plain 1000-bar book, 18 on the fingered one, 16 on the two-voice one — every one a walk
  of all 1000 bars, at any edit position. The pass now builds one of each kind at the top and hands
  them down, each house keeping its own build for the callers that arrive without one: 14 → 8,
  18 → 8, 16 → 10, and the pass itself builds two where it built five to nine. No time is claimed —
  the difference is below this machine's measurement floor. Nothing moves: both spellings of the map
  keep the last system's entry for a repeated bar index, which is the property the fingering walk's
  unit plan is derived from; the 249 SVG snapshots are unmoved; and poisoning the shared maps reddens
  205 and 148 tests, so neither is unobserved.
- **The annotation pass builds its measure map once, not four times.** Three of the engravers that
  close the pass — half-ties, multi-measure rests, ledger lines — each opened by building their own
  dictionary of every measure in the score, and the half-tie one built two (the second is the first
  plus the system, over the same keys). The pass runs twice per keystroke, so a 1000-bar book paid
  eight of those builds per keystroke; two of the three walkers draw nothing at all on the books
  measured and paid anyway. The pass now builds one map and hands it over: eight builds become two,
  about 710 KB less per keystroke on each of the three perf books. No time is claimed — the
  difference is below this machine's measurement floor. Nothing moves: the map is the same walk over
  the same systems, and poisoning the half-tie engraver reddens 17 tests, so the fixtures do reach it.
- **A keystroke's collect walks the book five times less.** Even when the preview's
  incremental collect adopted every bar of the previous keystroke, it still walked the whole
  tree five more times for facts that do not depend on the edit: twice per part for the
  file's `transpose` default and `pitch` convention, and three times for the section bar
  counts the page pads by. Those are now read in the one definitions walk every collect
  makes anyway. Measured on an unchanged-tree keystroke (Debug, min of 5): the collect went
  from 25 to 18 ms on a plain 1000-bar book, from 72 to 33 ms on the fingered one and from
  21 to 13 ms on the two-voice one; the whole keystroke from 33 to 25, 99 to 51 and 29 to
  18 ms. The page does not change — the walk answers exactly as the whole-tree readers do
  on every book of the net, which a new test holds.
- **The Problems panel walks the book once, not twenty-eight times.** Every validator that
  looked for one kind of node — a section, a key, a cue, a grand staff, a part cell — began
  with its own walk of the whole tree to find it, and twenty-eight of them did, on every
  settled keystroke. The tree is now walked once per text and the walk kept, and a validator
  asking for a kind of node is answered from that one walk. Measured on the validation pass
  of a freshly parsed 1000-bar book (min of 5): 51 → 11 ms on the plain one, 292 → 107 ms
  on the fingered one, 42 → 9 ms on the two-voice one. What the panel says does not change
  (760 books, every diagnostic identical and in the same order). The undefined-name check
  then stopped scanning every node of the book for its handful of declarations and
  references, and asks that same kept walk for just the kinds it reads: 107 → 91 ms on
  the fingered book, and again nothing it says changes.
- **Checking the annotations no longer rebuilds every one of them to answer "is this known?".**
  The check that catches a mistyped `@glisando` visits each annotation and asks whether anything
  consumes it — and on a book of 24,000 fingerings that question was doing three things nobody
  read the result of. It walked all 234,030 nodes of the book to reach the 24,000 annotations;
  it built each annotation's internal dotted name, a string only the branches that report
  something need; and the reading of the argument that answers the question built a growing
  list, a text builder and a second copy of text it already had. All three are now paid only
  where they are used: the check asks the kept walk for the two kinds it has a case for, the
  dotted name is read inside the branches that name it (the three `@chord` tests ask the note's
  shape first, which is a reference test rather than a string to build), and an argument of one
  token is that token's own text. Counted per settled keystroke on the fingered 1000-bar book
  (Release, tiered compilation off, min of 5): 234,030 nodes visited → 24,000, 24,000 dotted
  names built → 0, and the whole check 18.8 MB → 6.9 MB and 6.8 → 3.1 ms. Every reader of an
  annotation's arguments — the collector and the exporters as well as this check — goes through
  the same reading, so all of them allocate less; a full collect of that book built 48,000 of
  them. What the panel says does not change (760 books, every diagnostic identical and in the
  same order), and none of the three is unobserved: dropping either kind from the list reddens
  33 tests, and poisoning the three arms of the argument reading reddens 175, 20 and 9.
- **The Problems panel's validators walk the book as the array it already is.** A dozen of the
  checks scan the whole flat list of the book's nodes for the handful they are about — 234,030
  nodes apiece on a fingered 1000-bar book, some 2.6 million node visits per settled keystroke.
  On a book's root that list is already an array, kept since the walk-once change above, but it
  was handed back as a general sequence, so every element cost an interface call. It is now
  handed back as a value that a `foreach` can walk directly, which needed no change at any of
  the places that ask for it. Measured back to back on the fingered book (Release, tiered
  compilation off, min of 5): the pass on a freshly parsed book 44.4 → 39.9 ms, the sum of its
  validators 21.0 → 17.3 ms, and each scan also stops allocating an enumerator. The check whose
  walk the previous entry had already moved onto the kind buckets does not change, which is the
  control. The nodes, their order and every diagnostic are the same (760 books, identical).
- **The bar checker stops reading the whole book to find four kinds of thing.** It used to
  look for its work by walking the entire book, stepping around the containers whose bodies
  are not bars of their own — a tuplet, a grace, a cue, a repeat, a voice span, a chord cell.
  On a fingered 1000-bar book that walk entered 65,009 nodes, and every slot of each, to
  arrive at TWO. It now asks the kept walk for the four kinds its checks act on and asks
  whether a candidate stands inside one of those containers, which is a question about its
  parents. Measured back to back (Release, tiered compilation off, min of 5): the check 3.39
  → 2.33 ms per settled keystroke on that book, its walk 2.12 → 1.06, the rest being the
  checking itself. Every reason for stepping around a container is kept where it was written
  — each one is a bug that was reported once — and a new test holds the old walk beside the
  new one over every book in the net, asking that they act on the same nodes in the same
  order. What the panel says does not change (760 books, identical).

### Engraving

- **On a full-notation tab, an eighth pair and a sixteenth group over one string line up.** An
  eighth group's stems now take a sixteenth group's length, so a bar of `8 16 16` and `8 8`
  over the same string beams at one height, the way the same rhythm over low notes does on a
  notation staff. LilyPond's `\tabFullNotation` gives the two groups their own lengths, and
  what lines them up on a notation staff — every beamed stem is extended to the middle line —
  never happens on a tab, whose digits all reach past the middle already; so its eighth pair
  stood a step below the sixteenth group beside it. Nothing else moves: each stem is measured
  from its own digit, so a beam over another string stands at that string's height and a run
  across the strings still slopes. A deliberate difference from LilyPond, recorded against its
  tab beam measurements.

- **A chord's accidentals stack in LilyPond's order.** Accidentals on different letters are
  placed the way LilyPond places them: the highest nearest the notes, then the lowest, then the
  next highest, so a lower one tucks under the one above it — `<c'' ees'' ges'' bes''>` now
  spans 1.67 staff spaces, as in LilyPond, instead of 1.93 with every flat a full column left
  of the one before. Octaves of one letter still share one column. A natural is no longer put
  nearest the notes ahead of a higher accidental on another letter. The chord moves left to
  match, and a chord-name row above it now clears the flats at LilyPond's height.

- **A resized dynamic keeps its place on its line.** With `fonts { dynamics step … }` a
  dynamic's baseline now hangs below the line of dynamics and hairpins by LilyPond's 0.6 scaled
  with the letters (0.424 at step −3, 0.756 at +2, measured), not by 0.6 at every size.

- **A bass figure takes the room its digits take.** The box a figure offers the spacing — the
  row stacking, its drop under the staff, the gap to the next staff and the next system — is now
  the drawn figure, from the note rightward by its own width (LilyPond's measured 0.921869 for a
  digit), instead of a 0.8-wide box centred on the note (1.6 wide between systems), which sat
  left of the ink and stopped short of it.

- **A rolled chord's wiggle is the column's leftmost ink.** An arpeggio (and a non-arpeggiated
  chord's bracket) now stands `padding` clear of whichever of the chord's own ink reaches
  furthest left — a head reversed to the far side of a down stem, or the leftmost accidental —
  and the column's leftward reach runs to the wiggle's own left edge, so the bar line, the line
  start and the keep-inside-line rod all keep room for it. A wiggle opening a bar used to print
  through the bar line, and one beside a sharp used to print over it.

- **A grace note's ink is inside-staff ink.** A grace's head, stem, flag and accidental now join
  the staff's vertical profile at the fonts each grob states, where the run is drawn, so the
  things placed above a staff (a rehearsal mark, a section label, a text) clear them and two
  staves are spaced off them. A section label over a grace used to print through its flag.

- **A chord symbol attached to a note stands where LilyPond's spacing puts it.** It stood a
  flat 0.6 above the staff's top line plus whatever rose under it; now its own ink clears the
  staff's skyline by 0.5, the padding LilyPond's ChordNames context declares — so a round "C"
  and a flat-footed "F" no longer share a baseline by accident, and a symbol over a high note
  rides that note's head by the same margin. The room a lower staff reserves for its chord row
  reads the same padding, 0.1 tighter than before.
- **Stanza numbers end together, one space left of the leftmost first syllable.** Every
  verse's "1.", "2." used to start a flat four spaces before the first measure; now, as
  LilyPond's stanza-number alignment does, they all end 1.0 left of whichever verse's first
  syllable starts furthest left.
- **A fall or doit (`@fall`, `@doit`) is LilyPond's BendAfter.** It was a short invented
  curve: eight straight segments 1.25 long and 1.7 deep, 0.13 thick, leaving the head by 0.15.
  Now it is one stroked curve, 0.2 thick, that leaves the head's ink (or its dot's, when the dot
  sits on the head's own row) by 0.5, ends 0.5 short of the next note, rest or bar line but
  reaches at least 0.5, and drops or rises 2 staff spaces — `\bendAfter #-4` / `#+4`, which is
  what the LilyPond twin has always written.
- **A PDF's vertically centred text sits where the SVG's does.** Instrument names and tuplet
  numbers were placed from a guessed cap height; the PDF now reads the face's own ascender and
  descender, as the PNG does.
- **The lyric extender (`__`) is LilyPond's.** It sat 0.7 below the syllable's baseline, 0.1
  thick, left the syllable by 0.2 and ran only to the last held note. Now it sits on the
  baseline, 0.08 thick, leaves the syllable by that thickness, reaches at least 1.5 past the
  syllable (capped at the line's end) and at least to the melisma's last note, stops 0.08 short
  of the next syllable, and disappears only when shorter than 0.12.
- **An accidental shortens its note's ledger lines as LilyPond's font says, and a chord's
  shared ledger is the union of its heads'.** Every accidental shortened the three positions
  around its head, to a fixed distance from the head. Now only the lines within the glyph's
  own range are shortened (a sharp 0.8 below to 1 above, a flat 0 to 0.8, a natural 1.8
  below to 1 above, a courtesy's parenthesis 1 either way), to midway between the drawn
  accidental's right edge and the head — so a D♭ above the staff shortens nothing below it,
  a C♯ its own line but not the one beneath — and each head of a chord asks for its own
  lines, a line two heads share keeping the longer of the two.
- **The octavation digit of `treble_8`, `bass_8` and `treble^8` is LilyPond's ClefModifier.**
  The "8" was drawn at 3.2 staff spaces of em — 2.3 times LilyPond's — at fixed offsets from
  the clef. It is now italic text at the paper's size stepped by −4 (em 1.39), its centre on the
  clef's own alignment point (a fifth of the half-width left of centre under a G clef, three
  tenths under an F clef, a tenth right above a G clef), and its near edge on the clef's ink or
  0.7 outside the staff, whichever is further; a mid-music change clef and a cue clef damp it
  as LilyPond does.
- **A dead note (`@dead`) is drawn with the font's cross head.** The staff drew two strokes of
  its own across the head's box and the tab a bold "×" of the fret face; LilyPond's `\deadNote`
  is the cross note-head style and nothing else, so the page now draws `noteheads.s2cross` (the
  half and whole crosses for those values) at the head size on the staff, and the same glyph at
  the tab head's size in place of the fret number. The MusicXML gains `<notehead>x</notehead>`
  on the note.
- **The dashed bar line (`!`) is drawn as LilyPond draws it: one dash centred on every staff
  line.** The dashes ran from the top of the bar in a fixed 0.67-on / 0.33-off rhythm, so only
  the first straddled a line and the last ended wherever the height left it. Now each dash is
  0.6 of a staff space about its line and the outer two are cut at the staff's edge — on a tab
  staff at the strings' own spacing, between the staves of a group at the layout's.
- **`to coda` is drawn as the coda sign, not the words "To Coda".** The departure and the
  arrival are one mark in LilyPond (`\codaMark` at both), so the page now draws the sign at
  both ends of the jump: centred on the barline `to coda` stands at, at the music size, and
  stacked closest to the staff like the arrival. The LilyPond twin writes `\codaMark`, the
  MusicXML a `<coda/>` with the `tocoda` jump attribute.
- **A navigation mark in a section's music stands at the barline it is written at, whichever
  side of the `|` it is on.** `c4 d e f | fine` drew Fine one measure late (at the end of the
  NEXT bar) and a `| ds al coda` after the last bar was dropped without a word; both now stand
  at the bar they are written at, as `c4 d e f fine |` always did — a text (`fine`, `dc`, `ds`,
  `to coda`) to the bar's left, a sign (`segno`, `coda`) to its right, the way LilyPond aligns
  `JumpScript` and `SegnoMark`. Mid-measure placement still engraves and warns (LYS4003).
- **One mark at a bar: a `@mark` written at the bar a section label opens is not printed, and
  says so (LYS4021).** `section Solo { c4@mark("Solo") … }` under `form main { … Solo … }` drew
  two boxes stacked over the bar — the section's label and the rehearsal mark — which LilyPond
  never draws: its `Mark_engraver` keeps the first mark of a moment and discards the second with
  a warning, and the label is the first. The page now keeps the label alone and the mark warns at
  its `@mark`. Drop the mark, or hide the label with `~Solo` in the form or
  `layout { sectionLabels none }`. Eight of the reader's books, one page count.
- **A note that ends one slur and starts the next draws both.** In `c4( d)( e)`, the page paired
  the `(` on `d` with the `)` right beside it, so it drew one bow from `c` to `e` and a zero-length
  one on `d`, while the tab's hammer-ons already read `c`–`d` and `d`–`e`. A note carrying both
  marks now closes before it opens, whatever order they are written in, as LilyPond does, and a
  script on that note rides the slur that starts there (an accent 2.81 above the middle line, as
  in LilyPond, instead of 2.67). The same note with no slur open, `c4()`, is no longer a one-note
  slur: like LilyPond, the editor warns of a `)` that closes nothing and a `(` left open.
- **A bar whose only rest or note shares it with a skip ending inside the bar is spaced as
  LilyPond spaces it.** `voice { r1 } { s2 }`, and a combined part's `voice { r1 } { s2 } { s4 }`,
  took the 1.0 staff space of extra room LilyPond gives a note or rest that fills its bar alone,
  so the bar came out one staff space wider than LilyPond's. LilyPond places a column where the
  skip ends, and that column means the rest no longer fills the bar; the page now does the same
  (bar line to rest 1.09 instead of 2.09).
- **Every `R` is drawn as a multi-measure rest, whichever voice wrote it and whatever else
  sounds in its bar.** An `R` in a voice other than the first (`voice { s1 } { R1 }`, or a
  combined staff whose second part rests against the first part's skip) was drawn as an
  ordinary whole rest at the start of the bar and gave the bar none of a multi-measure rest's
  width (7.69 or 6.69 where LilyPond has 7.89); an `R` sharing its bar with another staff's or
  voice's notes was likewise drawn at the start of the bar. Now every `R` is a rest centred in
  its bar at its voice's height — voice one's one staff space higher than a lone `R1`, voice
  two's three lower, and `voice { R1 } { R1 }` draws both — and a bar every staff rests is
  spaced like a bare `R1` whichever voice holds the rest. A condensed staff whose parts rest for
  different lengths splits its rests where either part starts one, as LilyPond does. In a
  multi-bar rest the breve moves with the voice and the semibreve sits two positions above it.
  When two voices of a staff rest the same bars, the bar count is printed once, not once per
  voice.
- **A multi-measure rest centres in the room its bar actually leaves.** A key or time change
  printed after the bar line that opens the rest's bar, and a clef change printed before the bar
  line that closes it, now stay outside the space the rest centres in, as LilyPond keeps them —
  also when the change stands on another staff. The rest used to centre between the bar lines
  alone and sat too far left after a new signature (by half its width: 2.6 staff spaces after
  five sharps) and too far right before a clef.
- **A key change takes the room it draws.** A change whose cancellation naturals precede the
  new signature reserved only the glyphs' widths, without the kerning between the naturals or
  the gap LilyPond leaves between the naturals and the new signature, so the note after it was
  crowded in: up to 1.85 staff spaces short (four flats to five sharps: 0.92). The naturals and
  the new signature are now spaced as LilyPond spaces them, and the page reserves exactly what
  it draws. A key change also reads the clef in effect at its own moment — a clef change
  earlier in the line, or at the same bar written after the `key`, now places the accidentals
  (and so the naturals' kerning) for that clef rather than the one the line opened with.
- **A note with its stem down after a key or time change at the start of a bar is no longer
  pushed right.** The small extra gap a bar line leaves before a down stem was also given after
  a new key or time signature, where LilyPond gives none, so that note sat 0.1 to 0.2 staff
  spaces too far right and the bar came out that much wider. Bars opening on a key or time
  change now match LilyPond's; the gap after a plain bar line is unchanged.
- **The start of a bar is spaced from every staff, not only the one that needs the most room.**
  When a key or time change (or anything else) opens a bar on one staff only, LilyPond takes
  the gap each staff wants between the bar line and the first note and averages them, so the
  staves without the change pull the first note back in. Lily# gave the whole bar the widest
  staff's gap, so such a bar came out wider than LilyPond's — about half a staff space after a
  five-sharp key change on one staff of two. A bar whose staves all open alike is unchanged.
- **A bar that opens with a grace note is spaced as LilyPond spaces it.** The gap from the bar
  line to the grace note was a fixed 0.8 staff space, and a main note with its stem down added
  the small extra gap a bar line leaves before a down stem — although the stem that follows the
  bar line there is the grace note's, which always points up. The grace note now sits 0.68 staff
  space after the bar line as in LilyPond, and the main note and the rest of the bar follow
  0.12 closer.
- **Laissez-vibrer and repeat ties (`@laissezVibrer`, `@repeatTie`) are shaped and placed as LilyPond's.**
  They stood a fixed 0.4 staff space off the head's centre with a bow of their own; they now go
  through the same tie arithmetic as ordinary ties (the head they hang from, the dots, the staff
  lines), and their position, width and curvature agree with LilyPond's to the drawn digit. On a
  tab staff they are drawn as before.
- **A tremolo on a beamed note is drawn, and the beam makes room for it.** `a8:32[ a8:32]`
  drew no slashes at all, and the beam sat where it would without them. The slashes now hang
  inside the beam at LilyPond's slope and spacing, and the stems lengthen so they fit — a flat
  pair's beam rises from 2.81 to 4.0 staff spaces, as in LilyPond. `:64` on an eighth now draws
  three slashes, not two.
- **`rit.`, `accel.` and `rall.` are set at LilyPond's size, and their dashed line starts after the
  word.** The word was 10% small, and the dashes began at an estimated width that fell short of
  longer words, so the line ran through the end of "accel.". A chord or lyric row above the staff
  now also clears the word at the height it is actually drawn.
- **A form text (`~A _"meno mosso"`) under a chord row stays on its staff.** On a system that a
  chord row leads, the text was stacked above the row and drawn on top of the chord symbol; it now
  stands over its staff, and the chord row rises to clear it, as in LilyPond.
- **A grace note inside a cue is cue-sized.** The two reductions add (LilyPond's font size −4 plus
  −3); a grace in `cue { }` was drawn at an ordinary grace's size.
- **A lyrics row whose staff below is removed (`as removeEmpty`) no longer leaves that staff's room.**
  On a system where the staff under a lyrics row was hidden, the page still reserved the space of
  its clef and lines under the words, so the next system stood several staff spaces too low.
- **Smaller engraving repairs.** A short tie under the staff avoids a ledger line's position, and a
  tie over dotted notes clears the dots by the bow it actually draws. A kneed beam over colliding
  notes finds LilyPond's position. On a `combinedStaff`, a beam no longer joins notes across a
  change of the voice that engraves them.

### Diagnostics

- **A section written at different lengths is one warning, not one per part.** One extra bar
  in one part of a section that eleven parts and a chord row write used to raise eleven
  warnings — one on each part that was right, and none on the one that was not. It is now a
  single LYS2007 per section — "Section 'A' is not the same length everywhere it is written:
  9 bar(s) in part 'flute'; 8 bar(s) in part 'oboe', … and chords 'harmony'" — that says what
  the page does with each kind of shortfall and does not claim either length is correct. It
  stands on the odd one out — the part or chord row whose length the fewest share — and lists
  every part and track as a related location: a link in the editor's Problems panel, a `note:`
  line under the warning in `lysc check`. The quick fix pads every shorter one in one action.
- **A lyric line that runs out of notes says when a slur or a tie is why.** Since a slur or tie
  now holds its syllable (above), a slur written only as a legato mark over a lyric line swallows
  the syllables of the notes inside it, and a lyric `~` written for a tied note takes the next
  note instead. The "has no note to align with" warning now counts the notes of that bar a slur
  or a tie held and says what to do: write a phrasing-only slur as `@phrasingSlur` …
  `@!phrasingSlur`, which holds no syllable, and drop a `~` or `_` written for a tied note.
- **A section's pickup is checked against its own first bar.** `section A { partial 2 }` over a
  first bar that fills the whole meter drew no warning — a full first bar was taken for some
  later section's — and now reports "Pickup measure duration 1 exceeds the declared partial
  1/2". A section without a `partial` is no longer measured against another section's.
- **A phrase reference counts its beats in the bar check.** With `phrase riff { c4 d }`, the bar
  `riff e f |` was reported short, because the checker counted the reference as taking no time;
  it now plays the phrase in place as the page does.
- **`@!mf`, `@!p` and every other word glued to `@!` or `@` read as a mark name.** Some were
  refused as "Expected Identifier" before the name was even looked up.
- **The "music at the top level" error (LYS0020) survives an edit in the editor.** Deleting the
  first stray line could make the error vanish while later ones remained.
- **A phrase that refers to itself inside a `cue { }` is reported as a cycle, not a crash.**

### MIDI, MusicXML and the LilyPond twin

- **The `.mid` carries the lyrics, on the notes they are sung on.** Each syllable of a
  `lyrics { … }` block is a lyric meta event at the onset of the note it belongs to — a rest is
  not sung, a tie continuation holds its note, a hyphenated word is its syllables, a lyric
  bar line moves to the next bar — where the file used to carry no lyric events at all.

- **A tempo is played and exported in the beat it names.** `tempo 2 = 60` is sixty minims a
  minute: the `.mid` now plays 120 crotchets a minute, and the MusicXML writes
  `<beat-unit>half</beat-unit>` with `<sound tempo="120">`; `tempo 4. = 40` writes the dotted
  unit and plays at 60. Both used to take the figure as crotchets whatever the unit said.

- **A section's header reaches the MusicXML.** `section A { partial 8 }`, and a header's `key`,
  `time` and `tempo`, apply to every part's first bar of the section as they do on the page —
  the pickup is an implicit measure 0. A standalone header declaration no longer opens an
  empty `<part>` of its own, which the schema forbade and the importer could not read.

- **A `voice { } { }` span reads bare note values from where it opened, in every output.** A
  second voice used to restart at a crotchet (`c8 voice { d e } { f g }` drew f g as crotchets
  against d e's quavers), and the music after the span took a different length in each output.
  Every branch, and the music after the span, now read the value in force where the span
  opened — the rule the octave frame already followed. The twin writes the value out where
  LilyPond's own carry would differ.

- **Smaller repairs.** A `~` written after a rest (`c4 r4 ~ c4`) no longer sustains the note
  before the rest through it in the `.mid`; a grace note that closes one part's cell no longer
  shortens the next part's first note; `time 3+2/8` reaches the twin as `\time #'((3 2) . 8)`,
  which LilyPond 2.26.0 accepts (it rejects `\time 3+2/8`); the twin writes the crotchet a phrase
  body opens at, and the value a tuplet, cue or repeat body last wrote carries out of it as it
  does on the page.

- **A `voice { } { }` span in a combined part reaches the twin as one voice.** Inside a
  `combinedStaff` the page reads a span's blocks as one voice's simultaneous music — the
  combiner chooses between the silences they hold — but `lysc ly` wrote them as separate voices
  (`<< { R1 } \\ { s1 } >>`), which LilyPond voicifies inside `\partCombine`, drawing its rests
  apart and warning "too many colliding rests". The twin now writes `<< { R1 } { s1 } >>`. A
  span on a plain or condensed staff keeps `\\`, the page's voice-one / voice-two reading, and a
  part played both by a combined staff and by another staff keeps `\\` with a warning.

## 0.7.0

A chord symbol is spelled and raised the way LilyPond draws it, a `layout { }` block gathers
the score-wide display switches, staff groups nest, and the drum and tuning tables are
LilyPond's whole ones. Nine things a 0.6.0 book could write now print differently or are
refused; they come first, each with what the compiler says.

### Breaking changes

- **A chord's quality prints LilyPond's symbols by default.** A book compiles unchanged but
  prints `C°`, `C+`, `Cø`, `C°7` and a drawn triangle for a major seventh where 0.6.0 printed
  `Cdim`, `Caug`, `Cm7♭5`, `Cdim7` and `Cmaj7`. `layout { chordQualities words }` restores the
  lead-sheet spelling (see Language below).
- **`removeEmpty` leaves the part header for the score's staff item.** `part lh { clef bass
  removeEmpty all }` is refused ("Unknown part property 'removeEmpty'"); write `staff lh as
  removeEmpty all` in the score instead, so a full score can hide a staff its part sheet keeps.
- **A `fonts { }` entry follows a generic family with `as`.** `fonts { chordName serif }` is
  refused ("'serif' is a generic family and takes quoted face names"); write
  `chordName as serif`. A bare word after a key is now the next key, which is what lets an
  entry carry a size and a style.
- **`paper { topSystemPadding }` is retired.** Nothing read it and LilyPond has no such
  variable; a book that writes it is refused as an unknown paper key. The padding under the
  header is `topSystemSpacing { padding N }`.
- **A MIDI-only score row is a part name and nothing else.** `score main { staff rh  lh
  instrument violin }` is refused ("'instrument' is not something a score can hold"). The row's
  `instrument` / `octave` options were never read — the MIDI takes both from the part — so no
  output changes.
- **The drum name `hhs` is gone.** It claimed a splash hi-hat, which LilyPond does not have,
  and drew and played a pedal hi-hat. It now reads as an undefined phrase; write `hhp` for the
  pedal hi-hat or `cyms` for LilyPond's splash cymbal.
- **`@feather` takes `right` or `left`, nothing else.** The tempo words `accel` and `rit` were a
  second spelling of the same two directions, and the same words name the `@accel` / `@rit`
  text spanners. `@feather(accel)` is now ignored with a warning ("Unknown annotation
  `'@feather(accel)'`"); write `@feather(right)` for accelerando and `@feather(left)` for
  ritardando.
- **The tunings `standard` and `uke` are gone.** They were Lily#'s own second names for
  `guitar` and `ukulele`; every tuning word is now LilyPond's. `tuning standard` is refused
  ("Unknown tuning 'standard'", with the list of names); write `tuning guitar` or
  `tuning ukulele`.
- **A section's opening pickup is written in the section header, and only there.**
  `section A { partial 4  rh { … } lh { … } }` shortens the opening bar for every part at once,
  and beside part-major cells a standalone `section A { partial 4 }` does the same. A `partial`
  written in a part's music within the section's first bar is refused ("A pickup at the start of
  section A belongs to the section header"). Later in a section, `partial` in the music still
  shortens the bar it stands in, written in every part that shares that bar.

### Language

- **`paper { raggedBottom }` keeps every page's systems at their natural spacing.** LilyPond's
  `ragged-bottom`, as a bare flag beside `raggedRight`. Without it only the last page is ragged
  (LilyPond's `ragged-last-bottom` default, which Lily# shares), so a `pageBreak` that leaves one
  system on a first page justifies that system to the page bottom — the title half a page above
  the staff, in both engines (measured on 2.26.0: the staff at 91.12 of a 169.01-space page in
  each). The editor completes and colours the word; the `.ly` twin does not write it, as it does
  not write `raggedRight`.

- **A `break` inside a bar breaks the bar across two systems.** `c4 d break e f |` ends the
  first system after `d` with no bar line and opens the next with `e`, with no bar line and no
  bar number — LilyPond's `\break` at that moment (measured on 2.26.0: the second system's bar
  lines and its first note land where LilyPond's do). Every part, chord row, lyrics row and
  empty `| |` gap of the score is cut at the same beat, `pageBreak` does the same for the page,
  a repeated section breaks at every play, and bar numbers keep counting bars. A `break` right
  before a bar line (`e2 break |`) is the bar-line break it always was. Where some part holds a
  note sounding across the break, or a beam, tuplet or percent repeat runs across it, or the
  bar is unmetered, the bar stays whole, the break falls to the next bar line and LYS1037 names
  the part and the reason (LilyPond splits under a sounding note and draws the rest of the bar
  empty; Lily# declares that divergence rather than draw it). Until now every mid-bar `break`
  silently fell to the next bar line.

- **A bar split by a section boundary is one bar to the bar check.** When a section ends on a
  short bar and every section the form plays after it opens with exactly the rest of that bar
  — a repeat sign or a volta bracket standing mid-bar, `|: A [1. B] :| [2. C]` with A ending on
  the half bar and both endings opening with the other half — neither half warns: no LYS2001 on
  the last bar, no LYS2006 pickup nudge on the first. The exemption is read off the form's play
  order per part and holds only when every neighbour completes the bar exactly; one that does
  not brings both warnings back. The page counts the two halves as one bar too — the bar
  number does not advance across the boundary and a system opening with the second half
  carries no number, as LilyPond's currentBarNumber does not advance at a mid-bar repeat sign
  — while the author's bar line between them stays drawn. A second or later ending is read
  against the repeat's body, not the ending before it, so it is exempt the same way; its
  number, though, keeps counting, as LilyPond's does (bar numbers continue through
  alternatives; only the position in the bar is restored at each one).

- **`layout { }` gathers the score-wide display switches.** The third block of the `fonts`
  / `paper` shape: an unnamed `layout { … }` at the top level is the file's default, a
  named `layout chart { … }` is a per-score declaration a score references as `layout
  chart` (or overrides in part with `layout chart { barNumbers none }`), and the reference
  replaces the default for that score alone. What belongs here and not in `paper`: a switch
  among a few drawings, with no unit and no grob scope — a length or a justification flag
  stays in `paper`. Seven keys, each a closed vocabulary, none reserved:
  - **`marks stacked | beside`** arranges a section label and the tempo mark at the same
    bar. `stacked` is the default and LilyPond's: the boxed label break-aligns to the
    key/clef column, the metronome mark to the meter column, and where their inks meet the
    label stacks over the tempo. `beside` is the chart's one line — the label's box at the
    line-start edge with the tempo to its right, the digits on the label's baseline
    ("[Chorus] ♩ = 132"); the pair is reserved and moved as one, so a chord symbol or a high
    note under either lifts both. A mid-line label stays centred on its bar and a
    mid-measure `tempo` keeps its note column either way. The `.ly` twin has no spelling
    for `beside` and warns (LilyPond has no such pair).
  - **`barNumbers lines | none | every N`** says which bars carry a printed number, in
    LilyPond's vocabulary. `lines` is the default and LilyPond's: the first bar of every
    line after the first. `none` prints no numbers. `every N` prints every bar whose number
    is a multiple of N wherever it stands in the line, and only those — under `every 2` a
    line opening on bar 3 opens with no number, as LilyPond's `every-nth-bar-number-visible`
    prints it (the visibility function answers before the line-start rule). A pickup is bar
    0, so the multiples are of the displayed number. The `.ly` twin writes the same LilyPond
    words into its `\layout` block (`\remove Bar_number_engraver`; `barNumberVisibility`
    with `BarNumber.break-visibility = #end-of-line-invisible`), so the two pages number
    the same bars.
  - **`accidentals default | modern | modernCautionary | forget | noReset`** says which
    notes carry a printed accidental — LilyPond's `\accidentalStyle` table, transcribed for
    the styles whose context is the staff. `default` is the 18th-century style Lily# has
    always drawn (an alteration holds to the bar line, in its own octave). `modern` is Kurt
    Stone's: cancelled in other octaves and in the next measure too, and with no
    restore-natural. `modernCautionary` prints the accidentals `modern` adds in parentheses.
    `forget` remembers nothing, so every note is read against the key signature alone;
    `noReset` never forgets. LilyPond's voice / piano / choral families name a context a
    score-wide switch cannot name, and its neo-modern, teaching and dodecaphonic families
    need rules of another kind: those are absent, and a style the table does not hold is
    refused at the word. The `.ly` twin writes `\accidentalStyle modern` at the head of each
    part's music. Under a style that remembers past the bar line (`modern`,
    `modernCautionary`, `noReset`) the preview recompiles an edited section whole, so it
    answers a keystroke a little more slowly.
  - **`sectionLabels boxed | plain | none`** says how a `form` section's name is drawn.
    `boxed` is the default and the frame Lily# has always drawn — a Lily#-own picture, since
    LilyPond's `SectionLabel` draws the bare string. `plain` drops the frame and engraves the
    name alone, which *is* LilyPond's own picture, and the twin writes `\mark \markup` with
    no `\box`. `none` engraves no section names at all, which is what a part sheet wants, and
    the `.ly` twin then writes no `\mark` either, so the two pictures stay one picture. It is
    a display switch: the form still plays the section, and MIDI and MusicXML are untouched.
  - **`partCombineText true | false`** says whether a `combinedStaff` prints `a2` / `Solo` /
    `Solo II`. `true` is the default and LilyPond's; `false` is its `printPartCombineTexts =
    ##f`, which the twin writes. With the words off no text item is made at all, so nothing
    is drawn and nothing is reserved — the combining itself is unchanged.
  - **`chordQualities symbols | words`** says how a chord's quality is spelled after the root.
    `symbols` is the default and LilyPond's: the four qualities LilyPond's own exception table
    names print `C°`, `C+`, `Cø`, `C°7`, and a major seventh prints LilyPond's drawn triangle
    (see the next entry). `words` prints `Cdim`, `Caug`, `Cm7♭5`, `Cdim7` and `Cmaj7`, the
    lead-sheet spelling every book printed before this version. Every other quality is the
    same either way, because LilyPond spells the rest with digits too. It is a different
    question from `chords NAME as names | roman`, which says which *quantity* a row shows and
    stays on the row; the two compose, and a Roman degree row is unchanged by this key. With
    the default, the chord row stands where LilyPond 2.26.0 puts it, to nine digits.
  - **`minorChords upper | lower`** says whether a chord with a MINOR THIRD prints an
    uppercase root with its `m` (`upper`, the default and LilyPond's) or a lowercase root
    with the `m` dropped (`lower` — LilyPond's `chordNameLowercaseMinor`, which the twin
    writes on the `ChordNames` context). The test is the third, so `Cdim` lowercases too
    and a `sus` chord never does; the slash bass keeps its capital, as LilyPond's
    `chordNoteNamer` does. Measured on LilyPond 2.26.0: with both keys set Lily# spells
    `c°` `C+` `cø` `c°7` `a7/C` — character for character what LilyPond prints for the same
    chords. Neither key reaches MIDI or MusicXML, where a chord is data.

  The editor completes the block pre-filled with the defaults, the keys, and each key's
  words, and colours them inside the block; an unknown key is an error and a bad word is
  refused on the word. A book that writes no `layout` block is unchanged.
- **A chord symbol is raised where LilyPond raises it, and a major seventh can be its
  triangle.** Everything between the root and the slash bass — the digits, the `sus` / `add`
  words, an altered tension's ♭/♯ — is now set in a raised, reduced run, which is LilyPond's
  `super-markup`: three font-size steps down (1.8500 against the root's 2.6165) lifted by
  `magstep` of the symbol's own step (1.1892). The root, the minor `m`, the `+` and `°` of
  the symbol vocabulary and the slash bass stay on the baseline, as LilyPond leaves them, so
  a plain triad and a bare `Cm` are unchanged. Under `layout { chordQualities symbols }` (the
  default) a major seventh is LilyPond's `majorSevenSymbol`: a drawn triangle, 1.0703 wide and
  0.9204 tall at stroke 0.1, traced as three round-capped segments the way `ly:round-polygon`
  traces it — never a character, since no text face carries one. Every number was read off
  LilyPond 2.26.0's own output rather than derived. The symbol is narrower (a digit at 71%) and
  taller (the lift), so a chord row reserves a different band and a tight line can break
  elsewhere. Lily#'s `Dmaj7` ink is now `(0.000000 . 2.497137)` where LilyPond's is
  `(0.0 . 2.5008)` — the `j` descender Lily# used to hang below the baseline is gone, because
  LilyPond never had one there.

- **A `fonts { }` entry carries a size and a style, not only a face.** After a key, in any
  order: quoted faces, `as serif|sans` (follow a generic family), `step ±n` (LilyPond
  `font-size` steps relative to the role's default — six steps double), `size n` (an absolute
  em in staff spaces), and `bold` / `italic` / `regular` (combine; `regular` clears; a
  written style replaces the engraving's, so `text bold` is bold and upright). `mark "Charis
  SIL" step +1 bold` is one entry. The size and the style resolve like the face — the role's
  entry, then its group's, then the engraving — for the roles whose drawing and reserved
  space both read the plan: `title composer instrument lyricText stanza chordName fretFrame
  tempo mark pedal navigation text dynamics partCombine barNumber tuplet volta ottava bend
  tabTechnique clefOctave tabFret meter`; `fingering` and `figuredBass` are Emmentaler digit
  runs and take a size (the glyph's own font-size steps — design, em and box together) but no
  style (LYS8018); `tabFret step` moves the fret digit and what is measured from it (its
  column, the string-line bite, the stem's near end, a tie's clearance), not the string
  spacing; `meter` is the compound numerator's `+` alone and widens the signature's column
  with it. A chord symbol's accidental and a metronome mark's note step with their text.
  The twin writes a `step` as `\override Grob.font-size = #n` (and a style as `font-series`
  / `font-shape`) in the `\Score` context, the header roles as `\markup \fontsize`; a `size`
  has no LilyPond spelling and is warned about. **The redirect is spelled `chordName as sans`**
  — a bare word after a key is now the next key, so `chordName serif` opens an empty `serif`
  entry and is refused. `step`/`size` on a generic family is refused
  (LYS8015), a value out of range (`step` ±12, `size` 0.5..20) is LYS8016, both sizes in one
  entry is LYS8017. The editor completes the attributes after a key and inside an open entry,
  and colours them in the block.

- **A spaced dot inside `<< … >>` holds the member before it one more share.** `<< c . d >>4`
  is two shares against one in the quarter — the swing figure, spelled as the convention
  spells it, `tuplet 3/2 { c4 d8 }` — and `<< c . . d >>4` is `c8. d16`. The dot is a share,
  not the 1.5× of a duration dot: inside a group there is no duration for a dot to belong
  to, so it is written as its own token, and glued (`c.`, `3.`) or leading it is reported
  (LYS0023). The tuplet is spelled from the total number of shares; a member no single note
  can spell is written as tied notes. A `~` inside the group is reported with this spelling
  to use instead.
- **A `<< … >>` member carries what a note carries.** A script, a fingering, a dynamic, a
  string number and a slur mark are written on the member (`<< c@accent e\3 g( a) >>`) and
  reach the page, the MIDI, the MusicXML and the twin. On the group, a string number is every
  member's (`>>4\2`), and a tie or slur mark written after `>>` hangs on the last member. Other
  marks on the group still warn (LYS4008) — write them on the member.

- **`time none` is engraved.** Senza misura was read by the parser and the validator and
  ignored by the page, which kept filling 4/4 bars under it. Now, from `time none` to the next
  `time N/M`, a measure ends only at a written `|` (still drawn, still a place the line may
  break), no time signature is drawn for it, no automatic beam is made (write them), and the
  bar number does not advance across the span — the bar after the unmetered ones carries the
  same number, as LilyPond's `\cadenzaOn` (`Timing.timing = ##f`) numbers it. Written at the
  top, in a section header, or in the music, per part like any `time`. The twin writes
  `\cadenzaOn`, a `|` inside it as `\bar "|"` (a bare `|` is only a bar check there), and
  `\cadenzaOff` before the returning `\time`; `lysc layout` reports the meter as `none`; the
  MIDI conductor track writes no meter event for it and keeps the last one, as LilyPond's
  performer does.

- **A pickup can be declared mid-section, in the music.** `partial` says "the bar it stands in
  is this long". A section's opening pickup stays in the section header, for every part at
  once (see Breaking changes); after the section's first bar, a part's or voice's music takes
  it at the bar's start — `… | partial 2. r2. | …` closes a three-beat bar and the meter
  resumes after it. It is per part, like a mid-music `time`: every part sharing the bar writes
  it, and a part that omits it keeps a full bar, which the cross-part check reports. (LilyPond's `\partial` moves one clock for all staves; Lily# keeps a bar length per
  voice.) The top level of a structured file and a part header hold no bar and still refuse it
  (LYS1024). The completion offers `partial` in music again.

- **Hara-kiri is the score's, not the part's: `staff m as removeEmpty true|all`.** `removeEmpty`
  leaves the part header — where it made a part hide its empty systems in every score it was
  placed in — and joins `lines` as a selector of the staff item, chained after one `as`
  (`staff m as lines 1 removeEmpty all`, either order). The full score hides the empty systems
  and the part sheet of the same part never does, which one part-global value could not spell;
  LilyPond's `\RemoveEmptyStaves` is likewise a context mod written in `\layout` or a staff's
  `\with`, never on the music. A part header now refuses the word as an unknown property, like
  `lines` since 0.3.0; `pedal` stays on the part. Ossia takes the selector (and is hara-kiri
  regardless); a tab item takes neither. The editor offers `as removeEmpty` after a staff name
  and its values after it.

- **LilyPond's whole drum and tuning tables.** The drum vocabulary grows from 30 names to
  LilyPond's 63 — the Latin and accessory percussion: `hibongo` (`boh`), `hiconga` (`cgh`),
  `hitimbale` (`timh`), `claves`, `maracas` (`mar`), `cabasa` (`cab`), `guiro`, `triangle`,
  `hiwoodblock`, `sidestick` (`ss`), `splashcymbal` (`cyms`) and the rest — each at the staff
  position, notehead and GM key of the LilyPond table that places it. `shortguiro`, `longguiro`
  and `guiro` share a line and a head, and LilyPond tells them apart by a staccato or tenuto
  mark, which the page draws. The tunings grow from 7 words to 32, every
  `\makeDefaultStringTuning` of LilyPond's named as its symbol without `-tuning`:
  `guitardropd`, `guitardadgad`, `guitar7`, `bassdropd`, `violin`, `viola`, `cello`,
  `mandolin`, `banjoopeng`, `tenorukulele` and more. A string number goes up to `\7` for the
  seven-string guitar. Both tables are pinned to LilyPond's, row by row and string by string.
- **A bowed or plucked preset frets its tab on its own strings.** `instrument violin`, `viola`
  and `cello` shown as a `tab` fell back to the guitar's six strings; they take LilyPond's
  violin, viola and cello tunings. `mandolin` (treble clef at sounding pitch, the violin's
  strings) and `banjo` (the guitar's octave-down treble clef, LilyPond's open-G banjo tuning)
  are new presets.
- **Staff groups nest.** A `grandStaff`, `staffGroup` or `choirStaff` holds `condensedStaff
  { … }` and `combinedStaff { … }` members beside its staves — `staffGroup { condensedStaff
  { fl1 fl2 } staff ob }` is the woodwind bracket — and any group may stand inside any other,
  at any depth, drawn as written: the piano's brace inside the orchestra's bracket. As in
  LilyPond 2.26.0, measured: each delimiter clears its parent's ink (a bracket by 0.8, a brace
  by 0.3), the space between two staves follows the innermost group they share, and a span bar
  crosses a gap when a `grandStaff` or `staffGroup` holds both staves, never a `choirStaff`.

### Editor

- **The completion popup names every construct the grammar takes.** An audit of the popup
  against the grammar found sixteen spellings a book could write that no list offered; they are
  offered now, each compiled where it is offered. In music: `cue { }`, `q` (repeat the chord),
  the document's phrase names as references, and the navigation marks (`segno`, `to coda`,
  `ds al fine`, …) the form list already had. In a section-major section: the `lyrics NAME sings
  PART { }` and `chords NAME { }` cells. At the top level: `transpose`, `using "file.lys"` and
  `drummap { }`. On a score header, before its brace: the quoted basename, `transpose` and
  `pitch`. In a score body: the declared parts as bare MIDI-only items, the five clefs before a
  `staff` / `ossia` part, the tunings before a `tab` part. In a lyrics body (a section's
  `lyrics` cell, a track's inner section) the verse headers `[1. ]` `[2. ]` `[1-2. ]` `[~1. ]` —
  and nothing else: that body fell through to the music list and proposed pitches at every
  syllable. After `time`: `none`. After `tempo`: the `shuffle` feel beside `swing`. Inside
  `@feather( )`: `right` / `left`; inside `@bend( )`: a semitone count; `@arpeggio(bracket)`.
  Two lists that were hand-written copies of the compiler's now read it: the nine key modes
  (`SyntaxFacts.KeyModeVocabulary`, which the parser and its "Unknown mode" message read too)
  and the override targets (`SupportedGrobOverrides`, the list LYS1029 enforces); the
  navigation marks and the tempo feel words are published the same way.

- **The tab row completes its style, and the last hand-written completion tables read the
  compiler.** After `tab NAME` (and `tab TUNING NAME`) the popup offers `as numbers` / `as full`
  before the next render item, as `staff NAME` offers `as lines` and `chords NAME` offers `as
  roman`; after `tab bass` — a tuning word that is a legal part name too — the parts and the
  selector both. The printed ottava spellings `8va` `8vb` `15ma` `15mb`, which the compiler has
  always read, are rows in the `@` list beside `ottava` / `quindicesima` (before, "8va" only
  found the `ottava` row). Three lists that were copies now read one vocabulary each: the score
  body's fifteen render items (`SyntaxFacts.ScoreItemKeywordVocabulary`, held to the parser by
  the same measurement that checks the grammar's ScoreItem), a section header's five directives
  (`SyntaxFacts.SectionSettingVocabulary`, which the parser's stray-item message now spells
  from), and the paper block's `size` key; the signature each `key` tonic row describes is asked
  of `KeySpelling` rather than typed. GRAMMAR.md gains the `UsingDecl` production it had called
  "reserved for multi-file support" and lists the section-scoped `override` under SectionItem.

- **The paper block's flags are completed from the reader's own table.** `raggedRight` was the
  one paper spelling the completion listed by hand instead of reading from the vocabulary, so a
  flag added to the reader (`raggedBottom`) would not have reached the popup; both now come from
  the same list the reader validates against, each with its one-line help.

- **A quick fix pads a short section voice with bar lines.** On an LYS2007 squiggle — a
  `section A` that writes fewer bars in this part or chord row than in another voice of the
  section — the lightbulb offers "Add N bar line(s) to section A (| |)": bare `|` appended after
  the voice's last item, one per missing bar, plus one to close a bar the voice left open
  (`{ g2 g }`). The edit is re-validated before it is offered, so it is only shown when it
  makes the warning go. Quick fixes now read the same diagnostics the Problems panel shows
  (until now only parse errors reached the lightbulb) and match the caret anywhere inside a
  squiggle, not only at its first character.
- **A lyrics cell shorter than its section is an LYS2007 too, with the same quick fix.**
  `lyrics words { section A { la la | } }` under a two-bar melody A — or `lyrics words sings
  vocal { la la | }` beside a two-bar part block — warns on the cell's name ("spans 1 bar(s) in
  lyrics 'words' but 2 in part 'melody' — the track sings nothing over the remaining bar(s)"),
  and the lightbulb offers "Add 1 bar line to section A (|)" / "… to lyrics words". The other
  direction stays silent: a lyrics cell longer than its music is a stacked verse (verse 2 over
  the same bars), never a claim about the section's length, and lyrics cells alone (no part,
  no chord row) have nothing to be short of. Until now a lyrics track was left out of the
  comparison entirely.
- **A ```` ```lily# ```` fence in a Markdown file renders as the score in VS Code's built-in
  Markdown preview**, the way a ```` ```mermaid ```` fence renders as a diagram; the language's
  name is the one fence word. A fence draws one picture and says which: it writes exactly one
  `score { }`, as a file does, and is refused with the reason when it writes none or two (a
  first cut let a fence imply its score from its parts; that quietly dropped everything a
  score names — lyrics, chord rows, tab — so it went). The fence is drawn by the language server and inlined as SVG; while it
  renders, the source stays in view, and a syntax error is shown with its line above the
  source. The picture takes the column's width and follows the dark theme. In the editor the
  fence is coloured as Lily#. Opening a Markdown file no longer costs anything: the language
  server starts only when a score is opened or a fence needs drawing. A fence is laid out as a
  snippet, LilyPond's `ly:one-page-breaking`: one page as tall as the music, no automatic page
  break, a `pageBreak` a plain line break, the systems at their natural spacing — and the page
  as wide as its widest system (or its title, when that is wider), so a two-bar example is a
  two-bar picture, not a sheet of A4 with two bars in its corner. A `paper { }` inside the
  fence overlays that.
- **Right-click one or more `.lys` files in the Explorer to export them all at once.** The
  context menu gains a *Lily#: Export* submenu — PDF, SVG, PNG, LilyPond, MusicXML, MIDI,
  VOCALOID — that asks for a folder and writes every score of every selected file there, named
  as `lysc --all` names them (the `main` score takes the file's name, every other score appends
  its own: `song.pdf`, `song-sub.pdf`; a `.vsqx` holds one arrangement, so it takes the first
  score and the log says which were left out). A file open in an editor is exported as it
  stands, unsaved edits included, as the preview shows it. Two selected files that would share a
  name are pointed out before anything is written; an existing file is overwritten, as the CLI
  does. The same commands sit in the Command Palette for the score being edited. Until now the
  preview's Export button was the only way out, one file and one score at a time.
- **`lilysharp/export` takes a file by path and `all`.** The request the preview's button
  sends now also accepts `path` (a `.lys` that is not open, read with its `using` includes),
  `all` with `outputDirectory` (every score, the CLI's names), and answers with `outputPaths`
  and `warnings`; the one-score call is unchanged.
- **Completion reads the construct it is in, whatever its header spells.** A chords track's own
  body offers `section` and the section names, not chord names (a chord written beside a
  track's sections is dropped); a lyrics track completes the same with `sings PART` in its
  header as without it; a silent `section ~B { }` completes like `section B { }`; a score with
  any header option (`score main "out" transpose d pitch concert {`) offers its render items
  where it offered the music list; and the staff row is read by its grammar, so `staff treble
  melody |`, `staff ~m |`, `staff m "Violin I" |` and `staff m as lines 1 |` each offer what
  can follow. Every legal spelling of every score row is pinned by a test.
- **A scaffold names what must exist, and leaves free what it creates.** `lyrics … sings`
  writes the only declared part, opens the part list when there are several, and writes no
  clause when there is none — it used to type the keyword `part` there. `score` takes the
  book's only form (it typed `main` into a book whose form is `verse`, LYS1018), and `form`
  takes `main` while it is free, else the first free `mainN` (it typed a duplicate, LYS1017).
- **A `fonts` entry offers `step` and `size` first**, then the styles, `as` and a quoted face,
  and offers a second face after the first, which is how a fallback chain is written.

### Fixed

- **A slur on cue notes reads the cue stems and accidentals.** A cue slur started from the
  cue head since last week, but the stem it attaches to still stood where a full-size head's
  stem would, and the accidentals it avoids were full size: `cue { e4( a4 d'4 c4) }` started
  its slur 0.49 space right of LilyPond's, and a slur over a cue sharp or flat stood up to
  0.87 space taller. Both now read the cue font, as LilyPond's CueVoice does (measured on
  2.26.0).

- **Cue beams and cue spacing are LilyPond's.** A beamed cue group was drawn with a full-size
  beam: 0.48 space thick instead of 0.35, and 1.06 space too high because its stems took the
  full-size length. Cue notes were also spaced as full-size notes wherever a minimum decided
  the gap: beamed cue sixteenths stood 1.804 apart where LilyPond puts 1.315, a cue sharp or
  flat widened its gap by up to 0.84, and a cue note after a bar line stood 0.41 late when it
  carried an accidental. The beam now takes CueVoice's thickness, length and cue-sized stem
  attachment, and every part of a cue note's spacing box is read at the cue size. On the
  LilyPond books compared, every cue beam, cue gap and cue slur now matches. One general
  closing gap moved with it. A note before a bar line whose own ink is narrower than the
  spacing increment kept the increment as its minimum; it now takes its own, as LilyPond
  does. No full-size book moved.

- **A beat slash is spaced as LilyPond spaces it.** A `repeat percent` whose body is shorter
  than a bar draws a slash for each repetition and, until now, left too much room after it —
  a whole notehead's width of space before the next note, and as much again before the bar
  line, so a bar of `repeat percent 2 { c16 d e f } repeat percent 2 { g8. c16 }` came out 1.7
  spaces wider than LilyPond's. LilyPond treats the slash's column as a column with a grob but
  no note head: the spring out of it is the plain duration space less the notehead increment,
  and the bar line stands off the slash group's own ink. Both are now read that way (measured on
  2.26.0: slash to next note 3.600000, dotted slash to bar line 4.057645, exact on both sides —
  `audit/lp-geometry` `percent.beat-slash.*`). On a tab staff the sign is one-and-a-half-sized
  and the bar line stands off THAT group, on a staff-plus-tab system as on a tab alone
  (5.936467, exact).

- **A `score { }` pasted into the file now appears in the preview's score picker at once.**
  The preview host skips sending the webview a picture identical to the one it already
  shows, and the key it compared was the picture and the error banner alone. A second
  score pasted below the one being drawn changes nothing in the picture, so the message
  that carries the picker's list was skipped and the new score did not appear until some
  later edit happened to move the picture. The picker's list and the drawn score's name are
  part of the key now (an unchanged picture still posts, cheaply: the webview compares the
  page markup and keeps every page).

- **A note typed into an empty bar no longer vanishes from the preview.** With `g2 g | | | | d1 | c |`
  open in the editor, typing an `e` into one of the empty bars drew that bar still empty — the
  bar count unchanged, one note gone — and, depending on the edit history, a note elsewhere
  in the section could disappear or reappear with each keystroke. The preview's collect resume reuses the previous keystroke's measures past the
  edit; a measure whose closing bar line stood exactly at the insertion point was read as
  untouched, although text inserted there lands before that bar line, inside the measure, so
  the old empty bar was adopted over the one just typed. The measure ending at the edit is
  now walked live. `lysc` and every export were unaffected (they compile from scratch); only
  the live preview reused a stale bar. The net that guards this reuse now also types a note
  at both edges of a bar line in every fixture, which found one more stale reuse: after an
  edit above the form line, a `segno` / `coda` / `to coda` / `fine` / `_"text"` written on the
  form line kept its pre-edit source position in the preview (a click on the sign jumped to
  the wrong column); the form-line mark is now a header read the resume verifies.

- **The preview's reuse of the previous keystroke was audited edge by edge, and four more
  stale reuses were closed.** A sweep of 36 edit shapes over every fixture and sample (a note
  or bar line at either edge of every body, a duplicated or deleted note, an annotation added
  or removed, edits in phrase bodies, the form line and the file ends) found 88 keystrokes in
  258 books where the preview differed from a full compile; after the fixes it finds none.
  The shapes: a note typed after a body's last item (before the `}`) or before its first,
  which the previous keystroke's measures were reused across; a bar line or note typed at the
  start of a body written as phrase references, where the reuse resumed one node late; an
  empty bar typed into a chord row of a two-part piece, after which the chord names of every
  section were placed at both their old and their new bar (16 names for 10); and a bar line
  typed at section level, outside the part blocks of a `partial` piece, which the reuse did
  not see as a change to the section. `lysc` and the exports were never affected.

- **A part written as phrases, a multi-measure rest or a repeat is measured at its played
  length when the page decides how long a section is.** The page counted one bar per written
  token — `R1*4` was one bar, `repeat unfold 13 { … }` its body once, a phrase reference
  nothing — so a section whose longest voice was written that way (`lh { p_bass p_bass p_bass }`
  beside a shorter `rh`) never padded the short part, and every part after it drifted a bar or
  more out of alignment while LYS2007 claimed the part was "padded with rests to align". The
  count now reads all three off the source, with the same edge rule as the engraver (a `|`
  right after a phrase or a repeat confirms its close; a `|` opening a phrase's body is an empty
  bar), and agrees with the validator's count on every fixture and sample.
- **The MusicXML carried no string number and no fingering, on any note.** `c4\3`,
  `<e dis'>4\5\4` and `c4@finger(1)` reached the page and the twin but left the note's
  `<technical>` empty; they are written now as `<string>` and `<fingering>`. A chord's outside
  list pairs with its members as the page pairs them (a member's own `\N` wins, the last outside
  one repeats), and a string number on a `<< … >>` group is every member's that names none.
  The importer reads them back (`lysc import`): a `<string>` is the note's `\N`, a numeric
  `<fingering>` its `@finger(N)`, each inside the brackets when the note is a chord member.
- **A string number on a `<< … >>` member or group was dropped in silence.** `<< c\3 e\2 g >>`
  printed no strings and raised no diagnostic; it is applied now.
- **A slur mark after `>>` was dropped from the page and then blamed on the `)`.** `<< c e g >>4( d)`
  drew no bow and warned that the `)` had no `(` (LYS4010); the MusicXML had the slur all along.
- **`paper { spacingIncrement }` did nothing.** It was parsed and read by no spacing rule, so
  every page spaced its notes on the built-in 1.2. It reaches the springs now, carried with the
  shortest duration as LilyPond's `Spacing_options` carries them: a ragged line of quarters,
  eighths and sixteenths is 74.95 / 86.89 / 98.83 staff spaces long at 1.2 / 1.5 / 1.8 in both
  engines, where Lily# drew 74.95 for all three.
- **A unisono after a part-two solo lost its "a2".** On a `combinedStaff` the label looked for
  its note in part one, which LilyPond does not engrave there, found nothing, and the next
  label overwrote it. It hangs on part two's engraved head now, and such a passage prints
  LilyPond's Solo II / a2 / Solo / a2.

### Engraving

- **A system no longer settles onto the raised part of the chord symbols below it.** A chord
  symbol's quality is drawn raised and reduced (LilyPond's `\super`), and the raised run — not
  the root's capital — is the top of the symbol's ink. Ten measuring passes still priced the
  symbol as one unraised run, among them the one that reserves the room a chord row leading a
  later system stands in, so the page reserved a box 0.59 staff spaces shorter than the symbol
  it drew and the system above came down by that much; the same stale box also made every
  symbol 1.71 too wide to the horizontal springs, so bars with chord names were spaced a little
  loose. Measured against LilyPond 2.26.0 (probe `chord-superscript-row.ly`): with a raised
  digit in the row LilyPond holds two systems 10.775757854 apart against 10.182224744 without,
  a difference of 0.593533110 which is the raised run's own ink, and Lily# now reads the pair
  to face bits. Three snapshots move.

- **Tab fret digits keep LilyPond's clearance between columns, not a readability gap.** The
  room a tab staff reserves between one column's fret digits and the next's was 0.6 staff
  spaces of clear air, a Lily# choice made so single- and two-digit frets read at one density.
  It is now LilyPond's own rod: each digit's box widened by the default `extra-spacing-width`
  (0.1 a side) and the spacing spanner's padding (0.1) — 0.3 between the inks. The digits
  themselves are still Lily#'s enlargement of LilyPond's tiny fret numbers. Measured on a
  16th-note bass line (2.26.0): with 0.6 every 16th-to-16th spring's reservation reached the
  spring's ideal and the line could not be compressed at all, so a four-bar system LilyPond
  squeezes to 73% was split in two; with LilyPond's clearance the four bars sit on one system as
  LilyPond's do, and a whole bass-tab book lays out in LilyPond's number of systems. Every tab book
  with adjacent digit columns draws a little tighter (284 of 925 in the sweep, 13 snapshots).
  To compare a book with its `.ly` twin, write `fonts { tabFret size 2 }` first so both pages
  carry near-equal digits.

- **A section name's box is the size of LilyPond's rehearsal mark.** The label's em followed
  LilyPond's `\sectionLabel` grob (`font-size` 1.5, 2.616 staff spaces) while its position
  already followed the rehearsal mark's — and the `.ly` twin spells a `form` section name
  `\mark \markup \box`, a rehearsal mark, at `font-size` 2 (2.772). The box now takes that em
  and the frame padding that goes with it, so an `A` boxes 2.744 tall as the twin's does
  instead of 2.60. Measured on a titled page against the pinned twin: the first staff's top
  line stood 0.14 above LilyPond's and now stands on it (the ledger's
  `page.section-label.first-staff-refpoint` goes −0.140 → +0.003, and the `form`-spelled and
  `@mark`-spelled twins of one book read one number at last). Every book with a section name
  moves by the box's growth — 234 snapshots, and a sweep of the 599 tracked books plus 323
  bass-tab books moves 460 — with no system or page count changing; four bass-tab books whose
  first page was full to the last space carry one system over to the next page. LilyPond's
  own `\sectionLabel` size stays a declared Lily#-own deviation, like its left-edge position.
- **A dotted column reserves its dots where it draws them.** Lily# has drawn an augmentation
  dot at the head's ink right plus one dot width (0.45), pushed right by a flag standing on
  its row — but the column's spacing box, the keep-inside-line reach and
  the tie outline still put the reserved dot 0.3 after the head, with no push: two spellings
  of one quantity, 0.15 apart on every dotted note and 0.76 apart on a flagged one whose dot
  is lifted into the flag's band. In one voice a dotted note's own spacing wish outranks the
  rod through its dot at every natural density, which is why no book showed it; a column
  pair two voices share is held by that rod alone, and there the dotted-quarter-against-
  quarter bar of `test/dot-force-down` stood 16.55 against LilyPond's 16.702. The three
  reservation houses now read `DotColumn.Reserved` — the renderer's own rule, fed from the
  spacing side's stem and flag — and the constant is retired. Measured on 2.26.0
  (audit/lp-geometry/probes/dot-column-spacing.ly): four ledger points, opened at
  −0.150000 / 0 / 0 / −0.913200 and closed at zero by this port.
- **A half-tie's spacing box is its stencil's, half a line thickness past the curve.** A
  laissez-vibrer or repeat tie reserved the bare curve span; LilyPond's grob extent is the
  stencil `Lookup::bezier_sandwich` builds, the curve's box widened by half the tie's line
  thickness (0.8 × 0.1 / 2 = 0.04) on every edge, and the grob declares
  `extra-spacing-height (-0.5 . 0.5)` on top. The rod from an l.v. tie to the next column's
  arpeggio is 4.244 in LilyPond and read 4.204 here — the regression book
  `laissez-vibrer-arpeggio` was 0.08 a bar short. Ledger point `semi-tie.lv-to-arpeggio-gap`,
  opened at −0.040000 and closed at zero. Measured on 2.26.0
  (audit/lp-geometry/probes/semi-tie-spacing.ly).
- **A spacing wish's minimum runs head to head; only the rod carries the dots.** The port
  above turned up its own second defect: two dotted cluster chords in one voice (bar 2 of
  the regression book `dots`) came out 0.15 WIDER once the reserved dot stood where the drawn
  one does. LilyPond keeps two separation items on a column — the note column's, whose
  elements are the heads, the stem and the flag, and the paper column's, which every item
  joins — and Note_spacing's minimum reads the first, the column rod the second. Lily# built
  one skyline for both, so a dot that LilyPond lets a neighbour's reversed head tuck under
  (the rod through it: 3.843) had the wish floor the ideal above it (4.043). The wish's
  skylines now hold the note column's elements only; dots and half-ties reach a neighbour
  through the rod alone. Ledger point `dots.wish.cluster-pair`, opened at +0.200 and closed at
  zero. Measured on 2.26.0 (probe book DCW).
- **A whole-note second is a full collision, and a shifted head refines the closing spring
  too.** LilyPond's `check_meshing_chords` treats a distant half-collide of wholes (or longer)
  as a full collide — the 0.5 shift, the UP voice moving one whole head (1.962) — where Lily#
  tested "whole or longer" against its own note value with LilyPond's duration-log threshold
  and took the 0.4 distant-half shift (1.5696) instead; the same slip spelt LilyPond's "never
  merge quarter and half" as whole-against-half, so half and quarter heads could merge under
  `merge-differently-headed` (the regression book says only 8th or shorter merge with an open
  head). And the wish's head-width refinement of the last column into the bar line now reads
  the shifted head as the column pairs do: two voices of half-note seconds (`e2 f` over
  `d2 e`) close their bar at LilyPond's 11.086 (was 10.40), and the ledger book of whole-note
  seconds under a tuplet at 23.44 against 23.443. Measured on 2.26.0. Eight of 924 books move (seven tracked, two snapshots re-based).
- **A column pair two voices share is held open by its rod alone, a skip is no spacing wish,
  and a beam a voice turns round carries its pure stem on the stem's side.** Three findings on
  one bar — `test/beam-over-stem` bar 2, `b8 b s2.` under `s16 d''4 s8. s2`, measured on
  LilyPond 2.26.0 with its NoteSpacing wishes and column skylines dumped — which stood 21.26
  wide against LilyPond's 20.928. LilyPond files a spacing wish per VOICE, from the rhythmic
  grobs that voice engraved, so the pair from voice one's `b8` into voice two's `d''4` a
  sixteenth later is spanned by no wish: it takes the bare duration ideal (1.2) with minimum 0
  and is held open only by the column rod, 1.6042. Lily# treated two voices of one staff as one
  wish (the skyline minimum plus merge_springs' 0.3 headroom: 1.8042), and let voice two's skip
  count as a wish endpoint besides (the head-width refinement: 1.3042 where LilyPond's next gap
  is the bare 1.2). And voice one's beam — down by its pitches, turned up by the voice — kept the
  down beam's pure tip under its up stems, so the stem's spacing band lay below the head and
  its correction into the bar line read 0.1562 for LilyPond's 0.1296, the +0.026 every bar of
  that book carried. The bar reads 20.93 / 20.63 now against 20.928 / 20.628. The dotted-half
  cross-voice book (`test/dot-cross-voice-spacing`) is priced by the same rod: 3.18 against
  LilyPond's 3.33, the 0.15 being the head-to-dot gap (Lily#'s 0.3 against LilyPond's one dot
  width, 0.45 — recorded at `EngravingDefaults.DotGap`, not moved); the Dots grob's own
  `extra-spacing-width` (0 . 0.2) enters its spacing box. And the head-width refinement of a
  wish reads the head where the column FRAME has it — collision shift included — averaged over
  the pair's wishes, as LilyPond's `left_head_end` is the head's extent in the column (a bar of
  `a1` under `b1` a second apart opens 7.042 in LilyPond, the mean of one shifted and one
  unshifted whole head; shift-blind it opened 6.058). Seventy of 924 books move: 29 by the
  wish, skip and beam-tip readings alone, 41 when the dot's box reaches its 0.2, the rest by the
  shifted-head refinement; seventeen snapshots re-base.
- **A note column's spacing skyline is padded as LilyPond pads it, and a head outside the
  staff reaches to its first ledger line.** LilyPond thickens every note column's horizontal
  skyline by 0.15 staff spaces when it builds it (`NoteColumn.skyline-vertical-padding`,
  intrinsic — on top of the 0.08 the distance adds), and a note head beyond the staff carries
  its spacing box to the first ledger line (`NoteHead.extra-spacing-height =
  include-ledger-line-height`). Lily# built the skyline from the bare boxes, so a part that
  missed its neighbour by less than 0.3 in Y — an up-stem flag over a head a step lower, on
  ledger lines — priced nothing: eight flagged eighths below the staff (`time none g8 a b c d
  c b a`) stood 20.24 wide against LilyPond's 21.629 and stand 21.45 now; the same figure
  inside the staff, beamed ledger runs and flagged eighths in metered bars were exact before
  and stay exact. Sixty-five of 923 books move (14 tracked, four snapshots re-based).
- **A flag's spacing box is the glyph's, hung from the stem's real end.** LilyPond places the
  flag half a blot diameter (0.04) inside the stem's end and reserves the whole glyph box
  (3.115 tall for an eighth); Lily# hung a 2.985-tall box from the head plus the ideal 3.5,
  so a lengthened stem's flag was reserved a whole space too low and every flag stopped 0.105
  short at the foot. That foot is what meets the next lower head: the cadenza bar above goes
  from 21.45 to LilyPond's 21.629, and a metered `c'4. b8 a4. g8` bar from 14.97 to 15.037.
  Thirty-nine more books move (2 tracked); the slur-edge extent reads the same band.
- **A beam already building when `time none` arrives mid-bar runs on, as LilyPond's does.**
  Lily# stopped every automatic beam in a bar that turned unmetered. LilyPond's `\cadenzaOn`
  only freezes the measure position, and its auto-beam check reads that frozen reading at every
  stem: a span opened at a bar line (or at a beat the meter ends beams on) still makes no beam,
  but `c'8 d time none e8 f g a b c d e f4 g |` is one beam over the ten eighths in LilyPond
  2.26.0 and was ten flags in Lily#; the frozen reading also carries across the cadenza's
  written `|`, so the eighths of the next unmetered bar beam the same way. Measured on the
  twins; nothing changes for a `time none` written at a bar line.
- **A line's first or last syllable overhangs its bar line, as LilyPond's does.** Lily# used
  to hold a lyric line's first syllable clear of the bar line before it (and its last clear of
  the bar after it) by half the word plus 0.4 staff spaces — a reservation LilyPond does not
  have: a syllable and a bar line never meet in LilyPond's spacing, only the next syllable
  binds. Measured on the twins: the bar that opens "Twin- kle twin- kle" after a rest bar stood
  19.67 staff spaces wide against LilyPond's 18.147 (+1.52, the reservation's deficit to the
  digit), the bar where a second verse begins +1.6. A lead sheet keeps its clearance: there the
  grid's bar lines run through the lyric band (user decision, 2026-08-20).
- **Ink at either end of a line is kept inside the line the way LilyPond keeps it.** The rod
  that keeps a column's ink inside the line runs, in LilyPond, between the line's two end
  columns: the start column at the line's left edge, with the clef, key and meter hanging to
  its right, and the end column at the end bar line's RIGHT edge, the bar line hanging to its
  left. Lily# measured from the prefix's right edge and to the bar line's left edge. At the
  start, a wide first syllable pushed the first note: "Twas" under the first note of
  test/lyrics-verses moved it from LilyPond's 8.585 to 8.97 (the syllable may run under the
  meter, as LilyPond lets it), and test/lyrics' whole first line stood 0.3 to the right. At
  the end, a wide last syllable or chord symbol left one bar-line ink (0.19) too much: the
  last bar of test/lyrics-verses, a whole note under "saved", was 8.44 wide against
  LilyPond's 8.251. Inert wherever the springs already clear the ink — every column but a
  line's first and last, and those only when something on them is wider than its spring. A
  lead sheet keeps its own line-start edge (the grid's opening bar plus its gap, user
  decision 2026-08-20).
- **A lyric line broken across two systems reserves nothing at the break, as LilyPond's
  does.** Where a word or phrase ran on past a system's end, Lily# held the last syllable
  clear of the end bar line by 0.4 staff spaces, and held the next system's first note clear
  of its first syllable by the same 0.4 — two pre-port quantities kept "until measured".
  Measured on LilyPond 2.26.0: a line ending on "bright-" (hyphenated onward) and one ending
  on "bright" (a word's end) give the same last bar, 18.686 staff spaces, the syllable's ink
  ending on the bar line's right edge; and a next system opening under "lyrically" or
  "Lyrically" keeps its first note at the plain 5.8 from the clef, the syllable running back
  under the clef. Lily# drew that bar 19.28 wide and that note at 7.72 / 8.15. Only the rod
  that keeps ink inside the line holds a system's first and last syllable now. Moves every
  book whose lyric line breaks under a syllable wider than its note's spring.
- **A narrow syllable after a wide one no longer pushes its note.** The rod between two
  syllables is LilyPond's arithmetic on their reaches, and a syllable narrower than the note
  head's alignment extent — "I" centred on a quarter — reaches a negative distance left of its
  column, which shortens the rod. Lily# clamped that reach at 0, so "How I won- der" was 0.16
  staff spaces wider than LilyPond's on every such bar.
- **A chord or lyrics row's bar is as long as the music's bar.** The row grids its slots on
  the score meter, so a pickup bar under a row carried a whole meter of row spacer and was
  spaced for it — amazing-grace's one-beat pickup stood 6.34 staff spaces wider with its chords
  row than without. A bar under a mid-piece meter change the row never saw was the same. The
  row's slots now scale to the music's bar, share for share, and the page is the same with the
  row as without it.
- **A lyric row no longer votes on the spacing basis.** The shortest duration a piece is
  spaced on is the most common per-bar shortest of its notes; LilyPond turns lyric syllables
  away from that vote, and Lily# now does too. An independent `lyrics` row of eight words over
  a bar of quarters used to loosen the whole piece to the eighth, and a row that `sings` a
  melody used to vote a whole at each of the melody's rest bars, which could tighten a piece
  of eighths to the quarter's basis. A chord row's cells keep voting (a chord symbol is a
  rhythmic grob in LilyPond).
- **An arpeggio in a dotted total is spelled as compound metre spells it.** `<< c e >>4.`
  is two eighths under 2:3 (a duplet), `<< c e g >>4.` three plain eighths, `<< c e g a >>4.`
  four eighths under 4:3 — where the members used to be dotted (three dotted eighths under
  3:2, four dotted sixteenths), a spelling no engraver writes. A plain total is unchanged:
  three in a quarter are eighths under 3:2, five sixteenths under 5:4, as before. The MIDI
  is unchanged (the shares were always equal); the MusicXML carries the note type and
  time-modification.
- **A system-start brace, bracket and bar stand where LilyPond puts them, and a staff line's ink
  stops short of its span.** LilyPond places the `SystemStartBar` left of the staff start
  (padding −0.1) and each delimiter against that bar — a brace by 0.3, a bracket's stroke by
  0.8 — where Lily# measured from the indent: the brace stood 0.06 to the right, the bracket
  0.285 and the bar 0.02 to the left. Every staff line, tab string line and ossia line now
  begins and ends half its thickness inside the staff's span, as `staff-symbol.cc` draws it
  (Lily# drew to the edges, which showed as a 0.05 overhang after a courtesy signature). All
  measured on LilyPond 2.26.0; almost every snapshot moves by these amounts and nothing else.
- **Two ledgered notes are held apart by LilyPond's ledger-line rod.** Consecutive columns whose
  heads carry ledger lines on the same side stand 2 × head width × 0.25 plus the heads' extents
  apart (1.9563 staff spaces for black heads), a rod LilyPond's `Ledger_line_spanner` raises and
  Lily# did not: a run of 32nds on `a''` is 1.9563 per step as in LilyPond (1.8042 before), and
  `samples/canon-in-d`'s ragged length went from 17.66 staff spaces short of LilyPond's to 1.72.
  The rod reads its column outlines padded 0.08, LilyPond's `PaperColumn` value, not the note
  column's 0.15, which had pushed apart two voices whose notes never meet.
- **A part-combine `a2` / `Solo` label is placed as LilyPond places it.** It is an outside-staff
  item stacked after the text scripts and before the marks, so a chord row or a section label
  above clears it — it stood at a flat 1.5 over the system and could be drawn through the
  `Intro` label — and its baseline is LilyPond's `aligned_side`: the label's extent box kept 0.5
  over the heads and stems of its own voice (a beamed stem at its drawn length) or over the
  staff. Five ledger points agree with LilyPond to the last digit of the reading.
- **A feathered beam fans.** `@feather(right)` and `@feather(left)` were read and carried to the
  renderer, which drew a plain beam; the secondary beams now meet the primary at one end and
  open to a full beam spacing at the other, by LilyPond's feather factor (`beam.cc`).
- **A tab's strings are chosen by planning the fingering of the whole voice.** The chooser
  weighed one note at a time and could not see a shift a phrase needs later. It now chooses,
  for all the notes at once, the string, fret and hand position that cost least: a shift is
  cheaper the more time the hand has (a rest, a leap, an open string), and stretches, string
  skips (the octave shape excepted), slurs across strings and leaving low position are charged.
  The weights were fitted to fingerings agreed passage by passage in real books and held
  against every tab fixture, where a bar that fits in the first position stays there. A written
  `\N` is never overridden. This is Lily#'s own model, deliberately not LilyPond's; a tab with no
  `\N` may show different fret numbers than 0.6.0 did.

### Diagnostics

- **LYS1033 says which outputs are not cut.** The expansion budget is the picture's alone: it sits
  where the line breaker would fail anyway, so it is a limit of what can be drawn, not of the
  book. `lysc midi`, `lysc xml` and `lysc ly` write the whole expansion, and the warning now
  says so instead of leaving a reader to discover a million-note MIDI after "the picture is
  truncated".
- **LYS1005 names the glued custom text.** `form main { A _ "shown" }` is a reference to a section
  named `_` with a display label (a legal name, so the space cannot be forgiven); the custom
  text is the glued `_"shown"`. When nothing declares `_`, the error says to glue the quote.
- **A chord track's section counts toward the section's length, and LYS2007 reads it.**
  `chords prog { section A { Dm7 | G7 } }` over a melody whose `section A` writes one bar used
  to pass `lysc check` silently, and the page put G7 on B's first bar beside B's own chord.
  A section spans as many bars as its longest voice, and a named chord row is one of its
  voices: the melody's A is now warned as the short one (LYS2007, anchored on its section
  name, naming the track as the longer voice) and padded to two bars, so G7 stands in A's
  second bar and B begins after it. The other direction warns too — a row that writes fewer
  bars than the part says the remaining bars carry no chord. Both spellings are read: the
  part-major track (`chords prog { section A { … } }`) and a named chords block inside a
  section-major section, where one part beside a chord row used to end the pass before the
  count was compared. Lyrics tracks are left out on purpose: a lyrics section longer than its
  music is a stacked verse.
- **LYS2015: a `partial` inside `time none` does nothing, and says so.** The clock stands still
  in an unmetered span, so there is no bar length for a pickup to shorten; the page silently
  ignored it. It is a warning now, and the LilyPond twin leaves the `\partial` out (LilyPond's
  would move its frozen measure position and the bar after the cadenza would then fail its bar
  check).

### MIDI, MusicXML and the LilyPond twin

- **`lysc ly --pin-fonts` writes a `\paper` block that pins the twin's text faces.** LilyPond
  2.26 replaces `fonts.serif` and `fonts.sans` with the generic names `serif` and `sans` under
  its svg backend only, and fontconfig then picks whatever the machine prefers, so a twin
  measured through `lilypond -dbackend=svg` reads machine-dependent text widths (a chord `Am`
  4.34 against the canonical 3.93; a title baseline 0.21 off) while its pdf does not. The flag
  writes the two `property-defaults.fonts.serif / .sans` lines the LP-fidelity probes carry,
  right after `\version`. Off by default: the twin is a control on LilyPond's own paper, and
  the corpus's twins do not move for a measuring convenience.
- **A `:|:` inside a form's `|: … :|` splits it into two repeats for the MIDI.** `|: B :|: C :|`
  is `|: B :| |: C :|` on the page, in the twin and in the MusicXML; the MIDI played the whole
  body per pass (B C B C). It now plays each run as its own repeat (B B C C), the block's
  `:|*N` on every run and an ending with the run it follows.

- **A form-level `:|:` is two bars to the MIDI and the MusicXML too.** `form main { A :|: B :| }`
  draws `:|` after A, `|:` before B and `:|` after B, and the LilyPond twin writes the two
  repeats; the MIDI sounded A B A B and the MusicXML wrote one backward repeat on the last bar,
  both skipping the divider and rewinding at the closing `:|`. The form reader now reads the
  divider as the one-sided `:|` it starts with (repeat from the beginning) followed by a block
  the next form-level `:|` closes — its `:|*N` the count, its trailing endings the block's — so
  the MIDI sounds A A B B and the MusicXML carries all three repeat bars. A second `:|:` closes
  that block and opens the next, as it does inside a written `|: … :|`.

- **The LilyPond twin plays a form-level `:|`.** A `:|` written in the form outside any
  `|: … :|` block repeats the piece from its beginning, and the `:|` half of a form-level `:|:`
  is the same bar. The twin used to write LilyPond's `\bar ":|."` — a glyph that repeats
  nothing — and warn; for `A :|: B :|` it drew no bar after A at all and repeated only B. It now
  writes the stretch before the bar as a `\repeat volta N { … }` body (`:|*N` is N), so
  `A :|: B :|` is `\repeat volta 2 { A } \repeat volta 2 { B }` and the page's three repeat
  bars are all in the twin; a chord row is split at the same bars. A book that opens with such
  a body writes `printInitialRepeatBar = ##f`, since no `|:` was written at the start and the
  page draws none. Two rewinds (`A :| B :|`) nest, and the twin warns that LilyPond then replays
  the inner repeat on the outer pass where Lily# replays the written stretch once.

- **A section voice shorter than its section-mates is padded in every export, as it is on the
  page.** A section spans as many bars as its longest voice — a part or a named chord row — and
  the page has always padded a shorter part's staff with silent bars; the LilyPond twin, the
  MusicXML and (where only a chord row made the section longer) the MIDI did not. A one-bar
  melody A beside a two-bar bass A put melody's B under bass's A in the twin and gave the
  MusicXML one part a measure fewer than the other; beside a two-bar chord row A the MIDI
  played B a bar early. All four readers now take the count from one place: the twin writes
  `s1 |` per missing bar (a silent `\chordmode` bar for a short row), the MusicXML a whole-bar
  rest measure, the MIDI the bar's silence — with one extra bar line when the voice's last bar
  was left open, since that one only closes it.
- **An empty `| |` bar reaches the MusicXML and the LilyPond twin as the bar of silence it
  is.** The page and the MIDI have filled it with a full-measure spacer since 0.6.0; the
  twin copied the bare bar lines — bar checks to LilyPond, which take no time — so
  `c'1 | | e'1` was two bars in the twin and three on the page, and an empty pickup
  `partial 4 | c'4 …` failed LilyPond's bar check and pulled the `c'4` into the pickup; the
  MusicXML wrote no measure for the gap and pulled the note the same way. The twin now
  writes the spacer the author would have typed (`s1 |`, `s2. |` in 3/4, `s4 |` under
  `partial 4`), the MusicXML a whole-bar rest of the same length, both under the page's own
  rule: a bare `|` (or a `|:` that does not open the scope) with no music since the last bar
  line is an empty bar; `||`, `:|` and `|.` on an empty span decorate and open none. A form's
  `|:` (`form main { A |: B :| C }`) opens the repeated section's scope and pairs with nothing:
  the first cut of this rule read it as an empty bar and wrote `s1` before every
  `\repeat volta`, so LilyPond drew one more bar than the page.
- **`lysc ly` returns from a cadenza opened mid-bar with `\partial`.** `c'8 d time none … |
  time 4/4 c1 |` closes the cadenza's bar at the written `|` and starts the next bar fresh;
  LilyPond's measure position froze at the `time none` and `\cadenzaOff` does not reset it, so
  the twin's returning `\time 4/4` was a mid-measure meter change, the `c1 |` failed its bar
  check and an automatic bar line landed inside the whole note. The twin now writes
  `\cadenzaOff \time 4/4 \partial 1` (`\partial 2.` for a 3/4 return) — measurePosition 0, no
  warning, the page's bars. A span opened at a bar line needs nothing and gets nothing.
- **An empty bar inside a pickup sounds as long as the pickup.** `partial 4 | c4 d e f |` — an
  empty pickup written as a bare bar — draws one beat of space on the page and now sounds one
  beat in the MIDI, at the piece's opening, after a mid-piece `partial`, and from a section
  header's `partial`. The exporter had no `partial` arm at all, so the gap was priced at the
  whole meter and the first note sounded a full bar late (tick 1920 against 480 for the `s4`
  spelling). Written-out pickups (`partial 4 g4 |`) were never affected.
- **`lysc ly` left-aligns a melisma syllable as the page does.** A syllable held over a melisma
  (`saved~`, `star __`) stands with its left edge on the note on the page (LilyPond's
  `lyricMelismaAlignment`); the twin's `\lyricmode` line, carrying durations instead of
  `\lyricsto`, gave LilyPond no melisma to align by and the word was centred. The syllable now
  carries `\once \override LyricText.self-alignment-X = #LEFT`, so the two engravers put the
  word in the same place. (`~` stays Lily#'s own melisma source; LilyPond reads it from the
  music's slurs, ties or `\melisma` — decided 2026-09-08.)
- **`lysc ly` writes a `chords` row as a `ChordNames` context.** The track goes out as a
  `\chordmode` variable — `C Am | F Gm7-5 |` is `c2 a2:m | f2 g2:m7.5- |` — following the
  form's repeats and endings exactly as the music does, and the row stands above the staff
  it is written over. Every Lily# spelling is rewritten into an entry LilyPond accepts
  (`F#m7-5/C#` → `fis:m7.5-/cis`, `Cmmaj7` → `c:m7+`, `C7sus4` → `c:sus4.7`, a roman degree
  resolved in its key), and LilyPond then prints its own name for the chord, which is what
  the twin is for. A `.` extends the entry (at a bar's head it is the silent slot), `r` is LilyPond's
  `N.C.`, an empty bar (a bare `|`, a pickup's included) is silent and a pickup bar is as
  short as the section's `partial`. A quality Lily# does not know goes out as its root alone, with a warning; a row shown `as
  roman` is named, not numbered, on the twin (warned once). The twin used to drop every chord
  row with "the twin has no chord row".
- **`lysc ly` writes a part's inline `@chord` marks as a `ChordNames` context over its
  staff.** The symbols are taken from the page's own placement — at the note's moment, a bare
  `@chord` named from the notes it sits on, a pickup bar as short as the page's — with silence
  between them, so LilyPond prints exactly the symbols the page prints. They used to be
  dropped with `"@chord dropped (out of scope)"`. A numbers-only tab gets none, as on the page.
- **`lysc ly` writes the lyrics.** Every line the page places — a verse attached under a staff,
  a row that `sings` a part, an independent row spread over its bars, each stacked verse — is a
  `Lyrics` context over a `\lyricmode` line whose syllables carry the durations the page
  aligned them to (`Mu4 -- sic4 fills4 the4 |`, a melisma one longer syllable), standing
  below its staff or at the row's place. The twin used to carry no lyrics at all ("lyrics
  row … is not exported", and an attached verse went without a word). Not carried: the stanza
  number before verse 2+, and an extender's exact end (LilyPond runs `__` to the next
  syllable; the page stops it at the last held note).
- **`lysc ly` writes an arpeggio as the tuplet it is.** `<< r c cis >>4` becomes
  `\tuplet 3/2 { r8 c cis }`, `<< c e g a >>` after a quarter `c16 e g a`, with the octave
  marks recomputed for LilyPond's `\relative` — Lily# stacks the members on the root and the
  next note follows the root, LilyPond reads them one after another — and the duration after
  the group written out where the two carries differ. The twin used to drop the whole group
  with "Arpeggio not exported", a bar short by the group's duration, so no book with a
  written-out broken chord could be put against LilyPond.
- **The twin reopens every section at a quarter.** A section whose first note writes no
  duration is a quarter on the page (the section is a reusable unit; decided 2026-09-04), but
  the twin let LilyPond carry the previous section's last duration across the boundary — a
  section opening `aes aes'` after a whole read as two wholes and failed its bar check. The
  twin now writes the quarter out at such a boundary; a section following a quarter is
  written as before.
- **The note after a dotted one carries the dot in the twin too.** `c4. d` has been a dotted
  quarter followed by a dotted quarter on the page since 0.4.0; the twin still wrote `d4`,
  five eighths where the page has six. It writes `d4.` now.
- **`lysc ly` writes a condensed or combined staff.** A top-level `condensedStaff` or
  `combinedStaff` was left out of the twin with no warning; it is written as `\new Staff {
  \clef … << \a \\ \b >> }` and `\new Staff { \clef … \partCombine \a \b }`, with the first
  part's clef as on the page, and inside a group it is no longer reported as not exported. A
  `grandStaff` inside a `staffGroup` is written as a nested context.
- **Parts named apart only by a digit keep their own music in the twin.** `part fl1` and `part
  fl2` both became `\fl`, so LilyPond kept the last definition and every staff played it; the
  digits are spelled as words now (`\flOne`, `\flTwo`), and a name that still collides takes a
  suffix. Between this and the entry above, the twins of 35 of the 599 tracked books change, and
  all 35 compile in LilyPond 2.26.0.
- **`lysc ly` writes a feathered beam** as `\once \override Beam.grow-direction = #RIGHT` (or
  `#LEFT`) on the note that opens it, and LilyPond draws the same fan. `\featherDurations` is not
  written: it changes the played durations, which `@feather` does not. The MusicXML carries no
  feather, because that exporter writes no `<beam>` elements at all.

## 0.6.0

Three spellings settle to LilyPond's, the page chooses how many systems a score gets, and
a tab staff's stems and beams join the skyline. The rest is defects found by engraving real
scores against LilyPond's picture of the same book.

### Breaking changes

- **`nobreak` is renamed `noBreak`.** The break family is now LilyPond's own spelling minus
  the backslash — `break`, `noBreak`, `pageBreak`, `noPageBreak` — the rule every other
  command already follows (`grandStaff`, `tempo`). The lowercase `nobreak` was the one word
  that had been folded to lowercase, and it is not accepted any more: it reads as an
  ordinary name, so a book that still writes it reports an undefined phrase at that word.
- **`@invertedturn` is renamed `@reverseturn`.** Ornament names are LilyPond's, and this
  one was MusicXML's (`inverted-turn`) — the only articulation spelled by another
  vocabulary. The MusicXML importer writes the new name; the old one is an unknown
  annotation (`LYS1008`).
- **`tocoda` is gone; `to coda` is the one spelling.** The run-together word was a second
  way to write the same instruction, and one spelling per instruction is the rule that
  retired `$`. `tocoda` reads as an ordinary name now — in a form, an undefined section.
- **A chord row has no `s`, and a `.` at a bar's head is the bar's silent slot.** The spacer
  said nothing the row could not already say: an empty bar is `| |`, a slot with no chord
  is `.`, and `r` prints N.C. So `| . C |` is "no chord, then C on the second beat" — it
  used to be refused (LYS2010, retired) — and `s` in a `chords` block is reported (LYS1028)
  with the two spellings that replace it.

### Language

- **Transposing instruments, both ways.** An `instrument` preset now carries its chromatic
  transposition — `clarinet`, `clarinet-a`, `trumpet`, `trumpet-c`, `horn`, `soprano-sax`,
  `alto-sax`, `tenor-sax`, `baritone-sax` — so a part written the way its player reads it
  plays at concert pitch in the `.mid` (an alto saxophone's written `c'` sounds E♭). And a
  top-level **`pitch concert`** says the letters are what SOUNDS: every such part is then
  printed the way its player reads it, pitches and key signature together — the alto
  saxophone's `c'` prints as `a'`, in A major when the piece is in C, and still plays C.
  The default, `pitch written`, is what every book meant before. A part header takes the
  same words for that part alone — `part sax { instrument alto-sax pitch written }` beside a
  top-level `pitch concert` copies the saxophone from its transposed part-sheet and the rest
  from the concert-pitch score — and `score full pitch concert { … }` prints one score at
  concert pitch, the conductor's score of a book written either way. Without a transposing
  `instrument` the word changes nothing. Octave-only instruments (bass, piccolo, a `transposition 8vb`) keep their notation
  under both, as a printed concert score keeps them. The MusicXML carries the same
  `<transpose>` whichever way the file is written; the LilyPond twin wraps the part in the
  `\transpose` the shift amounts to.
- **A part-major book's `transpose` reaches the `.mid`.** A `transpose` on a part whose
  sections are written inside the `part { }` block moved the page and not the playback; the
  section-major spelling of the same book already played the transposed pitch.
- **`pageBreak` and `noPageBreak`** — the page-break pair beside `break` / `noBreak`, written
  where those are written: in a section's music after a bar, or in a `form` between sections.
  `pageBreak` forces a page break and, with it, the system break (LilyPond's `\pageBreak`
  carries both permissions); `noPageBreak` forbids a page break and leaves the line alone.
  The LilyPond twin writes `\pageBreak` and `\noPageBreak`.
- **A score row's `sings` is that row's own melody.** `lyrics verse sings alt` among the
  score items places the `verse` track at the alto's rhythm — under the alto staff it is the
  alto's verse — whatever the definition said. The definition's `sings` is now the track's
  DEFAULT, taken by a row that writes none; a second target on a definition block is still
  `LYS7005`, but rows never conflict. It is how a chorale writes its words once and puts
  them under the soprano, alto, tenor and bass: `staff alt  lyrics verse sings alt`. Until
  now the row spelling was the same single track property, so the second staff's row was
  refused (`LYS7005`) and, inside the group, refused again (`LYS6012`).

### New

- **`--batch <list>`: one command, many files, one process.** Most of what a `lysc` run
  costs is starting up — a one-bar file takes 1352 ms through `lysc svg` where a real
  three-page book takes 2390 ms, so about a second of every run is fixed cost paid before
  any music is engraved. `--batch` reads a list of files and pays it once: measured on the
  same machine with outputs verified byte-identical to the one-process-per-file runs, 120
  small books go from 995 to 45 ms each (22x) and 40 books of a real bass-tab corpus from
  1149 to 231 ms each (5x — the same ~950 ms saved per book, a smaller ratio only because a
  big book spends more of its time actually engraving). The flag is read before the command
  is chosen, so every command has it, including the ones that write nothing (`check`,
  `layout`). One file per line, `#` comments and blank lines skipped, and a TAB naming that
  file's output; `-` reads the list from a pipe. A file that fails does not stop the rest —
  the exit code reports that one did. It cannot be combined with `-o`, since one path
  cannot name many files.
- **`-j, --parallel <n>`: engrave several files of a batch at once.** Off by default; `-j 0`
  uses one worker per processor, and each file's report still arrives as one block rather
  than interleaved. ⚠️ It buys much less than the core count suggests, and the measurement
  ships with it rather than being left for the reader to discover: on 16 processors, `ly`
  goes 2.2x faster and `svg` only 1.3x — for five times the CPU — because rendering
  serialises on a process-wide lock (HarfBuzz shaping is not thread-safe). Several `--batch`
  processes scale far better than one `--batch -j N`, since separate processes have separate
  locks: a 597-book two-sided corpus comparison takes 11.1 minutes as one process per book
  and 2.6 minutes as ten `--batch` processes. `pdf` refuses `-j` outright — PdfSharpCore
  allows one font resolver per process and each document re-points it at its own faces, so
  concurrent PDF export would embed another document's fonts.
- **A preview whose editor tab is closed still answers.** Closing the last editor of a file
  disposes its document, and every path that looked the previewed document up among the OPEN
  ones then did nothing at all: picking another score moved the picker and left the picture on
  the first score, with no banner, no dimming and no line in the log — indistinguishable, on
  screen, from a picker that does not work. The preview now reopens its source silently (no
  editor is shown) and renders, and the same goes for the refresh that follows a language
  server restart. The one source that cannot come back — an unsaved buffer, whose text went
  with its editor — says so rather than drawing an empty score.
- **The preview's score picker selects the score it names.** A score's output name — the
  stem `svg --all` writes and the word `--score` takes — was computed in three places, and
  only the renderer's copy dropped an extension: a score written `score main "Take 1.0"`
  was therefore offered in the picker under a word (`Take 1.0`) that the renderer matched
  against nothing, so choosing it silently drew the FIRST score and the preview looked
  stuck on the main score. The rule now has one home, which the renderer, the picker and
  the duplicate check all read. The picker's LABEL is still what the writer wrote; its
  value is the output name. And the answer now says which score was drawn, so a selection
  that cannot be honoured — a block renamed or deleted since it was picked — moves the
  picker to the score on screen instead of naming one that is not the picture.
- **The score preview's color scheme is a setting** — `lilysharp.preview.theme`: follow
  VS Code's theme (the default, and what the preview always did), always light (the printed
  page), or always dark (the page inverted). A change reaches every open preview at once.
- **`lysc layout` reports the pages.** A line `pages: 3  |  systems per page: 8, 7, 3`
  follows the system count, so how the systems fell onto pages — the page breaker's one
  decision a system list cannot show — can be read without rendering. The report used to
  say the engine had no printed-page concept, which stopped being true when the page chain
  was ported.

### Diagnostics

- **A chord track's bars are no longer checked as if they held durations.** A `chords`
  track written per section (`chords prog { section A { s | C#m | … } }`) was walked by the
  bar check like a part, and a slot's `s` or `r` was priced as a quarter rest, so every bar
  of a 2/4 row that held one was reported as "1/4 is less than 2/4" (LYS2001 / LYS2006). A
  chord row is measure-relative — its entries carry no duration and divide the bar on the
  beat grid — so its bars can be neither short nor long, and the row keeps only its own
  grid diagnostics (LYS2009 / LYS2010).
- **Two scores whose names differ only after a dot are reported as the collision they are.**
  The duplicate-output check compared the written basenames, so `score main "Take 1.0"` and
  `score main "Take 1.1"` read as two names — while both write `Take 1.svg` and both offer
  the same word to the preview's picker. It reads the output name now (LYS6001 as before).
- **A `time` written after a repeat body no longer reaches back into it.** A percent or
  volta body closes its own rendered bars, so the written bar around it may read
  `repeat percent 9 { r1 } time 1/4 r4 |` — the meter change belongs to the `r4`. The bar
  check adopted the bar's last meter before looking inside the repeat and reported the
  body's `r1` as "1 exceeds 1/4" (LYS2002) while the page drew the book right; the meter
  is now adopted in the order it is written, so the two spellings — with and without a bar
  line between `}` and `time` — are both clean, as they render alike.

### Engraving

- **A rest inside a tuplet is one of the things the bracket clears.** LilyPond's bracket is
  placed one padding beyond every column of the tuplet, rests included — a rest's own ink, or
  its invisible stem where a beam runs over it; only the *slope* is taken from the outer
  notes. Lily# cleared the notes and chords and the staff edge, which is the same answer for
  a rest on the middle line (its ink never reaches past the staff) and the wrong one for a
  rest written at a pitch or pushed out of the staff by another voice. Measured on a probe
  built for it: with the middle rest of `tuplet 3/2 { c'4 c4@rest c' }` written at C4,
  LilyPond's bracket drops from 4.1 to 5.35 below the middle line — exactly the rest's ink
  bottom plus the padding — and does so with the rest at the tuplet's edge just as in its
  middle; Lily#'s bracket stayed at 4.1, 1.250000 shallow on both books, and now reads
  LilyPond's to +0.000021 (the constant every staff-gap book of this family carries). A rest
  raised to the bracket's far side moves nothing, in either engine. None of 920 swept books
  writes a rest that reaches past its tuplet's notes, so none moves.
- **`c4@rest` inside a `tuplet { }` draws a rest.** The tuplet body is walked by an arm of
  its own, and that arm did not know the pitched-rest spelling: it built a note — head, stem,
  a note-on in the `.mid` and a `<pitch>` in the MusicXML — where the same words outside the
  tuplet drew a rest. The probe above found it: the first reading of the deep-rest book came
  back 0.545 (a notehead's half-height) off the prediction instead of 1.25. The tuplet arm now
  turns the spelling aside exactly as the main walk does, with slur and beam bounds, scripts
  and dynamics riding it as they ride `r4`; a pitched rest outside a tuplet now also takes a
  beam bound (`c8@rest[`) and a dynamic, which its plain sibling already did.
- **The beam's face is read in one frame — the stems' — by everything that must clear a
  beam.** A quanted beam's two heights are LilyPond's `positions`: the line at the beam's two
  outer *stems*. Lily# kept them but interpolated between the two outer note *columns*, one
  stem attachment to the left of where the numbers were true — 1.2392 staff spaces for an up
  stem. A reader that asked for a member's own tip by its column got the right answer by
  accident, since the shift cancelled; a reader that asked at a real x — a slur attaching to a
  beamed stem, a tuplet's bounding rest, a rest the beam runs over — read the line one
  attachment further along its slope. The tuplet engraver had then corrected its note tips for
  a shift they had never suffered, so a bracket that follows a sloped beam sat too deep by the
  slope times an attachment, its slope exact. The layout now carries the outer stems' x and
  every reader hands in a drawn stem's x. Measured against LilyPond: the two follow-beam
  ledger points close from +0.007811 and +0.006569 to +0.000021; a bracket following an
  up-stem sloped beam reads LilyPond's `positions` (2.279442 . 2.191727) to six digits; a
  slur's attachment on a beamed, rising eighth is now within the drawn precision of
  LilyPond's 2.094 above the middle line where it had been 0.14 high. Forty-eight of 920
  swept books move — tuplet numbers and brackets over sloped beams by up to 0.3, slur ends
  on beamed stems by up to 0.15, and the pages that reflow beneath them.
- **A tuplet bracket bounded by a rest opens at the rest's ink, not at a stem the rest
  does not have.** LilyPond's bracket spans from bound to bound, and a bound is the column's
  stem only when that stem is visible and points the bracket's way; a rest's is invisible,
  so a rest-bound bracket starts at the rest's own edge. Lily# gave every bound a stem in the
  bracket's direction, which put a rest-bound bracket's left end one up-stem attachment
  (1.17 staff spaces) to the right of LilyPond's — and since that end is the origin the
  bracket's slope is laid out from, a sloped bracket over a bounding rest also sat low: on
  `e8[ tuplet 3/2 { r8 d c ] } c8` the bracket's slope was LilyPond's to six digits but both
  ends were 0.040574 too deep. Both ends now read LilyPond's `positions`
  (1.989688 . 1.569942) exactly. The same rule covers a stemless whole and a stem pointing
  against the bracket, whose column edges are the attachment edges Lily# already read, so
  those do not move.
- **A beam's room in the staff skyline is the drawn beam, not the note columns under it.**
  The band a beam reserves against the neighbouring staff began at its first note's column
  and ended at its last — one stem attachment (1.24 staff spaces on an up-stem beam) left of
  the drawn beam at both ends. LilyPond reserves the beam's stencil, from half a stem thickness
  outside the first stem to the same outside the last. So a grob of the other staff that
  reached into the gap just left of a beam's first stem met a beam that was not there:
  measured on a probe built for it, a down stem standing at the first column's edge under an
  up-stem beam pushed the staves 1.000000 further apart than LilyPond does (the stem meets
  LilyPond's staff lines, not the beam); the band now at the drawn beam reads LilyPond's
  7.050000 exactly, and the probe's two controls are unmoved. Ninety-three of 920 swept
  books move by 0.01–0.12 in system or page position — the same mechanism in small doses.
- **A beam bracketed onto a tuplet's bounding rest is the tuplet's own beam, and hides the
  bracket.** `tuplet 3/2 { r8[ c c] }` drew a bracket over its beam: the beam's bounds were
  read from its note members, so a beam that opens on the rest looked one column shorter
  than the tuplet. LilyPond's beam is bound to the rest's column, the bounds are equal, and
  the bracket is not printed — only the number, centred on the bracket's X span from the
  rest's ink at the bracket's height (measured: LilyPond's number centre 3.0042 from the
  rest's left, 1.5 above the middle line; Lily#'s the same). No swept book writes this
  shape yet.
- **A tuplet bracket that rides a beam is placed the way LilyPond places one, and never off
  another staff's beam.** Three faults, all in the same arm. LilyPond has two ways of placing a
  bracket and they are separate: one for a bracket that follows its own beam — take the outer
  two *columns'* stem tips, slope between them, done — and one for everything else, where the
  staff joins in, the slope is checked against the notes' own contour and then damped. Lily#
  ran the second arm's checks over the first arm's answer as well, so a bracket over a beam
  that rises while its notes descend was flattened; it read its two points at the outer *note*
  columns, missing a bounding rest's invisible stem and reading each note's tip half a
  stem-attach off along the slope; and it would accept a beam belonging to a **different
  staff** of the same measure, so a grand staff's right-hand triplet followed the left hand's
  beam. Measured against LilyPond: on a triplet whose beam crosses its leading rest the
  bracket's rise is now 1.043497 where LilyPond's is 1.043497 (it was flat); on the two-staff
  fixture the bracket is now flat at 3.4 below the middle line, LilyPond's own answer, where it
  had been at 1.5. Eighteen of 920 swept books move, all of them books with a tuplet bracket
  over a beam.
- **A manual beam may open and close on a rest, and it reaches that rest.** `r8[ c d e]` and
  `c8[ d e r]` were refused — the bracket on the rest was dropped on the floor, the `]` then
  paired with nothing (`LYS4016`), and the grouping the file asked for was discarded in favour
  of automatic beaming. LilyPond has no such rule: it gives every note column a stem, a rest's
  included, and beams it like any other, so a rest inside or at the edge of a beam is one of
  that beam's stems — an invisible one, standing on the rest's own ink centre, with the beam
  reaching half a stem thickness past it. Lily# now reads the bracket on a rest, makes that
  rest the beam's bound, and draws the beam to it, at LilyPond's own arithmetic: measured on
  `r8[ c e g]`, the beam spans exactly LilyPond's x and its line sits at LilyPond's
  `positions` to the drawn precision. The invisible stem still stays out of the stem scoring,
  as LilyPond keeps it out (`Stem::is_normal_stem`), so a beam bounded by a rest quants like
  the same beam with a note in the rest's place. Automatic beams still end at every rest —
  only a written bracket spans one. Sweeping 920 books moves none of them: no file could
  write this before.
- **A tuplet whose first or last note is a rest no longer draws its bracket through that
  rest.** A tuplet bracket may follow the beam under it instead of the staff, and which one it
  does decides everything: following the beam, the bracket rides one padding off the stems and
  slopes with them; not following it, the staff joins the encompass points and the bracket
  comes out flat, one padding clear of the staff. Lily# picked the beam whenever one covered
  every *note* of the tuplet, treating rests as transparent. LilyPond looks only at the
  tuplet's OUTER two columns and needs a stem on each of them — and a rest column has no stem
  — so `tuplet 3/4 { r16 c a, }`, whose two notes are beamed, has no parallel beam there at
  all. Lily# followed the beam, drew a bracket sloped 1.38 to 2.15 below the middle line, and
  ran it straight through the 16th rest, whose ink reaches 2.05 down. It now reads LilyPond's
  rule and draws the flat bracket LilyPond draws, 3.40 below the middle line. Sweeping the
  tracked corpus and 323 bass-tab books — 920 in all — moves 11, every one a book with a rest
  at a tuplet's edge, and moves nothing on any of them but the bracket and its number.
- **A boxed label — a rehearsal mark, a section label — is the size and height LilyPond draws
  it.** Three spellings were off at once and they could only be corrected together. The label's
  em was `FontSize × 0.6` = 2.4 where LilyPond's is `text-font-size` 11pt = 2.2 staff spaces
  magnified by `font-size 2`, 2.771822 — 13.4% small. The frame was drawn around the letter's
  *ink* rather than around its em box, so the box's height followed the letter and the error
  changed sign from one letter to the next (`A` too tall, `x` far too tall, `Q` too short) —
  which is why no constant could fix it and why fitting the box to `A` alone moved every other
  letter further away. And the frame's bottom stood 1.1 over the top line where LilyPond puts
  it at 0.85 (`padding` 0.8 plus the staff line's half-thickness), a quarter space of air on
  every marked system. Measured on a two-staff bass-plus-tab book, the marked system's height
  was 0.305957 over LilyPond's and is now 0.002761; ten ledger points improve and none regress.
  ⚠️ The label is also 0.65 WIDER than it was, which is the correct width — and a wider box at
  a system's head can meet ink hanging below the system above it, so a book with a very low
  note under a labelled system may space its systems differently.
- **A numbers-only tab prints no `@chord`.** A tab written (or defaulting to) `as numbers` is
  the line that carries the fret digits *because* the notation staff above it carries
  everything else — the meter, the rests, the stems, the scripts — and the chord name over a
  note is more of that same list: printed on both lines it is the same annotation twice, once
  over the staff and once over the tab of the same part. It now prints on the staff only, and
  the room reserved for it under the tab goes with it (a band under a line nothing is drawn on
  is the empty gap that reads as a mistake). A tab the writer asked to be complete —
  `tab X as full`, and a lone tab, which is full by default — keeps its own chord names, as it
  keeps its own scripts and dynamics. A chords TRACK placed on a tab (`tab X with chords P`, or
  a `chords` row folded into it) is a line the writer put there, and stays.
- **A chord written on a tab note stands over the tab, not through the staff above it.** An
  `@chord` is placed 0.6 staff-spaces above its staff's top line, plus whatever that staff's
  own ink protrudes — and the protrusion is read from a skyline built about the staff's
  reference point, reflected once into "above the top line". The reflection subtracted the
  score's nominal half-staff (2.0) from a TAB staff, which spans 7.5 (LilyPond gives a
  TabStaff 1.5 per string whatever the string count), so 1.75 of it was left undone: the
  symbol floated 1.75 too high, crossing the bottom line of the staff above, while the room
  reserved for it under that staff stood empty. A tab's chord now takes the same 0.65 over its
  own top line that a notation staff's does. Sweeping the tracked corpus and 323 bass-tab
  books — 920 in all — moves exactly the one book that puts an `@chord` on a tab staff.
- **A full-notation tab stem is the length LilyPond draws it.** A tab under `\tabFullNotation`
  draws stems, and Lily# gave every one a flat three string-spaces from the fret digit — so a
  low bass note's up-stem reached far above the staff and, more consequentially, every
  full-notation tab system stood about 1.4 staff spaces taller than LilyPond's, enough to cost
  a page: a bass tab that fills two pages in LilyPond spilled onto a third. The stem now
  follows LilyPond's own rule run in the tab's frame — its tip is the ordinary stem end by
  duration and string, and it is drawn from the far edge of the whited-out digit rather than a
  fixed gap past it, so the visible line is shorter and its tip lands where LilyPond's does.
  Its direction, and a beam's, is LilyPond's default-direction rule read over the fret digits'
  strings (the farther string decides, a chord by its extremes, not the average), and a tab
  beam's stems shorten when forced against their natural direction, as a notation beam's do.
- **A tab staff's silhouette is its own clef's.** The layout's skyline for a tab staff
  carried a TREBLE clef's outline — 3.55 staff spaces under the middle string and 3.8 over
  it — where the staff prints the TAB clef, which sits inside the strings. A six-string tab
  hid it; a five-string bass tab reserved 0.55 of phantom ink below its lowest string and
  0.8 above its highest on every system, so a full page of bass systems compressed a little
  more than LilyPond's and a one-page book was that much taller. The skyline now holds the
  TAB clef's own box. Six-string tabs are unchanged.
- **The title sits where LilyPond puts it, and the first system under it.** The title's
  baseline used to be drawn AT the top margin — its ascenders in the margin, the composer a
  title-height below in italics — and only the ink under that baseline kept the first system
  down, so a titled book's first staff stood 5.6 staff spaces higher than LilyPond's and
  its first page held one system fewer. The title is now LilyPond's book-title column: its
  top 4 staff spaces below the margin (top-markup-spacing), the composer 3.5 below the
  title's baseline (the column's baseline-skip), upright, and the first system spaced from
  the column's bottom by markup-system-spacing — a spring of the page like any other, so a
  full page compresses or stretches the gap with the rest. Books without a title or a
  composer are unchanged.
- **The page breaker prices a multi-staff system at the height LilyPond does.** It used to
  measure a system as it was drawn — its staff pairs at their basic distance, and its last
  staff's reference point a nominal half staff above the bottom line whatever the staff — so
  a staff-plus-tab system was priced two staff spaces taller than LilyPond prices it, and
  eight such systems that LilyPond squeezes onto one page went 7 + 1 (the user's bass book
  paged 7 systems where LilyPond pages 8). The breaker now reads each system at its
  alignment minimum, with the tab's real reference point, exactly as LilyPond's page
  breaking estimates do; the placement of the chosen systems is unchanged. Books whose
  systems have one staff page as before.
- **A chord symbol written on a note keeps its neighbours off.** An inline `@chord` used to
  reserve no width at all — only a `chords` track's symbols did — so two whole-note chords
  with wide names (`F♯sus4` then `Emaj7/D♯`) printed 0.78 staff spaces apart and read as one
  word. The symbol now carries its note's onset and prices its width on that column exactly
  as a track's symbol does (LilyPond has one grob for both spellings): the bar line clears
  the name and the next symbol stands a clear four spaces on. A bar the name did not
  outgrow is unchanged.
- **A chord row and a chord written on a note print on one line.** A score carrying both an
  independent `chords` row and inline `@chord` symbols on the staff under it engraved them on
  two lines — the row in its own band, every `@chord` about three staff spaces lower, just over
  the staff — so a reader following one chord line had to follow two. An `@chord` now prints at
  the row's own baseline, and keeps its own line below the row only where the two symbols'
  boxes share an X, which is exactly the case one line could not hold: a row chord on beat one
  and an `@chord` on beat three share the line, two on the same column do not. Where they do
  share a column it is the ROW's symbol that lifts clear — the `@chord` names what the notes
  under it actually spell, so it keeps the line beside them, and the reading stays on one row
  with the odd nominal chord stacked over it. The room goes with the symbols: a staff whose
  chord line the row has taken stops reserving the band above itself, so the page is that much
  shorter instead of carrying a blank line under the names. Several `chords` rows stacked in
  one `score` keep their own separate lines, and an `@chord` joins the nearest one above its
  staff. A `staff … with chords` track is untouched — that is a line the writer asked for by
  placing it — and so is a score that uses only one of the two spellings.
- **An empty bar is as wide as LilyPond's.** A bar holding nothing but a skip (`s1`, or
  the `| |` placeholder), and a bar a percent repeat covers, used to be spaced as if a
  whole note stood in it — 6.39 staff spaces whatever the piece — where LilyPond drops the
  skip's column altogether and spaces the two bar lines as one pair, linear in the bar's
  length over the piece's shortest note: 5.51 in a piece of quarters, 8.07 in eighths,
  15.75 in sixteenths. Both formulas are LilyPond's own (`standard_breakable_column_spacing`),
  the second for a bar beside a bar line that cannot break — the inside of a two-bar `%%`
  pair or of a slash body of three bars or more, where LilyPond forbids the break while the
  repeat's sign is still sounding, and Lily# now forbids it there too. A skip also stops
  voting for the piece's common shortest note, as LilyPond's skips never did, so a book
  that is mostly percent repeats keeps the spacing of its written music. Measured against
  LilyPond 2.26.0 to the digit on six probes. The `%%` sign itself is in the bar's width
  too: LilyPond break-aligns it on the bar line it straddles, so its ink is part of that
  column and each bar of the pair is wider by half the sign — 7.57 and 7.38 in a piece of
  quarters, LilyPond's figures — and the sign is now centred on the bar line's left edge as
  LilyPond's is. And a skip inside a bar has no column of its own either: `c4 s2.` spaces
  the note to the bar line as four quarters of the note's own spring (12.75, LilyPond's
  figure, where 9.03 was drawn), a bar opening with a skip reaches its first note by the
  bar-to-column duration space, and a note sounding through another voice's skip is
  unchanged. Two voices sharing a staff over skips (`beam-over-stem`) now sit within a
  third of a space of LilyPond's bar widths where they were five spaces narrow.
- **On a lead sheet, the volta bracket stands on the chord row and both ending labels stand
  on the bracket.** A chord row leading the system used to float the bracket a whole band
  too high — its floor was measured from the row's top edge rather than the staff — and the
  row's symbols were kept out of the bracket's and the labels' way, so a second ending's
  label could land under the bracket, level with the symbols (reported on `Lambada
  Complicada`). The bracket now hangs off the staff it spans and clears the row's symbols by
  LilyPond's outside-staff padding, as its `Volta_engraver` does at the score level, and the
  labels clear the bracket's drawn line exactly (a 0.02 of air over the line went with it).
  Text spanners and dynamics, which belong to the staff, still sit under the row as before.
- **A `|:` that opens the piece is printed.** LilyPond's default drops the automatic repeat
  bar at the very start of a piece, and 0.6.0's earlier builds copied that; but in Lily# a
  `|:` is always one the writer wrote, and lead sheets print it — LilyPond itself keeps the
  door open with `printInitialRepeatBar`. So the sign goes where it was written, the LilyPond
  twin now carries `\set Score.printInitialRepeatBar = ##t` so both pages agree, and a `|:`
  one bar in is unchanged.
- **A `|:` that opens a line stands where LilyPond's does, and the first note keeps its
  distance from it.** At a line start the repeat bar is the last column of the clef/key/meter
  group — 1.0 after the meter, 0.7 after a bare clef, 1.1 after a key signature — and the
  first note stands 1.3 off the bar's ink, LilyPond's own `first-note` distance for a bar
  line. The bar used to be nudged past the prefix by a number nobody had measured and the
  first note spaced as if the bar were not there, which put the note 0.3 too close to it
  (reported on `Lambada Complicada`'s section C). Measured against LilyPond to the digit on
  both quantities; the span bar of a grand staff and the tab staff follow the same column.
- **A rehearsal mark or section name mid-line is centred on its bar line.** LilyPond
  break-aligns the mark on the bar and centres it on the bar's anchor, the middle of the
  strokes with the repeat dots left out; Lily# stood the box's left edge on the bar, a whole
  half-box too far right (reported on `Lambada Complicada`'s endings). Five LilyPond
  measurements now referee it: a plain bar, `|:`, `:|`, `:|:`, and the two ending labels of
  an alternative. A mark that opens a line is unchanged.
- **A hand-written slur from a grace note to its main note is drawn.** `grace { g16( } a8)`
  now draws the bow `appoggiatura { g16 } a8` has always drawn — in LilyPond the two are the
  same pair of slur events (`ly/grace-init.ly`), and the corpus writes the pair by hand seven
  times. The `(` must stand on the LAST grace note and the `)` on the main note; a `(` on an
  earlier grace note, or on a grace rest, is still reported as not engraved (LYS4020), and a
  `(` the main note does not close is reported unpaired (LYS4010) and draws nothing, as
  LilyPond's "unterminated slur" does.
- **A section name's box stands where LilyPond's rehearsal mark stands.** At a line start
  the box used to sit on the system's left edge, over the clef, and a tempo mark beside it
  slid right whenever a key signature widened the prefix. The box now takes the rehearsal
  mark's anchor — the key signature's right edge, the clef's when there is no key, or the
  drawn `|:` of a section that opens a line with a repeat — with the tempo stacked under
  it, which is the picture LilyPond draws for the `\mark \markup \box` the twin writes.
  LilyPond's own `\sectionLabel` grob keeps the left edge; that placement is not gone for
  good, it is the `marks beside` display option still to come.
- **The number of systems is chosen by the page's score, as LilyPond chooses it.** The line
  breaker's best breaking was the breaking engraved; LilyPond's `Optimal_page_breaking::solve`
  only starts there, then tries fewer and more systems and engraves the count whose lines
  AND pages score best — without the term that made the line breaker split the line after
  a very underfull forced-break line into two half-full ones. On a real-world corpus of 286
  bass books the system breaks matching LilyPond's rose from 356 to 388 pairs, and the books
  matching on every score from 170 to 183.
- **The system-count loop prices each candidate line by its own line-start ink.** The
  loop's page estimate gave every candidate line ONE begin bucket — the widest line start
  any placed system showed, which is the first system's by construction, since the tempo
  and the opening mark stand over its prefix. LilyPond's `begin_line_heights` is per break
  rank: a line starting at a given column is priced for what stands at THAT column. On
  `Le Freak` (staff + tab) every candidate line was priced 7.30 above the body where the
  placed continuation lines are 2.31, so the estimate fitted six systems to a page where
  the placement fits eight; the ideal count then needed a page more than the count below
  it, and the loop's "one page fewer and stretched" exit fired one count too early —
  LilyPond's 23-line breaking, whose line sum Lily# had already priced cheapest, was
  never tried and the book was set in 24. A candidate line now takes the begin bucket of
  the placed system that started at its first bar, and the bare continuation prefix
  (clef, key, bar number) where none did. On the 286-book corpus the T7 pairs matching
  LilyPond rise from 148 to 149 (`Le Freak`, all three scores) and all pairs from 440 to
  443; no pair is lost.
- **A candidate line is priced by solving its springs, as LilyPond spaces every line it
  considers.** The line breaker estimated a compressed line's force from per-measure sums —
  the linear part of LilyPond's `compress_line`, exact only until the first spring reaches
  its minimum — and so priced a line whose every bar ends on a flagged eighth (each of which
  blocks early) far too cheaply: the head of `Alone Again` scored 1.22 as one 8-bar system
  where LilyPond scores it 1.65, and was engraved 8 | 4 where LilyPond engraves 4 | 4 | 4.
  Each candidate line is now solved with the same spring solver the engraved system is,
  blocking springs walked one by one; the reproduction scores 1.58 and breaks as LilyPond
  does. Lines carrying a multi-measure-rest rod or a lyric rod keep the estimate. ⚠️ On the
  286-book corpus this moves the system breaks of 32 books: four scores now match LilyPond
  that did not (`Livin' It Up`, `Lovely Day`, `Together Forever`) and ten no longer do, eight
  of them tab scores — lines the estimate accepted but the solver refuses, because a spring
  with no compress strength (a line-start spring, a tab fret-digit floor) cannot give what
  the estimate assumed. Those lines were set past the margin before; the springs behind
  them are the next measurement.
- **The gap on either side of a bar line takes LilyPond's column rods.** A note before a
  bar line was priced by its head alone, so an up-stem flag reached through the bar line
  when a line was compressed (LilyPond's rod for a flagged eighth before a bar line is
  2.3674 staff spaces against the head-only 1.6042); the bar line → note gap lacked the
  0.1 rod padding; a drawn rest was boxed as a notehead (an eighth rest is 1.0 wide, not
  1.3042); a pair of unequal heads was measured between the heads' centres rather than
  from the left head's column origin; and an unbeamed eighth or shorter took the optical
  stem correction that LilyPond skips after a flag. With all five the reproduction's bar
  compresses to 9.0432 and sets 15.8432, LilyPond's to four digits. The visible change is
  small: a flagged note before a bar line stands a little further from it, and a rest
  before a note a little closer.
- **A full-notation tab's stems, beams and flags are in its skyline.** A tempo mark or any
  other outside-staff item above a tab staff cleared only the fret digits, and printed
  through an up-beam in the first bar; now it clears the drawn stems, beams and flags the
  way it clears them above a notation staff (LilyPond's `\tabFullNotation` reverts the
  Stem, Beam and Flag stencils, so they are in the axis group's skyline there too).
- **The blank bars of a `repeat percent` over three or more bars print nothing on a tab.**
  The notation staff already left them empty; the tab drew a whole rest in each.
- **A dotted chord on an `as numbers` tab draws no augmentation dot.** A dotted single note
  already drew none there; the chord arm had no gate, so `<c e g>4.` printed its dots beside
  the fret digits on a numbers tab.
- **What a `repeat percent` body writes prints once.** The slur, tie, script and dynamic of
  the body drew again under every percent sign — on a notation staff and a tab alike —
  because the covered iterations re-walked the body with its markers and post-events.
  LilyPond never plays those iterations (its iterator reports one percent event in their
  place), so the collector now drops the bows and note-riding annotations while it re-walks
  a covered iteration; the notes stay for playback and spacing, hidden as before.
- **A pedal bracket under a system now keeps the next system away.** The bracket was solved
  against its own staff and seeded into that staff's profile — the one the lyric floor and the
  staff-to-staff springs read — but not into the silhouette the page spaces systems by, so a
  sustain bracket under the last staff of one system was drawn through the trill and the
  fermata above the first staff of the next. The bracket's stencil now joins the page's
  silhouette the way LilyPond's `build_system_skyline` merges every element, raised by its
  staff's translation, and the pair of systems opens by exactly LilyPond's amount
  (ledger `page.pedal-bracket.gap-first`, 13.345 staff spaces on the probe, exact). A page's
  bottom edge counts the bracket too, so a book ending in a pedal is cropped a little deeper.

### MIDI, MusicXML and the LilyPond twin

- **A shifted chord in an absolute-octave book exports a twin LilyPond can read.** `lysc ly`
  wrote a member's own octave mark and then the chord's after it, so `<b cis' fis>,` became
  `<b, cis', fis,>` — and `cis',` is a syntax error in LilyPond, which takes `'` or `,` on a
  pitch but never both. Each member now carries one net figure: `<b, cis fis,>`.
- **The twin declares two more things the page does not draw.** A `\N` string number
  steers the tab's string choice and is drawn nowhere on Lily#'s notation staff, while
  LilyPond's Staff prints a circled digit for every one; the twin's Staff now omits
  StringNumber when the part carries one, as the hand-written corpus books do. And a tab
  beside a notation staff of the same part is fret digits only on the page, but the
  exporter read only the explicit `as` word and asked LilyPond for `\tabFullNotation` on
  every paired tab — stems, beams and rests the page never draws. The twin now takes the
  page's own reading: a lone tab stays full, a paired one is bare, an explicit clause wins.

## 0.5.0

The language settles two things it had left loose — where a book's playing order is
written, and how a span ends — and the engraver starts walking the inside of a grace body.
The rest is defects found by engraving real scores.

### Language

- **Repeat structure is written in a `form { … }` and nowhere else** (`LYS1034`). A repeat
  bar (`|:` `:|` `:|:`) or a volta ending (`[1. … ]`) written in music is an error. The line
  is whether it changes the playing ORDER: `repeat percent`, `repeat unfold` and `tremolo`
  stay in the music, because they abbreviate notes. The two spellings really did mean
  different things — in music a `|:` expanded only the part it was written in, while the
  page had always treated it as score-level, so the page and the MIDI could disagree. Now
  the disagreeing spelling cannot be written. A lyric verse header `[1. … ]` is untouched.

- **A span must be closed, and `@!X` is how.** `@textSpan("poco rit.")` is the primitive;
  `@rit` / `@accel` / `@rall` are start-only sugar for it, closed by `@!rit`, `@!accel`,
  `@!rall` or `@!textSpan`. An unclosed span draws nothing at all — not its dashed line and
  not its word — and is an error (`LYS4018`). That is LilyPond's own answer: its
  `Text_spanner_engraver` ends an unterminated span by discarding it, so there is no default
  length anywhere to fall back on. Lily#'s one-measure fallback is retired, together with
  the search that let the next `rit.` end the previous one. Pairing is per (staff, voice),
  so a terminator in another voice reaches nothing.

- **The ottava and the pedal are spans too.** `@ottava … @!ottava` — one terminator for
  `@ottava(bassa)` and `@quindicesima` as well — and `@sustain … @!sustain`,
  `@sostenuto … @!sostenuto`, `@unaCorda … @!unaCorda`. **`@loco`, `@sustainOn`,
  `@sustainOff`, `@sostenutoOn` and `@sostenutoOff` are retired:** the direction moved out
  of the name and into the `!`. This is LilyPond's model said once rather than a departure
  from it — `sustainOn` is `#(make-span-event 'SustainEvent START)`, one span event with a
  direction argument, and the On/Off suffix was only how the surface command spelled it.
  `@treCorde` stays as sugar for `@!unaCorda`, because it is a word the page actually
  prints; `@loco` went because it named a mark nothing printed, and LilyPond has no `\loco`
  either. Refusing to draw an unclosed ottava or pedal is this language's answer and not a
  port — LilyPond draws both to the end of the music, in silence.

- **A part setting written beside a section's part cells is refused.** `clef` and `octave`
  there are `LYS1035`; `instrument` and `transpose` already reached `LYS0030`, whose message
  now names where a one-part setting goes. All four belong to no cell in that position, so
  nothing read them: `clef` did nothing at all, and `octave` was worse than nothing — the
  resolved pitches did not move while the LilyPond twin's wrapper for the whole part flipped
  from `\relative c'` to `\fixed c'`. The position is the rule, not the keyword:
  `part m { section A { clef bass … } }` and `section A { clef bass c'4 … }` are both
  correct, because only a section holding cells has nowhere to put a loose one.

- **A `form` that plays a section declared only as a header is refused** (`LYS1036`). With
  `section A { key g major }` as A's only declaration, the page armed the header's key and
  carried it into the next section's bar — a header-only section engraves no bar, so the
  boundary that would restore the score key never fired — while the LilyPond twin wrote no
  key at all. It is `LYS1005`'s sibling, and it asks whether ANY declaration of the name
  carries music, so a section belonging to a part this score does not draw stays legal. An
  empty `section A { }` is deliberately not a header.

- **A phrase reference's interval argument is removed.** `Melody'(3)` no longer plays the
  phrase a third up; the octave marks `Melody'` and `Melody,` are unchanged. The glued form
  made `'` mean "an octave" or "upwards" depending on whether `(N)` followed, with a 1-based
  degree on top of that, and a single space turned the whole thing into a reference followed
  by a slur. Transposition is a part property and chromatic, so a motif quoted a third
  higher is written out.

- **A percent repeat prints the sign its body's LENGTH earns**, exactly as LilyPond decides
  it. A one-measure body is unchanged. A two-measure body prints ONE double sign on the bar
  line between the pair, and both measures under it print no music. Anything else — shorter
  than a measure, longer than one, or a run of three or more — prints ONE repeat slash where
  the repetition starts and leaves the rest of its measures blank. Equal durations give a
  plain slash, unequal ones the double. LilyPond has two length tests and one else, not four
  cases; the belief that it reserved the slash for sub-measure patterns came from the grob
  descriptions rather than the iterator, and `LYS2014`, which admitted the invented picture,
  is retired with it.

- **A tab staff's style follows the score, and a numbers tab draws no tie.** `tab NAME` with
  no `as` clause is `as numbers` when the same part is also on a notation staff — that staff
  already carries the meter, the rests, the dots, the stems and the ties — and `as full`
  when the tab stands alone. An explicit clause always wins; a condensed, combined or grand
  staff counts as a notation staff and an ossia does not. Separately, `as numbers` no longer
  draws ties: LilyPond's tab context hides the tie and says a held note is held by dropping
  the tied-to fret number. `as full` keeps its ties, and slurs are unaffected in both, which
  is also LilyPond's answer.

- **`staff <clef word>` alone names a part.** `staff bass` renders a part named `bass`, and
  says so (`LYS1007`) when none is declared. The reference scan read that lone word as a
  clef with the name left off and collected nothing, so a score whose staff named no part
  engraved a page of empty bars while `lysc check` answered "No errors found". Four words
  could reach it: `treble`, `bass`, `alto`, `tenor`.

### New

- **A section reference carries octave marks** — `~B'`, `~B,`, `[1. B']` — shifting the
  relative frame that play opens in, one octave per mark. It is the spelling and the meaning
  a phrase reference already had. The shift belongs to the occurrence: `~B ~B'` is one
  section played at two octaves, and the reference after it is back at the part's anchor.

- **`section ~A { … }` declares that the section prints no rehearsal letter.** The tilde
  keeps one meaning at both sites — "the other one than the default". A plain section
  carries a letter and a reference's `~` hides it; a `~` section carries none and there the
  reference's `~` shows it. The whole rule is `shown = (declaration hides) == (reference has
  ~)`. A section cut solely to carry a repeat edge should not be labelled, and that is a
  property of the section, so it is written once on the declaration.

- **A form can spell a third volta ending** — `:| [3. C]` — which the music spelling could
  and the form could not.

### Diagnostics

- **A node's address is where its own text starts.** Every source-pointing feature — the
  SVG's `data-pos` that click-to-source resolves, the `(line, column)` `lysc check` prints —
  took the node's position INCLUDING the whitespace in front of it, so the first note of
  every indented line carried the offset of the newline and the indent: a click there lit
  nothing, and an overfull measure whose first note stood at column 5 reported column 1.
  Only a composite node was affected — a note, a chord, a repeat — because leading trivia is
  overridden by tokens alone.

- **A drawn tie or slur cites the character that wrote it**, so clicking a bow in the
  preview jumps to its `~` or its `(`. Ordinary bows carried no source offset at all, so a
  caret on `~` lit the nearest preceding address, which is the note. The third bow family —
  a laissez-vibrer or repeat tie, drawn by an annotation rather than by a symbol of its own —
  cites that annotation.

- **A rehearsal letter that is written and not printed says where** (`LYS4019`). A `@mark`
  inside a container that owns its own walk — an inline ending, a tuplet, a repeat, a cue —
  was dropped by the collector in silence. The drop is fixed (below); this is so that the
  next way to lose one cannot be silent either. A `@mark` inside `repeat unfold N` prints
  once.

- **A grace body says what it drops** (`LYS4020`). The body is parsed by the ordinary
  music-block parser, so it accepts everything a music block accepts, while the collector
  read a column's pitches and duration and nothing else. Most of that list has since left it
  (below); what remains is reported at what was written, as a warning — "not drawn yet"
  rather than "do not write this".

- **A part engraved on two staves no longer complains twice.** A score putting one part on
  both a standard staff and a tab staff collects it once per staff, and the per-voice sanity
  scans — the tie target, the unclosed slur, the unopened manual beam, the slur or tie
  crossing a cue boundary — appended to lists living on the whole collect. The scans now run
  once per voice, however many staves engrave it.

- **An unclosed `form` repeat is one error at the `|:`.** `form main { ~Body |: A }` used to
  report the form's own `}`, then `score`, `{`, `staff` and `}` as five things a form cannot
  hold, and only then the missing `:|` — the item loop ran to end of file, so the score block
  was consumed as stray form items and four of the five errors were about good text. The
  loop now stops at the form's own closing brace and reports the missing half as `LYS4017`.

- **An overfull bar that runs into a `repeat` is reported where it was WRITTEN.** A bar left
  open in front of a repeat is part of the repeat body's first bar, so the warning landed
  inside the body — in music the writer had not made a mistake in.

- **An inline volta ending's own bars are counted.** The measure validator held a whole
  `[1. … ]` ending as one opaque zero-duration item, which nobody else does, so
  `[1. c'1 c'1 c'1 | ]` in 4/4 was silent and the note value did not thread through the
  ending into the music after it.

- **The tree keeps post-events in the order they were typed**, so every node stands where it
  says it stands, and the two orders of a post-event run agree on their diagnostics too.

### Engraving

- **A grace body is engraved, heard and exported.** The body is now walked by the ordinary
  walker rather than read for a bare note's pitch and duration, and everything that walk
  reaches comes with it: a CHORD is one column with N heads, through the same chord and
  accidental rules a full-size chord uses read out of the grace's own fonts; a REST is a
  column with no head, and the beam covers the leading run of heads; a DOT is drawn and
  clears the flag only where the flag is; a PHRASE reference expands; and a TUPLET's notes
  are engraved, heard and exported, with only its bracket and number still dropped. The
  page itself does not move. What the change exposed on the way were five real defects it
  then fixed — among them a grace in the second voice displacing the FIRST voice's
  noteheads, and a grace cutting a beamed run it should have been spanned by.

- **A rehearsal letter is built where its note is**, so the containers stop swallowing it: a
  chart writing A, B, C and D printed only A, because the other three stood inside a second
  inline ending and drew nothing at all.

- **A `rit.` cannot be ended by the next playing of itself**, so a repeated section draws it
  the same both times. The spanner was ended at "the next `rit.`/`accel.` on the same staff"
  over the marks of the PLAYED piece, so a section the form repeats contributed one instance
  that closed the other. From one written mark, the first playing covered six bars and the
  second one. The hairpin carried the same defect and is fixed with it.

- **Both ends of a text spanner are the writer's.** The left bound was a constant, so
  `c4 d e@rit f | g@!rit` drew from `c` rather than from `e` — the terminator was honoured
  and the start was not — and the bound padding is now spent where LilyPond spends it.

- **A lyrics row clears the bottom string of the tab staff above it.** The cause was one
  quantity — how tall is THIS staff — written in three places, two of which answered with
  the score's nominal four staff spaces however many lines the staff actually has.

- **A tab staff prints none of the markup the notation staff beside it already carries**,
  and the switch is `as numbers` vs `as full` rather than "is it a tab" — so a `@text` on a
  tab with no notation staff beside it now appears, and an `@accent` on a numbers tab does
  not.

- **A `rit.` above a system's top staff reserves the room it is drawn in**, so it no longer
  collides with a lyric on the system above.

- **A chord row over a `rit.` clears it on every system, not only the first.** The row is
  spaced against the staff below it, and the staff's own `rit.`/`accel.` text is
  outside-staff ink standing between the two — which the first system's placement knew about
  and no later system's did, because a row above a later system is placed by the loose-line
  chain and that chain measured the staff's INSIDE silhouette.

- **A dynamic on a lower voice is engraved at its own note.** The label's column was resolved
  against the STAFF's stream of items, so the voice's item index named whatever the first
  voice happened to have at that ordinal. An item index only means something inside the
  stream it was recorded against, and the sibling script side had always resolved the
  voice's own measures — so one note could carry two marks that disagreed about where it was.

- **The percent-repeat sign is LilyPond's own shape:** the slash is the parallelogram
  `Lookup::repeat_slash` builds, cut horizontally at its ends, rather than a stroked line cut
  square to the slope — which made the ink 0.51 too tall and 0.51 too narrow on a tab staff,
  where everything is 1.5-sized. Its two dots now hang off the edges of the whole slash group
  with LilyPond's negative kern instead of a constant offset.

- **A repeat barline's dots are the size LilyPond draws them, and sit where its search puts
  them.** LilyPond has no radius there at all — it stamps the `dots.dot` glyph, whose half
  extent is 0.225 — and the drawn circle was 0.2. The horizontal room a repeat barline
  reserves is computed from the same number, so it had been reserving for a dot LilyPond does
  not draw. Their vertical place comes from LilyPond's search for the first space wide enough
  to hold a dot and a staff line, folding the staff about its centre; Lily# used 0.5, which
  is that search's answer for five lines and for three and wrong for the rest — a one-line
  rhythm staff wants 0.45, and 0.5 put its dots nearly on the single line.

- **What a part writes on a `combinedStaff` is drawn on that part's own notes.** The combiner
  rewrites both streams — moving notes between the two staves it draws, merging a shared
  moment into one column, leaving unengraved whatever the other part is covering — while
  everything a part hangs off a note was still addressed by where it stood in the part. So on
  the second part all of it landed on the FIRST part's notes. A passage the combiner engraves
  with nobody now takes its markings with it, which is what LilyPond does.

- **The last block on a page is solved into the paper**, not into the height the page was
  cropped to, and the crop is then sized from where the block is drawn. A spring lands on its
  minimum exactly when the room it is given is short, and the room this chain was given was
  not a room at all.

- **A row leading the next system is spaced against that system's staff as LilyPond publishes
  it** — outside-staff ink and all. The chain closed on the next system's first spaceable
  staff by reading its INSIDE-staff silhouette plus one hand-merged special case, where
  LilyPond spaces a loose line against the axis group's skyline.

### MIDI, MusicXML and the LilyPond twin

- **A form's `:|*3` plays three times.** The MIDI exporter read neither the written play
  count nor the form walk's — it was `max(2, endings)` — so a form repeat sounded twice while
  the same body written inline sounded three times.

- **A section boundary restores the score METER in every reader.** A section stating no
  `time` of its own opens at the score meter, so a mid-section change cannot leak into the
  next section. The page obeyed that and the measure validator agreed; three of the five
  readers did not, and each exporter had to be told separately.

- **A standalone section header is a header wherever it is written.** The same book with its
  header moved across the part produced two different LilyPond twins — one of them the
  directive twice and not one note — while the page, `--pitches` and `check` all agreed
  either way. The two spellings differed by line order alone.

- **A plain repeat imported from MusicXML comes back as sections plus a form.** The importer
  left everything but first/second endings as one flat section whose measures were joined by
  bar lines, which writes `|:` and `:|` into the music — a book Lily# now refuses.

- **A phrase named in a grace body is heard and exported**, not only engraved.

## 0.4.0

The first release installable from the VS Code Marketplace (`yotsuda.lilysharp`);
0.3.0 shipped as tagged GitHub binaries only. It is also the first release that
changes the language, and every change below is diagnosed rather than silent.

### Breaking changes

- **Chord entry is the printed symbol** — `Am`, `G7`, `F#m`, `Bb7`, `Gm7-5`,
  `Cmaj7/E`: an uppercase root, optional `#`/`b`, a bare quality. The LilyPond-shaped
  lowercase `:` entry (`a:m`, `g2:7`) and its per-chord durations are replaced by
  measure-relative placement — a bar's entries divide it on the beat grid the beams
  already own, and `.` holds the previous chord one more beat. The case is the
  grammar: uppercase letters are roots, so `R` the rest never collides and `b` after
  a root is a flat, which is why altered tensions spell `+`/`-` (`Bb5` remains
  B-flat's power chord). `LYS1028` names the old spelling.
- **The `$` sigil is removed.** A bare name is a phrase reference. The ambiguity it
  hid is closed at the declaration instead: drum vocabulary and `q` are refused as
  phrase names (`LYS1030`), dynamics were already reserved, and the clef words stay
  reachable because `clef bass` owns its keyword.
- **A staff's display name is a quoted string** — `staff flute "Flute"`. A trailing
  bare word now always reads as a part reference, so `staff flute click` no longer
  eats `click` as a label and silently stops the click track. The corpus wrote
  neither form, so the measured migration cost was zero of 572 books.
- **`NoteColumn.force-hshift` is refused** (`LYS1029`) rather than accepted and
  ignored — the exact no-op four documents claimed the language did not have. Its
  row and the implementation flag flip back together. In the same pass
  `NoteHead.color` and `Stem.color` became supported: their reader had been live all
  along, so a correctly coloured score shipped with an error and exit 1.

### New

- **`paper` blocks.** A page's dimensions come from the source, and `size <name>`
  sets width, height and the four margins from the paper table, each margin scaled
  from a4 exactly the way `scm/paper.scm`'s `set-paper-size` scales it — horizontal
  by the width ratio, vertical by the height ratio, rounded to whole millimetres.
  `size a4` is pinned as the identity.
- **Named `fonts` and `paper` blocks.** `fonts NAME { }` / `paper NAME { }` at the
  top level declare reusable blocks that bind nothing by themselves; a score
  references one or overrides part of it in place, the override reading as if its
  entries were appended to the named block.
- **MusicXML**: import carries the stated page across as a `paper` block, in
  millimetres through the scaling bridge, writing only the keys the source wrote;
  export emits a form's custom text.

### Engraving fidelity

- Lyrics saw the largest body of work: syllables align on their own voice's
  notehead, a melisma span became the range rod it always was, every reservation
  lands on the column its syllable is drawn on, a word crossing a barline is one
  rod, and an independent lyrics row below a multi-staff system now reads that
  staff's own profile — it had no floor at all, and was engraved through the notes
  on every system but the last.
- Lead sheets: every line opens with a bar, no bar runs through a word, stanza
  numbers anchor at the line start clear of the opening bar, and the grid row prints
  the meter.
- Pedal brackets and text-style pedal words hang from their own staff on their own
  spanner; bar numbers hang on their staff rather than the system's top band.
- Spacing: a glyph is priced at the value it is drawn at rather than its scaled
  duration, and several wishes average the way LilyPond averages them.

### Performance

- Keystroke latency in scores with lyrics: the loose-line chain caches its prefix and
  closes live, verse skylines ride the measure layouts' identity so both passes share
  one store, and the lyric band joins the per-system memo.

### Verification

- The LilyPond-fidelity ledger is now **573 recorded geometric quantities** against
  LilyPond 2.26.0 (was 529), with **222 SVG snapshots** and **5816 tests**, green on
  Windows and Linux.

### Packaging

- The VS Code extension ships as one self-contained VSIX per platform, each bundling
  that platform's .NET runtime and native rendering, so users install nothing but the
  extension.

## 0.3.0

First tagged release. Earlier version numbers (0.1.x, 0.2.x) were internal
assembly versions that were never tagged or distributed, so this entry describes
the product rather than a delta.

### Highlights

- **The Lily# notation language** — parts, sections, forms and scores; phrases
  (named music); pitches, durations, tuplets, grace notes, slurs (including over
  chords), ties, articulations and dynamics; lyrics; chord rows and staff-less
  lead sheets; volta repeats with inline endings; parallel voices; mid-piece key,
  time and clef changes; rhythm (comping) notation — `/` slash notes on the
  middle line, bare durations that repeat the previous note or chord
  (`bes8 8 8 8`), and one-line rhythm staves via `staff … as lines 1`; lyric tracks bind
  to their own melody (`lyrics ja sings vocal`) and can print as words-only
  rows at that melody's rhythm — chorus words on an instrumental part. A
  score is a vertical stack of bands: a bound `lyrics` row directly below
  its staff is that staff's verse, a `chords` row directly above a staff
  aligns the symbols over it. The
  complete grammar is in
  [`docs/GRAMMAR.md`](docs/GRAMMAR.md), with a tutorial in
  [`docs/TUTORIAL.md`](docs/TUTORIAL.md). Lily# is deliberately **not**
  LilyPond's language: backslash constructs are rejected.
- **LilyPond-fidelity engraving.** Beam quanting, slur and tie scoring, skylines,
  spring spacing and page breaking are ported from LilyPond (GNU GPL; every
  ported file is listed in
  [`LILYPOND-ATTRIBUTION.md`](LILYPOND-ATTRIBUTION.md)), and the output is
  continuously measured against LilyPond 2.26.0 through a ledger of 529 recorded
  geometric quantities and 220 SVG snapshots.
- **Outputs**: SVG, PDF, PNG, MIDI and MusicXML from one source file.
- **`lysc` CLI** — `check`, `layout`, `svg`, `pdf`, `png`, `midi`, `xml`; see
  [`docs/CLI_REFERENCE.md`](docs/CLI_REFERENCE.md).
- **VS Code extension with live preview**, backed by a full LSP server:
  diagnostics as you type, completion (keywords, pitches, dynamics, font faces),
  hover, document symbols, go-to-definition, references, rename, formatting,
  semantic highlighting, folding, code actions and signature help. Preview
  updates run through an incremental compiler (Roslyn-style red-green syntax
  tree, single-pass parsing, per-system layout and render memos), so a keystroke
  re-renders far less than the whole score.
- **Bundled fonts** — Emmentaler for music glyphs, TeX Gyre Schola / TeX Gyre
  Heros for text, with all text measured from the bundled files: the engraved
  page does not depend on which fonts a machine has installed.
- **Cross-platform** — .NET 10; binaries are published for win-x64, linux-x64,
  osx-x64 and osx-arm64. The full test suite (5,600+ tests) runs green on both
  CI legs, Windows and Linux; macOS binaries are built but not CI-tested.

### Known limitations

- Cross-staff beam layout is not implemented.
- MusicXML export does not yet emit lyrics or tuplet numbers.
- Release binaries are not code-signed, so Windows SmartScreen or Smart App
  Control may warn about or block `lysc.exe`. Unblocking the file, or running
  `dotnet lysc.dll` on a machine with the .NET 10 runtime, avoids it.
