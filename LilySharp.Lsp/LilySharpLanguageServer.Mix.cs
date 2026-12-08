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

using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using LilySharp.Lsp.Protocol;
using LspRange = LilySharp.Lsp.Protocol.Range;

namespace LilySharp.Lsp;

// The editor's words for `mix [NAME] { LINE SETTING VALUE… }` (docs/mix-engine-design.md §4,
// §6 step 3-4): what the popup offers at each place of it, what a word says under the pointer,
// and how the words are painted. ONE READING under all three — Semantics.MixPlanReader's
// (WordsOf): which word is a line, a setting or a value is asked of it, never decided here.
public sealed partial class LilySharpLanguageServer
{
    // ========== Completion: where the caret is ==========

    /// <summary>True when the innermost open block is a mix's — <c>mix {</c> or
    /// <c>mix NAME {</c> — where the parser reads the word as one: at the top level and among a
    /// score's items. <c>mix</c> is no reserved word, so a part of that name has its header
    /// (<c>part mix {</c>) and its music in a section (<c>section A { mix { … } }</c>).</summary>
    private static bool IsInsideMixBlock(List<OpenBlock> stack)
    {
        if (stack.Count == 0)
            return false;
        var frame = stack[^1].Frame;
        bool mix = frame.Prefix == MixPlanReader.Keyword
            || (frame.Name == MixPlanReader.Keyword && frame.Prefix != "part");
        return mix && (stack.Count == 1 || stack[^2].IsScoreOpener);
    }

    /// <summary>Where the caret stands in a mix block's rows, as the reader takes the words
    /// before it (the word being typed is not one yet).</summary>
    /// <param name="Slot">What belongs at the caret: <c>volume</c> or <c>pan</c> — that
    /// setting's value; <c>voice</c> or <c>chords</c> — the name the word takes; empty — a
    /// row's next word.</param>
    /// <param name="Open">The line of the row the caret continues, or null: no row is open.</param>
    /// <param name="Set">The settings the open row has written.</param>
    /// <param name="Written">Every line the block has a row for before the caret.</param>
    internal readonly record struct MixCaret(string Slot, MixLine? Open, IReadOnlySet<string> Set, IReadOnlySet<MixLine> Written);

    /// <summary>The caret's place in the mix block opened at <paramref name="openBrace"/>.</summary>
    internal static MixCaret MixCaretAt(string text, int openBrace, int offset)
    {
        // The words before the one being typed, read by the reader itself as a block of their own.
        int end = Math.Min(offset, text.Length);
        while (end > openBrace + 1 && !char.IsWhiteSpace(text[end - 1]) && text[end - 1] is not ('{' or '}'))
            end--;
        var tree = SyntaxTree.Parse(MixPlanReader.Keyword + " {" + text[(openBrace + 1)..end] + "\n}");
        var words = tree.GetRoot().DescendantNodes<MixDeclarationSyntax>().FirstOrDefault() is { } mix
            ? MixPlanReader.WordsOf(mix) : [];

        var written = new HashSet<MixLine>();
        foreach (var w in words)
            if (w.Line is { } rowed)
                written.Add(rowed);
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (words.Count == 0)
            return new MixCaret("", null, set, written);

        var last = words[^1];
        if (last.Role == MixWordRole.Setting)
            return new MixCaret(last.Key!, last.Line, set, written);
        // `voice ▮` / `chords ▮`: the word alone is the unnamed part's voice, the unnamed track —
        // or a name follows.
        if (last.Role == MixWordRole.LineWord && last.Text is MixPlanReader.VoiceWord or MixPlanReader.ChordsWord)
            return new MixCaret(last.Text, last.Line, set, written);
        // The settings of the row the caret continues: the words back to the row's own line.
        for (int i = words.Count - 1; i >= 0 && words[i].Line == last.Line; i--)
        {
            if (words[i].Role is MixWordRole.Setting or MixWordRole.Switch)
                set.Add(words[i].Key!);
            if (words[i].Role is MixWordRole.LineName or MixWordRole.LineWord)
                break;
        }
        return new MixCaret("", last.Line, set, written);
    }

    /// <summary>The completion context of a caret in a mix's rows, after the block's own
    /// keyword (<c>mix ▮</c>), or null: not a mix's place.</summary>
    private static CompletionContext? MixContextAt(string text, int offset, List<OpenBlock> stack, string prevWord)
    {
        if (IsInsideStringLiteral(text, offset))
            return null;
        if (IsInsideMixBlock(stack))
            return MixCaretAt(text, stack[^1].OpenIndex, offset).Slot switch
            {
                MixPlanReader.VolumeKey => CompletionContext.AfterMixVolume,
                MixPlanReader.PanKey => CompletionContext.AfterMixPan,
                MixPlanReader.VoiceWord => CompletionContext.AfterMixVoice,
                MixPlanReader.ChordsWord => CompletionContext.AfterMixChords,
                _ => CompletionContext.MixBlock,
            };
        if (prevWord != MixPlanReader.Keyword)
            return null;
        // `mix ▮` with its name or block still to come. At the top level the word opens its
        // line (the parser's own rule for the name); in a score it is an item's first word —
        // not the part a row names (`staff mix ▮`).
        int end = Math.Min(offset, text.Length);
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        string line = text[lineStart..end];
        if (stack.Count == 0)
            return MixLineAfterKeywordRegex().IsMatch(line) ? CompletionContext.AfterMixKeyword : null;
        if (!IsInsideScoreBlock(stack))
            return null;
        var before = MixAfterKeywordInScoreRegex().Match(text[..end]);
        return before.Success && !ScoreRowWordsBeforeAName.Contains(before.Groups[1].Value)
            ? CompletionContext.AfterMixBlockRef
            : null;
    }

    [GeneratedRegex(@"^[ \t]*mix[ \t]+[\w-]*$")]
    private static partial Regex MixLineAfterKeywordRegex();

    [GeneratedRegex(@"([A-Za-z_][\w-]*)?\s*(?<![\w-])mix[ \t]+[\w-]*$")]
    private static partial Regex MixAfterKeywordInScoreRegex();

    /// <summary>The words of a score's row after which the next word is a NAME — a part's, a
    /// track's — so a <c>mix</c> there is that name, not the mix item.</summary>
    private static readonly HashSet<string> ScoreRowWordsBeforeAName = new(StringComparer.Ordinal)
    {
        "staff", "tab", "ossia", "chords", "lyrics", "strokes", "plays", "sings", "on", "for", "singer",
    };

    // ========== Completion: what is offered ==========

    private static Command SuggestAgain(string title)
        => new() { Title = title, CommandIdentifier = "editor.action.triggerSuggest" };

    private static readonly (string Key, string Detail)[] MixSettingDetails =
    [
        (MixPlanReader.VolumeKey, "The line's fader, in dB: 0dB as written, -6dB half, +6dB twice (the top), -60dB silent"),
        (MixPlanReader.PanKey, "Where the line stands between the speakers: 20L, 20R (1-100), C the middle"),
    ];

    /// <summary>The settings a row may still take, each re-opening the popup on its values.</summary>
    private static IEnumerable<CompletionItem> MixSettingItems(IReadOnlySet<string> set, MixLine? line = null)
    {
        foreach (var item in MixSettingDetails.Where(s => !set.Contains(s.Key)).Select((s, i) => new CompletionItem
        {
            Label = s.Key,
            Kind = CompletionItemKind.Property,
            InsertText = s.Key + " ",
            Detail = s.Detail,
            SortText = "0" + i,
            Command = SuggestAgain("Suggest value"),
        }))
            yield return item;
        // …and its switch, a word with no value: once a row, and not the recording's or the score's.
        if (set.Contains(MixPlanReader.SwitchKey) || line is not { } of || !MixPlanReader.TakesSwitch(of))
            yield break;
        yield return new CompletionItem
        {
            Label = MixPlanReader.OffWord, Kind = CompletionItemKind.Property, InsertText = MixPlanReader.OffWord + " ", SortText = "08",
            Detail = "The line does not sound - its fader and its place are kept",
        };
        yield return new CompletionItem
        {
            Label = MixPlanReader.OnWord, Kind = CompletionItemKind.Property, InsertText = MixPlanReader.OnWord + " ", SortText = "09",
            Detail = "The line sounds - also a part the score shown does not sound",
        };
    }

    private static MixCaret MixCaretAt(string text, int offset)
    {
        var stack = new BlockContextScan(text, offset).Stack;
        return stack.Count > 0 ? MixCaretAt(text, stack[^1].OpenIndex, offset)
            : new MixCaret("", null, new HashSet<string>(), new HashSet<MixLine>());
    }

    /// <summary>
    /// Inside <c>mix { ▮ }</c>, where a row's next word belongs: the settings the open row has
    /// not written (first — a row is its line and then these), then the lines the block has no
    /// row for yet: the file's parts, <c>chords</c> when it has chord tracks, <c>voice</c> when
    /// something is sung, <c>audio</c> (the recording), <c>score</c>. Each re-opens the popup on what
    /// follows it.
    /// </summary>
    internal static CompletionList GetMixBlockCompletions(string text, int offset)
    {
        var caret = MixCaretAt(text, offset);
        var root = Document.TreeOf(text).GetRoot();
        var items = new List<CompletionItem>();
        if (caret.Open != null)
            items.AddRange(MixSettingItems(caret.Set, caret.Open));

        void Line(string word, CompletionItemKind kind, string detail)
            => items.Add(new CompletionItem
            {
                Label = word,
                Kind = kind,
                InsertText = word + " ",
                Detail = detail,
                SortText = "1" + items.Count.ToString("D3", CultureInfo.InvariantCulture),
                Command = SuggestAgain("Suggest setting"),
            });

        var parts = MixPlanReader.DeclaredParts(root);
        foreach (string part in parts)
            if (!caret.Written.Contains(new MixLine(MixLineKind.Part, part))
                // (a part named as a setting or a line's word cannot be a row)
                && part is not (MixPlanReader.VolumeKey or MixPlanReader.PanKey or MixPlanReader.OnWord or MixPlanReader.OffWord or MixPlanReader.VoiceWord
                    or MixPlanReader.ChordsWord or MixPlanReader.AudioWord))
                Line(part, CompletionItemKind.Reference, "Part — its instrument's line");
        if (parts.Count == 0 && !caret.Written.Contains(new MixLine(MixLineKind.Part, MixPlanReader.UnnamedPart)))
            Line(MixPlanReader.UnnamedPart, CompletionItemKind.Keyword, "The file's one part — its instrument's line");
        if (MixPlanReader.DeclaredChordTracks(root).Count > 0)
            Line(MixPlanReader.ChordsWord, CompletionItemKind.Keyword,
                "A chord track's sound: chords NAME (chords alone: the unnamed track)");
        if (root.DescendantNodes<SingerDeclarationSyntax>().Any() || root.DescendantNodes<LyricsBlockSyntax>().Any())
            Line(MixPlanReader.VoiceWord, CompletionItemKind.Keyword, "The voice that sings a part: voice PART");
        if (!caret.Written.Contains(MixLine.Audio))
            Line(MixPlanReader.AudioWord, CompletionItemKind.Keyword, "The recording beside the file (the mixer's AUDIO)");
        if (!caret.Written.Contains(MixLine.Score))
            Line(MixPlanReader.ScoreWord, CompletionItemKind.Keyword,
                "The score's sound as a whole — its instruments and voices, everything but the recording (the mixer's SCORE)");
        return new CompletionList { Items = [.. items] };
    }

    /// <summary>After <c>voice</c> in a mix: the parts whose voice has no row yet — and the
    /// settings, where the file's one part has no name (<c>voice volume -3dB</c>).</summary>
    internal static CompletionList GetMixVoiceCompletions(string text, int offset)
    {
        var caret = MixCaretAt(text, offset);
        var parts = MixPlanReader.DeclaredParts(Document.TreeOf(text).GetRoot());
        if (parts.Count == 0)
            return new CompletionList { Items = [.. MixSettingItems(caret.Set, caret.Open)] };
        return MixNameList(parts.Where(p => !caret.Written.Contains(new MixLine(MixLineKind.Voice, p))),
            "Part — the voice that sings it");
    }

    /// <summary>After <c>chords</c> in a mix: the named chord tracks with no row yet — and the
    /// settings, where the file has an unnamed track (<c>chords volume -6dB</c>).</summary>
    internal static CompletionList GetMixChordsCompletions(string text, int offset)
    {
        var caret = MixCaretAt(text, offset);
        var tracks = MixPlanReader.DeclaredChordTracks(Document.TreeOf(text).GetRoot());
        var names = MixNameList(tracks.Where(t => t != MixPlanReader.UnnamedChords
            && !caret.Written.Contains(new MixLine(MixLineKind.Chords, t))), "Chord track — its sound");
        return tracks.Contains(MixPlanReader.UnnamedChords)
            ? new CompletionList { Items = [.. names.Items, .. MixSettingItems(caret.Set, caret.Open)] }
            : names;
    }

    private static CompletionList MixNameList(IEnumerable<string> names, string detail) => new()
    {
        Items = names.Select((n, i) => new CompletionItem
        {
            Label = n,
            Kind = CompletionItemKind.Reference,
            InsertText = n + " ",
            Detail = detail,
            SortText = i.ToString("D2", CultureInfo.InvariantCulture),
            Command = SuggestAgain("Suggest setting"),
        }).ToArray()
    };

    /// <summary>The levels offered after <c>volume</c>: as written first, then down, up, and silence.</summary>
    private static readonly double[] MixVolumeChoices = [0, -3, -6, -9, -12, -18, -24, 3, 6, MixPlan.MinDb];

    /// <summary>After <c>volume</c>: levels in dB, each with what it is of the written level.
    /// A level starts with a sign, which the editor does not count as part of a word: each item
    /// replaces the whole run being typed (<c>-3</c> is not completed to <c>--3dB</c>).</summary>
    internal static CompletionList GetMixVolumeCompletions(string text, int offset)
        => MixValueList(text, offset, MixVolumeChoices.Select(db => (MixPlanReader.SpellVolume(db),
            db <= MixPlan.MinDb ? "Silent — the bottom of the fader"
            : db == 0 ? "As written — 100% of the written level"
            : db >= MixPlan.MaxDb ? "200% of the written level — the top of the fader"
            : Math.Round(MixPlan.GainOf(db) * 100).ToString(CultureInfo.InvariantCulture) + "% of the written level")));

    /// <summary>After <c>pan</c>: the middle, and places toward each speaker.</summary>
    internal static CompletionList GetMixPanCompletions(string text, int offset)
        => MixValueList(text, offset,
        [
            (MixPlanReader.PanCenter, "The middle"),
            ("20L", "A little to the left (1-100: 100L is the left speaker alone)"),
            ("20R", "A little to the right (1-100: 100R is the right speaker alone)"),
            ("50L", "Halfway to the left"),
            ("50R", "Halfway to the right"),
            ("100L", "The left speaker alone"),
            ("100R", "The right speaker alone"),
        ]);

    private static CompletionList MixValueList(string text, int offset, IEnumerable<(string Value, string Detail)> values)
    {
        int end = Math.Min(offset, text.Length), start = end;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]) && text[start - 1] is not ('{' or '}'))
            start--;
        var (startLine, startChar) = GetLineAndCharacter(text, start);
        var (endLine, endChar) = GetLineAndCharacter(text, end);
        var range = new LspRange { Start = new Position(startLine, startChar), End = new Position(endLine, endChar) };
        return new CompletionList
        {
            Items = values.Select((v, i) => new CompletionItem
            {
                Label = v.Value,
                Kind = CompletionItemKind.Value,
                Detail = v.Detail,
                FilterText = v.Value,
                SortText = i.ToString("D2", CultureInfo.InvariantCulture),
                TextEdit = new TextEdit { Range = range, NewText = v.Value },
            }).ToArray()
        };
    }

    /// <summary>
    /// At the top level's <c>mix ▮</c>: the block forms, each with its name to type first (every
    /// mix has one: owner's decision 2026-11-28) — an empty block, and a block with every part
    /// and chord track at <c>0dB</c> (★ the written level, so accepting it changes nothing that
    /// sounds).
    /// </summary>
    internal static CompletionList GetMixDeclarationCompletions(string text, int offset)
    {
        // A block already written after the caret (`mix ▮ { … }`): what is being typed is its
        // name, which no list knows — and a form would write a second block before it.
        if (BraceFollows(text, offset))
            return new CompletionList { Items = [] };
        var root = Document.TreeOf(text).GetRoot();
        var rows = new System.Text.StringBuilder();
        // (the first stop is the name: a name no mix of the file has, to keep or type over)
        string name = "${1:" + MixPlanReader.FreeName(root) + "}";
        int stop = 2;
        foreach (string part in MixPlanReader.DeclaredParts(root))
            rows.Append("\n  ").Append(part).Append(" volume ${").Append(stop++).Append(":0dB}");
        foreach (string track in MixPlanReader.DeclaredChordTracks(root))
            rows.Append("\n  ").Append(new MixLine(MixLineKind.Chords, track)).Append(" volume ${").Append(stop++).Append(":0dB}");
        var items = new List<CompletionItem>
        {
            new()
            {
                Label = "NAME { }",
                FilterText = MixPlanReader.Keyword,
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = name + " {\n  $0\n}",
                Preselect = true,
                SortText = "0",
                Detail = "A mix, row by row: a line and its settings (melody volume -3dB pan 20L). A score sounds with it by `mix NAME`",
            },
        };
        if (stop > 2)
            items.Add(new CompletionItem
            {
                Label = "NAME { … }",
                FilterText = MixPlanReader.Keyword,
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = name + " {" + rows + "$0\n}",
                SortText = "1",
                Detail = "A mix with a row for every part at 0dB (as written)",
            });
        return new CompletionList { Items = [.. items] };
    }

    /// <summary>In a score, after <c>mix</c>: the file's mixes, by name.</summary>
    internal static CompletionList GetMixReferenceCompletions(string text, int offset)
    {
        var names = MixPlanReader.Names(Document.TreeOf(text).GetRoot());
        var items = names.Select((n, i) => new CompletionItem
        {
            Label = n,
            Kind = CompletionItemKind.Reference,
            Detail = "Mix — this score sounds with it",
            SortText = i.ToString("D2", CultureInfo.InvariantCulture),
        }).ToList();
        return new CompletionList { Items = [.. items] };
    }

    /// <summary>Whether the next thing after the caret, on its line, is a <c>{</c>.</summary>
    private static bool BraceFollows(string text, int offset)
    {
        int next = Math.Min(offset, text.Length);
        while (next < text.Length && text[next] is ' ' or '\t')
            next++;
        return next < text.Length && text[next] == '{';
    }

    /// <summary>The top level's <c>mix</c> item: the word, and the popup again on its forms.</summary>
    private static CompletionItem TopLevelMixItem() => new()
    {
        Label = MixPlanReader.Keyword,
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = MixPlanReader.Keyword + " $0",
        Detail = "How loud each line sounds and where it stands (volume, pan), in the preview and the exported sound — a named mix a score sounds with by `mix NAME`",
        Command = SuggestAgain("Suggest mix"),
    };

    /// <summary>A score's <c>mix</c> item: the word, and the popup again on the file's mixes.</summary>
    private static CompletionItem ScoreMixItem(string sortText) => new()
    {
        Label = MixPlanReader.Keyword,
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = MixPlanReader.Keyword + " $0",
        Detail = "The mix this score sounds with, by its name (a score that names none sounds as written)",
        SortText = sortText,
        Command = SuggestAgain("Suggest mix"),
    };

    // ========== Hover ==========

    /// <summary>
    /// The hover for a word of a mix — its <c>mix</c> and name, a row's line, a setting, a
    /// value — with the word's span; null off a mix.
    /// </summary>
    internal static (string Content, int Start, int End)? MixWordHover(SyntaxNode node, int offset)
    {
        MixDeclarationSyntax? mix = null;
        for (var n = node; n != null && mix == null; n = n.Parent)
            mix = n as MixDeclarationSyntax;
        if (mix is null)
            return null;
        SyntaxNode root = mix;
        while (root.Parent != null)
            root = root.Parent;

        static bool On(TextSpan span, int at) => at >= span.Start && at <= span.End;
        if (On(mix.KeywordToken.Span, offset) || (mix.NameToken is { } nameToken && On(nameToken.Span, offset)))
        {
            int end = mix.NameToken?.Span.End ?? mix.KeywordToken.Span.End;
            return (MixHeadHover(root, mix), mix.KeywordToken.Span.Start, end);
        }

        foreach (var word in MixPlanReader.WordsOf(mix))
        {
            if (!On(word.Span, offset))
                continue;
            string? content = word.Role switch
            {
                MixWordRole.LineWord or MixWordRole.LineName when word.Line is { } line => MixLineHover(line),
                MixWordRole.Setting => MixSettingHover(word.Key!),
                MixWordRole.Switch => MixSwitchHover(word),
                MixWordRole.Value => MixValueHover(word),
                _ => null,
            };
            return content is null ? null : (content, word.Span.Start, word.Span.End);
        }
        return null;
    }

    private const string MixWhat =
        "how loud each line sounds (`volume`) and where it stands between the speakers (`pan`), "
        + "in the preview and in the exported WAV, MP3 and MP4. A row is a line and its settings: "
        + "`melody volume -3dB pan 20L`. The preview's mixer writes these rows: a fader is a row's `volume`.";

    private static string MixHeadHover(SyntaxNode root, MixDeclarationSyntax mix)
    {
        if (mix.Parent is RenderDeclarationSyntax)
        {
            var spec = RenderSpecParser.FindAll(root).FirstOrDefault(s => s.MixRef == mix);
            string head = mix.NameToken is { } reference
                ? $"**Mix** — this score sounds with the mix `{reference.Text}`"
                  + (mix.IsBlock ? ", the rows written here laid over it." : ".")
                : NamelessMix;
            // (the last of a score's mix items is the one it sounds with)
            if (mix.NameToken is null)
                return head;
            return spec is null
                ? head + "\n\nA later `mix` in this score replaces it."
                : head + MixRowsText(MixPlanReader.ResolveFor(root, spec));
        }
        if (mix.NameToken is { } name)
        {
            var users = RenderSpecParser.FindAll(root)
                .Where(s => s.MixRef?.NameToken?.Text == name.Text)
                .Select(s => s.Name.Length > 0 ? $"`{s.Name}`" : "the unnamed score").ToList();
            return $"**Mix** `{name.Text}` — a named mix: " + MixWhat
                + "\n\nA score sounds with it by `mix " + name.Text + "` among its items "
                + "(or `mix " + name.Text + " { … }` to change part of it there); the list at the head of the mixer tries it."
                + (users.Count > 0 ? "\n\nUsed by " + string.Join(", ", users) + "." : "\n\nNo score names it yet.");
        }
        return NamelessMix;
    }

    /// <summary>What is said of a block with no name (refused, LYS9211).</summary>
    private const string NamelessMix =
        "**Mix** — a mix has a name: `mix stage { melody volume -3dB }`, and a score sounds with it by "
        + "writing `mix stage` among its items. This block has none, so no score sounds with it; a score "
        + "that names no mix sounds as written.";

    /// <summary>The rows a score sounds with, one line each; empty when the mix sets nothing.</summary>
    private static string MixRowsText(MixPlan plan)
    {
        var rows = plan.Rows.Where(r => !r.Value.IsEmpty).ToList();
        if (rows.Count == 0)
            return "";
        var sb = new System.Text.StringBuilder("\n\nIt sounds with:");
        foreach (var row in rows)
        {
            sb.Append("  \n`").Append(row.Key);
            if (row.Value.VolumeDb is { } db)
                sb.Append(' ').Append(MixPlanReader.VolumeKey).Append(' ').Append(MixPlanReader.SpellVolume(db));
            if (row.Value.Pan is { } pan)
                sb.Append(' ').Append(MixPlanReader.PanKey).Append(' ').Append(MixPlanReader.SpellPan(pan));
            if (row.Value.On is { } on)
                sb.Append(' ').Append(MixPlanReader.SpellSwitch(on));
            sb.Append('`');
        }
        return sb.ToString();
    }

    private static string MixLineHover(MixLine line) => line.Kind switch
    {
        MixLineKind.Part when line.Name == MixPlanReader.UnnamedPart =>
            "**Line** `part` — the file's one part, its instrument's sound.",
        MixLineKind.Part => $"**Line** `{line.Name}` — the part's instrument, as it sounds in every score that plays it.",
        MixLineKind.Chords when line.Name == MixPlanReader.UnnamedChords =>
            "**Line** `chords` — the sound of the file's unnamed chord track.",
        MixLineKind.Chords => $"**Line** `chords {line.Name}` — the sound of the chord track `{line.Name}`.",
        MixLineKind.Voice when line.Name == MixPlanReader.UnnamedPart =>
            "**Line** `voice` — the voice that sings the file's one part.",
        MixLineKind.Voice => $"**Line** `voice {line.Name}` — the voice that sings the part `{line.Name}` "
            + $"(its instrument is the row `{line.Name}`).",
        MixLineKind.Audio => "**Line** `audio` — the recording that plays beside the file (the mixer's AUDIO group).",
        _ => "**Line** `score` — the score's sound as a whole: its instruments and its singing voices, everything but "
            + "the recording (the mixer's SCORE group), on top of each line's own row. Heard in the preview and in an exported file.",
    };

    private static string MixSwitchHover(MixWord word) => word.Value switch
    {
        1 => "**on** — the line sounds, in every score that sounds with this mix: also a part the score does not "
            + "sound (one that is not among its staves), a voice it does not sing, the instrument of a part it only sings.",
        0 => "**off** — the line does not sound; its `volume` and its `pan` are kept for when it is turned on again. "
            + "(`volume -60dB` silences a line too, and loses the level it had.)",
        _ => "**on** / **off** — whether a line sounds: a part's, a chord track's or a voice's. Not this line's.",
    };

    private static string MixSettingHover(string key) => key == MixPlanReader.VolumeKey
        ? "**volume** — the line's fader, in dB glued to its unit: `0dB` as written, `-6dB` half, `+6dB` twice "
          + $"(the top of the fader), `{MixPlanReader.SpellVolume(MixPlan.MinDb)}` silent (the bottom). Tenths are kept: `-2.5dB`."
        : "**pan** — where the line stands between the speakers: `1L`-`100L` toward the left, `1R`-`100R` toward the "
          + "right (`100` is that speaker alone), `C` the middle.";

    private static string? MixValueHover(MixWord word)
    {
        if (word.Value is not { } value)
            return MixSettingHover(word.Key!);
        if (word.Key == MixPlanReader.VolumeKey)
            return value <= MixPlan.MinDb
                ? $"**volume** `{word.Text}` — silent: the bottom of the fader. The line does not sound."
                : $"**volume** `{word.Text}` — {Math.Round(MixPlan.GainOf(value) * 100).ToString(CultureInfo.InvariantCulture)}% of the "
                  + "written level (`0dB` is as written, `+6dB` the top of the fader).";
        return value == 0
            ? $"**pan** `{word.Text}` — the middle."
            : $"**pan** `{word.Text}` — {Math.Round(Math.Abs(value) * 100).ToString(CultureInfo.InvariantCulture)} of 100 toward the "
              + (value < 0 ? "left" : "right") + " speaker.";
    }

    // ========== Colours ==========

    /// <summary>
    /// A mix's semantic tokens — the block is painted here whole and its tokens are not walked:
    /// a level is three tokens to the lexer (<c>-</c>, <c>3</c>, <c>dB</c>) and a part's name may
    /// lex as anything (<c>bass</c> is a clef word). <c>mix</c> and a line's own words are
    /// keywords, the settings too; a value the reader took is a number, one it refused stays
    /// plain beside its squiggle; a part's or a track's name is set aside and painted when it
    /// resolves, as a score's rows are.
    /// </summary>
    private static void CollectMixTokens(MixDeclarationSyntax mix, List<RawToken> tokens, DeclaredNames names)
    {
        tokens.Add(new RawToken(mix.KeywordToken.Span.Start, mix.KeywordToken.Width, 0));
        if (mix.NameToken is { } name)
            names.MixNames.Add((name, Declares: mix.Parent is not RenderDeclarationSyntax && mix.IsBlock));
        foreach (var word in MixPlanReader.WordsOf(mix))
            switch (word.Role)
            {
                case MixWordRole.LineWord or MixWordRole.Setting or MixWordRole.Switch:
                    tokens.Add(new RawToken(word.Span.Start, word.Span.Length, 0));
                    break;
                case MixWordRole.Value when word.Value != null:
                    tokens.Add(new RawToken(word.Span.Start, word.Span.Length, 2));
                    break;
                case MixWordRole.LineName when word.Line is { } line:
                    (line.Kind == MixLineKind.Chords ? names.MixChordTracks : names.MixParts).Add(word);
                    break;
            }
    }
}
