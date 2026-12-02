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
