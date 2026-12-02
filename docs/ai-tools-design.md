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

**Setting up another LLM.** The command *Lily#: Set Up AI Tools for Claude Code* registers
`lysc mcp` with Claude Code at the user's level (`claude mcp add --scope user lilysharp`). No skill is
written: the server's `instructions` say what Lily# is and which tool to call first, and an MCP client
puts them before the model. The registration names the `lysc` of the installed extension. That path
changes with each version, so the extension registers it again when it starts with another one, if it
was set up. Other LLMs get the same MCP server: the command offers the line to register in theirs.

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
  Claude Code (the owner's rebuild). §6: a proposal, for the owner.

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

**Words alone are written in** (the owner's decision of 2026-12-02: "adding words needs no proposal; what is not liked is
undone with Ctrl+Z"). `proposeScore` (and so `writePart`) tells a change of words alone from the rest: the two texts are
the same once their lyrics tracks, their scores, their `singer` lines, the `lyrics NAME` of a part's block, comments and
spacing are set aside (`AiTools.WordsOnly`) — no note, chord, part, section or form changed. Such a change goes into the
editor at once, unsaved, as one edit (the extension's `write`; `lysc mcp` writes the file): no panel, and none of the checks
of the music — bars, ranges, chords — which it does not touch. It still compiles, and a syllable left with no note goes back,
looked for in **every** score (`AiTools.LostSyllables`: LYS4001 is said of the first score alone, and words that only a
second score sings, as `score english { … sings english }`, were not checked). A warning the words bring is told to the
model with the answer. On the owner's trial song, the English words and `score english` alone were words alone; the change
Copilot had proposed, its twenty notes moved, was not.

**Orecchiante** was asked (its `docs/repro/REQUESTS.md`, 33) to choose the voice the heard melody fits: all of it if one
voice holds it, else the voice that holds all but a few stray notes (they are often misreads, and Lily#'s warning points at
them), else no `instrument` (then Lily# checks no range).

**Left for the owner** (seen in the same log): for a run of notes below a voice's range, the range finding's fix ("write it
an octave higher") could put the instrument first. Step 2 (§6) would make the question smaller: nothing goes back for a range.

## 6. Step 2, to be decided: every change written in, the difference shown on the score

The owner, 2026-12-02: "it may be better to show the difference visually and always accept it by itself — but I cannot
think of a good screen for it." Not built; this is the proposal.

- **Written in at once.** Every proposal goes into the editor as one edit, unsaved; Ctrl+Z takes all of it back. No Accept
  button: what is not wanted is undone. (Copilot's own edits in an editor work so too: written, then kept or undone.)
- **The difference on the score, not in the text.** The preview draws the notes added in **green** and the notes taken away
  in **red** where they stood (the owner's decision of 2026-12-02); a note changed is both, the old one red, the new one green.
  They stay until the next edit by hand. A wrong turn in the music (the seventh the octave moves
  made) is seen at a glance where a text diff hides it.
- **One thin strip over the preview**: "AI changed: B bars 3–5, words `english`, a new score `english`" with two buttons,
  **▶ Play what changed** and **Undo**. It goes at the next edit, or when closed.
- **A new score is shown, not hidden** (the owner, the same day: Copilot added `score english` and it was not noticed). The
  strip names a score the change added, with a button that switches the preview to it; and a tool lets the model switch the
  preview itself (`lilysharp_showScore`: a file and a score's name — "here is the English version"), as a musician picks
  one from the preview's list. A model that adds a score to sing words says so and shows it.
- **What still goes back**: what would break the score — it does not compile, a bar does not add up, a syllable has no
  note. The rest (a range, chords no hand holds, the music check of a new piece) is told to the model after the writing, and
  shown in the strip as warnings, not used to refuse.
- **To decide**: whether the proposal panel (the AI candidate panel: the score before and after, Accept / Ask Again /
  Reject) goes. A new piece never used it — it is written into its empty file already — so the question is only the changes
  to a score that is there. And whether the strip offers *Play what changed*: each change a button of its own (bars near each
  other, a bar or less apart, one span), played as the preview's Range plays a span; a change with no bar (a part's
  instrument, a score) plays from the start.
