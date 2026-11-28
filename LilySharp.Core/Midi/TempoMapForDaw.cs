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

using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Midi;

/// <summary>
/// The piece's time as a DAW reads it — a .mid of one track and no notes: the tempo (the written
/// ones, an rit.'s steps, a fermata's hold), the meters, the keys, and a marker at each section
/// (docs/daw-tempo-map-design.md §5; owner's goal 2026-11-28, DAW-led playback). Imported into a
/// DAW, its timeline runs as Lily#'s does, bar for bar, so the notes Lily# hands it by their place
/// in quarter notes fall where they belong. LILYSHARP-OWN: LilyPond writes no such file.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The written .mid's own time (<see cref="MidiForFile.Shape"/>): the repeats played out, a
/// pickup and every other bar whose length is not its meter's (a <c>partial</c> in the piece, an
/// ending's bar) as a bar of its own length — its meter's unit the first of 4, 8, 16, 32 that
/// divides it — the meter back at the next bar line (<see cref="Rebar"/>: a DAW bars from its
/// meters alone; the last bar is left as it is), and a marker (meta 0x06) at each section's start
/// as played, named as the section — twice for a section the form plays twice.</item>
/// <item>One more marker, "End", at the piece's end (the tempo map alone: no note says where the
/// piece ends).</item>
/// </list>
/// </remarks>
public static class TempoMapForDaw
{
    /// <summary>The marker at the piece's end.</summary>
    public const string EndMarker = "End";

    /// <summary>The tempo map of <paramref name="played"/> (as <see cref="MidiExporter.Export"/>
    /// made it); <paramref name="played"/> is not changed.</summary>
    public static MidiFile Of(MidiFile played, SyntaxNode root, RenderSpec? spec)
    {
        var shaped = MidiForFile.Shape(played, root, spec);
        int tpq = played.TicksPerQuarterNote;
        var map = new MidiFile { TicksPerQuarterNote = tpq };
        var track = new MidiTrack { Name = "Tempo", Channel = 0, Copyright = shaped.Tracks.FirstOrDefault()?.Copyright };
        // (the written .mid's meters and markers: MidiForFile.Shape rebars the short bars and marks the sections)
        foreach (var t in shaped.Tracks)
        {
            track.TempoChanges.AddRange(t.TempoChanges);
            track.TimeSignatures.AddRange(t.TimeSignatures);
            track.KeySignatures.AddRange(t.KeySignatures);
            track.Markers.AddRange(t.Markers);
        }
        Dedupe(track);
        int end = played.EndTick;
        if (end > 0)
            track.Markers.Add((end, EndMarker));
        map.Tracks.Add(track);
        return map;
    }

    /// <summary>One tempo, one meter and one key a tick, in tick order (the last one at a tick wins,
    /// as <see cref="MidiTrack.SetTempo"/> keeps them).</summary>
    private static void Dedupe(MidiTrack track)
    {
        var tempos = track.TempoChanges.GroupBy(t => t.Tick).Select(g => g.Last()).OrderBy(t => t.Tick).ToList();
        track.TempoChanges.Clear();
        track.TempoChanges.AddRange(tempos);
        var meters = track.TimeSignatures.GroupBy(t => t.Tick).Select(g => g.Last()).OrderBy(t => t.Tick).ToList();
        track.TimeSignatures.Clear();
        track.TimeSignatures.AddRange(meters);
        var keys = track.KeySignatures.GroupBy(k => k.Tick).Select(g => g.Last()).OrderBy(k => k.Tick).ToList();
        track.KeySignatures.Clear();
        track.KeySignatures.AddRange(keys);
    }

    /// <summary>Each bar between two of <paramref name="barTicks"/> (and from the piece's start to
    /// the first) whose length is not its meter's: a meter of its own length there, the meter in
    /// force again at its end.</summary>
    internal static void Rebar(MidiTrack track, IEnumerable<int> barTicks, int tpq)
    {
        var lines = barTicks.Where(t => t > 0).Distinct().OrderBy(t => t).ToList();
        if (lines.Count == 0 || track.TimeSignatures.Count == 0)
            return;
        var written = track.TimeSignatures.OrderBy(m => m.Tick).ToList();
        TimeSignatureChange MeterAt(int tick) => written.LastOrDefault(m => m.Tick <= tick) is { Denominator: > 0 } m ? m : written[0];
        int Length(TimeSignatureChange m) => m.Numerator * 4 * tpq / m.Denominator;
        var added = new List<TimeSignatureChange>();
        int from = 0;
        foreach (int to in lines)
        {
            var meter = MeterAt(from);
            int length = to - from;
            // (a meter written inside the bar is the bar's own business: left alone)
            bool meterInside = written.Any(m => m.Tick > from && m.Tick < to);
            if (length > 0 && length != Length(meter) && !meterInside && OwnMeter(length, tpq) is { } own
                && !(meter.Tick == from && Length(meter) == length))
            {
                added.Add(new TimeSignatureChange(from, own.Numerator, own.Denominator));
                // …and the meter again where the next bar starts, unless one is written there.
                if (!written.Any(m => m.Tick == to))
                    added.Add(MeterAt(to) with { Tick = to });
            }
            from = to;
        }
        if (added.Count == 0)
            return;
        // (a meter added at a tick replaces the written one there; the written one was in force before)
        var merged = written.Where(m => !added.Any(a => a.Tick == m.Tick)).Concat(added)
            .GroupBy(m => m.Tick).Select(g => g.Last()).OrderBy(m => m.Tick).ToList();
        // A meter equal to the one before it says nothing.
        track.TimeSignatures.Clear();
        foreach (var m in merged)
            if (track.TimeSignatures.Count == 0 || track.TimeSignatures[^1] is var last && (last.Numerator, last.Denominator) != (m.Numerator, m.Denominator))
                track.TimeSignatures.Add(m);
    }

    /// <summary>A meter whose bar is <paramref name="length"/> ticks: its unit the first of a
    /// quarter, an eighth, a sixteenth, a thirty-second that divides it; null if none does.</summary>
    private static (int Numerator, int Denominator)? OwnMeter(int length, int tpq)
    {
        foreach (int unit in new[] { 4, 8, 16, 32 })
        {
            int one = 4 * tpq / unit;
            if (one > 0 && length % one == 0 && length / one is > 0 and <= 255)
                return (length / one, unit);
        }
        return null;
    }
}
