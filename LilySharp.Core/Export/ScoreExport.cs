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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LilySharp.Core.LilyPond;
using LilySharp.Core.Midi;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Pdf;
using LilySharp.Core.Png;
using LilySharp.Core.Rendering;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using LilySharp.Core.Vocaloid;

namespace LilySharp.Core.Export;

/// <summary>
/// The settings a door may choose for an export. Everything else — which score, which
/// form, which parts, which staves — is the score's own and is not a setting.
/// </summary>
public sealed class ExportOptions
{
    /// <summary>SVG: embed the music font, so the file stands alone
    /// (<c>lysc svg --no-embed-font</c> turns it off).</summary>
    public bool EmbedFont { get; init; } = true;

    /// <summary>PNG: pixels per SVG-baseline pixel; 2.0 is 192 DPI (<c>lysc png --scale</c>).</summary>
    public float PngScale { get; init; } = 2.0f;

    /// <summary>PNG: trim every page to its ink plus a small margin (<c>lysc png --crop</c>).</summary>
    public bool CropPng { get; init; }

    /// <summary>LilyPond: write the <c>\paper</c> block that pins the text faces
    /// (<c>lysc ly --pin-fonts</c>; the twin's help says when).</summary>
    public bool PinFonts { get; init; }

    /// <summary>SVG, PNG, PDF: paper values laid over the paper the file says
    /// (<c>lysc svg|png|pdf --set KEY=VALUE</c>; <see cref="Semantics.PaperOverrides"/>).</summary>
    public Semantics.PaperOverrides? PaperOverrides { get; init; }

    /// <summary>SVG, PNG, PDF: draw the editor's <c>@todo</c> marks — red rings and memos — as
    /// the preview shows them (<c>lysc svg|png|pdf --todo</c>).</summary>
    public bool TodoMarks { get; init; }

    /// <summary>WAV: the SoundFont 2 (<c>.sf2</c>) the score's MIDI is played through
    /// (<c>lysc wav --soundfont</c>). No font is bundled, so a WAV export without one fails.</summary>
    public string? SoundFont { get; init; }

    /// <summary>WAV: what sings the parts the score sings (<c>lysc wav --singer</c>;
    /// <see cref="Audio.CantoriaProgram"/>), their voices mixed into the file in the
    /// instrument's place where the score does not also play the part. Null: the instruments
    /// alone.</summary>
    public Audio.SingingEngine? Singer { get; init; }

    /// <summary>MIDI, WAV: the form to play instead of the score's own — the order of sections a
    /// caller asked for (<c>lysc midi|wav --order</c>; <see cref="SongReading.WithOrder"/>, whose
    /// tree is the one written).</summary>
    public FormDeclarationSyntax? PlayForm { get; init; }

    /// <summary>MIDI, WAV: beats a minute to start at instead of the song's own; a song that
    /// changes tempo keeps its proportions (<c>lysc midi|wav --tempo</c>; <see cref="SongReading.Retime"/>).</summary>
    public double? Tempo { get; init; }

    /// <summary>WAV: the editor's renderer to play the notes through (<see cref="Audio.NodeRender"/>;
    /// <c>lysc wav</c> where a Node.js and the script are found) — the preview's synth, a
    /// <c>.sf3</c> or a DLS bank read too, the file's <c>mix</c> applied. Null: the built-in synth
    /// (<see cref="Audio.WavRenderer"/>), a SoundFont 2 alone and no mix.</summary>
    public Audio.NodeRender? Renderer { get; init; }

    /// <summary>WAV, with <see cref="Renderer"/>: a named mix to hear in place of the score's own
    /// (<c>lysc wav --mix</c>; the preview's choice, docs/mix-engine-design.md §4.2). A name no
    /// mix of the file has is refused.</summary>
    public string? MixName { get; init; }

    /// <summary>LRC: stamp each syllable too, as karaoke players read it (<c>lysc lrc --syllables</c>). Off: the lines
    /// alone, a lyrics card any player shows (owner's decision 2026-12-03).</summary>
    public bool LrcEachSyllable { get; init; }

    /// <summary>LRC: the words to write, by <see cref="Lrc.Words.Key"/> (a part, or <c>PART/TRACK</c>); null:
    /// the first sung (<c>lysc lrc --words</c>, the editor's choice).</summary>
    public string? LrcWords { get; init; }

    /// <summary>LRC: the file's seconds for the score's (<see cref="Lrc.Timeline"/>): the editor's,
    /// for a chart on its recording's bars or the preview's speed. Null: the score's own.</summary>
    public IReadOnlyList<(double Score, double File)>? LrcTimeline { get; init; }

    public static ExportOptions Default { get; } = new();
}

/// <summary>
/// What one export wrote: the files (one, or one per page for a PNG of several pages),
/// the figures a console reports under them ("Tracks: 2"), and the exporter's warnings.
/// </summary>
public sealed record ExportResult(
    IReadOnlyList<string> Files,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Warnings);

/// <summary>
/// ONE HOME for writing a score to a file in any format — the command line
/// (<c>lysc svg|pdf|png|midi|xml|ly|vsqx|wav</c>), the preview's Export button and the
/// Explorer's batch export all come here with the score they chose, so the three doors
/// cannot drift apart.
/// </summary>
/// <remarks>
/// They did drift. Each door carried its own switch over the formats with its own
/// exporter settings: the Export button handed MIDI, MusicXML and the twin a null form
/// (the file's primary) while the command line's <c>--score</c> handed the score's own,
/// so a practice score whose form starts at section B exported a .mid that began with
/// section A (owner report, 2026-10-03); the button's PDF and PNG resolved a score name
/// without the fallback the SVG and the preview use; the button's SVG dropped font
/// embedding when the font folder was not found where the command line's embeds anyway.
/// A setting that is one door's alone lives in <see cref="ExportOptions"/>; a rule
/// that must be the same at every door lives here.
/// </remarks>
public static class ScoreExport
{
    /// <summary>The file extension each format writes, by the format's name
    /// (<c>lysc xml</c> is the command for <c>musicxml</c>).</summary>
    public static IReadOnlyDictionary<string, string> Extensions { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["svg"] = ".svg", ["png"] = ".png", ["pdf"] = ".pdf",
            ["midi"] = ".mid", ["musicxml"] = ".xml", ["vsqx"] = ".vsqx", ["ly"] = ".ly",
            ["wav"] = ".wav",
            // The piece's time for a DAW: tempo, meters, keys, section markers — no notes
            // (Midi.TempoMapForDaw; docs/daw-tempo-map-design.md).
            ["tempomap"] = ".tempo.mid",
            // …and as a REAPER script that writes it into the open project (Midi.ReaperTempoScript).
            ["reaper"] = ".reaper.lua",
            // The words with the second each line is sung (Export.Lrc).
            ["lrc"] = ".lrc",
        };

    /// <summary>The SVG options an export uses: the bundled font embedded as base64 so the
    /// file stands alone, or a bare reference to it when the caller asks for the smaller
    /// file. The combined (<c>\book</c>-like) SVG the command line stacks uses the same.</summary>
    public static SvgRenderOptions SvgOptions(bool embedFont, Semantics.PaperOverrides? paperSettings = null,
        Action<string>? layoutWarning = null, bool todoMarks = false)
        => embedFont
            ? new SvgRenderOptions { EmbedFont = true, FontDirectory = FontLocator.Find(), PaperOverrides = paperSettings, LayoutWarning = layoutWarning, EditorMarks = todoMarks }
            : new SvgRenderOptions { PaperOverrides = paperSettings, LayoutWarning = layoutWarning, EditorMarks = todoMarks };

    /// <summary>
    /// Writes <paramref name="score"/> (null: a file with no <c>score</c> block — its one
    /// picture, the primary form, every part) to <paramref name="outputPath"/> in
    /// <paramref name="format"/>, and says what was written.
    /// </summary>
    /// <remarks>
    /// The visual formats draw the score; MIDI, MusicXML and the LilyPond twin write ITS
    /// form — a .mid, a .musicxml and a .ly each hold one arrangement, and the arrangement a
    /// score names is the one it means (HANDOFF §3, 2026-08-17). MIDI also sounds only the
    /// parts the score shows (its spec), and the twin engraves the score's own staves (its
    /// declaration): two scores of one form differ only there.
    /// A PNG of several pages is one file per page, named as LilyPond names them
    /// (<see cref="PngPagePaths"/>).
    /// </remarks>
    public static ExportResult Write(
        SyntaxTree tree, string format, string outputPath,
        (RenderDeclarationSyntax Declaration, RenderSpec Spec)? score,
        ExportOptions? options = null)
    {
        options ??= ExportOptions.Default;
        var spec = score?.Spec;
        var form = spec?.Form;
        // What the visual formats' layout had to give up (LayoutWarnings — an over-full page).
        var layoutWarnings = new List<string>();
        switch (format)
        {
            case "svg":
                File.WriteAllText(outputPath, SvgGenerator.GenerateScore(tree, spec,
                    SvgOptions(options.EmbedFont, options.PaperOverrides, layoutWarnings.Add, options.TodoMarks)));
                return new ExportResult([outputPath], [], layoutWarnings);

            case "png":
            {
                var pngOptions = new PngRenderOptions
                {
                    Scale = options.PngScale, FontDirectory = FontLocator.Find(), PaperOverrides = options.PaperOverrides,
                    LayoutWarning = layoutWarnings.Add, EditorMarks = options.TodoMarks,
                };
                var rendered = PngGenerator.GenerateScorePages(tree, spec, pngOptions);
                var pages = options.CropPng
                    ? rendered.Select(p => PngGenerator.CropToContent(p)).ToList()
                    : rendered.ToList();
                var files = PngPagePaths(outputPath, pages.Count);
                for (int p = 0; p < pages.Count; p++)
                    File.WriteAllBytes(files[p], pages[p]);
                return new ExportResult(files,
                    ["Size: " + string.Join(", ", pages.Select(Kilobytes)), $"Scale: {options.PngScale:F1}x"],
                    layoutWarnings);
            }

            case "boxes":
            {
                var document = Rendering.Boxes.BoxesGenerator.GenerateDocument(tree, spec, options.PaperOverrides,
                    layoutWarnings.Add);
                var pages = document.Pages;
                File.WriteAllText(outputPath, Rendering.Boxes.BoxesGenerator.ToJson(document,
                    options.PaperOverrides?.StaffSpaceMm ?? Svg.Layout.LayoutOptions.DefaultStaffSpaceMm));
                return new ExportResult([outputPath],
                    [$"Pages: {pages.Count}", $"Symbols: {pages.Sum(p => p.Symbols.Count)}"], layoutWarnings);
            }

            case "pdf":
            {
                var bytes = PdfGenerator.GenerateScore(tree, spec, new PdfRenderOptions
                {
                    PaperOverrides = options.PaperOverrides, LayoutWarning = layoutWarnings.Add,
                    EditorMarks = options.TodoMarks,
                });
                File.WriteAllBytes(outputPath, bytes);
                return new ExportResult([outputPath], [$"Size: {Kilobytes(bytes)}"], layoutWarnings);
            }

            case "midi":
            {
                var exporter = new MidiExporter { Form = options.PlayForm ?? form, Score = spec };
                var midi = exporter.Export(tree);
                if (options.Tempo is { } midiTempo)
                    SongReading.Retime(midi, midiTempo);
                // The file's own shape: words on their part's track, one a note, as sung; a
                // singer's harmony as a track (MidiForFile). The preview plays `midi` as it is.
                midi = MidiForFile.Shape(midi, tree.GetRoot(), spec);
                midi.Save(outputPath);
                // A note the file writes outside MIDI's 128 keys is the one thing this
                // format loses that the page and the MusicXML keep — said in Warnings.
                return new ExportResult([outputPath],
                    [$"Tracks: {midi.Tracks.Count}", $"Notes: {midi.Tracks.Skip(1).Sum(t => t.Notes.Count)}"],
                    exporter.Warnings.ToList());
            }

            case "tempomap":
            case "reaper":
            {
                // The score's form as it plays — the same export as the .mid's — reduced to its time.
                var exporter = new MidiExporter { Form = options.PlayForm ?? form, Score = spec };
                var played = exporter.Export(tree);
                if (options.Tempo is { } mapTempo)
                    SongReading.Retime(played, mapTempo);
                var map = TempoMapForDaw.Of(played, tree.GetRoot(), spec);
                if (format == "reaper")
                {
                    string name = Path.GetFileName(outputPath);
                    if (name.EndsWith(".reaper.lua", StringComparison.OrdinalIgnoreCase)) name = name[..^".reaper.lua".Length];
                    // (UTF-8 without a byte-order mark: REAPER's Lua reads the bytes as they are)
                    File.WriteAllText(outputPath, ReaperTempoScript.Of(map, name), new System.Text.UTF8Encoding(false));
                }
                else
                    map.Save(outputPath);
                var track = map.Tracks[0];
                return new ExportResult([outputPath],
                    [$"Tempo changes: {track.TempoChanges.Count}", $"Meters: {track.TimeSignatures.Count}",
                     $"Markers: {track.Markers.Count}"],
                    exporter.Warnings.Where(w => !w.StartsWith("pitch out of MIDI range", StringComparison.Ordinal)).ToList());
            }

            case "wav" when options.Renderer is { } renderer:
                return WavByTheEditorsRenderer(tree, spec, form, outputPath, options, renderer);

            case "wav":
            {
                if (options.MixName != null)
                    throw new ArgumentException("a mix is applied by the editor's renderer, which needs Node.js");
                // The .mid export's own MIDI, played through the named font (Audio.WavRenderer).
                // No font is bundled, so every door names one: the command line's --soundfont,
                // the editor's playback font when it is a SoundFont 2, else the .sf2 it asks for.
                if (string.IsNullOrEmpty(options.SoundFont))
                    throw new ArgumentException("a WAV export needs a SoundFont 2 (.sf2)");
                if (Audio.WavRenderer.SoundFontProblem(options.SoundFont) is { } problem)
                    throw new InvalidDataException(problem);
                var exporter = new MidiExporter { Form = options.PlayForm ?? form, Score = spec };
                var midi = exporter.Export(tree);
                if (options.Tempo is { } wavTempo)
                    SongReading.Retime(midi, wavTempo);
                var notes = new List<string>();
                var warnings = exporter.Warnings.ToList();
                var voices = options.Singer != null ? SingTheSungParts(tree, spec, midi, options.Singer, notes, warnings) : null;
                Audio.WavRenderer.Rendered rendered;
                try
                {
                    using var stream = File.Create(outputPath);
                    rendered = Audio.WavRenderer.RenderWithVoices(midi, options.SoundFont, stream, voices: voices);
                }
                catch
                {
                    // No half-written file left where the user will look for the sound.
                    File.Delete(outputPath);
                    throw;
                }
                notes.Insert(0, $"Length: {rendered.Length:m\\:ss}");
                notes.Insert(1, $"Sound font: {Path.GetFileName(options.SoundFont)}");
                if (rendered.Preroll > 0)
                    notes.Add($"Voice lead: {rendered.Preroll:0.00} s (the first consonant before the beat; the instruments start after it)");
                return new ExportResult([outputPath], notes, warnings);
            }

            case "musicxml":
            {
                var xml = new MusicXmlExporter { Form = form, Score = spec };
                var (parts, measures) = xml.ExportToFile(tree, outputPath);
                return new ExportResult([outputPath], [$"Parts: {parts}", $"Measures: {measures}"], [.. xml.Warnings]);
            }

            case "lrc":
            {
                var all = Lrc.Of(tree, spec, options.PlayForm ?? form);
                if (all.Count == 0)
                    throw new ArgumentException("the score has no words to write");
                var words = options.LrcWords is { } asked
                    ? all.FirstOrDefault(w => w.Key == asked)
                        ?? throw new ArgumentException($"the score has no words '{asked}' (its words: {string.Join(", ", all.Select(w => w.Key))})")
                    : all[0];
                string? title = Editing.CompositionChecks.TitleOf(tree.Text) is { } t && !Editing.CompositionChecks.IsPlaceholderTitle(t) ? t : null;
                var timeline = options.LrcTimeline is { } points ? new Lrc.Timeline(points) : null;
                // (UTF-8 without a byte-order mark: what players read)
                File.WriteAllText(outputPath, Lrc.Write(words, options.LrcEachSyllable, timeline, title), new System.Text.UTF8Encoding(false));
                var notes = new List<string> { $"Words: {words.Label}", $"Lines: {words.Lines.Count(l => l.Syllables.Count > 0)}" };
                if (all.Count > 1)
                    notes.Add("Other words: " + string.Join(", ", all.Where(w => w != words).Select(w => w.Key)));
                return new ExportResult([outputPath], notes, []);
            }

            case "vsqx":
                // One arrangement, no form, no score: the first part carrying lyrics.
                new VsqxExporter().Export(tree).Save(outputPath);
                return Plain(outputPath);

            case "ly":
            {
                var exporter = new LilyPondExporter
                {
                    Form = form, Score = score?.Declaration, PinFonts = options.PinFonts,
                };
                File.WriteAllText(outputPath, exporter.Export(tree));
                return new ExportResult([outputPath], [], exporter.Warnings.ToList());
            }

            default:
                throw new ArgumentException($"Unknown format: {format}");
        }
    }

    /// <summary>
    /// A WAV as the editor's Export writes it with no preview open (docs/mix-engine-design.md
    /// §4.7): the score's notes as <see cref="Playback.ScorePlayback"/> lists them — the list the
    /// preview plays — handed with the file's mix and the sung voices to the editor's renderer
    /// (<see cref="Audio.NodeRender"/>), which sounds them through the preview's synth.
    /// </summary>
    /// <remarks>
    /// What the command line reshapes is reshaped here, before the list is read: the form played
    /// (<see cref="ExportOptions.PlayForm"/>), the tempo (<see cref="ExportOptions.Tempo"/>), and
    /// the notes of a part a voice sings in its instrument's place (<see cref="SingTheSungParts"/>).
    /// A voice's lead before the score's 0 moves the notes and the voices later together
    /// (<see cref="Audio.WavRenderer.PrerollOf"/>), so the first consonant is heard. The mixing —
    /// each line's volume and place, the score's as a whole, the file's level — is the renderer's:
    /// one implementation, the editor's.
    /// </remarks>
    private static ExportResult WavByTheEditorsRenderer(SyntaxTree tree, RenderSpec? spec, FormDeclarationSyntax? form,
        string outputPath, ExportOptions options, Audio.NodeRender renderer)
    {
        if (string.IsNullOrEmpty(options.SoundFont))
            throw new ArgumentException("a WAV export needs a sound font");
        if (Audio.NodeRender.SoundFontProblem(options.SoundFont) is { } problem)
            throw new InvalidDataException(problem);
        var root = tree.GetRoot();
        if (options.MixName is { } asked && asked != Semantics.MixPlanReader.DefaultChoice
            && !Semantics.MixPlanReader.Names(root).Contains(asked, StringComparer.Ordinal))
        {
            var names = Semantics.MixPlanReader.Names(root);
            throw new ArgumentException(names.Count > 0
                ? $"no mix is named '{asked}' (the file's: {string.Join(", ", names)})"
                : $"no mix is named '{asked}': the file names no mix");
        }

        var exporter = new MidiExporter { Form = options.PlayForm ?? form, Score = spec };
        var midi = exporter.Export(tree);
        if (options.Tempo is { } tempo)
            SongReading.Retime(midi, tempo);
        var notes = new List<string>();
        var warnings = exporter.Warnings.ToList();
        var mix = Semantics.MixPlanReader.Heard(root, spec, options.MixName);
        var voices = options.Singer != null
            ? SingTheSungParts(tree, spec, midi, options.Singer, notes, warnings,
                silent: v => mix.Of(new Semantics.MixLine(Semantics.MixLineKind.Voice, v.Part)).Gain <= 0
                    || mix.Of(Semantics.MixLine.Score).Gain <= 0)
            : [];
        double preroll = Audio.WavRenderer.PrerollOf(voices);

        var played = Playback.ScorePlayback.Of(tree, spec, soundingOnly: true, mixName: options.MixName, played: midi);
        if (played.Error != null)
            throw new InvalidOperationException(played.Error);
        var sounded = played.Notes ?? [];
        if (preroll > 0)
            foreach (var note in sounded)
                note.T += preroll;

        string voiceFolder = Path.Combine(Path.GetTempPath(), $"lysc-voices-{Guid.NewGuid():N}");
        try
        {
            var sung = new List<Audio.NodeRender.Voice>();
            if (voices.Count > 0)
                Directory.CreateDirectory(voiceFolder);
            foreach (var voice in voices)
            {
                string wav = Path.Combine(voiceFolder, $"voice{sung.Count}.wav");
                Audio.NodeRender.WriteVoice(voice.Sound, wav);
                sung.Add(new Audio.NodeRender.Voice(wav, voice.At + preroll, voice.Key ?? voice.Part));
            }
            renderer.Render(new Audio.NodeRender.Request(Path.GetFullPath(options.SoundFont), "wav",
                [new Audio.NodeRender.Job(Path.GetFullPath(outputPath), sounded, played.Parts ?? [], played.Mix, sung)]));
        }
        finally
        {
            if (Directory.Exists(voiceFolder))
                Directory.Delete(voiceFolder, recursive: true);
        }

        notes.Insert(0, $"Length: {Audio.NodeRender.LengthOf(outputPath):m\\:ss}");
        notes.Insert(1, $"Sound font: {Path.GetFileName(options.SoundFont)}");
        if (played.Mix is { Lines.Length: > 0 } heard)
            notes.Insert(2, $"Mix: {heard.Name ?? "unnamed"} ({heard.Lines.Length} {(heard.Lines.Length == 1 ? "line" : "lines")})");
        if (preroll > 0)
            notes.Add($"Voice lead: {preroll:0.00} s (the first consonant before the beat; the instruments start after it)");
        return new ExportResult([outputPath], notes, warnings);
    }

    /// <summary>
    /// The sung voices of a WAV export (<c>lysc wav --singer</c>), as the editor's export mixes
    /// them (docs/singing-design.md §5 "Export"): every part the score SINGS — a staff with its
    /// words under it (<see cref="SungStaves"/>) — is sung by <paramref name="singer"/> from the
    /// same export and clock the preview's voice uses (<see cref="SungVoices"/>,
    /// <see cref="MidiClock"/>); where the score does not also PLAY the part, its notes leave
    /// <paramref name="midi"/>, so the voice sounds in the instrument's place — one sound a staff
    /// (owner's decision 2026-11-08). A voice the engine cannot sing leaves the instrument in, and
    /// says why in <paramref name="warnings"/>; the voice's own warnings (syllables not kana) come
    /// along too. <paramref name="notes"/> gets one line per voice sung.
    /// </summary>
    /// <remarks>
    /// WHO SINGS is asked of the engine first, where it can say (<see cref="Audio.SingerPlan"/>,
    /// owner's decisions 2026-11-13): a line no installed voice can sing — Latin words, with no
    /// voice that sings Latin — is said once, in the plan's words, and is nobody's: the part's
    /// instrument plays there, for the whole part or for the sections only that line sings
    /// (<see cref="SungVoices.Unsung"/> reads the voices that DID sing). A voice the plan found
    /// and the engine then failed to sing is the warning it was, and its instrument plays too.
    /// No plan — the plan failed (said in a warning), or an engine that has none — and each voice
    /// is sent to the engine by the file's singer.
    /// </remarks>
    private static List<Audio.VoiceTrack> SingTheSungParts(SyntaxTree tree, RenderSpec? spec, MidiFile midi,
        Audio.SingingEngine singer, List<string> notes, List<string> warnings, Func<SungVoice, bool>? silent = null)
    {
        var tracks = new List<Audio.VoiceTrack>();
        // A voice the mix silences is not sung, and its part's instrument stays — as the editor's
        // export leaves it (exportPreview.ts singJobs: a voice at gain 0 is as switched off).
        var voices = SungVoicesOf(tree, spec, midi).Where(v => silent == null || !silent(v)).ToList();
        if (voices.Count == 0)
            return tracks;
        var shown = spec ?? RenderSpecParser.PlayedSpec(tree, null, null);
        var sounds = SungStaves.Of(tree.GetRoot(), shown!);
        var asked = Audio.SingerPlan.AskedOfScore(tree, spec, (singer as Audio.CantoriaProgram)?.Voice, midi);
        var (plan, planProblem) = Audio.SingerPlan.Ask(singer, asked);
        if (planProblem != null)
            warnings.Add(planProblem);
        var sang = new List<(SungVoice Voice, Audio.MonoAudio Sound, string Name)>();
        foreach (var voice in voices)
        {
            // Where the voice's first syllable that is not kana stands, said with the warning
            // and again when the engine then fails on the voice (Audio.SingerFailure).
            string? place = voice.WarningAt is { } at ? Audio.SingerFailure.PlaceOf(tree.GetRoot(), tree.Text, at) : null;
            foreach (var w in voice.Warnings)
                warnings.Add($"{voice.Part}: {Audio.SingerFailure.WithPlace(w, place)}");
            var (sound, error) = (default(Audio.MonoAudio), default(Audio.EngineSaid));
            Audio.SingingEngine sangBy = singer;
            string name = singer.Name;
            if (plan?.Of(voice) is { } planned)
            {
                string line = planned.Asked.Text ?? voice.Part;
                if (planned.Voice is not { } resolved)
                {
                    // Nobody installed sings it: said once, and the instrument stays.
                    string nobody = $"{line}: {Audio.SingerPlan.NotSung(planned.Reason)}";
                    if (!warnings.Contains(nobody))
                        warnings.Add(nobody);
                    continue;
                }
                if (planned.Note is { } note && !warnings.Contains($"{line}: {note}"))
                    warnings.Add($"{line}: {note}");
                sangBy = singer.WithVoice(resolved);
                (sound, error) = sangBy.Sing(voice, Audio.WavRenderer.DefaultSampleRate);
                name = resolved;
            }
            else
            {
                // No plan. The file's singer (Music.LyricSinger): a voice's own name is sung in, a
                // role is the editor's settings' to cast; a voice that cannot be had falls to the default.
                if (voice.Singer is { } named && named.Contains('/'))
                {
                    sangBy = singer.WithVoice(named);
                    (sound, error) = sangBy.Sing(voice, Audio.WavRenderer.DefaultSampleRate);
                    if (sound == null)
                        warnings.Add($"{voice.Part}: the singer \"{named}\" could not sing ({error?.Message}); singing with the default voice");
                }
                else if (voice.Singer is { } role)
                    warnings.Add($"{voice.Part}: the singer \"{role}\" is a role, which the command line does not cast; singing with the default voice");
                if (sound == null)
                {
                    sangBy = singer;
                    (sound, error) = sangBy.Sing(voice, Audio.WavRenderer.DefaultSampleRate);
                }
            }
            if (sound == null)
            {
                // WHICH line, WHAT happened, WHERE to look, and the engine's own words last
                // (owner, 2026-11-13: "alt is not sung (Failed to load phrase data)" said none).
                string who = voice.Key ?? voice.Part;
                if (asked.FirstOrDefault(a => a.Part == voice.Part && a.Key == (voice.Key ?? voice.Part)) is { Text: { } written, Position: >= 0 } ask)
                    who += $" ({written}, line {1 + tree.Text.AsSpan(0, Math.Min(ask.Position, tree.Text.Length)).Count('\n')})";
                // A syllable the voice has no sound for is the place to look, before the first one that is not kana.
                if (Audio.SingerFailure.UnsungAt(error, voice) is { } noSoundAt)
                    place = Audio.SingerFailure.PlaceOf(tree.GetRoot(), tree.Text, noSoundAt) ?? place;
                warnings.Add(Audio.SingerFailure.Sentence(who, error, place, voice));
                continue;
            }
            // A voice that sang, and had something to say of the score (a syllable its dictionary
            // has no entry for, left silent; a setting it does not take): each, with where the
            // first note it is about stands.
            foreach (var said in sangBy.Said)
            {
                string? saidPlace = Audio.SingerFailure.FirstAt(said, voice) is { } first
                    ? Audio.SingerFailure.PlaceOf(tree.GetRoot(), tree.Text, first) : null;
                warnings.Add($"{voice.Key ?? voice.Part}: {Audio.SingerFailure.WithPlace(said.Message, saidPlace)}");
            }
            sang.Add((voice, sound, name));
        }
        // Where none of a part's voices sings a section, its instrument stays (SungVoices.Unsung)
        // — of the voices that sang: a line nobody could sing leaves its sections to the instrument.
        var unsung = SungVoices.Unsung(midi, sang.Select(s => s.Voice).ToList(), MidiClock.SecondsOf(midi));
        foreach (var (voice, sound, name) in sang)
        {
            // The engine's WAV begins SungScoreJson.Lead before the score's 0 (the first consonant's room).
            tracks.Add(new Audio.VoiceTrack(voice.Part, sound, -Audio.SungScoreJson.Lead, voice.Key ?? voice.Part));
            bool played = sounds.Played.Contains(voice.Part, StringComparer.Ordinal);
            if (!played)
                foreach (var track in midi.Tracks)
                    track.Notes.RemoveAll(n => n.Part == voice.Part
                        && !(unsung.TryGetValue(voice.Part, out var free) && free.Any(r => n.StartTick >= r.From && n.StartTick < r.To)));
            notes.Add($"Voice: {name} sings {voice.Part} ({voice.Notes.Count} notes, {Math.Max(0, sound.Seconds - Audio.SungScoreJson.Lead):0.0} s)"
                + (played ? ", its instrument too" : ""));
        }
        return tracks;
    }

    /// <summary>
    /// The voices a score SINGS, as <see cref="SingTheSungParts"/> sings them and
    /// <c>lysc check --singer</c> asks after them: the sung voices of its export
    /// (<see cref="SungVoices.Read"/> of <paramref name="midi"/>) whose part the score sounds as
    /// a voice (<see cref="SungStaves"/>). A file with no score block has no staff with words
    /// under it: the preview sings nothing there (<c>lilysharp/playback</c> answers no Sung
    /// part), nor does this.
    /// </summary>
    public static IReadOnlyList<SungVoice> SungVoicesOf(SyntaxTree tree, RenderSpec? spec, MidiFile midi)
    {
        var shown = spec ?? RenderSpecParser.PlayedSpec(tree, null, null);
        if (shown == null)
            return [];
        var sounds = SungStaves.Of(tree.GetRoot(), shown);
        return SungVoices.Read(midi, MidiClock.SecondsOf(midi))
            .Where(v => sounds.Sung.Contains(v.Part, StringComparer.Ordinal)).ToList();
    }

    /// <summary>
    /// The files a PNG export of <paramref name="pageCount"/> pages writes: one page keeps
    /// <paramref name="outputPath"/>; several become <c>BASE-page1.png</c>,
    /// <c>BASE-page2.png</c>, … beside it, as LilyPond's PNG backend names them
    /// (LILYPOND-REF: scm/ps-to-png.scm — one file per page).
    /// </summary>
    public static IReadOnlyList<string> PngPagePaths(string outputPath, int pageCount)
    {
        if (pageCount <= 1)
            return [outputPath];
        string dir = Path.GetDirectoryName(outputPath) ?? "";
        string baseName = Path.GetFileNameWithoutExtension(outputPath);
        string ext = Path.GetExtension(outputPath);
        var names = new List<string>(pageCount);
        for (int p = 0; p < pageCount; p++)
            names.Add(Path.Combine(dir, $"{baseName}-page{p + 1}{ext}"));
        return names;
    }

    private static string Kilobytes(byte[] bytes) => $"{bytes.Length / 1024.0:F1} KB";

    private static ExportResult Plain(string path) => new([path], [], []);
}
