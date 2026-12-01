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
/// voice, as the mix has it). <c>Art</c>: the technique it is played with, for a part with an expression map (<see cref="LinkPart.Expression"/>): one the
/// map has a keyswitch for — a written articulation first, then tremolo, then legato (under a slur), else <c>natural</c>.
/// Null for a part with no map.</summary>
public readonly record struct LinkNote(double Q, double Len, int Key, int Vel, int Ch, int Bend = 0, bool Sung = false, string? Art = null);

/// <summary>A part's expression map as Suonatore plays it: <c>Dynamics</c> <c>"velocity"</c> or <c>"cc N"</c>, and each technique's
/// keyswitch (a MIDI note number) by its name.</summary>
public sealed record LinkExpression(string Target, string Dynamics, Dictionary<string, int> Keys);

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

    /// <summary>The song of <paramref name="score"/> (null: a file with no score — its primary form):
    /// the score's parts, then the file's others (<see cref="LinkPart.InScore"/> false), each muted or
    /// not as the score hears it (<see cref="LinkPart.Muted"/>).</summary>
    public static LinkSong Of(SyntaxTree tree, RenderSpec? score)
    {
        if (tree.HasErrors)
            return new LinkSong { Error = "Score has errors" };
        try
        {
            var midi = new MidiExporter { Form = score?.Form, Score = score }.Export(tree);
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
                var all = new MidiExporter { Form = score.Form, Score = score, AllParts = true }.Export(tree);
                var names = tracks.Select(t => t.Track.Name).ToHashSet(StringComparer.Ordinal);
                tracks.AddRange(all.Tracks.Where(t => t.Notes.Count > 0 && !names.Contains(t.Name)).Select(t => (t, false)));
            }
            // The score's mix switches, by track name (a chord track's "NAME (chords)").
            var mix = ScorePlayback.MixOf(tree, score, null);
            var switches = mix.Lines
                .Where(l => l.Track != null && l.On != null && l.Kind is "part" or "chords")
                .GroupBy(l => l.Track!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Last().On!.Value, StringComparer.Ordinal);

            // Each part's `sound`, by its name (a chords track has none of its own).
            var sounds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var decl in tree.GetNodes<PartDeclarationSyntax>())
                if (Semantics.PartHeaderDefaults.SoundOf(decl) is { } s)
                    sounds[decl.Name.Text] = s;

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

            LinkPart PartOf(MidiTrack track, bool inScore)
            {
                string? sound = track.Name != null && sounds.TryGetValue(track.Name, out var s) ? s : null;
                var map = Semantics.ExpressionMaps.For(maps, sound);
                var ordered = track.Notes.OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).ToList();
                var notes = new List<LinkNote>(ordered.Count);
                var keys = map?.Keys.ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
                for (int i = 0; i < ordered.Count; i++)
                {
                    var n = ordered[i];
                    int end = n.StartTick + n.DurationTicks;
                    string? art = null;
                    if (keys != null)
                    {
                        var marks = techniques!.At(n.SourcePos);
                        art = marks.Written.FirstOrDefault(keys.ContainsKey)
                            ?? (marks.Tremolo && keys.ContainsKey(Semantics.ExpressionMaps.Tremolo) ? Semantics.ExpressionMaps.Tremolo : null)
                            ?? (marks.Legato && keys.ContainsKey(Semantics.ExpressionMaps.Legato) ? Semantics.ExpressionMaps.Legato : null)
                            ?? Semantics.ExpressionMaps.Natural;
                        // A tremolo the sound plays itself is one long note: the restrikes the .mid writes for it are joined.
                        if (art == Semantics.ExpressionMaps.Tremolo && n.SourcePos >= 0)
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
                    notes.Add(new LinkNote(Q(n.StartTick), Q(end - n.StartTick), n.Pitch, n.Velocity, n.Channel, n.QuarterBend,
                        inScore && IsSung(track.Name, n.StartTick), art));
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
                    Expression = map != null ? new LinkExpression(map.Target, map.Dynamics, keys!) : null,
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
            var parts = tracks.Select(x => PartOf(x.Track, x.InScore)).ToArray();

            var tempo = map.TempoChanges.OrderBy(t => t.Tick)
                .Select(t => new LinkTempo(Q(t.Tick), Math.Round(60_000_000.0 / Math.Max(1, t.MicrosecondsPerBeat), 6))).ToArray();
            var meters = map.TimeSignatures.OrderBy(m => m.Tick).Select(m => new LinkMeter(Q(m.Tick), m.Numerator, m.Denominator)).ToArray();
            return new LinkSong
            {
                Parts = parts,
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
