// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Ai;

/// <summary>One thing the compiler says of a text: where (an offset into it, 0-based line and column), how
/// grave ("error", "warning", "info", "hint"), what, and its code.</summary>
public sealed record AiDiagnostic(int Offset, int Length, int Line, int Char, string Severity, string Message, string? Code);

/// <summary>Reading a score, naming a new piece's file and writing its draft (docs/ai-tools-design.md §2, step 3).</summary>
public static partial class AiTools
{
    /// <summary>A reading's most in one answer: under the 8 KB past which Copilot's agent keeps a tool's answer
    /// in a file (owner's report 2026-11-11: a 12.8 KB score went there, and was read back in thirteen view and
    /// grep calls).</summary>
    public const int ScorePageBytes = 6500;

    /// <summary>
    /// The score as it stands — in the editor, saved or not, where the host has one (owner's request 2026-10-29:
    /// the chat's agent reads the disk, where an unsaved score is not and a saved one may be behind the editor) —
    /// in absolute octaves, as Ask AI sends it: the proposal is brought back to the file's relative octaves. One
    /// part alone where one is asked for, in pages, and what Lily# says of it after its text.
    /// </summary>
    private static string ReadScore(AiCall call, JsonElement input)
    {
        if (Str(input, "file") is null)
            return "Nothing read: give `file` (the .lys file's absolute path).";
        if (call.Score is not { } score)
            return Missing("Nothing read", call, input);
        string text = score.Text;
        string shown = AbsoluteForAi(text);
        bool absolute = shown != text;
        string name = Path.GetFileName(score.File);
        string? wanted = Str(input, "part")?.Trim();
        string? view = wanted is null ? null : ScorePartView(shown, wanted);
        if (wanted is not null && view is null)
        {
            var parts = PartLineRegex().Matches(shown).Select(m => m.Groups[1].Value);
            return $"Nothing read: {name} has no part `{wanted}`. Its parts: {(parts.Any() ? string.Join(", ", parts) : "none")}. Leave `part` out to read the whole score.";
        }
        // The notes that take a syllable, bar by bar, with the words the part sings under them: what words written to
        // the melody must fit (owner's request 2026-12-02, after Copilot's chat translated a song counting syllables in a
        // script of its own).
        if (Bool(input, "syllables"))
        {
            if (wanted is null)
                return "Nothing read: `syllables` reads one part's notes — give `part`, the sung part's name.";
            if (SyllableSlots(text, wanted) is not { } slots)
                return $"Nothing read: Lily# cannot read part `{wanted}` of {name} note by note — its music has no section, or the score does not compile (read it without `syllables` to see why).";
            var slotPages = ScorePages(slots, ScorePageBytes);
            int slotPage = PartNumber(input, "page");
            if (slotPage > slotPages.Count)
                return $"Nothing read: this reading of {name} has {slotPages.Count} page(s); there is no page {slotPage}.";
            string slotPaging = slotPages.Count == 1 ? ""
                : $"\n\n[Page {slotPage} of {slotPages.Count}. " + (slotPage == slotPages.Count ? "The end.]"
                    : $"Read the next with lilysharp_readScore, the same file, part and `syllables`, `page: {slotPage + 1}`.]");
            return $"{name} ({score.State}), part `{wanted}`: the notes that take a syllable, bar by bar, in each section as written "
                + $"(its first time in the form). {SyllablesReading}\n\n{slotPages[slotPage - 1]}{slotPaging}";
        }
        string how = (absolute
            ? " — shown in absolute octaves (the file itself is in relative octaves; every pitch here says its own octave). "
                + "To change it, call lilysharp_proposeScore with `edits`, each `old` copied from this text and its `new` in "
                + "absolute octaves too (or with the whole text, keeping `octave absolute`): Lily# brings it back to the file's relative octaves."
            : ". To change it, call lilysharp_proposeScore with `edits`, each `old` copied from this text (or with the whole new text).")
            + (view is not null
                ? $" This is part `{wanted}` alone: its own block, its music in each section and the phrases it calls. "
                    + $"With `part: \"{wanted}\"` beside `edits`, they change this part's text alone: the rest of the score need not be read. "
                    + "`[lines a-b]` says where a block stands in the file and `…` marks lines left out; neither is in the file."
                : "");
        var pages = ScorePages(view ?? shown, ScorePageBytes);
        int page = PartNumber(input, "page");
        if (page > pages.Count)
            return $"Nothing read: this reading of {name} has {pages.Count} page(s); there is no page {page}.";
        bool last = page == pages.Count;
        string paging = pages.Count == 1 ? ""
            : $"\n\n[Page {page} of {pages.Count}. " + (last ? "The end.]"
                : $"Read the next with lilysharp_readScore, the same file{(wanted is not null ? " and part" : "")}, `page: {page + 1}`"
                    + (view is null ? " — or give `part` (a part's name) to read one part alone" : "") + ".]");
        return $"{name} ({score.State}), {text.Split('\n').Length} lines, as it stands{how}\n{pages[page - 1]}{paging}{(last ? SaidOf(text) : "")}";
    }

    /// <summary>What Lily# says of a score, after its text (owner's report 2026-10-30: asked to mend a drum line
    /// that ran past the song, the chat's agent counted its phrases in a terminal script — "Run in terminal?" —
    /// where the warning named the bar to cut it at). Its errors and warnings, not a warning about the machine.</summary>
    private static string SaidOf(string text)
    {
        if (IsEmptyScore(text))
            return "";
        var said = Check(text).Where(d => d.Severity == "error" || (d.Severity == "warning" && !IsMachineWarning(d))).ToList();
        return said.Count == 0 ? "\n\nLily# finds nothing to warn of in it."
            : $"\n\nWhat Lily# says of it (the lines and columns are the file's):\n{DiagnosticLines(said, text)}";
    }

    /// <summary>A warning about the machine (a font the host lacks), not about the source.</summary>
    public static bool IsMachineWarning(AiDiagnostic d) => d.Message.Contains("is not installed on this system", StringComparison.Ordinal);

    /// <summary>
    /// What the compiler says of a text: its parser's diagnostics and every semantic validator's — the set
    /// <c>check</c> and the editor's squiggles use, so they cannot drift. A text whose validation throws is
    /// said to be not valid.
    /// </summary>
    public static IReadOnlyList<AiDiagnostic> Check(string text)
    {
        var tree = SyntaxTree.Parse(text);
        var found = new List<AiDiagnostic>();
        void Add(Diagnostic d)
        {
            int start = Math.Clamp(d.Span.Start, 0, text.Length);
            int lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
            int line = 0;
            for (int i = text.IndexOf('\n'); i >= 0 && i < lineStart; i = text.IndexOf('\n', i + 1))
                line++;
            found.Add(new AiDiagnostic(d.Span.Start, d.Span.Length, line, start - lineStart, d.Severity switch
            {
                DiagnosticSeverity.Error => "error",
                DiagnosticSeverity.Warning => "warning",
                DiagnosticSeverity.Info => "info",
                _ => "hint",
            }, d.Message, d.Code));
        }
        foreach (var d in tree.Diagnostics)
            Add(d);
        try
        {
            foreach (var d in Semantics.SemanticValidation.Run(tree))
                Add(d);
        }
        catch (Exception ex)
        {
            found.Add(new AiDiagnostic(0, 0, 0, 0, "error", $"Validation failed: {ex.Message}", null));
        }
        return found;
    }

    /// <summary>Diagnostics as lines for a model: one a line and message, how many times, and the fix where one
    /// is known — the spot on a long line quoted, a note out of its instrument's range moved an octave.</summary>
    public static string DiagnosticLines(IEnumerable<AiDiagnostic> diagnostics, string text)
    {
        var groups = new List<(int Line, string Message, int Count, string Fix)>();
        foreach (var d in diagnostics)
        {
            int at = groups.FindIndex(g => g.Line == d.Line && g.Message == d.Message);
            if (at < 0)
                groups.Add((d.Line, d.Message, 1, FixOf(d, text)));
            else
                groups[at] = groups[at] with { Count = groups[at].Count + 1, Fix = groups[at].Fix.Length > 0 ? groups[at].Fix : FixOf(d, text) };
        }
        return string.Join("\n", groups.Select(g => $"  - line {g.Line + 1}{(g.Count > 1 ? $" ({g.Count} times)" : "")}: {g.Message}{g.Fix}"));
    }

    /// <summary>What a model is told after a diagnostic's message: the spot on a long line quoted, a note out of its
    /// instrument's range written an octave toward it; empty for neither.</summary>
    public static string FixOf(AiDiagnostic d, string text) => SpotOf(d, text) + RangeFixOf(d, text);

    /// <summary>Where on a long line a diagnostic stands, its text quoted (owner's report 2026-10-30: "line 159"
    /// of a drum line of 70 phrases did not say at which one bar 57 starts). A short line is its own answer.</summary>
    private static string SpotOf(AiDiagnostic d, string text)
    {
        int start = Math.Clamp(d.Offset - d.Char, 0, text.Length);
        int end = text.IndexOf('\n', start);
        string line = text[start..(end < 0 ? text.Length : end)].TrimEnd();
        if (line.Length <= 100 || d.Char >= line.Length)
            return "";
        string at = line.Substring(d.Char, Math.Min(40, line.Length - d.Char));
        return $" [here is column {d.Char + 1}: `{at}{(d.Char + 40 < line.Length ? "…" : "")}`]";
    }

    /// <summary>A note out of its instrument's range (LYS1052), written an octave toward it: what was written and
    /// what to write instead.</summary>
    public static string RangeFixOf(AiDiagnostic d, string text)
    {
        if (d.Code != "LYS1052" || d.Offset < 0 || d.Offset > text.Length)
            return "";
        var m = RangeNoteRegex().Match(text[d.Offset..]);
        if (!m.Success)
            return "";
        string name = m.Groups[1].Value, marks = m.Groups[2].Value;
        string tail = NoteTailEndRegex().Split(m.Groups[3].Value)[0];
        bool up = BelowRangeRegex().IsMatch(d.Message);
        string moved = up ? (marks.Contains(',') ? marks[1..] : marks + "'") : (marks.Contains('\'') ? marks[1..] : marks + ",");
        return $" — you wrote `{name}{marks}{tail}`: write it an octave {(up ? "higher" : "lower")}, `{name}{moved}{tail}`";
    }

    [GeneratedRegex(@"^\s*part\s+([A-Za-z_][\w-]*)", RegexOptions.Multiline | RegexOptions.ECMAScript)]
    private static partial Regex PartLineRegex();

    [GeneratedRegex(@"^([a-g](?:isis|eses|is|es|s)?)([,']*)(\S*)")]
    private static partial Regex RangeNoteRegex();

    [GeneratedRegex(@"[\s<>|~(){}\[\]]")]
    private static partial Regex NoteTailEndRegex();

    [GeneratedRegex(@"\bbelow the range\b")]
    private static partial Regex BelowRangeRegex();

    /// <summary>The step after a new piece's name, said in the answer that names it (owner's trials 2026-11-08: told
    /// the whole way at the start, a model composed the whole piece in thought before its plan — ten minutes, and
    /// cut off; each answer now says the next step alone).</summary>
    private const string PlanNext = "Next: the plan alone — the composing guide's headings, the piece's shape in short lines, no section's "
        + "chords bar by bar nor its notes yet — then start the draft with lilysharp_draftScore: the header lines, the title, "
        + "tempo, meter, key and the parts. Think of no section's music in this step: each section is its own step after it. "
        + "Answer within five minutes, thinking included: a longer think is cut off by the connection and lost.";

    /// <summary>
    /// Whether a new piece's file name is free: no file on the disk, no score open in the host, saved or not, by
    /// that name — else the first free one beside it (<c>Name-2.lys</c>, …). Owner's request 2026-10-29: the chat
    /// listed the folder in a terminal to check, asking "Run in terminal?".
    /// </summary>
    private static string CheckName(AiCall call, JsonElement input)
    {
        if (Str(input, "file") is not { } asked || !Path.IsPathFullyQualified(asked))
            return "Nothing checked: give `file`, the new .lys file's absolute path.";
        string file = Path.GetFullPath(asked);
        var open = call.OpenScores.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Taken(string p) => File.Exists(p) || Directory.Exists(p) || open.Contains(p);
        string folder = Path.GetDirectoryName(file) ?? "";
        if (!Taken(file))
            return $"Free: {Path.GetFileName(file)} is not taken in {folder} — propose the new piece there. " + PlanNext;
        string ext = Path.GetExtension(file) is { Length: > 0 } e ? e : ".lys";
        string stem = NameNumberRegex().Replace(Path.GetFileNameWithoutExtension(file), "");
        for (int n = 2; n < 100; n++)
        {
            string free = Path.Combine(folder, $"{stem}-{n}{ext}");
            if (!Taken(free))
                return $"Taken: {Path.GetFileName(file)} is already a score in {folder}. Name the new piece {free} — "
                    + "it is free — or after another title. " + PlanNext;
        }
        return $"Taken: {Path.GetFileName(file)} and its numbered names are all in use in {folder}; name the piece after another title.";
    }

    [GeneratedRegex(@"-\d+$")]
    private static partial Regex NameNumberRegex();

    /// <summary>
    /// One call of the draft tool (owner's report 2026-11-08: a choir piece written in one reply ran past ten
    /// minutes, was cut off three times and lost each time — the piece is written into a draft a part at a time,
    /// unseen and unchecked, and proposed whole at the end): the draft as it stands after it, or why nothing changed.
    /// </summary>
    private static string DraftScore(AiCall call, JsonElement input)
    {
        if (Str(input, "file") is not { } file || !Path.IsPathFullyQualified(file))
            return "Nothing drafted: give `file`, the new .lys file's absolute path.";
        var edits = input.TryGetProperty("edits", out var e) && e.ValueKind == JsonValueKind.Array ? [.. e.EnumerateArray()] : new List<JsonElement>();
        string append = input.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
        bool restart = input.TryGetProperty("restart", out var r) && r.ValueKind == JsonValueKind.True;
        var (draft, error) = ApplyDraft(restart ? null : call.Session.Draft(file), edits, append);
        if (draft is null)
            return error!;
        call.Session.SetDraft(file, draft);
        // Edits alone to a whole draft are the mending of a proposal sent back: its next step is proposing it again.
        return DraftSummary(Path.GetFileName(file), draft, mended: edits.Count > 0 && append.Length == 0) + DraftNotices(draft);
    }

    /// <summary>
    /// What Lily# sees in a draft already, said with each part of it (Copilot's feedback 2026-12-02: a dotted half note
    /// counted as two and a half beats was found only when the whole piece was proposed, eight sections later): the
    /// mistakes a proposal is always sent back for — a bar that does not add up, a note out of its instrument's range, a
    /// syllable with no note — and what does not parse. Nothing a draft lacks yet (a score, a form) is said. Empty when
    /// there is nothing.
    /// </summary>
    public static string DraftNotices(string draft)
    {
        var parsed = SyntaxTree.Parse(draft).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Span.Start).ToHashSet();
        var seen = Check(draft).Where(d => (d.Severity == "error" && parsed.Contains(d.Offset))
            || (d.Severity == "warning" && (BarLengthCodes.Contains(d.Code ?? "") || d.Code is OutOfRangeCode or LostSyllableCode))).ToList();
        return seen.Count == 0 ? ""
            : $"\nLily# already sees this in the draft (the lines are the draft's) — mend it with `edits` now, before the next part:\n{DiagnosticLines(seen, draft)}";
    }

    /// <summary>A draft after one call: the edits first, each <c>old</c> found exactly once in the draft as it
    /// stands — else nothing changes and the reason goes back — then the text appended, on a line of its own.</summary>
    public static (string? Draft, string? Error) ApplyDraft(string? current, IReadOnlyList<JsonElement> edits, string append)
    {
        if (edits.Count == 0 && append.Length == 0)
            return (null, "Nothing changed: give `text` to add to the draft, or `edits` to change it.");
        string draft = current ?? "";
        for (int i = 0; i < edits.Count; i++)
        {
            string? old = edits[i].ValueKind == JsonValueKind.Object && edits[i].TryGetProperty("old", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
            string? neu = edits[i].ValueKind == JsonValueKind.Object && edits[i].TryGetProperty("new", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            bool all = edits[i].ValueKind == JsonValueKind.Object && edits[i].TryGetProperty("all", out var a) && a.ValueKind == JsonValueKind.True;
            if (string.IsNullOrEmpty(old) || neu is null)
                return (null, $"Nothing changed: edit {i + 1} needs `old` (text in the draft) and `new`.");
            int at = draft.IndexOf(old, StringComparison.Ordinal);
            if (at < 0)
                return (null, $"Nothing changed: edit {i + 1}'s `old` is not in the draft — copy it exactly as the draft has it.");
            // `all`: every place it stands, as proposeScore's edits take it (Copilot's feedback 2026-12-02: one slip made in
            // several sections was mended by giving each a longer `old`, found once).
            if (all)
            {
                draft = draft.Replace(old, neu, StringComparison.Ordinal);
                continue;
            }
            if (draft.IndexOf(old, at + 1, StringComparison.Ordinal) >= 0)
                return (null, $"Nothing changed: edit {i + 1}'s `old` is in the draft more than once — give `all: true` to change every one, or a longer one, found once.");
            draft = draft[..at] + neu + draft[(at + old.Length)..];
        }
        if (append.Length > 0)
        {
            draft = draft.Length == 0 || draft.EndsWith('\n') ? draft + append : $"{draft}\n{append}";
            if (!draft.EndsWith('\n'))
                draft += "\n";
        }
        return (draft, null);
    }

    /// <summary>
    /// What a draft holds so far, and its next step alone (owner's trials 2026-11-08: told the whole way at the
    /// start, a model composed the whole piece in thought before its plan and was cut off — each answer now says
    /// only what comes next): whole and mended after a proposal, propose it again; whole, propose it; no section
    /// yet, the first; else the next section of the plan, its section notes first.
    /// </summary>
    public static string DraftSummary(string name, string draft, bool mended = false)
    {
        int lines = draft.Split('\n').Count(l => l.Trim().Length > 0);
        var sections = DraftSectionRegex().Matches(draft).Select(m => m.Groups[1].Value).ToList();
        bool form = DraftFormRegex().IsMatch(draft);
        bool score = DraftScoreRegex().IsMatch(draft);
        string holds = $"Draft of {name}: {lines} lines"
            + (sections.Count > 0 ? $", sections {string.Join(", ", sections)}" : ", no section yet")
            + $"; form {(form ? "written" : "not yet")}, score {(score ? "written" : "not yet")}. "
            + "Not shown to the musician and not compiled. ";
        // The form names its sections: those not drafted yet are named.
        string formLine = DraftFormLineRegex().Match(draft) is { Success: true } f ? f.Groups[1].Value : "";
        var missing = SpacesRegex().Split(formLine).Select(s => s.TrimStart('~')).Where(s => IdentifierRegex().IsMatch(s))
            .Distinct().Where(s => !sections.Contains(s)).ToList();
        bool whole = form && score && missing.Count == 0 && sections.Count > 0;
        string next;
        if (mended && whole)
            next = "Next: propose it again with lilysharp_proposeScore, this file and `draft: true`.";
        else if (whole)
            next = "The piece looks whole. Next: propose it with lilysharp_proposeScore, giving this file and `draft: true` — no text.";
        else if (missing.Count > 0)
            next = $"Next: section {missing[0]} alone — its section notes in your reply (its chords bar by bar, its phrases' notes"
                + ", its words written out and counted in a song), then that section with lilysharp_draftScore. Think of no other section in this step.";
        else if (sections.Count == 0)
            next = "Next: the first section of your plan alone — its section notes in your reply (its chords bar by bar, its "
                + "phrases' notes, its words written out and counted in a song), then that section with lilysharp_draftScore. "
                + "Think of no other section in this step.";
        else
            next = "Next: the section your plan has after these, alone — its section notes in your reply, then that section with "
                + "lilysharp_draftScore; think of no other section in this step. When every section is in, add the form and the score.";
        // The limit said again where a section's thinking begins (owner's request 2026-11-08).
        string limit = next.Contains("section notes") ? " Answer within five minutes, thinking included: a longer think is cut off by the connection and lost." : "";
        return holds + next + limit + " Mend what is there with `edits`.";
    }

    [GeneratedRegex(@"^\s*section\s+([A-Za-z_][\w-]*)", RegexOptions.Multiline | RegexOptions.ECMAScript)]
    private static partial Regex DraftSectionRegex();

    [GeneratedRegex(@"^\s*form\b", RegexOptions.Multiline | RegexOptions.ECMAScript)]
    private static partial Regex DraftFormRegex();

    [GeneratedRegex(@"^\s*score\s*\{", RegexOptions.Multiline | RegexOptions.ECMAScript)]
    private static partial Regex DraftScoreRegex();

    [GeneratedRegex(@"^\s*form\s*\{([^}]*)\}", RegexOptions.Multiline | RegexOptions.ECMAScript)]
    private static partial Regex DraftFormLineRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();

    /// <summary>A <c>{ … }</c> block of a score: its header (the line's text before the brace), where it stands
    /// and the blocks inside it.</summary>
    private sealed class ScoreBlock(string header, int open)
    {
        public string Header { get; } = header;
        public int Open { get; } = open;
        public int Close { get; set; }
        public List<ScoreBlock> Inner { get; } = [];
    }

    /// <summary>The blocks of a score's text, comments and strings skipped: top level, and one level inside.</summary>
    private static List<ScoreBlock> ScoreBlocks(string text)
    {
        var top = new List<ScoreBlock>();
        var stack = new Stack<ScoreBlock>();
        // Where the statement a brace opens began: after the last `{`, `}` or line break before it.
        int from = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                int end = text.IndexOf('\n', i);
                i = end < 0 ? text.Length : end;
                from = i + 1;
            }
            else if (c == '"')
            {
                int end = text.IndexOf('"', i + 1);
                i = end < 0 ? text.Length : end;
            }
            else if (c == '\n')
                from = i + 1;
            else if (c == '{')
            {
                var block = new ScoreBlock(text[from..i].Trim(), i) { Close = text.Length };
                if (stack.Count == 0)
                    top.Add(block);
                else if (stack.Count == 1)
                    stack.Peek().Inner.Add(block);
                stack.Push(block);
                from = i + 1;
            }
            else if (c == '}')
            {
                if (stack.Count > 0)
                    stack.Pop().Close = i;
                from = i + 1;
            }
        }
        return top;
    }

    /// <summary>A name as a part, a section or a phrase is named.</summary>
    [GeneratedRegex(@"^[A-Za-z_][\w-]*$", RegexOptions.ECMAScript)]
    private static partial Regex IdentifierRegex();

    /// <summary>A block's header of a keyword and a name: the keyword, the name.</summary>
    [GeneratedRegex(@"^([a-z]\w*)\s+([A-Za-z_]\w*)$", RegexOptions.ECMAScript)]
    private static partial Regex NamedBlockHeaderRegex();

    /// <summary>The keywords of blocks that are not phrases.</summary>
    [GeneratedRegex("^(part|section|score|form|lyrics|chords|layout|paper|fonts|header|singer)$")]
    private static partial Regex BlockKeywordRegex();

    /// <summary>
    /// One part's share of a score, for a model to read without the rest (owner's report 2026-11-11: to change the
    /// guitar, the chat read a 12.8 KB score kept in a temp file thirteen times over): the lines before the first
    /// block (title, tempo, meter, key), the part's own block, its block in each section — the section's other lines
    /// left out, marked <c>…</c> — and the named blocks (phrases) it calls. Each block is headed <c>[lines a-b]</c>,
    /// where it stands in the file. Null when the score has no such part.
    /// </summary>
    public static string? ScorePartView(string text, string part)
    {
        string name = part.Trim();
        if (!IdentifierRegex().IsMatch(name))
            return null;
        string[] lines = text.Split('\n');
        var starts = new int[lines.Length];
        for (int i = 0, at = 0; i < lines.Length; at += lines[i].Length + 1, i++)
            starts[i] = at;
        int LineOf(int offset)
        {
            int lo = 0, hi = starts.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (starts[mid] <= offset) lo = mid; else hi = mid - 1;
            }
            return lo;
        }
        var partHeader = CompiledRegex.Get($@"^part\s+{name}\b", RegexOptions.ECMAScript);
        bool IsPart(ScoreBlock b) => partHeader.IsMatch(b.Header);
        bool IsMine(ScoreBlock b) => b.Header == name;
        var blocks = ScoreBlocks(text);
        var own = blocks.Where(b => IsPart(b) || b.Inner.Any(IsMine)).ToList();
        if (own.Count == 0)
            return null;
        // What the part's music calls: the named blocks whose name stands in it as a word.
        string music = string.Join(" ", own.Select(b => IsPart(b) ? text[b.Open..b.Close]
            : string.Join(" ", b.Inner.Where(IsMine).Select(i => text[i.Open..i.Close]))));
        bool Called(ScoreBlock b)
        {
            var m = NamedBlockHeaderRegex().Match(b.Header);
            return m.Success && !BlockKeywordRegex().IsMatch(m.Groups[1].Value)
                && CompiledRegex.Get($@"(^|[^\w']){m.Groups[2].Value}(?![\w'])", RegexOptions.ECMAScript).IsMatch(music);
        }
        var output = new List<string>();
        // Whole blocks that follow one another stand under one heading.
        (int A, int Z, int At)? run = null;
        void Whole(int a, int z)
        {
            string body = string.Join("\n", lines[a..(z + 1)]);
            if (run is { } r && r.Z + 1 == a)
            {
                run = r with { Z = z };
                output[r.At] = $"[lines {r.A + 1}-{z + 1}]";
                output.Add(body);
            }
            else
            {
                run = (a, z, output.Count);
                output.Add(a == z ? $"[line {a + 1}]" : $"[lines {a + 1}-{z + 1}]");
                output.Add(body);
            }
        }
        int first = blocks.Count > 0 ? LineOf(blocks[0].Open) : lines.Length;
        string head = string.Join("\n", lines[..first]).TrimEnd();
        if (head.Length > 0)
        {
            output.Add($"[lines 1-{first}]");
            output.Add(head);
        }
        foreach (var b in blocks)
        {
            int a = LineOf(b.Open), z = LineOf(b.Close);
            if (IsPart(b) || Called(b))
                Whole(a, z);
            else if (b.Inner.Any(IsMine))
            {
                run = null;
                output.Add($"[lines {a + 1}-{z + 1}]");
                output.Add(lines[a]);
                int at = a + 1;
                foreach (var inner in b.Inner.Where(IsMine))
                {
                    int ia = LineOf(inner.Open), iz = LineOf(inner.Close);
                    if (ia > at)
                        output.Add("  …");
                    output.Add(string.Join("\n", lines[Math.Max(ia, at)..(iz + 1)]));
                    at = iz + 1;
                }
                if (z > at)
                    output.Add("  …");
                if (z >= at)
                    output.Add(lines[z]);
            }
        }
        return string.Join("\n", output);
    }

    /// <summary>A text in parts of at most <paramref name="maxBytes"/> (UTF-8), cut at line ends — at an empty line
    /// where one stands in the part's second half — so that each is read whole in a tool's answer.</summary>
    public static IReadOnlyList<string> ScorePages(string text, int maxBytes)
    {
        static int Size(string s) => Encoding.UTF8.GetByteCount(s);
        if (Size(text) <= maxBytes)
            return [text];
        var pages = new List<string>();
        var page = new List<string>();
        int bytes = 0;
        foreach (string line in text.Split('\n'))
        {
            int n = Size(line) + 1;
            if (page.Count > 0 && bytes + n > maxBytes)
            {
                int cut = page.Count;
                for (int k = page.Count - 1; k > page.Count / 2.0; k--)
                {
                    if (page[k].Trim().Length == 0)
                    {
                        cut = k + 1;
                        break;
                    }
                }
                pages.Add(string.Join("\n", page.Take(cut)));
                page = [.. page.Skip(cut)];
                bytes = page.Sum(l => Size(l) + 1);
            }
            page.Add(line);
            bytes += n;
        }
        if (page.Count > 0)
            pages.Add(string.Join("\n", page));
        return pages;
    }
}
