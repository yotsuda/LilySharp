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

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Tablature post-pass over already-collected voices: it reconciles tie strings and
/// then assigns every tab note a concrete string for the staff's tuning. Pulled out
/// of <see cref="MeasureCollector"/> as a self-contained collaborator — it touches no
/// collection state, only the voice it's given, and accumulates its own warnings.
/// </summary>
internal sealed class TabResolver
{
    private readonly List<TabTieStringWarning> _tieWarnings = new();
    private readonly List<TabRangeWarning> _rangeWarnings = new();

    /// <summary>Tab notes pitched outside the fretboard's range.</summary>
    public IReadOnlyList<TabRangeWarning> RangeWarnings => _rangeWarnings;

    private readonly List<TabFit> _fits = new();

    /// <summary>Each resolved tab voice's sounding pitches on its tuning — what
    /// <c>TabRangeValidator</c> asks whether a whole octave would put on the strings.</summary>
    public IReadOnlyList<TabFit> Fits => _fits;

    private readonly List<TabStringUnplayableWarning> _stringWarnings = new();

    /// <summary>Written string numbers that cannot fret their pitch (and are ignored).</summary>
    public IReadOnlyList<TabStringUnplayableWarning> StringWarnings => _stringWarnings;

    /// <summary>Records a written string that cannot fret <paramref name="sounding"/> —
    /// the same 0..24 test <see cref="Tunings.CalculateFret"/> applies before it looks
    /// elsewhere. A string number past the tuning is not this warning's (it names no
    /// string at all).</summary>
    private void CheckWrittenString(int sourcePosition, int sounding, int? written, int[] tun)
    {
        if (written is not int s)
            return;
        if (s < 1 || s > tun.Length)
        {
            // A string the tuning does not have (found 2026-11-13, grammar evaluation 3: `\7`
            // and `\9` on a six-string guitar passed with no word, the string chosen again).
            _stringWarnings.Add(new TabStringUnplayableWarning(sourcePosition, s, 0, tun.Length));
            return;
        }
        int fret = sounding - tun[tun.Length - s];
        if (fret < 0 || fret > 24)
            _stringWarnings.Add(new TabStringUnplayableWarning(sourcePosition, s, fret));
    }

    private readonly List<TabChordOneStringWarning> _chordOneStringWarnings = new();

    /// <summary>Chords with two notes written on one string, both playable there.</summary>
    public IReadOnlyList<TabChordOneStringWarning> ChordOneStringWarnings => _chordOneStringWarnings;

    /// <summary>Records each string two members of a chord are written on, counting only a
    /// member that string can play: one it cannot is LYS5003's and is chosen again.</summary>
    private void CheckChordStrings(ChordItem chord, int shift, int[] tun)
    {
        int seen = 0, reported = 0;
        foreach (var cn in chord.Notes)
        {
            if (cn.StringNumber is not int s || s < 1 || s > tun.Length || !IsTabPlaceable(cn.Midi + shift, tun))
                continue;
            int fret = cn.Midi + shift - tun[tun.Length - s];
            if (fret < 0 || fret > 24)
                continue;
            int bit = 1 << s;
            if ((seen & bit) != 0 && (reported & bit) == 0)
            {
                _chordOneStringWarnings.Add(new TabChordOneStringWarning(chord.SourcePosition, s));
                reported |= bit;
            }
            seen |= bit;
        }
    }

    /// <summary>Ties whose two ends carry conflicting explicit string numbers.</summary>
    public IReadOnlyList<TabTieStringWarning> TieWarnings => _tieWarnings;

    private readonly List<TabSlideAcrossStringsWarning> _slideWarnings = new();

    /// <summary>Slides (<c>@slide</c>, <c>@glissando</c>) whose two notes no one string of the
    /// tuning plays, drawn across two strings (LYS5005).</summary>
    public IReadOnlyList<TabSlideAcrossStringsWarning> SlideWarnings => _slideWarnings;

    /// <summary>
    /// Resolves ties for tab rendering across a single voice. The destination of a
    /// tie is flagged <see cref="NoteItem.IsTieTarget"/> (its fret number is hidden
    /// on a tab staff) and string numbers are reconciled along the tie:
    /// <list type="bullet">
    /// <item>both notes carry an explicit <c>\N</c> that disagree → a warning (a tie
    /// holds one string); the source string is kept.</item>
    /// <item>only the destination carries <c>\N</c> → the source ADOPTS it (so the
    /// struck note sits on the held string).</item>
    /// </list>
    /// Voices with no ties are returned unchanged (no rebuild), so non-tied scores —
    /// and all notation rendering — are byte-for-byte identical.
    /// </summary>
    public Voice ResolveVoiceTabTies(Voice voice)
    {
        bool anyTie = voice.Measures.Any(m => m.Items.Any(it => it is NoteItem { HasTieStart: true } or ChordItem { HasTieStart: true }));
        if (!anyTie)
            return voice;

        // A measure's items are copied only when a write lands in it (the idiom of
        // ResolveTabStrings below): every read goes through ItemAt, so a source the walk has
        // rewritten is read rewritten, and a measure no tie touches keeps its items and its
        // Measure. MEASURED (session 508, Release, the reader's corpus, eight forward
        // keystrokes a book): copying every measure of a tied voice was 6,421 B a keystroke —
        // 0.84 voices of 102 measures, most of them tie-free.
        var measures = voice.Measures;
        var work = new MusicItem[]?[measures.Length];
        MusicItem[] Work(int mi) => work[mi] ??= measures[mi].Items.ToArray();
        MusicItem ItemAt(int mi, int ii) => work[mi] is { } w ? w[ii] : measures[mi].Items[ii];
        int pendingMi = -1, pendingIi = -1; // the note awaiting its tie destination

        for (int mi = 0; mi < measures.Length; mi++)
        {
            for (int ii = 0; ii < measures[mi].Items.Length; ii++)
            {
                if (ItemAt(mi, ii) is not NoteItem note)
                    continue;

                if (pendingMi >= 0)
                {
                    var src = (NoteItem)ItemAt(pendingMi, pendingIi);
                    int? srcStr = src.StringNumber;
                    int? dstStr = note.StringNumber;

                    if (srcStr.HasValue && dstStr.HasValue && srcStr != dstStr)
                        _tieWarnings.Add(new TabTieStringWarning(
                            note.SourcePosition, srcStr.Value, dstStr.Value));
                    else if (!srcStr.HasValue && dstStr.HasValue)
                    {
                        Work(pendingMi)[pendingIi] = src with { StringNumber = dstStr };
                        srcStr = dstStr;
                    }

                    // The destination keeps the held string (for chained ties) and
                    // is hidden on the tab staff.
                    note = note with { IsTieTarget = true, StringNumber = dstStr ?? srcStr };
                    Work(mi)[ii] = note;
                    pendingMi = -1;
                }

                pendingMi = note.HasTieStart ? mi : -1;
                pendingIi = ii;
            }
        }

        // …and a tie into or out of a CHORD: every member the item before holds (the same
        // pitch, tied) is a tie's destination too, on the string it is held on. Only
        // note-to-note ties were followed until grammar evaluation 4 (2026-11-13, rock/r-03):
        // `<f,\6 c\5 f\4>8~ q4.` printed 3-3-3 twice.
        // LILYPOND-REF: scm/tablature.scm:186-224 tab-note-head::handle-ties — per note head.
        MusicItem? before = null;
        for (int mi = 0; mi < measures.Length; mi++)
            for (int ii = 0; ii < measures[mi].Items.Length; ii++)
            {
                var item = ItemAt(mi, ii);
                if (item is not (NoteItem or ChordItem) || item is NoteItem { IsPitchlessSlash: true })
                    continue;
                if (before is ChordItem { HasTieStart: true } held)
                {
                    if (item is ChordItem into)
                    {
                        var members = into.Notes.ToBuilder();
                        for (int k = 0; k < members.Count; k++)
                            foreach (var source in held.Notes)
                                if (source.Midi == members[k].Midi && held.Ties(source))
                                {
                                    members[k] = members[k] with { IsTieTarget = true, StringNumber = members[k].StringNumber ?? source.StringNumber };
                                    break;
                                }
                        Work(mi)[ii] = item = into with { Notes = members.ToImmutable() };
                    }
                    else if (item is NoteItem { IsTieTarget: false } single && held.Notes.Any(n => n.Midi == single.Midi))
                        Work(mi)[ii] = item = single with
                        {
                            IsTieTarget = true,
                            StringNumber = single.StringNumber ?? held.Notes.First(n => n.Midi == single.Midi).StringNumber,
                        };
                }
                else if (before is NoteItem { HasTieStart: true } one && item is ChordItem onto)
                {
                    var members = onto.Notes.ToBuilder();
                    for (int k = 0; k < members.Count; k++)
                        if (members[k].Midi == one.Midi)
                        {
                            members[k] = members[k] with { IsTieTarget = true, StringNumber = members[k].StringNumber ?? one.StringNumber };
                            break;
                        }
                    Work(mi)[ii] = item = onto with { Notes = members.ToImmutable() };
                }
                before = item;
            }

        var rebuilt = ImmutableArray.CreateBuilder<Measure>(measures.Length);
        for (int mi = 0; mi < measures.Length; mi++)
            rebuilt.Add(work[mi] is { } w ? measures[mi] with { Items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(w) } : measures[mi]);
        return voice with { Measures = rebuilt.MoveToImmutable() };
    }

    /// <summary>
    /// Gives every note of a chord its own string for a tuning, so two fret numbers
    /// never collide on one line. Explicit <c>\N</c> notes are pinned; the rest are
    /// assigned highest pitch first, each taking its lowest-fret FREE string (a free
    /// playable string failing only for genuinely out-of-range pitches).
    /// </summary>
    /// <remarks>
    /// A pitch the strings can play but no FREE string can — the chord has more such notes than
    /// strings left for them — leaves the tab's copy of the chord and is said (LYS5006,
    /// <see cref="NoStringWarnings"/>), as LilyPond warns "No string for pitch" and kills the note
    /// (scm/translation-functions.scm determine-frets, <c>kill-note!</c>). Until the external
    /// review of 2026-12-21 (item 21) it was put on a free string at a fret past the range, or on
    /// a string already taken: two fret numbers on one line, unplayable, without a word.
    /// </remarks>
    private ImmutableArray<ChordNoteInfo> AssignChordStrings(
        ImmutableArray<ChordNoteInfo> notes, int[] tun, int shift, int sourcePosition)
    {
        int n = tun.Length;
        var result = notes.ToArray();
        var dropped = new bool[notes.Length];
        var used = new bool[n + 1]; // 1-based string numbers

        foreach (var cn in notes)
            if (cn.StringNumber is int s && s >= 1 && s <= n)
                used[s] = true;

        foreach (int i in Enumerable.Range(0, notes.Length).OrderByDescending(k => notes[k].Midi))
        {
            if (notes[i].StringNumber is int es && es >= 1 && es <= n)
                continue; // keep explicit \N
            int midi = notes[i].Midi + shift;
            int best = -1, bestFret = int.MaxValue;
            for (int str = 1; str <= n; str++)
            {
                if (used[str]) continue;
                int fret = midi - tun[n - str]; // string `str` → tuning index n-str
                if (fret < 0 || fret > 24) continue;
                if (fret < bestFret) { bestFret = fret; best = str; }
            }
            if (best == -1 && IsTabPlaceable(midi, tun))
            {
                // Playable, but every string that plays it is taken (the remarks).
                _noStringWarnings.Add(new TabNoStringWarning(sourcePosition, midi));
                dropped[i] = true;
                continue;
            }
            if (best == -1)
            {
                // No FREE string frets this pitch within 0-24. Still prefer a free
                // string (least out of range) so two out-of-range notes in the chord
                // never land on the same line; only if every string is already taken
                // do we fall back to a possibly-shared best-effort string.
                int bestDist = int.MaxValue;
                for (int str = 1; str <= n; str++)
                {
                    if (used[str]) continue;
                    int fret = midi - tun[n - str];
                    int dist = fret < 0 ? -fret : fret - 24;
                    if (dist < bestDist) { bestDist = dist; best = str; }
                }
                if (best == -1)
                    best = Tunings.CalculateFret(midi, tun, 0).stringNum; // no free string at all
            }
            if (best >= 1 && best <= n)
                used[best] = true;
            result[i] = notes[i] with { StringNumber = best };
        }
        if (System.Array.IndexOf(dropped, true) < 0)
            return System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(result);
        var kept = ImmutableArray.CreateBuilder<ChordNoteInfo>(result.Length);
        for (int i = 0; i < result.Length; i++)
            if (!dropped[i])
                kept.Add(result[i]);
        return kept.ToImmutable();
    }

    private readonly List<TabNoStringWarning> _noStringWarnings = new();

    /// <summary>Chord members the strings play but no free string can, left out of the tab
    /// (LYS5006).</summary>
    public IReadOnlyList<TabNoStringWarning> NoStringWarnings => _noStringWarnings;

    /// <summary>
    /// Takes every accidental away from a tab staff's own copy of a voice: a tablature
    /// context has no Accidental grob at all.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/engraver-init.ly:1189 (TabVoice) and :1213 (TabStaff) —
    /// <c>\remove Accidental_engraver</c>, both under the comment "No accidental in
    /// tablature !". The engraver makes Accidental and AccidentalSuggestion grobs, so
    /// removing it removes both; and a grob that is never created neither draws nor
    /// RESERVES — it is absent from the paper column's spacing boxes and from every rod.
    /// <para>
    /// Lily# decides accidentals once per PART
    /// (<c>MeasureCollector.GetDisplayAccidental</c>, which is
    /// lily/accidental-engraver.cc's default style), and that runs before the score spec
    /// binds the part to a staff — so a part written in F# major and shown as tablature
    /// carried naturals that nothing draws. They were not inert:
    /// <see cref="Svg.Layout.SpacingRules.MusicalColumnLeftReach"/> read them, which on
    /// probe TKT took every tab note's leftward reach from 0.100000 to 1.234272 — 1.13 ss
    /// of blank paper in front of each fret number, and through the measure's spring-0
    /// minimum a moved line start (ledger key
    /// <c>line-start.time-to-first-note.tab-keyed</c>, whose LilyPond side is an IDENTITY
    /// with tab-concert and so measures this defect and nothing else).
    /// </para>
    /// <para>
    /// This rewrites the TAB staff's own copy of the voice, which is exactly the context
    /// boundary LilyPond removes the engraver at: the same part shown on a notation staff
    /// beside it keeps its accidentals. ⚠️ A shared paper column therefore still sees the
    /// NOTATION staff's accidental at that moment, as LilyPond's does — removing an
    /// engraver empties one context, not the column.
    /// </para>
    /// </remarks>
    public static Voice RemoveAccidentals(Voice voice)
    {
        // Copied on the first strip only — the items of a measure, and the measure list of
        // the voice: a tab voice spells few accidentals, and one that spells none comes back
        // as the same instance without having built anything. MEASURED (session 508, Release,
        // the reader's corpus, eight forward keystrokes a book): copying every measure's items
        // to look for one was 4,945 B a keystroke, 73.96 measures.
        var measures = voice.Measures;
        ImmutableArray<Measure>.Builder? rebuilt = null;

        for (int mi = 0; mi < measures.Length; mi++)
        {
            var measure = measures[mi];
            var source = measure.Items;
            MusicItem[]? items = null;
            for (int i = 0; i < source.Length; i++)
            {
                var stripped = WithoutAccidentals(source[i]);
                if (!ReferenceEquals(stripped, source[i]))
                    (items ??= source.ToArray())[i] = stripped;
            }
            if (items is not null && rebuilt is null)
            {
                rebuilt = ImmutableArray.CreateBuilder<Measure>(measures.Length);
                for (int k = 0; k < mi; k++)
                    rebuilt.Add(measures[k]);
            }
            rebuilt?.Add(items is not null ? measure with { Items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(items) } : measure);
        }

        return rebuilt is not null ? voice with { Measures = rebuilt.MoveToImmutable() } : voice;
    }

    /// <summary>The voice with no fingering on any note: a tab's copy of a part some notation
    /// staff of the score also draws (the digits are the staff's; MeasureCollector's tab
    /// pass says when).</summary>
    public static Voice RemoveFingerings(Voice voice)
    {
        ImmutableArray<Measure>.Builder? rebuilt = null;
        for (int mi = 0; mi < voice.Measures.Length; mi++)
        {
            var items = voice.Measures[mi].Items;
            ImmutableArray<MusicItem>.Builder? changed = null;
            for (int ii = 0; ii < items.Length; ii++)
            {
                MusicItem? plain = items[ii] switch
                {
                    NoteItem { Fingering: not null } note => note with { Fingering = null },
                    ChordItem chord when chord.Notes.Any(n => n.Fingering != null)
                        => chord with { Notes = ImmutableArray.CreateRange(chord.Notes, n => n with { Fingering = null }) },
                    _ => null,
                };
                if (plain != null)
                    (changed ??= items.ToBuilder())[ii] = plain;
            }
            if (changed != null)
                (rebuilt ??= voice.Measures.ToBuilder())[mi] = voice.Measures[mi] with { Items = changed.ToImmutable() };
        }
        return rebuilt == null ? voice : voice with { Measures = rebuilt.ToImmutable() };
    }

    /// <summary>One item without its accidentals, or the SAME instance when it had none —
    /// so a tab score that spells no accidental is not rebuilt at all.</summary>
    private static MusicItem WithoutAccidentals(MusicItem item) => item switch
    {
        NoteItem note when note.Accidental != null || note.EditorialAccidental != null
                           || note.LineStartAccidental != null
                           || GraceHasAccidental(note.LeadingGrace)
            => note with
            {
                Accidental = null,
                EditorialAccidental = null,
                LineStartAccidental = null,
                LeadingGrace = WithoutGraceAccidentals(note.LeadingGrace),
            },
        ChordItem chord when chord.Notes.Any(n => n.Accidental != null || n.LineStartAccidental != null)
                             || GraceHasAccidental(chord.LeadingGrace)
            => chord with
            {
                Notes = ImmutableArray.CreateRange(chord.Notes, n => n with { Accidental = null, LineStartAccidental = null }),
                LeadingGrace = WithoutGraceAccidentals(chord.LeadingGrace),
            },
        _ => item,
    };

    /// <summary>True when any HEAD of any column carries an accidental — a grace chord has
    /// one per pitch, so the question is asked of the heads and not of the column.</summary>
    private static bool GraceHasAccidental(ImmutableArray<GraceColumnInfo> grace)
    {
        foreach (var column in grace)
            foreach (var head in column.Heads)
                if (head.Accidental != null)
                    return true;
        return false;
    }

    private static ImmutableArray<GraceColumnInfo> WithoutGraceAccidentals(
        ImmutableArray<GraceColumnInfo> grace)
        => GraceHasAccidental(grace)
            ? ImmutableArray.CreateRange(grace, g => g with
                {
                    Heads = ImmutableArray.CreateRange(
                        g.Heads, h => h with { Accidental = null }),
                })
            : grace;

    /// <summary>A sounding pitch is playable when some string frets it at 0..24.</summary>
    private static bool IsTabPlaceable(int sounding, int[] tun) => Tunings.IsFrettable(sounding, tun);

    /// <summary>
    /// Assigns every tab note a concrete string for a staff's tuning so the fret
    /// number, the stem and the beam all read one consistent value. Explicit <c>\N</c>
    /// (or tie-adopted) strings are kept, and a pitch written with <c>\N</c> earlier in the SAME
    /// bar keeps that string (reset at the bar line); every other note's string is chosen by
    /// <see cref="TabFingeringPlanner"/>, which plans the whole voice at once.
    /// Tuning-dependent, so it runs per tab staff after the score is assembled.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE BAR-LONG REUSE IS A DECISION, NOT AN OVERSIGHT, and it is the one place a
    /// reader is most likely to mistake for a bug — so it is written down here, where
    /// the "fix" would be made: after <c>c( g'\2) g g4</c> on a bass, all three g's print the
    /// fifth fret of the second string. LilyPond puts the two unmarked ones back on the open
    /// first string (measured on 2.26.0, 2026-08-16, on the twin of that book) — its chooser
    /// takes the first string from the top with a playable fret and remembers nothing.
    /// <para>
    /// USER DECISION (2026-08-16, session 179): keep the reuse. One pitch keeps one
    /// fingering through a bar, which is what a player reads; the difference from
    /// LilyPond is accepted, as it already is for the fingering planner this resolver is
    /// built on (LILYSHARP-OWN and deliberately not LilyPond's). REFINED 2026-09-14: only a
    /// WRITTEN string carries through the bar; a chosen one is the planner's to choose again
    /// (Amanda section A2 bar 7).
    /// </para>
    /// <para>
    /// What the planner is told about each note: its sounding pitch; the string it must be on (a
    /// written <c>\N</c>, the same pitch written with <c>\N</c> earlier in the bar, or a chord's
    /// assignment); how long the hand has to get there from the previous note (rests included);
    /// whether the hand is free before it (a rest, a fall on the previous note, a leap of an
    /// octave or more); and whether a slur or a tie joins it to the previous note.
    /// </para>
    /// </remarks>
    public Voice ResolveTabStrings(Voice voice, TuningType tuning, ClefType clef = ClefType.Treble,
        int transposition = 0, IReadOnlySet<(int Measure, int Item)>? falls = null, int capo = 0,
        IReadOnlySet<(int Measure, int Item)>? legatos = null)
    {
        // `capo` is for the WORDS of a range warning only: the frets already count from it,
        // through `transposition` (RenderSpecParser.ParseTab takes the capo off the shift).
        int[] tun = Tunings.GetTuning(tuning);
        int shift = Tunings.SoundingShift(clef, transposition);
        int lowestOpen = tun.Min();
        int handSpan = Tunings.HandSpanFor(tuning);

        // A measure's items are copied only when a write lands in it (the idiom of
        // MeasureCollector.ResolveBeamStemDirections): every read goes through ItemAt, so a
        // write is seen by the reads after it, and an untouched measure is never copied.
        var measures = voice.Measures;
        var work = new MusicItem[]?[measures.Length];
        MusicItem[] Work(int mi) => work[mi] ??= measures[mi].Items.ToArray();
        MusicItem ItemAt(int mi, int ii) => work[mi] is { } w ? w[ii] : measures[mi].Items[ii];
        int itemCount = 0;
        foreach (var bar in measures) itemCount += bar.Items.Length;
        // Lent, and given back cleared once the plan has been read back (see t_plan).
        var scratch = t_plan ?? new PlanScratch();
        t_plan = null;
        var events = scratch.Events;
        var refs = scratch.Refs;
        events.EnsureCapacity(itemCount);
        refs.EnsureCapacity(itemCount);

        double time = 0, previousOnset = double.NaN;
        int? previousMidi = null;
        bool restSince = false, previousSlurStart = false, previousFall = false, previousSlide = false, previousGlissando = false;

        var barWritten = new Dictionary<int, int>(); // written MIDI -> its written string, this bar
        var sounding = new List<int>();
        _fits.Add(new TabFit(voice.Name, tuning, sounding));
        // The events of the last bar that had any: what a `%` bar plays again (below).
        int lastBarFirst = 0, lastBarEnd = 0;
        for (int mi = 0; mi < measures.Length; mi++)
        {
            barWritten.Clear();
            int barFirst = events.Count;
            for (int ii = 0; ii < measures[mi].Items.Length; ii++)
            {
                var item = ItemAt(mi, ii);
                double onset = time;
                time += item.Duration.ToDouble();

                // ⚠️ A `%` BAR IS NOT A REST. Its bar is a spacer here (the sign stands for the
                // music, RestItem.IsRepetitionSpacer), and the planner read that as silence: the
                // hand "free" after the bar before, so that bar's last notes were planned with
                // nothing after them — the same open-string bar came out 0 0 0 0 0 0 0 0 before
                // a written bar and 0 0 0 0 0 5 2 5 before a `%` (grammar evaluation 4,
                // 2026-11-13, rock/r-04; the `@mp` there was a bystander). The hand plays the
                // bar again, so the planner is told the bar again: its events, with no item to
                // write a string back to.
                if (item is RestItem { IsRepetitionSpacer: true } && lastBarEnd > lastBarFirst)
                {
                    for (int k = lastBarFirst; k < lastBarEnd; k++)
                    {
                        var again = events[k];
                        events.Add(k == lastBarFirst
                            ? again with { TimeToMove = double.IsNaN(previousOnset) ? 1.0 : onset - previousOnset, HandFree = restSince, SlurFromPrevious = false, TiedFromPrevious = false, AfterFall = false, SlideFromPrevious = false, GlissandoFromPrevious = false }
                            : again);
                        refs.Add((-1, -1));
                    }
                    previousOnset = time - item.Duration.ToDouble() / (lastBarEnd - lastBarFirst);
                    previousMidi = events[^1].Midi;
                    previousSlurStart = previousSlide = previousGlissando = previousFall = false;
                    restSince = false;
                    continue;
                }

                if (item is RestItem)
                {
                    restSince = true;
                    continue;
                }

                int midi, fixedString, chordLow = 0, chordHigh = 0;
                bool slurEnd, slurStart, tied = false;
                if (item is ChordItem chord)
                {
                    // Each chord note needs its OWN string, else two fret numbers land on the
                    // same line and overlap into one; the chord's shape is then fixed, and the
                    // planner only places the hand around it.
                    foreach (var cn in chord.Notes)
                        if (IsTabPlaceable(cn.Midi + shift, tun))
                            CheckWrittenString(chord.SourcePosition, cn.Midi + shift, cn.StringNumber, tun);
                    CheckChordStrings(chord, shift, tun);
                    foreach (var cn in chord.Notes)
                    {
                        sounding.Add(cn.Midi + shift);
                        if (!IsTabPlaceable(cn.Midi + shift, tun))
                            _rangeWarnings.Add(new TabRangeWarning(chord.SourcePosition, cn.Midi + shift < lowestOpen, capo, cn.Midi + shift + capo));
                    }
                    // A member no string frets leaves the TAB's copy of the chord, as a single
                    // note there is hidden (TabOutOfRange) and as LYS5002 says ("was omitted from
                    // the tab"). Found 2026-11-13 below the lowest string: it was clamped to fret
                    // 0 of the lowest string — under `capo 2` the open low E of an E chord printed
                    // 0, the capo's fret, on top of the member that string really plays. Above
                    // the 24th fret until session 1446: `<c''' f'''>` on a guitar printed the
                    // f''' at fret 25 of the first string and dropped the c''' it took that
                    // string from (LYS5006). A chord no member of which has a string is left as
                    // it was.
                    var members = chord.Notes;
                    if (members.Any(cn => !IsTabPlaceable(cn.Midi + shift, tun)) && members.Any(cn => IsTabPlaceable(cn.Midi + shift, tun)))
                        members = members.RemoveAll(cn => !IsTabPlaceable(cn.Midi + shift, tun));
                    var newNotes = AssignChordStrings(members, tun, shift, chord.SourcePosition);
                    Work(mi)[ii] = chord with { Notes = newNotes };
                    if (newNotes.Length == 0) continue;
                    var low = newNotes.MinBy(cn => cn.Midi)!;
                    midi = low.Midi + shift;
                    fixedString = low.StringNumber ?? 0;
                    chordLow = int.MaxValue; chordHigh = 0;
                    foreach (var cn in newNotes)
                    {
                        int f = Tunings.CalculateFret(cn.Midi + shift, tun, cn.StringNumber ?? 0).fret;
                        if (f <= 0) continue;
                        chordLow = System.Math.Min(chordLow, f);
                        chordHigh = System.Math.Max(chordHigh, f);
                    }
                    if (chordLow == int.MaxValue) chordLow = 0;
                    slurEnd = chord.HasSlurEnd;
                    slurStart = chord.HasSlurStart;
                }
                else if (item is NoteItem harmonic && harmonic.HarmonicFret > 0)
                {
                    // A natural harmonic at a fret (owner-approved 2026-11-13, grammar evaluation
                    // 3): the item carries what the harmonic SOUNDS, and the tab shows where it is
                    // played — the fret, on the open string the writer wrote. This staff's own
                    // copy is put back there: the string's open pitch plus the fret, on that
                    // string, so the fret number, the stem and the beam all come out as for a
                    // note stopped at the fret (and the page draws the number in angle brackets,
                    // SharedRenderer.DrawTabFret). The string is the written `\N` when that string
                    // is open at the note, else the lowest string that is; a note that is no open
                    // string here (LYS4073) takes the string it would be fretted on.
                    // LILYPOND-REF: ly/music-functions-init.ly harmonicByFret — TabNoteHead.stencil
                    //   prints the fret given, on the string of the note written.
                    int open = harmonic.Midi - Music.Harmonics.NaturalSemitones(harmonic.HarmonicFret) + shift;
                    int onString = Music.Harmonics.OpenString(open, tun, harmonic.StringNumber);
                    if (onString == 0)
                        onString = Tunings.CalculateFret(open, tun, harmonic.StringNumber ?? 0).stringNum;
                    midi = tun[tun.Length - onString] + harmonic.HarmonicFret;
                    Work(mi)[ii] = harmonic with { Midi = midi - shift, StringNumber = onString };
                    sounding.Add(open);
                    fixedString = onString;
                    slurEnd = harmonic.HasSlurEnd;
                    slurStart = harmonic.HasSlurStart;
                    tied = harmonic.IsTieTarget;
                }
                else if (item is NoteItem note)
                {
                    midi = note.Midi + shift;
                    if (!note.IsPitchlessSlash)
                        sounding.Add(midi);
                    if (!IsTabPlaceable(midi, tun))
                    {
                        bool below = midi < lowestOpen;
                        // A slash note (`/4`) has no pitch (MeasureCollector.CreateSlashNoteItem:
                        // Midi 0): it has no place on a fretboard and the tab leaves it out, but
                        // it is no note written an octave too low — no LYS5002 (2026-10-01;
                        // LilySharp-Omr's report #14: a comping bar warned once per slash).
                        if (!note.IsPitchlessSlash)
                            _rangeWarnings.Add(new TabRangeWarning(note.SourcePosition, below, capo, midi + capo));
                        // No string frets it: below the lowest it would clamp to a wrong open
                        // string (fret 0), above the 24th fret to the lowest string at a fret
                        // past 24 (until session 1446 an f''' on a guitar printed 49 on the low
                        // E) — hide it on the tab entirely instead (see NoteItem).
                        if (!note.TabOutOfRange)
                        {
                            Work(mi)[ii] = note with { TabOutOfRange = true };
                        }
                    }
                    else
                        CheckWrittenString(note.SourcePosition, midi, note.StringNumber, tun);
                    if (note.StringNumber is int written)
                    {
                        fixedString = written;
                        barWritten[note.Midi] = written;
                    }
                    else
                    {
                        fixedString = barWritten.TryGetValue(note.Midi, out var inherited) ? inherited : 0;
                    }
                    slurEnd = note.HasSlurEnd;
                    slurStart = note.HasSlurStart;
                    tied = note.IsTieTarget;
                }
                else
                {
                    continue;
                }

                bool leapt = previousMidi is { } prev && System.Math.Abs(midi - prev) >= Tunings.LeapResetInterval;
                events.Add(new TabEvent(
                    midi, fixedString,
                    double.IsNaN(previousOnset) ? 1.0 : onset - previousOnset,
                    HandFree: restSince || previousFall || leapt,
                    SlurFromPrevious: previousSlurStart && slurEnd && !leapt,
                    ChordLow: chordLow, ChordHigh: chordHigh,
                    TiedFromPrevious: tied, AfterFall: previousFall,
                    SlideFromPrevious: previousSlide && item is NoteItem && !restSince,
                    GlissandoFromPrevious: previousGlissando && item is NoteItem && !restSince));
                refs.Add((mi, ii));

                previousOnset = onset;
                previousMidi = midi;
                previousSlurStart = slurStart;
                // …and a hammer-on or a pull-off is one string as a slide is: the finger hammers
                // onto, or pulls off, the string the note before is sounding on (grammar
                // evaluation 4, 2026-11-13, rock/r-06: `f'8@pullOff( d')` was the first string's
                // 1 and the second string's 3). A plain slur stays the planner's to cross (the
                // owner's decision on TabEvent.SlurFromPrevious).
                // The drawn slide alone (`@slide`, `@glissando`): what the bass planner keeps on
                // one string (owner's decision 2026-11-13) and what LYS5005 is about.
                previousGlissando = item is NoteItem { HasGlissando: true };
                previousSlide = item is NoteItem { HasGlissando: true }
                    // ⚠️ Only under the slur that draws it (`f'8@pullOff( d')`): the letter alone,
                    // on a note no curve leaves, names a technique and joins nothing
                    // (test/tab-technique-letters).
                    || (item is NoteItem { HasSlurStart: true } && legatos != null && legatos.Contains((mi, ii)));
                previousFall = falls != null && falls.Contains((mi, ii));
                restSince = false;
            }
            // (A `%` bar's replayed events are not a bar to play again from: the bar it
            // repeats stays the one.)
            if (events.Count > barFirst && refs[barFirst].Measure >= 0)
                (lastBarFirst, lastBarEnd) = (barFirst, events.Count);
        }

        // A bass plays by the planner fitted to the owner's bass books, frozen (BassFingeringPlanner);
        // every other fretted instrument by the general one.
        var strings = Tunings.IsBass(tuning)
            ? BassFingeringPlanner.Plan(events, tun)
            : TabFingeringPlanner.Plan(events, tun, handSpan);
        for (int k = 0; k < refs.Count; k++)
        {
            var (mi, ii) = refs[k];
            if (mi < 0)
                continue; // a `%` bar's replay: nothing drawn there
            if (ItemAt(mi, ii) is NoteItem note && !note.StringNumber.HasValue && strings[k] > 0)
                Work(mi)[ii] = WithString(note, strings[k]);
            // A slide whose two notes no one string plays (LYS5005; owner's decision 2026-11-13,
            // "@slide stays on one string"): the planners left both ends where they stand
            // without the slide, and the writer is told, at the note the slide leaves.
            if (k > 0 && events[k].GlissandoFromPrevious && refs[k - 1].Measure >= 0
                && !TabEvent.ShareAString(events[k - 1].Midi, events[k].Midi, tun)
                && ItemAt(mi, ii) is NoteItem { TabOutOfRange: false, StringNumber: int to }
                && ItemAt(refs[k - 1].Measure, refs[k - 1].Item) is NoteItem { TabOutOfRange: false, StringNumber: int from } left
                && from != to)
                _slideWarnings.Add(new TabSlideAcrossStringsWarning(left.SourcePosition, from, to));
        }
        events.Clear();
        refs.Clear();
        t_plan = scratch;

        // Each work array is this call's own and never written again, so it is WRAPPED —
        // ImmutableArray.Create(array) copies it whole (session 503; the same in this file's
        // other rebuilds).
        var rebuilt = ImmutableArray.CreateBuilder<Measure>(voice.Measures.Length);
        for (int mi = 0; mi < measures.Length; mi++)
            rebuilt.Add(work[mi] is { } w ? measures[mi] with { Items = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(w) } : measures[mi]);
        return voice with { Measures = rebuilt.MoveToImmutable() };
    }

    /// <summary>
    /// The event list <see cref="ResolveTabStrings"/> hands the planner and the list of the
    /// items those events came from — lent from one pair the thread keeps between voices.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 464's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 0.74 resolutions a keystroke at 469 events each (max 1,147), and every event
    /// list was unreachable by the time the render returned — 12,775 B a keystroke for the
    /// events alone. <see cref="TabFingeringPlanner.Plan"/> reads the events into its own
    /// trellis and returns a fresh array, so neither list outlives the call.
    /// <para>
    /// Renting takes the pair out of the drawer (session 421's idiom) and the clearing is on
    /// give, after the plan's strings have been written back. A call that throws loses the
    /// pair rather than parking it dirty. WHAT IT RETAINS is two emptied lists at the thread's
    /// longest tab voice; a <see cref="TabEvent"/> holds no references.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static PlanScratch? t_plan;

    /// <summary>
    /// <c>note with { StringNumber = stringNumber }</c> — or the copy an earlier resolution made
    /// of this very note on this string, when that copy is still what the <c>with</c> would build.
    /// </summary>
    /// <remarks>
    /// The collect resume adopts the previous keystroke's item instances, and every tab note
    /// without a written string was copied here again on each keystroke: MEASURED (session 601,
    /// the reader's corpus, 1,880 pitch keystrokes) the copies were most of the final score's
    /// items that were a new object with the old content (42% of all items, after the splice's
    /// own copies went). A copy is the input's init-only fields plus the string, so for the SAME
    /// input instance it differs from a new one only in what has changed on the input since:
    /// its three beam stamps, the one mutation on this model (<see cref="NoteItem.StampBeam"/> —
    /// the bake clears and re-stamps the adopted instances in place). They are compared, and a
    /// copy whose stamps no longer match is not handed out.
    /// Keyed weakly by the input: an entry lives as long as the note a recording still holds.
    /// </remarks>
    private static NoteItem WithString(NoteItem note, int stringNumber)
    {
        if (s_stringCopies.TryGetValue(note, out var copy)
            && copy.StringNumber == stringNumber
            && copy.StemUpOverride == note.StemUpOverride
            && copy.BeamId == note.BeamId
            && copy.PureBeamedStemTip == note.PureBeamedStemTip)
            return copy;
        copy = note with { StringNumber = stringNumber };
        s_stringCopies.AddOrUpdate(note, copy);
        return copy;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NoteItem, NoteItem> s_stringCopies = new();

    private sealed class PlanScratch
    {
        public readonly List<TabEvent> Events = new();
        public readonly List<(int Measure, int Item)> Refs = new();
    }
}
