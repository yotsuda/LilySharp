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

using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Editing;
using LilySharp.Core.Playback;
using LilySharp.Lsp.Protocol;
using StreamJsonRpc;
using LilySharp.Core.Syntax;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Music;
using LspRange = LilySharp.Lsp.Protocol.Range;
using LspDiagnosticSeverity = LilySharp.Lsp.Protocol.DiagnosticSeverity;
using CoreDiagnosticSeverity = LilySharp.Core.Syntax.DiagnosticSeverity;
using CoreDiagnostic = LilySharp.Core.Syntax.Diagnostic;

namespace LilySharp.Lsp;

public sealed partial class LilySharpLanguageServer
{
    /// <summary>
    /// Flattens the piece to note events in seconds for the preview's WebAudio
    /// player: the same MidiExporter model as .mid export, with the tempo map
    /// applied server-side so the webview only schedules oscillators.
    /// </summary>
    [JsonRpcMethod("lilysharp/playback", UseSingleObjectParameterDeserialization = true)]
    public Task<PlaybackResponse> GetPlaybackAsync(PlaybackParams @params, CancellationToken token)
        => OffDispatch(() => GetPlayback(@params), token);

    public PlaybackResponse GetPlayback(PlaybackParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null)
            return new PlaybackResponse { Error = DocumentNotFound };
        var (tree, _) = ExpandUsings(doc, @params.TextDocument.Uri);
        return ScorePlayback.Of(tree, @params.RenderName, @params.SoundingOnly, @params.MixName);
    }

    /// <summary>
    /// The song a DAW plays from Lily# (docs/daw-link-design.md §4 — DAW-led playback): every part of
    /// the score as its notes in quarter notes, with the tempo map the DAW is made to run by
    /// (<see cref="LinkSong"/>). The open document as it stands (its unsaved edits, its <c>using</c>s),
    /// else the file on the disk — the export's own reading (<c>ExportTreeOf</c>).
    /// </summary>
    [JsonRpcMethod("lilysharp/link/song", UseSingleObjectParameterDeserialization = true)]
    public Task<LinkSong> GetLinkSongAsync(LinkSongParams @params, CancellationToken token)
        => OffDispatch(() => GetLinkSong(@params), token);

    public LinkSong GetLinkSong(LinkSongParams @params)
    {
        if (ExportTreeOf(@params.TextDocument, @params.Path, out var tree, out _) is { } problem)
            return new LinkSong { Error = problem };
        RenderSpec? score;
        try { score = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName); }
        catch (Exception ex) { return new LinkSong { Error = ex.Message }; }
        // The book's path: where an expression map's `from` file is looked for (beside it, then the library).
        string? bookPath = @params.Path;
        if (bookPath == null && @params.TextDocument?.Uri is { } uri)
        {
            try { bookPath = FilePathOf(uri); }
            catch (Exception) { bookPath = null; }
        }
        return LinkSong.Of(tree, score, bookPath);
    }

    /// <summary>
    /// The mix a score is heard with, alone (owner's request 2026-11-28: a step key held on a
    /// mix row's value spins its number, and the mixer's fader must follow it): the same
    /// <see cref="ScorePlayback.MixOf"/> the playback's answer carries, without the export —
    /// a walk of the tree the preview renders from (its <c>using</c>s read, shared with the
    /// render: no parse of its own). The editor asks after each such step, one at a time.
    /// </summary>
    [JsonRpcMethod("lilysharp/mixHeard", UseSingleObjectParameterDeserialization = true)]
    public Task<PlaybackMix?> GetMixHeardAsync(MixHeardParams @params, CancellationToken token)
        => OffDispatch(() => GetMixHeard(@params), token);

    public PlaybackMix? GetMixHeard(MixHeardParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null)
            return null;
        var (tree, _) = ExpandUsings(doc, @params.TextDocument.Uri);
        var score = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName);
        return ScorePlayback.MixOf(tree, score, @params.MixName);
    }

    /// <summary>
    /// The note events of an arbitrary source — an AI candidate not applied yet, or the text it
    /// would replace (owner's request 2026-10-25: hear a candidate before accepting it). The
    /// <c>using</c>s resolve beside <see cref="PlaybackTextParams.Uri"/>, the document's own
    /// file. Read-only; nothing is opened.
    /// </summary>
    [JsonRpcMethod("lilysharp/playbackText", UseSingleObjectParameterDeserialization = true)]
    public Task<PlaybackResponse> GetPlaybackTextAsync(PlaybackTextParams @params, CancellationToken token)
        => OffDispatch(() => GetPlaybackText(@params), token);

    public PlaybackResponse GetPlaybackText(PlaybackTextParams @params)
    {
        string text = @params.Text ?? "";
        string basePath = FilePathOf(@params.Uri);
        var tree = ExpandUsings(text, SyntaxTree.Parse(text), basePath,
            IncludeFiles.Read).Tree;
        return ScorePlayback.Of(tree, @params.RenderName);
    }

    /// <summary>
    /// The words of the score the preview shows, on their notes in seconds — one voice per part a
    /// lyrics row sings — for the editor to have sung by a singing engine (docs/singing-design.md
    /// §4; <see cref="LilySharp.Core.Midi.SungVoices"/>). The same export and clock as
    /// <c>lilysharp/playback</c>, so the voice lands where the synth's notes do.
    /// </summary>
    [JsonRpcMethod("lilysharp/singerSlot", UseSingleObjectParameterDeserialization = true)]
    public Task<SingerSlotResponse> GetSingerSlotAsync(SingerSlotParams @params, CancellationToken token)
        => OffDispatch(() => GetSingerSlot(@params), token);

    /// <summary>The editor's question while a <c>singer "</c> is typed (session 1168): is the caret in
    /// one, and what language are the words it would sing? The engine's voices are the editor's to
    /// list; the words' language is read here.</summary>
    public SingerSlotResponse GetSingerSlot(SingerSlotParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null || SingerSlotAt(doc.Text, @params.Offset) is not { } slot)
            return new SingerSlotResponse();
        var (tree, _) = ExpandUsings(doc, @params.TextDocument.Uri);
        var root = tree.GetRoot();
        var languageOf = LilySharp.Core.Music.LyricLanguage.ReaderOf(root);
        string? track = slot.Part is { } part && LilySharp.Core.Music.LyricBindings.TracksOfPart(root, part) is [var own] ? own : slot.Track;
        // No words named yet: the file's language, or every voice where its lyrics differ.
        bool anyLanguage = track == null && slot.Language == null
            && root.DescendantNodes<LilySharp.Core.Syntax.LyricsBlockSyntax>().Select(b => languageOf(b.VoiceName)).Distinct(StringComparer.Ordinal).Count() > 1;
        return new SingerSlotResponse { InSlot = true, Language = LilySharp.Core.Music.LyricLanguage.CodeOf(slot.Language) ?? languageOf(track), AnyLanguage = anyLanguage, Gender = slot.Gender, Quoted = slot.Quoted };
    }

    [JsonRpcMethod("lilysharp/sung", UseSingleObjectParameterDeserialization = true)]
    public Task<SungResponse> GetSungAsync(SungParams @params, CancellationToken token)
        => OffDispatch(() => GetSung(@params), token);

    /// <summary>
    /// Every setting of how a voice sings that the document writes, with where it stands: the
    /// singer lines' <c>with …</c> and the notes' <c>@sing(…)</c>. What a voice TAKES is its
    /// engine's to say, so the editor asks the engine and marks what it does not take; this is
    /// only what is written.
    /// </summary>
    [JsonRpcMethod("lilysharp/singSettings", UseSingleObjectParameterDeserialization = true)]
    public Task<SingSettingsResponse> GetSingSettingsAsync(SingSettingsParams @params, CancellationToken token)
        => OffDispatch(() => GetSingSettings(@params), token);

    public SingSettingsResponse GetSingSettings(SingSettingsParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null)
            return new SingSettingsResponse();
        var root = doc.Tree.GetRoot();
        string text = doc.Text;
        var settings = new List<SingSettingDto>();
        var singers = new List<string?>();
        // A number's span takes its sign with it.
        int Signed(int start) => start > 0 && text[start - 1] == '-' ? start - 1 : start;
        foreach (var line in root.DescendantNodes<LilySharp.Core.Syntax.SingerDeclarationSyntax>())
        {
            if (line.ClauseToken == null)
                continue;
            if (!singers.Contains(line.Singer))
                singers.Add(line.Singer);
            foreach (var s in line.Settings)
                settings.Add(new SingSettingDto
                {
                    Name = s.Name, Start = s.NameToken.Span.Start, End = s.NameToken.Span.Start + s.Name.Length,
                    ValueStart = s.Number != null ? Signed(s.ValueToken.Span.Start) : s.ValueToken.Span.Start, ValueEnd = s.ValueToken.Span.End,
                    Number = s.Number, Word = s.Word, Singer = line.Singer,
                });
        }
        foreach (var mark in root.DescendantNodes<LilySharp.Core.Syntax.MusicMarkSyntax>())
        {
            if (LilySharp.Core.Semantics.AnnotationValues.SingWritten(mark) is not { } written)
                continue;
            foreach (var (s, name, value) in written)
                settings.Add(new SingSettingDto
                {
                    Name = s.Name, Start = name.Span.Start, End = name.Span.Start + s.Name.Length,
                    ValueStart = s.Number != null ? Signed(value.Span.Start) : value.Span.Start, ValueEnd = value.Span.End,
                    Number = s.Number, Word = s.Word, Arrives = s.Arrives, OnNote = true,
                });
        }
        return new SingSettingsResponse { Settings = [.. settings], Singers = [.. singers], Version = doc.Version };
    }

    /// <summary>The settings of a note's <c>@sing(…)</c> for the editor: the ones held from the
    /// note, or the ones arrived at; null with none.</summary>
    private static System.Collections.Generic.Dictionary<string, object>? SingDto(string? sing, bool arrives)
    {
        var some = LilySharp.Core.Semantics.AnnotationValues.SingOf(sing).Where(s => s.Arrives == arrives).ToList();
        return some.Count == 0 ? null : some.ToDictionary(s => s.Name, s => s.Number is { } number ? (object)number : s.Word ?? "");
    }

    /// <summary>Where the singer line that begins at <paramref name="start"/> ends: the end of
    /// its line of text, less a comment and the blanks before it.</summary>
    private static int EndOfSingerLine(string text, int start)
    {
        int end = text.IndexOfAny(['\r', '\n'], start);
        if (end < 0)
            end = text.Length;
        int comment = text.IndexOf("//", start, end - start, StringComparison.Ordinal);
        if (comment >= 0)
            end = comment;
        while (end > start && char.IsWhiteSpace(text[end - 1]))
            end--;
        return end;
    }

    public SungResponse GetSung(SungParams @params)
    {
        SyntaxTree tree;
        if (@params.Text is { } text)
        {
            // A text of its own (a candidate's Play, owner's request 2026-11-11): read as
            // lilysharp/playbackText reads it, so the voices land on the notes that answer gives.
            string basePath = FilePathOf(@params.TextDocument?.Uri);
            tree = ExpandUsings(text, SyntaxTree.Parse(text), basePath,
                IncludeFiles.Read).Tree;
        }
        // The open document, or a file on the disk the folder export names (session 1153).
        else if (ExportTreeOf(@params.TextDocument, @params.Path, out tree, out _) is { } problem)
            return new SungResponse { Error = problem };
        if (tree.HasErrors)
            return new SungResponse { Error = "Score has errors" };
        try
        {
            var score = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName);
            var root = tree.GetRoot();
            // Every singable lyrics of the file (AllLyrics, session 1163): the score's rows, and
            // for each lyrics track the score does not place, a row singing the track's default
            // part — over that part's melody, which the export then sounds whether or not the score
            // shows it (MidiExporter.AllParts). One voice a part: a track never joins a part the score
            // already sings, whose words and singer are the score's (owner's report 2026-11-09,
            // session 1192: a verse written first took the place of the verse the score named).
            var spec = score;
            // Which parts the score shown sings itself (its rows and the singers no staff shows).
            var shownSounds = score != null ? LilySharp.Core.Svg.Collector.SungStaves.Of(root, score) : null;
            var inScore = shownSounds != null ? new HashSet<string>(shownSounds.Sung, StringComparer.Ordinal) : null;
            // Every singer line the shown score does not sing, for the practice menu to switch on:
            // sung unseen, marked as not the score's own (docs/lyrics-singer-design.md §7).
            if (@params.AllLyrics && score != null)
            {
                var hidden = score.HiddenStaves.IsDefault ? [] : score.HiddenStaves;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var line in LilySharp.Core.Music.LyricSinger.LinesFor(root, score))
                {
                    if (line.Part is not { } part || inScore!.Contains(part) || !seen.Add(part))
                        continue;
                    hidden = hidden.Add(new LilySharp.Core.Svg.Collector.HiddenStaffSpec(part, "voice"));
                }
                if (seen.Count > 0)
                    spec = score with { HiddenStaves = hidden };
            }
            var midi = new LilySharp.Core.Midi.MidiExporter { Form = spec?.Form, Score = spec, AllParts = @params.AllLyrics && spec != null }.Export(tree);
            var voices = LilySharp.Core.Midi.SungVoices.Read(midi, LilySharp.Core.Midi.MidiClock.SecondsOf(midi));
            var names = LilySharp.Core.Music.LyricSinger.NamesReaderOf(tree.GetRoot(), spec);
            // Where each voice's singer line stands, and its first syllable that is not kana: the
            // places the editor's warnings are put at (owner, 2026-11-13).
            var lineOf = LilySharp.Core.Music.LyricSinger.LineReaderOf(tree.GetRoot(), spec);
            var asked = LilySharp.Core.Audio.SingerPlan.AskedOf(voices, null, v => lineOf(v.Track, v.Part, v.Line),
                tree.Text, LilySharp.Core.Editing.SingerParts.MadeFrom(tree.Text));
            string? PlaceOf(LilySharp.Core.Midi.SungVoice v)
                => v.WarningAt is { } at ? LilySharp.Core.Audio.SingerFailure.PlaceOf(tree.GetRoot(), tree.Text, at) : null;
            return new SungResponse
            {
                Voices = voices.Select((v, i) => new SungVoiceDto
                {
                    Part = v.Part,
                    Key = v.Key ?? v.Part,
                    Language = v.Language,
                    Warnings = v.Warnings.Select(w => LilySharp.Core.Audio.SingerFailure.WithPlace(w, PlaceOf(v))).ToArray(),
                    SingerStart = asked[i].Position >= 0 ? asked[i].Position : null,
                    SingerEnd = asked[i] is { Position: >= 0, Text: { } } ? EndOfSingerLine(tree.Text, asked[i].Position) : null,
                    WarningAt = v.WarningAt,
                    WarningPlace = PlaceOf(v),
                    InScore = inScore == null || inScore.Contains(v.Part),
                    Singer = v.Singer,
                    Name = names(v.Track, v.Part, v.Line),
                    Gender = v.Gender,
                    Track = v.Track,
                    Sing = v.Sing?.ToDictionary(p => p.Key, p => p.Value.Number is { } number ? (object)number : p.Value.Word ?? ""),
                    Notes = v.Notes.Select(n => new SungNoteDto
                    {
                        T = n.Start, D = n.Duration, P = n.Pitch, L = n.Lyric, M = n.Melisma, B = n.Breath, S = n.SourcePos, V = n.Level, E = n.LevelEnd, I = n.Inhale, H = n.Hyphen, Vb = n.Vibrato, Vr = n.VibratoRate, Ph = n.Phonemes, Ex = n.Expressions, Bd = n.Bend?.Select(p => new[] { p.At, p.Cents }).ToArray(), Sg = SingDto(n.Sing, arrives: false), St = SingDto(n.Sing, arrives: true),
                    }).ToArray(),
                }).OrderByDescending(v => v.InScore).ToArray(),
                PrintedWords = shownSounds?.PrintedWords?.ToArray() ?? [],
            };
        }
        catch (Exception ex)
        {
            return new SungResponse { Error = ex.Message };
        }
    }

    /// <summary>
    /// The lowest and highest note of each part of the score the preview shows, and where each is
    /// written (owner's request 2026-10-25: check the parts' ranges; find a singer's top note) —
    /// read off the notes Play sounds (<see cref="LilySharp.Core.Midi.PartRanges"/>).
    /// </summary>
    [JsonRpcMethod("lilysharp/ranges", UseSingleObjectParameterDeserialization = true)]
    public Task<RangesResponse> GetRangesAsync(RangesParams @params, CancellationToken token)
        => OffDispatch(() => GetRanges(@params), token);

    public RangesResponse GetRanges(RangesParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null)
            return new RangesResponse { Error = DocumentNotFound };
        var (tree, _) = ExpandUsings(doc, @params.TextDocument.Uri);
        if (tree.HasErrors)
            return new RangesResponse { Error = "Score has errors" };
        try
        {
            var score = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName);
            var midi = new LilySharp.Core.Midi.MidiExporter { Form = score?.Form, Score = score }.Export(tree);
            static RangeEnd Dto(LilySharp.Core.Midi.RangeEnd e)
                => new() { Pitch = e.Pitch, Name = e.Name, Positions = e.Positions.ToArray() };
            int fifths = LilySharp.Core.Midi.PartRanges.KeyFifths(tree.GetRoot());
            return new RangesResponse
            {
                Parts = LilySharp.Core.Midi.PartRanges.Of(midi, doc.Text, fifths)
                    .Select(p => new PartRange
                    {
                        Name = p.Name, Low = Dto(p.Low), High = Dto(p.High),
                        Weights = p.Weights.ToArray(), TessituraLow = p.TessituraLow, TessituraHigh = p.TessituraHigh,
                        Tessitura = LilySharp.Core.Midi.PartRanges.SpelledFromPitch(p.TessituraLow, fifths) + "–"
                            + LilySharp.Core.Midi.PartRanges.SpelledFromPitch(p.TessituraHigh, fifths),
                    })
                    .ToArray(),
            };
        }
        catch (Exception ex)
        {
            return new RangesResponse { Error = ex.Message };
        }
    }

    /// <summary>
    /// The beats the preview's metronome clicks (owner's request 2026-10-25), in ticks: one per
    /// beat of the meter in force (its denominator's note) in every bar, the bar's first
    /// accented. The bars are where the bar lines stand as the music plays
    /// (<see cref="LilySharp.Core.Midi.MidiFile.BarTicks"/>), so a pickup keeps the accents on
    /// the bar lines (they had followed the meter from tick 0, a pickup's beat short): a first
    /// bar shorter than the meter is a pickup, its beats counted back from its bar line and none
    /// accented. Past the last bar line, the meter's bars to the last note's end.
    /// </summary>
    internal static List<(int Tick, bool Accent)> MetronomeBeats(LilySharp.Core.Midi.MidiFile midi, int tpq)
        => MetronomeBeats(midi, tpq, out _);

    /// <summary><see cref="MetronomeBeats(LilySharp.Core.Midi.MidiFile, int)"/>, and where the music's
    /// last bar ends (<paramref name="barEnd"/>, in ticks): its closing bar line when one stands after
    /// the last note's start — the beats stop there, a fermata's hold past it unclicked — else the end
    /// of the meter's bar the last note ends in. A loop's round ends at the bar line its stretch
    /// ends by (the preview's loop; owner's report 2026-10-25: a guessed bar past a fermata made a
    /// round a bar too long).</summary>
    internal static List<(int Tick, bool Accent)> MetronomeBeats(LilySharp.Core.Midi.MidiFile midi, int tpq, out int barEnd)
        => LilySharp.Core.Midi.MetronomeBeats.Of(midi, tpq, out barEnd);

    /// <summary>
    /// A line's volume and place written into the file's <c>mix</c> — the preview's fader and pan
    /// are the text's (docs/mix-engine-design.md §4.2). The edits are
    /// <see cref="LilySharp.Core.Editing.MixEditor"/>'s, in the document's own offsets.
    /// </summary>
    [JsonRpcMethod("lilysharp/mixEdit", UseSingleObjectParameterDeserialization = true)]
    public Task<MixEditResponse> MixEditAsync(MixEditParams @params, CancellationToken token)
        => OffDispatch(() => MixEdit(@params), token);

    public MixEditResponse MixEdit(MixEditParams @params)
    {
        var doc = _documentManager.GetDocument(@params.TextDocument.Uri);
        if (doc == null)
            return new MixEditResponse { Error = DocumentNotFound };
        try
        {
            // The tree the piece is played from (its `using`s read): the mix a score names may be
            // written in a file this one includes. The document's text is that tree's prefix, so
            // an edit inside it is the document's own — one past it is another file's.
            var (tree, _) = ExpandUsings(doc, @params.TextDocument.Uri);
            LilySharp.Core.Editing.MixEditor.Result result;
            switch (@params.Action)
            {
                case "use":
                    // The preview's "Use in This Score": the score shown names the mix heard.
                    var declared = RenderSpecParser.ChooseDeclared(tree, @params.RenderName);
                    result = LilySharp.Core.Editing.MixEditor.Use(tree, declared?.Declaration, declared?.Spec, @params.MixName);
                    break;
                case "save":
                    // "Save" / "Duplicate": what is heard now, written as a mix of a name of its own.
                    var shown = RenderSpecParser.ChooseDeclared(tree, @params.RenderName);
                    var strips = new List<KeyValuePair<LilySharp.Core.Semantics.MixLine, LilySharp.Core.Semantics.MixStrip>>();
                    foreach (var s in @params.Strips ?? [])
                        if (LilySharp.Core.Semantics.MixPlanReader.LineOf(s.Kind, s.Track) is { } of)
                            strips.Add(new(of, new LilySharp.Core.Semantics.MixStrip(s.Volume, s.Pan, s.On)));
                    result = LilySharp.Core.Editing.MixEditor.Save(tree, shown?.Declaration,
                        shown?.Spec ?? RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName), @params.MixName, strips);
                    break;
                case "switch":
                    // The mixer's buttons: lines turned on or off (null: as the score has them again).
                    var switches = new List<KeyValuePair<LilySharp.Core.Semantics.MixLine, bool?>>();
                    foreach (var s in @params.Strips ?? [])
                    {
                        if (LilySharp.Core.Semantics.MixPlanReader.LineOf(s.Kind, s.Track) is not { } switched)
                            return new MixEditResponse { Error = $"'{s.Kind}' is no line of a mix", Version = doc.Version };
                        switches.Add(new(switched, s.On));
                    }
                    result = LilySharp.Core.Editing.MixEditor.Switch(tree,
                        RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName), @params.MixName, switches);
                    break;
                default:
                    if (LilySharp.Core.Semantics.MixPlanReader.LineOf(@params.Kind, @params.Track) is not { } line)
                        return new MixEditResponse { Error = $"'{@params.Kind}' is no line of a mix", Version = doc.Version };
                    result = LilySharp.Core.Editing.MixEditor.Set(tree,
                        RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), @params.RenderName), @params.MixName, line, @params.Volume, @params.Pan);
                    break;
            }
            if (result.Error != null)
                return new MixEditResponse { Error = result.Error, Version = doc.Version };
            if (result.Edits.Any(e => e.End > doc.Text.Length))
                return new MixEditResponse { Error = "The mix is written in a file this one includes: change it there.", Version = doc.Version };
            return new MixEditResponse
            {
                Edits = [.. result.Edits.Select(e => new MixEditEdit { Start = e.Start, End = e.End, NewText = e.NewText })],
                Version = doc.Version,
                Name = result.Name,
                Used = result.Used,
            };
        }
        catch (Exception ex)
        {
            return new MixEditResponse { Error = ex.Message, Version = doc.Version };
        }
    }
}
