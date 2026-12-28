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
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LilySharp.Core.Semantics;

namespace LilySharp.Core.MusicXmlImport;

/// <summary>
/// The dirty half of the importer: parses a MusicXML <c>score-partwise</c>
/// document (or an <c>.mxl</c> zip container) into the <see cref="ImportDocument"/>
/// IR. Divisions are normalized to fractions of a whole note; anything Tier 1 does
/// not yet cover (extra voices, mid-measure attribute churn) is warned, not
/// silently mangled.
/// </summary>
/// <remarks>
/// Element lookups go through <see cref="Local"/>/<see cref="Els"/> by LOCAL name,
/// so a file that namespaces its elements still reads.
/// </remarks>
internal static partial class MusicXmlReader
{
    /// <summary>Reads raw file bytes — an <c>.mxl</c> zip or a plain XML file —
    /// into the IR.</summary>
    public static ImportDocument ReadBytes(byte[] bytes, ImportReport report)
    {
        // .mxl is a ZIP; the real score is named by META-INF/container.xml.
        if (bytes.Length >= 2 && bytes[0] == 'P' && bytes[1] == 'K')
            return Read(UnzipMxl(bytes), report);
        // Strip a UTF-8 BOM if present so XDocument.Parse does not choke.
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Read(System.Text.Encoding.UTF8.GetString(bytes, start, bytes.Length - start), report);
    }

    /// <summary>Reads a MusicXML document string into the IR.</summary>
    public static ImportDocument Read(string xmlText, ImportReport report)
    {
        XDocument xml;
        try
        {
            xml = XDocument.Parse(xmlText);
        }
        catch (Exception ex)
        {
            throw new FormatException($"Not valid XML: {ex.Message}", ex);
        }

        var root = xml.Root
            ?? throw new FormatException("Empty MusicXML document.");
        if (root.Name.LocalName == "score-timewise")
            throw new FormatException("Timewise MusicXML is not supported; convert to score-partwise.");
        if (root.Name.LocalName != "score-partwise")
            throw new FormatException($"Not a MusicXML score (root element <{root.Name.LocalName}>).");

        var doc = new ImportDocument
        {
            Title = Local(Local(root, "work"), "work-title")?.Value.Trim()
                    ?? Local(root, "movement-title")?.Value.Trim(),
            Composer = Els(Local(root, "identification"), "creator")
                .FirstOrDefault(c => (string?)c.Attribute("type") == "composer")?.Value.Trim(),
            // "poet" is what Lily# (and MuseScore) write; "lyricist" is the schema's own word.
            Poet = Els(Local(root, "identification"), "creator")
                .FirstOrDefault(c => (string?)c.Attribute("type") is "poet" or "lyricist")?.Value.Trim(),
            // The two header lines of 2026-11-13 (owner's decision): the arranger's creator and
            // the first <rights>.
            Arranger = Els(Local(root, "identification"), "creator")
                .FirstOrDefault(c => (string?)c.Attribute("type") == "arranger")?.Value.Trim(),
            Copyright = Els(Local(root, "identification"), "rights").FirstOrDefault()?.Value.Trim(),
            Subtitle = Els(root, "credit")
                .FirstOrDefault(c => Local(c, "credit-type")?.Value.Trim() == "subtitle")
                is { } credit ? Local(credit, "credit-words")?.Value.Trim() : null,
        };
        doc.Paper = ReadPageLayout(root, report);

        // Part names come from the part-list; the <part> elements carry the music.
        var names = new Dictionary<string, string?>();
        var labels = new Dictionary<string, string?>();
        foreach (var sp in Els(Local(root, "part-list"), "score-part"))
        {
            var id = (string?)sp.Attribute("id");
            if (id == null)
                continue;
            var partName = Local(sp, "part-name");
            names[id] = partName?.Value.Trim();
            // The name the source PRINTS comes back as the staff's label (2026-09-30: every
            // label was lost, `staff rh "Piano"` coming back as a bare `staff pianoRH`).
            if ((string?)partName?.Attribute("print-object") != "no" && names[id] is { Length: > 0 } printed)
                labels[id] = printed;
        }
        var partGroups = ReadPartGroups(Local(root, "part-list"));

        var used = new HashSet<string>(StringComparer.Ordinal);
        int index = 0;
        foreach (var partEl in Els(root, "part"))
        {
            index++;
            var id = (string?)partEl.Attribute("id") ?? $"P{index}";
            var working = new ImportPart
            {
                Id = id,
                Name = names.GetValueOrDefault(id),
                Label = labels.GetValueOrDefault(id),
            };
            // One MusicXML part may yield several Lily# parts (one per staff).
            var read = ReadPart(partEl, working, doc, report);
            // The part's groups; a part that splits into its own grand staff keeps that one
            // rather than a brace around it.
            if (partGroups.TryGetValue(id, out var path))
                foreach (var p in read)
                    p.Groups.AddRange(read.Count > 1 ? path.Where(g => g.Kind != "grandStaff") : path);
            foreach (var p in read)
            {
                p.SafeName = SafeIdentifier(p.Name, index, used);
                doc.Parts.Add(p);
            }
        }
        // A group left with one staff (its other members split into a grand staff of their own,
        // or were never read) is no group.
        foreach (var lone in doc.Parts.SelectMany(p => p.Groups).GroupBy(g => g.Key)
                     .Where(g => g.Count() < 2).Select(g => g.Key).ToList())
            foreach (var p in doc.Parts)
                p.Groups.RemoveAll(g => g.Key == lone);

        // An empty score is a common surprise (e.g. a template exported with no
        // music): the output parses but renders nothing, so say so plainly rather
        // than leave the user wondering whether the importer swallowed the notes.
        int totalNotes = doc.Parts.Sum(p => p.Measures.Sum(
            m => m.VoiceItems.Values.Sum(list => list.Count(i => i is ImportNote note && !note.IsRest))));
        if (doc.Parts.Count == 0)
            report.Warn("No <part> elements found; the imported score is empty.");
        else if (totalNotes == 0)
            report.Warn("The MusicXML contains no notes; the imported score is empty.");
        return doc;
    }

    /// <summary>
    /// The <c>&lt;part-group&gt;</c>s each part stands in, by part id, outer first
    /// (<see cref="ImportPart.Groups"/>): a brace is a <c>grandStaff</c> — a grand staff whose
    /// staves are separate parts, as <c>MusicXmlExporter</c> writes one labelled apart and
    /// other programs a piano's two parts — a bracket (or square) a <c>staffGroup</c>, or a
    /// <c>choirStaff</c> when its bar lines stop at each staff. Until 2026-09-30 no part-group
    /// was read and every group came back as unrelated staves. A group with another symbol
    /// (line, none) is not read.
    /// </summary>
    private static Dictionary<string, List<(string Key, string Kind)>> ReadPartGroups(XElement? partList)
    {
        var result = new Dictionary<string, List<(string Key, string Kind)>>(StringComparer.Ordinal);
        if (partList == null)
            return result;
        var open = new List<(string Number, string Key, string? Kind)>();
        int serial = 0;
        foreach (var el in partList.Elements())
        {
            switch (el.Name.LocalName)
            {
                case "part-group":
                {
                    string number = (string?)el.Attribute("number") ?? "1";
                    open.RemoveAll(g => g.Number == number);
                    if ((string?)el.Attribute("type") != "start")
                        break;
                    string? kind = Local(el, "group-symbol")?.Value.Trim() switch
                    {
                        "brace" => "grandStaff",
                        "bracket" or "square" => Local(el, "group-barline")?.Value.Trim() == "no"
                            ? "choirStaff" : "staffGroup",
                        _ => null,
                    };
                    open.Add((number, $"\u0001group{++serial}", kind));
                    break;
                }
                case "score-part":
                    if ((string?)el.Attribute("id") is { } id)
                        result[id] = open.Where(g => g.Kind != null).Select(g => (g.Key, g.Kind!)).ToList();
                    break;
            }
        }
        return result;
    }

    private static List<ImportPart> ReadPart(XElement partEl, ImportPart part, ImportDocument doc, ImportReport report)
    {
        int divisions = 1;              // ticks per quarter; may change mid-part
        string? clefSet = null;         // most recent clef, for the part header
        int? transposeSet = null;       // the part's <transpose>, in semitones
        int measureNo = 0;
        var staffClefs = new Dictionary<int, string>();   // staff number -> clef
        var clefsInForce = new Dictionary<int, string>(); // staff number -> the clef it stands in now
        var staffStrings = new Dictionary<int, int[]>();  // staff number -> its <staff-tuning>s, line 1 first
        var staffLines = new Dictionary<int, int>();      // staff number -> its <staff-lines>
        int staffCount = 1;                               // the part's <staves>
        ImportKey? keyInForce = null;                     // the last <key> read (a restatement inside a bar is `key!`)
        // The measure-repeat sign running and its measures so far, by the staff its measure-style
        // numbers — 0 for the unnumbered sign, every staff's that has none of its own.
        var percent = new Dictionary<int, (int Bars, int Written)>();
        var voiceStaff = new Dictionary<int, int>();       // voice number -> its staff
        var staffCounts = new Dictionary<(int Voice, int Staff), int>();   // the notes it has on each
        var noteStaff = new Dictionary<ImportNote, int>();  // the staff each head is written on
        var noteAt = new Dictionary<ImportNote, (int Voice, int Measure, int Onset)>();
        var directed = new List<(ImportNote Host, string Mark, int Staff)>();  // marks a <staff> sent
        var slurEnds = new List<SlurEnd>();                 // every <slur> of the part, in stream order
        var tiedNotes = new List<(ImportNote Note, int Voice, int Measure, int Onset)>();
        var wedgeStops = new List<(int Measure, int At, int? Staff, string Number)>();
        // The <wedge number> each opening hairpin was written under (EndWedges pairs by it).
        var wedgeNumbers = new Dictionary<ImportNote, string>();
        // The side each dynamic level and opening hairpin was placed on, by its note and its name
        // (SayDynamicSides writes the ones the book has to say).
        var placed = new Dictionary<(ImportNote Note, string Mark), bool>();
        var ottavaStops = new List<(string Name, int Measure, int At, int? Staff)>();
        void NoteDirected(ImportNote host, string mark, int? staff)
        {
            if (staff is { } s)
                directed.Add((host, mark, s));
        }
        // How the <pedal>s of the part want drawing, by how many ask (a Lily# part has one style).
        var pedalStyles = new Dictionary<string, int>();
        // A span's end (`!ottava`, `!sustain`) standing past a bar's last onset — where a
        // MusicXML stop usually stands, after the last note it covers — closes on the next
        // note of its staff, in the next bar: on the bar's last note it would end the line a
        // note early (the note carrying `@!ottava` is outside the line).
        var carriedEnds = new List<(string Mark, int? Staff)>();
        var lastNoteOfStaff = new Dictionary<int, ImportNote>();
        ImportNote? partLastNote = null;
        var pedals = new List<string>();                   // the pedals down, oldest first
        var ottava = new List<string>();                   // the octave line open, by the name it opened with
        var dashed = new Dictionary<string, string>(StringComparer.Ordinal);   // the text spanners open, by number
        // Grace notes wait for the next note, which may be the next bar's: those at a bar's end
        // were lost until 2026-11-04 (Lang op. 36/3, bars 45-46).
        var pendingGrace = new List<ImportGraceNote>();

        foreach (var measEl in Els(partEl, "measure"))
        {
            measureNo++;
            var measure = new ImportMeasure
            {
                Implicit = (string?)measEl.Attribute("implicit") == "yes",
                NewSystem = Els(measEl, "print").Any(p =>
                    (string?)p.Attribute("new-system") == "yes" || (string?)p.Attribute("new-page") == "yes"),
            };

            int lastVoice = 1;          // voice a dangling annotation attaches to
            // <harmony>/<figured-bass> precede their note in the stream; hold them
            // until the note arrives so they attach to it in the writer.
            var pendingAnnotations = new List<ImportItem>();
            // <direction> dynamics and <grace> notes also precede the note they mark. A
            // dynamic waits for the first note AT OR PAST its position (2026-09-29): a
            // direction may carry an <offset> from where it stands in the stream — the
            // exporter writes every direction at the bar's head with one — and until now a
            // dynamic on beat 4 came in on beat 1.
            // A direction of a multi-staff part marks a note of ITS staff (<staff>; none = any):
            // the lower hand's `@f` used to land on the upper hand's note at the same beat.
            // …and a direction that names its <voice> marks a note of THAT voice (session 1259):
            // every direction may stand at the bar's head, before the first voice's notes, and a
            // later voice's hairpin or dynamic used to land on the first voice's note at its beat.
            var pendingDynamics = new List<PendingMark>();
            foreach (var (end, endStaff) in carriedEnds)
                pendingDynamics.Add(new(end, 0, endStaff));
            carriedEnds.Clear();
            int position = 0;           // divisions from the bar's head, along the stream
            var voiceAt = new Dictionary<int, int>();   // where each voice's written music ends
            var openTremolos = new Dictionary<int, (ImportNote First, int Ticks)>();   // per voice
            ImportNote? lastNote = null;
            // A direction on a staff with no note in this bar (both hands written on the other,
            // the mark set between the staves) marks the note at its moment on any staff; until
            // 2026-11-04 it went back to that staff's last note, in an earlier bar.
            var stavesWritten = measEl.Elements().Where(e => e.Name.LocalName == "note")
                .Select(e => e.Elements().FirstOrDefault(c => c.Name.LocalName == "staff") is { } s && int.TryParse(s.Value, out int n) ? n : 1)
                .ToHashSet();
            // (The same for a direction's voice: one with no note in this bar says nothing.)
            var voicesWritten = measEl.Elements().Where(e => e.Name.LocalName == "note")
                .Select(e => e.Elements().FirstOrDefault(c => c.Name.LocalName == "voice") is { } s && int.TryParse(s.Value, out int n) ? n : 1)
                .ToHashSet();

            void AttachDue(ImportNote note, int staff, int voice)
            {
                bool Due(PendingMark p)
                    => p.At <= position && (p.Staff == null || p.Staff == staff || !stavesWritten.Contains(p.Staff.Value))
                       && (p.Voice == null || p.Voice == voice || !voicesWritten.Contains(p.Voice.Value));
                // Levels written at different moments, with no note of their staff until now, all
                // fall on this note, and a note prints one: the last is what stands when it
                // sounds. Two at ONE moment are left as written, for the check to name.
                var levels = pendingDynamics.Where(p => Due(p) && LysWriter.IsDynamic(p.Dynamic)).ToList();
                if (levels.Count > 1)
                {
                    int latest = levels.Max(p => p.At);
                    foreach (var passed in levels.Where(p => p.At < latest))
                    {
                        report.Warn(measureNo, $"the dynamic {passed.Dynamic} has no note of its staff before a later dynamic, so it is dropped.");
                        pendingDynamics.Remove(passed);
                    }
                    // Two at one moment that are one mark: sf and p set side by side is @sfp, and
                    // a note prints one dynamic.
                    var left = pendingDynamics.Where(p => Due(p) && LysWriter.IsDynamic(p.Dynamic)).ToList();
                    if (left.Count == 2 && left[1].Dynamic == "p" && left[0].Dynamic is "sf" or "f")
                    {
                        int first = pendingDynamics.IndexOf(left[0]);
                        pendingDynamics[first] = left[0] with { Dynamic = left[0].Dynamic + "p" };
                        pendingDynamics.Remove(left[1]);
                    }
                }
                int k = 0;
                for (int i = 0; i < pendingDynamics.Count; i++)
                    if (Due(pendingDynamics[i]))
                    {
                        // An octave line's end INCLUDES its note in Lily# (owner's decision
                        // 2026-10-28): the stop that stands before this note closes the line on
                        // the note before it, its staff's last one.
                        if (pendingDynamics[i].Dynamic.StartsWith(ClefMark, StringComparison.Ordinal))
                        {
                            note.ClefBefore = pendingDynamics[i].Dynamic[ClefMark.Length..];
                        }
                        else if (pendingDynamics[i].Dynamic.StartsWith(KeyMark, StringComparison.Ordinal))
                        {
                            var said = pendingDynamics[i].Dynamic[KeyMark.Length..].Split(' ', 2);
                            note.KeyBeforeRestates = said[0].StartsWith('!');
                            note.KeyBefore = new ImportKey(int.Parse(said[0].TrimStart('!'), System.Globalization.CultureInfo.InvariantCulture), said[1]);
                        }
                        else if (EndsWithItsNote(pendingDynamics[i].Dynamic)
                            && (lastNoteOfStaff.TryGetValue(staff, out var before) ? before : partLastNote) is { } last)
                        {
                            last.Articulations.Add(pendingDynamics[i].Dynamic);
                            NoteDirected(last, pendingDynamics[i].Dynamic, pendingDynamics[i].Staff);
                        }
                        else
                        {
                            note.Articulations.Insert(k++, pendingDynamics[i].Dynamic);
                            NoteDirected(note, pendingDynamics[i].Dynamic, pendingDynamics[i].Staff);
                            if (pendingDynamics[i].Wedge is { } number)
                                wedgeNumbers[note] = number;
                            if (pendingDynamics[i].Above is { } above)
                                placed[(note, pendingDynamics[i].Dynamic)] = above;
                        }
                    }
                pendingDynamics.RemoveAll(Due);
            }

            // The notes of this bar whose <arpeggiate> carries a number of 2 or more, with the
            // head of their chord, their staff and their onset (ConnectArpeggios).
            var arpeggiated = new List<(ImportNote Note, ImportNote Head, int Staff, int Onset, int Number)>();
            // The ends of this bar's arpeggio brackets (<non-arpeggiate>), each with the head of
            // its chord (ReadArpeggioBrackets).
            var bracketed = new List<(ImportNote Head, int Staff, int Onset, int Number, bool Top)>();
            foreach (var el in measEl.Elements())
            {
                switch (el.Name.LocalName)
                {
                    case "attributes":
                        ReadAttributes(el, measure, ref divisions, ref clefSet, ref transposeSet,
                                       staffClefs, report, measureNo,
                                       midBar: position > 0 || measure.VoiceItems.Values.Any(items => items.Count > 0),
                                       clefsInForce, ref staffCount,
                                       (word, staff) => pendingDynamics.Add(new(ClefMark + word, position, staff)),
                                       (key, staff, restated) =>
                                       {
                                           // An unnumbered key is every staff's: each takes it at its own note.
                                           // One that states the key in force again is there on purpose: `key!`.
                                           string mark = KeyMark + (restated ? "!" : "")
                                               + key.Fifths.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + key.Mode;
                                           int staves = staffCount;
                                           if (staff == null && staves > 1)
                                               for (int s = 1; s <= staves; s++)
                                                   pendingDynamics.Add(new(mark, position, s));
                                           else
                                               pendingDynamics.Add(new(mark, position, staves > 1 ? staff : null));
                                       }, ref keyInForce, percent);
                        ReadStaffDetails(el, staffStrings, staffLines, report, measureNo);
                        ReadCapo(el, doc, report, measureNo);
                        break;

                    case "direction":
                    {
                        // A tempo's words, and whether its count is played and not printed (TempoWords).
                        string? tempoWords = null;
                        if (ReadDirectionTempo(el) is int bpm)
                        {
                            tempoWords = TempoWords(el, out bool countHidden);
                            bool opens = doc.Tempo == null;
                            bool inTheMusic = measureNo > 1 || measure.HasAnyItems;
                            // (Words alone at the opening keep the top of the file: a count
                            // first met later is its own bar's — TempoWordsAlone.)
                            if (!inTheMusic || doc.TempoWordsAlone == null)
                                doc.Tempo ??= bpm;
                            // (…and bold words in a direction of their own just before the
                            // count's are its words, as in the one direction.)
                            if (inTheMusic)
                                (measure.Tempo, measure.TempoWords, measure.TempoCountHidden)
                                    = (bpm, tempoWords ?? (measure.Tempo == null ? measure.TempoWords : null), countHidden);
                            else if (opens)
                                (doc.TempoWords, doc.TempoCountHidden) = (tempoWords, countHidden);
                        }
                        else if (TempoWordsAlone(el) is { } wordsAlone
                                 && (measureNo > 1 || measure.HasAnyItems || doc.Tempo == null))
                        {
                            // A tempo that is words alone: no count to carry, here or at the
                            // opening (where a count already read leaves them the text they were).
                            tempoWords = wordsAlone;
                            if (measureNo > 1 || measure.HasAnyItems)
                                measure.TempoWords = wordsAlone;
                            else
                                doc.TempoWordsAlone ??= wordsAlone;
                        }
                        int at = position + (int.TryParse(Local(el, "offset")?.Value, out int off) ? off : 0);
                        int? dirStaff = int.TryParse(Local(el, "staff")?.Value, out int ds) ? ds : null;
                        int? dirVoice = int.TryParse(Local(el, "voice")?.Value, out int dv) ? dv : null;
                        // A wedge's number tells it from the others open with it (none = 1): a
                        // stop ends the wedge of ITS number (EndWedges).
                        var wedges = Els(el, "direction-type").SelectMany(t => Els(t, "wedge")).ToList();
                        string? opened = wedges.FirstOrDefault(w => (string?)w.Attribute("type") is "crescendo" or "diminuendo") is { } opening
                            ? (string?)opening.Attribute("number") ?? "1" : null;
                        // The side the direction stands on (SayDynamicSides); a niente rides no line.
                        bool? dirAbove = (string?)el.Attribute("placement") switch { "above" => true, "below" => false, _ => null };
                        foreach (var (dyn, ownAbove) in ReadDirectionDynamics(el))
                            pendingDynamics.Add(new(dyn, at, dirStaff, dirVoice, dyn is "cresc" or "decresc" ? opened : null,
                                dyn == "niente" ? null : ownAbove ?? dirAbove));
                        foreach (var number in wedges.Where(w => (string?)w.Attribute("type") == "stop")
                                     .Select(w => (string?)w.Attribute("number") ?? "1").Distinct())
                            wedgeStops.Add((measureNo, at, dirStaff, number));
                        // The direction's text and its lines ride the same queue: they mark
                        // the note at their position exactly as a dynamic does.
                        foreach (var text in ReadDirectionTexts(el, report, measureNo, wordsAreTheTempos: tempoWords != null))
                            pendingDynamics.Add(new(text, at, dirStaff, dirVoice));
                        foreach (var span in ReadDirectionSpans(el, pedals, ottava, dashed, report, measureNo))
                        {
                            pendingDynamics.Add(new(span, at, dirStaff, dirVoice));
                            if (EndsWithItsNote(span))
                                ottavaStops.Add((span[1..], measureNo, at, dirStaff));
                        }
                        // Only a <pedal> that says: `lysc xml` writes neither attribute, and a book's
                        // own default style has to come back as itself.
                        foreach (var pedal in el.Descendants().Where(d => d.Name.LocalName == "pedal"
                            && (string?)d.Attribute("type") is "start" or "sostenuto"
                            && (d.Attribute("line") != null || d.Attribute("sign") != null)))
                        {
                            string style = PedalStyleOf(pedal);
                            // A sostenuto drawn mixed says nothing about the part: it is what
                            // the default (bracket) style draws for it (Svg.Model.PedalStyles,
                            // 2026-11-13), and `lysc xml` writes it so.
                            if ((string?)pedal.Attribute("type") == "sostenuto" && style == "mixed")
                                continue;
                            pedalStyles[style] = pedalStyles.GetValueOrDefault(style) + 1;
                        }
                        break;
                    }

                    case "harmony":
                        if (ReadHarmony(el) is { } h)
                            pendingAnnotations.Add(h);
                        break;

                    case "figured-bass":
                        if (ReadFiguredBass(el) is { } fb)
                            pendingAnnotations.Add(fb);
                        break;

                    case "backup":
                        // A rewind to overlay another voice; voices are bucketed by
                        // <voice>, so the cursor move is implicit — only the position moves.
                        position -= int.TryParse(Local(el, "duration")?.Value, out int back) ? back : 0;
                        break;

                    case "forward":
                    {
                        // A gap in the current voice — fill it with rest(s) so the
                        // following notes stay on the beat.
                        int fdur = int.TryParse(Local(el, "duration")?.Value, out int fd) ? fd : 0;
                        bool named = int.TryParse(Local(el, "voice")?.Value, out int fv);
                        // <voice> is optional here. With none, the gap is the last voice's only if
                        // the stream is still at that voice's end; after a <backup> it is only a
                        // cursor move, and whichever voice writes next fills up to it (below).
                        // Until 2026-11-04 such a gap went into the voice just finished, past its
                        // bar's end, and the voice it was for lost it: its notes came in early
                        // (Dichterliebe 1, bar 6: `<backup 16> <forward 8> <forward 4> F4 v2`).
                        if (!named && voiceAt.GetValueOrDefault(lastVoice, -1) != position)
                        {
                            position += fdur;
                            break;
                        }
                        int fvoice = named ? fv : lastVoice;
                        foreach (var (value, dots) in DecomposeDuration(fdur, divisions))
                            measure.Voice(fvoice).Add(new ImportNote { IsRest = true, NoteValue = value, Dots = dots });
                        position += fdur;
                        voiceAt[fvoice] = position;
                        break;
                    }

                    case "note":
                    {
                        int voice = int.TryParse(Local(el, "voice")?.Value, out int v) ? v : 1;
                        lastVoice = voice;
                        // Remember which staff each voice sits on; a part spanning
                        // several staves is split into a grand staff below.
                        int staff = int.TryParse(Local(el, "staff")?.Value, out int st) ? st : 1;
                        staffCounts.TryGetValue((voice, staff), out int seen);
                        staffCounts[(voice, staff)] = seen + 1;
                        voiceStaff.TryAdd(voice, staff);
                        // A grace note has no duration — accumulate it to attach to the
                        // next real note as a leading acciaccatura/grace block.
                        if (Local(el, "grace") != null)
                        {
                            if (ReadGraceNote(el, report, measureNo) is { } g)
                            {
                                pendingGrace.Add(g);
                                if (g.SlurStart && !g.ChordWithPrev)
                                    slurEnds.Add(new SlurEnd(g, null, "1", true, voice, measureNo, position));
                            }
                            break;
                        }
                        var note = ReadNote(el, divisions, report, measureNo);
                        if (note == null)
                            break;
                        // A chord member sounds with its head, which has already moved the cursor.
                        int slurOnset = note.ChordWithPrev && lastNote != null && noteAt.TryGetValue(lastNote, out var head)
                            ? head.Onset : position;
                        // A slur on a chord's later head is the chord's: the writer spells a chord's
                        // slur once, from its first head, and an end left on another was lost.
                        var slurHost = note.ChordWithPrev && lastNote != null ? lastNote : note;
                        foreach (var s in Els(Local(el, "notations"), "slur"))
                            if ((string?)s.Attribute("type") is "start" or "stop")
                                slurEnds.Add(new SlurEnd(null, slurHost, (string?)s.Attribute("number") ?? "1",
                                    (string?)s.Attribute("type") == "start", voice, measureNo, slurOnset));
                        if (slurHost != note && note.PhrasingSlurPlacement != null)
                            slurHost.PhrasingSlurPlacement ??= note.PhrasingSlurPlacement;
                        if (slurHost != note && note.PhrasingSlurLine != null)
                            slurHost.PhrasingSlurLine ??= note.PhrasingSlurLine;
                        if (note.TieStart || note.TieStop)
                            tiedNotes.Add((note, voice, measureNo, slurOnset));
                        if (int.TryParse((string?)Local(Local(el, "notations"), "arpeggiate")?.Attribute("number"), out int together)
                            && together >= 2)
                            arpeggiated.Add((note, slurHost, staff, slurOnset, together));
                        foreach (var end in Els(Local(el, "notations"), "non-arpeggiate"))
                            bracketed.Add((slurHost, staff, slurOnset,
                                int.TryParse((string?)end.Attribute("number"), out int joined) ? joined : 1,
                                (string?)end.Attribute("type") == "top"));
                        var target = measure.Voice(voice);
                        // A chord member folds onto the previous note; harmony /
                        // figured-bass / dynamics / grace attach to the head note only.
                        if (!note.ChordWithPrev)
                        {
                            // A voice's note past that voice's end stands on its beat: the stream
                            // reached it by a voiceless <forward> or by a <backup> short of the
                            // bar's head (Dichterliebe 13 bar 30: E4 v2 on beat 2.5, at the bar's
                            // head until 2026-11-04), and the voice owes the gap either way.
                            int gap = position - voiceAt.GetValueOrDefault(voice);
                            int spelled = 0;
                            foreach (var (value, dots) in DecomposeDuration(gap, divisions))
                            {
                                target.Add(new ImportNote { IsRest = true, NoteValue = value, Dots = dots });
                                spelled += 4 * Math.Max(1, divisions) / value;
                            }
                            // A gap inside a tuplet (0.4 of a beat) has no plain note value.
                            if (gap > spelled)
                                report.Warn(measureNo, "a voice's gap has no plain note value, so its next note stands early.");
                            target.AddRange(pendingAnnotations);
                            pendingAnnotations.Clear();
                            // A level written on the note itself (<notations><dynamics>, the other
                            // place MusicXML has for one) marks this note as a direction at its
                            // moment would, with the side it says (session 1437: dropped until then).
                            foreach (var (level, above) in NotationLevels(el))
                                pendingDynamics.Add(new(level, position, staff, voice, null, level == "niente" ? null : above));
                            AttachDue(note, staff, voice);
                            note.LeadingGrace.AddRange(pendingGrace);
                            pendingGrace.Clear();
                            noteAt[note] = (voice, measureNo, position);
                            int noteTicks = int.TryParse(Local(el, "duration")?.Value, out int ndur) ? ndur : 0;
                            position += noteTicks;
                            voiceAt[voice] = position;
                            SettleTremoloPair(note, noteTicks, voice, divisions, openTremolos);
                            lastNote = note;
                            lastNoteOfStaff[staff] = note;
                            partLastNote = note;
                            noteStaff[note] = staff;
                        }
                        else if (slurHost != note)
                        {
                            // …and one on a chord's later head is the chord's, as its slur is: a
                            // chord prints one level. The head's own, or one due at the chord, stands.
                            foreach (var (level, above) in NotationLevels(el))
                                if (!slurHost.Articulations.Any(LysWriter.IsDynamic))
                                {
                                    slurHost.Articulations.Insert(0, level);
                                    if (above is { } side && level != "niente")
                                        placed[(slurHost, level)] = side;
                                }
                        }
                        target.Add(note);
                        break;
                    }

                    case "barline":
                        ReadBarline(el, measure);
                        break;
                }
            }
            // Any annotation with no following note still gets recorded (the writer
            // drops a dangling @chord/@fig with a warning rather than mis-attaching).
            measure.Voice(lastVoice).AddRange(pendingAnnotations);
            // A dynamic past the bar's last onset (on its last note, at that note's end)
            // belongs to that note of its staff: it used to be dropped. A span's end goes on
            // to the next bar's note instead (carriedEnds).
            foreach (var pending in pendingDynamics)
            {
                var (dyn, dynStaff) = (pending.Dynamic, pending.Staff);
                // A clef after the bar's last note stands at the next bar's first (and is drawn
                // before the bar line between them, as a clef opening a bar is).
                if ((dyn.StartsWith('!') && !EndsWithItsNote(dyn)) || dyn.StartsWith(ClefMark, StringComparison.Ordinal)
                    || dyn.StartsWith(KeyMark, StringComparison.Ordinal))
                    carriedEnds.Add((dyn, dynStaff));
                else if ((dynStaff is { } s && lastNoteOfStaff.TryGetValue(s, out var own) ? own : lastNote) is { } host)
                {
                    host.Articulations.Add(dyn);
                    NoteDirected(host, dyn, dynStaff);
                }
            }
            pendingDynamics.Clear();
            ConnectArpeggios(arpeggiated);
            ReadArpeggioBrackets(bracketed);

            // Under a measure-repeat sign (ReadAttributes): every Nth measure opens a repetition.
            // A staff's own sign — or its own stop under the part's — is kept beside the part's
            // (ImportMeasure.PercentOn reads it).
            bool partsRuns = percent.TryGetValue(0, out var partsSign) && partsSign.Bars > 0;
            foreach (int staff in percent.Keys.ToList())
            {
                var (repeated, written) = percent[staff];
                // A stop has nothing more to say, but for a staff's under the part's running sign.
                if (repeated == 0 && (staff == 0 || !partsRuns))
                {
                    percent.Remove(staff);
                    continue;
                }
                bool opens = repeated > 0 && written % repeated == 0;
                if (staff == 0)
                    (measure.PercentBars, measure.PercentInside) = (opens ? repeated : 0, repeated > 0 && !opens);
                else
                    (measure.StaffPercent ??= new())[staff] = (opens ? repeated : 0, repeated > 0 && !opens);
                if (repeated > 0)
                    percent[staff] = (repeated, written + 1);
            }

            part.Measures.Add(measure);
        }
        if (pendingGrace.Count > 0)
            report.Warn(measureNo, "grace notes after the part's last note have no note to lead to, so they are dropped.");
        // An end after the part's last note has no next note to stand on: its staff's last
        // note carries it — Lily# requires the end, and a line one note short beats none.
        foreach (var (end, endStaff) in carriedEnds.Where(e => !e.Mark.StartsWith(ClefMark, StringComparison.Ordinal)
                     && !e.Mark.StartsWith(KeyMark, StringComparison.Ordinal)))
            if ((endStaff is { } s && lastNoteOfStaff.TryGetValue(s, out var own) ? own
                    : partLastNote) is { } host)
            {
                host.Articulations.Add(end);
                NoteDirected(host, end, endStaff);
            }

        part.Clef = clefSet ?? "treble";
        part.TranspositionSemitones = transposeSet;
        part.PedalStyle = pedalStyles.Count == 0 ? null
            : pedalStyles.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key;

        // A part whose voices span more than one staff (a piano grand staff) splits
        // into one Lily# part per staff, grouped into a grandStaff by the score.
        // A voice sits on the staff most of its notes are written on (the first of equals): a
        // note written on the other one is a cross-staff note, and until 2026-11-04 whichever
        // staff a voice's LAST note named took the whole voice, so a left hand ending on a note
        // up in the right hand's staff left one staff, its clef mid-air.
        foreach (var voice in voiceStaff.Keys.ToList())
        {
            int best = voiceStaff[voice], most = staffCounts.GetValueOrDefault((voice, best));
            foreach (var ((v, s), count) in staffCounts)
                if (v == voice && (count > most))
                    (best, most) = (s, count);
            voiceStaff[voice] = best;
        }
        PairSlurs(slurEnds, report);
        PairTies(tiedNotes, noteAt, report);
        var staves = voiceStaff.Values.Distinct().OrderBy(s => s).ToList();
        // A TAB staff beside a notation staff holds the same notes again, with their strings
        // and frets (what MusicXmlExporter writes for `staff gt  tab gt`): its voices are a
        // copy, not more music, and are dropped rather than split into a part of their own.
        var tabStaves = staves.Where(s => staffClefs.GetValueOrDefault(s) == TabClef).ToList();
        if (DeclareFretted(part, staffClefs, staffStrings, staffLines, report) is { } strings)
            SayFretsTheStringsDoNotGive(part, strings, transposeSet ?? 0, doc.Capo ?? 0, report);
        // (The score writes the TAB back: beside the notation staff, or as the part's only staff.)
        if (tabStaves.Count > 0)
            part.Tab = tabStaves.Count < staves.Count ? ImportTab.Beside : ImportTab.Only;
        if (tabStaves.Count > 0 && tabStaves.Count < staves.Count)
        {
            foreach (var measure in part.Measures)
                foreach (var (voice, staff) in voiceStaff)
                    if (tabStaves.Contains(staff))
                        measure.VoiceItems.Remove(voice);
            staves.RemoveAll(tabStaves.Contains);
        }
        if (staves.Count <= 1)
        {
            // The one staff's sign may be written under its number (beside a TAB staff, say).
            foreach (var measure in part.Measures)
                (measure.PercentBars, measure.PercentInside) = measure.PercentOn(staves.Count == 1 ? staves[0] : 1);
            EndWedges(wedgeStops, noteAt, voiceStaff, wedgeNumbers);
            EndOttavasInTheirVoice(ottavaStops, noteAt, voiceStaff, report);
            KeepUnclosedTextSpansAsWords(noteAt);
            KeepUnreleasedUnaCordaAsWords(noteAt);
            ToPlainClefOctave(part.Measures, part.Clef);
            SayDynamicSides([part], placed);
            return new List<ImportPart> { part };
        }
        SendDirectedMarksHome(directed, noteAt, voiceStaff, placed);
        EndWedges(wedgeStops, noteAt, voiceStaff, wedgeNumbers);
        EndOttavasInTheirVoice(ottavaStops, noteAt, voiceStaff, report);
        KeepUnclosedTextSpansAsWords(noteAt);
        KeepUnreleasedUnaCordaAsWords(noteAt);
        // `@cross` names "the other staff", which only two staves answer.
        if (staves.Count == 2)
            foreach (var measure in part.Measures)
                foreach (var (voice, items) in measure.VoiceItems)
                    foreach (var item in items)
                        if (item is ImportNote { IsRest: false } note
                            && noteStaff.TryGetValue(note, out int written)
                            && written != voiceStaff.GetValueOrDefault(voice, written)
                            && staves.Contains(written))
                            note.Articulations.Add("cross");
        var split = SplitByStaff(part, staves, voiceStaff, staffClefs, transposeSet);
        SayDynamicSides(split, placed);
        return split;
    }

    /// <summary>
    /// Writes the side (<c>.up</c> / <c>.down</c>) on each dynamic level and opening hairpin
    /// whose direction stands on another side than Lily# would give it unsaid
    /// (<see cref="ImportNote.SaidSides"/>). Until session 1260 a direction's
    /// <c>placement</c> was not read, so <c>@f.up</c> came back from `lysc xml` as <c>@f</c>.
    /// </summary>
    /// <remarks>
    /// What Lily# gives a mark that says nothing is its line's side
    /// (<see cref="Svg.Collector.DynamicLineSides"/>, one line a voice): the staff's own — above
    /// on a staff with lyrics under it, else below — or the side a mark before it on the line
    /// wrote, while a hairpin keeps the line open. So the walk is the page's: a voice's marks in
    /// time order and, at one moment, a written stop, the hairpin's start, then the level. A
    /// mark is written a side only where its placement differs from that; a direction with no
    /// placement says nothing.
    /// </remarks>
    private static void SayDynamicSides(IReadOnlyList<ImportPart> parts, Dictionary<(ImportNote Note, string Mark), bool> placed)
    {
        if (placed.Count == 0 && !parts.Any(p => p.Measures.Any(m => m.VoiceItems.Values.Any(items =>
                items.Any(i => i is ImportNote n && n.LeadingGrace.Any(g => g.PlacedLevels != null))))))
            return;
        foreach (var part in parts)
        {
            bool staffAbove = LysWriter.HasLyrics(part);
            foreach (int voice in part.Measures.SelectMany(m => m.VoiceItems.Keys).Distinct().ToList())
            {
                var line = default(Svg.Collector.DynamicLineSides);
                foreach (var measure in part.Measures)
                {
                    if (!measure.VoiceItems.TryGetValue(voice, out var items))
                        continue;
                    foreach (var note in items.OfType<ImportNote>())
                    {
                        // Its grace notes come first, each a moment of its own on the line, as
                        // the page reads them (DynamicLineSides.Resolve: a grace is an item).
                        foreach (var grace in note.LeadingGrace)
                        {
                            bool any = false;
                            for (int i = 0; i < grace.Marks.Count; i++)
                            {
                                string mark = grace.Marks[i];
                                if (mark != "niente" && !LysWriter.IsDynamic(mark))
                                    continue;
                                any = true;
                                // A niente rides no line; it ends the hairpin as a level does.
                                if (mark != "niente")
                                {
                                    var unsaid = line;
                                    bool follows = unsaid.Join(null, staffAbove);
                                    bool? written = grace.PlacedLevels != null && grace.PlacedLevels.TryGetValue(mark, out bool up)
                                        && up != follows ? up : null;
                                    line.Join(written, staffAbove);
                                    if (written is { } side)
                                        grace.Marks[i] = mark + (side ? ".up" : ".down");
                                }
                                line.HairpinEnds();
                            }
                            if (any)
                                line.MomentEnds();
                        }
                        var marks = note.Articulations;
                        bool Say(string mark)
                        {
                            var unsaid = line;
                            bool follows = unsaid.Join(null, staffAbove);
                            bool? written = placed.TryGetValue((note, mark), out bool above) && above != follows ? above : null;
                            bool stands = line.Join(written, staffAbove);
                            if (written is { } side)
                                (note.SaidSides ??= new())[mark] = side;
                            return stands;
                        }
                        int lastStop = marks.FindLastIndex(m => m is "!cresc" or "!decresc");
                        int lastStart = marks.FindLastIndex(m => m is "cresc" or "decresc");
                        bool level = marks.Any(m => m == "niente" || LysWriter.IsDynamic(m));
                        if (lastStop < 0 && lastStart < 0 && !level)
                            continue;
                        if (lastStop >= 0)
                            line.HairpinEnds();
                        foreach (var mark in marks.Where(m => m is "cresc" or "decresc").ToList())
                        {
                            // (Where it stands, which a cut at a section's edge carries: LysWriter.CutSpan.)
                            (note.HairpinSides ??= new())[mark] = Say(mark);
                            line.HairpinStarts();
                        }
                        foreach (var mark in marks.Where(m => m == "niente" || LysWriter.IsDynamic(m)).ToList())
                        {
                            // A niente rides no line; it ends the hairpin as a level does.
                            if (mark != "niente")
                                Say(mark);
                            // (The level of a hairpin's own start is its start text, not its end.)
                            if (lastStart < 0)
                                line.HairpinEnds();
                        }
                        // `@cresc@!cresc` on one note: the stop written after the start ends it there.
                        if (lastStart >= 0 && lastStop > lastStart)
                            line.HairpinEnds();
                        line.MomentEnds();
                    }
                }
            }
        }
    }

    /// <summary>
    /// Moves the pitches of a staff whose clef carries an octave (<c>treble_8</c>) from where
    /// MusicXML reads them — under the clef, <c>&lt;clef-octave-change&gt;</c> included, so a
    /// <c>treble_8</c> staff's middle line is B3 — to where Lily# writes them: as on the plain
    /// clef, the clef word adding the octave (<c>b</c> on the middle line, sounding B3).
    /// </summary>
    /// <remarks>
    /// The inverse of <c>MusicXmlExporter.ApplyPartHeader</c> / <c>MusicXmlPart.PitchOctaveShift</c>,
    /// and with it <c>&lt;transpose&gt;</c> is the instrument's share alone, taken as it stands.
    /// Until 2026-10-05 both sides read a guitar as "written on the plain clef, the clef's octave
    /// in <c>&lt;transpose&gt;</c> too", which a reader that honours the clef drew an octave high
    /// (LilySharp-Omr feedback #17); a tenor part written the usual way (<c>treble_8</c>,
    /// sounding pitches, no <c>&lt;transpose&gt;</c>) came in an octave low.
    /// </remarks>
    private static void ToPlainClefOctave(IEnumerable<ImportMeasure> measures, string clefWord)
    {
        int octaves = Tablature.Tunings.ClefOctaveShift(PartHeaderDefaults.ParseClefWord(clefWord)) / 12;
        if (octaves == 0)
            return;
        foreach (var measure in measures)
            foreach (var items in measure.VoiceItems.Values)
                foreach (var item in items)
                    if (item is ImportNote note)
                    {
                        if (!note.IsRest)
                            note.Octave -= octaves;
                        foreach (var grace in note.LeadingGrace)
                            grace.Octave -= octaves;
                    }
    }

    /// <summary>
    /// A mark whose &lt;direction&gt; names a staff goes to a note of a voice that LIVES on that
    /// staff: a note merely written there, by a voice of the other staff, belongs to the other
    /// Lily# part once the staves split.
    /// </summary>
    /// <remarks>
    /// Left there, Dichterliebe 12's <c>@!sustain</c> on staff 2 landed on a right-hand voice's
    /// <c>@cross</c> note, so the right hand released a pedal it never pressed and the left hand
    /// never released its own (`lysc check`: "a pedal is never released"). The nearest onset in
    /// the bar; a bar with no such note keeps the mark where it is.
    /// </remarks>
    private static void SendDirectedMarksHome(List<(ImportNote Host, string Mark, int Staff)> directed,
        Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt, Dictionary<int, int> voiceStaff,
        Dictionary<(ImportNote Note, string Mark), bool> placed)
    {
        Dictionary<int, List<ImportNote>>? byMeasure = null;
        foreach (var (host, mark, staff) in directed)
        {
            if (!noteAt.TryGetValue(host, out var at) || voiceStaff.GetValueOrDefault(at.Voice, staff) == staff)
                continue;
            if (byMeasure == null)
            {
                byMeasure = new();
                foreach (var (note, place) in noteAt)
                {
                    if (!byMeasure.TryGetValue(place.Measure, out var list))
                        byMeasure[place.Measure] = list = new();
                    list.Add(note);
                }
            }
            ImportNote? home = null;
            int nearest = int.MaxValue;
            foreach (var candidate in byMeasure[at.Measure])
            {
                var place = noteAt[candidate];
                int distance = Math.Abs(place.Onset - at.Onset);
                if (voiceStaff.GetValueOrDefault(place.Voice, -1) == staff && distance < nearest)
                    (home, nearest) = (candidate, distance);
            }
            if (home != null && host.Articulations.Remove(mark))
            {
                // A release before what follows it on that note, as AttachDue orders them.
                if (mark.StartsWith('!'))
                    home.Articulations.Insert(0, mark);
                else
                    home.Articulations.Add(mark);
                // …and the side it was placed on goes with it (SayDynamicSides).
                if (placed.Remove((host, mark), out bool above))
                    placed[(home, mark)] = above;
            }
        }
    }

    /// <summary>One end of a &lt;slur&gt;: on a grace note or on a note, with where it sounds.</summary>
    private sealed record SlurEnd(ImportGraceNote? Grace, ImportNote? Note, string Number, bool Start,
        int Voice, int Measure, int Onset);

    /// <summary>
    /// Keeps the slurs a Lily# voice can hold: those whose two ends are in one voice. The ends are
    /// paired by number along the music's time, not the stream's.
    /// </summary>
    /// <remarks>
    /// A MusicXML slur may run from one voice to another, even between the staves (Dichterliebe 1,
    /// bar 11: voice 2 on the lower staff to voice 1 on the upper), and the voice written later in
    /// the stream can hold the end that sounds first. A Lily# slur stays in its voice. Until
    /// 2026-11-04 each end was written where it stood, so the `(` went unclosed or met an unrelated
    /// `)` further on, and drew a wrong curve. Such a slur has no spelling, so it is dropped and
    /// reported.
    /// </remarks>
    private static void PairSlurs(List<SlurEnd> ends, ImportReport report)
    {
        foreach (var end in ends)
        {
            if (end.Grace != null)
                end.Grace.SlurStart = false;
            else if (end.Number == "1")
                (end.Note!.SlurStart, end.Note.SlurStop) = (false, false);
            else
                (end.Note!.PhrasingSlurStart, end.Note.PhrasingSlurStop) = (false, false);
        }
        var open = new Dictionary<string, List<SlurEnd>>();
        // A stop before a start at one moment: a note may end one slur and begin the next. A grace
        // note sounds before its main note, whose stop may be the end of the grace note's slur.
        foreach (var end in ends.OrderBy(e => e.Measure).ThenBy(e => e.Onset)
                     .ThenBy(e => e.Grace != null ? 0 : e.Start ? 2 : 1))
        {
            if (!open.TryGetValue(end.Number, out var waiting))
                open[end.Number] = waiting = new();
            if (end.Start)
            {
                waiting.Add(end);
                continue;
            }
            var mate = waiting.LastOrDefault(e => e.Voice == end.Voice) ?? waiting.FirstOrDefault();
            if (mate == null)
            {
                report.Warn(end.Measure, "a slur's end has no start, so it is dropped.");
                continue;
            }
            waiting.Remove(mate);
            if (mate.Voice != end.Voice)
            {
                report.Warn(mate.Measure, $"a slur runs from voice {mate.Voice} to voice {end.Voice} (bar {end.Measure}); "
                    + "a Lily# slur stays in its voice, so it is dropped.");
                continue;
            }
            if (mate.Grace != null)
                mate.Grace.SlurStart = true;
            else if (mate.Number == "1")
                mate.Note!.SlurStart = true;
            else
                mate.Note!.PhrasingSlurStart = true;
            if (end.Number == "1")
                end.Note!.SlurStop = true;
            else
                end.Note!.PhrasingSlurStop = true;
        }
        foreach (var unended in open.Values.SelectMany(w => w))
            report.Warn(unended.Measure, "a slur has no end, so it is dropped.");
    }

    /// <summary>
    /// Keeps the ties a Lily# voice can hold, as <see cref="PairSlurs"/> keeps its slurs: the two
    /// ends are paired by sounding pitch along the music's time, and one that runs to another
    /// voice has no spelling, so it is dropped and reported. A `~` left there met a note of another
    /// pitch: nothing was drawn, and the check blamed the book (Dichterliebe 1, 19 of them). So too
    /// a tie over other notes of its voice, and one between two spellings of a pitch: a Lily# tie
    /// joins a note to the next one, of the same written pitch.
    /// </summary>
    private static void PairTies(List<(ImportNote Note, int Voice, int Measure, int Onset)> notes,
        Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt, ImportReport report)
    {
        static int Sounding(ImportNote n) => n.Octave * 12 + new[] { 0, 2, 4, 5, 7, 9, 11 }[n.Step] + n.Alter;
        var heads = noteAt.Values.GroupBy(h => h.Voice).ToDictionary(g => g.Key,
            g => g.Select(h => (h.Measure, h.Onset)).Distinct().OrderBy(h => h.Measure).ThenBy(h => h.Onset).ToList());
        bool Next(int voice, (int Measure, int Onset) from, (int Measure, int Onset) to)
        {
            var after = heads[voice].FirstOrDefault(h => h.Measure > from.Measure
                || (h.Measure == from.Measure && h.Onset > from.Onset));
            return after == to;
        }
        var open = new Dictionary<int, List<(ImportNote Note, int Voice, int Measure, int Onset)>>();
        foreach (var (note, voice, measure, onset) in notes.OrderBy(n => n.Measure).ThenBy(n => n.Onset))
        {
            if (!open.TryGetValue(Sounding(note), out var waiting))
                open[Sounding(note)] = waiting = new();
            // Its stop before its start: a note may end one tie and begin the next.
            if (note.TieStop)
            {
                int mate = waiting.FindLastIndex(w => w.Voice == voice);
                if (mate < 0)
                    mate = waiting.Count > 0 ? 0 : -1;
                if (mate < 0)
                    note.TieStop = false;
                else
                {
                    var start = waiting[mate];
                    waiting.RemoveAt(mate);
                    string? why = start.Voice != voice
                        ? $"runs from voice {start.Voice} to voice {voice} (bar {measure}); a Lily# tie stays in its voice"
                        : !Next(voice, (start.Measure, start.Onset), (measure, onset))
                            ? $"passes over other notes of its voice to bar {measure}; a Lily# tie joins a note to the next"
                            : start.Note.Step != note.Step || start.Note.Alter != note.Alter || start.Note.Quarter != note.Quarter
                                ? $"joins two spellings of a pitch (bar {measure}); a Lily# tie joins one written pitch"
                                : null;
                    if (why != null)
                    {
                        start.Note.TieStart = false;
                        note.TieStop = false;
                        report.Warn(start.Measure, $"a tie {why}, so it is dropped.");
                    }
                }
            }
            if (note.TieStart)
                waiting.Add((note, voice, measure, onset));
        }
        foreach (var (note, _, measure, _) in open.Values.SelectMany(w => w))
        {
            note.TieStart = false;
            report.Warn(measure, "a tie has no end, so it is dropped.");
        }
    }

    /// <summary>
    /// A wedge's stop as <c>@!cresc</c> / <c>@!decresc</c>, on the last note of the wedge's voice
    /// before the stop: the end includes its note, up to that note's right edge, which is where
    /// the stop stands. Until 2026-11-04 the stop was not read and a hairpin ran on to the next
    /// dynamic, however far that was.
    /// </summary>
    /// <remarks>
    /// Nothing is written when the voice's next note carries a dynamic or a hairpin: that ends the
    /// wedge where it stops, and is how a hairpin ending on a dynamic is spelled.
    /// <para>The stop ends the open wedge of ITS <c>number</c> (session 1259): two voices'
    /// hairpins run at one time under two numbers, and until then the stop took the latest
    /// wedge open on its staff, so a second voice's stop closed the first voice's hairpin. A stop
    /// whose number no open wedge carries falls back to that older reading.</para>
    /// </remarks>
    private static void EndWedges(List<(int Measure, int At, int? Staff, string Number)> stops,
        Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt, Dictionary<int, int> voiceStaff,
        Dictionary<ImportNote, string> wedgeNumbers)
    {
        if (stops.Count == 0)
            return;
        var byTime = noteAt.OrderBy(n => n.Value.Measure).ThenBy(n => n.Value.Onset).ToList();
        var ended = new HashSet<ImportNote>();
        foreach (var (measure, at, staff, number) in stops.OrderBy(s => s.Measure).ThenBy(s => s.At))
        {
            bool Before((int Voice, int Measure, int Onset) p) => p.Measure < measure || (p.Measure == measure && p.Onset < at);
            var open = byTime.Where(n => Before(n.Value) && !ended.Contains(n.Key)
                && n.Key.Articulations.Any(a => a is "cresc" or "decresc")
                && (staff == null || voiceStaff.GetValueOrDefault(n.Value.Voice, staff.Value) == staff)).ToList();
            var opener = open.LastOrDefault(n => wedgeNumbers.GetValueOrDefault(n.Key, "1") == number).Key
                ?? open.LastOrDefault().Key;
            if (opener == null)
                continue;
            ended.Add(opener);
            var inVoice = byTime.Where(n => n.Value.Voice == noteAt[opener].Voice).Select(n => n.Key).ToList();
            int from = inVoice.IndexOf(opener);
            int last = from;
            while (last + 1 < inVoice.Count && Before(noteAt[inVoice[last + 1]]))
                last++;
            // A dynamic or a hairpin met on the way has already ended it.
            if (inVoice.Skip(from + 1).Take(last - from + 1).Any(n => n.Articulations.Any(EndsAHairpin)))
                continue;
            string name = opener.Articulations.Last(a => a is "cresc" or "decresc");
            // A wedge under one note is `@cresc@!cresc`, which spans that note's length.
            inVoice[last].Articulations.Add("!" + name);
        }
    }

    /// <summary>
    /// An octave line ends in the voice it opened in, on that voice's last note before the stop, as
    /// a wedge does (<see cref="EndWedges"/>). The stop's first home is its staff's last note in the
    /// stream, which may be another voice's and even sound before the line opens: a Lily# line ended
    /// there is never closed (Kinkel op. 7/1, Boulanger Clairières 2).
    /// </summary>
    private static void EndOttavasInTheirVoice(List<(string Name, int Measure, int At, int? Staff)> stops,
        Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt, Dictionary<int, int> voiceStaff,
        ImportReport report)
    {
        if (stops.Count == 0)
            return;
        foreach (var note in noteAt.Keys)
            note.Articulations.RemoveAll(EndsWithItsNote);
        var byTime = noteAt.OrderBy(n => n.Value.Measure).ThenBy(n => n.Value.Onset).ToList();
        // (By note AND line: one note may open two — `e4@palmMute@letRing` — and until session
        // 1261 the first one's end used the note up, so the second line's end found no start.)
        var ended = new HashSet<(ImportNote Note, string Name)>();
        foreach (var (name, measure, at, staff) in stops.OrderBy(s => s.Measure).ThenBy(s => s.At))
        {
            bool Before((int Voice, int Measure, int Onset) p) => p.Measure < measure || (p.Measure == measure && p.Onset < at);
            // (A text spanner's start is its name, or its name and its word: textSpan("…").)
            var open = byTime.Where(n => Before(n.Value) && !ended.Contains((n.Key, name))
                && n.Key.Articulations.Any(a => a == name || a.StartsWith(name + "(", StringComparison.Ordinal))).ToList();
            // Each hand may have a line of its own open at once.
            var opener = open.LastOrDefault(n => staff == null || voiceStaff.GetValueOrDefault(n.Value.Voice) == staff).Key
                ?? open.LastOrDefault().Key;
            if (opener == null)
            {
                report.Warn(measure, (OpensATextSpan(name) ? "a dashed line's" : "an octave line's") + " end has no start, so it is dropped.");
                continue;
            }
            ended.Add((opener, name));
            int voice = noteAt[opener].Voice;
            byTime.Last(n => n.Value.Voice == voice && Before(n.Value)).Key.Articulations.Add("!" + name);
        }
    }

    /// <summary>
    /// A text spanner nothing closes in its voice stays the words on the page (session 1236): a
    /// Lily# spanner with no end draws nothing at all (LYS4018), and a file may start a dashed
    /// line it never stops, or stop it in a voice Lily# cannot close it from. So does a second
    /// start while one is open, which Lily# ignores.
    /// </summary>
    private static void KeepUnclosedTextSpansAsWords(Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt)
    {
        foreach (var voice in noteAt.GroupBy(n => n.Value.Voice))
        {
            // Each line is its own: the text spanner, the palm mute and the let ring run beside
            // one another (session 1261; a barre with no end is its label, and stays).
            var open = new Dictionary<string, (ImportNote Note, string Mark)>(StringComparer.Ordinal);
            static string? Line(string mark)
                => OpensATextSpan(mark) ? "text" : mark is "palmMute" or "letRing" ? mark : null;
            void Words((ImportNote Note, string Mark) span)
            {
                int at = span.Note.Articulations.IndexOf(span.Mark);
                string words = span.Mark switch
                {
                    "rit" => "rit.",
                    "accel" => "accel.",
                    "rall" => "rall.",
                    "palmMute" or "letRing" => Svg.Model.MusicMarkItem.TextSpanSugarText(span.Mark)!,
                    "textSpan" => "",
                    _ => span.Mark["textSpan(\"".Length..^2],
                };
                if (words.Length == 0)
                    span.Note.Articulations.RemoveAt(at);
                else
                    span.Note.Articulations[at] = "text(\"" + words + "\").up";
            }
            foreach (var note in voice.OrderBy(n => n.Value.Measure).ThenBy(n => n.Value.Onset).Select(n => n.Key))
                foreach (var mark in note.Articulations.ToList())
                    if (Line(mark) is { } line)
                    {
                        if (open.ContainsKey(line))
                            Words((note, mark));
                        else
                            open[line] = (note, mark);
                    }
                    else if (mark.StartsWith('!') && Line(mark[1..]) is { } closed)
                        open.Remove(closed);
            foreach (var unclosed in open.Values)
                Words(unclosed);
        }
    }

    /// <summary>A mark a &lt;direction&gt; holds until its note arrives: where it stands in the
    /// bar, the staff and the voice the direction names (null = any), and for an opening hairpin
    /// the <c>number</c> of its wedge.</summary>
    /// <param name="Above">For a dynamic level or an opening hairpin, the side its direction's
    /// <c>placement</c> says (above true, below false), null for none said.</param>
    private readonly record struct PendingMark(string Dynamic, int At, int? Staff, int? Voice = null, string? Wedge = null,
        bool? Above = null);

    /// <summary>A mark that ends the hairpin before it: a dynamic, or another hairpin.</summary>
    private static bool EndsAHairpin(string mark)
        => mark is "cresc" or "decresc" or "niente" || LysWriter.IsDynamic(mark);

    /// <summary>
    /// An "una corda" no "tre corde" follows stays the words on the page: <c>@unaCorda</c> opens a
    /// span that must be released, and many scores never print the release (Holmes, Melodies 16).
    /// </summary>
    private static void KeepUnreleasedUnaCordaAsWords(Dictionary<ImportNote, (int Voice, int Measure, int Onset)> noteAt)
    {
        ImportNote? down = null;
        void Words()
        {
            if (down != null)
                down.Articulations[down.Articulations.IndexOf("unaCorda")] = "text(\"una corda\")";
        }
        foreach (var note in noteAt.OrderBy(n => n.Value.Measure).ThenBy(n => n.Value.Onset).Select(n => n.Key))
            foreach (var mark in note.Articulations.ToList())
                if (mark == "unaCorda")
                {
                    Words();
                    down = note;
                }
                else if (mark is "treCorde")
                    down = null;
        Words();
    }

    /// <summary>
    /// The Lily# <c>pedal</c> style a &lt;pedal&gt; asks for. MusicXML: <c>sign</c> is yes by
    /// default where <c>line</c> is no, and no where <c>line</c> is yes.
    /// </summary>
    private static string PedalStyleOf(XElement pedal)
    {
        bool line = (string?)pedal.Attribute("line") == "yes";
        bool sign = (string?)pedal.Attribute("sign") is { } written ? written == "yes" : !line;
        return line ? (sign ? "mixed" : "bracket") : "text";
    }

    /// <summary>Splits a multi-staff part into one part per staff (grouped as a grand
    /// staff), each keeping only the voices that sit on it, with its own clef.</summary>
    private static List<ImportPart> SplitByStaff(
        ImportPart part, List<int> staves,
        Dictionary<int, int> voiceStaff, Dictionary<int, string> staffClefs,
        int? transposeTotal)
    {
        var result = new List<ImportPart>();
        foreach (int staff in staves)
        {
            string staffClef = staffClefs.TryGetValue(staff, out var clef) ? clef
                             : staff == staves[0] ? "treble" : "bass";
            var sub = new ImportPart
            {
                Id = $"{part.Id}s{staff}",
                Name = StaffPartName(part.Name, staff, staves),
                Label = staff == staves[0] ? part.Label : null,
                StaffGroup = part.Id,
                Clef = staffClef,
                // ⚠️ <transpose> is the PART's, so every staff of a split part keeps it —
                // the split used to drop it and a transposing grand staff came back at
                // written pitch. Each staff reads it against its OWN clef.
                TranspositionSemitones = transposeTotal,
                PedalStyle = part.PedalStyle,
                // The instrument is the part's too: each of its staves is that instrument's.
                Instrument = part.Instrument,
                Tuning = part.Tuning,
            };
            foreach (var measure in part.Measures)
            {
                var m = new ImportMeasure
                {
                    Implicit = measure.Implicit,
                    NewSystem = measure.NewSystem,
                    Key = measure.Key,
                    Time = measure.Time,
                    Tempo = measure.Tempo, TempoWords = measure.TempoWords, TempoCountHidden = measure.TempoCountHidden,
                    RepeatForward = measure.RepeatForward,
                    BarlineRight = measure.BarlineRight,
                    // The fermata over the bar line, on the upper staff's line once.
                    BarFermata = staff == staves[0] ? measure.BarFermata : null,
                };
                (m.PercentBars, m.PercentInside) = measure.PercentOn(staff);
                foreach (var (voice, items) in measure.VoiceItems)
                    if (voiceStaff.GetValueOrDefault(voice, 1) == staff)
                        m.Voice(voice).AddRange(items);
                sub.Measures.Add(m);
            }
            ToPlainClefOctave(sub.Measures, staffClef);
            result.Add(sub);
        }
        return result;
    }

    /// <summary>A readable Lily# part name per staff of a split part: RH/LH for the
    /// common two-staff piano, else "… staff N".</summary>
    private static string StaffPartName(string? baseName, int staff, List<int> staves)
    {
        string b = string.IsNullOrWhiteSpace(baseName) ? "Part" : baseName!;
        if (staves.Count == 2)
            return b + (staff == staves[0] ? " RH" : " LH");
        return $"{b} staff {staff}";
    }

    private static void ReadAttributes(
        XElement el, ImportMeasure measure, ref int divisions, ref string? clefSet,
        ref int? transposeSet,
        Dictionary<int, string> staffClefs, ImportReport report, int measureNo,
        bool midBar, Dictionary<int, string> clefsInForce, ref int staffCount, Action<string, int?> clefAtItsNote,
        Action<ImportKey, int?, bool> keyAtItsNote, ref ImportKey? keyInForce, Dictionary<int, (int Bars, int Written)> percent)
    {
        if (int.TryParse(Local(el, "divisions")?.Value, out int d) && d > 0)
            divisions = d;
        if (int.TryParse(Local(el, "staves")?.Value, out int staves))
            staffCount = staves;

        // The exporter writes `R1*N` as N whole-measure rests with this on the first; the
        // writer folds them back into one `R…*N`.
        if (int.TryParse(Local(Local(el, "measure-style"), "multiple-rest")?.Value, out int bars) && bars > 1)
            measure.MultipleRest = bars;

        // A measure-repeat sign: from its start to its stop the measures are the N bars before
        // them again (the count is the element's content; 1 with none). `lysc xml` writes a
        // `%` so, with the bars' notes behind the sign; until session 1406 only the notes were
        // read, and a `%` came back written out — with the marks the page prints once.
        // A measure-style with a number is that staff's alone, and one with none is every
        // staff's: it ends what each staff had of its own. (Until session 1407 the number was
        // not read, so the sign over one hand of a grand staff repeated the other hand's bar too.)
        foreach (var style in Els(el, "measure-style"))
        {
            if (Local(style, "measure-repeat") is not { } repeat)
                continue;
            var sign = (string?)repeat.Attribute("type") == "start"
                ? (int.TryParse(repeat.Value.Trim(), out int n) && n is > 0 and <= Syntax.PercentMarkSyntax.MaxBars ? n : 1, 0)
                : (0, 0);
            if (int.TryParse((string?)style.Attribute("number"), out int staff) && staff > 0)
                percent[staff] = sign;
            else
            {
                percent.Clear();
                percent[0] = sign;
            }
        }

        // A key at a bar's head is the bar's. One inside the bar stands before the note at its
        // moment, on the staff it names (a key in the music is its part's alone): until
        // 2026-11-28 it was read at the bar's head, over the notes written before it.
        foreach (var keyEl in Els(el, "key"))
        {
            ImportKey? key = null;
            if (int.TryParse(Local(keyEl, "fifths")?.Value, out int fifths))
            {
                string mode = Local(keyEl, "mode")?.Value.Trim().ToLowerInvariant() ?? "major";
                key = new ImportKey(fifths, mode);
            }
            // A <key> that states nothing — no <fifths>, no <key-step> — is no signature:
            // `key none` (2026-11-15), which is what `lysc xml` writes for it.
            else if (Local(keyEl, "key-step") == null)
            {
                key = new ImportKey(0, ImportKey.NoneMode);
            }
            else
            {
                report.Warn(measureNo, "non-traditional key signature dropped.");
            }
            if (key is not { } said)
                continue;
            if (midBar)
                keyAtItsNote(said, int.TryParse((string?)keyEl.Attribute("number"), out int keyStaff) ? keyStaff : null, said == keyInForce);
            else
                measure.Key = said;
            keyInForce = said;
        }

        var timeEl = Local(el, "time");
        if (timeEl != null)
        {
            if (Local(timeEl, "senza-misura") != null)
                report.Warn(measureNo, "senza-misura (unmeasured) time dropped.");
            else if (int.TryParse(Local(timeEl, "beats")?.Value, out int beats)
                     && int.TryParse(Local(timeEl, "beat-type")?.Value, out int beatType))
                measure.Time = new ImportTime(beats, beatType);
        }

        // A multi-staff part carries one <clef number="N"> per staff; a single-staff
        // part omits the number (staff 1). Record each so a split keeps its own clef.
        foreach (var clefEl in Els(el, "clef"))
        {
            int staff = int.TryParse((string?)clefEl.Attribute("number"), out int n) ? n : 1;
            // A TAB staff is remembered as one (ReadPart drops it when it is a notation
            // staff's copy); it names no clef of its own.
            if (string.Equals(Local(clefEl, "sign")?.Value.Trim(), "TAB", StringComparison.OrdinalIgnoreCase))
            {
                staffClefs.TryAdd(staff, TabClef);
                continue;
            }
            string name = ClefName(clefEl, report, measureNo);
            staffClefs.TryAdd(staff, name);
            bool isTheFirst = !clefsInForce.TryGetValue(staff, out var inForce);
            clefsInForce[staff] = name;
            // A later clef is a word in the music, and the music takes fewer than a part header.
            if (!isTheFirst && name != inForce && name is not ("treble" or "bass" or "alto" or "tenor" or "treble_8"))
            {
                report.Warn(measureNo, $"the clef {name} has no spelling inside music, so this change is dropped.");
                continue;
            }
            // Inside the bar, or on one staff of several: it stands before the note at its moment
            // and goes where that note goes when the staves split. Until 2026-11-04 a change inside
            // a bar was read at the bar's head, and a split staff's changes were lost.
            if (!isTheFirst && (midBar || staffCount > 1))
            {
                if (name != inForce)
                    clefAtItsNote(name, staffCount > 1 ? staff : null);
                continue;
            }
            measure.Clef = name;        // mid-piece single-staff clef change
            clefSet ??= name;           // first clef becomes the part header clef
        }

        // <transpose> is what the written pitch SOUNDS beyond the clef: the pitches are read
        // under their clef, <clef-octave-change> included (ToPlainClefOctave moves them to the
        // plain clef's octave the clef word adds back), so this is the instrument's own shift
        // and is taken as it stands.
        var transEl = Local(el, "transpose");
        if (transEl != null && transposeSet == null)
        {
            int chromatic = int.TryParse(Local(transEl, "chromatic")?.Value, out int c) ? c : 0;
            int octaveChange = int.TryParse(Local(transEl, "octave-change")?.Value, out int oc) ? oc : 0;
            int semis = chromatic + octaveChange * 12;
            // Any shift is stated since `transposition` takes a pitch (2026-11-15): until then
            // only whole octaves were, and a B♭ clarinet's part came in at written pitch with a
            // warning — it played a tone high.
            if (semis != 0)
                transposeSet = semis;
        }
    }

    /// <summary>Remembers what each staff's <c>&lt;staff-details&gt;</c> says of it: its
    /// <c>&lt;staff-lines&gt;</c>, and its open strings (<c>&lt;staff-tuning&gt;</c>) as sounding
    /// MIDI pitches from line 1 up — the order of <see cref="Tablature.Tunings"/>' table, the
    /// highest string number first (<c>MusicXmlTab.Details</c> writes them so). A staff's first
    /// statement stands; strings that cannot be read are an empty list.</summary>
    /// <remarks>Lily# has one tuning a part (the header's <c>tuning</c>), so a staff retuned in
    /// the course of the piece keeps its first strings and the retuning is said: until session
    /// 1442 it was left in silence, and a TAB retuned to drop D at bar 2 lost every low D from
    /// its frets (Lab sessions/p1442/tun s4).</remarks>
    private static void ReadStaffDetails(
        XElement attributes, Dictionary<int, int[]> staffStrings, Dictionary<int, int> staffLines,
        ImportReport report, int measureNo)
    {
        foreach (var details in Els(attributes, "staff-details"))
        {
            int staff = int.TryParse((string?)details.Attribute("number"), out int n) ? n : 1;
            if (int.TryParse(Local(details, "staff-lines")?.Value, out int lines))
                staffLines.TryAdd(staff, lines);
            var tunings = Els(details, "staff-tuning").ToList();
            if (tunings.Count == 0)
                continue;
            var strings = new SortedDictionary<int, int>();
            foreach (var tuning in tunings)
            {
                int step = Local(tuning, "tuning-step")?.Value.Trim() is { Length: 1 } letter ? "CDEFGAB".IndexOf(letter[0]) : -1;
                double alter = 0;
                if (step < 0
                    || !int.TryParse((string?)tuning.Attribute("line"), out int line)
                    || !int.TryParse(Local(tuning, "tuning-octave")?.Value, out int octave)
                    || (Local(tuning, "tuning-alter") is { } alterEl
                        && !double.TryParse(alterEl.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out alter))
                    || alter != Math.Round(alter))
                {
                    strings.Clear();
                    break;
                }
                strings[line] = 12 * (octave + 1) + StepSemitones[step] + (int)alter;
            }
            int[] read = [.. strings.Values];
            if (staffStrings.TryGetValue(staff, out var first))
            {
                if (first.Length > 0 && read.Length > 0 && !first.AsSpan().SequenceEqual(read))
                    report.Warn(measureNo, $"staff {staff} is retuned here: Lily# has one tuning a part, so its first strings are kept and the frets after this bar are counted from them.");
                continue;
            }
            staffStrings[staff] = read;
        }
    }

    /// <summary>
    /// The capo a staff's <c>&lt;staff-details&gt;</c> says (<c>&lt;capo&gt;</c>, which lysc xml writes
    /// for the file's <c>capo N</c>): the file's, as Lily# has one capo a file. Until session 1441
    /// it was not read, so a book with a capo came back without one and its TAB counted the frets
    /// from the nut (Lab sessions/p1441/tab t3). A second, different capo is said and left.
    /// </summary>
    private static void ReadCapo(XElement attributes, ImportDocument doc, ImportReport report, int measureNo)
    {
        foreach (var details in Els(attributes, "staff-details"))
        {
            if (!int.TryParse(Local(details, "capo")?.Value, out int capo) || capo < 0)
                continue;
            if (doc.Capo == null)
                doc.Capo = capo;
            else if (doc.Capo != capo)
                report.Warn(measureNo, $"a capo at fret {capo} is not the file's capo at {doc.Capo}: Lily# has one capo a file, so it is left.");
        }
    }

    /// <summary>The semitones of C D E F G A B above C.</summary>
    private static readonly int[] StepSemitones = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// Says the part is a fretted instrument's where the file says so — it has a TAB staff, or a
    /// staff of it names its strings (<c>&lt;staff-tuning&gt;</c>) — as the part header's
    /// <c>instrument</c> (<see cref="ImportPart.Instrument"/>) or <c>tuning</c>
    /// (<see cref="ImportPart.Tuning"/>), and reads the part's one-note wavy lines as
    /// <c>@vibrato</c> (owner's decision 2026-11-15). Until then no part came back fretted, so a
    /// guitar's <c>@vibrato</c>, written by `lysc xml` as that wavy line, was not read: on a part
    /// that is nobody's to fret the mark is a singer's, and a warning.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN. The General MIDI sound is NOT asked (the decision): a program change names
    /// a sound, and a piano playing a guitar's patch is no guitar.
    /// <para>The word: strings that are exactly a preset's are that <c>instrument</c> (guitar,
    /// bass, bass5, bass6, ukulele, and the banjo in open G); any other named tuning or a list of
    /// four to eight strings is a <c>tuning</c>, which makes the part fretted and guesses no
    /// instrument; a TAB staff that names no strings is a guitar's, or a bass's on four lines.
    /// The bowed strings' tunings are no fretted instrument's (a mandolin's are the violin's, and
    /// the file does not say which), and strings that spell no tuning say nothing.</para>
    /// <para>⚠️ A bass's preset and tunings carry its octave (<c>GetTransposition</c>,
    /// <c>TuningTransposition</c>: the part is written an octave above its sound). A bass the
    /// file writes AT its sounding pitch — no <c>&lt;transpose&gt;</c> — is declared all the
    /// same since 2026-11-15, and its header states <c>transposition c'</c>, "none"
    /// (<c>LysWriter</c> writes it where the declared instrument carries a shift the file does
    /// not): until <c>transposition</c> took a pitch there was no word for it, and such a part
    /// was left undeclared rather than moved an octave.</para>
    /// </remarks>
    /// <returns>The open strings the part is declared on (its <c>instrument</c>'s when the file
    /// names none), or null when it is not declared fretted.</returns>
    private static int[]? DeclareFretted(
        ImportPart part, Dictionary<int, string> staffClefs, Dictionary<int, int[]> staffStrings,
        Dictionary<int, int> staffLines, ImportReport report)
    {
        var tabStaves = staffClefs.Where(c => c.Value == TabClef).Select(c => c.Key).OrderBy(s => s).ToList();
        if (tabStaves.Count == 0 && staffStrings.Count == 0)
            return null;
        int[] strings = staffStrings.Count > 0
            ? PartStrings(tabStaves, staffStrings, report)
            : Tablature.Tunings.GetTuning(staffLines.GetValueOrDefault(tabStaves[0]) == 4 ? Syntax.TuningType.Bass : Syntax.TuningType.Guitar);
        var (instrument, tuning) = FrettedWords(strings);
        if (instrument == null && tuning == null)
            return null;
        part.Instrument = instrument;
        part.Tuning = tuning;
        foreach (var measure in part.Measures)
            foreach (var items in measure.VoiceItems.Values)
                foreach (var item in items)
                    if (item is ImportNote { WavyLineOnItself: true } note)
                        note.Articulations.Add("vibrato");
        return strings;
    }

    /// <summary>
    /// Says where the file's frets (<c>&lt;technical&gt;&lt;fret&gt;</c>) are not the ones the
    /// part's strings give its notes: Lily# frets a note from its sounding pitch, its string and
    /// the capo, and writes no fret, so its TAB shows other numbers than the file's. That happens
    /// when the file's strings are not the ones the part keeps (a retuning, two staves that name
    /// different strings), when a TAB names no strings and is not in the preset's, or when the
    /// file counts from the nut while it has a capo. Until session 1443 the fret was not read, and
    /// every such TAB came in changed in silence (Lab sessions/p1443). One warning a part, at the
    /// first bar where a fret differs.
    /// </summary>
    /// <remarks>LILYSHARP-OWN. A sounding pitch is the written one plus the part's
    /// <c>&lt;transpose&gt;</c>: the pitches are read under their clef, its octave change
    /// included. The frets count from the capo (what <c>lysc xml</c> writes). A quarter tone and
    /// a string the part does not have are not compared; a grace note is, since session 1444
    /// (its string was not read until then).</remarks>
    private static void SayFretsTheStringsDoNotGive(
        ImportPart part, int[] strings, int transpose, int capo, ImportReport report)
    {
        int differ = 0, firstBar = 0;
        bool allByTheCapo = capo > 0;
        void Compare(int bar, int octave, int step, int alter, int quarter, int? stringNumber, int? fileFret)
        {
            if (quarter != 0 || stringNumber is not int str || fileFret is not int fret || str > strings.Length)
                return;
            int sounding = 12 * (octave + 1) + StepSemitones[step] + alter + transpose;
            int given = sounding - strings[strings.Length - str] - capo;
            if (given == fret)
                return;
            if (differ++ == 0)
                firstBar = bar + 1;
            allByTheCapo &= fret == given + capo;
        }
        for (int bar = 0; bar < part.Measures.Count; bar++)
            foreach (var items in part.Measures[bar].VoiceItems.Values)
                foreach (var item in items)
                {
                    if (item is not ImportNote { DrumName: null } note)
                        continue;
                    foreach (var g in note.LeadingGrace)
                        Compare(bar, g.Octave, g.Step, g.Alter, g.Quarter, g.StringNumber, g.Fret);
                    if (!note.IsRest)
                        Compare(bar, note.Octave, note.Step, note.Alter, note.Quarter, note.StringNumber, note.Fret);
                }
        if (differ == 0)
            return;
        string why = allByTheCapo
            ? $"the file counts them from the nut and Lily# from the capo, so the TAB shows them {capo} lower"
            : "Lily# frets each from its pitch, its string and the capo, and the part's strings do not give the file's frets, so the TAB shows other numbers";
        report.Warn(firstBar, $"{differ} note{(differ == 1 ? " is" : "s are")} at other frets than the file's: {why}.");
    }

    /// <summary>
    /// The open strings the part is tuned to, of all its staves' <c>&lt;staff-tuning&gt;</c>s: a
    /// TAB staff's first, as its frets count from them, then the other staves' in their order —
    /// the first that can be read. Strings another staff names otherwise are said and left: a
    /// part has one tuning. Until session 1442 the lowest staff's stood, so a notation staff that
    /// named the standard strings beside a TAB in drop D dropped the TAB's low D
    /// (Lab sessions/p1442/tun s1).
    /// </summary>
    private static int[] PartStrings(List<int> tabStaves, Dictionary<int, int[]> staffStrings, ImportReport report)
    {
        var order = tabStaves.Where(staffStrings.ContainsKey)
            .Concat(staffStrings.Keys.Where(s => !tabStaves.Contains(s)).OrderBy(s => s)).ToList();
        int chosen = order.FirstOrDefault(s => staffStrings[s].Length > 0, order[0]);
        var strings = staffStrings[chosen];
        foreach (int staff in order)
            if (staff != chosen && staffStrings[staff].Length > 0 && !staffStrings[staff].AsSpan().SequenceEqual(strings))
                report.Warn($"staff {staff} names other strings than staff {chosen}: a part has one tuning, so staff {chosen}'s are kept.");
        return strings;
    }

    /// <summary>The <c>instrument</c> preset or the <c>tuning</c> these open strings are
    /// (<see cref="DeclareFretted"/>), or neither.</summary>
    private static (string? Instrument, string? Tuning) FrettedWords(int[] strings)
    {
        foreach (var type in Enum.GetValues<Syntax.TuningType>())
            if (Tablature.Tunings.GetTuning(type).AsSpan().SequenceEqual(strings))
                return type switch
                {
                    Syntax.TuningType.Guitar => ("guitar", null),
                    Syntax.TuningType.Bass => ("bass", null),
                    Syntax.TuningType.Bass5 => ("bass5", null),
                    Syntax.TuningType.Bass6 => ("bass6", null),
                    Syntax.TuningType.Ukulele => ("ukulele", null),
                    Syntax.TuningType.BanjoOpenG => ("banjo", null),
                    Syntax.TuningType.Violin or Syntax.TuningType.Viola or Syntax.TuningType.Cello => (null, null),
                    _ => (null, Tablature.Tunings.Spell(type)),
                };
        if (strings.Length is < Tablature.Tunings.MinCustomStrings or > Tablature.Tunings.MaxCustomStrings
            || strings.Any(s => s is < 0 or > 127))
            return (null, null);
        return (null, Tablature.Tunings.Spell(Tablature.Tunings.Custom(strings)));
    }

    /// <summary>What <c>staffClefs</c> records for a TAB staff — not a clef word.</summary>
    private const string TabClef = "<tab>";

    /// <summary>How a clef change waits among the marks for the note at its moment.</summary>
    private const string ClefMark = "clef ";
    /// <summary>A key written inside a bar, waiting for the note at its moment as a clef does:
    /// "key " + fifths + " " + mode, the fifths after a "!" where it restates the key in force.</summary>
    private const string KeyMark = "key ";

    private static string ClefName(XElement clefEl, ImportReport report, int measureNo)
    {
        string sign = Local(clefEl, "sign")?.Value.Trim().ToUpperInvariant() ?? "G";
        int line = int.TryParse(Local(clefEl, "line")?.Value, out int l) ? l : -1;
        int oct = int.TryParse(Local(clefEl, "clef-octave-change")?.Value, out int o) ? o : 0;

        return (sign, line, oct) switch
        {
            ("G", 2, 0) => "treble",
            ("G", 2, -1) => "treble_8",
            ("G", 2, 1) => "treble^8",
            ("F", 4, 0) => "bass",
            ("F", 4, -1) => "bass_8",
            ("C", 3, _) => "alto",
            ("C", 4, _) => "tenor",
            ("C", 1, _) => "soprano",
            ("C", 2, _) => "mezzosoprano",
            ("C", 5, _) => "baritone",
            ("PERCUSSION", _, _) => "percussion",
            _ => Fallback(),
        };

        string Fallback()
        {
            report.Warn(measureNo, $"unsupported clef {sign}/{line} approximated as treble.");
            return "treble";
        }
    }

    private static ImportNote? ReadNote(XElement el, int divisions, ImportReport report, int measureNo)
    {
        // Grace notes are handled by the caller (attached as leading grace).
        // ⚠️ A <cue/> is NOT dropped any more. It used to be — "cue note dropped." — because
        // Lily# spelled a cue per note and had nowhere sensible to put it; now Lily# has the
        // region LilyPond has, and the serializer groups consecutive cue notes into one.
        var note = new ImportNote
        {
            ChordWithPrev = Local(el, "chord") != null,
            IsCue = Local(el, "cue") != null,
        };
        // A sounding chord member at the cue size is a struck one (`<c e g@struck>`), as Lily#'s
        // export writes it; until session 1330 it came back a plain member.
        note.IsStruck = note.ChordWithPrev && !note.IsCue
            && (string?)Local(el, "type")?.Attribute("size") == "cue";

        var (value, dots) = NoteValue(el, divisions);
        note.NoteValue = value;
        note.Dots = dots;

        if (Local(el, "unpitched") != null)
        {
            report.Warn(measureNo, "unpitched (percussion) note approximated as a rest.");
            note.IsRest = true;
            return note;
        }
        if (Local(el, "rest") is { } restEl)
        {
            note.IsRest = true;
            // A rest that is not printed holds its time and shows nothing: Lily#'s spacer
            // `s`, which is how the exporter writes one (MusicXmlNote.PrintObject).
            note.IsSpacer = (string?)el.Attribute("print-object") == "no";
            // A whole-measure rest is the bar's length whatever its <type> says — writers
            // commonly put "whole" on it in any meter — so its value comes from the duration.
            note.IsMeasureRest = (string?)restEl.Attribute("measure") == "yes";
            if (note.IsMeasureRest && ValueFromDuration(el, divisions) is { } bar)
                (note.NoteValue, note.Dots) = bar;
            // A rest carries post-events like a note: `r2@fermata`, `r4@staccato`, and a
            // tuplet may open or close on it. Until 2026-09-30 this returned before reading
            // <notations>, so all of them were dropped.
            if (Local(el, "notations") is { } restNotations)
            {
                ReadMarks(restNotations, note.Articulations);
                ReadTuplets(restNotations, el, note);
            }
            return note;
        }

        var pitch = Local(el, "pitch");
        if (pitch == null)
        {
            report.Warn(measureNo, "note without pitch dropped.");
            return null;
        }
        string step = Local(pitch, "step")?.Value.Trim().ToUpperInvariant() ?? "C";
        note.Step = "CDEFGAB".IndexOf(step[0]);
        if (note.Step < 0) note.Step = 0;
        string? alterText = Local(pitch, "alter")?.Value;
        (note.Alter, note.Quarter, bool alterSpelled) = ReadAlter(alterText);
        note.Octave = int.TryParse(Local(pitch, "octave")?.Value, out int oct) ? oct : 4;

        if (!alterSpelled)
            WarnOfAnUnspelledAlter(report, measureNo, alterText);

        // Ties: either the sounding <tie> or the notated <tied> marks a tie.
        foreach (var t in Els(el, "tie").Concat(
                     Els(Local(el, "notations"), "tied")))
        {
            switch ((string?)t.Attribute("type"))
            {
                case "start":
                    note.TieStart = true;
                    if ((string?)t.Attribute("line-type") is "dashed" or "dotted")
                        note.TieLine = (string?)t.Attribute("line-type");
                    break;
                case "stop": note.TieStop = true; break;
            }
        }

        // Slurs, articulations and ornaments live under <notations>.
        var notations = Local(el, "notations");
        if (notations != null)
        {
            // A slur numbered 1 (or unnumbered) is a slur; any other number is a SECOND curve
            // over the same notes, which a voice can only hold as a phrasing slur — slurs do
            // not nest in LilyPond — and number 2 is what the exporter writes a phrasing slur as.
            // LILYPOND-REF: lily/slur-engraver.cc:213-231 can_create_slur — "already have %s".
            foreach (var s in Els(notations, "slur"))
            {
                bool second = (string?)s.Attribute("number") is { } num && num != "1";
                switch ((string?)s.Attribute("type"))
                {
                    case "start" when second:
                        note.PhrasingSlurStart = true;
                        note.PhrasingSlurPlacement = (string?)s.Attribute("placement");
                        if ((string?)s.Attribute("line-type") is "dashed" or "dotted")
                            note.PhrasingSlurLine = (string?)s.Attribute("line-type");
                        break;
                    case "stop" when second: note.PhrasingSlurStop = true; break;
                    case "start":
                        note.SlurStart = true;
                        if ((string?)s.Attribute("line-type") is "dashed" or "dotted")
                            note.SlurLine = (string?)s.Attribute("line-type");
                        break;
                    case "stop": note.SlurStop = true; break;
                }
            }
            ReadMarks(notations, note.Articulations);
            // A trill's wavy line is a trill spanner (session 1236): `@trillSpan` on the note it
            // starts on — in place of the trill-mark's `@trill`, the spanner prints the "tr" —
            // and `@!trillSpan` on the note it stops on. A stop BEFORE a start on one note is a
            // chain (the new start ends the trill running); a line started and stopped on one
            // note with no trill-mark is a vibrato — Lily#'s own spelling of a fretted part's
            // `@vibrato` — and is read as one on a part the file says is fretted (DeclareFretted),
            // and not read on any other.
            var ornamentList = (Local(notations, "ornaments")?.Elements() ?? Enumerable.Empty<XElement>()).ToList();
            int WavyAt(string type) => ornamentList.FindIndex(o => o.Name.LocalName == "wavy-line" && (string?)o.Attribute("type") == type);
            int wavyStart = WavyAt("start"), wavyStop = WavyAt("stop");
            bool trillMarked = ornamentList.Any(o => o.Name.LocalName == "trill-mark");
            bool trillLine = wavyStart >= 0 && (trillMarked || wavyStop < 0 || wavyStop < wavyStart);
            note.WavyLineOnItself = !trillMarked && wavyStart >= 0 && wavyStop > wavyStart;
            if (trillLine || (wavyStop >= 0 && wavyStart < 0))
            {
                bool below = ornamentList.Any(o => o.Name.LocalName is "trill-mark" or "wavy-line"
                    && (string?)o.Attribute("type") != "stop" && (string?)o.Attribute("placement") == "below");
                if (trillLine)
                    note.Articulations.Add(below ? "trillSpan.down" : "trillSpan");
                if (wavyStop >= 0 && wavyStop > wavyStart)
                    note.Articulations.Add("!trillSpan");
            }
            foreach (var o in ornamentList)
            {
                if (trillLine && o.Name.LocalName == "trill-mark")
                    continue;
                if (OrnamentMark(o.Name.LocalName) is { } mark && !note.Articulations.Contains(mark))
                {
                    // The accidental-mark after an ornament is its accidental: @trill(sharp)
                    // (2026-11-12). Any other accidental is left to the plain ornament.
                    if (o.ElementsAfterSelf().FirstOrDefault() is { } next && next.Name.LocalName == "accidental-mark"
                        && next.Value.Trim() is "sharp" or "flat" or "natural")
                        mark += "(" + next.Value.Trim() + ")";
                    note.Articulations.Add(mark);
                }
                // A single-note tremolo (<tremolo type="single">N</tremolo>): N beams
                // print as a :value slash (1 beam = :8, 2 = :16, 3 = :32), on top of the note's
                // own beams: one mark on an eighth is :16, where it read :8, shorter than nothing.
                if (o.Name.LocalName == "tremolo"
                    && (string?)o.Attribute("type") is null or "single"
                    && int.TryParse(o.Value, out int beams) && beams is >= 1 and <= 3)
                    note.TremoloMarks = Math.Max(4, note.NoteValue) << beams;
                if (o.Name.LocalName == "tremolo" && (string?)o.Attribute("type") == "start"
                    && int.TryParse(o.Value, out int pairBeams) && pairBeams is >= 1 and <= 4)
                    note.TremoloPairBeams = pairBeams;
                if (o.Name.LocalName == "tremolo" && (string?)o.Attribute("type") == "stop")
                    note.TremoloPairStop = true;
            }
            // A glissando / slide prints @glissando on the note it leaves from.
            if ((Els(notations, "glissando").Concat(Els(notations, "slide")))
                    .Any(g => (string?)g.Attribute("type") == "start")
                && !note.Articulations.Contains("glissando"))
                note.Articulations.Add("glissando");
            // An arpeggiated chord prints @arpeggio (on the head note).
            // Its arrow, if the sign has one, is the direction attribute: @arpeggio(up) /
            // @arpeggio(down) (owner-approved 2026-11-13, grammar evaluation 3).
            if (Local(notations, "arpeggiate") is { } arpeggiate)
            {
                string spelled = (string?)arpeggiate.Attribute("direction") switch
                {
                    "up" => "arpeggio(up)",
                    "down" => "arpeggio(down)",
                    _ => "arpeggio",
                };
                if (!note.Articulations.Any(a => a.StartsWith("arpeggio", StringComparison.Ordinal)))
                    note.Articulations.Add(spelled);
            }
            // <technical>: the string number (\N) and a numeric fingering (@finger(N)).
            // Until 2026-09-08 nothing under <technical> was read, so a \N did not round trip.
            if (Local(notations, "technical") is { } technical)
            {
                if (int.TryParse(Local(technical, "string")?.Value, out int str) && str > 0)
                    note.StringNumber = str;
                if (int.TryParse(Local(technical, "fret")?.Value, out int fret) && fret >= 0)
                    note.Fret = fret;
                if (Local(technical, "fingering") is { } fingering)
                {
                    if (int.TryParse(fingering.Value, out int finger) && finger >= 0)
                        note.Fingering = finger;
                    else
                        report.Warn(measureNo, $"fingering '{fingering.Value.Trim()}' is not a number and is dropped.");
                }
                // The right hand's finger, @pluck(p|i|m|a) (session 1236).
                if (Local(technical, "pluck")?.Value.Trim() is "p" or "i" or "m" or "a")
                    note.Articulations.Add("pluck(" + Local(technical, "pluck")!.Value.Trim() + ")");
            }
            ReadTuplets(notations, el, note);
        }

        foreach (var lyric in Els(el, "lyric"))
            if (ReadLyric(lyric) is { } imported)
                note.Lyrics.Add(imported);

        return note;
    }

    /// <summary>The fermata and the &lt;articulations&gt; marks, for a note, a rest or a grace
    /// note: into <paramref name="marks"/>.</summary>
    private static void ReadMarks(XElement notations, List<string> marks)
    {
        // Fermata is a direct <notations> child, not one of <articulations>.
        if (Local(notations, "fermata") != null && !marks.Contains("fermata"))
            marks.Add("fermata");
        foreach (var a in Local(notations, "articulations")?.Elements() ?? Enumerable.Empty<XElement>())
            if (ArticulationMark(a.Name.LocalName) is { } mark && !marks.Contains(mark))
                marks.Add(mark);
    }

    /// <summary>
    /// Settles a two-note tremolo on its closing note: MusicXML writes each note with half the
    /// sounding span and the WHOLE span's <c>&lt;type&gt;</c>, Lily# the alternation
    /// (<c>repeat tremolo N { a16 b16 }</c>), N pairs at the value the beams name.
    /// </summary>
    /// <remarks>
    /// Read as they stood the two notes were each the whole span long, and the bar overflowed
    /// (kinkel10-4: <c>c''2. fis'2.</c> in 6/8, 18 errors). A span the value does not divide into
    /// whole pairs keeps the notes as written, as does a start with no stop: the bar then reports
    /// itself rather than the import guessing a length.
    /// </remarks>
    private static void SettleTremoloPair(ImportNote note, int ticks, int voice, int divisions,
        Dictionary<int, (ImportNote First, int Ticks)> open)
    {
        if (note.TremoloPairBeams > 0)
        {
            open[voice] = (note, ticks);
            return;
        }
        if (!note.TremoloPairStop || !open.Remove(voice, out var first))
            return;
        int value = 4 << first.First.TremoloPairBeams;
        // Pairs = span / (2 / value of a whole), a whole being 4 × divisions ticks.
        int numerator = (first.Ticks + ticks) * value, denominator = 2 * 4 * Math.Max(1, divisions);
        if (numerator <= 0 || numerator % denominator != 0)
            return;
        first.First.TremoloPairRepeat = numerator / denominator;
        note.TremoloPairEnd = true;
        foreach (var pairNote in new[] { first.First, note })
        {
            pairNote.NoteValue = value;
            pairNote.Dots = 0;
        }
    }

    /// <summary>Tuplet bracket ends on a note or a rest; the ratio comes from
    /// &lt;time-modification&gt;.</summary>
    private static void ReadTuplets(XElement notations, XElement el, ImportNote note)
    {
        foreach (var tup in Els(notations, "tuplet"))
            switch ((string?)tup.Attribute("type"))
            {
                case "start":
                    note.TupletStart = ReadTimeModification(el);
                    note.TupletBare = (string?)tup.Attribute("bracket") == "no" && (string?)tup.Attribute("show-number") == "none";
                    break;
                // A bracket with no <time-modification> changes no durations, so it has no group to
                // open (its start reads null above) and none to close: closing one wrote a stray
                // `}` that unmade the whole file (kinkel19-1: every 16th group, 52 errors).
                case "stop": note.TupletStop = ReadTimeModification(el) != null; break;
            }
    }

    /// <summary>
    /// A <c>&lt;alter&gt;</c> as Lily# spells it: whole semitones, and a quarter tone on top for
    /// the four half-integer values the language has names for — 0.5 <c>ih</c>, −0.5
    /// <c>eh</c>, 1.5 <c>isih</c>, −1.5 <c>eseh</c> (what <c>MusicXmlExporter</c> writes for
    /// them). Any other value is brought to the nearest whole one and <c>Spelled</c> is false.
    /// </summary>
    /// <remarks>Until 2026-11-14 every alter was rounded with no word: 0.5 came back as
    /// <c>c</c> and 1.5 as <c>cisis</c> (leftover of session 1227).</remarks>
    internal static (int Alter, int Quarter, bool Spelled) ReadAlter(string? text)
    {
        double alter = ParseDouble(text);
        if (alter is 0.5 or 1.5)
            return ((int)(alter - 0.5), 1, true);
        if (alter is -0.5 or -1.5)
            return ((int)(alter + 0.5), -1, true);
        int whole = (int)Math.Round(alter, MidpointRounding.AwayFromZero);
        return (Math.Clamp(whole, -2, 2), 0, whole == alter && Math.Abs(whole) <= 2);
    }

    /// <summary>The word for an <c>&lt;alter&gt;</c> <see cref="ReadAlter"/> could only round —
    /// a note's and a grace note's alike (the grace's was rounded with no word until
    /// session 1233).</summary>
    private static void WarnOfAnUnspelledAlter(ImportReport report, int measureNo, string? alterText)
        => report.Warn(measureNo, $"an alteration of {alterText?.Trim()} semitones has no Lily# spelling (whole semitones "
            + "to two, and the quarter tones 0.5 and 1.5 either way); the nearest is written.");

    /// <summary>A grace &lt;note&gt; → an <see cref="ImportGraceNote"/> (pitch + written
    /// value + slash), or null for a rest/pitchless grace.</summary>
    private static ImportGraceNote? ReadGraceNote(XElement el, ImportReport report, int measureNo)
    {
        var pitch = Local(el, "pitch");
        if (pitch == null)
            return null;
        string step = Local(pitch, "step")?.Value.Trim().ToUpperInvariant() ?? "C";
        int stepIdx = "CDEFGAB".IndexOf(step.Length > 0 ? step[0] : 'C');
        var (value, dots) = NoteValue(el, 1); // grace has no duration → use <type>
        string? graceAlterText = Local(pitch, "alter")?.Value;
        var graceAlter = ReadAlter(graceAlterText);
        if (!graceAlter.Spelled)
            WarnOfAnUnspelledAlter(report, measureNo, graceAlterText);
        var grace = new ImportGraceNote
        {
            Step = stepIdx < 0 ? 0 : stepIdx,
            Alter = graceAlter.Alter,
            Quarter = graceAlter.Quarter,
            Octave = int.TryParse(Local(pitch, "octave")?.Value, out int oct) ? oct : 4,
            NoteValue = value,
            Dots = dots,
            Slash = (string?)Local(el, "grace")?.Attribute("slash") == "yes",
            ChordWithPrev = Local(el, "chord") != null,
            // The slur a grace group carries into its main note (`grace { d16( } e4)`); the
            // stop is the main note's own <slur type="stop">. Not read until 2026-09-30.
            SlurStart = Els(Local(el, "notations"), "slur").Any(s =>
                (string?)s.Attribute("type") == "start"
                && (string?)s.Attribute("number") is null or "1"),
        };
        // Its own marks, as a main note's are (session 1437: none were read). A line (a trill's
        // wavy line, a glissando) is not a grace note's to start. A level's side is said where
        // its line's would differ (SayDynamicSides), as a main note's is.
        if (Local(el, "notations") is { } notations)
        {
            ReadMarks(notations, grace.Marks);
            foreach (var o in Local(notations, "ornaments")?.Elements() ?? Enumerable.Empty<XElement>())
                if (OrnamentMark(o.Name.LocalName) is { } mark && !grace.Marks.Contains(mark))
                    grace.Marks.Add(mark);
            foreach (var (level, above) in NotationLevels(el))
            {
                grace.Marks.Add(level);
                if (above is { } side && level != "niente")
                    (grace.PlacedLevels ??= new())[level] = side;
            }
            // Its string, fret and fingering, as a main note's (session 1444: none were read).
            if (Local(notations, "technical") is { } technical)
            {
                if (int.TryParse(Local(technical, "string")?.Value, out int str) && str > 0)
                    grace.StringNumber = str;
                if (int.TryParse(Local(technical, "fret")?.Value, out int fret) && fret >= 0)
                    grace.Fret = fret;
                if (Local(technical, "fingering") is { } fingering)
                {
                    if (int.TryParse(fingering.Value, out int finger) && finger >= 0)
                        grace.Fingering = finger;
                    else
                        report.Warn(measureNo, $"fingering '{fingering.Value.Trim()}' is not a number and is dropped.");
                }
            }
        }
        return grace;
    }

    /// <summary>The levels a note writes on itself, in its <c>&lt;notations&gt;</c> (MusicXML's
    /// other place for one, beside a direction), each with the side its <c>&lt;dynamics&gt;</c>
    /// says; <c>&lt;n/&gt;</c> is niente. Read since session 1437: dropped whole until then.</summary>
    private static IEnumerable<(string Level, bool? Above)> NotationLevels(XElement note)
    {
        foreach (var dyn in Els(Local(note, "notations"), "dynamics"))
        {
            bool? above = (string?)dyn.Attribute("placement") switch { "above" => true, "below" => false, _ => null };
            foreach (var level in dyn.Elements())
                if (level.Name.LocalName != "other-dynamics")
                    yield return (level.Name.LocalName == "n" ? "niente" : level.Name.LocalName, above);
        }
    }

    /// <summary>Whether <paramref name="dir"/> is an EDITORIAL dynamic as the exporter writes
    /// one (<c>@p(editorial)</c>, 2026-11-13): one <c>&lt;dynamics&gt;</c> and words that say
    /// exactly "(" and ")" about it. The two words are then no text of their own.</summary>
    private static bool IsEditorialDynamics(XElement dir)
        => Els(dir, "direction-type").SelectMany(t => Els(t, "dynamics")).Count() == 1
           && string.Concat(Els(dir, "direction-type").SelectMany(t => Els(t, "words")).Select(w => w.Value.Trim())) == "()";

    /// <summary>Dynamic mark names from a &lt;direction&gt;: each &lt;dynamics&gt; level
    /// (f, ff, p, mf, …) and an OPENING hairpin wedge (crescendo → cresc, diminuendo →
    /// decresc). A wedge stop is read apart (<see cref="EndWedges"/>), but for a diminuendo's al
    /// niente stop, which is a mark. Each comes with the side its own element says, if it says
    /// one: a <c>&lt;dynamics&gt;</c> may carry <c>placement</c> itself (MusicXML 3.0 on), and
    /// that says more of it than its direction does (session 1437; read only the direction's
    /// until then, so <c>&lt;dynamics placement="above"&gt;</c> came back as the staff's own side).
    /// A wedge has no placement of its own.</summary>
    private static IEnumerable<(string Mark, bool? Above)> ReadDirectionDynamics(XElement dir)
    {
        // Every <direction-type>: one direction may hold "cresc." and its wedge side by side, and
        // until 2026-11-04 only the first was read, so the wedge after a word was lost.
        // A level between the words "(" and ")" is an editor's: @p(editorial) (2026-11-13).
        bool editorial = IsEditorialDynamics(dir);
        foreach (var dt in Els(dir, "direction-type"))
        {
            foreach (var dyn in Els(dt, "dynamics"))
            {
                bool? above = (string?)dyn.Attribute("placement") switch { "above" => true, "below" => false, _ => null };
                foreach (var level in dyn.Elements())
                    if (level.Name.LocalName != "other-dynamics")
                        // <n/> is MusicXML's niente.
                        yield return (level.Name.LocalName == "n" ? "niente"
                            : level.Name.LocalName + (editorial ? "(editorial)" : ""), above);
            }
            foreach (var wedge in Els(dt, "wedge"))
            {
                // niente="yes" is the circle at the tip: a crescendo from nothing, or the stop of
                // a diminuendo to nothing — Lily#'s @niente at that end.
                bool niente = (string?)wedge.Attribute("niente") == "yes";
                switch ((string?)wedge.Attribute("type"))
                {
                    case "crescendo":
                        if (niente) yield return ("niente", null);
                        yield return ("cresc", null);
                        break;
                    case "diminuendo": yield return ("decresc", null); break;
                    case "stop":
                        if (niente) yield return ("niente", null);
                        break;
                }
            }
        }
    }

    /// <summary>A span end that includes the note it is written on — an octave line's
    /// (<c>!ottava</c>, <c>!quindicesima</c>): it goes on the last note the line covers, not on
    /// the next one as a pedal's release does.</summary>
    private static bool EndsWithItsNote(string mark)
        => mark.StartsWith('!')
           && Svg.Model.MusicMarkItem.ParseSpanEndName(mark[1..])
               is Svg.Model.MusicMarkType.OttavaStop or Svg.Model.MusicMarkType.TextSpanStop;

    /// <summary>The Lily# name of a text spanner that prints <paramref name="words"/>: the
    /// three sugar words, else <c>textSpan("…")</c>, or the bare <c>textSpan</c> for no word.</summary>
    private static string TextSpanMark(string words) => words switch
    {
        "" => "textSpan",
        "rit." => "rit",
        "accel." => "accel",
        "rall." => "rall",
        _ => "textSpan(\"" + LysWriter.EscapeString(words) + "\")",
    };

    /// <summary>Whether <paramref name="mark"/> opens a text spanner (<see cref="TextSpanMark"/>).</summary>
    private static bool OpensATextSpan(string mark)
        => mark is "rit" or "accel" or "rall" or "textSpan" || mark.StartsWith("textSpan(", StringComparison.Ordinal);

    /// <summary>The words a direction's <c>&lt;dashes type="start"&gt;</c> runs from, joined as
    /// <see cref="ReadDirectionTexts"/> joins them — or null when it starts no dashed line.</summary>
    private static string? DashedWords(XElement dir)
        => Els(dir, "direction-type").SelectMany(t => Els(t, "dashes")).Any(d => (string?)d.Attribute("type") == "start")
            ? string.Join(" ", string.Concat(Els(dir, "direction-type").SelectMany(t => Els(t, "words")).Select(w => w.Value))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            : null;
    /// <summary>The words of a direction, joined as <see cref="ReadDirectionTexts"/> joins them.</summary>
    private static string DirectionWords(XElement dir)
        => string.Join(" ", string.Concat(Els(dir, "direction-type").SelectMany(t => Els(t, "words")).Select(w => w.Value))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The guitar line a direction starts — <c>palmMute</c>, <c>letRing</c>, <c>barre(7)</c> —
    /// or null: a <c>&lt;bracket type="start"&gt;</c> after the words that name one ("P.M.",
    /// "let ring", "CVII" / "½CVII"). MusicXML has no element for any of the three; this is the
    /// shape <c>MusicXmlDirection.GuitarLineType</c> writes. Until session 1261 the bracket was
    /// not read: the words came back as <c>@text("P.M.").up</c> and the line was lost.
    /// </summary>
    private static string? GuitarLineMark(XElement dir)
    {
        if (!Els(dir, "direction-type").SelectMany(t => Els(t, "bracket")).Any(b => (string?)b.Attribute("type") == "start"))
            return null;
        string words = DirectionWords(dir);
        return words == Svg.Model.MusicMarkItem.TextSpanSugarText("palmMute") ? "palmMute"
            : words == Svg.Model.MusicMarkItem.TextSpanSugarText("letRing") ? "letRing"
            : BarreMark(words);
    }

    /// <summary>A barre's label ("CVII", "½CV") as <c>barre(7)</c> / <c>barre(5 half)</c>, or null
    /// for any other words: the label <c>MusicMarkItem.BarreText</c> prints, read back.</summary>
    private static string? BarreMark(string words)
    {
        bool half = words.StartsWith('½');
        for (int fret = 1; fret <= Svg.Model.MusicMarkItem.BarreMaxFret; fret++)
            if (Svg.Model.MusicMarkItem.BarreText(fret, half) == words)
                return "barre(" + fret + (half ? " half" : "") + ")";
        return null;
    }

    /// <summary>
    /// The lines a &lt;direction&gt; opens and closes: an &lt;octave-shift&gt; as
    /// <c>ottava</c> / <c>ottava(bassa)</c> / <c>quindicesima</c>(…) and its stop as
    /// the end of the line by the name it opened with (<c>!quindicesima</c>; LYS4032); a &lt;pedal&gt; as <c>sustain</c> / <c>sostenuto</c> and its stop as
    /// the end of the pedal that is down (MusicXML has one stop for both). Until 2026-09-30
    /// neither was read: every <c>@ottava</c> and <c>@sustain</c> was lost on import.
    /// </summary>
    /// <remarks>
    /// MusicXML's octave-shift names the way the notes are MOVED on the page: "down" is an
    /// 8va (the notes sound an octave above where they stand), "up" an 8vb — the spelling
    /// <c>MusicXmlExporter.ProcessDirectionName</c> writes. A pedal <c>change</c> is Lily#'s
    /// start again while the pedal is down (<c>g,4@sustain</c>). <paramref name="pedals"/>
    /// holds the part's pedals that are down, so a stop closes the latest one.
    /// </remarks>

    private static IEnumerable<string> ReadDirectionSpans(XElement dir, List<string> pedals, List<string> ottava,
        Dictionary<string, string> dashed, ImportReport report, int measureNo)
    {
        // A dashed line from words is a text spanner (session 1236): `@rit … @!rit`,
        // `@textSpan("…") … @!textSpan`, closed by the name it opened with (LYS4032).
        // <paramref name="dashed"/> holds the part's lines open, by their number.
        if (DashedWords(dir) is { } dashedWords)
        {
            string number = (string?)Els(dir, "direction-type").SelectMany(t => Els(t, "dashes"))
                .First(d => (string?)d.Attribute("type") == "start").Attribute("number") ?? "1";
            string name = TextSpanMark(dashedWords);
            dashed[number] = name;
            yield return name;
        }
        // A guitar line (session 1261): the words and the bracket that runs from them, as
        // `lysc xml` and notation programs write a palm mute, a let ring and a barre. Kept apart
        // from the dashed lines by the "b" before its number.
        if (GuitarLineMark(dir) is { } guitarLine)
        {
            dashed["b" + ((string?)Els(dir, "direction-type").SelectMany(t => Els(t, "bracket"))
                .First(b => (string?)b.Attribute("type") == "start").Attribute("number") ?? "1")] = guitarLine;
            yield return guitarLine;
        }
        foreach (var dt in Els(dir, "direction-type"))
        {
            foreach (var dashes in Els(dt, "dashes"))
                if ((string?)dashes.Attribute("type") == "stop"
                    && dashed.Remove((string?)dashes.Attribute("number") ?? "1", out string? opened))
                    yield return "!" + opened.Split('(')[0];
            foreach (var bracket in Els(dt, "bracket"))
                if ((string?)bracket.Attribute("type") == "stop"
                    && dashed.Remove("b" + ((string?)bracket.Attribute("number") ?? "1"), out string? openedLine))
                    yield return "!" + openedLine.Split('(')[0];
            foreach (var shift in Els(dt, "octave-shift"))
            {
                string type = (string?)shift.Attribute("type") ?? "";
                if (type == "stop")
                {
                    // Closed by the name it opened with (owner's decision 2026-10-28, LYS4032).
                    yield return "!" + (ottava.Count > 0 ? ottava[^1] : "8va");
                    ottava.Clear();
                    continue;
                }
                if (type is not ("up" or "down"))
                    continue;
                // MusicXML's "up" moves the notes UP on the page: the music sounds lower, 8vb.
                string? name = ((string?)shift.Attribute("size"), type) switch
                {
                    (null or "8", "down") => "8va",
                    (null or "8", _) => "8vb",
                    ("15", "down") => "15ma",
                    ("15", _) => "15mb",
                    _ => null,
                };
                if (name == null)
                {
                    report.Warn(measureNo, $"An octave line of size {(string?)shift.Attribute("size")} has no Lily# spelling (8 or 15); it is dropped.");
                    continue;
                }
                ottava.Clear();
                ottava.Add(name);
                yield return name;
            }
            foreach (var pedal in Els(dt, "pedal"))
            {
                switch ((string?)pedal.Attribute("type"))
                {
                    case "start" or "change":
                        if (!pedals.Contains("sustain"))
                            pedals.Add("sustain");
                        yield return "sustain";
                        break;
                    case "sostenuto":
                        if (!pedals.Contains("sostenuto"))
                            pedals.Add("sostenuto");
                        yield return "sostenuto";
                        break;
                    // "discontinue" ends the line with no lift drawn; Lily# has one end for both.
                    // Until 2026-11-04 it was not read, and the pedal was never released.
                    case "stop" or "discontinue":
                        string down = pedals.Count > 0 ? pedals[^1] : "sustain";
                        pedals.Remove(down);
                        yield return "!" + down;
                        break;
                }
            }
        }
    }

    /// <summary>
    /// The text marks of a &lt;direction&gt;: its &lt;words&gt; as <c>text("…")</c> (<c>.up</c>
    /// when the direction is placed above — <c>@text</c> stands below by default), the una
    /// corda pair as their own names, and a &lt;rehearsal&gt; as <c>mark("…")</c>.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 neither was read: <c>R1@text("tacet")</c>, <c>c4@mark("A")</c> and
    /// <c>@unaCorda</c> did not come back, and neither did any other program's "dolce" or
    /// "rit.". Several &lt;words&gt; in one &lt;direction-type&gt; are one text in several
    /// fonts, so they join. A word the source pairs with a jump (<c>&lt;sound dacapo&gt;</c>
    /// and its kin) is still imported as text — the jump itself is a <c>form</c> matter
    /// (<c>dc</c>, <c>ds</c>, <c>fine</c>, <c>coda</c>), and the report says so.
    /// </remarks>
    /// <param name="wordsAreTheTempos">The words are a tempo's, read with it
    /// (<see cref="TempoWords"/>), and are no text mark.</param>
    private static IEnumerable<string> ReadDirectionTexts(XElement dir, ImportReport report, int measureNo,
        bool wordsAreTheTempos = false)
    {
        bool above = (string?)dir.Attribute("placement") == "above";
        var sound = Local(dir, "sound");
        bool jump = sound != null && new[] { "dacapo", "dalsegno", "fine", "tocoda" }
            .Any(a => sound.Attribute(a) != null);
        foreach (var dt in Els(dir, "direction-type"))
        {
            string text = string.Join(" ", string.Concat(Els(dt, "words").Select(w => w.Value))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            // (The words a dashed line runs from are its text spanner's — ReadDirectionSpans.)
            if (text.Length > 0 && !wordsAreTheTempos && !(text is "(" or ")" && IsEditorialDynamics(dir))
                && DashedWords(dir) == null && GuitarLineMark(dir) == null)
            {
                if (text == "una corda")
                    yield return "unaCorda";
                else if (text == "tre corde")
                    yield return "treCorde";
                // A barre's label with no line after it is the barre on its one note.
                else if (BarreMark(text) is { } barre)
                    yield return barre;
                else
                {
                    if (jump)
                        report.Warn(measureNo, $"'{text}' is a jump in the source; it is imported as text only — write the jump in the form (dc, ds, fine, coda).");
                    yield return "text(\"" + LysWriter.EscapeString(text) + "\")" + (above ? ".up" : "");
                }
            }
            foreach (var r in Els(dt, "rehearsal"))
                if (r.Value.Trim() is { Length: > 0 } label)
                    yield return "mark(\"" + LysWriter.EscapeString(label) + "\")";
        }
    }

    /// <summary>Greedily splits a tick duration into undotted rest note-values
    /// (largest first), e.g. a dotted-half gap → a half rest + a quarter rest. Used to
    /// fill a &lt;forward&gt; gap.</summary>
    private static IEnumerable<(int value, int dots)> DecomposeDuration(int duration, int divisions)
    {
        int wholeTicks = 4 * Math.Max(1, divisions);
        int remaining = duration;
        foreach (int value in new[] { 1, 2, 4, 8, 16, 32, 64, 128 })
        {
            // A value that is no whole number of ticks is not this gap's: at divisions 3 an eighth
            // is 1.5 ticks, and read as 1 a triplet's gap came out twice as long as it is.
            if (wholeTicks % value != 0)
                continue;
            int ticks = wholeTicks / value;
            while (remaining >= ticks)
            {
                yield return (value, 0);
                remaining -= ticks;
            }
        }
    }

    /// <summary>The tuplet ratio (actual, normal) from a note's
    /// &lt;time-modification&gt;, or null when absent/malformed.</summary>
    private static (int Actual, int Normal)? ReadTimeModification(XElement el)
    {
        var tm = Local(el, "time-modification");
        if (tm != null
            && int.TryParse(Local(tm, "actual-notes")?.Value, out int a) && a > 0
            && int.TryParse(Local(tm, "normal-notes")?.Value, out int n) && n > 0)
            return (a, n);
        return null;
    }

    /// <summary>A MusicXML &lt;articulations&gt; child to a Lily# mark, or null when
    /// unsupported (Tier 1 covers the common set).</summary>
    private static string? ArticulationMark(string name) => name switch
    {
        "staccato" => "staccato",
        "accent" => "accent",
        "tenuto" => "tenuto",
        "strong-accent" => "marcato",
        "staccatissimo" => "staccatissimo",
        "detached-legato" => "portato",
        "scoop" => "scoop",
        "plop" => "plop",
        "falloff" => "fall",
        "doit" => "doit",
        "breath-mark" => "breath",
        "caesura" => "caesura",
        _ => null,
    };

    /// <summary>A MusicXML &lt;ornaments&gt; child to a Lily# mark, or null when
    /// unsupported.</summary>
    private static string? OrnamentMark(string name) => name switch
    {
        "trill-mark" => "trill",
        "mordent" => "mordent",
        "inverted-mordent" => "prall",
        "turn" => "turn",
        "inverted-turn" => "reverseTurn",
        _ => null,
    };

    /// <summary>The written note value (1/2/4/8/...) and dot count. Prefers the
    /// explicit <c>&lt;type&gt;</c>; falls back to decoding <c>duration/divisions</c>
    /// when the file omits a type.</summary>
    private static (int Value, int Dots) NoteValue(XElement el, int divisions)
    {
        int dots = Els(el, "dot").Count();
        string? type = Local(el, "type")?.Value.Trim().ToLowerInvariant();
        int fromType = type switch
        {
            "breve" or "double-whole" => 1, // no plain Lily# breve token in Tier 1
            "whole" => 1,
            "half" => 2,
            "quarter" => 4,
            "eighth" => 8,
            "16th" => 16,
            "32nd" => 32,
            "64th" => 64,
            "128th" => 128,
            _ => 0,
        };
        if (fromType > 0)
            return (fromType, dots);

        // No usable <type>: recover a value+dots from the sounding duration.
        return ValueFromDuration(el, divisions) ?? (4, dots);
    }

    /// <summary>The value+dots whose length is the element's &lt;duration&gt;, or null when
    /// none is (a 5/4 bar, a tuplet member).</summary>
    private static (int Value, int Dots)? ValueFromDuration(XElement el, int divisions)
    {
        if (int.TryParse(Local(el, "duration")?.Value, out int ticks) && ticks > 0 && divisions > 0)
        {
            var frac = new Fraction(ticks, divisions * 4); // fraction of a whole note
            foreach (int baseVal in new[] { 1, 2, 4, 8, 16, 32, 64 })
                for (int k = 0; k <= 2; k++)
                    if (Fraction.FromNoteValue(baseVal).Dotted(k) == frac)
                        return (baseVal, k);
        }
        return null;
    }

    private static ImportLyric? ReadLyric(XElement el)
    {
        // One syllable from all its texts, an elision standing as Lily#'s `~`: an <elision>, or the
        // private-use glyph MuseScore writes as a <text> of its own in a music font. Until 2026-11-04
        // both vanished, and "E‿o" came back "Eo".
        if (!Els(el, "text").Any())
            return null;
        var joined = new System.Text.StringBuilder();
        foreach (var part in el.Elements())
        {
            if (part.Name.LocalName == "elision")
                joined.Append('~');
            else if (part.Name.LocalName == "text")
                joined.Append(PrivateUseGlyphsRegex().Replace(part.Value, "~"));
        }
        string text = joined.ToString();
        if (string.IsNullOrWhiteSpace(text))
            return null;
        int verse = int.TryParse((string?)el.Attribute("number"), out int n) ? n : 1;
        string syllabic = Local(el, "syllabic")?.Value.Trim().ToLowerInvariant() ?? "single";
        bool extend = Local(el, "extend") != null;
        return new ImportLyric(verse, text, syllabic, extend);
    }

    [GeneratedRegex("[\uE000-\uF8FF]+")]
    private static partial Regex PrivateUseGlyphsRegex();

    private static ImportHarmony? ReadHarmony(XElement el)
    {
        var rootEl = Local(el, "root");
        if (rootEl == null)
            return null; // function-based harmony not supported
        string step = Local(rootEl, "root-step")?.Value.Trim().ToUpperInvariant() ?? "C";
        int stepIdx = "CDEFGAB".IndexOf(step.Length > 0 ? step[0] : 'C');
        if (stepIdx < 0)
            return null;

        var h = new ImportHarmony
        {
            RootStep = stepIdx,
            RootAlter = (int)Math.Round(ParseDouble(Local(rootEl, "root-alter")?.Value)),
        };

        var kindEl = Local(el, "kind");
        h.Kind = kindEl?.Value.Trim().ToLowerInvariant() ?? "major";
        h.KindText = (string?)kindEl?.Attribute("text");

        var bassEl = Local(el, "bass");
        if (bassEl != null)
        {
            string bstep = Local(bassEl, "bass-step")?.Value.Trim().ToUpperInvariant() ?? "C";
            int bidx = "CDEFGAB".IndexOf(bstep.Length > 0 ? bstep[0] : 'C');
            if (bidx >= 0)
            {
                h.BassStep = bidx;
                h.BassAlter = (int)Math.Round(ParseDouble(Local(bassEl, "bass-alter")?.Value));
            }
        }
        foreach (var degreeEl in Els(el, "degree"))
        {
            if (!int.TryParse(Local(degreeEl, "degree-value")?.Value.Trim(), out int value))
                continue;
            int alter = (int)Math.Round(ParseDouble(Local(degreeEl, "degree-alter")?.Value));
            string type = Local(degreeEl, "degree-type")?.Value.Trim().ToLowerInvariant() ?? "add";
            h.Degrees.Add(new ImportDegree(value, alter, type));
        }
        return h;
    }

    private static ImportFiguredBass? ReadFiguredBass(XElement el)
    {
        var fb = new ImportFiguredBass();
        foreach (var figEl in Els(el, "figure"))
        {
            if (Local(figEl, "extend") != null && Local(figEl, "figure-number") == null)
            {
                fb.Figures.Add(new ImportFigure(0, 0, Held: true));
                continue;
            }
            int number = int.TryParse(Local(figEl, "figure-number")?.Value, out int n) ? n : 0;
            // An accidental rides either the <suffix> (numbered figures) or the
            // <prefix> (a bare accidental); both encode the same alteration.
            int alter = AccidentalValue(Local(figEl, "suffix")?.Value)
                        ?? AccidentalValue(Local(figEl, "prefix")?.Value)
                        ?? 0;
            if (number == 0 && alter == 0)
                continue;
            fb.Figures.Add(new ImportFigure(number, alter, Held: false));
        }
        if (int.TryParse(Local(el, "duration")?.Value, out int duration) && duration > 0)
            fb.Duration = duration;
        return fb.Figures.Count > 0 ? fb : null;
    }

    private static int? AccidentalValue(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "sharp" => 1,
        "flat" => -1,
        "natural" => 2,
        "double-sharp" or "sharp-sharp" => 1,   // Tier 1 approximates doubles as single
        "flat-flat" => -1,
        _ => null,
    };

    private static void ReadBarline(XElement el, ImportMeasure measure)
    {
        string location = (string?)el.Attribute("location") ?? "right";
        var repeat = Local(el, "repeat");
        string? barStyle = Local(el, "bar-style")?.Value.Trim();
        var ending = Local(el, "ending");
        string? endingType = (string?)ending?.Attribute("type");

        if (location == "left")
        {
            if ((string?)repeat?.Attribute("direction") == "forward")
                measure.RepeatForward = true;
            // A volta bracket opens here (first ending = "1", second = "2", ...).
            if (endingType == "start"
                && int.TryParse((string?)ending?.Attribute("number"), out int num))
                measure.EndingStart = num;
            return;
        }

        // A volta bracket closes at this measure's right barline.
        if (endingType is "stop" or "discontinue")
            measure.EndingStop = true;

        // A fermata over the bar line — Lily#'s export writes the one a piece ends on there
        // (`c''1 <>@fermata`); until session 1329 it was not read and the round trip lost it.
        if (Local(el, "fermata") is { } fermata)
            measure.BarFermata = (string?)fermata.Attribute("type") == "inverted" ? "fermata.down" : "fermata";

        if ((string?)repeat?.Attribute("direction") == "backward")
            measure.BarlineRight = BarlineKind.RepeatEnd;
        else
            measure.BarlineRight = barStyle switch
            {
                "light-light" => BarlineKind.Double,
                "light-heavy" => BarlineKind.Final,
                _ => measure.BarlineRight,
            };
    }

    /// <summary>
    /// Reads the arpeggios of one bar that run through two staves as <c>@arpeggio(cross)</c>:
    /// notes beginning at one moment on two staves of the part whose <c>&lt;arpeggiate&gt;</c>
    /// share a <c>number</c> of 2 or more. The chord of the upper staff takes the mark and the
    /// one below nothing, as Lily# writes it. Until 2026-11-12 it came back as a plain
    /// <c>@arpeggio</c> on each staff — two lines for one.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: the 2. MusicXML's <c>number</c> tells chords "arpeggiated together" (the
    /// same) from ones arpeggiated separately, and its default is 1 — which Lily#'s own export
    /// (MusicXmlExporter.WriteCrossArpeggio) and most files write on every arpeggio, the
    /// separate ones of two staves included. So a shared 1 says nothing, and only a shared
    /// number somebody chose is read as one line. The bracket (<c>&lt;non-arpeggiate&gt;</c>)
    /// is <see cref="ReadArpeggioBrackets"/>'s.
    /// </remarks>
    private static void ConnectArpeggios(List<(ImportNote Note, ImportNote Head, int Staff, int Onset, int Number)> arpeggiated)
    {
        foreach (var line in arpeggiated.GroupBy(a => (a.Onset, a.Number)))
        {
            int upper = line.Min(a => a.Staff);
            if (line.All(a => a.Staff == upper))
                continue;
            // The line's arrow is whichever its notes say (@arpeggio(cross up) / (cross down)).
            string arrow = "";
            foreach (var a in line)
            {
                if (a.Note.Articulations.Remove("arpeggio(up)"))
                    arrow = " up";
                else if (a.Note.Articulations.Remove("arpeggio(down)"))
                    arrow = " down";
                a.Note.Articulations.Remove("arpeggio");
            }
            foreach (var head in line.Where(a => a.Staff == upper).Select(a => a.Head).Distinct())
                head.Articulations.Add("arpeggio(cross" + arrow + ")");
        }
    }

    /// <summary>
    /// Reads the arpeggio brackets of one bar (<c>&lt;non-arpeggiate&gt;</c>, which marks a
    /// bracket's top and bottom notes) as <c>@arpeggio(bracket)</c> on each chord that holds
    /// one — and as <c>@arpeggio(cross bracket)</c> on the upper staff's chord, the one below
    /// taking nothing, where one bracket runs through two staves. Until 2026-11-12 the element
    /// was not read, and a bracket exported (MusicXmlExporter.WriteCrossArpeggio and the
    /// chord's own) did not come back.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: what one bracket on two staves is. The ends that begin at one moment
    /// with one <c>number</c> on two staves are one bracket when the number is 2 or more
    /// (<see cref="ConnectArpeggios"/> has why a shared 1 says nothing) — or when no staff
    /// holds both a top and a bottom of its own, which a bracket on each staff would: the
    /// shape another program writes with the default number.
    /// </remarks>
    private static void ReadArpeggioBrackets(List<(ImportNote Head, int Staff, int Onset, int Number, bool Top)> bracketed)
    {
        foreach (var line in bracketed.GroupBy(b => (b.Onset, b.Number)))
        {
            int upper = line.Min(b => b.Staff);
            bool cross = line.Any(b => b.Staff != upper)
                && (line.Key.Number >= 2
                    || !line.GroupBy(b => b.Staff).Any(s => s.Any(b => b.Top) && s.Any(b => !b.Top)));
            foreach (var head in line.Where(b => !cross || b.Staff == upper).Select(b => b.Head).Distinct())
                if (!head.Articulations.Any(a => a.StartsWith("arpeggio", StringComparison.Ordinal)))
                    head.Articulations.Add(cross ? "arpeggio(cross bracket)" : "arpeggio(bracket)");
        }
    }

    /// <summary>
    /// The words of a tempo direction, or null when it prints none. Words and no count —
    /// <c>&lt;words&gt;</c> beside a <c>&lt;sound tempo&gt;</c>, with no <c>&lt;metronome&gt;</c> — is what
    /// <c>tempo "Tempo I" 4 = 92 bare</c> is exported as (MusicXmlExporter), and what another
    /// program writes for a tempo word alone; until 2026-11-12 it came back as <c>tempo 92</c>
    /// and a <c>@text</c>, the count printed and the words no tempo mark. Italic words are an
    /// expression that happens to move the tempo ("rit." with a sound), and stay text.
    /// <para>Words beside a <c>&lt;metronome&gt;</c> in the one direction are the marking of a
    /// tempo that prints its count too, <c>tempo "Andante" 4 = 88</c> (<paramref name="countHidden"/>
    /// false) — what Lily# exports it as and what MuseScore and its kin write for "Andante ♩ = 88".
    /// Until 2026-11-12 (the same day, later) those came back as <c>tempo 88</c> and a
    /// <c>@text("Andante")</c>.</para>
    /// </summary>
    private static string? TempoWords(XElement dir, out bool countHidden)
    {
        countHidden = false;
        var words = Els(dir, "direction-type").SelectMany(t => Els(t, "words")).ToList();
        if (words.Any(w => (string?)w.Attribute("font-style") == "italic"))
            return null;
        string text = string.Join(" ", string.Concat(words.Select(w => w.Value))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0)
            return null;
        countHidden = !dir.Descendants().Any(d => d.Name.LocalName == "metronome");
        return text;
    }

    /// <summary>
    /// The words of a tempo that is words alone — <c>tempo "Largo"</c>, <c>tempo "a tempo"</c> —
    /// or null: a direction above the staff that holds bold <c>&lt;words&gt;</c> and nothing
    /// else, no <c>&lt;metronome&gt;</c> and no <c>&lt;sound&gt;</c>.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: MusicXML has no element for a tempo word, so the reading goes by the
    /// font. It is what Lily# writes for one (MusicXmlDirection.TempoWordsAlone: bold, above,
    /// as a counted tempo's words are), and its expressive <c>@text</c> is written plain —
    /// which, like another program's plain or italic words, stays a <c>@text</c>. Until
    /// 2026-11-12 the exporter wrote nothing for such a tempo and bold words alone came back
    /// as text.
    /// </remarks>
    private static string? TempoWordsAlone(XElement dir)
    {
        if ((string?)dir.Attribute("placement") != "above" || Local(dir, "sound") != null)
            return null;
        var types = Els(dir, "direction-type").ToList();
        if (types.Any(t => t.Elements().Any(e => e.Name.LocalName != "words")))
            return null;
        var words = types.SelectMany(t => Els(t, "words")).ToList();
        if (words.Count == 0 || words.Any(w => (string?)w.Attribute("font-weight") != "bold"
                || (string?)w.Attribute("font-style") == "italic"))
            return null;
        string text = string.Join(" ", string.Concat(words.Select(w => w.Value))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? null : text;
    }

    private static int? ReadDirectionTempo(XElement el)
    {
        // Prefer the machine-readable <sound tempo="...">; fall back to the
        // printed metronome mark.
        if (int.TryParse((string?)Local(el, "sound")?.Attribute("tempo"), out int t) && t > 0)
            return t;
        // (In any of its direction-types: the words of "Andante ♩ = 88" stand in one before it,
        // and only the first was looked in until 2026-11-12.)
        var metro = Els(el, "direction-type").Select(t => Local(t, "metronome")).FirstOrDefault(m => m != null);
        if (metro != null && int.TryParse(Local(metro, "per-minute")?.Value, out int pm) && pm > 0)
        {
            // <sound tempo> is always quarter-note BPM; a metronome mark counts
            // <beat-unit> beats, so scale per-minute to quarter-BPM. A dotted
            // beat-unit (e.g. dotted-quarter = 90) lengthens the beat by 1.5 per dot.
            int beatUnitValue = (Local(metro, "beat-unit")?.Value.Trim().ToLowerInvariant()) switch
            {
                "breve" or "double-whole" => 1,
                "whole" => 1,
                "half" => 2,
                "quarter" => 4,
                "eighth" => 8,
                "16th" => 16,
                "32nd" => 32,
                "64th" => 64,
                "128th" => 128,
                _ => 4, // absent/unknown: treat as quarter (no scaling)
            };
            double dotFactor = 1.0;
            int beatDots = Els(metro, "beat-unit-dot").Count();
            for (int i = 0; i < beatDots; i++)
                dotFactor += 1.0 / (1 << (i + 1)); // +1/2, +1/4, ...
            int quarterBpm = (int)Math.Round(pm * (4.0 / beatUnitValue) * dotFactor);
            return quarterBpm > 0 ? quarterBpm : null;
        }
        return null;
    }

    // ---- .mxl container ---------------------------------------------------

    private static string UnzipMxl(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

        // META-INF/container.xml names the real rootfile.
        string? rootPath = null;
        var container = zip.GetEntry("META-INF/container.xml");
        if (container != null)
        {
            using var cs = container.Open();
            var cdoc = XDocument.Load(cs);
            rootPath = Els(Local(cdoc.Root, "rootfiles"), "rootfile")
                .Select(r => (string?)r.Attribute("full-path"))
                .FirstOrDefault(p => !string.IsNullOrEmpty(p));
        }

        var entry = (rootPath != null ? zip.GetEntry(rootPath) : null)
            // Fall back to the first non-META .xml/.musicxml entry.
            ?? zip.Entries.FirstOrDefault(e =>
                !e.FullName.StartsWith("META-INF/", StringComparison.Ordinal)
                && (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || e.FullName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)))
            ?? throw new FormatException("No score file found inside the .mxl archive.");

        using var es = entry.Open();
        using var reader = new StreamReader(es);
        return reader.ReadToEnd();
    }

    // ---- page layout ------------------------------------------------------

    /// <summary>
    /// Reads <c>&lt;defaults&gt;&lt;page-layout&gt;</c> into millimetres, or null when the
    /// document states no page. Only the keys the source states are filled — an absent
    /// margin stays null and the paper block's own default covers it.
    /// </summary>
    /// <remarks>
    /// <c>&lt;scaling&gt;</c> is the ONLY bridge from tenths to a physical unit, so a
    /// page-layout without a usable scaling is dropped with a warning rather than
    /// converted by a guessed scale — the report's contract is "never emitted wrong".
    /// <para>
    /// The same scaling states the STAFF size (40 tenths = one staff height), which
    /// Lily# deliberately does not have as a knob (GRAMMAR 2.5: the staff space is the
    /// unit itself). A source staff of a DIFFERENT size is said out loud, because the
    /// page is kept while the music on it is not the source's size — the one honest
    /// combination is page-as-stated plus a warning. "Different" is read at whole-point
    /// resolution: Lily#'s staff is 20 TeX points = 19.93 DTP points and the common
    /// MusicXML default (7.05556mm per 40 tenths) is 20.00 DTP points — the 0.4% gap is
    /// the TeX-vs-DTP point, a spelling difference, not a size choice, and both round
    /// to 20pt; any deliberate size choice sits whole points away.
    /// </para>
    /// </remarks>
    private static ImportPaper? ReadPageLayout(XElement root, ImportReport report)
    {
        var defaults = Local(root, "defaults");
        var pageLayout = Local(defaults, "page-layout");
        if (pageLayout == null)
            return null;

        var scaling = Local(defaults, "scaling");
        double millimeters = ParseDouble(Local(scaling, "millimeters")?.Value);
        double tenths = ParseDouble(Local(scaling, "tenths")?.Value);
        if (millimeters <= 0 || tenths <= 0)
        {
            report.Warn("the <page-layout> is stated in tenths but the document has no "
                + "usable <scaling>, so the page dimensions cannot be converted and are dropped.");
            return null;
        }
        double mmPerTenth = millimeters / tenths;

        double staffPt = mmPerTenth * 40.0 * 72.0 / 25.4;
        if (Math.Round(staffPt) != 20)
            report.Warn($"the source staff is about {Math.Round(staffPt)}pt; Lily# engraves "
                + "a fixed 20pt staff, so the music will fill the stated page differently.");

        var paper = new ImportPaper();
        if (Local(pageLayout, "page-width") is { } w)
            paper.WidthMm = ParseDouble(w.Value) * mmPerTenth;
        if (Local(pageLayout, "page-height") is { } h)
            paper.HeightMm = ParseDouble(h.Value) * mmPerTenth;

        // <page-margins> comes as one set for both parities, or an odd/even pair.
        // Lily#'s margins are per-document, so the odd (first-page) set wins and a
        // DIFFERING even set is reported, not silently averaged or dropped.
        var marginSets = Els(pageLayout, "page-margins").ToList();
        var odd = marginSets.FirstOrDefault(m => ((string?)m.Attribute("type") ?? "both") != "even");
        var even = marginSets.FirstOrDefault(m => (string?)m.Attribute("type") == "even");
        var margins = odd ?? even;
        if (margins != null)
        {
            paper.LeftMm = MarginMm(margins, "left-margin", mmPerTenth);
            paper.RightMm = MarginMm(margins, "right-margin", mmPerTenth);
            paper.TopMm = MarginMm(margins, "top-margin", mmPerTenth);
            paper.BottomMm = MarginMm(margins, "bottom-margin", mmPerTenth);

            if (odd != null && even != null && !SameMargins(odd, even))
                report.Warn("the even-page margins differ from the odd-page ones; Lily# "
                    + "margins are per-document, so the odd-page set is used.");
            // A lone type="odd" set means even pages MIRROR it (left and right swap) —
            // the identity when the sides are equal, unrepresentable when they are not.
            else if (even == null && (string?)odd?.Attribute("type") == "odd"
                     && paper.LeftMm != paper.RightMm)
                report.Warn("the margins are stated for odd pages only (even pages mirror "
                    + "them); Lily# margins are per-document, so every page gets the odd-page set.");
        }
        return paper;
    }

    private static double? MarginMm(XElement margins, string name, double mmPerTenth)
        => Local(margins, name) is { } el ? ParseDouble(el.Value) * mmPerTenth : null;

    private static bool SameMargins(XElement a, XElement b)
        => new[] { "left-margin", "right-margin", "top-margin", "bottom-margin" }
            .All(n => ParseDouble(Local(a, n)?.Value) == ParseDouble(Local(b, n)?.Value));

    // ---- helpers ----------------------------------------------------------

    // Words a GENERATED part identifier avoids. The parser's own rule is the probe below
    // (LexesAsOneName); this table is the importer's taste on top of it: since 2026-10-03
    // a part may be named almost any word (a pitch letter, the rest letters, a dynamic —
    // SyntaxFacts.IsPartNameToken), but `part s` or `part f` at the head of a generated
    // book reads as a spacer or a note to anyone who opens it, so a source part named "S",
    // "F" or "P" takes its index name (part3) instead. Before that date these words also
    // failed to parse ("found 'DynamicP'"), which is how the table began.
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "part", "section", "score", "staff", "structure", "chords", "lyrics",
        "time", "key", "clef", "tempo", "octave", "title", "composer", "subtitle", "poet", "arranger", "copyright",
        "phrase", "drummap", "grace", "partial", "repeat", "tuplet",
        "acciaccatura", "appoggiatura", "afterGrace",
        "a", "b", "c", "d", "e", "f", "g", "r", "s",
        "ppp", "pp", "p", "mp", "mf", "ff", "fff", "sf", "sfz", "fp", "sfp", "fz", "rfz", "rf", "sffz",
    };

    /// <summary>Turns a MusicXML part name into a valid, unique Lily# identifier
    /// (letters/digits, starting with a letter), falling back to <c>part{index}</c>.</summary>
    internal static string SafeIdentifier(string? name, int index, HashSet<string> used)
    {
        string cleaned = new string((name ?? "")
            .Where(char.IsLetterOrDigit).ToArray());
        if (cleaned.Length > 0 && char.IsLetter(cleaned[0]))
            cleaned = char.ToLowerInvariant(cleaned[0]) + cleaned.Substring(1);
        else
            cleaned = "";

        if (cleaned.Length == 0 || Reserved.Contains(cleaned) || !LexesAsOneName(cleaned))
            cleaned = $"part{index}";

        string candidate = cleaned;
        int suffix = 2;
        while (!used.Add(candidate))
            candidate = cleaned + suffix++;
        return candidate;
    }

    /// <summary>Whether <paramref name="candidate"/> works as a part's name everywhere the
    /// import writes one — asked of the parser itself, with a book that uses it in each place.
    /// The table above could not keep up with the language: a part named "S" came back as
    /// <c>part s</c>, a spacer, and the whole imported book failed to parse (2026-09-30).
    /// The lexer alone is too strict — a clef word (<c>bass</c>, <c>soprano</c>) is a keyword
    /// to it and still a good part name.</summary>
    private static bool LexesAsOneName(string candidate)
        => !Syntax.SyntaxTree.Parse($"part {candidate} {{ }}\nsection A {{ {candidate} {{ c1 | }} }}\n"
                + $"form {{ ~A }}\nscore {{ staff {candidate} }}\n")
            .Diagnostics.Any(d => d.Severity == Syntax.DiagnosticSeverity.Error);

    private static double ParseDouble(string? s)
        => double.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 0;

    /// <summary>First child element with the given LOCAL name (namespace-agnostic).</summary>
    private static XElement? Local(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    /// <summary>All child elements with the given LOCAL name (namespace-agnostic).</summary>
    private static IEnumerable<XElement> Els(XElement? parent, string localName)
        => parent?.Elements().Where(e => e.Name.LocalName == localName) ?? Enumerable.Empty<XElement>();
}
