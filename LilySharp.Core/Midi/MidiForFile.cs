// This file is part of Lily#.
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// Lily# is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// Lily# is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using LilySharp.Core.Music;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Midi;

/// <summary>
/// The piece as a .mid file says it, made from the piece as Lily# plays it
/// (<see cref="MidiExporter.Export"/>). LILYSHARP-OWN: LilyPond writes no singer.
/// </summary>
/// <remarks>
/// <para>
/// The exporter's <see cref="MidiFile"/> is shaped for the preview and the singing engine: every
/// word lands on the first part's track with who sings it beside it, and a singer's harmony is no
/// note at all — <see cref="SungVoices"/> works it out for the engine. Written out as it stood
/// (until 2026-11-12, the owner's question "does the MIDI say the voices?"), a file had
/// <list type="bullet">
/// <item>its words on the first track, whichever part sings them;</item>
/// <item>every lyrics row of the score as an event of its own, so a score that prints the words,
/// a singer's words and the note names under one tune wrote three and four words on a note;</item>
/// <item>the printed word where a reading is sung (<c>は[わ]</c> wrote は);</item>
/// <item>no note for <c>singer carol on lead up 3</c>, and nothing of who sings.</item>
/// </list>
/// </para>
/// <para>
/// Here: each part's words go to that part's track, one word a note (the row a voice sings
/// first, then the first placed), as SUNG, a syllable that goes on in the next ending in a
/// hyphen (<c>Morn-</c> <c>ing</c>, as other programs write and read it); each voice that sings other notes than its part's —
/// an interval, an octave — is a track of its own, named as the singer is (else as the voice's
/// key, <c>lead#2</c>), on its part's channel and sound, with its notes and its words; and a
/// track a voice sings says the voice as its instrument name (meta 0x04,
/// <see cref="MidiTrack.Instrument"/>). The keys are key-signature events on the first track (as
/// their major scale: a .mid's reader spells the notes by them). A staff Lily# made of a singer's lines
/// (<c>staff alice</c>, <see cref="Editing.SingerParts"/>) is named as the singer.
/// What a voice's <c>with …</c> and <c>@vibrato</c> say has no place in a .mid and is not written.
/// </para>
/// </remarks>
public static class MidiForFile
{
    /// <summary>The file's shape of <paramref name="midi"/>; <paramref name="midi"/> is not changed.</summary>
    public static MidiFile Shape(MidiFile midi, SyntaxNode root, RenderSpec? spec)
    {
        var file = new MidiFile { TicksPerQuarterNote = midi.TicksPerQuarterNote };
        foreach (var track in midi.Tracks)
        {
            var copy = new MidiTrack { Name = track.Name, Channel = track.Channel, Program = track.Program, Instrument = track.Instrument };
            copy.Notes.AddRange(track.Notes);
            copy.TempoChanges.AddRange(track.TempoChanges);
            copy.TimeSignatures.AddRange(track.TimeSignatures);
            copy.Pedals.AddRange(track.Pedals);
            file.Tracks.Add(copy);
        }

        // A pickup, as a .mid says one: a short bar of its own before the meter (a .mid has
        // no partial bar, and every reader bars it from tick 0 — Lily#'s own importer put each
        // bar line a beat early in a piece with an upbeat, found 2026-11-12 on an anthem that
        // went out and came back). The first bar line Lily# plays stands where the pickup ends.
        if (file.Tracks.Count > 0 && midi.BarTicks.Count > 0 && midi.BarTicks.Min is > 0 and var pickup
            && file.Tracks.SelectMany(t => t.TimeSignatures).OrderBy(t => t.Tick).FirstOrDefault() is { Tick: 0, Numerator: > 0, Denominator: > 0 } opening
            && pickup < opening.Numerator * 4 * midi.TicksPerQuarterNote / opening.Denominator)
        {
            foreach (int unit in new[] { 4, 8, 16, 32 })
            {
                int one = 4 * midi.TicksPerQuarterNote / unit;
                if (one == 0 || pickup % one != 0)
                    continue;
                var home = file.Tracks.First(t => t.TimeSignatures.Contains(opening));
                home.TimeSignatures.Remove(opening);
                home.TimeSignatures.Insert(0, new TimeSignatureChange(0, pickup / one, unit));
                if (!home.TimeSignatures.Any(t => t.Tick == pickup))
                    home.TimeSignatures.Insert(1, opening with { Tick = pickup });
                break;
            }
        }

        // …and every other bar whose length is not its meter's (a `partial` in the piece, an
        // ending's bar) a bar of its own length, the meter back at the next bar line — a DAW bars
        // from the meters alone, and REAPER, reading the file, put every bar after a section's
        // short opening bar one bar late (measured 2026-11-28, Lab sessions/p1426/reaper). And a
        // marker (meta 0x06) at each section's start as played, which a DAW shows on its timeline
        // (docs/daw-tempo-map-design.md).
        if (file.Tracks.FirstOrDefault(t => t.TimeSignatures.Count > 0) is { } meterTrack)
            TempoMapForDaw.Rebar(meterTrack, midi.BarTicks, midi.TicksPerQuarterNote);
        if (file.Tracks.Count > 0)
            foreach (var (tick, name) in midi.SectionStarts)
                file.Tracks[0].Markers.Add((tick, name));

        // The copyright line (owner's decision 2026-11-13): a copyright notice on the first
        // track — the file's `copyright`, or the score's own where its block restates it (the
        // collector's road: RenderSpec.HeaderOverrides last).
        if (file.Tracks.Count > 0 && CopyrightOf(root, spec) is { } copyright)
            file.Tracks[0].Copyright = copyright;

        // The keys, on the first track with the tempos: the signature of each key's major scale.
        static int FifthsOf(int tonic)
        {
            int fifths = tonic * 7 % 12;
            return fifths > 6 ? fifths - 12 : fifths;
        }
        int stated = int.MinValue;
        foreach (var (tick, tonic) in midi.KeyStarts)
        {
            int fifths = FifthsOf(tonic);
            if (fifths != stated && file.Tracks.Count > 0)
                file.Tracks[0].KeySignatures.Add((tick, stated = fifths));
        }

        // A part in a key that is not the piece's — `part a { key d major }` in a file in C, or
        // the C a part keeps where another part's music changed key — states its own on its
        // track, restated at each of the piece's changes so that a reader taking the latest
        // signature on the track keeps it. Until session 1361 a .mid had the piece's alone, and
        // a reader spelled such a part in the piece's key. Asked where the part plays: a part
        // silent through a section in another key does not differ there.
        var pieceKeys = midi.KeyStarts.ToList();
        var pieceChanges = file.Tracks.Count > 0 ? file.Tracks[0].KeySignatures.Select(k => k.Tick).ToHashSet() : [];
        foreach (var track in file.Tracks.Skip(1))
        {
            if (track.Name is not { } name || !midi.PartKeyStarts.TryGetValue(name, out var lane) || lane.Count == 0)
                continue;
            var own = lane.ToList();
            var ticks = own.Select(k => k.Key).Concat(pieceKeys.Select(k => k.Key).Where(t => t > own[0].Key))
                .Distinct().Order().ToList();
            var notes = track.Notes.Select(n => n.StartTick).Order().ToList();
            bool differs = false;
            for (int i = 0; i < ticks.Count && !differs; i++)
            {
                int from = ticks[i], to = i + 1 < ticks.Count ? ticks[i + 1] : int.MaxValue;
                int mine = TonicAt(own, from)!.Value;
                int piece = TonicAt(pieceKeys, from) ?? mine;
                differs = mine != piece && notes.Any(t => t >= from && t < to);
            }
            if (!differs)
                continue;
            int said = int.MinValue;
            foreach (int tick in ticks)
            {
                int fifths = FifthsOf(TonicAt(own, tick)!.Value);
                if (fifths != said || pieceChanges.Contains(tick))
                    track.KeySignatures.Add((tick, said = fifths));
            }
        }

        // The words, each to its part's track, one a note.
        var taken = new HashSet<(MidiTrack, int)>();
        foreach (var (lyric, from) in midi.Tracks.SelectMany((t, i) => t.Lyrics.Where(l => !l.Silent).Select(l => (l, i))).OrderByDescending(x => x.l.Voiced))
        {
            var to = file.Tracks.FirstOrDefault(t => lyric.Part != null && t.Name == lyric.Part) ?? file.Tracks[from];
            if (taken.Add((to, lyric.Tick)))
                to.Lyrics.Add(new LyricEvent(lyric.Tick, (lyric.Sung ?? lyric.Text) + (lyric.Hyphen ? "-" : "")));
        }
        foreach (var track in file.Tracks)
            track.Lyrics.Sort((a, b) => a.Tick.CompareTo(b.Tick));

        // The voices: who sings a part's own notes is said on its track; who sings others is a track.
        var secondsAt = MidiClock.SecondsOf(midi);
        int end = midi.EndTick;
        int TickAt(double seconds)
        {
            int lo = 0, hi = end + 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (secondsAt(mid) < seconds - 1e-7) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
        var nameOf = LyricSinger.NamesReaderOf(root, spec);
        var harmonies = new List<MidiTrack>();
        foreach (var voice in SungVoices.Read(midi, secondsAt))
        {
            if (file.Tracks.FirstOrDefault(t => t.Name == voice.Part) is not { } own || voice.Notes.Count == 0)
                continue;
            var ownAt = own.Notes.ToLookup(n => n.StartTick);
            var sung = voice.Notes.Select(n => (Note: n, Tick: TickAt(n.Start), End: TickAt(n.Start + n.Duration), Pitch: (int)Math.Round(n.Pitch))).ToList();
            if (sung.All(s => ownAt[s.Tick].Any(n => n.Pitch == s.Pitch)))
            {
                own.Instrument ??= voice.Singer;
                continue;
            }
            var track = new MidiTrack
            {
                Name = nameOf(voice.Track, voice.Part, voice.Line) ?? voice.Key ?? voice.Part,
                Channel = own.Channel, Program = own.Program, Instrument = voice.Singer,
            };
            foreach (var (note, tick, to, pitch) in sung)
            {
                if (pitch is < 0 or > 127 || to <= tick)
                    continue;
                int velocity = ownAt[tick].Select(n => n.Velocity).DefaultIfEmpty(MidiExporter.DefaultVelocity).First();
                track.Notes.Add(new MidiNote(own.Channel, pitch, velocity, tick, to - tick));
                if (!string.IsNullOrEmpty(note.Lyric))
                    track.Lyrics.Add(new LyricEvent(tick, note.Lyric + (note.Hyphen ? "-" : "")));
            }
            if (track.Notes.Count > 0)
                harmonies.Add(track);
        }
        // After its part, in the order sung.
        foreach (var track in harmonies)
            file.Tracks.Insert(file.Tracks.FindLastIndex(t => t.Channel == track.Channel) + 1, track);

        foreach (var track in file.Tracks)
            if (LyricSinger.IsMadePart(root, track.Name))
                track.Name = track.Name[..track.Name.LastIndexOf(LyricSinger.ScopedMark, StringComparison.Ordinal)];
        return file;
    }

    /// <summary>The tonic in force at <paramref name="tick"/> in a tick-ordered key lane, or null
    /// before its first.</summary>
    private static int? TonicAt(List<KeyValuePair<int, int>> keys, int tick)
    {
        int? tonic = null;
        foreach (var (at, value) in keys)
        {
            if (at > tick)
                break;
            tonic = value;
        }
        return tonic;
    }

    /// <summary>The copyright line the score prints: its own <c>copyright</c>, else the file's,
    /// else null.</summary>
    /// <remarks>Written as Markdown (<c>```md copyright</c>; owner's decision 2026-11-13) and as
    /// no string, the notice is the Markdown's words with the formatting stripped
    /// (Semantics.HeaderLineText).</remarks>
    private static string? CopyrightOf(SyntaxNode root, RenderSpec? spec)
    {
        string? copyright = Semantics.HeaderLineText.NonPage(root, spec, "copyright");
        return string.IsNullOrEmpty(copyright) ? null : copyright;
    }
}
