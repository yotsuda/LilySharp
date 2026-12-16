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

using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace LilySharp.Core.Ai;

/// <summary>
/// What a host remembers between a model's calls, as long as its process lives (docs/ai-tools-design.md
/// §1): the starting point drawn for the next piece, one draw a piece however often the guide is read.
/// </summary>
public sealed class AiSession
{
    private readonly object _gate = new();
    private string? _drawnHint;

    /// <summary>The numbers a draw is made from, in [0, 1): the system's, or a test's own.</summary>
    public Func<double> Random { get; init; } = System.Random.Shared.NextDouble;

    /// <summary>The starting point drawn for the next piece, drawn now if none is.</summary>
    public string DrawnHint()
    {
        lock (_gate)
            return _drawnHint ??= AiGuides.CompositionHint(Random);
    }

    /// <summary>The tonic drawn for the piece now checked, and the draw forgotten: the next piece draws its own.</summary>
    public string? TakeDrawnTonic()
    {
        lock (_gate)
        {
            string? tonic = _drawnHint is { } hint ? AiGuides.HintTonic(hint) : null;
            _drawnHint = null;
            return tonic;
        }
    }

    /// <summary>Each new piece's draft, by its file (the tool <c>draftScore</c>): written a part at a time,
    /// never shown nor compiled until it is proposed. Kept after, for the model to mend and propose again.</summary>
    private readonly Dictionary<string, string> _drafts = [];

    private static string DraftKey(string file) => Path.GetFullPath(file).ToLowerInvariant();

    /// <summary>The draft of a new piece's file, if one is written.</summary>
    public string? Draft(string file)
    {
        lock (_gate)
            return _drafts.GetValueOrDefault(DraftKey(file));
    }

    /// <summary>The draft of a new piece's file, as it stands now.</summary>
    public void SetDraft(string file, string draft)
    {
        lock (_gate)
            _drafts[DraftKey(file)] = draft;
    }

    /// <summary>What the proposing tool remembers of each file's new piece (the tool <c>proposeScore</c>).</summary>
    private readonly Dictionary<string, AiPiece> _pieces = [];

    /// <summary>What is remembered of a file's new piece; lock it while it is read and changed.</summary>
    public AiPiece Piece(string file)
    {
        lock (_gate)
        {
            string key = DraftKey(file);
            if (!_pieces.TryGetValue(key, out var piece))
                _pieces[key] = piece = new AiPiece();
            return piece;
        }
    }
}

/// <summary>
/// What the proposing tool remembers of a file's new piece: the checks that speak once have spoken (the music
/// check, a revision's findings, its mistake, a tune still missing, a warning it brought), what they found the
/// first time, and the piece as it was written in, with when — a proposal for it while it still stands so is
/// the composing going on.
/// </summary>
public sealed class AiPiece
{
    public bool MusicChecked { get; set; }
    public HashSet<string> FirstFindings { get; set; } = [];
    public HashSet<string> FirstWarnings { get; set; } = [];
    public bool Rechecked { get; set; }
    public bool MistakeRechecked { get; set; }
    public bool NoTuneRechecked { get; set; }
    public bool WarningRechecked { get; set; }
    /// <summary>The piece as it was written into the file, and when; null before.</summary>
    public string? Written { get; set; }
    public DateTimeOffset WrittenAt { get; set; }
}

/// <summary>
/// The guides a model reads before it writes Lily# (the tool <c>readGuide</c>): the grammar with how
/// the tools are used, the composing guide with how a new piece begins, the teaching path, and the
/// guides to a song or an accompaniment over a score that is there. Each comes in parts small enough
/// to be read whole, each part saying which comes next.
/// </summary>
public static partial class AiGuides
{
    /// <summary>A part's most: under the 8 KB past which Copilot's agent keeps a tool's answer in a file.</summary>
    public const int PageBytes = 7000;
    /// <summary>Room for the grammar's contents, before its first part.</summary>
    public const int ContentsBytes = 1200;
    /// <summary>Room for how a new piece begins, before the composing guide's first part.</summary>
    public const int StartBytes = 2500;

    /// <summary>A guide as the repository's docs hold it (docs/*_FOR_LLM.md), embedded in Core.</summary>
    public static string Doc(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LilySharp.Guides." + name)
            ?? throw new InvalidOperationException($"The guide {name} is not in this build.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    /// <summary>The grammar as Copilot's instructions file has it: how the tools are used, then the grammar.</summary>
    public static string Grammar() => "\n" + Doc("TOOLS_FOR_LLM.md").TrimEnd() + "\n\n" + Doc("GRAMMAR_FOR_LLM.md");

    /// <summary>The composing guide as Copilot's instructions file has it.</summary>
    public static string Compose() => "\n" + Doc("COMPOSE_FOR_LLM.md");

    /// <summary>
    /// The guide a call asks for: <c>topic</c> grammar (the default), composing, start, learn, song or
    /// accompaniment, and its <c>part</c>, from 1. <paramref name="host"/> names where a piece is
    /// composed ("Copilot's chat"); <paramref name="lysc"/> is the compiler a piece written without the
    /// proposing tool is checked with, if there is one.
    /// </summary>
    public static string Read(string? topic, int part, AiSession session, string host, string? lysc)
    {
        part = Math.Max(1, part);
        // One part of a guide, saying which comes next (owner's report 2026-10-29: whole, it went to a
        // temp file, read back with PowerShell — "Run in terminal?" mid-compose).
        string Paged(string name, IReadOnlyList<string> pages, string before = "", IReadOnlyList<string?>? only = null)
        {
            if (part > pages.Count)
                return $"The {name} has {pages.Count} part(s); there is no part {part}.";
            string body = before + pages[part - 1];
            if (pages.Count == 1)
                return body;
            // The grammar: the next part every new piece needs, the ones between named for what they hold alone.
            if (only != null)
            {
                int need = Enumerable.Range(part + 1, pages.Count - part).FirstOrDefault(k => only[k - 1] == null);
                int skipTo = need > 0 ? need - 1 : pages.Count;
                string skipped = skipTo > part
                    ? $"part{(skipTo > part + 1 ? $"s {part + 1}–{skipTo}" : $" {skipTo}")}: only for "
                        + string.Join(", ", Enumerable.Range(part + 1, skipTo - part).Select(k => only[k - 1]).Distinct())
                        + " — read the ones the piece has"
                    : "";
                return $"{body}\n\n[Part {part} of {pages.Count} of the {name}. "
                    + (part == pages.Count ? "The end.]"
                        : need > 0
                            ? $"For a new piece, read part {need} next: lilysharp_readGuide, topic \"grammar\", part {need}{(skipped.Length > 0 ? $" ({skipped})" : "")}. "
                                + "To change a score that is there, the parts its contents (part 1) name for what you write.]"
                            : $"The end of what every new piece needs; {skipped}.]");
            }
            string next = topic is "start" or "composing" ? "composing" : topic is "learn" or "song" or "accompaniment" ? topic : "grammar";
            string before2 = topic == "learn" ? "teach"
                : topic is "composing" or "start" or "song" or "accompaniment" ? "write"
                : "write a new piece; to change a score that is there, the parts its contents (part 1) name for what you write";
            return $"{body}\n\n[Part {part} of {pages.Count} of the {name}. "
                + (part < pages.Count
                    ? $"Read part {part + 1} next: lilysharp_readGuide, topic \"{next}\", part {part + 1} — every part before you {before2}.]"
                    : "The end.]");
        }
        // Owner's request 2026-11-02: asked how to write Lily#, the chat had a 100 KB grammar and a guide to composing.
        if (topic == "learn")
            return Paged("teaching path", Pages(Doc("LEARN_FOR_LLM.md"), PageBytes));
        // A song over a score's chords (Write a Song over These Chords…, 2026-11-26): its steps and the
        // composing guide's word on a song with words — not how a NEW piece begins, which would have
        // the chat write one.
        if (topic == "song")
            return Paged("song guide", Pages(SongGuide(Compose()), PageBytes));
        // An accompaniment over a score's chords (Arrange an Accompaniment…, docs/accompaniment-design.md):
        // its steps and the composing guide's word on a band and a style, as the song's.
        if (topic == "accompaniment")
            return Paged("accompaniment guide", Pages(AccompanimentGuide(Compose()), PageBytes));
        if (topic is not ("composing" or "start"))
        {
            var pages = Pages(Grammar(), PageBytes, PageBytes - ContentsBytes);
            var only = OnlyFor(pages);
            // What each part holds, said before the first: a change to a score needs a part or two, not all.
            return Paged("Lily# grammar", pages, part == 1
                ? "The Lily# grammar, in parts (lilysharp_readGuide, topic \"grammar\", part N). To write a NEW piece, read every part not marked "
                    + "\"only for\", and of those the ones for what the piece has. To change a score "
                    + "that is there, the score itself shows how it is written (lilysharp_readScore): read only the parts that hold what you do not find in it.\n"
                    + Contents(pages, only) + "\n\n"
                : "", only);
        }
        // Its first part has room for how a new piece begins, which goes before it.
        var guide = Pages(Compose(), PageBytes, PageBytes - StartBytes);
        if (topic == "composing" && part > 1)
            return Paged("composing guide", guide);
        // One draw a piece, whatever times the guide is read before it is proposed (owner's trial
        // 2026-10-30: read twice, the guide drew F and then E♭, and the piece came in E minor).
        string hint = session.DrawnHint();
        // The header Compose with AI in Chat writes, the request in it the musician's (owner's request
        // 2026-10-29: a piece composed this way began at `octave absolute`, saying nothing of itself).
        // Named after its title (owner's request 2026-10-29: "e.g. Composed.lys" here was taken for the
        // name, and the musician renamed each piece by hand), and a name not taken: a score there would
        // be proposed to as a change. Always a NEW file (owner's request 2026-11-07: asked with a score
        // open, the chat took that score for "the file you were given" and proposed to overwrite it).
        string start = "Compose the new piece in Lily# as a NEW .lys file. Never write it into a score that is open, attached or "
            + "in front, even when the chat was given that file: that score is the musician's, and a new piece there would "
            + "replace it. Only an empty .lys, or a file the musician asks in so many words to write the piece into, takes it. "
            + "Put the new file in the folder you were given, else the folder of the .lys in front, else the workspace "
            + "folder, its absolute path; it is not on the disk until the musician saves it. "
            + "Name a new file after the piece's title, in letters, digits and hyphens (a title in another script "
            + "romanized: 風のリボン → Kaze-no-Ribbon.lys), never a placeholder (Composed, Untitled), and a name no file in "
            + "that folder has yet — check it with the lilysharp_checkName tool (#checkName). Its first "
            + "lines are these, the request as the musician put it and what you made of it, each on one line, in the "
            + "language of the request:\n"
            + NewPieceHeader(host, "<the request>", "<the piece you composed, in a sentence or two>").TrimEnd() + "\n"
            + "Read the Lily# grammar and the composing guide first (lilysharp_readGuide) unless you have them.\n"
            + NewPieceSteps(lysc)
            + hint + "\n";
        return topic == "start" ? start : Paged("composing guide", guide, start + "\n");
    }

    /// <summary>The first lines of a piece composed by a model — where, what was asked and what the AI
    /// made of it (its "The AI:" line; owner's request 2026-10-29), then <c>octave absolute</c> and
    /// <c>pitch concert</c> — the header the composing guide asks for.</summary>
    public static string NewPieceHeader(string host, string asked, string note) => string.Join("\n",
        $"// Composed in {host}, {DateTime.UtcNow:yyyy-MM-dd}",
        $"// Asked: {asked}",
        $"// The AI: {note}",
        "",
        "octave absolute",
        "pitch concert",
        "");

    /// <summary>
    /// How a new piece is proposed, said alike by Compose with AI in Chat's request and the composing
    /// guide (owner's request 2026-10-29, the two kept one): through Lily#'s tool, written straight into
    /// the file only where the tool is not there; in sounding pitches. The tool compiles the piece and
    /// sends back its errors and warnings, so the chat runs no compiler of its own (owner's request
    /// 2026-10-29: its check on a temp copy asked "Run terminal?" in the middle of composing) — the
    /// bundled one is named only for a file written without the tool.
    /// </summary>
    public static string NewPieceSteps(string? lysc) =>
        // The plan before the notes (owner's decision 2026-11-07: Compose with AI's prompt asked for it,
        // the chat's composing never did, and the guide spoke of "the plan" to a chat that wrote none).
        "Before any note, write in your reply the plan the composing guide asks for — its \"Plan before the first note\", "
        + "every heading filled in — then write the piece to it.\n"
        // Owner's report 2026-11-08: a choir piece, plan and score in one reply, ran past ten minutes and
        // was cut off three times, nothing kept. A reply is kept short: the plan in one, the notes in the
        // draft a part at a time, the proposal last. Owner's trial the same day: before its plan the
        // model thought 77,000 tokens for ten minutes — the thinking is a reply's too. Owner's request
        // the same day: said plainly — the reason, and a limit to keep to.
        + "Answer each reply within five minutes, thinking included (roughly 30,000 tokens of thinking): a long think "
        + "can be cut off by the connection, and the whole reply is lost. So think out the plan, not the notes, "
        + "and think each section's notes as you draft that section. Write in short steps, each its own reply — the answer "
        + "to each tool call says the step after it: first the piece's title and the lilysharp_checkName call for its file, "
        + "nothing more in that reply; then the plan, and the draft begun with the lilysharp_draftScore "
        + "tool (#draftScore) — the header and the parts; then each section (a long one in halves), "
        + "its section notes written in your reply just before it as the composing guide says, "
        + "then the form and the score — `text` added at the draft's end each time; nothing of it is shown until you propose it. "
        // Copilot's feedback 2026-12-02: a bar a beat long found only at the proposal, eight sections on.
        + "Each answer of that tool says what Lily# already sees in the draft — a bar that does not add up, a note out of range: "
        + "mend it with its `edits` (`all: true` for every place it stands) before the next section.\n"
        + "Propose it, whole, with the lilysharp_proposeScore tool (#proposeScore), giving that path and `draft: true`: it compiles the "
        + "piece, sends back its errors and warnings to fix, and writes it into the document — do not run a compiler "
        + "yourself, nor anything else in a terminal: Lily#'s tools and your file tools do all a new piece needs. If that tool is not available, write the piece into the file instead"
        + (lysc != null ? $", and check it with `& \"{lysc}\" check <file>`" : "") + ".\n"
        // Owner's report 2026-11-01: the score was handed to invoke_canvas_action, and the musician
        // asked to allow it.
        + "Call that tool directly, by its own name, never through a canvas action or another tool.\n"
        + "Keep `octave absolute` and `pitch concert`, and write every pitch as the pitch it sounds.\n";

    /// <summary>
    /// What each part of a paged guide is about, a line a part: its headings (<c>#</c>, <c>##</c>). For the
    /// first part of the grammar (owner's run 2026-11-11: to add a strings pad to a score, the chat read
    /// all fourteen parts of it, 100 KB and over a minute, each part having said "read the next" and
    /// none what the next held).
    /// </summary>
    public static string Contents(IReadOnlyList<string> pages, IReadOnlyList<string?>? only = null) => string.Join("\n", pages.Select((page, i) =>
    {
        var heads = Heads(page);
        return $"- part {i + 1}: {(heads.Count > 0 ? string.Join("; ", heads) : "(goes on)")}"
            + (only?[i] is string what ? $" — only for {what}" : "");
    }));

    /// <summary>A part's headings (<c>#</c>, <c>##</c>), each without its backticks and its note in brackets.</summary>
    static List<string> Heads(string page) => HeadingRegex().Matches(page)
        .Select(m => BracketNoteRegex().Replace(m.Groups[1].Value.Replace("`", ""), "").Trim())
        .Where(h => h.Length > 0).ToList();

    [GeneratedRegex(@"^#{1,2} +(.+)$", RegexOptions.Multiline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"\s*\(.*$")]
    private static partial Regex BracketNoteRegex();

    /// <summary>
    /// The grammar's headings a new piece needs only when it has what they are about, and what that is (Copilot's
    /// feedback 2026-12-02: 27 parts of grammar read before a note, a band piece needing no tab, no fonts, no paper).
    /// </summary>
    static readonly Dictionary<string, string> Occasional = new()
    {
        ["Tablature"] = "a tab staff",
        ["Drums"] = "drums",
        ["Lyrics"] = "words to sing",
        ["Lead sheet"] = "a lead sheet",
        ["Multiple forms"] = "excerpts",
        ["Override / revert"] = "engraving overrides",
        ["A text for the page"] = "text on the page",
        ["Performance note"] = "text on the page",
        ["Words"] = "text on the page",
        ["Text fonts"] = "fonts",
        ["Music font"] = "fonts",
        ["Paper"] = "the paper",
        ["Mix"] = "a mix",
        ["Layout"] = "the layout (a guitar's chord diagrams, staff sizes, breaks)",
    };

    /// <summary>
    /// For each part of the grammar, what alone it holds when a new piece needs it only for that (its headings all
    /// occasional; a part with none goes on with the heading before it) — else null: every new piece reads it.
    /// </summary>
    public static IReadOnlyList<string?> OnlyFor(IReadOnlyList<string> pages)
    {
        var only = new List<string?>();
        string? last = null;
        foreach (string page in pages)
        {
            var heads = Heads(page);
            var of = heads.Count > 0 ? heads : last != null ? [last] : [];
            only.Add(of.Count > 0 && of.All(Occasional.ContainsKey) ? string.Join(", ", of.Select(h => Occasional[h]).Distinct()) : null);
            if (heads.Count > 0)
                last = heads[^1];
        }
        return only;
    }

    /// <summary>
    /// A guide cut into parts of at most <paramref name="limit"/> UTF-8 bytes, at blank lines where it can
    /// be (a paragraph, a list item, a code block whole), else at line ends. For Copilot's chat (owner's
    /// report 2026-10-29): its agent keeps a tool's answer over about 8 KB in a temp file and reads that
    /// back by its own means. The first part may be given a smaller limit, to leave room for what goes
    /// before it.
    /// </summary>
    public static List<string> Pages(string text, int limit, int? firstLimit = null)
    {
        int first = firstLimit ?? limit;
        static int Bytes(string s) => Encoding.UTF8.GetByteCount(s);
        var pages = new List<string>();
        string page = "";
        void Add(string piece, string sep)
        {
            if (page.Length > 0 && Bytes(page) + Bytes(sep) + Bytes(piece) > (pages.Count == 0 ? first : limit))
            {
                pages.Add(page);
                page = "";
            }
            page = page.Length > 0 ? page + sep + piece : piece;
        }
        // A code block holding a blank line is one piece: cut at that line it reaches the model as
        // two halves of an example, the second not even marked as one.
        var blocks = new List<string>();
        bool inFence = false;
        foreach (string piece in BlankLinesRegex().Split(text.Replace("\r\n", "\n")))
        {
            if (inFence)
                blocks[^1] += "\n\n" + piece;
            else
                blocks.Add(piece);
            if (FenceRegex().Matches(piece).Count % 2 == 1)
                inFence = !inFence;
        }
        foreach (string block in blocks)
        {
            if (Bytes(block) <= Math.Min(limit, first))
            {
                Add(block, "\n\n");
                continue;
            }
            // Too long to keep whole: line by line, from a page of its own.
            if (page.Length > 0)
            {
                pages.Add(page);
                page = "";
            }
            foreach (string line in block.Split('\n'))
                Add(line, "\n");
        }
        if (page.Trim().Length > 0)
            pages.Add(page);
        return pages;
    }

    [GeneratedRegex(@"\n{2,}")]
    private static partial Regex BlankLinesRegex();

    [GeneratedRegex("```")]
    private static partial Regex FenceRegex();

    /// <summary>The steps of the song guide (topic "song"), before the composing guide's "A song with words".
    /// (Its lines end in "\n" whatever the checkout wrote: a raw string takes the source file's line endings.)</summary>
    public static readonly string SongSteps = """
        # Writing a song over a score's chords

        You add ONE sung part to a score that is there: its melody, its words and the line that sings them. Everything else — the parts, the chords rows, the sections, the form, the tempo, the key — stays as it is. Never propose the whole file again, and never write a new file.

        1. **Read the score**: lilysharp_readScore (its sections, bars, tempo, key and meter, the form's order) and lilysharp_readChords (each section's chords). A score read from a recording (its first line says `read from … by orecchiante`, or it has a recording) plays that recording under the song: its tempo and its bars are the recording's, and the song fits them as they are.
        2. **Plan, in your reply, before any note**: which sections are sung — verses, a pre-chorus, the chorus, a bridge — and which are left to the band (an intro, a solo, an interlude, an outro). Sections may be named by letters (A, A2, B …): tell them by their chords and where the form plays them — a progression that comes back is the same kind of section, and the chorus is the one that returns with the strongest progression. Then each sung section's words in a line, and the chorus's hook (its first line, the title).
        3. **The voice**: `instrument alto` (F3–F5) for a woman's voice and when the request names none, `instrument baritone` (G2–G4) for a man's; a voice the request names as named. The key is the score's: find the tune's place in the range for it, never another key.
        4. **Words first, then the tune**, as *A song with words* below says: each line counted, one note a unit; the long notes and the strong beats on the chord's tones; the chorus higher than the verse, in another rhythm. Every sung section fills exactly its bars; a bar that is not sung is a whole-bar rest (`R`). A section the form plays more than once sings the same notes each time; its words differ as verses, in its lyrics: `verse 1 { … } verse 2 { … }`. How words are written — units apart, `|` at the bar lines as the notes have them — is the grammar's *Lyrics* (lilysharp_readGuide, topic "grammar": its contents name the part).
        5. **Write it in one call of lilysharp_writePart**, nothing else of the file: `newParts` [{ "part": PART, "title": "Vocal", "body": "instrument alto\nlyrics WORDS", "first": true, "singer": "female" }] and `write`, one item a section the song sings, each with its `music` and its `lyrics` — a section it does not sing left out (it stays silent). The singer is `female` or `male` (this machine's default voice of that gender), or a voice lilysharp_listVoices gave, in quotes (`"diffsinger/Qixuan"`), when the request names a voice or a kind of voice.
        6. A call turned down changed nothing: mend what it says and call again with all of it. A call let through is written into the score at once, its preview showing what changed; the musician plays it there and undoes it if they do not want it.

        The composing guide's word on a song with words follows.

        """.ReplaceLineEndings("\n") + "\n";

    /// <summary>The song guide: the steps, then the composing guide's "A song with words" — kept there,
    /// one text for a new song and for this one. The steps alone where the guide has no such passage.</summary>
    public static string SongGuide(string composeGuide) => SongSteps + (GuideItem(composeGuide, "A song with words") ?? "");

    /// <summary>The steps of the accompaniment guide (topic "accompaniment"), before the composing guide's items
    /// (its lines in "\n", as <see cref="SongSteps"/>'s).</summary>
    public static readonly string AccompanimentSteps = """
        # Arranging an accompaniment over a score's chords

        You add accompanying parts to a score that is there: the instruments that play its chords. Everything else — the parts it has, the chords rows, the sections, the form, the tempo, the key — stays as it is. Never propose the whole file again, and never write a new file.

        1. **Read the score**: lilysharp_readScore (its sections, bars, tempo, key and meter, the form's order) and lilysharp_readChords (each section's chords). A score read from a recording (its first line says `read from … by orecchiante`, or it has a recording) has the recording's tempo and bars: the accompaniment fits them as they are, and plays in the recording's place. A part the score has — a bass read from the recording, a sung part — stays as it is: never write into it.
        2. **Plan, in your reply, before any note**: the style (the request's, else the one the tempo, the chords and the title suggest), the instruments (the request's, else a band: piano, bass and drums — less the ones the score has), and what each does in each section: an intro that sets the groove, a lighter verse, a fuller chorus, a bridge that changes the texture, fills into a new section, an ending on the tonic.
        3. **Every section the form plays, every bar**, on that section's chords as lilysharp_readChords gives them — a chord change where the chords row has one, the same chord where it holds. An instrument that lays out has a whole-bar rest (`R`). Under a sung part, the accompaniment stays below the voice's notes and out of its way; it answers where the voice rests.
        4. **Write it in one call of lilysharp_writePart**, nothing else of the file: `newParts`, one item an instrument — for the band [{ "part": "piano", "title": "Piano", "body": "instrument piano-right" }, { "part": "bass", "title": "Bass", "body": "instrument bass\nmidiInstrument \"electric bass (finger)\"" }, { "part": "drums", "title": "Drums", "body": "clef percussion" }] (a name the score uses already takes a number: `piano2`; a piano with both hands written out is two parts, `instrument piano-right` and `instrument piano-left`) — and `write`, one item a part and a section, each with its `music`. How the drums are written is the grammar's *Drums* (lilysharp_readGuide, topic "grammar": its contents name the part).
        5. A call turned down changed nothing: mend what it says and call again with all of it. A call let through is written into the score at once, its preview showing what changed, and the recording under the score goes silent — its bars still time the music; the musician can turn it on again in the preview's mixer, and undoes the accompaniment if they do not want it.

        The composing guide's word on a band and on a style follows.

        """.ReplaceLineEndings("\n") + "\n";

    /// <summary>The accompaniment guide: the steps, then the composing guide's items on how a band plays
    /// and a style's rhythm — kept there, one text for a new piece and for this. The steps alone where
    /// the guide has none of them.</summary>
    public static string AccompanimentGuide(string composeGuide) =>
        AccompanimentSteps + string.Concat(new[] { "A band", "A style named is its rhythm first" }.Select(h => GuideItem(composeGuide, h) ?? ""));

    /// <summary>The composing guide's item headed <paramref name="heading"/> (<c>- **heading**</c>), to the
    /// next item at its level; null when it is not there.</summary>
    public static string? GuideItem(string composeGuide, string heading)
    {
        var lines = composeGuide.Replace("\r\n", "\n").Split('\n');
        int start = Array.FindIndex(lines, l => l.StartsWith($"- **{heading}**", StringComparison.Ordinal));
        if (start < 0)
            return null;
        int end = start + 1;
        while (end < lines.Length && !ItemOrHeadingRegex().IsMatch(lines[end]))
            end++;
        return string.Join("\n", lines[start..end]).TrimEnd() + "\n";
    }

    [GeneratedRegex("^(- |#)")]
    private static partial Regex ItemOrHeadingRegex();

    /// <summary>The choices a starting point is drawn from (<see cref="CompositionHint"/>). The key is its
    /// tonic alone, major or minor as the music asks (owner's report 2026-10-29: two "bright waltzes" drew
    /// C minor and F♯ minor, set the draw aside as the wrong mode, and fell back on G major both times).</summary>
    private static readonly string[] HintTonics = ["C", "G", "D", "A", "E", "B", "F♯", "D♭", "A♭", "E♭", "B♭", "F"];
    // Weighted: 4/4 most of the time, 3/4 seldom (owner's request 2026-10-29: rock and pop are nearly
    // always in 4/4; a three is to come only now and then).
    private static readonly string[] HintMeters = ["4/4", "4/4", "4/4", "4/4", "4/4", "4/4", "6/8", "12/8", "2/4", "3/4"];
    private static readonly string[] HintForms = ["A–B–A", "two halves (A–B)", "a rondo (A–B–A–C–A)", "a theme and two variations",
        "an introduction, A–B–A and a coda", "one section that grows from start to end"];
    private static readonly string[] HintOpenings = ["the bass alone for a bar or two", "a pickup into the first bar", "the theme in the lowest part",
        "a soft chord held, the melody entering over it", "everyone at once, loud", "a short introduction on the accompaniment's figure"];

    /// <summary>A drawn tonic's minor as it is written: D♭ minor and A♭ minor have eight and seven flats, a
    /// double flat in the signature, so their minors are C♯ and G♯ (owner's review 2026-10-30: drawn D♭, a
    /// rock trio was written in D♭ minor, its every A a B𝄫).</summary>
    public static string MinorOf(string tonic) => tonic switch { "D♭" => "C♯", "A♭" => "G♯", _ => tonic };

    /// <summary>
    /// A starting point drawn at random, for a piece to begin somewhere other than the model's habit
    /// (owner's request 2026-10-29: six "dramatic string quartets" were all D minor, 4/4, A–B–A, and
    /// opened on the same A–D–F–E–D). A hint, not a rule: the request comes first.
    /// </summary>
    public static string CompositionHint(Func<double> random)
    {
        string Pick(string[] xs) => xs[Math.Min(xs.Length - 1, (int)Math.Floor(random() * xs.Length))];
        string tonic = Pick(HintTonics);
        string spelled = MinorOf(tonic) == tonic ? "" : $" (its minor written as {MinorOf(tonic)} minor)";
        // Followed wherever the request is silent, and not spoken of (owner's decision 2026-10-30: told to
        // take what suits, the AI left the drawn key for G or F in every gentle piano piece; told to say
        // why, it would speak to the musician of a starting point they never saw).
        return "A starting point for this piece, drawn at random so that not every piece begins alike — write the piece "
            + "so wherever the request itself says nothing of it: whatever the request says (a key, a meter, a form, a length, "
            + "a style) comes first, and a band's music — rock, pop — keeps its 4/4 whatever meter is drawn; it is yours "
            + "alone, unseen by the musician — do not speak of it: "
            + $"the key on {tonic}, major or minor as the music asks{spelled}; {Pick(HintMeters)}; {Pick(HintForms)}; "
            + $"opening with {Pick(HintOpenings)}.";
    }

    /// <summary>The tonic a starting point drew ("E", "F♯", "B♭"), or null for a text with none.</summary>
    public static string? HintTonic(string hint) =>
        HintTonicRegex().Match(hint) is { Success: true } m ? m.Groups[1].Value : null;

    [GeneratedRegex("the key on ([A-G][♯♭]?), major or minor")]
    private static partial Regex HintTonicRegex();
}
