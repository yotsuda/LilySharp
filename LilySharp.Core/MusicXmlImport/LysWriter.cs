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
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;

namespace LilySharp.Core.MusicXmlImport;

/// <summary>
/// The bounded half of the importer: serializes an <see cref="ImportDocument"/> to
/// idiomatic Lily# source. It is written as the INVERSE of the pitch/duration/
/// annotation grammar — there is no general AST-to-<c>.lys</c> pretty-printer to
/// reuse (<c>PartSectionRegrouper</c> preserves music text verbatim). Output
/// is <c>octave absolute</c> so the register is explicit and unambiguous.
/// </summary>
internal static partial class LysWriter
{
    public static string Write(ImportDocument doc, ImportReport report, bool relativeOctave = false)
    {
        var sb = new StringBuilder();

        // Lily# resets the relative-octave reference at each section, so relative works
        // for the by-section volta layout too — each section is its own stream.
        var firstMeasures = doc.Parts.Count > 0 ? doc.Parts[0].Measures : new List<ImportMeasure>();
        // Endings first (the richer shape), then a plain repeat. ⚠️ THE SECOND CALL IS NOT AN
        // OPTIMISATION: an import writes its repeats in the `form` (owner's decision 2026-11-14,
        // docs/inline-repeat-design.md Q2 — the spelling it took on 2026-08-31, when a repeat
        // in the music was LYS1034). A short ending may one day stay in the section instead.
        // Anything else is one flat section played once. Either is then cut again at the
        // rehearsal marks and at the bars that state a key, time or clef (CutPoints).
        // ⚠️ The flat section runs to the LONGEST part's end, not the first part's: a first
        // part with no bars at all (a round trip of inporder.lys) must not empty the others.
        int longest = doc.Parts.Count > 0 ? doc.Parts.Max(p => p.Measures.Count) : 0;
        var cuts = TryFactorVoltas(firstMeasures) ?? TryFactorPlainRepeats(firstMeasures, report)
            ?? new VoltaLayout([new VoltaSegment("A", 0, longest, EndBar: true)], HiddenLabel("A"));
        BringSyllablesToTheSungVoice(doc, report);
        KeepSyllablesOutOfSlurs(doc, report);
        var systemStarts = SystemStarts(doc);
        var marks = CutPoints(RehearsalMarks(doc), doc, systemStarts);
        var header = HeaderState(doc, cuts.Segments.Select(s => s.Start).Concat(marks.Keys));
        // A part that opens in a key of its own — a transposing instrument's, in a score that
        // prints each part as its player reads it — has that key as its HOME (its header's
        // `key`): its sections are read against it, not against the file's.
        var homeKeys = doc.Parts.ToDictionary(p => p, p => HomeKey(doc, p));
        var directives = doc.Parts.ToDictionary(p => p,
            p => Directives(doc, p, (header.Time, homeKeys[p] ?? header.Key), systemStarts, report));
        var layout = SplitAtMarks(cuts, CuttableMarks(marks, cuts, doc, report), doc);
        CutSpansAtSectionEdges(doc, layout, report);
        bool useRelative = relativeOctave;

        // ---- header ----
        // Absolute is the unambiguous default; relative octave (Lily#'s file default)
        // gives more compact, hand-written-style output when requested.
        sb.Append(useRelative ? "octave relative\n" : "octave absolute\n");
        if (!string.IsNullOrWhiteSpace(doc.Title))
            sb.Append("title \"").Append(EscapeString(doc.Title!)).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(doc.Subtitle))
            sb.Append("subtitle \"").Append(EscapeString(doc.Subtitle!)).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(doc.Composer))
            sb.Append("composer \"").Append(EscapeString(doc.Composer!)).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(doc.Poet))
            sb.Append("poet \"").Append(EscapeString(doc.Poet!)).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(doc.Arranger))
            sb.Append("arranger \"").Append(EscapeString(doc.Arranger!)).Append("\"\n");
        if (!string.IsNullOrWhiteSpace(doc.Copyright))
            sb.Append("copyright \"").Append(EscapeString(doc.Copyright!)).Append("\"\n");
        sb.Append('\n');

        WritePaper(sb, doc.Paper);

        if (doc.Tempo is int tempo)
            sb.Append(TempoText(tempo, doc.TempoWords ?? doc.TempoWordsAlone, doc.TempoCountHidden)).Append('\n');
        else if (doc.TempoWordsAlone is { } wordsAlone)
            sb.Append(TempoText(null, wordsAlone, false)).Append('\n');

        // Opening time/key/clef come from the first measure that declares them.
        var (firstTime, firstKey) = header;
        if (firstTime is { } t0)
            sb.Append("time ").Append(t0.Beats).Append('/').Append(t0.BeatType).Append('\n');
        if (firstKey is { } k0)
            sb.Append("key ").Append(KeyToLily(k0, report)).Append('\n');
        if (doc.Capo is { } capo and > 0)
            sb.Append("capo ").Append(capo).Append('\n');
        sb.Append('\n');

        // ---- part declarations ----
        foreach (var part in doc.Parts)
        {
            sb.Append("part ").Append(part.SafeName)
              .Append(" { clef ").Append(part.Clef);
            // A fretted part says so (MusicXmlReader.DeclareFretted): its `@vibrato` is the
            // guitarist's wavy line only there. The clef written above stays the part's own.
            if (part.Instrument is { } instrument)
                sb.Append(" instrument ").Append(instrument);
            if (part.Tuning is { } tuning)
                sb.Append(" tuning ").Append(tuning);
            if (part.MidiInstrument is { } sound)
                sb.Append(" midiInstrument \"").Append(EscapeString(sound)).Append('"');
            if (part.PedalStyle is { } pedalStyle)
                sb.Append(" pedal ").Append(pedalStyle);
            // <transpose> comes back as `transposition`, the same knob that produced it. The
            // clef's own octave has already been subtracted — see ImportPart.
            // One or two octaves are their markers (⚠️ two are `15mb`, not `8vb`: this used to
            // write 8vb for any multiple of 12 and quietly halved a doubly-transposing part on
            // the way in); any other shift is the PITCH a written middle C sounds (2026-11-15:
            // a B♭ clarinet's −2 is `transposition bes`), where it was a warning and a part
            // imported at written pitch.
            if (part.TranspositionSemitones is { } semis && semis != 0)
            {
                string? marker = semis switch
                {
                    -12 => "8vb", 12 => "8va", -24 => "15mb", 24 => "15ma", _ => null,
                };
                sb.Append(" transposition ")
                  .Append(marker ?? Svg.Model.InstrumentDefaults.TranspositionPitchOf(semis));
            }
            // …and a part declared as an instrument that carries a shift of its own (a bass's
            // octave) which the file does not state is written at its sounding pitch: "none".
            else if ((part.Instrument != null
                         ? Svg.Model.InstrumentDefaults.GetTransposition(part.Instrument)
                         : part.Tuning != null
                             ? Tablature.Tunings.TuningTransposition(Tablature.Tunings.Parse(part.Tuning))
                             : 0) != 0)
            {
                sb.Append(" transposition ").Append(Svg.Model.InstrumentDefaults.TranspositionPitchOf(0));
            }
            if (homeKeys[part] is { } home)
                sb.Append(" key ").Append(KeyToLily(home, report));
            sb.Append(" }\n");
        }
        sb.Append('\n');

        // ---- sections + structure ----
        WriteSections(sb, doc, layout, directives, report, useRelative);

        // ---- score: one staff per part; split staves regroup into a grand staff ----
        // The part carrying lyrics places them EXPLICITLY, by band order — one
        // `lyrics NAME` row per verse directly under the part's staff (score = a
        // vertical stack of bands: the row follows the staff above it). No auto-attach; an unreferenced block would
        // be a LYS4006 error.
        var scoreLyricPart = doc.Parts.FirstOrDefault(HasLyrics);
        sb.Append("score {\n");
        // Each part's groups, outer first — the source's part-groups, then its own split into
        // a grand staff. A run of parts sharing a group's key is that group's block.
        var open = new List<string>();
        foreach (var part in doc.Parts)
        {
            var path = part.Groups.ToList();
            if (part.StaffGroup is { } split)
                path.Add((split, "grandStaff"));
            int keep = 0;
            while (keep < open.Count && keep < path.Count && open[keep] == path[keep].Key)
                keep++;
            while (open.Count > keep)
            {
                open.RemoveAt(open.Count - 1);
                sb.Append(new string(' ', 2 + 2 * open.Count)).Append("}\n");
            }
            for (int d = keep; d < path.Count; d++)
            {
                sb.Append(new string(' ', 2 + 2 * open.Count)).Append(path[d].Kind).Append(" {\n");
                open.Add(path[d].Key);
            }
            string indent = new(' ', 2 + 2 * open.Count);
            sb.Append(indent).Append(part.Tab == ImportTab.Only ? "tab " : "staff ").Append(part.SafeName).Append(StaffLabel(part))
                .Append(LyricRowLines(part, scoreLyricPart, indent)).Append('\n');
            // The TAB staff the file set under the notation staff (MusicXmlReader: Tab).
            if (part.Tab == ImportTab.Beside)
                sb.Append(indent).Append("tab ").Append(part.SafeName).Append('\n');
        }
        while (open.Count > 0)
        {
            open.RemoveAt(open.Count - 1);
            sb.Append(new string(' ', 2 + 2 * open.Count)).Append("}\n");
        }
        sb.Append("}\n");

        return sb.ToString();
    }

    /// <summary>The staff's printed label (<see cref="ImportPart.Label"/>), or nothing.</summary>
    private static string StaffLabel(ImportPart part)
        => part.Label is { } label ? " \"" + EscapeString(label) + "\"" : "";

    // ---- paper ------------------------------------------------------------

    /// <summary>
    /// Writes the page the source stated as a <c>paper { }</c> block — only the keys it
    /// stated, so everything else keeps the paper block's own (a4) defaults.
    /// </summary>
    /// <remarks>
    /// Values arrive in millimetres (the reader owns the tenths bridge) and are written
    /// to two decimals: one tenth is about 0.18mm at the common scaling, so 0.01mm
    /// out-resolves the source's own unit while trimming the noise a tenths-times-scale
    /// product carries (a 1190.55-tenths A4 width must read back as a width, not as a
    /// 15-digit decimal).
    /// </remarks>
    private static void WritePaper(StringBuilder sb, ImportPaper? paper)
    {
        if (paper == null)
            return;
        (string Key, double? Mm)[] entries =
        [
            ("paperWidth", paper.WidthMm), ("paperHeight", paper.HeightMm),
            ("leftMargin", paper.LeftMm), ("rightMargin", paper.RightMm),
            ("topMargin", paper.TopMm), ("bottomMargin", paper.BottomMm),
        ];
        if (!entries.Any(e => e.Mm != null))
            return;
        sb.Append("paper {\n");
        foreach (var (key, mm) in entries)
        {
            if (mm is { } value)
                sb.Append("  ").Append(key).Append(' ')
                  .Append(value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
                  .Append("mm\n");
        }
        sb.Append("}\n\n");
    }

    // ---- sections ---------------------------------------------------------

    // Every section the layout cut, each part's music for its measures, then the form that
    // plays them. A flat piece is one section A played once (`form { ~A }`) — reached only
    // when the piece has NO repeat barline at all: a repeat is cut into sections and spelled in
    // the form (LYS1034, TryFactorPlainRepeats). With endings, the repeat + volta brackets live
    // in the form (Body played twice, End1 the first time, End2 the second).
    private static void WriteSections(
        StringBuilder sb, ImportDocument doc, VoltaLayout layout, Dictionary<ImportPart, PartDirectives> directives,
        ImportReport report, bool relative)
    {
        var lyricPart = doc.Parts.FirstOrDefault(HasLyrics);
        foreach (var seg in layout.Segments)
        {
            sb.Append("section ").Append(seg.Name).Append(" {\n");
            if (PickupOf(doc, seg.Start) is { } pickup)
                sb.Append("  partial ").Append(pickup).Append('\n');
            foreach (var part in doc.Parts)
            {
                sb.Append("  ").Append(part.SafeName).Append(" {\n");
                sb.Append("    ").Append(WriteMusicRange(part, seg, report, relative, directives[part])).Append('\n');
                sb.Append("  }\n");
            }
            // Lyrics for just this section's measures, so each ending sings its own text.
            foreach (var sung in doc.Parts.Where(HasLyrics))
                foreach (var line in WriteLyrics(sung, lyricPart!, seg.Start, seg.End, report))
                    sb.Append("  ").Append(line).Append('\n');
            sb.Append("}\n\n");
        }
        // `~`: the sections are the importer's, not the source's — their labels are not
        // printed (see HiddenLabel).
        if (layout.Segments.Count == 1)
            sb.Append("form { ").Append(layout.Structure).Append(" }\n\n");
        else
            sb.Append("form {\n  ").Append(layout.Structure).Append("\n}\n\n");
    }

    /// <summary>A stretch of measures [Start, End) written as one section.</summary>
    /// <param name="EndBar">Whether the section closes on its last measure's own bar line. A
    /// section that ends at a repeat or an ending leaves that bar to the form.</param>
    private sealed record VoltaSegment(string Name, int Start, int End, bool EndBar = false);
    private sealed record VoltaLayout(IReadOnlyList<VoltaSegment> Segments, string Structure);

    /// <summary>
    /// Cuts every section of <paramref name="layout"/> again before each measure that carries a
    /// rehearsal mark, so the book's sections are the source's own: a section per mark, named
    /// after it where its text can name one, and the form plays them in order where it played
    /// the uncut section.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Until 2026-10-01 a piece with no repeat came back as ONE section holding every bar, the
    /// marks written inline (<c>@mark("A")</c> … <c>@mark("H")</c>) — a book nobody could
    /// rearrange or read by its form. The mark itself stays where the source put it, as
    /// <c>@mark</c> on its note: the section's label is still hidden (<see cref="HiddenLabel"/>),
    /// so the page prints exactly what it printed before.
    /// </para>
    /// <para>
    /// The cut is at the start of the mark's MEASURE, wherever in the bar the mark stands: a
    /// section boundary inside a bar would leave two short bars.
    /// </para>
    /// <para>
    /// Only the marks <see cref="CuttableMarks"/> lets through arrive here.
    /// </para>
    /// </remarks>
    private static VoltaLayout SplitAtMarks(VoltaLayout layout, SortedDictionary<int, string?> marks, ImportDocument doc)
    {
        if (marks.Count == 0)
            return layout;

        // Names already taken: the layout's own sections and the parts.
        var used = new HashSet<string>(layout.Segments.Select(s => s.Name), StringComparer.Ordinal);
        used.UnionWith(doc.Parts.Select(p => p.SafeName));
        string Unique(string name)
        {
            string candidate = name;
            for (int k = 2; !used.Add(candidate); k++)
                candidate = name + k;
            return candidate;
        }

        // ⚠️ A flat piece's one section is named A, which is also the commonest mark: once it
        // is cut, its unmarked opening bars are the piece's Intro, and A stays free for the mark.
        bool flat = layout.Segments.Count == 1 && layout.Segments[0].EndBar;
        if (flat)
            used.Remove(layout.Segments[0].Name);

        var segments = new List<VoltaSegment>();
        string structure = layout.Structure;
        foreach (var seg in layout.Segments)
        {
            var bounds = new List<int> { seg.Start };
            bounds.AddRange(marks.Keys.Where(i => i > seg.Start && i < seg.End));
            if (bounds.Count == 1)
            {
                segments.Add(seg);
                continue;
            }
            bounds.Add(seg.End);
            var names = new List<string>();
            // A cut no mark names (a key, time or clef statement, or a mark that cannot name a
            // section) continues the name before it: A, A2, A3; after mark B, B2. "Intro" only
            // where a mark follows — a piece cut at its key changes alone has no intro.
            bool marked = bounds.Any(b => marks.GetValueOrDefault(b) != null);
            string run = seg.Name;
            int count = 1;
            for (int k = 0; k + 1 < bounds.Count; k++)
            {
                string name;
                if (marks.GetValueOrDefault(bounds[k]) is { } label && SectionNameFor(label) is { } fromMark
                        && !used.Contains(fromMark))
                    (name, run, count) = (Unique(fromMark), fromMark, 1);
                else if (k == 0)
                    (name, run, count) = flat ? (Unique(marked ? "Intro" : seg.Name), marked ? "Intro" : seg.Name, 1) : (seg.Name, seg.Name, 1);
                else
                    name = Unique(run + (char.IsAsciiDigit(run[^1]) ? "_" : "") + ++count);
                names.Add(name);
                bool last = k + 2 == bounds.Count;
                segments.Add(new VoltaSegment(name, bounds[k], bounds[k + 1], last ? seg.EndBar : true));
            }
            structure = CompiledRegex.Get(
                Regex.Escape(HiddenLabel(seg.Name)) + "(?![A-Za-z0-9_])").Replace(structure,
                string.Join(" ", names.Select(HiddenLabel)));
        }
        return new VoltaLayout(segments, structure);
    }

    /// <summary>The first rehearsal mark of each measure, in any part, voice or chord, by
    /// measure index.</summary>
    private static SortedDictionary<int, string> RehearsalMarks(ImportDocument doc)
    {
        var marks = new SortedDictionary<int, string>();
        foreach (var part in doc.Parts)
            for (int i = 0; i < part.Measures.Count; i++)
                foreach (var note in part.Measures[i].VoiceItems.Values.SelectMany(v => v).OfType<ImportNote>())
                    foreach (var art in note.Articulations)
                        if (MarkLabel(art) is { } label)
                            marks.TryAdd(i, label);
        return marks;
    }

    /// <summary>
    /// The marks a section may start at: every one but those a slur or a hairpin runs through.
    /// The others stay inside the section before them, as <c>@mark</c>, and the report says so.
    /// </summary>
    /// <remarks>
    /// A section boundary resets the meter, the key and the clef (SYNTAX_REFERENCE "Across a
    /// section boundary"), so a section starting where the one in force is not the file's says
    /// it again (<see cref="Directives"/>). Since 2026-10-02 that restatement draws nothing — it
    /// states what the section before left, and a section head that does is no change
    /// (MeasureBuilder.SectionHead, LILYSHARP-OWN, owner's decision; the twin omits it too).
    /// Until then such a mark was refused — the restatement printed a second, identical
    /// signature (Lab sessions/p734/imp, round trip of section-meter-resets-to-global-meter.lys:
    /// a 4/4 printed again at its mark B) — and Bohemian Rhapsody's G and H stayed inside F.
    /// <para>
    /// ⚠️ NOR WHERE A SLUR, A PHRASING SLUR OR A HAIRPIN RUNS ON PAST THE NEXT SECTION: a span
    /// open at a section's end is carried into the next section only and must end there, or it
    /// is cut and reported (LYS4023). An imported hairpin has no end of its own (the reader
    /// keeps no wedge stop) — the next dynamic or hairpin ends it — so one opened before a mark
    /// and followed by no dynamic until the mark after it cannot be cut there (round trip of
    /// hairpin-in-a-repeated-section.lys). A tie may cross anything.
    /// </para>
    /// </remarks>
    private static SortedDictionary<int, string?> CuttableMarks(
        SortedDictionary<int, string?> marks, VoltaLayout layout, ImportDocument doc, ImportReport report)
    {
        var starts = layout.Segments.Select(s => s.Start).ToHashSet();
        // Every place a section may start, so a span carried over a cut must end before the next.
        var bounds = starts.Concat(marks.Keys).Append(int.MaxValue).Distinct().Order().ToList();
        var result = new SortedDictionary<int, string?>();
        foreach (var (i, label) in marks)
        {
            // A pickup has no other place to be declared, and CutSpansAtSectionEdges sees to the
            // spans over it.
            if (starts.Contains(i) || PickupOf(doc, i) != null)
                result.Add(i, label);
            else if (!SpanRunsThrough(doc, i, bounds.First(b => b > i)))
                result.Add(i, label);
            // A statement left inside a section loses nothing: it is written where it stands.
            else if (label != null)
                report.Warn(i + 1, $"the rehearsal mark '{label}' does not start a section: a slur or "
                    + "hairpin open there would have to run on through the section after it.");
        }
        return result;
    }

    /// <summary>
    /// The places a section may start: the rehearsal marks (by their label), and every other bar
    /// past the first that states a key, time or clef again that its system's head does not
    /// explain (<see cref="Restatements"/>), with no label — and, in a piece with no rehearsal
    /// mark, every bar that changes one.
    /// </summary>
    /// <remarks>
    /// Owner's decision 2026-10-02. A <c>&lt;key&gt;</c> that changes nothing is in the file on
    /// purpose — MusicXML prints whatever <c>&lt;attributes&gt;</c> states (print-object defaults
    /// to yes); MuseScore, Finale and Sibelius write one only where it changes or where the user
    /// put one, and musicxml2ly turns every one into a <c>\key</c> that LilyPond draws. It used to
    /// be dropped here, so a <c>key!</c> exported to MusicXML came back without its <c>!</c>. The
    /// bar that states one is where a new section of the piece most often opens, so the book is
    /// cut there, and the statement is <c>key!</c> (<see cref="Directives"/>) — at a section's
    /// head, a plain one restating what the section before left would draw nothing
    /// (MeasureBuilder.SectionHead).
    /// <para>
    /// A change cuts only where no mark does: the marks are the score's own sections, and a
    /// change inside one is often a bar's detour (Bohemian Rhapsody's one-bar 6/4, 2/4 and 6/8
    /// would each have become a section of their own). Without marks, a change is the best
    /// guess at where a section opens.
    /// </para>
    /// </remarks>
    private static SortedDictionary<int, string?> CutPoints(
        SortedDictionary<int, string> marks, ImportDocument doc, HashSet<int> systemStarts)
    {
        var points = new SortedDictionary<int, string?>();
        foreach (var (i, label) in marks)
            points.Add(i, label);
        foreach (var part in doc.Parts)
        {
            var restated = Restatements(part, systemStarts);
            var (time, key, clef) = ((ImportTime?)null, (ImportKey?)null, (string?)null);
            for (int i = 0; i < part.Measures.Count; i++)
            {
                var m = part.Measures[i];
                bool changes = (time != null && m.Time is { } t && t != time)
                    || (key != null && m.Key is { } k && k != key)
                    || (part.StaffGroup == null && clef != null && m.Clef is { } c && c != clef);
                if (i > 0 && ((changes && marks.Count == 0) || restated[i] != default))
                    points.TryAdd(i, null);
                // A short implicit bar is a pickup, which only a section's head can declare.
                if (i > 0 && PickupOf(doc, i) != null)
                    points.TryAdd(i, null);
                (time, key) = (m.Time ?? time, KeyLeftBy(m) ?? m.Key ?? key);
                clef = m.Clef ?? clef;
            }
        }
        return points;
    }

    /// <summary>The key a bar leaves in force when one was written inside it
    /// (<see cref="ImportNote.KeyBefore"/>) — what the next bar's key is compared with — or null.</summary>
    private static ImportKey? KeyLeftBy(ImportMeasure measure)
    {
        ImportKey? left = null;
        foreach (var items in measure.VoiceItems.Values)
            foreach (var item in items)
                if (item is ImportNote { KeyBefore: { } key })
                    left = key;
        return left;
    }

    /// <summary>The bars a <c>&lt;print new-system="yes"&gt;</c> or <c>new-page</c> opens, in any
    /// part.</summary>
    private static HashSet<int> SystemStarts(ImportDocument doc)
    {
        var starts = new HashSet<int>();
        foreach (var part in doc.Parts)
            for (int i = 0; i < part.Measures.Count; i++)
                if (part.Measures[i].NewSystem)
                    starts.Add(i);
        return starts;
    }

    /// <summary>Which of the time, key and clef a bar states again without changing it.</summary>
    private readonly record struct Restated(bool Time, bool Key, bool Clef);

    /// <summary>
    /// Per measure of <paramref name="part"/>, the time, key and clef it states again, unchanged,
    /// after an earlier bar of the part stated them — except on a bar that opens a system: a
    /// writer that copies what a system's head prints (an optical reader, typically) restates
    /// the clef and key on every line, and those are not the score's (owner's decision
    /// 2026-10-02 — a section per line would be absurd).
    /// </summary>
    private static Restated[] Restatements(ImportPart part, HashSet<int> systemStarts)
    {
        var result = new Restated[part.Measures.Count];
        var (time, key, clef) = ((ImportTime?)null, (ImportKey?)null, (string?)null);
        for (int i = 0; i < part.Measures.Count; i++)
        {
            var m = part.Measures[i];
            if (!systemStarts.Contains(i))
                result[i] = new Restated(
                    time != null && m.Time == time,
                    key != null && m.Key == key,
                    part.StaffGroup == null && clef != null && m.Clef == clef);
            (time, key) = (m.Time ?? time, KeyLeftBy(m) ?? m.Key ?? key);
            clef = m.Clef ?? clef;
        }
        return result;
    }

    /// <summary>
    /// Whether, in any part or voice, a slur, phrasing slur or hairpin open at the start of
    /// measure <paramref name="cut"/> is not ended before measure <paramref name="next"/> (or
    /// the end of the part) — the one span a cut there would carry into a section and not end.
    /// </summary>
    private static bool SpanRunsThrough(ImportDocument doc, int cut, int next)
    {
        foreach (var part in doc.Parts)
            foreach (int voice in part.Measures.SelectMany(m => m.VoiceItems.Keys).Distinct())
            {
                bool slur = false, phrasing = false, hairpin = false;
                bool carried = false; // past the cut: only the spans open there are followed
                for (int i = 0; i < Math.Min(next, part.Measures.Count); i++)
                {
                    if (i == cut)
                    {
                        if (!slur && !phrasing && !hairpin)
                            break;
                        carried = true;
                    }
                    if (!part.Measures[i].VoiceItems.TryGetValue(voice, out var items))
                        continue;
                    foreach (var note in items.OfType<ImportNote>().Where(n => !n.ChordWithPrev))
                    {
                        // Close before open, the order the writer spells them in.
                        if (note.SlurStop) slur = false;
                        if (note.SlurStart && !carried) slur = true;
                        if (note.PhrasingSlurStop) phrasing = false;
                        if (note.PhrasingSlurStart && !carried) phrasing = true;
                        foreach (var art in note.Articulations)
                        {
                            // A new hairpin ends the one before it, as a dynamic does.
                            if (art is "cresc" or "decresc")
                                hairpin = !carried;
                            else if (IsDynamic(art) || art is "!cresc" or "!decresc")
                                hairpin = false;
                        }
                    }
                }
                if (carried && (slur || phrasing || hairpin))
                    return true;
            }
        return false;
    }

    /// <summary>A span open in one voice: its family, the name it opened with, its note, and the
    /// section (by order) it opened in.</summary>
    private sealed record OpenSpan(string Family, string Name, ImportNote Opener, int Section);

    /// <summary>
    /// Ends every span the section rule would not let cross, on the section's last note, and starts
    /// it again on the next section's first note if it goes on past there.
    /// </summary>
    /// <remarks>
    /// A span may cross one plain section edge, and must end in that next section; nothing but a
    /// tie may cross a repeat sign or an ending's edge (SYNTAX_REFERENCE "Across a section
    /// boundary", LYS4023), and an ottava carried over one would leave its notes at the wrong
    /// pitch. A MusicXML line knows nothing of this: until 2026-11-04 it was written as it stood,
    /// and the book did not compile clean (Kinkel op. 7/4: a pedal held over a repeat sign). An end
    /// on the next section's first note was only a line reaching the bar line, so it moves to the
    /// last note before the edge and nothing starts again.
    /// </remarks>
    private static void CutSpansAtSectionEdges(ImportDocument doc, VoltaLayout layout, ImportReport report)
    {
        if (layout.Segments.Count < 2)
            return;
        var plainEdge = new Dictionary<int, bool>();
        for (int k = 1; k < layout.Segments.Count; k++)
            plainEdge[layout.Segments[k].Start] = CompiledRegex.Get(
                Regex.Escape(HiddenLabel(layout.Segments[k - 1].Name)) + @"\s+"
                + Regex.Escape(HiddenLabel(layout.Segments[k].Name)) + "(?![A-Za-z0-9_])").IsMatch(layout.Structure);

        foreach (var part in doc.Parts)
        {
            bool staffAbove = HasLyrics(part);
            foreach (int voice in part.Measures.SelectMany(m => m.VoiceItems.Keys).Distinct().ToList())
            {
                var open = new Dictionary<string, OpenSpan>();
                int section = 0;
                ImportNote? last = null, lastPitched = null;
                for (int i = 0; i < part.Measures.Count; i++)
                {
                    if (plainEdge.TryGetValue(i, out bool plain))
                    {
                        section++;
                        foreach (var span in open.Values.ToList())
                        {
                            if (plain && span.Section == section - 1)
                                continue;
                            open.Remove(span.Family);
                            bool curve = span.Family is "slur" or "phrasing";
                            var next = FirstNoteFrom(part, voice, i, curve);
                            CutSpan(span, curve ? lastPitched : last, next, staffAbove);
                            report.Warn(i + 1, $"a {span.Family} line crosses a section edge Lily# lets no line cross, "
                                + "so it ends on the last note before the edge.");
                        }
                    }
                    if (!part.Measures[i].VoiceItems.TryGetValue(voice, out var items))
                        continue;
                    foreach (var note in items.OfType<ImportNote>().Where(n => !n.ChordWithPrev))
                    {
                        FollowSpans(note, open, section);
                        last = note;
                        if (!note.IsRest)
                            lastPitched = note;
                    }
                }
            }
        }
    }

    private static ImportNote? FirstNoteFrom(ImportPart part, int voice, int measure, bool pitched)
    {
        for (int i = measure; i < part.Measures.Count; i++)
            if (part.Measures[i].VoiceItems.TryGetValue(voice, out var items)
                && items.OfType<ImportNote>().FirstOrDefault(n => !n.ChordWithPrev && (!pitched || !n.IsRest)) is { } first)
                return first;
        return null;
    }

    /// <summary>The spans <paramref name="note"/> closes and opens, in the order it spells them.</summary>
    private static void FollowSpans(ImportNote note, Dictionary<string, OpenSpan> open, int section)
    {
        if (note.Articulations.Any(a => IsDynamic(a) || a == "niente"))
            open.Remove("hairpin");
        if (note.PhrasingSlurStop) open.Remove("phrasing");
        if (note.PhrasingSlurStart) open["phrasing"] = new OpenSpan("phrasing", "phrasingSlur", note, section);
        if (note.SlurStop) open.Remove("slur");
        if (note.SlurStart) open["slur"] = new OpenSpan("slur", "slur", note, section);
        foreach (var mark in note.Articulations)
        {
            if (mark == "treCorde")
                open.Remove("unaCorda");
            else if (mark.StartsWith('!') && MarkFamily(mark[1..]) is { } closes)
                open.Remove(closes);
            else if (MarkFamily(mark) is { } opens)
                open[opens] = new OpenSpan(opens, mark, note, section);
        }
    }

    /// <summary>The family of a span mark the reader writes, or null for any other mark.</summary>
    private static string? MarkFamily(string name) => name switch
    {
        "cresc" or "decresc" => "hairpin",
        "8va" or "8vb" or "15ma" or "15mb" => "ottava",
        "sustain" or "sostenuto" or "unaCorda" => name,
        _ => null,
    };

    /// <summary>Ends <paramref name="span"/> on <paramref name="last"/> instead of carrying it on to
    /// <paramref name="next"/>; a span that goes on past <paramref name="next"/> starts again there.</summary>
    /// <param name="staffAbove">The staff's own side for a hairpin (above over lyrics): a hairpin
    /// started again stands on the side it stood on, said where that is not the staff's.</param>
    private static void CutSpan(OpenSpan span, ImportNote? last, ImportNote? next, bool staffAbove)
    {
        if (last == null)
            return;
        // What ends it on the next section's first note, if anything does.
        bool endsThere = next != null && span.Family switch
        {
            "slur" => next.SlurStop,
            "phrasing" => next.PhrasingSlurStop,
            "hairpin" => next.Articulations.Any(a => IsDynamic(a) || a is "niente" or "cresc" or "decresc" or "!cresc" or "!decresc"),
            "unaCorda" => next.Articulations.Any(a => a is "!unaCorda" or "treCorde"),
            _ => next.Articulations.Contains("!" + span.Name),
        };
        if (endsThere && next != null)
        {
            switch (span.Family)
            {
                case "slur": next.SlurStop = false; break;
                case "phrasing": next.PhrasingSlurStop = false; break;
                default:
                    next.Articulations.Remove("!" + span.Name);
                    if (span.Family == "unaCorda")
                        next.Articulations.Remove("treCorde");
                    break;
            }
        }
        // Opened on the very note the section ends on, it has no length before the edge.
        if (span.Opener == last)
            RemoveOpen(span);
        else
            AddEnd(span, last);
        if (!endsThere && next != null)
            AddOpen(span, next, staffAbove);
    }

    private static void RemoveOpen(OpenSpan span)
    {
        switch (span.Family)
        {
            case "slur": span.Opener.SlurStart = false; break;
            case "phrasing": span.Opener.PhrasingSlurStart = false; break;
            default: span.Opener.Articulations.Remove(span.Name); break;
        }
    }

    private static void AddEnd(OpenSpan span, ImportNote note)
    {
        switch (span.Family)
        {
            case "slur": note.SlurStop = true; break;
            case "phrasing": note.PhrasingSlurStop = true; break;
            default: note.Articulations.Add("!" + span.Name); break;
        }
    }

    private static void AddOpen(OpenSpan span, ImportNote note, bool staffAbove)
    {
        switch (span.Family)
        {
            case "slur": note.SlurStart = true; break;
            case "phrasing":
                note.PhrasingSlurStart = true;
                note.PhrasingSlurPlacement = span.Opener.PhrasingSlurPlacement;
                note.PhrasingSlurLine = span.Opener.PhrasingSlurLine;
                break;
            default:
                note.Articulations.Add(span.Name);
                // A hairpin starts a line of its own on the next section's first note, so where
                // it stood before the edge is said there unless it is the staff's own. Until
                // session 1438 it took the staff's side, and the level that ended it, written to
                // follow the uncut line, went with it (Lab sessions/p1438/cut c1).
                if (span.Family == "hairpin" && span.Opener.HairpinSides is { } sides && sides.TryGetValue(span.Name, out bool above))
                {
                    (note.HairpinSides ??= new())[span.Name] = above;
                    if (above != staffAbove)
                        (note.SaidSides ??= new())[span.Name] = above;
                }
                break;
        }
    }

    /// <summary>The side a dynamic or a hairpin says after its name (<c>@f.up</c>,
    /// <see cref="ImportNote.SaidSides"/>), or nothing.</summary>
    private static string SaidSide(ImportNote note, string mark)
        => note.SaidSides != null && note.SaidSides.TryGetValue(mark, out bool above) ? (above ? ".up" : ".down") : "";

    // A dynamic mark as the reader spells one: it ends a hairpin.
    internal static bool IsDynamic(string articulation)
        // (…or as an editor's level, `p(editorial)`, 2026-11-13.)
        => DynamicRegex().IsMatch(articulation);

    [GeneratedRegex("^(p+|f+|m[pf]|s?f+z?|sfp+|fp|rf+z?|fz|sp+|n)(\\(editorial\\))?$")]
    private static partial Regex DynamicRegex();

    /// <summary>The text of a <c>mark("…")</c> articulation, or null for any other.</summary>
    private static string? MarkLabel(string articulation)
        => articulation.StartsWith("mark(\"", StringComparison.Ordinal) && articulation.EndsWith("\")", StringComparison.Ordinal)
            ? articulation[6..^2]
            : null;

    /// <summary>
    /// The section name a mark's text gives, or null when it cannot name one. Only a word
    /// opening with a capital: every keyword is lower case (SYNTAX_REFERENCE "Reserved Words"),
    /// save <c>R</c>, the bar rest. A text of digits alone ("12") names <c>M12</c>.
    /// </summary>
    private static string? SectionNameFor(string label)
    {
        if (label.Length > 0 && label.All(char.IsAsciiDigit))
            return "M" + label;
        if (label.Length == 0 || !char.IsAsciiLetterUpper(label[0]) || !label.All(char.IsAsciiLetterOrDigit) || label == "R")
            return null;
        return label;
    }

    /// <summary>Recognizes the common <c>[Intro] |: Body [1. End1] :| [2. End2]
    /// [Coda]</c> shape from the measures' repeat and ending markers, returning the
    /// sections + structure; null (→ flat layout) when there are no endings or the
    /// shape is not one we factor.</summary>
    private static VoltaLayout? TryFactorVoltas(List<ImportMeasure> measures)
    {
        int n = measures.Count;
        if (n == 0 || !measures.Any(m => m.EndingStart != null))
            return null;

        int end1Start = IndexWhere(measures, 0, m => m.EndingStart == 1);
        int end2Start = IndexWhere(measures, 0, m => m.EndingStart == 2);
        if (end1Start < 0 || end2Start < 0 || end1Start >= end2Start)
            return null;
        int end1Stop = IndexWhere(measures, end1Start, m => m.EndingStop);
        int end2Stop = IndexWhere(measures, end2Start, m => m.EndingStop);
        if (end1Stop < 0 || end2Stop < 0 || end2Start != end1Stop + 1)
            return null;

        // The repeated body runs from the |: (or the top if none) to the first ending.
        int repeatFwd = IndexWhere(measures, 0, m => m.RepeatForward);
        if (repeatFwd < 0 || repeatFwd > end1Start)
            repeatFwd = 0;
        if (repeatFwd >= end1Start)
            return null; // empty body

        var segments = new List<VoltaSegment>();
        var structure = new StringBuilder();
        if (repeatFwd > 0)
        {
            segments.Add(new VoltaSegment("Intro", 0, repeatFwd));
            structure.Append(HiddenLabel("Intro")).Append(' ');
        }
        segments.Add(new VoltaSegment("Body", repeatFwd, end1Start));
        segments.Add(new VoltaSegment("End1", end1Start, end1Stop + 1));
        segments.Add(new VoltaSegment("End2", end2Start, end2Stop + 1));
        structure.Append($"|: {HiddenLabel("Body")} [1. {HiddenLabel("End1")}] :| [2. {HiddenLabel("End2")}]");
        if (end2Stop + 1 < n)
        {
            segments.Add(new VoltaSegment("Coda", end2Stop + 1, n));
            structure.Append(' ').Append(HiddenLabel("Coda"));
        }
        return new VoltaLayout(segments, structure.ToString());
    }

    /// <summary>Factors plain repeats — <c>|: … :|</c> with no volta endings, in any number
    /// and including the back-to-back <c>:|:</c> — into named sections plus a form. Returns
    /// null when the measures hold no repeat barline at all, which is the one case that can
    /// still be written as one flat section.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ This exists because of LYS1034 (2026-08-31 to 2026-11-15): a repeat barline was legal
    /// only inside a <c>form</c>, so the flat layout's output — one section holding the whole piece with
    /// its <c>|:</c> / <c>:|</c> / <c>:|:</c> in it — stopped
    /// being a book Lily# accepts. The endings case already factored (TryFactorVoltas); this
    /// is the same move for the case that did not.
    /// </para>
    /// <para>
    /// The cut is exactly at the repeat bars: a <c>|:</c> opens BEFORE its measure, a
    /// <c>:|</c> closes AFTER its measure, and <c>:|:</c> is both on adjacent measures. Every
    /// stretch between cuts becomes a section, and the form says the order — which is what
    /// the rule is for. Sections are named <c>Sec1</c>, <c>Sec2</c>, … rather than after
    /// their musical role: this shape has no Intro/Body/Coda to read off, and a generated
    /// name that pretends otherwise would be a guess in the output.
    /// </para>
    /// <para>
    /// ⚠️ A <c>|:</c> the source never closes is CLOSED at the end of the piece and reported.
    /// The alternative was to bail out to the flat layout, and that no longer exists as a
    /// legal option — silently dropping the repeat would be the other way to make the book
    /// compile, and it would change the music without saying so.
    /// </para>
    /// </remarks>
    private static VoltaLayout? TryFactorPlainRepeats(List<ImportMeasure> measures, ImportReport report)
    {
        int n = measures.Count;
        if (n == 0 || !measures.Any(m => m.RepeatForward || m.BarlineRight == BarlineKind.RepeatEnd))
            return null;

        var segments = new List<VoltaSegment>();
        var structure = new StringBuilder();
        int segStart = 0;
        bool openRepeat = false;

        // Returns the name as the FORM writes it (label hidden); the segment keeps the bare name.
        string Cut(int start, int end)
        {
            string name = "Sec" + (segments.Count + 1);
            segments.Add(new VoltaSegment(name, start, end));
            return HiddenLabel(name);
        }

        for (int i = 0; i < n; i++)
        {
            if (measures[i].RepeatForward)
            {
                // A '|:' with music in front of it closes the stretch before it.
                if (i > segStart)
                {
                    if (structure.Length > 0) structure.Append(' ');
                    structure.Append(Cut(segStart, i));
                    segStart = i;
                }
                openRepeat = true;
            }
            if (measures[i].BarlineRight == BarlineKind.RepeatEnd)
            {
                string name = Cut(segStart, i + 1);
                if (structure.Length > 0) structure.Append(' ');
                // With no '|:' open this is the one-sided ':|' — repeat from the beginning of
                // the piece, which the form spells the same way the source did.
                structure.Append(openRepeat ? $"|: {name} :|" : $"{name} :|");
                openRepeat = false;
                segStart = i + 1;
            }
        }

        if (segStart < n)
        {
            string name = Cut(segStart, n);
            if (structure.Length > 0) structure.Append(' ');
            structure.Append(openRepeat ? $"|: {name} :|" : name);
            if (openRepeat)
                report.Warn("a repeat that the source opens and never closes is closed at the "
                    + "end of the piece — a repeat opens and closes in the form.");
        }
        else if (openRepeat)
        {
            // A '|:' on the very last barline, opening nothing. It has no body to repeat.
            report.Warn("a repeat opened on the last barline has nothing after it to repeat, "
                + "so it is dropped.");
        }

        // A repeat that closes where the next opens is one barline, ':|:' (owner's request
        // 2026-11-18: not ':| |:'). The two spell the same bars (FormVoltaTests), and the names
        // here never hold a sign.
        return new VoltaLayout(segments, structure.ToString().Replace(":| |:", ":|:", StringComparison.Ordinal));
    }

    /// <summary>
    /// A section of the importer's own making, as the form names it: with <c>~</c>, so its
    /// label does not print.
    /// </summary>
    /// <remarks>
    /// The names (<c>A</c>, <c>Intro</c>, <c>Body</c>, <c>End1</c>, <c>Sec1</c>…) are the
    /// importer's cuts, not labels the source prints: a label the source DOES print is its
    /// &lt;rehearsal&gt;, which arrives as <c>@mark</c>. Until 2026-09-30 the labels printed —
    /// every import opened with a boxed "A" — and once the rehearsals were read, a source's own
    /// mark on the first bar collided with that label (LYS4021, 270 times in 196 of 998 books).
    /// </remarks>
    private static string HiddenLabel(string name) => "~" + name;

    private static int IndexWhere(List<ImportMeasure> ms, int from, System.Func<ImportMeasure, bool> pred)
    {
        for (int i = from; i < ms.Count; i++)
            if (pred(ms[i]))
                return i;
        return -1;
    }

    // ---- music emission ---------------------------------------------------

    /// <summary>
    /// The <c>partial</c> value a bar opening a section declares, or null: a piece's first bar
    /// shorter than its meter, a later one the source calls implicit, or the short bar that makes up
    /// one bar with the short bar before it (a bar split around a double bar or a repeat sign, which
    /// not every source marks: Kinkel op. 10/4, 5/8 and 1/8).
    /// </summary>
    /// <remarks>
    /// Until 2026-11-04 the reader's <c>implicit</c> was not used: a pickup came back bare, with a
    /// warning on every part and the bar numbers one too high. A first bar that is short but not
    /// marked implicit is a pickup too (Dichterliebe 1): it can be nothing else in a meter.
    /// </remarks>
    private static string? PickupOf(ImportDocument doc, int bar)
    {
        if (doc.Parts.Count == 0 || bar >= doc.Parts[0].Measures.Count)
            return null;
        if (MeterAt(doc, bar) is not { } meter)
            return null;
        var length = LongestBar(doc, bar);
        if (length == Fraction.Zero || length >= meter)
            return null;
        if (bar > 0 && !doc.Parts.Any(p => bar < p.Measures.Count && p.Measures[bar].Implicit)
            && !(bar > 1 && LongestBar(doc, bar - 1) + length == meter))
            return null;
        for (int value = 1; value <= 128; value *= 2)
        {
            var written = new Fraction(1, value);
            var dot = written;
            for (int dots = 0; dots <= 2; dots++)
            {
                if (written == length)
                    return value + new string('.', dots);
                dot = new Fraction(dot.Numerator, dot.Denominator * 2);
                written += dot;
            }
        }
        // No one value spells it: a count of the note value that does (5/8 is `8*5`). A tuplet's
        // length has none, and the bar keeps its warning.
        return length.Denominator <= 128 && (length.Denominator & (length.Denominator - 1)) == 0
            ? length.Denominator + "*" + length.Numerator
            : null;
    }

    private static Fraction? MeterAt(ImportDocument doc, int bar)
    {
        ImportTime? time = null;
        for (int i = 0; i <= bar; i++)
            time = doc.Parts[0].Measures[i].Time ?? time;
        return time is { } meter ? new Fraction(meter.Beats, meter.BeatType) : null;
    }

    /// <summary>How long a bar's longest voice lasts, in any part: zero when none can be told.</summary>
    private static Fraction LongestBar(ImportDocument doc, int bar)
    {
        var longest = Fraction.Zero;
        foreach (var part in doc.Parts)
            if (bar < part.Measures.Count)
                foreach (var items in part.Measures[bar].VoiceItems.Values)
                    if (LengthOf(items) is { } length && length > longest)
                        longest = length;
        return longest;
    }

    /// <summary>
    /// The spacers that fill a voice's items out to the longest voice of the measure — the bar's
    /// length as the source has it (a pickup's too), whatever the meter says — or "" when they
    /// reach it, or when a length cannot be told (a whole-measure rest, a remainder no plain
    /// note value spells).
    /// </summary>
    internal static string SpacersToFill(ImportMeasure measure, List<ImportItem> items)
    {
        if (LengthOf(items) is not { } own)
            return "";
        var longest = Fraction.Zero;
        foreach (var other in measure.VoiceItems.Values)
        {
            if (LengthOf(other) is not { } length)
                return "";
            if (length > longest)
                longest = length;
        }
        var rest = longest - own;
        var values = new List<int>();
        for (int value = 1; value <= 128 && rest > Fraction.Zero; value *= 2)
        {
            var one = new Fraction(1, value);
            while (rest >= one)
            {
                values.Add(value);
                rest -= one;
            }
        }
        if (rest != Fraction.Zero)
            return "";
        // A value and its half are one dotted value: s4 s8 → s4.
        var spacers = new List<string>();
        for (int k = 0; k < values.Count; k++)
        {
            bool dot = k + 1 < values.Count && values[k + 1] == values[k] * 2;
            spacers.Add("s" + values[k] + (dot ? "." : ""));
            if (dot)
                k++;
        }
        return string.Join(" ", spacers);
    }

    /// <summary>How long a voice's items of one measure last; null for a whole-measure rest,
    /// whose length is its bar's.</summary>
    private static Fraction? LengthOf(List<ImportItem> items)
    {
        var total = Fraction.Zero;
        var tuplets = new Stack<Fraction>();
        var scale = new Fraction(1);
        foreach (var item in items)
        {
            if (item is not ImportNote note)
                continue;
            if (note.IsMeasureRest)
                return null;
            if (note.TupletStart is { } t && !note.ChordWithPrev)
            {
                tuplets.Push(scale);
                scale *= new Fraction(t.Normal, t.Actual);
            }
            if (!note.ChordWithPrev)
            {
                var value = new Fraction(1, note.NoteValue);
                var dotted = value;
                for (int d = 0; d < note.Dots; d++)
                {
                    value *= new Fraction(1, 2);
                    dotted += value;
                }
                total += dotted * scale;
                // A tremolo pair lasts its N pairs, where the items hold its two notes once.
                if (note.TremoloPairRepeat > 0)
                    total += new Fraction(2 * note.TremoloPairRepeat - 2, note.NoteValue) * scale;
            }
            if (note.TupletStop && tuplets.Count > 0)
                scale = tuplets.Pop();
        }
        return total;
    }

    private static readonly List<ImportItem> EmptyItems = new();

    /// <summary>How many bars a line of the written music holds at most. A bar line other than
    /// a plain one ends the line early.</summary>
    private const int BarsPerLine = 4;

    // The indent of a section's music: inside `section X {` and `part {`.
    private const string MusicIndent = "    ";

    // One part's music over a section's measures, voice-aware. Repeat and volta bars come
    // from the form, not the notes. Each section is its own relative-octave stream (Lily#
    // resets relative per section).
    private static string WriteMusicRange(
        ImportPart part, VoltaSegment seg, ImportReport report, bool relative, PartDirectives directives)
    {
        var voices = part.Measures.SelectMany(m => m.VoiceItems.Keys).Distinct().OrderBy(x => x).ToList();
        if (voices.Count <= 1)
            return WriteVoiceRange(part, voices.Count == 1 ? voices[0] : 1, seg, report, Rel(relative),
                directives, "\n" + MusicIndent, lead: true, alone: true);
        // Several voices on one staff → one parallel span. Ascending voice order puts voice 1
        // (the upper part, stems up) first. Each voice is its own relative-octave stream; the
        // staff's changes ride the first one only.
        return VoiceSpan(voices.Select(v =>
            WriteVoiceRange(part, v, seg, report, Rel(relative), v == voices[0] ? directives : null,
                "\n" + MusicIndent + "  ", lead: v == voices[0])));
    }

    /// <summary>Wraps several simultaneous streams in one span. <c>voice</c> opens the span
    /// ONCE and each further voice is another block (repeating the keyword is LYS0019); a
    /// further block starts on a line of its own.</summary>
    private static string VoiceSpan(IEnumerable<string> bodies)
        => "voice " + string.Join("\n" + MusicIndent, bodies.Select(b => "{ " + b + " }"));

    /// <summary>
    /// One voice's measures of a section, with the source's bar lines between them, broken
    /// into lines of <see cref="BarsPerLine"/> bars and after any bar line that is not plain.
    /// </summary>
    /// <remarks>
    /// Until 2026-10-01 a part's whole piece was written on ONE line — hundreds of bars, which
    /// no editor shows and no reader can find a bar in. A bar rest folded over several bars
    /// (<c>R1*8</c>) counts as one bar of the line.
    /// <para>
    /// A bar the voice has nothing in (owner's report 2026-10-27, homr.musicxml: a 6/8 piece's
    /// second voice, silent in most bars, came in as <c>r1</c> — four beats in a bar of three
    /// eighths twice): the staff's first voice writes a bar rest <c>R</c>, which lasts its bar in
    /// any meter; a further voice writes nothing — an empty bar, a spacer of its bar — for the
    /// source draws no rest there, the other voice holding the bar.
    /// </para>
    /// </remarks>
    private static string WriteVoiceRange(
        ImportPart part, int voice, VoltaSegment seg, ImportReport report, RelativeOctave? rel,
        PartDirectives? directives, string newline, bool lead, bool alone = false)
    {
        var sb = new StringBuilder();
        int start = seg.Start, end = Math.Min(seg.End, part.Measures.Count);
        int onLine = 0;
        for (int i = start; i < end;)
        {
            int bars = MultiRestSpan(part.Measures, i, end, voice);
            var items = part.Measures[i].VoiceItems.TryGetValue(voice, out var v) ? v : EmptyItems;
            if (directives != null)
                sb.Append(i == start ? directives.Opening[i] : directives.Changes[i]);
            // The bars before again, under the source's sign: `%`, or `%N` over N bars.
            int percent = alone ? PercentSpan(part.Measures, i, start, end, directives) : 0;
            if (percent > 0)
            {
                bars = percent;
                sb.Append(percent == 1 ? "%" : "%" + percent.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else
                sb.Append(items.Count > 0 ? WriteMeasureItems(items, report, rel, bars) : lead ? "R" : "");
            // A further voice that stops short of its bar is filled out with spacers (owner's
            // request 2026-10-27, homr.musicxml: a second voice with notes for half a bar and no
            // <forward> after them): what the source leaves blank stays blank, and the bar adds up.
            if (!lead && bars == 1 && items.Count > 0 && SpacersToFill(part.Measures[i], items) is { Length: > 0 } fill)
                sb.Append(' ').Append(fill);
            // The folded bars close at the LAST one's bar line.
            var last = part.Measures[i + bars - 1];
            // A bar this voice leaves blank is closed by a `|` of its own before a typed bar line:
            // on an empty span `||` and `|.` only decorate the bar behind them (MeasureBuilder.
            // HandleBarline), so `{ | || g'1 }` is ONE empty bar and g' stood a bar early, on the
            // page and in the sound, with nothing reported (lehmann-flapper5 bar 13).
            string closeBlank = !lead && items.Count == 0 && PlainOrDoubleBarline(last) != "|" ? "| " : "";
            // A fermata over the piece's closing bar line is an empty chord's after the last
            // note, which the page stands there (until session 1329 it was not read). Elsewhere
            // the same empty chord would put it on the next bar's first note, so a fermata over
            // a bar line within the piece is left out, as before.
            if (lead && last.BarFermata is { } fermata && i + bars == part.Measures.Count)
                sb.Append(" <>@").Append(fermata);
            i += bars;
            onLine++;
            if (i < end)
            {
                string bar = PlainOrDoubleBarline(last);
                sb.Append(' ').Append(closeBlank).Append(bar);
                bool breakHere = onLine >= BarsPerLine || bar != "|";
                sb.Append(breakHere ? newline : " ");
                if (breakHere)
                    onLine = 0;
            }
            else if (seg.EndBar)
            {
                sb.Append(' ').Append(closeBlank).Append(PlainOrDoubleBarline(last));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// How many bars from <paramref name="i"/> fold into one <c>R…*N</c>: the measure's
    /// <c>multiple-rest</c> count, cut short where anything but another plain whole-measure
    /// rest stands in the way (a bar line other than plain, a repeat, an ending, an
    /// attribute change, a mark on a later bar) and at <paramref name="end"/>. 1 = no fold.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/parser.yy:3117-3120 MULTI_MEASURE_REST — <c>R1*4</c> is ONE event
    /// over four bars, while <c>R1 | R1 | R1 | R1</c> is four (the exporter writes the one as
    /// <c>multiple-rest 4</c> on the first of four bar rests); so only the mark folds, never
    /// a run of bar rests that merely happen to follow each other.
    /// </remarks>
    private static int MultiRestSpan(IReadOnlyList<ImportMeasure> measures, int i, int end, int voice)
    {
        if (measures[i].MultipleRest is not int bars || LoneBarRest(measures[i], voice) is not { } head)
            return 1;
        int k = 1;
        while (k < bars && i + k < end)
        {
            var prev = measures[i + k - 1];
            var m = measures[i + k];
            if (prev.BarlineRight != BarlineKind.Plain || prev.EndingStop
                || m.RepeatForward || m.EndingStart != null || m.MultipleRest != null
                || m.Key != null || m.Time != null || m.Clef != null || m.Tempo != null
                || LoneBarRest(m, voice) is not { } r
                || r.NoteValue != head.NoteValue || r.Dots != head.Dots || r.IsSpacer != head.IsSpacer
                || r.Articulations.Count > 0 || r.TupletStart != null || r.ClefBefore != null || r.KeyBefore != null)
                break;
            k++;
        }
        return k;
    }

    /// <summary>
    /// How many bars the mark written at <paramref name="i"/> repeats — the source's
    /// measure-repeat sign there (<see cref="ImportMeasure.PercentBars"/>) — or 0 where the
    /// measure is written out: no sign, or a repetition a <c>%N</c> cannot say here.
    /// </summary>
    /// <remarks>
    /// A mark repeats the N bars written just before it in the same section, and nothing can
    /// be said inside it: the bars it repeats and the bars it stands for are all in the
    /// section's range, none of the latter opens with a change, a repeat or an ending, and the
    /// bar lines inside the bars a <c>%N</c> stands for are plain. A part of several
    /// voices is written out (a mark is its part's, not a voice's — LYS1048), and so is a sign
    /// over a bar rest's fold or a pickup (the bars a mark repeats are whole bars).
    /// </remarks>
    private static int PercentSpan(IReadOnlyList<ImportMeasure> measures, int i, int start, int end, PartDirectives? directives)
    {
        int bars = measures[i].PercentBars;
        if (bars <= 0 || i - bars < start || i + bars > end)
            return 0;
        for (int k = i - bars; k < i + bars; k++)
        {
            var m = measures[k];
            bool repeated = k >= i;
            // (The bars repeated are written with their own lines, and the mark's closing line
            // as it is — `a || % |.`; a line INSIDE the bars a `%N` stands for has no place.)
            if (repeated && k < i + bars - 1 && (m.BarlineRight != BarlineKind.Plain || m.EndingStop))
                return 0;
            if (m.MultipleRest != null || m.Implicit)
                return 0;
            if (!repeated)
                continue;
            // (NO OBSERVER for the repeat and the ending, session 1406's poison W8: the form
            // cuts a section at both, so such a bar is its section's first — the range's test above.)
            if (m.RepeatForward || m.EndingStart != null || (k > i && !m.PercentInside)
                || (directives != null && directives.Changes[k].Length > 0))
                return 0;
        }
        return bars;
    }

    // The measure's one item when it is a whole-measure rest alone in the bar, else null.
    private static ImportNote? LoneBarRest(ImportMeasure m, int voice)
        => m.VoiceItems.Count == 1 && m.VoiceItems.TryGetValue(voice, out var items) && items.Count == 1
           && items[0] is ImportNote { IsRest: true, IsMeasureRest: true } rest
            ? rest
            : null;

    /// <summary>
    /// Per measure, the changes that open it — <c>time</c>, <c>key</c>, <c>clef</c>,
    /// <c>tempo</c> — as the directives written before its music ("" when none).
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 only the OPENING time and key reached the file (the header), so a
    /// piece that changed meter came back reading every later bar against the first
    /// signature (chord-tremolo.lys: its 3/4, 2/4 and 1/4 bars warned as short 4/4 ones), and
    /// a key, clef or tempo change was lost outright. A change is written where it differs
    /// from what is in force — the header's time/key/tempo and the part's clef at the start.
    /// A grand staff's clef is left alone: the reader keeps one clef per measure, which
    /// cannot say which staff changed.
    /// </remarks>
    // The time and key the piece opens in: the first a measure declares, in any part.
    private static (ImportTime? Time, ImportKey? Key) Opening(ImportDocument doc)
        => (doc.Parts.SelectMany(p => p.Measures).Select(m => m.Time).FirstOrDefault(t => t != null),
            OpeningKey(doc));

    // The FILE's key is the reference part's (ReferencePart): the first key it states. A part
    // that opens in another is given that key as its own (HomeKey).
    private static ImportKey? OpeningKey(ImportDocument doc)
        => doc.Parts.Count == 0 ? null
            : ReferencePart(doc).Measures.Select(m => m.Key).FirstOrDefault(k => k != null)
              ?? doc.Parts.SelectMany(p => p.Measures).Select(m => m.Key).FirstOrDefault(k => k != null);

    /// <summary>
    /// The part whose key is the file's: the first that neither transposes nor is without a
    /// signature (<c>key none</c>) where it opens — the concert key of a score that prints its
    /// transposing parts in their players' keys — else the first part.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN (2026-11-15). Until then the file's key was the first key any part
    /// stated and every other part's key was written into its MUSIC at its first bar — a B♭
    /// clarinet's <c>key d major</c> beside a flute in C — which the page read rightly and
    /// LYS2023 warned about in the file just imported.
    /// </remarks>
    private static ImportPart ReferencePart(ImportDocument doc)
        => doc.Parts.FirstOrDefault(p => (p.TranspositionSemitones ?? 0) % 12 == 0
               && p.Measures.FirstOrDefault()?.Key is not { Mode: ImportKey.NoneMode })
           ?? doc.Parts[0];

    /// <summary>The key <paramref name="part"/> opens in where that is not the file's opening
    /// key — written in its header, <c>part cl { … key d major }</c> — or null.</summary>
    private static ImportKey? HomeKey(ImportDocument doc, ImportPart part)
        => part.Measures.FirstOrDefault()?.Key is { } own && own != OpeningKey(doc) ? own : null;

    /// <summary>
    /// The time and key the header states: the ones in force at the most places a section may
    /// start (the form's cuts and the rehearsal marks), the opening's where none is more
    /// common. ONE house, so the header and the directives (<see cref="Directives"/>) cannot
    /// disagree about what is in force.
    /// </summary>
    /// <remarks>
    /// A section that starts in anything else restates it — which draws nothing since 2026-10-02 (see
    /// <see cref="CuttableMarks"/>), but is a line of source; the header's value is the one no section has to restate. The opening
    /// section's own statement costs nothing: a <c>time</c> at the first moment REPLACES the
    /// initial signature (MeasureCollector.MusicWalk.cs, TimeSignatureSyntax). Until
    /// 2026-10-01 a piece was cut only at its repeats and the header was simply the opening.
    /// </remarks>
    private static (ImportTime? Time, ImportKey? Key) HeaderState(ImportDocument doc, IEnumerable<int> sectionStarts)
    {
        var (time, key) = Opening(doc);
        var starts = sectionStarts.Where(s => s > 0).ToHashSet();
        if (doc.Parts.Count == 0 || starts.Count == 0)
            return (time, key);
        var times = new List<ImportTime?>();
        var keys = new List<ImportKey?>();
        var (t, k) = (time, key);
        var measures = ReferencePart(doc).Measures;
        // A bar that changes the value itself writes it anyway, so only the others vote.
        for (int i = 0; i < measures.Count; i++)
        {
            bool timeChanges = measures[i].Time is { } mt && mt != t;
            bool keyChanges = measures[i].Key is { } mk && mk != k;
            t = measures[i].Time ?? t;
            k = measures[i].Key ?? k;
            if (starts.Contains(i))
            {
                if (!timeChanges)
                    times.Add(t);
                if (!keyChanges)
                    keys.Add(k);
            }
            k = KeyLeftBy(measures[i]) ?? k;
        }
        return (MostCommon(times, time), MostCommon(keys, key));
    }

    // The value met most often, the fallback on a tie with it.
    private static T MostCommon<T>(List<T> values, T fallback)
    {
        int Count(T v) => values.Count(x => EqualityComparer<T>.Default.Equals(x, v));
        int best = Count(fallback);
        T result = fallback;
        foreach (var v in values.Distinct())
            if (Count(v) > best)
                (best, result) = (Count(v), v);
        return result;
    }

    /// <summary>A part's per-measure directives: <see cref="Changes"/> where the bar continues
    /// a section, <see cref="Opening"/> where it opens one.</summary>
    private sealed record PartDirectives(string[] Changes, string[] Opening);

    // ⚠️ OPENING ALSO RESTATES what a section boundary resets — the meter, the key and the
    // clef (SYNTAX_REFERENCE "Across a section boundary") — wherever the one in force is not
    // the file's: without it, a section cut after a key change would be read in the header's
    // key. The tempo is not reset and is not restated.
    // ⚠️ AND ONLY THERE: a `time` or `key` restating the file's value where the section before
    // also left it would still be a needless line of source (it draws nothing since 2026-10-02,
    // MeasureBuilder.SectionHead — but the source is the user's to read).
    // ⚠️ THE SOURCE'S OWN RESTATEMENT IS ANOTHER THING: a bar that states the key again without
    // changing it writes `key!` (CutPoints, owner's decision 2026-10-02), at a section's head
    // or not, and the plain restatement is not written beside it.
    private static PartDirectives Directives(
        ImportDocument doc, ImportPart part, (ImportTime? Time, ImportKey? Key) header,
        HashSet<int> systemStarts, ImportReport report)
    {
        var (time, key) = header;
        var restated = Restatements(part, systemStarts);
        string clef = part.Clef;
        int? tempo = doc.Tempo;
        // The directive that states each one in force (KeyToLily once per change, so its
        // warnings are not repeated per bar).
        string timeText = "", keyText = "", clefText = "";
        var changes = new string[part.Measures.Count];
        var opening = new string[part.Measures.Count];
        for (int i = 0; i < part.Measures.Count; i++)
        {
            var m = part.Measures[i];
            var sb = new StringBuilder();
            var open = new StringBuilder();
            // A change is written where the bar makes it; a section opening on the bar writes
            // the value in force wherever it is not the file's.
            void State(bool changed, bool notTheFiles, string text)
            {
                if (changed)
                    sb.Append(text);
                if (notTheFiles)
                    open.Append(text);
            }
            // A statement that changes nothing is forced (CutPoints), wherever it stands.
            void Force(string text)
            {
                text = text.Insert(text.IndexOf(' '), "!");
                sb.Append(text);
                open.Append(text);
            }
            bool timeChanged = false, keyChanged = false, clefChanged = false;
            if (m.Time is { } t && t != time)
            {
                (time, timeChanged) = (t, true);
                timeText = $"time {t.Beats}/{t.BeatType} ";
            }
            if (restated[i].Time)
                Force($"time {m.Time!.Value.Beats}/{m.Time.Value.BeatType} ");
            else
                State(timeChanged, time != header.Time, timeText);
            if (m.Key is { } k && k != key)
            {
                (key, keyChanged) = (k, true);
                keyText = "key " + KeyToLily(k, report) + " ";
            }
            if (restated[i].Key)
                Force(keyText != "" ? keyText : "key " + KeyToLily(m.Key!.Value, report) + " ");
            else
                State(keyChanged, key != header.Key, keyText);
            if (part.StaffGroup == null && m.Clef is { } c && c != clef)
            {
                (clef, clefChanged) = (c, true);
                clefText = "clef " + c + " ";
            }
            if (restated[i].Clef)
                Force("clef " + m.Clef + " ");
            else
                State(clefChanged, clef != part.Clef, clefText);
            // The tempo is not reset: written where it changes, whether a section opens or not.
            // (A tempo's words are printed where they stand, at the same count too.)
            if (m.Tempo is int bpm && (bpm != tempo || m.TempoWords != null))
            {
                tempo = bpm;
                State(true, true, TempoText(bpm, m.TempoWords, m.TempoCountHidden) + " ");
            }
            else if (m.Tempo == null && m.TempoWords != null)
                State(true, true, TempoText(null, m.TempoWords, false) + " "); // words alone: the count stays

            changes[i] = sb.ToString();
            opening[i] = open.ToString();
            // A key written inside the bar (ImportNote.KeyBefore) is the one the next bar meets.
            if (KeyLeftBy(m) is { } left && left != key)
            {
                key = left;
                keyText = "key " + KeyToLily(left, report) + " ";
            }
        }
        return new PartDirectives(changes, opening);
    }

    /// <summary>A tempo as written: <c>tempo N</c>, or — the source printing words
    /// (<see cref="ImportDocument.TempoWords"/>) — <c>tempo "…" 4 = N</c>, with <c>bare</c> when it
    /// prints no count beside them. The count is the quarter's: MusicXML's
    /// <c>&lt;sound tempo&gt;</c> is, which is what the reader takes it from. Words and no count
    /// (<see cref="ImportDocument.TempoWordsAlone"/>) are <c>tempo "…"</c>.</summary>
    private static string TempoText(int? bpm, string? words, bool countHidden)
        => words == null ? $"tempo {bpm}"
            : bpm == null ? $"tempo \"{EscapeString(words)}\""
            : $"tempo \"{EscapeString(words)}\" 4 = {bpm}" + (countHidden ? " " + Syntax.TempoValue.BareWord : "");

    private static RelativeOctave? Rel(bool relative) => relative ? new RelativeOctave() : null;

    private static string WriteMeasureItems(
        List<ImportItem> items, ImportReport report, RelativeOctave? rel = null, int multiRest = 1)
    {
        var tokens = new List<string>();
        string? pendingChord = null;
        string? pendingFig = null;
        int pendingFigDuration = 0;   // the <duration> of the group(s) held in pendingFig, or 0

        // ⚠️ MusicXML MARKS EACH NOTE; Lily# (like LilyPond) has a REGION. One region per
        // maximal run of consecutive cue notes is the only grouping that can round-trip: a
        // region per note would forbid a beam inside a cue, because a cue region is a voice
        // of its own and a beam cannot cross it (MEASURED,
        // audit/lp-geometry/probes/cue-span.ly, book B-BEAM). A <cue/> used to be dropped
        // outright here — Lily# had nowhere to put it.
        bool inCue = false;
        int tupletDepth = 0;
        void OpenCueIfNeeded(ImportNote n)
        {
            if (n.IsCue == inCue)
                return;
            if (n.IsCue)
            {
                tokens.Add("cue {");
                inCue = true;
                return;
            }
            CloseCue();
        }
        void CloseCue()
        {
            if (!inCue)
                return;
            // Brackets may not cross. A tuplet that opened inside the run and has not closed
            // would be cut by the cue's brace, so say so rather than emit music that will not
            // parse; the notes stay, un-cued.
            if (tupletDepth > 0)
            {
                report.Warn(
                    "a cue run ends inside a tuplet; the cue braces would cross the tuplet's, "
                    + "so this run is written without 'cue { … }'.");
                tokens.RemoveAt(tokens.FindLastIndex(t => t == "cue {"));
            }
            else
            {
                tokens.Add("}");
            }
            inCue = false;
        }

        for (int i = 0; i < items.Count;)
        {
            if (items[i] is ImportHarmony harmony)
            {
                pendingChord = ChordAnnotation(harmony, report);
                i++;
                continue;
            }
            if (items[i] is ImportFiguredBass figuredBass)
            {
                var annotation = FigAnnotation(figuredBass, report);
                // Several <figured-bass> before one note, each with a <duration>, are a change
                // of figure under that note: the comma form, `a2@figuredBass(4, 3)` (2026-11-13).
                // The comma divides the note EQUALLY, so unequal durations are said.
                if (annotation != null && pendingFig != null && pendingFigDuration > 0 && figuredBass.Duration > 0)
                {
                    if (figuredBass.Duration != pendingFigDuration)
                        report.Warn("figured-bass groups of unequal duration under one note are written as equal parts (@figuredBass(4, 3)).");
                    pendingFig = pendingFig[..^1] + ", " + annotation["@figuredBass(".Length..];
                }
                else
                {
                    pendingFig = annotation;
                    pendingFigDuration = figuredBass.Duration;
                }
                i++;
                continue;
            }

            var note = (ImportNote)items[i];
            OpenCueIfNeeded(note);
            if (note.ClefBefore is { } clefBefore)
                tokens.Add("clef " + clefBefore);
            if (note.KeyBefore is { } keyBefore)
                tokens.Add((note.KeyBeforeRestates ? "key! " : "key ") + KeyToLily(keyBefore, report));
            if (note.IsRest)
            {
                // A whole-measure rest is `R` (and `R…*N` when the bars fold — WriteVoiceRange);
                // its post-events follow as a note's do. Until 2026-09-30 a rest was written
                // bare: `R1*4@p`, `r2@fermata` and `r4@f` came back as plain rests, and a tuplet
                // opening or closing on a rest lost its brace.
                // A whole-measure rest is a bare `R` (owner's decision 2026-10-02, Music.BarRest):
                // it lasts its bar whatever the meter — `R1` read a 5/4 bar's rest as four
                // quarters, and no note value spells five.
                string rest = note.IsMeasureRest && !note.IsSpacer
                    ? "R" + (multiRest > 1 ? "*" + multiRest : "")
                    : (note.IsSpacer ? "s" : "r") + Value(note.NoteValue, note.Dots)
                      + (note.IsMeasureRest && multiRest > 1 ? "*" + multiRest : "");
                // A chord symbol stands on a rest's beat (owner's decision 2026-09-28: the
                // page draws `r1@chord(C)`); figured bass on a rest has no Lily# spelling.
                if (pendingChord != null)
                    rest += pendingChord;
                pendingChord = null;
                pendingFig = null;
                foreach (var art in note.Articulations)
                    rest += "@" + art + SaidSide(note, art);
                if (note.TupletStart is { } rt)
                {
                    tokens.Add($"tuplet {rt.Actual}/{rt.Normal}{(note.TupletBare ? " bare" : "")} {{");
                    tupletDepth++;
                }
                tokens.Add(rest);
                if (note.TupletStop)
                {
                    tokens.Add("}");
                    tupletDepth = Math.Max(0, tupletDepth - 1);
                }
                i++;
                continue;
            }

            // Gather this note plus any following chord members.
            var members = new List<ImportNote> { note };
            int j = i + 1;
            while (j < items.Count && items[j] is ImportNote m && m.ChordWithPrev)
            {
                members.Add(m);
                j++;
            }

            // Grace notes precede the main note, so (in relative mode) they thread the
            // reference first — build the grace block before the main note's body.
            string? graceToken = note.LeadingGrace.Count > 0 ? GraceBlock(note.LeadingGrace, rel, report) : null;

            // A tie on some of a chord's heads is written on those heads (<c' f'~>); until
            // 2026-11-04 only the first head's was read, and it tied them all or none.
            bool allTied = members.All(m => m.TieStart);
            foreach (var member in members)
                member.TiedAlone = member.TieStart && !allTied;

            // A chord member's string number and fingering are its own, so they are written
            // inside the brackets (<e\5 dis'\4>); a single note's follow its duration (c4\3),
            // the canonical post-event order (HANDOFF §3: `核 \N @… ] ) ( [ ~`).
            // A drum is a name, in either octave mode.
            var octaves = note.DrumName != null ? null : rel;
            string body = members.Count == 1
                ? (octaves != null ? octaves.Note(note.Step, note.Alter, note.Octave, note.Quarter) : Pitch(note))
                : (octaves != null ? octaves.Chord(members)
                               : "<" + string.Join(" ", members.Select(m => Pitch(m) + MemberMarks(m))) + ">");
            string token = body + Value(note.NoteValue, note.Dots);
            if (members.Count == 1)
                token += MemberMarks(note);
            if (note.TremoloMarks > 0)
                token += ":" + note.TremoloMarks; // single-note tremolo slash (c2:8)
            if (pendingChord != null)
            {
                token += pendingChord;
                pendingChord = null;
            }
            if (pendingFig != null)
            {
                token += pendingFig;
                pendingFig = null;
            }
            foreach (var art in note.Articulations)
                token += "@" + art + SaidSide(note, art);
            // A dashed or dotted slur / tie is said on the note it begins on (2026-11-13); a
            // chord's ties take one line, and a head tied alone keeps the solid one.
            if (note.SlurStart && note.SlurLine != null)
                token += "@slur(" + note.SlurLine + ")";
            if (allTied && members.Select(m => m.TieLine).FirstOrDefault(l => l != null) is { } tieLine)
                token += "@tie(" + tieLine + ")";
            // Close before open, the order both engines read them in.
            if (note.PhrasingSlurStop)
                token += "@!phrasingSlur";
            if (note.PhrasingSlurStart)
                // (A dashed or dotted one says its line first: @phrasingSlur(dashed).up.)
                token += "@phrasingSlur" + (note.PhrasingSlurLine is { } phrasingLine ? "(" + phrasingLine + ")" : "")
                    + note.PhrasingSlurPlacement switch
                {
                    "above" => ".up",
                    "below" => ".down",
                    _ => "",
                };
            if (note.SlurStop)
                token += ")";
            if (note.SlurStart)
                token += "(";
            if (allTied)
                token += "~";

            // Wrap a tuplet group: `tuplet A/N { … }` around the notes it spans.
            if (note.TupletStart is { } tr)
            {
                tokens.Add($"tuplet {tr.Actual}/{tr.Normal}{(note.TupletBare ? " bare" : "")} {{");
                tupletDepth++;
            }
            // Leading grace notes hang before the main note (inside any tuplet wrap).
            if (graceToken != null)
                tokens.Add(graceToken);
            if (note.TremoloPairRepeat > 0)
                tokens.Add($"repeat tremolo {note.TremoloPairRepeat} {{");
            tokens.Add(token);
            if (note.TremoloPairEnd)
                tokens.Add("}");
            if (note.TupletStop)
            {
                tokens.Add("}");
                tupletDepth = Math.Max(0, tupletDepth - 1);
            }
            i = j;
        }

        // A run that reaches the end of the measure closes here.
        CloseCue();

        // Nothing written (every item folded away): a bar rest, which lasts its bar in any meter.
        return tokens.Count == 0 ? "R" : string.Join(" ", tokens);
    }

    // A Lily# absolute-octave pitch token: letter + accidental + octave marks.
    private static string Pitch(ImportNote note) => note.DrumName ?? PitchToken(note.Step, note.Alter, note.Octave, note.Quarter);

    /// <summary>The marks a note carries on its own pitch: <c>\N</c>, <c>@finger(N)</c>, and the
    /// tie of a chord's head tied without the others.</summary>
    private static string MemberMarks(ImportNote note)
        => (note.StringNumber is { } s ? "\\" + s : "")
           + (note.Fingering is { } f ? "@finger(" + f + ")" : "")
           + (note.IsStruck ? "@struck" : "")
           + (note.TiedAlone ? "~" : "");

    private static string PitchToken(int step, int alter, int octave, int quarter = 0)
    {
        char letter = "cdefgab"[((step % 7) + 7) % 7];
        string acc = AlterSuffix(alter, quarter);
        // A bare c is C3 in Lily#'s absolute octaves, LilyPond's (owner's decision 2026-10-28).
        int marks = octave - Svg.Model.InstrumentDefaults.DefaultAnchorOctave;
        string octaveMarks = marks > 0 ? new string('\'', marks)
            : marks < 0 ? new string(',', -marks)
            : "";
        return letter + acc + octaveMarks;
    }

    /// <summary>A leading grace block: <c>acciaccatura { … }</c> (slashed) or
    /// <c>grace { … }</c>, from the notes written before the main note.</summary>
    /// <remarks>
    /// The one slur a grace group carries is a <c>(</c> on its LAST note, closed on the main
    /// note — the only one the page engraves (LYS4020) — so only that one is written; a slur
    /// another program opens earlier in the group is reported and dropped.
    /// </remarks>
    private static string GraceBlock(List<ImportGraceNote> grace, RelativeOctave? rel, ImportReport report)
    {
        string keyword = grace[0].Slash ? "acciaccatura" : "grace";
        // A grace chord is its head note plus the <chord/> members after it — one column, the
        // way the main stream's chord is gathered (WriteMeasureItems). Until 2026-09-30 each
        // member came back as a grace note of its own, one after another.
        var columns = new List<List<ImportGraceNote>>();
        foreach (var g in grace)
        {
            if (g.ChordWithPrev && columns.Count > 0)
                columns[^1].Add(g);
            else
                columns.Add(new List<ImportGraceNote> { g });
        }
        // A slur from an earlier note of the group into the main note opens on the group's last
        // note, its one slur. It was dropped until 2026-11-04, which left the main note's `)`
        // with nothing to close.
        bool groupSlur = columns.Any(c => c[0].SlurStart);
        if (columns.Take(columns.Count - 1).Any(c => c[0].SlurStart))
            report.Warn("a slur opening inside a grace group before its last note has no Lily# "
                + "spelling (the group's one slur opens on its last note), so it opens there.");
        var tokens = columns.Select((c, i) =>
        {
            var head = c[0];
            // A head's string and fingering are on its pitch (MemberMarks), as a main note's:
            // after the value for one note, inside the brackets for a chord's members.
            var members = c.Select(m => new ImportNote
            {
                Step = m.Step, Alter = m.Alter, Quarter = m.Quarter, Octave = m.Octave,
                StringNumber = m.StringNumber, Fingering = m.Fingering,
            }).ToList();
            string body = c.Count == 1
                ? (rel != null ? rel.Note(head.Step, head.Alter, head.Octave, head.Quarter) : PitchToken(head.Step, head.Alter, head.Octave, head.Quarter))
                : rel != null
                    ? rel.Chord(members)
                    : "<" + string.Join(" ", members.Select(m => PitchToken(m.Step, m.Alter, m.Octave, m.Quarter) + MemberMarks(m))) + ">";
            // The column's marks are its notes' (a chord's are said once, on the chord, as a
            // main chord's are), before the group's slur opens.
            string marks = string.Concat(c.SelectMany(m => m.Marks).Distinct().Select(m => "@" + m));
            return body + Value(head.NoteValue, head.Dots) + (c.Count == 1 ? MemberMarks(members[0]) : "")
                + marks + (i == columns.Count - 1 && groupSlur ? "(" : "");
        });
        return keyword + " { " + string.Join(" ", tokens) + " }";
    }

    /// <summary>Relative-octave spelling: each note sits in the octave nearest the
    /// previous note (interval ≤ a fourth); <c>'</c>/<c>,</c> shift by octaves. The
    /// stream starts nearest F3, as a fresh Lily# frame does (LilyPond's pitchless
    /// <c>\relative</c>, Semantics.RelativeOctave.FrameStartStep). Used only in relative-output
    /// mode; each independent music stream gets a fresh instance.</summary>
    private sealed class RelativeOctave
    {
        private int _ref = Svg.Model.InstrumentDefaults.DefaultAnchorOctave * 7 + Semantics.RelativeOctave.FrameStartStep; // F3, diatonic

        /// <summary>Spell one note and advance the reference to it.</summary>
        public string Note(int step, int alter, int octave, int quarter = 0)
        {
            string token = Spell(_ref, step, alter, octave, quarter);
            _ref = octave * 7 + Mod7(step);
            return token;
        }

        /// <summary>Spell a chord the way Lily# reads one: the root is a single note — its
        /// letter placed nearest the running reference, then its own <c>'</c>/<c>,</c> marks —
        /// and where it SOUNDS is the chord's ANCHOR; every later member STACKS above the
        /// anchor (at or above its letter), its own marks local to it; and the reference then
        /// advances to the anchor.</summary>
        /// <remarks>
        /// The rule is the page's and the exporter's (<c>MusicXmlExporter.ResolveChordMemberPitch</c>,
        /// user decision 2026-10-18, session 914, which put the anchor on the root's sounding
        /// octave; from 2026-09-30 to then the anchor was the root's BARE letter, the members
        /// stacked above that and the reference advanced to it, and this writer followed).
        /// </remarks>
        public string Chord(IReadOnlyList<ImportNote> members)
        {
            int rootStep = Mod7(members[0].Step);
            int anchorOctave = members[0].Octave; // where the root sounds
            var parts = new List<string>();
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                int letter = Mod7(m.Step);
                int placed = i == 0 ? DefaultOctave(_ref, rootStep) : anchorOctave + (letter >= rootStep ? 0 : 1);
                parts.Add(Format(letter, m.Alter, m.Octave - placed, m.Quarter) + MemberMarks(m));
            }
            _ref = anchorOctave * 7 + rootStep;
            return "<" + string.Join(" ", parts) + ">";
        }

        // The octave a bare letter takes: the one nearest the reference.
        private static int DefaultOctave(int refDiatonic, int letter)
            => (int)System.Math.Round((refDiatonic - letter) / 7.0, System.MidpointRounding.AwayFromZero);

        private static string Spell(int refDiatonic, int step, int alter, int octave, int quarter)
        {
            int letter = Mod7(step);
            return Format(letter, alter, octave - DefaultOctave(refDiatonic, letter), quarter);
        }

        private static string Format(int letter, int alter, int marks, int quarter)
        {
            string oct = marks > 0 ? new string('\'', marks) : marks < 0 ? new string(',', -marks) : "";
            return "cdefgab"[letter] + AlterSuffix(alter, quarter) + oct;
        }

        private static int Mod7(int step) => ((step % 7) + 7) % 7;
    }

    private static string Value(int noteValue, int dots)
        => noteValue.ToString() + new string('.', dots);

    // ---- barlines ---------------------------------------------------------

    /// <summary>A measure's own right bar line as a section writes it. A repeat is the form's,
    /// so it reads as plain here.</summary>
    /// <remarks>
    /// An import writes a repeat in the <c>form</c> (since 2026-08-31, when the music took none), and
    /// <see cref="TryFactorPlainRepeats"/> cuts a section at every one. The repeat spellings
    /// this used to write (<c>|:</c> <c>:|</c> <c>:|:</c>) left with the one-line flat writer,
    /// 2026-10-01.
    /// </remarks>
    private static string PlainOrDoubleBarline(ImportMeasure m) => m.BarlineRight switch
    {
        BarlineKind.Final => "|.",
        BarlineKind.Double => "||",
        _ => "|",
    };

    // ---- chord symbols (@chord) ------------------------------------------

    private static string ChordAnnotation(ImportHarmony h, ImportReport report)
    {
        // The entry format is the SYMBOL as it prints (GRAMMAR_AUDIT 8.1):
        // uppercase root + '#'/'b' + bare quality — "Cm7", "F#m", "Bb7/D".
        string? root = SymbolPitch(h.RootStep, h.RootAlter);
        string? quality = KindToToken(h.Kind);
        string? bass = h.BassStep is int bs ? SymbolPitch(bs, h.BassAlter ?? 0) : "";
        // The degrees as the symbol's parenthesized alteration list (session 967):
        // add 9 alter −1 → b9, add 9 → add9, alter 5 → b5/#5, subtract 3 → omit3.
        string? alterations = DegreeList(h.Degrees);
        string? symbol = root == null || quality == null || bass == null || alterations == null
            ? null
            : root + quality + alterations + (bass.Length > 0 ? "/" + bass : "");
        if (symbol == null || !ChordStructure.TryParseChordEntry(symbol, out _))
        {
            // No clean symbol target (an unknown kind, a degree the entry grammar does not
            // spell, or a double accidental): fall back to the quoted free-text escape hatch
            // so nothing renders wrong.
            string text = ChordStructure.SpellPitch(h.RootStep, h.RootAlter)
                          + (h.KindText ?? h.Kind);
            report.Warn($"chord '{text}' has no Lily# entry spelling; emitted as text.");
            return "@chord(\"" + EscapeString(text) + "\")";
        }
        return "@chord(" + symbol + ")";
    }

    private static string? DegreeList(List<ImportDegree> degrees)
    {
        if (degrees.Count == 0)
            return "";
        var words = new List<string>();
        foreach (var d in degrees)
        {
            string? word = (d.Type, d.Alter) switch
            {
                ("add", 0) when d.Value == 7 => "7",
                ("add", 0) when d.Value is 2 or 4 or 6 or 9 or 11 or 13 => "add" + d.Value,
                ("add", -1) when d.Value is 5 or 9 or 11 or 13 => "b" + d.Value,
                ("add", 1) when d.Value is 5 or 9 or 11 or 13 => "#" + d.Value,
                ("alter", -1) when d.Value == 5 => "b5",
                ("alter", 1) when d.Value == 5 => "#5",
                ("subtract", _) when d.Value is 3 or 5 => "omit" + d.Value,
                _ => null,
            };
            if (word == null)
                return null;
            words.Add(word);
        }
        return "(" + string.Join(",", words) + ")";
    }

    /// <summary>A symbol-entry pitch ("C", "F#", "Bb"), or null for an alteration
    /// the entry grammar cannot spell (double accidentals).</summary>
    private static string? SymbolPitch(int step, int alter)
    {
        if (alter is < -1 or > 1)
            return null;
        return "CDEFGAB"[((step % 7) + 7) % 7]
               + (alter switch { 1 => "#", -1 => "b", _ => "" });
    }

    // ---- figured bass (@figuredBass) -------------------------------------

    private static string? FigAnnotation(ImportFiguredBass fig, ImportReport report)
    {
        var parts = new List<string>();
        foreach (var f in fig.Figures)
        {
            if (f.Held)
            {
                parts.Add("_");
                continue;
            }
            if (f.Number > 0)
            {
                parts.Add(f.Number.ToString());
                // Accidental rides as a suffix token after the figure (6 s = 6-sharp).
                string? acc = f.Alteration switch { 1 => "s", -1 => "f", 2 => "n", _ => null };
                if (acc != null)
                    parts.Add(acc);
            }
            else if (f.Alteration == 1)
            {
                parts.Add("#"); // bare sharp (raised third)
            }
            else
            {
                report.Warn("figured-bass accidental without a figure dropped.");
            }
        }
        return parts.Count > 0 ? "@figuredBass(" + string.Join(" ", parts) + ")" : null;
    }

    // Inverse of the exporter's suffix -> kind map (MusicXmlExporter.BuildHarmony).
    private static string? KindToToken(string kind) => kind switch
    {
        "major" or "" => "",
        "minor" => "m",
        "dominant" => "7",
        "minor-seventh" => "m7",
        "major-seventh" => "maj7",
        "diminished" => "dim",
        "diminished-seventh" => "dim7",
        "augmented" => "aug",
        "suspended-fourth" => "sus4",
        "suspended-second" => "sus2",
        "major-sixth" => "6",
        "minor-sixth" => "m6",
        "dominant-ninth" => "9",
        "major-ninth" => "maj9",
        "minor-ninth" => "m9",
        "major-minor" => "mmaj7",
        // Until session 967 this wrote "m7b5", which the entry grammar refuses ('b' after a
        // letter is the root's): the registered token is m7-5.
        "half-diminished" => "m7-5",
        "augmented-seventh" => "aug7",
        "dominant-11th" => "11",
        "major-11th" => "maj11",
        "minor-11th" => "m11",
        "dominant-13th" => "13",
        "major-13th" => "maj13",
        "minor-13th" => "m13",
        "power" => "5",
        _ => null,
    };

    /// <summary>The accidental suffix of a note name; with a quarter tone
    /// (<see cref="ImportNote.Quarter"/>) the four the language has: <c>ih</c>, <c>isih</c>,
    /// <c>eh</c>, <c>eseh</c> (2026-11-14).</summary>
    private static string AlterSuffix(int alter, int quarter = 0) => (alter, quarter) switch
    {
        (0, 1) => "ih",
        (1, 1) => "isih",
        (0, -1) => "eh",
        (-1, -1) => "eseh",
        (2, _) => "isis",
        (1, _) => "is",
        (-1, _) => "es",
        (-2, _) => "eses",
        _ => "",
    };

    // ---- lyrics -----------------------------------------------------------

    internal static bool HasLyrics(ImportPart part)
        => part.Measures.SelectMany(m => m.PrimaryItems)
            .OfType<ImportNote>().Any(n => n.Lyrics.Count > 0);

    /// <summary>Every distinct lyric verse number in the part, ascending.</summary>
    private static IEnumerable<int> LyricVerses(ImportPart part)
        => part.Measures.SelectMany(m => m.PrimaryItems).OfType<ImportNote>()
            .SelectMany(n => n.Lyrics).Select(l => l.Verse).Distinct().OrderBy(v => v);

    /// <summary>The name a verse's lyric track is written under, so the score can
    /// place its row (<c>lyrics NAME</c> under the staff) — there is no auto-attach.
    /// Stable across sections (keyed on the verse number) so one row collects every
    /// section's cell for that verse.</summary>
    private static string LyricTrackName(ImportPart part, ImportPart first, int verse)
        => (verse <= 1 ? "words" : "words" + verse) + (part == first ? "" : "_" + part.SafeName);

    /// <summary>The <c>lyrics NAME</c> row lines a staff needs directly under it when
    /// its part carries the score's lyrics (each verse is its own row, stacking as
    /// verses in written order); empty for any other staff. Starts with a newline so
    /// it appends after the staff's own line at the given indent.</summary>
    private static string LyricRowLines(ImportPart part, ImportPart? lyricPart, string indent)
    {
        if (lyricPart == null || !HasLyrics(part))
            return "";
        var sb = new StringBuilder();
        foreach (int verse in LyricVerses(part))
            sb.Append('\n').Append(indent).Append("lyrics ").Append(LyricTrackName(part, lyricPart, verse));
        return sb.ToString();
    }

    /// <summary>One <c>lyrics NAME { ... }</c> block per verse present in the part's
    /// measures [start, end), synced to the music by a <c>|</c> per measure.</summary>
    /// <remarks>
    /// A Lily# syllable lands on the next note a slur or tie does not hold, so a note the source
    /// leaves without a syllable has to say so, or the next syllable falls on it: `~` holds it (only
    /// before a later syllable of its bar, the bar line resyncs the rest). Until 2026-11-04 it was
    /// skipped, and 16% of the syllables of the imported songs stood on another note.
    /// </remarks>
    private static IEnumerable<string> WriteLyrics(ImportPart part, ImportPart first, int start, int end, ImportReport report)
    {
        var measures = part.Measures.Skip(start).Take(end - start).ToList();
        var verses = measures.SelectMany(m => m.PrimaryItems).OfType<ImportNote>()
            .SelectMany(n => n.Lyrics).Select(l => l.Verse).Distinct().OrderBy(v => v);
        var heads = part.Measures.SelectMany(m => m.PrimaryItems).OfType<ImportNote>().Where(n => !n.ChordWithPrev).ToList();
        var held = HeldBySlurOrTie(heads);
        bool numbered = LyricVerses(part).Count() > 1;
        var next = new Dictionary<ImportNote, ImportNote>();
        for (int i = 0; i + 1 < heads.Count; i++)
            next[heads[i]] = heads[i + 1];

        foreach (int verse in verses)
        {
            // The words alone: the score row directly under the part's staff follows that part.
            var sb = new StringBuilder("lyrics " + LyricTrackName(part, first, verse) + " { ");
            for (int b = 0; b < measures.Count; b++)
            {
                int silent = 0;
                foreach (var note in measures[b].PrimaryItems.OfType<ImportNote>())
                {
                    if (note.IsRest || note.ChordWithPrev)
                        continue;
                    var lyric = note.Lyrics.FirstOrDefault(l => l.Verse == verse);
                    if (held.Contains(note))
                    {
                        if (lyric.Text != null)
                            report.Warn(start + b + 1, $"the syllable '{lyric.Text}' stands on a tied note, which takes none in Lily#, so it is dropped.");
                        continue;
                    }
                    if (lyric.Text == null)
                    {
                        silent++;
                        continue;
                    }
                    for (; silent > 0; silent--)
                        sb.Append("~ ");
                    sb.Append(Syllable(lyric, note, next, held, verse, numbered));
                }
                sb.Append("| ");
            }
            sb.Append('}');
            yield return sb.ToString();
        }
    }

    /// <summary>A syllable as a lyrics block spells it, with its hyphen or extender.</summary>
    /// <remarks>
    /// Quoted when its text is not one plain word: a source's "1. Rau" (the verse's number set in
    /// the syllable) came back as the two syllables `1.` and `Rau`, and the verse a note late. A
    /// quoted syllable's hyphen stands apart, as <c>--</c>.
    /// </remarks>
    private static string Syllable(ImportLyric lyric, ImportNote note, Dictionary<ImportNote, ImportNote> next,
        HashSet<ImportNote> held, int verse, bool numbered)
    {
        string text = lyric.Text.Trim();
        // A verse's number set in its first syllable ("2. Horch"): the verses' rows print it already.
        if (numbered)
            text = CompiledRegex.Get("^" + verse + @"\.\s+").Replace(text, "");
        bool quoted = QuotedSyllableRegex().IsMatch(text);
        bool hyphen = lyric.Syllabic is "begin" or "middle";
        string spelled = quoted
            ? "\"" + EscapeString(text) + "\"" + (hyphen ? " -- " : " ")
            : text + (hyphen ? "- " : " ");
        // The line runs over notes held or left silent: none is drawn into the next syllable.
        if (lyric.Extend && !hyphen && next.TryGetValue(note, out var after) && !after.IsRest
            && (held.Contains(after) || after.Lyrics.All(l => l.Verse != verse)))
            spelled += "__ ";
        return spelled;
    }

    [GeneratedRegex(@"[\s|_""{}/]|^-|-$|^\d")]
    private static partial Regex QuotedSyllableRegex();

    /// <summary>The notes a slur or a tie holds: no syllable lands on them (LyricsCollector).</summary>
    private static HashSet<ImportNote> HeldBySlurOrTie(List<ImportNote> heads)
    {
        var held = new HashSet<ImportNote>();
        bool inSlur = false;
        foreach (var note in heads)
        {
            if (note.IsRest)
                continue;
            if (inSlur || note.TieStop)
                held.Add(note);
            if (note.SlurStop)
                inSlur = false;
            if (note.SlurStart)
                inSlur = true;
        }
        return held;
    }

    /// <summary>
    /// A syllable on a voice other than the first goes on the first voice's note at its moment: a
    /// Lily# track sings its part's first voice, and until 2026-11-04 these were lost in silence
    /// (Dichterliebe 7, where the voice divides and the words stay with the lower notes). The words
    /// keep their time and move to the upper pitch, and the report says so.
    /// </summary>
    private static void BringSyllablesToTheSungVoice(ImportDocument doc, ImportReport report)
    {
        static Dictionary<Fraction, ImportNote>? Onsets(List<ImportItem> items)
        {
            var at = new Dictionary<Fraction, ImportNote>();
            for (int i = 0; i < items.Count; i++)
                if (items[i] is ImportNote { ChordWithPrev: false } note)
                {
                    if (LengthOf(items.Take(i).ToList()) is not { } onset)
                        return null;
                    at[onset] = note;
                }
            return at;
        }
        foreach (var part in doc.Parts)
            for (int m = 0; m < part.Measures.Count; m++)
            {
                var voices = part.Measures[m].VoiceItems;
                if (voices.Count < 2)
                    continue;
                var firstVoice = Onsets(voices[voices.Keys.First()]);
                foreach (var (_, items) in voices.Skip(1))
                {
                    if (!items.OfType<ImportNote>().Any(n => n.Lyrics.Count > 0) || Onsets(items) is not { } onsets)
                        continue;
                    bool moved = false, lost = false;
                    foreach (var (onset, note) in onsets)
                    {
                        foreach (var lyric in note.Lyrics)
                        {
                            if (firstVoice != null && firstVoice.TryGetValue(onset, out var home) && !home.IsRest
                                && home.Lyrics.All(l => l.Verse != lyric.Verse))
                            {
                                home.Lyrics.Add(lyric);
                                moved = true;
                            }
                            else
                                lost = true;
                        }
                        note.Lyrics.Clear();
                    }
                    if (moved)
                        report.Warn(m + 1, "syllables on a lower voice stand under the first voice's notes at the same moments.");
                    if (lost)
                        report.Warn(m + 1, "a syllable on a lower voice has no note of the first voice at its moment, so it is dropped.");
                }
            }
    }

    /// <summary>
    /// A slur over notes that carry their own syllables is a phrase mark, not a melisma: written as
    /// a Lily# slur it would hold them, and each syllable would fall a note later. So it is written
    /// as the phrasing slur, which holds none. Where a phrasing slur already runs, one curve has to
    /// go, and the words matter more: the slur is dropped and reported.
    /// </summary>
    private static void KeepSyllablesOutOfSlurs(ImportDocument doc, ImportReport report)
    {
        foreach (var part in doc.Parts.Where(HasLyrics))
        {
            ImportNote? start = null;
            bool sung = false, phrasingOpen = false, phrasingMet = false;
            for (int m = 0; m < part.Measures.Count; m++)
                foreach (var note in part.Measures[m].PrimaryItems.OfType<ImportNote>().Where(n => !n.ChordWithPrev && !n.IsRest))
                {
                    if (start != null && note.Lyrics.Count > 0)
                        sung = true;
                    if (note.PhrasingSlurStop)
                        phrasingOpen = false;
                    if (note.SlurStop && start != null)
                    {
                        if (sung && phrasingMet)
                        {
                            (start.SlurStart, note.SlurStop) = (false, false);
                            report.Warn(m + 1, "a slur over notes with their own syllables has to be a phrasing slur, and one already runs there, so the slur is dropped.");
                        }
                        else if (sung)
                        {
                            (start.SlurStart, note.SlurStop) = (false, false);
                            (start.PhrasingSlurStart, note.PhrasingSlurStop) = (true, true);
                            // The curve keeps its line: a dashed slur is a dashed phrasing slur.
                            start.PhrasingSlurLine = start.SlurLine;
                        }
                        start = null;
                    }
                    if (note.SlurStart)
                    {
                        start = note;
                        sung = false;
                        phrasingMet = phrasingOpen;
                    }
                    if (note.PhrasingSlurStart)
                    {
                        phrasingOpen = true;
                        phrasingMet = true;
                    }
                }
        }
    }

    // ---- key spelling -----------------------------------------------------

    // Circle-of-fifths -> Dutch major tonic (index shifted so fifths 0 = "c").
    private static readonly string[] MajorTonics =
    {
        "ces", "ges", "des", "aes", "ees", "bes", "f", // -7..-1
        "c",                                            //  0
        "g", "d", "a", "e", "b", "fis", "cis",          //  1..7
    };

    private static string KeyToLily(ImportKey key, ImportReport report)
    {
        // No signature (ImportKey.NoneMode): `key none`, which takes no mode.
        if (key.Mode == ImportKey.NoneMode)
            return Syntax.KeySignatureSyntax.NoneWord;
        string mode = string.IsNullOrEmpty(key.Mode) ? "major" : key.Mode;
        // Undo the church-mode fifths offset to land back on a MAJOR tonic, then
        // spell that tonic and keep the mode word (matches KeySpelling.SharpsFor).
        int offset = mode switch
        {
            "lydian" => 1,
            "mixolydian" => -1,
            "dorian" => -2,
            "minor" or "aeolian" => -3,
            "phrygian" => -4,
            "locrian" => -5,
            _ => 0,
        };
        int majorFifths = key.Fifths - offset;
        if (majorFifths < -7 || majorFifths > 7)
        {
            report.Warn($"key with {key.Fifths} fifths ({mode}) is out of range; approximated as c {mode}.");
            majorFifths = 0;
        }
        return MajorTonics[majorFifths + 7] + " " + mode;
    }

    // A value as the INSIDE of a regular literal — C#'s escapes (StringLiteral.Quote without
    // its quotes): the reader decodes exactly these.
    internal static string EscapeString(string s)
    {
        string quoted = Syntax.StringLiteral.Quote(s);
        return quoted[1..^1];
    }
}
