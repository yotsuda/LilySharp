# Contributing to Lily#

Thanks for looking. A few things about this project are unusual, and they decide
whether a patch can be merged — please read the two short sections at the end
before writing engraving code.

## What is where

| Folder | What it is |
|---|---|
| `LilySharp.Core` | The compiler: parser, semantics, layout and engraving (the LilyPond port), SVG/PDF/PNG, MIDI, MusicXML, the LilyPond twin |
| `LilySharp.Cli` | `lysc`: compile, export, check, and `lysc mcp`, the MCP server for AI apps |
| `LilySharp.Lsp` | The language server the VS Code extension runs |
| `LilySharp.Tests` | xUnit, about 19,000 tests |
| `editors/vscode` | The extension (TypeScript): preview, playback, editing aids |
| `docs` | The language (`GRAMMAR.md` is the specification, `SYNTAX_REFERENCE.md` the guide, `GRAMMAR_FOR_LLM.md` the short form for models), design notes (`*-design.md`), `RELEASING.md` |
| `samples`, `site` | The books that ship and the website's; the tests compile every one |
| `audit` | The LilyPond fidelity ledger and the inventories the tests keep current |

## Licence

Lily# is **GPL-3.0-or-later**, and parts of the engraving engine are ported from
LilyPond and carry its authors' copyright (see
[LILYPOND-ATTRIBUTION.md](LILYPOND-ATTRIBUTION.md)). By contributing you agree that
your contribution is licensed under the same terms.

Do not paste code from a source whose licence is not GPL-compatible. That includes
code produced by a tool that reproduces training data verbatim.

## Reporting a bug

Engraving bugs are far easier to fix with a **minimal `.lys` that reproduces it**.
Please include:

- the `.lys` source, cut down as far as it still misbehaves
- what you expected and what you got (a PNG or SVG helps)
- `lysc --version`, and your OS

If the output differs from LilyPond's, say so explicitly and give the LilyPond
source you compared against — that turns a bug report into a fidelity report,
which is the more useful kind here.

## Building and testing

```bash
dotnet build LilySharp.slnx
dotnet test  LilySharp.Tests/LilySharp.Tests.csproj
```

The extension has its own suite: `cd editors/vscode`, `npm ci`, `npm test` (`tsc --noEmit`
first, then `node --test`). It reaches the `*Core.ts` modules, which import no `vscode`.
The rest is checked in a real VS Code: `npm run e2e` (after `dotnet build LilySharp.Lsp`) opens
an isolated window with the extension of the working tree and runs `e2e/suite.js` inside it —
the preview, the problems, completion, Export; on Windows it finds the `code` on PATH, elsewhere
set `LYS_E2E_CODE` to VS Code's executable. CI runs it on Windows.

All of this runs with the repository alone (.NET 10 SDK, Node.js 20 or newer). Three things
outside it are optional:

- **LilyPond 2.26.0's source** (`git checkout v2.26.0`): the tests that check each
  `LILYPOND-REF` citation against it look in `LILYSHARP_LILYPOND_SRC`, then a `lilypond-src`
  folder beside the repository, and have nothing to check without it.
- **LilyPond 2.26.0 itself**, to measure; never used by the build. Start it detached from the
  console's input (`cmd /d /s /c "lilypond … < NUL"`), or it can wait for a key forever.
- **The maintainers' private notes and corpora** (`LilySharp-Lab`, cited in `docs/HANDOFF.md`
  as `sessions/pNNN/…`). Nothing builds or tests from there.

`LilySharp.Core` is expected to build with **zero warnings**, XML documentation
included. A broken `cref` or an unclosed tag fails that bar.

Many tests are **SVG snapshots**. A change that moves the output will fail them,
and that is the point: rebaselining is a deliberate act, never a way to make a red
test green. If your change is supposed to move the page, say so in the pull request
and explain why the new picture is the correct one.

## Two rules specific to this project

These exist because Lily# is a **port**, not a re-implementation. They are what
keeps it converging on LilyPond instead of drifting into a lookalike.

### 1. Layout code comes from LilyPond's source, not from LilyPond's output

Engraving and layout are transliterated from LilyPond's `lily/*.cc` and `scm/*.scm`,
sign for sign. **Do not write a constant you read off a rendered LilyPond page.**
Measurement has two legitimate uses — finding a defect, and confirming a port — and
neither of them is authoring.

The test: can you name the LilyPond function and line the expression came from? If
yes, cite it:

```csharp
// LILYPOND-REF: lily/beam-quanting.cc:412
```

If no, the code is Lily#'s own invention and must say so with a `LILYSHARP-OWN:`
comment, so that the divergence is visible rather than disguised as a port.

### 2. Do not engineer for byte-identical output

The goal is that the *logic* matches LilyPond, not that the bytes do. Never add a
branch, an exclusion or an approximation whose only purpose is to keep the output
from moving. The test is the same one: which line of LilyPond has that branch?

Byte-identical output is a welcome *result*. It is not evidence that a port is
correct, and it is not a design constraint.

## More rules, for any change

- **Never return a plausible wrong score or sound in silence.** What is dropped, clamped or
  changed is said as a diagnostic; `LilySharp.Core/Syntax/Diagnostic.cs` holds every code.
- **One rule in one place.** Where two paths compute the same thing (the page and the MIDI,
  grace notes and the main line, the preview and the `.mid`), make them share it: fixing one
  leaves the defect alive in the other.
- **A fix comes with a test that fails without it.** See it fail, fix, then undo the fix once
  to see the test go red, and restore. A test that stays green against the bug proves nothing.
- **Line endings**: the files are CRLF under `core.autocrlf=true`. Keep a file as it was; an
  editor that writes LF leaves it mixed.
- A decision of Lily#'s own, not LilyPond's, says so (`LILYSHARP-OWN:`) and why. The meaning
  of the language (meter, repeats, what `q` repeats) is decided by what is musically right;
  LilyPond decides the drawing.

## Which document when

| You are about to… | Read |
|---|---|
| change the language | `docs/GRAMMAR.md`: the rule, the decisions behind it, the tests it names |
| port or fix layout | LilyPond's source at the cited line; `LilySharp.Tests/LpFidelity/` |
| touch playback or MIDI | `docs/playback-design.md`, `docs/expressive-tempo-design.md`, `docs/pedal-playback-design.md` |
| touch the extension | `editors/vscode/README.md`, and the `*Core.ts` beside the module you change |
| continue the maintainers' work | `docs/HANDOFF.md` §0 and §1.0, then `docs/RULES.md` |

`docs/HANDOFF-ARCHIVE.md` and `docs/RULES-CASES.md` are the verbatim history behind the
rules: search them when a rule's reason matters; do not read them through.

## Pull requests

- One concern per pull request.
- Say what you measured, and how. "It looks right" is not a measurement.
- If you changed engraving, include a before/after image.
- Keep `LILYPOND-REF` citations accurate — a stale line number is worse than none,
  because it invites the next reader to trust it.

## Releasing

Maintainers only, and it is a written procedure rather than a habit:
[`docs/RELEASING.md`](docs/RELEASING.md). One pushed tag builds the CLI binaries,
publishes eight platform-specific VSIXs to the Marketplace and creates the GitHub
Release — none of which can be taken back, since the Marketplace never accepts a version
number twice. The packaging mechanics it builds on are in
[`editors/vscode/DEPLOY.md`](editors/vscode/DEPLOY.md).

The release has a last check before every tag:
[`editors/vscode/MANUAL-CHECKS.md`](editors/vscode/MANUAL-CHECKS.md) §R — CI's real-VS Code run
green, then about ten minutes by hand and ear.

## Scope

Lily# is not trying to be LilyPond's front end, and its language is deliberately
not LilyPond's — backslash constructs are rejected on purpose. The long tail of
specialist notation (early music, microtonal, fretboard diagrams, clusters, ambitus)
is out of scope for now. If you are unsure whether something belongs, open an issue
before writing the patch.
