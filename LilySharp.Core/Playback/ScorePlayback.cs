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

using LilySharp.Core.Syntax;
using LilySharp.Core.Svg.Collector;

namespace LilySharp.Core.Playback;

/// <summary>
/// What a score plays, as the editor's preview and its exports sound it: the notes in seconds with
/// their channels and programs, the lights, the beats, the parts and the mix
/// (<see cref="PlaybackResponse"/>) — read off the same <see cref="LilySharp.Core.Midi.MidiExporter"/>
/// model as the <c>.mid</c>, the tempo map applied.
/// </summary>
/// <remarks>Moved here from the language server (session 1421), which answers
/// <c>lilysharp/playback</c> and its export's jobs with it: <c>lysc wav</c> renders the same
/// list (docs/mix-engine-design.md §4.7).</remarks>
public static class ScorePlayback
{
    /// <summary>The note events a tree plays, in seconds — what <c>lilysharp/playback</c> and
    /// <c>lilysharp/playbackText</c> answer.</summary>
    public static PlaybackResponse Of(SyntaxTree tree, string? renderName, bool soundingOnly = false, string? mixName = null)
    {
        if (tree.HasErrors)
            return new PlaybackResponse { Error = "Score has errors" };
        RenderSpec? score;
        try
        {
            // The score the preview DRAWS (the same choice the svg request makes), so its
            // Play sounds that score's parts and form — `score p2 { staff p2 }`
            // used to play p1 as well.
            score = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), renderName);
        }
        catch (Exception ex)
        {
            return new PlaybackResponse { Error = ex.Message };
        }
        return Of(tree, score, soundingOnly, mixName);
    }

    /// <summary>The mix a score is heard with, as the playback's answer carries it
    /// (<see cref="PlaybackResponse.Mix"/>).</summary>
    public static PlaybackMix MixOf(SyntaxTree tree, RenderSpec? score, string? mixName)
    {
        var root = tree.GetRoot();
        var plan = LilySharp.Core.Semantics.MixPlanReader.Heard(root, score, mixName);
        return new PlaybackMix
        {
            Name = plan.Name,
            Own = LilySharp.Core.Semantics.MixPlanReader.ResolveFor(root, score).Name,
            Names = [.. LilySharp.Core.Semantics.MixPlanReader.Names(root)],
            Lines = [.. plan.Rows.Select(r => new PlaybackMixLine
            {
                Kind = r.Key.Kind.ToString().ToLowerInvariant(),
                Name = r.Key.Name,
                Track = LilySharp.Core.Semantics.MixPlanReader.TrackOf(r.Key),
                Volume = r.Value.VolumeDb,
                Gain = r.Value.VolumeDb is { } db ? LilySharp.Core.Semantics.MixPlan.GainOf(db) : null,
                Pan = r.Value.Pan,
                On = r.Value.On,
            })],
        };
    }

    /// <summary>The note events of one score (null: a file with no <c>score</c> block — its
    /// primary form, every part), as <see cref="Of(SyntaxTree, string?, bool, string?)"/> gives them
    /// for the score it chooses. The WAV the editor renders asks for each score it writes
    /// (<c>ExportParams.PlaybackOnly</c>).</summary>
    /// <param name="played">The export to read in place of the score's own: one a caller has
    /// reshaped — <c>lysc wav</c>'s, under <c>--order</c> and <c>--tempo</c> and with the notes a
    /// voice sings in their instrument's place taken out (<c>Export.ScoreExport</c>). Null: the
    /// score's export, as the preview plays it.</param>
    public static PlaybackResponse Of(SyntaxTree tree, RenderSpec? score, bool soundingOnly = false, string? mixName = null,
        LilySharp.Core.Midi.MidiFile? played = null)
    {
        if (tree.HasErrors)
            return new PlaybackResponse { Error = "Score has errors" };
        try
        {
            var midi = played ?? new LilySharp.Core.Midi.MidiExporter { Form = score?.Form, Score = score }.Export(tree);
            int tpq = midi.TicksPerQuarterNote;

            // Tempo map: merged from all tracks, sorted; default 120 bpm — the clock the singing
            // voice (lilysharp/sung) reads too.
            var clock = LilySharp.Core.Midi.MidiClock.SecondsOf(midi);
            double SecondsAt(int tick) => clock(tick);

            // The score's tracks, then the parts the score does NOT sound (owner's request
            // 2026-11-08: the practice menu turns them on; off until it does — PlaybackResponse.Extra):
            // the file's every part in this score's form, less the tracks above, each on a channel
            // the score's tracks leave free (two parts on one channel would fight over its program).
            // The preview's list only: the .mid export is untouched. Every part of THIS score's
            // export (AllParts): an export with no score named fell to the file's first score, so
            // the list was empty whenever the first score was the one shown (owner's report
            // 2026-11-09: "only the score's parts are listed").
            var tracks = midi.Tracks.Select(t => (Track: t, Channel: t.Channel)).ToList();
            var extra = new List<string>();
            // Not for a caller that reads the sounding notes alone (PlaybackParams.SoundingOnly):
            // the second export below is the whole price of the list.
            if (score != null && !soundingOnly)
            {
                var all = new LilySharp.Core.Midi.MidiExporter { Form = score.Form, Score = score, AllParts = true }.Export(tree);
                var names = midi.Tracks.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
                var used = midi.Tracks.Where(t => t.Notes.Count > 0).Select(t => t.Channel).ToHashSet();
                foreach (var t in all.Tracks)
                {
                    if (names.Contains(t.Name) || t.Notes.Count == 0)
                        continue;
                    int channel = t.Channel == 9 ? 9 : Enumerable.Range(0, 16).FirstOrDefault(c => c != 9 && !used.Contains(c), t.Channel);
                    used.Add(channel);
                    tracks.Add((t, channel));
                    extra.Add(t.Name);
                }
            }

            // Where a sung part is sung by nobody (a singer line's `in` leaves a section out):
            // its notes there are marked, and the editor plays them on the instrument.
            var voices = LilySharp.Core.Midi.SungVoices.Read(midi, SecondsAt);
            var unsung = LilySharp.Core.Midi.SungVoices.Unsung(midi, voices, SecondsAt);
            // …and whose each sung section is, in a part with several singer lines: the server
            // does not know which of them this machine can sing, so the editor, which asks, marks
            // the sections all of whose singers are missing (PlaybackNote.W; found 2026-11-13: a
            // verse line that sang kept the chorus of a line nobody could sing silent).
            var sungBy = LilySharp.Core.Midi.SungVoices.SungBy(midi, voices, SecondsAt);

            // Each note with its track: the channel and the program the .mid would play it
            // with (SplitIntoPartTracks gave every part a track and a channel), so the
            // preview's SoundFont synth sounds the same instruments the export does.
            var notes = tracks
                .SelectMany((x, ti) => x.Track.Notes.Select(n => (x.Track, x.Channel, Note: n, Index: ti)))
                .OrderBy(x => x.Note.StartTick)
                .Select(x =>
                {
                    var n = x.Note;
                    double t0 = SecondsAt(n.StartTick);
                    return new PlaybackNote
                    {
                        T = t0,
                        D = Math.Max(0.03, SecondsAt(n.StartTick + n.DurationTicks) - t0),
                        P = n.Pitch + 0.5 * n.QuarterBend,
                        V = n.Velocity,
                        // A note a `%` sounds lights the mark, not the bars it was played from.
                        S = n.Percent?.Pos ?? n.SourcePos,
                        O = n.Percent?.Ordinal ?? n.SourceOrdinal,
                        // …and which of the bar's notes it plays, so the loop does not take the
                        // bar's later notes for repeats of its first (PlaybackNote.Q).
                        Q = n.Percent != null ? n.SourcePos : null,
                        I = n.Timbre,
                        C = n.Channel == 9 ? 9 : x.Channel,
                        // The note's own program where the part changed instrument (`instrument piccolo`).
                        G = n.Channel == 9 ? 0 : x.Track.ProgramOf(n) ?? 0,
                        N = x.Index,
                        K = n.Strike,
                        M = n.PrintedBar,
                        U = unsung.TryGetValue(x.Track.Name, out var free) && free.Any(r => n.StartTick >= r.From && n.StartTick < r.To),
                        W = sungBy.TryGetValue(x.Track.Name, out var lines)
                            ? lines.FirstOrDefault(r => n.StartTick >= r.From && n.StartTick < r.To).Keys : null,
                    };
                })
                .Concat(tracks.SelectMany((x, ti) => x.Track.Pedals.Where(c => c.Controller == LilySharp.Core.Midi.PedalChange.Sustain).Select(c => new PlaybackNote
                {
                    T = SecondsAt(c.Tick),
                    P = PlaybackNote.PedalPitch,
                    V = c.Down ? 127 : 0,
                    S = -1,
                    C = x.Channel,
                    G = x.Track.Program ?? 0,
                    N = ti,
                })))
                // Each `%` lit for the whole of the bars it sounds (owner's request 2026-11-16: its
                // notes alone lit it only while they sounded, and the bars' own notes lit instead).
                .Concat(tracks.SelectMany((x, ti) => x.Track.Notes
                    .Where(n => n.Percent != null)
                    .Select(n => (n.Percent!.Value.Pos, n.Percent!.Value.Ordinal, n.Percent!.Value.Length, Start: n.StartTick - n.Percent!.Value.Lead, Bar: n.PrintedBar))
                    .Distinct()
                    .Select(m => new PlaybackNote
                    {
                        T = SecondsAt(m.Start),
                        D = Math.Max(0.03, SecondsAt(m.Start + m.Length) - SecondsAt(m.Start)),
                        S = m.Pos,
                        O = m.Ordinal,
                        C = x.Channel,
                        G = x.Track.Program ?? 0,
                        N = ti,
                        L = true,
                        M = m.Bar,
                    })))
                .OrderBy(n => n.T)
                .ToArray();

            // What the editor's text lights besides the notes (PlaybackResponse.Lights; owner's
            // requests 2026-11-17): each rest and each section's name in the form while it lasts
            // (MidiTrack.TextMarks), each syllable while its note does — lights (nothing sounds
            // them) the page does not draw on the score (E).
            var lights = tracks.SelectMany((x, ti) => x.Track.TextMarks.Select(r => new PlaybackNote
                {
                    T = SecondsAt(r.StartTick),
                    D = Math.Max(0.03, SecondsAt(r.StartTick + r.DurationTicks) - SecondsAt(r.StartTick)),
                    S = r.SourcePos,
                    O = r.SourceOrdinal,
                    C = x.Channel,
                    G = x.Track.Program ?? 0,
                    N = ti,
                    L = true,
                    E = true,
                    M = r.PrintedBar,
                }))
                .Concat(LyricLights())
                .OrderBy(n => n.T)
                .ToArray();

            // Each syllable sung, lit in the editor's text while its note lasts (owner's request
            // 2026-11-17) — on its part's track, so a part turned off takes its words' lights along.
            IEnumerable<PlaybackNote> LyricLights()
            {
                var noteLength = new Dictionary<(string?, int), int>();
                foreach (var n in tracks.SelectMany(x => x.Track.Notes))
                    noteLength[(n.Part, n.StartTick)] = Math.Max(n.DurationTicks, noteLength.GetValueOrDefault((n.Part, n.StartTick)));
                var trackOf = tracks.Select((x, ti) => (x.Track.Name, ti)).GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First().ti);
                foreach (var (x, ti) in tracks.Select((x, ti) => (x, ti)))
                {
                    var words = x.Track.Lyrics.Where(l => l.SourcePos >= 0).OrderBy(l => l.Tick).ToList();
                    for (int i = 0; i < words.Count; i++)
                    {
                        var w = words[i];
                        int next = words.Skip(i + 1).Where(o => o.Part == w.Part && o.Tick > w.Tick).Select(o => o.Tick).DefaultIfEmpty(-1).First();
                        int length = noteLength.TryGetValue((w.Part, w.Tick), out int d) ? d : next > 0 ? next - w.Tick : tpq;
                        int track = w.Part != null && trackOf.TryGetValue(w.Part, out int own) ? own : ti;
                        yield return new PlaybackNote
                        {
                            T = SecondsAt(w.Tick),
                            D = Math.Max(0.03, SecondsAt(w.Tick + length) - SecondsAt(w.Tick)),
                            S = w.SourcePos,
                            C = tracks[track].Channel,
                            G = tracks[track].Track.Program ?? 0,
                            N = track,
                            L = true,
                            E = true,
                        };
                    }
                }
            }

            var beats = LilySharp.Core.Midi.MetronomeBeats.Of(midi, tpq, out int barEnd).Select(b => new PlaybackBeat { T = SecondsAt(b.Tick), A = b.Accent, Q = (double)b.Tick / tpq }).ToArray();
            // Which parts the score sings and which it plays, off its rows (a file with no score
            // block plays every part).
            var shown = score ?? RenderSpecParser.PlayedSpec(tree, null, null);
            var sounds = shown != null ? LilySharp.Core.Svg.Collector.SungStaves.Of(tree.GetRoot(), shown) : null;
            return new PlaybackResponse
            {
                Notes = notes,
                Lights = lights,
                Parts = tracks.Select(x => x.Track.Name).ToArray(),
                Extra = extra.ToArray(),
                Sung = sounds?.Sung.ToArray() ?? [],
                Played = sounds?.Played.ToArray() ?? midi.Tracks.Select(t => t.Name).ToArray(),
                Beats = beats,
                BarEnd = SecondsAt(barEnd),
                Rows = shown != null ? RowsOf(shown) : [],
                Mix = MixOf(tree, score, mixName),
            };
        }
        catch (Exception ex)
        {
            return new PlaybackResponse { Error = ex.Message };
        }
    }

    /// <summary>
    /// The names the score's rows show, top to bottom (<see cref="PlaybackResponse.Rows"/>): each
    /// staff's, tab's or chord row's part or track in the score's written order (a chord row folded
    /// onto the staff below it stays above that staff's part); each name once. Shosa's request 5
    /// (owner's decision 2026-11-20): a mixer's lines go as the page does.
    /// </summary>
    public static string[] RowsOf(LilySharp.Core.Svg.Collector.RenderSpec spec)
    {
        var rows = new List<string>();
        void Add(string? name)
        {
            if (!string.IsNullOrEmpty(name) && !rows.Contains(name))
                rows.Add(name);
        }
        foreach (var b in spec.GetVoiceBindings())
        {
            // A chord row directly above a staff is folded onto it (GRAMMAR: a score is a stack of
            // bands): drawn above the staff, so it comes first.
            Add(b.WithChords);
            Add(b.VoiceName);
        }
        return [.. rows];
    }
}
