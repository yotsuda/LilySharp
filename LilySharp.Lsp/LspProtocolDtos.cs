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

using LilySharp.Lsp.Protocol;

namespace LilySharp.Lsp;

// Request/response DTOs for the custom lilysharp/* LSP methods, moved out of
// LilySharpLanguageServer.cs (which also had ~190 dead trailing blank lines).

/// <summary>
/// Parameters for lilysharp/svg request.
/// </summary>
public class SvgParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    /// <summary>
    /// Optional render name to select which render block to use.
    /// If null, returns the first score render or default preview.
    /// </summary>
    public string? RenderName { get; set; }
    /// <summary>The client's clock (Unix ms) when it sent the request — same machine,
    /// so the server can say how long the request took to REACH its dispatch thread
    /// (<see cref="SvgTiming.ReceivedAfterMs"/>). Optional; older clients omit it.</summary>
    public long? ClientSentAt { get; set; }
    /// <summary>True when the client understands a page-wise answer
    /// (<see cref="SvgResponse.Pages"/>): the server then answers with pages instead of
    /// <see cref="SvgResponse.Svg"/> whenever the render went through the incremental
    /// session. Older clients omit it and get the one string.</summary>
    public bool PageDiff { get; set; }
    /// <summary>The <see cref="SvgPages.Version"/> of the picture the client's viewer
    /// holds, so the server can answer with only the pages that changed since it
    /// (<see cref="SvgPages.BaseVersion"/>); null (or a version the server no longer
    /// has) gets every page.</summary>
    public int? ShownVersion { get; set; }
}

/// <summary>
/// The preview's picture as pages (R13⒝, session 404): the frame around them
/// (<see cref="Head"/>/<see cref="Tail"/>) and one <see cref="SvgPageItem"/> per page.
/// With <see cref="BaseVersion"/> set, it is a DELTA against the picture of that version,
/// which the client said it holds (<see cref="SvgParams.ShownVersion"/>): a page that is
/// <c>same</c> carries no markup, a page that is <c>shifted</c> carries none either and
/// the viewer maps every <c>data-pos</c>/<c>data-alt</c> number of the page it holds through
/// <see cref="Window"/>, and only a <c>changed</c> page carries its markup. Without
/// <see cref="BaseVersion"/>, every page carries its markup. Joined
/// (<c>Head + markup… + Tail</c>) the pages are the document the one-string answer would
/// have carried. Measured on a 1000-bar book, the one string was 3.6–12 MB of JSON per
/// keystroke; one page is 200–700 KB, and a keystroke changes one.
/// </summary>
public class SvgPages
{
    /// <summary>Identifies this picture, for the client's next <see cref="SvgParams.ShownVersion"/>.
    /// Unique across every document and score of this server.</summary>
    public int Version { get; set; }
    /// <summary>The version this delta is against, or null for a full answer.</summary>
    public int? BaseVersion { get; set; }
    public string Head { get; set; } = "";
    public string Tail { get; set; } = "";
    /// <summary>The edit window the <c>shifted</c> pages' offsets moved by (present when any
    /// page is shifted): an offset below <see cref="SvgEditWindowDto.Prefix"/> is unchanged,
    /// one at or after <see cref="SvgEditWindowDto.SuffixStart"/> moves by
    /// <see cref="SvgEditWindowDto.Delta"/>.</summary>
    public SvgEditWindowDto? Window { get; set; }
    public SvgPageItem[] Items { get; set; } = [];
}

/// <summary>One page of <see cref="SvgPages"/>.</summary>
public class SvgPageItem
{
    /// <summary><c>same</c>, <c>shifted</c> or <c>changed</c> (see <see cref="SvgPages"/>).</summary>
    public string Change { get; set; } = "changed";
    /// <summary>The page's markup — from its <c>&lt;g class="page"</c> tag through its
    /// closing tag and the newline after it; present for a <c>changed</c> page and for every
    /// page of a full answer.</summary>
    public string? Markup { get; set; }
}

/// <summary>The edit window between two renders' source texts (see <see cref="SvgPages.Window"/>).</summary>
public class SvgEditWindowDto
{
    public int Prefix { get; set; }
    public int SuffixStart { get; set; }
    public int Delta { get; set; }
}

/// <summary>
/// Where one lilysharp/svg request spent its time on the server, so the client's
/// round-trip number can be split into transport, queueing and rendering. Added
/// 2026-09-04 (session 330) after a user log showed the same one-system edit answered
/// in 140 ms once and 3827 ms the next time, with the engine measured at ~100 ms
/// in-process: a stall, not a computation, and this is the instrument that says whose.
/// All durations in milliseconds.
/// </summary>
public class SvgTiming
{
    /// <summary>Client send → dispatch-thread receipt (transport + whatever the dispatch
    /// loop was doing). Null when the client sent no clock.</summary>
    public double? ReceivedAfterMs { get; set; }
    /// <summary>Dispatch-thread receipt → the thread-pool worker picking the request up.</summary>
    public double QueuedMs { get; set; }
    /// <summary>`using` expansion and render-block extraction.</summary>
    public double ExpandMs { get; set; }
    /// <summary>Waiting for the selection's render gate (a previous render of the same
    /// selection still running — a superseded request answers as soon as it gets the gate).</summary>
    public double LockWaitMs { get; set; }
    /// <summary>The incremental render itself (0 for a superseded request).</summary>
    public double RenderMs { get; set; }
    /// <summary>Receipt → response handed back to the RPC layer.</summary>
    public double TotalServerMs { get; set; }
    /// <summary>The server's clock (Unix ms) when the response was handed back, for the
    /// client to measure the return leg.</summary>
    public long ServerSentAt { get; set; }
    /// <summary>How long the most recent diagnostics run (the full semantic validation
    /// pass, off-thread, debounced) took — the other per-keystroke computation that
    /// shares the machine with the render.</summary>
    public double DiagnosticsLastMs { get; set; }
    /// <summary>How long the most recent didChange handler held the dispatch thread —
    /// the one synchronous handler a keystroke runs before the svg request can be read.</summary>
    public double LastDidChangeMs { get; set; }
    /// <summary>Thread-pool threads alive and work items still queued when the response
    /// was built — a saturated pool is a queue the render sat in.</summary>
    public int ThreadPoolThreads { get; set; }
    public long PendingWorkItems { get; set; }
}

/// <summary>
/// Response for lilysharp/svg request.
/// </summary>
public class SvgResponse
{
    /// <summary>The whole picture as one string — null when <see cref="Pages"/> carries it
    /// instead (a client that asked for <see cref="SvgParams.PageDiff"/> and a render that
    /// went through the incremental session), and on an error.</summary>
    public string? Svg { get; set; }
    /// <summary>The picture as pages (see <see cref="SvgPages"/>), for a client that asked
    /// for it; null when <see cref="Svg"/> carries it, and on an error.</summary>
    public SvgPages? Pages { get; set; }
    public string? Error { get; set; }
    /// <summary>Server-side timing of this request (see <see cref="SvgTiming"/>).</summary>
    public SvgTiming? Timing { get; set; }
    /// <summary>
    /// List of available render definitions in the document.
    /// </summary>
    public RenderInfo[]? Renders { get; set; }
    /// <summary>
    /// WHICH score this response drew — the <see cref="RenderInfo.Filename"/> of the
    /// entry the request resolved to, which is the requested one unless it names no
    /// score (a stale selection, a renamed block) and the first score was drawn
    /// instead. The picker shows this, so a selection that cannot be honoured is
    /// VISIBLE rather than a picture that silently stays on the first score. Null when
    /// the file declares no score at all.
    /// </summary>
    public string? SelectedRender { get; set; }
    /// <summary>
    /// True when a newer lilysharp/svg request for the same (document, render name)
    /// arrived while this one was queued: no render was performed, Svg and Error are
    /// both null, and the newer request's response carries the picture. The client
    /// drops this response instead of painting it.
    /// </summary>
    public bool Superseded { get; set; }
    /// <summary>The semitones the drawn score moves the music by — the file's top-level
    /// <c>transpose</c> and the score's own (owner's decision 2026-11-16): a recording beside the
    /// chart, made in its written key, is played moved by them.</summary>
    public int ChartTranspose { get; set; }
}

/// <summary>
/// Information about a render definition.
/// </summary>
public class RenderInfo
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";  // "score" or "audio"
    public string Filename { get; set; } = "";
}

/// <summary>Parameters for lilysharp/addChordTrack: the document, the score the preview shows
/// (<see cref="SvgParams.RenderName"/> — its parts are what the chords are read from: a score
/// of the melody's staff alone harmonizes the melody), and how rich the chosen chords are.</summary>
public class AddChordTrackParams : SvgParams
{
    /// <summary>How rich the chords chosen for a melody are: "plain", "standard" (the default) or "rich".</summary>
    public string? Richness { get; set; }
}

/// <summary>Result of lilysharp/addChordTrack: the edits that add the chords part
/// (empty/absent when <see cref="Error"/> explains why none were produced).</summary>
public class AddChordTrackResponse
{
    public ChordTrackEdit[]? Edits { get; set; }
    public string? Error { get; set; }
    /// <summary>An optional note shown to the user (e.g. that the layout was converted).</summary>
    public string? Info { get; set; }
}

/// <summary>A single insertion for the add-chord-track edit (0-based line/char).</summary>
public class ChordTrackEdit
{
    public int StartLine { get; set; }
    public int StartChar { get; set; }
    public int EndLine { get; set; }
    public int EndChar { get; set; }
    public string NewText { get; set; } = "";
}

/// <summary>
/// Parameters for the lilysharp/export request.
/// </summary>
public class ExportParams
{
    /// <summary>The open document to export. Null for a file that is not open in the
    /// editor — then <see cref="Path"/> names it. When both are given the document wins,
    /// so an unsaved edit is what gets written, as the preview shows it.</summary>
    public TextDocumentIdentifier? TextDocument { get; set; }
    /// <summary>Absolute path of a <c>.lys</c> on disk to export when it is not open
    /// (the Explorer's batch export). Read as the CLI reads it, <c>using</c> includes
    /// resolved against its own folder.</summary>
    public string? Path { get; set; }
    /// <summary>Output format: svg, png, pdf, midi, musicxml, vsqx, ly, wav, mp3 or mp4 (mp3 and
    /// mp4 only with <see cref="PlaybackOnly"/>: the editor encodes them).</summary>
    public string? Format { get; set; }
    /// <summary>Absolute path to write the exported file to (one score). Ignored when
    /// <see cref="All"/> is set.</summary>
    public string OutputPath { get; set; } = "";
    /// <summary>Score to export — drawn by the visual formats, and its FORM, parts and
    /// staves written by MIDI, MusicXML and the LilyPond twin; null = first/default
    /// score. Ignored when <see cref="All"/> is set.</summary>
    public string? RenderName { get; set; }
    /// <summary>Write EVERY score the file declares into <see cref="OutputDirectory"/>,
    /// named the way <c>lysc --all</c> names them (<c>RenderSpec.ResolveOutputStem</c>:
    /// the unnamed score takes the file's stem, every other appends its own name).</summary>
    public bool All { get; set; }
    /// <summary>The folder every file goes to under <see cref="All"/>; created if
    /// missing.</summary>
    public string? OutputDirectory { get; set; }
    /// <summary>Draw the <c>@todo</c> marks as the preview shows them, in an SVG, PNG or PDF
    /// (<c>lysc … --todo</c>; the editor's Export asks when the file has any).</summary>
    public bool TodoMarks { get; set; }
    /// <summary>The SoundFont 2 (<c>.sf2</c>) a WAV export plays the score through
    /// (<c>lysc wav --soundfont</c>). None is bundled, so the editor names one: its playback
    /// font when that is a SoundFont 2, else the one it asks for.</summary>
    public string? SoundFont { get; set; }
    /// <summary>A WAV the EDITOR renders (owner's request 2026-11-07: the exported sound is the
    /// preview's — its synth, spessasynth, and its font, a <c>.sf3</c> or a DLS bank included,
    /// which the server's MeltySynth cannot read). With <see cref="Format"/> <c>wav</c>, <c>mp3</c>
    /// or <c>mp4</c>, nothing is written and no font is asked for: <see cref="ExportResponse.Playbacks"/>
    /// carries each score's file and the notes the preview's Play would sound for it, with what the
    /// practice menu needs to play them as the preview does (owner's request 2026-11-07). The
    /// editor applies the menu, then asks a video's pictures of <c>lilysharp/videoFrames</c>.</summary>
    public bool PlaybackOnly { get; set; }
    /// <summary>With <see cref="PlaybackOnly"/>, for one score: the mix the preview is heard with
    /// in place of the score's own (<see cref="PlaybackParams.MixName"/>) — the file sounds as the
    /// preview does. Null: the score's own.</summary>
    public string? MixName { get; set; }
}

/// <summary>One WAV, MP3 or MP4 the editor writes: where it goes, and its score's notes as
/// <c>lilysharp/playback</c> gives them (<see cref="ExportParams.PlaybackOnly"/>).</summary>
public class PlaybackExport
{
    public string OutputPath { get; set; } = "";
    public PlaybackNote[] Notes { get; set; } = [];
    /// <summary>The notes' tracks by <see cref="PlaybackNote.N"/> — the practice menu silences a
    /// part by its name (<see cref="PlaybackResponse.Parts"/>).</summary>
    public string[] Parts { get; set; } = [];
    /// <summary>The parts the score does not sound, off unless the menu turned them on
    /// (<see cref="PlaybackResponse.Extra"/>).</summary>
    public string[] Extra { get; set; } = [];
    /// <summary>The parts the score sings and plays (<see cref="PlaybackResponse.Sung"/>): the
    /// editor mixes a sung part's voice into the file in its instrument's place.</summary>
    public string[] Sung { get; set; } = [];
    public string[] Played { get; set; } = [];
    /// <summary>The beats the metronome and the count-in click (<see cref="PlaybackResponse.Beats"/>).</summary>
    public PlaybackBeat[] Beats { get; set; } = [];
    /// <summary>Where the music's last bar ends (<see cref="PlaybackResponse.BarEnd"/>): with the
    /// beats, the score's bars that a recording beside the chart lines up with — the editor mixes
    /// the recording in as the preview plays it (docs/recording-design.md §7).</summary>
    public double BarEnd { get; set; }
    /// <summary>The names the score's rows show, top to bottom (<see cref="PlaybackResponse.Rows"/>).</summary>
    public string[] Rows { get; set; } = [];
    /// <summary>The mix the score sounds with (<see cref="PlaybackResponse.Mix"/>): the editor
    /// applies each line's volume and place to the file it renders, under the practice menu's
    /// faders (docs/mix-engine-design.md §4).</summary>
    public PlaybackMix? Mix { get; set; }
    /// <summary>The score's name, as <see cref="VideoFramesParams.Score"/> names it back for an
    /// MP4's pictures: "" for the unnamed score, null for a file that declares none.</summary>
    public string? Score { get; set; }
}

/// <summary>Parameters for lilysharp/videoFrames: the pictures of an MP4 the editor writes
/// (<c>LilySharp.Core.Export.ScoreVideo</c>), for the notes it will sound — the export's, under the
/// practice menu's tempo, parts and count-in (owner's request 2026-11-07).</summary>
public class VideoFramesParams
{
    /// <summary>The open document, as <see cref="ExportParams.TextDocument"/>.</summary>
    public TextDocumentIdentifier? TextDocument { get; set; }
    /// <summary>A file not open, as <see cref="ExportParams.Path"/>.</summary>
    public string? Path { get; set; }
    /// <summary>The score, as the export named it (<see cref="PlaybackExport.Score"/>).</summary>
    public string? Score { get; set; }
    /// <summary>The notes that sound: their onsets and lengths in seconds, their source offsets
    /// and printed copies (<see cref="PlaybackNote.T"/>, <c>D</c>, <c>S</c>, <c>O</c>).</summary>
    public PlaybackNote[] Notes { get; set; } = [];
    /// <summary>How long the sound runs, from its start.</summary>
    public double Seconds { get; set; }
}

/// <summary>Response for lilysharp/videoFrames.</summary>
public class VideoFramesResponse
{
    /// <summary>The ffmpeg concat list of the pictures, drawn into <see cref="WorkDirectory"/> —
    /// a new folder under the temp folder, which the editor deletes once the video is written.</summary>
    public string? Frames { get; set; }
    public string? WorkDirectory { get; set; }
    /// <summary>The seconds of still score before the music; the editor starts the sound that late.</summary>
    public double Lead { get; set; }
    public string[]? Warnings { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Response for the lilysharp/export request.
/// </summary>
public class ExportResponse
{
    public bool Success { get; set; }
    /// <summary>What was written: the one file (or, for a multi-page PNG, the folder
    /// joined with every page's name), or the output folder under <c>All</c>.</summary>
    public string? OutputPath { get; set; }
    /// <summary>Every file written, one path each — the batch export counts and
    /// logs these.</summary>
    public string[]? OutputPaths { get; set; }
    /// <summary>What the export left out or doubled, in words (a <c>.vsqx</c> holds
    /// one arrangement; two scores resolving to one file name).</summary>
    public string[]? Warnings { get; set; }
    /// <summary>Under <see cref="ExportParams.PlaybackOnly"/>: the WAVs or MP3s for the editor to
    /// render, one per file in <see cref="OutputPaths"/>, in the same order. Nothing is on the
    /// disk yet.</summary>
    public PlaybackExport[]? Playbacks { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for the lilysharp/playback request.</summary>
public class PlaybackParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    /// <summary>The score the preview is showing — the picker's value, resolved the way the
    /// drawing resolves it (<c>RenderSpecParser.Choose</c>: by name, else the first score).
    /// Null or empty = the first score. What plays is that score's form and its parts; until
    /// 2026-09-29 every part of the file sounded whichever score was picked.</summary>
    public string? RenderName { get; set; }
    /// <summary>True for a caller that reads the score's own notes alone — the header's length
    /// and its position while stopped, asked after every refresh of the preview: the parts the
    /// score leaves out (<see cref="PlaybackResponse.Extra"/>) are not listed, which spares the
    /// second export that finds them. The score's notes are the same either way.</summary>
    public bool SoundingOnly { get; set; }
    /// <summary>A named mix to hear in place of the score's own (the preview's choice,
    /// docs/mix-engine-design.md §4.2): <see cref="PlaybackResponse.Mix"/> is then that mix
    /// alone. Null or empty, or a name no mix has: the score's own.</summary>
    public string? MixName { get; set; }
}

/// <summary>Parameters for lilysharp/playbackText: a source to play that is no open document
/// (an AI candidate), the document it belongs to (its <c>using</c>s resolve beside it), and the
/// score, as <see cref="PlaybackParams.RenderName"/>.</summary>
public class PlaybackTextParams
{
    public string? Text { get; set; }
    public System.Uri? Uri { get; set; }
    public string? RenderName { get; set; }
}

/// <summary>Parameters for lilysharp/singSettings: the document.</summary>
public class SingSettingsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
}

/// <summary>
/// One setting of how a voice sings, where the document writes it (owner's decisions 2026-11-12):
/// on a singer line's <c>with</c> (<see cref="OnNote"/> false, with <see cref="Singer"/> as the
/// line names its voice) or in a note's <c>@sing(…)</c>. The editor asks the voice's engine what
/// it takes and marks what it does not: the server does not know the engines.
/// </summary>
public class SingSettingDto
{
    public string Name { get; set; } = "";
    /// <summary>The name's span, and the value's (a number's sign included).</summary>
    public int Start { get; set; }
    public int End { get; set; }
    public int ValueStart { get; set; }
    public int ValueEnd { get; set; }
    public double? Number { get; set; }
    public string? Word { get; set; }
    /// <summary><c>NAME to VALUE</c>: arrived at, gliding.</summary>
    public bool Arrives { get; set; }
    public bool OnNote { get; set; }
    /// <summary>A singer line's voice as written: a name, a gender, or null for the default voice.</summary>
    public string? Singer { get; set; }
}

public class SingSettingsResponse
{
    public SingSettingDto[] Settings { get; set; } = [];
    /// <summary>The voices the document's singer lines name, as written (null: the default voice).</summary>
    public string?[] Singers { get; set; } = [];
    public int Version { get; set; }
}

/// <summary>Parameters for lilysharp/sung: the score the preview shows, as
/// <see cref="PlaybackParams"/>.</summary>
public class SungParams
{
    /// <summary>The open document — or null with <see cref="Path"/> for a file not open (the
    /// folder export of session 1153 sings files the editor never opened), as
    /// <see cref="ExportParams"/> names them.</summary>
    public TextDocumentIdentifier? TextDocument { get; set; }
    public string? Path { get; set; }
    /// <summary>A text of its own to read instead of the document's — an AI candidate not applied
    /// yet (as <see cref="PlaybackTextParams.Text"/>); its <c>using</c>s resolve beside
    /// <see cref="TextDocument"/>'s file. Read-only; nothing is opened.</summary>
    public string? Text { get; set; }
    public string? RenderName { get; set; }
    /// <summary>True: every singable lyrics track of the FILE, not only the rows the score places
    /// (the practice menu lists them all, session 1163) — a track the score does not place is read
    /// as a row singing its default part, over the part's own melody; <see cref="SungVoiceDto.InScore"/>
    /// says which ones the score itself sings.</summary>
    public bool AllLyrics { get; set; }
}

/// <summary>One note a voice sings (docs/singing-design.md §3), in SECONDS: the syllable
/// <see cref="L"/> (null on a melisma), <see cref="M"/> a melisma carrying the previous syllable's
/// vowel on, <see cref="B"/> a breath after it, <see cref="S"/> the note's source offset as the
/// playback list carries it.</summary>
public class SungNoteDto
{
    public double T { get; set; }
    public double D { get; set; }
    public double P { get; set; }
    public string? L { get; set; }
    public bool M { get; set; }
    public bool B { get; set; }
    public int S { get; set; }
    /// <summary>The note's loudness as a factor on the sung audio, null for 1.</summary>
    public double? V { get; set; }
    /// <summary>The factor at the note's end, where a hairpin crosses it; null for <see cref="V"/>.</summary>
    public double? E { get; set; }
    /// <summary>An audible breath before the note right after it (<c>@breath</c>).</summary>
    public bool I { get; set; }
    /// <summary>The next syllable is of the same word (<c>Twin- kle</c>).</summary>
    public bool H { get; set; }
    /// <summary>A written vibrato (<c>@vibrato</c>, a trial): its swing each way in cents, and
    /// its swings a second, each null where not written.</summary>
    public double? Vb { get; set; }
    public double? Vr { get; set; }
    /// <summary>What an <c>@sing(…)</c> writes on the note: the settings held from it
    /// (<see cref="Sg"/>, a name its number or its word) and the ones arrived at with it
    /// (<see cref="St"/>, <c>NAME to VALUE</c>); each null where there is none.</summary>
    public System.Collections.Generic.Dictionary<string, object>? Sg { get; set; }
    public System.Collections.Generic.Dictionary<string, object>? St { get; set; }
    /// <summary>The voice's symbols the syllable is sung by, space-separated (<c>병[/pp.y.eo.NG/]</c>),
    /// null where none are written.</summary>
    public string? Ph { get; set; }
    /// <summary>What a scoop, a fall or a slide makes of the pitch: points of seconds from the
    /// note's start and cents (a trial; <c>SungVoices.Bend</c>), null where none is written.</summary>
    public double[][]? Bd { get; set; }
}

/// <summary>A part's words on its notes: what the editor hands a singing engine, with what the
/// engine will not sing said in <see cref="Warnings"/>.</summary>
public class SungVoiceDto
{
    public string Part { get; set; } = "";
    /// <summary>This voice among its part's: the part's name for the first, <c>part#2</c> and on for the rest.</summary>
    public string Key { get; set; } = "";
    public string Language { get; set; } = "ja";
    public SungNoteDto[] Notes { get; set; } = [];
    public string[] Warnings { get; set; } = [];
    /// <summary>Whether the score shown sings this part itself (its rows); false for a voice the
    /// file's other lyrics could sing (<see cref="SungParams.AllLyrics"/>), off until the menu turns it on.</summary>
    public bool InScore { get; set; } = true;
    /// <summary>Who the file says sings this voice, as written (a voice or a role), or null.</summary>
    public string? Singer { get; set; }
    /// <summary>The singer's OWN name (<c>singer carol female …</c>), or null for a line that gives none:
    /// what the practice menu calls the voice.</summary>
    public string? Name { get; set; }
    /// <summary>The gender of the engine's default voice for it: what the singer says, else the part.</summary>
    public string? Gender { get; set; }
    /// <summary>The name of the lyrics track it sings, or null.</summary>
    public string? Track { get; set; }
    /// <summary>How the voice sings, as its singer line's <c>with …</c> writes it: a name its
    /// number or its word, by the names the voice's engine takes; null where it sets nothing.</summary>
    public System.Collections.Generic.Dictionary<string, object>? Sing { get; set; }
    /// <summary>Where the voice's <c>singer</c> line is written, as source offsets (the keyword
    /// to the line's end), or null for a voice no line of the writer's asks for: where the editor
    /// says that the engine failed on it (owner, 2026-11-13: a warning in the Problems panel).</summary>
    public int? SingerStart { get; set; }
    /// <summary>The end of <see cref="SingerStart"/>'s line.</summary>
    public int? SingerEnd { get; set; }
    /// <summary>The source offset of the note under the first syllable <see cref="Warnings"/>
    /// speaks of (one that is not kana), or null.</summary>
    public int? WarningAt { get; set; }
    /// <summary><see cref="WarningAt"/> in words: its line, section and written bar
    /// (<c>LilySharp.Core.Audio.SingerFailure.PlaceOf</c>).</summary>
    public string? WarningPlace { get; set; }
}

/// <summary>Parameters for lilysharp/singerSlot: the caret in an open document.</summary>
public class SingerSlotParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
}

/// <summary>Whether the caret is between the quotes of a <c>singer "…"</c>, and the language tag of
/// the words that singer would sing: the editor offers the voices that can.</summary>
public class SingerSlotResponse
{
    public bool InSlot { get; set; }
    public string? Language { get; set; }
    /// <summary>No words are named yet and the file's lyrics are in several languages: every voice is offered.</summary>
    public bool AnyLanguage { get; set; }
    /// <summary>The <c>male</c> or <c>female</c> written before the name, or null.</summary>
    public string? Gender { get; set; }
    /// <summary>False before any quote (<c>singer |</c>): the name goes in with its quotes.</summary>
    public bool Quoted { get; set; }
}

/// <summary>Response for the lilysharp/sung request: one voice per part a lyrics row sings.</summary>
public class SungResponse
{
    public SungVoiceDto[]? Voices { get; set; }
    /// <summary>The parts with words in the score shown and no voice asked for them
    /// (<c>Svg.Collector.SungStaves.Sounds.PrintedWords</c>).</summary>
    public string[]? PrintedWords { get; set; }
    public string? Error { get; set; }
}

/// <summary>One playable note, in SECONDS (tempo map already applied).</summary>
public class PlaybackNote
{
    /// <summary>The <see cref="P"/> of an entry that is the sustain pedal changing on channel
    /// <see cref="C"/>, at <see cref="T"/>. It travels in the list as a metronome click does (no
    /// source position), so the practice tempo, a muted part, a loop and a count-in move it with
    /// the notes (docs/pedal-playback-design.md).</summary>
    public const double PedalPitch = -1;

    public double T { get; set; }   // onset (s)
    public double D { get; set; }   // duration (s)
    public double P { get; set; }   // MIDI pitch (fractional for quarter tones); PedalPitch = a pedal change, no note
    public int V { get; set; }      // velocity 0-127; of a pedal change, its value: 127 down, 0 up
    public int S { get; set; }      // source offset (-1 = none) for follow-along highlight
    public int O { get; set; }      // printed-copy ordinal of this onset among same-S copies
    public int I { get; set; }      // timbre family for the preview's fallback oscillator synth
    /// <summary>The MIDI channel (0-15) the .mid export plays the note on — the part's
    /// (<c>MidiExporter.SplitIntoPartTracks</c>); 9 is the GM drum channel. The preview's
    /// SoundFont synth plays the note on this channel, so a part keeps one sound.</summary>
    public int C { get; set; }
    /// <summary>The General MIDI program (0-127) of the note's channel — the part's
    /// <c>midiInstrument</c>, else its preset's default, else 0 (<c>MidiTrack.Program</c>);
    /// 0 on the drum channel, where the program is not read.</summary>
    public int G { get; set; }
    /// <summary>The note's track: its index in <see cref="PlaybackResponse.Parts"/> — what the
    /// preview's part switches mute it by (owner's request 2026-10-25).</summary>
    public int N { get; set; }
    /// <summary>Which stroke of its chord this is (<c>MidiNote.Strike</c>), in a chord row that
    /// plays a strokes part — what the preview's loop tells a later stroke from a repeat by.</summary>
    public int K { get; set; }
    /// <summary>A note of a SUNG part in a section none of its voices sings (a singer line's
    /// <c>in</c> left it to nobody): the part's instrument plays it, though the part is a voice
    /// (owner's decision 2026-11-12; <c>Midi.SungVoices.Unsung</c>). False everywhere else.</summary>
    public bool U { get; set; }
    /// <summary>A light, not a note: a `%` lit for the bars it sounds (<c>MidiNote.Percent</c>;
    /// owner's request 2026-11-16) — its <see cref="S"/> and <see cref="O"/> the mark's, its
    /// <see cref="T"/> and <see cref="D"/> the bars'. Nothing sounds it (<see cref="P"/> 0,
    /// <see cref="V"/> 0); the follow-along lights it, a video too.</summary>
    public bool L { get; set; }
    /// <summary>A light the editor's text shows and the score does not: a rest, lit in the text
    /// while it lasts (owner's request 2026-11-17; <c>MidiTrack.TextMarks</c>) — always with
    /// <see cref="L"/>. False everywhere else, and then not written.</summary>
    [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
    public bool E { get; set; }
    /// <summary>The bar the note is printed in, from 0 (a pickup is bar 0) as the page numbers its
    /// measures (<c>MidiNote.PrintedBar</c>): the preview's A-B repeat picks its bars by it
    /// (docs/ab-repeat-design.md). -1 where unknown (a pedal change).</summary>
    public int M { get; set; } = -1;
    /// <summary>Of a note a `%` sounds (its <see cref="S"/> and <see cref="O"/> are the mark's, so the
    /// mark lights): the source offset of the note it plays again. What the preview's loop and A-B
    /// repeat tell the bar's notes apart by — without it, every note of the bar after its pitch's
    /// first was taken for a repeat and dropped (owner's report 2026-11-17: only the first beat of
    /// a `%` bar sounded). Null everywhere else, and then not written.</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public int? Q { get; set; }
    /// <summary>WHO sings the note's section, in a sung part with several singer lines: the keys
    /// of the voices that sing there (<see cref="SungVoiceDto.Key"/>; <c>Midi.SungVoices.SungBy</c>).
    /// The editor, which knows what this machine can sing, plays on the instrument a section all
    /// of whose singers are missing while another line of the part sings (found 2026-11-13: it
    /// stayed silent). Null everywhere else — a part with one voice, an unsung section
    /// (<see cref="U"/>), a part that is played — and then not written.</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public string[]? W { get; set; }
}

/// <summary>One metronome beat: when (seconds) and whether it opens a bar.</summary>
public class PlaybackBeat
{
    public double T { get; set; }
    /// <summary>The bar's first beat, clicked louder.</summary>
    public bool A { get; set; }
}

/// <summary>One row of the mix a score sounds with (<c>Semantics.MixStrip</c>): a line and what
/// the file's <c>mix</c> sets of it. A setting not written is null and not sent.</summary>
public class PlaybackMixLine
{
    /// <summary><c>part</c>, <c>chords</c>, <c>voice</c>, <c>recording</c> or <c>master</c>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>The part or chord track as the row names it; empty for the recording and the master.</summary>
    public string Name { get; set; } = "";
    /// <summary>The line's name among <see cref="PlaybackResponse.Parts"/> — a part's own, a
    /// chord track's with <c> (chords)</c> after it — or, of a voice, the part it sings; null for
    /// the recording and the master.</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public string? Track { get; set; }
    /// <summary>The fader in dB (<c>MixPlan.MinDb</c>, silence, to <c>MixPlan.MaxDb</c>).</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public double? Volume { get; set; }
    /// <summary>The fader as a gain: 1 as written, 0 silent (<c>MixPlan.GainOf</c>).</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public double? Gain { get; set; }
    /// <summary>The place between the speakers: -1 left, 0 the middle, 1 right.</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public double? Pan { get; set; }
}

/// <summary>The mix a score sounds with, and the mixes the file names (docs/mix-engine-design.md §4).</summary>
public class PlaybackMix
{
    /// <summary>The named mix <see cref="Lines"/> was read from; null for the file's unnamed
    /// one (with the score's own rows over it), or none.</summary>
    public string? Name { get; set; }
    /// <summary>The named mix the SCORE asks for, whatever was asked to be heard
    /// (<see cref="PlaybackParams.MixName"/>); null when it names none.</summary>
    public string? Own { get; set; }
    /// <summary>The file's named mixes, in document order.</summary>
    public string[] Names { get; set; } = [];
    /// <summary>The rows, each line once, in the order first written.</summary>
    public PlaybackMixLine[] Lines { get; set; } = [];
}

/// <summary>lilysharp/mixEdit: a line's volume and place to write into the file's <c>mix</c>
/// (docs/mix-engine-design.md §4.2). A setting left null is not written.</summary>
public class MixEditParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    /// <summary>The score the preview shows (<see cref="PlaybackParams.RenderName"/>): its mix is the one written.</summary>
    public string? RenderName { get; set; }
    /// <summary>The named mix heard in place of the score's own (<see cref="PlaybackParams.MixName"/>): then that one is written.</summary>
    public string? MixName { get; set; }
    /// <summary>What is written: nothing or <c>set</c>, a line's settings (<see cref="Kind"/>,
    /// <see cref="Track"/>, <see cref="Volume"/>, <see cref="Pan"/>); <c>use</c>, the score's
    /// <c>mix</c> item naming <see cref="MixName"/> (the preview's "Use in This Score");
    /// <c>new</c>, a mix named <see cref="NewName"/> holding what is heard now.</summary>
    public string? Action { get; set; }
    /// <summary>The name of the mix <c>new</c> writes.</summary>
    public string? NewName { get; set; }
    /// <summary><c>part</c>, <c>chords</c>, <c>voice</c>, <c>recording</c> or <c>master</c>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>A part's line by its name among <see cref="PlaybackResponse.Parts"/> (a chord
    /// track's ends in <c> (chords)</c>), a voice's by the part it sings; none for the recording
    /// and the master.</summary>
    public string? Track { get; set; }
    /// <summary>The fader, in dB (<c>MixPlan.MinDb</c> to <c>MixPlan.MaxDb</c>; written to a tenth).</summary>
    public double? Volume { get; set; }
    /// <summary>The place: -1 left, 0 the middle, 1 right (written as 1-100 L or R, or C).</summary>
    public double? Pan { get; set; }
}

/// <summary>One edit of lilysharp/mixEdit: <see cref="NewText"/> in place of <c>[Start, End)</c>.</summary>
public class MixEditEdit
{
    public int Start { get; set; }
    public int End { get; set; }
    public string NewText { get; set; } = "";
}

/// <summary>The edits of lilysharp/mixEdit (<see cref="LilySharp.Core.Editing.MixEditor"/>) for
/// the document at <see cref="Version"/>, or why there are none.</summary>
public class MixEditResponse
{
    public MixEditEdit[] Edits { get; set; } = [];
    public string? Error { get; set; }
    public int Version { get; set; }
}

/// <summary>Response for the lilysharp/playback request.</summary>
public class PlaybackResponse
{
    /// <summary>The mix the score sounds with — the file's <c>mix</c> blocks as the score reads
    /// them, or the named one asked for (<see cref="PlaybackParams.MixName"/>). Its lines are
    /// the file's: a row of a part this score does not sound is among them, and names no track
    /// of <see cref="Parts"/>.</summary>
    public PlaybackMix? Mix { get; set; }
    public PlaybackNote[]? Notes { get; set; }
    /// <summary>What the editor's text lights while it plays besides the notes (owner's requests
    /// 2026-11-17): the rests, the form's section names and the syllables sung — each a light
    /// (<see cref="PlaybackNote.L"/>, <see cref="PlaybackNote.E"/>), in time order. Apart from
    /// <see cref="Notes"/>, which the exports and every reader of the notes take as they are; the
    /// editor puts them among the notes it plays, where the page's timing reaches them too.</summary>
    [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public PlaybackNote[]? Lights { get; set; }
    /// <summary>The name of each track the notes play on (<see cref="PlaybackNote.N"/>): a part's,
    /// a chord row's (<c>NAME (chords)</c>), in the export's track order.</summary>
    public string[]? Parts { get; set; }
    /// <summary>The names among <see cref="Parts"/> of the parts the score does NOT sound — the
    /// file's other parts in this score's form, appended after the score's tracks with their
    /// notes, for the practice menu to turn on; the editor plays them only when it does (owner's
    /// request 2026-11-08). Empty for a file with no score.</summary>
    public string[]? Extra { get; set; }
    /// <summary>The parts the score SINGS — a voice asked for, shown on a staff with a lyrics row under it that sings
    /// the part — and the parts it PLAYS — shown on a staff with no words under it; a part may be
    /// both, on two staves (<c>Svg.Collector.SungStaves</c>, owner's decision 2026-11-08). The
    /// editor lets a voice stand in for the instrument only where the part is sung and not
    /// played.</summary>
    public string[]? Sung { get; set; }
    public string[]? Played { get; set; }
    /// <summary>The beats a metronome clicks, in seconds: one per beat of the meter in force,
    /// the first of each bar accented.</summary>
    public PlaybackBeat[]? Beats { get; set; }
    /// <summary>The names the score's rows show, top to bottom — each staff's, tab's or chord row's
    /// part or track as written (a chord row folded onto the staff below it before that staff's part), each once — so
    /// that a list of the parts can go as the page does (Shosa's request 5: the stems' order,
    /// <c>lilysharp/playback</c>'s <see cref="Parts"/> being the tracks' own order). A chord
    /// track's playback name is this name with " (chords)" after it.</summary>
    public string[]? Rows { get; set; }
    /// <summary>Where the music's last bar ends, in seconds: its closing bar line, or the end of the
    /// meter's bar the last note ends in — the last of the bars a loop rounds to.</summary>
    public double BarEnd { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for the lilysharp/ranges request: the document and the score shown, as
/// <see cref="PlaybackParams"/>.</summary>
public class RangesParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string? RenderName { get; set; }
}

/// <summary>One end of a part's range: the pitch, its name, and every place it is written.</summary>
public class RangeEnd
{
    /// <summary>The sounding MIDI pitch (fractional for quarter tones).</summary>
    public double Pitch { get; set; }
    /// <summary>The pitch as a musician names it, spelled as written where it can be read
    /// (<c>B♭4</c>; C4 = middle C).</summary>
    public string Name { get; set; } = "";
    /// <summary>The source offsets of the notes at this pitch, in the order they sound, each once.</summary>
    public int[] Positions { get; set; } = [];
}

/// <summary>A part's lowest and highest note.</summary>
public class PartRange
{
    public string Name { get; set; } = "";
    public RangeEnd Low { get; set; } = null!;
    public RangeEnd High { get; set; } = null!;
    /// <summary>The share of the part's sounding time on each semitone, from <see cref="Low"/>'s
    /// (rounded down) to <see cref="High"/>'s, summing to 1 — the Range panel's chart.</summary>
    public double[] Weights { get; set; } = [];
    /// <summary>The tessitura's lowest and highest semitones (MIDI): the 10th and the 90th
    /// percentile of the sounding time.</summary>
    public int TessituraLow { get; set; }
    public int TessituraHigh { get; set; }
    /// <summary>The tessitura, named (<c>E4–D5</c>).</summary>
    public string Tessitura { get; set; } = "";
}

/// <summary>Response for the lilysharp/ranges request: each part that sounds pitches, in score
/// order — not the chord rows, not the drums.</summary>
public class RangesResponse
{
    public PartRange[]? Parts { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for the lilysharp/regroup request.</summary>
public class RegroupParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
}

/// <summary>Response for the lilysharp/regroup request: the rewritten source
/// plus which layout it went from / to (for a status message).</summary>
public class RegroupResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? FromGrouping { get; set; }
    public string? ToGrouping { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for the lilysharp/convertOctaves request: the document and the
/// octave mode to rewrite it into.</summary>
public class ConvertOctavesParams
{
    /// <summary>The open document to convert; unused when <see cref="Text"/> is given.</summary>
    public TextDocumentIdentifier? TextDocument { get; set; }
    /// <summary>A source held outside any editor, to convert instead of a document (a piece the AI
    /// composed, before it opens — owner's request 2026-10-27).</summary>
    public string? Text { get; set; }
    /// <summary>True for <c>octave absolute</c>, false for relative.</summary>
    public bool Absolute { get; set; }
    /// <summary>Take the parts' <c>octave N</c> out first, every note kept where it sounds
    /// (OctaveModeConverter.WithoutPartOctaves) — a composed piece's bass, written under
    /// <c>octave 4</c> by the pitches it sounds (owner's request 2026-10-28).</summary>
    public bool DropPartOctaves { get; set; }
    /// <summary>Take the top-level <c>pitch concert</c> out first, each part written as its player
    /// reads it and sounding as before (OctaveModeConverter.WithoutConcertPitch) — a composed piece
    /// is written at concert pitch (owner's request 2026-10-28). Best effort: a file it cannot be
    /// done for (a B♭ trumpet in it) keeps the line, and <c>Notes</c> on the response says why.</summary>
    public bool DropConcertPitch { get; set; }
}

/// <summary>Response for lilysharp/convertOctaves: the rewritten source and how many notes'
/// marks changed, or why the file was left alone.</summary>
public class ConvertOctavesResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public int ChangedNotes { get; set; }
    public string? Error { get; set; }
    /// <summary>What a best-effort step left as it was, and why (DropConcertPitch).</summary>
    public string? Notes { get; set; }
}

/// <summary>Parameters for lilysharp/chordVoicings: a chord symbol, a string instrument (or a tuning
/// word), a register's two ends as note names, and the part's sound (its <c>midiInstrument</c>; a
/// distorted one is answered power chords first) — each but the chord may be left out.</summary>
public class ChordVoicingsParams
{
    public string? Chord { get; set; }
    public string? Instrument { get; set; }
    public string? Low { get; set; }
    public string? High { get; set; }
    public int? Count { get; set; }
    public string? Sound { get; set; }
    /// <summary>A fretted instrument's strings to play, by number, 1 the highest ("1-4", "1,2,3").</summary>
    public string? Strings { get; set; }
    /// <summary>Several chords at once, a progression: one voicing each, the hand moving little
    /// between them (ChordVoicingFinder.DescribeProgression). <see cref="Chord"/> is then left out.</summary>
    public string[]? Chords { get; set; }
    /// <summary>Shapes without the chord's root, which the bass plays.</summary>
    public bool? OmitRoot { get; set; }
    /// <summary>The lowest fret a shape may press (no open string then); 0 or none for any.</summary>
    public int? FromFret { get; set; }
}

/// <summary>Response for lilysharp/chordVoicings: the voicings, as the AI reads them.</summary>
public class ChordVoicingsResponse
{
    public string Text { get; set; } = "";
}

/// <summary>Parameters for lilysharp/aiOctaves: a text, and which way — into absolute octaves
/// for the AI, or the AI's candidate back.</summary>
public class AiOctavesParams
{
    public string Text { get; set; } = "";
    public bool ToAbsolute { get; set; }
    /// <summary>Back only: the file as it was before the trip, whose <c>octave</c> lines the
    /// candidate gets back.</summary>
    public string Original { get; set; } = "";
}

/// <summary>One replacement of [Start, End) of the text the request was given.</summary>
public class TextChangeDto
{
    public int Start { get; set; }
    public int End { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Response for lilysharp/aiOctaves: the rewritten text (with, into absolute, the
/// changes that made it), or why the text was left as it is.</summary>
public class AiOctavesResponse
{
    public string? NewText { get; set; }
    public TextChangeDto[] Changes { get; set; } = System.Array.Empty<TextChangeDto>();
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/removeStringNumbers: the document.</summary>
public class RemoveStringNumbersParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
}

/// <summary>Response for lilysharp/removeStringNumbers: the text without its string numbers
/// and how many went, or why the file was left alone.</summary>
public class RemoveStringNumbersResponse
{
    public string? NewText { get; set; }
    public int Removed { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/shapeToNotes: the document and an offset on the item.</summary>
public class ShapeToNotesParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
}

/// <summary>Response for lilysharp/shapeToNotes: replace <c>[Start, End)</c> (source offsets)
/// with <see cref="Replacement"/>, or <see cref="Error"/> says why the item was left alone.</summary>
public class ShapeToNotesResponse
{
    public int Start { get; set; }
    public int End { get; set; }
    public string? Replacement { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/splitSections: the document, and optionally the section
/// to split (null: the first one some part subdivides) and the part to follow (null: the only
/// candidate, or the first of several that agree — otherwise the response asks).</summary>
public class SplitSectionsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string? Section { get; set; }
    public string? Reference { get; set; }
}

/// <summary>One way to follow: the parts that subdivide the section alike (the first is the
/// one to name as the reference) and how (<c>A 16 + B 121 bars</c>).</summary>
public class SplitSectionsChoice
{
    public string Part { get; set; } = "";
    public string Parts { get; set; } = "";
    public string Description { get; set; } = "";
}

/// <summary>Response for lilysharp/splitSections: the rewritten source and the plan to confirm,
/// or <see cref="Choices"/> when the parts to follow disagree, or why nothing was done.</summary>
public class SplitSectionsResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? Plan { get; set; }
    public string? Section { get; set; }
    public SplitSectionsChoice[]? Choices { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/extractPhrase: the caret (or a selection —
/// snapped outward to whole measures) and the name for the extracted phrase.
/// Offsets are 0-based character offsets into the document text.</summary>
public class ExtractPhraseParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int SelectionStart { get; set; }
    public int SelectionEnd { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>Response for lilysharp/extractPhrase: the rewritten source (the
/// refactoring is verified semantics-preserving server-side, or refused).</summary>
public class ExtractPhraseResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/guessSectionKey: the caret or selection (0-based
/// character offsets) naming the sections whose key to guess.</summary>
public class GuessSectionKeyParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int SelectionStart { get; set; }
    public int SelectionEnd { get; set; }
}

/// <summary>Response for lilysharp/guessSectionKey: one entry per section the selection
/// touches, or an <see cref="Error"/>.</summary>
public class GuessSectionKeyResponse
{
    public SectionKeyGuess[]? Sections { get; set; }
    public string? Error { get; set; }
}

/// <summary>One section's guesses, best first, and the key its source starts it in.</summary>
public class SectionKeyGuess
{
    public string Section { get; set; } = "";
    /// <summary>The key the source states at the section's start (<c>d major</c>), or null.</summary>
    public string? CurrentKey { get; set; }
    public KeyGuess[] Candidates { get; set; } = [];
}

/// <summary>One ranked key: <see cref="Key"/> as written after <c>key</c>, and its score.</summary>
public class KeyGuess
{
    public string Key { get; set; } = "";
    public double Score { get; set; }
}

/// <summary>Parameters for lilysharp/setSectionKey: write <see cref="Key"/>
/// (<c>d major</c>) as the key <see cref="Section"/> starts in.</summary>
public class SetSectionKeyParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string Section { get; set; } = "";
    public string Key { get; set; } = "";
}

/// <summary>Response for lilysharp/setSectionKey: the rewritten source, or an error.</summary>
public class SetSectionKeyResponse
{
    public string? NewText { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/harmonyPartChoices: the document, and where the caret is.</summary>
public class HarmonyPartChoicesParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
}

/// <summary>Response for lilysharp/harmonyPartChoices: the parts a harmony may be written of
/// (<see cref="Part"/> the one the caret is in, or null), the sections, and the names taken.</summary>
public class HarmonyPartChoicesResponse
{
    public string[] Parts { get; set; } = [];
    public string? Part { get; set; }
    public string[] Sections { get; set; } = [];
    public string[] Taken { get; set; } = [];
}

/// <summary>Parameters for lilysharp/harmonyPart (<c>LilySharp.Core.Editing.HarmonyPartWriter</c>):
/// write <see cref="Singer"/>'s notes out as a part — or, with no singer, a new part
/// <see cref="Name"/> of <see cref="From"/>'s notes <see cref="Interval"/> away along the key
/// (3 a third above, -6 a sixth below, 0 none) and <see cref="Octaves"/> octaves, in
/// <see cref="Sections"/> (all when null or empty).</summary>
public class HarmonyPartParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string? Singer { get; set; }
    public string? From { get; set; }
    public string? Name { get; set; }
    public int Interval { get; set; }
    public int Octaves { get; set; }
    public string[]? Sections { get; set; }
}

/// <summary>Response for lilysharp/harmonyPart: the rewritten source, or why nothing was written.</summary>
public class HarmonyPartResponse
{
    public string? NewText { get; set; }
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/planRespell and lilysharp/respellToKey: respell
/// <see cref="Section"/>'s notes to <see cref="Key"/> (<c>ges major</c>); for the latter,
/// only the changes whose id is in <see cref="Accepted"/> (all when null).</summary>
public class RespellParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string Section { get; set; } = "";
    public string Key { get; set; } = "";
    public string[]? Accepted { get; set; }
}

/// <summary>One planned respelling: <c>fis</c> → <c>ges</c> on <see cref="Count"/> notes.</summary>
public class RespellChange
{
    public string Id { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int Count { get; set; }
}

/// <summary>Response for lilysharp/planRespell.</summary>
public class PlanRespellResponse
{
    public RespellChange[] Changes { get; set; } = [];
}

/// <summary>Response for lilysharp/respellToKey: the rewritten source, or an error.</summary>
public class RespellToKeyResponse
{
    public string? NewText { get; set; }
    public string? Error { get; set; }
    public int Changed { get; set; }
}

/// <summary>Parameters for lilysharp/importMusicXml. A <see cref="FilePath"/> is
/// preferred (handles a binary <c>.mxl</c>); <see cref="XmlText"/> is the fallback
/// when only raw XML is on hand.</summary>
public class ImportMusicXmlParams
{
    public string? FilePath { get; set; }
    public string? XmlText { get; set; }
    /// <summary>Emit compact relative-octave notes instead of explicit absolute.</summary>
    public bool RelativeOctave { get; set; }
}

/// <summary>Response for lilysharp/importMusicXml: the generated Lily# source, the
/// import-report warnings (dropped/approximated constructs), and an error if the
/// file could not be read or parsed.</summary>
public class ImportMusicXmlResponse
{
    public string? Lys { get; set; }
    public string[] Warnings { get; set; } = System.Array.Empty<string>();
    public string? Error { get; set; }
    /// <summary>The pieces of a file that holds several (an ABC tune book), each written as a
    /// <c>.lys</c> of its own; null for a file that is one piece (<see cref="Lys"/>).
    /// <see cref="Lys"/> and <see cref="Warnings"/> are then the first piece's.</summary>
    public ImportedPieceDto[]? Pieces { get; set; }
}

/// <summary>One piece of an imported file: the file name it is written as (no <c>.lys</c>), its
/// title, its source (null when it could not be read, with <see cref="Error"/>) and its report.</summary>
public class ImportedPieceDto
{
    public string Name { get; set; } = "";
    public string? Title { get; set; }
    public string? Lys { get; set; }
    public string[] Warnings { get; set; } = System.Array.Empty<string>();
    public string? Error { get; set; }
}

// ============================================================
// AI collaborative editing (docs/ai-collab-design): the extension asks the
// server to validate a candidate BEFORE showing it, render it non-destructively,
// and describe the resolved musical facts of a selection so the model isn't blind.
// None of these mutate the open document.
// ============================================================

/// <summary>Parameters for lilysharp/checkCandidate: an arbitrary candidate source
/// string (typically the open document with the selection replaced by the model's
/// output). The candidate is parsed and validated in isolation — it does NOT touch
/// document state.</summary>
public class CheckCandidateParams
{
    /// <summary>The full candidate source text to validate.</summary>
    public string Text { get; set; } = "";
}

/// <summary>One diagnostic from validating a candidate: 0-based line/char (for the
/// editor) plus the absolute source offset/length (so the client can attribute an
/// error to the candidate's replaced span rather than a pre-existing one).</summary>
public class CandidateDiagnostic
{
    public int Line { get; set; }
    public int Char { get; set; }
    public int Offset { get; set; }
    public int Length { get; set; }
    public string Severity { get; set; } = "error";  // error | warning | info | hint
    public string Message { get; set; } = "";
    public string? Code { get; set; }
}

/// <summary>Response for lilysharp/checkCandidate: every parser + semantic
/// diagnostic, and <see cref="HasErrors"/> as a quick gate. The validate-and-
/// self-repair loop feeds <see cref="Diagnostics"/> back to the model on failure so
/// a broken candidate is never shown to the user.</summary>
public class CheckCandidateResponse
{
    public bool HasErrors { get; set; }
    public CandidateDiagnostic[] Diagnostics { get; set; } = System.Array.Empty<CandidateDiagnostic>();
}

/// <summary>Parameters for lilysharp/missingBarLines: a source, and the stretch of it — a line
/// edited beside the scan — to write its missing bar lines into.</summary>
public class MissingBarLinesParams
{
    public string Text { get; set; } = "";
    public int Start { get; set; }
    public int End { get; set; }
}

/// <summary>Response for lilysharp/missingBarLines: the stretch with its missing bar lines written,
/// or null when it has none to write.</summary>
public class MissingBarLinesResponse
{
    public string? Line { get; set; }
}

/// <summary>Parameters for lilysharp/completeText: a source held outside any editor (a line edited
/// beside the scan, spliced into its file), the caret's offset in it, and the character typed that
/// asks, if one did (as an LSP completion's trigger character).</summary>
public class CompleteTextParams
{
    public string Text { get; set; } = "";
    public int Offset { get; set; }
    public string? Trigger { get; set; }
}

/// <summary>Response for lilysharp/completeText: the completion's items, each made plain for a
/// text field — the text it puts in and the offsets it replaces in <see cref="CompleteTextParams.Text"/>.</summary>
public class CompleteTextResponse
{
    public List<CompleteTextItem> Items { get; set; } = [];
}

/// <summary>One item of lilysharp/completeText.</summary>
public class CompleteTextItem
{
    public string Label { get; set; } = "";
    public string? Detail { get; set; }
    public int? Kind { get; set; }
    /// <summary>What the field's filter and order go by (the item's filterText / sortText, else its label).</summary>
    public string Filter { get; set; } = "";
    public string Sort { get; set; } = "";
    /// <summary>The text put in — a snippet's placeholders written as their defaults.</summary>
    public string Insert { get; set; } = "";
    /// <summary>The offsets in the source the text replaces, [Start, End).</summary>
    public int Start { get; set; }
    public int End { get; set; }
    /// <summary>Where the caret goes in <see cref="Insert"/>: the snippet's first stop, else its end.</summary>
    public int Caret { get; set; }
    /// <summary>The item asks for the completion again once it is in (it ends where a choice follows).</summary>
    public bool Again { get; set; }
}

/// <summary>Response for lilysharp/compositionCheck (parameters: <see cref="CheckCandidateParams"/>):
/// what a new piece's notation leaves flat, one sentence each
/// (<see cref="LilySharp.Core.Editing.CompositionChecks"/>).</summary>
public class CompositionCheckResponse
{
    public string[] Findings { get; set; } = System.Array.Empty<string>();
    /// <summary>Those of <see cref="Findings"/> the review calls a mistake
    /// (<see cref="LilySharp.Core.Editing.ReviewNotes"/>): almost surely unintended, not a choice to weigh.</summary>
    public string[] Mistakes { get; set; } = System.Array.Empty<string>();
    /// <summary>Each part's range, one line each (<see cref="LilySharp.Core.Midi.PartRanges.Lines"/>):
    /// what the piece is, said beside what the check finds in it.</summary>
    public string[] Ranges { get; set; } = System.Array.Empty<string>();
}

/// <summary>Parameters for lilysharp/reviewScore.</summary>
public class ReviewScoreParams
{
    public string? Text { get; set; }
    /// <summary><c>beginner</c>, <c>intermediate</c> or <c>advanced</c>; given back in the report.</summary>
    public string? Audience { get; set; }
    /// <summary><c>key</c>, <c>rhythm</c>, <c>form</c>, <c>parts</c> or <c>notation</c>: the findings of that theme alone.</summary>
    public string? Focus { get; set; }
}

/// <summary>Response for lilysharp/reviewScore.</summary>
public class ReviewScoreResponse
{
    /// <summary>The report, one JSON document (<see cref="LilySharp.Core.Editing.ScoreReview"/>).</summary>
    public string Report { get; set; } = "";
}

/// <summary>Parameters for lilysharp/writePart: a score's text, the music to write into it by
/// place and the parts to add (<see cref="LilySharp.Core.Editing.PartWriter"/>).</summary>
public class WritePartParams
{
    public string? Text { get; set; }
    public WritePartItem[]? Write { get; set; }
    public WritePartNew[]? NewParts { get; set; }
}

/// <summary>Music for a part in a section: all of it, or the bars named.</summary>
public class WritePartItem
{
    public string? Part { get; set; }
    public string? Section { get; set; }
    public string? Bars { get; set; }
    public string? Music { get; set; }
    public string? Lyrics { get; set; }
}

/// <summary>A part the score does not have yet.</summary>
public class WritePartNew
{
    public string? Part { get; set; }
    public string? Title { get; set; }
    public string? Short { get; set; }
    public string? Body { get; set; }
    public string? After { get; set; }
    /// <summary>True: it stands before every other part.</summary>
    public bool First { get; set; }
    /// <summary>The head of the line that sings its words; null for none.</summary>
    public string? Singer { get; set; }
}

/// <summary>Response for lilysharp/writePart: the score with all of it placed, or what kept it.</summary>
public class WritePartResponse
{
    /// <summary>Null when a problem kept the text from being made.</summary>
    public string? Text { get; set; }
    public string[] Problems { get; set; } = System.Array.Empty<string>();
    public string[] Done { get; set; } = System.Array.Empty<string>();
}

/// <summary>Parameters for lilysharp/readChords: a score's text, the score of it to read (as the
/// preview picks it), and the parts to read — none for all.</summary>
public class ReadChordsParams
{
    public string? Text { get; set; }
    public string? RenderName { get; set; }
    public string[]? Parts { get; set; }
}

/// <summary>Response for lilysharp/readChords: the progression, as the AI reads it.</summary>
public class ReadChordsResponse
{
    public string Text { get; set; } = "";
}

/// <summary>Parameters for lilysharp/renderText: render an arbitrary candidate
/// source string to preview SVG without touching the open document (the "decide on
/// the score" preview of §3/§7 — an offscreen compile of the candidate).</summary>
public class RenderTextParams
{
    public string Text { get; set; } = "";
    /// <summary>Optional render/score name; null = first score / default preview.</summary>
    public string? RenderName { get; set; }
    /// <summary>True (the default, the AI panel's) draws the preview's interactive SVG —
    /// notehead hit-rects, labeled system groups. False draws a STATIC picture for a
    /// host that only shows it (a Markdown preview's lily# fence): the same layout, the
    /// fonts still left to the host page (OmitFontFace), none of the click targets.</summary>
    public bool Interactive { get; set; } = true;
    /// <summary>True for a Markdown lily# fence, which draws ONE picture and says which
    /// (owner decisions 2026-09-09 and 2026-09-10): exactly one <c>score { }</c> → that
    /// score; none, or two or more → refused with the reason. False (the default, the AI
    /// panel) keeps the file's rules: the first score, or the first part alone when there
    /// is none.</summary>
    public bool Fence { get; set; }
}

/// <summary>Parameters for lilysharp/factsForRange: the resolved musical facts of a
/// selection, so the model sees what the compiler sees (§5). The range is given as
/// absolute source character offsets into the open document.</summary>
public class FactsForRangeParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    /// <summary>Inclusive start offset (absolute character position) of the selection.</summary>
    public int Start { get; set; }
    /// <summary>Exclusive end offset (absolute character position) of the selection.</summary>
    public int End { get; set; }
}

/// <summary>Parameters for lilysharp/pitchesForText: the same facts as factsForRange, for a
/// source that is not an open document (an AI candidate before it is applied).</summary>
public class PitchesForTextParams
{
    public string? Text { get; set; }
    /// <summary>Inclusive start offset of the range whose pitches are wanted.</summary>
    public int Start { get; set; }
    /// <summary>Exclusive end offset.</summary>
    public int End { get; set; }
}

/// <summary>One note's resolved absolute pitch within the selection: the written
/// token (e.g. <c>c''</c>), its resolved absolute pitch (e.g. <c>C6</c>), and its
/// source offset. Mirrors <c>check --pitches</c>.</summary>
public class ResolvedPitchFact
{
    public int Offset { get; set; }
    public string Written { get; set; } = "";
    public string Resolved { get; set; } = "";
}

/// <summary>Response for lilysharp/factsForRange: the resolved absolute pitches
/// inside the selection (the highest-value "un-blindfold" fact), plus an error if the
/// document could not be resolved.</summary>
public class FactsForRangeResponse
{
    public ResolvedPitchFact[] Pitches { get; set; } = System.Array.Empty<ResolvedPitchFact>();
    public string? Error { get; set; }
}

/// <summary>Parameters for lilysharp/todos: the document whose <c>@todo</c> marks are listed.</summary>
public class TodosParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
}

/// <summary>One <c>@todo</c> of lilysharp/todos (LilySharp-Omr proposal C1). Offsets are
/// 0-based characters into the text of <see cref="TodosResponse.Version"/>.</summary>
public class TodoInfo
{
    /// <summary>The key (<c>@todo(o1203 …)</c>), or null.</summary>
    public string? Key { get; set; }
    /// <summary>The memo without its quotes, or null.</summary>
    public string? Memo { get; set; }
    /// <summary>Start of the <c>@todo</c> annotation (its <c>@</c>).</summary>
    public int Start { get; set; }
    /// <summary>End of the annotation (exclusive).</summary>
    public int End { get; set; }
    /// <summary>Start of the note, rest or chord the mark is on.</summary>
    public int HostStart { get; set; }
    /// <summary>End of that host, its annotations included (exclusive).</summary>
    public int HostEnd { get; set; }
    /// <summary>The bar number the page prints for the host's bar; null when no score plays it.</summary>
    public int? Measure { get; set; }
    /// <summary>The part whose staff draws the host; null with <see cref="Measure"/>.</summary>
    public string? Part { get; set; }
}

/// <summary>Parameters for lilysharp/placeAt: a caret, as a 0-based character offset.</summary>
public class PlaceAtParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
    /// <summary>Several carets at once (optional): answered in <see cref="PlaceAtResponse.Places"/>,
    /// in this order.</summary>
    public int[]? Offsets { get; set; }
}

/// <summary>lilysharp/spreadRepeatSigns: the document whose repeat signs are written in every
/// part (<see cref="Reverse"/> false) or taken back to the first part that writes each (true).</summary>
public class SpreadRepeatSignsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public bool Reverse { get; set; }
}

/// <summary>One edit of lilysharp/spreadRepeatSigns: <see cref="NewText"/> in place of
/// <c>[Start, End)</c>.</summary>
public class SpreadRepeatSignsEdit
{
    public int Start { get; set; }
    public int End { get; set; }
    public string NewText { get; set; } = "";
}

/// <summary>The edits of lilysharp/spreadRepeatSigns (<see cref="LilySharp.Core.Editing.RepeatSignSpreader"/>),
/// how many signs they write or take away, and the places that could not be written.</summary>
public class SpreadRepeatSignsResponse
{
    public SpreadRepeatSignsEdit[] Edits { get; set; } = [];
    public int Count { get; set; }
    public string[] Skipped { get; set; } = [];
    public int Version { get; set; }
}

/// <summary>lilysharp/sameBar: the caret whose bar is asked for.</summary>
public class SameBarParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
}

/// <summary>One other voice's copy of the bar (lilysharp/sameBar).</summary>
public class SameBarPlace
{
    /// <summary>The voice as a message names it: <c>part 'bass'</c>, <c>chords 'prog'</c>.</summary>
    public string Voice { get; set; } = "";
    /// <summary>Where its bar opens.</summary>
    public int Offset { get; set; }
}

/// <summary>The same bar in the other voices of the caret's section
/// (<see cref="LilySharp.Core.Editing.SameBarFinder"/>). <see cref="Section"/> is null when the
/// caret is in no section's music.</summary>
public class SameBarResponse
{
    public string? Section { get; set; }
    /// <summary>The caret's bar of its section, 1-based.</summary>
    public int Bar { get; set; }
    public string? Voice { get; set; }
    /// <summary>The other voices, in document order starting after the caret's own.</summary>
    public SameBarPlace[] Places { get; set; } = [];
    public int Version { get; set; }
}

/// <summary>lilysharp/voiceBars: the document whose voices' bars are asked for.</summary>
public class VoiceBarsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
}

/// <summary>A bar's text span; both -1 when the bar has no bar line of its voice's own around it.</summary>
public class BarSpan
{
    public int Start { get; set; }
    public int End { get; set; }
}

/// <summary>One voice of a section (lilysharp/voiceBars): the voice as a message names it
/// (<c>part 'bass'</c>, <c>chords 'prog'</c>) and its bars in order.</summary>
public class VoiceBarsInfo
{
    public string Section { get; set; } = "";
    public string Voice { get; set; } = "";
    public BarSpan[] Bars { get; set; } = [];
}

/// <summary>Response for lilysharp/voiceBars (<see cref="LilySharp.Core.Editing.SameBarFinder.AllBars"/>):
/// every voice of every section; <see cref="Voices"/> null when the document could not be read.</summary>
public class VoiceBarsResponse
{
    public VoiceBarsInfo[]? Voices { get; set; }
    public int Version { get; set; }
}

/// <summary>One answer of lilysharp/placeAt's <c>Offsets</c>.</summary>
public class PlaceInfo
{
    public int? Measure { get; set; }
    public string? Part { get; set; }
}

/// <summary>Response for lilysharp/placeAt: the bar number the page prints and the part of the
/// item at the caret, both null when its line writes none.</summary>
public class PlaceAtResponse
{
    public int? Measure { get; set; }
    public string? Part { get; set; }
    /// <summary>The answers for <see cref="PlaceAtParams.Offsets"/>, when given.</summary>
    public PlaceInfo[]? Places { get; set; }
    public int Version { get; set; }
}

/// <summary>Parameters for lilysharp/joinSections: the sections to join (two or more, in order),
/// or, without them, the selection whose sections are joined.</summary>
public class JoinSectionsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string[]? Sections { get; set; }
    public int Start { get; set; }
    public int End { get; set; }
}

/// <summary>Parameters for lilysharp/cutSection: the section and the bars before the cut, or, without
/// them, the caret that says where; and the new section's name (without it, the answer asks for one).</summary>
public class CutSectionParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public string? Section { get; set; }
    public int Bars { get; set; }
    public int Offset { get; set; }
    /// <summary>The offset is the end of a bar's text (the preview's right-click on its right): the cut is
    /// the bar line that follows it.</summary>
    public bool Snap { get; set; }
    public string? Name { get; set; }
}

/// <summary>Response for lilysharp/cutSection: the rewrite, or what the cut needs (a name: the
/// section, the bars and a free name to offer), or the refusal.</summary>
public class CutSectionResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? Plan { get; set; }
    public string? Error { get; set; }
    public string? Section { get; set; }
    public int Bars { get; set; }
    public string? Suggested { get; set; }
    public int Version { get; set; }
}

/// <summary>Parameters for lilysharp/joinBars: the selection whose chords-row bars are joined in
/// pairs, and the score the preview plays (null: the file's first), whose form the answer's
/// <see cref="JoinBarsResponse.Played"/> counts.</summary>
public class JoinBarsParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Start { get; set; }
    public int End { get; set; }
    public string? Score { get; set; }
}

/// <summary>Response for lilysharp/joinBars: the rewrite and its account, or the refusal; and, for
/// the file beside a chart, the first bar played of every pair joined (ascending, a pickup being
/// bar 0) — each <c>bars[n]</c> and <c>bars[n + 1]</c> become one.</summary>
public class JoinBarsResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? Plan { get; set; }
    public string? Error { get; set; }
    public int[]? Played { get; set; }
    /// <summary>How many bars the score played before the join.</summary>
    public int BarsPlayed { get; set; }
    public int Version { get; set; }
}

/// <summary>Response for lilysharp/joinSections.</summary>
public class JoinSectionsResponse
{
    public bool Success { get; set; }
    public string? NewText { get; set; }
    public string? Plan { get; set; }
    public string? Error { get; set; }
    /// <summary>The document version the rewrite is of.</summary>
    public int Version { get; set; }
}

/// <summary>Response for lilysharp/orMarks: every <c>@or</c>'s span in source order.</summary>
public class OrMarksResponse
{
    public StepSelection[] Marks { get; set; } = System.Array.Empty<StepSelection>();
    /// <summary>The document version the offsets index into.</summary>
    public int Version { get; set; }
    public string? Error { get; set; }
}

/// <summary>Response for lilysharp/todos: the marks in source order.</summary>
public class TodosResponse
{
    public TodoInfo[] Todos { get; set; } = System.Array.Empty<TodoInfo>();
    /// <summary>The document version the offsets index into.</summary>
    public int Version { get; set; }
    public string? Error { get; set; }
}

/// <summary>One selection of lilysharp/step, as 0-based character offsets into the document
/// text (<c>Start == End</c> is a caret).</summary>
public class StepSelection
{
    public int Start { get; set; }
    public int End { get; set; }
}

/// <summary>Parameters for lilysharp/step (Ctrl+Shift+Up / Down in the key, Ctrl+Shift+PageUp
/// / PageDown by an octave): every selection and the direction, +1 up or -1 down.</summary>
public class StepParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public StepSelection[] Selections { get; set; } = System.Array.Empty<StepSelection>();
    public int Direction { get; set; }
    /// <summary>lilysharp.editing.stretchChordShapes (owner's decision 2026-09-28): an
    /// <c>@chord</c> also steps through stretch shapes (fretted frets five apart). Optional;
    /// absent means false.</summary>
    public bool IncludeStretch { get; set; }
    /// <summary>The Ctrl+Shift+Up / Down pair (owner's decisions 2026-10-15/16): a note steps to
    /// the next tone of the key instead of by an octave mark (<c>NoteStepper.Step</c>; the
    /// name is from when it stepped a semitone). Optional; absent means false — the octave step, as
    /// every request before it.</summary>
    public bool Semitone { get; set; }
}

/// <summary>One replacement of <c>[Start, End)</c> (offsets into the text of
/// <see cref="StepResponse.Version"/>).</summary>
public class StepTextEdit
{
    public int Start { get; set; }
    public int End { get; set; }
    public string NewText { get; set; } = "";
}

/// <summary>
/// Response for lilysharp/step. <see cref="Fallback"/>: no selection was on anything
/// steppable, so the editor runs the key's own command (add a cursor above/below).
/// Otherwise the edits (applied as ONE undo step; empty when the step changed nothing), a
/// status-bar message, and what to sound afterwards: MIDI pitches from the compiler, the
/// preview synth's timbre family (PlaybackNote.I) and the General MIDI program the
/// SoundFont synth sounds them with (PlaybackNote.G; -1 when no part names one — the
/// preview then picks a program for the timbre family).
/// </summary>
public class StepResponse
{
    public bool Fallback { get; set; }
    public StepTextEdit[] Edits { get; set; } = System.Array.Empty<StepTextEdit>();
    public string? Message { get; set; }
    public int[] Pitches { get; set; } = System.Array.Empty<int>();
    public int Timbre { get; set; }
    public int Program { get; set; } = -1;
    /// <summary>The document version the edits are against; the client applies them only
    /// when its document is still that version.</summary>
    public int Version { get; set; }
    public string? Error { get; set; }
    /// <summary>"absolute" or "relative" when the step was on an <c>octave absolute</c> /
    /// <c>octave relative</c> (owner's decision 2026-10-17): the editor runs its Convert Octaves
    /// to Absolute / Relative command instead of applying edits (there are none), so every note
    /// keeps its pitch. Null otherwise.</summary>
    public string? ConvertOctaves { get; set; }
    /// <summary>Strike the pitches one after another in the order given, instead of together — a
    /// tuning's open strings (owner's request 2026-10-24, <c>NoteStepper.StepResult.Strum</c>).</summary>
    public bool Strum { get; set; }
    /// <summary>With <see cref="Strum"/>: each pitch stops as the next is struck, never ringing as a
    /// chord — a bass's strings (<c>NoteStepper.StepResult.Apart</c>).</summary>
    public bool Apart { get; set; }
    /// <summary>The velocity the pitches play at in the piece (1–127), or -1 for the audition's own —
    /// an <c>@or</c>'s rotation sounds the chord as its row plays it (<c>NoteStepper.StepResult.Velocity</c>).</summary>
    public int Velocity { get; set; } = -1;
    /// <summary>The playback part whose fader the preview puts on the pitches (a chords row's
    /// "NAME (chords)"), or null.</summary>
    public string? Part { get; set; }
    /// <summary>Play the bar the caret is in once the edits are applied (Play Current Measure, with
    /// the recording when one is beside the chart) instead of the pitches — an <c>@or</c>'s rotation by
    /// the octave pair (<c>NoteStepper.StepResult.PlayBar</c>).</summary>
    public bool PlayBar { get; set; }
}

/// <summary>Parameters for lilysharp/auditionAt: the caret as a 0-based character offset.</summary>
public class AuditionAtParams
{
    public TextDocumentIdentifier TextDocument { get; set; } = null!;
    public int Offset { get; set; }
    /// <summary>lilysharp.editing.stretchChordShapes, as <see cref="StepParams.IncludeStretch"/>.
    /// Optional; absent means false.</summary>
    public bool IncludeStretch { get; set; }
}

/// <summary>
/// Response for lilysharp/auditionAt: what the caret is on and what it sounds. <see cref="Key"/>
/// is the thing's start offset (-1: on nothing that sounds) — the client plays only when it
/// differs from the last one; <see cref="Kind"/> is note, member, chord or voicing.
/// </summary>
public class AuditionAtResponse
{
    public int Key { get; set; } = -1;
    public string? Kind { get; set; }
    public int[] Pitches { get; set; } = System.Array.Empty<int>();
    public int Timbre { get; set; }
    /// <summary>The General MIDI program, as <see cref="StepResponse.Program"/>.</summary>
    public int Program { get; set; } = -1;
    /// <summary>One after another, as <see cref="StepResponse.Strum"/>.</summary>
    public bool Strum { get; set; }
    /// <summary>Each stopping as the next sounds, as <see cref="StepResponse.Apart"/>.</summary>
    public bool Apart { get; set; }
    public int Version { get; set; }
}

/// <summary>Response for lilysharp/caretInfo (its parameters are <see cref="AuditionAtParams"/>'):
/// the one-line status of the setting under the caret, or a null <see cref="Text"/>.</summary>
public class CaretInfoResponse
{
    public string? Text { get; set; }
    public int Version { get; set; }
}
