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
using System.Security.Cryptography;
using System.Text;
using LilySharp.Core.Midi;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Playback;

/// <summary>One part as a DAW's track hears it (docs/daw-link-design.md §4).</summary>
public sealed class LinkPart
{
    /// <summary>The part's name — a chord track's is <c>NAME (chords)</c>, as the playback names it.</summary>
    public string Name { get; set; } = "";
    /// <summary>The MIDI channel (0–15; 9 the kit) the .mid gives it — its <c>midiChannel</c> when it names one.</summary>
    public int Channel { get; set; }
    /// <summary>The General MIDI program (0–127) of its sound; null for drums alone.</summary>
    public int? Program { get; set; }
    /// <summary>A part the score sings (a voice may stand in for its instrument).</summary>
    public bool Sung { get; set; }
    /// <summary>False for a part the score does not sound (every part goes, as the preview can sound them all).</summary>
    public bool InScore { get; set; } = true;
    /// <summary>The track starts muted in the DAW: a part the score does not sound, unless the score's
    /// <c>mix</c> turns it <c>on</c>; a part its <c>mix</c> turns <c>off</c> (owner 2026-11-29: every part
    /// goes, muted as the score has it — the preview's own default).</summary>
    public bool Muted { get; set; }
    /// <summary>The part header's <c>sound "PLUGIN/SOUND"</c> (owner's decisions 2026-12-01): the VST3 sound
    /// Suonatore plays it with; null when it writes none.</summary>
    public string? Sound { get; set; }
    /// <summary>The expression map for its <c>sound</c> (<see cref="Semantics.ExpressionMaps.For"/>): how its dynamics are played and
    /// each technique's keyswitch; null with none — the notes' velocities alone, as before (owner's decisions 2026-12-01).</summary>
    public LinkExpression? Expression { get; set; }
    /// <summary>The dynamics as a curve, in quarter notes and 0–127, for a map that plays them on a controller
    /// (<c>dynamics cc N</c>): the standing level where it changes — a written mark, each step of a hairpin. Empty otherwise.</summary>
    public LinkLevel[] Dynamics { get; set; } = [];
    public LinkNote[] Notes { get; set; } = [];
    /// <summary>The sustain pedal: where it goes down (true) and up, in quarter notes.</summary>
    public LinkPedal[] Pedals { get; set; } = [];
}

/// <summary>A note at its place in quarter notes from the piece's start (repeats played out). <c>Sung</c>: a voice sings
/// it — its part has a singer, and a section the singer sings (<see cref="SungVoices.Unsung"/>): its instrument is silent
/// there once the voice is heard, as the preview plays it (owner's request 2026-12-01: Suonatore's own player sounds the
/// voice, as the mix has it). <c>Slot</c>: the sound of its part's expression map it is played with (<see cref="LinkPart.Expression"/>'s
/// <c>Slots</c>, by index — <see cref="Semantics.ExpressionMaps.SlotFor"/>); null for a part with no map, or a note no sound
/// fits. <c>Ch</c> is the sound's channel where it moves the notes.</summary>
public readonly record struct LinkNote(double Q, double Len, int Key, int Vel, int Ch, int Bend = 0, bool Sung = false, int? Slot = null);

/// <summary>A part's expression map as Suonatore plays it: <c>Dynamics</c> <c>"velocity"</c> or <c>"cc N"</c>, and its sounds.
/// <c>Problem</c>: what went wrong reading its <c>from</c> file (the block's own sounds are kept).</summary>
public sealed record LinkExpression(string Target, string Dynamics, LinkSlot[] Slots, string? Problem = null);

/// <summary>A sound of an expression map: its name, what calls it up — each a MIDI message [status, data1, data2] (0x90 a
/// keyswitch, 0xB0 a controller, 0xC0 a program change) — and the channel it moves the notes to (null: the part's).</summary>
public sealed record LinkSlot(string Name, int[][] Actions, int? Channel);

/// <summary>A point of a dynamics curve: the level (0–127) from <c>Q</c> on.</summary>
public readonly record struct LinkLevel(double Q, int Level);

public readonly record struct LinkPedal(double Q, bool Down);
public readonly record struct LinkTempo(double Q, double Bpm);
public readonly record struct LinkMeter(double Q, int Num, int Den);
public readonly record struct LinkMarker(double Q, string Name);

/// <summary>
/// The song a DAW plays from Lily# (docs/daw-link-design.md §4, owner's goal 2026-11-28 — DAW-led
/// playback): every part of the score as its notes at their places in quarter notes — the coordinate
/// Lily# and a DAW share — with the tempo map the DAW is made to run by (the same as the REAPER script
/// and the tempo-map .mid write: <see cref="TempoMapForDaw"/>), and a key that changes when that map
/// does. The notes, channels and sounds are the written .mid's (one <see cref="MidiExporter"/> export,
/// the score's form). The practice menu, the mutes and the file's <c>mix</c> are not in it: the DAW's
/// mixer and transport hold those (owner's decision 2026-11-29). LILYSHARP-OWN.
/// </summary>
public sealed class LinkSong
{
    public LinkPart[] Parts { get; set; } = [];
    public LinkTempo[] Tempo { get; set; } = [];
    public LinkMeter[] Meters { get; set; } = [];
    public LinkMarker[] Markers { get; set; } = [];
    /// <summary>Where the piece ends, in quarter notes.</summary>
    public double End { get; set; }
    /// <summary>A short key of the tempo map (its tempos and meters): the same map, the same key —
    /// what a plugin checks the DAW's tempo against without the whole map (§7).</summary>
    public string TempoKey { get; set; } = "";
    /// <summary>The score's mix, as the preview hears it (<see cref="ScorePlayback.MixOf"/>): each line's level, place and
    /// switch — a part's instrument, a chord track, a voice, the score as a whole. A DAW's own mixer is its own (§10.3);
    /// Suonatore's player, which has no mixer but this, plays by it (owner's request 2026-12-01).</summary>
    public PlaybackMixLine[] Mix { get; set; } = [];
    public string? Error { get; set; }

    /// <summary>The version of this shape a companion reads it by — the extension's exports carry it as
    /// <c>linkVersion</c> (editors/vscode/src/link.ts <c>LINK_VERSION</c>; <c>LinkVersionTests</c> keep the two
    /// one number), and <c>lysc link</c> writes it beside the song. Raised only when the shape changes
    /// incompatibly (docs/daw-link-design.md).</summary>
    public const int Version = 2;

    /// <summary>The song of <paramref name="score"/> (null: a file with no score — its primary form):
    /// the score's parts, then the file's others (<see cref="LinkPart.InScore"/> false), each muted or
    /// not as the score hears it (<see cref="LinkPart.Muted"/>).</summary>
    /// <param name="form">A form to play instead of the score's (<c>lysc link --order</c>: the asked order,
    /// written into the tree by <see cref="Export.SongReading.WithOrder"/>).</param>
    /// <param name="startTempo">Beats a minute to start at instead of the song's own; later changes keep
    /// their proportions (<see cref="Export.SongReading.Retime"/>, as <c>lysc wav --tempo</c>).</param>
    public static LinkSong Of(SyntaxTree tree, RenderSpec? score, string? bookPath = null,
        FormDeclarationSyntax? form = null, double? startTempo = null)
    {
        if (tree.HasErrors)
            return new LinkSong { Error = "Score has errors" };
        try
        {
            var played = form ?? score?.Form;
            var midi = new MidiExporter { Form = played, Score = score }.Export(tree);
            if (startTempo is { } bpm)
                Export.SongReading.Retime(midi, bpm);
            int tpq = midi.TicksPerQuarterNote;
            double Q(int tick) => Math.Round((double)tick / tpq, 9);
            var map = TempoMapForDaw.Of(midi, tree.GetRoot(), score).Tracks[0];

            var shown = score ?? RenderSpecParser.PlayedSpec(tree, null, null);
            var sung = shown != null
                ? Svg.Collector.SungStaves.Of(tree.GetRoot(), shown).Sung.ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            var tracks = midi.Tracks.Where(t => t.Notes.Count > 0).Select(t => (Track: t, InScore: true)).ToList();
            if (score != null)
            {
                var all = new MidiExporter { Form = played, Score = score, AllParts = true }.Export(tree);
                var names = tracks.Select(t => t.Track.Name).ToHashSet(StringComparer.Ordinal);
                tracks.AddRange(all.Tracks.Where(t => t.Notes.Count > 0 && !names.Contains(t.Name)).Select(t => (t, false)));
            }
            // The score's mix switches, by track name (a chord track's "NAME (chords)").
            var mix = ScorePlayback.MixOf(tree, score, null);
            var switches = mix.Lines
                .Where(l => l.Track != null && l.On != null && l.Kind is "part" or "chords")
                .GroupBy(l => l.Track!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Last().On!.Value, StringComparer.Ordinal);

            // Each part's `sound`, by its name — and a chord row's, by its track's (`NAME (chords)`: the row's sound at its
            // block's head, Semantics.ChordRowSettings, owner's decision 2026-12-03).
            var sounds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var decl in tree.GetNodes<PartDeclarationSyntax>())
                if (Semantics.PartHeaderDefaults.SoundOf(decl) is { } s)
                    sounds[decl.Name.Text] = s;
            foreach (var row in tree.GetRoot().DescendantNodes<ChordPartBlockSyntax>().Select(b => b.PartName).OfType<string>().Distinct(StringComparer.Ordinal))
                if (Semantics.ChordRowSettings.SoundOf(tree.GetRoot(), row) is { } s)
                    sounds[row + " (chords)"] = s;

            // The notes a voice sings: a part with a singer, outside the sections nobody sings (SungVoices.Unsung — the
            // preview's own rule; the score's export, where the voices are).
            var clock = MidiClock.SecondsOf(midi);
            var voices = SungVoices.Read(midi, t => clock(t));
            var voiced = voices.Select(v => v.Part).ToHashSet(StringComparer.Ordinal);
            var unsung = SungVoices.Unsung(midi, voices, t => clock(t));
            bool IsSung(string? part, int tick) => part != null && voiced.Contains(part)
                && !(unsung.TryGetValue(part, out var gaps) && gaps.Any(g => tick >= g.From && tick < g.To));

            // The expression maps (a book's own before its usings'), and what each note's written marks are.
            var maps = Semantics.ExpressionMaps.Of(tree.GetRoot());
            var techniques = maps.Count > 0 ? NoteTechniques.Of(tree.GetRoot()) : null;
            // A map's `from` file: looked for as a using's is, beside the book, then in the library.
            var withFiles = new Dictionary<Semantics.ExpressionMap, (Semantics.ExpressionMap Map, string? Problem)>();
            (Semantics.ExpressionMap Map, string? Problem) Full(Semantics.ExpressionMap map)
            {
                if (!withFiles.TryGetValue(map, out var full))
                {
                    var whole = Semantics.ExpressionMaps.WithFile(map, from =>
                    {
                        var path = bookPath != null ? Parser.UsingExpander.Resolve(from, bookPath) : (Path.IsPathRooted(from) && File.Exists(from) ? from : null);
                        try { return path != null ? File.ReadAllText(path) : null; }
                        catch (IOException) { return null; }
                    }, out var problem);
                    withFiles[map] = full = (whole, problem);
                }
                return full;
            }

            LinkPart PartOf(MidiTrack track, bool inScore)
            {
                string? sound = track.Name != null && sounds.TryGetValue(track.Name, out var s) ? s : null;
                var (map, mapProblem) = Semantics.ExpressionMaps.For(maps, sound) is { } written ? Full(written) : (null, null);
                var ordered = track.Notes.OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).ToList();
                var notes = new List<LinkNote>(ordered.Count);
                for (int i = 0; i < ordered.Count; i++)
                {
                    var n = ordered[i];
                    int end = n.StartTick + n.DurationTicks;
                    int? slot = null;
                    int channel = n.Channel;
                    if (map != null)
                    {
                        var marks = techniques!.At(n.SourcePos);
                        int found = Semantics.ExpressionMaps.SlotFor(map, marks.On, marks.Tech);
                        slot = found >= 0 ? found : null;
                        if (found >= 0 && map.Slots[found].Channel is int moved)
                            channel = moved;
                        // A tremolo the sound plays itself is one long note: the restrikes the .mid writes for it are joined.
                        if (found >= 0 && map.Slots[found].Techniques.Contains(Semantics.ExpressionMaps.Tremolo) && n.SourcePos >= 0)
                            for (int j = i + 1; j < ordered.Count; j++)
                            {
                                var m = ordered[j];
                                if (m.StartTick > end)
                                    break;
                                if (m.SourcePos == n.SourcePos && m.Pitch == n.Pitch && m.StartTick >= n.StartTick)
                                {
                                    end = Math.Max(end, m.StartTick + m.DurationTicks);
                                    ordered.RemoveAt(j--);
                                }
                            }
                    }
                    notes.Add(new LinkNote(Q(n.StartTick), Q(end - n.StartTick), n.Pitch, n.Velocity, channel, n.QuarterBend,
                        inScore && IsSung(track.Name, n.StartTick), slot));
                }
                var dynamics = new List<LinkLevel>();
                if (map != null && map.Dynamics.StartsWith("cc", StringComparison.Ordinal))
                    foreach (var n in ordered)
                    {
                        int level = Math.Clamp(n.Velocity - n.Accent, 1, 127);
                        if (dynamics.Count == 0 || (dynamics[^1].Level != level && Q(n.StartTick) > dynamics[^1].Q))
                            dynamics.Add(new LinkLevel(Q(n.StartTick), level));
                        else if (dynamics[^1].Level != level)
                            dynamics[^1] = new LinkLevel(dynamics[^1].Q, level);
                    }
                return new LinkPart
                {
                    Name = track.Name ?? "",
                    Sound = sound,
                    Expression = map != null
                        ? new LinkExpression(map.Target, map.Dynamics,
                            [.. map.Slots.Select(sl => new LinkSlot(sl.Name, [.. sl.Actions.Select(a => new[] { a.Status, a.Data1, a.Data2 })], sl.Channel))],
                            mapProblem)
                        : null,
                    Dynamics = [.. dynamics],
                    Channel = track.Channel,
                    Program = track.Program,
                    Sung = track.Name != null && sung.Contains(track.Name),
                    InScore = inScore,
                    Muted = !(track.Name != null && switches.TryGetValue(track.Name, out var on) ? on : inScore),
                    Notes = [.. notes],
                    Pedals = [.. track.Pedals.Where(p => p.Controller == PedalChange.Sustain).OrderBy(p => p.Tick)
                        .Select(p => new LinkPedal(Q(p.Tick), p.Down))],
                };
            }
            var parts = tracks.Select(x => PartOf(x.Track, x.InScore)).ToList();
            // A part with no notes yet has no track (MidiExporter: nothing of it plays), but it is a part all the same: an
            // instrument is chosen for it before its notes are written (owner's report 2026-12-01: Suonatore had no
            // `part kit { clef percussion }` to load Groove Agent SE on). On its written channel, else the kit's for a
            // percussion clef, else the first.
            var listed = score?.SoundingPartNames.ToHashSet(StringComparer.Ordinal);
            foreach (var decl in tree.GetNodes<PartDeclarationSyntax>())
            {
                string name = decl.Name.Text;
                if (parts.Any(p => p.Name == name))
                    continue;
                var header = Semantics.PartHeaderDefaults.Read(decl);
                bool inScore = listed == null || listed.Contains(name);
                parts.Add(new LinkPart
                {
                    Name = name,
                    Sound = sounds.GetValueOrDefault(name),
                    Channel = header.MidiChannel ?? (header.ClefWord == "percussion" ? 9 : 0),
                    InScore = inScore,
                    Muted = !(switches.TryGetValue(name, out var on) ? on : inScore),
                });
            }

            var tempo = map.TempoChanges.OrderBy(t => t.Tick)
                .Select(t => new LinkTempo(Q(t.Tick), Math.Round(60_000_000.0 / Math.Max(1, t.MicrosecondsPerBeat), 6))).ToArray();
            var meters = map.TimeSignatures.OrderBy(m => m.Tick).Select(m => new LinkMeter(Q(m.Tick), m.Numerator, m.Denominator)).ToArray();
            return new LinkSong
            {
                Parts = [.. parts],
                Tempo = tempo,
                Meters = meters,
                Markers = [.. map.Markers.OrderBy(m => m.Tick).Select(m => new LinkMarker(Q(m.Tick), m.Text))],
                End = Q(midi.EndTick),
                TempoKey = KeyOf(tempo, meters),
                Mix = mix.Lines,
            };
        }
        catch (Exception ex)
        {
            return new LinkSong { Error = ex.Message };
        }
    }

    /// <summary>
    /// The song of the book at <paramref name="path"/> as <c>lysc link</c> gives it to a program that plays it
    /// without the editor (Suonatore's request 20, 2026-12-28: <c>suonatore render</c>): the book read as the
    /// editor's <c>song()</c> reads a file it does not have open — its <c>using</c>s, then the staves its singers
    /// need — and the score chosen as that does. Never throws: what went wrong is <see cref="Error"/>.
    /// </summary>
    /// <param name="score">One of the book's scores; null or "" for its default.</param>
    /// <param name="order">Section names to play instead of the score's own form (as <c>lysc wav --order</c>).</param>
    /// <param name="startTempo">Beats a minute to start at instead of the song's own (as <c>lysc wav --tempo</c>).</param>
    public static LinkSong FromFile(string path, string? score, IReadOnlyList<string>? order, double? startTempo)
    {
        string name = Path.GetFileName(path);
        try
        {
            if (!File.Exists(path))
                return new LinkSong { Error = $"There is no file {name}." };
            string source = File.ReadAllText(path);
            if (Parser.UsingExpander.HasUsings(source))
                source = Parser.UsingExpander.Expand(source, path, p => File.Exists(p) ? File.ReadAllText(p) : null, out _);
            var tree = SyntaxTree.Parse(source);
            if (Editing.SingerParts.Wanted(tree))
            {
                source = Editing.SingerParts.Expand(source, tree, out _);
                tree = SyntaxTree.Parse(source);
            }
            if (tree.Diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error) is { } error)
            {
                int line = 1 + source.AsSpan(0, Math.Min(error.Span.Start, source.Length)).Count('\n');
                return new LinkSong { Error = $"{name} has errors (line {line}: {error.Message}). Check it with lysc check first." };
            }

            FormDeclarationSyntax? form = null;
            if (order is not null)
            {
                if (Export.SongReading.WithOrder(source, tree, order, name, out string? orderError) is not { } ordered)
                    return new LinkSong { Error = orderError };
                (tree, form) = ordered;
            }

            // A score asked for by name is that one or an error (as `lysc notes` has it), not the default.
            var all = RenderSpecParser.FindAll(tree);
            if (!string.IsNullOrEmpty(score) && RenderSpecParser.FindByName(tree, score) is null)
                return new LinkSong
                {
                    Error = $"{name} has no score named '{score}'. It has: "
                        + string.Join(", ", all.Select(s => s.Name ?? "").Distinct().Select(s => s == "" ? "(the unnamed one)" : s)) + ".",
                };
            RenderSpec? spec;
            try { spec = RenderSpecParser.Choose(all, string.IsNullOrEmpty(score) ? null : score); }
            catch (Exception ex) { return new LinkSong { Error = ex.Message }; }
            return Of(tree, spec, path, form, startTempo);
        }
        catch (Exception ex)
        {
            return new LinkSong { Error = $"{name} could not be read: {ex.Message}" };
        }
    }

    /// <summary>The first 16 hex digits of the SHA-256 of the map written out — tempos to a
    /// thousandth of a beat a minute, places to a millionth of a quarter.</summary>
    internal static string KeyOf(IEnumerable<LinkTempo> tempo, IEnumerable<LinkMeter> meters)
    {
        var sb = new StringBuilder();
        foreach (var t in tempo) sb.Append(CultureInfo.InvariantCulture, $"t{t.Q:0.######}={t.Bpm:0.###};");
        foreach (var m in meters) sb.Append(CultureInfo.InvariantCulture, $"m{m.Q:0.######}={m.Num}/{m.Den};");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
    }
}
