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

using System.Collections;
using System.Collections.Immutable;

namespace LilySharp.Core.Svg.Model;

/// <summary>
/// Source byte offsets of the score's header grobs, so the renderer can stamp each
/// with a data-pos and the preview can click-to-jump / highlight them like notes.
/// 0 means "no known position" (the grob is then drawn without a data-pos).
/// </summary>
public readonly record struct HeaderPositions(
    int Title = 0,
    int Composer = 0,
    int Time = 0,
    int Key = 0,
    int Clef = 0,
    // The OPENING metronome mark's `tempo` declaration. A mid-piece `tempo`
    // carries its own offset on the mark itself (the music walk reads it off the
    // syntax node); the opening one is synthesised from the score's metadata by
    // MusicMarkEngraver.MergeTempoMark, which has no syntax to read, so its
    // offset travels here with the rest of the header.
    int Tempo = 0,
    int Subtitle = 0,
    int Poet = 0,
    // The opening tempo's pieces (unit, bpm, feel word), for the same reason as Tempo.
    TempoPiecePositions TempoPieces = default
);

/// <summary>
/// A complete musical score with multiple staff groups.
/// </summary>
/// <remarks>
/// MultiStaffScore extends the basic Score concept to support:
/// - Multiple staff groups (single staves, grand staves, bracketed groups)
/// - Different clefs per staff
/// - Voice-to-staff mapping
///
/// This is the primary model for rendering piano, organ, and orchestral scores.
/// </remarks>
public sealed record MultiStaffScore
{
    // Identity, not value equality: see ModelIdentity.
    public bool Equals(MultiStaffScore? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => ModelIdentity.HashOf(this);

    /// <summary>Staff groups in this score.</summary>
    /// <remarks>
    /// <c>init</c> rather than get-only so the collect phase's last step can hand back a score
    /// whose measures have been rewritten — see <c>MeterStencil.Blank</c>, which cannot run
    /// any earlier because the staves do not exist until the voices they are built from do.
    /// Nothing else sets it; a layout or a renderer that wants a different staff set builds a
    /// different score.
    /// </remarks>
    public ImmutableArray<StaffGroup> StaffGroups { get; init; }

    /// <summary>Time signature for the score.</summary>
    public TimeSignature TimeSignature { get; }

    /// <summary>Key signature for the score.</summary>
    public KeySignature KeySignature { get; }

    /// <summary>Tempo in BPM (optional).</summary>
    public int? Tempo { get; }

    /// <summary>Textual tempo marking ("Grave") for the opening metronome mark.</summary>
    public string? TempoText { get; init; }

    /// <summary>Metronome beat unit of the opening tempo (4 = quarter).</summary>
    public int TempoBeatUnit { get; init; } = 4;

    /// <summary>Augmentation dots on the opening tempo's beat unit.</summary>
    public int TempoDots { get; init; }

    /// <summary>The opening tempo was written with a fraction (<c>tempo 4 = 131.8</c>): its mark
    /// prints the count rounded after "≈" (owner's decision 2026-11-16).</summary>
    public bool TempoApprox { get; init; }

    /// <summary>The note value the initial tempo asked to swing (0 = none, 8, 16).</summary>
    public int SwingSubdivision { get; }

    /// <summary>Title (optional).</summary>
    public string? Title { get; }

    /// <summary>Composer (optional).</summary>
    public string? Composer { get; }

    /// <summary>Subtitle (optional) — the line under the title.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Poet (optional) — the left end of the composer's line.</summary>
    public string? Poet { get; init; }

    /// <summary>The fenced texts the score prints: the Markdown under the title and the
    /// Markdown after the last system (docs/markdown-text-design.md).</summary>
    public ScoreTexts Texts { get; init; }

    /// <summary>The arranger and the copyright line (owner's decision 2026-11-13). Never
    /// null: a score with neither carries <c>HeaderLines.None</c>.</summary>
    public HeaderLines HeaderLines { get; init; } = HeaderLines.None;

    /// <summary>The header's instrument line (optional) — the centre of the poet / composer
    /// row (LilyPond's bookTitleMarkup places <c>header:instrument</c> there): "Capo 3" for a
    /// score whose layout writes a capo (2026-09-29).</summary>
    public string? Instrument { get; init; }

    /// <summary>
    /// Which face each kind of non-music text is drawn in, from the <c>font</c> header
    /// directive. Never null — a score without one carries
    /// <see cref="Rendering.TextFontPlan.Default"/>.
    /// </summary>
    public Rendering.TextFontPlan Fonts { get; init; } = Rendering.TextFontPlan.Default;

    /// <summary>
    /// The page's dimensions, from the <c>paper { }</c> header directive. Never null,
    /// the same convention as <see cref="Fonts"/> — a score without one carries
    /// <c>LayoutOptions.Default</c>, so <c>new LayoutEngine(score.Paper)</c> is always
    /// the right construction and a book with no directive lays out exactly as before.
    /// </summary>
    internal Layout.LayoutOptions Paper { get; init; } = Layout.LayoutOptions.Default;

    /// <summary>
    /// The score-wide display switches from the <c>layout { }</c> block — the label-and-
    /// tempo arrangement, the bar-number policy. Never null, the <see cref="Paper"/>
    /// convention: a score without one carries <c>LayoutPlan.Default</c>. Resolved by the
    /// collector from the score's own reference or the file's unnamed block
    /// (Semantics.LayoutPlanReader); the mark engraver, the bar-number engraver and the
    /// outside-staff pass read it, and IncrementalCompiler sheds its caches when it
    /// changes, as it does for <see cref="Paper"/>.
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT named <c>Layout</c>: this type sits under <c>LilySharp.Core.Svg</c>, where
    /// <c>Layout</c> is the NAMESPACE <see cref="Paper"/>'s own type is reached through, and
    /// a member of that name shadows it inside the class (CS0236).
    /// </remarks>
    public Semantics.LayoutPlan LayoutPlan { get; init; } = Semantics.LayoutPlan.Default;

    /// <summary>
    /// <c>markTempo beside</c>: a boxed section label stands at the line-start edge with the
    /// bar's tempo mark to its right on one line (the chart's arrangement), instead of the
    /// stacked default that is LilyPond's — <see cref="LayoutPlan"/>'s bit, named for its
    /// readers (Semantics.MarkArrangement).
    /// </summary>
    public bool MarksBeside => LayoutPlan.MarksBeside;

    /// <summary>
    /// The text measurements this score's <see cref="Fonts"/> imply — what the LAYOUT asks,
    /// in the same words the drawing asks (<c>role</c> and <c>style</c>).
    /// </summary>
    /// <remarks>
    /// ⚠️ THE LAYOUT USED NOT TO HAVE THIS AT ALL, and that is why a named face was drawn
    /// but not measured: <see cref="Fonts"/> reached the DRAWING context only
    /// (<c>SharedRenderer</c> sets <c>doc.Fonts</c>), while every measurement in
    /// <c>Svg/Layout</c> went to a static keyed by family alone. Hanging the metrics on the
    /// score is what lets the two agree, because the layout already carries the score
    /// everywhere it measures.
    /// <para>
    /// Built once per score and shared: <see cref="Rendering.ScoreTextMetrics"/> caches its
    /// (role, style) resolutions, and rebuilding it per call would ask the font manager per
    /// drawn string.
    /// </para>
    /// </remarks>
    public Rendering.ScoreTextMetrics TextMetrics =>
        _textMetrics ??= Fonts.IsDefault
            ? Rendering.ScoreTextMetrics.Bundled
            : new Rendering.ScoreTextMetrics(Fonts);

    private Rendering.ScoreTextMetrics? _textMetrics;

    /// <summary>Lyrics in the score.</summary>
    public ImmutableArray<LyricItem> Lyrics { get; }

    /// <summary>
    /// The melody each lyrics row sings when the score shows NO staff of that part, by the
    /// row's staff index: the part sung and its measures as the row's syllables were placed on them
    /// (<c>MeasureCollector.CollectMelodyFor</c> — the row is the lyric line of a melody the
    /// score does not engrave). The page draws none of it; the files read it to put each
    /// syllable on its note (<c>Svg.Collector.SungSyllables</c>), so the preview sings the part
    /// (owner's decision 2026-11-09, docs/singing-design.md §3). Empty for every other row.
    /// </summary>
    internal ImmutableDictionary<int, (string Part, ImmutableArray<Measure> Measures)> RowMelodies { get; init; }
        = ImmutableDictionary<int, (string Part, ImmutableArray<Measure> Measures)>.Empty;

    /// <summary>
    /// The notes the words HOLD a syllable over, placed as <see cref="Lyrics"/> are, each an item with
    /// no text: the note of a <c>_</c> or a detached <c>~</c> after a syllable, and the busy notes
    /// a slur or tie runs on after either. The page draws none of them; the files read them, as a
    /// voice sings a note with no syllable only where it is held (<c>Svg.Collector.SungSyllables</c>,
    /// owner's decision 2026-12-01: to hold a vowel, write <c>_</c>).
    /// </summary>
    internal ImmutableArray<LyricItem> HeldLyrics { get; init; } = ImmutableArray<LyricItem>.Empty;

    /// <summary>Music marks (segno, coda, fine, D.S., etc.). Init: a one-staff score takes the key's
    /// words after it is wrapped (MeasureCollector.WithKeyNames).</summary>
    public ImmutableArray<MusicMarkItem> MusicMarks { get; init; }

    /// <summary>Custom text annotations.</summary>
    public ImmutableArray<CustomTextItem> CustomTexts { get; }

    /// <summary>Volta brackets (first/second ending).</summary>
    public ImmutableArray<VoltaBracketItem> VoltaBrackets { get; }

    /// <summary>Tuplet brackets.</summary>
    public ImmutableArray<TupletBracketItem> TupletBrackets { get; }

    /// <summary>Dynamic markings.</summary>
    public ImmutableArray<DynamicItem> Dynamics { get; }

    /// <summary>Articulation marks.</summary>
    /// <remarks>Init-settable for the layout's one rewrite of them, once the lines are broken
    /// (<c>LayoutEngine.ItemDiagramsAtChanges</c>).</remarks>
    public ImmutableArray<ArticulationItem> Articulations { get; init; }

    /// <summary>Grace notes.</summary>
    public ImmutableArray<GraceNoteItem> GraceNotes { get; }

    /// <summary>Arpeggio markings.</summary>
    public ImmutableArray<ArpeggioItem> Arpeggios { get; }

    /// <summary>Figured bass annotations.</summary>
    public ImmutableArray<FiguredBassItem> FiguredBasses { get; }

    /// <summary>Chord name symbols.</summary>
    /// <remarks>Init-settable as <see cref="Articulations"/> is (<c>LayoutEngine.ItemDiagramsAtChanges</c>).</remarks>
    public ImmutableArray<ChordNameItem> ChordNames { get; init; }

    /// <summary>Percent repeat markers.</summary>
    public ImmutableArray<PercentRepeatItem> PercentRepeats { get; }

    /// <summary>Cross-staff note assignments for grand staff rendering.</summary>
    public ImmutableArray<CrossStaffItem> CrossStaffItems { get; }

    /// <summary>Grob property overrides.</summary>
    public ImmutableArray<GrobOverride> GrobOverrides { get; }

    /// <summary>Grob property reverts.</summary>
    public ImmutableArray<GrobRevert> GrobReverts { get; }

    /// <summary>Trill spanners (tr + wavy line).</summary>
    public ImmutableArray<TrillSpannerItem> TrillSpanners { get; }

    /// <summary>Source offsets of the header grobs (title/composer/time/key) so the
    /// SVG can tag them with data-pos and the preview can click-to-jump.</summary>
    public HeaderPositions Header { get; }

    /// <summary>Whether this score has a grand staff.</summary>
    public bool HasGrandStaff => StaffGroups.Any(g => g.IsGrandStaff);

    /// <summary>Whether this score has multiple staff groups.</summary>
    public bool IsMultiStaff => StaffGroups.Length > 1 || HasGrandStaff;

    /// <summary>True when EVERY rendered staff is a tab staff — no notation staff draws a
    /// key signature. An all-tab score reclaims the reserved key-signature prefix width
    /// (there is no notation staff to align against), so its notes spread into it.</summary>
    /// <remarks>
    /// ⚠️ THE KEY QUESTION ONLY. It used to gate the METER too, which was the same answer
    /// while a tab staff engraved neither; it is not. ly/property-init.ly:825-826 is the first
    /// revert in tabFullNotation, above its no-stem-extend one, and it undoes the blanking at
    /// ly/engraver-init.ly:1219-1220, five lines under that block's \remove Key_engraver —
    /// which itself has no revert anywhere. The meter
    /// asks <c>SpacingRules.AnyStaffEngravesTime</c>, which reads
    /// <see cref="Staff.TabNumbersOnly"/> per staff.
    /// </remarks>
    public bool AllStavesTab => StaffGroups.Length > 0
        && StaffGroups.All(g => g.Staves.Length > 0 && g.Staves.All(s => s.IsTab));

    /// <summary>The leading key signature actually engraved at each system head: the
    /// score key normally, but C major (nothing) for an all-tab score — tab never prints
    /// a key signature, so its reserved prefix width is reclaimed. The full record, so a
    /// custom (non-traditional) signature keeps its glyphs in the reservation.</summary>
    public KeySignature LeadingKey => AllStavesTab ? KeySignature.CMajor : KeySignature;

    /// <summary>Total number of individual staves.</summary>
    public int TotalStaffCount => StaffGroups.Sum(g => g.StaffCount);

    /// <summary>Whether any staff carries more than one voice (polyphony).
    /// NOTE: this no longer gates incremental reuse — both the content key
    /// (MeasureContentKey.Compute) and the spring gate
    /// (SystemBreaker.ComputeMultiStaffSpringData) fold every voice, so a
    /// secondary-voice edit is localized like any other.</summary>
    public bool HasSecondaryVoices => EnumerateStaves().Any(s => s.Staff.Voices.Length > 1);

    /// <summary>Creates a multi-staff score from its staff groups and score-level tables.</summary>
    public MultiStaffScore(
        ImmutableArray<StaffGroup> staffGroups,
        TimeSignature timeSignature,
        KeySignature keySignature,
        int? tempo = null,
        string? title = null,
        string? composer = null,
        ImmutableArray<LyricItem>? lyrics = null,
        ImmutableArray<MusicMarkItem>? musicMarks = null,
        ImmutableArray<CustomTextItem>? customTexts = null,
        ImmutableArray<VoltaBracketItem>? voltaBrackets = null,
        ImmutableArray<TupletBracketItem>? tupletBrackets = null,
        ImmutableArray<DynamicItem>? dynamics = null,
        ImmutableArray<ArticulationItem>? articulations = null,
        ImmutableArray<GraceNoteItem>? graceNotes = null,
        ImmutableArray<ArpeggioItem>? arpeggios = null,
        ImmutableArray<FiguredBassItem>? figuredBasses = null,
        ImmutableArray<ChordNameItem>? chordNames = null,
        ImmutableArray<PercentRepeatItem>? percentRepeats = null,
        ImmutableArray<CrossStaffItem>? crossStaffItems = null,
        ImmutableArray<GrobOverride>? grobOverrides = null,
        ImmutableArray<GrobRevert>? grobReverts = null,
        ImmutableArray<TrillSpannerItem>? trillSpanners = null,
        HeaderPositions header = default,
        int swingSubdivision = 0)
    {
        if (staffGroups.Length == 0)
            throw new ArgumentException("Score must have at least one staff group", nameof(staffGroups));

        StaffGroups = staffGroups;
        TimeSignature = timeSignature;
        KeySignature = keySignature;
        Tempo = tempo;
        SwingSubdivision = swingSubdivision;
        Title = title;
        Composer = composer;
        Lyrics = lyrics ?? ImmutableArray<LyricItem>.Empty;
        MusicMarks = musicMarks ?? ImmutableArray<MusicMarkItem>.Empty;
        CustomTexts = customTexts ?? ImmutableArray<CustomTextItem>.Empty;
        VoltaBrackets = voltaBrackets ?? ImmutableArray<VoltaBracketItem>.Empty;
        TupletBrackets = tupletBrackets ?? ImmutableArray<TupletBracketItem>.Empty;
        Dynamics = dynamics ?? ImmutableArray<DynamicItem>.Empty;
        Articulations = articulations ?? ImmutableArray<ArticulationItem>.Empty;
        GraceNotes = graceNotes ?? ImmutableArray<GraceNoteItem>.Empty;
        Arpeggios = arpeggios ?? ImmutableArray<ArpeggioItem>.Empty;
        FiguredBasses = figuredBasses ?? ImmutableArray<FiguredBassItem>.Empty;
        ChordNames = chordNames ?? ImmutableArray<ChordNameItem>.Empty;
        PercentRepeats = percentRepeats ?? ImmutableArray<PercentRepeatItem>.Empty;
        CrossStaffItems = crossStaffItems ?? ImmutableArray<CrossStaffItem>.Empty;
        GrobOverrides = grobOverrides ?? ImmutableArray<GrobOverride>.Empty;
        GrobReverts = grobReverts ?? ImmutableArray<GrobRevert>.Empty;
        TrillSpanners = trillSpanners ?? ImmutableArray<TrillSpannerItem>.Empty;
        Header = header;
    }

    /// <summary>
    /// Creates a MultiStaffScore from a single-voice Score (for backward compatibility).
    /// </summary>
    public static MultiStaffScore FromScore(Score score, string? instrumentName = null, int lines = 5,
        PedalStyle pedalStyle = PedalStyle.Bracket, string? shortInstrumentName = null)
    {
        var clef = Staff.ParseClef(score.Clef);
        // Preserve ALL voices (polyphony), not just the primary, so the renderer
        // can draw every voice. (Voice collision offsets in the multi-staff layout
        // path remain a separate refinement.)
        // The one staff a solo score has IS the one the score's clef declaration set, so it
        // carries that offset. ⚠️ Needed because the renderer reads the clef's data-pos off
        // the STAFF now (a multi-staff score's staves each have their own); without this the
        // wrap left it 0 and a solo score's clef — the one case that always worked — would
        // have lost its tag.
        var staff = Staff.Create(clef, score.Voices, instrumentName)
            with { Lines = lines, PedalStyle = pedalStyle, ClefPosition = score.Header.Clef, ShortInstrumentName = shortInstrumentName };
        var staffGroup = StaffGroup.CreateSingle(staff);

        return new MultiStaffScore(
            ImmutableArray.Create(staffGroup),
            score.TimeSignature,
            score.KeySignature,
            score.Tempo,
            score.Title,
            score.Composer,
            score.Lyrics,
            score.MusicMarks,
            score.CustomTexts,
            score.VoltaBrackets,
            score.TupletBrackets,
            score.Dynamics,
            score.Articulations,
            score.GraceNotes,
            // Arpeggios were dropped here (skipped between GraceNotes and the named
            // figuredBasses below), so a SINGLE-staff score — which always renders
            // through FromScore — never showed any arpeggio. Multi-staff scores build
            // MultiStaffScore directly with per-staff arpeggios, which masked this.
            arpeggios: score.Arpeggios,
            figuredBasses: score.FiguredBasses,
            chordNames: score.ChordNames,
            percentRepeats: score.PercentRepeats,
            crossStaffItems: score.CrossStaffItems,
            grobOverrides: score.GrobOverrides,
            grobReverts: score.GrobReverts,
            trillSpanners: score.TrillSpanners,
            header: score.Header,
            swingSubdivision: score.SwingSubdivision)
        {
            TempoText = score.TempoText,
            TempoBeatUnit = score.TempoBeatUnit,
            TempoDots = score.TempoDots,
            TempoApprox = score.TempoApprox,
            Subtitle = score.Subtitle,
            Poet = score.Poet,
            Texts = score.Texts,
            HeaderLines = score.HeaderLines,
            Instrument = score.Instrument,
            Fonts = score.Fonts,
            Paper = score.Paper,
            // The wrap a SINGLE-staff score always takes: a score-global bit left out here
            // is silently the default on every solo book (measured 2026-09-09 — the first
            // draft of `markTempo beside` reached the multi-staff path only).
            LayoutPlan = score.LayoutPlan,
        };
    }

    /// <summary>
    /// The first staff that actually carries musical content (a non-empty primary
    /// voice), skipping content-less rows such as chord rows. For a normal score
    /// this is exactly <c>StaffGroups[0].PrimaryStaff</c>, so existing behaviour is
    /// unchanged; it only differs when a chord row precedes the music in the score
    /// order, where it keeps the measure structure driven by the real staff.
    /// </summary>
    public Staff PrimaryContentStaff => PrimaryContentStaffWithIndex().Staff;

    /// <summary>
    /// <see cref="PrimaryContentStaff"/> together with its GLOBAL staff index — the index
    /// <see cref="EnumerateStaves"/> hands out, and the one every per-staff table
    /// (dynamics, tuplet brackets, articulations) is keyed by.
    /// </summary>
    /// <remarks>
    /// ONE HOME ON PURPOSE (HANDOFF §5.2.1②): a caller that needs the index used to have to
    /// re-derive it, and a second spelling of "which staff is the primary one" would drift
    /// from this one silently — the caller would then filter a per-staff table by the WRONG
    /// staff and get a plausible answer for the wrong music.
    /// </remarks>
    public (Staff Staff, int Index) PrimaryContentStaffWithIndex()
    {
        // Skip ossias too: an ossia stacks ABOVE the staff it decorates, so
        // it can be the FIRST staff — but its stream is mostly rests and it
        // carries no break marks, so letting it drive line breaking (or the
        // measure count) would ignore the real music's `break`s.
        foreach (var (_, staff, index) in EnumerateStaves())
            if (!staff.IsTextRow && !staff.IsOssia && staff.PrimaryVoice.Measures.Length > 0)
                return (staff, index);
        foreach (var (_, staff, index) in EnumerateStaves())
            if (!staff.IsTextRow && staff.PrimaryVoice.Measures.Length > 0)
                return (staff, index);
        return (StaffGroups[0].PrimaryStaff, 0);
    }

    /// <summary>Number of measures (from the first content staff).</summary>
    public int MeasureCount => PrimaryContentStaff.MeasureCount;

    /// <summary>
    /// True when the rows space the bars: a lead sheet (<see cref="IsLeadSheet"/>), or a score
    /// of rows whose only staff is the automatic one-line staff
    /// (<see cref="Collector.RenderSpecParser.AutoStaffPart"/>, docs/row-staff-design.md) — its
    /// bars are spacers, so the words and the chords size each bar as on a lead sheet, each word
    /// inside its bar. Not <see cref="IsLeadSheet"/> itself: that also draws the grid's bar lines
    /// on a row, which the staff draws here.
    /// </summary>
    public bool RowsSpaceTheGrid
    {
        get
        {
            bool any = false;
            foreach (var (_, staff, _) in EnumerateStaves())
            {
                any = true;
                if (!staff.IsTextRow && !Collector.RenderSpecParser.IsAutoStaff(staff.PrimaryVoice.Name)
                    && !CarriesNoMusic(staff))
                    return false;
            }
            return any;
        }
    }

    /// <summary>
    /// A staff whose part has no music (<c>part l { }</c> + <c>staff l as lines 1</c> beside the
    /// rows): its bars are the rows' spacers (MeasureCollector.GiveBlankStavesTheRowsBars), as
    /// the automatic staff's are, so the rows space it the same way — else a lyrics row under it
    /// had no column to stand on and was not drawn (HANDOFF §1.1 session 1281, Lab p1281/row/tempo2.png).
    /// </summary>
    internal static bool CarriesNoMusic(Staff staff)
    {
        foreach (var voice in staff.Voices)
            foreach (var measure in voice.Measures)
                foreach (var item in measure.Items)
                    if (item is not (RestItem { IsSpacer: true } or TimeSignatureChangeItem or KeySignatureChangeItem))
                        return false;
        return true;
    }

    /// <summary>
    /// True when every row is a text row (lyrics and/or chords) and there is no
    /// notation staff — a lead-sheet score. Such a score draws a measure grid on
    /// its top text row and spaces each bar by its densest (lyric) row rather than
    /// the coarse chord durations.
    /// </summary>
    public bool IsLeadSheet
    {
        get
        {
            bool any = false;
            foreach (var (_, staff, _) in EnumerateStaves())
            {
                any = true;
                if (!staff.IsTextRow)
                    return false;
            }
            return any;
        }
    }

    /// <summary>
    /// The global staff index of the row that carries a lead sheet's measure grid — the
    /// barlines, including the one that OPENS each system at its left edge. −1 when the
    /// score is not a lead sheet (a real staff draws its own barlines and the text rows
    /// stay bare).
    /// </summary>
    /// <remarks>
    /// The grid goes on the top row unless the sheet has BOTH a chord row and a lyric row:
    /// then the barlines read best inside the LYRIC line (the words carry the phrase; chord
    /// names flow un-fenced above), so the grid moves to the first lyric row.
    /// <para>
    /// ⚠️ ONE HOME, AND IT IS NOT ONLY THE RENDERER'S QUESTION ANY MORE. This lived inside
    /// <c>SharedRenderer.DrawSystem</c> as a local until 2026-08-24, when the bar-number
    /// anchor started needing the same answer: the grid row is the only row whose ink
    /// reaches a line-start bar number's column, because it is the only one that draws
    /// anything at the system's left edge. Two spellings of that choice would be
    /// HANDOFF 5.2.1② with the number landing on a different row from the barlines the
    /// moment either moved.
    /// </para>
    /// <para>
    /// LILYPOND-REF: lily/staff-grouper-interface.cc <c>Staff_grouper_interface::get_extremal_staff</c>
    /// — the row a bar number hangs on is the furthest one in the number's direction whose
    /// X extent overlaps the number's own, and LilyPond tests neither <c>is_spaceable</c>
    /// nor for a StaffSymbol. In an ordinary lead sheet a staff wins only because a
    /// StaffSymbol spans the system from x≈0; here the grid row's opening barline is what
    /// does. See <c>BarNumberEngraver.AnchorRow</c>.
    /// </para>
    /// </remarks>
    public int GridBarlineRowIndex
    {
        get
        {
            if (!IsLeadSheet)
                return -1;
            var lyricRowIndices = Lyrics
                .Where(l => l.IsLyricsRow).Select(l => l.StaffIndex).ToHashSet();
            bool hasChordRow = EnumerateStaves().Any(t =>
                t.Staff.IsTextRow && !lyricRowIndices.Contains(t.GlobalStaffIndex));
            return hasChordRow && lyricRowIndices.Count > 0 ? lyricRowIndices.Min() : 0;
        }
    }

    /// <summary>
    /// Whether the row at <paramref name="staffIndex"/> draws the lead sheet's bar lines.
    /// <see cref="GridBarlineRowIndex"/>'s row always; on a CHORDS-ONLY grid every chords
    /// row besides it — each row is a cell of its own (owner's report 2026-11-01: a second
    /// <c>chords prog as roman</c> row under the first stood bare). The meter, the bar number
    /// and a Score-level mark keep the first grid row.
    /// </summary>
    public bool IsGridBarlineRow(int staffIndex)
    {
        int first = GridBarlineRowIndex;
        if (first < 0)
            return false;
        if (staffIndex == first)
            return true;
        if (Lyrics.Any(l => l.IsLyricsRow))
            return false;
        foreach (var (_, staff, idx) in EnumerateStaves())
            if (idx == staffIndex)
                return staff.IsTextRow && !staff.IsLyricsTextRow;
        return false;
    }

    /// <summary>Gets all voices across all staves.</summary>
    public IEnumerable<Voice> AllVoices
    {
        get
        {
            foreach (var group in StaffGroups)
            foreach (var staff in group.Staves)
            foreach (var voice in staff.Voices)
                yield return voice;
        }
    }

    /// <summary>
    /// Iterates over all staves with their group context. The yielded
    /// <c>GlobalStaffIndex</c> is the score-wide staff index used by
    /// <c>StaffLayout.StaffIndex</c> and <c>FindStaffYInSystem</c>; it
    /// continues across <see cref="StaffGroups"/> boundaries.
    /// </summary>
    /// <remarks>
    /// ⚠️ The return type is a struct, NOT the interface, and for the reason spelled out on
    /// <see cref="Syntax.ChildNodeList"/>: this used to be a <c>yield return</c> method, so
    /// every caller built an 88-byte state machine on the CALL. MEASURED (session 445, the
    /// reader's corpus): the walks that read this cost 29,000 B/keystroke between them, and
    /// the score of a lead sheet has ONE staff in it.
    /// </remarks>
    public StaffWalk EnumerateStaves() => new(this);
}

/// <summary>
/// The walk <see cref="MultiStaffScore.EnumerateStaves"/> hands out: every staff of every
/// group, with its group and its score-wide index. Walking it with <c>foreach</c> allocates
/// nothing; handing it out as an <see cref="IEnumerable{T}"/> (LINQ, or a parameter declared
/// as the interface) boxes it once.
/// </summary>
public readonly struct StaffWalk : IEnumerable<(StaffGroup Group, Staff Staff, int GlobalStaffIndex)>
{
    private readonly MultiStaffScore? _score;

    internal StaffWalk(MultiStaffScore score) => _score = score;

    /// <summary>The walk. <c>foreach</c> binds here, and allocates nothing.</summary>
    public Enumerator GetEnumerator() => new(_score);

    IEnumerator<(StaffGroup Group, Staff Staff, int GlobalStaffIndex)>
        IEnumerable<(StaffGroup Group, Staff Staff, int GlobalStaffIndex)>.GetEnumerator()
        => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Walks the groups in order, and each group's staves in order.</summary>
    public struct Enumerator : IEnumerator<(StaffGroup Group, Staff Staff, int GlobalStaffIndex)>
    {
        private readonly MultiStaffScore? _score;
        private int _group;
        private int _staff;
        private int _global;
        private (StaffGroup Group, Staff Staff, int GlobalStaffIndex) _current;

        internal Enumerator(MultiStaffScore? score)
        {
            _score = score;
            _group = 0;
            _staff = 0;
            _global = 0;
            _current = default;
        }

        /// <summary>The staff the walk is standing on, with its group and score-wide index.</summary>
        public readonly (StaffGroup Group, Staff Staff, int GlobalStaffIndex) Current => _current;

        readonly object IEnumerator.Current => _current;

        /// <summary>Advances to the next staff, crossing group boundaries without
        /// restarting the score-wide index.</summary>
        /// <returns><c>false</c> once the last group's last staff has been handed out.</returns>
        public bool MoveNext()
        {
            if (_score is null)
                return false;
            var groups = _score.StaffGroups;
            while (_group < groups.Length)
            {
                var group = groups[_group];
                if (_staff < group.Staves.Length)
                {
                    _current = (group, group.Staves[_staff], _global);
                    _staff++;
                    _global++;
                    return true;
                }
                _group++;
                _staff = 0;
            }
            _current = default;
            return false;
        }

        /// <summary>Returns the walk to the first staff of the first group.</summary>
        public void Reset()
        {
            _group = 0;
            _staff = 0;
            _global = 0;
            _current = default;
        }

        /// <summary>Nothing is held, so nothing is released.</summary>
        public readonly void Dispose()
        {
        }
    }
}