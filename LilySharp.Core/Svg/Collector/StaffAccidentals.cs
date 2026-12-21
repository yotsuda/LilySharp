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

using System.Collections.Immutable;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// The accidentals a STAFF owes beyond the ones each of its voices decided for itself: a head
/// whose alteration differs from the one last shown, earlier in the bar, for the same note in
/// ANOTHER voice of the staff — or, under an ottava line, for a head drawn on the same line or
/// space in another octave. The pass only ADDS: an accidental to a head that printed none, or
/// the restoring natural before the sign a head printed (the other voice showed more of that
/// sign: <c>cisis'</c> above, then <c>cis'</c> below is ♮♯). None the voices printed is taken away.
/// </summary>
/// <remarks>
/// <para>
/// LILYPOND-REF: ly/engraver-init.ly — the default <c>Accidental_engraver</c> is consisted in
/// the Staff context, and scm/music-functions.scm's default style is <c>(Staff same-octave 0)</c>:
/// an alteration shown in one voice holds for the other voices of the staff to the bar line.
/// The collect decides accidentals one VOICE at a time (each voice's walk has its own memory,
/// <c>MeasureCollector.ResetAccidentalMemory</c>), so until 2026-10-20 a lower voice's
/// <c>f'</c> after the upper voice's <c>fes'</c> printed no natural, and a reader saw two
/// f-flats (OMR report 2026-10-20, item 8; LilyPond 2.26.0 prints the natural, Lab
/// sessions/p915/lp/check.ly). This pass reads every voice's heads together, in time order.
/// </para>
/// <para>
/// LILYSHARP-OWN, two ways, both because a reader reads what is drawn (owner's decision
/// 2026-10-02: musical validity, not LilyPond, is the arbiter of what the notation says):
/// ⑴ the voices' own accidentals are kept where LilyPond's Staff memory would drop them (a
/// lower voice repeating the upper voice's sharp) — the reminder is correct and harmless;
/// ⑵ a head drawn on the line or space of an earlier head of another octave — the two sides
/// of an ottava line's end — gets its accidental when the alterations differ. LilyPond
/// remembers by pitch, so `\ottava #1 cisis'' \ottava #0 cis'` draws the second head on the
/// first one's space with no sharp and reads as c-double-sharp (OMR report 2026-10-20, item
/// 10; LilyPond 2.26.0 draws it so, the same book);
/// ⑶ a head whose pitch was last shown on ANOTHER line or space (the ottava's other side)
/// gets its accidental when the alteration a reader assumes on its own line or space — the
/// last one shown there, else the key's — differs (OMR request 2026-10-20 late, item 3; see
/// <c>OwedWhereDrawn</c>). Only the callers that pass the opening key reach ⑶.
/// </para>
/// <para>
/// Runs under every style whose alteration holds to the bar line
/// (<see cref="Semantics.AccidentalStyleSpec.HoldsToTheBarLine"/>: all but <c>forget</c>) — each
/// is a Staff context's rule in LilyPond. Until session 1433 (review 2026-12-21) it ran under
/// <c>default</c> only, and under <c>modern</c> a lower voice's <c>f'</c> after the upper
/// voice's <c>fis'</c> printed no natural. What the pass does NOT model of those styles: the
/// other octaves (<c>modern</c>'s any-octave rule) and the bars after (laziness 1, and
/// <c>noReset</c>'s forever) across voices; the restoring natural follows the style's
/// <c>extraNatural</c>. A bar with a clef change skips the drawn-position
/// rule (a line or space then names two notes). Two heads at the same moment in different
/// voices do not see each other (LilyPond writes its memory at the end of the timestep). A
/// head a tie carries in prints nothing, as in LilyPond.
/// </para>
/// </remarks>
internal static class StaffAccidentals
{
    private readonly record struct Head(
        int Voice, int Item, int Member, Fraction Onset, int GraceRank,
        int Packed, int StaffPosition, bool HasAccidental, bool TiedIn, KeySignature? Key, bool Plain = false);

    /// <summary>Whether a head's accidental is its alteration's plain sign and nothing else — the
    /// one the staff may owe a restoring natural before (<see cref="Apply"/>).</summary>
    private static bool IsPlain(int packed, string? accidental, bool others)
        => !others && accidental != null && accidental == MeasureCollector.AlterationName(WrittenPitch.Quarters(packed));

    /// <summary>A head's accidental when it is its alteration's own sign — bare, or with the
    /// restoring natural before it — and nothing else (no courtesy, line-start or editorial
    /// sign); else null. The two a staff may trade for each other
    /// (<see cref="ApplyAcrossStaves"/>).</summary>
    private static string? OwnSign(int packed, string? accidental, bool others)
    {
        if (others || accidental == null)
            return null;
        int quarters = WrittenPitch.Quarters(packed);
        return accidental == MeasureCollector.AlterationName(quarters)
               || accidental == MeasureCollector.AlterationName(quarters, restore: true)
            ? accidental
            : null;
    }

    /// <summary>
    /// Returns <paramref name="voices"/> with the accidentals the staff owes added, or the
    /// same array when it owes none.
    /// </summary>
    /// <param name="openingKey">The staff's key at its first bar. Given where an ottava has
    /// moved heads (the callers after OttavaTransposer), it turns on rule ⑶, which needs the
    /// key a reader assumes on a line or space nothing in the bar has marked yet; the key
    /// changes are read off the voices' own <see cref="KeySignatureChangeItem"/>s.</param>
    public static ImmutableArray<Voice> Apply(ImmutableArray<Voice> voices, AccidentalStyleSpec style,
        KeySignature? openingKey = null)
    {
        if (voices.IsDefaultOrEmpty || !style.HoldsToTheBarLine)
            return voices;

        int measureCount = 0;
        foreach (var v in voices)
            measureCount = Math.Max(measureCount, v.Measures.Length);

        // Per measure, every head of every voice, and whether the bar changes clef — read off
        // the staff's one timeline (StaffTimeline, session 969), which is where the onset and
        // the grace rank Earlier compares come from. The key in force is the STAFF's, moved by
        // any voice's key change in timeline order (stage ⑥ of the moment-order walk, as the
        // collector shares it among a span's branches); the voice's last sounding item
        // (TiedInto) is per voice. Both are carried across the bars.
        var bar = new List<Head>();
        Dictionary<(int Voice, int Measure, int Item, int Member), string>? added = null;
        var previous = new MusicItem?[voices.Length];
        var key = openingKey;
        for (int mi = 0; mi < measureCount; mi++)
        {
            bar.Clear();
            bool clefChange = false;
            foreach (var e in StaffTimeline.OfMeasure(voices, mi))
            {
                int vi = e.VoiceIndex;
                switch (e.Item)
                {
                    case ClefChangeItem:
                        clefChange = true;
                        break;
                    case KeySignatureChangeItem change:
                        if (key != null)
                            key = change.NewKey;
                        break;
                    case NoteItem n:
                        if (n.WrittenPitch != 0)
                            bar.Add(new Head(vi, e.ItemIndex, -1, e.Onset, e.GraceRank,
                                n.WrittenPitch, n.StaffPosition,
                                n.Accidental != null || n.LineStartAccidental != null || n.EditorialAccidental != null,
                                TiedInto(previous[vi], n.StaffPosition, n.Midi), key,
                                IsPlain(n.WrittenPitch, n.Accidental, n.LineStartAccidental != null || n.EditorialAccidental != null)));
                        previous[vi] = n;
                        break;
                    case ChordItem c:
                        for (int k = 0; k < c.Notes.Length; k++)
                        {
                            var member = c.Notes[k];
                            if (member.WrittenPitch != 0)
                                bar.Add(new Head(vi, e.ItemIndex, k, e.Onset, e.GraceRank,
                                    member.WrittenPitch, member.StaffPosition,
                                    member.Accidental != null || member.LineStartAccidental != null,
                                    TiedInto(previous[vi], member.StaffPosition, member.Midi), key,
                                    IsPlain(member.WrittenPitch, member.Accidental, member.LineStartAccidental != null)));
                        }
                        previous[vi] = c;
                        break;
                    case RestItem:
                        previous[vi] = null;
                        break;
                }
            }
            if (bar.Count < 2 || OwesNothing(bar))
                continue;
            // Owed scans a bar's heads in VOICE order (the order the voice-by-voice gather
            // produced until session 969): when several heads at one moment in different
            // voices differ, the first one scanned names the alteration the natural restores
            // from, so the scan order is kept rather than left to the timeline's. ⚠️ No net
            // observes it (session 969 poisoned it to Reverse(): 382 targeted nets stayed
            // green) — the case needs two same-moment heads in different voices with
            // different alterations, which no book in the nets writes.
            bar.Sort(static (a, b) => a.Voice != b.Voice ? a.Voice.CompareTo(b.Voice)
                : a.Item != b.Item ? a.Item.CompareTo(b.Item) : a.Member.CompareTo(b.Member));
            foreach (var head in bar)
            {
                if (head.TiedIn)
                    continue;
                int alter = WrittenPitch.Quarters(head.Packed);
                if (head.HasAccidental)
                {
                    // The voice printed its sign by its own memory; where the note was last
                    // shown in ANOTHER voice with more of the same sign, the staff owes the
                    // natural before it (first voice `cisis'`, second voice `cis'`: ♮♯).
                    if (head.Plain && style.ExtraNatural
                        && Owed(bar, head, alter,
                            e => WrittenPitch.StepOctave(e.Packed) == WrittenPitch.StepOctave(head.Packed),
                            e => e.Voice != head.Voice) is { } more
                        && Name(alter, more, extraNatural: true) is { } restored
                        && restored != MeasureCollector.AlterationName(alter))
                        (added ??= new())[(head.Voice, mi, head.Item, head.Member)] = restored;
                    continue;
                }
                // ⑴ The same note in the same octave, last shown in ANOTHER voice.
                int? owed = Owed(bar, head, alter,
                    e => WrittenPitch.StepOctave(e.Packed) == WrittenPitch.StepOctave(head.Packed),
                    e => e.Voice != head.Voice);
                // ⑵ The same line or space, last shown for another octave (an ottava's two sides).
                if (owed is null && !clefChange)
                    owed = Owed(bar, head, alter,
                        e => e.StaffPosition == head.StaffPosition
                             && WrittenPitch.Step(e.Packed) == WrittenPitch.Step(head.Packed),
                        e => WrittenPitch.Octave(e.Packed) != WrittenPitch.Octave(head.Packed));
                // ⑶ The pitch's memory came from a head drawn ELSEWHERE (an ottava's other side),
                // and this line or space reads otherwise.
                if (owed is null && !clefChange)
                    owed = OwedWhereDrawn(bar, head, alter);
                if (owed is { } previousAlter && Name(alter, previousAlter, style.ExtraNatural) is { } name)
                    (added ??= new())[(head.Voice, mi, head.Item, head.Member)] = name;
            }
        }
        return added == null ? voices : Written(voices, added);
    }

    /// <summary>
    /// True when no rule can owe anything in this bar: every head is one voice's (⑴ reads another
    /// voice) and every head is drawn where its pitch says, the same offset between staff position
    /// and step-and-octave throughout (⑵ needs one line for two octaves, ⑶ one pitch on two lines;
    /// only an ottava's two sides, or a clef change, give either). Nearly every bar of a one-voice staff.
    /// </summary>
    private static bool OwesNothing(List<Head> bar)
    {
        var first = bar[0];
        int offset = DrawnOffset(first);
        for (int i = 1; i < bar.Count; i++)
            if (bar[i].Voice != first.Voice || DrawnOffset(bar[i]) != offset)
                return false;
        return true;

        static int DrawnOffset(in Head h)
            => h.StaffPosition - (7 * WrittenPitch.Octave(h.Packed)) - WrittenPitch.Step(h.Packed);
    }

    /// <summary><paramref name="voices"/> with the accidentals <paramref name="added"/> names written
    /// onto their heads, keyed (voice, measure, item, chord member or -1).</summary>
    private static ImmutableArray<Voice> Written(ImmutableArray<Voice> voices,
        Dictionary<(int Voice, int Measure, int Item, int Member), string> added)
    {
        var result = voices.ToBuilder();
        for (int vi = 0; vi < voices.Length; vi++)
        {
            var measures = voices[vi].Measures;
            ImmutableArray<Measure>.Builder? rebuilt = null;
            for (int mi = 0; mi < measures.Length; mi++)
            {
                var items = measures[mi].Items;
                MusicItem[]? copy = null;
                for (int ii = 0; ii < items.Length; ii++)
                {
                    switch (items[ii])
                    {
                        case NoteItem n when added.TryGetValue((vi, mi, ii, -1), out var name):
                            (copy ??= items.ToArray())[ii] = n with { Accidental = name };
                            break;
                        case ChordItem c:
                            var notes = c.Notes;
                            for (int k = 0; k < notes.Length; k++)
                                if (added.TryGetValue((vi, mi, ii, k), out var memberName))
                                    notes = notes.SetItem(k, notes[k] with { Accidental = memberName });
                            if (notes != c.Notes)
                                (copy ??= items.ToArray())[ii] = c with { Notes = notes };
                            break;
                    }
                }
                if (copy == null)
                    continue;
                // A grace run's heads are ALSO read off its main item's LeadingGrace columns
                // (MeasureCollector.DeriveGraceColumns copied them when the run was walked):
                // re-read the accidentals there from the run's items as they now stand.
                SyncLeadingGrace(copy);
                rebuilt ??= measures.ToBuilder();
                rebuilt[mi] = measures[mi] with
                {
                    Items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(copy),
                };
            }
            if (rebuilt != null)
                result[vi] = voices[vi] with { Measures = rebuilt.MoveToImmutable() };
        }
        return result.MoveToImmutable();
    }

    /// <summary>
    /// The accidentals owed once <c>@cross</c> has moved notes: the walk decided them by the
    /// voice's memory, and the eye reads by the staff a head is DRAWN on. In a bar a moved note
    /// touches, every head is read against what its drawn staff has shown so far, else the key.
    /// Returns the staves' voices, the same arrays where nothing is owed.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/engraver-init.ly Accidental_engraver is in the Staff; scm/music-functions.scm
    ///   (Staff same-octave 0) — so a moved note reads the memory of the Staff it is now in, and
    ///   the staff it left does not remember it.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1093/a1): `fis'4 | … f'4@cross` prints the natural
    /// the bar's sharp owes on the staff above; `fis4 fis4@cross fis4` prints the moved one's
    /// sharp and not the third's; `fis'4@cross fis'4` prints the second one's sharp below.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1233/xr): `cisis''4` on the staff and then a
    /// `cis''4@cross` moved onto it prints ♮♯, `ceses''` then `ces''` ♮♭, `cis''` then `cih''` the
    /// natural and the quarter sharp — the restoring natural, owed here since session 1233.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1234/rev): the other way round, `cisis'4` on its
    /// own staff and then `cis'4@cross` prints a bare sharp on the staff above, and
    /// `cisis'4@cross` then `cis'4` a bare sharp below — neither staff showed the double sharp,
    /// so the natural the voice's walk put there is not owed (taken off since session 1234).
    /// ⚠️ LILYSHARP-OWN, as <see cref="Apply"/> ⑴: only ADDS. A moved note repeating the sharp
    /// already shown on its new staff keeps the one its voice wrote, where LilyPond drops it —
    /// owner's decision 2026-10-02: the reminder is correct and harmless.
    /// Two heads at one moment do not see each other (LilyPond writes its memory at the end of
    /// the timestep). A head a tie carries in prints nothing.
    /// </remarks>
    public static ImmutableArray<Voice>[] ApplyAcrossStaves(Staff[] staves, AccidentalStyleSpec style,
        Func<Staff, KeySignature> openingKeyOf)
    {
        var result = new ImmutableArray<Voice>[staves.Length];
        for (int s = 0; s < staves.Length; s++)
            result[s] = staves[s].Voices;
        if (!style.HoldsToTheBarLine)
            return result;

        // Which staves' voices draw on which staff: a staff's own, and any voice with a note
        // moved onto it. The address (staff, voice) is where an owed accidental is written back.
        var added = new Dictionary<(int Voice, int Measure, int Item, int Member), string>?[staves.Length];
        for (int d = 0; d < staves.Length; d++)
        {
            var drawers = new List<(int Staff, int Voice)>();
            bool touched = staves[d].HasMovedNotes;
            for (int s = 0; s < staves.Length; s++)
            {
                for (int v = 0; v < staves[s].Voices.Length; v++)
                {
                    bool here = s == d;
                    if (!here)
                        foreach (var m in staves[s].Voices[v].Measures)
                            foreach (var item in m.Items)
                                here |= item.CrossStaffIndex == d;
                    if (here)
                    {
                        drawers.Add((s, v));
                        touched |= s != d;
                    }
                }
            }
            if (!touched)
                continue;

            // Each drawer as the voice this staff sees: what stands elsewhere is silence here.
            var seen = ImmutableArray.CreateBuilder<Voice>(drawers.Count);
            foreach (var (s, v) in drawers)
            {
                var voice = staves[s].Voices[v];
                var measures = voice.Measures.ToBuilder();
                for (int m = 0; m < measures.Count; m++)
                {
                    var items = measures[m].Items;
                    MusicItem[]? copy = null;
                    for (int i = 0; i < items.Length; i++)
                        if (items[i] is NoteItem or ChordItem
                            && (s == d ? items[i].CrossStaffIndex >= 0 : items[i].CrossStaffIndex != d))
                            (copy ??= items.ToArray())[i] = new RestItem(items[i].Duration, 0, items[i].SourcePosition) { IsSpacer = true };
                    if (copy != null)
                        measures[m] = measures[m] with { Items = ImmutableArray.Create(copy) };
                }
                seen.Add(voice with { Measures = measures.ToImmutable() });
            }
            var seenVoices = seen.MoveToImmutable();

            int measureCount = 0;
            foreach (var v in seenVoices)
                measureCount = Math.Max(measureCount, v.Measures.Length);
            var key = openingKeyOf(staves[d]);
            var previous = new MusicItem?[seenVoices.Length];
            for (int mi = 0; mi < measureCount; mi++)
            {
                bool moves = false;
                foreach (var (s, v) in drawers)
                    if (mi < staves[s].Voices[v].Measures.Length)
                        foreach (var item in staves[s].Voices[v].Measures[mi].Items)
                            moves |= item.CrossStaffIndex >= 0;

                var memory = new Dictionary<int, int>();
                Fraction? onset = null;
                int rank = 0;
                var moment = new List<(int StepOctave, int Alter)>();
                void Remember()
                {
                    foreach (var (so, a) in moment)
                        memory[so] = a;
                    moment.Clear();
                }
                void Read(int vi, int item, int member, int packed, int staffPosition, int midi, bool shown, string? own)
                {
                    if (packed == 0)
                        return;
                    int alter = WrittenPitch.Quarters(packed);
                    int stepOctave = WrittenPitch.StepOctave(packed);
                    bool tied = TiedInto(previous[vi], staffPosition, midi);
                    moment.Add((stepOctave, alter));
                    if (!moves || tied)
                        return;
                    if (shown)
                    {
                        // The voice printed its sign by its own memory, with the natural before
                        // it or without. Which of the two is owed is the DRAWN staff's to say:
                        // the natural where this staff last showed the note with more of the
                        // sign (as Apply owes it across voices), the bare sign where it did not
                        // — the voice may have shown that on the other staff.
                        if (own != null)
                        {
                            string bare = MeasureCollector.AlterationName(alter)!;
                            string owed = style.ExtraNatural
                                          && memory.TryGetValue(stepOctave, out int more) && more != alter
                                          && Name(alter, more, extraNatural: true) is { } restored
                                ? restored
                                : bare;
                            if (owed != own)
                            {
                                var (rs, rv) = drawers[vi];
                                (added[rs] ??= new())[(rv, mi, item, member)] = owed;
                            }
                        }
                        return;
                    }
                    int reader = memory.TryGetValue(stepOctave, out int last)
                        ? last
                        : KeyAlteration(key, WrittenPitch.Step(packed));
                    if (reader == alter)
                        return;
                    if (Name(alter, reader, style.ExtraNatural) is not { } name)
                        return;
                    var (s, v) = drawers[vi];
                    (added[s] ??= new())[(v, mi, item, member)] = name;
                }
                foreach (var e in StaffTimeline.OfMeasure(seenVoices, mi))
                {
                    if (onset != e.Onset || rank != e.GraceRank)
                    {
                        Remember();
                        onset = e.Onset;
                        rank = e.GraceRank;
                    }
                    int vi = e.VoiceIndex;
                    switch (e.Item)
                    {
                        case KeySignatureChangeItem change:
                            key = change.NewKey;
                            break;
                        case NoteItem n:
                            Read(vi, e.ItemIndex, -1, n.WrittenPitch, n.StaffPosition, n.Midi,
                                n.Accidental != null || n.LineStartAccidental != null || n.EditorialAccidental != null,
                                OwnSign(n.WrittenPitch, n.Accidental,
                                    n.IsCourtesy || n.LineStartAccidental != null || n.EditorialAccidental != null));
                            previous[vi] = n;
                            break;
                        case ChordItem c:
                            for (int k = 0; k < c.Notes.Length; k++)
                                Read(vi, e.ItemIndex, k, c.Notes[k].WrittenPitch, c.Notes[k].StaffPosition, c.Notes[k].Midi,
                                    c.Notes[k].Accidental != null || c.Notes[k].LineStartAccidental != null,
                                    OwnSign(c.Notes[k].WrittenPitch, c.Notes[k].Accidental,
                                        c.Notes[k].IsCourtesy || c.Notes[k].LineStartAccidental != null));
                            previous[vi] = c;
                            break;
                        case RestItem { IsSpacer: false }:
                            previous[vi] = null;
                            break;
                    }
                }
            }
        }
        for (int s = 0; s < staves.Length; s++)
            if (added[s] is { } owed)
                result[s] = Written(staves[s].Voices, owed);
        return result;
    }

    /// <summary>
    /// The alteration last shown, before <paramref name="head"/> in its bar, for a head the
    /// <paramref name="match"/> names — when that last showing is one <paramref name="owesFrom"/>
    /// accepts and its alteration differs from <paramref name="alter"/>, so that an accidental
    /// is owed — else null. A last showing <paramref name="owesFrom"/> refuses (the head's own
    /// voice, the head's own octave) owes nothing here: the voice's walk already answered it.
    /// </summary>
    private static int? Owed(List<Head> bar, Head head, int alter, Func<Head, bool> match,
        Func<Head, bool> owesFrom)
    {
        // The LATEST earlier matching heads — several when they share a moment in different
        // voices, and then any one that differs is owed (it may be the one the eye read last).
        List<Head>? latest = null;
        foreach (var e in bar)
        {
            if (!Earlier(e, head) || !match(e))
                continue;
            if (latest == null)
            {
                latest = new() { e };
                continue;
            }
            bool later = false, earlier = false;
            foreach (var l in latest)
            {
                if (Earlier(l, e)) later = true;
                else if (Earlier(e, l)) earlier = true;
            }
            if (later && !earlier)
                latest = new() { e };
            else if (!earlier)
                latest.Add(e);
        }
        if (latest == null)
            return null;
        foreach (var l in latest)
        {
            if (!owesFrom(l))
                continue;
            int previous = WrittenPitch.Quarters(l.Packed);
            if (previous != alter)
                return previous;
        }
        return null;
    }

    /// <summary>
    /// Rule ⑶: the alteration a reader assumes on <paramref name="head"/>'s line or space, when
    /// it differs from <paramref name="alter"/> and the head printed nothing only because its
    /// PITCH was last shown on another line or space — else null.
    /// </summary>
    /// <remarks>
    /// The walk decides accidentals by sounding pitch, before an ottava moves the heads
    /// (OttavaTransposer runs after it), so a pitch shown under the line and again past it is
    /// remembered across the two places although the eye sees two different lines. The reader's
    /// alteration on this line or space is the last one shown there in the bar (any octave, any
    /// voice), else the key's. OMR request 2026-10-20 (late), item 3: in G major
    /// <c>fis,,,16@ottava(bassa) ges,,,16 … ges,,,8@!ottava</c> drew the second G-flat on G1
    /// with no flat, where nothing in the bar had flattened G1 — read as g. LilyPond 2.26.0 draws
    /// the same (it remembers by pitch); this is the drawn-position rule of ⑵ carried to the
    /// line or space nothing else marked. Needs the key (<see cref="Head.Key"/>), so only the
    /// callers that pass the opening key reach it.
    /// </remarks>
    private static int? OwedWhereDrawn(List<Head> bar, Head head, int alter)
    {
        if (head.Key is not { } key)
            return null;
        // The latest earlier showing of the same pitch, any voice: the walk's memory.
        Head? lastPitch = null;
        Head? lastHere = null;
        foreach (var e in bar)
        {
            if (!Earlier(e, head))
                continue;
            if (WrittenPitch.StepOctave(e.Packed) == WrittenPitch.StepOctave(head.Packed)
                && (lastPitch is not { } p || Earlier(p, e)))
                lastPitch = e;
            if (e.StaffPosition == head.StaffPosition
                && WrittenPitch.Step(e.Packed) == WrittenPitch.Step(head.Packed)
                && (lastHere is not { } h || Earlier(h, e)))
                lastHere = e;
        }
        if (lastPitch is not { } shown || shown.StaffPosition == head.StaffPosition)
            return null;
        int reader = lastHere is { } here
            ? WrittenPitch.Quarters(here.Packed)
            : KeyAlteration(key, WrittenPitch.Step(head.Packed));
        return reader != alter ? reader : null;
    }

    /// <summary>The alteration <paramref name="key"/> gives diatonic <paramref name="step"/>,
    /// in quarter tones as <see cref="WrittenPitch.Quarters"/> is.</summary>
    private static int KeyAlteration(KeySignature key, int step)
    {
        if (key.Custom != null)
        {
            foreach (var (s, a) in KeySignature.DecodeCustom(key.Custom))
                if (s == step)
                    return 2 * a;
            return 0;
        }
        return 2 * Music.KeySpelling.Alteration(step, key.Sharps);
    }

    /// <summary>
    /// Re-reads each main item's <c>LeadingGrace</c> head accidentals off the grace items
    /// that stand before it in <paramref name="items"/> — the run
    /// <c>MeasureCollector.DeriveGraceColumns</c> made the columns from, one column per note,
    /// chord or rest, in order. A run that does not line up column for column is left alone.
    /// </summary>
    private static void SyncLeadingGrace(MusicItem[] items)
    {
        for (int m = 0; m < items.Length; m++)
        {
            var lead = items[m] switch
            {
                NoteItem n => n.LeadingGrace,
                ChordItem c => c.LeadingGrace,
                RestItem r => r.LeadingGrace,
                _ => default,
            };
            if (lead.IsDefaultOrEmpty)
                continue;
            var run = new List<MusicItem>();
            for (int j = m - 1; j >= 0 && items[j].GraceTime; j--)
                if (items[j] is NoteItem or ChordItem { Notes.Length: > 0 } or RestItem)
                    run.Insert(0, items[j]);
            if (run.Count != lead.Length)
                continue;
            ImmutableArray<GraceColumnInfo>.Builder? b = null;
            for (int k = 0; k < run.Count; k++)
            {
                var heads = lead[k].Heads;
                var newHeads = heads;
                for (int h = 0; h < heads.Length; h++)
                {
                    string? acc = run[k] switch
                    {
                        NoteItem n when n.StaffPosition == heads[h].StaffPosition => n.Accidental,
                        ChordItem c => c.Notes.FirstOrDefault(x => x.StaffPosition == heads[h].StaffPosition).Accidental,
                        _ => heads[h].Accidental,
                    };
                    if (acc != heads[h].Accidental)
                        newHeads = newHeads.SetItem(h, heads[h] with { Accidental = acc });
                }
                if (newHeads != heads)
                    (b ??= lead.ToBuilder())[k] = lead[k] with { Heads = newHeads };
            }
            if (b == null)
                continue;
            var synced = b.MoveToImmutable();
            items[m] = items[m] switch
            {
                NoteItem n => n with { LeadingGrace = synced },
                ChordItem c => c with { LeadingGrace = synced },
                RestItem r => r with { LeadingGrace = synced },
                _ => items[m],
            };
        }
    }

    /// <summary>
    /// The score-level grace groups' columns re-read off their main items' <c>LeadingGrace</c>
    /// (<see cref="SyncLeadingGrace"/> keeps those current) — the copy the grace engraver
    /// draws from. <paramref name="voicesOfStaff"/> answers a global staff index's voices.
    /// </summary>
    public static void SyncGraceNotes(List<GraceNoteItem> graceNotes,
        Func<int, ImmutableArray<Voice>> voicesOfStaff)
    {
        for (int g = 0; g < graceNotes.Count; g++)
        {
            var gn = graceNotes[g];
            var voices = voicesOfStaff(gn.StaffIndex);
            if (voices.IsDefaultOrEmpty || gn.VoiceIndex < 0 || gn.VoiceIndex >= voices.Length)
                continue;
            var measures = voices[gn.VoiceIndex].Measures;
            if (gn.MeasureIndex < 0 || gn.MeasureIndex >= measures.Length)
                continue;
            var items = measures[gn.MeasureIndex].Items;
            if (gn.MainNoteItemIndex < 0 || gn.MainNoteItemIndex >= items.Length)
                continue;
            var lead = items[gn.MainNoteItemIndex] switch
            {
                NoteItem n => n.LeadingGrace,
                ChordItem c => c.LeadingGrace,
                RestItem r => r.LeadingGrace,
                _ => default,
            };
            if (lead.IsDefaultOrEmpty || lead.Length != gn.Columns.Length)
                continue;
            ImmutableArray<GraceColumnInfo>.Builder? b = null;
            for (int k = 0; k < lead.Length; k++)
            {
                var heads = gn.Columns[k].Heads;
                if (heads.Length != lead[k].Heads.Length)
                    continue;
                var newHeads = heads;
                // …and the head's POSITION (session 952): an ottava that covers the run moved the
                // main item's LeadingGrace by whole octaves (OttavaTransposer), and the group is
                // the copy the grace engraver places and draws from.
                for (int h = 0; h < heads.Length; h++)
                    if (heads[h].StaffPosition != lead[k].Heads[h].StaffPosition
                        || heads[h].Accidental != lead[k].Heads[h].Accidental)
                        newHeads = newHeads.SetItem(h, heads[h] with
                        {
                            StaffPosition = lead[k].Heads[h].StaffPosition,
                            Accidental = lead[k].Heads[h].Accidental,
                        });
                if (newHeads != heads)
                    (b ??= gn.Columns.ToBuilder())[k] = gn.Columns[k] with { Heads = newHeads };
            }
            if (b != null)
                graceNotes[g] = new GraceNoteItem(gn.Type, b.MoveToImmutable(), gn.MeasureIndex,
                    gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex, gn.ColumnItemIndices)
                { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = gn.CrossStaffIndex };
        }
    }

    /// <summary>Whether <paramref name="a"/> sounds before <paramref name="b"/>: in one voice,
    /// by the order written; across voices, by moment — a grace before its main note's moment,
    /// and two heads at one moment not at all.</summary>
    private static bool Earlier(Head a, Head b)
    {
        if (a.Voice == b.Voice)
            return a.Item < b.Item;
        int byOnset = a.Onset.CompareTo(b.Onset);
        return byOnset < 0 || (byOnset == 0 && a.GraceRank < b.GraceRank);
    }

    /// <summary>Whether a tie from <paramref name="previous"/> (the voice's last sounding
    /// item) carries into a head at this position and pitch.</summary>
    private static bool TiedInto(MusicItem? previous, int staffPosition, int midi)
    {
        switch (previous)
        {
            case NoteItem { HasTieStart: true } n:
                return n.StaffPosition == staffPosition && n.Midi == midi;
            case ChordItem { HasTieStart: true } c:
                foreach (var m in c.Notes)
                    if (m.StaffPosition == staffPosition && m.Midi == midi)
                        return c.Ties(m);
                return false;
            default:
                return false;
        }
    }

    /// <summary>The glyph for <paramref name="alter"/> after <paramref name="previous"/>, both
    /// in quarter tones — with the restoring natural when it steps down inside one sign, as
    /// the walk's <c>GetDisplayAccidental</c> spells it, and by the walk's own table
    /// (<c>MeasureCollector.AlterationName</c>): null where that has no glyph.</summary>
    private static string? Name(int alter, int previous, bool extraNatural)
    {
        bool restore = extraNatural && alter != 0 && Math.Abs(alter) < Math.Abs(previous)
            && previous * alter > 0;
        return MeasureCollector.AlterationName(alter, restore);
    }
}
