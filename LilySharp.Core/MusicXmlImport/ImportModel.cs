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

namespace LilySharp.Core.MusicXmlImport;

/// <summary>
/// The Import IR: a structure-PRESERVING model of a MusicXML score (repeats not
/// unrolled), sitting between the dirty XML reader and the <c>.lys</c> serializer.
/// It is deliberately NOT the render model (<c>MeasureCollector</c>'s Score is
/// structure-EXPANDED and downstream of parse, so it loses the repeat/section
/// shape we want to emit). Tier 1 is single-voice per measure.
/// </summary>
internal sealed class ImportDocument
{
    public string? Title { get; set; }
    public string? Composer { get; set; }
    public string? Subtitle { get; set; }
    public string? Poet { get; set; }
    /// <summary>The arranger (<c>&lt;creator type="arranger"&gt;</c>), or null.</summary>
    public string? Arranger { get; set; }
    /// <summary>The copyright line (the first <c>&lt;rights&gt;</c>), or null.</summary>
    public string? Copyright { get; set; }
    /// <summary>Opening tempo (quarter BPM), or null when the source gives none.</summary>
    public int? Tempo { get; set; }
    /// <summary>The words of the opening tempo, or null when the source prints a count alone:
    /// written back as <c>tempo "…" 4 = N</c>, with <c>bare</c> when <see cref="TempoCountHidden"/>.</summary>
    public string? TempoWords { get; set; }
    /// <summary>The source prints the opening tempo's words and no count (<c>&lt;words&gt;</c>
    /// with a <c>&lt;sound tempo&gt;</c> and no <c>&lt;metronome&gt;</c>).</summary>
    public bool TempoCountHidden { get; set; }
    /// <summary>The source opens with a tempo that is words alone — no count, no sound
    /// (<c>MusicXmlReader.TempoWordsAlone</c>): written back as <c>tempo "…"</c>.</summary>
    public string? TempoWordsAlone { get; set; }
    /// <summary>The page the document states (<c>&lt;defaults&gt;&lt;page-layout&gt;</c>),
    /// or null when it states none.</summary>
    public ImportPaper? Paper { get; set; }
    /// <summary>The capo the file's TAB staves count from (<c>&lt;staff-details&gt;&lt;capo&gt;</c>),
    /// written as the file's <c>capo N</c>; null when none says one. Lily# has one capo a
    /// file: the first part's that says one.</summary>
    public int? Capo { get; set; }
    public List<ImportPart> Parts { get; } = new();
}

/// <summary>
/// The page dimensions from <c>&lt;defaults&gt;&lt;page-layout&gt;</c>, already converted
/// to MILLIMETRES (the reader owns the tenths-to-mm bridge, <c>&lt;scaling&gt;</c>, so the
/// serializer never sees a tenth). Each field is null when the source did not state it —
/// only stated keys are written, the paper block's own defaults cover the rest.
/// </summary>
internal sealed class ImportPaper
{
    public double? WidthMm { get; set; }
    public double? HeightMm { get; set; }
    public double? LeftMm { get; set; }
    public double? RightMm { get; set; }
    public double? TopMm { get; set; }
    public double? BottomMm { get; set; }
}

/// <summary>The TAB staff a part had (<see cref="ImportPart.Tab"/>).</summary>
internal enum ImportTab { None, Beside, Only }

/// <summary>One part (staff) of the score.</summary>
internal sealed class ImportPart
{
    /// <summary>MusicXML part id (e.g. "P1").</summary>
    public string Id { get; set; } = "";
    /// <summary>The part's <c>pedal</c> style (<c>text</c>, <c>mixed</c>, <c>bracket</c>), null
    /// with no pedal in it. See <c>MusicXmlReader.PedalStyleOf</c>.</summary>
    public string? PedalStyle { get; set; }
    /// <summary>The printed part name, if any (e.g. "Piano").</summary>
    public string? Name { get; set; }
    /// <summary>The label the source prints at the part's staff — its <c>&lt;part-name&gt;</c>
    /// unless that says <c>print-object="no"</c> — written as the score's
    /// <c>staff x "Label"</c>; null prints none. A split part carries it on its first staff,
    /// as <c>grandStaff { staff rh "Piano"  staff lh }</c> writes it.</summary>
    public string? Label { get; set; }
    /// <summary>A sanitized Lily# identifier the scaffolding refers to (e.g. "melody", "part1").</summary>
    public string SafeName { get; set; } = "";
    /// <summary>The part's General MIDI sound by name, written <c>midiInstrument "…"</c>, or null
    /// (a .mid's program change, <see cref="MidiReader"/>).</summary>
    public string? MidiInstrument { get; set; }
    /// <summary>The fretted instrument the source says the part is — it has a TAB staff, or its
    /// staff names its strings (<c>&lt;staff-tuning&gt;</c>) — as the <c>instrument</c> preset
    /// those strings are (<c>guitar</c>, <c>bass</c>), or null. See
    /// <c>MusicXmlReader.DeclareFretted</c>.</summary>
    public string? Instrument { get; set; }
    /// <summary>The strings of a fretted part that are no preset's, as a <c>tuning</c> is written:
    /// a tuning word (<c>guitarDropD</c>) or a quoted list (<c>"d, a, d g a d'"</c>). Null with
    /// <see cref="Instrument"/>, and for a part that is not fretted.</summary>
    public string? Tuning { get; set; }
    /// <summary>The TAB staff the part had in the file: none, one beside its notation staff
    /// (written <c>staff x  tab x</c> in the score), or the part's only staff (<c>tab x</c>).
    /// Until session 1441 the score said <c>staff x</c> either way, and the TAB was lost.</summary>
    public ImportTab Tab { get; set; }
    /// <summary>The part's opening clef as a Lily# clef name ("treble", "bass", ...).</summary>
    public string Clef { get; set; } = "treble";

    /// <summary>
    /// What the part's Lily# <c>transposition</c> must state: its written→sounding shift in
    /// semitones MINUS the octave <see cref="Clef"/> already carries. Null when the document
    /// gave no <c>&lt;transpose&gt;</c>; zero when the clef accounts for all of it.
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT the document's <c>&lt;transpose&gt;</c> verbatim. That element states the WHOLE
    /// distance (a published guitar part carries <c>clef-octave-change</c> −1 and
    /// <c>transpose</c> −12), while <c>clef treble_8</c> states one octave of it by itself —
    /// so writing both out unchanged drops a guitar two octaves. The subtraction happens once,
    /// in <c>MusicXmlReader.TranspositionBeyondClef</c>.
    /// </remarks>
    public int? TranspositionSemitones { get; set; }
    /// <summary>When several parts came from splitting one multi-staff MusicXML part
    /// (a piano grand staff), they share this group id so the score wraps them in a
    /// single <c>grandStaff { }</c>. Null for an ordinary standalone part.</summary>
    public string? StaffGroup { get; set; }
    /// <summary>The source's <c>&lt;part-group&gt;</c>s the part stands in, outer first: each a
    /// key shared by the group's parts and the Lily# group it is written as
    /// (<c>grandStaff</c>, <c>staffGroup</c>, <c>choirStaff</c>). The part's own split
    /// (<see cref="StaffGroup"/>) nests inside them.</summary>
    public List<(string Key, string Kind)> Groups { get; } = new();
    public List<ImportMeasure> Measures { get; } = new();
}

/// <summary>Closing barline style of a measure (the right-hand bar).</summary>
internal enum BarlineKind
{
    /// <summary>Ordinary single barline.</summary>
    Plain,
    /// <summary>Double thin barline (<c>||</c>).</summary>
    Double,
    /// <summary>Final barline (<c>|.</c>).</summary>
    Final,
    /// <summary>Repeat-end (<c>:|</c>).</summary>
    RepeatEnd,
}

/// <summary>A key signature as fifths (+sharps / -flats) plus mode name — or no signature at
/// all, <see cref="NoneMode"/> (a <c>&lt;key&gt;</c> that states nothing: <c>key none</c>).</summary>
internal readonly record struct ImportKey(int Fifths, string Mode)
{
    /// <summary>The <see cref="Mode"/> of no signature: written <c>key none</c>.</summary>
    public const string NoneMode = "none";
}

/// <summary>A time signature.</summary>
internal readonly record struct ImportTime(int Beats, int BeatType);

/// <summary>
/// One measure. Attribute fields (key/time/clef/tempo) are set only when they
/// CHANGE at this measure (the first measure carries the openers). Contents are kept
/// per MusicXML voice (a single-voice measure has just one entry); a part with more
/// than one voice is written as parallel <c>voice { }</c> blocks.
/// </summary>
internal sealed class ImportMeasure
{
    /// <summary>MusicXML <c>implicit="yes"</c> — an anacrusis/pickup measure.</summary>
    public bool Implicit { get; set; }
    /// <summary>A <c>&lt;print new-system="yes"&gt;</c> (or <c>new-page</c>) opens this measure:
    /// a key, time or clef it states again without changing it is the courtesy one a system's
    /// head prints, not one the score asks for (<c>LysWriter.Restatements</c>).</summary>
    public bool NewSystem { get; set; }
    public ImportKey? Key { get; set; }
    public ImportTime? Time { get; set; }
    public string? Clef { get; set; }
    public int? Tempo { get; set; }
    /// <summary>The words of a tempo stated here, as <see cref="ImportDocument.TempoWords"/> —
    /// or, with no <see cref="Tempo"/>, a tempo that is words alone
    /// (<see cref="ImportDocument.TempoWordsAlone"/>).</summary>
    public string? TempoWords { get; set; }
    /// <summary>Its count is not printed, as <see cref="ImportDocument.TempoCountHidden"/>.</summary>
    public bool TempoCountHidden { get; set; }
    /// <summary>A repeat-start (<c>|:</c>) opens this measure.</summary>
    public bool RepeatForward { get; set; }
    /// <summary>The volta number whose bracket STARTS at this measure (a MusicXML
    /// <c>&lt;ending type="start"&gt;</c>), e.g. 1 for the first ending; null otherwise.</summary>
    public int? EndingStart { get; set; }
    /// <summary>A volta bracket STOPS/discontinues at this measure's right barline.</summary>
    public bool EndingStop { get; set; }
    /// <summary>The measure's closing bar style.</summary>
    public BarlineKind BarlineRight { get; set; } = BarlineKind.Plain;
    /// <summary>A fermata over the closing bar line (<c>&lt;barline&gt;&lt;fermata/&gt;</c>):
    /// <c>"fermata"</c>, or <c>"fermata.down"</c> for an inverted one; null for none.</summary>
    public string? BarFermata { get; set; }
    /// <summary><c>&lt;measure-style&gt;&lt;multiple-rest&gt;N</c>: this measure opens an
    /// N-bar multi-measure rest (each of the N holds a whole-measure rest); null otherwise.</summary>
    public int? MultipleRest { get; set; }
    /// <summary>This measure opens one repetition under a <c>&lt;measure-repeat&gt;</c> sign: the
    /// N bars before it again, N the sign's count — <c>%</c> for 1, <c>%N</c> — and 0 for a
    /// measure that opens none. The measure's own notes are the bars written out, as the
    /// exporter writes them behind the sign.</summary>
    public int PercentBars { get; set; }
    /// <summary>A later measure of a repetition of several bars (the second of a <c>%2</c>).</summary>
    public bool PercentInside { get; set; }

    /// <summary>What a staff's OWN measure-repeat sign (a <c>&lt;measure-style number&gt;</c>)
    /// makes of this measure on that staff, in place of the part's <see cref="PercentBars"/>
    /// and <see cref="PercentInside"/>; null when no staff has a sign of its own.</summary>
    public Dictionary<int, (int Bars, bool Inside)>? StaffPercent { get; set; }

    /// <summary>The measure under the sign of <paramref name="staff"/>: its own where it has
    /// one, else the part's.</summary>
    public (int Bars, bool Inside) PercentOn(int staff)
        => StaffPercent != null && StaffPercent.TryGetValue(staff, out var own) ? own : (PercentBars, PercentInside);

    /// <summary>Ordered contents per MusicXML voice number (ascending, so voice 1 —
    /// the upper voice, stems up — comes first).</summary>
    public SortedDictionary<int, List<ImportItem>> VoiceItems { get; } = new();

    /// <summary>The item list for a voice number, created on first use.</summary>
    public List<ImportItem> Voice(int number)
    {
        if (!VoiceItems.TryGetValue(number, out var list))
            VoiceItems[number] = list = new List<ImportItem>();
        return list;
    }

    /// <summary>The primary (lowest-numbered) voice's items — the single-voice view
    /// used for lyrics and note counts.</summary>
    public IEnumerable<ImportItem> PrimaryItems =>
        VoiceItems.Count > 0 ? VoiceItems[System.Linq.Enumerable.First(VoiceItems.Keys)]
                             : System.Linq.Enumerable.Empty<ImportItem>();

    /// <summary>True when any voice holds at least one item.</summary>
    public bool HasAnyItems => System.Linq.Enumerable.Any(VoiceItems.Values, v => v.Count > 0);
}

/// <summary>Base for the ordered contents of a measure (notes, rests, harmonies).</summary>
internal abstract class ImportItem
{
}

/// <summary>
/// A note or rest. Rests set <see cref="IsRest"/> (pitch fields ignored). Chord
/// members after the first set <see cref="ChordWithPrev"/> (the MusicXML
/// <c>&lt;chord/&gt;</c> flag): they share the first member's duration.
/// </summary>
internal sealed class ImportNote : ImportItem
{
    public bool IsRest { get; set; }
    /// <summary>A rest with <c>print-object="no"</c>: time held, nothing drawn — written
    /// as the spacer <c>s</c>. Only read when <see cref="IsRest"/>.</summary>
    public bool IsSpacer { get; set; }
    /// <summary>A <c>&lt;rest measure="yes"/&gt;</c>: the whole bar, written <c>R</c>. Only
    /// read when <see cref="IsRest"/>.</summary>
    public bool IsMeasureRest { get; set; }
    /// <summary>A drum, by its Lily# name (<c>bd</c>, <c>sn</c>, <c>hh</c>), written in place of
    /// a pitch; null for a pitched note (a .mid's channel 10, <see cref="MidiReader"/>).</summary>
    public string? DrumName { get; set; }
    /// <summary>Diatonic step, 0=C .. 6=B.</summary>
    public int Step { get; set; }
    /// <summary>Chromatic alteration in semitones (-2..+2).</summary>
    public int Alter { get; set; }
    /// <summary>A quarter tone on top of <see cref="Alter"/>: +1 a quarter sharp higher
    /// (<c>ih</c>, <c>isih</c>), −1 a quarter flat lower (<c>eh</c>, <c>eseh</c>), 0 none —
    /// <c>PitchSyntax.QuarterOffset</c>, read off a half-integer <c>&lt;alter&gt;</c>.</summary>
    public int Quarter { get; set; }
    /// <summary>MusicXML octave number (middle C = octave 4).</summary>
    public int Octave { get; set; }
    /// <summary>The written note value: 1=whole, 2=half, 4=quarter, 8, 16, ...</summary>
    public int NoteValue { get; set; } = 4;
    public int Dots { get; set; }
    /// <summary>This note is a chord member sounding with the previous note.</summary>
    public bool ChordWithPrev { get; set; }
    /// <summary>A tie starts on this note (a <c>~</c> is emitted after it).</summary>
    public bool TieStart { get; set; }
    /// <summary>A tie ends on this note (continuation of the previous note).</summary>
    public bool TieStop { get; set; }
    /// <summary>This head of a chord is tied and another is not: the <c>~</c> goes on the head.
    /// The writer sets it.</summary>
    public bool TiedAlone { get; set; }
    /// <summary>A slur starts on this note (a <c>(</c> is emitted after it).</summary>
    public bool SlurStart { get; set; }
    /// <summary>A slur ends on this note (a <c>)</c> is emitted after it).</summary>
    public bool SlurStop { get; set; }
    /// <summary><c>dashed</c> or <c>dotted</c> from the starting <c>&lt;slur line-type&gt;</c>, else
    /// null: written as <c>@slur(dashed)</c> on the note (2026-11-13).</summary>
    public string? SlurLine { get; set; }
    /// <summary><c>dashed</c> or <c>dotted</c> from the starting <c>&lt;tied line-type&gt;</c>, else
    /// null: written as <c>@tie(dashed)</c> on the note.</summary>
    public string? TieLine { get; set; }
    /// <summary>A phrasing slur starts here (<c>@phrasingSlur</c>) — a <c>&lt;slur&gt;</c>
    /// numbered 2 or more. <see cref="PhrasingSlurPlacement"/> is its written side.</summary>
    public bool PhrasingSlurStart { get; set; }
    /// <summary>A phrasing slur ends here (<c>@!phrasingSlur</c>).</summary>
    public bool PhrasingSlurStop { get; set; }
    /// <summary><c>above</c> / <c>below</c> from the starting <c>&lt;slur placement&gt;</c>,
    /// or null.</summary>
    public string? PhrasingSlurPlacement { get; set; }
    /// <summary><c>dashed</c> or <c>dotted</c> from the starting phrasing <c>&lt;slur
    /// line-type&gt;</c>, else null: written as <c>@phrasingSlur(dashed)</c> (2026-11-13).</summary>
    public string? PhrasingSlurLine { get; set; }
    /// <summary>Lily# articulation/ornament mark names (<c>staccato</c>, <c>accent</c>,
    /// <c>fermata</c>, <c>trill</c>, …), emitted as <c>@name</c> suffixes.</summary>
    public List<string> Articulations { get; } = new();
    /// <summary>The side a dynamic level or an opening hairpin of <see cref="Articulations"/> has
    /// to say, by its name: true <c>.up</c>, false <c>.down</c> (the reader's
    /// <c>SayDynamicSides</c>); null when none does.</summary>
    public Dictionary<string, bool>? SaidSides { get; set; }
    /// <summary>The side each opening hairpin of <see cref="Articulations"/> stands on, said or
    /// given by its line (true above; the reader's <c>SayDynamicSides</c>): what a hairpin cut
    /// at a section's edge and started again on the next section's first note carries there
    /// (<c>LysWriter.CutSpan</c>). Null when no mark of the part was placed.</summary>
    public Dictionary<string, bool>? HairpinSides { get; set; }
    /// <summary>A <c>&lt;wavy-line&gt;</c> started and stopped on this one note with no
    /// trill-mark: a fretted part's <c>@vibrato</c> (<c>MusicXmlReader.DeclareFretted</c> adds
    /// the mark once the part is known to be one), and nothing on any other part.</summary>
    public bool WavyLineOnItself { get; set; }
    /// <summary>A clef change written before this note: one inside a bar, or on one staff of a
    /// split part (<see cref="ImportMeasure.Clef"/> is a whole staff's at a bar's head).</summary>
    public string? ClefBefore { get; set; }
    /// <summary>A key written before this note, inside its bar (<see cref="ImportMeasure.Key"/>
    /// is the one at a bar's head): the page draws it there, and the bar's first notes are in
    /// the key before it.</summary>
    public ImportKey? KeyBefore { get; set; }
    /// <summary><see cref="KeyBefore"/> states the key already in force: <c>key!</c>.</summary>
    public bool KeyBeforeRestates { get; set; }
    /// <summary>The written string (MusicXML <c>&lt;technical&gt;&lt;string&gt;</c>), emitted
    /// as a <c>\N</c> on this note — inside the brackets when it is a chord member.</summary>
    public int? StringNumber { get; set; }
    /// <summary>The fret the file plays it at (<c>&lt;technical&gt;&lt;fret&gt;</c>). Not written:
    /// Lily# frets a note from its pitch and string. The reader only compares it with that fret
    /// (<c>MusicXmlReader.SayFretsTheStringsDoNotGive</c>).</summary>
    public int? Fret { get; set; }
    /// <summary>A numeric fingering (<c>&lt;technical&gt;&lt;fingering&gt;</c>), emitted as
    /// <c>@finger(N)</c>; a lettered one (p-i-m-a) has no reading here.</summary>
    public int? Fingering { get; set; }
    /// <summary>When this note OPENS a tuplet: the ratio (actual in the time of normal,
    /// e.g. 3 in 2 for a triplet), emitted as <c>tuplet A/N { </c> before it.</summary>
    public (int Actual, int Normal)? TupletStart { get; set; }
    /// <summary>The tuplet it opens draws no number and no bracket: <c>tuplet A/N bare { </c>.</summary>
    public bool TupletBare { get; set; }
    /// <summary>When this note CLOSES a tuplet (a <c>}</c> is emitted after it).</summary>
    public bool TupletStop { get; set; }
    /// <summary>Grace notes written immediately before this note, emitted as a leading
    /// <c>acciaccatura { … }</c> (slashed) or <c>grace { … }</c> block.</summary>
    public List<ImportGraceNote> LeadingGrace { get; } = new();
    /// <summary>A single-note tremolo subdivision (8/16/32) → a <c>:N</c> slash after
    /// the duration; 0 = none.</summary>
    public int TremoloMarks { get; set; }
    /// <summary>The beams of a two-note tremolo this note opens (<c>&lt;tremolo type="start"&gt;</c>),
    /// 0 = none; read, then settled against its stop by the reader.</summary>
    public int TremoloPairBeams { get; set; }
    /// <summary>This note closes a two-note tremolo (<c>&lt;tremolo type="stop"&gt;</c>).</summary>
    public bool TremoloPairStop { get; set; }
    /// <summary>The settled pair's count, on its first note: <c>repeat tremolo N { a b }</c> opens
    /// here, the two written at the alternation's value (<see cref="NoteValue"/>). 0 = none.</summary>
    public int TremoloPairRepeat { get; set; }
    /// <summary>The settled pair's second note: the block closes after it.</summary>
    public bool TremoloPairEnd { get; set; }
    /// <summary>Sung syllables, one per verse, in MusicXML note order.</summary>
    public List<ImportLyric> Lyrics { get; } = new();
    /// <summary>
    /// MusicXML's <c>&lt;cue/&gt;</c> — this note is a cue.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE TWO FORMATS DISAGREE ON THE UNIT and the serializer is where they are
    /// reconciled: MusicXML marks each note, Lily# (like LilyPond) has a REGION,
    /// <c>cue { … }</c>. <see cref="LysWriter"/> emits one region per maximal run of
    /// consecutive cue notes, which is the only reading that can round-trip — a region
    /// per note would forbid a beam inside a cue, since a Lily# cue region is a voice of
    /// its own and a beam cannot cross it (MEASURED, audit/lp-geometry/probes/cue-span.ly).
    /// </remarks>
    public bool IsCue { get; set; }

    /// <summary>A chord member after the first drawn at the cue size and sounding (<c>&lt;type
    /// size="cue"&gt;</c> with no <c>&lt;cue/&gt;</c>): how Lily#'s export writes <c>@struck</c>, the
    /// member struck with the chord and let go.</summary>
    public bool IsStruck { get; set; }
}

/// <summary>
/// A chord symbol (MusicXML <c>&lt;harmony&gt;</c>). It attaches to the FOLLOWING
/// note as an inline <c>@chord(...)</c> in the serializer, matching where it sits
/// in the measure's element order.
/// </summary>
internal sealed class ImportHarmony : ImportItem
{
    public int RootStep { get; set; }
    public int RootAlter { get; set; }
    /// <summary>MusicXML harmony <c>&lt;kind&gt;</c> text (e.g. "minor-seventh").</summary>
    public string Kind { get; set; } = "major";
    /// <summary>The <c>text</c> attribute of an "other"/unmapped kind, for the
    /// quoted <c>@chord("...")</c> escape hatch; null otherwise.</summary>
    public string? KindText { get; set; }
    public int? BassStep { get; set; }
    public int? BassAlter { get; set; }
    /// <summary>The harmony's <c>&lt;degree&gt;</c> elements — a tone added, altered or taken
    /// away from the kind (<c>C7♭9</c> is <c>dominant</c> + 9 add −1). Written back as the
    /// symbol's parenthesized alteration list, <c>C7(b9)</c>.</summary>
    public List<ImportDegree> Degrees { get; } = new();
}

/// <summary>One <c>&lt;degree&gt;</c> of a harmony.</summary>
/// <param name="Value">The degree, 1-based (9 is the ninth).</param>
/// <param name="Alter">Its chromatic alteration (−1 flat, 1 sharp).</param>
/// <param name="Type"><c>add</c>, <c>alter</c> or <c>subtract</c>.</param>
internal readonly record struct ImportDegree(int Value, int Alter, string Type);

/// <summary>
/// A figured-bass group (MusicXML <c>&lt;figured-bass&gt;</c>). Like a harmony it
/// attaches to the FOLLOWING (bass) note, as an inline <c>@figuredBass(...)</c>.
/// </summary>
internal sealed class ImportFiguredBass : ImportItem
{
    public List<ImportFigure> Figures { get; } = new();

    /// <summary>The group's <c>&lt;duration&gt;</c> in divisions, or 0 when it has none: MusicXML's
    /// way to change figures under one note, which the writer turns into the comma form
    /// (<c>@figuredBass(4, 3)</c>, 2026-11-13).</summary>
    public int Duration { get; set; }
}

/// <summary>One figure in a figured-bass group.</summary>
/// <param name="Number">The figure digit (0 = accidental-only / held placeholder).</param>
/// <param name="Alteration">0=none, 1=sharp, -1=flat, 2=natural.</param>
/// <param name="Held">A continuation (<c>_</c>) figure sustained from the previous bass note.</param>
internal readonly record struct ImportFigure(int Number, int Alteration, bool Held);

/// <summary>One grace note (MusicXML <c>&lt;grace/&gt;</c> note): a pitch with a
/// written value but no duration; <see cref="Slash"/> = a slashed acciaccatura.</summary>
internal sealed class ImportGraceNote
{
    public int Step { get; set; }
    public int Alter { get; set; }
    /// <summary><see cref="ImportNote.Quarter"/>.</summary>
    public int Quarter { get; set; }
    public int Octave { get; set; }
    public int NoteValue { get; set; } = 8;
    public int Dots { get; set; }
    public bool Slash { get; set; }
    /// <summary>A slur opens on this grace note (<c>&lt;slur type="start"/&gt;</c>).</summary>
    public bool SlurStart { get; set; }
    /// <summary>A member of the grace chord the previous grace note opens (<c>&lt;chord/&gt;</c>).</summary>
    public bool ChordWithPrev { get; set; }
    /// <summary>The marks the grace note writes in its own <c>&lt;notations&gt;</c>, as Lily#
    /// spells them after the <c>@</c>: the fermata, articulations, plain ornaments and levels
    /// (session 1437; a grace note carried none until then, so <c>lysc xml</c>'s own
    /// <c>grace { e''16@accent }</c> came back bare).</summary>
    public List<string> Marks { get; } = new();
    /// <summary>The side each level of <see cref="Marks"/> was placed on (true above), by its
    /// <c>&lt;dynamics placement&gt;</c>; null when none said one. The level's side is written
    /// only where it differs from its line's (<c>MusicXmlReader.SayDynamicSides</c>).</summary>
    public Dictionary<string, bool>? PlacedLevels { get; set; }
    /// <summary>The written string (<c>&lt;technical&gt;&lt;string&gt;</c>), a <c>\N</c> on the grace
    /// note as on a main one (<see cref="ImportNote.StringNumber"/>). Not read until session 1444,
    /// so <c>lysc xml</c>'s own <c>grace { b16\3 }</c> came back as <c>grace { b16 }</c>.</summary>
    public int? StringNumber { get; set; }
    /// <summary>The fret the file plays it at, only compared (<see cref="ImportNote.Fret"/>).</summary>
    public int? Fret { get; set; }
    /// <summary>A numeric fingering, <c>@finger(N)</c> (<see cref="ImportNote.Fingering"/>).</summary>
    public int? Fingering { get; set; }
}

/// <summary>One sung syllable on a note.</summary>
/// <param name="Verse">1-based verse number.</param>
/// <param name="Text">The syllable text.</param>
/// <param name="Syllabic">"single" | "begin" | "middle" | "end".</param>
/// <param name="Extend">Whether the syllable is held (melisma extender).</param>
internal readonly record struct ImportLyric(int Verse, string Text, string Syllabic, bool Extend);
