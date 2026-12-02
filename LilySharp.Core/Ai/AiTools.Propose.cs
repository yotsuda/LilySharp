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

using System.Text.Json;
using System.Text.RegularExpressions;
using LilySharp.Core.Editing;
using LilySharp.Core.Midi;

namespace LilySharp.Core.Ai;

/// <summary>
/// Proposing a score, and writing music into one by place (docs/ai-tools-design.md §2, step 4): the gate
/// every proposal passes before the musician sees it, and what the model is told at each turn.
/// </summary>
public static partial class AiTools
{
    /// <summary>What a proposal is: the file, its whole new text — or its draft, or edits to the score as it
    /// stands, kept to one part — the note to the musician, and whether new warnings go back once (a write by place).</summary>
    private sealed record Proposal(string File, string? Text, string? Note, bool Draft = false,
        IReadOnlyList<ScoreEdit>? Edits = null, string? Part = null, bool SendBackWarnings = false);

    /// <summary>A change to a score, proposed as an edit: <see cref="Old"/>, as the reading tool shows it, becomes
    /// <see cref="New"/> — found once, or with <see cref="All"/> wherever it stands.</summary>
    public sealed record ScoreEdit(string? Old, string? New, bool All = false);

    /// <summary>Added to what proposing a draft says, where it asks for the piece again: mend the draft, not a whole new text.</summary>
    private const string FromDraftNote = "\n\nThis was proposed from your draft. Where this says to call lilysharp_proposeScore again with the "
        + "whole text, mend the draft instead with lilysharp_draftScore's `edits` — only what changes, not the piece again — "
        + "and call lilysharp_proposeScore with `draft: true`.";

    /// <summary>Added to what proposing by edits says, where it asks for the whole text again.</summary>
    private const string FromEditsNote = "\n\nThis was proposed as edits. Where this says to call lilysharp_proposeScore again with the whole "
        + "text, send `edits` again instead — all of them, corrected: they apply to the score as it stands, which the "
        + "refused proposal did not change.";

    /// <summary>Added to what a write by place says, where it asks for the whole text again.</summary>
    private const string FromWriteNote = "\n\nThis was written by place. Where this says to call lilysharp_proposeScore again with the whole "
        + "text, call lilysharp_writePart again instead — all of it, corrected: the one turned down changed nothing.";

    /// <summary>A bar short or over its meter (LYS2001, LYS2002), the parts' bars of different lengths (LYS2004), a first
    /// bar short with no <c>partial</c> (LYS2006), a section of more bars in one part than another (LYS2007 — owner's
    /// decision 2026-10-30: a chorus's guitar played 9 bars to the bass and drums' 8), a span's later voice running past
    /// its first (LYS2019 — the same day: a drum part's feet line ran 18 bars past the song): turned down as an error is.</summary>
    private static readonly HashSet<string> BarLengthCodes = ["LYS2001", "LYS2002", "LYS2004", "LYS2006", "LYS2007", "LYS2019"];

    /// <summary>A note its part's instrument cannot sound: turned down as a bar that does not add up is (owner's decision 2026-10-30).</summary>
    private const string OutOfRangeCode = "LYS1052";

    /// <summary>A syllable with no note to sing it on, left off the page: turned down every time too (owner's decision
    /// 2026-11-01: a chorus's last word, the よ of またあるくよ, was lost, the warning told once and the piece written).</summary>
    private const string LostSyllableCode = "LYS4001";

    /// <summary>Chords no hand can hold, or notes held against the harmony, this many or more: turned down, not told.</summary>
    private const int UnfingerableTurnedDown = 8, ClashesTurnedDown = 8;

    private const RegexOptions Js = RegexOptions.ECMAScript;

    /// <summary>
    /// The tool a model proposes a score with (owner's request 2026-10-29: the chat's thinking in view, and the
    /// decision on the score as Ask AI makes it): Lily# checks the proposal — one that does not compile, or that its
    /// players could not play, goes back with what is wrong, never shown — and lets the rest through, to be written in
    /// or put to the musician (<see cref="AiShow"/>).
    /// </summary>
    private static AiAnswer ProposeScore(AiCall call, JsonElement input)
    {
        if (Str(input, "file") is not { } file)
            return new("Nothing shown: give `file` (the .lys file's absolute path) and `text` (its whole new text), or `draft: true`.");
        string? text = input.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        bool draft = input.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True;
        var edits = input.TryGetProperty("edits", out var e) && e.ValueKind == JsonValueKind.Array
            ? [.. e.EnumerateArray().Select(x => x.ValueKind != JsonValueKind.Object ? new ScoreEdit(null, null)
                : new ScoreEdit(Text(x, "old"), Text(x, "new"), x.TryGetProperty("all", out var a) && a.ValueKind == JsonValueKind.True))]
            : new List<ScoreEdit>();
        var answer = Propose(call, new Proposal(file, text, Str(input, "note"), draft, edits, Str(input, "part")));
        if (answer.Show is not null)
            return answer;
        // From the draft, mended in the draft: not the whole piece written again in one reply. From edits, mended as edits.
        if (draft && !answer.Text.StartsWith("Nothing shown", StringComparison.Ordinal))
            return answer with { Text = answer.Text + FromDraftNote };
        if (!draft && text is null && edits.Count > 0 && answer.Text.StartsWith("Not shown", StringComparison.Ordinal))
            return answer with { Text = answer.Text + FromEditsNote };
        return answer;
    }

    /// <summary>
    /// Music written into a score by place (owner's proposal 2026-11-11; <see cref="PartWriter"/>): a part's section,
    /// some of its bars, its words, a new part — nothing of the old text copied. All of it is placed or every problem
    /// is said; the text then goes through the gate as a proposal's whole text does, and a warning it brings goes back
    /// once, unseen, before the musician is shown the change with it.
    /// </summary>
    private static AiAnswer WritePart(AiCall call, JsonElement input)
    {
        var writes = Items(input, "write").Select(w => new PartWriter.Write(Text(w, "part") ?? "", Text(w, "section") ?? "", Text(w, "music") ?? "",
            w.TryGetProperty("bars", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetRawText() : Text(w, "bars"), Text(w, "lyrics"))).ToList();
        var fresh = Items(input, "newParts").Select(p => new PartWriter.NewPart(Text(p, "part") ?? "", Text(p, "title"), Text(p, "short"),
            Text(p, "body"), Text(p, "after"), p.TryGetProperty("first", out var f) && f.ValueKind == JsonValueKind.True, Text(p, "singer"))).ToList();
        if (Str(input, "file") is not { } file || writes.Count + fresh.Count == 0)
            return new("Nothing shown: give `file` (the .lys file's absolute path) and `write` (a part's music in a section), or `newParts`.");
        if (call.Score is not { } score)
            return new($"Nothing shown: no score {file} is {(call.HasEditor ? "open in the editor or " : "")}on the disk to write into. "
                + "A new piece is given whole (lilysharp_proposeScore).");
        var placed = PartWriter.Apply(AbsoluteForAi(score.Text), writes, fresh);
        if (placed.Text is null)
        {
            var problems = placed.Problems.Count > 0 ? placed.Problems : ["the music could not be placed"];
            return new AiAnswer("Nothing shown, and nothing changed:\n" + string.Join("\n", problems.Select(p => $"- {p}"))
                + "\nMend these and call lilysharp_writePart again with all of it.")
            { Log = [$"AI write by place: turned down — {placed.Problems.Count} problem(s)."] };
        }
        var answer = Propose(call, new Proposal(file, placed.Text, Str(input, "note"), SendBackWarnings: true));
        var log = answer.Log.Prepend($"AI write by place: {string.Join(" / ", placed.Done)}").ToList();
        if (answer.Show is not { } show)
            return answer with { Text = answer.Text + FromWriteNote, Log = log };
        string where = "\nWhat was written, by place:\n" + string.Join("\n", placed.Done.Select(x => $"- {x}"));
        return answer with
        {
            Log = log,
            Show = show with { Written = show.Written + where, Accepted = show.Accepted + where, Rejected = show.Rejected + where, NotDecided = show.NotDecided + where },
        };
    }

    /// <summary>The proposal checked, and let through or sent back.</summary>
    private static AiAnswer Propose(AiCall call, Proposal given)
    {
        var log = new List<string>();
        AiAnswer Back(string text) => new(text) { Log = log };
        string file = given.File;
        string? proposed = given.Text;
        // The piece written into its draft, a part at a time (draftScore).
        if (given.Draft)
        {
            proposed = Path.IsPathFullyQualified(file) ? call.Session.Draft(file) : null;
            if (proposed is null)
                return Back($"Nothing shown: {Path.GetFileName(file)} has no draft. Write the piece into it with lilysharp_draftScore first, "
                    + "a part at a time, then propose it with `draft: true`.");
        }
        var edits = proposed is null && given.Edits is { Count: > 0 } es ? es : null;
        if (proposed is null && edits is null)
            return Back("Nothing shown: give `file` (the .lys file's absolute path) and `edits` (the changes to the score as it stands), "
                + "or `text` (its whole new text), or `draft: true`.");
        var score = call.Score;
        // Edits change the score as the reading tool shows it — in absolute octaves where it showed them — and the
        // text they make goes on as a whole text would.
        if (edits is not null)
        {
            if (score is null)
                return Back($"Nothing shown: no score {file} is {(call.HasEditor ? "open in the editor or " : "")}on the disk for `edits` to change. "
                    + "A new piece is given whole (`text`, or its draft).");
            var (applied, changed, error) = ApplyScoreEdits(AbsoluteForAi(score.Text), edits, given.Part);
            if (applied is null)
                return Back(error + " Read the score again with lilysharp_readScore if it may have changed.");
            log.Add($"AI proposal: {edits.Count} edit(s), {changed} place(s) changed.");
            proposed = applied;
        }
        string target = score?.File ?? file;
        string name = Path.GetFileName(target);
        string current = score?.Text ?? "";
        // A new piece goes to a new file, never over the musician's score (owner's request 2026-11-07: asked with a
        // score open, the chat proposed the new piece over it). The guide says so; this holds when a model does not listen.
        if (NewPieceOverScore(current, proposed!))
        {
            log.Add($"AI proposal: turned down — a new piece sent over another score ({file}).");
            return Back($"Not shown to the musician: this is a new piece, and {file} holds another score of theirs, which it "
                + "would replace. Propose it to a NEW file in the same folder instead: name it after the piece's title, check "
                + "the name with lilysharp_checkName, and call lilysharp_proposeScore again with that path and the same text.");
        }
        // The file's opening comments kept, where the proposal left them out (owner's request 2026-10-29).
        string text = WithLeadingComments(current, proposed!);
        // Errors go back unseen: the musician is shown only a score that compiles.
        var diags = Check(text);
        var errors = diags.Where(x => x.Severity == "error").ToList();
        if (errors.Count > 0)
        {
            log.Add($"AI proposal: turned down — {errors.Count} error(s).");
            return Back($"Not shown to the musician: it does not compile.\n{DiagnosticLines(errors, text)}\n"
                + "Fix these and call lilysharp_proposeScore again with the whole corrected text.");
        }
        // Written in the absolute octaves readScore showed: back to the file's relative octaves before the musician
        // sees it (owner's request 2026-10-29).
        if (AbsoluteLine.IsMatch(text) && !AbsoluteLine.IsMatch(current) && AbsoluteForAi(current) != current)
        {
            string? back, why;
            try
            {
                var r = OctaveModeConverter.FromAbsoluteForAi(text, current);
                (back, why) = (r.NewText, r.Error);
            }
            catch (Exception ex)
            {
                (back, why) = (null, ex.Message);
            }
            if (back is null)
            {
                log.Add($"AI proposal: could not be brought back to relative octaves — {why}");
                return Back("Not shown to the musician: written in absolute octaves, it could not be brought back to the file's "
                    + $"relative octaves ({why}). Mend that, or propose the whole text in the file's own relative octaves.");
            }
            log.Add("AI proposal: brought back to relative octaves.");
            text = back;
            diags = Check(text);
        }
        var warnings = diags.Where(x => x.Severity == "warning").ToList();
        // The warnings it adds, a machine's not counted: all of them, when it has more than the score had.
        var hadWarnings = current.Length > 0 ? Check(current).Where(x => x.Severity == "warning" && !IsMachineWarning(x)).ToList() : [];
        int before = hadWarnings.Count;
        var ownWarnings = warnings.Where(x => !IsMachineWarning(x)).ToList();
        var added = ownWarnings.Count > before ? ownWarnings : [];
        // Words alone — no note, chord, part or section changed — are written in without the panel and without the checks of
        // the music, which they do not touch (owner's decision 2026-12-02: English words added to a song were sent back for
        // notes out of range the score had always had, and twenty of its notes were moved for them; "what is not liked is
        // undone with Ctrl+Z"). A syllable left with no note still goes back: the words would be lost from the page.
        if (WordsOnly(current, text))
        {
            // In every score: words a second score sings (`score english { … sings english }`) are not the first score's.
            var lost = LostSyllables(text);
            if (lost.Count > LostSyllables(current).Count)
            {
                log.Add($"AI words: turned down — {lost.Count} syllable(s) with no note to sing.");
                return Back($"Not written: words would be lost — a syllable with no note to sing it on.\n{DiagnosticLines(lost, text)}\n"
                    + "In each bar named, give the words as many syllables as the bar has notes (lilysharp_readScore with `part` and "
                    + "`syllables: true` lists them), and call lilysharp_proposeScore again. Change no note to fit the words.");
            }
            var newWarnings = ownWarnings.Where(w => !hadWarnings.Any(h => h.Code == w.Code && h.Message == w.Message)).ToList();
            log.Add($"AI words: written in{(call.HasEditor ? " the editor" : " the file")} — no note changed.");
            return new AiAnswer("", new AiShow(AiShowKind.Write, target, text, current)
            {
                Note = given.Note,
                Written = (call.HasEditor
                    ? $"Written: only words changed, so the words are in the editor straight away, not saved — {name}; the musician "
                        + "undoes them with Ctrl+Z if they do not want them."
                    : $"Written: only words changed, so the words are in {name}, saved.")
                    + " Read it with lilysharp_readScore, not from your own copy."
                    + (newWarnings.Count > 0 ? $" Lily# warns of this in the words:\n{DiagnosticLines(newWarnings, text)}" : ""),
            }) { Log = log };
        }
        // A bar that does not add up goes back every time, as an error does (owner's report 2026-10-29: a revision's 7/8
        // bar was written in, the hands out of step from there on) — the score's own as well as the proposal's (owner's
        // decision 2026-10-30: a drum line asked to end with the song was cut by 2 of its 18 bars too many, and shown).
        var misfit = warnings.Where(x => BarLengthCodes.Contains(x.Code ?? "")).ToList();
        if (misfit.Count > 0)
        {
            log.Add($"AI proposal: turned down — {misfit.Count} bar(s) that do not add up.");
            return Back($"Not shown to the musician: its bars do not add up — the parts would not stay together.\n{DiagnosticLines(misfit, text)}\n"
                + "Count the beats of each bar named (the bars of each voice named), mend it, and call lilysharp_proposeScore again with the whole corrected text.");
        }
        // A note its instrument cannot sound goes back every time too (owner's decision 2026-10-30: a rock trio's last
        // guitar chord kept an E♭2 below the guitar's E2, "for its open sound", the warning told once and left).
        var unplayable = warnings.Where(x => x.Code == OutOfRangeCode).ToList();
        if (unplayable.Count > 0)
        {
            log.Add($"AI proposal: turned down — {unplayable.Count} note(s) out of their instrument's range.");
            return Back($"Not shown to the musician: its players cannot play it — a note out of its instrument's range.\n{DiagnosticLines(unplayable, text)}\n"
                + "Move each note named into the range (an octave up or down, or another note of its chord), or give the part an "
                + "instrument that has it, and call lilysharp_proposeScore again with the whole corrected text.");
        }
        // A syllable with no note goes back every time too (owner's decision 2026-11-01): the words would be lost from the page.
        var unsung = warnings.Where(x => x.Code == LostSyllableCode).ToList();
        if (unsung.Count > 0)
        {
            log.Add($"AI proposal: turned down — {unsung.Count} syllable(s) with no note to sing.");
            return Back($"Not shown to the musician: words would be lost — a syllable with no note to sing it on.\n{DiagnosticLines(unsung, text)}\n"
                + "In each bar named, give the words as many notes as they have syllables (or as many syllables as the notes), "
                + "and call lilysharp_proposeScore again with the whole corrected text.");
        }
        var piece = call.Session.Piece(target);
        lock (piece)
        {
            string? said = NewPiece(call, piece, target, current, ref text, diags, added, log, out var show);
            if (said is not null)
                return Back(said);
            if (show is not null)
                return new AiAnswer("", show) { Log = log };
        }
        // Written by place, a warning the score did not have goes back once, unseen: mended, or sent again as it is and
        // shown with it — no flag to set, so none to set from the start (the tool's own user's wish, 2026-11-11: a tool
        // that refuses every warning is mended by changing the music to please it).
        if (given.SendBackWarnings && added.Count > 0 && call.Session.FirstWarnedWrite(target, added.Select(x => FindingKey(x.Message))))
        {
            log.Add($"AI write by place: sent back once — {added.Count} new warning(s).");
            return Back("Not shown to the musician yet. The Lily# compiler warns of this in what you wrote, not in the score before it:\n"
                + $"{DiagnosticLines(added, text)}\n"
                + "Mend what is not meant. Sent again as it is, the change is shown to the musician with these warnings: "
                + "say then in `note` why they stand.");
        }
        string warned = added.Count > 0 ? $" It has these warnings, which the musician may want fixed:\n{DiagnosticLines(added, text)}" : "";
        string ranges = RangesSaid(PartRanges.Lines(text));
        // A host with no editor has no panel: the change is written into the file, as a model with no tool writes it.
        if (!call.HasEditor)
        {
            log.Add("AI proposal: written into the file.");
            return new AiAnswer("", new AiShow(AiShowKind.Write, target, text, current)
            {
                Note = given.Note,
                Written = $"Written: the change is in {name}, saved. Read it with lilysharp_readScore, which shows it to you in absolute "
                    + "octaves, not from your own copy." + warned + ranges,
            }) { Log = log };
        }
        return new AiAnswer("", new AiShow(AiShowKind.Propose, target, text, current)
        {
            Note = given.Note,
            Caption = $"Proposed in {call.Host} — {Path.GetFileName(file)}"
                + (added.Count > 0 ? $" — ⚠ {added.Count} new warning(s): {string.Join(" / ", added.Select(x => x.Message))}" : ""),
            Accepted = "Accepted: the musician accepted the proposal, and it is in the editor, not saved yet — "
                + $"{name} (call the file by that name). Read it with lilysharp_readScore, not from the disk." + warned + ranges,
            // Rejected, the panel closes, as Ask AI's Reject closes it (owner's request 2026-10-30): the chat says what was turned down.
            Rejected = "Rejected: the musician rejected the proposal, and its panel is closed; the file is unchanged. "
                + "Tell them in a line or two what the rejected proposal changed (and anything it left undone), then "
                + "ask what they want instead. Propose again with lilysharp_proposeScore when they say.",
            NotDecided = "Not decided: the musician went on in the chat before deciding, and the file is unchanged. "
                + "Read their message; propose again with lilysharp_proposeScore if it asks for changes.",
        }) { Log = log };
    }

    /// <summary>
    /// Whether a change to a score is words alone: the two texts are the same once their lyrics tracks, their scores, their
    /// <c>singer</c> lines, the <c>lyrics NAME</c> a part's block names, comments and spacing are set aside — so no note,
    /// chord, part, section or form changed. False for a new piece and for no change at all.
    /// </summary>
    public static bool WordsOnly(string before, string after)
    {
        if (IsEmptyScore(before) || before == after)
            return false;
        return MusicAlone(before) == MusicAlone(after);
    }

    /// <summary>The syllables left with no note to sing them on, in any of the text's scores (LYS4001 is said of the first
    /// score alone): one diagnostic for each place, as the validator words it.</summary>
    public static IReadOnlyList<AiDiagnostic> LostSyllables(string text)
    {
        var tree = Syntax.SyntaxTree.Parse(text);
        var specs = Svg.Collector.RenderSpecParser.FindAll(tree).Select(s => (Svg.Collector.RenderSpec?)s).DefaultIfEmpty(null);
        var lost = new Dictionary<int, AiDiagnostic>();
        foreach (var spec in specs)
        {
            foreach (var w in Semantics.SemanticValidation.TryCollect(tree, spec)?.LyricWarnings ?? [])
            {
                if (lost.ContainsKey(w.Span.Start))
                    continue;
                int start = Math.Clamp(w.Span.Start, 0, text.Length);
                int lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
                int line = text.AsSpan(0, lineStart).Count('\n');
                lost[w.Span.Start] = new AiDiagnostic(start, w.Span.Length, line, start - lineStart, "warning",
                    $"lyric syllable '{w.FirstSyllable}' (bar {w.FirstBar} of its lyrics line) has no note to align with", LostSyllableCode);
            }
        }
        return [.. lost.Values.OrderBy(d => d.Offset)];
    }

    /// <summary>A score's text with all that words may change taken out (<see cref="WordsOnly"/>), its spacing collapsed.</summary>
    private static string MusicAlone(string text)
    {
        // Each piece of the text set aside, and what stands in its place.
        var cut = new List<(int From, int To, string With)>();
        int HeaderStart(ScoreBlock b)
        {
            int at = b.Header.Length == 0 ? -1 : text.LastIndexOf(b.Header, b.Open, StringComparison.Ordinal);
            return at < 0 ? b.Open : at;
        }
        foreach (var b in ScoreBlocks(text))
        {
            int close = Math.Min(b.Close + 1, text.Length);
            if (Regex.IsMatch(b.Header, @"^(lyrics|score)\b", Js))
                cut.Add((HeaderStart(b), close, ""));
            // The tracks a part's block names: `lyrics words`, `lyrics en language english`.
            else if (Regex.IsMatch(b.Header, @"^part\b", Js))
                cut.Add((b.Open, close, Regex.Replace(text[b.Open..close], @"\blyrics\s+[A-Za-z_][\w-]*(\s+language\s+[A-Za-z_]\w*)?", "")));
            else
                foreach (var i in b.Inner.Where(i => Regex.IsMatch(i.Header, @"^lyrics\b", Js)))
                    cut.Add((HeaderStart(i), Math.Min(i.Close + 1, text.Length), ""));
        }
        var kept = new System.Text.StringBuilder();
        int from = 0;
        foreach (var (a, z, with) in cut.OrderBy(c => c.From))
        {
            if (a < from)
                continue;
            kept.Append(text, from, a - from).Append(with);
            from = z;
        }
        kept.Append(text, from, text.Length - from);
        string rest = Regex.Replace(kept.ToString(), @"//[^\n]*", "");
        rest = Regex.Replace(rest, @"^[ \t]*singer\b[^\n]*", "", RegexOptions.Multiline);
        return Regex.Replace(rest, @"\s+", " ").Trim();
    }

    /// <summary>
    /// A new piece — the file empty, or the piece written there while its composing goes on — checked as music and
    /// written in. Said back (the answer) when the checks send it back; else <paramref name="show"/> is its writing in;
    /// both null for a proposal that is no new piece.
    /// </summary>
    private static string? NewPiece(AiCall call, AiPiece piece, string file, string current, ref string text, IReadOnlyList<AiDiagnostic> diags,
        List<AiDiagnostic> added, List<string> log, out AiShow? show)
    {
        show = null;
        bool empty = IsEmptyScore(current);
        IReadOnlyList<string>? ranges = null;
        // A new piece is checked as music once, as Compose with AI checks it (owner's request 2026-10-29: a chat's
        // quartet had one rhythm in 20 of its first violin's 24 bars): the findings go back unseen, its compiler
        // warnings with them, and the next proposal is shown whatever it does with them — the AI may keep what it meant.
        if (empty && !piece.MusicChecked)
        {
            var report = MusicReport(text);
            // …its header said in the request's language (owner's request 2026-10-29), its key held to the one drawn
            // for it, the draw said to the AI alone (owner's decision 2026-10-30).
            var music = report.Findings.Select(f => f.Message)
                .Concat(new[] { HeaderLanguageNote(text), DrawnKeyNote(text, call.Session.TakeDrawnTonic()) }.OfType<string>()).ToList();
            ranges = report.Ranges;
            piece.MusicChecked = true;
            piece.FirstFindings = [.. report.Findings.Select(f => FindingKey(f.Message))];
            piece.FirstWarnings = [.. added.Select(w => FindingKey(w.Message))];
            if (music.Count > 0 || added.Count > 0)
            {
                log.Add($"AI proposal: sent back once — {added.Count} warning(s); as music: {(music.Count > 0 ? string.Join(" / ", music) : "nothing")}");
                // The check counts notes and does not know the music meant (owner's decision 2026-10-29: a hymn's even
                // quarters, sent back, came again stumbling): said before what it found.
                return "Not shown to the musician yet. "
                    + (added.Count > 0 ? $"The Lily# compiler warns:\n{DiagnosticLines(added, text)}\nFix what is not meant. " : "")
                    + (music.Count > 0
                        ? "Lily#'s check of a new piece found this. It counts notes and does not know "
                          + "the kind of music you mean: take what helps the piece, and leave what does not fit it —\n"
                          + string.Join("\n", music.Select(m => $"- {m}")) + "\n"
                        : "")
                    + "Revise the piece with these in mind and call lilysharp_proposeScore again with the whole text. "
                    + "Where something is as you meant it, keep it, and say why in the proposal's note: the next proposal "
                    + "is checked again only for what it brings in, and what the check still finds in it is told to the musician."
                    + RangesSaid(ranges);
            }
        }
        // A new piece goes straight into the file, not to the panel (owner's request 2026-10-29). So does the piece
        // proposed again while the composing goes on — the chat revising its own piece, unasked, before the musician
        // has said a word (owner's request 2026-11-01: only the final piece is to open). A change asked for is a proposal.
        bool goesOn = call.Score is not null && !empty && piece.Written is { } written
            && SameText(written, current) && (call.SpokenAt is not { } spoken || spoken <= piece.WrittenAt);
        if (!empty && !goesOn)
            return null;
        List<string> kept = [];
        if (ranges is null)
        {
            // The revision is written as it is, and what the check still finds in it said to the musician (owner's
            // decision 2026-10-30: sent back, a rock piece of 44 seconds came again at 42, the length unmentioned).
            var report = MusicReport(text);
            ranges = report.Ranges;
            kept = [.. report.Findings.Select(f => f.Message)];
            // Chords no hand can hold, this many, are a piece its player cannot play: turned down every time (owner's
            // decision 2026-11-01: a solo guitar's 14 written in as "hard to hold").
            var unheld = diags.Where(x => x.Severity == "warning" && x.Code == "LYS1055" && x.Message.Contains("cannot be fingered", StringComparison.Ordinal)).ToList();
            if (unheld.Count >= UnfingerableTurnedDown)
            {
                log.Add($"AI proposal: turned down — {unheld.Count} chords no hand can hold.");
                return $"Not shown to the musician: its player cannot play it — {unheld.Count} chords no hand can hold, each counted with the notes of the other voices sounding with it.\n{DiagnosticLines(unheld, text)}\n"
                    + "One hand plays the tune, the chord and the bass together: strike four notes at once at most, the chord on three neighbouring strings, "
                    + "two of them where the tune strikes with it, the hand within a few frets from chord to chord; and call lilysharp_proposeScore again with the whole text."
                    + RangesSaid(ranges);
            }
            // A tune held against its chords this often is wrong notes, not colour (owner's decision 2026-11-01: 12 held
            // clashes in a dawn ballad were written in "as colour").
            if (report.Findings.FirstOrDefault(f => f.Id == "harmony.clash" && f.Melody) is { Count: >= ClashesTurnedDown } clashing)
            {
                log.Add($"AI proposal: turned down — {clashing.Count} notes held against the harmony.");
                return $"Not shown to the musician: its tune stands against its chords — {clashing.Count} notes held on the beat a semitone "
                    + $"from the harmony, which is not colour but wrong notes.\n- {clashing.Message}\n"
                    + "At each, take the chord's own tone or change the chord under it, and call lilysharp_proposeScore again with the whole text."
                    + RangesSaid(ranges);
            }
            // Singers on one line for a fifth or more of what they sing, short of a piece sung in unison, are fewer parts
            // than the page says (owner's decision 2026-11-01: told of 30 in 131, a chorus kept them "for ease of singing").
            var oneLine = report.Findings.Where(f => f.Id == "singers.octaves" && f.Of > 0 && f.Count >= 0.2 * f.Of && f.Count < 0.8 * f.Of).ToList();
            if (oneLine.Count > 0)
            {
                log.Add($"AI proposal: turned down — {oneLine.Count} pair(s) of singers on one line.");
                return "Not shown to the musician: its parts are not parts — singers doubling each other for a fifth or more of what they sing.\n"
                    + string.Join("\n", oneLine.Select(f => $"- {f.Message}")) + "\n"
                    + "Give each part a line of its own — a third or a sixth apart, one holding while the other moves — and call lilysharp_proposeScore again with the whole text."
                    + RangesSaid(ranges);
            }
            // A melody that is still no tune goes back once more, and only that once: the AI may mean it (owner's
            // decision 2026-11-02: 雨の窓辺 kept both points "for the rain", its rhythm unchanged in every bar).
            var noTune = report.Findings.Where(f => f.Id == "melody.no-tune").Select(f => f.Message).ToList();
            if (noTune.Count > 0 && !piece.NoTuneRechecked)
            {
                piece.NoTuneRechecked = true;
                log.Add($"AI proposal: revision sent back — still no tune: {string.Join(" / ", noTune)}");
                return "Not shown to the musician yet. The revision still has no tune:\n"
                    + string.Join("\n", noTune.Select(m => $"- {m}")) + "\n"
                    + "Write the tune: change the notes and the rhythm of the melody itself, and keep the chords and the form. If broken chords in one value are what the piece is, "
                    + "send it as it is and say why in the proposal's note. Call lilysharp_proposeScore again with the whole text."
                    + RangesSaid(ranges);
            }
            // A compiler warning the revision brought goes back once too (owner's decision 2026-11-02: a hymn's alto and
            // tenor were written with a @cresc leading to @p, LYS4035, the warning only told).
            var newWarnings = added.Where(w => !piece.FirstWarnings.Contains(FindingKey(w.Message))).ToList();
            if (newWarnings.Count > 0 && !piece.WarningRechecked)
            {
                piece.WarningRechecked = true;
                piece.FirstWarnings = [.. piece.FirstWarnings, .. added.Select(w => FindingKey(w.Message))];
                log.Add($"AI proposal: revision sent back — {newWarnings.Count} warning(s) it brought.");
                return "Not shown to the musician yet. The Lily# compiler warns of this in the revision, not in the piece before it:\n"
                    + $"{DiagnosticLines(newWarnings, text)}\n"
                    + "Mend each and leave the rest as it is, and call lilysharp_proposeScore again with the whole text; if one is as you meant it, say why in the proposal's note."
                    + RangesSaid(ranges);
            }
            // What the revision brought in goes back once more (owner's decision 2026-10-30: a revision's bass slipped two
            // octaves, `cis''`, and was written in, the AI never told of it); the proposal after that is written.
            var first = piece.FirstFindings;
            var brought = kept.Where(m => !first.Contains(FindingKey(m))).ToList();
            if (brought.Count > 0 && !piece.Rechecked)
            {
                piece.Rechecked = true;
                piece.FirstFindings = [.. first, .. kept.Select(FindingKey)];
                log.Add($"AI proposal: revision sent back — as music: {string.Join(" / ", brought)}");
                return "Not shown to the musician yet. Lily#'s check finds this in the revision, not in the piece before "
                    + "it — it counts notes and does not know the kind of music you mean: take what helps the piece, and "
                    + $"leave what does not fit it —\n{string.Join("\n", brought.Select(m => $"- {m}"))}\n"
                    + "Revise the piece with these in mind and call lilysharp_proposeScore again with the whole text. "
                    + "The proposal after this one is written, unless it makes a mistake the piece did not have, and what the check still finds in it is told to the musician."
                    + RangesSaid(ranges);
            }
            // A mistake the last revision made goes back too, once (owner's decision 2026-11-02: a carol's theme was told
            // "70% eighths", and came back across its 12/8 beats in 17 of 35 bars, too late to be sent back).
            var mistakes = report.Mistakes.Where(m => !first.Contains(FindingKey(m))).ToList();
            if (mistakes.Count > 0 && !piece.MistakeRechecked)
            {
                piece.MistakeRechecked = true;
                log.Add($"AI proposal: revision sent back for a mistake it made: {string.Join(" / ", mistakes)}");
                return "Not shown to the musician yet. Your last revision made this mistake, which the piece before it did not have "
                    + $"— almost surely not what you meant:\n{string.Join("\n", mistakes.Select(m => $"- {m}"))}\n"
                    + "Mend it and leave the rest as it is, and call lilysharp_proposeScore again with the whole text; if it is as you meant it, "
                    + "send the piece as it is and say why in the proposal's note. The proposal after this one is written as it is, and what the check still finds in it is told to the musician."
                    + RangesSaid(ranges);
            }
        }
        // Its header names the model that composed it (owner's request 2026-10-30).
        if (call.Model is { Length: > 0 } model)
            text = WithModelNamed(text, model, call.Host);
        string musicians = AsMusicianWrites(text, log);
        // Said as it is written (owner's report 2026-10-30: a piece left in absolute octaves was told to the chat as
        // relative) — and each part as its player reads it, where `pitch concert` was taken out (grammar evaluation 5's
        // D1, 2026-11-23: the chat's next `edits` copied their `old` from its own concert-pitch draft).
        string octaves = (AbsoluteLine.IsMatch(musicians)
                ? "It is written in absolute octaves, as you proposed it (Lily# could not bring it into relative octaves); "
                : "It is written in relative octaves, as a musician writes it; ")
            + (ConcertLine.IsMatch(text) && !ConcertLine.IsMatch(musicians)
                ? "`pitch concert` is taken out: each transposing part is now written as its player reads it (a bass an octave "
                  + "up, a B-flat clarinet a tone up, in its player's key) — so your draft is no longer the text: copy every `old` "
                  + "of an `edits` change from what lilysharp_readScore shows, never from your draft; "
                : "");
        piece.Written = musicians;
        piece.WrittenAt = DateTimeOffset.Now;
        log.Add(goesOn ? "AI proposal: the composing goes on — the new piece written into the file again, no panel." : "AI proposal: a new piece — written into the file.");
        // What the check still finds, said by Lily# itself: the chat is asked to tell the musician and may not (owner's
        // request 2026-11-01: ひかりの道's last message left both points out).
        var stillFound = kept.Concat(added.Select(w => w.Message)).ToList();
        foreach (string point in stillFound)
            log.Add($"  still found: {point}");
        string name = Path.GetFileName(file);
        show = new AiShow(AiShowKind.Write, file, musicians, current)
        {
            GoesOn = goesOn,
            StillFound = stillFound,
            // The piece is done: what is to change, the musician says — not proposed again unasked (owner's report
            // 2026-10-29). The file by its own name (the same day: the chat called Meifu-no-Ou-to-no-Kessen.lys "冥府の王との決戦.lys").
            Written = $"Written{(goesOn ? " again, in place of the piece written before" : "")}: the new piece is "
                + $"{name} — call the file by that name, not by the piece's title. "
                + (call.HasEditor ? "It is open in the editor, not saved: the musician saves it when they want to keep it. " : "It is saved in the file. ")
                + octaves
                + $"read it with lilysharp_readScore{(call.HasEditor ? " (not from the disk)" : "")}, which shows it to you in absolute octaves. The piece is done: "
                + "do not propose it again unless the musician asks for a change in the chat."
                + (added.Count > 0 ? $" It keeps these warnings, as you proposed it:\n{DiagnosticLines(added, text)}" : "")
                + (kept.Count > 0
                    ? "\nLily#'s check of the new piece still finds this in it, as written — tell the musician each point, in "
                      + "a line in your own words, and why you left it (or that you can change it if they wish):\n"
                      + string.Join("\n", kept.Select(m => $"- {m}"))
                    : "")
                + RangesSaid(ranges),
        };
        return null;
    }

    /// <summary>The music check's findings — without its length's when the request asks for a short piece (grammar
    /// evaluation 5's D5, 2026-11-23: asked for "a short J-POP song", the chat was told its 40 bars wanted a minute
    /// and a half; the check cannot read the request, the header's <c>// Asked:</c> line holds it) — the mistakes
    /// among them, and each part's range as one line.</summary>
    public static (IReadOnlyList<CompositionFinding> Findings, IReadOnlyList<string> Mistakes, IReadOnlyList<string> Ranges) MusicReport(string text)
    {
        var findings = CompositionChecks.Findings(text);
        var mistakes = findings.Where(f => ReviewNotes.All[f.Id].Kind == ReviewKind.Mistake).Select(f => f.Message).ToList();
        bool short_ = Regex.IsMatch(PieceRequest(text) ?? "", @"\b(short|brief|miniature)\b|短い|短め|小品|ショート|小さな曲", Js | RegexOptions.IgnoreCase);
        return ([.. findings.Where(f => !(short_ && f.Id == "form.length"))], mistakes, PartRanges.Lines(text));
    }

    /// <summary>The ranges as a chat is told them: a fact to check against what was meant, not a finding (owner's request
    /// 2026-10-29: a beginner's piece meant for C4–G4 reached B4 by an octave slip).</summary>
    private static string RangesSaid(IReadOnlyList<string> ranges) => ranges.Count == 0 ? ""
        : $"\nThe parts' ranges, as written (check them against what you meant — an octave mark slips easily): {string.Join("; ", ranges)}.";

    /// <summary>A finding as it is remembered, its counts left out: the same finding with other numbers is the same.</summary>
    private static string FindingKey(string finding) => Regex.Replace(finding, @"\d+", "#");

    /// <summary>Two texts the same but for their line ends (an editor writes its own).</summary>
    private static bool SameText(string a, string b) => a.Replace("\r\n", "\n") == b.Replace("\r\n", "\n");

    /// <summary>A top-level <c>octave absolute</c> line; a top-level <c>pitch concert</c> line.</summary>
    private static readonly Regex AbsoluteLine = new(@"^[ \t]*octave[ \t]+absolute\b", RegexOptions.Multiline | Js);
    private static readonly Regex ConcertLine = new(@"^[ \t]*pitch[ \t]+concert\b", RegexOptions.Multiline | Js);

    /// <summary>
    /// A new piece as a musician writes it: relative octaves, the parts' own octave lines and <c>pitch concert</c>
    /// taken out (owner's report 2026-10-29: a piece composed in the chat opened in absolute octaves); as far as that
    /// can be done exactly, else as it is.
    /// </summary>
    private static string AsMusicianWrites(string text, List<string> log)
    {
        try
        {
            string? Relative(string t, out string? error)
            {
                var r = OctaveModeConverter.Convert(t, OctaveMode.Relative);
                error = r.Error;
                return r.NewText;
            }
            string? error;
            var plain = OctaveModeConverter.WithoutPartOctaves(text);
            if (plain.NewText is { } p)
            {
                var written = OctaveModeConverter.WithoutConcertPitch(p);
                if (written.NewText is null)
                    log.Add($"AI transform: {written.Error}");
                if (Relative(written.NewText ?? p, out error) is { } done)
                    return done;
            }
            else
                error = plain.Error;
            log.Add($"AI transform: the parts' octave lines stay — {error}");
            if (Relative(text, out error) is { } relative)
                return relative;
            log.Add($"AI transform: the piece stays in absolute octaves — {error}");
        }
        catch (Exception ex)
        {
            log.Add($"AI transform: the piece stays in absolute octaves — {ex.Message}");
        }
        return text;
    }

    /// <summary>
    /// The proposed text with the comment lines that open the file as it stands, where the proposal left them out
    /// (owner's request 2026-10-29: a piece proposed in Copilot's chat dropped "// Composed in Copilot's chat" and
    /// "// Asked: …"). Comments the proposal keeps, anywhere, are not added again.
    /// </summary>
    public static string WithLeadingComments(string current, string proposed)
    {
        var head = new List<string>();
        foreach (string line in Regex.Split(current, @"\r?\n"))
        {
            if (Regex.IsMatch(line, @"^\s*//", Js)) { head.Add(line); continue; }
            if (line.Trim().Length == 0 && head.Count > 0) continue;
            break;
        }
        var missing = head.Where(l => !proposed.Contains(l.Trim(), StringComparison.Ordinal)).ToList();
        if (missing.Count == 0)
            return proposed;
        string eol = proposed.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";   // the proposal's own line ends
        return string.Join(eol, missing) + eol + eol + Regex.Replace(proposed, @"^\s*\r?\n", "", Js);
    }

    /// <summary>
    /// The request a piece composed by a model says it was written for — its header's <c>// Asked: …</c> line, among
    /// the comments it opens with, after <c>// Composed in …</c> — or null for a text that does not open with that header.
    /// </summary>
    public static string? PieceRequest(string text)
    {
        var head = new List<string>();
        foreach (string line in Regex.Split(text, @"\r?\n"))
        {
            if (Regex.IsMatch(line, @"^\s*//", Js)) { head.Add(line.Trim()); continue; }
            if (line.Trim().Length == 0 && head.Count == 0) continue;
            break;
        }
        if (!head.Any(l => l.StartsWith("// Composed in ", StringComparison.Ordinal)))
            return null;
        return head.FirstOrDefault(l => l.StartsWith("// Asked:", StringComparison.Ordinal)) is { } asked ? asked["// Asked:".Length..].Trim() : null;
    }

    /// <summary>
    /// True when a proposal is a NEW piece composed by a model — its header names a request — sent to a file that holds
    /// another score (owner's request 2026-11-07). A file that is empty takes it, and so does the piece's own file: a
    /// revision keeps the request it was composed for.
    /// </summary>
    public static bool NewPieceOverScore(string current, string proposed)
    {
        string? asked = PieceRequest(proposed);
        if (asked is null || IsEmptyScore(current))
            return false;
        return PieceRequest(current) != asked;
    }

    /// <summary>The text with the model named in its "// Composed in HOST" line.</summary>
    public static string WithModelNamed(string text, string model, string host) =>
        Regex.Replace(text, $@"^(\s*// Composed in {Regex.Escape(host)})(?: \([^)\r\n]*\))?,", m => $"{m.Groups[1].Value} ({model}),", RegexOptions.Multiline);

    /// <summary>
    /// What to say when a new piece's "// The AI:" line is not in the language of its "// Asked:" line — told by their
    /// scripts, Latin or not (owner's report 2026-10-29: asked in Japanese, the chat described its piece in English).
    /// Null when they agree, or a line is missing.
    /// </summary>
    public static string? HeaderLanguageNote(string text)
    {
        string? asked = Regex.Match(text, @"^// Asked: (.*)$", RegexOptions.Multiline) is { Success: true } a ? a.Groups[1].Value.TrimEnd('\r') : null;
        string? said = Regex.Match(text, @"^// The AI: (.*)$", RegexOptions.Multiline) is { Success: true } s ? s.Groups[1].Value.TrimEnd('\r') : null;
        if (string.IsNullOrWhiteSpace(asked) || string.IsNullOrWhiteSpace(said))
            return null;
        return OtherScript(asked) == OtherScript(said) ? null
            : "The header's \"// The AI:\" line is not in the language of the request on its \"// Asked:\" line: write it in "
              + "the request's language.";
    }

    /// <summary>Whether a text has a letter of a script other than Latin (the prolonged sound mark, common to Japanese's
    /// two kana, counted with them).</summary>
    private static bool OtherScript(string s) => s.Any(c => (char.IsLetter(c) && !IsLatin(c)) || c is 'ー' or 'ｰ');

    private static bool IsLatin(char c) => c < 'ɐ' || c is >= 'Ḁ' and <= 'ỿ' or >= 'Ⱡ' and <= 'Ɀ'
        or >= '꜠' and <= 'ꟿ' or >= 'Ａ' and <= 'Ｚ' or >= 'ａ' and <= 'ｚ';

    /// <summary>A drawn tonic's minor as it is written: D♭ minor and A♭ minor have a double flat in the signature, so
    /// their minors are C♯ and G♯ (owner's review 2026-10-30: drawn D♭, a rock trio was written in D♭ minor, its every A a B𝄫).</summary>
    private static string MinorOf(string tonic) => tonic switch { "D♭" => "C♯", "A♭" => "G♯", _ => tonic };

    /// <summary>
    /// Said with a new piece's first check when its key is not on the tonic drawn for it, and the request names no key
    /// (owner's decision 2026-10-30: the drawn key was left for G or F in every gentle piano piece). Said to the AI
    /// alone: the musician never saw the draw. Enharmonic keys (G♭ for F♯) are the same key.
    /// </summary>
    public static string? DrawnKeyNote(string text, string? tonic)
    {
        var key = Regex.Match(text, @"^[ \t]*key[ \t]+([a-g](?:is|es|s)*)[ \t]+\w+", RegexOptions.Multiline | Js);
        if (string.IsNullOrEmpty(tonic) || !key.Success)
            return null;
        static int Step(char c) => c switch { 'c' => 0, 'd' => 2, 'e' => 4, 'f' => 5, 'g' => 7, 'a' => 9, _ => 11 };
        string name = key.Groups[1].Value;
        int written = Step(name[0]) + Regex.Matches(name, "is").Count - Regex.Matches(name[1..].Replace("is", ""), "e?s").Count;
        int drawn = Step(char.ToLowerInvariant(tonic[0])) + (tonic.Contains('♯') ? 1 : 0) - (tonic.Contains('♭') ? 1 : 0);
        if ((written - drawn) % 12 == 0)
            return null;
        string asked = Regex.Match(text, @"^// Asked:(.*)$", RegexOptions.Multiline) is { Success: true } a ? a.Groups[1].Value : "";
        if (Regex.IsMatch(asked, @"\b[A-G][#♯b♭]?[- ]?(major|minor|dur|moll)\b|[ハニホヘトイロ][嬰変]?[長短]調|[A-G][#♯b♭]?(メジャー|マイナー)|\bkey\b|調で", Js | RegexOptions.IgnoreCase))
            return null;
        return $"The key: write the piece on {tonic} ({tonic} major or {MinorOf(tonic)} minor, as the music asks), the starting point drawn for "
            + "it — the request names no key.";
    }

    /// <summary>
    /// A score after a model's edits (owner's report 2026-11-11: thirty chords of a guitar part were changed by writing
    /// all 435 lines of the file again). Each <c>old</c> is text of the score as the reading tool showed it; it must be
    /// there exactly once, or any number of times with <c>all</c>. The edits apply in order, each to what the one before
    /// left. Nothing changes unless all apply: the reason goes back instead. With <paramref name="part"/>, only that
    /// part's text is changed — what the reading tool shows of it (owner's report 2026-11-11).
    /// </summary>
    public static (string? Text, int Changed, string? Error) ApplyScoreEdits(string text, IReadOnlyList<ScoreEdit> edits, string? part = null)
    {
        string eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string SameEol(string s) => Regex.Replace(s, @"\r?\n", eol);
        string start = text;
        int changed = 0;
        string? scoped = string.IsNullOrWhiteSpace(part) ? null : part.Trim();
        if (scoped is not null && ScorePartSpans(text, scoped) is null)
            return (null, 0, $"Nothing shown: the score has no part `{scoped}` for the edits to keep to.");
        for (int i = 0; i < edits.Count; i++)
        {
            var edit = edits[i];
            if (string.IsNullOrEmpty(edit.Old) || edit.New is null)
                return (null, 0, $"Nothing shown: edit {i + 1} needs `old` (text of the score as lilysharp_readScore shows it) and `new`.");
            string old = SameEol(edit.Old), neu = SameEol(edit.New);
            // The part's text as the edits before left it: a place counts when it lies wholly in it.
            var spans = scoped is null ? null : ScorePartSpans(text, scoped) ?? [];
            var places = new List<int>();
            for (int at = text.IndexOf(old, StringComparison.Ordinal); at >= 0; at = text.IndexOf(old, at + old.Length, StringComparison.Ordinal))
                if (spans is null || spans.Any(s => s.Start <= at && at + old.Length <= s.End))
                    places.Add(at);
            string within = scoped is null ? "the score" : $"part `{scoped}`";
            if (places.Count == 0)
                return (null, 0, $"Nothing shown: edit {i + 1}'s `old` is not in {within} — copy it exactly as lilysharp_readScore shows "
                    + (scoped is null ? "it " : "that part ") + "(the notes in the octaves shown there), a whole chord or a whole line at a time.");
            if (places.Count > 1 && !edit.All)
                return (null, 0, $"Nothing shown: edit {i + 1}'s `old` is in {within} {places.Count} times — give `all: true` to change every one, "
                    + "or more of its line, found once.");
            for (int k = places.Count - 1; k >= 0; k--)
                text = text[..places[k]] + neu + text[(places[k] + old.Length)..];
            changed += places.Count;
        }
        return text == start ? (null, 0, "Nothing shown: the edits leave the score as it is.") : (text, changed, null);
    }

    /// <summary>Where a part's text stands in a score, as offsets: its own block, its block in each section and the
    /// named blocks (phrases) it calls — what <see cref="ScorePartView"/> shows of it. Null when the score has no such part.</summary>
    public static IReadOnlyList<(int Start, int End)>? ScorePartSpans(string text, string part)
    {
        string name = part.Trim();
        if (!Regex.IsMatch(name, @"^[A-Za-z_][\w-]*$", Js))
            return null;
        var partHeader = new Regex($@"^part\s+{name}\b", Js);
        bool IsPart(ScoreBlock b) => partHeader.IsMatch(b.Header);
        bool IsMine(ScoreBlock b) => b.Header == name;
        var blocks = ScoreBlocks(text);
        var own = blocks.Where(b => IsPart(b) || b.Inner.Any(IsMine)).ToList();
        if (own.Count == 0)
            return null;
        string music = string.Join(" ", own.Select(b => IsPart(b) ? text[b.Open..b.Close]
            : string.Join(" ", b.Inner.Where(IsMine).Select(i => text[i.Open..i.Close]))));
        // A block with its header: from after the brace or line break before it.
        int From(int open) => 1 + Math.Max(text.LastIndexOf('\n', open - 1), Math.Max(text.LastIndexOf('{', open - 1), text.LastIndexOf('}', open - 1)));
        var spans = new List<(int, int)>();
        foreach (var b in blocks)
        {
            var m = Regex.Match(b.Header, @"^([a-z]\w*)\s+([A-Za-z_]\w*)$", Js);
            bool called = m.Success && !Regex.IsMatch(m.Groups[1].Value, "^(part|section|score|form|lyrics|chords|layout|paper|fonts|header|singer)$")
                && Regex.IsMatch(music, $@"(^|[^\w']){m.Groups[2].Value}(?![\w'])", Js);
            if (IsPart(b) || called)
                spans.Add((From(b.Open), b.Close + 1));
            else
                foreach (var inner in b.Inner.Where(IsMine))
                    spans.Add((From(inner.Open), inner.Close + 1));
        }
        return spans;
    }

    private static string? Text(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IEnumerable<JsonElement> Items(JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object) : [];
}
