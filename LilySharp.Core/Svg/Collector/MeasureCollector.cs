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
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Syntax.InternalSyntax;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Collects measures from a syntax tree.
/// </summary>
public sealed partial class MeasureCollector
{
    // Section-tracking state grouped into one owner: section declarations by name,
    // by-part cells `part X { section A { … } }` -> (A,X), the first/all
    // expanded-measure starts per section (lyric/chord rows align to them; a
    // reprise like "A2" replays under every start), and rows-only section labels.
    // See SectionState.
    private readonly SectionState _sectionState = new();
    private readonly Dictionary<string, SyntaxNode> _variables = new();
    private FormDeclarationSyntax? _form;
    // A top-level partial N (a GlobalSetting, like time/key): the pickup is a
    // fact of the piece, so it arms EVERY voice's first measure. In-music
    // partial still works per voice (and mid-piece).
    private Semantics.Fraction? _filePartial;
    private string? _voiceName;
    private SyntaxNode? _root;

    /// <summary>
    /// The place of the part being collected among the parts of a <c>condensedStaff</c>
    /// (1-based) when it is a LATER one, and the staff slot its first voice takes; 0 for a
    /// part on a staff of its own and for a shared staff's first part, whose slots are their
    /// voice numbers already. The collect-time half of
    /// <see cref="VoiceDefaults.DirectionNumber"/>, which reads the same two numbers off the
    /// built voices (<see cref="Voice.SharedPartNumber"/>) — see <see cref="DirectionNumberHere"/>.
    /// </summary>
    private int _sharedPartNumber;
    private int _sharedPartFirstVoice;

    /// <summary>
    /// The voice number whose props the music being walked carries — what
    /// <see cref="VoiceDefaults.DirectionNumber"/> answers once the staff is built, asked
    /// while it is being collected: the cursor's slot plus one, except in a
    /// <c>condensedStaff</c>'s later part, whose first voice is the PART's number outside a
    /// <c>voice { } { }</c> span and voice one of the span inside it, and whose later voices
    /// count from the part's first.
    /// </summary>
    /// <remarks>
    /// Until grammar evaluation 4 (2026-11-13) the grace's stem direction read the slot: a
    /// divisi anywhere in the soprano made the alto slot 2, "voice three", and every grace of
    /// the alto pointed UP for the whole piece (Lab eval4/fixB2 i6-divisi against i6-plain).
    /// LILYPOND-REF: scm/music-functions.scm voicify-list — every list is numbered from one.
    /// </remarks>
    private int DirectionNumberHere()
    {
        if (_sharedPartNumber == 0)
            return _v.Cursor.VoiceIndex + 1;
        int within = _v.Cursor.VoiceIndex - _sharedPartFirstVoice;
        return within > 0 ? within + 1 : _v.Cursor.VoiceScope != null ? 1 : _sharedPartNumber;
    }

    /// <summary>
    /// The staff being collected carries lyrics directly under it (a verse folded into
    /// <see cref="StaffSpec.WithLyrics"/>), so its dynamics and hairpins stand above it unless
    /// written otherwise (<see cref="DynamicSideAbove"/>).
    /// </summary>
    /// <remarks>LILYSHARP-OWN (owner's decision 2026-11-11, docs/dynamics-above-lyrics-design.md
    /// D1): LilyPond's own default is below on every staff; a vocal staff takes its
    /// <c>\dynamicUp</c> (ly/property-init.ly:338-341), which a score writes by hand there.</remarks>
    private bool _staffDynamicsUp;

    /// <summary>
    /// A per-score transpose (from <c>score Bb transpose d { ... }</c>) composed on
    /// top of each part's own transpose. Set by the render pipeline before collecting.
    /// </summary>
    public (int step, int alt, int oct)? ScoreTranspose { get; set; }

    /// <summary>
    /// <c>score … pitch concert { … }</c> (true) / <c>pitch written</c> (false): how this score
    /// prints every chromatically transposing part; null, each part in its letters' own
    /// convention (RenderSpec.ScoreConcert). Composed onto each part's transpose in
    /// GetPartDefaults, beside the part's own — Semantics.ConcertPitch.OutputShift.
    /// </summary>
    public bool? ScoreConcert { get; set; }

    /// <summary>
    /// <c>staff tp as pitch written|concert</c>: the parts whose staves in this score print by
    /// their own <c>pitch</c>, over <see cref="ScoreConcert"/> (RenderSpec.StaffPitch).
    /// </summary>
    public System.Collections.Immutable.ImmutableDictionary<string, bool>? StaffPitch { get; set; }

    /// <summary>How this score prints <paramref name="partName"/>: its staff's own
    /// <c>pitch</c>, else the score's — Semantics.ConcertPitch.PageMode's rule on the spec.</summary>
    private bool? PagePitchOf(string partName)
        => StaffPitch?.TryGetValue(partName, out bool own) == true ? own : ScoreConcert;

    /// <summary>
    /// The <c>title</c> / <c>composer</c> the score being collected states for itself
    /// (<c>score sub { title "Violin I" … }</c>). Set by the render pipeline before
    /// collecting, and applied by <see cref="CollectDefinitions"/> after the file-level
    /// walk — so a score that restates nothing inherits the file's header.
    /// </summary>
    public ImmutableArray<MetadataDeclarationSyntax> HeaderOverrides { get; set; }

    /// <summary>
    /// The fenced texts the score wrote in its own block (docs/markdown-text-design.md),
    /// applied by <see cref="CollectDefinitions"/> after the file-level walk — the road of
    /// <see cref="HeaderOverrides"/> — each replacing the file's text for the same place.
    /// </summary>
    public ImmutableArray<MarkdownTextSyntax> TextOverrides { get; set; }

    /// <summary>
    /// The score's <c>fonts NAME [{ … }]</c> reference, when it wrote one. Set by the
    /// render pipeline before collecting, resolved by <see cref="CollectDefinitions"/>
    /// after the file-level walk — the same road as <see cref="HeaderOverrides"/> — so
    /// a score that references nothing inherits the file's unnamed default.
    /// </summary>
    public FontDeclarationSyntax? FontsOverride { get; set; }

    /// <summary>The score's <c>paper NAME [{ … }]</c> reference, same contract as
    /// <see cref="FontsOverride"/>.</summary>
    public PaperDeclarationSyntax? PaperOverride { get; set; }

    /// <summary>The paper a book lays out on when it writes no <c>paper { }</c>, and the
    /// base a written one overlays: <see cref="Layout.LayoutOptions.Default"/>, or
    /// <see cref="Layout.LayoutOptions.Snippet"/> for a Markdown fence (SvgGenerator
    /// sets it from the render options). Read once by <see cref="CollectDefinitions"/>.</summary>
    internal Layout.LayoutOptions PaperBase { get; init; } = Layout.LayoutOptions.Default;

    /// <summary>The caller's paper values (<c>lysc … --set</c>), laid over everything the file
    /// says — its <c>paper { }</c> and the score's <c>paper NAME</c>. Null: none.</summary>
    internal Semantics.PaperOverrides? PaperOverrides { get; init; }

    /// <summary>The score's <c>layout NAME [{ … }]</c> reference, same contract as
    /// <see cref="PaperOverride"/> — resolved by <see cref="CollectDefinitions"/> into
    /// <c>MetadataState.LayoutPlan</c> (Semantics.LayoutPlanReader).</summary>
    public LayoutDeclarationSyntax? LayoutOverride { get; set; }

    /// <summary>
    /// The voice state (docs/moment-walk-design.md §7, V): everything the walk owns per voice,
    /// in ONE object — the primary's for the whole collect, and inside a span the running
    /// branch's, which the span's driver points this at (stage ⑤b; <see cref="BranchState"/>).
    /// </summary>
    private BranchState _v = new();
    // Dynamic markings
    private readonly List<DynamicItem> _dynamics = new();

    // The walk's POSITION — where the collect currently stands. One struct, so a
    // scope that must save and restore the whole position (a parallel span's
    // sub-voice walk) cannot forget a coordinate when one is added: the
    // 2026-08-26 review named these four a hidden coupling spread over
    // CollectMultiStaff, BuildExtraVoiceTracks' manual save/restore and
    // ProcessMusicNode, and this is that bundling — mechanical on purpose (every
    // reader keeps its meaning; only the spelling moved from four fields to one).
    // Three since session 971: the fourth, MetadataMeasureOffset (the span's bar, which the
    // walk added at every side table a sub-voice keyed by bar), is the sub-voice builder's
    // MeasureIndexBase now — the builder counts its bars from the span's bar itself.
    internal struct CollectionCursor
    {
        // Global staff index currently being collected (multi-staff). Stamped onto
        // each dynamic so layout positions it under its own staff. 0 for the single-
        // staff/single-Score paths.
        public int StaffIndex;
        // Voice index (within the current staff) being collected. Stamped onto each
        // tuplet bracket so auto-beaming applies a tuplet's boundary only to its OWN
        // voice (a lower voice's eighths must not break at an upper voice's triplet).
        // 0 = primary voice; the parallel sub-voices set it in BuildExtraVoiceTracks.
        public int VoiceIndex;
        // The render voice number (1-based) when the walk is INSIDE a `voice {}` block, so an
        // override there scopes to that voice; null in the main stream (staff-scoped). Set
        // around each parallel sub-voice's processing (voice 0 in ProcessMusicNode, the extras
        // in BuildExtraVoiceTracks).
        public int? VoiceScope;
    }

    // (A CursorScope used to save and restore the cursor around each sequential sub-walk of a
    // span's extra voice; since session 970 the cursor is one field of the voice state the
    // span's driver swaps at every switch — BranchState, MeasureCollector.Clock.cs.)
    // Articulation marks
    private readonly List<ArticulationItem> _articulations = new();
    // Grace notes
    private readonly List<GraceNoteItem> _graceNotes = new();
    // Lyrics (note-bound lines + independent rows) — collected by a dedicated
    // collaborator that owns the item list and the overflow warnings.
    private readonly LyricsCollector _lyricsCollector = new();
    // Names bound to an independent lyrics ROW (`lyrics name` score row). The
    // note-bound pass skips these — they are collected as rows instead.
    private HashSet<string> _lyricsRowNames = new();

    /// <summary>A lyrics row's entry in the staff-voice table: the track's name, and for its
    /// later rows a name no track can have. One track on two rows is two voices, each with its
    /// own melody's moments in the spacing.</summary>
    private static string RowKey(string track, int occurrence)
        => occurrence == 0 ? track : track + "\u0001" + occurrence;
    // Named voices (voice sop { … }) → (voice index, measure track), so a
    // `lyrics sop { … }` block aligns to THAT voice's notes (and its index drives
    // timing-based X for non-primary voices) instead of the default first voice.
    private readonly Dictionary<string, (int Index, List<Measure> Measures)> _voiceMeasuresByName = new();
    // Music marks (segno, coda, fine, D.S., D.C., etc.)
    private readonly List<MusicMarkItem> _musicMarks = new();
    // O(1) probe over _musicMarks' SourcePositions for the per-mark duplicate check
    // (the statement-node walk asks it once per MusicMarkSyntax, and _musicMarks
    // accumulates ACROSS parts — the linear Any made a mark-heavy multi-part book
    // quadratic; 2026-08-26 review, finding 1-4). Synced lazily in MusicMarkExistsAt
    // rather than beside every Add: _musicMarks is APPEND-ONLY (no Clear/Remove/
    // indexer-write anywhere, Reset() included), and the resume machinery bulk-
    // appends adopted prefix/tail slices through the side-table lists — a lazy
    // catch-up from the last synced count sees those without hooking that path.
    private readonly HashSet<int> _musicMarkPositions = new();
    private int _musicMarkPositionsSynced;

    /// <summary>Whether any collected music mark stands at <paramref name="sourcePosition"/>
    /// — the O(1) spelling of <c>_musicMarks.Any(m =&gt; m.SourcePosition == p)</c>
    /// (see <see cref="_musicMarkPositions"/>).</summary>
    private bool MusicMarkExistsAt(int sourcePosition)
    {
        while (_musicMarkPositionsSynced < _musicMarks.Count)
            _musicMarkPositions.Add(_musicMarks[_musicMarkPositionsSynced++].SourcePosition);
        return _musicMarkPositions.Contains(sourcePosition);
    }
    // Custom text annotations
    private readonly List<CustomTextItem> _customTexts = new();
    // Volta brackets (first/second ending)
    private readonly List<VoltaBracketItem> _voltaBrackets = new();
    // The repeat barlines a ROWS-ONLY score's form writes, by measure index. A score with
    // no staff never runs ProcessForm, so nothing turns its `|: … :|` into a barline on any
    // voice; EnsureSectionStartsForRows records them here and CollectMultiStaff hands them
    // to SynchronizeBarlines as one synthetic voice, the same road HarvestOmittedStructure
    // uses for an undrawn part's bars. Empty for every score that draws a staff.
    private readonly Dictionary<int, (BarlineType Start, BarlineType End)> _rowsOnlyFormBars = new();

    /// <summary>
    /// A rows-only score's form break directives, by the bar they flag (the bar BEFORE the
    /// directive, as <c>MeasureBuilder.ApplyBreak</c> flags the measure just closed) —
    /// written by the rows-only form walk (<c>EnsureSectionStartsForRows</c>) and applied to
    /// the rows' measures by <see cref="FitRowsToMusicBars"/>. A staff's walk writes the same
    /// flags through the builder; a rows-only sheet has no builder, so until session 783 its
    /// form's <c>break</c> / <c>noBreak</c> / <c>pageBreak</c> were silently ignored.
    /// </summary>
    private readonly Dictionary<int, BreakKind> _rowsOnlyFormBreaks = new();
    // Bars in that grid — the synthetic voice's length, so it never claims bars the rows lack.
    private int _rowsOnlyFormGridBars;
    // Parallel-voice spans (<< \\ >>) recorded during the primary (voice-0)
    // walk: the parallel node, the measure index where its content begins, and
    // the elapsed duration WITHIN that measure at the span's opening.
    // Voice 0 flows into the primary stream so measure indices stay continuous;
    // the remaining voices are reconstructed afterwards (BuildMultiVoiceScore).
    // Cleared at the start of each collection.
    // StartOffset places a mid-measure span's extra voices at the span's beat:
    // in `c4 voice { e } { g' }` voice 0 walks c4 then e inline, so e sits on
    // beat 2 for free — the reconstructed { g' } track needs the recorded offset
    // (a leading spacer) or its g' lands on beat 1 against the c4.
    // The Frame is the relative-octave state at the span's OPENING: every voice of the
    // span reads from it, and the music after the span reads from it too. A voice span is
    // simultaneous music, so its branches do not chain into one another and none of them
    // moves the frame — the same rule Lily# already applies inside a CHORD, where every
    // member stacks on the root and `<c e g>` == `<c g e>` (CreateChordItem). Written
    // 2026-08-01 on the user's call; before that voices 2..N restarted at the PART's
    // default octave and voice 0 leaked its last pitch into the music after the span.
    // Duration / Dots are the note-value default at the same opening, carried by the same
    // rule (session 398, HANDOFF §2 R4): until then voices 2..N restarted at a QUARTER
    // (`c8 voice { d e } { f g }` drew f g as crotchets against d e's quavers) and the
    // music after the span carried whatever voice 0 last wrote — the page, the MIDI, the
    // MusicXML and the twin each with its own answer.
    // Meta is the metadata — key, clef, meter — at the same opening. Voices 2..N are walked
    // AFTER the whole primary stream, so without it they read whatever the part ended in:
    // `key e major voice { … } { <a' dis'>2 }` in a book that later returns to D-flat drew
    // voice 2 in D-flat, a ♮ on the a and a ♯ on the dis, and the ♯ ran into voice 1's flag
    // (03-piano-nocturne, 2026-09-26). LilyPond prints neither.
    // Since session 970 the extra voices are walked WITH the first, on one clock
    // (MeasureCollector.Clock.cs), and what the walk keeps of a span is what its voices
    // PRODUCED: each child's measures, laid into the staff's tracks once the walk is done
    // (BuildExtraVoiceTracks). The frame rule above still holds — every branch opens in the
    // frame, note-value default and metadata the span opened in (BranchState.ForChild).
    private readonly List<SpanTrack> _spanTracks = new();
    // Whether the stream the last builder collected stops off the bar (MeasureBuilder.EndsOffTheBar),
    // read right after a PRIMARY stream's collect; and, on the multi-staff road, the staves whose
    // primary stream does. See DropFinalBarWhereTheMusicStopsOffTheBar.
    private readonly HashSet<string> _offBarVoices = new();
    // Next beam identity handed out by ResolveBeamStemDirections. Runs across every call on
    // this collector so two voices of the same staff cannot be handed the same number.
    private int _nextBeamId;
    // Tuplet brackets
    private readonly List<TupletBracketItem> _tupletBrackets = new();
    // Arpeggio markings
    private readonly List<ArpeggioItem> _arpeggios = new();
    // Resolved-pitch trace (every pitch the relative-octave chain produces, in
    // source order), so `check --pitches` can show the author what each note
    // actually resolved to — the relative chain's otherwise-invisible state.
    private readonly List<PitchTraceEntry> _pitchTrace = new();
    /// <summary>Resolved absolute pitch for each note/chord-member/grace, in
    /// source order (e.g. written <c>c''</c> → <c>C6</c>).</summary>
    public IReadOnlyList<PitchTraceEntry> PitchTrace => _pitchTrace;
    /// <summary>Whether the walk writes <see cref="PitchTrace"/> — on by default; the
    /// renderer's collectors (<see cref="IncrementalCompiler"/>) turn it off and their
    /// nested collects inherit it.</summary>
    /// <remarks>
    /// Every reader of the trace (<c>check --pitches</c>, the LSP's facts, the probes)
    /// collects with a collector of its own, so a render's trace had no reader: one entry
    /// and one formatted string per pitch, rebuilt from empty on every keystroke (session
    /// 500, the type map over the reader's corpus: PitchTraceEntry[] alone 36 KB a
    /// keystroke). The trace is one of the resume side tables
    /// (<see cref="CumulativeSideTables"/>); a recording and the resume that adopts it are
    /// made by collectors of the same setting, so both hold it empty or both hold it.
    /// </remarks>
    internal bool RecordsPitchTrace { get; init; } = true;
    /// <summary>Called with every written pitch's source position and the octave the walk
    /// resolved it to (before the part transpose); its answer is the octave the walk goes on
    /// with. Null — every collect but the octave-mode converter's — leaves the walk alone.
    /// </summary>
    /// <remarks>
    /// The converter (<see cref="Editing.OctaveModeConverter"/>) needs two things only the
    /// walk knows: what each pitch resolved to, and what it WOULD resolve to in the other
    /// mode with the frame the real notes leave behind. The first is a recording hook; the
    /// second is this hook forcing each pitch to its recorded octave, so the frame the next
    /// note reads is the one the converted file will give it. Nested collects inherit it,
    /// as they inherit <see cref="RecordsPitchTrace"/>.
    /// </remarks>
    internal Func<int, int, int>? OctaveOverride { get; init; }
    /// <summary>Called with every written pitch's source position and the sharps of the key it
    /// is WRITTEN in (the part's transposition taken out: the key the writer's letters are of).
    /// Null but for the maker of a singer's part (<see cref="Editing.SingerParts"/>), which
    /// moves each note along that key. Nested collects inherit it.</summary>
    internal Action<int, int>? WrittenKeyObserver { get; init; }
    /// <summary>Called with a <c>chord(…)</c> / <c>diagram(…)</c> item's source position and the
    /// notes it writes there, in the octave numbering <see cref="OctaveOverride"/> sees — which
    /// that hook never sees for them (their octave is the string's, not the writer's). Null but
    /// for the converter that writes such an item out as notes (<see cref="Editing.ShapeChordConverter"/>).
    /// Nested collects inherit it.</summary>
    internal Action<int, ImmutableArray<Music.ShapeNote>>? ShapeNotesObserver { get; init; }
    /// <summary>Lyric lines whose syllable count overflowed their bound notes
    /// (extra syllables dropped). Populated as a side effect of Collect.</summary>
    public IReadOnlyList<LyricSyllableWarning> LyricWarnings => _lyricsCollector.Warnings;
    /// <summary>Sections whose plain lyric verse is fully shadowed by their <c>[N. …]</c>
    /// verses (never rendered). Populated as a side effect of Collect.</summary>
    public IReadOnlyList<ShadowedPlainLyricWarning> LyricShadowedPlainWarnings =>
        _lyricsCollector.ShadowedPlainWarnings;
    // Tablature post-pass (tie-string reconciliation + per-tuning string assignment),
    // extracted as a self-contained collaborator. Its warnings are surfaced below.
    private readonly TabResolver _tabResolver = new();
    /// <summary>Notes that fall outside the tab range (clamped). Populated by the
    /// tab-string resolution during multi-staff collection.</summary>
    public IReadOnlyList<TabRangeWarning> TabRangeWarnings => _tabResolver.RangeWarnings;

    /// <summary>Each tab voice's sounding pitches on its tuning (<see cref="TabFit"/>).</summary>
    public IReadOnlyList<TabFit> TabFits => _tabResolver.Fits;
    /// <summary>Written string numbers that cannot fret their pitch (LYS5003).</summary>
    public IReadOnlyList<TabStringUnplayableWarning> TabStringWarnings => _tabResolver.StringWarnings;
    /// <summary>Chords with two notes written on one string (LYS1063).</summary>
    public IReadOnlyList<TabChordOneStringWarning> TabChordOneStringWarnings => _tabResolver.ChordOneStringWarnings;
    /// <summary>Chord members no free string plays, left out of the tab (LYS5006).</summary>
    public IReadOnlyList<TabNoStringWarning> TabNoStringWarnings => _tabResolver.NoStringWarnings;
    /// <summary>Tied note pairs with conflicting explicit tab string numbers.
    /// Populated as a side effect of Collect.</summary>
    public IReadOnlyList<TabTieStringWarning> TabTieWarnings => _tabResolver.TieWarnings;
    /// <summary>Slides no one string of the tab's tuning plays, drawn across two (LYS5005).</summary>
    public IReadOnlyList<TabSlideAcrossStringsWarning> TabSlideWarnings => _tabResolver.SlideWarnings;
    // Voice names whose per-voice sanity scan has already run on THIS collector.
    // A part engraved on more than one staff (`score { staff bass  tab bass }`) is
    // collected once per staff, and the sanity scanners below append to collector-wide
    // cumulative lists — so without this guard every complaint they make about that part
    // is emitted once per staff, at the same source position, for the same slip.
    // ONE ROOT CAUSE, ONE DIAGNOSTIC: the same doctrine _warnedSpans states for the
    // measure passes. The scans are display-independent by construction (they run
    // BEFORE the ottava transposition and before any staff-local transform), so the
    // second staff's scan could only ever reproduce the first staff's answer.
    // ⚠️ The key is the VOICE name, not the staff: extra voices from a `<< \\ >>` span
    // are named after their part, so they are covered by the same guard.
    private readonly HashSet<string> _sanityScannedVoices = new();
    // The voices behind that guard, in scan order — read by UnpairedSpanWarnings for the
    // phrasing slur, which pairs on items. Not an accumulating output: cleared with the guard.
    private readonly List<Voice> _sanityScannedVoiceList = new();
    // Ties whose next timed item repeats none of the tied pitches (or is a rest).
    // Scanned per finished voice by TieTargetScanner; surfaced by TieTargetValidator.
    private readonly List<TieTargetWarning> _tieTargetWarnings = new();
    /// <summary>Ties (<c>~</c>) whose following item cannot receive them — a pitch
    /// mismatch or an audible rest. Populated as a side effect of Collect.</summary>
    public IReadOnlyList<TieTargetWarning> TieTargetWarnings => _tieTargetWarnings.ToList();
    // Slur marks that pair with nothing, so SlurDetector draws no slur for them.
    // Scanned per finished voice by SlurPairingScanner; surfaced by SlurPairingValidator.
    private readonly List<UnpairedSlurWarning> _unpairedSlurWarnings = new();
    /// <summary>Slur marks — a <c>(</c> never closed or a <c>)</c> with none open — that
    /// draw no slur. Populated as a side effect of Collect.</summary>
    public IReadOnlyList<UnpairedSlurWarning> UnpairedSlurWarnings => _unpairedSlurWarnings.ToList();
    /// <summary>Span marks — a START never closed, a <c>@!</c> with none open, or a second
    /// START inside an open span — that draw nothing. EVERY family that has a terminator is
    /// here. Surfaced by <c>SpanPairingValidator</c>.</summary>
    /// <remarks>
    /// ⚠️ NOT a side effect of Collect, unlike its neighbours here, and it must not become
    /// one: each family's pairing is done by the SAME call the layout draws from
    /// (<c>TextSpannerEngraver.PairTextSpanners</c>,
    /// <c>OttavaBracketEngraver.PairOttavaBrackets</c>, <c>PedalEngraver.PairPedalBrackets</c>)
    /// over the collected marks, so what is
    /// warned about and what is drawn are two halves of one answer rather than two answers.
    /// Recording it during the walk would put the decision in a second place.
    /// </remarks>
    public IReadOnlyList<UnpairedSpanWarning> UnpairedSpanWarnings
    {
        get
        {
            var marks = _musicMarks.ToImmutableArray();
            // The phrasing slur is paired on the ITEMS (it is a bow, stamped on its columns),
            // so its half reads the voices the sanity scan saw — once each, as that scan is.
            var phrasing = new List<UnpairedSpanWarning>();
            foreach (var voice in _sanityScannedVoiceList)
                SlurPairingScanner.ScanPhrasing(voice, phrasing);
            // With the plays: a stop at a section's start that closes nothing is the carry
            // rule's fault (SectionCarryWarnings), not an unpaired stop.
            var plays = SectionPlays.Of(_sanityScannedVoiceList);
            return
            [
                .. Layout.TextSpannerEngraver.PairTextSpanners(marks, plays).Unpaired,
                .. Layout.OttavaBracketEngraver.PairOttavaBrackets(marks, plays).Unpaired,
                .. Layout.PedalEngraver.UnpairedPedalMarks(marks, plays),
                // A hairpin nothing ends (drawn to the next bar line; a warning, not an error).
                .. UnendedHairpins(marks, plays),
                // One per (position, fault): a repeated section plays the same mark twice
                // (UnpairedSpanWarning's remark).
                .. phrasing.Distinct(),
            ];
        }
    }
    /// <summary>The hairpins nothing ends (SpanKind.Hairpin), through the call the page pairs by
    /// (<c>HairpinEngraver.DetectHairpins</c>) over the collect's own tables — once per written
    /// mark, though a repeated section plays it twice.</summary>
    private IEnumerable<UnpairedSpanWarning> UnendedHairpins(ImmutableArray<MusicMarkItem> marks, SectionPlays? plays)
    {
        var unended = new List<UnpairedSpanWarning>();
        Layout.HairpinEngraver.DetectHairpins(marks, _dynamics.ToImmutableArray(), plays, null, unended);
        return unended.Distinct();
    }

    /// <summary>Slurs, phrasing slurs, ties and hairpins the section carry rule refuses
    /// (<see cref="SectionPlayCursor"/>): carried into the next section and not ended there,
    /// ending a span nothing carried in, carried into a section the part does not play, or
    /// carried over a repeat, volta or jump. Surfaced by <c>SectionCarryValidator</c>.</summary>
    /// <remarks>
    /// ⚠️ NOT a side effect of Collect, for the reason <see cref="UnpairedSpanWarnings"/>
    /// gives: each family is re-asked through the SAME call its reader draws by (the pairing
    /// scanners with a carry sink, <c>HairpinEngraver.DetectHairpins</c> with the plays), over
    /// the voices the sanity scan saw — once each. One per (position, kind, fault, sections):
    /// a section played twice meets the same boundary twice.
    /// </remarks>
    public IReadOnlyList<SectionCarryWarning> SectionCarryWarnings
    {
        get
        {
            var carry = new List<SectionCarryWarning>();
            var ignoredSlurs = new List<UnpairedSlurWarning>();
            var ignoredCue = new List<CueSpanBoundaryWarning>();
            var ignoredSpans = new List<UnpairedSpanWarning>();
            var ignoredTies = new List<TieTargetWarning>();
            foreach (var voice in _sanityScannedVoiceList)
            {
                SlurPairingScanner.Scan(voice, ignoredSlurs, ignoredCue, carry);
                SlurPairingScanner.ScanPhrasing(voice, ignoredSpans, carry);
                TieTargetScanner.Scan(voice, ignoredTies, ignoredCue, carry);
            }
            if (SectionPlays.Of(_sanityScannedVoiceList) is { } plays)
            {
                var marks = _musicMarks.ToImmutableArray();
                Layout.HairpinEngraver.DetectHairpins(marks, _dynamics.ToImmutableArray(), plays, carry);
                // The mark-paired families (2026-09-29), through the same calls their readers draw by.
                Layout.TextSpannerEngraver.PairTextSpanners(marks, plays, carry);
                Layout.OttavaBracketEngraver.PairOttavaBrackets(marks, plays, carry);
                Layout.PedalEngraver.UnpairedPedalMarks(marks, plays, carry);
                PairTrillSpannerEvents(
                    _sanityScannedVoiceList.Select(v => v.Measures.Length).DefaultIfEmpty(0).Max(), plays, carry);
            }
            return carry.Distinct().ToList();
        }
    }

    /// <summary>The hairpins this collect pairs with a <c>@niente</c> at their THICK end
    /// (<see cref="HairpinItem.NienteAtThickEnd"/>): the hairpin mark's and the niente's source
    /// positions, and whether the hairpin is a crescendo. Surfaced by
    /// <c>NienteHairpinValidator</c> (LYS4029).</summary>
    /// <remarks>Through the same call the page pairs by (<c>HairpinEngraver.DetectHairpins</c>),
    /// over the collect's own tables, and only when a niente was collected.</remarks>
    public IReadOnlyList<(int Mark, int Niente, bool Crescendo)> NienteAtThickEndHairpins
    {
        get
        {
            var dynamics = _dynamics.ToImmutableArray();
            if (!Layout.HairpinEngraver.HasNiente(dynamics))
                return [];
            return Layout.HairpinEngraver.DetectHairpins(_musicMarks.ToImmutableArray(), dynamics,
                    SectionPlays.Of(_sanityScannedVoiceList))
                .Where(h => h.NienteAtThickEnd != null)
                .Select(h => (h.SourcePosition, h.NienteAtThickEnd!.SourcePosition,
                    h.Direction == HairpinDirection.Crescendo))
                .Distinct()
                .ToList();
        }
    }

    /// <summary>The source position of every REHEARSAL mark this collect produced, so a
    /// caller holding the tree can name the written marks that are not among them.
    /// Surfaced by <c>RehearsalMarkEngravedValidator</c>.</summary>
    /// <remarks>
    /// ⚠️ POSITIONS, NOT ITEMS, and the difference is the whole use: the question this
    /// answers is "was the mark WRITTEN THERE engraved", and a written mark is a source
    /// position — its measure, its label and its staff are all decisions made after the
    /// point where it can still be lost. A mark that reaches the page twice (a part drawn on
    /// a staff and a tab) is one position either way, which is also the rule the collector
    /// itself keeps (<c>MusicMarkExistsAt</c>).
    /// ⚠️ It cannot be asked of marks the collect never reached — music no form plays, a
    /// part no score renders — which is exactly why the validator needs the tree as well.
    /// </remarks>
    public IReadOnlyCollection<int> EngravedRehearsalMarkPositions
        => _musicMarks
            .Where(m => m.Type == MusicMarkType.Rehearsal)
            .Select(m => m.SourcePosition)
            .ToHashSet();
    private readonly List<ShadowedRehearsalMarkWarning> _shadowedRehearsalMarks = new();
    /// <summary>Rehearsal marks this score collects but does not engrave, because a section
    /// label opens the same bar (LYS4021). Recorded by <see cref="RecordShadowedRehearsalMarks"/>
    /// on the finished score; surfaced by <c>ShadowedRehearsalMarkValidator</c>.</summary>
    /// <remarks>
    /// ⚠️ Not a hole in <see cref="EngravedRehearsalMarkPositions"/>: the mark IS in
    /// <see cref="_musicMarks"/> (the collect produced it), and it is the LAYOUT that keeps
    /// the label instead. So LYS4019 stays silent about it and this list says what happened.
    /// </remarks>
    public IReadOnlyList<ShadowedRehearsalMarkWarning> ShadowedRehearsalMarks => _shadowedRehearsalMarks;
    private readonly List<CondensedStaffChangeWarning> _condensedStaffChangeWarnings = new();
    /// <summary>Key / time / clef changes a condensed staff's later part wrote where an earlier
    /// part's DIFFERENT change of the same kind already stands (LYS4024) — recorded by
    /// <see cref="JunkCondensedStaffDuplicateChanges"/>, surfaced by <c>CondensedStaffChangeValidator</c>.</summary>
    public IReadOnlyList<CondensedStaffChangeWarning> CondensedStaffChangeWarnings => _condensedStaffChangeWarnings;

    /// <summary>The dynamics and hairpin starts a condensed staff's later part wrote where an
    /// earlier part of the staff already wrote the same one
    /// (<see cref="JunkCondensedStaffDuplicateDynamics"/>): kept in <see cref="_dynamics"/> and
    /// <see cref="_musicMarks"/> (the second is append-only), left out of the score's content.</summary>
    private readonly HashSet<object> _condensedStaffDuplicateDynamics = new(ReferenceEqualityComparer.Instance);

    /// <summary>The hairpin starts among them: the ones a condensed staff prints once for two
    /// of its parts, in the order they were collected. The page draws none of these; a document
    /// that writes each part alone (MusicXML) still owes the later part its own.</summary>
    public IReadOnlyList<MusicMarkItem> CondensedStaffDuplicateHairpinStarts
        => _condensedStaffDuplicateDynamics.Count == 0
            ? []
            : _musicMarks.Where(m => _condensedStaffDuplicateDynamics.Contains(m)).ToList();

    /// <summary>The levels among them (a niente too), in the order they were collected: what the
    /// later part's own hairpins in <see cref="CondensedStaffDuplicateHairpinStarts"/> start from
    /// and end at, for a document that writes each part alone.</summary>
    public IReadOnlyList<DynamicItem> CondensedStaffDuplicateLevels
        => _condensedStaffDuplicateDynamics.Count == 0
            ? []
            : _dynamics.Where(d => _condensedStaffDuplicateDynamics.Contains(d)).ToList();

    private readonly List<MusicMarkItem> _combinedStaffUnengravedHairpinMarks = new();
    /// <summary>
    /// The hairpin starts and stops a combined staff's page does not draw — a unison's second
    /// part's, whose notes the combiner engraves for nobody, and a start on a rest under the
    /// other part's solo (<c>CombinedStaffReaddress.MoveMarks</c>) — as they were collected, in
    /// their part's own voice and item numbers. The same debt as
    /// <see cref="CondensedStaffDuplicateHairpinStarts"/>: a document that writes each part
    /// alone (MusicXML) still owes the part its own hairpin.
    /// </summary>
    public IReadOnlyList<MusicMarkItem> CombinedStaffUnengravedHairpinMarks => _combinedStaffUnengravedHairpinMarks;

    /// <summary>The dynamics and hairpin starts of a condensed staff's parts that DIFFER at one
    /// moment, with the side each takes — the upper part's above the staff (true), a lower
    /// part's below (<see cref="JunkCondensedStaffDuplicateDynamics"/>): applied as a written
    /// side where the score's content is captured.</summary>
    private readonly Dictionary<object, bool> _condensedStaffDynamicSides = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Records, from the score this collect produced, every rehearsal mark that
    /// <c>Layout.MusicMarkEngraver.MergeSectionLabels</c> will leave out for a section label
    /// at the same bar — asked of the SAME inputs every reader of <c>BuildAllMarks</c> passes
    /// it (the score's marks, the primary staff's measures, the layout plan), so the
    /// diagnostic and the page cannot disagree about which mark is missing.
    /// </summary>
    /// <remarks>
    /// Called by <c>SvgGenerator.CollectScore</c>, the funnel every collect goes through —
    /// the full compile, the resumed one and the validators' <c>TryCollect</c> — so the lent
    /// collect (<c>IncrementalCompiler.CollectFor</c>) carries the same list a fresh one does.
    /// </remarks>
    internal void RecordShadowedRehearsalMarks(MultiStaffScore score)
    {
        _shadowedRehearsalMarks.Clear();
        if (score.LayoutPlan.SectionLabels == Semantics.SectionLabelStyle.None
            || score.MusicMarks.IsDefaultOrEmpty || score.StaffGroups.IsDefaultOrEmpty)
            return;
        var measures = score.PrimaryContentStaff.PrimaryVoice.Measures;
        foreach (var mark in score.MusicMarks)
            if (Layout.MusicMarkEngraver.ShadowedBySectionLabel(mark, measures))
                _shadowedRehearsalMarks.Add(new ShadowedRehearsalMarkWarning(
                    mark.SourcePosition, mark.Text, measures[mark.MeasureIndex].SectionLabel!));
    }
    // Slurs and ties with one end inside a cue region and the other outside it — a span
    // LilyPond cannot make. Recorded by the SAME two scanners that pair them (one IsCue
    // comparison on the pair each already holds); surfaced by CueSpanBoundaryValidator.
    private readonly List<CueSpanBoundaryWarning> _cueSpanBoundaryWarnings = new();
    /// <summary>Slurs and ties that cross a <c>cue { … }</c> boundary. Populated as a side
    /// effect of Collect.</summary>
    public IReadOnlyList<CueSpanBoundaryWarning> CueSpanBoundaryWarnings => _cueSpanBoundaryWarnings.ToList();
    // Manual beam brackets that pair with nothing, so BeamDetector discards them and the
    // notes fall back to automatic beaming.
    // Scanned per finished voice by BeamPairingScanner; surfaced by BeamPairingValidator.
    private readonly List<UnpairedBeamWarning> _unpairedBeamWarnings = new();
    /// <summary>Manual beam brackets — a <c>[</c> never closed or a <c>]</c> with none
    /// open — whose grouping is discarded. Populated as a side effect of Collect.</summary>
    public IReadOnlyList<UnpairedBeamWarning> UnpairedBeamWarnings => _unpairedBeamWarnings.ToList();
    /// <summary>The last collect's harvest of the parts its score does not show, when it
    /// failed (<see cref="HarvestOmittedStructure"/>): null when it ran or had nothing to do.
    /// Surfaced by HarvestFailureValidator.</summary>
    public HarvestFailureWarning? HarvestFailure { get; internal set; }
    /// <summary>Chord-row grid faults — a bar whose slot count fits no beat-grid
    /// shape, or a '.' at a bar's head. Recorded by the row walk that also places
    /// the symbols (ChordNameCollector); surfaced by ChordRowGridValidator.</summary>
    public IReadOnlyList<ChordRowGridWarning> ChordRowGridWarnings => _chordNameCollector.GridWarnings.ToList();
    // Repeat bars ('|:') that no ':|' ever closes. Scanned per finished voice by
    // RepeatPairingScanner; surfaced by RepeatPairingValidator. Scanned HERE rather than on
    // the written text because the pairing crosses layers (a section's '|:' may be closed
    // by a ':|' the form writes) and is only decidable on the expanded measure stream.
    private readonly List<UnpairedRepeatWarning> _unpairedRepeatWarnings = new();
    /// <summary>Repeat bars — a <c>|:</c> that no <c>:|</c> closes — whose span has no end.
    /// Populated as a side effect of Collect.</summary>
    public IReadOnlyList<UnpairedRepeatWarning> UnpairedRepeatWarnings => _unpairedRepeatWarnings.ToList();
    // ---- line breaks INSIDE a bar (MidBarBreakTable's remarks: two collects) ----
    // The table this collector splits bars by. Owned: settled by SettleMidBarBreaks from the
    // first pass's requests, then applied by the second. Seeded: a NESTED collect (the
    // omitted-part harvest, a row's melody) inherits the outer table so it cuts the same bars
    // and never discovers on its own — Empty while the outer collect is still discovering.
    internal MidBarBreakTable? MidBarBreaks { get; private set; }
    internal MidBarBreakTable? SeededMidBarBreaks { get; init; }
    // The keystroke path's two collectors (IncrementalCompiler.CollectWithResume): the FIRST
    // stops where it would run its second pass and leaves the settled table in
    // TableForASecondPass; the caller collects the split pass in another collector seeded with
    // that table and with the first one's settled conflicts (SettledMidBarBreakConflicts),
    // each collector on its own recording — so both passes can resume (session 1340).
    internal bool LeavesTheSplitToTheCaller { get; init; }
    internal MidBarBreakTable? TableForASecondPass { get; private set; }
    internal IReadOnlyList<MidBarBreakConflict>? SettledMidBarBreakConflicts { get; init; }
    // The mid-bar breaks the builders met in THIS pass, and the ones they could refuse on the
    // spot (inside a tuplet, under `time none`) — cumulative side tables, so a resumed walk
    // adopts the prefix's requests and the resumed first pass settles the whole table.
    private readonly List<MidBarBreakRequest> _midBarBreakRequests = new();
    private readonly List<MidBarBreakConflict> _midBarBreakRefusals = new();
    // The breaks the score could not split its bars at — settled with the table after the
    // first pass, put back after the second pass's Reset, read by MidBarBreakValidator (LYS1037).
    private readonly List<MidBarBreakConflict> _midBarBreakConflicts = new();
    /// <summary>Mid-bar <c>break</c>s the page could not break their bar at (the break fell to
    /// the next bar line), each with its reason. Populated as a side effect of Collect.</summary>
    public IReadOnlyList<MidBarBreakConflict> MidBarBreakConflicts => _midBarBreakConflicts;
    // The omitted parts' voices the last pass harvested (HarvestOmittedStructure): they are
    // synchronised by index with the drawn voices, so the table must be feasible for them too.
    private readonly List<Voice> _harvestedVoices = new();
    // Figured bass
    private readonly List<FiguredBassItem> _figuredBasses = new();
    // Chord names (inline c:m marks, chordnames {} streams, chords-name rows) —
    // collected by a dedicated collaborator; the main walk feeds inline marks via AddInline.
    private readonly ChordNameCollector _chordNameCollector = new();
    // Percent repeats
    private readonly List<PercentRepeatItem> _percentRepeats = new();

    // The `key`s the chords rows write at a bar's head (ChordNameCollector.RowKeys), for the
    // chart's key words (KeyNameMarks).
    private readonly List<(int Measure, KeySignatureSyntax Key)> _rowKeys = new();
    // The marks a shared staff writes out as notes (CondensedPercents), by source start; null: none.
    private HashSet<int>? _writtenOutPercents;
    // …and those inside a phrase body, by the references a part or a span's voice plays them
    // through (CondensedPercents) and their source start; null: none.
    private HashSet<(string Chain, int Start)>? _writtenOutPhrasePercents;

    /// <summary>Whether the mark at <paramref name="at"/>, met inside a phrase body, is one the
    /// shared staff writes out here: the references the walk stands in, from any of them inward
    /// (a span may itself stand in a phrase body, whose reference its address does not hold).</summary>
    private bool PhraseMarkIsWrittenOut(int at)
    {
        if (_writtenOutPhrasePercents == null)
            return false;
        var sites = _v.PhraseCallSites;
        for (int from = 0; from < sites.Count; from++)
            if (_writtenOutPhrasePercents.Contains((string.Join("/", sites.Skip(from)), at)))
                return true;
        return false;
    }
    // Cross-staff items
    private readonly List<CrossStaffItem> _crossStaffItems = new();
    // Grob property overrides and reverts
    private readonly List<GrobOverride> _grobOverrides = new();
    private readonly List<GrobRevert> _grobReverts = new();
    // Trill spanner start/stop events (paired into TrillSpannerItems after collection)
    private readonly List<(bool isStart, int measureIndex, int itemIndex, int sourcePosition, int staffIndex, int voiceIndex, int forcedDir)> _trillSpannerEvents = new();
    // AdvanceAccidentalBar as the builder's MeasureCompleted delegate, made once per
    // collector (the method group was a fresh delegate per collect — session 535).
    private Action? _advanceAccidentalBar;

    // The style the score asks for, read once from the resolved layout plan (the music
    // walks all run after CollectDefinitions).
    private Semantics.AccidentalStyleSpec _accidentalStyle = Semantics.AccidentalStyles.Default;
    // …and how a chord SYMBOL is spelled, read from the same resolved plan at the same
    // moment. It reaches the chord rows through ChordNameCollector.Spelling and the inline
    // @chord marks through CollectChordAnnotations, which are the only two namers on the
    // page (Semantics.ChordSpelling's remark says why it is handed over rather than looked up).
    private Semantics.ChordSpelling _chordSpelling = Semantics.ChordSpelling.Default;
    // Notes explicitly marked with @courtesy annotation
    private readonly HashSet<int> _courtesySourcePositions = new();
    // A chord member's @editorial: the annotation's source position → the accidental kind
    // its suggestion prints (CreateChordItem resolves it, CollectArticulations reads it).
    private readonly Dictionary<int, string> _memberEditorialBySource = new();
    /// <summary>
    /// Maps a note's source position to its finger number (extracted from <c>@finger.N</c>).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/fingering-engraver.cc — finger-number event handling.</remarks>
    private readonly Dictionary<int, int> _fingeringByPosition = new();
    /// <summary>
    /// Maps a note-attached compound mark's source position (the <c>@mark("A")</c> of
    /// <c>c1@mark("A")</c>) to the measure index its HOST NOTE begins in.
    /// </summary>
    /// <remarks>
    /// Such a mark is surfaced twice: once as an articulation of its note (recorded here)
    /// and once as a statement node in the music sequence, where the mark itself is built
    /// because that is where the label is read. The statement node is reached AFTER the
    /// host note has been added, so <c>builder.CurrentMeasureIndex</c> there answers
    /// "where is the builder now", not "where was the mark written" — and a note that
    /// fills its bar has already carried the builder across the barline. This records the
    /// answer to the second question while the host note is still in hand.
    /// (Until session 971 it also carried the span's bar for a sub-voice, which the statement
    /// node did not add; the sub-voice's builder counts from that bar itself now.)
    /// </remarks>
    private readonly Dictionary<int, int> _markHostMeasure = new();

    /// <summary>Reads and clears <see cref="BranchState.CueRegionPending"/>: true for the first note or
    /// chord of a cue region, false for every later one.</summary>
    private bool TakeCueRegionStart()
    {
        if (!_v.CueRegionPending)
            return false;
        _v.CueRegionPending = false;
        return true;
    }

    // This voice's score-level key, captured at collection start. A section
    // boundary reverts the running key to it (like octave/duration) so a section
    // is self-contained: a mid-section modulation cannot leak into the next
    // section — nor into the same section reused elsewhere in the form.
    private int _sectionResetKeySharps;
    // …and the transpose's respelling for that key (OctaveContext.KeyRespell, session 1363).
    private int _sectionResetKeyRespell;
    private string? _sectionResetKeyCustom;

    // This voice's part-default clef, captured at collection start. A section boundary
    // reverts the running clef to it (like key/time) so a section without its own clef
    // uses the part default — a mid-section `clef` change (in one section) must not leak
    // into the next section, nor into the same section reused elsewhere in the form.
    private string _sectionResetClef = "treble";

    // The score-level meter as the file-level walk left it (CollectDefinitions) — the HOME
    // every voice's builder is armed with (MeasureBuilder.SetHomeMeter, BarContext.HomeMeter),
    // which a section boundary with no section meter reverts to, like key/clef, so a
    // mid-section `time` cannot leak into the next section. ⚠️ Not _v.Meta at the voice's start:
    // mid-music time changes MUTATE _v.Meta.TimeBeats, and a `time` at the piece's opening (in
    // the music, or in the opening section's header) rewrites _v.Meta.Time* so the opening
    // signature reads it — the NEXT voice then took that as its score meter, its later
    // sections never reverted, and a grand staff's second staff lost the revert the first
    // staff drew (2026-09-26). (Until stage C6 each voice copied this into four
    // _sectionResetTime* fields the prologue compared against; the builder's context holds it now.)
    private (int Beats, int BeatType, string? BeatsText, bool SenzaMisura, string? Grouping) _scoreTime = (4, 4, null, false, null);

    /// <summary>The home meter as the bar context keeps it (<see cref="_scoreTime"/>).</summary>
    private Meter HomeMeterOfScore => new(_scoreTime.Beats, _scoreTime.BeatType, _scoreTime.BeatsText, _scoreTime.Grouping);

    // The grob-override state a section boundary reverts to (the grob analogue of
    // _sectionResetClef, but a SET): the part-default values — global + this voice's
    // part-body overrides — snapshotted at collection start. Section-internal overrides
    // reset to this at each boundary, so they never leak into the next section.
    private readonly Dictionary<(string Grob, string Prop), LysValue> _sectionResetOverrides = new();
    // Grob properties changed by an IN-MUSIC override in the current section; each is
    // reset (to the part default, or reverted) at the next section boundary.
    private readonly HashSet<(string Grob, string Prop)> _sectionActiveGrobProps = new();

    private Dictionary<string, DrumInfo>? _drumOverrides; // drummap { } per-score
    // measure -> (tonic step, sharps) at each key change, so a chord's Roman degree
    // follows the key in force at its bar (a mid-piece modulation re-bases the degrees).
    private readonly SortedDictionary<int, (int TonicStep, int Sharps)> _keyByMeasure = new();
    // The FILE's key tonic on a multi-staff score, which the chord rows' degrees go home to — a
    // part's header key is that part's home, not the score's (owner's decision 2026-11-20,
    // session 1336). Null where none was taken: the walk's own home then, as before.
    private int? _fileKeyTonicStep;
    // WALK-ORDER JOURNAL of every _keyByMeasure write (RecordKeyAtMeasure is the one
    // write site) — append-only across the collect, so a WalkCheckpoint stores a
    // WATERMARK into it instead of copying the map per boundary, and a restore/splice
    // rebuilds the map by replaying the source's journal prefix. Replay is last-wins,
    // exactly the indexer's semantics (a later voice's transposed re-record wins).
    private readonly List<(int Measure, int TonicStep, int Sharps)> _keyByMeasureLog = new();
    // Same journal for RecordSectionStart events (first-wins StartMeasure + deduped
    // AllStarts are reproduced by replaying the events through RecordSectionStart
    // itself — one spelling of the bookkeeping, never a second).
    private readonly List<(string Name, int StartMeasure)> _sectionStartLog = new();
    // The opening key a section states for the voice CURRENTLY being collected (bar 0,
    // before any note). Recorded per voice — the collect entry points fold it into that
    // voice's own signature (score key for a single staff, the staff's own key for a
    // multi-staff part), never the shared score key, so sibling staves with different
    // opening keys do not overwrite each other. See ApplyKeySignatureChange.
    private (int Sharps, string? Custom)? _openingKeyOverride;
    // section name -> its own starting key / time / tempo / partial, for a section that
    // carries the directive but no inline music: a by-section section
    // (`section A { key g major  melody { … } }`) or a standalone by-part header
    // (`section A { key g major }`). Applied to every part playing that section (an
    // inline-music section walks its directives as music instead). Read once per collect
    // (CollectDefinitions) by Semantics.SectionHeaders, the one spelling of the rule.
    private Semantics.SectionHeaders _sectionHeaders = Semantics.SectionHeaders.Empty;
    // section node -> canonical bar count (GetCanonicalSectionBars). A pure function of
    // the syntax within one collect, so it is counted once — not once per part per
    // reprise. Keyed by node identity; cleared per collect (Reset).
    private readonly Dictionary<SectionDeclarationSyntax, int> _canonicalSectionBars = new();

    // --- checkpoint/resume probe (S5 substrate — see CollectWalkProbe.cs) ---
    // Null in production: every guard below is a null check, so the probe costs
    // the walk nothing until the per-measure collect memo (HANDOFF's retired ▶ ⒭ (the incremental workstream, NOT §2 F ⒭) ⑵) wires
    // it across keystrokes.
    /// <summary>Record checkpoints (recorder) or resume from them (resumer).</summary>
    internal CollectWalkProbe? WalkProbe { get; set; }

    /// <summary>⑶ beamdirs: the per-measure beam-DETECTION memo
    /// <see cref="ResolveBeamStemDirections"/> hands its detector. Null in production
    /// (lysc, direct SvgGenerator callers) — detection then runs fully, unchanged;
    /// <c>IncrementalCompiler</c> attaches one instance across edits so a keystroke
    /// re-detects only the measures the edit changed. The BAKE always runs live,
    /// so BeamId numbering (and with it the resolved model) is byte-identical to a
    /// memo-free collect — see <see cref="BeamDetector"/>'s memo remarks.</summary>
    internal BeamDetectionMemo? BeamMemo { get; set; }

    /// <summary>The session's resume channels for this collector's NESTED collects
    /// (finding 3-5: the omitted-structure harvest and the sung-melody collect used
    /// to run a complete fresh collect per keystroke, outside the resume machinery).
    /// Null outside the incremental session — the nested sites then construct the
    /// historical fresh collector, so the CLI path is untouched.</summary>
    internal NestedCollectResume? NestedResume { get; set; }
    private int _walkOrdinal;                        // Nth CollectMeasures call of this collect
    private int _invocationInSection;                // ProcessNodes calls within the current section (or the walk, pre-section)
    private int _sectionVisit;                       // ProcessSection entries within the current walk
    private int _formRepeatDepth;                    // > 0 inside a `|: … :|` form repeat block — no checkpoint/splice there (finding 3-4)
    private VoiceWalkRecording? _probeRecording;     // record mode: the current walk's recording
    private VoiceResumePlan? _resumePending;         // resume mode: set until the target checkpoint is restored
    private int _sectionStartMeasureForResume;       // mirror of ProcessSection's startMeasure local, for capture
    private int? _resumeRestoredSectionStart;        // the target section's true start, injected at restore
    // Resume mode, suffix side (see CollectWalkProbe's suffix-splice remarks):
    // the current walk's plan when it carries suffix candidates, those candidates
    // keyed by their SHIFTED walk-order address for O(1) lookup at each clean
    // boundary, the dirty window the shifts go through, and whether the walk
    // already spliced (everything after a splice is skipped).
    private VoiceResumePlan? _suffixPlan;
    private Dictionary<(int Visit, int Invocation, int NodeStart), WalkCheckpoint>? _suffixTargets;
    private CollectTailShifter.Window _suffixWindow;
    private bool _suffixSpliced;

    /// <summary>
    /// The one suffix-target table a thread keeps between walks — lent to the walk that
    /// carries suffix candidates and given back, emptied, when the walk ends (or the
    /// collector is reset), so the next resumed collect on this thread builds no table.
    /// </summary>
    /// <remarks>
    /// WHY IT IS SAFE TO PARK: the table is read by <c>TryGetValue</c> inside one walk
    /// (<c>ProcessNodes</c>'s splice gate) and by nothing that outlives the walk; the
    /// checkpoints it holds belong to the recording the plan names, which the recording
    /// itself keeps alive. THE CLEARING IS ON GIVE (session 456's idiom): a table parked
    /// dirty would offer a stale checkpoint under a key a later walk can spell again
    /// (visit, invocation, shifted start), and the state comparison — not the key — would
    /// then be the only thing between that checkpoint and a spliced tail.
    /// RENTING EMPTIES THE DRAWER, so a walk that aborts (CollectResumeAbortException)
    /// between the rent and the give simply loses the table; the next rent builds a fresh one.
    /// MEASURED (session 522, Release, the owner's corpus, 232 books × eight forward
    /// keystrokes): 1.53 tables a keystroke of 159 entries, 6,460 B each — 9,909 B a keystroke,
    /// 0.77%, every one unreachable once its walk returned.
    /// <see cref="SuffixTargetStats"/> is the liveness half of the net.
    /// </remarks>
    [ThreadStatic]
    private static Dictionary<(int Visit, int Invocation, int NodeStart), WalkCheckpoint>? t_suffixTargets;

    /// <summary>How many suffix-target tables this thread served from the drawer and how many
    /// it built — read by the net that pins the parking (a pool that silently stops parking
    /// draws the same page).</summary>
    [ThreadStatic]
    private static (int Served, int Fresh) t_suffixTargetStats;

    /// <inheritdoc cref="t_suffixTargetStats"/>
    internal static (int Served, int Fresh) SuffixTargetStats => t_suffixTargetStats;

    private static Dictionary<(int Visit, int Invocation, int NodeStart), WalkCheckpoint> RentSuffixTargets(int capacity)
    {
        var table = t_suffixTargets;
        if (table is null)
        {
            t_suffixTargetStats.Fresh++;
            return new(capacity);
        }
        t_suffixTargets = null;
        t_suffixTargetStats.Served++;
        table.EnsureCapacity(capacity);
        return table;
    }

    /// <summary>Puts the walk's table back, emptied, with its capacity; nothing to do when the
    /// walk carried no suffix candidates.</summary>
    private void GiveSuffixTargets()
    {
        if (_suffixTargets is not { } table)
            return;
        _suffixTargets = null;
        table.Clear();
        t_suffixTargets = table;
    }
    // Record mode only: the end of the furthest source text this walk has read
    // (WalkCheckpoint.MaxSourceRead — see its remarks for the fold sites).
    private int _walkMaxSourceRead;

    // The written bars of each music scope (MeasureModel.Split), split the first time a fill in
    // it asks (WrittenBarAt) — only a fill with no bar line right after asks — cleared per collect.
    private readonly Dictionary<SyntaxNode, (List<Semantics.MeasureModel.Bar> Bars,
        Dictionary<(string Chain, int Position), int> Index)> _writtenBars = new();
    private IReadOnlyDictionary<string, SyntaxNode>? _writtenBarPhrases;
    private Func<int, (Fraction Length, int Start)?>? _writtenBarAt;

    /// <summary>
    /// The written bar the item at <paramref name="position"/> plays in — its length and a key
    /// that tells it from every other bar — or null (MeasureBuilder.WrittenBarAt). A written bar
    /// runs from a bar line to the next, or to the end of its scope (the part block or the
    /// section the music is written in). An item inlined from a phrase body is found by its
    /// address in the expansion — the references it was inlined through and its own position
    /// (MeasureModel.Split's index) — so a phrase's music is held to the written bar it plays in
    /// like any other. Null where a bar line cannot be written — a bar a repeat's flow or an
    /// <c>R1*N</c> fills at the meter: those bars still close where their beats run out.
    /// </summary>
    /// <remarks>The answer depends on the bar's music up to its bar line (or the scope's end),
    /// so that much is read (folded into MaxSourceRead): an edit further on in the bar re-walks
    /// from before it. A bar holding a phrase's music reads that phrase's body wherever it is
    /// declared, so the fold is the whole document there.</remarks>
    private (Fraction Length, int Start)? WrittenBarAt(int position)
    {
        if (_root?.FindNode(_v.PhraseCallSites.Count > 0 ? _v.PhraseCallSites[0] : position) is not { } node)
            return null;
        SyntaxNode? scope = null;
        for (var p = node; p != null && scope == null; p = p.Parent)
        {
            if (p is PhraseDeclarationSyntax or VariableDeclarationSyntax)
                return null;
            if (p is PartBlockSyntax or SectionDeclarationSyntax)
                scope = p;
        }
        if (scope == null)
            return null;
        if (!_writtenBars.TryGetValue(scope, out var split))
        {
            var index = new Dictionary<(string, int), int>();
            var bars = Semantics.MeasureModel.Split(scope, _writtenBarPhrases ??= SectionBarCounts.PhraseBodies(_root!),
                ScoreMeter.Length, index: index);
            _writtenBars[scope] = split = (bars, index);
        }
        string chain = _v.PhraseCallSites.Count == 0 ? "" : string.Join("/", _v.PhraseCallSites);
        if (!split.Index.TryGetValue((chain, position), out int at))
            return null;
        var bar = split.Bars[at];
        if (bar.Flowed || bar.IsEmpty)
            return null;
        if (_probeRecording != null && _formBarRead == null)
            _walkMaxSourceRead = Math.Max(_walkMaxSourceRead,
                bar.HasPhrase ? _root!.FullSpan.End : bar.BarLineEnd >= 0 ? bar.BarLineEnd : scope.FullSpan.End);
        return (bar.Duration, HashCode.Combine(scope.Span.Start, at));
    }
    // Record mode only: the header spans this walk read, in walk order (part
    // name/config at entry, then each visited section's name + header directives).
    // See VoiceWalkRecording.HeaderReads.
    private readonly List<HeaderRead> _walkHeaderReads = new();
    // Record mode only: the canonical section bar counts this walk's padding epilogues
    // read, in walk order. See VoiceWalkRecording.CanonicalReads.
    private readonly List<(string Section, int Bars)> _walkCanonicalReads = new();
    // Set while the walk processes a bar written on the FORM line: its span, recorded as a
    // header read instead of a read-extent fold (see ProcessMusicNode's record-mode note).
    private TextSpan? _formBarRead;

    /// <summary>
    /// Gets the time signature as a Fraction.
    /// </summary>
    private Fraction TimeSignatureFraction => new(_v.Meta.TimeBeats, _v.Meta.TimeBeatType);

    /// <summary>The score-level meter as the bar context keeps it — a builder's opening meter.</summary>
    private Meter ScoreMeter => new(_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeGrouping);

    /// <summary>The running meter as written — <see cref="MeasureBuilder.MeterInForce"/>'s
    /// opening value.</summary>
    private TimeSignature MeterOfMeta()
        => new(_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeSenzaMisura, _v.Meta.TimeGrouping);

    /// <summary>
    /// Snapshots the accumulated piece-level metadata and annotation lists into an
    /// immutable <see cref="ScoreContent"/>. Call once, after all collection is done;
    /// <see cref="ScoreAssembler"/> turns it into the Score / MultiStaffScore. This is
    /// the single reader of the collector's output state — the three build sites used
    /// to each re-list ~25 arguments (and drifted).
    /// </summary>
    /// <param name="measureCount">Total measures collected — the virtual stop an
    /// unterminated trill spanner runs to (one past the last measure).</param>
    private ScoreContent CaptureScoreContent(int measureCount)
    {
        // The dynamics' and the hairpins' sides, by the line each rides (DynamicLineSides).
        // …less the ones a condensed staff's parts wrote twice (JunkCondensedStaffDuplicateDynamics).
        // …and with the sides its parts' DIFFERING ones take (_condensedStaffDynamicSides).
        var (dynamics, musicMarks) = _condensedStaffDuplicateDynamics.Count == 0 && _condensedStaffDynamicSides.Count == 0
            ? DynamicLineSides.Resolve(_dynamics, _musicMarks)
            : DynamicLineSides.Resolve(
                _dynamics.Where(d => !_condensedStaffDuplicateDynamics.Contains(d))
                    .Select(d => _condensedStaffDynamicSides.TryGetValue(d, out bool up) ? d with { IsAbove = up, WrittenAbove = up } : d).ToList(),
                _musicMarks.Where(m => !_condensedStaffDuplicateDynamics.Contains(m))
                    .Select(m => _condensedStaffDynamicSides.TryGetValue(m, out bool up) ? m with { HairpinAbove = up, HairpinWritten = up } : m).ToList());
        return CaptureScoreContent(measureCount, dynamics, musicMarks);
    }

    private ScoreContent CaptureScoreContent(int measureCount,
        ImmutableArray<DynamicItem> dynamics, ImmutableArray<MusicMarkItem> musicMarks) => new(
        new TimeSignature(_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeSenzaMisura, _v.Meta.TimeGrouping),
        new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom), // initial key, not the post-change state
        _v.Meta.InitialClef, // initial clef, not the post-change state
        _v.Meta.Tempo,
        _v.Meta.Title,
        _v.Meta.Composer,
        _v.Meta.SwingSubdivision,
        dynamics,
        _articulations.ToImmutableArray(),
        _graceNotes.ToImmutableArray(),
        _lyricsCollector.Lyrics.ToImmutableArray(),
        musicMarks,
        _customTexts.ToImmutableArray(),
        _voltaBrackets.ToImmutableArray(),
        _tupletBrackets.ToImmutableArray(),
        _arpeggios.ToImmutableArray(),
        _figuredBasses.ToImmutableArray(),
        _chordNameCollector.Items.ToImmutableArray(),
        _percentRepeats.ToImmutableArray(),
        _crossStaffItems.ToImmutableArray(),
        _grobOverrides.ToImmutableArray(),
        _grobReverts.ToImmutableArray(),
        // The section carry rule's plays: every voice has been sanity-scanned by now (the
        // scan runs before the ottava display transposition, this after it).
        PairTrillSpannerEvents(measureCount, SectionPlays.Of(_sanityScannedVoiceList)),
        new HeaderPositions(_v.Meta.TitlePosition, _v.Meta.ComposerPosition, _v.Meta.TimePosition, _v.Meta.KeyPosition, _v.Meta.ClefPosition, _v.Meta.TempoPosition,
            _v.Meta.SubtitlePosition, _v.Meta.PoetPosition,
            new TempoPiecePositions(_v.Meta.TempoUnitPosition, _v.Meta.TempoCountPosition, _v.Meta.SwingPosition,
                _v.Meta.SwingValuePosition)),
        _v.Meta.TempoText,
        _v.Meta.TempoBeatUnit,
        _v.Meta.TempoDots,
        _v.Meta.Fonts,
        _v.Meta.Paper,
        _v.Meta.LayoutPlan,
        _v.Meta.Subtitle,
        _v.Meta.Poet,
        // "Capo 3" at the score's head, on the header's instrument line (owner's design
        // HANDOFF §2 K2; the row LilyPond's bookTitleMarkup gives header:instrument) — only where
        // the score prints diagrams or pressed names (LayoutPlan.PrintsCapoLine, 2026-10-31).
        _v.Meta.LayoutPlan.CapoLine,
        new Model.ScoreTexts(_v.Meta.TextBefore, _v.Meta.TextBeforePosition, _v.Meta.TextAfter, _v.Meta.TextAfterPosition,
            _v.Meta.TextBeforeShape, _v.Meta.TextAfterShape, _v.Meta.TextBeforeMore, _v.Meta.TextAfterMore),
        _v.Meta.Lines,
        _v.Meta.TempoApprox);

    /// <summary>
    /// Collects a Score from a syntax tree.
    /// </summary>
    public Score Collect(SyntaxTree tree, string? voiceName = null,
        FormDeclarationSyntax? localForm = null,
        string? attachedChordPart = null,
        ChordDisplayMode attachedChordDisplay = ChordDisplayMode.Names,
        IReadOnlyList<string>? attachedLyricParts = null,
        RenderSpec? renderSpec = null)
    {
        // One collect, or two — see CollectMultiStaff and MidBarBreakTable's remarks.
        MidBarBreaks = SeededMidBarBreaks;
        var score = CollectPass(tree, voiceName, localForm, attachedChordPart, attachedChordDisplay,
            attachedLyricParts, renderSpec);
        if (SettleMidBarBreaks(score.Voices, out var conflicts))
        {
            score = CollectPass(tree, voiceName, localForm, attachedChordPart, attachedChordDisplay,
                attachedLyricParts, renderSpec);
            FinishSplitCollect(conflicts);
        }
        return score;
    }

    private Score CollectPass(SyntaxTree tree, string? voiceName,
        FormDeclarationSyntax? localForm,
        string? attachedChordPart,
        ChordDisplayMode attachedChordDisplay,
        IReadOnlyList<string>? attachedLyricParts,
        RenderSpec? renderSpec)
    {
        _voiceName = voiceName;
        Reset();
        _staffDynamicsUp = attachedLyricParts is { Count: > 0 };

        // Phase 1: Collect definitions
        CollectDefinitions(tree.GetRoot());
        _writtenOutPercents = CondensedPercents.AddVoiceSpanMarks(tree.GetRoot(), null, ref _writtenOutPhrasePercents);
        // An explicitly passed form overrides the primary-form default for this
        // collection (used by callers that render a specific form directly).
        if (localForm != null)
            _form = localForm;

        // Phase 1.5: If voiceName specified, look up clef and octave from part definition
        if (voiceName != null)
        {
            // Part-body grob defaults (`part <voice> { override … }`) — staff 0 here.
            CollectPartBodyOverrides(tree.GetRoot(), voiceName, _v.Cursor.StaffIndex);
            var (partClef, partOctave, partExplicitOctave, partTranspose, partClefPos, partKey) = GetPartDefaults(
                tree.GetRoot(), voiceName, PagePitchOf(voiceName), _fileIsConcert, FileShiftInterval);
            SetPartTuning(tree.GetRoot(), voiceName);
            // The POSITION follows the clef it describes. A part without its own
            // `clef` keeps the top-level one, so overwriting the offset regardless
            // dropped it to 0 — and 0 reads as "no position", which left the clef
            // with no data-pos and nothing to click through to.
            // The staff item's own clef word overrides the part's (see the multi-staff pass).
            if (renderSpec?.WrittenClefOf(voiceName) is { } writtenClef)
                partClef = InstrumentDefaults.ClefWord(writtenClef);
            if (partClef != null)
            {
                _v.Meta.Clef = partClef;
                _v.Meta.ClefPosition = partClefPos;
            }
            _v.Octave.CurrentOctave = partOctave ?? InstrumentDefaults.DefaultAnchorOctave;
            // ABSOLUTE mode reads the same chain (InstrumentDefaults.AbsoluteBaseOctave):
            // partOctave is already the part's `octave N`, else its preset's. Not the clef.
            _v.Octave.OctaveBase = InstrumentDefaults.AbsoluteBaseOctave(partOctave, instrumentPreset: null);
            ApplyTranspose(partTranspose);
            // A part-header key overrides the file key for THIS part (CollectDefinitions
            // left the global key in place; a part that sets none keeps it).
            if (partKey != null)
                ApplyPartHeaderKey(partKey);
            // Transpose the written key signature (CollectDefinitions set it
            // before the part option was known) so the displayed key and the
            // accidental engine match the transposed pitches.
            _v.Meta.KeySharps = _v.Octave.ArmKey(_v.Meta.KeySharps);
        }
        else
        {
            _v.Octave.CurrentOctave = InstrumentDefaults.DefaultAnchorOctave;
            SetPartTuning(tree.GetRoot(), null);
        }
        _v.Octave.InitialOctave = _v.Octave.CurrentOctave;
        _v.Octave.InitialOctaveBase = _v.Octave.OctaveBase; // absolute mode's section-reset target
        _v.Octave.SectionOctaveOffset = 0;                // …and no play's shift is open yet
        _v.Meta.InitialClef = _v.Meta.Clef; // Preserve initial clef before music processing
        _v.Meta.InitialKeySharps = _v.Meta.KeySharps; // Preserve initial key before music processing
        _v.Meta.InitialKeyCustom = _v.Meta.KeyCustom;
        _v.Octave.InitialOctaveAbsolute = _v.Octave.OctaveAbsolute; // file-level octave mode default

        // Phase 2: Collect the primary (voice-0) stream. A << \\ >> span is
        // handled INLINE during this walk (its first voice flows into the
        // stream, the span is recorded in _parallelSpans), so sequential
        // measures and any number of parallel spans interleave correctly.
        _spanTracks.Clear();
        _openingKeyOverride = null;
        var measures = Run(CollectMeasures());
        // Read now: the omitted parts' harvest below collects again. A staff with parallel voices
        // keeps its last bar line — the longest voice decides where LilyPond's music ends, and
        // the primary stream alone cannot say (Lab sessions/p659: audit/lpreg/restdur, oice { g1 | g2 }
        // { … two full bars … }, ends ON the bar).
        bool dropFinalBar = _v.LastEndsOffTheBar && _spanTracks.Count == 0;
        ResolveBeamStemDirections(measures);

        // Score-level structure from the parts this score OMITS (|: :|, navigation
        // marks, inline voltas) — the SAME harvest CollectMultiStaff runs, on the same
        // resume channel. The single-staff road never called it, so `score
        // { staff sax }` dropped the band's repeats that the multi-staff spelling of
        // the same book drew (measured 2026-08-27: with/without the omitted part's
        // |: :| the single-staff page was byte-identical). Placed BEFORE the
        // multi-voice branch so both single-staff roads get it: the mark/volta merge
        // is a side effect on this collector's state (CaptureScoreContent reads it on
        // both roads), and the barline sync lands on `measures`, which is track 0 of
        // the multi-voice road and THE voice of the single road. Gated on a real
        // RenderSpec: the spec names what is rendered (the omitted set is its
        // complement) and the nested harvest spec is built from it — the legacy
        // no-spec callers (tests, ChordHarmonizer's isolated melody reads) keep the
        // historical harvest-free shape.
        if (renderSpec != null)
        {
            var harvestVoices = HarvestOmittedStructure(tree, renderSpec, drawnPart: measures);
            if (harvestVoices.Count > 0)
            {
                // "" cannot be a part name, so the self key never collides with an
                // "omit:<part>" key; the omit voices are sync inputs only, never drawn
                // (the same sentinel contract as CollectMultiStaff's flatVoices).
                var flat = new Dictionary<string, Voice>
                {
                    [""] = new Voice(_voiceName ?? "default", measures.ToImmutableArray()),
                };
                foreach (var v in harvestVoices)
                    flat["omit:" + v.Name] = v;
                SynchronizeBarlines(flat);
                var synced = flat[""].Measures;
                for (int i = 0; i < measures.Count; i++)
                    measures[i] = synced[i];
            }
            // …and the breaks of every part and chords track (TakeBreaksFromEveryPart): a
            // part sheet breaks where the other parts and the chords tracks say, too. (With
            // neither, the one voice has nobody to hear from and is not copied.)
            if (harvestVoices.Count > 0 || ChordNameCollector.WritesABreak(tree.GetRoot()))
            {
                var breakVoices = new Dictionary<string, Voice>
                {
                    [""] = new Voice(_voiceName ?? "default", measures.ToImmutableArray()),
                };
                foreach (var v in harvestVoices)
                    breakVoices["omit:" + v.Name] = v;
                TakeBreaksFromEveryPart(tree.GetRoot(), breakVoices);
                var broken = breakVoices[""].Measures;
                for (int i = 0; i < measures.Count; i++)
                    if (!ReferenceEquals(measures[i], broken[i]))
                        measures[i] = broken[i];
            }
        }

        // After the omitted parts' barline sync above: they are not drawn, and the twin does not
        // play them, so they do not keep the drawn staff's last bar line.
        if (dropFinalBar)
            MeasureBuilder.DropFinalBarLine(measures);

        // A section that OPENS with its own key folds into this single staff's opening
        // signature (Score.KeySignature reads _v.Meta.InitialKey*). See ApplyKeySignatureChange.
        if (_openingKeyOverride is { } openingKey)
        {
            _v.Meta.InitialKeySharps = openingKey.Sharps;
            _v.Meta.InitialKeyCustom = openingKey.Custom;
        }

        // A bar a section boundary splits continues for the numbering — the same rule the
        // multi-staff road applies (MarkBarsSplitBySectionBoundaries), on this one stream.
        foreach (var (i, from) in SectionBoundaryContinuations(measures))
            measures[i] = measures[i] with { ContinuesBar = true, ContinuedFromMeasure = from == i - 1 ? -1 : from };

        // A mid-bar rehearsal mark's column (Measure.MarkColumnTimings).
        if (MarkColumnTimingsByMeasure() is { } markColumns)
            StampMarkColumns(measures, markColumns);

        // Clef changes written at one moment fold into the last of them (ClefChangeCollapse —
        // the multi-staff road applies it in CollectStaffVoices).
        ClefChangeCollapse.Apply(measures, ParseClefType(_v.Meta.InitialClef));

        // A tie carried over a repeat to a play that is not printed next: its repeat tie and
        // hanging tie (SectionTieCarry — the multi-staff road applies it in CollectStaffVoices).
        ApplySectionTieCarry(measures);

        // If any parallel span was seen, reconstruct the additional voices.
        // Pass the attached chord part through: BuildMultiVoiceScore collects it
        // itself (this method's CollectAttached below is never reached for the
        // multi-voice path).
        if (_spanTracks.Count > 0)
            return BuildMultiVoiceScore(measures, tree.GetRoot(), attachedChordPart, attachedChordDisplay, attachedLyricParts,
                renderSpec, voiceName);

        // Single voice
        var voice = _tabResolver.ResolveVoiceTabTies(new Voice(_voiceName ?? "default", measures.ToImmutableArray()));
        // Tie sanity scan runs BEFORE the ottava display transposition (it compares
        // written staff positions; an 8va span must not fake a pitch change).
        ScanVoiceSanity(voice);
        // One voice IS the score here, so this voice already carries the score-level
        // barlines. (The multi-staff path scans after SynchronizeBarlines instead.)
        RepeatPairingScanner.Scan(voice, _unpairedRepeatWarnings);

        // Ottava DISPLAY transposition: notes under an 8va draw an octave lower
        // (etc.) while sounding at their written pitch. Single-staff score, so
        // every ottava mark is on staff 0. See OttavaTransposer.
        voice = OttavaTransposer.Transpose(voice, DetectOttavaSpans(0));
        // …and the accidentals owed where an ottava line's two sides draw two octaves on one
        // line or space (StaffAccidentals ⑵ — one voice has no ⑴).
        voice = StaffAccidentals.Apply(ImmutableArray.Create(voice), _accidentalStyle,
            new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom))[0];

        // Lyrics attach EXPLICITLY via `score { staff X with lyrics L }`. There is NO
        // implicit auto-attach anywhere: a `lyrics {}` block that no score references is a
        // LYS4006 error (a scoreless loose-music file simply cannot show lyrics).
        if (attachedLyricParts is { Count: > 0 })
            _lyricsCollector.CollectAttached(tree.GetRoot(), attachedLyricParts, measures, 0,
                _voiceMeasuresByName, _sectionState.StartMeasure, _sectionState.AllStarts,
                voiceName == null ? null : renderSpec?.VerseVoiceMapOf(voiceName), _v.Meta.InitialKeySharps);
        _chordNameCollector.KeyByMeasure = BuildKeyTimeline();
        _chordNameCollector.SectionStarts = _sectionState.AllStarts;
        _chordNameCollector.MeterByMeasure = MeterTimeline(measures, _v.Meta.TimeBeats, _v.Meta.TimeBeatType);
        // (Written beside the meter's. ⚠️ No score reaches CollectAttached on this road or on
        // BuildMultiVoiceScore's today: a track on a staff is a row of the score, and a score
        // with a row is collected by CollectMultiStaff — RenderSpec.IsMultiStaff. Emptying
        // either table here turns no net red, session 1242's poisons 7 and 8.)
        _chordNameCollector.PickupByMeasure = PickupTimeline(measures);
        // (The nameless `chords { }` auto-attach is gone — LYS0032. A chord part
        // renders only where a score places its row.)
        if (attachedChordPart != null)
        {
            _chordNameCollector.RowStaffTuning = StaffDiagramTuning(tree.GetRoot(), renderSpec, voiceName, attachedChordPart);
            _chordNameCollector.RowNameDrop = ChordRowDrop(tree.GetRoot(), attachedChordPart,
                renderSpec?.ChordRowFor(attachedChordPart, voiceName));
            SetRowMove();
            _chordNameCollector.CollectAttached(
                tree.GetRoot(), attachedChordPart, _sectionState.StartMeasure, _v.Cursor.StaffIndex,
                _v.Meta.TimeBeats, _v.Meta.TimeBeatType, attachedChordDisplay);
        }

        // The grace groups' heads as the voice now has them (StaffAccidentals added some) —
        // and the main-note symbols their grace symbols are rodded to (session 964).
        var finalVoices = StampGraceMainChordNames(ImmutableArray.Create(voice), _v.Cursor.StaffIndex);
        voice = finalVoices[0];
        StaffAccidentals.SyncGraceNotes(_graceNotes, _ => finalVoices);
        return ScoreAssembler.BuildScore(voice, TrailingMarks.OntoTheLastBar(
            CaptureScoreContent(voice.Measures.Length), (_, v) => v == 0 ? voice.Measures : default));
    }

    /// <summary>
    /// Collects a MultiStaffScore from a syntax tree based on a render specification.
    /// </summary>

    /// <summary>
    /// Marks the second half of every bar a SECTION BOUNDARY splits (<see cref="Measure.ContinuesBar"/>)
    /// in every voice of the score: at each measure index a section opens at, when the
    /// measure before it is short and the two together are exactly one bar of the meter in
    /// force there. The first music voice decides, the flag goes on every voice.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Owner's request 2026-09-09 (Disco Inferno): section A ends on the half bar, every
    /// volta ending opens with the other half, and the bar number was one ahead of LilyPond's
    /// from there on. LilyPond has no section, so a bar running from a <c>\repeat</c> body into
    /// its <c>\alternative</c> is one bar and one number (LILYPOND-REF:
    /// lily/timing-translator.cc:478-507 — currentBarNumber advances with measurePosition,
    /// which a volta bracket or a repeat sign standing mid-bar does not reset). Lily#'s
    /// section is a bar-line boundary, so the same bar is two model measures; the flag is how
    /// the numbering (BarNumberEngraver.NumberMeasures), the system-head number
    /// (BarNumberEngraver.Calculate) and the layout report count it as one — exactly the
    /// second half of a mid-bar <c>break</c> (MidBarBreakTable), which is the same fact
    /// arrived at from the other side. The drawn bar line is the author's <c>|</c> and stays.
    /// </para>
    /// <para>
    /// The same halves are what <c>Semantics.SectionBoundaryBars</c> exempts from LYS2001 /
    /// LYS2006; that pass asks every neighbour in the form, this one the neighbour the play
    /// actually put before the section — one bar in the score is one bar in the numbering.
    /// </para>
    /// </remarks>
    private void MarkBarsSplitBySectionBoundaries(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames)
    {
        // The deciding voice: the first music voice (not a row) with measures.
        ImmutableArray<Measure> decider = default;
        foreach (var (name, voices) in staffVoices)
        {
            if (rowNames.Contains(name) || voices.Length == 0 || voices[0].Measures.IsDefaultOrEmpty)
                continue;
            decider = voices[0].Measures;
            break;
        }
        if (decider.IsDefault)
            return;
        var marks = SectionBoundaryContinuations(decider);
        if (marks.Count == 0)
            return;
        foreach (var key in staffVoices.Keys.ToArray())
        {
            staffVoices[key] = staffVoices[key].Select(v =>
            {
                var ms = v.Measures;
                ImmutableArray<Measure>.Builder? b = null;
                foreach (var (i, from) in marks)
                {
                    if (i >= ms.Length || ms[i].ContinuesBar)
                        continue;
                    b ??= ms.ToBuilder();
                    b[i] = ms[i] with { ContinuesBar = true, ContinuedFromMeasure = from == i - 1 ? -1 : from };
                }
                return b == null ? v : v with { Measures = b.ToImmutable() };
            }).ToImmutableArray();
        }
    }

    /// <summary>
    /// The mid-bar moments of the rehearsal marks written on notes, by measure index — what
    /// <see cref="Measure.MarkColumnTimings"/> carries. Null when there are none (almost every
    /// book).
    /// </summary>
    private Dictionary<int, ImmutableArray<Fraction>>? MarkColumnTimingsByMeasure()
    {
        Dictionary<int, ImmutableArray<Fraction>>? byMeasure = null;
        foreach (var mark in _musicMarks)
        {
            if (mark.Type != MusicMarkType.Rehearsal
                || mark.AnchorTiming.Denominator == 0 || mark.AnchorTiming <= Fraction.Zero)
                continue;
            byMeasure ??= [];
            var at = byMeasure.TryGetValue(mark.MeasureIndex, out var list) ? list : ImmutableArray<Fraction>.Empty;
            if (at.Contains(mark.AnchorTiming))
                continue;
            int k = 0;
            while (k < at.Length && at[k] < mark.AnchorTiming)
                k++;
            byMeasure[mark.MeasureIndex] = at.Insert(k, mark.AnchorTiming);
        }
        return byMeasure;
    }

    /// <summary>Stamps <see cref="MarkColumnTimingsByMeasure"/> on <paramref name="measures"/> in place.</summary>
    private static void StampMarkColumns(IList<Measure> measures, Dictionary<int, ImmutableArray<Fraction>> byMeasure)
    {
        foreach (var (i, timings) in byMeasure)
            if (i >= 0 && i < measures.Count)
                measures[i] = measures[i] with { MarkColumnTimings = timings };
    }

    /// <summary>
    /// THE SCORE'S METER along a voice's measures, as a timeline: (start measure, beats, beat
    /// type), opening on <paramref name="beats"/>/<paramref name="beatType"/> (the score's — the
    /// opening section's header, when the walk absorbed it) and re-armed at every measure whose
    /// items carry a metered <see cref="TimeSignatureChangeItem"/>; an unmetered change
    /// (<c>time none</c>) keeps the last metered pair, as the lengths do. One reading for every
    /// consumer that asks "the meter at measure i" of a finished voice — the section-boundary
    /// split test here and the chord rows' grid (<see cref="ChordNameCollector.MeterByMeasure"/>).
    /// </summary>
    internal static List<(int Measure, int Beats, int BeatType)> MeterTimeline(
        IReadOnlyList<Measure> measures, int beats, int beatType)
    {
        var timeline = new List<(int Measure, int Beats, int BeatType)> { (0, beats, beatType) };
        for (int i = 0; i < measures.Count; i++)
            foreach (var item in measures[i].Items)
                if (item is TimeSignatureChangeItem tsc && !tsc.NewTime.SenzaMisura
                    && (tsc.NewTime.Beats, tsc.NewTime.BeatType) != (timeline[^1].Beats, timeline[^1].BeatType))
                    timeline.Add((i, tsc.NewTime.Beats, tsc.NewTime.BeatType));
        return timeline;
    }

    /// <summary>The pickup bars of a finished voice, by measure, each with the length its items
    /// sound — what a chord row's bar there is gridded on
    /// (<see cref="ChordNameCollector.PickupByMeasure"/>).</summary>
    internal static Dictionary<int, Fraction> PickupTimeline(IReadOnlyList<Measure> measures)
    {
        var pickups = new Dictionary<int, Fraction>();
        AddPickups(pickups, measures);
        return pickups;
    }

    private static void AddPickups(Dictionary<int, Fraction> pickups, IReadOnlyList<Measure> measures)
    {
        for (int m = 0; m < measures.Count; m++)
        {
            if (!measures[m].IsPickup)
                continue;
            var sum = Fraction.Zero;
            foreach (var it in measures[m].Items)
                sum += it.Duration;
            // The longest any voice sounds there, as FitRowsToMusicBars reads the bar's length.
            if (sum > Fraction.Zero && (!pickups.TryGetValue(m, out var standing) || sum > standing))
                pickups[m] = sum;
        }
    }

    /// <summary>The pickup bars the chord rows grid on the beats they have: the music voices'
    /// (<see cref="PickupTimeline"/>), or — on a rows-only sheet — the structure's bar table
    /// (<see cref="RowsOnlyBarLengths"/>: the section headers' <c>partial</c>).</summary>
    private static Dictionary<int, Fraction> RowPickupTimeline(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IReadOnlyList<RowsOnlyBar>? rowsOnlyBars)
    {
        var pickups = new Dictionary<int, Fraction>();
        bool music = false;
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name))
                foreach (var v in voices)
                {
                    music |= v.Measures.Length > 0;
                    AddPickups(pickups, v.Measures);
                }
        if (!music && rowsOnlyBars != null)
            for (int m = 0; m < rowsOnlyBars.Count; m++)
                if (rowsOnlyBars[m].IsPickup)
                    pickups[m] = rowsOnlyBars[m].Length;
        return pickups;
    }

    /// <summary>The meter timeline the chord rows grid their bars on: the longest music
    /// voice's (<see cref="MeterTimeline"/>), or — on a rows-only sheet, which has none — the
    /// structure's bar table (<see cref="RowsOnlyBarLengths"/>: the section headers' meters).</summary>
    private List<(int Measure, int Beats, int BeatType)> RowMeterTimeline(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IReadOnlyList<RowsOnlyBar>? rowsOnlyBars)
    {
        // (A voice with no measure is no music: a rows-only sheet's one-line staff is in the table
        // with none, and with it taken for the music a row's own `time` — `| time 3/4 E . F |` —
        // was gridded on the score's meter; LYS2009 said so, Orecchiante's request 18.)
        Voice? longest = null;
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name))
                foreach (var v in voices)
                    if (v.Measures.Length > 0 && (longest == null || v.Measures.Length > longest.Measures.Length))
                        longest = v;
        if (longest != null)
        {
            var music = MeterTimeline(longest.Measures, _v.Meta.TimeBeats, _v.Meta.TimeBeatType);
            // Past the music a row's bars are bars of the SCORE's meter (ExtendStavesToTheRows
            // pads the staves with them; the sound and the exports read the same): the revert a
            // section that states no meter makes, here made once the last one is over. The
            // score's (_scoreTime, every builder's home), not _v.Meta's — the opening section's
            // header replaced that (AtPieceOpening). Not ScoreHomeMeter.Read: that is a red walk
            // of the whole book, which a keystroke must not pay (KeystrokeStaysRedFreeTests).
            var home = HomeMeterOfScore;
            if ((music[^1].Beats, music[^1].BeatType) != (home.Beats, home.BeatType))
                music.Add((longest.Measures.Length, home.Beats, home.BeatType));
            return music;
        }
        var timeline = new List<(int Measure, int Beats, int BeatType)> { (0, _v.Meta.TimeBeats, _v.Meta.TimeBeatType) };
        if (rowsOnlyBars != null)
            for (int m = 0; m < rowsOnlyBars.Count; m++)
                if (rowsOnlyBars[m].Meter is { SenzaMisura: false } meter
                    && (meter.Beats, meter.BeatType) != (timeline[^1].Beats, timeline[^1].BeatType))
                    timeline.Add((m, meter.Beats, meter.BeatType));
        return timeline;
    }

    /// <summary>
    /// The measure indices at which a section opens with the rest of the bar its
    /// predecessor left short — the two together exactly one bar of the meter in force (a
    /// mid-piece <c>time</c> is read from the change items, as everywhere else) — each with
    /// that predecessor's index. The predecessor is the measure before, except for the
    /// second and later volta endings of one repeat, whose predecessor is the bar the
    /// BODY left short (the measure before the first ending) — the play puts the body
    /// before every ending, and LilyPond's <c>alternativeRestores</c> puts measurePosition
    /// back there at each alternative. A section's declared pickup (<c>partial</c>) completes
    /// the bar before it like any first bar — the upbeat finishes the incomplete bar it
    /// follows, which is what LilyPond's <c>\partial</c> does mid-piece (MEASURED 2.26.0,
    /// Lab sessions/p761/lp: <c>c'2 |</c> then <c>\partial 2 d'2 |</c> numbers 1 2 3; until
    /// session 795 the page counted the pickup as a bar of its own, 1 2 3 4; owner's
    /// decision: musical validity, RULES §5.2). A predecessor that is itself a pickup, a bar
    /// full under its OWN meter (a 2/4 bar before a section reopening in 4/4), an unmetered
    /// bar, an empty placeholder and a bar already split by a mid-bar break complete nothing.
    /// </summary>
    private List<(int Index, int From)> SectionBoundaryContinuations(IReadOnlyList<Measure> measures)
    {
        // …and the bars a sign written in the music cuts: the same continuation.
        var result = SignCutContinuations(measures);
        var bySign = result.Count == 0 ? null : result.Select(r => r.Item1).ToHashSet();
        foreach (var boundary in BoundaryContinuations(measures))
            if (bySign == null || !bySign.Contains(boundary.Index))
                result.Add(boundary);
        return result;
    }

    private List<(int Index, int From)> BoundaryContinuations(IReadOnlyList<Measure> measures)
    {
        var result = new List<(int, int)>();
        if (measures.Count < 2 || _sectionState.AllStarts.Count == 0)
            return result;
        var starts = new SortedSet<int>();
        foreach (var list in _sectionState.AllStarts.Values)
            foreach (int s in list)
                if (s > 0 && s < measures.Count)
                    starts.Add(s);
        if (starts.Count == 0)
            return result;
        var endingPredecessors = LaterEndingPredecessors();

        // The meter in force at each measure — the score's, re-armed by every metered `time`
        // change item met on the way (an unmetered change keeps the last metered length).
        var timeline = MeterTimeline(measures, _v.Meta.TimeBeats, _v.Meta.TimeBeatType);
        var meters = new Fraction[measures.Count];
        for (int i = 0, t = 0; i < measures.Count; i++)
        {
            while (t + 1 < timeline.Count && timeline[t + 1].Measure <= i)
                t++;
            meters[i] = new Fraction(timeline[t].Beats, timeline[t].BeatType);
        }

        foreach (int i in starts)
        {
            int from = endingPredecessors.TryGetValue(i, out int bodyEnd) ? bodyEnd : i - 1;
            if (from < 0 || from >= i)
                continue;
            var prev = measures[from];
            var cur = measures[i];
            if (prev.Unmetered || cur.Unmetered || prev.IsPickup
                || prev.IsEmptyPlaceholder || cur.IsEmptyPlaceholder
                || prev.BreaksMidBar || cur.ContinuesBar || cur.BreaksMidBar)
                continue;
            var head = prev.TotalDuration;
            var tail = cur.TotalDuration;
            if (head <= Fraction.Zero || tail <= Fraction.Zero || head >= meters[from] || head >= meters[i]
                || head + tail != meters[i])
                continue;
            result.Add((i, from));
        }
        return result;
    }

    /// <summary>
    /// For every second-and-later volta ending of a repeat, the index of the measure before
    /// the repeat's FIRST ending — the body's last measure, which every ending follows in the
    /// play. Read off the volta brackets (a cumulative side table, so a resumed collect sees
    /// the adopted ones): a repeat's endings are contiguous measures with rising numbers.
    /// </summary>
    private Dictionary<int, int> LaterEndingPredecessors()
    {
        var result = new Dictionary<int, int>();
        if (_voltaBrackets.Count < 2)
            return result;
        var brackets = _voltaBrackets.OrderBy(b => b.StartMeasureIndex).ToList();
        int groupFirstStart = brackets[0].StartMeasureIndex;
        for (int k = 1; k < brackets.Count; k++)
        {
            var prev = brackets[k - 1];
            var b = brackets[k];
            bool sameRepeat = b.StartMeasureIndex == prev.EndingLastMeasureIndex + 1
                && FirstEndingNumber(b.VoltaText) > FirstEndingNumber(prev.VoltaText);
            if (!sameRepeat)
            {
                groupFirstStart = b.StartMeasureIndex;
                continue;
            }
            result[b.StartMeasureIndex] = groupFirstStart - 1;
        }
        return result;

        static int FirstEndingNumber(string voltaText)
        {
            int n = 0;
            foreach (char ch in voltaText)
            {
                if (ch < '0' || ch > '9') break;
                n = n * 10 + (ch - '0');
            }
            return n;
        }
    }

    /// <summary>
    /// Propagates the strongest start/end barline at each measure index to
    /// every voice (score-level Timing semantics — see CollectMultiStaff).
    /// </summary>
    private static void SynchronizeBarlines(Dictionary<string, Voice> voiceDict)
    {
        if (voiceDict.Count < 2)
            return;

        int maxLen = voiceDict.Values.Max(v => v.Measures.Length);
        var starts = new BarlineType[maxLen];
        var ends = new BarlineType[maxLen];
        for (int i = 0; i < maxLen; i++)
        {
            var start = BarlineType.None;
            var end = BarlineType.None;
            foreach (var v in voiceDict.Values)
            {
                if (i >= v.Measures.Length)
                    continue;
                start = Stronger(start, v.Measures[i].StartBarline);
                end = Stronger(end, v.Measures[i].EndBarline);
            }
            starts[i] = start;
            ends[i] = end;
        }

        foreach (var name in voiceDict.Keys.ToArray())
        {
            var voice = voiceDict[name];
            var measures = voice.Measures;
            ImmutableArray<Measure>.Builder? builder = null;
            for (int i = 0; i < measures.Length; i++)
            {
                var m = measures[i];
                if (m.StartBarline == starts[i] && m.EndBarline == ends[i])
                    continue;
                builder ??= measures.ToBuilder();
                // A record COPY, not a re-construction: the constructor takes no
                // EndHighlightAliases / ContinuedFromMeasure / IsEmptyPlaceholder /
                // IsTrailingClefColumn, so rebuilding through it silently reset all four on
                // every measure another voice out-ranked (session 395; MarkBarsSplitBySectionBoundaries
                // already copies this way).
                builder[i] = m with { StartBarline = starts[i], EndBarline = ends[i] };
            }
            if (builder != null)
                voiceDict[name] = new Voice(voice.Name, builder.ToImmutable());
        }
    }

    /// <summary>
    /// The piece's last bar line, on the multi-staff road: LilyPond's music ends where its
    /// longest voice does, and a bar line is engraved there only if measurePosition is zero.
    /// So the plain bar at the score's last measure goes when every voice with MUSIC in that
    /// bar is a staff's primary stream that stops off the bar (<see cref="_offBarVoices"/>);
    /// an extra voice (a staff's <c>voice { }</c> / <c>&lt;&lt; \\ &gt;&gt;</c>) there keeps it, since the primary
    /// stream's position cannot speak for it. Runs after the score-wide barline sync, on every
    /// voice that reaches the last measure (the omitted parts' included — never drawn).
    /// </summary>
    /// <remarks>See <see cref="MeasureBuilder.DropFinalBarLine"/> for the measurements.</remarks>
    private void DropFinalBarWhereTheMusicStopsOffTheBar(Dictionary<string, Voice> flatVoices)
    {
        int end = 0;
        foreach (var (name, v) in flatVoices)
            if (!name.StartsWith("omit:", StringComparison.Ordinal))
                end = Math.Max(end, v.Measures.Length);
        if (end == 0)
            return;

        bool any = false;
        foreach (var (name, v) in flatVoices)
        {
            if (name.StartsWith("omit:", StringComparison.Ordinal) || v.Measures.Length != end)
                continue;
            var last = v.Measures[end - 1].IsTrailingClefColumn && end >= 2
                ? v.Measures[end - 2] : v.Measures[end - 1];
            if (last.IsEmptyPlaceholder || !last.Items.Any(i => i is NoteItem or ChordItem or RestItem))
                continue;
            if (!_offBarVoices.Contains(name))
                return;
            any = true;
        }
        if (!any)
            return;

        foreach (var name in flatVoices.Keys.ToArray())
        {
            var v = flatVoices[name];
            if (v.Measures.Length != end)
                continue;
            var measures = v.Measures.ToList();
            MeasureBuilder.DropFinalBarLine(measures);
            flatVoices[name] = new Voice(v.Name, measures.ToImmutableArray());
        }
    }

    /// <summary>
    /// Of two barline types at the same timestep, the more significant wins
    /// (repeats and finals over plain bars; both-repeat over either half).
    /// </summary>
    /// <remarks>
    /// ⚠️ Shared with <see cref="MeasureBuilder.FinalizeMeasures"/>, which merges the bar of
    /// a trailing clef-only column into the measure before it. Two barlines landing on one
    /// moment get ONE answer, and it is this one — the cross-voice merge and the
    /// trailing-clef merge must not drift into two rules.
    /// </remarks>
    internal static BarlineType Stronger(BarlineType a, BarlineType b)
    {
        // A repeat-end meeting a repeat-start at the same point = both.
        if ((a == BarlineType.RepeatEnd && b == BarlineType.RepeatStart)
            || (a == BarlineType.RepeatStart && b == BarlineType.RepeatEnd))
            return BarlineType.RepeatBoth;
        return Rank(a) >= Rank(b) ? a : b;

        // ⚠️ EVERY TYPE IS RANKED, and an unranked one throws rather than ranking as None: the
        // dashed bar fell to the old `_ => 0`, tied with None, and since None starts the fold
        // it won — so a `!` written in every staff of a score of two or more vanished from the
        // page (owner's report 2026-10-24; one staff never folds, and drew it). The dashed bar
        // outranks the plain one, below the double: a look chosen on purpose, as `||` is.
        static int Rank(BarlineType t) => t switch
        {
            BarlineType.None => 0,
            BarlineType.Single => 1,
            BarlineType.Dashed => 2,
            BarlineType.Double => 3,
            BarlineType.RepeatStart => 4,
            BarlineType.RepeatEnd => 4,
            BarlineType.RepeatBoth => 5,
            BarlineType.Final => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(t), t, "a bar line type with no rank"),
        };
    }

    /// <summary>
    /// Collects a <see cref="MultiStaffScore"/> from a syntax tree based on a render specification.
    /// </summary>
    /// <remarks>
    /// The blanking pass is the LAST thing the collect phase does, and it is here rather than
    /// in <c>SvgGenerator.CollectScore</c> because this is the method callers actually reach
    /// for: the existing nets for the line-start half of the same defect
    /// (<c>TabOnlyKeyPrefixTests</c>) call it directly and would otherwise have measured a
    /// model the render path never produces — the "one true path and a fallback" shape
    /// HANDOFF 5.2.1② names as the worst one. <c>SvgGenerator</c> still applies it to the
    /// SINGLE-staff wrap, which is assembled there and never passes through here.
    /// See <see cref="MeterStencil"/>.
    /// </remarks>
    public MultiStaffScore CollectMultiStaff(SyntaxTree tree, RenderSpec renderSpec)
        => MeterStencil.Blank(CollectMultiStaff(tree, renderSpec, harvestStructureMarks: true));

    // <paramref name="harvestStructureMarks"/> is false on the isolated recursion that harvests
    // unrendered parts' score-level marks, so that pass never re-enters the harvest.
    private MultiStaffScore CollectMultiStaff(SyntaxTree tree, RenderSpec renderSpec, bool harvestStructureMarks)
    {
        // ONE collect, or TWO: a `break` written inside a bar with music after it asks the
        // score to split that bar in every voice, which only a second pass with the settled
        // table can do (MidBarBreakTable's remarks). Every book without one collects once.
        MidBarBreaks = SeededMidBarBreaks;
        var score = CollectMultiStaffPass(tree, renderSpec, harvestStructureMarks);
        if (SettleMidBarBreaks(score.AllVoices, out var conflicts))
        {
            score = CollectMultiStaffPass(tree, renderSpec, harvestStructureMarks);
            FinishSplitCollect(conflicts);
        }
        return score;
    }

    /// <summary>After the second pass: the settled refusals go back (Reset cleared them) and
    /// every walk this collect recorded is marked ineligible for resume — one recording holds
    /// both passes here (<see cref="SettleMidBarBreaks"/>'s remarks; the keystroke path uses
    /// two collectors instead).</summary>
    private void FinishSplitCollect(List<MidBarBreakConflict> conflicts)
    {
        _midBarBreakConflicts.Clear();
        _midBarBreakConflicts.AddRange(conflicts);
        MarkWalkRecordingsIneligible();
    }

    /// <summary>
    /// Settles the mid-bar break table from the requests the pass just run recorded:
    /// true when a second pass with the table is due. A collect with a seeded table (a nested
    /// one) or with no request settles to "no split" at once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The requests and refusals are cumulative side tables (<see cref="CumulativeSideTables"/>),
    /// so a RESUMED first pass holds the prefix's requests as well as its live walk's and
    /// settles the same table a full one would (session 1340; before, the adopted prefix had
    /// recorded nothing and a resume that met a request aborted).
    /// </para>
    /// <para>
    /// What a resumed collector cannot do is run the second pass itself: its probe has
    /// consumed its plans, and a recording that holds both passes holds measures cut under a
    /// table a later edit may change. So the keystroke path splits the passes between two
    /// collectors with two recordings (<see cref="LeavesTheSplitToTheCaller"/> /
    /// <see cref="TableForASecondPass"/>; IncrementalCompiler resumes the split pass only
    /// under a table that cuts the same bars). Any other collector that meets a split keeps
    /// the old price: a resumed one aborts to the full collect, and a recording one marks
    /// every walk recording ineligible (<see cref="MarkWalkRecordingsIneligible"/>).
    /// </para>
    /// </remarks>
    private bool SettleMidBarBreaks(IEnumerable<Voice> voices, out List<MidBarBreakConflict> conflicts)
    {
        conflicts = new List<MidBarBreakConflict>(_midBarBreakRefusals);
        TableForASecondPass = null;
        if (SeededMidBarBreaks != null || MidBarBreaks != null)
        {
            if (SettledMidBarBreakConflicts != null)
            {
                _midBarBreakConflicts.Clear();
                _midBarBreakConflicts.AddRange(SettledMidBarBreakConflicts);
            }
            return false;
        }
        if (_midBarBreakRequests.Count == 0)
        {
            _midBarBreakConflicts.Clear();
            _midBarBreakConflicts.AddRange(conflicts);
            return false;
        }
        // The requests are cumulative side tables, so a resumed pass holds them all — but
        // only a caller with a second collector (and a second recording) can run the split
        // pass after a resumed first one; this collector's probe has consumed its plans.
        if (WalkProbe is { IsRecording: false } && !LeavesTheSplitToTheCaller)
            throw new CollectResumeAbortException(
                "a mid-bar line break was met mid-resume; replaying the collect in full");

        var table = MidBarBreakTable.Build(
            _midBarBreakRequests,
            voices.Concat(_harvestedVoices),
            new TimeSignature(_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeSenzaMisura, _v.Meta.TimeGrouping),
            _tupletBrackets, _percentRepeats, conflicts);
        _midBarBreakConflicts.Clear();
        _midBarBreakConflicts.AddRange(conflicts);
        if (LeavesTheSplitToTheCaller)
        {
            // This pass's recording holds a first pass only, which is what the caller's next
            // first pass resumes from: nothing here was cut under any table.
            if (!table.IsEmpty)
                TableForASecondPass = table;
            return false;
        }
        MarkWalkRecordingsIneligible();
        if (table.IsEmpty)
            return false;
        MidBarBreaks = table;
        return true;
    }

    /// <summary>Marks every walk this collect recorded ineligible for resume — a collector
    /// that splits bars itself (see <see cref="SettleMidBarBreaks"/>).</summary>
    private void MarkWalkRecordingsIneligible()
    {
        if (WalkProbe is { IsRecording: true } probe)
            foreach (var rec in probe.Recordings.Values)
                rec.MarkIneligible("mid-bar-break");
    }

    private MultiStaffScore CollectMultiStaffPass(SyntaxTree tree, RenderSpec renderSpec, bool harvestStructureMarks)
    {
        Reset();

        // Phase 1: Collect definitions
        CollectDefinitions(tree.GetRoot());
        if (renderSpec.HasCondensedStaff || renderSpec.HasCombinedStaff)
            _writtenOutPercents = CondensedPercents.WrittenOut(tree.GetRoot(), renderSpec, out _writtenOutPhrasePercents);
        _writtenOutPercents = CondensedPercents.AddVoiceSpanMarks(tree.GetRoot(), _writtenOutPercents, ref _writtenOutPhrasePercents);
        // This score renders its bound form (resolved by name in the RenderSpec).
        // Fall back to the primary form only when the reference is unresolved (a
        // validator error) so a typo still previews something.
        _form = renderSpec.Form ?? _form;
        _v.Meta.InitialKeySharps = _v.Meta.KeySharps; // Preserve initial key before music processing
        _v.Meta.InitialKeyCustom = _v.Meta.KeyCustom;
        // The file key's tonic/position too, so a part that sets its OWN header key
        // can be undone for the next part that sets none (restored per voice below).
        int globalKeyTonicStep = _v.Meta.KeyTonicStep;
        _fileKeyTonicStep = globalKeyTonicStep;
        int globalKeyTonicAlter = _v.Meta.KeyTonicAlter;
        int globalKeyPosition = _v.Meta.KeyPosition;
        // Capture the file-level `octave absolute/relative` default AFTER the
        // pre-scan, mirroring the single-staff path. Without this each part's
        // line-702 restore reads the post-Reset `false`, so a top-level
        // `octave absolute` was silently ignored for every staff in a
        // multi-part score (notes fell back to relative and ran off the staff).
        _v.Octave.InitialOctaveAbsolute = _v.Octave.OctaveAbsolute;

        // Phase 2: Build voice dictionary. Each staff maps to ALL its voices
        // (the primary stream plus any from << \\ >> spans inside that staff).
        var staffVoices = new Dictionary<string, ImmutableArray<Voice>>();
        _lyricsRowNames = renderSpec.AllLyricsRows
            .Select(s => s.PartName).ToHashSet();
        // Per-voice transposed key signature (only for transposed parts); used
        // to give that voice's staff its own key in a multi-staff score.
        var voiceKeyDict = new Dictionary<string, KeySignature>();
        // Per-voice source offset of the `clef` that set that part's clef (0 = none), so
        // each staff's line-start clef can carry its own data-pos.
        var voiceClefPosDict = new Dictionary<string, int>();
        // The clef each binding places its notes under (RenderSpec.GetBindingClefs), and each
        // binding's collected voices: a part shown on two staves is collected for each, under
        // that staff's clef, and each staff is handed its own collection (getVoices below).
        var bindingClefs = renderSpec.GetBindingClefs();
        int bindingIndex = -1;
        var collectedPerBinding = new Dictionary<string, List<(string Clef, ImmutableArray<Voice> Voices)>>();
        // …and whether each of a part's bindings is on a condensed staff (VoicesFor below).
        var bindingsOnCondensed = renderSpec.GetBindingsOnCondensedStaves();
        var onCondensedPerBinding = new Dictionary<string, List<bool>>();
        // GetVoiceNames() yields names in the SAME order ToStaffGroups() builds
        // staves, so this counter equals the global staff index (see
        // EnumerateStaves) and tags each staff's dynamics correctly.
        int collectStaffIndex = 0;
        // …and this one is the same counter for the OTHER axis: how many voices the
        // bindings already on the staff being filled have used up, so an APPENDED binding
        // (a condensed staff's second part) is collected at the slot its voices really take
        // in Staff.Voices, not at 0. Advanced from the PREVIOUS binding's collected voices
        // at the top of each turn, which is the one place every branch below passes through.
        int staffVoiceSlots = 0;
        int sharedParts = 0;
        string? previousBinding = null;
        // What each binding's collection added to the dynamics and the marks, and the slot its
        // voices start at: how a condensed staff's parts are told apart afterwards
        // (JunkCondensedStaffDuplicateDynamics).
        var staffCollections = new List<StaffCollection>();
        // Lyrics rows are collected AFTER the music, so the per-section bar count
        // (used to auto-wrap one block's verses) is known from the real content.
        // Sings = the row's OWN `sings` target (null = the track's default applies).
        // Key = its entry in staffVoices (RowKey): one track on two rows is two voices.
        var pendingLyricsRows = new List<(string Name, string Key, int StaffIndex, string? Sings)>();
        bool spreadLyricsRow = false;   // a lyrics row sings no melody: its syllables are spread evenly
        // The melody a row sings when the score shows no staff of it (MultiStaffScore.RowMelodies).
        var rowMelodies = ImmutableDictionary.CreateBuilder<int, (string Part, ImmutableArray<Measure> Measures)>();
        // `staff NAME with chords CHORDPART` attachments, applied post-loop.
        // Voice = the staff's part, whose instrument the row's diagrams draw on (StaffDiagramTuning).
        var attachedChords = new List<(string PartName, int StaffIndex, ChordDisplayMode Mode, string Voice)>();
        // `staff NAME with lyrics L [with lyrics L2 …]`: named lyrics parts aligned
        // note-by-note BELOW that staff, applied post-loop (verses in written order).
        // StaffVoice = the staff's primary voice, whose notes the syllables align to.
        var attachedLyrics = new List<(string PartName, int StaffIndex, string StaffVoice)>();
        // Chord rows are also deferred (see the ChordRowSpec branch below).
        var pendingChordRows = new List<(string Name, int StaffIndex, ChordDisplayMode Mode, string? For)>();
        var chordRowsSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        var lyricsRowsSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (voiceName, withChords, chordDisplay, withLyrics, slotting) in renderSpec.GetVoiceBindings())
        {
            _voiceName = voiceName;
            bindingIndex++;
            // What the binding before this one placed on the staff. Read here rather than
            // at each assignment site because two branches below `continue` out of the turn.
            if (previousBinding is { } prev && staffVoices.TryGetValue(prev, out var prevVoices))
                staffVoiceSlots += prevVoices.Length;
            previousBinding = voiceName;
            // A condensed staff yields one binding per part but ONE staff, so its later
            // parts take the staff index already handed out instead of opening a new one
            // (see GetVoiceBindings) — otherwise every staff below would be tagged one
            // index too high.
            _v.Cursor.StaffIndex = slotting == VoiceSlotting.OwnStaff
                ? collectStaffIndex++
                : collectStaffIndex - 1;
            // …and the voice slot those items are addressed by. A staff of its own starts
            // at 0; a part that SHARES one starts after the parts already on it. For a
            // condensed staff that is the final answer, because Staff.Voices is exactly
            // that concatenation. For a COMBINED staff it is provisional — the combiner
            // rewrites both streams — but it is the same arithmetic, because collecting
            // both parts at 0 is what made the second one's items address the first one's
            // notes, and concatenation space is the one space where they differ at all.
            // CombinedStaffAddressing translates it once the staff has been built.
            if (slotting == VoiceSlotting.OwnStaff)
                staffVoiceSlots = 0;
            _v.Cursor.VoiceIndex = staffVoiceSlots;
            // …and, for a condensed staff's later part, which PART of the staff it is: the
            // voice props go by part there, not by slot (DirectionNumberHere).
            sharedParts = slotting == VoiceSlotting.OwnStaff ? 1 : sharedParts + 1;
            _sharedPartNumber = slotting == VoiceSlotting.AppendedToStaff ? sharedParts : 0;
            _sharedPartFirstVoice = staffVoiceSlots;
            _v.Octave.LastPitchName = RelativeOctave.FrameStartLetter;
            _v.DefaultDuration = Fraction.Quarter;
            _v.DefaultDots = 0;

            // Part-body grob defaults (`part <voice> { override … }`) scope to this staff.
            CollectPartBodyOverrides(tree.GetRoot(), voiceName, _v.Cursor.StaffIndex);

            // `staff NAME with chords CHORDPART [as roman]`: remember the
            // attachment (and its display); the chord symbols are collected AFTER
            // the voice loop, once every section's start measure is registered.
            if (withChords != null)
                attachedChords.Add((withChords, _v.Cursor.StaffIndex, chordDisplay, voiceName));

            // `staff NAME with lyrics L`: remember each named lyrics part to align
            // under THIS staff (post-loop, once section starts are registered).
            foreach (var lyName in withLyrics)
                attachedLyrics.Add((lyName, _v.Cursor.StaffIndex, voiceName));
            _staffDynamicsUp = !withLyrics.IsDefaultOrEmpty;

            // An independent chord row (`chords name [as roman]` in the score).
            // Defer its collection until AFTER the music voices: the section start
            // table fills while music is processed, and a row spec listed first (or a
            // rows-only score) would otherwise collect every section's block from bar
            // 0, overprinting them.
            if (renderSpec.Items.OfType<ChordRowSpec>().Any(c => c.PartName == voiceName))
            {
                // The row's own `for`: a track placed twice is two rows, each with its own
                // (`chords band for tp … chords band`), met in the score's order.
                int nth = chordRowsSeen.TryGetValue(voiceName, out int seen) ? seen : 0;
                chordRowsSeen[voiceName] = nth + 1;
                var rows = renderSpec.Items.OfType<ChordRowSpec>().Where(c => c.PartName == voiceName).ToList();
                pendingChordRows.Add((voiceName, _v.Cursor.StaffIndex, chordDisplay, rows[Math.Min(nth, rows.Count - 1)].For));
                staffVoices[voiceName] = ImmutableArray.Create(
                    new Voice(voiceName, ImmutableArray<Measure>.Empty));
                continue;
            }

            // An independent lyrics row (`lyrics name` in the score). Defer its
            // collection (placeholder voice for now) until the music bar count is
            // known, so one block of flat verses can auto-wrap to that bar count.
            // The row's own `on`: one track placed on two parts is two rows, met in the
            // score's order (the chord rows' rule above).
            LyricsRowSpec? lyricsRow = null;
            int lyricsNth = lyricsRowsSeen.GetValueOrDefault(voiceName);
            foreach (var row in renderSpec.AllLyricsRows)
            {
                if (row.PartName != voiceName)
                    continue;
                lyricsRow = row;
                if (lyricsNth-- == 0)
                    break;
            }
            if (lyricsRow != null)
            {
                int rowOccurrence = lyricsRowsSeen.GetValueOrDefault(voiceName);
                lyricsRowsSeen[voiceName] = rowOccurrence + 1;
                string rowKey = RowKey(voiceName, rowOccurrence);
                _lyricsRowNames.Add(rowKey);
                pendingLyricsRows.Add((voiceName, rowKey, _v.Cursor.StaffIndex, lyricsRow.Sings));
                staffVoices[rowKey] = ImmutableArray.Create(
                    new Voice(rowKey, ImmutableArray<Measure>.Empty));
                continue;
            }

            // Set clef and octave for this voice from part definition
            var (partClef, partOctave, partExplicitOctave, partTranspose, partClefPos, partKey) = GetPartDefaults(
                tree.GetRoot(), voiceName, PagePitchOf(voiceName), _fileIsConcert, FileShiftInterval);
            SetPartTuning(tree.GetRoot(), voiceName);
            // A clef the staff item wrote (`staff bass melody`) wins over the part's: it is
            // this rendering's clef, the one the page draws (pitches do not depend on it).
            // THIS staff's — not the first staff of the part that writes one (2026-10-25).
            var (decides, staffClef) = bindingIndex < bindingClefs.Count ? bindingClefs[bindingIndex] : (false, null);
            if ((decides ? staffClef : renderSpec.WrittenClefOf(voiceName)) is { } writtenClef)
                partClef = InstrumentDefaults.ClefWord(writtenClef);
            // A part without a clef of its own reads the file's top-level one (GRAMMAR §2.1),
            // as the single-staff path does — this used to fall straight to treble.
            _v.Meta.Clef = partClef ?? _fileClef ?? "treble";
            _v.Meta.ClefPosition = partClef != null ? partClefPos : _fileClefPosition;
            // …and remember it per VOICE: the staff built for this part carries its own
            // clef's offset, so a multi-staff score's line-start clefs each click through
            // to the `clef` that set them (stamped after ToStaffGroups below).
            voiceClefPosDict[voiceName] = partClefPos;

            // Set initial octave: explicit > instrument default > 4. The clef is drawing only.
            _v.Octave.CurrentOctave = partOctave ?? InstrumentDefaults.DefaultAnchorOctave;
            _v.Octave.InitialOctave = _v.Octave.CurrentOctave;
            // …and the ABSOLUTE base from the same chain (partOctave = `octave N`, else the preset).
            _v.Octave.OctaveBase = InstrumentDefaults.AbsoluteBaseOctave(partOctave, instrumentPreset: null);
            _v.Octave.InitialOctaveBase = _v.Octave.OctaveBase; // absolute mode's section-reset target
            _v.Octave.SectionOctaveOffset = 0;                // …and no play's shift is open yet
            _v.Octave.OctaveAbsolute = _v.Octave.InitialOctaveAbsolute; // restore file-level octave mode
            ApplyTranspose(partTranspose);

            // Re-arm this voice's running key. Restore the file key's tonic/custom
            // first so a previous part's header key does not leak into a part that
            // sets none; then, if THIS part has its own header key, apply it. The
            // running key is transposed by THIS part's option so the accidental engine
            // suppresses in-key accidentals correctly and the key does not leak.
            _v.Meta.KeyCustom = _v.Meta.InitialKeyCustom;
            _v.Meta.KeyTonicStep = globalKeyTonicStep;
            _v.Meta.KeyTonicAlter = globalKeyTonicAlter;
            _v.Meta.KeyPosition = globalKeyPosition;
            if (partKey != null)
            {
                ApplyPartHeaderKey(partKey);
                _v.Meta.KeySharps = _v.Octave.ArmKey(_v.Meta.KeySharps);
                voiceKeyDict[voiceName] = new KeySignature(_v.Meta.KeySharps, _v.Meta.KeyCustom);
            }
            else
            {
                _v.Meta.KeySharps = _v.Octave.ArmKey(_v.Meta.InitialKeySharps);
                if (_v.Octave.HasTranspose)
                    voiceKeyDict[voiceName] = new KeySignature(_v.Meta.KeySharps);
            }

            _openingKeyOverride = null;
            string collectedUnder = _v.Meta.Clef;
            int dynamicsBefore = _dynamics.Count, marksBefore = _musicMarks.Count;
            // The automatic one-line staff of a score of rows alone walks no music: it takes the
            // rows' bars — their lengths, the header's pickup, meters and bar lines
            // (GiveBlankStavesTheRowsBars), as the rows-only clock counts them (RowsOnlyBarLengths).
            staffVoices[voiceName] = RenderSpecParser.IsAutoStaff(voiceName)
                ? ImmutableArray.Create(new Voice(voiceName, ImmutableArray<Measure>.Empty))
                : CollectStaffVoices(voiceName);
            staffCollections.Add(new StaffCollection(voiceName, _v.Cursor.StaffIndex, staffVoiceSlots,
                slotting == VoiceSlotting.AppendedToStaff,
                dynamicsBefore, _dynamics.Count, marksBefore, _musicMarks.Count, bindingIndex));
            if (!collectedPerBinding.TryGetValue(voiceName, out var collections))
                collectedPerBinding[voiceName] = collections = new List<(string, ImmutableArray<Voice>)>();
            collections.Add((collectedUnder, staffVoices[voiceName]));
            if (!onCondensedPerBinding.TryGetValue(voiceName, out var onCondensed))
                onCondensedPerBinding[voiceName] = onCondensed = new List<bool>();
            onCondensed.Add(bindingIndex < bindingsOnCondensed.Count && bindingsOnCondensed[bindingIndex]);

            // A section that OPENS with its own key (`part b { section A { key a … } }`)
            // gives THIS staff its own opening signature — a sibling staff's different
            // opening key must not overwrite it via the shared score key. Overrides the
            // transpose entry above when both apply (the section key is what is written).
            if (_openingKeyOverride is { } openingKey)
                voiceKeyDict[voiceName] = new KeySignature(openingKey.Sharps, openingKey.Custom);
        }

        // Rows collect AFTER the music. A rows-only score has no music to
        // register the section starts — derive them from the row blocks.
        if (pendingChordRows.Count > 0 || pendingLyricsRows.Count > 0)
            EnsureSectionStartsForRows(tree.GetRoot());
        // A chord row reads its degrees in the FILE's key (and the sections' and the music's
        // changes), never a part's header key, wherever it stands in the score — a row is one
        // track that several bands may show (owner's decision 2026-11-20, session 1336):
        // until then the walk left the last part's header tonic in the metadata, and a `chords prog
        // as roman` band under `key c major` over `part a { key d major }` read C G7 Am F as
        // "VII IV7 Vm III" — the D tonic beside C's signature (Lab sessions/p1278/probe/row1.lys).
        _chordNameCollector.KeyByMeasure = BuildKeyTimeline(globalKeyTonicStep);
        _chordNameCollector.SectionStarts = _sectionState.AllStarts;
        // A ROW's bar is as long as the MUSIC's bar at that index, and gridded on its meter.
        // The row grids its slots on the score meter (ChordRhythm / the even spread), so a
        // PICKUP bar — or any bar under a mid-piece meter change the row never saw — came out
        // a whole meter long and priced the bar for that length: amazing-grace's one-beat
        // pickup stood 6.34 staff spaces wider with its chords row than without (MEASURED,
        // session 350, scratch/p351/pk: 20.46 against 14.12 to the first bar line; LilyPond
        // 14.585). The lengths are fitted below (FitRowsToMusicBars); the GRID takes the
        // meter of each bar here (ChordNameCollector.MeterByMeasure, session 1120).
        // LILYPOND-REF: ly/engraver-init.ly:756-759 Timing_translator (\alias Timing) —
        //   the Score holds the one Timing every context reads, so a ChordNames or Lyrics
        //   bar IS the staff's bar, pickup and meter change included.
        var rowNames = new HashSet<string>(_lyricsRowNames);
        foreach (var (rowName, _, _, _) in pendingChordRows)
            rowNames.Add(rowName);
        // …and a score with NO music voice reads the same clock off its structure
        // (RowsOnlyBarLengths): the header's pickup and meter, which no walk applied to a row.
        var rowsOnlyBars = RowsOnlyBarLengths(tree.GetRoot(), staffVoices, rowNames);
        _chordNameCollector.MeterByMeasure = RowMeterTimeline(staffVoices, rowNames, rowsOnlyBars);
        _chordNameCollector.PickupByMeasure = RowPickupTimeline(staffVoices, rowNames, rowsOnlyBars);
        // How many rows of each (track, diagram tuning) the score places: the LAST of them
        // draws the diagrams, the ones above it the names alone — name, name, diagram
        // (ChordNameCollector.DiagramsDrawOnALaterRow).
        Syntax.TuningType? RowDiagramTuning(string rowName)
            => Semantics.ChordDiagramsKey.Resolve(_chordDiagramScope, _chordTuningWord,
                Semantics.ChordDiagramScores.RowStaffWord(tree.GetRoot(), renderSpec, rowName) is { } w
                    ? Tablature.Tunings.Parse(w) : null);
        var rowsLeft = new Dictionary<(string Track, Syntax.TuningType? Tuning), int>();
        foreach (var (rowName, _, _, _) in pendingChordRows)
        {
            var key = (rowName, RowDiagramTuning(rowName));
            rowsLeft[key] = rowsLeft.TryGetValue(key, out int n) ? n + 1 : 1;
        }
        foreach (var (rowName, rowIdx, rowMode, rowFor) in pendingChordRows)
        {
            // A row's diagrams draw on the instrument of the staff it stands directly above
            // (a lead-sheet row: none, so the guitar) — ChordDiagramScores.RowStaffWord.
            _chordNameCollector.RowStaffTuning =
                Semantics.ChordDiagramScores.RowStaffWord(tree.GetRoot(), renderSpec, rowName) is { } rowWord
                    ? Tablature.Tunings.Parse(rowWord) : null;
            var rowKey = (rowName, RowDiagramTuning(rowName));
            _chordNameCollector.DiagramsDrawOnALaterRow = --rowsLeft[rowKey] > 0;
            // (renderSpec is never null on this road — a null test here made the flow analysis
            // doubt it for the rest of the pass: six CS8602/CS8604 from one `== null`.)
            _chordNameCollector.RowNameDrop = ChordRowDrop(tree.GetRoot(), rowName, rowFor);
            SetRowMove();
            var rowMeasures = _chordNameCollector.CollectPart(
                tree.GetRoot(), rowName, rowIdx, _sectionState.StartMeasure, _v.Meta.TimeBeats, _v.Meta.TimeBeatType, rowMode);
            staffVoices[rowName] = ImmutableArray.Create(new Voice(rowName, rowMeasures));
            // The endings the row writes are the score's, as a part's are (one bracket an ending).
            foreach (var ending in _chordNameCollector.RowEndings)
                AddVoltaBracket(ending);
            // …and so are its count and its navigation marks: one a bar, a part's first.
            foreach (var mark in _chordNameCollector.RowScoreMarks)
                if (!HasScoreMarkAt(mark.Type, mark.MeasureIndex))
                    _musicMarks.Add(mark);
            _percentRepeats.AddRange(_chordNameCollector.RowPercents);
            _rowKeys.AddRange(_chordNameCollector.RowKeys);
        }

        // Now that the music is collected, gather the lyrics rows. The wrap bar
        // count is the longest real (non-lyrics-row) part — so a single block whose
        // verses are written flat auto-stacks every `wrapBars` measures.
        if (pendingLyricsRows.Count > 0)
        {
            int wrapBars = 0;
            foreach (var kv in staffVoices)
                if (!_lyricsRowNames.Contains(kv.Key))
                    foreach (var v in kv.Value)
                        wrapBars = Math.Max(wrapBars, v.Measures.Length);
            // The row's grid is written in BARS; a bar a line break split is two measures.
            if (MidBarBreaks is { IsEmpty: false } splits)
                wrapBars = splits.ToLogical(wrapBars);
            foreach (var (name, key, idx, rowSings) in pendingLyricsRows)
            {
                // A row that SINGS a part places its syllables at that part's
                // rhythm: the row is the lyric line of a melody the score does
                // not engrave (the LilyPond shape is \lyricsto over a NullVoice
                // - the moments join the spacing, the notes print nothing). The
                // row's own `sings` wins over the track's default.
                if (Music.LyricBindings.TargetOfRow(tree.GetRoot(), name, rowSings) is { } sings)
                {
                    // The target is a part this score engraves, else a named VOICE of one
                    // (`lyrics en sings alt` — the validator and the fold both take a voice
                    // for a target, so the row does too), else a part it does not engrave.
                    var melody = staffVoices.TryGetValue(sings, out var mv)
                        && mv.Length > 0 && mv[0].Measures.Length > 0
                        ? mv[0].Measures
                        : EngravedVoiceNamed(tree.GetRoot(), sings, staffVoices) is { IsDefaultOrEmpty: false } sungVoice
                        ? sungVoice
                        : default;
                    // A melody no staff shows: collected for the row's rhythm, and kept for the
                    // files (MultiStaffScore.RowMelodies) — the preview sings it (owner's decision
                    // 2026-11-09: `staff m2  lyrics verse sings melody` sings the melody unseen).
                    bool unseen = melody.IsDefaultOrEmpty;
                    if (unseen)
                        melody = CollectMelodyFor(tree, renderSpec, sings);
                    if (!melody.IsDefaultOrEmpty)
                    {
                        _lyricsCollector.CollectBoundRow(tree.GetRoot(), name, idx,
                            melody.ToList(), _sectionState.StartMeasure, _sectionState.AllStarts,
                            voiceKeyDict.TryGetValue(sings, out var sungKey) ? sungKey.Sharps : _v.Meta.InitialKeySharps);
                        staffVoices[key] = ImmutableArray.Create(new Voice(key, SpacerSkeleton(melody)));
                        if (unseen)
                            rowMelodies[idx] = (sings, melody);
                        continue;
                    }
                }
                var rowMeasures = _lyricsCollector.CollectRow(
                    tree.GetRoot(), name, idx, wrapBars, _sectionState.StartMeasure, _v.Meta.TimeBeats, _v.Meta.TimeBeatType,
                    _sectionState.AllStarts);
                spreadLyricsRow = true;     // its syllables spread evenly over the bar (ChordsByBeat)
                staffVoices[key] = ImmutableArray.Create(new Voice(key, rowMeasures));
            }
        }

        // The rows' bar lengths follow the music's (see the remark above the row walk).
        var rowStaffIndex = new Dictionary<string, int>();
        foreach (var (rowName, rowIdx, _, _) in pendingChordRows)
            rowStaffIndex[rowName] = rowIdx;
        foreach (var (_, rowKey, rowIdx, _) in pendingLyricsRows)
            rowStaffIndex[rowKey] = rowIdx;
        PadRowsToTheGrid(staffVoices, rowNames, rowsOnlyBars);
        FitRowsToMusicBars(staffVoices, rowNames, rowsOnlyBars, rowStaffIndex);
        ExtendStavesToTheRows(staffVoices, rowNames, pendingChordRows.Select(r => r.Item1));

        // A rows-only score prints its section labels from the FIRST row's
        // measures (that row is the PrimaryContentStaff fallback the mark
        // merge reads). No-op for mixed scores: the label list only fills
        // when no music registered the sections.
        if (_sectionState.RowLabels.Count > 0)
        {
            string? firstRowName = renderSpec.Items
                .Select(it => it switch
                {
                    ChordRowSpec c => c.PartName,
                    LyricsRowSpec l => l.PartName,
                    _ => null
                })
                .FirstOrDefault(n => n != null && staffVoices.ContainsKey(n));
            if (firstRowName != null
                && staffVoices[firstRowName] is { Length: > 0 } rowVoices
                && rowVoices[0].Measures.Length > 0)
            {
                var ms = rowVoices[0].Measures.ToArray();
                foreach (var (idx, label, pos) in _sectionState.RowLabels)
                {
                    if (idx >= 0 && idx < ms.Length)
                        ms[idx] = ms[idx] with { SectionLabel = label, SectionLabelPosition = pos };
                }
                staffVoices[firstRowName] = ImmutableArray.Create(
                    new Voice(firstRowName, ms.ToImmutableArray()));
            }
        }

        GiveBlankStavesTheRowsBars(staffVoices, rowNames, pendingChordRows.Select(r => r.Item1));
        GiveTheStandInTheMusicsBars(staffVoices, rowNames);

        // Bar lines are score-synchronized: LilyPond's Timing context lives
        // at Score level, so a repeat/double/final bar set by ANY part
        // appears in EVERY part at that measure.
        // LILYPOND-REF: ly/engraver-init.ly — "Timing" alias on Score;
        //   lily/bar-engraver.cc reads Timing.whichBar score-wide.
        // Sync barlines score-wide across EVERY voice (including a staff's extra
        // voices). Voice names are unique (part name, plus a ".N" suffix per
        // intra-staff voice), so a flat dict round-trips cleanly.
        var flatVoices = new Dictionary<string, Voice>();
        foreach (var vs in staffVoices.Values)
            foreach (var v in vs)
                flatVoices[v.Name] = v;
        // A part this score OMITS still contributes score-level barlines (|: :|) and navigation
        // marks. Feed its voices into the barline sync so the repeat propagates onto the drawn
        // rows; the sentinel key keeps them out of the write-back below (only staffVoices' real
        // names are drawn). Its navigation marks are merged into _musicMarks inside the harvest.
        if (harvestStructureMarks)
            foreach (var v in HarvestOmittedStructure(tree, renderSpec))
                flatVoices["omit:" + v.Name] = v;
        // A score with NO staff has no voice that ran ProcessForm, so nothing turned its
        // form's `|: … :|` into a barline anywhere — the grid landed on the right bars but
        // drew none of the lines around them. EnsureSectionStartsForRows recorded them;
        // hand them over as one synthetic voice and the sync above spreads them onto the
        // drawn rows, exactly as it does for an undrawn part's. Added LAST so the pairing
        // scan below still reads a real voice, and behind the same "omit:" sentinel so the
        // write-back never draws it.
        // ⚠️ This is the ONE road for both shapes of a staffless score. The harvest cannot
        // serve the other one: a part-less chord grid (`chords X { section A { … } }`) has
        // no omitted part to collect, and a `|:` written in the FORM is invisible to
        // PartHasStructure either way, since that gate reads a part's MUSIC.
        if (_rowsOnlyFormBars.Count > 0 && _rowsOnlyFormGridBars > 0)
            flatVoices["omit:form-structure"] = new Voice("form-structure",
                Enumerable.Range(0, _rowsOnlyFormGridBars)
                    .Select(i =>
                    {
                        var (start, end) = _rowsOnlyFormBars.TryGetValue(i, out var b)
                            ? b : (BarlineType.None, BarlineType.None);
                        // A `:|` closing bar i met by a `|:` opening bar i+1 is ONE bar line,
                        // `:|:` — the fold MeasureBuilder.FinalizeMeasures does for a staff
                        // voice (the RepeatBoth join; a `:|:` written in the form, or a
                        // block's `:|` right before the next block's `|:`). The rows-only walk
                        // records the two edits on two bars, so they are joined here, or the
                        // grid would carry a RepeatEnd and a RepeatStart where the staffful
                        // twin carries RepeatBoth and None (2026-09-29, 第663 ⒁).
                        bool nextOpens = _rowsOnlyFormBars.TryGetValue(i + 1, out var next)
                            && next.Start is BarlineType.RepeatStart or BarlineType.RepeatBoth;
                        bool prevCloses = _rowsOnlyFormBars.TryGetValue(i - 1, out var prev)
                            && prev.End is BarlineType.RepeatEnd or BarlineType.RepeatBoth;
                        if (end is BarlineType.RepeatEnd or BarlineType.RepeatBoth && nextOpens)
                            end = BarlineType.RepeatBoth;
                        if (start is BarlineType.RepeatStart or BarlineType.RepeatBoth && prevCloses)
                            start = BarlineType.None;
                        return new Measure(ImmutableArray<MusicItem>.Empty, start, end,
                            sectionLabel: null, sourceStart: 0, sourceEnd: 0);
                    })
                    .ToImmutableArray());
        SynchronizeBarlines(flatVoices);
        DropFinalBarWhereTheMusicStopsOffTheBar(flatVoices);
        // The breaks are the score's too (owner's decision 2026-11-13): every part's, shown
        // or not, and every chords track's, on every voice. Not on the omitted parts' own
        // harvest pass — the outer collect asks each place itself, so it can name it.
        if (harvestStructureMarks)
            TakeBreaksFromEveryPart(tree.GetRoot(), flatVoices);
        // The repeat-bar pairing is a SCORE-level fact, so it is read here — after the sync
        // that gives every voice the score's barlines, and including the omitted parts fed
        // in above — from ONE voice, not once per staff.
        foreach (var anyVoice in flatVoices.Values)
        {
            RepeatPairingScanner.Scan(anyVoice, _unpairedRepeatWarnings);
            break;
        }
        foreach (var key in staffVoices.Keys.ToArray())
            staffVoices[key] = staffVoices[key]
                .Select(v => _tabResolver.ResolveVoiceTabTies(flatVoices[v.Name])).ToImmutableArray();

        // A bar a SECTION BOUNDARY splits — a section ending short, the next opening with
        // the rest of that bar — is one bar of the music: its second half continues the bar
        // for the numbering (Measure.ContinuesBar), as the second half of a mid-bar break does.
        MarkBarsSplitBySectionBoundaries(staffVoices, rowNames);

        // A mid-bar rehearsal mark's column is the SCORE's (Measure.MarkColumnTimings): every
        // voice of every staff carries it, as every staff shares LilyPond's paper column.
        if (MarkColumnTimingsByMeasure() is { } markColumns)
            foreach (var key in staffVoices.Keys.ToArray())
                staffVoices[key] = staffVoices[key].Select(v =>
                {
                    var b = v.Measures.ToBuilder();
                    StampMarkColumns(b, markColumns);
                    return v with { Measures = b.ToImmutable() };
                }).ToImmutableArray();

        // Note-bound lyrics attach EXPLICITLY via `staff NAME with lyrics L` — there is
        // NO implicit auto-attach (an unreferenced `lyrics {}` block is a LYS4006 error).
        // Group each staff's `with lyrics` names, align them to that staff's primary
        // voice, and tag them with its staff index so they sit under THAT staff.
        foreach (var group in attachedLyrics.GroupBy(a => (a.StaffIndex, a.StaffVoice)))
        {
            if (staffVoices.TryGetValue(group.Key.StaffVoice, out var lyStaffVoices)
                && lyStaffVoices.Length > 0)
                _lyricsCollector.CollectAttached(
                    tree.GetRoot(), group.Select(a => a.PartName).ToList(),
                    lyStaffVoices[0].Measures.ToList(), group.Key.StaffIndex,
                    NamedVoiceTracks(tree.GetRoot(), group.Key.StaffVoice, lyStaffVoices),
                    _sectionState.StartMeasure, _sectionState.AllStarts,
                    renderSpec.VerseVoiceMapOf(group.Key.StaffVoice),
                    voiceKeyDict.TryGetValue(group.Key.StaffVoice, out var staffKey) ? staffKey.Sharps : _v.Meta.InitialKeySharps);
        }
        _chordNameCollector.KeyByMeasure = BuildKeyTimeline(globalKeyTonicStep);
        _chordNameCollector.SectionStarts = _sectionState.AllStarts;
        // (The nameless `chords { }` auto-attach is gone — LYS0032. It was the one
        // band a score never placed, and its "co-written staff" association was a
        // hard-coded staff 0 on any multi-staff score.)
        foreach (var (attachedPart, attachedStaff, attachedMode, staffVoice) in attachedChords)
        {
            _chordNameCollector.RowStaffTuning =
                Semantics.ChordDiagramScores.StaffWord(tree.GetRoot(), renderSpec, staffVoice, attachedPart) is { } staffWord
                    ? Tablature.Tunings.Parse(staffWord) : null;
            _chordNameCollector.RowNameDrop = ChordRowDrop(tree.GetRoot(), attachedPart,
                renderSpec.ChordRowFor(attachedPart, staffVoice));
            SetRowMove();
            // The file's key here too (owner's decision 2026-11-20 below).
            _chordNameCollector.KeyByMeasure = BuildKeyTimeline(globalKeyTonicStep);
            _chordNameCollector.CollectAttached(
                tree.GetRoot(), attachedPart, _sectionState.StartMeasure, attachedStaff,
                _v.Meta.TimeBeats, _v.Meta.TimeBeatType, attachedMode);
        }

        // Phase 3: Build staff groups from render spec
        // A combinedStaff also reports how it re-addressed its parts, because building it
        // is where the two streams are rewritten (see CombinedStaffAddressing).
        var combinedAddressings = new List<CombinedStaffAddressing>();
        // A condensed staff's parts each walked their own key / time / clef: one staff
        // takes one of each at a moment (the first part's), the rest are junked here.
        // …and one dynamic, one hairpin where its parts wrote the same one. Before the changes
        // are junked: the dynamics' item indices count the items as they were collected.
        JunkCondensedStaffDuplicateDynamics(staffCollections, staffVoices);
        // ⚠️ The junk below rewrites staffVoices' entry of a PART, and a part shown on a
        // condensed staff AND on a staff of its own has one entry for both: its own staff lost
        // its key and meter changes too (the alto of `condensedStaff { sop alt }` beside
        // `staff alt`: no new key signature where the section changes key), while the words
        // under it had been placed by item index BEFORE the junk — so in every bar that opens
        // with a change the words stood one note late, the first note's on the second and the
        // last falling off the bar. Nobody writes that score, but Lily# does: a `singer` line
        // on a part a condensed staff shows reads its words off a staff added for the part
        // (LyricSinger.WithSungWords), so the alto of a vocal score was handed to the singing
        // engine with the first note of three sections wordless, and NEUTRINO refused the
        // phrase ("Failed to load phrase data"; owner, 2026-11-13, kaze.lys). The part's own
        // staff takes its voices as they stood before the junk (VoicesFor).
        var beforeTheJunk = new Dictionary<string, ImmutableArray<Voice>>(staffVoices);
        JunkCondensedStaffDuplicateChanges(renderSpec, staffVoices, voiceKeyDict, staffCollections);
        ImmutableArray<StaffGroup> staffGroups;
        // A condensed staff packs its parts' accidentals into one column as it is built
        // (RenderSpec.ToStaffGroups), under the same two scopes ResolveStaffColumns opens for
        // a part's own voices: the packing reads the engraving style and the music font's
        // head boxes. ToStaffGroups is lazy, so the scopes must outlive the ToImmutableArray.
        // A part shown on several staves is collected for each, under that staff's clef, but
        // the passes above finish only staffVoices' entry — the last collection (its voices
        // share their names with the others, so the barline sync's flat table cannot tell
        // them apart). A staff whose collection stood under ANOTHER clef takes the finished
        // measures with its own collection's items in them: its notes' places and its own
        // clef changes, the bar's barlines, numbering and marks the score's. In binding order,
        // the order ToStaffGroups asks in. A part shown once takes staffVoices' as it always did.
        var handedOut = new Dictionary<string, int>();
        ImmutableArray<Voice> VoicesFor(string name)
        {
            // A lyrics track on several rows: each row its own voice, met in binding order.
            if (lyricsRowsSeen.TryGetValue(name, out int rowCount) && rowCount > 1)
            {
                int nth = handedOut.GetValueOrDefault(name);
                handedOut[name] = nth + 1;
                // The voice is named by its key until here: the barline sync reads voices by name.
                return staffVoices[RowKey(name, Math.Min(nth, rowCount - 1))].Select(row => row with { Name = name }).ToImmutableArray();
            }
            var finished = staffVoices.TryGetValue(name, out var v) ? v
                : ImmutableArray.Create(new Voice(name, ImmutableArray<Measure>.Empty));
            if (!collectedPerBinding.TryGetValue(name, out var each) || each.Count < 2)
                return finished;
            int k = handedOut.TryGetValue(name, out var n) ? n : 0;
            handedOut[name] = k + 1;
            // A staff of the part's own, where a condensed staff shows the part too: its own
            // key, meter and clef changes, not the condensed staff's one of each.
            if (onCondensedPerBinding.TryGetValue(name, out var onCondensed) && k < onCondensed.Count && !onCondensed[k]
                && beforeTheJunk.TryGetValue(name, out var own))
                finished = own;
            if (k >= each.Count - 1 || each[k].Clef == each[^1].Clef)
                return finished;
            return WithItemsOf(finished, each[k].Voices);
        }
        using (EngravingStyle.Use(_v.Meta.Paper.Style))
        using (Layout.MusicFont.Use(Layout.MusicFonts.Of(_v.Meta.Fonts)))
        {
            var partDynamics = CombinedPartDynamics(staffCollections, renderSpec.GetBindingsOnCombinedStaves());
            staffGroups = renderSpec.ToStaffGroups(VoicesFor,
                combinedAddressings,
                name => partDynamics.TryGetValue(name, out var queue) && queue.Count > 0 ? queue.Dequeue() : null)
                .ToImmutableArray();
        }
        // A staff built from SEVERAL parts (condensed, combined) owes the accidentals its parts'
        // voices did not decide against each other — each part's own pass ran per part
        // (ResolveStaffColumns). A staff that holds one part's voices as they are is skipped:
        // its pass already ran on exactly these voices.
        {
            var partVoices = staffVoices.Values.Concat(beforeTheJunk.Values).ToList();
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            if (st.IsTab || st.Voices.Length < 2 || partVoices.Any(v => v == st.Voices))
                                return st;
                            var owed = StaffAccidentals.Apply(st.Voices, _accidentalStyle);
                            return owed == st.Voices ? st : st with { Voices = RepackAccidentalColumns(owed) };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // Per-staff facts only the collector knows, stamped onto the staves the render
        // spec just built (a staff is keyed by its primary voice's name):
        //   · the transposed part's own key — concert staves keep null and fall back to
        //     the score key;
        //   · the offset of the `clef` that set this staff, so each staff's line-start
        //     clef carries its OWN data-pos instead of the score sharing one.
        if (voiceKeyDict.Count > 0 || voiceClefPosDict.Count > 0)
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            if (voiceKeyDict.TryGetValue(st.PrimaryVoice.Name, out var k))
                                st = st with { PerStaffKeySignature = k };
                            if (voiceClefPosDict.TryGetValue(st.PrimaryVoice.Name, out var cp) && cp > 0)
                                st = st with { ClefPosition = cp };
                            return st;
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();

        // Size each lyrics text row's band to its tallest verse stack, so a
        // multi-verse row (auto-wrapped, or 1番/2番/3番) reserves room for verse 2+
        // instead of overlapping the staff below. Staff order matches the global
        // staff index the lyrics were tagged with (GetVoiceNames == ToStaffGroups).
        var rowVerses = new Dictionary<int, int>();
        foreach (var ly in _lyricsCollector.Lyrics)
            if (ly.IsLyricsRow)
                rowVerses[ly.StaffIndex] = Math.Max(
                    rowVerses.TryGetValue(ly.StaffIndex, out var mv) ? mv : 0, ly.VerseNumber);
        if (rowVerses.Count > 0)
        {
            int gsi = 0;
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            int idx = gsi++;
                            // Every LYRIC row is tagged (it lays out as a staff
                            // with the lines removed); the verse count grows its
                            // band beyond the first line.
                            // ...and it takes the Lyrics context's affinity, UP, where
                            // Staff.CreateTextRow left it at the ChordNames default of DOWN.
                            // LILYPOND-REF: ly/engraver-init.ly:648 Lyrics staff-affinity = UP.
                            return st.IsTextRow && rowVerses.TryGetValue(idx, out var verses)
                                ? st with
                                {
                                    TextRowVerses = verses,
                                    IsLyricsTextRow = true,
                                    StaffAffinity = Layout.StaffAffinityDirection.Up,
                                }
                                : st;
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // A score with NO spaceable staff — rows only — makes its FIRST row spaceable. That
        // is what puts a rows-only sheet into the same alignment as every other page: the
        // first row is the anchor the page's springs attach to and the rows below it are the
        // loose lines of its run, spaced by their own specs against its ink (a chord row's
        // names AND diagrams; LayoutEngine.ClassifySystem, LyricEngraver.DistributeLooseLines).
        // Until 2026-10-31 the two rows were stacked by a flat band gap that never read the
        // chord row's skyline (MultiStaffLayouter.TextRowPairGap 0.6), so a written diagram —
        // ~6 ss of ink hanging out of the row's 2.5 ss band — printed through the lyrics
        // (owner's report, Downloads/lyrics.lys).
        // LILYPOND-REF: lily/page-layout-problem.cc:728-730 Page_layout_problem::append_system
        //   — "Corner case: there was only one staff, and it wasn't spaceable.
        //      if (!found_spaceable_staff && elts.size ()) mark_as_spaceable (elts[0]);"
        //   and :1180-1183 mark_as_spaceable — set_property (g, "staff-affinity", SCM_BOOL_F).
        // MEASURED (audit/lp-geometry/probes/staffless-fretboards.ly, 2.26.0): book SFL1
        //   (ChordNames over Lyrics, no staff) dumps the ChordNames line's staff-affinity as #f
        //   and the Lyrics line 5.500000 below it refpoint to refpoint — the Lyrics context's
        //   nonstaff-relatedstaff-spacing basic-distance, i.e. the step a Lyrics line takes
        //   under a SPACEABLE line; book CHL1 (chord-lyric-run.ly), the same two lines between
        //   two staves, reads 2.320115 — the loose/loose step. One rule, two numbers.
        // ⚠️ THE SCORE'S FIRST ROW, where LilyPond takes each SYSTEM's first live element
        //   (filter_dead_elements runs before :660). A row hara-kiri hides on some system
        //   leaves that system with no spaceable line, and its rows keep their bands there
        //   (ClassifySystem's `leading` arm) — the regime this sheet had everywhere before.
        if (!staffGroups.Any(sg => sg.Staves.Any(st => Layout.StaffAffinity.IsSpaceable(st.StaffAffinity))))
        {
            bool promoted = false;
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            if (promoted) return st;
                            promoted = true;
                            return st with { StaffAffinity = null };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // Resolve tab string numbers per tab staff (tuning-dependent): explicit
        // \N kept, a pitch written with \N earlier in the bar keeps that string, the
        // rest are planned over the whole voice (TabFingeringPlanner). Done here so the layout and every
        // render pass (fret number, stem, beam) read one consistent string.
        // A tablature context ALSO has no Accidental_engraver (ly/engraver-init.ly:1189,
        // :1213), so the same per-tab-staff copy of the voice drops every accidental —
        // see TabResolver.RemoveAccidentals for what they were reserving.
        // The global staff index is walked in the order the staves were collected (the same
        // walk as the ottava pass below), so each tab staff finds the falls written on its
        // own primary voice: a fall slides the finger off, and the hand is free after it.
        {
            int tabStaffIndex = 0;
            // The parts some NOTATION staff of this score draws: a part drawn on a tab staff
            // only spaces its grace runs by their fret digits (StampTabGraceDigits).
            var notationParts = new HashSet<string>();
            foreach (var sg in staffGroups)
                foreach (var st in sg.Staves)
                    if (!st.IsTab && !st.IsTextRow)
                        foreach (var v in st.Voices)
                            notationParts.Add(v.Name);
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            int staffIndex = tabStaffIndex++;
                            if (!st.IsTab || !st.Tuning.HasValue)
                                return st;
                            var falls = _articulations
                                .Where(a => a.Type == ArticulationType.Fall
                                            && a.StaffIndex == staffIndex && a.VoiceIndex == 0)
                                .Select(a => (a.MeasureIndex, a.ItemIndex))
                                .ToHashSet();
                            // The notes a hammer-on or a pull-off starts from: its two notes are
                            // one string's (TabResolver.ResolveTabStrings, legatos).
                            HashSet<(int, int)>? legatos = null;
                            foreach (var a in _articulations)
                                if (a.Type is ArticulationType.HammerOn or ArticulationType.PullOff
                                    && a.StaffIndex == staffIndex && a.VoiceIndex == 0)
                                    (legatos ??= []).Add((a.MeasureIndex, a.ItemIndex));
                            var resolved = st with { Voices = st.Voices.SetItem(0, TabResolver.RemoveAccidentals(
                                _tabResolver.ResolveTabStrings(st.PrimaryVoice, st.Tuning.Value,
                                    st.TabSourceClef, st.Transposition, falls, st.TabCapo, legatos))) };
                            bool tabOnly = true;
                            foreach (var v in resolved.Voices)
                                if (notationParts.Contains(v.Name))
                                    tabOnly = false;
                            // A fingering belongs to the staff when one stands beside the tab: the
                            // tab's copy of the part printed it a second time, over the fret
                            // numbers (grammar evaluation 4, 2026-11-13, rock/r-06). A tab alone
                            // keeps it. LILYSHARP-OWN.
                            // Every voice's, since session 1265 lays out every voice's digits
                            // (until then only the first voice's were drawn, so only they were
                            // taken off).
                            return tabOnly ? StampTabGraceDigits(resolved, staffIndex)
                                : resolved with { Voices = ImmutableArray.CreateRange(resolved.Voices, TabResolver.RemoveFingerings) };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // Ottava DISPLAY transposition per staff (see OttavaTransposer): notes
        // under an 8va draw an octave lower (etc.) while sounding at the written
        // pitch. Each staff transposes only the spans authored on ITS OWN staff.
        // The global staff index is walked in the same order as the lyrics
        // band-sizing above, matching each mark's StaffIndex.
        {
            int ottavaStaffIndex = 0;
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            var spans = DetectOttavaSpans(ottavaStaffIndex++);
                            if (spans.Count == 0)
                                return st;
                            var transposed = st.Voices
                                .Select(v => OttavaTransposer.Transpose(v, spans)).ToImmutableArray();
                            // The drawn-position half of the staff's accidentals reads where the
                            // heads now stand (StaffAccidentals ⑵); the staff's accidental
                            // columns are packed again when it adds any.
                            if (!st.IsTab)
                            {
                                var owed = StaffAccidentals.Apply(transposed, _accidentalStyle,
                                    st.Voices.Length > 0 && voiceKeyDict.TryGetValue(st.Voices[0].Name, out var partKey)
                                        ? partKey
                                        : new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom));
                                if (owed != transposed)
                                    transposed = RepackAccidentalColumns(owed);
                            }
                            return st with { Voices = transposed };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // @cross: the notes that move to another staff, read under that staff's clef. After the
        // ottava pass, whose display shift they keep.
        if (_crossStaffItems.Count > 0)
            staffGroups = MoveCrossStaffNotes(staffGroups, st =>
                st.Voices.Length > 0 && voiceKeyDict.TryGetValue(st.Voices[0].Name, out var partKey)
                    ? partKey
                    : new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom));

        // The main-note chord symbols the grace symbols are rodded to (session 964), by the
        // same global staff index.
        {
            int gsi = 0;
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            int idx = gsi++;
                            var stamped = StampGraceMainChordNames(st.Voices, idx);
                            return stamped == st.Voices ? st : st with { Voices = stamped };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }

        // The grace groups' heads as the staves' voices now have them (StaffAccidentals added
        // some), by the global staff index the groups carry — the walk order above.
        {
            var stavesInOrder = staffGroups.SelectMany(sg => sg.Staves).ToList();
            StaffAccidentals.SyncGraceNotes(_graceNotes, si => si >= 0 && si < stavesInOrder.Count
                ? stavesInOrder[si].Voices : default);
            // …and the runs @cross moved whole take the staff they are drawn on (session 1122).
            if (_crossStaffItems.Count > 0)
                StampMovedGraceRuns(stavesInOrder);
        }

        // A run that starts after another of the same moment, in any staff, draws flags
        // (GraceColumnInfo.StartsAfterGraceGroup) — before the companions copy the columns.
        {
            var before = staffGroups.SelectMany(sg => sg.Staves).Select(st => st.Voices).ToImmutableArray();
            var after = StampLateGraceRuns(before);
            if (after != before)
            {
                int lsi = 0;
                staffGroups = staffGroups
                    .Select(sg => sg with { Staves = sg.Staves.Select(st => st with { Voices = after[lsi++] }).ToImmutableArray() })
                    .ToImmutableArray();
            }
        }

        // The staff columns two voices' graces SHARE (HANDOFF §2 U8b): paired by moment, shifted
        // apart by Note_collision, their accidentals packed as one column — on both copies, after
        // the accidentals are final.
        {
            int gsi = 0;
            staffGroups = staffGroups
                .Select(sg => sg with
                {
                    Staves = sg.Staves
                        .Select(st =>
                        {
                            int idx = gsi++;
                            var stamped = StampGraceCompanions(st.Voices, idx);
                            return stamped == st.Voices ? st : st with { Voices = stamped };
                        })
                        .ToImmutableArray()
                })
                .ToImmutableArray();
        }
        var content = CaptureScoreContent(
            staffGroups.SelectMany(sg => sg.Staves).SelectMany(st => st.Voices)
                .Select(v => v.Measures.Length).DefaultIfEmpty(0).Max());
        // The voice-addressed islands were collected in each part's own terms; on a
        // combined staff that is not where they ended up. Translated HERE, on the finished
        // lists, because it is the last moment both things are known — the routing, which
        // only the staff build has, and the paired trill spanners, which only
        // CaptureScoreContent has. Everything the collector did with those addresses
        // BEFORE this point (ProbeTupletBrackets, feeding the beam stem resolution) read
        // the parts as they were collected, which is the space they are still in there.
        if (combinedAddressings.Count > 0)
        {
            var builtStaves = staffGroups.SelectMany(sg => sg.Staves).ToList();
            content = CombinedStaffReaddress.Apply(content, combinedAddressings, (s, v) =>
                s >= 0 && s < builtStaves.Count && v >= 0 && v < builtStaves[s].Voices.Length
                    ? builtStaves[s].Voices[v].Measures : default,
                _combinedStaffUnengravedHairpinMarks);
        }
        // …and a mark on an empty chord after a voice's last, full bar stands on that bar's
        // end — on the final addresses too (TrailingMarks says why).
        {
            var finalStaves = staffGroups.SelectMany(sg => sg.Staves).ToList();
            content = TrailingMarks.OntoTheLastBar(content, (s, v) =>
                s >= 0 && s < finalStaves.Count && v >= 0 && v < finalStaves[s].Voices.Length
                    ? finalStaves[s].Voices[v].Measures : default);
        }
        // @arpeggio(cross): each one's line is run down to the staff below — on the finished
        // staves and the final addresses, every collect (CrossArpeggios says why here).
        if (CrossArpeggios.Any(content.Arpeggios))
        {
            (staffGroups, var connected) = CrossArpeggios.Connect(staffGroups, content.Arpeggios);
            content = content with { Arpeggios = connected };
        }
        // A score of one-line staves, which show no signature: the key in words
        // over the first bar and each change (KeyNameMarks; owner's request 2026-11-16). After
        // every other mark, so the indices they are read by stay.
        if (spreadLyricsRow && ChordsByBeat(staffGroups))
            content = content with { ChordNames = content.ChordNames.Select(c => c.IsChordRow && c.UseTiming ? c with { PlacedByBeat = true } : c).ToImmutableArray() };
        if (KeyNameMarks.Wanted(staffGroups))
            content = content with { MusicMarks = KeyNameMarks.Add(content.MusicMarks, staffGroups,
                tree.GetRoot(), _sectionHeaders, _sectionState.AllStarts, _rowKeys) };
        var built = ScoreAssembler.BuildMultiStaffScore(staffGroups, content);
        // The rows' unseen melodies ride on the model for the files (almost always none: no copy then).
        if (rowMelodies.Count > 0)
            built = built with { RowMelodies = rowMelodies.ToImmutable() };
        // The notes the words hold a syllable over ride on the model too, for the voices (no copy when none).
        return _lyricsCollector.Holds.Count == 0 ? built : built with { HeldLyrics = _lyricsCollector.Holds.ToImmutableArray() };
    }

    /// <summary>
    /// A score of ONE staff, as the single-staff road wraps it (SvgGenerator.CollectScore), with
    /// the key in words when that staff shows no signature (<see cref="KeyNameMarks"/>; owner's
    /// request 2026-11-16: <c>score { staff m as lines 1 }</c> printed no key, which the same
    /// staff under a chords row did). After every other mark, as CollectMultiStaff adds them.
    /// </summary>
    internal MultiStaffScore WithKeyNames(MultiStaffScore score, SyntaxTree tree) =>
        KeyNameMarks.Wanted(score.StaffGroups)
            ? score with { MusicMarks = KeyNameMarks.Add(score.MusicMarks, score.StaffGroups,
                tree.GetRoot(), _sectionHeaders, _sectionState.AllStarts, _rowKeys) }
            : score;

    /// <summary>
    /// The structure a part contributes is SCORE-LEVEL even when the part isn't drawn: navigation
    /// / rehearsal marks (segno / D.S. / …) and repeat barlines (|: :|) — every part shares the bar
    /// grid and repeats / navigates together. This collects the parts this score OMITS from an
    /// isolated pass against the SAME form (so bar indices match), merges the navigation marks the
    /// score is missing into <see cref="_musicMarks"/>, and RETURNS the omitted parts' voices so
    /// the caller feeds them to <see cref="SynchronizeBarlines"/> — that existing score-wide sync
    /// then propagates their repeat barlines onto the drawn rows. Voltas (spanning brackets, not a
    /// per-measure barline) remain a follow-up.
    /// </summary>
    /// <param name="tree">The file.</param>
    /// <param name="renderSpec">The score being collected: what it binds is drawn.</param>
    /// <param name="drawnPart">On the single-staff road — a part sheet — the one drawn part's
    /// measures: an omitted part's tempo word and text spanner (<c>@rit</c>) are then printed on
    /// it too, re-addressed to its notes (<see cref="OntoTheDrawnPart"/>). Null on the
    /// multi-staff road, where the score-level marks alone are taken.</param>
    private IReadOnlyList<Voice> HarvestOmittedStructure(SyntaxTree tree, RenderSpec renderSpec,
        IReadOnlyList<Measure>? drawnPart = null)
    {
        // ⚠️ THE ANSWER IS ALMOST ALWAYS "NOTHING": 2,092 calls over the reader's corpus
        // (1.13 a keystroke), every one of them empty, at 1,224 B a call (measured session
        // 489). So nothing is built until a part is found that is undrawn AND structured.
        // Same parts, same order, same test as the LINQ chain this replaced: each name once,
        // at its FIRST declaration (Distinct kept the first; PartHasStructure looks the part
        // up by name and so always read the first).
        var root = tree.GetRoot();
        List<string>? omitted = null;
        foreach (var part in root.ChildNodesOfKind<PartDeclarationSyntax>())
        {
            var name = part.Name.Text;
            if (renderSpec.BindsVoice(name) || !IsFirstPartNamed(root, part, name))
                continue;
            if (PartHasStructure(root, name) || PartHasScoreWideMarks(root, name))
                (omitted ??= new List<string>()).Add(name);
        }
        if (omitted is null)
            return System.Array.Empty<Voice>();

        // Isolated pass: draw ONLY the omitted parts against the SAME form, so their structure
        // lands on the same bar indices this score uses. A fresh collector keeps its state
        // separate, and the inner call skips the harvest so it can't recurse. In the
        // incremental session the pass rides the "harvest" resume channel (finding 3-5)
        // instead of walking the omitted parts' whole book per keystroke.
        var items = omitted
            .Select(n => (RenderItemSpec)new SingleStaffSpec(new StaffSpec(ClefType.Treble, n)))
            .ToImmutableArray();
        MultiStaffScore harvested;
        HarvestFailure = null;
        try { harvested = CollectNested("harvest", tree, renderSpec with { Items = items }, harvestStructureMarks: false); }
        catch (Exception e)
        {
            // A harvest failure must never break the render — but the score then lacks every
            // mark, repeat and volta the unshown parts write, so it is said (LYS4090,
            // HarvestFailureValidator; external review 2026-12-21, item 20: it was silent).
            HarvestFailure = new HarvestFailureWarning(omitted.ToImmutableArray(), e.Message);
            return System.Array.Empty<Voice>();
        }

        var harvestedPrimary = harvested.StaffGroups.SelectMany(g => g.Staves).Select(s => s.PrimaryVoice).ToList();
        bool spanTaken = false;
        foreach (var harvestedMark in harvested.MusicMarks)
        {
            var mark = harvestedMark;
            bool scoreWide = mark.Type is MusicMarkType.Tempo
                or MusicMarkType.TextSpanStart or MusicMarkType.TextSpanStop;
            if (!IsStructuralMark(mark.Type) && !scoreWide)
                continue;
            if (_musicMarks.Any(m => m.Type == mark.Type && m.MeasureIndex == mark.MeasureIndex
                    && m.SourcePosition == mark.SourcePosition))
                continue;
            // A navigation mark and a repeat's count are printed once a bar: the one a drawn
            // part writes there stands (the music walk's own rule, HasScoreMarkAt).
            if (mark.Type != MusicMarkType.Rehearsal && IsStructuralMark(mark.Type)
                && HasScoreMarkAt(mark.Type, mark.MeasureIndex))
                continue;
            // A rehearsal mark and a tempo are the SCORE's (LilyPond engraves RehearsalMark and
            // MetronomeMark in the Score context, once above the system and on every extracted
            // part), so a part sheet prints the ones written in a part it does not show
            // (owner-approved 2026-11-13, grammar evaluation 3: the quartet's second violin
            // lost the first violin's "A" and "Più mosso"). One a moment: where the drawn parts
            // already write theirs there, that one stands.
            // LILYPOND-REF: ly/engraver-init.ly \context Score — \consists Mark_engraver, \consists Metronome_mark_engraver.
            if (mark.Type is MusicMarkType.Rehearsal or MusicMarkType.Tempo
                && _musicMarks.Any(m => m.Type == mark.Type && m.MeasureIndex == mark.MeasureIndex
                    && SameMoment(m.AnchorTiming, mark.AnchorTiming)))
                continue;
            if (scoreWide)
            {
                // A text spanner (rit., accel., poco rit.) belongs to its staff, in LilyPond too:
                // LILYSHARP-OWN, it is printed on a part SHEET whose part does not write one in
                // that bar, because the player of that part slows with the others. In a score of
                // several staves the staff that wrote it carries it, or — unshown — nobody does.
                // (An end is taken only with its start: one the sheet did not take closes nothing.)
                if (mark.Type == MusicMarkType.TextSpanStart)
                    spanTaken = drawnPart != null && mark.SpanFamily == default
                        && !_musicMarks.Any(m => m.Type == MusicMarkType.TextSpanStart && m.MeasureIndex == mark.MeasureIndex);
                if (mark.Type != MusicMarkType.Tempo && !spanTaken)
                    continue;
                if (drawnPart != null && OntoTheDrawnPart(mark, harvestedPrimary, drawnPart) is { } moved)
                    mark = moved;
                else if (mark.Type != MusicMarkType.Tempo)
                {
                    spanTaken = false;
                    continue;
                }
                if (mark.Type == MusicMarkType.TextSpanStop)
                    spanTaken = false;
            }
            _musicMarks.Add(mark);
        }

        // Volta brackets ([1.] [2.]) are system-level like navigation marks — merge the ones the
        // score is missing (a part the score draws already contributed its own, deduped here).
        foreach (var volta in harvested.VoltaBrackets)
            AddVoltaBracket(volta);

        var harvestedVoices = harvested.StaffGroups.SelectMany(g => g.Staves).SelectMany(s => s.Voices).ToList();
        // Kept for the mid-bar break table: these voices are synchronised by measure index
        // with the drawn ones, so a bar the score splits must be splittable here too.
        _harvestedVoices.AddRange(harvestedVoices);
        return harvestedVoices;
    }

    /// <summary>Runs one NESTED collect (finding 3-5): in the incremental session it
    /// rides the named resume channel — a planned resume adopts the channel baseline's
    /// unchanged prefix, a full run re-records the channel — and without a session it
    /// is exactly the historical fresh-collector call. THE ABORT CONTRACT: a resumed
    /// nested collect that bails on structural drift falls back to a FULL nested
    /// collect here, before any caller's catch-all can turn the bail into an empty
    /// result (an empty harvest would silently drop the score's repeat barlines).</summary>
    private MultiStaffScore CollectNested(string channelKey, SyntaxTree tree, RenderSpec spec,
        bool harvestStructureMarks, bool blankMeter = false)
    {
        MultiStaffScore Finish(MultiStaffScore s) => blankMeter ? MeterStencil.Blank(s) : s;

        // The nested collect cuts the bars the OUTER one does, and never discovers its own:
        // Empty while the outer collect is still discovering (its first pass), the settled
        // table on its second (MidBarBreakTable's remarks).
        var seeded = MidBarBreaks ?? MidBarBreakTable.Empty;

        if (NestedResume?.Begin(channelKey) is not { } begun)
            return Finish(new MeasureCollector { BeamMemo = BeamMemo, SeededMidBarBreaks = seeded, RecordsPitchTrace = RecordsPitchTrace, OctaveOverride = OctaveOverride, WrittenKeyObserver = WrittenKeyObserver, ShapeNotesObserver = ShapeNotesObserver }
                .CollectMultiStaff(tree, spec, harvestStructureMarks));

        if (begun.IsResume)
        {
            try
            {
                return Finish(new MeasureCollector { WalkProbe = begun.Probe, BeamMemo = BeamMemo, SeededMidBarBreaks = seeded, RecordsPitchTrace = RecordsPitchTrace, OctaveOverride = OctaveOverride, WrittenKeyObserver = WrittenKeyObserver, ShapeNotesObserver = ShapeNotesObserver }
                    .CollectMultiStaff(tree, spec, harvestStructureMarks));
            }
            catch (CollectResumeAbortException)
            {
                // Structural drift the plan-time guards could not see: run full below
                // (which also re-records the channel's baseline).
            }
            begun = (CollectWalkProbe.Recorder(), false);
        }

        var sub = new MeasureCollector { WalkProbe = begun.Probe, BeamMemo = BeamMemo, SeededMidBarBreaks = seeded, RecordsPitchTrace = RecordsPitchTrace, OctaveOverride = OctaveOverride, WrittenKeyObserver = WrittenKeyObserver, ShapeNotesObserver = ShapeNotesObserver };
        var result = sub.CollectMultiStaff(tree, spec, harvestStructureMarks);
        // A nested collect cut under a settled table must not be resumed under a later one —
        // unless its channels serve one table only (the keystroke path's split collector,
        // whose channels are dropped whenever the table changes).
        if (!seeded.IsEmpty && !NestedResume!.ServesOneTable)
            sub.MarkWalkRecordingsIneligible();
        NestedResume!.Complete(channelKey, begun.Probe, sub);
        return Finish(result);
    }

    /// <summary>True when <paramref name="partName"/> writes score-level structure (a navigation
    /// mark, an inline volta, a repeat barline or a break directive) in its music — the cheap gate that skips the
    /// isolated harvest pass when there is nothing to harvest. A part's music has TWO spellings
    /// (GRAMMAR §7: by-part cells inside <c>part X { section A { … } }</c>, by-section
    /// cells inside <c>section A { X { … } }</c>), and the gate must read BOTH: it used to scan
    /// only the part DECLARATION's subtree, so a repeat barline written in the by-section
    /// spelling — the fixture idiom — never opened the harvest and the omitted part's repeats
    /// silently vanished from the drawn score (measured 2026-08-27: the two spellings of one
    /// book rendered different pages; UnrenderedPartStructureMarkTests' by-section twins pin
    /// the repair). The harvest itself always handled both — ProcessSectionBody walks
    /// by-section cells first and falls back to by-part cells — only this gate was blind.
    /// Structure the part reaches only through a PHRASE REFERENCE (<c>hook</c> where
    /// <c>phrase hook { |: … :| }</c>) counts too: the harvest's nested collect expands
    /// references (ExpandVariable) and carries the structure correctly — measured
    /// 2026-08-27 by forcing the gate open with a direct mark — so a gate blind to them
    /// silently dropped exactly that book's repeats. The gate walks the referenced
    /// phrase bodies transitively (visited set: phrase DAGs share and cycle-guard
    /// elsewhere; first declaration of a duplicate name wins, as in CollectDefinitions).
    /// A reference that resolves to no phrase declaration contributes nothing.</summary>
    private static bool PartHasStructure(SyntaxNode root, string partName)
    {
        // Green finder (kind pre-filter, red type test stays the authority):
        // this gate runs per part per collect, and the red DescendantNodes walk
        // materialized the part's whole subtree just to type-test it. One walk
        // answers both questions — written structure, and which phrases are
        // referenced (scanned after, so a direct hit never pays the phrase walk).
        // The reference list is made on the first reference: most parts reach none.
        static bool ScanScope(SyntaxNode scope, ref List<string>? refs)
        {
            foreach (var n in scope.GreenSites(static g => (
                    g.Kind is SyntaxKind.NavigationMark or SyntaxKind.InlineVolta
                        or SyntaxKind.Barline or SyntaxKind.VariableReference or SyntaxKind.Break,
                    Descend: true)))
            {
                switch (n)
                {
                    // …and a break directive (owner's decision 2026-11-13): the score breaks
                    // where a part it does not show says (TakeBreaksFromEveryPart).
                    case NavigationMarkSyntax or InlineVoltaSyntax or BreakSyntax:
                        return true;
                    case BarlineSyntax bl when bl.BarText.Contains(':'):
                        return true;
                    case VariableReferenceSyntax vr:
                        (refs ??= new List<string>()).Add(vr.Name.Text);
                        break;
                }
            }
            return false;
        }

        List<string>? refs = null;
        PartDeclarationSyntax? part = null;
        foreach (var p in root.ChildNodesOfKind<PartDeclarationSyntax>())
        {
            if (p.Name.Text == partName)
            {
                part = p;
                break;
            }
        }
        if (part != null && ScanScope(part, ref refs))
            return true;
        // The by-section cells: direct children of each section declaration, the
        // same discovery ProcessSectionBody's own loop uses (grammar guarantee there).
        foreach (var section in root.ChildNodesOfKind<SectionDeclarationSyntax>())
            foreach (var child in section.ChildNodes())
                if (child is PartBlockSyntax pb && pb.Name == partName && ScanScope(pb, ref refs))
                    return true;
        if (refs is null)
            return false;

        // Referenced phrase bodies, transitively. Each body is scanned at most once
        // per call (visited), and the declaration map is built only when a reference
        // actually occurred.
        Dictionary<string, PhraseDeclarationSyntax>? phrases = null;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(refs);
        while (queue.Count > 0)
        {
            var name = queue.Dequeue();
            if (!visited.Add(name))
                continue;
            phrases ??= root.ChildNodes().OfType<PhraseDeclarationSyntax>()
                .GroupBy(p => p.Name.Text, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            if (!phrases.TryGetValue(name, out var decl))
                continue;
            List<string>? inner = null;
            if (ScanScope(decl.Body, ref inner))
                return true;
            if (inner != null)
                foreach (var n in inner)
                    queue.Enqueue(n);
        }
        return false;
    }

    /// <summary>Whether <paramref name="part"/> is the first part declaration named
    /// <paramref name="name"/> — a later duplicate was dropped by the harvest's Distinct.</summary>
    private static bool IsFirstPartNamed(SyntaxNode root, PartDeclarationSyntax part, string name)
    {
        foreach (var p in root.ChildNodesOfKind<PartDeclarationSyntax>())
        {
            if (ReferenceEquals(p, part))
                return true;
            if (p.Name.Text == name)
                return false;
        }
        return true;
    }

    private static bool SameMoment(Fraction a, Fraction b)
        => (a.Denominator == 0 ? Fraction.Zero : a) == (b.Denominator == 0 ? Fraction.Zero : b);

    /// <summary>
    /// <paramref name="mark"/> of an omitted part, re-addressed to the one drawn part of a part
    /// sheet: its item index is the omitted part's, so it is moved to the drawn part's item
    /// that sounds at (or first after) the same moment of the bar, on the drawn staff's first
    /// voice. Null when the mark's own bar or item cannot be found.
    /// </summary>
    private MusicMarkItem? OntoTheDrawnPart(MusicMarkItem mark, List<Voice> harvestedPrimary,
        IReadOnlyList<Measure> drawnPart)
    {
        if (mark.MeasureIndex < 0 || mark.MeasureIndex >= drawnPart.Count)
            return null;
        if (mark.AnchorItemIndex < 0)
            return mark with { StaffIndex = _v.Cursor.StaffIndex, VoiceIndex = 0 };
        // The moment the mark stands at in its own part: the first harvested voice whose bar
        // holds that item (the nested collect numbers its staves from 0, one a part).
        Fraction? moment = null;
        int from = mark.StaffIndex >= 0 && mark.StaffIndex < harvestedPrimary.Count ? mark.StaffIndex : 0;
        if (from < harvestedPrimary.Count && mark.MeasureIndex < harvestedPrimary[from].Measures.Length
            && mark.AnchorItemIndex < harvestedPrimary[from].Measures[mark.MeasureIndex].Items.Length)
            moment = Layout.LayoutUtilities.ItemOnset(harvestedPrimary[from].Measures[mark.MeasureIndex], mark.AnchorItemIndex);
        if (moment is not { } at)
            return null;
        var items = drawnPart[mark.MeasureIndex].Items;
        int target = -1;
        var onset = Fraction.Zero;
        for (int i = 0; i < items.Length && target < 0; i++)
        {
            if (!items[i].GraceTime && items[i].Duration > Fraction.Zero && onset >= at)
                target = i;
            onset += items[i].Duration;
        }
        // A span's end past the bar's last onset closes on the bar's last sounding item.
        for (int i = items.Length - 1; i >= 0 && target < 0; i--)
            if (!items[i].GraceTime && items[i].Duration > Fraction.Zero)
                target = i;
        return target < 0 ? null
            : mark with { AnchorItemIndex = target, StaffIndex = _v.Cursor.StaffIndex, VoiceIndex = 0 };
    }

    /// <summary>
    /// Whether <paramref name="partName"/> writes a mark every score of the piece shows though
    /// the part is not drawn: a rehearsal mark (<c>@mark("A")</c>), a tempo inside its music,
    /// or a tempo word's text spanner (<c>@rit</c>, <c>@accel</c>, <c>@rall</c>,
    /// <c>@textSpan</c>) — the gate of the harvest beside <see cref="PartHasStructure"/>
    /// (owner-approved 2026-11-13, grammar evaluation 3). Read in the part's own cells, both
    /// spellings; a mark reached only through a phrase reference is not seen.
    /// </summary>
    private static bool PartHasScoreWideMarks(SyntaxNode root, string partName)
    {
        static bool Scan(SyntaxNode scope)
        {
            foreach (var n in scope.GreenSites(static g => (
                    g.Kind is SyntaxKind.MusicMark or SyntaxKind.Articulation or SyntaxKind.TempoDeclaration,
                    Descend: true)))
            {
                switch (n)
                {
                    case TempoDeclarationSyntax:
                        return true;
                    case MusicMarkSyntax { Name: "mark" or "textSpan" or "rit" or "accel" or "rall" }:
                        return true;
                    case ArticulationSyntax { Name: "rit" or "accel" or "rall" }:
                        return true;
                }
            }
            return false;
        }

        foreach (var p in root.ChildNodesOfKind<PartDeclarationSyntax>())
            if (p.Name.Text == partName)
            {
                // The header's own `tempo` is refused (LYS1026); a part body's sections hold music.
                if (Scan(p))
                    return true;
                break;
            }
        foreach (var section in root.ChildNodesOfKind<SectionDeclarationSyntax>())
            foreach (var child in section.ChildNodes())
                if (child is PartBlockSyntax pb && pb.Name == partName && Scan(pb))
                    return true;
        return false;
    }

    /// <summary>The score-level mark types worth harvesting from an unrendered part: navigation
    /// and rehearsal marks (not per-staff dynamics; an in-music tempo and a tempo word's text
    /// spanner are taken beside them, see <see cref="HarvestOmittedStructure"/>).</summary>
    private static bool IsStructuralMark(MusicMarkType t) => t is
        MusicMarkType.Segno or MusicMarkType.Coda or MusicMarkType.Fine or MusicMarkType.ToCoda
        or MusicMarkType.DalSegno or MusicMarkType.DaCapo
        or MusicMarkType.DalSegnoAlFine or MusicMarkType.DalSegnoAlCoda
        or MusicMarkType.DaCapoAlFine or MusicMarkType.DaCapoAlCoda
        or MusicMarkType.RepeatCount
        or MusicMarkType.Rehearsal;

    private List<Measure> CollectMeasuresForVoice(string voiceName)
    {
        // Reset spans so a << \\ >> inside one staff doesn't leak into the next;
        // the caller (CollectStaffVoices) reads them back to rebuild this staff's
        // extra voices.
        _spanTracks.Clear();

        // 1. Check variables first
        if (_variables.TryGetValue(voiceName, out var variable))
            return Run(CollectMeasuresFromNode(variable));

        // 2. Delegate to the structure-aware CollectMeasures path so that
        //    structure { A B C ... } expansion concatenates all sections'
        //    PartBlocks for this voice. ProcessSection filters by _voiceName
        //    (already set by the caller) so only matching PartBlocks are taken.
        return Run(CollectMeasures());
    }

    /// <summary>
    /// Reconstructs a multi-voice <see cref="Score"/> after the primary stream
    /// (<paramref name="track0"/>) has been collected and the parallel
    /// <c>voice { … }</c> spans recorded in <see cref="_spanTracks"/>. Voice 0
    /// is the primary stream; each additional voice is a full-length, synchronized
    /// measure list that is empty except where a span supplies its sub-voice.
    /// </summary>
    private Score BuildMultiVoiceScore(List<Measure> track0, SyntaxNode root,
        string? attachedChordPart = null,
        ChordDisplayMode attachedChordDisplay = ChordDisplayMode.Names,
        IReadOnlyList<string>? attachedLyricParts = null,
        RenderSpec? renderSpec = null, string? voiceName = null)
    {
        var voices = new List<Voice>
        {
            new Voice("voice1", track0.ToImmutableArray())
        };
        var extras = BuildExtraVoiceTracks(track0);
        for (int i = 0; i < extras.Count; i++)
            voices.Add(new Voice($"voice{i + 2}", extras[i]));

        // Tie sanity scan per voice, BEFORE the ottava display transposition.
        foreach (var v in voices)
            ScanVoiceSanity(v);

        // Ottava DISPLAY transposition (single staff → staff 0). See OttavaTransposer.
        var multiVoiceOttava = DetectOttavaSpans(0);
        if (multiVoiceOttava.Count > 0)
            for (int i = 0; i < voices.Count; i++)
                voices[i] = OttavaTransposer.Transpose(voices[i], multiVoiceOttava);

        // Map named voices (voice sop { … }) to their measure track so a
        // `lyrics sop { … }` block can bind to it. Track 0 is voice 1, then extras.
        foreach (var parallel in _spanTracks.Select(s => s.Node).Distinct())
        {
            int vi = 0;
            foreach (var (name, _) in parallel.NamedVoices)
            {
                if (name != null && !_voiceMeasuresByName.ContainsKey(name))
                {
                    if (vi == 0)
                        _voiceMeasuresByName[name] = (0, track0);
                    else if (vi - 1 < extras.Count)
                        _voiceMeasuresByName[name] = (vi, extras[vi - 1].ToList());
                }
                vi++;
            }
        }

        // Explicit attach by band order (`staff NAME  lyrics L`, folded into
        // WithLyrics) — no implicit auto-attach (see Collect). Named blocks whose
        // name is a `voice NAME` bind to that voice; the rest align to voice 1.
        if (attachedLyricParts is { Count: > 0 })
            _lyricsCollector.CollectAttached(root, attachedLyricParts, track0, 0,
                _voiceMeasuresByName, _sectionState.StartMeasure, _sectionState.AllStarts,
                voiceName == null ? null : renderSpec?.VerseVoiceMapOf(voiceName), _v.Meta.InitialKeySharps);
        _chordNameCollector.KeyByMeasure = BuildKeyTimeline();
        _chordNameCollector.SectionStarts = _sectionState.AllStarts;
        _chordNameCollector.MeterByMeasure = MeterTimeline(track0, _v.Meta.TimeBeats, _v.Meta.TimeBeatType);
        _chordNameCollector.PickupByMeasure = PickupTimeline(track0);
        // Attached chords on a multi-voice single staff — collected here because
        // Collect's own CollectAttached is skipped by the multi-voice early return.
        if (attachedChordPart != null)
        {
            _chordNameCollector.RowStaffTuning = StaffDiagramTuning(root, renderSpec, voiceName, attachedChordPart);
            _chordNameCollector.RowNameDrop = ChordRowDrop(root, attachedChordPart,
                renderSpec?.ChordRowFor(attachedChordPart, voiceName));
            SetRowMove();
            _chordNameCollector.CollectAttached(
                root, attachedChordPart, _sectionState.StartMeasure, _v.Cursor.StaffIndex,
                _v.Meta.TimeBeats, _v.Meta.TimeBeatType, attachedChordDisplay);
        }

        // A single-staff score surfaces the same annotations whether it has one
        // voice or several — a multi-voice (voice { } blocks) score keeps its chord
        // names / percent repeats, which the old construction here silently dropped.
        // The opening key turns on StaffAccidentals ⑶ (a line or space an ottava's other side
        // left unmarked); it can only fire where the ottava moved heads.
        var resolved = ResolveStaffColumns(voices.ToImmutableArray(),
            multiVoiceOttava.Count > 0 ? new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom) : null);
        // The main-note chord symbols the grace symbols are rodded to (session 964).
        resolved = StampGraceMainChordNames(resolved, _v.Cursor.StaffIndex);
        // The grace groups' heads as the voices now have them (StaffAccidentals added some).
        StaffAccidentals.SyncGraceNotes(_graceNotes, _ => resolved);
        // The staff columns two voices' graces share (HANDOFF §2 U8b) — after the accidentals.
        resolved = StampLateGraceRuns(ImmutableArray.Create(resolved), _v.Cursor.StaffIndex)[0];
        resolved = StampGraceCompanions(resolved, _v.Cursor.StaffIndex);
        return ScoreAssembler.BuildScore(
            resolved,
            TrailingMarks.OntoTheLastBar(
                CaptureScoreContent(voices.Select(v => v.Measures.Length).DefaultIfEmpty(0).Max()),
                (_, v) => v >= 0 && v < resolved.Length ? resolved[v].Measures : default));
    }

    /// <summary>
    /// The two cross-voice facts a staff resolves before spacing sees it: the forced stem
    /// directions, and — because they depend on those and on the collision they produce —
    /// the packing of each column's accidentals into ONE accidental column.
    /// </summary>
    /// <remarks>
    /// Order matters: <see cref="StaffAccidentalColumns"/> asks
    /// <see cref="Layout.NoteCollision"/> which head sits where, and that answer is read off
    /// the stem directions this bakes first.
    /// </remarks>
    /// <remarks>
    /// The packing is the layout's own (AccidentalPlacement, NoteCollision's dot column), so
    /// it runs under the score's engraving style — <c>Accidental.rightPadding</c> and
    /// <c>Dots.padding</c> move what it bakes — which the collect, unlike the layout and the
    /// renderer, does not otherwise hold.
    /// </remarks>
    private ImmutableArray<Voice> ResolveStaffColumns(ImmutableArray<Voice> voices,
        KeySignature? openingKey = null)
    {
        using var style = EngravingStyle.Use(_v.Meta.Paper.Style);
        // …and under the score's music font, whose head boxes the packing reads
        // (StaffAccidentalColumns' sized font; docs/smufl-design.md §6 ② ⒝).
        using var music = Layout.MusicFont.Use(Layout.MusicFonts.Of(_v.Meta.Fonts));
        // The accidentals the STAFF owes across its voices first — the packing reads them.
        return StaffAccidentalColumns.Resolve(ResolveVoiceStemDirections(
            StaffAccidentals.Apply(voices, _accidentalStyle, openingKey)));
    }

    /// <summary>The staff's accidental columns packed again, under the same scopes as
    /// <see cref="ResolveStaffColumns"/> — after a later pass added accidentals.</summary>
    private ImmutableArray<Voice> RepackAccidentalColumns(ImmutableArray<Voice> voices)
    {
        using var style = EngravingStyle.Use(_v.Meta.Paper.Style);
        using var music = Layout.MusicFont.Use(Layout.MusicFonts.Of(_v.Meta.Fonts));
        return StaffAccidentalColumns.Resolve(voices);
    }

    /// <summary>
    /// Builds the measure tracks for voices 1..N-1 of a <c>&lt;&lt; \\ &gt;&gt;</c> mixed stream
    /// from the spans recorded in <see cref="_spanTracks"/>: each track is
    /// full length, empty except where a span supplies its sub-voice. Shared by
    /// the single-staff Score path (<see cref="BuildMultiVoiceScore"/>) and the
    /// per-staff multi-staff path (<see cref="CollectStaffVoices"/>).
    /// </summary>
    private List<ImmutableArray<Measure>> BuildExtraVoiceTracks(List<Measure> track0)
    {
        int totalMeasures = track0.Count;
        int voiceCount = 1;
        foreach (var span in _spanTracks)
            voiceCount = Math.Max(voiceCount, span.VoiceCount);

        // Since session 970 the children's measures are already walked — with branch 0, on the
        // span's clock (MeasureCollector.Clock.cs) — and this lays each span's slot into the
        // slot's full-length track, 0-based from the span's bar, exactly where the sequential
        // sub-walks laid theirs. The cursor the children walked under (VoiceIndex counted from
        // the part's own slot, VoiceScope = the voice's number within its part) is
        // BranchState.ForChild's, from the parallel arm; their builders counted bars from the
        // span's bar (MeasureBuilder.MeasureIndexBase).
        var tracks = new List<ImmutableArray<Measure>>();
        for (int t = 1; t < voiceCount; t++)
        {
            var trackMeasures = new Measure[totalMeasures];
            for (int m = 0; m < totalMeasures; m++)
                trackMeasures[m] = EmptyMeasure(track0[m]);

            foreach (var span in _spanTracks)
            {
                if (span.Slot != t)
                    continue;
                var sub = span.Measures;
                // The beam stamp, here and not in the span's arm: after the primary's own
                // stamp and slot by slot, span by span — the order the beam ids were always
                // handed out in, which a resumed collect (adopting spans from its recording)
                // must reproduce for the full collect's ids.
                ResolveBeamStemDirections(sub, measureOffset: span.StartMeasure);
                for (int k = 0; k < sub.Count && span.StartMeasure + k < totalMeasures; k++)
                    trackMeasures[span.StartMeasure + k] = sub[k];
            }

            tracks.Add(trackMeasures.ToImmutableArray());
        }
        return tracks;
    }

    /// <summary>Gives a voice's ties carried over a repeat their repeat ties and hanging ties
    /// (<see cref="SectionTieCarry"/>), in place.</summary>
    private void ApplySectionTieCarry(List<Measure> measures)
    {
        StampTrailingMarks(measures);
        StampTheScoresSigns(measures);
        var carried = SectionTieCarry.Apply(measures.ToImmutableArray());
        for (int i = 0; i < measures.Count; i++)
            if (!ReferenceEquals(carried[i], measures[i]))
                measures[i] = carried[i];
    }

    /// <summary>
    /// In a book that writes repeat signs, endings or navigation marks in its MUSIC: stamps the
    /// score's signs of each bar line on the first item of the bar behind it
    /// (<see cref="MusicItem.ScoreSignsBefore"/>; the line that closes the voice on the last
    /// bar's, <see cref="MusicItem.ScoreSignsAfter"/>), so the readers of a tie
    /// (<see cref="SectionPlayGraph"/>) follow the signs whichever voice writes them. The signs
    /// come off the score's column (<see cref="Semantics.RepeatStream"/>), read once per tree.
    /// </summary>
    /// <remarks>
    /// A bar of the column is a bar of the voice: its measures in order, the second half of a
    /// bar a mid-bar <c>break</c> splits and a trailing clef column not counted, each section
    /// play starting where the column's play starts. A voice whose bars do not line up with the
    /// column that way — a play of another length, another section — is left unstamped and read
    /// by the form's stamps alone, as before session 1246. Sets AND clears, so finishing a voice
    /// again after another part's sign went gives the same answer as a fresh collect.
    /// <para>
    /// ONLY A VOICE THAT WRITES A TIE IS STAMPED: the ties are the stamps' one reader, and a
    /// stamp is content — two bars alike but for the sign before them would no longer share a
    /// layout (<c>MeasureContentKey</c>; <c>SystemLayoutCacheTests</c> holds a `:|:` book to that).
    /// </para>
    /// </remarks>
    private void StampTheScoresSigns(List<Measure> measures)
    {
        if (_root == null || !Semantics.RepeatStream.InTheMusic(_root))
            return;
        bool ties = false;
        for (int mi = 0; mi < measures.Count && !ties; mi++)
            foreach (var item in measures[mi].Items)
                if (item is NoteItem { HasTieStart: true } or ChordItem { HasTieStart: true })
                {
                    ties = true;
                    break;
                }
        if (!ties)
        {
            for (int mi = 0; mi < measures.Count; mi++)
            {
                var items = measures[mi].Items;
                for (int ii = 0; ii < items.Length; ii++)
                    if (items[ii].ScoreSignsBefore != null || items[ii].ScoreSignsAfter != null)
                        measures[mi] = measures[mi] with
                        {
                            Items = measures[mi].Items.SetItem(ii, items[ii] with { ScoreSignsBefore = null, ScoreSignsAfter = null }),
                        };
            }
            return;
        }
        var stream = Semantics.RepeatStream.For(_root, _form);
        var bars = ColumnBarsOf(measures, stream, out bool aligned);

        for (int k = 0; k < bars.Count; k++)
        {
            var (mi, ii, at) = bars[k];
            var item = measures[mi].Items[ii];
            string? before = aligned ? Semantics.RepeatStream.Encode(stream.SignsAt(at)) : null;
            string? after = aligned && k == bars.Count - 1 ? Semantics.RepeatStream.Encode(stream.SignsAt(at + 1)) : null;
            if (item.ScoreSignsBefore != before || item.ScoreSignsAfter != after)
                measures[mi] = measures[mi] with
                {
                    Items = measures[mi].Items.SetItem(ii, item with { ScoreSignsBefore = before, ScoreSignsAfter = after }),
                };
        }
    }

    /// <summary>The bars of a finished voice on the score's sign column: the first timed item
    /// of each bar and the printed bar of <paramref name="stream"/> it is — and whether the
    /// voice lines up with the column at all (<see cref="StampTheScoresSigns"/>' remark).</summary>
    private static List<(int Measure, int Item, int Bar)> ColumnBarsOf(
        IReadOnlyList<Measure> measures, Semantics.RepeatStream stream, out bool aligned)
    {
        // The first timed item of each bar, and the bar line of the column it opens on.
        var bars = new List<(int Measure, int Item, int Bar)>();
        int play = -1, bar = -1, stamps = 0;
        aligned = true;
        for (int mi = 0; mi < measures.Count && aligned; mi++)
        {
            var items = measures[mi].Items;
            for (int ii = 0; ii < items.Length; ii++)
                if (items[ii].BeginsSectionPlay != SectionPlayEdge.None)
                    stamps++;
            if (measures[mi].IsTrailingClefColumn || (mi > 0 && measures[mi - 1].BreaksMidBar))
                continue;
            int first = -1;
            for (int ii = 0; ii < items.Length && first < 0; ii++)
                if (!items[ii].GraceTime && items[ii] is NoteItem or ChordItem or RestItem)
                    first = ii;
            if (first < 0)
            {
                aligned = false;
                break;
            }
            if (items[first].BeginsSectionPlay != SectionPlayEdge.None)
            {
                // The play before took exactly its bars; this one is the column's next play.
                if (play >= 0 && bar + 1 != stream.Plays[play].FirstBar + stream.Plays[play].Bars)
                    aligned = false;
                do
                    play++;
                while (play < stream.Plays.Count && stream.Plays[play].Bars == 0);
                if (play >= stream.Plays.Count || stream.Plays[play].Section != items[first].SectionPlayName)
                    aligned = false;
                else
                    bar = stream.Plays[play].FirstBar;
            }
            else
                bar++;
            bars.Add((mi, first, bar));
        }
        // Every play stamp opened a counted bar, and the voice ends where the column does.
        aligned &= play >= 0 && stamps == bars.Count(b => measures[b.Measure].Items[b.Item].BeginsSectionPlay != SectionPlayEdge.None)
            && bar + 1 == stream.Bars;
        return bars;
    }

    /// <summary>
    /// The measures that open with the rest of a bar a SIGN written in the music cuts
    /// (<see cref="Semantics.SignCutBars"/>: <c>g a b :| g4 |</c>, the repeat that takes its
    /// pickup with it), each with the measure whose bar it continues — the measure before it,
    /// or the body's last for a later ending. The same fact as a bar a section boundary splits
    /// (<see cref="SectionBoundaryContinuations"/>), found on the score's sign column; empty
    /// for a book whose music writes no sign and for a voice the column does not line up with.
    /// </summary>
    private List<(int Index, int From)> SignCutContinuations(IReadOnlyList<Measure> measures)
    {
        var result = new List<(int, int)>();
        if (_root == null || measures.Count < 2
            || Semantics.SignCutBars.For(_root, _form) is not { IsEmpty: false } cuts)
            return result;
        var bars = ColumnBarsOf(measures, cuts.Stream, out bool aligned);
        if (!aligned)
            return result;
        var measureOf = new Dictionary<int, int>();
        foreach (var (mi, _, bar) in bars)
            measureOf[bar] = mi;
        foreach (var (mi, _, bar) in bars)
        {
            if (cuts.ContinuedFrom(bar) is not (>= 0 and var fromBar) || !measureOf.TryGetValue(fromBar, out int from) || from >= mi)
                continue;
            var (prev, cur) = (measures[from], measures[mi]);
            if (prev.Unmetered || cur.Unmetered || prev.IsEmptyPlaceholder || cur.IsEmptyPlaceholder
                || prev.BreaksMidBar || cur.ContinuesBar || cur.BreaksMidBar)
                continue;
            result.Add((mi, from));
        }
        return result;
    }

    /// <summary>Stamps the navigation marks that stand after the form's last play
    /// (<see cref="_formTrailingMarks"/>, ProcessForm) on the LAST play's first item
    /// (<see cref="MusicItem.SectionPlayMarksAfter"/>) — the one stamp a play cannot carry as it
    /// opens, since the marks come after it. Idempotent, so a resumed collect that re-finishes
    /// the voice stamps the same value; nothing to do when the form ends on a play.</summary>
    private void StampTrailingMarks(List<Measure> measures)
    {
        if (_formTrailingMarks is not { } marks)
            return;
        for (int mi = measures.Count - 1; mi >= 0; mi--)
        {
            var items = measures[mi].Items;
            for (int ii = items.Length - 1; ii >= 0; ii--)
            {
                if (items[ii].BeginsSectionPlay == SectionPlayEdge.None)
                    continue;
                if (items[ii].SectionPlayMarksAfter != marks)
                    measures[mi] = measures[mi] with
                    {
                        Items = items.SetItem(ii, items[ii] with { SectionPlayMarksAfter = marks }),
                    };
                return;
            }
        }
    }

    /// <summary>
    /// The named voices of one part of a multi-staff score, each with its slot and its
    /// measure track among <paramref name="partVoices"/> (<see cref="CollectStaffVoices"/>:
    /// the part's own stream, then the extra tracks) — what a <c>lyrics sop { }</c> verse
    /// binds to. The single-staff road fills <see cref="_voiceMeasuresByName"/> as it
    /// builds its tracks (<see cref="BuildMultiVoiceScore"/>); this road had no such table
    /// until session 803, so a verse named after a voice — or singing one — stood at the
    /// part's FIRST voice in any score of two staves or more (MEASURED, Lab
    /// sessions/p803/ms: test/named-voice-lyrics with a second staff, "part" 24.87 → 23.04).
    /// The slots are read off the syntax (<see cref="Music.LyricBindings.VoiceSlotsOfPart"/>)
    /// and the tracks off the FINISHED staff, so the answer does not depend on which
    /// collect walked the part (a resumed one skips the walk).
    /// </summary>
    private static IReadOnlyDictionary<string, (int Index, List<Measure> Measures)> NamedVoiceTracks(
        SyntaxNode root, string partName, ImmutableArray<Voice> partVoices)
    {
        var slots = Music.LyricBindings.VoiceSlotsOfPart(root, partName);
        if (slots.Count == 0)
            return NoNamedVoiceTracks;
        var tracks = new Dictionary<string, (int Index, List<Measure> Measures)>(StringComparer.Ordinal);
        foreach (var (name, slot) in slots)
            if (slot < partVoices.Length)
                tracks[name] = (slot, partVoices[slot].Measures.ToList());
        return tracks;
    }

    private static readonly Dictionary<string, (int Index, List<Measure> Measures)> NoNamedVoiceTracks = new();

    /// <summary>The measures of the named VOICE <paramref name="voice"/> of a part this
    /// score engraves, or default when no engraved part has a voice of that name — the
    /// melody of a row that <c>sings</c> a voice.</summary>
    private static ImmutableArray<Measure> EngravedVoiceNamed(
        SyntaxNode root, string voice, Dictionary<string, ImmutableArray<Voice>> staffVoices)
    {
        foreach (var (part, voices) in staffVoices)
            if (Music.LyricBindings.VoiceSlotsOfPart(root, part).TryGetValue(voice, out int slot)
                && slot < voices.Length)
                return voices[slot].Measures;
        return default;
    }

    /// <summary>
    /// Collects ALL voices of one staff in a multi-staff score: the primary
    /// (voice-0) stream plus any voices contributed by <c>&lt;&lt; \\ &gt;&gt;</c> spans inside
    /// that staff. Voice 0 keeps the part's name (the staff is keyed by it for
    /// per-staff key signatures); extra voices get a derived name.
    /// </summary>
    private ImmutableArray<Voice> CollectStaffVoices(string voiceName)
    {
        // The clef the walk starts from, read BEFORE the walk moves it (the single-staff road
        // reads _v.Meta.InitialClef, which that road alone sets).
        var startClef = ParseClefType(_v.Meta.Clef);
        var track0 = CollectMeasuresForVoice(voiceName); // clears + fills _parallelSpans
        if (_v.LastEndsOffTheBar)
            _offBarVoices.Add(voiceName);
        ResolveBeamStemDirections(track0);
        ClefChangeCollapse.Apply(track0, startClef);
        ApplySectionTieCarry(track0);

        var voices = ImmutableArray.CreateBuilder<Voice>();
        voices.Add(new Voice(voiceName, track0.ToImmutableArray()));
        var extras = BuildExtraVoiceTracks(track0);
        for (int i = 0; i < extras.Count; i++)
            voices.Add(new Voice($"{voiceName}.{i + 2}", extras[i]));
        // Tie sanity scan per staff voice, BEFORE any display-only transform.
        foreach (var v in voices)
            ScanVoiceSanity(v);
        return ResolveStaffColumns(voices.ToImmutable());
    }

    /// <summary>
    /// Runs the per-voice sanity scanners over a finished voice — ONCE per voice name,
    /// however many staves engrave it. THREE scanners, FOUR sinks: the cue-boundary list is
    /// filled by the tie scanner AND the slur scanner, so counting scanners undercounts what
    /// this guard protects (the first test written for it stopped at three and left the cue
    /// crossing — an error, not a warning — unpinned).
    /// </summary>
    /// <remarks>
    /// ⚠️ THE GUARD IS THE POINT, not the bundling. A part engraved on two staves
    /// (<c>score { staff bass  tab bass }</c> — 260 of the 899-book corpus) is collected
    /// once per staff, and these scanners append to collector-wide cumulative lists
    /// (see <see cref="CumulativeSideTables"/>). Before the guard, every tie, slur and beam
    /// complaint in such a part was printed once per staff, at the SAME source position,
    /// for the SAME slip — measured 2026-08-29 in 4 corpus books, and reproduced for all
    /// three scanners by <c>MultiStaffPartScansOnce</c>.
    /// <para>
    /// Deduping the DIAGNOSTICS instead would have been wrong: the measure passes also emit
    /// byte-identical lines, and there they name genuinely DIFFERENT bars that the widened
    /// lead-in address happens to collapse onto one position (<see cref="Semantics.MeasureValidator"/>,
    /// <c>Reported</c>). Only the repeated SCAN is a duplicate; repeated text is not.
    /// </para></remarks>
    private void ScanVoiceSanity(Voice voice)
    {
        if (!_sanityScannedVoices.Add(voice.Name))
            return;
        _sanityScannedVoiceList.Add(voice);
        TieTargetScanner.Scan(voice, _tieTargetWarnings, _cueSpanBoundaryWarnings);
        SlurPairingScanner.Scan(voice, _unpairedSlurWarnings, _cueSpanBoundaryWarnings);
        BeamPairingScanner.Scan(voice, _unpairedBeamWarnings);
    }

    /// <summary>The measures of a part this score does NOT engrave, collected the
    /// way a staff of it would be - a fresh sub-collector over a one-staff spec of
    /// the SAME form, so bar indexing and section starts line up and none of this
    /// collector's side collections (dynamics, articulations, marks) pick up the
    /// melody's. Used by a melody-bound lyrics row. In the incremental session the
    /// sub-collect rides its own per-part resume channel (finding 3-5).</summary>
    private ImmutableArray<Measure> CollectMelodyFor(SyntaxTree tree, RenderSpec renderSpec, string partName)
    {
        var (partClef, _, _, _, _, _) = GetPartDefaults(
            tree.GetRoot(), partName, PagePitchOf(partName), _fileIsConcert, FileShiftInterval);
        var spec = renderSpec with
        {
            Items = ImmutableArray.Create<RenderItemSpec>(
                new SingleStaffSpec(new StaffSpec(ParseClefType(partClef ?? _fileClef ?? "treble"), partName))),
        };
        try
        {
            // The public CollectMultiStaff's exact behavior (harvest on, meter blanked),
            // through the channel.
            var sub = CollectNested("melody:" + partName, tree, spec,
                harvestStructureMarks: true, blankMeter: true);
            foreach (var group in sub.StaffGroups)
                foreach (var st in group.Staves)
                    if (st.Voices.Length > 0)
                        return st.Voices[0].Measures;
            return ImmutableArray<Measure>.Empty;
        }
        catch
        {
            // A malformed melody surfaces its real error through the validators;
            // the row then falls back to the even-spread reading.
            return ImmutableArray<Measure>.Empty;
        }
    }

    /// <summary>
    /// A ROWS-ONLY score's rows, each as long as its structure (<paramref name="rowsOnlyBars"/>,
    /// every section the form plays at its own span — <see cref="RowGridSectionBars"/> counts
    /// every row a section writes, shown or not): a row whose words or symbols stop early is
    /// carried on in empty bars to the end (owner's report 2026-11-16, "1-01 My Life.lys" with
    /// its chords row commented out: a lyrics row of one unbarred word in section B drew A, B as
    /// ONE bar with no bar line, and nothing after — the row was all the score had, and it stopped
    /// at its last word). An empty bar is a spacer the bar long with a plain bar line, as the
    /// rows' own (<c>LyricsCollector.CollectRow</c>); the lengths, pickups, meters and the form's
    /// repeats and labels are given to it after, as to the row's other bars.
    /// </summary>
    private static void PadRowsToTheGrid(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IReadOnlyList<RowsOnlyBar>? rowsOnlyBars)
    {
        if (rowsOnlyBars == null || rowsOnlyBars.Count == 0)
            return;
        foreach (string rowName in rowNames)
        {
            if (!staffVoices.TryGetValue(rowName, out var rowVoices) || rowVoices.Length == 0)
                continue;
            var measures = rowVoices[0].Measures;
            // (A row with no bar at all — every symbol an error — draws nothing still.)
            if (measures.Length == 0 || measures.Length >= rowsOnlyBars.Count)
                continue;
            var b = measures.ToBuilder();
            for (int i = measures.Length; i < rowsOnlyBars.Count; i++)
                b.Add(new Measure(ImmutableArray.Create<MusicItem>(
                        new RestItem(rowsOnlyBars[i].Length, 0, 0) { IsSpacer = true }),
                    BarlineType.None, BarlineType.Single, null, 0, 0));
            staffVoices[rowName] = rowVoices.SetItem(0, rowVoices[0] with { Measures = b.ToImmutable() });
        }
    }

    /// <summary>
    /// Fits every row's bars to the music's: where a music voice's bar at the same index is
    /// a different length from the row's (a pickup, a bar under a meter change the row's
    /// grid never saw — shorter OR longer), the row's spacers are scaled to that length,
    /// share for share — the same rule the LilyPond twin applies to every chord bar
    /// (LilyPondExporter.ChordBarText, which scales a bar's slots to the music's meter there).
    /// A rows-only score (no music voice) reads the same lengths off its structure instead
    /// (<paramref name="rowsOnlyBars"/>, <see cref="RowsOnlyBarLengths"/>), and a bar that
    /// table calls a pickup is flagged one for the numbering; a row bar of the music's length
    /// is left as it is.
    /// </summary>
    /// <remarks>
    /// Until session 782 only a LONGER row bar was fitted, so a section header's <c>time 3/2</c>
    /// on a 4/4 book left the row's bars at 4/4: a chords-only sheet drew them a whole short,
    /// and its LilyPond twin wrote the page's 4/4 clock (<c>leadSheetTiming</c>) against the
    /// chord stream's <c>a2.:m f2.</c>, which the twin itself had already scaled to the meter
    /// — a bar check failure the page caused (Lab sessions/p782/probes/longmeter). With a staff
    /// the same row stood its chords on the 4/4 grid inside the 3/2 bar, where the twin spread
    /// them over the whole bar.
    /// </remarks>
    private void FitRowsToMusicBars(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IReadOnlyList<RowsOnlyBar>? rowsOnlyBars,
        // Each row's global staff index: the symbols and syllables of a refitted bar are
        // keyed by it (ChordNameCollector.RescaleRowBar, LyricsCollector.RescaleRowBar), and
        // they keep their share of the bar as the spacers do.
        IReadOnlyDictionary<string, int> rowStaffIndex)
    {
        if (rowNames.Count == 0)
            return;
        // The music's bar length per index: the longest any music voice sounds there.
        var lengths = new List<Fraction>();
        foreach (var (name, voices) in staffVoices)
        {
            if (rowNames.Contains(name))
                continue;
            foreach (var voice in voices)
                for (int m = 0; m < voice.Measures.Length; m++)
                {
                    var sum = Fraction.Zero;
                    foreach (var it in voice.Measures[m].Items)
                        sum += it.Duration;
                    while (lengths.Count <= m)
                        lengths.Add(Fraction.Zero);
                    if (sum > lengths[m])
                        lengths[m] = sum;
                }
        }
        if (lengths.Count == 0)
        {
            if (rowsOnlyBars == null)
                return;
            foreach (var bar in rowsOnlyBars)
                lengths.Add(bar.Length);
        }

        foreach (string rowName in rowNames)
        {
            if (!staffVoices.TryGetValue(rowName, out var rowVoices) || rowVoices.Length == 0)
                continue;
            var measures = rowVoices[0].Measures;
            Measure[]? fitted = null;
            for (int m = 0; m < measures.Length && m < lengths.Count; m++)
            {
                var music = lengths[m];
                if (music <= Fraction.Zero)
                    continue;
                bool pickup = rowsOnlyBars != null && m < rowsOnlyBars.Count && rowsOnlyBars[m].IsPickup
                    && !measures[m].IsPickup;
                var total = Fraction.Zero;
                foreach (var it in measures[m].Items)
                    total += it.Duration;
                if (total == music)
                {
                    if (pickup)
                    {
                        fitted ??= measures.ToArray();
                        fitted[m] = measures[m] with { IsPickup = true };
                    }
                    continue;
                }
                var items = ImmutableArray.CreateBuilder<MusicItem>(measures[m].Items.Length);
                foreach (var it in measures[m].Items)
                    items.Add(it is RestItem { IsSpacer: true } r
                        ? new RestItem(r.Duration * music / total, 0, r.SourcePosition) { IsSpacer = true }
                        : it);
                fitted ??= measures.ToArray();
                fitted[m] = measures[m] with { Items = items.MoveToImmutable(), IsPickup = pickup || measures[m].IsPickup };
                // …and the bar's symbols / syllables keep their share of it (session 782).
                if (rowStaffIndex.TryGetValue(rowName, out int rowStaff))
                {
                    _chordNameCollector.RescaleRowBar(rowStaff, m, total, music);
                    _lyricsCollector.RescaleRowBar(rowStaff, m, total, music);
                }
            }
            // A ROWS-ONLY sheet ENGRAVES its meter changes on the grid (session 783): where the
            // meter in force changes from the bar before — a section header's `time`, or the
            // revert to the score's after one — the bar opens with the change item a staff's
            // walk would have written (MeasureCollector.Form's header arm), so the grid row
            // draws it (SharedRenderer.DrawSystem), the prefix hoists it at a line start
            // (MultiStaffLayouter.SolveLineStartPrefix reads the primary voice, which IS the
            // first row here) and the end-of-line courtesy follows. Until then a rows-only
            // sheet's bars took the header's length (session 778) and showed no meter for it.
            // Every row carries it, as every staff of a system does. A `time none` section
            // (null meter) engraves nothing of its own — TimeSignatureChangeItem.Blanked's
            // shape on a staff — but the metered section AFTER it opens with its meter again,
            // as the staff's MeasureBuilder.RevertMeterToHome redraws a meter the section
            // before left different (session 791; until then the null broke the run and the
            // grid returned from a `time none` section with no sign).
            if (rowsOnlyBars != null)
                for (int m = 1; m < measures.Length && m < rowsOnlyBars.Count; m++)
                {
                    if (rowsOnlyBars[m].Meter is not { } meter
                        || (rowsOnlyBars[m - 1].Meter is { } before && meter == before))
                        continue;
                    var items = fitted?[m].Items ?? measures[m].Items;
                    bool opensWithChange = false;
                    foreach (var it in items)
                    {
                        if (it is TimeSignatureChangeItem) { opensWithChange = true; break; }
                        if (it.Duration > Fraction.Zero) break;
                    }
                    if (opensWithChange)
                        continue;
                    fitted ??= measures.ToArray();
                    fitted[m] = fitted[m] with
                    {
                        Items = items.Insert(0, new TimeSignatureChangeItem(meter, rowsOnlyBars[m].MeterPos)
                        {
                            Blanked = meter.SenzaMisura,
                        }),
                    };
                }
            // …and the form's break directives (_rowsOnlyFormBreaks), as MeasureBuilder's
            // SetBreak / SetNoBreak / SetPageBreak / SetNoPageBreak flag a staff's measures:
            // a page break forces the line break with it (LILYPOND-REF:
            // ly/music-functions-init.ly:1411-1418 pageBreak — both permissions 'force).
            if (rowsOnlyBars != null && _rowsOnlyFormBreaks.Count > 0)
                foreach (var (m, kind) in _rowsOnlyFormBreaks)
                {
                    if (m < 0 || m >= measures.Length)
                        continue;
                    fitted ??= measures.ToArray();
                    fitted[m] = kind switch
                    {
                        BreakKind.Line => fitted[m] with { LineBreakPermission = Layout.BreakPermission.Force },
                        BreakKind.NoLine => fitted[m] with { LineBreakPermission = Layout.BreakPermission.Forbid },
                        BreakKind.Page => fitted[m] with
                        {
                            LineBreakPermission = Layout.BreakPermission.Force,
                            PageBreakPermission = Layout.BreakPermission.Force,
                        },
                        BreakKind.NoPage => fitted[m] with { PageBreakPermission = Layout.BreakPermission.Forbid },
                        _ => fitted[m],
                    };
                }
            if (fitted != null)
                staffVoices[rowName] = ImmutableArray.Create(new Voice(rowName, fitted.ToImmutableArray()));
        }
    }

    /// <summary>
    /// A flat chord track's bars past the music are drawn (owner's decision 2026-11-07): every
    /// full-length music voice is padded with empty placeholder bars up to the longest chord
    /// row — bars of the SCORE's meter, in the home key, as a section that states no meter
    /// opens (the row's grid past the music reads the same, <see cref="RowMeterTimeline"/>;
    /// so do the sound, the twin and the MusicXML) — with the home meter restated where the
    /// music left it (a change item, as <see cref="MeasureBuilder.RevertMeterToHome"/> draws
    /// at a section boundary). Until then a row longer than the music was cut at the music's
    /// last bar beside a staff while a lead sheet drew it whole, and the MIDI and the twin
    /// went on past the page (Lab sessions/p1120/probe/r-flat, r-lead, r-two). A row INSIDE a
    /// section longer than its parts never comes here: the section's canonical count padded
    /// the staves in the walk (ProcessSection).
    /// </summary>
    private void ExtendStavesToTheRows(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IEnumerable<string> chordRowNames)
    {
        int rowBars = 0;
        foreach (var name in chordRowNames)
            if (staffVoices.TryGetValue(name, out var rowVoices))
                foreach (var v in rowVoices)
                    rowBars = Math.Max(rowBars, v.Measures.Length);
        int musicBars = 0;
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name))
                foreach (var v in voices)
                    musicBars = Math.Max(musicBars, v.Measures.Length);
        if (musicBars == 0 || rowBars <= musicBars)
            return;
        // The SCORE's meter (_scoreTime, every builder's home), not _v.Meta's: the opening
        // section's header replaced that one (AtPieceOpening), and a section that states no
        // meter reverts to the score's, as the sound and the exports do here (BarContext.RevertToHome).
        var homeMeter = HomeMeterOfScore;
        var home = homeMeter.Length;
        var homeSig = new TimeSignature(homeMeter.Beats, homeMeter.BeatType, homeMeter.BeatsText,
            _scoreTime.SenzaMisura, homeMeter.Grouping);
        foreach (var key in staffVoices.Keys.ToArray())
        {
            if (rowNames.Contains(key))
                continue;
            staffVoices[key] = staffVoices[key].Select(v =>
            {
                // Only a voice the whole music long (a staff's extra voice may stop earlier).
                if (v.Measures.Length != musicBars)
                    return v;
                var last = MeterTimeline(v.Measures, _v.Meta.TimeBeats, _v.Meta.TimeBeatType)[^1];
                bool restate = (last.Beats, last.BeatType) != (homeSig.Beats, homeSig.BeatType);
                int at = v.Measures[^1].SourceEnd;
                var b = v.Measures.ToBuilder();
                for (int i = musicBars; i < rowBars; i++)
                {
                    var items = ImmutableArray.CreateBuilder<MusicItem>(2);
                    if (restate && i == musicBars)
                        items.Add(new TimeSignatureChangeItem(homeSig, at));
                    items.Add(new RestItem(home, 0, at) { IsSpacer = true });
                    b.Add(new Measure(items.ToImmutable(), BarlineType.None, BarlineType.Single, null, at, at)
                    {
                        IsEmptyPlaceholder = true,
                    });
                }
                return v with { Measures = b.ToImmutable() };
            }).ToImmutableArray();
        }
    }

    /// <summary>
    /// A staff whose part has no music yet, beside a chord row (owner's report 2026-11-09,
    /// "My Life (chord).lys": <c>part l { }</c>, a chord track, <c>staff l as lines 1</c>). The
    /// score has no music voice, so the rows are the clock (<see cref="RowsOnlyBarLengths"/>) and
    /// the page is spaced by them; but a bar line is drawn from its staff's own measures, and this
    /// staff had none, so it stood without one. It takes the row's bars, silent, with the row's bar
    /// lengths and bar lines. Only where no staff has music: beside music the music is the clock.
    /// Run after the rows have their labels, which the skeleton carries with the bars.
    /// </summary>
    private static void GiveBlankStavesTheRowsBars(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames,
        IEnumerable<string> chordRowNames)
    {
        ImmutableArray<Measure> grid = default;
        foreach (var name in chordRowNames)
            if (staffVoices.TryGetValue(name, out var rowVoices))
                foreach (var v in rowVoices)
                    if (grid.IsDefault || v.Measures.Length > grid.Length)
                        grid = v.Measures;
        // A score of lyrics rows alone (its automatic one-line staff, docs/row-staff-design.md):
        // the lyrics rows are the bars.
        if (grid.IsDefaultOrEmpty)
            foreach (var name in rowNames)
                if (staffVoices.TryGetValue(name, out var rowVoices))
                    foreach (var v in rowVoices)
                        if (grid.IsDefault || v.Measures.Length > grid.Length)
                            grid = v.Measures;
        if (grid.IsDefaultOrEmpty)
            return;
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name) && voices.Any(v => v.Measures.Length > 0))
                return;
        // The row's meter and key changes stay what they are: the staff engraves them.
        var bars = SpacerSkeleton(grid, keepSignatures: true);
        foreach (var key in staffVoices.Keys.ToArray())
            if (!rowNames.Contains(key) && staffVoices[key].Length > 0)
                staffVoices[key] = staffVoices[key].SetItem(0, staffVoices[key][0] with { Measures = bars });
    }

    /// <summary>
    /// The automatic one-line staff standing in for staves that may all be hidden
    /// (<see cref="Staff.StandIn"/>, RenderSpecParser.Parse; owner's request 2026-11-20) walks no
    /// music, and beside music the rows' bars are not the clock (<see cref="GiveBlankStavesTheRowsBars"/>
    /// returns): it takes the bars of the longest music voice, silent — their lengths, bar lines
    /// and meter changes — so it stands bar for bar where the hidden staves would.
    /// </summary>
    private static void GiveTheStandInTheMusicsBars(
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames)
    {
        if (!staffVoices.TryGetValue(RenderSpecParser.AutoStaffPart, out var auto)
            || auto.Length == 0 || auto[0].Measures.Length > 0)
            return;
        ImmutableArray<Measure> grid = default;
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name) && !RenderSpecParser.IsAutoStaff(name))
                foreach (var v in voices)
                    if (grid.IsDefault || v.Measures.Length > grid.Length)
                        grid = v.Measures;
        if (grid.IsDefaultOrEmpty)
            return;
        staffVoices[RenderSpecParser.AutoStaffPart] = auto.SetItem(0, auto[0] with { Measures = SpacerSkeleton(grid, keepSignatures: true) });
    }

    /// <summary>
    /// The bar lengths of a ROWS-ONLY score, read off its structure — what
    /// <see cref="FitRowsToMusicBars"/> reads off the music when there is some. A score with
    /// no staff has no voice that walked the section headers, so the rows kept their grid
    /// whole: amazing-grace's <c>score grid { chords prog }</c> drew the one-beat pickup as a
    /// full 3/4 bar and numbered it 1 (its second system began at 8, the staff's at 7), and
    /// its LilyPond twin's chord stream (<c>s4 |</c>, written from the source) disagreed with
    /// the page's clock there (session 777). Per section the form plays — every occurrence,
    /// <see cref="SectionState.AllStarts"/>, over the bar span <see cref="RowGridSectionBars"/>
    /// laid out: the header's <c>time</c> else the score's (<see cref="Semantics.SectionHeaders"/>,
    /// the registry every output applies at a boundary), and the header's <c>partial</c> — the
    /// file's at bar 0, as a staff takes it — as the first bar, a pickup for the numbering.
    /// Null when a music voice exists: the music is the clock then.
    /// </summary>
    private List<RowsOnlyBar>? RowsOnlyBarLengths(
        SyntaxNode root, Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlySet<string> rowNames)
    {
        foreach (var (name, voices) in staffVoices)
            if (!rowNames.Contains(name))
                foreach (var v in voices)
                    if (v.Measures.Length > 0)
                        return null;
        if (_rowsOnlyFormGridBars <= 0)
            return null;
        // The section that OPENS the piece states the piece's opening meter, as it does for
        // a staff (MeasureCollector.Form's AtPieceOpening arm): the score's signature becomes
        // the header's, and no change is engraved at bar 0. Until session 783 a rows-only
        // sheet kept the file's meter in the first system's prefix while its bars (since
        // session 778) ran at the header's.
        foreach (var (name, starts) in _sectionState.AllStarts)
            if (starts.Contains(0) && _sectionHeaders.Times.TryGetValue(name, out var opening)
                && !opening.IsSenzaMisura)
            {
                _v.Meta.TimeBeats = opening.Beats;
                _v.Meta.TimeBeatsText = opening.BeatsText;
                _v.Meta.TimeGrouping = opening.Grouping;
                _v.Meta.TimeBeatType = opening.BeatType;
                break;
            }
        var home = new Fraction(_v.Meta.TimeBeats, _v.Meta.TimeBeatType);
        var homeSig = new TimeSignature(_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeSenzaMisura, _v.Meta.TimeGrouping);
        var table = new List<RowsOnlyBar>(_rowsOnlyFormGridBars);
        for (int i = 0; i < _rowsOnlyFormGridBars; i++)
            table.Add(new RowsOnlyBar(home, false, homeSig, 0));
        foreach (var (name, starts) in _sectionState.AllStarts)
        {
            int bars = RowGridSectionBars(root, name);
            // A `time none` header keeps the home length and engraves nothing
            // (TimeSignatureChangeItem.Blanked's shape): its meter is null here.
            bool hasTime = _sectionHeaders.Times.TryGetValue(name, out var time) && !time.IsSenzaMisura;
            var meter = hasTime ? new Fraction(time!.Beats, time.BeatType) : home;
            TimeSignature? meterSig = hasTime
                ? new TimeSignature(time!.Beats, time.BeatType, time.BeatsText, false, time.Grouping)
                : _sectionHeaders.Times.ContainsKey(name) ? null : homeSig;
            int meterPos = hasTime ? TimeDataPos(time!) : 0;
            Fraction? headerPickup = _sectionHeaders.Partials.TryGetValue(name, out var partial) && partial.Duration != null
                ? partial.ToFraction() : null;
            // A `time` a row writes at a bar's head (SectionMeterPlan: Orecchiante's request 13) is the
            // meter from that bar to the section's end, engraved where it stands.
            var changes = MeterPlan().TimelineOf(name);
            foreach (int start in starts)
            {
                var (barMeter, barSig, barPos) = (meter, meterSig, meterPos);
                for (int k = 0; k < bars && start + k < table.Count; k++)
                {
                    if (changes != null && changes.TryGetValue(k, out var change))
                        (barMeter, barSig, barPos) = change.IsSenzaMisura
                            ? (barMeter, (TimeSignature?)null, TimeDataPos(change))
                            : (new Fraction(change.Beats, change.BeatType),
                               new TimeSignature(change.Beats, change.BeatType, change.BeatsText, false, change.Grouping),
                               TimeDataPos(change));
                    var pickup = k == 0 ? headerPickup ?? (start == 0 ? _filePartial : null) : null;
                    table[start + k] = pickup is { } length
                        ? new RowsOnlyBar(length, true, barSig, barPos)
                        : new RowsOnlyBar(barMeter, false, barSig, barPos);
                }
            }
        }
        return table;
    }

    /// <summary>
    /// One bar of a rows-only score's clock (<see cref="RowsOnlyBarLengths"/>): its length,
    /// whether it is a pickup, and the meter IN FORCE there as spelled — the section header's
    /// <c>time</c>, else the score's — with the header's source position, so the grid can
    /// engrave the change where a staff would (<see cref="FitRowsToMusicBars"/>). Null meter:
    /// a <c>time none</c> section, which engraves nothing.
    /// </summary>
    private readonly record struct RowsOnlyBar(Fraction Length, bool IsPickup, TimeSignature? Meter, int MeterPos);

    /// <summary>One binding's collection, as <see cref="JunkCondensedStaffDuplicateDynamics"/>
    /// reads it: the part, its staff, the slot its first voice takes there, whether it was
    /// appended to a condensed staff, and the ranges it added to <see cref="_dynamics"/> and
    /// <see cref="_musicMarks"/>.</summary>
    private readonly record struct StaffCollection(string Part, int Staff, int FirstVoice, bool Appended,
        int DynamicsFrom, int DynamicsTo, int MarksFrom, int MarksTo, int Binding = -1);

    /// <summary>
    /// Each combined staff's part's dynamics as the part combiner reads them
    /// (<see cref="PartDynamicEvents"/>), queued by part name in binding order — the order
    /// <c>RenderSpec.ToStaffGroups</c> asks in. Only the part's FIRST voice is combined, so only
    /// what is written on it counts: its absolute dynamics (not <c>@text</c>), the hairpins it opens
    /// and their stops, by (measure, item) as collected.
    /// </summary>
    private Dictionary<string, Queue<IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>>> CombinedPartDynamics(
        List<StaffCollection> collections, List<bool> onCombined)
    {
        var queued = new Dictionary<string, Queue<IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>>>(StringComparer.Ordinal);
        foreach (var c in collections)
        {
            if (c.Binding < 0 || c.Binding >= onCombined.Count || !onCombined[c.Binding])
                continue;
            var table = new Dictionary<(int Measure, int Item), PartDynamicEvents>();
            void Add(int measure, int item, PartDynamicEvents what)
                => table[(measure, item)] = table.GetValueOrDefault((measure, item)) | what;
            for (int i = c.DynamicsFrom; i < c.DynamicsTo && i < _dynamics.Count; i++)
                if (_dynamics[i] is { IsExpressiveText: false } d && d.VoiceIndex == c.FirstVoice)
                    Add(d.MeasureIndex, d.ItemIndex, PartDynamicEvents.Absolute);
            for (int i = c.MarksFrom; i < c.MarksTo && i < _musicMarks.Count; i++)
            {
                var m = _musicMarks[i];
                if (m.VoiceIndex != c.FirstVoice || m.AnchorItemIndex < 0)
                    continue;
                var what = m.Type switch
                {
                    MusicMarkType.Cresc => PartDynamicEvents.CrescendoStart,
                    MusicMarkType.Decresc or MusicMarkType.Dim => PartDynamicEvents.DecrescendoStart,
                    MusicMarkType.HairpinStop => PartDynamicEvents.Stop,
                    _ => PartDynamicEvents.None,
                };
                if (what != PartDynamicEvents.None)
                    Add(m.MeasureIndex, m.AnchorItemIndex, what);
            }
            if (!queued.TryGetValue(c.Part, out var queue))
                queued[c.Part] = queue = new Queue<IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>>();
            queue.Enqueue(table);
        }
        return queued;
    }

    /// <summary>
    /// ONE dynamic and ONE hairpin where the parts of a condensed staff wrote the same one at
    /// the same moment. <c>condensedStaff { sop alt }</c> with <c>@mp</c> on both parts' first
    /// note printed "mp" twice, one under the other, and the hairpin and the <c>@f</c> the two
    /// shared were drawn twice on one place (grammar evaluation 2, 2026-11-12,
    /// repro-condensed-dyn-lyrics.lys). The first part's stands; a later part's is left out of
    /// the score's content when it has the same level (or text), the same side and the same
    /// moment. A dynamic only one part writes is kept as it is.
    /// <para>
    /// Where the parts write DIFFERENT levels at one moment, or hairpins that are not one over
    /// the same bars, the upper part's stands ABOVE the staff and the lower part's below
    /// (grammar evaluation 3, 2026-11-13: <c>@mf</c> over <c>@p</c> read "mpf", a <c>&lt;</c> through
    /// a <c>&gt;</c> an X). LILYSHARP-OWN, after the reading LilyPond offers: its two voices' dynamics
    /// both go below, stacked (MEASURED 2.26.0, Lab sessions/p1226/md/eval3/fixC/a2lp.ly — legible,
    /// and whose is whose is a guess), and <c>\dynamicUp</c> on the upper voice (ly/property-init.ly:
    /// <c>\override DynamicLineSpanner.direction = #UP</c> and its text and hairpin) gives each
    /// voice its side; <c>\partCombine</c> on the same music drops the upper part's first level.
    /// </para>
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond's Dynamic_engraver stands in the Voice context
    /// (ly/engraver-init.ly), so two voices' equal dynamics are both engraved there and a
    /// writer removes one by hand. A condensed staff is Lily#'s own item — two PARTS on one
    /// staff, each written to stand alone — and the choir or desk it prints reads one dynamic
    /// for both. The combined staff already says so of its own
    /// (<c>CombinedStaffReaddress.Apply</c>'s duplicate key).
    /// A later part's hairpin is a duplicate exactly when it is detected with the same ends
    /// (bar and item), direction and side as an earlier part's — the two that were drawn on
    /// one place while a hairpin held no voice (until session 1238), and that would now be
    /// two wedges under one another.
    /// </remarks>
    private void JunkCondensedStaffDuplicateDynamics(
        List<StaffCollection> collections, Dictionary<string, ImmutableArray<Voice>> staffVoices)
    {
        _condensedStaffDuplicateDynamics.Clear();
        _condensedStaffDynamicSides.Clear();
        foreach (int staff in collections.Where(c => c.Appended).Select(c => c.Staff).Distinct().ToList())
        {
            var parts = collections.Where(c => c.Staff == staff).ToList();
            // This staff's levels are the STAFF's: the copy of a level that two parts write is
            // printed once (below), so a part's hairpin is ended by whichever part's copy
            // stands, not by its own voice's next one (MusicMarkItem.HairpinEndsOnStaff).
            foreach (var part in parts)
                for (int i = part.MarksFrom; i < part.MarksTo; i++)
                    if (IsHairpinStart(_musicMarks[i]) && !_musicMarks[i].HairpinEndsOnStaff)
                        _musicMarks[i] = _musicMarks[i] with { HairpinEndsOnStaff = true };
            // A level that takes a side here: one that writes none itself.
            static bool Sided(DynamicItem d) => !d.IsExpressiveText && !d.OnMultiMeasureRest
                && d.WrittenAbove == null && d.Level != Syntax.DynamicLevel.Niente;
            // The upper part's levels that stand against a lower part's different one.
            var against = new HashSet<DynamicItem>();
            // The moment of a part's dynamic is the one its carrier stamped on it
            // (DynamicItem.Moment — a level's by CollectDynamics, a text's by
            // CollectArticulations). Until session 1313 it was added up again here, the
            // lengths before its item in its own voice: the same number on each of the 3,425
            // dynamics of 1,289 books that have an item to count to (Lab
            // sessions/p1313/moment-vs-sum.txt), and a second spelling of it. (The other two
            // are an empty chord after the last bar, `<>@pp`, which had no moment here.)
            var standing = new List<(DynamicItem Dynamic, Fraction Onset)>();
            for (int p = 0; p < parts.Count; p++)
            {
                int standingBefore = standing.Count;
                for (int i = parts[p].DynamicsFrom; i < parts[p].DynamicsTo; i++)
                {
                    var d = _dynamics[i];
                    if (d.Moment is not { } onset)
                        continue;
                    bool written = false;
                    for (int s = 0; s < standingBefore && !written; s++)
                    {
                        var (e, eOnset) = standing[s];
                        written = e.MeasureIndex == d.MeasureIndex && eOnset == onset
                            && e.Level == d.Level && e.Text == d.Text && e.IsAbove == d.IsAbove
                            && e.IsExpressiveText == d.IsExpressiveText && e.IsSubito == d.IsSubito && e.IsEditorial == d.IsEditorial
                            && e.OnMultiMeasureRest == d.OnMultiMeasureRest;
                    }
                    if (written)
                        _condensedStaffDuplicateDynamics.Add(d);
                    else
                    {
                        // A DIFFERENT level at the moment of an earlier part's: each on its own
                        // side of the staff, where both were printed on one spot ("mpf").
                        for (int s = 0; s < standingBefore && Sided(d); s++)
                            if (standing[s] is var (e, eOnset) && e.MeasureIndex == d.MeasureIndex && eOnset == onset && Sided(e))
                            {
                                _condensedStaffDynamicSides[e] = true;
                                _condensedStaffDynamicSides[d] = false;
                                against.Add(e);
                            }
                        standing.Add((d, onset));
                    }
                }
            }

            static bool IsHairpinStart(MusicMarkItem m)
                => m.Type is MusicMarkType.Cresc or MusicMarkType.Decresc or MusicMarkType.Dim;
            int PartOfMark(int index) => parts.FindIndex(c => index >= c.MarksFrom && index < c.MarksTo);
            bool laterPartOpensOne = false;
            for (int p = 1; p < parts.Count && !laterPartOpensOne; p++)
                for (int i = parts[p].MarksFrom; i < parts[p].MarksTo && !laterPartOpensOne; i++)
                    laterPartOpensOne = IsHairpinStart(_musicMarks[i]);
            if (!laterPartOpensOne)
                continue;
            var marks = _musicMarks.ToImmutableArray();
            // (With the score's plays, as the page pairs them: a section played twice is two
            // plays, and its hairpin's second playing does not end its first. No net sees the
            // plays here — the two parts' hairpins are compared with one another and both
            // are read the same way, with them or without; asked without, session 1241's
            // poison left the suite green.)
            // (A part's niente is read even where the staff prints the earlier part's: it is
            // its own hairpin's circle. Left out, two parts' `@niente@cresc … @f` were two
            // hairpins, one circled and one not, under two f's — Lab sessions/p1439/cs n1.)
            var hairpins = Layout.HairpinEngraver.DetectHairpins(marks,
                _dynamics.Where(d => !_condensedStaffDuplicateDynamics.Contains(d) || d.Level == Syntax.DynamicLevel.Niente).ToImmutableArray(),
                SectionPlays.Of(staffVoices.Values.SelectMany(voices => voices)));
            foreach (var later in hairpins)
            {
                if (later.StaffIndex != staff || later.SourceIndex < 0 || PartOfMark(later.SourceIndex) is not (> 0 and var laterPart))
                    continue;
                foreach (var earlier in hairpins)
                {
                    if (earlier.StaffIndex != staff || earlier.SourceIndex < 0
                        || PartOfMark(earlier.SourceIndex) is not (>= 0 and var earlierPart) || earlierPart >= laterPart
                        || earlier.Direction != later.Direction || earlier.IsAbove != later.IsAbove
                        || earlier.StartMeasureIndex != later.StartMeasureIndex || earlier.StartItemIndex != later.StartItemIndex
                        || earlier.EndMeasureIndex != later.EndMeasureIndex || earlier.EndItemIndex != later.EndItemIndex
                        || earlier.EndsAtStop != later.EndsAtStop || earlier.CircledTip != later.CircledTip
                        // …and not from levels that differ: `@mf@decresc` over `@p@decresc` is two.
                        || against.Any(e => e.MeasureIndex == earlier.StartMeasureIndex && e.ItemIndex == earlier.StartItemIndex))
                        continue;
                    _condensedStaffDuplicateDynamics.Add(marks[later.SourceIndex]);
                    break;
                }
            }

            // Two parts' hairpins that are not one, over the same bars: the upper part's above
            // the staff and the lower's below, each with the level it closes on (a `<` drawn
            // through a `>` was an X). One that writes its own side keeps it.
            void SideClosingLevel(StaffCollection part, HairpinItem hairpin, bool up)
            {
                for (int i = part.DynamicsFrom; i < part.DynamicsTo; i++)
                    if (_dynamics[i] is var d && Sided(d) && d.MeasureIndex == hairpin.EndMeasureIndex && d.ItemIndex == hairpin.EndItemIndex)
                    {
                        // The level both hairpins closed on, printed once, is now each one's own.
                        _condensedStaffDuplicateDynamics.Remove(d);
                        _condensedStaffDynamicSides[d] = up;
                    }
            }
            foreach (var later in hairpins)
            {
                if (later.StaffIndex != staff || later.SourceIndex < 0 || PartOfMark(later.SourceIndex) is not (> 0 and var laterPart)
                    || marks[later.SourceIndex].HairpinWritten != null || _condensedStaffDuplicateDynamics.Contains(marks[later.SourceIndex]))
                    continue;
                foreach (var earlier in hairpins)
                {
                    if (earlier.StaffIndex != staff || earlier.SourceIndex < 0
                        || PartOfMark(earlier.SourceIndex) is not (>= 0 and var earlierPart) || earlierPart >= laterPart
                        || marks[earlier.SourceIndex].HairpinWritten != null
                        || earlier.StartMeasureIndex > later.EndMeasureIndex || later.StartMeasureIndex > earlier.EndMeasureIndex)
                        continue;
                    _condensedStaffDynamicSides[marks[earlier.SourceIndex]] = true;
                    _condensedStaffDynamicSides[marks[later.SourceIndex]] = false;
                    SideClosingLevel(parts[earlierPart], earlier, true);
                    SideClosingLevel(parts[laterPart], later, false);
                }
            }
        }
    }

    /// <summary>
    /// ONE key, ONE time, ONE clef at a moment on a condensed staff. Every part of a
    /// <c>condensedStaff { a b }</c> walked its own music, so each wrote the section header's
    /// <c>time 12/8</c> (and its own <c>key</c>) as a change item of its own, and the staff —
    /// which is both parts' voices concatenated — drew the meter twice and the two keys on
    /// top of each other (the owner's bohemian-rhapsody, section G of its <c>tab2</c> score,
    /// 2026-10-03). Here the FIRST part's change at a moment stands and a later part's change of
    /// the same kind at the same moment is removed: in silence when it is the same change,
    /// recorded for LYS4024 when it differs (the second part's music was spelled under its own
    /// key by the collect; the staff shows the first part's — the warning is what tells the
    /// writer to make the two agree). A part's own extra voices are its own business.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/key-engraver.cc:125-130 Key_engraver::listen_key_change — one key
    ///   event a timestep for the Staff, kept by assign_event_once;
    /// LILYPOND-REF: lily/include/stream-event.hh:59-71 assign_event_once — the first event
    ///   stays, a second goes to warn_reassign_event_ptr;
    /// LILYPOND-REF: lily/stream-event.cc:103-117 warn_reassign_event_ptr — an EQUAL event is
    ///   dropped without a word ("nothing of value was lost"), a different one warns
    ///   "conflict with event" / "discarding event". The same rule <see cref="DiagnosticCodes.DoubleDynamic"/>
    ///   follows for a note's second dynamic (owner's decision, session 645).
    /// A change only a LATER part writes at a moment reaches the staff as any voice's event
    /// reaches LilyPond's Staff: it is MOVED onto the first part's voice, the one the
    /// break-align column reads (a change left on a later voice was drawn over the first
    /// voice's — the key under the meter in the owner's book). The parts' NOTES were spelled
    /// under their own keys by the collect, so wherever two parts of one staff stand in
    /// different keys the page cannot be right for both, and this says so (LYS4024, the
    /// second shape) at the change that opened the disagreement — a section that states no
    /// key reverts to the file's, which is how the owner's book got there.
    /// A combined staff needs none of this: the part combiner rewrites both streams into one
    /// (<c>PartCombiner.Combine</c>), and the time it carries is written once.
    /// </remarks>
    private void JunkCondensedStaffDuplicateChanges(
        RenderSpec renderSpec, Dictionary<string, ImmutableArray<Voice>> staffVoices,
        IReadOnlyDictionary<string, KeySignature> voiceKeyDict, List<StaffCollection> collections)
    {
        foreach (var item in renderSpec.Items)
        {
            if (item is CondensedStaffSpec condensed)
                JunkAndReaddress(condensed);
            else if (item is GrandStaffRenderSpec grand)
                foreach (var member in grand.GrandStaff.Members)
                    if (member is CondensedStaffSpec nested)
                        JunkAndReaddress(nested);
        }

        void JunkAndReaddress(CondensedStaffSpec condensed)
        {
            _condensedChangeShifts.Clear();
            JunkOnOneCondensedStaff(condensed, staffVoices, voiceKeyDict);
            if (_condensedChangeShifts.Count > 0)
                ReaddressAfterCondensedChanges(condensed, collections);
        }
    }

    // Every item the junk below took out of a part's bar or put into one, in the order it did:
    // the part, its voice, the bar, the item's index — as collected for one taken out, as the
    // bar stood when it went in for one put in. Read by ReaddressAfterCondensedChanges.
    private readonly List<(string Part, int Voice, int Measure, int Index, bool Inserted)> _condensedChangeShifts = new();

    /// <summary>
    /// The marks of a condensed staff's parts follow their notes when a change leaves a bar or
    /// enters it (grammar evaluation 4, 2026-11-13). A mark is addressed by staff, voice, bar
    /// and the ITEM INDEX it was collected at, and <see cref="JunkOnOneCondensedStaff"/> takes
    /// a later part's key / time / clef change out of its bar — every item behind it one index
    /// down — and puts a change only a later part writes into the first part's bar — every
    /// item behind it one index up. Until then the marks kept their numbers: in a bar that
    /// opens with a change (every section whose header states a key) the lower part's
    /// <c>@p</c>, <c>@staccato</c> and <c>@text</c> stood one note late, and under a change only
    /// the lower part wrote, the UPPER part's accent and hairpin one note early (Lab
    /// sessions/p1226/md/eval4/fixS1/p3). The words under a part's own staff were the same
    /// defect and are mended where that staff takes its voices (VoicesFor).
    /// </summary>
    /// <remarks>
    /// The sinks are the collector's lists that carry a collected item index with their voice:
    /// dynamics (and the free text riding them), articulations, music marks (a hairpin's ends,
    /// a spanner's), tuplet brackets, arpeggios and grace runs. Ties, slurs and beams are
    /// stamped by the layout on the staff's finished voices and were never wrong.
    /// ⚠️ Not re-addressed, no book to read them on: grob overrides, figured bass, a beat
    /// repeat's item — none carries a part's voice on a condensed staff today.
    /// </remarks>
    private void ReaddressAfterCondensedChanges(CondensedStaffSpec condensed, List<StaffCollection> collections)
    {
        // The staff: the one a later part of this spec was appended to.
        int staff = -1;
        foreach (var c in collections)
            if (c.Appended && condensed.PartNames.Contains(c.Part))
                staff = c.Staff;
        if (staff < 0)
            return;
        var shifts = new Dictionary<(int Slot, int Measure), List<(int Index, bool Inserted)>>();
        foreach (var (part, voice, measure, index, inserted) in _condensedChangeShifts)
        {
            int at = collections.FindLastIndex(c => c.Staff == staff && c.Part == part);
            if (at < 0)
                continue;
            var key = (collections[at].FirstVoice + voice, measure);
            if (!shifts.TryGetValue(key, out var list))
                shifts[key] = list = new List<(int, bool)>();
            list.Add((index, inserted));
        }
        if (shifts.Count == 0)
            return;

        int Moved(int onStaff, int slot, int measure, int index)
        {
            if (onStaff != staff || index < 0 || !shifts.TryGetValue((slot, measure), out var list))
                return index;
            int to = index;
            foreach (var (changed, inserted) in list)
                if (inserted) { if (to >= changed) to++; }      // in the order they went in
                else if (changed < index) to--;                 // each counted as collected
            return to;
        }

        for (int i = 0; i < _dynamics.Count; i++)
        {
            var d = _dynamics[i];
            int to = Moved(d.StaffIndex, d.VoiceIndex, d.MeasureIndex, d.ItemIndex);
            if (to != d.ItemIndex)
                Rekey(d, _dynamics[i] = d with { ItemIndex = to });
        }
        for (int i = 0; i < _articulations.Count; i++)
        {
            var a = _articulations[i];
            int to = Moved(a.StaffIndex, a.VoiceIndex, a.MeasureIndex, a.ItemIndex);
            int last = Moved(a.StaffIndex, a.VoiceIndex, a.MeasureIndex, a.GroupLastItemIndex);
            if (to != a.ItemIndex || last != a.GroupLastItemIndex)
                _articulations[i] = a with { ItemIndex = to, GroupLastItemIndex = last };
        }
        for (int i = 0; i < _musicMarks.Count; i++)
        {
            var m = _musicMarks[i];
            int to = Moved(m.StaffIndex, m.VoiceIndex, m.MeasureIndex, m.AnchorItemIndex);
            if (to != m.AnchorItemIndex)
                Rekey(m, _musicMarks[i] = m with { AnchorItemIndex = to });
        }
        for (int i = 0; i < _tupletBrackets.Count; i++)
        {
            var t = _tupletBrackets[i];
            int from = Moved(t.StaffIndex, t.VoiceIndex, t.MeasureIndex, t.StartNoteIndex);
            int to = Moved(t.StaffIndex, t.VoiceIndex, t.MeasureIndex, t.EndNoteIndex);
            if (from != t.StartNoteIndex || to != t.EndNoteIndex)
                _tupletBrackets[i] = t with { StartNoteIndex = from, EndNoteIndex = to };
        }
        for (int i = 0; i < _arpeggios.Count; i++)
        {
            var a = _arpeggios[i];
            int to = Moved(a.StaffIndex, a.VoiceIndex, a.MeasureIndex, a.ItemIndex);
            if (to != a.ItemIndex)
                _arpeggios[i] = a with { ItemIndex = to };
        }
        for (int i = 0; i < _graceNotes.Count; i++)
        {
            var g = _graceNotes[i];
            int to = Moved(g.StaffIndex, g.VoiceIndex, g.MeasureIndex, g.MainNoteItemIndex);
            var columns = g.ColumnItemIndices.IsDefaultOrEmpty ? g.ColumnItemIndices
                : g.ColumnItemIndices.Select(c => Moved(g.StaffIndex, g.VoiceIndex, g.MeasureIndex, c)).ToImmutableArray();
            if (to != g.MainNoteItemIndex || (!columns.IsDefaultOrEmpty && !columns.SequenceEqual(g.ColumnItemIndices)))
                _graceNotes[i] = new GraceNoteItem(g.Type, g.Columns, g.MeasureIndex, to, g.SourcePosition,
                    g.StaffIndex, g.VoiceIndex, columns)
                { IsAfterGrace = g.IsAfterGrace, CrossStaffIndex = g.CrossStaffIndex };
        }

        // What JunkCondensedStaffDuplicateDynamics said of a mark, by the object, goes with it.
        void Rekey(object was, object now)
        {
            if (_condensedStaffDuplicateDynamics.Remove(was))
                _condensedStaffDuplicateDynamics.Add(now);
            if (_condensedStaffDynamicSides.Remove(was, out bool up))
                _condensedStaffDynamicSides[now] = up;
        }
    }

    private void JunkOnOneCondensedStaff(CondensedStaffSpec condensed,
        Dictionary<string, ImmutableArray<Voice>> staffVoices, IReadOnlyDictionary<string, KeySignature> voiceKeyDict)
    {
        if (condensed.PartNames.Length < 2)
            return;
        string firstPart = condensed.PartNames[0];
        if (!staffVoices.TryGetValue(firstPart, out var firstVoices) || firstVoices.Length == 0)
            return;
        var firstMeasures = firstVoices[0].Measures.ToArray();
        bool firstChanged = false;
        // Each part's OWN clef timeline, read before the changes below are moved or junked:
        // what its notes were placed under (PlaceUnderTheStaffsClefs).
        var ownClefs = new Dictionary<string, List<(int Measure, Fraction Onset, ClefType Clef)>>(StringComparer.Ordinal);
        foreach (string name in condensed.PartNames)
            if (staffVoices.TryGetValue(name, out var pv) && pv.Length > 0)
                ownClefs[name] = ClefEvents(pv[0].Measures);

        // Each part's key timeline as the collect spelled its notes: the opening key (the
        // part's own header key, else the score's) and its own key changes, in order.
        KeySignature OpeningKey(string part) => voiceKeyDict.TryGetValue(part, out var k)
            ? k : new KeySignature(_v.Meta.InitialKeySharps, _v.Meta.InitialKeyCustom);
        static List<(int Measure, Fraction Onset, KeySignatureChangeItem Item)> KeyEvents(ImmutableArray<Measure> measures)
        {
            var list = new List<(int, Fraction, KeySignatureChangeItem)>();
            for (int m = 0; m < measures.Length; m++)
            {
                var at = Fraction.Zero;
                foreach (var it in measures[m].Items)
                {
                    if (it is KeySignatureChangeItem kc)
                        list.Add((m, at, kc));
                    at += it.Duration;
                }
            }
            return list;
        }
        static KeySignature KeyInForce(KeySignature opening, List<(int Measure, Fraction Onset, KeySignatureChangeItem Item)> events, int m, Fraction at)
        {
            var key = opening;
            foreach (var (em, eat, item) in events)
                if (em < m || (em == m && eat <= at))
                    key = item.NewKey;
            return key;
        }
        var firstKeyEvents = KeyEvents(firstVoices[0].Measures);
        var firstOpening = OpeningKey(firstPart);

        for (int p = 1; p < condensed.PartNames.Length; p++)
        {
            string part = condensed.PartNames[p];
            if (!staffVoices.TryGetValue(part, out var voices) || voices.Length == 0)
                continue;
            var partKeyEvents = KeyEvents(voices[0].Measures);
            var partOpening = OpeningKey(part);
            // The moments where the two parts' keys in force part company, each said once.
            var disagreed = new HashSet<(int, Fraction)>();
            void CheckKeys(int m, Fraction at, int sourcePosition)
            {
                var mine = KeyInForce(partOpening, partKeyEvents, m, at);
                var theirs = KeyInForce(firstOpening, firstKeyEvents, m, at);
                if (mine == theirs || !disagreed.Add((m, at)))
                    return;
                _condensedStaffChangeWarnings.Add(new CondensedStaffChangeWarning(
                    sourcePosition, "key", part, firstPart, Junked: false, KeyWords(theirs), KeyWords(mine)));
            }
            // The first part's own key changes open a disagreement too (its section reverted
            // to the file's key where this part's stated one) — said at the first part's change.
            foreach (var (em, eat, item) in firstKeyEvents)
                if (partKeyEvents.All(e => e.Measure != em || e.Onset != eat))
                    CheckKeys(em, eat, item.SourcePosition);

            Voice[]? rewritten = null;
            for (int vi = 0; vi < voices.Length; vi++)
            {
                var measures = voices[vi].Measures;
                Measure[]? fitted = null;
                for (int m = 0; m < measures.Length; m++)
                {
                    var at = Fraction.Zero;
                    List<MusicItem>? kept = null;
                    var items = measures[m].Items;
                    for (int i = 0; i < items.Length; i++)
                    {
                        var it = items[i];
                        int kind = it switch
                        {
                            KeySignatureChangeItem => 1,
                            TimeSignatureChangeItem => 2,
                            ClefChangeItem { IsCue: false } => 3,
                            _ => 0,
                        };
                        if (kind != 0)
                        {
                            if (kind == 1 && vi == 0)
                                CheckKeys(m, at, it.SourcePosition);
                            var standing = m < firstMeasures.Length ? ChangeAt(firstMeasures[m], at, kind) : null;
                            if (standing != null)
                            {
                                // The first part's change stands; this one is junked — in silence
                                // when it is the same change.
                                if (!SameChange(standing, it))
                                    _condensedStaffChangeWarnings.Add(new CondensedStaffChangeWarning(
                                        it.SourcePosition, kind switch { 1 => "key", 2 => "time", _ => "clef" }, part, firstPart, Junked: true));
                            }
                            else if (m < firstMeasures.Length)
                            {
                                // Only this part writes it: the staff takes it, on the voice the
                                // break-align column reads.
                                firstMeasures[m] = firstMeasures[m] with { Items = WithChangeAt(firstMeasures[m].Items, at, kind, it, out int wentIn) };
                                firstChanged = true;
                                _condensedChangeShifts.Add((firstPart, 0, m, wentIn, true));
                            }
                            else
                                continue;   // past the first part's last bar: nothing to stand it on; left as it is
                            kept ??= new List<MusicItem>(items.Take(i));
                            _condensedChangeShifts.Add((part, vi, m, i, false));
                            continue;
                        }
                        kept?.Add(it);
                        at += it.Duration;
                    }
                    if (kept != null)
                    {
                        fitted ??= measures.ToArray();
                        fitted[m] = measures[m] with { Items = kept.ToImmutableArray() };
                    }
                }
                if (fitted != null)
                {
                    rewritten ??= voices.ToArray();
                    rewritten[vi] = voices[vi] with { Measures = fitted.ToImmutableArray() };
                }
            }
            if (rewritten != null)
                staffVoices[part] = rewritten.ToImmutableArray();
        }
        if (firstChanged)
        {
            var updated = firstVoices.ToArray();
            updated[0] = firstVoices[0] with { Measures = firstMeasures.ToImmutableArray() };
            staffVoices[firstPart] = updated.ToImmutableArray();
        }
        PlaceUnderTheStaffsClefs(condensed, staffVoices, ownClefs);

        static int KindOf(MusicItem it) => it switch
        {
            KeySignatureChangeItem => 1,
            TimeSignatureChangeItem => 2,
            ClefChangeItem { IsCue: false } => 3,
            _ => 0,
        };

        // The change of `kind` standing at `onset` of `measure`, or null.
        static MusicItem? ChangeAt(Measure measure, Fraction onset, int kind)
        {
            var at = Fraction.Zero;
            foreach (var it in measure.Items)
            {
                if (at > onset)
                    return null;
                if (at == onset && KindOf(it) == kind)
                    return it;
                at += it.Duration;
            }
            return null;
        }

        // `items` with `change` inserted at `onset`, behind the changes already standing there
        // (a clef before a key before a meter, as LilyPond's break-align order has them).
        static ImmutableArray<MusicItem> WithChangeAt(ImmutableArray<MusicItem> items, Fraction onset, int kind, MusicItem change, out int index)
        {
            var at = Fraction.Zero;
            index = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                if (at > onset || (at == onset && (KindOf(items[i]) == 0 || KindOf(items[i]) > kind)))
                {
                    index = i;
                    break;
                }
                at += items[i].Duration;
            }
            return items.Insert(index, change);
        }

        static bool SameChange(MusicItem a, MusicItem b) => (a, b) switch
        {
            (KeySignatureChangeItem ka, KeySignatureChangeItem kb) => ka.NewKey == kb.NewKey,
            (TimeSignatureChangeItem ta, TimeSignatureChangeItem tb) => ta.NewTime == tb.NewTime,
            (ClefChangeItem ca, ClefChangeItem cb) => ca.NewClef == cb.NewClef,
            _ => false,
        };

        static string KeyWords(KeySignature key) => key.Custom != null ? "a custom key"
            : key.Sharps == 0 ? "no sharps or flats"
            : $"{Math.Abs(key.Sharps)} {(key.Sharps > 0 ? "sharp" : "flat")}{(Math.Abs(key.Sharps) == 1 ? "" : "s")}";
    }

    /// <summary>The clef changes of <paramref name="measures"/> (not a cue's), in order.</summary>
    private static List<(int Measure, Fraction Onset, ClefType Clef)> ClefEvents(ImmutableArray<Measure> measures)
    {
        var list = new List<(int, Fraction, ClefType)>();
        for (int m = 0; m < measures.Length; m++)
        {
            var at = Fraction.Zero;
            foreach (var it in measures[m].Items)
            {
                if (it is ClefChangeItem { IsCue: false } clef)
                    list.Add((m, at, clef.NewClef));
                at += it.Duration;
            }
        }
        return list;
    }

    /// <summary>
    /// <paramref name="finished"/>'s voices and measures — the score's barlines, numbering and
    /// marks — holding <paramref name="own"/>'s items, measure for measure: a part collected
    /// again under another staff's clef (CollectMultiStaff's VoicesFor). When the two do not
    /// have the same voices and measures, <paramref name="finished"/> as it is.
    /// </summary>
    private static ImmutableArray<Voice> WithItemsOf(ImmutableArray<Voice> finished, ImmutableArray<Voice> own)
    {
        if (finished.Length != own.Length)
            return finished;
        for (int vi = 0; vi < finished.Length; vi++)
            if (finished[vi].Measures.Length != own[vi].Measures.Length)
                return finished;
        var voices = new Voice[finished.Length];
        for (int vi = 0; vi < finished.Length; vi++)
        {
            var measures = finished[vi].Measures.ToBuilder();
            for (int m = 0; m < measures.Count; m++)
                measures[m] = measures[m] with { Items = own[vi].Measures[m].Items };
            voices[vi] = finished[vi] with { Measures = measures.ToImmutable() };
        }
        return voices.ToImmutableArray();
    }

    /// <summary>
    /// Every note of a condensed staff placed under the clef THE STAFF stands in at its moment,
    /// not the one its own part was walked under.
    /// </summary>
    /// <remarks>
    /// <see cref="RenderSpec.WrittenClefOf"/> starts every part under the staff's clef, but a
    /// clef CHANGE is one part's: the collect placed that part's later notes under it and the
    /// other parts' under theirs, while the staff takes ONE change (the junk pass above). So a
    /// change only the cello writes turned the staff to the bass clef and left the viola's notes
    /// where the alto clef puts them — MEASURED (LilyPond 2.26.0, Lab sessions/p903/c2 cc.lys):
    /// the twin's <c>&lt;&lt; \vla \\ \vc &gt;&gt;</c> moves both, a <c>\clef</c> in any voice
    /// being the Staff's. A position is a diatonic distance from the middle line, so placing a
    /// note under another clef is a shift by the distance between the two clefs' middle-line
    /// pitches (<see cref="MiddleLinePitch"/>).
    /// </remarks>
    private static void PlaceUnderTheStaffsClefs(CondensedStaffSpec condensed,
        Dictionary<string, ImmutableArray<Voice>> staffVoices,
        Dictionary<string, List<(int Measure, Fraction Onset, ClefType Clef)>> ownClefs)
    {
        if (condensed.PartNames.Length < 2
            || !staffVoices.TryGetValue(condensed.PartNames[0], out var firstVoices) || firstVoices.Length == 0)
            return;
        var staffClefs = ClefEvents(firstVoices[0].Measures);

        foreach (string part in condensed.PartNames)
        {
            if (!ownClefs.TryGetValue(part, out var own) || !staffVoices.TryGetValue(part, out var voices))
                continue;
            if (own.Count == 0 && staffClefs.Count == 0)
                continue;
            Voice[]? rewritten = null;
            for (int vi = 0; vi < voices.Length; vi++)
            {
                var measures = voices[vi].Measures;
                Measure[]? fitted = null;
                for (int m = 0; m < measures.Length; m++)
                {
                    var items = measures[m].Items;
                    MusicItem[]? moved = null;
                    var at = Fraction.Zero;
                    for (int i = 0; i < items.Length; i++)
                    {
                        int shift = Diatonic(InForce(condensed.Clef, own, m, at))
                            - Diatonic(InForce(condensed.Clef, staffClefs, m, at));
                        if (shift != 0)
                        {
                            MusicItem? placed = items[i] switch
                            {
                                NoteItem n => n with { StaffPosition = n.StaffPosition + shift },
                                ChordItem c => c with
                                {
                                    Notes = c.Notes.Select(x => x with { StaffPosition = x.StaffPosition + shift }).ToImmutableArray(),
                                },
                                RestItem { StaffPosition: { } p } r => r with { StaffPosition = p + shift },
                                _ => null,
                            };
                            if (placed != null)
                                (moved ??= items.ToArray())[i] = placed;
                        }
                        at += items[i].Duration;
                    }
                    if (moved != null)
                        (fitted ??= measures.ToArray())[m] = measures[m] with { Items = moved.ToImmutableArray() };
                }
                if (fitted != null)
                    (rewritten ??= voices.ToArray())[vi] = voices[vi] with { Measures = fitted.ToImmutableArray() };
            }
            if (rewritten != null)
                staffVoices[part] = rewritten.ToImmutableArray();
        }
    }

    /// <summary>The clef in force at (<paramref name="m"/>, <paramref name="at"/>) on a staff
    /// that opens with <paramref name="opening"/> and changes at <paramref name="events"/>.</summary>
    private static ClefType InForce(ClefType opening, List<(int Measure, Fraction Onset, ClefType Clef)> events, int m, Fraction at)
    {
        var clef = opening;
        foreach (var (em, eat, c) in events)
            if (em < m || (em == m && eat <= at))
                clef = c;
        return clef;
    }

    /// <summary>The diatonic number of a clef's middle line — two clefs' difference is the shift
    /// of a note's staff position from one to the other (<see cref="MiddleLinePitch"/>).</summary>
    private static int Diatonic(ClefType clef) => MiddleLinePitch(clef) is var (step, octave) ? step + octave * 7 : 0;

    /// <summary>
    /// Moves every <c>@cross</c> note to the staff it is drawn on: its position is read under
    /// that staff's clef in force at the note, and it is stamped with the staff's global index
    /// (<see cref="MusicItem.CrossStaffIndex"/>). The note stays in its own voice — its time, its
    /// beam and its sound are its part's. The target staff is told which notes stand on it
    /// (<see cref="Staff.CrossedIn"/>), because its skyline holds their heads.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/change-iterator.cc:74-99 Change_iterator::process — <c>\change Staff</c> re-parents the Voice,
    ///   so its heads read that Staff's clef (<c>middleCPosition</c>) from then on.
    /// Which staff: <see cref="Layout.CrossStaffEngraver.TargetStaffOf"/> over the score's NOTATION
    /// staves; with no other notation staff nothing moves (LYS4031 says so).
    /// </remarks>
    private ImmutableArray<StaffGroup> MoveCrossStaffNotes(ImmutableArray<StaffGroup> staffGroups,
        Func<Staff, KeySignature> openingKeyOf)
    {
        var staves = staffGroups.SelectMany(g => g.Staves).ToArray();
        var notation = new List<int>(staves.Length);
        for (int i = 0; i < staves.Length; i++)
            if (!staves[i].IsTab && !staves[i].IsTextRow && !staves[i].IsOssia)
                notation.Add(i);
        if (notation.Count < 2)
            return staffGroups;

        // A two-staff grand staff's hands cross to each other, whatever else the score holds.
        var otherHand = new int[staves.Length];
        Array.Fill(otherHand, -1);
        for (int g = 0, first = 0; g < staffGroups.Length; first += staffGroups[g].Staves.Length, g++)
        {
            if (staffGroups[g].Type != StaffGroupType.GrandStaff)
                continue;
            var hands = notation.Where(i => i >= first && i < first + staffGroups[g].Staves.Length).ToList();
            if (hands.Count == 2)
                (otherHand[hands[0]], otherHand[hands[1]]) = (hands[1], hands[0]);
        }

        var clefEvents = new List<(int Measure, Fraction Onset, ClefType Clef)>?[staves.Length];
        List<(int Measure, Fraction Onset, ClefType Clef)> EventsOf(int i) =>
            clefEvents[i] ??= staves[i].Voices.Length > 0
                ? ClefEvents(staves[i].Voices[0].Measures)
                : new();

        var crossedIn = new List<CrossedNote>?[staves.Length];
        var restsIn = new List<CrossedNote>?[staves.Length];
        var moved = new Staff?[staves.Length];
        for (int n = 0; n < notation.Count; n++)
        {
            int source = notation[n];
            int target = otherHand[source] >= 0 ? otherHand[source] : notation[Layout.CrossStaffEngraver.TargetStaffOf(n, notation.Count)];
            var voices = staves[source].Voices;
            Voice[]? newVoices = null;
            for (int vi = 0; vi < voices.Length; vi++)
            {
                var measures = voices[vi].Measures;
                Measure[]? newMeasures = null;
                for (int m = 0; m < measures.Length; m++)
                {
                    var items = measures[m].Items;
                    MusicItem[]? newItems = null;
                    var at = Fraction.Zero;
                    for (int i = 0; i < items.Length; i++)
                    {
                        var item = items[i];
                        // A rest that writes @cross moves too (owner's decision 2026-11-21,
                        // docs/cross-rest-design.md): a pitched one is read again under the
                        // target staff's clef, as a note is.
                        if (item.CrossWritten && item is NoteItem or ChordItem or RestItem)
                        {
                            int shift = Diatonic(InForce(staves[source].Clef, EventsOf(source), m, at))
                                - Diatonic(InForce(staves[target].Clef, EventsOf(target), m, at));
                            (newItems ??= items.ToArray())[i] = item switch
                            {
                                NoteItem note => note with { StaffPosition = note.StaffPosition + shift, CrossStaffIndex = target },
                                ChordItem chord => chord with
                                {
                                    Notes = chord.Notes.Select(x => x with { StaffPosition = x.StaffPosition + shift }).ToImmutableArray(),
                                    CrossStaffIndex = target,
                                },
                                RestItem rest => rest with
                                {
                                    StaffPosition = rest.StaffPosition + shift,
                                    CrossStaffIndex = target,
                                },
                                _ => item,
                            };
                        }
                        at += item.Duration;
                    }
                    if (newItems != null)
                    {
                        // A grace run that moved (every note @cross): its main item's LeadingGrace
                        // columns — the copy the grace engraver places — take the moved positions.
                        SyncMovedLeadingGrace(newItems);
                        (newMeasures ??= measures.ToArray())[m] = measures[m] with { Items = ImmutableArray.Create(newItems) };
                    }
                }
                if (newMeasures != null)
                {
                    MarkBarsClosedWithoutWish(newMeasures);
                    var measuresNow = ImmutableArray.Create(newMeasures);
                    (newVoices ??= voices.ToArray())[vi] = voices[vi] with { Measures = measuresNow };
                }
            }
            if (newVoices != null)
                moved[source] = staves[source] with { Voices = ImmutableArray.Create(newVoices), HasMovedNotes = true };
        }

        var finals = new Staff[staves.Length];
        for (int i = 0; i < finals.Length; i++)
            finals[i] = moved[i] ?? staves[i];

        // What each DRAWN staff owes now, with the columns packed again where it adds any.
        var owed = StaffAccidentals.ApplyAcrossStaves(finals, _accidentalStyle, openingKeyOf);
        for (int i = 0; i < finals.Length; i++)
            if (owed[i] != finals[i].Voices)
                finals[i] = finals[i] with { Voices = RepackAccidentalColumns(owed[i]) };

        // The addresses last: they hold the measures as they finally stand. A moved GRACE item
        // is not among them: its run is placed and seeded by the grace engraver's own chain
        // (SkylineBuilder.GraceSeedsFor's foreign runs), not by the staff's column walk.
        foreach (var staff in finals)
            foreach (var voice in staff.Voices)
                for (int m = 0; m < voice.Measures.Length; m++)
                {
                    var items = voice.Measures[m].Items;
                    for (int i = 0; i < items.Length; i++)
                        if (items[i].CrossStaffIndex >= 0 && items[i] is RestItem)
                            (restsIn[items[i].CrossStaffIndex] ??= new()).Add(new CrossedNote(voice.Measures, m, i));
                        else if (items[i].CrossStaffIndex >= 0 && !items[i].GraceTime)
                            (crossedIn[items[i].CrossStaffIndex] ??= new()).Add(new CrossedNote(voice.Measures, m, i));
                }
        for (int i = 0; i < finals.Length; i++)
        {
            if (crossedIn[i] is { } here)
                finals[i] = finals[i] with { CrossedIn = here.ToImmutableArray() };
            if (restsIn[i] is { } rests)
                finals[i] = finals[i] with { RestsCrossedIn = rests.ToImmutableArray() };
        }
        // After every staff has its moved notes: the knee reads the boxes of both.
        RestampMovedBeams(finals);
        // And with the stems settled: the columns a moved note shares with the staff it stands on.
        SolveCrossCollisions(finals);
        // Last, with every staff as it stands: where each moved rest sits on the staff it moved
        // to — that staff's Rest_collision, which only here can see both staves.
        StampCrossedRestShifts(finals);

        int walk = 0;
        return staffGroups.Select(g => g with
        {
            Staves = g.Staves.Select(_ => finals[walk++]).ToImmutableArray(),
        }).ToImmutableArray();
    }

    /// <summary>
    /// Re-reads each main item's <c>LeadingGrace</c> heads — position and accidental, column for
    /// column, head for head — off the grace items before it, once <c>@cross</c> moved them
    /// (<see cref="MoveCrossStaffNotes"/>): the run's columns are the copy the grace engraver
    /// places (<c>StaffAccidentals.SyncGraceNotes</c> reads them into the score's groups), and
    /// a head's position is what moved. The accidental sync (<c>StaffAccidentals.SyncLeadingGrace</c>)
    /// matches heads BY position, which a move breaks, so this one matches by order.
    /// </summary>
    private static void SyncMovedLeadingGrace(MusicItem[] items)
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
            if (run.Count != lead.Length || !run.Any(r => r.CrossStaffIndex >= 0))
                continue;
            ImmutableArray<GraceColumnInfo>.Builder? b = null;
            for (int k = 0; k < run.Count; k++)
            {
                var heads = lead[k].Heads;
                var newHeads = heads;
                for (int h = 0; h < heads.Length; h++)
                {
                    (int Position, string? Accidental)? moved = run[k] switch
                    {
                        NoteItem n when heads.Length == 1 => (n.StaffPosition, n.Accidental),
                        ChordItem c when h < c.Notes.Length => (c.Notes[h].StaffPosition, c.Notes[h].Accidental),
                        _ => null,
                    };
                    if (moved is { } to && (to.Position != heads[h].StaffPosition || to.Accidental != heads[h].Accidental))
                        newHeads = newHeads.SetItem(h, heads[h] with { StaffPosition = to.Position, Accidental = to.Accidental });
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
    /// The score's grace runs whose every column <c>@cross</c> moved (<see cref="MoveCrossStaffNotes"/>
    /// stamped the items): the run takes the staff it is drawn on
    /// (<see cref="GraceNoteItem.CrossStaffIndex"/>), so the engraver places it in that staff's
    /// frame and that staff's profile reserves it (SkylineBuilder.GraceSeedsFor).
    /// </summary>
    private void StampMovedGraceRuns(IReadOnlyList<Staff> stavesInOrder)
    {
        for (int g = 0; g < _graceNotes.Count; g++)
        {
            var gn = _graceNotes[g];
            if (gn.ColumnItemIndices.IsDefaultOrEmpty || gn.StaffIndex < 0 || gn.StaffIndex >= stavesInOrder.Count)
                continue;
            var voices = stavesInOrder[gn.StaffIndex].Voices;
            if (gn.VoiceIndex < 0 || gn.VoiceIndex >= voices.Length)
                continue;
            var measures = voices[gn.VoiceIndex].Measures;
            if (gn.MeasureIndex < 0 || gn.MeasureIndex >= measures.Length)
                continue;
            var items = measures[gn.MeasureIndex].Items;
            int target = -1;
            foreach (int index in gn.ColumnItemIndices)
                if (index >= 0 && index < items.Length && items[index].CrossStaffIndex >= 0)
                {
                    target = items[index].CrossStaffIndex;
                    break;
                }
            if (target >= 0 && target != gn.CrossStaffIndex)
                _graceNotes[g] = new GraceNoteItem(gn.Type, gn.Columns, gn.MeasureIndex,
                    gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex, gn.ColumnItemIndices)
                { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = target };
        }
    }

    /// <summary>
    /// The bake stamped each beam's direction off the positions the notes had before
    /// <c>@cross</c> moved them; every later reader of a note's stem (the spacing, a tuplet's
    /// side, a slur's end) asks the stamp, so a beam with a moved member is stamped again — with
    /// its knee, which the pure distance decides here, before any spacing, as LilyPond's does.
    /// The pure tip goes with it, and the moved note's place in the system's frame
    /// (<see cref="MusicItem.CrossPureShift"/>).
    /// </summary>
    /// <remarks>A voice-forced beam keeps its direction, and a stem the writer turned keeps its
    /// own (lily/beam.cc:946-956 set_stem_directions). A beam reaching a staff that is not a
    /// neighbour takes no knee here: it has no pure distance (<see cref="CrossStaffPure"/>).
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1093/snum/stem): `c8( g@cross)` knees, and the
    /// up-then-down stems space the pair 3.7 apart where same-way stems gave 2.3.
    /// LILYPOND-REF: lily/note-spacing.cc:207 Note_spacing::stem_dir_correction.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1094/w3): `tuplet 3/2 { c8 gis@cross b@cross }`
    /// with every stem up stands c → gis 3.154 apart, and 1.691 without the sharp: the sharp
    /// meets the up stem of c, whose pure height unites its beam's across the staves.
    /// LILYPOND-REF: lily/stem.cc:420-439 Stem::internal_pure_height — "look for cross staff
    ///   effects": each same-way stem's tip, raised by its staff's distance from the far one.
    /// </remarks>
    private static void RestampMovedBeams(Staff[] staves)
    {
        for (int s = 0; s < staves.Length; s++)
        {
            if (!staves[s].HasMovedNotes)
                continue;
            foreach (var voice in staves[s].Voices)
                foreach (var measure in voice.Measures)
                    foreach (var item in measure.Items)
                        if (item.CrossStaffIndex >= 0 && Math.Abs(item.CrossStaffIndex - s) == 1)
                            item.StampCrossPureShift(PureShift(staves, s, item.CrossStaffIndex));
            foreach (var voice in staves[s].Voices)
            {
                var beams = new Dictionary<int, List<MusicItem>>();
                var moved = new HashSet<int>();
                foreach (var measure in voice.Measures)
                    foreach (var item in measure.Items)
                    {
                        if (item.GraceTime || (item is NoteItem n ? n.BeamId : item is ChordItem c ? c.BeamId : null) is not { } id)
                            continue;
                        if (!beams.TryGetValue(id, out var list))
                            beams[id] = list = new List<MusicItem>();
                        list.Add(item);
                        if (item.CrossStaffIndex >= 0)
                            moved.Add(id);
                    }
                foreach (int id in moved)
                {
                    var members = beams[id];
                    if (members.Any(i => i is NoteItem { VoiceStemUp: not null } or ChordItem { VoiceStemUp: not null }))
                        continue;
                    bool up = BeamDetector.DefaultStemUpOf(members);
                    bool[]? knee = null;
                    double[]? offsets = null;
                    if (members.All(m => m.CrossStaffIndex < 0 || Math.Abs(m.CrossStaffIndex - s) == 1))
                    {
                        offsets = new double[members.Count];
                        for (int i = 0; i < offsets.Length; i++)
                            offsets[i] = members[i].CrossPureShift;
                        knee = BeamDetector.KneeStemsOf(members, offsets);
                    }
                    for (int i = 0; i < members.Count; i++)
                    {
                        bool stem = knee?[i] ?? up;
                        switch (members[i])
                        {
                            case NoteItem n:
                                n.ClearBeamStamp();
                                n.StampBeam(n.ForcedStemUp ?? stem, id, null);
                                break;
                            case ChordItem c:
                                c.ClearBeamStamp();
                                c.StampBeam(c.ForcedStemUp ?? stem, id, null);
                                break;
                        }
                    }
                    if (offsets is null)
                        continue;
                    foreach (bool dir in new[] { true, false })
                        if (UnitedTip(members, offsets, dir) is { } tip)
                            foreach (var member in members)
                                switch (member)
                                {
                                    case NoteItem n when n.StemUp == dir:
                                        n.StampBeam(dir, id, tip);
                                        break;
                                    case ChordItem c when c.StemUp == dir:
                                        c.StampBeam(dir, id, tip);
                                        break;
                                }
                }
            }
        }
    }

    /// <summary>
    /// Solves each note column a moved note shares with the voices of the staff it stands on, and
    /// files the answer on every voice that has an item in it (<see cref="Voice.CrossCollisions"/>).
    /// The column holds the staff's own voices' heads (<see cref="HeldHere"/>) and the moved notes,
    /// each moved voice after the staff's own, in its own horizontal-shift slot.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-collision.cc:403-472 calc_positioning_done, per Staff.
    /// LILYSHARP-OWN: the moved voice's slot. LilyPond keeps the Voice's own horizontal-shift,
    /// and two voices of the same shift and direction share a slot with a warning ("this Voice
    /// needs a \voiceXx or \shiftXx setting"). Here the moved voice takes a slot of its own, so
    /// same-way heads stand side by side (Lab sessions/p1093/rc bar 7, as LilyPond drew them).
    ///   departs from: lily/note-collision.cc:539-581 calc_positioning_done's shift groups.
    ///   observed by: CrossStaffDrawingTests.AMovedNoteTheSameWayStandsBesideTheHeadItMeets.
    /// </remarks>
    private static void SolveCrossCollisions(Staff[] staves)
    {
        for (int t = 0; t < staves.Length; t++)
        {
            if (staves[t].CrossedIn.IsEmpty)
                continue;
            var own = HeldHere.Of(staves[t].Voices);
            // The moved voices, by their measures (a CrossedNote's address), with their staff.
            var visitors = new List<(int Staff, int Voice)>();
            var byMeasure = new SortedDictionary<int, List<CrossedNote>>();
            foreach (var crossed in staves[t].CrossedIn)
            {
                if (!byMeasure.TryGetValue(crossed.MeasureIndex, out var list))
                    byMeasure[crossed.MeasureIndex] = list = new List<CrossedNote>();
                list.Add(crossed);
            }
            var marks = new Dictionary<(int Staff, int Voice), List<CrossCollisionMark>>();
            var noteCollision = new Layout.NoteCollision();
            foreach (var (m, crossedHere) in byMeasure)
            {
                var columns = new SortedDictionary<Fraction, List<VoiceEntry>>();
                var origin = new Dictionary<int, (int Staff, int Voice)>();
                void Add(Fraction onset, VoiceEntry entry)
                {
                    if (!columns.TryGetValue(onset, out var list))
                        columns[onset] = list = new List<VoiceEntry>();
                    list.Add(entry);
                }
                for (int v = 0; v < own.Length; v++)
                {
                    if (m >= own[v].Measures.Length)
                        continue;
                    var items = own[v].Measures[m].Items;
                    var at = Fraction.Zero;
                    for (int i = 0; i < items.Length; i++)
                    {
                        var item = items[i];
                        if (item is NoteItem or ChordItem && !item.GraceTime && item.Duration > Fraction.Zero)
                            Add(at, new VoiceEntry(v + 1, item, i, (item is NoteItem n ? n.ForcedStemUp : ((ChordItem)item).ForcedStemUp)
                                ?? VoiceDefaults.GetDefaultStemUpAt(own, v, m, i))
                            { DirectionNumber = VoiceDefaults.DirectionNumber(own, v, m) });
                        at += item.Duration;
                    }
                }
                foreach (var crossed in crossedHere)
                {
                    var item = crossed.Item;
                    if (item.GraceTime || item.Duration <= Fraction.Zero)
                        continue;
                    // Its staff and voice: the voice whose measures the address holds.
                    (int Staff, int Voice) home = (-1, -1);
                    for (int s = 0; s < staves.Length && home.Staff < 0; s++)
                        for (int v = 0; v < staves[s].Voices.Length; v++)
                            if (staves[s].Voices[v].Measures == crossed.Measures)
                            {
                                home = (s, v);
                                break;
                            }
                    if (home.Staff < 0)
                        continue;
                    int slot = visitors.IndexOf(home);
                    if (slot < 0)
                    {
                        visitors.Add(home);
                        slot = visitors.Count - 1;
                    }
                    // After the staff's own voices, each in a slot of its own: (id - 1) / 2 is the
                    // solver's horizontal shift.
                    int id = 2 * (own.Length + slot) + 1;
                    origin[id] = home;
                    var at = Fraction.Zero;
                    var items = crossed.Measures[m].Items;
                    for (int i = 0; i < crossed.ItemIndex; i++)
                        at += items[i].Duration;
                    var homeVoices = staves[home.Staff].Voices;
                    Add(at, new VoiceEntry(id, item, crossed.ItemIndex, (item is NoteItem n ? n.ForcedStemUp : ((ChordItem)item).ForcedStemUp)
                        ?? VoiceDefaults.GetDefaultStemUpAt(homeVoices, home.Voice, m, crossed.ItemIndex)));
                }
                // The heads' answer, by the voices of the dot solve below: the staff's own, then
                // each moved voice in its slot.
                var solved = new List<Layout.VoiceCollisionEntry>();
                foreach (var entries in columns.Values)
                {
                    if (entries.Count < 2 || !entries.Any(e => origin.ContainsKey(e.VoiceId)))
                        continue;
                    foreach (var (voiceId, itemIndex, x, wiped, dot) in noteCollision.CalculateVoiceOffsets(new VoiceColumn(entries.ToImmutableArray(), m)))
                    {
                        var owner = origin.TryGetValue(voiceId, out var home) ? home : (t, voiceId - 1);
                        if (!marks.TryGetValue(owner, out var list))
                            marks[owner] = list = new List<CrossCollisionMark>();
                        double shift = Math.Abs(x) <= 0.001 ? 0 : x;
                        list.Add(new CrossCollisionMark(m, itemIndex, shift, wiped));
                        solved.Add(new Layout.VoiceCollisionEntry(m, origin.ContainsKey(voiceId) ? (voiceId - 1) / 2 + 1 : voiceId,
                            itemIndex, shift, wiped, dot));
                    }
                }
                SolveCrossDots(staves, t, own, visitors, m, solved, marks);
            }
            // The staff spaces the moved notes at their shift.
            var shifted = staves[t].CrossedIn.ToBuilder();
            for (int c = 0; c < shifted.Count; c++)
            {
                var crossed = shifted[c];
                foreach (var ((s, v), list) in marks)
                    if (staves[s].Voices[v].Measures == crossed.Measures)
                        foreach (var mark in list)
                            if (mark.MeasureIndex == crossed.MeasureIndex && mark.ItemIndex == crossed.ItemIndex && mark.XOffset != 0)
                                shifted[c] = crossed with { CollisionShift = mark.XOffset };
            }
            staves[t] = staves[t] with { CrossedIn = shifted.ToImmutable() };
            foreach (var ((s, v), list) in marks)
            {
                var voices = staves[s].Voices;
                var voice = voices[v];
                staves[s] = staves[s] with
                {
                    Voices = voices.SetItem(v, voice with { CrossCollisions = voice.CrossCollisions.AddRange(list) }),
                };
            }
        }
        StampCrossDotShifts(staves);
    }

    /// <summary>
    /// The dot columns of bar <paramref name="m"/> of staff <paramref name="t"/> that hold a moved
    /// note's dots: solved once with the staff's own voices (<see cref="HeldHere"/>) and each moved
    /// voice holding only the notes it moved here, and filed on every member's voice as its
    /// <see cref="CrossCollisionMark.DotRows"/> and <see cref="CrossCollisionMark.DotShift"/> (a
    /// rest's one row, off its pure position).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/engraver-init.ly Staff — \consists Dot_column_engraver: one DotColumn a
    ///   Staff and moment, whichever Voice the dots come from — a Voice <c>\change Staff</c> moved
    ///   in among them.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1112/d1): `e''4.@stemUp` over `d''4.@cross@stemDown`
    ///   sets the dots on rows 3 and 1, both 3.06 right of the left head; Lily# drew both on row 3,
    ///   1.76 and 3.06.
    /// </remarks>
    private static void SolveCrossDots(Staff[] staves, int t, ImmutableArray<Voice> own,
        List<(int Staff, int Voice)> visitors, int m, List<Layout.VoiceCollisionEntry> solved,
        Dictionary<(int Staff, int Voice), List<CrossCollisionMark>> marks)
    {
        // The moments a moved note stands at: its dots join the column there, and its up stem is
        // a support of the dots of the staff's own up voices (ElementCoordinator.LaterUpStemsReach).
        HashSet<Fraction>? moments = null;
        foreach (var crossed in staves[t].CrossedIn)
            if (crossed.MeasureIndex == m && !crossed.Item.GraceTime && crossed.Item.Duration > Fraction.Zero)
                (moments ??= new()).Add(OnsetOf(crossed.Measures[m], crossed.ItemIndex));
        if (moments is null || visitors.Count == 0)
            return;

        var voices = own.ToBuilder();
        foreach (var (s, v) in visitors)
        {
            var home = staves[s].Voices[v];
            var measures = home.Measures.ToArray();
            if (m < measures.Length)
            {
                var items = measures[m].Items.ToArray();
                for (int i = 0; i < items.Length; i++)
                    if (items[i].CrossStaffIndex != t)
                        items[i] = new RestItem(items[i].Duration, 0, items[i].SourcePosition) { IsSpacer = true };
                measures[m] = measures[m] with { Items = ImmutableArray.Create(items) };
            }
            voices.Add(home with { Measures = ImmutableArray.Create(measures), CrossCollisions = ImmutableArray<CrossCollisionMark>.Empty });
        }
        var all = voices.ToImmutable();
        bool VoiceUpAt(int v, int i)
        {
            if (v < own.Length)
                return VoiceDefaults.GetDefaultStemUpAt(own, v, m, i) ?? (v % 2 == 0);
            var (s, hv) = visitors[v - own.Length];
            return VoiceDefaults.GetDefaultStemUpAt(staves[s].Voices, hv, m, i) ?? (hv % 2 == 0);
        }
        var columns = Layout.ElementCoordinator.SolveDotColumns(all, m, solved, staves[t].Lines,
            movedIn: true, voiceUpAt: VoiceUpAt);
        if (columns is null)
            return;
        foreach (var column in columns)
        {
            // Only the columns at a moved note's moment: the others are the staff's own business.
            var first = column[0];
            if (!moments.Contains(OnsetOf(all[first.Voice].Measures[m], first.ItemIndex)))
                continue;
            double x = Math.Max(column.Max(c => c.OwnX), column[0].StemsReach);
            foreach (var member in column)
            {
                var owner = member.Voice < own.Length ? (t, member.Voice) : visitors[member.Voice - own.Length];
                if (!marks.TryGetValue(owner, out var list))
                    marks[owner] = list = new List<CrossCollisionMark>();
                int[] rows = member.Item is RestItem ? new[] { member.Rows[0] - member.PureRest } : member.Rows;
                double shift = x > member.OwnX + 1e-9 ? x - member.OwnX : 0;
                int at = list.FindIndex(k => k.MeasureIndex == m && k.ItemIndex == member.ItemIndex);
                if (at >= 0)
                    list[at] = list[at] with { DotRows = rows, DotShift = shift };
                else
                    list.Add(new CrossCollisionMark(m, member.ItemIndex, 0, false) { DotRows = rows, DotShift = shift });
            }
        }
    }

    private static Fraction OnsetOf(Measure measure, int itemIndex)
    {
        var at = Fraction.Zero;
        for (int i = 0; i < itemIndex; i++)
            at += measure.Items[i].Duration;
        return at;
    }

    /// <summary>
    /// Stamps on each staff the shift of every rest of its voices <c>@cross</c> moved
    /// (<see cref="Staff.CrossedRestShifts"/>), read on the staff the rest stands on
    /// (<see cref="Layout.ElementCoordinator.CrossedRestShift"/>). The measures are not touched,
    /// so every <see cref="Staff.CrossedIn"/> address stays good.
    /// </summary>
    private static void StampCrossedRestShifts(Staff[] staves)
    {
        if (staves.All(s => s.RestsCrossedIn.IsEmpty))
            return;
        for (int s = 0; s < staves.Length; s++)
        {
            ImmutableDictionary<Layout.RestShiftKey, double>.Builder? shifts = null;
            var voices = staves[s].Voices;
            for (int v = 0; v < voices.Length; v++)
                for (int m = 0; m < voices[v].Measures.Length; m++)
                {
                    var items = voices[v].Measures[m].Items;
                    var at = Fraction.Zero;
                    for (int i = 0; i < items.Length; at += items[i].Duration, i++)
                        if (items[i] is RestItem { CrossStaffIndex: >= 0 } rest && rest.CrossStaffIndex < staves.Length)
                            (shifts ??= ImmutableDictionary.CreateBuilder<Layout.RestShiftKey, double>())
                                [new Layout.RestShiftKey(m, v, i)] =
                                Layout.ElementCoordinator.CrossedRestShift(rest, at, m, staves[rest.CrossStaffIndex]);
                }
            if (shifts != null)
                staves[s] = staves[s] with { CrossedRestShifts = shifts.ToImmutable() };
        }
        // …and each staff a rest moved onto reserves it at that shift (CrossedNote.RestShift).
        for (int t = 0; t < staves.Length; t++)
        {
            if (staves[t].RestsCrossedIn.IsEmpty)
                continue;
            var b = staves[t].RestsCrossedIn.ToBuilder();
            for (int c = 0; c < b.Count; c++)
                foreach (var owner in staves)
                    for (int v = 0; v < owner.Voices.Length; v++)
                        if (owner.Voices[v].Measures == b[c].Measures
                            && owner.CrossedRestShifts.TryGetValue(
                                new Layout.RestShiftKey(b[c].MeasureIndex, v, b[c].ItemIndex), out var shift))
                            b[c] = b[c] with { RestShift = shift };
            staves[t] = staves[t] with { RestsCrossedIn = b.ToImmutable() };
        }
    }

    /// <summary>
    /// Writes each <see cref="CrossCollisionMark.DotShift"/> onto its item's
    /// <see cref="MusicItem.DotColumnShift"/>, by copy (an item here is shared with the collect's
    /// recording), and points every <see cref="Staff.CrossedIn"/> address at the copied measures.
    /// </summary>
    private static void StampCrossDotShifts(Staff[] staves)
    {
        Dictionary<ImmutableArray<Measure>, ImmutableArray<Measure>>? moved = null;
        for (int s = 0; s < staves.Length; s++)
        {
            var voices = staves[s].Voices;
            Voice[]? copy = null;
            for (int v = 0; v < voices.Length; v++)
            {
                Measure[]? measures = null;
                foreach (var mark in voices[v].CrossCollisions)
                {
                    if (mark.DotShift <= 1e-9 || mark.MeasureIndex >= voices[v].Measures.Length)
                        continue;
                    measures ??= voices[v].Measures.ToArray();
                    var measure = measures[mark.MeasureIndex];
                    measures[mark.MeasureIndex] = measure with
                    {
                        Items = measure.Items.SetItem(mark.ItemIndex, measure.Items[mark.ItemIndex] with { DotColumnShift = mark.DotShift }),
                    };
                }
                if (measures is null)
                    continue;
                var now = ImmutableArray.Create(measures);
                (moved ??= new()).Add(voices[v].Measures, now);
                (copy ??= voices.ToArray())[v] = voices[v] with { Measures = now };
            }
            if (copy != null)
                staves[s] = staves[s] with { Voices = ImmutableArray.Create(copy) };
        }
        if (moved is null)
            return;
        for (int s = 0; s < staves.Length; s++)
        {
            if (!staves[s].CrossedIn.IsEmpty)
                staves[s] = staves[s] with { CrossedIn = Repoint(staves[s].CrossedIn) };
            // …and the rests moved onto it (docs/cross-rest-design.md), the same addresses.
            if (!staves[s].RestsCrossedIn.IsEmpty)
                staves[s] = staves[s] with { RestsCrossedIn = Repoint(staves[s].RestsCrossedIn) };
        }

        ImmutableArray<CrossedNote> Repoint(ImmutableArray<CrossedNote> addresses)
        {
            var b = addresses.ToBuilder();
            for (int c = 0; c < b.Count; c++)
                if (moved.TryGetValue(b[c].Measures, out var now))
                    b[c] = b[c] with { Measures = now };
            return b.ToImmutable();
        }
    }

    /// <summary>Marks each bar's last column whose voice has left its staff by the bar line
    /// (<see cref="MusicItem.ClosesWithoutWish"/>). By copy, not in place: an unmoved item here
    /// is shared with the collect's recording, and the mark must not outlive the <c>@cross</c>.</summary>
    private static void MarkBarsClosedWithoutWish(Measure[] measures)
    {
        static bool Sounds(MusicItem item) => !item.GraceTime && item is NoteItem or ChordItem or RestItem { IsSpacer: false };
        for (int m = 0; m < measures.Length; m++)
        {
            var items = measures[m].Items;
            int last = items.Length - 1;
            while (last >= 0 && !Sounds(items[last]))
                last--;
            if (last < 0)
                continue;
            // A voice with nothing after it is back on its own staff: `lysc ly`'s \change returns.
            int next = -1;
            if (m + 1 < measures.Length)
                foreach (var item in measures[m + 1].Items)
                    if (Sounds(item))
                    {
                        next = item.CrossStaffIndex;
                        break;
                    }
            if (items[last].CrossStaffIndex != next)
                measures[m] = measures[m] with { Items = items.SetItem(last, items[last] with { ClosesWithoutWish = true }) };
        }
    }

    /// <summary>A moved note's <see cref="MusicItem.CrossPureShift"/>.</summary>
    private static double PureShift(Staff[] staves, int source, int target) => target > source
        ? -CrossStaffPure.Distance(staves[source], staves[target]) * 2.0
        : CrossStaffPure.Distance(staves[target], staves[source]) * 2.0;

    /// <summary>The pure tip one stem direction's members of a beam share, read off their
    /// unbeamed bands (the tips were just cleared), or null with no member going that way.</summary>
    /// <remarks>LILYPOND-REF: lily/stem.cc:432-439 Stem::internal_pure_height — up:
    /// <c>coords[i] − min_pos</c>, down: <c>coords[i] − max_pos</c>. Every stem takes the same
    /// number in its own frame, a stem on the far staff included, as LilyPond's does.</remarks>
    private static double? UnitedTip(List<MusicItem> members, double[] offsets, bool up)
    {
        double? tip = null;
        double near = double.PositiveInfinity, far = double.NegativeInfinity;
        for (int i = 0; i < members.Count; i++)
            if (members[i] is NoteItem { StemUp: var a } && a == up || members[i] is ChordItem { StemUp: var b } && b == up)
            {
                near = Math.Min(near, offsets[i]);
                far = Math.Max(far, offsets[i]);
            }
        for (int i = 0; i < members.Count; i++)
        {
            bool stemUp = members[i] is NoteItem n ? n.StemUp : ((ChordItem)members[i]).StemUp;
            if (stemUp != up || Layout.SpacingRules.StemSpacingInfo(members[i], up) is not { } band)
                continue;
            double reach = up ? band.StemMax + offsets[i] - near : band.StemMin + offsets[i] - far;
            tip = tip is { } seen ? (up ? Math.Max(seen, reach) : Math.Min(seen, reach)) : reach;
        }
        return tip;
    }

    /// <summary>The row skeleton of a melody-bound lyrics row: the melody's
    /// measures with every item replaced by an invisible spacer of the same
    /// length, 1:1 by item index so the syllable alignment's (measure, item)
    /// coordinates and timings stay real columns. The row occupies the melody's
    /// time without drawing its notes.</summary>
    private static ImmutableArray<Measure> SpacerSkeleton(ImmutableArray<Measure> melody, bool keepSignatures = false)
    {
        var result = ImmutableArray.CreateBuilder<Measure>(melody.Length);
        foreach (var m in melody)
        {
            var items = ImmutableArray.CreateBuilder<MusicItem>(m.Items.Length);
            foreach (var item in m.Items)
                // Duration folds dots and the tuplet TimeScale, so a plain
                // spacer of it occupies exactly the item's sounding time.
                items.Add(keepSignatures && item is TimeSignatureChangeItem or KeySignatureChangeItem
                    ? item
                    : new RestItem(item.Duration, 0, item.SourcePosition) { IsSpacer = true });
            result.Add(m with { Items = items.MoveToImmutable() });
        }
        return result.MoveToImmutable();
    }

    /// <summary>An empty placeholder measure (no items) that mirrors the
    /// barline/source span of the primary voice's measure at the same index,
    /// so an absent voice draws nothing while staying barline-aligned.</summary>
    private static Measure EmptyMeasure(Measure reference) =>
        new Measure(
            ImmutableArray<MusicItem>.Empty,
            BarlineType.None,
            reference.EndBarline,
            null,
            reference.SourceStart,
            reference.SourceEnd,
            isPickup: reference.IsPickup,
            unmetered: reference.Unmetered,
            breaksMidBar: reference.BreaksMidBar,
            continuesBar: reference.ContinuesBar,
            unmeteredPosition: reference.UnmeteredPosition)
        {
            // The mirror of a split head forces the same line break the head does.
            LineBreakPermission = reference.BreaksMidBar ? Layout.BreakPermission.Force : Layout.BreakPermission.Allow,
        };

    /// <summary>
    /// Gathers a voice block's music nodes (variable refs expanded), used to
    /// flow a parallel span's first voice into the primary builder.
    /// </summary>
    private List<GreenSite> GatherVoiceMusicNodes(SyntaxNode voiceNode)
    {
        var musicNodes = new List<GreenSite>();
        foreach (var site in MusicSitesLazy(voiceNode, includeParallel: false))
            GatherMusicSite(site, musicNodes);
        return musicNodes;
    }

    // ⚠️ The `autoFinalBarline: false` parameter this used to carry is GONE with the rule
    // it suppressed (see FinalizeMeasures). Do not reintroduce either.
    /// <param name="emit">Fills the builder in place of the walk of <paramref name="voiceNode"/>'s
    /// music — a drum chart's merged feet voice (Drums.cs), which has no block of its own.</param>
    /// <param name="measureIndexBase">The staff bar the first measure stands in (a span's opening
    /// bar), so the builder counts its bars as the primary stream does and every side table the
    /// walk keys by bar lands at the staff's bar (<see cref="MeasureBuilder.MeasureIndexBase"/>).</param>
    private async ValueTask<List<Measure>> CollectMeasuresFromNode(SyntaxNode voiceNode,
        bool applyFilePartial = true, Fraction? leadingOffset = null, int logicalIndexBase = 0,
        int measureIndexBase = 0, Func<MeasureBuilder, ValueTask>? emit = null)
    {
        var builder = new MeasureBuilder(ScoreMeter, voiceNode.SourceStart, _v.Meta.TimeSenzaMisura)
        {
            CallSite = OutermostPhraseCallSite,
            MeterInForce = MeterOfMeta(),
            MidBarBreaks = MidBarBreaks,
            MidBarBreakRequests = _midBarBreakRequests,
            MidBarBreakRefusals = _midBarBreakRefusals,
            // The BAR this sub-voice's first measure stands in (a span's opening bar), so
            // its builder reads the split table at the same keys the primary stream does.
            LogicalIndexBase = logicalIndexBase,
            MeasureIndexBase = measureIndexBase,
        };
        builder.SetHomeMeter(HomeMeterOfScore, _scoreTime.SenzaMisura);
        // The file-level pickup arms a sub-collection only when it really sits
        // at the piece's start (a mid-piece voice{} span must not shorten its
        // own first bar).
        if (applyFilePartial && _filePartial is { } subPickup)
            builder.SetPartial(subPickup);
        // A mid-measure << \\ >> span: pad the sub-voice up to the span's beat
        // with an invisible spacer, so its first sounding item lands where voice 0
        // (walked inline in the primary stream) already elapsed to. Same device
        // PartCombiner uses to pad a part up to an onset.
        if (leadingOffset is { } offset && offset != Fraction.Zero)
            await AddItemAsync(builder, new RestItem(offset, 0, voiceNode.SourceStart) { IsSpacer = true, IsSpanLead = true });
        ResetAccidentalMemory();
        builder.MeasureCompleted = _advanceAccidentalBar ??= AdvanceAccidentalBar;

        _v.PendingInlineVoltas.Clear();

        // Collect all music nodes, expanding variable references. Container
        // expressions travel as one wrapper — EXCEPT parallel: the per-voice
        // path flattens << \\ >> (see GatherMusicSite), so its descendants
        // must reach the walk (includeParallel: false).
        if (emit != null)
            await emit(builder);
        else
        {
            var musicNodes = new List<GreenSite>();

            foreach (var site in MusicSitesLazy(voiceNode, includeParallel: false))
                GatherMusicSite(site, musicNodes);

            await ProcessMusicNodeSequence(musicNodes, builder);
        }

        FinalizeInlineVoltas();

        var finalized = builder.FinalizeMeasures();
        _v.LastEndsOffTheBar = builder.EndsOffTheBar;
        return finalized;
    }

    // ===== expansion budget (the liveness guard on phrase/repeat expansion) =====

    /// <summary>
    /// Total expansion budget for ONE collect: the number of sites the score's
    /// phrase-reference DAG, repeat passes (<c>:|*N</c>, <c>| % |</c>) and <c>R1*N</c>
    /// interiors may emit before expansion is cut off. Without it this walk held
    /// the repository's only unbounded blowup: <c>ExpandVariable</c> re-expands
    /// sibling references, so <c>phrase p2 { p1 p1 } … p30 { p29 p29 }</c> is
    /// 2^29 sites from 30 written lines — and collect runs per keystroke, so the
    /// preview hung. Cutting off is a TRUNCATION, reported once per collect via
    /// <see cref="ExpansionBudgetExceededAt"/> (LYS1033).
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: no LilyPond counterpart — LilyPond itself hangs on the
    /// equivalent book (unbounded \repeat unfold / variable nesting). This is a
    /// liveness guard, not a semantic limit; it never goes away. Its value is
    /// bracketed from both sides, measured 2026-08-26: ABOVE every real book —
    /// the corpus's largest page-side book is 8,000 written positions (24,000
    /// only as MIDI replays, which no page site pays; audit/LilySharp.Probe
    /// pitches over all 567) — and at the size past which the line-break DP's
    /// dense (n+1)² arrays die TODAY regardless of any budget (a 10^5-site
    /// survivor = ~25k measures took 81 s and then failed allocation when this
    /// cap was tried at 10^5), so nothing the cap truncates could have rendered
    /// without it. The truncation is still reported (LYS1033) even when the
    /// survivor's layout fails: the diagnostic pass collects without layout.
    /// Observed by ExpansionBudgetTests (small-cap truncation + default-cap
    /// pass-through) and ExpansionBudgetValidator (the diagnostic).
    /// The const is THE number's one home — <see cref="Semantics.MeasureModel"/>'s
    /// flattening walk (the diagnostics-path second expander of the same DAG)
    /// caps at the same value.
    /// </remarks>
    internal const int DefaultExpansionBudgetCap = 50_000;

    /// <inheritdoc cref="DefaultExpansionBudgetCap"/>
    internal int ExpansionBudgetCap { get; init; } = DefaultExpansionBudgetCap;

    /// <summary>Remaining budget; replenished by <see cref="Reset"/>.</summary>
    private int _expansionBudget;

    /// <summary>Source position of the first construct that ran out of budget,
    /// or −1. At most one report per collect — every later charge fails silently
    /// (the score is already truncated; more arrows at it help nobody).</summary>
    private int _expansionBudgetExceededAtField = -1;

    /// <summary>Where expansion was cut off, or null when the whole score fit
    /// (the overwhelmingly normal case). Read by ExpansionBudgetValidator.</summary>
    public int? ExpansionBudgetExceededAt
        => _expansionBudgetExceededAtField >= 0 ? _expansionBudgetExceededAtField : null;

    /// <summary>
    /// Takes <paramref name="sites"/> out of the budget; false = the budget is
    /// spent and the caller must stop expanding (emit nothing more, break its
    /// loop). Truncation must be DETERMINISTIC per source, which a resumed
    /// collect cannot guarantee (its adopted prefix charged nothing), so a trip
    /// in resume mode aborts to the full collect instead, and a trip while
    /// recording marks the walk ineligible so no later edit resumes from a
    /// truncated recording. Residual window, named on purpose: an edit that
    /// pushes a book ACROSS the cap can complete via a resume planned from a
    /// pre-trip recording where a from-scratch collect would truncate — it
    /// self-heals at the next full collect, and only books within one edit of
    /// 10^6 sites can see it.
    /// </summary>
    private bool ChargeExpansion(int sites, int sourcePosition)
    {
        if (_expansionBudget >= sites)
        {
            _expansionBudget -= sites;
            return true;
        }
        _expansionBudget = 0;
        if (WalkProbe is { IsRecording: false })
            throw new CollectResumeAbortException(
                "expansion budget exceeded mid-resume; replaying the collect in full");
        _probeRecording?.MarkIneligible("expansion-budget");
        if (_expansionBudgetExceededAtField < 0)
            _expansionBudgetExceededAtField = sourcePosition;
        return false;
    }

    private void Reset()
    {
        _expansionBudget = ExpansionBudgetCap;
        _expansionBudgetExceededAtField = -1;
        // Balanced by the marker pairs within a walk; cleared per pass so a walk cut short
        // cannot leave a name that would stop a later cue from expanding it.
        _v.OpenPhrases.Clear();
        _v.PhraseCallSites.Clear();
        _offBarVoices.Clear();

        // The cumulative output tables clear FROM THE REGISTRY that names them
        // (CumulativeSideTables) — a table added there is reset here by construction,
        // instead of joining a second hand-written enumeration that historically
        // drifted (before this fold, _musicMarks/_customTexts/_voltaBrackets/
        // _tupletBrackets and the since-retired _navPlacementWarnings were absent from Reset).
        // MeasureCollectorResetTests holds the reverse direction: no collection
        // field of this class escapes Reset entirely.
        foreach (var table in CumulativeSideTables())
            table.Clear();

        _sectionState.Reset();
        _variables.Clear();
        _rowsOnlyFormBars.Clear();
        _rowsOnlyFormBreaks.Clear();
        _rowsOnlyFormGridBars = 0;
        _v.Cursor.StaffIndex = 0;
        _v.Cursor.VoiceIndex = 0;
        _v.Cursor.VoiceScope = null;
        _sharedPartNumber = 0;
        _sharedPartFirstVoice = 0;
        _staffDynamicsUp = false;
        _chordNameCollector.Clear(); // grid warnings; its item list is registry-cleared
        _lyricsCollector.Clear();
        // The rows cut their bars by the same table the builders do (set for THIS pass by
        // the driver before Reset runs); the requests are this pass's own.
        _chordNameCollector.MidBarBreaks = MidBarBreaks;
        _lyricsCollector.MidBarBreaks = MidBarBreaks;
        _midBarBreakRequests.Clear();
        _midBarBreakRefusals.Clear();
        _midBarBreakConflicts.Clear();
        _breakConflicts.Clear();
        _breaksOffTheStaves.Clear();
        _condensedChangeShifts.Clear();
        _harvestedVoices.Clear();
        _sectionResetOverrides.Clear();
        _sectionActiveGrobProps.Clear();
        _keyByMeasure.Clear();
        _keyByMeasureLog.Clear();
        _sectionStartLog.Clear();
        _voiceMeasuresByName.Clear();
        _shadowedRehearsalMarks.Clear(); // refilled from the finished score (RecordShadowedRehearsalMarks)
        _condensedStaffChangeWarnings.Clear();
        _condensedStaffDuplicateDynamics.Clear();
        _combinedStaffUnengravedHairpinMarks.Clear();
        _condensedStaffDynamicSides.Clear();
        _tempoStanding = _fileTempo = null;
        _writtenOutPercents = null;
        _writtenOutPhrasePercents = null;
        _canonicalSectionBars.Clear();
        _canonicalByName = null;
        _writtenBars.Clear();
        _writtenBarPhrases = null;
        _meterPlan = null;
        _rowKeys.Clear();
        _shortEnds = null;
        _shortEndVoices = null;
        // The definitions walk's own gatherings (its fields say what for): cleared here as
        // every collection field is, and refilled by CollectDefinitions right after.
        _sectionDeclarationsInOrder.Clear();
        _phraseDeclarationsInOrder.Clear();
        _variableDeclarationsInOrder.Clear();
        _phraseGreens = null;
        _courtesySourcePositions.Clear();
        _memberEditorialBySource.Clear();
        _v.MeasureAccidentals.Clear();
        _fingeringByPosition.Clear();
        _markHostMeasure.Clear();
        // Deliberately OUTSIDE CumulativeSideTables (its remark says why): still an
        // output list, so it still resets.
        _unpairedRepeatWarnings.Clear();
        // Also outside the registry, for the opposite reason: this one is not an output
        // at all but the guard that keeps ScanVoiceSanity to one pass per voice, so it
        // is neither adopted nor shifted on resume. It MUST clear here all the same —
        // a reused collector meeting a new tree has to scan that tree's voices, and a
        // stale name would silence every such complaint in the part sharing that name.
        _sanityScannedVoices.Clear();
        _sanityScannedVoiceList.Clear();
        // The mark-position probe cache mirrors _musicMarks (registry-cleared above),
        // so it resets with it or IsCollectedMusicMark would answer from a stale set.
        _musicMarkPositions.Clear();
        _musicMarkPositionsSynced = 0;
        // The section-header registry: a stale one would answer for the new tree's headers
        // on reuse, so it clears even though every collect reads it again.
        _sectionHeaders = Semantics.SectionHeaders.Empty;
        // Per-node resolution memos keyed by syntax node identity — a reused
        // collector on a NEW tree would never hit them, but a re-collect of the
        // SAME tree would replay stale octave context. Clear both.
        _resolvedNotes.Clear();
        _resolvedChordMembers.Clear();
        _drumOverrides = null;
        _openingKeyOverride = null;
        // Reused-instance hygiene: without these, a second Collect/CollectMultiStaff
        // on the same collector would carry a stale by-part cell map and lyric-row
        // names, and PitchTrace would grow without bound. (All current callers use a
        // fresh instance, so this only matters for reuse via the public API.)
        _lyricsRowNames = new();
        _form = null;
        _pendingMarks.Clear();
        _formTrailingMarks = null;
        _filePartial = null;
        _root = null;
        _v.Octave.ResetAll();
        _v.DefaultDuration = Fraction.Quarter;
        _v.DefaultDots = 0;
        _v.Meta.Reset();
        // Per-walk state that every walk clears/balances on its own; cleared here
        // too so an aborted collect (exception mid-walk) cannot leak into a reuse.
        _v.PendingInlineVoltas.Clear();
        _spanTracks.Clear();
        _walkHeaderReads.Clear();
        _walkCanonicalReads.Clear();
        _meterCursor = null;
        _resolvedSpellingLog.Clear();
        _repetitionOriginalReads.Clear();
        _formRepeatDepth = 0;
        _v.PhraseTransposeSaves.Clear();
        _v.PhraseAnchorSaves.Clear();
        _v.PhraseAbsoluteBaseSaves.Clear();
        // Probe bookkeeping restarts per collect; WalkProbe itself is the caller's
        // (set before Collect, read after).
        _walkOrdinal = 0;
        _probeRecording = null;
        _resumePending = null;
        _resumeRestoredSectionStart = null;
        _walkMaxSourceRead = 0;
        GiveSuffixTargets();
    }

    /// <summary>
    /// Arms (or clears) the part-option transpose from the parsed target.
    /// </summary>
    private void ApplyTranspose((int step, int alt, int oct)? transpose)
    {
        // A per-score transpose composes on top of the part's own transpose, so a
        // Bb-part-score of an already-transposed part is shifted exactly once more.
        // OctaveContext owns the transpose state + application; we only compose the
        // effective target here (ScoreTranspose is a collector-level concern).
        _v.Octave.SetTranspose(ComposeTranspose(transpose, ScoreTranspose));
    }

    /// <summary>
    /// Composes two transpose targets: apply <paramref name="outer"/> after
    /// <paramref name="inner"/>. Each target is the c-&gt;target interval; applying the
    /// outer interval to the inner target pitch yields the combined target.
    /// </summary>
    private static (int step, int alt, int oct)? ComposeTranspose(
        (int step, int alt, int oct)? inner, (int step, int alt, int oct)? outer)
        => PitchTransposer.Compose(inner, outer);

    // ===== Phrase auto-transpose (movable motif) =====

    /// <summary>Arms the running ambient tonic at the score's home key.</summary>
    private void ResetAmbientTonicToHome()
    {
        _v.AmbientTonicStep = _v.Meta.KeyTonicStep;
        _v.AmbientTonicAlter = _v.Meta.KeyTonicAlter;
        // A custom/atonal home key has no tonic to transpose from.
        _v.AmbientTonicValid = _v.Meta.InitialKeyCustom == null;
    }

    /// <summary>
    /// The c-relative transpose target that moves a phrase from the score's home
    /// key to the current ambient key, by the nearest octave (up if the shift is a
    /// tritone or less, otherwise down). Null when there is nothing to do — the
    /// ambient key equals home, or either key is custom/atonal — so the common
    /// no-modulation case is an exact no-op.
    /// </summary>
    private (int step, int alt, int oct)? PhraseTransposeTarget()
    {
        if (!_v.AmbientTonicValid || _v.Meta.InitialKeyCustom != null)
            return null;
        return PitchTransposer.MovableInterval(
            _v.Meta.KeyTonicStep, _v.Meta.KeyTonicAlter, _v.AmbientTonicStep, _v.AmbientTonicAlter);
    }

    /// <summary>
    /// Arms the phrase transpose at a phrase-reference boundary and saves the
    /// prior target so the paired <see cref="ExitPhraseTranspose"/> can restore
    /// it. The phrase shift composes UNDER any part/score transpose (the written
    /// pitch moves home→ambient first, then the instrument transpose applies).
    /// </summary>
    private void EnterPhraseTranspose(int? anchorStep = null, int octaveOffset = 0, ChordSyntax? anchorShape = null)
    {
        var saved = _v.Octave.GetTranspose();
        _v.PhraseTransposeSaves.Push(saved);
        if (PhraseTransposeTarget() is { } phrase)
            _v.Octave.SetTranspose(ComposeTranspose(phrase, saved));
        // The reference's trailing marks (Chorus' / Chorus,) move the frame the body
        // resolves in. EnterDefaultFrame has already moved the RELATIVE frame; in
        // absolute mode there is no running frame, and the thing that plays its part —
        // the anchor bare c resolves against — is OctaveBase. Moving it here is what
        // makes `octave absolute` honour the marks, and nested references compose
        // additively because each pushes the base it found.
        _v.PhraseAbsoluteBaseSaves.Push(_v.Octave.OctaveBase);
        _v.Octave.OctaveBase += octaveOffset;
        // Resolve the phrase's outgoing ANCHOR now, in the just-reset frame
        // (EnterDefaultFrame ran first at every call site): the bare-letter
        // resolution of the body's first pitched element — or the AMBIENT tonic
        // for a degree-opened body — exactly what a chord root would propagate.
        (char Name, int Octave)? anchor = null;
        if (anchorStep == Music.PhraseAnchor.Shape)
        {
            // A body opening with a chord from a shape: its lowest sounding note as written,
            // the note the item itself hands on — absolute, so the marks do not move it
            // (owner's decision 2026-09-30). No shape on this part's tuning: nothing.
            if (anchorShape != null && Music.ShapeChords.Lowest(ShapeNotesOf(anchorShape)) is { } low)
                anchor = ("cdefgab"[low.Step], low.Octave);
        }
        else if (anchorStep is { } astep)
        {
            int step = astep == Music.PhraseAnchor.Tonic
                ? (_v.AmbientTonicValid ? _v.AmbientTonicStep : 0)
                : astep;
            // Passing the frame's own letter back keeps Resolve's LastPitchName
            // write a no-op — the body's first note must still resolve against
            // the untouched reset frame.
            anchor = ("cdefgab"[step], _v.Octave.Resolve(step, 0, _v.Octave.LastPitchName));
        }
        _v.PhraseAnchorSaves.Push(anchor);
    }

    /// <summary>
    /// Restores the transpose saved by <see cref="EnterPhraseTranspose"/> and
    /// hands the relative frame off at the phrase's ANCHOR — the chord rule: a
    /// reference is ONE item whose interior never leaks, so the note after
    /// <c>Melody'</c> is relative to the phrase's shifted anchor and editing the
    /// tail of a phrase body never moves the music that follows a reference. A
    /// pitchless body (rests only) hands nothing off. Only the anchoring moves;
    /// following notes still sound as written.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE ANCHOR HAND-OFF USED TO BE NESTED INSIDE THE DIATONIC GUARD, because the
    /// removed interval argument (<c>Melody'(3)</c>) had to shift the anchor by the same
    /// scale steps before handing it back. It is unconditional now — the guard went with
    /// the spelling (2026-08-28), and leaving the hand-off inside it would have silently
    /// stopped <c>Chorus'</c> / <c>Chorus,</c> from moving the frame at all.
    /// </remarks>
    private void ExitPhraseTranspose()
    {
        if (_v.PhraseTransposeSaves.Count > 0)
            _v.Octave.SetTranspose(_v.PhraseTransposeSaves.Pop());
        if (_v.PhraseAbsoluteBaseSaves.Count > 0)
            _v.Octave.OctaveBase = _v.PhraseAbsoluteBaseSaves.Pop();
        if (_v.PhraseAnchorSaves.Count > 0 && _v.PhraseAnchorSaves.Pop() is { } anchor)
        {
            _v.Octave.LastPitchName = anchor.Name;
            _v.Octave.CurrentOctave = anchor.Octave;
        }
    }

    private async ValueTask<List<Measure>> CollectMeasures()
    {
        // Snapshot this voice's score-level key (already transposed for the part)
        // so each section boundary can revert the running key to it.
        _sectionResetKeySharps = _v.Meta.KeySharps;
        _sectionResetKeyRespell = _v.Octave.KeyRespell;
        _sectionResetKeyCustom = _v.Meta.KeyCustom;
        // Same for the clef: the part default a section without its own clef reverts to.
        _sectionResetClef = _v.Meta.Clef;
        // The score-level meter a section without its own time reverts to is the file-level
        // one, which _v.Meta no longer holds once an earlier voice's opening `time` rewrote it
        // (see _scoreTime) — the builder below is armed with it as its home (SetHomeMeter).
        // …and this voice STARTS in it too: the builder below is armed from _v.Meta, and an
        // earlier voice's opening `time` left its own meter there — the second staff then
        // began in 3/4, its section reset drew a 4/4 "change", and its own opening `time
        // 3/4` stood beside it ("3/4 C"). Each voice's opening `time` sets _v.Meta again.
        (_v.Meta.TimeBeats, _v.Meta.TimeBeatType, _v.Meta.TimeBeatsText, _v.Meta.TimeSenzaMisura, _v.Meta.TimeGrouping) = _scoreTime;
        // And the grob-override part default (global + this voice's part-body overrides,
        // already collected at (0,0)) — the state each section boundary reverts to.
        _sectionResetOverrides.Clear();
        foreach (var ov in _grobOverrides)
            if (ov.StaffIndex is null || ov.StaffIndex == _v.Cursor.StaffIndex)
                _sectionResetOverrides[(ov.GrobType, ov.PropertyName)] = ov.Value;
        _sectionActiveGrobProps.Clear();

        // Arm the ambient tonic at the score's home key for this voice's walk
        // (phrase auto-transpose baseline).
        ResetAmbientTonicToHome();
        _v.PhraseTransposeSaves.Clear();
        _v.PhraseAnchorSaves.Clear();
        _v.PhraseAbsoluteBaseSaves.Clear();

        var builder = new MeasureBuilder(ScoreMeter, senzaMisura: _v.Meta.TimeSenzaMisura)
        {
            CallSite = OutermostPhraseCallSite,
            MeterInForce = MeterOfMeta(),
            MidBarBreaks = MidBarBreaks,
            MidBarBreakRequests = _midBarBreakRequests,
            MidBarBreakRefusals = _midBarBreakRefusals,
            WrittenBarAt = _writtenBarAt ??= WrittenBarAt,
        };
        builder.SetHomeMeter(HomeMeterOfScore, _scoreTime.SenzaMisura);
        if (_filePartial is { } filePickup)
            builder.SetPartial(filePickup); // top-level partial N arms every voice
        ResetAccidentalMemory();
        builder.MeasureCompleted = _advanceAccidentalBar ??= AdvanceAccidentalBar;

        _v.PendingInlineVoltas.Clear();

        // Checkpoint/resume probe (CollectWalkProbe). Walks are addressed by their
        // ordinal — the Nth CollectMeasures call of the collect — which is
        // deterministic for a given document, so a recording and a later resume of
        // the same document meet on the same walk.
        int walkOrdinal = _walkOrdinal++;
        _invocationInSection = 0;
        _sectionVisit = 0;
        _sectionStartMeasureForResume = 0;
        _resumeRestoredSectionStart = null;
        _probeRecording = null;
        _resumePending = null;
        _suffixPlan = null;
        GiveSuffixTargets();
        _suffixSpliced = false;
        _walkTableDrift = null;
        _walkMaxSourceRead = 0;
        _walkHeaderReads.Clear();
        _walkCanonicalReads.Clear();
        _meterCursor = null;
        _resolvedSpellingLog.Clear();
        _repetitionOriginalReads.Clear();
        _formRepeatDepth = 0;
        if (WalkProbe is { } probe)
        {
            if (probe.IsRecording)
            {
                var tables = CumulativeSideTables();
                var startCounts = new int[tables.Length];
                for (int t = 0; t < tables.Length; t++)
                    startCounts[t] = tables[t].Count;
                _probeRecording = new VoiceWalkRecording
                {
                    VoiceName = _voiceName,
                    StartTableCounts = startCounts,
                    StartKeyLogCount = _keyByMeasureLog.Count,
                    StartSectionStartLogCount = _sectionStartLog.Count,
                    HadMeterPlan = _voiceName != null && !MeterPlan().IsEmpty,
                };
                probe.Recordings[walkOrdinal] = _probeRecording;
                // The part-level config reads that seeded this walk's entry state —
                // GetPartDefaults (clef/instrument/octave/transpose/header key) and
                // CollectPartBodyOverrides both consume direct children of the
                // part's declaration(s); by-part section cells are walked as
                // music and fold themselves into MaxSourceRead instead.
                if (_voiceName != null && _root != null)
                {
                    foreach (var partDecl in _root.ChildNodes().OfType<PartDeclarationSyntax>())
                    {
                        if (partDecl.Name.Text != _voiceName)
                            continue;
                        _walkHeaderReads.Add(new HeaderRead(partDecl.Name.Span, ValueOnly: false));
                        // Config children only — not the part's tokens. ⚠️ The closing `}`
                        // is a child too, and it stands AFTER every section of a by-part
                        // part: read as a position-sensitive header read, a length-changing
                        // edit anywhere in the part moved it and made the walk's FIRST
                        // checkpoint unstable — MEASURED (session 594, the owner's corpus,
                        // 228 books × 8 length-changing keystrokes): 0.07 bars a keystroke
                        // adopted, 219 books never resumed. GetPartDefaults and
                        // CollectPartBodyOverrides read property / key / override /
                        // transpose nodes, never a token; the name is read just above.
                        foreach (var child in partDecl.ChildNodes())
                            if (child is not (SectionDeclarationSyntax or SyntaxTokenNode))
                                _walkHeaderReads.Add(new HeaderRead(child.FullSpan, ValueOnly: false));
                    }
                }
            }
            else if (probe.ResumePlans.TryGetValue(walkOrdinal, out var resume))
            {
                // Cross-edit validity at walk entry: the plan must target the SAME
                // walk (ordinal drift after a part add/remove would pair it with
                // another voice). What every earlier walk of THIS collect contributed
                // to the side tables may differ from what the recording's watermarks
                // bake in (VoiceWalkRecording.StartTableCounts): the walk reads them
                // that far along (_walkTableDrift).
                if (!string.Equals(resume.Recording.VoiceName, _voiceName, StringComparison.Ordinal))
                    throw new CollectResumeAbortException(
                        $"collect resume walk #{walkOrdinal} is now voice '{_voiceName}', recorded '{resume.Recording.VoiceName}'");
                // The score's meter (SectionMeterPlan) reaches this walk from every part's
                // music: no checkpoint carries it, so a book with one walks live.
                if (resume.Recording.HadMeterPlan || (_voiceName != null && !MeterPlan().IsEmpty))
                    throw new CollectResumeAbortException("collect resume: the book has a section meter plan");
                var tables = CumulativeSideTables();
                var startCounts = resume.Recording.StartTableCounts;
                if (startCounts == null || startCounts.Length != tables.Length)
                    throw new CollectResumeAbortException("collect resume recording has no start-table counts");
                for (int t = 0; t < tables.Length; t++)
                    if (tables[t].Count != startCounts[t])
                        (_walkTableDrift ??= new int[tables.Length])[t] = tables[t].Count - startCounts[t];
                // The journals the same way: their prefixes are the earlier walks'
                // (kept live — see VoiceWalkRecording.StartKeyLogCount), so the
                // watermarks only line up when those walks journaled as many events.
                if (_keyByMeasureLog.Count != resume.Recording.StartKeyLogCount
                    || _sectionStartLog.Count != resume.Recording.StartSectionStartLogCount)
                    throw new CollectResumeAbortException(
                        $"collect resume: journals at walk entry ({_keyByMeasureLog.Count} keys, {_sectionStartLog.Count} section starts) differ from the recording's ({resume.Recording.StartKeyLogCount}, {resume.Recording.StartSectionStartLogCount})");
                if (resume.Checkpoint != null)
                {
                    // The canonical bar counts the prefix's padding read are VALUE reads
                    // (VoiceWalkRecording.CanonicalReads): verified here, where this
                    // collect's section table exists, and a target whose counts moved
                    // steps back to the last checkpoint taken before the first one that did.
                    resume.Checkpoint = PrefixTargetWithStableCanonicalBars(resume, probe);
                    if (resume.Checkpoint != null)
                        _resumePending = resume;
                }
                if (resume.SuffixCandidates is { } candidates)
                {
                    _suffixPlan = resume;
                    _suffixWindow = new CollectTailShifter.Window(
                        probe.WindowPrefix, probe.WindowSuffixStart, probe.WindowDelta);
                    // Keyed by shifted address; the planner already filtered out
                    // candidates whose node stands in the window. Indexer, not
                    // Add: two markers can share a start, and a lost pairing
                    // only costs reuse (the state comparison owns correctness).
                    _suffixTargets = RentSuffixTargets(candidates.Count);
                    foreach (var ck in candidates)
                        if (_suffixWindow.TryShift(ck.NodeStart, out int shifted))
                            _suffixTargets[(ck.SectionVisit, ck.Invocation, shifted)] = ck;
                }
            }
        }

        async ValueTask ProcessNodes(MusicSiteList nodeList)
        {
            // A spliced walk is done: everything after the adopted tail is state
            // the splice already restored (the end-of-walk checkpoint).
            if (_suffixSpliced)
                return;
            int invocation = _invocationInSection++;
            int startIndex = 0;
            if (_resumePending is { } plan)
            {
                var target = plan.Checkpoint!; // _resumePending is only armed with a prefix target
                // A checkpoint's address is the TRIPLE (section visit, invocation,
                // node) — what TryCaptureWalkCheckpoint stamps and what the suffix
                // side looks up. The prefix gate compares it in the same order.
                // ⚠️ The visit half is not redundant with ProcessSection's entry
                // gate. That gate only guards the walks that come THROUGH a
                // section; ProcessForm and ProcessRepeatBlock hand their own bars
                // (a `||` written in the form outside any repeat block, `|:`/`:|`
                // of a form-level repeat) straight to this walk, with no section
                // around them. Such a bar arrives holding the invocation counter
                // the LAST section reset to 0 on its way out of the prefix gate —
                // so it read as invocation 0 of the target section, and its single
                // node was compared against the target's address, which names an
                // unrelated node in an unrelated section: a deterministic
                // `address drifted` abort on `form { A B || C }`.
                // ⚠️ MEASURED SCOPE (2026-08-22): the abort is reachable from the
                // Δ=0 substrate net only. Sweeping every pitch keystroke of both
                // books through CollectResumePlanner, the cross-edit planner never
                // picked a target past a form bar — deepest was visit 1 of `A B ||
                // C` — so the restore had already cleared _resumePending by the
                // time the bar arrived, and poisoned/fixed runs were identical
                // (0 bails either way). This closes the addressing hole; it is NOT
                // a measured latency win, and nothing here should be cited as one.
                int visit = _sectionVisit - 1;
                if (visit < target.SectionVisit)
                    return;
                if (visit > target.SectionVisit)
                    throw new CollectResumeAbortException(
                        $"collect resume overshot its target section visit ({visit} > {target.SectionVisit})");
                if (invocation < target.Invocation)
                    return;
                if (invocation > target.Invocation)
                    throw new CollectResumeAbortException(
                        $"collect resume overshot its target invocation ({invocation} > {target.Invocation})");
                // Cross-edit address revalidation: the prefix text is unchanged, so
                // an unchanged walk-order address holds a node with an unchanged
                // start — or, for a node standing at/after the suffix (a phrase
                // reference's marker whose body lies above the edit), the start
                // shifted by the window's delta. Anything else is structural drift —
                // bail to a full collect. (Site.SourceStart == Node.FullSpan.Start, no
                // red materialized.)
                var addressProbe = WalkProbe!;
                var addressWindow = new CollectTailShifter.Window(
                    addressProbe.WindowPrefix, addressProbe.WindowSuffixStart, addressProbe.WindowDelta);
                // The gather seek (MusicSiteList.TrySeek): a lazy list enters the
                // container's walk AT the target by its recorded slot path, so the
                // sites before it are never gathered. A declined seek (no path, a path
                // the new tree does not lead through) gathers up to the index as
                // before; either way the address check below is the judge.
                if (target.GatherPath is { } gatherPath)
                    nodeList.TrySeek(target.NodeIndex, gatherPath);
                if (!nodeList.TryGet(target.NodeIndex, out var targetSite)
                    || !addressWindow.TryShift(target.NodeStart, out int expectedStart)
                    || targetSite.Position != expectedStart
                    || targetSite.Kind != target.NodeKind
                    || (target.NodeKind == SyntaxKind.None
                        && (targetSite.Node is PhraseEndMarker) != target.NodeIsPhraseEnd))
                    throw new CollectResumeAbortException(
                        $"collect resume address drifted (node {target.NodeIndex} of invocation {invocation})");
                RestoreWalkCheckpoint(plan, builder);
                startIndex = target.NodeIndex;
            }
            for (int i = startIndex; nodeList.TryGet(i, out var site); i++)
            {
                // Record mode: an eligible measure boundary right before node i is a
                // resume point. Cheap when off (_probeRecording null in production).
                if (_probeRecording is { IneligibleReason: null } rec && builder.AtCleanBoundary)
                    TryCaptureWalkCheckpoint(rec, builder, invocation, i, site.Position, site.Kind,
                        site.Kind == SyntaxKind.None && site.Node is PhraseEndMarker, nodeList.PathOf(i));

                // Resume mode, suffix side: at a clean boundary whose shifted
                // walk-order address matches a recorded checkpoint, try to splice
                // the recorded tail in place of walking it. A declined attempt
                // (state mismatch, window position, unresolvable node) just keeps
                // the walk live — reuse lost, correctness untouched.
                if (_suffixTargets is { } targets && builder.AtCleanBoundary
                    && _formRepeatDepth == 0
                    && targets.TryGetValue(
                        (_sectionVisit - 1, invocation, site.Position), out var spliceTarget)
                    && TrySpliceSuffix(spliceTarget, builder))
                    return;

                // Phrase-reference boundary: evaluate the body in the default
                // frame (same handling as ProcessMusicNodeSequence). ENTER leaves the
                // measure boundary alone (a `|` at the body's head is a bar of its own —
                // see the remark there); EXIT re-arms it so an outer `|` confirms the close
                // the phrase's trailing `|` already made.
                // Kind None belongs to the synthetic markers alone (their reds are
                // preset — no gather kind is None), so real sites skip both type
                // tests on the kind read.
                if (site.Kind == SyntaxKind.None)
                {
                    if (site.Node is RelativeResetMarker reset)
                    {
                        // Record mode: the reference's own text is a READ of this walk
                        // (the body it expands is chosen by it) — a VALUE read: its
                        // content must be unchanged for every boundary inside or after
                        // the expansion, its position may shift (a scalar MaxSourceRead
                        // fold would reject every checkpoint of a book whose phrases are
                        // declared above their references — the common shape). See
                        // HeaderRead and RelativeResetMarker.For.
                        if (_probeRecording != null && reset.CallSiteEnd > site.Position)
                            _walkHeaderReads.Add(new HeaderRead(
                                new TextSpan(site.Position, reset.CallSiteEnd - site.Position), ValueOnly: true));
                        if (reset.PhraseName is { } opened)
                        {
                            _v.OpenPhrases.Add(opened);
                            _v.PhraseCallSites.Add(reset.Position);
                        }
                        EnterDefaultFrame(reset.OctaveOffset);
                        EnterPhraseTranspose(reset.AnchorStep, reset.OctaveOffset, reset.AnchorShape);
                        continue;
                    }

                    if (site.Node is PhraseEndMarker end)
                    {
                        if (end.PhraseName is { } closed && _v.OpenPhrases.LastIndexOf(closed) is var at and >= 0)
                        {
                            _v.OpenPhrases.RemoveAt(at);
                            if (_v.PhraseCallSites.Count > 0)
                                _v.PhraseCallSites.RemoveAt(_v.PhraseCallSites.Count - 1);
                        }
                        ExitPhraseTranspose();
                        builder.ResetMeasureBoundary(retargetableClose: true);
                        continue;
                    }
                }

                // Same skip as ProcessMusicNodeSequence: a note-attached mark in
                // the flat list must not shadow the tie/slur/beam markers behind it.
                var flags = PeekMarkers(nodeList, i, out var furthestPeeked);
                // The peek READS the following nodes' types, and a checkpoint can
                // sit between the peeking node and a peeked one (`c1 d1` — the
                // boundary is before d, but c's lookahead read d). Fold the furthest
                // peeked extent (spans are ordered, so it covers the whole run) so
                // an edit at any peeked node invalidates that boundary.
                // Nested walks need no such fold: no checkpoint is captured inside
                // them, and every peeked node is processed (and folded) before the
                // enclosing top-level node completes.
                // A peeked synthetic marker (a phrase expansion's edge, positioned at its
                // reference) is no text read: its kind is not the text's, and folding
                // its call site here would be the scalar fold the value read avoids.
                if (_probeRecording != null && furthestPeeked != null && _formBarRead == null
                    && furthestPeeked.Kind != SyntaxKind.None)
                    _walkMaxSourceRead = Math.Max(_walkMaxSourceRead, furthestPeeked.FullSpan.End);
                // The bar that follows a one-item site, read ahead for the builder's auto-fill
                // (SetFollowingBoundary). The fold above already covers the bar (it is the
                // peek's terminator); the break directive read PAST it is folded here, so the
                // checkpoint before the bar depends on its text too — a `break` deleted after
                // the bar must not leave a pinned Force behind. ⚠️ INERT TODAY, KEPT AS THE
                // CONTRACT (session 551's poison: dropping it moves nothing): an edit that
                // removes or inserts the break changes the section's shape, and the planner's
                // structure guard (CollectResumePlanner.StructureStable) already turns the
                // prefix side off for it; an edit that only swaps the keyword keeps the site,
                // and the directive's own setter writes the live value over the pin. The read
                // is a read all the same, and the fold is what says so if that guard changes.
                int readTo = SetFollowingBoundary(nodeList, i, in site, builder);
                if (_probeRecording != null && readTo > _walkMaxSourceRead && _formBarRead == null)
                    _walkMaxSourceRead = readTo;
                // `c2 afterGrace { … }` (ProcessMusicNodeSequence's twin): the main note sounds 3/4.
                if (SyntaxFacts.IsAfterGraceMainKind(site.Kind)
                    && AfterGraceFollows(k => nodeList.TryGet(k, out var s) ? s : null, i))
                    builder.PendingAfterGraceScale = AfterGraceFraction;
                await ProcessMusicNode(site.Node, builder, flags);
                builder.ClearFollowingBarline();
            }
        }

        // Process based on structure or sections
        if (_form != null)
        {
            await ProcessForm(ProcessNodes, builder);
        }
        else if (_sectionState.Sections.Count > 0)
        {
            // No `structure { }` — default to the order the sections were declared
            // (source order), so a single-section piece needs no structure at all.
            _pendingFormEdge = SectionPlayEdge.Sequential;
            foreach (var section in _sectionState.Sections.Values.OrderBy(s => s.Name.Span.Start))
            {
                // Resume: the bookkeeping of a skipped/partially-resumed section is in
                // the adopted prefix (RecordSectionStart via the checkpoint's journal
                // replay, the label via the builder state) — re-running it here would
                // read a pre-restore builder. ProcessSection's own gate does the skip.
                // A SPLICED walk's remaining sections are in the adopted tail the same
                // way (the end checkpoint carries the section maps; the measure index
                // here would be the post-splice total, a wrong start).
                if (_resumePending == null && !_suffixSpliced)
                {
                    RecordSectionStart(section.SectionName, builder.CurrentMeasureIndex);
                    builder.SectionLabel = LabelForDeclarationOrder(section);
                    builder.SectionLabelPosition = section.Name.Span.Start;
                }
                await ProcessSection(section, ProcessNodes, builder);
            }
        }
        else if (_root != null)
        {
            // This path never expanded variable references, so the collectable
            // filter also drops them (as the old spelling's type test did) —
            // IsCollectableMusicKind is the kind-level twin the equivalence net
            // pins to the type test.
            // A top-level `chords` or `lyrics` track is not this voice's music: its bar lines and
            // endings are the row's (ChordNameCollector). Until 2026-11-15 the walk went into it,
            // so a part with no music beside a form-less `chords prog { … [1. A7] [2. ] }` drew a
            // second `2.` bracket a bar early (AutoRowStaffTests).
            var musicNodes = new List<GreenSite>();
            foreach (var s in _root.GreenSitesLazy(s_formlessMusicSiteRule))
                if (IsCollectableMusicKind(s.Kind))
                    musicNodes.Add(s);
            await ProcessNodes(MusicSiteList.Preset(musicNodes));
        }

        if (_resumePending != null)
            throw new CollectResumeAbortException(
                "collect resume never reached its target checkpoint (walk-order address mismatch)");
        if (_probeRecording is { } recording)
        {
            // The end-of-walk state a suffix splice jumps to. Only at a clean,
            // carry-free final boundary (a walk ending mid-measure or with a
            // pending carry keeps EndCheckpoint null and prefix-resumes only).
            // Captured BEFORE FinalizeInlineVoltas: its volta-bracket appends
            // happen after the checkpoint's watermarks on both sides, so a
            // spliced walk's own live finalize reproduces them.
            if (recording.IneligibleReason == null && builder.AtCleanBoundary
                && WalkCarriesNothing())
                recording.EndCheckpoint = BuildWalkCheckpoint(
                    builder, sectionVisit: -2, invocation: -1, nodeIndex: -1, nodeStart: -1,
                    previous: recording.Checkpoints.Count > 0 ? recording.Checkpoints[^1] : null);

            // Harvest what a resume adopts: the measures BEFORE FinalizeMeasures
            // mutates them, and the walk-local lists (cleared per walk, so the
            // collector's final state does not retain them for this walk).
            recording.PreFinalizeMeasures = builder.MeasuresSnapshot();
            recording.PendingInlineVoltas = new(_v.PendingInlineVoltas);
            recording.SpanTracks = new(_spanTracks);
            recording.HeaderReads = new(_walkHeaderReads);
            recording.CanonicalReads = new(_walkCanonicalReads);
            recording.ResolvedSpellings = new(_resolvedSpellingLog);
            recording.RepetitionOriginalReads = new(_repetitionOriginalReads);
            _probeRecording = null;
        }
        // The walk is done with its suffix-target table: park it for the next walk (this
        // collector's or the next keystroke's).
        GiveSuffixTargets();

        FinalizeInlineVoltas();

        var finalized = builder.FinalizeMeasures();
        _v.LastEndsOffTheBar = builder.EndsOffTheBar;
        return finalized;
    }

    // --- checkpoint/resume probe internals (see CollectWalkProbe.cs) ---

    /// <summary>The append-only output lists a walk grows CUMULATIVELY across the
    /// whole collect (never cleared between walks), in a fixed order shared by
    /// capture (counts) and restore (prefix adoption). Excluded on purpose:
    /// <c>_v.PendingInlineVoltas</c>/<c>_parallelSpans</c> (cleared per walk —
    /// adopted from the recording's copies), <c>_v.MeasureAccidentals</c> (value state —
    /// carried as <see cref="WalkCheckpoint.Accidentals"/>), <c>_courtesySourcePositions</c>/
    /// <c>_fingeringByPosition</c> (position-keyed; an item only ever reads its
    /// OWN position, so prefix entries have no reader in the resumed tail), and
    /// the collaborators that run strictly post-walk (lyrics, tab).</summary>
    /// <remarks>
    /// ⚠️ ONE ARRAY PER COLLECTOR, built on first ask: every entry is a <c>readonly</c> field,
    /// so the registry cannot change after construction, and the array is only ever READ
    /// (indexed, counted, enumerated) — a caller that wrote into it would rewrite the
    /// registry for every later caller. It used to be built on every call: once per walk
    /// checkpoint and once per walk. MEASURED (session 505, the owner's corpus, 1,160 books
    /// × 8 forward keystrokes, GCAllocationTick by type): <c>IList[]</c> 11,579 B a
    /// keystroke, all of it this method.
    /// </remarks>
    internal IList[] CumulativeSideTables() => _cumulativeSideTables ??= new IList[]
    {
        _dynamics, _articulations, _graceNotes, _musicMarks, _customTexts,
        _voltaBrackets, _tupletBrackets, _arpeggios, _figuredBasses,
        _percentRepeats, _crossStaffItems, _grobOverrides, _grobReverts,
        _trillSpannerEvents, _pitchTrace,
        _tieTargetWarnings, _unpairedSlurWarnings, _unpairedBeamWarnings,
        _cueSpanBoundaryWarnings,
        _chordNameCollector.ItemsList,
        // The mid-bar breaks the walks met (session 1340): a resumed first pass settles its
        // table from the prefix's requests adopted here and the live walk's own.
        _midBarBreakRequests, _midBarBreakRefusals,
        // ⚠️ _unpairedRepeatWarnings IS DELIBERATELY ABSENT, and the omission is the kind
        // this list exists to make impossible — so it is written down. Every other entry
        // ACCUMULATES during the walk, which is why a resumed walk has to adopt and shift
        // it. RepeatPairingScanner runs strictly AFTER the walk, over the finished
        // measures, and CLEARS its sink before filling it, so a resumed walk recomputes it
        // from the measures it ends up with. Nothing to adopt, nothing to shift. Adding it
        // here without a CollectTailShifter arm would throw on the `default:`.
    };

    private IList[]? _cumulativeSideTables;

    /// <summary>Per side table, how many more entries this resumed walk found at its entry
    /// than its recording did (<see cref="VoiceWalkRecording.StartTableCounts"/>); null when
    /// none differs, which is nearly always. Every watermark of the walk's recording is read
    /// through it (<see cref="LiveWatermark"/>).</summary>
    /// <remarks>
    /// An EARLIER walk leaving more or fewer entries does not make this walk's recording
    /// stale. What a recording holds of the tables is counts alone — its entry counts and its
    /// checkpoints' watermarks — and the entries between two of them are this walk's own,
    /// made of this walk's text; the indices kept elsewhere (a staff's range of dynamics and
    /// marks, the marks' positions synced so far) are read off the live tables of the collect
    /// they are in. Until session 1300 the entry counts had to be equal and the whole book was
    /// collected again when they were not: a complaint about a finished voice coming or going
    /// in an earlier part (a tie's two ends retyped one at a time — 63 of 1,880 keystrokes over
    /// the owner's corpus, 235 books × eight forward keystrokes, every abort the run saw, Lab
    /// p1300/lat), a dynamic or a script written on a note of an earlier part (242 of 1,571
    /// such edits over the net's books aborted, 0 after:
    /// ResumedCollect_MatchesFullCollect_WhenAnEarlyMarkComesOrGoes).
    /// </remarks>
    private int[]? _walkTableDrift;

    /// <summary>The recorded watermark <paramref name="recorded"/> of side table
    /// <paramref name="t"/> as an index into THIS collect's table.</summary>
    private int LiveWatermark(int t, int recorded) => recorded + (_walkTableDrift?[t] ?? 0);

    /// <summary>
    /// Whether the chords rows place their symbols by beat (<see cref="ChordNameItem.PlacedByBeat"/>):
    /// a score with no music in any staff (rows only, or staves with no notes: the automatic
    /// one-line staff) — beside a lyrics row whose syllables are spread evenly over the bar, the
    /// only other timing there is (owner's decision 2026-11-16). With music, a chord stands on its
    /// notes' column, as it should.
    /// </summary>
    private static bool ChordsByBeat(ImmutableArray<StaffGroup> staffGroups)
    {
        foreach (var group in staffGroups)
            foreach (var staff in group.Staves)
                if (!staff.IsTextRow && !MultiStaffScore.CarriesNoMusic(staff))
                    return false;
        return true;
    }

    /// <summary>The key timeline for Roman-numeral chord degrees, sorted ascending: the opening key (by
    /// default the metadata's tonic over the file's signature; the multi-staff rows pass the file's
    /// tonic, which a part's header key no longer leaks into) and the changes the music writes.</summary>
    private List<(int Measure, int TonicStep, int Sharps)> BuildKeyTimeline(int? tonicStep = null)
    {
        var list = new List<(int, int, int)> { (0, tonicStep ?? _v.Meta.KeyTonicStep, _v.Meta.InitialKeySharps) };
        foreach (var (m, key) in _keyByMeasure)
            if (m > 0)
                list.Add((m, key.TonicStep, key.Sharps));
            // A key written at the very start (the first section's own) is the opening one:
            // until session 1336 it was skipped here, the metadata's tonic standing for it.
            else
                list[0] = (0, key.TonicStep, key.Sharps);
        if (_keyByMeasure.Count == 0)
            AddSectionHeaderKeys(list);
        return list;
    }

    /// <summary>
    /// A score no music walk went through (rows alone, its automatic one-line staff): the keys of
    /// the section headers, at each start the form plays, the home key where a header says none —
    /// what a part's walk records at a section's start (Form's revert). Until 2026-11-16 a rows-only
    /// chart's degrees were read in the file's key throughout: <c>section B { key d major … }</c>
    /// printed its <c>I</c> as C while the MIDI sounded D and the "Key: D" words stood over it.
    /// </summary>
    private void AddSectionHeaderKeys(List<(int, int, int)> list)
    {
        if (_sectionHeaders.Keys.Count == 0)
            return;
        var home = (_v.Meta.KeyTonicStep, _v.Meta.InitialKeySharps);
        var plays = new List<(int Measure, (int, int) Key)>();
        foreach (var (name, starts) in _sectionState.AllStarts)
        {
            var key = _sectionHeaders.Keys.TryGetValue(name, out var k) ? Semantics.ChordRowBarLines.KeyOf(k) : null;
            if (_sectionHeaders.Keys.ContainsKey(name) && key == null)
                continue;   // a key with no tonic: the degrees stay as they were
            foreach (int s in starts)
                plays.Add((s, key ?? home));
        }
        foreach (var (measure, (step, sharps)) in plays.OrderBy(p => p.Measure))
            if (measure == 0)
                list[0] = (0, step, sharps);
            else
                list.Add((measure, step, sharps));
    }

    private void RecordSectionStart(string name, int startMeasure)
    {
        // Journaled BEFORE the dedup (a no-op re-record is still an event): the
        // checkpoint watermarks index this log, and replaying its prefix through
        // this very method reproduces the two maps below exactly.
        _sectionStartLog.Add((name, startMeasure));
        if (!_sectionState.StartMeasure.ContainsKey(name))
            _sectionState.StartMeasure[name] = startMeasure;
        if (!_sectionState.AllStarts.TryGetValue(name, out var list))
            _sectionState.AllStarts[name] = list = new List<int>();
        // ProcessForm runs once PER PART, so the same occurrence is recorded
        // several times on a multi-part score — a distinct start per occurrence, so
        // dedup by value keeps one entry each (and never duplicates the chords/lyrics).
        if (!list.Contains(startMeasure))
            list.Add(startMeasure);
    }

    /// <summary>The one write site of <c>_keyByMeasure</c> — the map write and its
    /// journal entry stay together so the checkpoint watermarks can stand in for a
    /// per-boundary copy of the map (see the journal fields' remarks).</summary>
    private void RecordKeyAtMeasure(int measure, int tonicStep, int sharps)
    {
        _keyByMeasure[measure] = (tonicStep, sharps);
        _keyByMeasureLog.Add((measure, tonicStep, sharps));
    }

    /// <summary>Rebuilds <c>_keyByMeasure</c> (and this collect's journal) as the
    /// materialization of <paramref name="source"/>'s journal prefix [0..count) —
    /// the checkpoint state the old per-boundary map copy used to carry.</summary>
    private void RestoreKeyLog(MeasureCollector source, int keepLive, int count)
    {
        // Entries below keepLive are THIS collect's earlier walks' — the live truth
        // (an edit may have moved them; the recording's copies are stale). Rebuild the
        // map from those, then replay the recording's range for this walk.
        var live = _keyByMeasureLog.GetRange(0, Math.Min(keepLive, _keyByMeasureLog.Count));
        _keyByMeasure.Clear();
        _keyByMeasureLog.Clear();
        foreach (var (m, step, sharps) in live)
            RecordKeyAtMeasure(m, step, sharps);
        for (int i = keepLive; i < count; i++)
        {
            var (m, step, sharps) = source._keyByMeasureLog[i];
            RecordKeyAtMeasure(m, step, sharps);
        }
    }

    /// <summary>Rebuilds the section-start maps (and this collect's journal) by
    /// replaying <paramref name="source"/>'s journal prefix [0..count) through
    /// <see cref="RecordSectionStart"/> — first-wins and dedup reproduced by the
    /// one spelling of the bookkeeping.</summary>
    private void RestoreSectionStartLog(MeasureCollector source, int keepLive, int count)
    {
        // As RestoreKeyLog: the earlier walks' entries stay live (2026-09-10, session
        // 366: replaying them from the recording put an earlier part's OLD section
        // starts back after an edit had moved them, and the chord / lyrics rows placed
        // every cell twice).
        var live = _sectionStartLog.GetRange(0, Math.Min(keepLive, _sectionStartLog.Count));
        _sectionState.StartMeasure.Clear();
        _sectionState.AllStarts.Clear();
        _sectionStartLog.Clear();
        foreach (var (name, start) in live)
            RecordSectionStart(name, start);
        for (int i = keepLive; i < count; i++)
        {
            var (name, start) = source._sectionStartLog[i];
            RecordSectionStart(name, start);
        }
    }

    // ⚠️ THE TWO PER-PART GUARDS BELOW ARE LOOPS, NOT `Any(m => …)`: the lambdas captured
    // the switch's pattern variables, which live in the loop body's scope, so a heap
    // environment was built for EVERY node the form's DescendantNodes yields — its tokens
    // included — though only a navigation mark or a free text ever reaches a guard:
    // 1,725 B a keystroke over the tab corpus (session 469, A/B of this file alone).
    /// <summary>
    /// "N×" over the repeat bar just closed, for a repeat played more than twice
    /// (<see cref="MusicMarkType.RepeatCount"/>). Once a score: the form is walked per part.
    /// </summary>
    private void AddRepeatCountMark(int count, int sourcePosition, MeasureBuilder builder)
    {
        if (count <= 2 || _resumePending != null || _suffixSpliced)
            return;
        int measure = NavigationMarkMeasure(MusicMarkType.RepeatCount, builder);
        if (!HasMusicMark(MusicMarkType.RepeatCount, measure, sourcePosition))
            _musicMarks.Add(new MusicMarkItem(MusicMarkType.RepeatCount,
                count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "×", measure, sourcePosition));
    }

    /// <summary>
    /// "N×" over the bar a <c>:|*N</c> written in a section's MUSIC closes, for N above two —
    /// the form's count (<see cref="AddRepeatCountMark"/>) for the repeat the music writes
    /// (owner's decision 2026-11-15, grammar evaluation 4). The repeat is the score's, so the
    /// count is printed once however many parts write it.
    /// </summary>
    private void AddRepeatCountMarkOfTheMusic(int count, int sourcePosition, MeasureBuilder builder)
    {
        if (count <= 2)
            return;
        int measure = NavigationMarkMeasure(MusicMarkType.RepeatCount, builder);
        if (!HasScoreMarkAt(MusicMarkType.RepeatCount, measure))
            _musicMarks.Add(new MusicMarkItem(MusicMarkType.RepeatCount,
                count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "×", measure, sourcePosition));
    }

    /// <summary>Whether a mark of the score — a navigation mark, a repeat's count — already
    /// stands at this bar, wherever it was written: such a mark is printed once a bar, and
    /// each part of the section may write it.</summary>
    private bool HasScoreMarkAt(MusicMarkType type, int measureIndex)
    {
        foreach (var m in _musicMarks)
            if (m.Type == type && m.MeasureIndex == measureIndex)
                return true;
        return false;
    }

    private bool HasMusicMark(MusicMarkType type, int measureIndex, int sourcePosition)
    {
        foreach (var m in _musicMarks)
            if (m.Type == type && m.MeasureIndex == measureIndex
                && m.SourcePosition == sourcePosition)
                return true;
        return false;
    }

    private bool HasCustomText(string text, int measureIndex, int sourcePosition)
    {
        foreach (var t in _customTexts)
            if (t.Text == text && t.MeasureIndex == measureIndex
                && t.SourcePosition == sourcePosition)
                return true;
        return false;
    }

    /// <summary>How the form reaches the NEXT section play — consumed (and reset to
    /// <see cref="SectionPlayEdge.Sequential"/>) by <see cref="ProcessSection"/>, which arms
    /// the play's stamp with it (<see cref="MusicItem.BeginsSectionPlay"/>).</summary>
    /// <remarks>Bookkeeping only, set whether or not the walk is live, so a resumed walk
    /// consumes exactly the edges a full one does.</remarks>
    private SectionPlayEdge _pendingFormEdge = SectionPlayEdge.Sequential;

    /// <summary>Raises the edge the next section play is reached over; the stronger wins.</summary>
    private void MarkFormEdge(SectionPlayEdge edge)
    {
        if (edge > _pendingFormEdge)
            _pendingFormEdge = edge;
    }

    // A run a form-level `:|:` opened (FormWalk.GroupDividerRepeats' reading): open until the
    // next form-level `:|`, whose trailing endings still belong to it (_formDividerClosed).
    private bool _formDividerOpen;
    private bool _formDividerClosed;

    /// <summary>The repeat role of a play the form names OUTSIDE any repeat block: a body
    /// play of a run a form-level <c>:|:</c> opened, an ending of such a run, or none.</summary>
    private void SetTopLevelRole(bool ending, bool continued = false)
    {
        if (ending && (_formDividerOpen || _formDividerClosed))
            _pendingRole = continued ? SectionRepeatRole.EndingContinued : SectionRepeatRole.Ending;
        else if (!ending && _formDividerOpen)
            _pendingRole = SectionRepeatRole.Body;
        else
        {
            _pendingRole = SectionRepeatRole.None;
            _formDividerClosed = false;
        }
    }

    private async ValueTask ProcessForm(Func<MusicSiteList, ValueTask> processNodes, MeasureBuilder builder)
    {
        _pendingFormEdge = SectionPlayEdge.Sequential;
        _pendingRole = SectionRepeatRole.None;
        _pendingRunStart = false;
        _pendingRewind = false;
        _pendingPasses = default;
        _pendingMarks.Clear();
        _formTrailingMarks = null;
        _formDividerOpen = false;
        _formDividerClosed = false;
        _dividerEnding = null;
        foreach (var child in _form!.DescendantNodes())
        {
            switch (child)
            {
                case SectionReferenceSyntax reference:
                    // Skip if inside a repeat block (will be handled by ProcessRepeatBlock)
                    if (IsInsideRepeatBlock(reference))
                        break;
                    if (_sectionState.Sections.TryGetValue(reference.SectionName, out var section))
                    {
                        // Resume: bookkeeping of a section at-or-before the target is in
                        // the adopted prefix; re-running it here would read a pre-restore
                        // builder. ProcessSection's own gate does the skip. A SPLICED
                        // walk's remaining sections live in the adopted tail the same way.
                        if (_resumePending == null && !_suffixSpliced)
                        {
                            RecordSectionStart(reference.SectionName, builder.CurrentMeasureIndex);
                            builder.SectionLabel = LabelForReference(reference);
                            builder.SectionLabelPosition = SectionDeclPos(reference.SectionName);
                        }
                        SetLoneEndingAwareRole(reference);
                        await ProcessSection(section, processNodes, builder, reference.OctaveOffset);
                        CloseDividerEndingAfter(reference, builder);
                    }
                    break;

                case FormRepeatBlockSyntax repeat:
                    _formDividerClosed = false;
                    await ProcessRepeatBlock(repeat, processNodes, builder);
                    break;

                // An ending of a run a form-level `:|:` opened — `A :|: B [1. C] :| [2. D]`.
                // FormWalk.GroupDividerRepeats reads the run as a block whose trailing endings
                // are its own, and the MIDI, MusicXML and the twin play them as endings; the
                // roles stamped here read it so too (SetTopLevelRole). Its bracket and its bar
                // count are the block's (ProcessRepeatBlockCore's pairing): this arm opens
                // them, the reference arm that plays the ending's LAST section closes them
                // (CloseDividerEndingAfter), and the sections in between are played by the
                // reference arms as this walk meets them. ⚠️ Until 2026-09-29 (第663 ⒁) this
                // walk had no arm here, so the run's endings played as endings and drew no
                // bracket — while LYS6008 accused them of having no repeat.
                case FormAlternativeSyntax alt when !IsInsideRepeatBlock(alt)
                        && (_formDividerOpen || _formDividerClosed):
                    // No slur, phrasing slur or hairpin into an ending (the block's own edge).
                    MarkFormEdge(SectionPlayEdge.Volta);
                    _dividerEnding = (alt, builder.CurrentMeasureIndex);
                    // Resume: the bar count and the bracket are in the adopted prefix / tail.
                    if (_resumePending == null && !_suffixSpliced)
                        builder.BeginAlternatives();
                    break;

                // A volta ending that NO repeat block opened — `form { A [1. B] }`.
                // It is its sections and nothing more: there is no repeat for the ending to
                // be an ending OF, so no bracket and no number are engraved. Its sections are
                // ordinary reference nodes, played by the two reference arms (the plain one
                // above, the `~` one below) as this walk meets them — nothing is left for
                // the ending itself to do.
                // LILYPOND-REF: lily/alternative-sequence-iterator.cc:83-84 — Alternative_sequence_iterator::analyze reads repeat-count, defaulting it to 1
                // when no enclosing repeat has set it, so every alternative plays exactly
                // once and nothing spans a second pass. Confirmed on 2.26.0 rather than
                // inferred: an `\alternative { \volta 1 { … } }` with no `\repeat volta` in
                // front of it renders BYTE-IDENTICALLY to writing the music plainly (and
                // says nothing), while the same book with the `\repeat` restored hashes
                // differently.
                // LilyPondExporter and MusicXmlExporter already read it this way — this arm
                // and MidiExporter.PlayForm are the two walks that were still dropping the
                // section on the floor, so the same file was two different pieces of music
                // depending on which output you asked for. Telling the author that the
                // number they wrote prints nothing is the OTHER half of this repair, and
                // lives in the validator (see FormDeclarationValidator).

                // Navigation marks in the structure (segno / coda / fine / to coda /
                // D.C. / D.S. al fine|coda) — engraved like the inline @-marks, at the
                // boundary of the section just played.
                case NavigationMarkSyntax nav when !IsInsideRepeatBlock(nav):
                    // A jump lands here or leaves from here: no slur, phrasing slur or hairpin
                    // is carried over this edge. A tie is carried along the played order, which
                    // FOLLOWS the jump texts (session 792) — the mark is stamped on the next
                    // play (MarksBefore; the last play's MarksAfter when none follows) so the
                    // page can rebuild the form's mark sequence (PlayedOrder, FormRoute).
                    // Bookkeeping, set live or not, like _pendingRewind.
                    MarkFormEdge(SectionPlayEdge.Repeat);
                    _pendingMarks.Add(nav.MarkType);
                    // Record mode: the mark BURNS the form line's position (its data-pos)
                    // into the cumulative table a prefix resume adopts unshifted, and the
                    // form line sits below the music — so, like a section header, it is
                    // a HEADER READ the planner checks span-by-span (content AND position
                    // stable), not a MaxSourceRead fold (which would reject every
                    // checkpoint of a book that opens with `segno`). Found 2026-09-10
                    // (session 366) by the synthetic-edit net's boundary insertion on
                    // tocoda-volta-clearance.lys: a note appended after section A's last
                    // bar line (Δ=+4, before the form line) resumed at m1 and adopted
                    // `Segno@973` — the OLD position — while the full collect said 977.
                    if (_probeRecording != null)
                        _walkHeaderReads.Add(new HeaderRead(nav.FullSpan, ValueOnly: false));
                    // Resume: prefix marks are in the adopted _musicMarks, and the
                    // pre-restore builder would give this one a garbage measure index.
                    // Post-splice the mirror holds: tail marks are in the adopted
                    // slice, and the builder already stands at the walk's END.
                    if (_resumePending != null || _suffixSpliced)
                        break;
                    var navMark = NavigationToMusicMark(nav.MarkType);
                    // Target signs (segno/coda — where a jump lands) sit at the START
                    // of the next section; the jump-from text (fine / to coda / D.S. /
                    // D.C.) sits at the END of the section just played.
                    bool target = navMark is MusicMarkType.Segno or MusicMarkType.Coda;
                    int navMeasure = target
                        ? builder.CurrentMeasureIndex
                        : Math.Max(0, builder.CurrentMeasureIndex - 1);
                    // ProcessForm runs once PER PART; a structure-level mark
                    // must engrave once per SCORE — without this guard a grand
                    // staff printed "Fine" / "D.C. al Fine" twice, stacked.
                    if (!HasMusicMark(navMark, navMeasure, nav.SourceStart))
                        _musicMarks.Add(new MusicMarkItem(navMark, navMeasure, nav.SourceStart));
                    break;

                // _"text" — a free text directive between sections, engraved like
                // the jump-from navigation text at the END of the section just
                // played. The grammar has carried this form all along; the
                // collector never produced the item, so it parsed but silently
                // printed nothing.
                case CustomTextSyntax custom when !IsInsideRepeatBlock(custom):
                    // Same header read as the navigation mark above (a burned position
                    // from the form line).
                    if (_probeRecording != null)
                        _walkHeaderReads.Add(new HeaderRead(custom.FullSpan, ValueOnly: false));
                    // Resume: same reasoning as the navigation-mark arm above
                    // (both directions — prefix pending and post-splice).
                    if (_resumePending != null || _suffixSpliced)
                        break;
                    // Same per-part guard as the navigation marks above.
                    int textMeasure = Math.Max(0, builder.CurrentMeasureIndex - 1);
                    if (!HasCustomText(custom.Text, textMeasure, custom.SourceStart))
                        _customTexts.Add(new CustomTextItem(
                            custom.Text, textMeasure, custom.SourceStart));
                    break;

                // ~Name — render the section's music but show NO label (the dedicated
                // form for an unlabelled section, e.g. a Coda). Without this the whole
                // section was silently dropped.
                case { Kind: SyntaxKind.SilentSectionReference } silent
                        when !IsInsideRepeatBlock(silent)
                          && silent.GetChild(1) is SyntaxTokenNode nameTok
                          && _sectionState.Sections.TryGetValue(nameTok.Text, out var silentSection):
                    // Resume: same skip as the labelled reference arm above — BOTH
                    // directions. This arm checked only the prefix side until session 396:
                    // a `~Name` past the splice point journaled its section a second start
                    // at the walk's END, which the page hid (nothing is placed past the
                    // last measure) and the next part's walk-entry journal count turned
                    // into a bail — a two-part book with a silent reference after the edit
                    // never resumed at all.
                    if (_resumePending == null && !_suffixSpliced)
                    {
                        RecordSectionStart(nameTok.Text, builder.CurrentMeasureIndex);
                        builder.SectionLabel = LabelForSilentReference(silent, nameTok.Text);
                        builder.SectionLabelPosition = SectionDeclPos(nameTok.Text);
                    }
                    SetLoneEndingAwareRole(silent);
                    await ProcessSection(silentSection, processNodes, builder,
                        SyntaxFacts.NetOctaveMarks(silent));
                    CloseDividerEndingAfter(silent, builder);
                    break;

                // `break` / `noBreak` between sections force / forbid a system break
                // after the section just played, `pageBreak` / `noPageBreak` a page
                // break (MeasureBuilder.ApplyBreak flags the last emitted measure). Runs
                // once per part; each flags the same measure index, so the score-wide
                // break stays consistent.
                case BreakSyntax brk when !IsInsideRepeatBlock(brk):
                    // Resume: the flag is baked into the adopted prefix measures —
                    // and, post-splice, into the adopted tail measures.
                    if (_resumePending != null || _suffixSpliced)
                        break;
                    builder.ApplyBreak(brk.Directive, brk.SourceStart);
                    break;

                // A ':|' written in the form itself, outside any '|: … :|' block. It is
                // the same BarlineSyntax the music stream carries, and it goes into the
                // SAME flattened stream that ProcessRepeatBlock puts a block's own bars
                // into — so the form's repeat bars and a section's repeat bars are
                // siblings by the time anything reads them. The block's own bars are raw
                // tokens inside FormRepeatBlockSyntax, not BarlineSyntax, so this arm
                // cannot double-count them; the guard is for a nested form only.
                case BarlineSyntax formBar when !IsInsideRepeatBlock(formBar):
                    if (formBar.BarText.Contains(':'))
                        MarkFormEdge(SectionPlayEdge.Repeat);
                    // The played order a tie is carried along (SectionPlayGraph), read the way
                    // FormWalk.GroupDividerRepeats reads it for the MIDI: a one-sided `:|` plays
                    // the piece so far again (a rewind), unless it closes a run a form-level
                    // `:|:` opened; a `:|:` rewinds (the first one) and opens a run.
                    if (formBar.BarText == ":|:")
                    {
                        if (!_formDividerOpen)
                            _pendingRewind = true;
                        _formDividerOpen = true;
                        _formDividerClosed = false;
                        _pendingRunStart = true;
                        _pendingRunCount = 0;
                    }
                    else if (formBar.BarText.StartsWith(":|", StringComparison.Ordinal))
                    {
                        if (_formDividerOpen)
                        {
                            _formDividerOpen = false;
                            _formDividerClosed = true;
                        }
                        else if (!_formDividerClosed) // `:| [3. Z]` after a closed run is its own
                            _pendingRewind = true;
                    }
                    _formBarRead = formBar.Span;
                    try
                    {
                        await processNodes(MusicSiteList.Preset([new GreenSite(formBar)]));
                    }
                    finally
                    {
                        _formBarRead = null;
                    }
                    break;
            }
        }
        // The marks after the form's last play (`… B dc al fine`): the last play's MarksAfter,
        // stamped when the voice is finished (StampTrailingMarks).
        _formTrailingMarks = NavMarkStamp.Encode(_pendingMarks);
        _pendingMarks.Clear();
    }

    /// <summary>Source offset of a section's <c>section X</c> declaration (0 if the
    /// name is unknown), so its label mark can jump to the declaration. Anchored on
    /// the <c>section</c> keyword (not the name) so hovering anywhere on the
    /// declaration highlights the label in the preview. Sections are registered
    /// before structure expansion, so the lookup is populated here.</summary>
    private int SectionDeclPos(string sectionName)
        => _sectionState.Sections.TryGetValue(sectionName, out var s) ? s.SectionKeyword.Span.Start : 0;

    // ===== the four shapes a play's label can arrive in, all answered by ONE rule =====
    //
    // Semantics.SectionLabelRule holds the sentence; these four only pull its arguments out
    // of four different node shapes, which genuinely differ (a plain reference, a `~` one, a
    // volta ending, and the form-less declaration order). Before 2026-08-31 each CALL SITE
    // spelled the RULE too — 13 in this reader (4 here, 9 in MeasureCollector.Form.cs, six of
    // those the bar-counting walk) and 4 in the twin — and on 2026-08-25 one of them had never
    // been taught `IsSilent` while the twin's comment claimed to mirror it.

    /// <summary>`form { A }` / `form { A "label" }`.</summary>
    private static string? LabelForReference(SectionReferenceSyntax reference)
        => Semantics.SectionLabelRule.LabelFor(
            referenceIsSilent: false, reference.DisplayLabel, reference.SectionName);

    /// <summary>`form { ~A }` / `form { ~A "label" }` — hidden, parked label and all
    /// (LYS0012 warns about the parked one).</summary>
    private static string? LabelForSilentReference(SyntaxNode silent, string name)
        => Semantics.SectionLabelRule.LabelFor(
            referenceIsSilent: true, SyntaxFacts.UnquotedLabel(silent), name);

    /// <summary>A section of an ending (<c>[1. A ~B]</c>) — an ordinary reference node, so it
    /// asks the question its own spelling asks: the tilde binds to the section NAME.</summary>
    private static string? LabelForEndingSection(SyntaxNode section) => section switch
    {
        SectionReferenceSyntax r => LabelForReference(r),
        _ when section.GetChild(1) is SyntaxTokenNode name => LabelForSilentReference(section, name.Text),
        _ => null,
    };

    // The ending of a divider run whose bracket ProcessForm's ending arm opened, with the bar
    // it opened at — closed by CloseDividerEndingAfter once its last section has played.
    private (FormAlternativeSyntax Node, int Start)? _dividerEnding;

    /// <summary>Closes the bracket and the bar count of a divider run's ending
    /// (<see cref="_dividerEnding"/>) once <paramref name="reference"/>, its LAST section, has
    /// played — the pairing ProcessRepeatBlockCore does for a block's ending.</summary>
    private void CloseDividerEndingAfter(SyntaxNode reference, MeasureBuilder builder)
    {
        if (_dividerEnding is not { } pending
            || reference.Parent is not FormAlternativeSyntax parent
            || parent.Position != pending.Node.Position
            || parent.Sections[^1].Position != reference.Position)
            return;
        _dividerEnding = null;
        if (_resumePending != null || _suffixSpliced)
            return;
        builder.EndAlternative(last: !AnotherEndingFollows(pending.Node));
        int endMeasureIndex = builder.CurrentMeasureIndex;
        if (builder.CurrentItemCount > 0)
            endMeasureIndex++;
        AddVoltaBracket(EndingBracket(pending.Node, pending.Start, Math.Max(pending.Start, endMeasureIndex - 1)));
    }

    /// <summary>True when another ending of the same run follows <paramref name="ending"/> in
    /// the form — directly, or over the <c>:|</c> that closes the run (<c>[1. C] :| [2. D]</c>,
    /// <c>:| [3. E]</c>) — so this one is not the run's last.</summary>
    private static bool AnotherEndingFollows(FormAlternativeSyntax ending)
    {
        if (ending.Parent is not { } form)
            return false;
        bool after = false;
        for (int i = 0; i < form.SlotCount; i++)
        {
            if (form.GetChild(i) is not { } child || child is SyntaxTokenNode)
                continue;
            if (!after)
            {
                after = child is FormAlternativeSyntax && child.Position == ending.Position;
                continue;
            }
            if (child is BarlineSyntax bar && bar.BarText != ":|:"
                && bar.BarText.StartsWith(":|", StringComparison.Ordinal))
                continue;
            return child is FormAlternativeSyntax;
        }
        return false;
    }

    /// <summary>The role of a play the form names outside any repeat block — for a section of
    /// a lone ending, an ending (its first section) or the ending's continuation.</summary>
    private void SetLoneEndingAwareRole(SyntaxNode reference)
    {
        if (reference.Parent is FormAlternativeSyntax ending)
        {
            bool continued = ending.Sections[0].Position != reference.Position;
            SetTopLevelRole(ending: true, continued);
            // The ending's passes ride its FIRST section's play, as inside a block.
            if (!continued && _pendingRole == SectionRepeatRole.Ending)
                _pendingPasses = Semantics.PassSet.Of(ending.Numbers);
        }
        else
            SetTopLevelRole(ending: false);
    }

    /// <summary>No form: sections play in declaration order, each labelled with the label its
    /// top-level declaration gives it, else its own name (a form is the only place a label can
    /// be hidden).</summary>
    private static string? LabelForDeclarationOrder(SectionDeclarationSyntax section)
        => Semantics.SectionLabelRule.LabelFor(
            referenceIsSilent: false,
            displayLabel: SyntaxFacts.DeclaredSectionLabel(section, section.SectionName),
            sectionName: section.SectionName);

    /// <summary>
    /// The name of the <c>part</c> a node lives inside, or null if it is not inside
    /// any part. Used to bind a by-part inner <c>section</c> to its part.
    /// </summary>
    private static string? EnclosingPartName(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is PartDeclarationSyntax part)
                return part.Name.Text;
        return null;
    }

    /// <summary>
    /// The name of the <c>chords</c> track a node lives inside, or null if it is not inside
    /// a NAMED chord block. Binds a by-part chord-track inner <c>section</c> to its track
    /// (<see cref="SectionState.ChordTrackCells"/>).
    /// </summary>
    private static string? EnclosingChordTrackName(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is ChordPartBlockSyntax block)
                return block.PartName;
        return null;
    }

    /// <summary>True when <paramref name="node"/> sits inside a <c>chords</c> or
    /// <c>lyrics</c> block (a by-part track's inner section), so it is that track's
    /// cell rather than a structure section.</summary>
    /// <remarks>
    /// internal because the VALIDATORS need the same answer: a track cell's body is chord
    /// symbols or syllables, which own no duration, so anything that measures MUSIC has to
    /// skip it. <c>MeasureValidator.ValidateEmptyPlaceholders</c> did not, and reported
    /// every inner bar of a <c>chords prog { section A { Dmaj7 | Em7 | … } }</c> as an empty
    /// measure (LYS2001, user report session 240). One spelling, so the collector and the
    /// validator cannot disagree about what a section IS.
    /// </remarks>
    internal static bool IsInsideGroupedByPartTrack(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is ChordPartBlockSyntax or LyricsBlockSyntax)
                return true;
        return false;
    }

    /// <summary>
    /// The measure an INLINE navigation mark (a bare <c>fine</c> / <c>segno</c> … in a
    /// section's music) is engraved in. The mark is an event at a MOMENT, and a barline
    /// takes no time: written after the bar (<c>… f | fine</c>, the head of a measure with
    /// no music yet) or before it (<c>… f fine |</c>, a full measure) it stands at the same
    /// barline. Which measure carries it is the side its kind draws on — a text (fine, D.C.,
    /// D.S., To Coda) is right-aligned to the bar, so it is the END of the measure before;
    /// a sign (segno, coda) is left-aligned, so it is the START of the measure after.
    /// Mid-measure the mark stays in its measure (and is an error, LYS1071: a mark stands on a
    /// bar line; this walk still places it so the picture of a book with that error is whole).
    /// Owner's decision, session 559 (HANDOFF ⒳¹²): the doc's <c>c4 d e f | to coda</c> and
    /// the form's <c>A to coda B</c> read this way already; the picture read "the measure the
    /// builder stands in", which drew a text one measure late from EITHER side of the bar and
    /// dropped the one after the last bar.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:1898-1925 jump-script-interface — JumpScript's
    /// self-alignment-X is RIGHT (:1912): the text hangs to the LEFT of its column, which at a
    /// bar is the bar. scm/define-grobs.scm:3083-3111 segno-mark-interface — SegnoMark's
    /// self-alignment-X is break-alignable-interface::self-alignment-opposite-of-anchor
    /// (:3097; CodaMark the same at :1017): the sign sits on the far side of the bar it is
    /// aligned to. Both are Items at the event's moment, so `\fine |` and `| \fine` are one
    /// moment in LilyPond too.
    /// <para>
    /// ⚠️ ONE STATE FOR BOTH SPELLINGS: a full measure is emitted the moment it fills
    /// (<see cref="MeasureBuilder.AutoCompleteMeasure"/>), so a mark written before the bar
    /// reaches here with the builder already standing at the head of the next, empty
    /// measure — exactly where a mark written after the bar finds it. That is why there is
    /// no "full measure" arm: MEASURED (session 559's net under the old rule), <c>segno |</c>
    /// and <c>| segno</c> gave the same measure before this change, and <c>fine |</c> was as
    /// late as <c>| fine</c>. A text at the piece's opening (bar 0, nothing before it) stays
    /// in bar 0.
    /// </para>
    /// </remarks>
    internal static int NavigationMarkMeasure(MusicMarkType navType, MeasureBuilder builder)
    {
        int measure = builder.CurrentMeasureIndex;
        bool sign = MusicMarkItem.PositionOf(navType) == MusicMarkPosition.Beginning;
        bool atTheBar = builder.CurrentDuration == Fraction.Zero;
        return atTheBar && !sign && measure > 0 ? measure - 1 : measure;
    }

    internal static MusicMarkType NavigationToMusicMark(NavigationMarkType t) => t switch
    {
        NavigationMarkType.Segno => MusicMarkType.Segno,
        NavigationMarkType.Coda => MusicMarkType.Coda,
        NavigationMarkType.Fine => MusicMarkType.Fine,
        NavigationMarkType.ToCoda => MusicMarkType.ToCoda,
        NavigationMarkType.DaCapo => MusicMarkType.DaCapo,
        NavigationMarkType.DaCapoAlFine => MusicMarkType.DaCapoAlFine,
        NavigationMarkType.DaCapoAlCoda => MusicMarkType.DaCapoAlCoda,
        NavigationMarkType.DalSegno => MusicMarkType.DalSegno,
        NavigationMarkType.DalSegnoAlFine => MusicMarkType.DalSegnoAlFine,
        NavigationMarkType.DalSegnoAlCoda => MusicMarkType.DalSegnoAlCoda,
        _ => MusicMarkType.Segno
    };

    /// <summary>True when <paramref name="node"/> sits inside a <c>score { … }</c>
    /// block — a per-score setting rather than a file-level one.</summary>
    private static bool IsInsideRenderDeclaration(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is RenderDeclarationSyntax)
                return true;
        return false;
    }

    /// <summary>
    /// Checks if a node is inside music content (phrase/section/variable body).
    /// Used by CollectDefinitions to distinguish top-level declarations from mid-music changes.
    /// </summary>
    // A directive in a part header (`part p { key bes major … }`) is a PER-PART default,
    // applied when that part is collected (GetPartDefaults), NOT a global one — otherwise it
    // would overwrite the file-level key for every part, including those that set none of
    // their own. The one spelling of the container list is Semantics.DeclarationScope.
    private static bool IsInsideMusicContent(SyntaxNode node)
        => Semantics.DeclarationScope.IsInsideMusicContent(node, partHeaderIsMusic: true);

    // (The six per-container IsInside* predicates that stood here — Tuplet, Parallel, Once,
    // Grace, Repeat, InlineVolta — were deleted in session 407. Nothing had called any of them
    // since the walk started asking IsInsideProcessedContainer below, which folds the same
    // question over the whole container set in one place.)

    /// <summary>
    /// Single source of truth for "this node is a flat music node the collector
    /// consumes directly". Container expressions (tuplet/repeat/grace/inline-volta/
    /// parallel/once) appear here too but travel as ONE wrapper node — their inner
    /// content is skipped via <see cref="IsInsideProcessedContainer"/>. Keeping the
    /// membership test in one place stops the per-walk whitelists from drifting
    /// apart (which silently dropped overrides, drum notes, clefs, etc.).
    /// </summary>
    internal static bool IsCollectableMusicNode(SyntaxNode node) =>
        node is NoteSyntax or DrumNoteSyntax or RestSyntax or ChordSyntax
            or ChordRepetitionSyntax or SlashNoteSyntax or BareDurationSyntax or ArpeggioSyntax
            or BarlineSyntax or BreakSyntax or TieSyntax or SlurSyntax or BeamMarkerSyntax
            or GraceExpressionSyntax or CueExpressionSyntax
            or TupletExpressionSyntax or RepeatExpressionSyntax
            or PercentRepeatSyntax or PercentMarkSyntax or BeatRepeatSyntax
            or ParallelExpressionSyntax or InlineVoltaSyntax or MusicMarkSyntax
            or NavigationMarkSyntax
            or OverrideDeclarationSyntax or RevertDeclarationSyntax or OnceModifierSyntax
            or ClefDeclarationSyntax or OctaveDirectiveSyntax or KeySignatureSyntax
            or TimeSignatureSyntax or TempoDeclarationSyntax or PartialDeclarationSyntax
            or InstrumentSwitchSyntax;

    /// <summary>
    /// Kind-level mirror of <see cref="IsCollectableMusicNode"/> for the lazy
    /// gather (<see cref="MusicSitesLazy"/>), where a type test would cost the
    /// red node the laziness exists to avoid. Exactly
    /// <see cref="IsMusicCandidateKind"/> minus the reference kind the gather
    /// call sites expand in place — kinds are 1:1 with red types (each Green
    /// class hard-codes its kind and <c>SyntaxNode.CreateRed</c> maps it back),
    /// so the two filters admit the same nodes. The net is
    /// MusicSitesEquivalenceTests' lazy fact, which asserts this equality on
    /// every site of every fixture book.
    /// </summary>
    internal static bool IsCollectableMusicKind(SyntaxKind kind)
        => kind != SyntaxKind.VariableReference && IsMusicCandidateKind(kind);

    /// <summary>
    /// True when a node lives inside a container expression that owns its own
    /// walk (tuplet/repeat/grace/inline-volta/parallel/once). Such nodes must be
    /// skipped by the outer walks so the wrapper is processed once, not flattened.
    /// ⚠️ No production caller since the gathers moved to <see cref="MusicSites"/>
    /// (which makes this skip structural) — kept internal as the REFERENCE
    /// SPELLING the equivalence net (MusicSitesEquivalenceTests) runs the old
    /// red walk with. Do not re-grow production callers.
    /// </summary>
    internal static bool IsInsideProcessedContainer(SyntaxNode node)
    {
        // ONE parent-chain walk for the whole family. Chaining the per-type IsInsideXxx
        // helpers re-walks the ancestor chain once per type (IsInside<T> starts over from
        // Parent each call), and these predicates run for every descendant the gather
        // loops visit — measured on grammar-tour's collect, the chained spelling read
        // ~+26% against one walk. The membership itself lives in IsProcessedContainer.
        for (var p = node.Parent; p != null; p = p.Parent)
            if (IsProcessedContainer(p, includeParallel: true))
                return true;
        return false;
    }

    /// <summary>
    /// <see cref="IsInsideProcessedContainer"/> minus the parallel test — the skip set for
    /// the per-voice flatten walks (<see cref="GatherVoiceMusicNodes"/> /
    /// <see cref="CollectMeasuresFromNode"/>), which deliberately let a <c>&lt;&lt; \\ &gt;&gt;</c>
    /// span's descendants through while every OTHER container still travels as one wrapper.
    /// Those two walks used to hand-roll this list, and both copies were missing the cue
    /// test: a whole-measure <c>cue { … }</c> in a sub-voice was walked twice — once as the
    /// region (cue-sized) and once flattened (full size) — so the duplicate rolled the
    /// measure and the piece gained a bar the exporter does not have.
    /// ⚠️ Like <see cref="IsInsideProcessedContainer"/>: no production caller
    /// since <see cref="MusicSites"/> — kept internal for the equivalence net.
    /// </summary>
    internal static bool IsInsideProcessedContainerExceptParallel(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (IsProcessedContainer(p, includeParallel: false))
                return true;
        return false;
    }

    /// <summary>
    /// The ONE membership list behind both walks above — a container expression that owns
    /// its own walk, so its descendants must not be flattened by an outer walk.
    /// </summary>
    internal static bool IsProcessedContainer(SyntaxNode p, bool includeParallel) =>
        p is TupletExpressionSyntax or RepeatExpressionSyntax or GraceExpressionSyntax
            or InlineVoltaSyntax or OnceModifierSyntax or ArpeggioSyntax or PercentRepeatSyntax or BeatRepeatSyntax
            // A cue REGION owns its body's walk (ProcessCueRegion), and the region is the
            // only thing that knows the notes are cue-sized. Letting the outer walk flatten
            // it drops the region silently: the notes still render, at FULL size, and the
            // only symptom is a font-size in the SVG.
            or CueExpressionSyntax
        || (includeParallel && p is ParallelExpressionSyntax);

    /// <summary>Kind-level mirror of <see cref="IsProcessedContainer"/>, for the
    /// green-tree gather (<see cref="MusicSites"/>) — a container's descendants
    /// are not walked into, which is exactly what the red walks' per-descendant
    /// ancestor guard used to skip. The two lists must track each other; kinds
    /// are 1:1 with the red types (each Green class hard-codes its kind, and
    /// <c>SyntaxNode.CreateRed</c> maps it back). The net is
    /// MusicSitesEquivalenceTests (walks every fixture book both ways) plus the
    /// cue double-walk regression the ancestor guard's own doc cites.</summary>
    private static bool IsProcessedContainerKind(SyntaxKind kind, bool includeParallel) => kind is
        SyntaxKind.TupletExpression or SyntaxKind.RepeatExpression or SyntaxKind.GraceExpression
            or SyntaxKind.InlineVolta or SyntaxKind.OnceModifier or SyntaxKind.Arpeggio
            or SyntaxKind.CueExpression or SyntaxKind.PercentRepeat or SyntaxKind.BeatRepeat
        || (includeParallel && kind is SyntaxKind.ParallelExpression);

    /// <summary>Kind-level mirror of <see cref="IsCollectableMusicNode"/> plus
    /// <see cref="SyntaxKind.VariableReference"/> (the gather call sites expand
    /// references in place), for <see cref="MusicSites"/>. Must track the type
    /// list; the callers keep their type tests as the authority, so an over-wide
    /// kind here yields a node the caller filters out (harmless), while a missing
    /// kind silently drops its nodes from the flat list — the net is
    /// MusicSitesEquivalenceTests plus the full snapshot suite.</summary>
    private static bool IsMusicCandidateKind(SyntaxKind kind) => kind is
        SyntaxKind.Note or SyntaxKind.DrumNote or SyntaxKind.Rest or SyntaxKind.Chord
            or SyntaxKind.ChordRepetition or SyntaxKind.SlashNote or SyntaxKind.BareDuration
            or SyntaxKind.Arpeggio
            or SyntaxKind.Barline or SyntaxKind.Break or SyntaxKind.Tie or SyntaxKind.Slur
            or SyntaxKind.BeamMarker
            or SyntaxKind.GraceExpression or SyntaxKind.CueExpression
            or SyntaxKind.TupletExpression or SyntaxKind.RepeatExpression
            or SyntaxKind.PercentRepeat or SyntaxKind.PercentMarkItem or SyntaxKind.BeatRepeat
            or SyntaxKind.ParallelExpression or SyntaxKind.InlineVolta or SyntaxKind.MusicMark
            or SyntaxKind.NavigationMark
            or SyntaxKind.OverrideDeclaration or SyntaxKind.RevertDeclaration
            or SyntaxKind.OnceModifier
            or SyntaxKind.ClefDeclaration or SyntaxKind.OctaveDirective or SyntaxKind.KeySignature
            or SyntaxKind.TimeSignature or SyntaxKind.TempoDeclaration
            or SyntaxKind.PartialDeclaration
            or SyntaxKind.InstrumentSwitch
            or SyntaxKind.VariableReference;

    /// <summary>
    /// The music gather's node source: every candidate node (collectable kinds
    /// plus variable references) under <paramref name="container"/>, in the same
    /// pre-order the former <c>DescendantNodes() + IsInsideProcessedContainer*</c>
    /// spelling visited them — spelled as a green walk
    /// (<see cref="SyntaxNode.GreenSites"/>) that materializes a red node only
    /// per candidate, and turns the
    /// per-descendant ancestor guard into a structural decision: a processed
    /// container's subtree is simply not walked into.
    /// <paramref name="includeParallel"/> mirrors the guard's parameter — the
    /// per-voice walks (false) flatten a <c>&lt;&lt; \\ &gt;&gt;</c> span's
    /// descendants while every other container still travels as one wrapper.
    /// </summary>
    /// <remarks>
    /// WHY (session 152→153, red-creation counters in HANDOFF §1): after the
    /// defs walk went green, this gather was the keystroke path's last
    /// whole-tree RED walk — materializing every red wrapper (tokens included)
    /// and running an O(depth) Parent-chain guard per descendant, just to build
    /// the flat list. The green walk visits the same green node set in the same
    /// order and pays a red spine only per collected node.
    /// ⚠️ THE GATHER STOPS AT ITS CONTAINER. The old guard's parent-chain walk extended
    /// ABOVE it, so a container standing inside a processed container yielded NOTHING,
    /// and an ancestor pre-check kept that boundary until 2026-09-30. It was a defect,
    /// not a rule: the processed container is the one walking its own body, and a
    /// <c>voice { } { }</c> in a repeat's body gathered no note for either voice — a
    /// percent repeat around a voice span drew its first bar empty
    /// (LilySharp-Omr docs/repro/percent-around-voice.lys).
    /// </remarks>
    internal static IEnumerable<SyntaxNode> MusicSites(SyntaxNode container, bool includeParallel)
        => container.GreenSites(MusicSiteRule(includeParallel));

    /// <summary>True when <paramref name="container"/> stands inside a processed container —
    /// the one case ProcessMusicContainer keeps off its resumable (lazy) gather.</summary>
    private static bool IsUnderProcessedContainer(SyntaxNode container, bool includeParallel)
    {
        for (var p = container.Parent; p != null; p = p.Parent)
            if (IsProcessedContainer(p, includeParallel))
                return true;
        return false;
    }

    private static readonly GreenSiteRule s_musicSiteRuleParallelWrapped = static g => (
        IsMusicCandidate(g), !IsProcessedContainerKind(g.Kind, includeParallel: true));
    private static readonly GreenSiteRule s_musicSiteRuleParallelFlattened = static g => (
        IsMusicCandidate(g), !IsProcessedContainerKind(g.Kind, includeParallel: false));
    /// <summary>The form-less file's music walk: the wrapped rule, kept out of the rows' tracks.</summary>
    private static readonly GreenSiteRule s_formlessMusicSiteRule = static g => (
        IsMusicCandidate(g), !IsProcessedContainerKind(g.Kind, includeParallel: true)
            && g.Kind is not (SyntaxKind.ChordPartBlock or SyntaxKind.LyricsBlock));

    /// <summary>A candidate kind, less a chord's drum member (<c>&lt;bd hh&gt;</c>): the walk goes
    /// into a chord for the marks on it, and its drums are the chord's, not notes of their own
    /// (<see cref="Syntax.InternalSyntax.DrumNoteGreen.IsChordMember"/>).</summary>
    internal static bool IsMusicCandidate(Syntax.InternalSyntax.GreenNode g)
        => IsMusicCandidateKind(g.Kind) && g is not Syntax.InternalSyntax.DrumNoteGreen { IsChordMember: true };

    /// <summary>The music gather's green-walk rule — collect every candidate kind, walk into
    /// everything but a processed container — the one rule both spellings of the gather and
    /// the resumed collect's seek (<see cref="MusicSiteList.TrySeek"/>) walk by.</summary>
    internal static GreenSiteRule MusicSiteRule(bool includeParallel)
        => includeParallel ? s_musicSiteRuleParallelWrapped : s_musicSiteRuleParallelFlattened;

    /// <summary>
    /// The production music gather: the same candidate set, order and container
    /// boundary as <see cref="MusicSites"/>, but each site is handed out as a
    /// red-free <see cref="GreenSite"/> (green + position + lazy spine). A red
    /// node is created only where a site is CONSUMED — ProcessMusicNode, the
    /// attached-mark peek, variable-reference expansion — so a keystroke walk
    /// that adopts a prefix and splices a tail materializes only the edit
    /// window's nodes (HANDOFF's retired ▶ ⒭ (the incremental workstream, NOT §2 F ⒭) ⑵′ latter half: the flat list's adopted
    /// reds were the keystroke path's last whole-book red creation).
    /// </summary>
    /// <remarks>
    /// ⚠️ <see cref="MusicSites"/> (the red-yielding spelling) has no
    /// production caller left — it stays internal as the equivalence net's
    /// second oracle (MusicSitesEquivalenceTests pins lazy sites ≡ MusicSites
    /// ≡ the old red walk, positions included). Do not re-grow production
    /// callers of the red spelling.
    /// </remarks>
    internal static IEnumerable<GreenSite> MusicSitesLazy(SyntaxNode container, bool includeParallel)
        => container.GreenSitesLazy(MusicSiteRule(includeParallel));

    /// <summary>
    /// Collects dynamic markings from note/chord modifiers.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: dynamic-engraver.cc:36-61 Dynamic_engraver::listen_dynamic
    /// </remarks>
    /// <param name="node">The note, chord, rest or group that carries the marks.</param>
    /// <param name="measureIndex">Its bar.</param>
    /// <param name="itemIndex">Its item in its voice's bar.</param>
    /// <param name="moment">Its moment from the bar's start — stamped on the level
    /// (<see cref="DynamicItem.Moment"/>) and on the hairpin's start
    /// (<see cref="MusicMarkItem.AnchorTiming"/>, as a stop's is by <c>CollectArticulations</c>):
    /// what <c>HairpinEngraver.DetectHairpins</c> compares two voices' places by.</param>
    private void CollectDynamics(SyntaxNode node, int measureIndex, int itemIndex, Fraction moment)
    {
        // In grace time a dynamic LEVEL rides (session 916, GraceBodySupport.IsCarriedDynamic,
        // the predicate LYS4020 reads too): DynamicEngraver stands it on the grace column. So
        // does a hairpin START (session 918, IsCarriedHairpinStart): the wedge opens on the
        // grace column, which HairpinEngraver reads off the mark's item index.
        bool graceTime = _v.GraceDepth > 0;
        // Under a % sign nothing that rides a note is collected — see _v.PercentCoveredDepth.
        if (_v.PercentCoveredDepth > 0)
            return;
        var articulations = ArticulationsOf(node);
        bool levelTaken = false;

        foreach (var articulation in articulations)
        {
            if (graceTime && !Semantics.GraceBodySupport.IsCarriedDynamic(articulation)
                && !Semantics.GraceBodySupport.IsCarriedHairpinStart(articulation))
                continue;
            if (articulation is DynamicSyntax dynamicSyntax)
            {
                var level = dynamicSyntax.Level;
                if (level != DynamicLevel.None)
                {
                    // ONE dynamic a note: a second (`c4@f@sfz`) is not engraved, as LilyPond
                    // keeps the first absolute-dynamic-event of a timestep and discards the
                    // rest ("conflict with event" / "discarding event"). Until 2026-09-26 the
                    // page stacked both, a picture LilyPond cannot make (Lab
                    // probes/complex-lys/05). DoubleDynamicValidator (LYS4022) says so at the
                    // dropped one. Owner's decision, session 645 — the rehearsal mark's
                    // LYS4021 rule, for dynamics.
                    // LILYPOND-REF: lily/dynamic-engraver.cc:66-70 Dynamic_engraver::listen_absolute_dynamic —
                    //   assign_event_once (script_event_, ev);
                    // LILYPOND-REF: lily/stream-event.cc:103-117 warn_reassign_event_ptr.
                    if (levelTaken)
                        continue;
                    levelTaken = true;
                    _dynamics.Add(new DynamicItem(level, measureIndex, itemIndex, dynamicSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        // A niente is printed as a word (a TextScript, which \dynamicUp does
                        // not move) or stands as its hairpin's circle: the written side only.
                        IsAbove = level == DynamicLevel.Niente
                            ? dynamicSyntax.ForcedAbove == true
                            : DynamicSideAbove(dynamicSyntax.ForcedAbove),
                        WrittenAbove = dynamicSyntax.ForcedAbove,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        Moment = moment,
                        IsSubito = dynamicSyntax.IsSubito,
                        // (A niente is a word or its hairpin's circle: no parentheses, LYS4076.)
                        IsEditorial = dynamicSyntax.IsEditorial && level != DynamicLevel.Niente,
                    });
                }
                else
                {
                    // @cresc, @decresc, @dim — parsed as DynamicSyntax but Level=None.
                    // Collect as MusicMark for hairpin detection, WITH the host item's
                    // index: the wedge starts at the mark's own moment (LilyPond's \<
                    // is a post-event of its note), not at the measure head — and a
                    // dynamic at that same moment is the START text, never the
                    // terminator. Until 2026-08-07 the index was dropped, so a
                    // mid-measure "c\f\> ..." started its wedge at the measure's
                    // first column and ended it on its own f.
                    var markName = dynamicSyntax.DynamicToken.Text;
                    var markType = MusicMarkItem.ParseMarkName(markName);
                    if (markType != null)
                    {
                        _musicMarks.Add(new MusicMarkItem(markType.Value, measureIndex,
                            dynamicSyntax.SourceStart, itemIndex, moment)
                        {
                            StaffIndex = _v.Cursor.StaffIndex,
                            // The hairpin is its voice's (HairpinItem.VoiceIndex). Until session
                            // 1238 the start carried none — its stop (@!cresc) did — and every
                            // hairpin was read on the staff's first voice.
                            VoiceIndex = _v.Cursor.VoiceIndex,
                            HairpinAbove = DynamicSideAbove(dynamicSyntax.ForcedAbove),
                            HairpinWritten = dynamicSyntax.ForcedAbove,
                        });
                    }
                }
            }
        }
    }

    /// <summary>
    /// The side a dynamic or a hairpin of the staff being collected stands on: the written one
    /// (<c>.up</c> / <c>.down</c>), else the staff's (<see cref="_staffDynamicsUp"/>) — as the
    /// walk records it. The side it is DRAWN on is its line's, settled once the whole score is
    /// gathered (<see cref="DynamicLineSides.Resolve"/>, where the score's content is captured):
    /// a mark that writes none follows the line a written one gave a direction.
    /// </summary>
    /// <remarks>Read by a dynamic LEVEL and by a hairpin's start alike
    /// (docs/dynamics-above-lyrics-design.md §5, steps 2 and 3).</remarks>
    private bool DynamicSideAbove(bool? written) => written ?? _staffDynamicsUp;

    /// <summary>
    /// Checks if a chord has an @arpeggio articulation.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/arpeggio.cc - arpeggio marking
    /// </remarks>
    private static bool HasArpeggioArticulation(SyntaxNode node)
    {
        var articulations = ArticulationsOf(node);

        foreach (var art in articulations)
        {
            if (art is ArticulationSyntax artSyntax &&
                artSyntax.Name == "arpeggio")
                return true;
            // @arpeggio(cross) is the wavy line too — its own chord's part of it — and so are
            // the arrowed @arpeggio(up) / (down) (owner-approved 2026-11-13); the bracket
            // spellings are the callers' arpBracket (IsArpeggioBracket).
            if (art is MusicMarkSyntax mark
                && Semantics.AnnotationValues.ArpeggioWords(mark) is { Bracket: false })
                return true;
        }
        return false;
    }

    /// <summary>
    /// The arrow head the note's or chord's arpeggio is written with — <c>@arpeggio(up)</c> +1,
    /// <c>@arpeggio(down)</c> −1, also beside <c>cross</c> — or 0 (owner-approved 2026-11-13,
    /// grammar evaluation 3; <see cref="Semantics.AnnotationValues.ArpeggioArrow"/>).
    /// </summary>
    private static int ArpeggioArrowOf(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is MusicMarkSyntax mark && Semantics.AnnotationValues.ArpeggioArrow(mark) is not 0 and var arrow)
                return arrow;
        return 0;
    }

    /// <summary>
    /// Whether the note or chord writes <c>@arpeggio(cross)</c> / <c>@arpeggio(cross bracket)</c>
    /// — and which: the line that runs on to the staff below (owner's decision 2026-11-12).
    /// </summary>
    private static Model.SpanArpeggioPart CrossArpeggioOf(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is MusicMarkSyntax mark
                && Semantics.AnnotationValues.ArpeggioWords(mark) is { Cross: true } words)
                return words.Bracket ? Model.SpanArpeggioPart.Bracket : Model.SpanArpeggioPart.Wiggle;
        return Model.SpanArpeggioPart.None;
    }

    /// <summary>
    /// Checks if a note/chord has an explicit @courtesy annotation.
    /// </summary>
    private static bool HasCourtesyAnnotation(SyntaxNode node)
    {
        var articulations = ArticulationsOf(node);

        foreach (var art in articulations)
        {
            if (art is ArticulationSyntax artSyntax &&
                artSyntax.Type == ArticulationType.None &&
                artSyntax.Name.Equals("courtesy", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Detects whether a note carries a <c>@laissezVibrer</c> articulation.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/laissez-vibrer-engraver.cc — l.v. tie attachment.</remarks>
    private static bool HasLaissezVibrerAnnotation(SyntaxNode node)
        => HasNamedArticulation(node, "laissezVibrer");

    /// <summary>
    /// The forced curve side (<c>.up</c>/<c>.down</c>) of a node's
    /// <c>@laissezVibrer</c> annotation, or null when absent or automatic.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/laissez-vibrer-engraver.cc:99-103 acknowledge_note_head
    /// — the l.v. event's direction is copied onto the LaissezVibrerTie.</remarks>
    private static bool? LaissezVibrerUpOf(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is ArticulationSyntax { Type: ArticulationType.None } a
                && a.Name.Equals("laissezVibrer", StringComparison.Ordinal))
                return a.ForcedAbove;
        return null;
    }

    /// <summary>
    /// Detects whether a note carries a <c>@repeatTie</c> articulation.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/repeat-tie-engraver.cc — repeat-tie attachment.</remarks>
    private static bool HasRepeatTieAnnotation(SyntaxNode node)
        => HasNamedArticulation(node, "repeatTie");

    /// <summary>
    /// The forced curve side (<c>.up</c>/<c>.down</c>) of a node's
    /// <c>@repeatTie</c> annotation, or null when absent or automatic.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/laissez-vibrer-engraver.cc:99-103 acknowledge_note_head
    /// — the event's direction is copied onto the tie; Repeat_tie_engraver inherits the
    /// path (repeat-tie-engraver.cc:27-33).</remarks>
    private static bool? RepeatTieUpOf(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is ArticulationSyntax { Type: ArticulationType.None } a
                && a.Name.Equals("repeatTie", StringComparison.Ordinal))
                return a.ForcedAbove;
        return null;
    }

    /// <summary>
    /// The source offset of the <c>@</c> that wrote a named annotation on this node, or
    /// <see cref="MusicItem.NoSourcePosition"/> when it is not there — the address the
    /// half-tie that annotation draws names.
    /// </summary>
    /// <remarks>
    /// ⚠️ The node's own <c>SourceStart</c> is the NOTE, which is what the head cites; the
    /// two are never equal, and a bow drawn by an annotation has to cite the annotation —
    /// the rule the reader set for the <c>~</c> of a tie and the <c>( )</c> of a slur.
    /// Only <c>@laissezVibrer</c> and <c>@repeatTie</c> ask: every other annotation draws
    /// ink of its own, which already carries its address through the articulation
    /// side-tables rather than through the note item.
    /// </remarks>
    private static int NamedArticulationSourceOf(SyntaxNode node, string name)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is ArticulationSyntax { Type: ArticulationType.None } a
                && a.Name.Equals(name, StringComparison.Ordinal))
                return a.SourceStart;
        return MusicItem.NoSourcePosition;
    }

    /// <summary>The explicit tab string number from a <c>\N</c> annotation on a
    /// note/chord, or null for automatic string selection.</summary>
    private static int? ExtractStringNumber(SyntaxNode node)
    {
        var articulations = ArticulationsOf(node);
        foreach (var art in articulations)
            if (art is StringNumberAnnotationSyntax s)
                return s.StringNumber;
        return null;
    }

    /// <summary>Absolute MIDI number from a diatonic step (0=C..6=B), alteration and octave.</summary>
    private static int PitchToMidi(int step, int alter, int octave)
        => RelativeOctave.StepToMidi(((step % 7) + 7) % 7, alter, octave);

    /// <summary>The post-event articulations attached to a note or chord (empty for
    /// anything else). The single source for the former five-copy node switch.</summary>
    /// <remarks>
    /// ⚠️ The return type is <see cref="ChildNodeList"/>, NOT the interface, and the last arm
    /// is that type's empty default rather than <c>Enumerable.Empty</c>: one interface-typed
    /// arm would put the whole switch back on the interface, and the nine <c>foreach</c>es
    /// that read this funnel would box again. MEASURED (session 445): this funnel is read
    /// 3,223 times a keystroke from <c>HasNamedArticulation</c> alone.
    /// </remarks>
    private static ChildNodeList ArticulationsOf(SyntaxNode node) => node switch
    {
        NoteSyntax note => note.Articulations,
        ChordSyntax chord => chord.Articulations,
        ChordRepetitionSyntax rep => rep.Articulations,
        SlashNoteSyntax slash => slash.Articulations,
        BareDurationSyntax bare => bare.Articulations,
        DrumNoteSyntax drum => drum.Articulations,
        ArpeggioSyntax arpeggio => arpeggio.Articulations,
        // A bare << >> member (<< c@accent e\3 g >>) carries its own post-events, read
        // through the same funnel as a note's since 2026-09-07; a chord member's pitches
        // are read by CreateChordItem, so no other caller hands a PitchSyntax in here.
        PitchSyntax pitch => pitch.Articulations,
        // A rest carries post-events too (r2\p) — this arm was missing, so
        // CollectDynamics saw an empty list for every rest and r@p dropped the
        // p silently while the fermata path (its own switch in Annotations.cs)
        // kept working. LILYPOND-REF: lily/parser.yy — post-events attach to
        // rests; regression dynamics-rest-positioning.ly is the pin.
        RestSyntax rest => rest.Articulations,
        _ => default
    };

    /// <summary>Notehead style from a <c>@notehead(style)</c> annotation on the
    /// note/chord, or Default. LILYPOND-REF: NoteHead style property.</summary>
    /// <remarks>
    /// The FIRST notehead annotation decides, whether or not it names a style Lily#
    /// draws — the string form returned Default from inside its match arm, so a second
    /// annotation behind an unrecognised one never got a turn, and that is kept.
    /// </remarks>
    private static NoteheadStyle ExtractNoteheadStyle(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
        {
            if (art is MusicMarkSyntax mark
                && mark.Name.Equals("notehead", StringComparison.Ordinal)
                && mark.HasArgumentList)
                return StyleOf(mark);
        }
        // A run of a head style it stands in and did not open (`c8@notehead(cross) d e f@!notehead`,
        // owner's decision 2026-11-15): the opening's style, read as if written on this note. Its
        // own @notehead, above, wins. LILYSHARP-OWN (Semantics.ArticulationRuns).
        return Semantics.ArticulationRuns.CoveringNotehead(node) is { } run ? StyleOf(run) : NoteheadStyle.Default;

        static NoteheadStyle StyleOf(MusicMarkSyntax mark) => Semantics.AnnotationValues.Notehead(mark) switch
        {
            "x" or "cross" => NoteheadStyle.Cross,
            "diamond" => NoteheadStyle.Diamond,
            "triangle" => NoteheadStyle.Triangle,
            "slash" => NoteheadStyle.Slash,
            "xcircle" => NoteheadStyle.XCircle,
            _ => NoteheadStyle.Default,
        };
    }

    // Case-sensitive: the name is its one canonical spelling (owner's decision 2026-09-27).
    private static bool HasNamedArticulation(SyntaxNode node, string name)
    {
        var articulations = ArticulationsOf(node);

        foreach (var art in articulations)
        {
            if (art is ArticulationSyntax artSyntax &&
                artSyntax.Type == ArticulationType.None &&
                artSyntax.Name.Equals(name, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Forced stem direction from a <c>@stemUp</c> / <c>@stemDown</c> annotation:
    /// <c>true</c> = up, <c>false</c> = down, <c>null</c> = automatic (from staff
    /// position). Feeds <see cref="NoteItem.ForcedStemUp"/> — the writer's WISH, which
    /// LilyPond keeps apart from the derived direction and which the beam then reads
    /// (see that property; a beam with a forced stem in it stops using the
    /// farthest-head rule and the forced stem keeps its own side).
    /// </summary>
    private static bool? GetStemDirectionOverride(SyntaxNode node)
    {
        if (HasNamedArticulation(node, "stemUp")) return true;
        if (HasNamedArticulation(node, "stemDown")) return false;
        return null;
    }

    /// <summary>
    /// Extracts a finger number from a single pitch's articulations (used for
    /// per-pitch fingerings inside chord brackets).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/fingering-engraver.cc — finger event on chord pitch.</remarks>
    private static int? ExtractPitchFingering(PitchSyntax pitch)
    {
        foreach (var art in pitch.Articulations)
            if (art is MusicMarkSyntax markSyntax
                && Semantics.AnnotationValues.Finger(markSyntax) is { } finger)
                return finger;
        return null;
    }

    /// <summary>
    /// Extracts the finger number from a note's articulations, looking for
    /// <c>@finger.N</c> compound music marks.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/fingering-engraver.cc — finger event handling.
    /// Returns null when no fingering is attached.
    /// </remarks>
    private static int? ExtractFingering(SyntaxNode node)
    {
        foreach (var art in ArticulationsOf(node))
            if (art is MusicMarkSyntax markSyntax
                && Semantics.AnnotationValues.Finger(markSyntax) is { } finger)
                return finger;
        return null;
    }

    /// <summary>
    /// Checks if a note or chord has a @glissando (or the short alias @gliss)
    /// articulation.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/scheme-engravers.scm - Glissando_engraver::listen_glissando
    /// — LilyPond's user-facing command is the full word \glissando.
    /// </remarks>
    private static bool HasGlissandoArticulation(SyntaxNode node)
    {
        var articulations = ArticulationsOf(node);

        foreach (var art in articulations)
        {
            if (art is ArticulationSyntax artSyntax &&
                artSyntax.Name is "glissando" or "slide")
                return true;
        }
        return false;
    }

    /// <summary>
    /// Processes a <c>repeat tremolo</c>. A repeat of any other word is refused by the parser
    /// (an unknown repeat type) and drawn as its body once; a percent repeat is
    /// <see cref="ProcessPercentRepeat"/>.
    /// </summary>
    private async ValueTask ProcessRepeatExpression(RepeatExpressionSyntax repeat, MeasureBuilder builder)
    {
        string type = repeat.RepeatType.Text;
        int count = int.TryParse(repeat.Count.Text, out int c) ? c : 2;

        // Expand phrase references in the body ONCE. The per-item dispatcher
        // ignores VariableReferenceSyntax, so `repeat tremolo 8 { ground }`
        // previously produced NOTHING, silently. ExpandVariable also inserts
        // the phrase-boundary reset marker; honour it like the main loop does
        // (each reference evaluates in the default frame). The body items are reds
        // already (a repeat body is always live), so the sites wrap them preset.
        // Lent, and given back at the end of this method (see RentRepeatBody).
        var bodyNodes = RentRepeatBody();
        foreach (var item in repeat.Body.Items)
        {
            if (item is VariableReferenceSyntax varRef)
                ExpandVariable(varRef.Name.Text, varRef.OctaveOffset, bodyNodes, varRef);
            else
                bodyNodes.Add(new GreenSite(item));
        }

        // Route through the shared sequence walker so ties/slurs/beams inside a
        // repeat body get the one-node marker lookahead (a manual per-item loop
        // here previously dropped them — e.g. `repeat volta 2 { c4( d e f) }`).
        ValueTask ProcessBodyOnce() => ProcessMusicNodeSequence(bodyNodes, builder);

        // Every pass beyond the first re-emits the whole body, and passes nest
        // (a repeat inside a repeat multiplies) — the expansion budget charges
        // each EXTRA pass by the body's size so `repeat tremolo 2000000 { c4 d }`
        // truncates instead of hanging the per-keystroke collect. The first pass
        // is the written music and stays free (a budget already spent by an
        // enclosing construct still plays the body once, like a plain block).
        int passCost = Math.Max(1, bodyNodes.Count);

        // A tie or slur written last on a body note is the next item of the body, not a
        // note: `repeat tremolo 3 { g''16 b'16~ }` is still a two-note tremolo whose b' ties
        // out (OMR REQUESTS #8, 2026-10-24 — counting the `~` unfolded it into six beamed
        // sixteenths and tied the first b' to the next pass's g''). The walk below still
        // reads the markers with the note before them.
        var tremoloNotes = type == "tremolo"
            ? bodyNodes.Where(b => b.Node is not (TieSyntax or SlurSyntax)).ToList()
            : bodyNodes;

        if (type == "tremolo" && tremoloNotes.Count == 2
            && tremoloNotes.All(b => b.Node is NoteSyntax or ChordSyntax or ChordRepetitionSyntax
                or SlashNoteSyntax or BareDurationSyntax)
            && TremoloPairShape(count, tremoloNotes[0].Node, tremoloNotes[1].Node) is { } pairShape)
        {
            // Two-note (chord) tremolo: both notes are WRITTEN with the
            // pair's total duration, sound half of it each, and are joined
            // by the subdivision's beams between the stems.
            // LILYPOND-REF: lily/chord-tremolo-engraver.cc.
            _v.TremoloPairShape = pairShape;
            _v.TremoloPairFirst = true;
            await ProcessBodyOnce();
            _v.TremoloPairShape = null;
        }
        else if (type == "tremolo" && tremoloNotes.Count == 1
            && tremoloNotes[0].Node is NoteSyntax or ChordSyntax or ChordRepetitionSyntax
                or SlashNoteSyntax or BareDurationSyntax
            && TremoloTotalIsPrintable(count, tremoloNotes[0].Node))
        {
            // LILYPOND-REF: lily/chord-tremolo-engraver.cc +
            // lily/stem-tremolo.cc — `\repeat tremolo 8 { c32 }` engraves ONE
            // quarter note whose stem carries the 32nd's three slashes (the
            // same drawing as the c4:32 suffix); the repetition is aural.
            _v.TremoloRepeatCount = count;
            await ProcessBodyOnce();
            _v.TremoloRepeatCount = 1;
        }
        else
        {
            // A tremolo whose total will not print as one note: the body is drawn count
            // times. A repeat of an unknown word (refused by the parser) is drawn once — the
            // bars as written, nothing invented.
            // ⚠️ EVERY COPY IS THE SAME MUSIC, so each pass re-opens the relative frame
            // where the repeat OPENED it rather than continuing from what the last copy
            // left. That is the reading LilyPond gives a repeat too — \relative resolves the
            // chain once and copies the RESULT, so its copies are identical. Without this a
            // body like `{ g''8 a }` printed its copies a rising octave apart (SVG notehead
            // y = 28.7 / 21.7 / 14.7 / 7.7, measured), because `''` counts from the nearest
            // g and the nearest g was the previous copy's.
            // ⚠️ The duration default is part of the frame for the same reason: the second
            // copy of `{ c4 d }` is two quarters, not whatever the last note left behind.
            var frame = new OctaveSnapshot(_v.Octave.CurrentOctave, _v.Octave.LastPitchName);
            var (frameDuration, frameDots) = (_v.DefaultDuration, _v.DefaultDots);
            int passes = type == "tremolo" ? count : 1;
            for (int i = 0; i < passes; i++)
            {
                if (i > 0)
                {
                    if (!ChargeExpansion(passCost, repeat.SourceStart))
                        break;
                    _v.Octave.CurrentOctave = frame.Octave;
                    _v.Octave.LastPitchName = frame.PitchName;
                    (_v.DefaultDuration, _v.DefaultDots) = (frameDuration, frameDots);
                }
                await ProcessBodyOnce();
            }
        }
        GiveRepeatBody(bodyNodes);
    }

    /// <summary>
    /// Processes a percent repeat: the bars written once, then each mark as one repetition —
    /// spacers of the body's length carrying the sign (docs/percent-repeat-design.md).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/percent-repeat-engraver.cc - percent repeat handling
    /// LILYPOND-REF: lily/percent-repeat-iterator.cc - type determination
    /// <para>
    /// The bar lines are the source's own: the one closing the body and those between the
    /// marks are walked as written, so a repetition of N bars is N bars between two of them.
    /// </para>
    /// </remarks>
    private ValueTask ProcessPercentRepeat(PercentRepeatSyntax repeat, MeasureBuilder builder)
    {
        var bodyEndBar = repeat.BodyEndBar;
        // What follows the body: its marks, the bar lines between them, a line break beside one.
        var afterBody = repeat.ChildNodes().SkipWhile(c => c.Position != bodyEndBar.Position).Skip(1);
        return ProcessPercentRun(repeat.BodyItems, bodyEndBar, afterBody, builder);
    }

    /// <summary>
    /// Processes a beat repeat, <c>{ … } % % %</c>: the figure once, then each mark as one
    /// repetition — a spacer of the figure's length carrying LilyPond's beat slash
    /// (docs/percent-repeat-design.md §5; owner's decision 2026-11-19).
    /// </summary>
    /// <remarks>
    /// The same walk as a percent repeat of bars (<see cref="ProcessPercentRun"/>): a body
    /// shorter than a bar is the shape that takes the RepeatSlash there, and no bar line
    /// closes it.
    /// LILYPOND-REF: lily/percent-repeat-iterator.cc:86-99 next_element — a body that is
    ///   neither one measure nor two takes the repeat slash.
    /// </remarks>
    private ValueTask ProcessBeatRepeat(BeatRepeatSyntax beat, MeasureBuilder builder) =>
        ProcessPercentRun(beat.Figure.Items, null, beat.Marks, builder);

    /// <summary>The walk a percent repeat of bars and a beat repeat share: the body once (with
    /// the bar line closing it, when it has one), then what follows it — each mark a
    /// repetition, anything else walked as written.</summary>
    private async ValueTask ProcessPercentRun(IEnumerable<SyntaxNode> bodyItems, BarlineSyntax? bodyEndBar,
        IEnumerable<SyntaxNode> afterBody, MeasureBuilder builder)
    {
        // The body's phrase references expanded once, as a repeat body's were (see
        // ProcessRepeatExpression), and the bar line closing it walked with it.
        var bodyNodes = RentRepeatBody();
        foreach (var item in bodyItems)
        {
            if (item is VariableReferenceSyntax varRef)
                ExpandVariable(varRef.Name.Text, varRef.OctaveOffset, bodyNodes, varRef);
            else
                bodyNodes.Add(new GreenSite(item));
        }
        async ValueTask ProcessBodyOnce()
        {
            if (bodyEndBar == null)
            {
                await ProcessMusicNodeSequence(bodyNodes, builder);
                return;
            }
            bodyNodes.Add(new GreenSite(bodyEndBar));
            await ProcessMusicNodeSequence(bodyNodes, builder);
            bodyNodes.RemoveAt(bodyNodes.Count - 1);
        }
        int passCost = Math.Max(1, bodyNodes.Count);

        // First iteration: process body normally. The count below is in BARS
        // (LogicalMeasureIndex), not model measures: a bar the written play breaks
        // across a line is two measures and one bar, and the repetition must be as
        // long as the body, not as long as its measure list.
        int startMeasure = builder.LogicalMeasureIndex;
        // …and measure the body's LENGTH while doing it, because that — not the number
        // of measure objects it happened to produce — is what chooses the sign.
        // LILYPOND-REF: lily/percent-repeat-iterator.cc:75-92 next_element — the test is
        //   `body_length_.main_part_ == mlen` / `== mlen * 2`, against the CONTEXT's
        //   measure_length; the iterator never counts bars.
        // ⚠️ COUNTING BARS INSTEAD IS WRONG AND WAS MEASURED WRONG (2026-08-28): the
        // builder's completed-measure count depends on where the body's barlines fall,
        // so a one-measure body can leave the count at 1 or at 2 depending on whether
        // it ends on a `|`. The length does not care.
        var meterAtBody = builder.CurrentMeasureLength;
        var openAtStart = builder.CurrentDuration;
        // The running note value AS THE BODY OPENS, kept because the slash count is read
        // from the body's written durations and the first of them may inherit it
        // (a body `c16 d e f` writes the value once). Captured BEFORE the
        // first pass, which advances it.
        var defaultAtBody = _v.DefaultDuration.Dotted(_v.DefaultDots);
        // …and the relative frame, for a mark that is written out (below).
        var frameAtBody = new OctaveSnapshot(_v.Octave.CurrentOctave, _v.Octave.LastPitchName);
        var (frameDuration, frameDots) = (_v.DefaultDuration, _v.DefaultDots);
        await ProcessBodyOnce();
        int bodyMeasureCount = builder.LogicalMeasureIndex - startMeasure;
        var bodyLength = builder.CurrentDuration - openAtStart;
        for (int m = 0; m < bodyMeasureCount; m++)
            bodyLength += meterAtBody;
        // A two-measure body takes the DOUBLE sign; one measure takes the single one;
        // EVERYTHING ELSE takes a repeat slash carrying the body's whole length.
        // ⚠️ THAT LAST BRANCH USED TO BE CUT IN THREE. Below one measure it emitted the
        // slash; at three or more whole measures it marked each repeated measure with a
        // percent and MeasureValidator warned (LYS2014) that the picture could not say
        // what the music was. LilyPond's iterator has no such cut — two equality tests
        // and one else — and what it engraves for a body of three or of eight whole
        // measures is ONE slash in the repetition's first measure with every later
        // measure blank (measured on 2.26.0: scratch/p282/wholebody3.ly, wholebody8.ly).
        // The per-measure percent was Lily#'s invention, the warning was the confession
        // of it, and both are gone.
        // LILYPOND-REF: lily/percent-repeat-iterator.cc:86-99 next_element.
        var bodyShape = PercentRepeatShape.Classify(bodyLength, meterAtBody);
        bool isDoubleBody = bodyShape == PercentBodyShape.Double;
        // THREE OR MORE WHOLE BARS take the multi-bar sign, not LilyPond's slash: the sign at the
        // middle of the bars, min(N, 4) slashes, the count above (PercentRepeatItem.Bars —
        // LILYSHARP-OWN, owner's decision 2026-10-14, session 905). Whole bars: the body opens
        // on a bar line and closes on one, every bar the meter's length.
        int multiBars = bodyShape == PercentBodyShape.RepeatSlash
            && bodyMeasureCount >= 3
            && openAtStart == Fraction.Zero && builder.CurrentDuration == Fraction.Zero
            && bodyLength == meterAtBody * new Fraction(bodyMeasureCount, 1)
                ? bodyMeasureCount : 0;
        bool isBeatSlashBody = bodyShape == PercentBodyShape.RepeatSlash && multiBars == 0;
        // LilyPond decides the count ONCE, from the body's written durations, and the
        // count then chooses the grob as well as the number of slashes.
        // LILYPOND-REF: scm/music-functions.scm:378-390 calc-repeat-slash-count.
        int slashCount = isBeatSlashBody
            ? CalcRepeatSlashCount(bodyNodes, defaultAtBody)
            : 0;

        // A REPETITION IS WRITTEN AS SPACERS, never as the body again — LilyPond's
        // iterator hands the context ONE event in place of the music, so a repeated
        // measure holds no notes at all and is spaced as an empty bar.
        // LILYPOND-REF: lily/percent-repeat-iterator.cc:75-111 Percent_repeat_iterator::next_element
        //   — every iteration after the first reports a Percent / DoublePercent /
        //   RepeatSlash event and NOT the body's music.
        // ⚠️ RE-WALKING THE BODY AND HIDING IT SPACES IT WRONG, which is what Lily# did
        // for the two measure-wide signs until session 332: the hidden notes' springs
        // stayed in the measure, so a repeated bar was as wide as the music underneath it.
        // Measured on 2.26.0 (scratch/p332/t7): `\repeat percent 4 { g,4 a, b, c }` gives
        // LilyPond bars of 5.51 ss for the repetitions and Lily# gave 13.11 — and 5.51 is
        // EXACTLY what LilyPond gives a bar holding nothing but `s1` (probe pc5), which is
        // the check that says a repeated bar is an empty bar and not a bar of its own kind.
        // The engraved consequence is system breaking: LilyPond fitted eight such bars on
        // one system where Lily# needed three (probe pc2), which is the shape of the 27
        // books in HANDOFF §2 T7's B-eng whose forced breaks agree and whose systems do not.
        // ⚠️ THE HIDING MACHINERY IS STILL CORRECT, it is simply no longer load-bearing for
        // these two shapes: nothing is collected in a covered measure for the renderer's
        // percentCovered sets to skip (see PercentRepeatItem.FirstCoveredMeasure).
        // ⚠️ PLAYBACK AND EXPORT ARE UNAFFECTED: MidiExporter walks the SYNTAX tree
        // (ProcessRepeat, MidiExporter.cs) and never reads these items, and so do the
        // MusicXML and .ly exporters. Only the engraved page changes.
        // ⚠️ THE SPACER IS WRITTEN IN BAR-SIZED PIECES, because the builder auto-completes
        // AT MOST ONE measure per item: a single item carrying three whole notes closes one
        // bar and swallows the other two. LilyPond has no such item — its event carries the
        // body's whole length and the CONTEXT's bar machinery keeps closing measures
        // underneath it, so the repetition occupies exactly as many bars as the body did.
        // Splitting at the bar lines is how that reads here, and it is why the measure
        // arithmetic below is unchanged by the switch: the spacer run has the same duration
        // structure as the body, so every bar line falls exactly where it fell before.
        // ⚠️ The spacer's duration is written straight onto the RestItem rather than as a
        // note value plus dots, because a body's length need not BE a note value (five
        // sixteenths is not). RestItem.Duration is BaseDuration when Dots is 0, so an
        // arbitrary fraction rides through unchanged.
        // ⚠️ NO LINE BREAK INSIDE A REPETITION. LilyPond's event is ONE rhythmic grob
        // (RepeatSlash, DoublePercentRepeat — both carry rhythmic-grob-interface) that
        // sounds for the body's whole length, and a Staff forbids a line break at any
        // moment a rhythmic grob is still sounding; the double percent's own engraver
        // forbids the break over its sign in as many words. A bar line the spacer run
        // crosses is therefore NOT a break point, and the pair of bar lines around such
        // a bar is not a breakable pair either — which is what decides the bar's width
        // (SpacingRules.StandardBreakableColumnSpacing: a covered bar between two
        // breakable bar lines is linear in the meter over the common shortest, one
        // beside a forbidden bar line takes the duration space of its length).
        // MEASURED, 2.26.0 (scratch/p333/fx ALLCOL): the bar-line columns inside a
        // three-bar slash body and between the two bars of a double percent carry no
        // line-break-permission; a single percent's, and those at the ends of any
        // repetition, carry `allow`.
        // LILYPOND-REF: lily/forbid-break-engraver.cc:41-62 Forbid_line_break_engraver::pre_process_music
        //   — every busyGrobs entry with rhythmic-grob-interface raises forbidBreak;
        // LILYPOND-REF: ly/engraver-init.ly:378 — \consists Forbid_line_break_engraver, in \Staff;
        // LILYPOND-REF: lily/double-percent-repeat-engraver.cc:63-71 Double_percent_repeat_engraver::pre_process_music
        //   — forbidBreak at the pair's middle bar line;
        // LILYPOND-REF: lily/paper-column-engraver.cc:264-271 Paper_column_engraver::stop_translation_timestep
        //   — the command column loses its line-break-permission where a break is not allowed.
        // `repeatSlashCount`: a BEAT slash's LilyPond slash-count, stamped on the FIRST
        // piece — the column the RepeatSlash / DoubleRepeatSlash grob stands in, which
        // the spacing prices as a used column with a wish and the group's ink
        // (RestItem.RepeatSlashCount); the later pieces are the event still sounding.
        async ValueTask WriteRepetitionAsSpacers(Fraction length, int at, int? repeatSlashCount = null)
        {
            var remaining = length;
            while (remaining > Fraction.Zero)
            {
                // The room left in the bar that is open right now — the builder's
                // CurrentDuration is always the position INSIDE it. Read the meter
                // each turn so a body that outlives a mid-piece `time` still lands on
                // the bar lines the reader sees.
                var bar = builder.CurrentMeasureLength;
                var room = bar - builder.CurrentDuration;
                if (room <= Fraction.Zero)
                    room = bar;
                var piece = remaining < room ? remaining : room;
                await AddItemAsync(builder, 
                    new RestItem(piece, 0, at)
                    {
                        IsSpacer = true,
                        IsRepetitionSpacer = true,
                        RepeatSlashCount = repeatSlashCount,
                    });
                repeatSlashCount = null;
                remaining -= piece;
                // The piece filled its bar and the event goes on: the bar line just
                // closed lies STRICTLY INSIDE the repetition, where the event still
                // sounds. (The last piece's bar line is the event's end — breakable.)
                if (remaining > Fraction.Zero)
                    builder.SetNoBreak();
            }
        }

        // Each mark: one event's worth of spacers, marked with the sign at the mark; the bar
        // lines between the marks are walked as written.
        var barSite = new List<GreenSite>(1);
        foreach (var child in afterBody)
        {
            // A bar line, or a line break beside a mark: walked as written.
            if (child is not PercentMarkSyntax mark)
            {
                barSite.Add(new GreenSite(child));
                await ProcessMusicNodeSequence(barSite, builder);
                barSite.Clear();
                continue;
            }
            int at = mark.SourceStart;
            if (!ChargeExpansion(passCost, at))
                break;

            // A mark on a staff another part shares, in a bar where that part writes its own
            // music: no sign can stand for the staff's bar, so the bars it repeats are drawn
            // again as notes — the same music, from the frame the body opened in (as an
            // unfolded repeat's copies are, ProcessRepeatExpression) — and the other part's
            // notes stand (CondensedPercents; grammar evaluation 3, 2026-11-13). LILYSHARP-OWN.
            if (_writtenOutPercents?.Contains(at) == true || PhraseMarkIsWrittenOut(at))
            {
                _v.Octave.CurrentOctave = frameAtBody.Octave;
                _v.Octave.LastPitchName = frameAtBody.PitchName;
                (_v.DefaultDuration, _v.DefaultDots) = (frameDuration, frameDots);
                await ProcessMusicNodeSequence(bodyNodes, builder);
                continue;
            }

            if (isBeatSlashBody)
            {
                // A beat slash covers no measure, so the sign needs the moment and the
                // item slot it stands at inside the measure it lands in.
                int slashMeasure = builder.CurrentMeasureIndex;
                var slashTiming = builder.CurrentDuration;
                int slashItemIndex = builder.CurrentItemCount;
                await WriteRepetitionAsSpacers(bodyLength, at, slashCount);
                _percentRepeats.Add(new PercentRepeatItem(
                    slashMeasure,
                    at,
                    _v.Cursor.StaffIndex,
                    BeatTiming: slashTiming,
                    BeatItemIndex: slashItemIndex,
                    SlashCount: slashCount));
                continue;
            }

            int iterStart = builder.CurrentMeasureIndex;
            await WriteRepetitionAsSpacers(bodyLength, at);

            // A TWO-MEASURE body gets ONE double-percent sign for the whole repetition,
            // on the bar line between its two measures — not a single sign in each.
            // LILYPOND-REF: lily/double-percent-repeat-engraver.cc:56-64 process_music —
            //   the item is made when now_mom() reaches start_mom_ = the event's moment
            //   plus one measure_length, i.e. at the SECOND measure's downbeat.
            if (isDoubleBody)
            {
                _percentRepeats.Add(new PercentRepeatItem(
                    iterStart + 1,
                    at,
                    _v.Cursor.StaffIndex,
                    IsDouble: true,
                    Bars: 2));
            }
            else if (multiBars >= 3)
            {
                // The middle of the bars: the bar line between the halves for an even count
                // (anchored, as the double is, on the second half's first bar), the middle bar
                // for an odd one.
                _percentRepeats.Add(new PercentRepeatItem(
                    iterStart + multiBars / 2,
                    at,
                    _v.Cursor.StaffIndex,
                    IsDouble: multiBars % 2 == 0,
                    Bars: multiBars));
            }
            else
            {
                // Mark all measures in this iteration as percent repeats
                for (int m = 0; m < bodyMeasureCount; m++)
                {
                    _percentRepeats.Add(new PercentRepeatItem(
                        iterStart + m,
                        at,
                        _v.Cursor.StaffIndex));
                }
            }
        }
        GiveRepeatBody(bodyNodes);
    }

    /// <summary>
    /// A percent mark no repeat holds (reported where written): the bars it stands for, empty —
    /// spacers a bar at a time, so the bars after it fall where the writer counted them.
    /// </summary>
    private async ValueTask WriteStrayPercentMark(PercentMarkSyntax mark, MeasureBuilder builder)
    {
        for (int bar = 0; bar < Math.Max(1, mark.Bars); bar++)
        {
            var room = builder.CurrentMeasureLength - builder.CurrentDuration;
            if (room <= Fraction.Zero)
                room = builder.CurrentMeasureLength;
            await AddItemAsync(builder, new RestItem(room, 0, mark.SourceStart) { IsSpacer = true });
        }
    }

    /// <summary>
    /// The site list <see cref="ProcessRepeatExpression"/> expands a repeat's body into, lent
    /// from one list the thread keeps between repeats.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 1.68 repeat bodies a keystroke at 17.99 sites each (max 110), and all 3,111
    /// lists built were unreachable by the time the render that built them returned — the
    /// body walk (<see cref="MusicSiteList.Preset"/>) wraps the list for the walk's duration
    /// and nothing in the collector keeps either. The lists and their growth were 3,004 B a
    /// keystroke, 0.08% of it.
    /// <para>
    /// RENTING TAKES IT OUT OF THE DRAWER (session 421's idiom), and here that is load-bearing:
    /// A REPEAT NESTS (a repeat inside the body, or inside a phrase the body expands, re-enters
    /// this method while the outer body is still being walked), and the inner call must get a
    /// list of its own, which it does because the drawer is empty while the outer one is out.
    /// MEASURED (session 461): with the rent leaving the drawer filled, the inner repeat appends
    /// to the OUTER list and walks it from the start, meets itself again, and the collect
    /// overflows the stack (a repeat nested in a repeat's body). Held by
    /// <c>UnfoldRepeatFrameTests.ARepeatNestedInARepeatBody_IsCollectedAsWritten</c>, whose book
    /// puts a plain repeat FIRST: a thread's first repeat finds the drawer empty either way.
    /// THE CLEARING IS ON GIVE (session 456) — a list given back dirty would open the next
    /// repeat's body with this one's sites, collected a second time. The method has one exit;
    /// a throw between the rent and the give only loses the list (the next repeat makes one).
    /// </para>
    /// <para>
    /// WHAT IT RETAINS is one list a thread at that thread's longest body — 110 sites,
    /// emptied, so it pins no syntax node.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<GreenSite>? t_repeatBody;

    /// <summary>Takes the thread's repeat-body list, or makes a new one if it is out.</summary>
    private static List<GreenSite> RentRepeatBody()
    {
        var body = t_repeatBody;
        if (body is null)
            return new List<GreenSite>();
        t_repeatBody = null;
        return body;
    }

    /// <summary>Puts a finished repeat's body list back, emptied, with its capacity.</summary>
    private static void GiveRepeatBody(List<GreenSite> body)
    {
        body.Clear();
        t_repeatBody = body;
    }

    /// <summary>
    /// LilyPond's <c>slash-count</c> for a percent body shorter than a measure: the number of
    /// slashes to draw when every written duration in the body is the same, and 0 — meaning
    /// "mixed", which selects the dotted <c>DoubleRepeatSlash</c> instead — when they are not.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/music-functions.scm:378-390 calc-repeat-slash-count — the durations
    ///   of the body's note/rest/skip events, <c>max (- (ly:duration-log first-dur) 2) 1</c>
    ///   if they are all <c>equal?</c>, else 0.
    /// <para>
    /// ⚠️ THE COMPARISON IS ON THE RESULTING LENGTH, not on LilyPond's duration object, and
    /// the two part company in exactly one place: a body holding both <c>c4.</c> and a
    /// tuplet-scaled <c>c8*3</c> writes two DIFFERENT durations of the same length, which
    /// LilyPond calls mixed (count 0) and this calls equal. Lily# has no duration object to
    /// compare — the collector's running default is a length and a dot count, and the written
    /// value is recovered from the length below — so the fact is stated rather than hidden.
    /// A body of that shape is not in the corpus (0 of 899 books, 2026-08-29).
    /// </para>
    /// <para>
    /// Zero-length nodes are skipped rather than counted as a disagreement: the empty chord
    /// <c>&lt;&gt;</c> is a post-event carrier and occupies no time, so it is not one of the
    /// events LilyPond's <c>extract-named-music</c> collects either.
    /// </para>
    /// </remarks>
    private static int CalcRepeatSlashCount(List<GreenSite> bodyNodes, Fraction defaultDuration)
    {
        Fraction? first = null;
        var running = defaultDuration;
        foreach (var site in bodyNodes)
        {
            var d = MeasureDurations.ItemDuration(site.Node, ref running);
            if (d <= Fraction.Zero)
                continue;
            if (first is null)
                first = d;
            else if (d != first.Value)
                return 0;
        }
        return first is null ? 0 : System.Math.Max(WrittenDurationLog(first.Value) - 2, 1);
    }

    /// <summary>
    /// LilyPond's <c>ly:duration-log</c> recovered from a length: 2 for a quarter, 4 for a
    /// sixteenth, −1 for a breve. Dots do not change it, because a dotted note is longer than
    /// its base and shorter than the next value up — <c>8.</c> is 3/16, which lies in
    /// [1/8, 1/4), so the answer is the 8th's 3.
    /// </summary>
    private static int WrittenDurationLog(Fraction length)
    {
        double v = length.ToDouble();
        int log = 0;
        while (v < 1.0) { v *= 2.0; log++; }
        while (v >= 2.0) { v /= 2.0; log--; }
        return log;
    }

    /// <summary>The written duration value of a note or chord (0 when it declares none, or
    /// the node is neither) — the base a tremolo's total duration is computed from.</summary>
    private static int NoteOrChordDurationValue(SyntaxNode n) => n switch
    {
        NoteSyntax ns => ns.Duration?.Value ?? 0,
        ChordSyntax cs => cs.Duration?.Value ?? 0,
        ChordRepetitionSyntax rep => rep.Duration?.Value ?? 0,
        SlashNoteSyntax slash => slash.Duration?.Value ?? 0,
        BareDurationSyntax bare => bare.Duration.Value,
        _ => 0
    };

    /// <summary>True when count × body duration reduces to a plain or dotted
    /// printable note value (1 → base, 3 → dotted, 7 → double-dotted).</summary>
    private static bool TremoloTotalIsPrintable(int count, SyntaxNode body)
    {
        int value = NoteOrChordDurationValue(body);
        if (value < 8 || count < 2)
            return false;
        return CombineTremoloDuration(count, value) != null;
    }

    /// <summary>Shape of a two-note tremolo, or null when not printable:
    /// display duration = count × (both notes), equal written values required;
    /// beams = the subdivision's flag count (16th → 2). GapCount = how many of
    /// those beams are drawn short of the stems — the repeat-symbol gap —
    /// except for a half-note display, whose beams reach the stems (a half
    /// cannot appear in a regular beam, so there is nothing to disambiguate).
    /// LILYPOND-REF: lily/chord-tremolo-engraver.cc:117-140 acknowledge_stem —
    /// gap_count = min(flags, intlog2(repeat_count) + 1), set on the Beam
    /// unless Stem::duration_log == 1.</summary>
    private static (int Value, int Dots, int Beams, int GapCount)? TremoloPairShape(
        int count, SyntaxNode first, SyntaxNode second)
    {
        int v1 = NoteOrChordDurationValue(first), v2 = NoteOrChordDurationValue(second);
        if (v2 == 0)
            v2 = v1; // second note inherits the first's duration (c16 e)
        if (v1 < 8 || v1 != v2 || count < 1)
            return null;
        // total = count × 2 × (1/v1); reuse the single-note reducer.
        var total = CombineTremoloDuration(count * 2, v1);
        if (total == null)
            return null;
        int beams = (int)Math.Log2(v1) - 2;
        int gapCount = total.Value.Value == 2 ? 0
            : Math.Min(beams, (int)Math.Log2(count) + 1);
        return (total.Value.Value, total.Value.Dots, beams, gapCount);
    }

    /// <summary>Reduces count/value to (noteValue, dots) — 8×1/32 = (4, 0),
    /// 12×1/32 = (4, 1) — or null when the total is not a printable duration.</summary>
    private static (int Value, int Dots)? CombineTremoloDuration(int count, int value)
    {
        int p = count, q = value;
        while (p % 2 == 0 && q % 2 == 0) { p /= 2; q /= 2; }
        if (q < 1)
            return null;
        return p switch
        {
            1 => (q, 0),
            3 => q >= 2 ? (q / 2, 1) : null,
            7 => q >= 4 ? (q / 4, 2) : null,
            _ => null
        };
    }

    /// <summary>
    /// Walks a <c>grace { }</c> body with the ORDINARY walker, into the ORDINARY builder, so
    /// its notes become real measure items with real item indices; then derives the grace
    /// group's own shape (<see cref="GraceNoteItem"/>) from the items that walk produced.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS IS THE SHAPE LILYPOND HAS, AND LILY# HAD THE PAIR BACKWARDS. LilyPond gives
    /// the CUE its own context (<c>ly/engraver-init.ly:432 \name CueVoice</c>) and gives the
    /// GRACE no context at all — <c>grep -c "name Grace"</c> over that file is <c>0</c>; what
    /// a grace has is <c>\consists Grace_engraver</c> inside the ordinary <c>\name Voice</c>
    /// (:368), and <c>lily/grace-engraver.cc</c> creates no grob whatsoever. Lily# walked the
    /// cue normally and lifted the grace out into a side model, which is why a grace note had
    /// no <c>ItemIndex</c> to hang a slur, a tie or a script off, and why LYS4020 could only
    /// say "a grace note is not a measure item". Measured (session 309, scratch/p309/ab): the
    /// SAME three marks written inside <c>cue { }</c> all draw, and inside <c>grace { }</c>
    /// all three render byte-identically to a control that omits them.
    /// <para>
    /// ⚠️ WHAT THIS METHOD DOES NOT YET DO IS DRAW THEM. The group is still engraved from the
    /// derived <see cref="GraceNoteItem"/> by <c>GraceNoteEngraver</c>, so the drop set
    /// LYS4020 reports is unchanged and the page is BYTE-IDENTICAL — which is the property a
    /// whole-tree sweep can prove and the reason this half ships on its own (HANDOFF §2 U8
    /// ⒝1). The half that follows folds the side model away and lets the ordinary engravers
    /// draw at the grace font (⒝2); until it lands, nothing may carve a grace slur or a grace
    /// script into the grace house, because that would be the second spelling of a geometry
    /// the ordinary engravers already own (RULES §5.2.1②).
    /// </para>
    /// <para>
    /// ⚠️ THE DURATION MEMORY IS THE GRACE GROUP'S, NOT THE VOICE'S, and it is swapped rather
    /// than reset: <c>grace { d'16 } c'</c> must leave the following <c>c</c> whatever the
    /// voice last wrote. An undurated grace opens at an eighth — LILYSHARP-OWN, not a
    /// LilyPond default (LilyPond carries the previous written duration in), kept because it
    /// is the one answer all four walks agree on since 2026-08-01.
    /// </para>
    /// <para>
    /// LILYPOND-REF: lily/grace-engraver.cc:36-80 Grace_engraver — sets properties only.
    /// LILYPOND-REF: scm/music-functions.scm:635-648 general-grace-settings — the font.
    /// </para>
    /// </remarks>
    private async ValueTask ProcessGraceRegion(
        GraceExpressionSyntax grace, MeasureBuilder builder, int measureIndex)
    {
        var type = grace.IsAcciaccatura ? GraceNoteType.Acciaccatura
                 : grace.IsAppoggiatura ? GraceNoteType.Appoggiatura
                 : GraceNoteType.Grace;

        int firstItemIndex = builder.CurrentItemCount;

        // The grace group's own duration memory. ⚠️ SWAPPED, NOT RESET: the voice's memory
        // must come back untouched, because `grace { d'16 } c` gives the c the duration the
        // voice last wrote, not a sixteenth — a side effect the equivalent inline grace has
        // no way to produce.
        Fraction savedDuration = _v.DefaultDuration;
        int savedDots = _v.DefaultDots;
        _v.DefaultDuration = Fraction.Eighth;
        _v.DefaultDots = 0;

        _v.GraceDepth++;
        // An acciaccatura's stroke is a property of each item's own Flag, not of the group —
        // see MusicItem.GraceSlash for LilyPond's spelling of it.
        bool slash = type == GraceNoteType.Acciaccatura;
        // The grace's stem direction, the VOICE's for the whole group (MusicItem.GraceStemDown):
        // a voice's \voiceN props replace graceSettings with general-grace-settings, which
        // states no Stem direction, so the grace keeps its voice's — DOWN for the second and
        // fourth voice. A voice past the first is only ever written inside a voice { } span,
        // so the writing voice's number is the whole question; the primary voice's answer
        // (voice one, or no span at all) is UP either way.
        // LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set (graceSettings = general-grace-settings)
        // A condensedStaff's later part reaches this too: it is collected at its slot in the
        // shared staff (the base CollectScore hands each binding), not at 0, so its grace
        // points DOWN as LilyPond's << \a \\ \b >> draws it (SharedStaffVoiceSlotTests) —
        // by the PART's number, not the slot's: the part above may hold a divisi
        // (DirectionNumberHere; grammar evaluation 4, 2026-11-13).
        bool graceStemDown = VoiceDefaults.GetDefaultStemUp(DirectionNumberHere()) == false;
        // …and a stem that writes @stemUp / @stemDown keeps its own (MeasureBuilder.NarrowToGraceTime,
        // session 935): every grace stem is a forced one, so a beam over stems that disagree is
        // kneed (GraceNoteItem.BeamStemUpOf).
        int bodyBudget = DefaultExpansionBudgetCap;
        var bodyElements = Semantics.GraceBodySupport.BodyElements(
            grace, name => _variables.TryGetValue(name, out var body) ? body : null,
            () => bodyBudget-- > 0);
        var carriedBreath = Semantics.GraceBodySupport.CarriedBreath(bodyElements, grace.IsAfterGrace);
        _v.CarriedGraceBreathStart = carriedBreath?.SourceStart ?? -1;
        var innerBreaths = Semantics.GraceBodySupport.InnerBreaths(bodyElements, grace.IsAfterGrace);
        _v.InnerGraceBreathStarts = innerBreaths.Count == 0 ? null : innerBreaths.Select(b => b.SourceStart).ToHashSet();
        // The run moves to the other staff whole, or not at all (session 1122).
        _v.GraceAllCross = Semantics.GraceBodySupport.AllColumnsWriteCross(bodyElements);
        _v.InnerGraceBreathItems = null;
        _v.GraceTupletSpans = null;
        _v.GraceChordNames = null;
        _v.GraceFrameSpecs = null;
        builder.EnterGraceTime(slash, graceStemDown);
        // The body items are reds already (a grace body is always live), exactly as
        // ProcessCueRegion's are.
        // ⚠️ GatherMusicSite, NOT a bare GreenSite each: a phrase reference is a CONTAINER
        // and `grace { G }` must engrave byte-identically to `grace { G's body }` — session
        // 300 measured that and it is the one thing the grace body's own expander was still
        // there for. Going through the ordinary gatherer is what retires that second
        // expander from the collector; Semantics.GraceBodySupport keeps its copy because the
        // VALIDATOR still has to name what did not reach the page.
        var graceSites = new List<GreenSite>();
        foreach (var item in grace.Body.Items)
            GatherMusicSite(new GreenSite(item), graceSites);
        await ProcessMusicNodeSequence(graceSites, builder);
        builder.ExitGraceTime(slash);
        _v.GraceDepth--;
        _v.GraceAllCross = false;
        // The breathing sign the body ends on stands in a column of its own between the last
        // grace and the main note — added HERE, out of grace time, in the order a change written
        // after the grace has (GraceBodySupport.CarriedBreath; the walk adds none in grace time,
        // AddBreathingSignColumn). DeriveGraceColumns passes over it: it is not a column.
        _v.CarriedGraceBreathStart = -1;
        _v.InnerGraceBreathStarts = null;
        var innerBreathItems = _v.InnerGraceBreathItems;
        _v.InnerGraceBreathItems = null;
        // The chord symbols and diagrams the body's columns carry (session 964), stamped on
        // the columns below so the run's own springs price them.
        var graceChordNames = _v.GraceChordNames;
        var graceFrameSpecs = _v.GraceFrameSpecs;
        _v.GraceChordNames = null;
        _v.GraceFrameSpecs = null;
        if (carriedBreath is { } breath)
            await AddItemAsync(builder, new BreathingSignItem(breath.Type, breath.SourceStart));

        _v.DefaultDuration = savedDuration;
        _v.DefaultDots = savedDots;

        var (graceColumns, columnItemIndices) = DeriveGraceColumns(builder, firstItemIndex, graceStemDown,
            innerBreathItems, graceChordNames, graceFrameSpecs);
        if (graceColumns.Length == 0)
            return;
        // The beam's beamlet counts, in the meter's beat grid and the body's tuplets
        // (GraceNoteItem.WithBeamletCounts), the tuplets' item ranges read as column ranges.
        List<(int First, int Last, int Actual, int Normal)>? columnTuplets = null;
        if (_v.GraceTupletSpans is { } graceTuplets)
            foreach (var (start, end, actual, normal) in graceTuplets)
            {
                int first = -1, last = -1;
                for (int k = 0; k < columnItemIndices.Length; k++)
                    if (columnItemIndices[k] >= start && columnItemIndices[k] <= end)
                    {
                        if (first < 0) first = k;
                        last = k;
                    }
                if (first >= 0)
                    (columnTuplets ??= []).Add((first, last, actual, normal));
            }
        _v.GraceTupletSpans = null;
        graceColumns = GraceNoteItem.WithBeamletCounts(graceColumns, builder.MeterInForce, columnTuplets);

        _graceNotes.Add(new GraceNoteItem(
            type,
            graceColumns,
            measureIndex,
            // The main note stands AFTER the grace items now, so its index is read here
            // rather than captured before the walk. The walk's own callers re-read theirs
            // for the same reason.
            builder.CurrentItemCount,
            grace.SourceStart,
            _v.Cursor.StaffIndex,
            // The voice whose item list MainNoteItemIndex counts — see GraceNoteItem.
            _v.Cursor.VoiceIndex,
            // Where each column stands in that same list — the address the ordinary
            // engravers reach a grob by (GraceNoteItem.ColumnItemIndices).
            columnItemIndices) { IsAfterGrace = grace.IsAfterGrace });
        // Hand the infos to the next main note/chord so it can reserve front space.
        _v.PendingLeadingGrace = graceColumns;
    }

    /// <summary>
    /// Marks every grace run that starts LATER than another run before the same moment — in any
    /// staff or voice of the score — on its first column
    /// (<see cref="GraceColumnInfo.StartsAfterGraceGroup"/>), on both copies: the main item's
    /// <c>LeadingGrace</c> and the grace group's columns. Such a run draws flags.
    /// </summary>
    /// <param name="staves">Each staff's voices, in the global staff order the grace groups carry.</param>
    /// <remarks>
    /// LILYPOND-REF: lily/auto-beam-engraver.cc:587-615 Grace_auto_beam_engraver — process_music
    ///   takes the FIRST timestep of a new main moment as the grace group's start, and the
    ///   timesteps are the whole score's; test_moment starts a beam only there.
    /// MEASURED (2.26.0, Lab sessions/p1394/m): `grace { f16 e16 }` under `grace { g''8 a''8 }`
    ///   (p1393 s12) draws flags and its gaps 1.938 apart; under `grace { g''16 a''16 }` (s7), which
    ///   starts with it, a beam.
    /// </remarks>
    private ImmutableArray<ImmutableArray<Voice>> StampLateGraceRuns(ImmutableArray<ImmutableArray<Voice>> staves, int firstStaffIndex = 0)
    {
        if (_graceNotes.Count == 0 || staves.IsDefaultOrEmpty)
            return staves;
        // The runs: (staff, voice, measure, item, onset, grace length).
        var runs = new List<(int Staff, int Voice, int Measure, int Item, Fraction Onset, Fraction Length)>();
        for (int s = 0; s < staves.Length; s++)
            for (int v = 0; v < staves[s].Length; v++)
            {
                var measures = staves[s][v].Measures;
                for (int m = 0; m < measures.Length; m++)
                {
                    var onset = new Fraction(0, 1);
                    var items = measures[m].Items;
                    for (int ii = 0; ii < items.Length; ii++)
                    {
                        if (!items[ii].GraceTime)
                        {
                            var lead = Svg.Layout.SpacingRules.GraceNotesOf(items[ii]);
                            if (!lead.IsDefaultOrEmpty)
                            {
                                var len = new Fraction(0, 1);
                                foreach (var c in lead)
                                    len += c.Length;
                                runs.Add((s, v, m, ii, onset, len));
                            }
                            onset += items[ii].Duration;
                        }
                    }
                }
            }
        if (runs.Count < 2)
            return staves;
        var earliest = new Dictionary<(int, Fraction), Fraction>();
        foreach (var r in runs)
            if (!earliest.TryGetValue((r.Measure, r.Onset), out var e) || r.Length > e)
                earliest[(r.Measure, r.Onset)] = r.Length;
        ImmutableArray<ImmutableArray<Voice>>.Builder? sb = null;
        foreach (var r in runs)
        {
            if (r.Length >= earliest[(r.Measure, r.Onset)])
                continue;
            sb ??= staves.ToBuilder();
            var voices = sb[r.Staff].ToBuilder();
            var voice = voices[r.Voice];
            var mb = voice.Measures.ToBuilder();
            var ib = mb[r.Measure].Items.ToBuilder();
            var lead = Svg.Layout.SpacingRules.GraceNotesOf(ib[r.Item]);
            var columns = lead.SetItem(0, lead[0] with { StartsAfterGraceGroup = true });
            ib[r.Item] = ib[r.Item] switch
            {
                NoteItem n => n with { LeadingGrace = columns },
                ChordItem c => c with { LeadingGrace = columns },
                RestItem rr => rr with { LeadingGrace = columns },
                var other => other,
            };
            mb[r.Measure] = mb[r.Measure] with { Items = ib.MoveToImmutable() };
            voices[r.Voice] = voice with { Measures = mb.MoveToImmutable() };
            sb[r.Staff] = voices.MoveToImmutable();
            for (int g = 0; g < _graceNotes.Count; g++)
            {
                var gn = _graceNotes[g];
                if (gn.StaffIndex != firstStaffIndex + r.Staff || gn.VoiceIndex != r.Voice || gn.MeasureIndex != r.Measure
                    || gn.MainNoteItemIndex != r.Item || gn.Columns.IsDefaultOrEmpty)
                    continue;
                _graceNotes[g] = new GraceNoteItem(gn.Type,
                    gn.Columns.SetItem(0, gn.Columns[0] with { StartsAfterGraceGroup = true }),
                    gn.MeasureIndex, gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex,
                    gn.ColumnItemIndices) { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = gn.CrossStaffIndex };
            }
        }
        return sb?.MoveToImmutable() ?? staves;
    }

    /// <summary>
    /// Stamps on every grace column the OTHER voices' columns that stand in the same column of
    /// the staff (<see cref="GraceColumnInfo.Companions"/>), the Note_collision shift between
    /// them (<see cref="GraceColumnInfo.CollisionShift"/>) and the shared accidental column's
    /// answer (<see cref="GraceHeadInfo.AccidentalX"/>, on the columns and on the grace items the
    /// page draws) — on the main items' <c>LeadingGrace</c> and on the score-level groups alike
    /// (HANDOFF §2 U8b, session 1115). A staff of one voice is left as it is.
    /// </summary>
    /// <remarks>
    /// Two voices' graces before main notes at one moment stand in one paper column per grace
    /// moment: a grace's Moment carries the time to its main note as a negative grace part, so
    /// <c>grace { a16 b16 }</c> over <c>grace { g16 }</c> stands b and g in one column (−1/16)
    /// and a alone (−1/8). The columns are paired by that moment, counted back from the main note.
    /// LILYPOND-REF: lily/include/moment.hh:46 grace_part_ — the grace part of a Moment;
    ///   lily/paper-column-engraver.cc:153 Paper_column_engraver::process_music — one musical
    ///   column per moment; lily/note-collision.cc:424-468 calc_positioning_done — the clash
    ///   groups of one column, shifted in units of the support head's width (:427-437, :447);
    ///   lily/accidental-engraver.cc:317 Accidental_placement::add_accidental — every accidental
    ///   of the Staff's moment joins the one AccidentalPlacement.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1115/v1–v6): <c>grace { d'16 }</c> over
    ///   <c>grace { g16 }</c> stand 1.939 before the main note, both, where Lily# stood the g 1.418
    ///   (v1); <c>cis'</c> over <c>bis</c>, a second: cis' 3.482 before, bis 2.564 — shifted right
    ///   0.918, the grace head's width — their sharps 4.525 and 5.387 (v2); the same pitch in both
    ///   voices on one x (v6); <c>a16 b16</c> over <c>g16</c>: b and g on one x (v3).
    /// ⚠️ Two columns pointing the SAME way are paired for the spacing and the accidentals and
    ///   not shifted — the same-direction walk of Note_collision (:539-581) is not read here, and
    ///   a lower voice's grace points down by the voice props (no probe). A moment shared by
    ///   THREE voices is paired and not shifted either. A companion's run that goes on past this
    ///   voice's last column (an eighth over two sixteenths) stands its later column between
    ///   this run's last and the main note; the runs' one chain (SpacingRules.SharedGraceChain,
    ///   session 1393, shifts since session 1396) places it there.
    /// </remarks>
    private ImmutableArray<Voice> StampGraceCompanions(ImmutableArray<Voice> voices, int staffIndex)
    {
        if (voices.IsDefaultOrEmpty || voices.Length < 2 || _graceNotes.Count == 0)
            return voices;
        int measureCount = 0;
        foreach (var v in voices)
            measureCount = Math.Max(measureCount, v.Measures.Length);
        var collision = new Svg.Layout.NoteCollision();
        Dictionary<int, ImmutableArray<Measure>.Builder>? voiceMeasures = null;
        for (int m = 0; m < measureCount; m++)
        {
            // The runs of this measure, with the moment their main items stand at.
            List<(int Voice, int Item, ImmutableArray<GraceColumnInfo> Run, Fraction Onset, MusicItem Main)>? runs = null;
            for (int v = 0; v < voices.Length; v++)
            {
                if (m >= voices[v].Measures.Length)
                    continue;
                var items = voices[v].Measures[m].Items;
                var onset = new Fraction(0, 1);
                for (int ii = 0; ii < items.Length; ii++)
                {
                    var lead = Svg.Layout.SpacingRules.GraceNotesOf(items[ii]);
                    if (!lead.IsDefaultOrEmpty && !items[ii].GraceTime)
                        (runs ??= new()).Add((v, ii, lead, onset, items[ii]));
                    if (!items[ii].GraceTime)
                        onset += items[ii].Duration;
                }
            }
            if (runs is null || runs.Count < 2)
                continue;
            for (int gStart = 0; gStart < runs.Count; gStart++)
            {
                // The runs at one onset (each voice has at most one), led by the first of them.
                var members = new List<int>();
                for (int r = 0; r < runs.Count; r++)
                    if (runs[r].Onset == runs[gStart].Onset)
                        members.Add(r);
                if (members.Count < 2 || members[0] != gStart)
                    continue;
                // tails[a][k]: the length from column k to the main note — the column's moment.
                var tails = new Fraction[members.Count][];
                var prefixes = new int[members.Count];
                for (int a = 0; a < members.Count; a++)
                {
                    var run = runs[members[a]].Run;
                    tails[a] = new Fraction[run.Length];
                    var acc = new Fraction(0, 1);
                    for (int k = run.Length - 1; k >= 0; k--)
                    {
                        acc += run[k].Length;
                        tails[a][k] = acc;
                    }
                    prefixes[a] = Svg.Layout.GraceNoteEngraver.BeamedPrefix(run);
                }
                int PartnerColumn(int b, Fraction moment)
                {
                    for (int k = 0; k < tails[b].Length; k++)
                        if (tails[b][k] == moment)
                            return k;
                    return -1;
                }
                // The shift of each column: Note_collision over an up/down pair standing alone.
                var shifts = new double[members.Count][];
                for (int a = 0; a < members.Count; a++)
                    shifts[a] = new double[runs[members[a]].Run.Length];
                for (int a = 0; a < members.Count; a++)
                    for (int k = 0; k < runs[members[a]].Run.Length; k++)
                    {
                        int partners = 0, bOnly = -1, kOnly = -1;
                        for (int b = 0; b < members.Count; b++)
                        {
                            if (b == a) continue;
                            int kb = PartnerColumn(b, tails[a][k]);
                            if (kb < 0) continue;
                            partners++;
                            bOnly = b;
                            kOnly = kb;
                        }
                        if (partners != 1 || bOnly < a)
                            continue;
                        var ca = runs[members[a]].Run[k];
                        var cb = runs[members[bOnly]].Run[kOnly];
                        if (ca.IsRest || cb.IsRest || ca.StemUp == cb.StemUp)
                            continue;
                        var up = ca.StemUp ? ca : cb;
                        var down = ca.StemUp ? cb : ca;
                        var info = collision.AnalyzeCollision(
                            up.Heads.Select(h => h.StaffPosition).ToList(),
                            down.Heads.Select(h => h.StaffPosition).ToList(),
                            Svg.Layout.GlyphMetrics.NoteValueOf(up.BaseDuration),
                            Svg.Layout.GlyphMetrics.NoteValueOf(down.BaseDuration),
                            up.Dots, down.Dots, sameHeadStyle: up.HeadStyle == down.HeadStyle);
                        // :441-468 — each column by amount − left_most; :427-437 — wid is the
                        // DOWN group's support head's width (the loop's last write).
                        double pin = Math.Min(0.0, Math.Min(info.UpStemXOffset, info.DownStemXOffset));
                        double wid = down.HeadBox.Width;
                        double upShift = (info.UpStemXOffset - pin) * wid;
                        double downShift = (info.DownStemXOffset - pin) * wid;
                        shifts[a][k] = ca.StemUp ? upShift : downShift;
                        shifts[bOnly][kOnly] = ca.StemUp ? downShift : upShift;
                    }
                // Each run's columns with their companions and shifts…
                var stampedRuns = new GraceColumnInfo[members.Count][];
                for (int a = 0; a < members.Count; a++)
                {
                    var run = runs[members[a]].Run;
                    stampedRuns[a] = new GraceColumnInfo[run.Length];
                    for (int k = 0; k < run.Length; k++)
                    {
                        var comps = ImmutableArray.CreateBuilder<GraceCompanion>();
                        for (int b = 0; b < members.Count; b++)
                        {
                            if (b == a) continue;
                            int kb = PartnerColumn(b, tails[a][k]);
                            if (kb < 0) continue;
                            var theirRun = runs[members[b]].Run;
                            comps.Add(new GraceCompanion(
                                theirRun[kb] with { CollisionShift = shifts[b][kb], Companions = default },
                                kb < prefixes[b],
                                kb == theirRun.Length - 1 ? runs[members[b]].Main : null,
                                runs[members[b]].Voice));
                        }
                        stampedRuns[a][k] = comps.Count == 0
                            ? run[k]
                            : run[k] with { Companions = comps.ToImmutable(), CollisionShift = shifts[a][k] };
                    }
                }
                // …then the shared accidental column's answer on every head, the companions'
                // copies included (the skylines read a companion's accidentals off its copy).
                for (int a = 0; a < members.Count; a++)
                    for (int k = 0; k < stampedRuns[a].Length; k++)
                    {
                        var col = stampedRuns[a][k];
                        if (col.Companions.IsDefaultOrEmpty || col.Heads.IsDefaultOrEmpty)
                            continue;
                        var shared = Svg.Layout.GraceColumnHeads.SharedAccidentalOffsets(col);
                        var comps = ImmutableArray.CreateBuilder<GraceCompanion>(col.Companions.Length);
                        for (int ci = 0; ci < col.Companions.Length; ci++)
                        {
                            var c = col.Companions[ci];
                            comps.Add(c with { Column = c.Column with { Heads = WithAccidentalXs(c.Column.Heads, shared[ci + 1]) } });
                        }
                        stampedRuns[a][k] = col with
                        {
                            Heads = WithAccidentalXs(col.Heads, shared[0]),
                            Companions = comps.MoveToImmutable(),
                        };
                    }
                // Write back: the main items' LeadingGrace, the grace items' AccidentalX, the groups.
                for (int a = 0; a < members.Count; a++)
                {
                    var (v, ii, _, _, _) = runs[members[a]];
                    var columns = ImmutableArray.Create(stampedRuns[a]);
                    voiceMeasures ??= new();
                    if (!voiceMeasures.TryGetValue(v, out var mb))
                        voiceMeasures[v] = mb = voices[v].Measures.ToBuilder();
                    var ib = mb[m].Items.ToBuilder();
                    ib[ii] = ib[ii] switch
                    {
                        NoteItem n => n with { LeadingGrace = columns },
                        ChordItem c => c with { LeadingGrace = columns },
                        RestItem r => r with { LeadingGrace = columns },
                        var other => other,
                    };
                    for (int g = 0; g < _graceNotes.Count; g++)
                    {
                        var gn = _graceNotes[g];
                        if (gn.StaffIndex != staffIndex || gn.VoiceIndex != v || gn.MeasureIndex != m
                            || gn.MainNoteItemIndex != ii || gn.Columns.Length != columns.Length)
                            continue;
                        _graceNotes[g] = new GraceNoteItem(gn.Type, columns, gn.MeasureIndex,
                            gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex,
                            gn.ColumnItemIndices) { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = gn.CrossStaffIndex };
                        // The page draws a grace's accidental off the grace ITEM, at its stamped X
                        // (SharedRenderer: a packed column's X, else the single-ape solve).
                        for (int k = 0; k < columns.Length && k < gn.ColumnItemIndices.Length; k++)
                        {
                            int gi = gn.ColumnItemIndices[k];
                            if (gi < 0 || gi >= ib.Count || columns[k].Heads.Length != 1
                                || columns[k].Heads[0].AccidentalX is not { } ax)
                                continue;
                            if (ib[gi] is NoteItem gnote && gnote.Accidental is not null)
                                ib[gi] = gnote with { AccidentalX = ax };
                        }
                    }
                    mb[m] = mb[m] with { Items = ib.MoveToImmutable() };
                }
            }
        }
        if (voiceMeasures is null)
            return voices;
        var vb = voices.ToBuilder();
        foreach (var (v, mb) in voiceMeasures)
            vb[v] = vb[v] with { Measures = mb.MoveToImmutable() };
        return vb.MoveToImmutable();

        static ImmutableArray<GraceHeadInfo> WithAccidentalXs(ImmutableArray<GraceHeadInfo> heads, ImmutableArray<double?> xs)
        {
            if (heads.IsDefaultOrEmpty)
                return heads;
            var b = heads.ToBuilder();
            for (int h = 0; h < b.Count && h < xs.Length; h++)
                if (xs[h] is { } x && b[h].Accidental is not null)
                    b[h] = b[h] with { AccidentalX = x };
            return b.MoveToImmutable();
        }
    }

    /// <summary>
    /// Stamps the fret digits of a TAB-ONLY staff's grace runs on their columns
    /// (<see cref="GraceColumnInfo.TabDigitHalfWidth"/>) — on the main notes' leading runs in
    /// the staff's voices and on the staff's grace groups alike, so the springs and the
    /// placement read one width.
    /// </summary>
    /// <remarks>
    /// LilyPond spaces a grace on a TabStaff by its TabNoteHead — the fret number at the grace's
    /// font-size −4 (general-grace-settings) — and draws no stem (MEASURED, 2.26.0, Lab
    /// sessions/p730/tg/nos.ly: a grace 1.3438 before its main note, the spring's ideal with the
    /// digit's right edge as left_head_end). A part ALSO drawn on a notation staff keeps the
    /// notation widths: the two staves share their columns, and the notation floor wins there.
    /// LILYPOND-REF: scm/music-functions.scm:636-650 general-grace-settings — (Voice TabNoteHead font-size -4).
    /// ⒝ THE DEFAULT DIGIT FACE for the staff's string count (TabConstants.DefaultFretEm × GraceFretScale): a score whose
    /// fonts { } restyle the tab's numbers keeps the default's width here (no fonts reach the collector).
    /// </remarks>
    private Model.Staff StampTabGraceDigits(Model.Staff staff, int staffIndex)
    {
        var tuning = LilySharp.Core.Tablature.Tunings.GetTuning(staff.Tuning!.Value);
        int shift = LilySharp.Core.Tablature.Tunings.SoundingShift(staff.TabSourceClef, staff.Transposition);
        ImmutableArray<GraceColumnInfo> Stamp(ImmutableArray<GraceColumnInfo> columns)
        {
            if (columns.IsDefaultOrEmpty)
                return columns;
            var b = ImmutableArray.CreateBuilder<GraceColumnInfo>(columns.Length);
            foreach (var c in columns)
            {
                double half = 0;
                if (!c.IsRest)
                    foreach (var h in c.Heads)
                    {
                        var (_, fret) = LilySharp.Core.Tablature.Tunings.CalculateFret(h.Midi + shift, tuning, h.StringNumber ?? 0);
                        half = Math.Max(half, Svg.Layout.TabConstants.FretGlyphWidthAtDefault(
                            tuning.Length, fret.ToString(), Svg.Layout.TabConstants.GraceFretScale) / 2.0);
                    }
                b.Add(c with { TabDigitHalfWidth = half, TabStringCount = tuning.Length });
            }
            return b.MoveToImmutable();
        }

        for (int g = 0; g < _graceNotes.Count; g++)
        {
            var gn = _graceNotes[g];
            if (gn.StaffIndex != staffIndex)
                continue;
            _graceNotes[g] = new GraceNoteItem(gn.Type, Stamp(gn.Columns), gn.MeasureIndex,
                gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex, gn.ColumnItemIndices)
            { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = gn.CrossStaffIndex };
        }
        var voices = staff.Voices.ToBuilder();
        for (int vi = 0; vi < voices.Count; vi++)
        {
            var measures = voices[vi].Measures.ToBuilder();
            bool changed = false;
            for (int mi = 0; mi < measures.Count; mi++)
            {
                var items = measures[mi].Items;
                ImmutableArray<MusicItem>.Builder? nb = null;
                for (int ii = 0; ii < items.Length; ii++)
                {
                    MusicItem? updated = items[ii] switch
                    {
                        NoteItem { LeadingGrace.IsDefaultOrEmpty: false } n => n with { LeadingGrace = Stamp(n.LeadingGrace) },
                        ChordItem { LeadingGrace.IsDefaultOrEmpty: false } c => c with { LeadingGrace = Stamp(c.LeadingGrace) },
                        _ => null,
                    };
                    if (updated is null)
                        continue;
                    nb ??= items.ToBuilder();
                    nb[ii] = updated;
                }
                if (nb is not null)
                {
                    measures[mi] = measures[mi] with { Items = nb.MoveToImmutable() };
                    changed = true;
                }
            }
            if (changed)
                voices[vi] = voices[vi] with { Measures = measures.MoveToImmutable() };
        }
        return staff with { Voices = voices.MoveToImmutable() };
    }

    /// <summary>
    /// Reads the grace group's columns back off the items the grace walk just added.
    /// </summary>
    /// <remarks>
    /// ⚠️ DERIVED, NEVER PARSED A SECOND TIME. Before this, the grace body was read by a
    /// reduced reader of its own that answered pitch, accidental, ledger, duration and MIDI
    /// its own way — a second spelling of <c>CreateNoteItem</c> that had already produced
    /// four different answers to "what duration does an undurated grace take" (HANDOFF §2 U8,
    /// 2026-08-01). One producer now answers, and this only changes the SHAPE of its answer.
    /// <para>
    /// ⚠️ A COLUMN IS AN ITEM, so a chord is one column with N heads and a rest is a column
    /// with none — both measured in session 308 and both already true of the items this
    /// reads. Anything else the walk added in grace time (there is nothing today) would be
    /// silently skipped here, which is why the arm list mirrors
    /// <c>Semantics.GraceBodySupport.IsCarried</c> rather than being a default case.
    /// </para>
    /// </remarks>
    private static (ImmutableArray<GraceColumnInfo> Columns, ImmutableArray<int> ItemIndices)
        DeriveGraceColumns(MeasureBuilder builder, int firstItemIndex, bool stemDown,
            Dictionary<int, ArticulationType>? innerBreaths = null,
            Dictionary<int, ChordNameItem>? chordNames = null,
            Dictionary<int, string>? frameSpecs = null)
    {
        var items = builder.CurrentItems;
        if (firstItemIndex >= items.Count)
            return (ImmutableArray<GraceColumnInfo>.Empty, ImmutableArray<int>.Empty);

        var columns = ImmutableArray.CreateBuilder<GraceColumnInfo>(items.Count - firstItemIndex);
        // The item index each column was read off, entry for entry — GraceNoteItem's own
        // remarks say why it is recorded here rather than recomputed from MainNoteItemIndex:
        // this loop SKIPS items (a tuplet bracket), so the columns are not a contiguous run.
        var indices = ImmutableArray.CreateBuilder<int>(items.Count - firstItemIndex);
        for (int i = firstItemIndex; i < items.Count; i++)
        {
            int before = columns.Count;
            switch (items[i])
            {
                // A grace written inside `cue { }` carries the cue's fontSize on its column
                // (GraceColumnInfo.ContextFontSizeStep) — read off the item's own IsCue, the one
                // place the walk already recorded the region. A REST carries no such flag
                // (GrobFontSize's remarks name that gap), so a rest column stays at 0.
                case NoteItem note:
                    columns.Add(new GraceColumnInfo(
                        // The courtesy parens ride the head (session 927): the column's packing
                        // and skylines read them as a full-size note's do.
                        ImmutableArray.Create(new GraceHeadInfo(note.StaffPosition, note.Accidental,
                            note.Midi, note.StringNumber, IsCourtesy: note.IsCourtesy, IsDead: note.IsDead)),
                        note.BaseDuration, note.Dots)
                    {
                        ContextFontSizeStep = note.IsCue ? EngravingDefaults.CueFontSizeStep : 0,
                        // The stem's own direction (session 935): the voice's, or what it wrote.
                        StemDown = note.GraceStemDown,
                        // The head's style (session 932): the column's head box is its own.
                        HeadStyle = note.Notehead,
                    });
                    break;

                case ChordItem chord when chord.Notes.Length > 0:
                    {
                        // LOW TO HIGH, because GraceColumnInfo.Lowest / .Highest are index 0
                        // and index n−1 and the whole layout reads the column's ends through
                        // them. The written order is the writer's (a degree chord stacks, an
                        // absolute one does not), so it is not the drawn one.
                        var heads = ImmutableArray.CreateBuilder<GraceHeadInfo>(chord.Notes.Length);
                        foreach (var member in chord.Notes)
                            heads.Add(new GraceHeadInfo(
                                member.StaffPosition, member.Accidental,
                                member.Midi, member.StringNumber, IsCourtesy: member.IsCourtesy, IsDead: member.IsDead));
                        heads.Sort(static (a, b) => a.StaffPosition.CompareTo(b.StaffPosition));
                        columns.Add(new GraceColumnInfo(
                            heads.ToImmutable(), chord.BaseDuration, chord.Dots,
                            ContextFontSizeStep: chord.IsCue ? EngravingDefaults.CueFontSizeStep : 0,
                            StemDown: chord.GraceStemDown,
                            Arpeggio: chord.HasArpeggio, ArpeggioBracket: chord.HasArpeggioBracket,
                            HeadStyle: chord.Notehead));
                    }
                    break;

                case RestItem rest:
                    columns.Add(new GraceColumnInfo(
                        ImmutableArray<GraceHeadInfo>.Empty,
                        rest.BaseDuration, rest.Dots, IsSpacer: rest.IsSpacer, StemDown: stemDown));
                    break;
            }
            if (columns.Count > before)
            {
                indices.Add(i);
                // The slur marks the column's item carries, read by the ONE predicate the
                // slur's pairing reads (a spacer answers none) — the run's spacing rods a
                // slur's two columns apart (SpacingRules.GraceColumns).
                if (Svg.Collector.SlurDetector.TryGetSlurFlags(items[i], out bool slurStart, out bool slurEnd)
                    && (slurStart || slurEnd))
                    columns[^1] = columns[^1] with { SlurStart = slurStart, SlurEnd = slurEnd };
                // The scoop or plop the item carries: the column keeps the curve's room.
                if (items[i].ApproachGesture != 0 && !columns[^1].IsRest)
                    columns[^1] = columns[^1] with { ApproachGesture = items[i].ApproachGesture };
                if (items[i].HasPhrasingSlurStart || items[i].HasPhrasingSlurEnd)
                    columns[^1] = columns[^1] with
                    {
                        PhrasingSlurStart = items[i].HasPhrasingSlurStart,
                        PhrasingSlurEnd = items[i].HasPhrasingSlurEnd,
                    };
                // The half-ties (session 930), solved as the page draws them: the run's rods
                // read their boxes (GraceColumnInfo.SemiTieBoxes).
                if (Svg.Layout.TieVariantEngraver.HasSemiTie(items[i]))
                    columns[^1] = columns[^1] with
                    {
                        SemiTieBoxes = Svg.Layout.TieVariantEngraver.GraceSemiTieBoxes(items[i]),
                    };
                // The breathing sign on an inner column (session 936): the run's gap after it
                // is two springs, and the sign ends the beam (GraceColumnInfo.BreathAfter).
                if (innerBreaths != null && innerBreaths.TryGetValue(i, out var sign))
                    columns[^1] = columns[^1] with { BreathAfter = sign };
                // The chord symbol and the diagram on this column (session 964): the run's
                // springs price them (SpacingRules.GraceColumns' name chain and diagram rods),
                // and the main note's own symbol is stamped later (StampGraceMainChordNames).
                if (chordNames != null && chordNames.TryGetValue(i, out var symbol))
                    columns[^1] = columns[^1] with { ChordName = symbol };
                if (frameSpecs != null && frameSpecs.TryGetValue(i, out var frame))
                    columns[^1] = columns[^1] with { FrameSpec = frame };
            }
        }
        return (columns.ToImmutable(), indices.ToImmutable());
    }

    /// <summary>
    /// Stamps <see cref="GraceColumnInfo.MainHasChordName"/> on every run whose MAIN column
    /// carries an inline chord symbol (session 964) — on the main item's <c>LeadingGrace</c> and
    /// on the score-level group alike, the two copies <c>StaffAccidentals.SyncGraceNotes</c>
    /// keeps in step. The far end of a grace symbol's rod is that main symbol
    /// (SpacingRules.GraceColumns), and the main note is collected AFTER its run is derived, so
    /// the fact has to be stamped once both are known: here, on the finished voices.
    /// </summary>
    private ImmutableArray<Voice> StampGraceMainChordNames(ImmutableArray<Voice> voices, int staffIndex)
    {
        if (_graceNotes.Count == 0 || voices.IsDefaultOrEmpty)
            return voices;
        HashSet<(int Voice, int Measure, int Item)>? named = null;
        foreach (var cn in _chordNameCollector.Items)
            if (!cn.UseTiming && !cn.IsChordRow && cn.StaffIndex == staffIndex)
                (named ??= new()).Add((cn.VoiceIndex, cn.MeasureIndex, cn.ItemIndex));
        if (named == null)
            return voices;
        var vb = voices.ToBuilder();
        bool anyVoice = false;
        for (int v = 0; v < vb.Count; v++)
        {
            var measures = vb[v].Measures.ToBuilder();
            bool anyMeasure = false;
            for (int m = 0; m < measures.Count; m++)
            {
                var items = measures[m].Items;
                ImmutableArray<MusicItem>.Builder? ib = null;
                for (int ii = 0; ii < items.Length; ii++)
                {
                    var lead = Svg.Layout.SpacingRules.GraceNotesOf(items[ii]);
                    if (lead.IsDefaultOrEmpty || items[ii].GraceTime || !named.Contains((v, m, ii)))
                        continue;
                    bool anyNamed = false;
                    foreach (var c in lead)
                        if (c.ChordName != null)
                            anyNamed = true;
                    if (!anyNamed)
                        continue;
                    var stamped = ImmutableArray.CreateBuilder<GraceColumnInfo>(lead.Length);
                    foreach (var c in lead)
                        stamped.Add(c with { MainHasChordName = true });
                    var columns = stamped.MoveToImmutable();
                    MusicItem? updated = items[ii] switch
                    {
                        NoteItem n => n with { LeadingGrace = columns },
                        ChordItem c => c with { LeadingGrace = columns },
                        RestItem r => r with { LeadingGrace = columns },
                        _ => null,
                    };
                    if (updated is null)
                        continue;
                    (ib ??= items.ToBuilder())[ii] = updated;
                    for (int g = 0; g < _graceNotes.Count; g++)
                    {
                        var gn = _graceNotes[g];
                        if (gn.StaffIndex == staffIndex && gn.VoiceIndex == v && gn.MeasureIndex == m
                            && gn.MainNoteItemIndex == ii && gn.Columns.Length == columns.Length)
                            _graceNotes[g] = new GraceNoteItem(gn.Type, columns, gn.MeasureIndex,
                                gn.MainNoteItemIndex, gn.SourcePosition, gn.StaffIndex, gn.VoiceIndex,
                                gn.ColumnItemIndices) { IsAfterGrace = gn.IsAfterGrace, CrossStaffIndex = gn.CrossStaffIndex };
                    }
                }
                if (ib is not null)
                {
                    measures[m] = measures[m] with { Items = ib.MoveToImmutable() };
                    anyMeasure = true;
                }
            }
            if (anyMeasure)
            {
                vb[v] = vb[v] with { Measures = measures.MoveToImmutable() };
                anyVoice = true;
            }
        }
        return anyVoice ? vb.MoveToImmutable() : voices;
    }

    /// <summary>
    /// Builds the annotations on a grace note that ask for NO COLUMN of their own — the ones
    /// a grace note can carry although it is not a measure item. Today: the rehearsal mark.
    /// (The string number is the other one, and it is not built here because it is not a grob
    /// at all — it rides <see cref="GraceHeadInfo.StringNumber"/> into the fret resolver.)
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS IS NOT "one annotation family got lucky". LilyPond consists Mark_engraver in
    /// the SCORE context (ly/engraver-init.ly:729 <c>\name Score</c>, :764), so a mark's
    /// grob never belonged to the note's Voice and a grace being a Voice of its own cannot
    /// reach it; Lily# says the same by building the mark with NO <c>itemIndex</c>
    /// (<see cref="CollectArticulations"/> — "a rehearsal mark belongs to the BAR").
    /// A grace note therefore has nothing a mark needs, which is exactly why this one works
    /// while <c>@staccato</c> and <c>@text</c> — which need the note's column, and a grace
    /// note has no <c>itemIndex</c> to give them — are still dropped and reported (LYS4020).
    /// MEASURED on LilyPond 2.26.0, scratch/p298/lpmark.svg: <c>\grace { d'8^\markup{x}
    /// \mark "P" }</c> prints both, and the P is the half this restores.
    /// <para>
    /// ⚠️ The position de-dupe is the one <see cref="CollectArticulations"/> explains and is
    /// doing the same real work here: one written part collected onto BOTH a staff and a tab
    /// walks its grace once per staff, and one written mark is one printed mark.
    /// </para>
    /// </remarks>
    private void CollectGraceColumnlessAnnotations(
        IEnumerable<SyntaxNode> annotations, int measureIndex)
    {
        foreach (var annotation in annotations)
        {
            if (annotation is not MusicMarkSyntax mark
                || !Semantics.GraceBodySupport.NeedsNoColumn(annotation)
                || Semantics.AnnotationValues.Rehearsal(mark, out _) is not { } label)
                continue;
            if (!MusicMarkExistsAt(mark.SourceStart))
                _musicMarks.Add(new MusicMarkItem(
                    MusicMarkType.Rehearsal, label, measureIndex, mark.SourceStart));
        }
    }
}
