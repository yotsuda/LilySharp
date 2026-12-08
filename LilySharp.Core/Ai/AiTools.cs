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
using LilySharp.Core.Harmony;

namespace LilySharp.Core.Ai;

/// <summary>
/// A score a tool call names, as its host found it: its file, its text, and its state — <see cref="Saved"/>,
/// or open in the editor and not saved, as the language server's host says (it reads unsaved scores).
/// </summary>
public sealed record AiScore(string File, string Text, string State = AiScore.Saved)
{
    public const string Saved = "saved";
    public const string Untitled = "open in the editor, not saved";
    public const string Dirty = "open in the editor, with changes not saved";
}

/// <summary>
/// One call of a tool: its name, its input as the model gave it (a JSON object), and the score it
/// names — its <c>file</c>, else the one in front of the musician — as the host found it.
/// </summary>
public sealed class AiCall
{
    public required string Tool { get; init; }
    /// <summary>The model's input, a JSON object; empty for none.</summary>
    public string Input { get; init; } = "{}";
    /// <summary>The score named by <c>file</c>, else the one in front; null when there is none.</summary>
    public AiScore? Score { get; init; }
    /// <summary>Whether the host has an editor, a score in front of the musician (VS Code's does; <c>lysc mcp</c> has none).</summary>
    public bool HasEditor { get; init; }
    /// <summary>What the host remembers between calls.</summary>
    public AiSession Session { get; init; } = new();
    /// <summary>Where a piece is composed, as its header says it: "Copilot's chat", or the MCP client's name.</summary>
    public string Host { get; init; } = "Copilot's chat";
    /// <summary>The compiler a piece written without the proposing tool is checked with, if there is one.</summary>
    public string? Lysc { get; init; }
    /// <summary>The scores open in the host, saved or not, by their paths: a new piece's name is not one of them.</summary>
    public IReadOnlyList<string> OpenScores { get; init; } = [];

    /// <summary>The model that calls, where the host can tell (Copilot CLI's log names it): a new piece's header names it.</summary>
    public string? Model { get; init; }
    /// <summary>When the musician last spoke in the chat, where the host can tell; null where it cannot.</summary>
    public DateTimeOffset? SpokenAt { get; init; }

    /// <summary>Where a score's text stands, as a tool says it.</summary>
    public string Standing => HasEditor ? "as it stands in the editor" : "as saved";
}

/// <summary>
/// A tool's answer: the words the model reads, and — when a proposal is let through — what the host is to show
/// (<see cref="AiShow"/>), whose outcome then says what the model reads. <see cref="Log"/> is for the host's log.
/// </summary>
public sealed record AiAnswer(string Text, AiShow? Show = null)
{
    public IReadOnlyList<string> Log { get; init; } = [];
}

/// <summary>
/// A proposal Lily# let through (docs/ai-tools-design.md §1 and §6, "show"): the file and the text it gets, written in
/// at once — into the editor, unsaved, where the host has one (the difference against <see cref="Before"/> shown on its
/// preview, undone with Ctrl+Z), else into the file. What the model is told after is <see cref="Written"/>.
/// </summary>
public sealed record AiShow(string File, string Text, string Before)
{
    /// <summary>The model's sentence or two to the musician.</summary>
    public string? Note { get; init; }
    /// <summary>A new piece (written whole into its file), not a change to a score that is there.</summary>
    public bool NewPiece { get; init; }
    /// <summary>A new piece written again while its composing goes on, in place of the one written before.</summary>
    public bool GoesOn { get; init; }
    /// <summary>What the checks still find in a new piece written as it is, for the host to tell the musician.</summary>
    public IReadOnlyList<string> StillFound { get; init; } = [];
    /// <summary>What a change to a score changed, a place at a time, for the host to show and play (empty for a new piece).</summary>
    public IReadOnlyList<AiChange> Changes { get; init; } = [];
    /// <summary>What the model is told once the text is written in.</summary>
    public string Written { get; init; } = "";
}

/// <summary>
/// One place a change to a score changed (docs/ai-tools-design.md §6): what it is called (<c>B bars 3–5</c>, <c>words
/// english in B</c>), the notes that sound there — where they are written in the new text, every part's, for the host to
/// play that stretch — and, for a score the change added, its name.
/// </summary>
public sealed record AiChange(string Label, IReadOnlyList<int> Notes, string? Score = null);

/// <summary>
/// Lily#'s tools for a language model, one definition for every host (docs/ai-tools-design.md): the
/// language server's <c>lilysharp/aiTool</c>, which Copilot's chat calls, and <c>lysc mcp</c>. Each
/// answers in words the model reads; the host only finds the score and hands the answer on.
/// </summary>
public static partial class AiTools
{
    /// <summary>The tools answered here, by their short names (the extension's are <c>lilysharp_NAME</c>).</summary>
    public static readonly IReadOnlyList<string> Names =
        ["readGuide", "readScore", "readChords", "chordVoicings", "reviewScore", "checkName", "draftScore", "proposeScore", "writePart", "listVoices"];

    /// <summary>A tool as a model is shown it: its name, what it is for and its input's JSON schema.</summary>
    public sealed record Definition(string Name, string Description, string InputSchema);

    /// <summary>
    /// The tools answered here, as the extension's <c>contributes.languageModelTools</c> writes them
    /// (embedded from package.json): their names, descriptions and schemas are written there once.
    /// </summary>
    public static IReadOnlyList<Definition> Definitions()
    {
        using var stream = typeof(AiTools).Assembly.GetManifestResourceStream("LilySharp.Guides.package.json")
            ?? throw new InvalidOperationException("The tools' list is not in this build.");
        using var doc = JsonDocument.Parse(stream);
        return [.. doc.RootElement.GetProperty("contributes").GetProperty("languageModelTools").EnumerateArray()
            .Select(t => (Full: t.GetProperty("name").GetString() ?? "", Tool: t))
            .Where(t => t.Full.StartsWith("lilysharp_", StringComparison.Ordinal) && Names.Contains(t.Full["lilysharp_".Length..]))
            .Select(t => new Definition(t.Full, t.Tool.GetProperty("modelDescription").GetString() ?? "", t.Tool.GetProperty("inputSchema").GetRawText()))];
    }

    /// <summary>The answer of one call.</summary>
    public static AiAnswer Invoke(AiCall call)
    {
        JsonElement input;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.Input) ? "{}" : call.Input);
            input = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            input = default;
        }
        if (input.ValueKind != JsonValueKind.Object)
            return new("Nothing done: the input is not a JSON object.");
        return call.Tool switch
        {
            "proposeScore" => ProposeScore(call, input),
            "writePart" => WritePart(call, input),
            _ => new(call.Tool switch
            {
                "readChords" => ReadChords(call, input),
                "reviewScore" => ReviewScore(call, input),
                "chordVoicings" => ChordVoicings(input),
                "readGuide" => AiGuides.Read(Str(input, "topic"), PartNumber(input, "part"), call.Session, call.Host, call.Lysc),
                "readScore" => ReadScore(call, input),
                "checkName" => CheckName(call, input),
                "draftScore" => DraftScore(call, input),
                "listVoices" => ListVoices(input),
                _ => $"No such tool: {call.Tool}.",
            }),
        };
    }

    /// <summary>
    /// A score's chord progression, section by section as a chords block
    /// (<see cref="ChordHarmonizer.DescribeProgression"/>; owner's request 2026-11-11), in the absolute
    /// octaves the score is read in: the chords it lists as written are copied into an edit's
    /// <c>old</c>, matched against that text. It writes nothing.
    /// </summary>
    private static string ReadChords(AiCall call, JsonElement input)
    {
        if (call.Score is not { } score)
            return Missing("No chords read", call, input);
        string text = AbsoluteForAi(score.Text);
        return $"{Path.GetFileName(score.File)}, {call.Standing}. {ChordHarmonizer.DescribeProgression(text, null, Strings(input, "parts"))}";
    }

    /// <summary>
    /// The review's report on a score, its reading instructions in front (owner's proposal 2026-10-30,
    /// docs/review-tool-design.md): the checks made for composing, for a person who asks "review this
    /// piece", explained by the chat in plain words. It writes nothing.
    /// </summary>
    private static string ReviewScore(AiCall call, JsonElement input)
    {
        if (call.Score is not { } score)
            return Missing("Nothing reviewed", call, input);
        string report = Editing.ScoreReview.Json(score.Text, Str(input, "audience") ?? "beginner", Str(input, "focus"));
        return $"{ReviewReading}\n\nThe report on {Path.GetFileName(score.File)}, {call.Standing}:\n{report}";
    }

    /// <summary>How the chat reads the review's report: spoken to whom, in what order, and what not to do.</summary>
    public const string ReviewReading = """
        How to read this report on the score:
        - Speak to the reader the report names (`audience`): to a `beginner` in plain words, each musical term explained the first time you use it; to an `advanced` musician in the terms musicians use, explaining nothing they know.
        - If `compiles` is false, the piece cannot be read as music yet: help with `errors` first, and say that the rest of the review waits for them.
        - Start with what works (`strengths`). Then raise at most five points, mistakes first, grouped by theme (the key, the rhythm, the parts, the notation). Offer the rest if the person wants them. The compiler's `warnings` count among the mistakes.
        - For each point: where it is (part and bar; `where.bars` count bars as the form plays them, so a section that returns has later numbers), what you see, why it matters (`why`, in your own words), and what to do (the advice at the end of `what`). `what` is written for a composing AI and uses Lily#'s own terms: say it for this person.
        - Check `fine_when` against the piece and drop a point that does not apply. Where only the person's intent can decide, put it as a question. Put a finding of `low` confidence as a question too.
        - These are counts, not judgements. The style of the piece decides: jazz uses notes outside the key, a chorale moves its voices together, a minimalist piece repeats its figure.
        - Do not change the score. Offer to make the fix, and use lilysharp_proposeScore once the person agrees.
        """;

    /// <summary>
    /// The voicings of a chord a player can hold on a string instrument, in a register
    /// (<see cref="ChordVoicingFinder"/>; owner's request 2026-10-30), or one voicing each for a
    /// progression, the hand moving little between them (owner's request 2026-11-11).
    /// </summary>
    private static string ChordVoicings(JsonElement input)
    {
        string[] chords = Strings(input, "chords");
        string? chord = Str(input, "chord");
        if (chords.Length == 0 && string.IsNullOrWhiteSpace(chord))
            return "Nothing found: give `chord`, a chord symbol (Cm7, G7/B …), or `chords`, the symbols of a progression.";
        string instrument = Str(input, "instrument") ?? "guitar";
        int fromFret = Int(input, "fromFret") is int f and > 0 ? f : 0;
        bool omitRoot = input.TryGetProperty("omitRoot", out var o) && o.ValueKind == JsonValueKind.True;
        return chords.Length > 0
            ? ChordVoicingFinder.DescribeProgression(chords, instrument, Str(input, "low"), Str(input, "high"),
                Str(input, "sound"), Str(input, "strings"), omitRoot, fromFret)
            : ChordVoicingFinder.Describe(chord!, instrument, Str(input, "low"), Str(input, "high"),
                Int(input, "count") is int n and > 0 ? n : 6, Str(input, "sound"), Str(input, "strings"), omitRoot, fromFret);
    }

    /// <summary>What a tool says when its call names no score it can find.</summary>
    private static string Missing(string what, AiCall call, JsonElement input) => Str(input, "file") is { } file
        ? $"{what}: no score {file} is {(call.HasEditor ? "open in the editor or " : "")}on the disk."
        : call.HasEditor
            ? $"{what}: no score is open in the editor. Give `file` (the .lys file's absolute path)."
            : $"{what}: give `file` (the .lys file's absolute path).";

    /// <summary>
    /// The score in the absolute octaves a chat reads it in (<see cref="OctaveModeConverter.ToAbsoluteForAi"/>),
    /// else as it is: a score already absolute, one that cannot be converted exactly, or an empty one.
    /// </summary>
    public static string AbsoluteForAi(string text)
    {
        if (IsEmptyScore(text))
            return text;
        try
        {
            return OctaveModeConverter.ToAbsoluteForAi(text).NewText ?? text;
        }
        catch (Exception)
        {
            return text;
        }
    }

    /// <summary>A score with nothing in it but comments and its octave and pitch lines.</summary>
    public static bool IsEmptyScore(string text) =>
        text.Split('\n').All(l => EmptyScoreLineRegex().IsMatch(l.TrimEnd('\r')));

    [GeneratedRegex(@"^\s*(//.*|octave\s+\w+|pitch\s+\w+)?\s*$")]
    private static partial Regex EmptyScoreLineRegex();

    private static string? Str(JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Trim().Length > 0 ? v.GetString() : null;

    /// <summary>Which part of a guide or page of a reading, from 1: a number, or a number written as text.</summary>
    private static int PartNumber(JsonElement input, string name)
    {
        double n = !input.TryGetProperty(name, out var v) ? 0
            : v.ValueKind == JsonValueKind.Number ? v.GetDouble()
            : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s
            : 0;
        return double.IsFinite(n) && n >= 1 ? (int)Math.Min(Math.Floor(n), int.MaxValue) : 1;
    }

    private static bool Bool(JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True
            || v.ValueKind == JsonValueKind.String && string.Equals(v.GetString()?.Trim(), "true", StringComparison.OrdinalIgnoreCase));

    private static int? Int(JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Floor(v.GetDouble()) : null;

    private static string[] Strings(JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String && e.GetString()!.Trim().Length > 0).Select(e => e.GetString()!)]
            : [];
}
