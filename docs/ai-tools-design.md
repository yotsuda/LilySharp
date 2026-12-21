# Lily#'s AI tools in one place — for Copilot's chat and for any other LLM

The owner's decision of 2026-12-02. Lily# gives Copilot's chat a set of tools: the guides, reading a
score, its chords, the voicings a player can hold, the review, writing a part, and proposing a
score. The owner wants the same tools for other LLMs too: Claude Code, Codex, Gemini CLI, ChatGPT's
and Claude's desktop apps. The owner also wants them **without the code written twice**, reached
safely and in steps, with no work that a later step throws away.

## 1. The end state

**One definition per tool.** `LilySharp.Core.Ai` holds what every tool does and every word it says
back to the model, so the model gets the same answer whoever calls it. Its name, its description
and its input schema are written once, in the extension's `contributes.languageModelTools`: Core
embeds package.json, and `lysc mcp` lists the tools from it (`AiTools.Definitions`).

**Two ways in, both thin.**
- **The language server**, through the request `lilysharp/aiTool { Name, Input }`. Copilot's
  chat calls the tools this way. The server reads a score as it stands in the editor, saved or not:
  it already holds the open documents.
- **`lysc mcp`**, a stdio MCP server in the same `lysc` that the extension ships. Every other LLM
  calls the tools this way. It reads scores from the disk.

The two hold their own **session**: what the guide drew for the next piece, and which findings were
already sent back once. The session lives as long as their process does.

**What the extension keeps.** Only what needs VS Code's screen:
- the AI candidate panel, where the musician plays the proposal and accepts, asks again or rejects it;
- writing a new piece into the editor;
- reading a scan and mending it beside the scan (`lilysharp_readScan`, `lilysharp_fixScanBars`).

A tool's answer can carry a **show** action. The extension carries it out in the panel. `lysc mcp`
carries it out by writing the file, as an LLM with no panel writes a file anyway.

**Setting up another LLM.** The command *Lily#: Add the MCP Server to Claude Code* registers
`lysc mcp` with Claude Code at the user's level (`claude mcp add --scope user lilysharp`). No skill is
written: the server's `instructions` say what Lily# is and which tool to call first, and an MCP client
puts them before the model. Other LLMs get the same MCP server: the command writes the line to
register in theirs to the Lily# output channel.

**Added only when the user says so** (2026-12-06, the same shape as Soro's and Kakiwari's, at the
owner's word that the three be alike, menus included). A registration at the user's level is read by
every Claude Code they start, on any work, so installing the extension adds nothing by itself
(`src/aiSetup.ts`):
- **Asked right after the install** (the owner's word, 2026-12-06): the extension starts with VS Code
  (`onStartupFinished`), so the question comes at the first start, not at the first score opened. The
  language server is not started for it: only a `.lys` open or opened, or a need for it (a lys fence,
  an export), starts its .NET process, as before. What runs in every window is the registering of
  commands and providers and the quick looks for the readers and DAWs (`reg.exe`, about 0.2 s), which
  any Markdown file opened ran already. A user who installs Claude Code later is asked at the next
  start after it: while `claude --version` fails, nothing is remembered.
- **Asked once**, five seconds after the extension starts: *"Lily#: add its MCP server to Claude
  Code? Claude Code can then write, read and check scores with Lily#'s tools."* — **Add** / **Not Now**
  / **Don't Ask Again**. Asked only in an installed extension (`ExtensionMode.Production`) with a
  lysc, where `claude --version` runs and `claude mcp get lilysharp` finds nothing (those two only read, and run before the question: the extension README says so, external review 2026-12-21 item 27). On Windows `claude` is found on PATH as Windows finds it: a `claude.exe` runs with no shell, a `claude.cmd` shim through `cmd /d /s /c` with every argument escaped for cmd and the shim (`aiSetupCore.cmdShimArg`, cross-spawn's rule) — before 2026-12-21 a path with `&` or `%NAME%` went to cmd as written. Not Now, or the
  notice closed, puts it off to the extension's next version; Don't Ask Again is for good. Found
  registered (by hand, or by an earlier version), it is remembered and not asked.
- **Run from a place of its own** (owner's decision 2026-12-08, as Soro's, Shosa's and Kakiwari's;
  `src/mcpServerPlace.ts`): the extension's `server` folder (lysc with its .NET and fonts, about 89 MB)
  is copied to `%LOCALAPPDATA%\LilySharp\mcp` and registered from there. A Claude Code that is open
  runs the server it started with and holds its files; were they the extension's, VS Code could not
  move the extension's folder to update it — "Please restart VS Code before reinstalling", even with
  VS Code closed (Shosa's report the same day: its `shosa.exe mcp` held by two Claude Code sessions).
- **Kept current without a word.** At each start the registration Claude Code has now is read: the
  place's is copied again when the extension brought another server (`.copied-from` in the place names
  the server folder, its lysc's size and time); a file a running Claude Code holds is renamed
  `*.old-<time>` and the new one put beside it, and the old ones go when nothing holds them; what the
  extension's folder does not hold is taken away. A lysc registered inside one of this extension's
  folders (as versions before the place did) is moved to the place and registered from there. A lysc
  registered from anywhere else — a build of one's own, `tools/Deploy-Lsp.ps1`'s copy in
  `%LOCALAPPDATA%\LilySharp\mcp-dev` — is left alone.
- **Taken off** by *Lily#: Remove the MCP Server from Claude Code* (the Command Palette only): off
  Claude Code's list, the place deleted, and not asked about again.
- **Not left behind when the extension is uninstalled** (owner's decision 2026-12-08):
  `vscode:uninstall` runs `out/uninstall.js` (`src/uninstall.ts`, Node with no `vscode`): a
  registration of the place is taken off Claude Code's list (one of anything else stays), and the place
  is deleted. What a Claude Code still open runs cannot be deleted on Windows and stays.
- **What is remembered follows Claude Code's list** (owner's decision 2026-12-08). At each start,
  where it is remembered as added, `claude mcp get lilysharp` is asked too: taken off from outside
  (`claude mcp remove` by hand, Claude Code set up anew), it is forgotten and asked about once, as by
  one who never answered (unless Don't Ask Again or Not Now in this version stands). While
  `claude --version` fails nothing is concluded. (Found 2026-12-08: a registration of Deploy-Lsp's copy
  was remembered, removed by hand, and the question never came.)
- Remembered in `globalState`, by the three extensions' common keys: `mcp.claudeCode.registered`
  (boolean) and `mcp.claudeCode.asked` (`"never"`, or the version it was put off in); and Lily#'s own
  `mcp.claudeCode.lysc`, the lysc registered.

**Why MCP and not commands.** The owner asked on 2026-12-02 whether plain commands would do. For the
agents they would. But two things decided it:
- Claude's and ChatGPT's desktop chats run no commands, only MCP servers.
- `proposeScore` sends some findings back **once** per piece. That needs memory across calls, which
  a server process has and a command does not.

## 2. The steps

Each step leaves Lily# working and moves code; nothing is written to be thrown away.

1. **The read-only tools.** `readChords`, `chordVoicings` and `reviewScore` move to
   `LilySharp.Core.Ai`, with the registry and `lilysharp/aiTool`. Their TypeScript becomes one
   generic call.
2. **`lysc mcp` and the setup command**, with the tools of step 1 and `readGuide`. The guides are
   embedded in Core. The draw moves with `readGuide`, and the extension asks the server for the drawn tonic
   (`lilysharp/aiDrawnTonic`) for `proposeScore` to check, until step 4 moves that check too. How the tools are used,
   which Copilot's instructions file put before the grammar, is `docs/TOOLS_FOR_LLM.md`, read by both. From here,
   other LLMs can use Lily#.
3. **Reading, and a new piece's name and draft.** `readScore`, with its pages, one part's view and what
   Lily# says of the score; `checkName`, the scores open in the editor taken as files are; `draftScore`,
   its drafts kept in the session. The extension asks the server for a draft (`lilysharp/aiDraft`) for
   `proposeScore` to propose, until step 4. What the compiler says of a text (`AiTools.Check`) is one
   function, the language server's `checkCandidate` its caller too.
4. **The gate of `proposeScore`, and the tools that go through it.** `writePart` and edits by old and
   new text (`ApplyScoreEdits`) move with it: each makes a text that the gate then checks, so neither is
   offered to another LLM before the gate is. Everything the gate checks moves to C#, with the session's
   once-only memory:
   - errors, bars that do not add up, notes out of range, lost syllables;
   - the music check, and the findings a revision brings;
   - chords no hand can hold, held clashes, singers on one line.

   The checks that read a finding's sentence read the finding's id instead, and what it counted
   (`CompositionFinding.Count`, `Of`, `Melody`). A proposal let through comes back as a **show**
   (`AiShow`): written into the file, or put on the panel, with what the model is told after each
   outcome. The extension keeps the panel and passes on what only it can read, the model and when
   the musician last spoke (Copilot CLI's log). `lilysharp/aiDrawnTonic`, `lilysharp/aiDraft` and
   `lilysharp/writePart` go. Then `listVoices` asks Cantoria's own program (`cantoria voices --json`)
   instead of its extension: on the PATH, else the one the newest Cantoria extension carries. The
   program reads the folders from `cantoria.json`, and the owner decided on 2026-12-02 that Cantoria's
   extension writes its settings there (in Cantoria's repository, the same day), so the program run by itself lists the
   voices the extension does. A VOICEVOX the extension started on its own port is not running for it.
5. **What is left over.** The TypeScript no tool uses any more is removed. Each step removed what it
   moved, so what was left was what Ask AI (the extension's own AI edit, which is no tool) still
   kept beside Core: what a model is told after a diagnostic and which warning is the machine's.
   `lilysharp/checkCandidate` now gives both with each diagnostic (`Fix`, `AiTools.FixOf`;
   `Machine`), and the extension's copies go. Ask AI keeps its own repair loop and the few lines that
   group diagnostics by line for its prompt.

## 3. Where it stands

- Step 1: done (`6e0ab2071`).
- Step 2: done (`7f1b2c788` the guides, `1a45d593d` `lysc mcp` and the setup command). Tried on
  2026-12-02 after the owner's rebuild: a new Claude Code session lists the tools, and `readChords` and
  `readGuide` answer as Copilot's chat is answered.
- Step 3: done (`eec85d147`). Tried on 2026-12-02 after the owner's rebuild: `readScore`, `checkName` and
  `draftScore` answer in Claude Code.
- Step 4: done (`fbcbe9541` the gate, `writePart` and edits; `b2bcfaf46` `listVoices`).
- Step 5: done (the commit after `b2bcfaf46`). The plan is carried out.
- §5 (`readScore` with `syllables`; words alone written in): done in session 1429. Not yet tried in Copilot's chat or
  Claude Code (the owner's rebuild).
- §6 (every change written in, shown on the preview; the proposal panel gone for the chat): done in session 1429, not yet
  tried in the real VS Code.

## 4. After the plan: Copilot's feedback of 2026-12-02

Copilot's chat composed 笑顔のリズム (a band of six parts, eight sections) and wrote what it found hard. The
owner asked for these three:

- **A draft says what Lily# already sees in it.** A dotted half counted as two and a half beats was found
  only when the whole piece was proposed, eight sections on. Each `draftScore` answer now ends with the
  mistakes a proposal is always sent back for (a bar that does not add up, a note out of range, a syllable
  with no note) and what does not parse (`AiTools.DraftNotices`). What a draft lacks yet (a score, a
  form) is not said.
- **`draftScore`'s edits take `all: true`**, as `proposeScore`'s do: one slip in several sections is mended
  in one edit.
- **The grammar says which parts a new piece needs.** Read whole it was 27 parts before a note. A part
  whose headings are all about what a piece may not have (a tab, drums, words, a lead sheet, text on the
  page, fonts, the paper, a mix, the layout) is marked "only for …" in the contents, and each part names
  the next one every piece needs (`AiGuides.OnlyFor`). On the day a band piece with words and drums, as this one,
  read 22; with no words, 20; a piano piece, 19.

Two points were left: the tools lost in the middle (the owner's Reload Window while the chat ran — not
Lily#'s), and one section a call, which keeps a reply from running long and being cut off.

## 5. Words for a melody that is there: `readScore` with `syllables`

The owner's request of 2026-12-02. Copilot's chat (Copilot CLI, claude-sonnet-5) was asked to translate the Japanese
words of a song read from a recording (Orecchiante) into English and add them as a lyrics track. Its log showed:

- It counted the syllables of each bar in a Python script of its own, rewritten three times (the bar line `|` was
  miscounted twice). It counted the **Japanese tokens**, not the notes: right only where the Japanese is right, and blind
  to which notes are long and which fall on the beat.
- The counts all matched, and the words still went wrong where the notes are: a weak word (`my`) on a dotted quarter, and
  the title's place at the phrase's peak (C6) given to `holding`.
- `proposeScore` sent the proposal back for notes out of the soprano's range that the score had had all along (Orecchiante
  chose `soprano` for a voice that goes down to B♭3). Told "write it an octave higher", the chat moved twenty melody notes
  up an octave: the run `aes bes c' d'…` that opens each verse's last bar now leaps up a seventh and falls back.

**What it answers.** `lilysharp_readScore` with `part` and `syllables: true` gives, bar by bar, the notes of the part that
take a syllable, in each section as written — its first time in the form, as the lyrics are written by section:

```
section V
  bar 1 — 3 notes: C4@1:1  D4@2:1.5  E4@3.5:1.5
    jp: か な し
    en: sad- ness falls
  bar 2 — 3 notes: G4@1:2  A3@4:0.5  B3@4.5:0.5
    jp: い う た
    en: down · ·
```

(`c'4 d'4~ d'8 e'8( f'4) | g'2 r4 a8 b8 |`: the tie and the slur hold their first note's syllable. The song in the
owner's report is not quoted: its words are licensed for personal use only.)

Each note: its pitch as written, `@` where it starts in quarter-note beats from 1, `:` how long its syllable lasts in
quarter notes (the tied and slurred notes it holds over included, up to a rest). Under them, each lyrics track the part
sings (the part header's `lyrics`, else every track), a syllable to each note, `·` where a note takes none. Bars with no
note to sing, one after another, are one line. A bar a section boundary splits goes on under its own number
(`bar N, continued`). Long readings come in pages, as the text does.

**Read off what Lily# does, not counted again.** The notes are the collected score's, and which take a syllable is
`LyricsCollector.BuildNoteIndices` — the rule the engraving and the voices use (a tie's or a slur's later notes are busy,
a grace note none). The syllables are the ones the collector placed (`MultiStaffScore.Lyrics`), matched to a note by its
bar and moment and to a track by where they are written. Each score that shows the part is collected, so a track that
only one score sings (here `english`, in `score english`) is read too; a note sung twice keeps its first syllable.
`AiTools.SyllableSlots`.

**Why in `readScore` and not a tool of its own.** Copilot's agent holds over a hundred tools and finds Lily#'s by search;
a new name is one more to be missed. A model reads the score before it changes it anyway, and the part's reading is where
it already looks. The same reading serves new words to a new melody.

**What it does not do.** It cannot tell that `horse's` is two syllables, that `memry` is misspelt, or that a translation
lost an "if". `docs/TOOLS_FOR_LLM.md` says it in words, with the reading: as many syllables as notes, stresses on long notes
and the beat, the hook where the original puts it, the meaning kept, words spelt and split as they are, and no note changed
for the words.

**Words are written in** (the owner's decision of 2026-12-02: "adding words needs no proposal; what is not liked is undone
with Ctrl+Z"). First built for words alone (a change that touched no note, told apart by comparing the texts with their
words set aside); the same day §6 wrote every change in, and words are one case of it. What it brought stays: a syllable
left with no note is looked for in **every** score (`AiTools.LostSyllables`: LYS4001 is said of the first score alone, and
words that only a second score sings, as `score english { … sings english }`, were not checked), and a score's own notes
out of range no longer send words back.

**Orecchiante** was asked (its `docs/repro/REQUESTS.md`, 33) to choose the voice the heard melody fits: all of it if one
voice holds it, else the voice that holds all but a few stray notes (they are often misreads, and Lily#'s warning points at
them), else no `instrument` (then Lily# checks no range).

**Left for the owner** (seen in the same log): for a run of notes below a voice's range, the range finding's fix ("write it
an octave higher") could put the instrument first. Since §6 a range sends no change to a score back, so the question is
smaller: the fix is told, not forced.

## 6. Step 2: every change written in, the difference shown on the score

The owner, 2026-12-02: "it may be better to show the difference visually and always accept it by itself — but I cannot
think of a good screen for it." Proposed here the same day; the owner decided: the proposal panel goes once the difference
is shown, each place a button that plays it, the notes added green and the notes taken away red — the colours the OMR bar
fixes use, kept one for both. Built in session 1429.

**Written in at once.** A change to a score that is there goes into the editor as one edit, unsaved — the stretch from its
first change to its last, anchored on the score as the server read it (`applyCandidate`) — and Ctrl+Z takes it back. There
is no Accept: what is not wanted is undone. A new piece goes into its file as before. The chat's proposals no longer use the
AI candidate panel; Ask AI (Ctrl+I, the extension's own edit) keeps it.

**What goes back** (`AiTools.ChangeWritten`): what would break the score — it does not compile, or it has more bars that do
not add up, or more syllables with no note (in any score: `LostSyllables`), than the score had. A score's own slips stop
nothing. The rest — a note out of range, a new warning — is written and told to the model with the answer, to mend what
is not meant. A new piece, while its composing goes on, keeps the checks it had (ranges, the music check, chords no hand
holds). The once-only sending back of a write by place's warnings is gone with the panel.

**What changed** (`AiTools.ScoreChanges`, `AiShow.Changes`): each score of the new text is collected and compared bar by
bar with the same score before — each bar's notes, rests and chord names, and its words. Bars that differ, a bar or less
apart, are one place; where bars were added or taken away, one place runs from the first bar that differs to the last.
A place is named by section and bar as written (`B bars 3–5`, `words in B bar 2`, a section played twice named once), and
carries the notes that sound there — where they are written, every part's. A score the change added is a place of its own
("a new score `english`"). The model is told the places, and to name a new score to the musician.

**On the preview** (`showAiChanges` in extension.ts; the page's `renderAiStrip`, `paintAiChanges`, `playChange`): a strip
over the score — *AI changed:* and a button for each place: **▶ B bars 3–5** plays it, every part, from the bar line before
its first note to where its last ends (the notes named are found in the note list by where they are written); a new score's
button turns the preview to it. **Before** shows the score as it was (rendered by `lilysharp/renderText`), the notes taken
away in red, in the score's place until pressed again. **Undo** puts the text before back while the score stands as the AI
wrote it (else it says to use Ctrl+Z). **×** closes the strip. The notes added are painted green on each new picture
(`changedWords`: the words both texts share are not lit). The strip and the marks go at the next edit of the score.

**Not built**: a tool for the model to turn the preview to a score (`lilysharp_showScore`) — the strip's button and the
model's naming the score were thought enough for now. The marks are by where words are written: a change that moves a note
without rewriting its word (none does now) would not be lit.