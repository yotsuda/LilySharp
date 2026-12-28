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

using System.Xml.Linq;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.MusicXml;

/// <summary>
/// Exports a syntax tree to MusicXML format.
/// Supports multi-section/multi-part scores, ties, slurs, grace notes,
/// dynamics, and ornaments.
/// </summary>
public sealed class MusicXmlExporter
{
    // Divisions per quarter note. 24 is divisible by 2/3/4/6/8/12, so triplets and notes down to
    // 32nds get exact integer <duration> values — 4 truncated a triplet eighth to 1 and a 32nd to 0.
    // Whatever 24 cannot say exactly — a quintuplet's fifth of a beat, a 64th — raises the score's
    // own number to the least that can (Export): truncated, a voice in fives ran short of its bar
    // and every note after it stood early (Dichterliebe 8: 0.375 for the 0.4 of a beat written).
    private const int DefaultDivisions = 24;
    private const long MostDivisions = 1_000_000;
    private int _divisions = DefaultDivisions;
    private long _neededDivisions = DefaultDivisions;

    private int _currentOctave = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;
    private int _currentStep = RelativeOctave.FrameStartStep;     // c=0..b=6, for LilyPond relative-octave resolution (mirrors MidiExporter)
    // Octave mode (mirrors MeasureCollector): false = relative (default), true =
    // `octave absolute` ('/, are offsets from a fixed anchor, no carry). The anchor is
    // normally C4 but is set per-member while stacking an arpeggio (`<< … >>`).
    private bool _octaveAbsolute;
    private int _octaveAnchor = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;

    // The part's RELATIVE-frame anchor (its `octave N`, else 3 — no clef or preset), and the instrument's
    // written→sounding shift for <transpose>. Both come from the part header; see
    // ApplyPartHeader. ⚠️ _octaveAnchor above is the ABSOLUTE-mode base and is a DIFFERENT
    // rule — only an explicit `octave N` moves it.
    private int _partAnchorOctave = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;
    private string _partPedalStyle = "bracket";
    // The sostenuto's own style under the part's (Svg.Model.PedalStyles, 2026-11-13): mixed
    // under the bracket style, so its <pedal> says line and sign.
    private string _partSostenutoStyle = "mixed";
    // The parts whose sustain pedal is down: an '@sustain' there is a change (ProcessDirectionName).
    // By name: a voice span writes its later voices into a scratch part of the same part.
    private readonly HashSet<string> _sustainDown = new(StringComparer.Ordinal);
    private string? _pedalPart;
    private int _partTransposeSemitones;
    // …and the share of it the document's <transpose> states: the instrument's alone, the
    // header clef's octave being in the pitches (MusicXmlPart.PitchOctaveShift).
    private int _partTransposeWritten;
    private bool _initialOctaveAbsolute; // file-level default, restored per part
    private bool _tieToNextNote;      // a tie was seen; the next note/chord ends it (gets tie-stop)
    private Fraction _defaultDuration = Fraction.Quarter;

    // Active tuplet nesting: (actual, normal) = "actual notes in the time of normal"
    // (a triplet is (3, 2)). Scales note durations and drives <time-modification>.
    private readonly Stack<(int Actual, int Normal)> _tupletStack = new();
    private int _measureNumber = 1;
    // Anacrusis (partial) state: the pickup pending is _bars.Partial (Semantics.BarContext —
    // the page's rule: a `partial` arms it, the bar line that closes a bar spends it); while
    // one is open, accumulate the duration written into it and auto-close the implicit
    // measure once it reaches the declared length (the page's MeasureBuilder.AddItem
    // auto-complete). _justAutoClosedPickup absorbs a written barline that immediately
    // follows the auto-close, so no empty measure is emitted. Until 2026-10-03 (p755,
    // owner's decision A2) the pickup was two fields of this exporter's own and a bar line
    // did NOT spend it: a short pickup (`partial 2  c4 | d4 e f g |`) ran on across the `|`
    // and closed after the d4, where the page, the MIDI and the twin close it at the `|`.
    private Fraction _pickupAccumulated = Fraction.Zero;
    private bool _justAutoClosedPickup;
    // A block just closed its last bar and handed back an EMPTY measure: a `voice { } { }`
    // span (ProcessParallelVoices), or a repeat pass that ended on a full bar
    // (CloseFullBarAtPassEnd). The `|` written after the block closes that bar — time has
    // passed since the boundary — so it must not read the empty measure as the second half
    // of a `| |` pair: every `voice { … } { … } |` wrote a blank bar of rest after it (a
    // two-bar repro exported four measures). Cleared at the next barline and by
    // FlushCurrentMeasure.
    private bool _barClosedByBlock;
    // …and that last bar was closed by the span's OWN bar line, the first voice's, which is
    // the staff's (the page: MeasureModel.IsInsideNonLeadVoice; the MIDI: MidiExporter.
    // _spanClosedAt). A `|` written after the span is then the second of a pair — an EMPTY bar
    // — and not the line that closes the span's bar: `voice { c'1 | } { e'1 | } | d'1 | g'1 |`
    // is four bars on the page and was three measures here, a bar short from there on
    // (MEASURED 2026-11-12, Lab sessions/p1226/md/eval2/left3). LILYSHARP-OWN. Never a drum
    // chart's (the line after one confirms its bar) and never a span a later voice outruns.
    private bool _spanEndedOnBarLine;
    // Whether a bar line has been met since this scope (part / section) opened — a `|:`
    // that opens the scope closes nothing, one met later pairs like a bare `|`
    // (MidiExporter.ProcessSequence's atScopeStart, MeasureBuilder._atScopeStart).
    private bool _barSeenInScope;
    private MusicXmlMeasure? _currentMeasure;
    private MusicXmlPart? _currentPart;
    private MusicXmlDocument? _document;

    /// <summary>The document under construction. It is created at the top of the
    /// build and stays non-null for the whole emit phase, so the emit helpers reach
    /// it through this checked accessor: a violated invariant throws a clear error
    /// instead of a bare <see cref="System.NullReferenceException"/>, and the
    /// nullable analysis no longer needs a scattering of null-forgiving <c>!</c>.</summary>
    private MusicXmlDocument Document =>
        _document ?? throw new System.InvalidOperationException(
            "MusicXmlExporter: the document was accessed before the build created it.");

    private int _tempo = 120;
    private double? _tempoExact;   // the count with its fraction (tempo 4 = 131.8), or null
    // The meter in force (the pair, the additive numerator's text, `time none`) and the score's
    // home meter a section reverts to: Semantics.BarContext, the one spelling of those rules
    // (REFACTOR_PLAN stage C3; the MIDI moved first). The pickup is still this exporter's own —
    // it spends it by the duration written into the implicit measure (MaybeClosePickup), a
    // different rule from the MIDI's and the page's bar-line spending (see the type's remarks).
    private readonly Semantics.BarContext _bars = new();
    // The meter as the document states it — one tuple, so a written <time> can be told from a repeat.
    private (int Beats, string? BeatsText, int BeatType, bool Senza) RunningTime
        => (_bars.Meter.Beats, _bars.Meter.BeatsText, _bars.Meter.BeatType, _bars.SenzaMisura);
    private int _keyFifths = 0;
    private string _keyMode = "major";
    private string _clefSign = "G";
    private int _clefLine = 2;
    private int? _clefOctaveChange; // ±1 for the _8 / ^8 clefs

    // What the document has already SAID about key / time / clef, so a change can be
    // told from a repeat. Until 2026-08-17 nothing here was written twice: the opening
    // measure carried an <attributes> and every later key, time and clef change was
    // dropped, which is how a 3/4 bar came out declared 4/4.
    // ⚠️ THIS IS A SECOND SPELLING of what the measures already hold (RULES §7.7), kept
    // deliberately: the document's own copy is spread over the part's measures, and
    // finding the last one that stated a key means walking back through them on every
    // change. It goes away the day a measure can carry its attributes as a delta of the
    // one before it. Observed by MusicXmlAttributeChangeTests, whose last case fails if
    // this record is ever ahead of or behind what the measures say.
    private (int Fifths, string? Mode, string? Custom)? _writtenKey;
    private (int Beats, string? BeatsText, int BeatType, bool Senza)? _writtenTime;
    private (string Sign, int Line, int? OctaveChange)? _writtenClef;
    // ⚠️ PER PART (2026-09-29): the three above are the part being written's, and
    // EnsurePart swaps them in and out here. Until then one triple served every part, so the
    // SECOND part of a section that states `time 3/4` saw "3/4 already written" — by the
    // first part — and got no <time> at all, while each part's opening bar repeated its clef
    // because the other part's clef was the last one "written" (MEASURED, Lab
    // sessions/p684/probes/silentmeter2: bass B and C with no <time>, both parts' C with a
    // second <clef>).
    private readonly Dictionary<string, ((int Fifths, string? Mode, string? Custom)? Key,
        (int Beats, string? BeatsText, int BeatType, bool Senza)? Time,
        (string Sign, int Line, int? OctaveChange)? Clef)> _writtenByPart = new();
    // The score's own signature, captured after the metadata pass. (Its own METER is captured
    // at the same spot and reverted at the same boundary — _bars.CaptureHome / RevertToHome.
    // See ScoreHomeMeter: the collector reverts both at a section boundary, and this exporter
    // reverted neither until 2026-08-31 — a mid-section `time 3/4` leaked into every following
    // section of the exported document.)
    private (int Fifths, string Mode, string? Custom)? _homeKey;
    // A change seen after the bar had started. The measure carries ONE attributes slot,
    // rendered at its head, so writing it here would move the change a bar early; it
    // waits for the next measure instead.
    private bool _attributesDirty;
    private string? _keyCustomXml;  // non-traditional key (encoded pairs)
    private string? _noteFrameSpec; // @diagram(...) on the note being written
    private int[] _partTuning = Tablature.Tunings.Guitar; // what a symbol-less @chord(x32010) is named on
    private TuningType? _partFrettedTuning;  // the part's fretted instrument: a diagram's tuning when the layout names none
    private (bool Read, Semantics.ChordDiagramScope Scope, string? TuningWord, Music.ChordShapeTable? Table, int Capo) _diagramsWord;  // the score's chordDiagrams scope and chordTuning word, the file's shape table and capo, read once
    private MusicXmlNote? _lastPitchedNote; // hammer-on/pull-off start anchor
    private string? _pendingLineStop;       // "glissando" | "slide": stop lands on the NEXT note
    private string? _chordArpeggio;         // "arpeggiate" | "non-arpeggiate" for the chord being written
    private readonly List<MusicXmlNote> _chordMembers = new(); // members of the chord being written
    private readonly List<MusicXmlNote> _lastEmittedNotes = new(); // last note (1) or chord (N) — a following '~' node ties all of them
    // The notes carrying a tie-start that nothing has ended yet. Kept as the NOTES and
    // not as a flag, because the pair is decided at the NEXT onset: a start is written
    // before its continuation is known, so an unmatched one has to be taken back.
    private readonly List<MusicXmlNote> _tieOpen = new();

    // Track parts across sections for multi-section support
    private readonly Dictionary<string, MusicXmlPart> _partsByName = new();

    // Part-option transpose for the part being written: the WRITTEN pitch is
    // respelled and the key signature shifts with it.
    private SyntaxNode? _root;
    private (int step, int alt, int oct)? _currentTranspose;

    /// <summary>Applies the chromatic transpose to an already-absolute written pitch —
    /// the ONE funnel for notes and degree members alike. (A phrase-scoped DIATONIC
    /// shift was applied here first, in the written key, until the reference interval
    /// argument that armed it was removed 2026-08-28.)</summary>
    private (int step, int alter, int octave) ApplyWrittenTransforms(int step, int alter, int octave)
    {
        if (_currentTranspose is { } tr)
        {
            // Respelled as the key in force is (KeyRespell; session 1363): a clarinet in A over
            // D♭ major reads E major, its notes spelled in it.
            var (ts, ta, to) = PitchTransposer.RespellInterval(tr.step, tr.alt, tr.oct, KeyRespell());
            (step, alter, octave) = PitchTransposer.Transpose(step, alter, octave, ts, ta, to);
        }
        return (step, alter, octave);
    }

    /// <summary>The fifths the part's transpose is respelled by in the key in force, as the page
    /// does it (Svg.Collector.OctaveContext.ArmKey): 0, or ±12 where the key would print eight
    /// or more sharps or flats.</summary>
    private int KeyRespell()
        => _currentTranspose is { } trk && !OnPercussionStaff
            ? PitchTransposer.KeyRespellFor(_keyFifths + PitchTransposer.KeySignatureFifthsShift(trk.step, trk.alt))
            : 0;

    // Phrase auto-transpose (movable motif): a phrase written in the score's home
    // key is respelled into whatever key is in effect where it is referenced.
    // _ambientTonic tracks the running key (reset to home per voice and section,
    // advanced by key changes); the reference composes the home→ambient interval
    // onto _currentTranspose for the phrase body.
    private KeyTonic _homeTonic = KeyTonic.CMajor;
    private KeyTonic _ambientTonic = KeyTonic.CMajor;

    // Variable/phrase resolution
    private readonly Dictionary<string, SyntaxNode> _variables = new();
    // Phrases open on the current expansion chain — a reference to one already
    // active is a cycle (x -> y -> x, or longer) and is NOT re-expanded, so a
    // recursive phrase renders its acyclic prefix instead of overflowing the stack.
    // The cycle itself is reported once by PhraseCycleValidator. Matches the MIDI
    // exporter's _activePhrases and the collector's ExpandVariable guard.
    private readonly HashSet<string> _activePhrases = new();

    // drummap { } per-score overrides, built lazily off the root.
    private Dictionary<string, DrumInfo>? _drumOverridesCache;
    private bool _drumOverridesBuilt;
    private Dictionary<string, DrumInfo>? DrumOverridesMap
    {
        get
        {
            if (!_drumOverridesBuilt && _root != null)
            {
                _drumOverridesCache = DrumOverrides.Build(_root);
                _drumOverridesBuilt = true;
            }
            return _drumOverridesCache;
        }
    }

    /// <summary>
    /// The <c>form</c> to write, or null for the default (<see cref="ScoreForms.Primary"/>).
    /// </summary>
    /// <remarks>
    /// One document carries one arrangement, the way one <c>.mid</c> does, so a file with
    /// several movements takes one export per movement (<c>lysc xml --score</c> /
    /// <c>--all</c>).
    /// </remarks>
    public FormDeclarationSyntax? Form { get; init; }

    /// <summary>
    /// The <c>score</c> being written, or null to resolve it from the tree (the one whose
    /// form is being written, else the first).
    /// </summary>
    public RenderSpec? Score { get; init; }

    /// <summary>
    /// The part a section that declares no <c>partName { }</c> block belongs to: the one
    /// part the score engraves, or null when the score names none or several.
    /// </summary>
    /// <remarks>
    /// The same reading the MIDI takes, and for the same reason — a bare section is music no
    /// block claims, and <c>score { staff bl }</c> is the only statement of whose it is.
    /// ⚠️ Only when the score names exactly ONE part: two parts means the page draws the same
    /// music in two registers and a single stream cannot be both.
    /// </remarks>
    private string? _bareSectionOwner;

    /// <summary>Exports the tree to a MusicXML file at <paramref name="path"/> and
    /// returns a summary (part / measure counts). The intermediate document model is
    /// an implementation detail.</summary>
    public (int Parts, int Measures) ExportToFile(SyntaxTree tree, string path)
    {
        var doc = Export(tree);
        doc.Save(path);
        return (doc.Parts.Count, doc.Parts.Sum(p => p.Measures.Count));
    }

    /// <summary>
    /// The <c>layout { }</c> switches of the score being written — its layout reference over
    /// the file's default, the page's reading (<see cref="Semantics.LayoutPlanReader"/>) — or,
    /// with no score chosen, the file's first score's. Read once.
    /// </summary>
    private Semantics.LayoutPlan ScoreLayoutPlan()
    {
        if (_scoreLayoutPlan is { } read)
            return read;
        var plan = Semantics.LayoutPlan.Default;
        if (_root != null)
        {
            plan = Score is { } score
                ? Semantics.LayoutPlanReader.ResolveFor(_root, score)
                : Semantics.LayoutPlanReader.Resolve(_root,
                    _root.DescendantNodes().OfType<RenderDeclarationSyntax>().FirstOrDefault());
        }
        return (_scoreLayoutPlan = plan);
    }

    private Semantics.LayoutPlan? _scoreLayoutPlan;

    /// <summary>
    /// The tuning an <c>@chord</c>'s diagram draws on in the exported score (owner's decisions
    /// 2026-09-28, 2026-10-31): the part's fretted instrument, else the score's
    /// <c>layout { chordTuning T }</c> — the <see cref="Score"/> being written (its layout
    /// reference over the file's default), else the file's first score, the page's reading
    /// (<see cref="Semantics.LayoutPlanReader"/>) — else the guitar; null under
    /// <c>chordDiagrams none</c>.
    /// </summary>
    private TuningType? DiagramTuning()
    {
        if (!_diagramsWord.Read && _root != null)
        {
            var plan = ScoreLayoutPlan();
            _diagramsWord = (true, plan.ChordDiagrams, plan.ChordTuning, plan.ChordDiagramTable, plan.Chords.Capo);
        }
        return Semantics.ChordDiagramsKey.Resolve(_diagramsWord.Scope, _diagramsWord.TuningWord, _partFrettedTuning);
    }

    /// <summary>The exported score's capo fret (read with <see cref="DiagramTuning"/>), 0 for
    /// none: a diagram is the pressed shape, a <c>diagram(…)</c> item's strings sound that many
    /// semitones higher. The <c>&lt;harmony&gt;</c> stays the sounding chord (data).</summary>
    private int DiagramCapo
    {
        get
        {
            DiagramTuning();
            return _diagramsWord.Capo;
        }
    }

    /// <summary>The exported score's <c>chordDiagrams all</c> (read with
    /// <see cref="DiagramTuning"/>, which is always asked first): every chord name draws a
    /// diagram, its written shape else the default.</summary>
    private bool DiagramsAll => _diagramsWord.Scope == Semantics.ChordDiagramScope.All;

    /// <summary>The exported score's layout shape table (read with <see cref="DiagramTuning"/>):
    /// the chords that draw wherever they are named, or null.</summary>
    private Music.ChordShapeTable? DiagramTable => _diagramsWord.Table;

    /// <summary>What this export could not write as written — said, not dropped (review 2026-12-21:
    /// MusicXML had no such channel, where the LilyPond twin and the MIDI file have one).</summary>
    public IReadOnlyList<string> Warnings => _warnings;
    private readonly List<string> _warnings = [];

    internal MusicXmlDocument Export(SyntaxTree tree)
    {
        var document = ExportAtDivisions(tree);
        if (_neededDivisions > MostDivisions)
        {
            // Past the most: every length is cut to the division below, and a voice can run short
            // of its bar, so the notes after it stand early in a reader.
            _warnings.Add($"some lengths in this score need more than {MostDivisions:N0} divisions of a quarter: "
                + $"they are written to the nearest of {_divisions} below, and a voice may come out short of its bar");
            return document;
        }
        // Asked of a fresh exporter, the score's state being this one's to spend once.
        if (_neededDivisions == _divisions)
            return document;
        return new MusicXmlExporter { Form = Form, Score = Score, _divisions = (int)_neededDivisions, _neededDivisions = _neededDivisions }
            .ExportAtDivisions(tree);
    }

    private MusicXmlDocument ExportAtDivisions(SyntaxTree tree)
    {
        _diagramsWord = default;
        _scoreLayoutPlan = null;
        _document = new MusicXmlDocument { Divisions = _divisions };
        _pageModel = null;
        _tempoStated = false;
        _tempoWordsAlone = null;

        var root = tree.GetRoot();
        _root = root;
        _tree = tree;
        // Every section's voices and canonical bar count (SectionBarCounts, the semantic
        // counter): a part voice that writes fewer bars than its section-mates is padded
        // with silent measures when its span ends (PadVoice), as the page pads its staff.
        _sectionBars = Svg.Collector.SectionBarCounts.BuildSemanticIndex(root);
        _meterPlan = Svg.Collector.SectionMeterPlan.Build(root);
        _bareSectionOwner = RenderSpecParser.SingleEngravedPart(tree, Score, Form);
        _playedSpec = RenderSpecParser.PlayedSpec(tree, Score, Form);
        // A score of rows alone: the page's automatic one-line staff (RenderSpecParser.AutoStaffPart)
        // is here the row's own part (EmitRowAsItsOwnPart), given the staff's one line — that part
        // already holds the rows' bars, meters, signs and harmonies (docs/row-staff-design.md).
        _rowsStaffLines = false;
        if (_playedSpec is { } played && played.Items.Any(i => i is SingleStaffSpec s && RenderSpecParser.IsAutoStaff(s.Staff.VoiceName)))
        {
            _playedSpec = played with { Items = [.. played.Items.Where(i => !(i is SingleStaffSpec s && RenderSpecParser.IsAutoStaff(s.Staff.VoiceName)))] };
            _rowsStaffLines = true;
        }
        _placedChordRows = RenderSpecParser.PlacedChordRows(_playedSpec);
        _flatRows = FlatChordRows.Of(root, _placedChordRows);
        ReadCarryRefusals(tree);
        _pendingChordRows.Clear();
        _playStartMeasure.Clear();
        _musicNavMarks.Clear();
        _openAtBarEnd.Clear();
        _writtenByPart.Clear();
        (_writtenKey, _writtenTime, _writtenClef) = (null, null, null);
        _linesByPart.Clear();
        _currentPartName = null;
        _homeTonic = ScoreHomeKey.Read(root);
        _ambientTonic = _homeTonic;

        // Check if there are section declarations (multi-part)
        var hasSections = root.DescendantNodes().OfType<SectionDeclarationSyntax>().Any();

        if (!hasSections)
        {
            // Simple single-part mode — collect metadata first, then process music
            CollectMetadata(root);
            _ambientTonic = _homeTonic; // CollectMetadata walked every key; re-arm
            _currentPart = new MusicXmlPart { Name = "Part 1" };
            Document.Parts.Add(_currentPart);
            StartNewMeasure(addAttributes: true);
            ProcessNode(root);
            FlushCurrentMeasure();
        }
        else
        {
            // Multi-section mode: collect metadata first, then process sections
            CollectMetadata(root);
            _ambientTonic = _homeTonic; // CollectMetadata walked every key; re-arm
            // The score's own signature, now that the pass takes only the top-level ones.
            // A section reverts to it before stating a key of its own, the way its
            // auto-transpose baseline reverts to _homeTonic just above.
            // ⚠️ THE FILE'S, not a part header's (2026-11-15). CollectMetadata walks a part
            // header's `key` as a top-level one, so the last part to write a key gave every
            // part its key: `key f major` beside `part a { key d major }` exported a AND b in D
            // major, where the page and the twin print b in F. A part's own key is its home
            // (PartHomeKey), read where the part's play opens.
            _homeKey = FileHomeKey(root);
            _openingTempo = (_tempo, _tempoExact, _tempoStated, _tempoBeatUnit, _tempoBeatDots, _tempoHiddenWords, _tempoMarking, _tempoWordsAlone);
            _bars.CaptureHome();
            BuildSectionHeaderRegistry(root);
            ProcessSections(root);
            NumberTheBarsASignCuts();
            FillTheShortMeasuresOthersWriteWhole();
            // A flat top-level chord track's bars past the music (FlatChordRows.Rest), then the
            // chord rows, once every part has written its bars (their measures are the rows' homes).
            EmitFlatRowsPastTheMusic();
            EmitPendingChordRows();
        }
        SpreadRepeatSignsToEveryPart();
        WriteTheMusicsNavigationMarks();
        FlushHeldScripts();
        FinishOpenSpans();
        WriteCapo();
        WriteBeams(tree, hasSections);
        WriteTab(tree);
        WriteStaffLines();
        WriteLyrics(tree);
        // The score's parts in the score's order BEFORE what is written on "the first part":
        // the section labels went to the book's first declared part, so a part sheet of any
        // other part had none (grammar evaluation 4, 2026-11-13).
        KeepTheScoresParts();
        OrderThePartsAsTheScore();
        if (hasSections)
            WriteSectionLabels(tree);
        WritePartNames();
        MergeGrandStaves();
        WritePartGroups();

        return _document;
    }

    /// <summary>
    /// A score named for this document holds the parts it engraves, as its page and its MIDI do.
    /// Until 2026-11-04 every part of the book was written whichever score was asked for, so
    /// <c>lysc xml</c> of a book of two scores wrote the same file twice under two names.
    /// </summary>
    private void KeepTheScoresParts()
    {
        if (Score == null)
            return;
        var kept = new HashSet<string>(Score.EngravedPartNames, StringComparer.Ordinal);
        kept.UnionWith(_placedChordRows.Select(RowsOwnPart));
        var gone = new List<MusicXmlPart>();
        foreach (var (name, part) in _partsByName)
            if (!kept.Contains(name) && Document.Parts.Remove(part))
                gone.Add(part);
        CarryTheTemposOf(gone);
    }

    /// <summary>
    /// A tempo is the score's, and the walk writes each one once — in the part that reaches it
    /// first. When that part is not on this score (a part sheet), its tempo marks move to the
    /// score's first part, bar for bar. Until 2026-11-14 they went with the part: the alto's
    /// sheet lacked the "Broadly ♩ = 84" the trumpet's music states (grammar evaluation 4).
    /// </summary>
    private void CarryTheTemposOf(List<MusicXmlPart> gone)
    {
        if (Document.Parts.Count == 0)
            return;
        var lead = Document.Parts[0].Measures;
        static bool IsTempo(MusicXmlDirection d) => d.Tempo != null || d.TempoWordsAlone != null;
        foreach (var part in gone)
            for (int i = 0; i < part.Measures.Count && i < lead.Count; i++)
                foreach (var tempo in part.Measures[i].Directions.Where(IsTempo))
                    if (!lead[i].Directions.Any(d => IsTempo(d) && d.Offset == tempo.Offset))
                        lead[i].Directions.Add(tempo);
    }

    /// <summary>
    /// The parts in the score's order — its staves from the top, a part on two staves where
    /// its first stands — and the parts the score does not engrave after them, as declared.
    /// Until 2026-11-14 the order was the book's declarations whatever the score said
    /// (grammar evaluation 4: Flute, Clarinet, Percussion, Bass Cl. … for a score that
    /// engraves Piccolo, Flute, Alto Flute …).
    /// </summary>
    private void OrderThePartsAsTheScore()
    {
        if (_playedSpec == null)
            return;
        var rank = new Dictionary<MusicXmlPart, int>();
        foreach (var name in StaffNames(_playedSpec.Items))
            if (_partsByName.TryGetValue(name, out var part))
                rank.TryAdd(part, rank.Count);
        if (rank.Count == 0)
            return;
        var ordered = Document.Parts
            .Select((part, index) => (part, index))
            .OrderBy(p => rank.GetValueOrDefault(p.part, int.MaxValue)).ThenBy(p => p.index)
            .Select(p => p.part).ToList();
        Document.Parts.Clear();
        Document.Parts.AddRange(ordered);
    }

    /// <summary>The played score is one of rows alone, whose page draws its automatic one-line
    /// staff: a row's own part takes the staff's one line and prints no name.</summary>
    private bool _rowsStaffLines;

    /// <summary>The name of the part a lead sheet's chord row is written into.</summary>
    private static string RowsOwnPart(string row) => row + " (chords)";

    /// <summary>
    /// The score's staff groups as <c>&lt;part-group&gt;</c>s (<see cref="MusicXmlDocument.PartGroups"/>),
    /// read off the played score as the page draws them: every <c>grandStaff</c>,
    /// <c>staffGroup</c> and <c>choirStaff</c>, at any depth, over the parts its staves are —
    /// a grand staff merged into one part (MergeGrandStaves) is a part, not a group. Until
    /// 2026-09-30 a <c>staffGroup</c> or <c>choirStaff</c> wrote nothing and a reader drew
    /// its staves ungrouped.
    /// </summary>
    private void WritePartGroups()
    {
        if (_playedSpec == null)
            return;
        void Walk(IEnumerable<Svg.Collector.RenderItemSpec> items)
        {
            foreach (var item in items)
            {
                if (item is not Svg.Collector.GrandStaffRenderSpec g)
                    continue;
                var indices = PartsOf(g.GrandStaff.Members)
                    .Select(p => Document.Parts.IndexOf(p)).Where(i => i >= 0).Distinct().Order().ToList();
                // A group over one part says nothing; a group whose parts are not a run cannot be
                // written as one.
                if (indices.Count >= 2 && indices[^1] - indices[0] == indices.Count - 1)
                {
                    var (symbol, barline) = g.GrandStaff.Type switch
                    {
                        Svg.Model.StaffGroupType.GrandStaff => ("brace", true),
                        Svg.Model.StaffGroupType.ChoirStaff => ("bracket", false),
                        _ => ("bracket", true),
                    };
                    Document.PartGroups.Add((Document.Parts[indices[0]], Document.Parts[indices[^1]], symbol, barline));
                }
                Walk(g.GrandStaff.Members);
            }
        }
        Walk(_playedSpec.Items);
    }

    /// <summary>The exported parts a group's staves show, a merged grand staff's lower part
    /// answering as the one part it became.</summary>
    private IEnumerable<MusicXmlPart> PartsOf(IEnumerable<Svg.Collector.RenderItemSpec> members)
    {
        foreach (var name in StaffNames(members))
            if (_partsByName.TryGetValue(name, out var part))
                yield return Document.Parts.Contains(part) ? part
                    : _mergedInto.GetValueOrDefault(part) ?? part;
    }

    private static IEnumerable<string> StaffNames(IEnumerable<Svg.Collector.RenderItemSpec> members)
    {
        foreach (var member in members)
            switch (member)
            {
                case Svg.Collector.SingleStaffSpec s: yield return s.Staff.VoiceName; break;
                case Svg.Collector.TabStaffSpec t: yield return t.Staff.VoiceName; break;
                case Svg.Collector.CondensedStaffSpec c: foreach (var n in c.PartNames) yield return n; break;
                case Svg.Collector.CombinedStaffSpec c: foreach (var n in c.PartNames) yield return n; break;
                case Svg.Collector.GrandStaffRenderSpec g: foreach (var n in StaffNames(g.GrandStaff.Members)) yield return n; break;
            }
    }

    /// <summary>A merged grand staff's lower part → the upper part it was merged into.</summary>
    private readonly Dictionary<MusicXmlPart, MusicXmlPart> _mergedInto = new();

    /// <summary>The played score's staff items, grand-staff members included, in score order.</summary>
    private static IEnumerable<Svg.Collector.RenderItemSpec> FlatItems(IEnumerable<Svg.Collector.RenderItemSpec> items)
    {
        foreach (var item in items)
        {
            yield return item;
            if (item is Svg.Collector.GrandStaffRenderSpec g)
                foreach (var member in FlatItems(g.GrandStaff.Members))
                    yield return member;
        }
    }

    /// <summary>
    /// Each part's <c>&lt;part-name&gt;</c> is the label the page gives its staff — the score's
    /// <c>staff rh "Right"</c>, else the part's <c>part vo "Vocal"</c>, else its instrument's
    /// (<c>StaffSpec.InstrumentName</c>, RenderSpecParser's one reading) — and the id only when
    /// the page gives none. Until 2026-09-30 it was always the id (LilySharp-Omr
    /// docs/repro/musicxml-exporter-bugs.md #5).
    /// </summary>
    private void WritePartNames()
    {
        if (_playedSpec == null)
            return;
        foreach (var item in FlatItems(_playedSpec.Items))
        {
            var staff = item switch
            {
                Svg.Collector.SingleStaffSpec s => s.Staff,
                Svg.Collector.TabStaffSpec t => t.Staff,
                _ => null,
            };
            if (staff == null || !_partsByName.TryGetValue(staff.VoiceName, out var part))
                continue;
            if (staff.InstrumentName is { } label)
                part.DisplayName ??= label;
            // The short name (`part vn1 "Violin I" "Vn. I"`) is MusicXML's part-abbreviation.
            if (staff.ShortInstrumentName is { } abbreviation)
                part.Abbreviation ??= abbreviation;
            else if (staff.PresetName is { } preset)
                part.UnprintedName ??= preset;
        }
    }

    /// <summary>
    /// A section's label as the page draws it at the section's first bar — a boxed (or, under
    /// <c>layout { sectionLabels plain }</c>, a bare) label, and none under <c>none</c> — as a
    /// <c>&lt;rehearsal&gt;</c> direction on the first part's bar. The labels are the page's
    /// own (<c>Measure.SectionLabel</c>: the section-label rule, repeats and all). Until
    /// 2026-09-30 the file had none (LilySharp-Omr docs/repro/musicxml-exporter-bugs.md #4).
    /// </summary>
    private void WriteSectionLabels(SyntaxTree tree)
    {
        if (_playedSpec is not { } spec || Document.Parts.Count == 0)
            return;
        var page = PageModel(tree, spec);
        var style = page.LayoutPlan.SectionLabels;
        if (style == Semantics.SectionLabelStyle.None)
            return;
        var staff = page.StaffGroups.SelectMany(g => g.Staves).FirstOrDefault(s => !s.IsTextRow);
        if (staff == null)
            return;
        var measures = Document.Parts[0].Measures;
        var pageMeasures = staff.PrimaryVoice.Measures;
        for (int i = 0; i < pageMeasures.Length && i < measures.Count; i++)
            if (pageMeasures[i].SectionLabel is { Length: > 0 } label)
                measures[i].Directions.Insert(0, new MusicXmlDirection
                {
                    Rehearsal = label,
                    RehearsalEnclosure = style == Semantics.SectionLabelStyle.Plain ? "none" : "square",
                });
    }

    /// <summary>
    /// A <c>grandStaff { staff rh  staff lh }</c> is ONE part on two staves, as a piano part is
    /// written: the upper part's notes on staff 1, then a <c>&lt;backup&gt;</c> and the lower
    /// part's on staff 2 (voices 5–8, slurs numbered 2), with one <c>&lt;staves&gt;2</c> and a
    /// numbered clef for each. Until 2026-09-30 it was two unrelated parts (LilySharp-Omr
    /// docs/repro/musicxml-exporter-bugs.md #6); the importer splits it back
    /// (MusicXmlReader.SplitByStaff).
    /// </summary>
    /// <remarks>
    /// Only the plain piano shape is merged: a brace (<c>grandStaff</c>, not a bracket group)
    /// holding exactly two notation staves of two different parts with the same bar count and
    /// no tab. Anything else stays as separate parts, as before — and a pair whose staves are
    /// labelled apart stays two parts joined by a brace <c>&lt;part-group&gt;</c>, so both
    /// labels survive.
    /// </remarks>
    private void MergeGrandStaves()
    {
        _mergedInto.Clear();
        if (_playedSpec == null)
            return;
        foreach (var group in FlatItems(_playedSpec.Items).OfType<Svg.Collector.GrandStaffRenderSpec>())
        {
            var g = group.GrandStaff;
            if (g.Type != Svg.Model.StaffGroupType.GrandStaff || g.Members.Length != 2
                || g.Members[0] is not Svg.Collector.SingleStaffSpec upperSpec
                || g.Members[1] is not Svg.Collector.SingleStaffSpec lowerSpec
                || upperSpec.Staff.VoiceName == lowerSpec.Staff.VoiceName
                || !_partsByName.TryGetValue(upperSpec.Staff.VoiceName, out var upper)
                || !_partsByName.TryGetValue(lowerSpec.Staff.VoiceName, out var lower)
                || !Document.Parts.Contains(upper) || !Document.Parts.Contains(lower)
                || upper.Tab != null || lower.Tab != null
                || upper.Measures.Count != lower.Measures.Count || upper.Measures.Count == 0)
                continue;

            // Two staves labelled apart (`staff rh "Right"  staff lh "Left"`) keep their two
            // labels, as the page prints them: one merged part has one name, so they stay two
            // parts under a brace — MusicXML's other spelling of a grand staff. A member of a
            // grand staff gets no ensemble default (RenderSpecParser.ApplyEnsembleDefault), so
            // two labels here are the writer's.
            if (upper.DisplayName is { } upperLabel && lower.DisplayName is { } lowerLabel
                && upperLabel != lowerLabel)
                continue;   // WritePartGroups writes their brace

            for (int i = 0; i < upper.Measures.Count; i++)
            {
                var u = upper.Measures[i];
                var l = lower.Measures[i];
                NumberMidBarClefs(u, 1);
                NumberMidBarClefs(l, 2);
                SettleMidBarKeys(u, l);
                bool headCrosses = false;
                foreach (var n in u.Notes)
                    if (n.RawElement == null && !n.IsBackup)
                    {
                        headCrosses = n.IsChord ? headCrosses : n.CrossStaff;
                        n.Staff = headCrosses ? 2 : 1;
                    }

                if (u.Attributes != null)
                    u.Attributes.ClefNumber = 1;
                if (i == 0 || l.Attributes?.ClefSign != null)
                {
                    u.Attributes ??= new MusicXmlAttributes { Divisions = null };
                    u.Attributes.ClefNumber = 1;
                    if (i == 0)
                        u.Attributes.Staves = 2;
                    if (l.Attributes?.ClefSign is { } sign)
                        u.Attributes.Staff2Clef = (sign, l.Attributes.ClefLine, l.Attributes.ClefOctaveChange);
                }

                // A `%` is its hand's: a measure-style with no number is every staff's, so the
                // sign one hand writes alone names its staff. Until session 1407 the upper
                // hand's sign went out unnumbered — a reader repeated the lower hand's bar too,
                // over the notes it really plays — and the lower hand's did not go out at all.
                // Two hands starting (the same count) or stopping together stay one sign.
                var upperRepeat = u.Attributes?.MeasureRepeat is { } upperType
                    ? (Type: upperType, Bars: u.Attributes.MeasureRepeatBars) : ((string Type, int Bars)?)null;
                var lowerRepeat = l.Attributes?.MeasureRepeat is { } lowerType
                    ? (Type: lowerType, Bars: l.Attributes.MeasureRepeatBars) : ((string Type, int Bars)?)null;
                bool together = upperRepeat is { } both && lowerRepeat is { } other && both.Type == other.Type
                    && (both.Type != "start" || both.Bars == other.Bars);
                if (!together && (upperRepeat != null || lowerRepeat != null))
                {
                    u.Attributes ??= new MusicXmlAttributes { Divisions = null };
                    u.Attributes.MeasureRepeatNumber = upperRepeat != null ? 1 : null;
                    u.Attributes.Staff2MeasureRepeat = lowerRepeat;
                }

                // The upper hand's directions name their staff too: a stop that stands at the
                // bar's end (an @!ottava includes its note, owner's decision 2026-10-28) is no
                // note's neighbour, and only <staff> tells the reader whose line it ends.
                foreach (var d in u.Directions)
                    d.Staff ??= 1;
                foreach (var d in l.Directions)
                {
                    d.Staff = 2;
                    d.Number = 2;
                    u.Directions.Add(d);
                }

                if (l.Notes.Count == 0)
                    continue;
                int at = 0;
                foreach (var n in u.Notes)
                    if (n.RawElement == null && !n.IsChord && !n.IsGrace)
                        at += n.IsBackup ? -n.Duration : n.Duration;
                if (at > 0)
                    u.Notes.Add(new MusicXmlNote { IsBackup = true, Duration = at });
                foreach (var n in l.Notes)
                {
                    if (n.RawElement == null && !n.IsBackup)
                    {
                        headCrosses = n.IsChord ? headCrosses : n.CrossStaff;
                        n.Staff = headCrosses ? 1 : 2;
                        n.Voice = (n.Voice ?? 1) + 4;
                        n.SlurNumber = 2;
                        // …and its trill lines count on from 5, as its voices do, beside the upper staff's.
                        foreach (var wavy in n.TrillLine)
                            if (wavy.Attribute("number") is { } wavyNumber)
                                wavyNumber.Value = ((int)wavyNumber + 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    u.Notes.Add(n);
                }
            }
            // The one part answers to the brace's label, which may be written on either staff.
            upper.DisplayName ??= lower.DisplayName;
            upper.UnprintedName ??= lower.UnprintedName;
            Document.Parts.Remove(lower);
            _mergedInto[lower] = upper;
        }
    }

    /// <summary>
    /// The score's tab staves: each part the score shows as <c>tab</c> gets its TAB staff
    /// (<see cref="MusicXmlTab"/>) and every note the string and fret the PAGE's tab staff
    /// prints for it — the page's own string choice (<c>TabResolver.ResolveTabStrings</c>:
    /// written <c>\N</c>, the bar-long reuse, the fingering planner), read off the page's model
    /// and matched to the exported notes as <see cref="WriteBeams"/> matches its beams.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 a <c>tab gt</c> was not in the file at all — no TAB staff, no string,
    /// no fret (LilySharp-Omr docs/repro/musicxml-exporter-bugs.md #1).
    /// <para>
    /// A chord's members are paired with the exported chord's notes by pitch. A note below the
    /// fretboard, which the page hides on its tab staff, carries no fret.
    /// </para>
    /// </remarks>
    private void WriteStaffLines()
    {
        // A staff the score draws with other than five lines (`as lines N`) says so, or a
        // reader opens a one-line percussion staff with five (LilySharp-Omr feedback #18).
        // A part merged with its grand-staff partner has two staves and is left alone.
        void Walk(Svg.Collector.RenderItemSpec item)
        {
            switch (item)
            {
                case Svg.Collector.SingleStaffSpec s when s.Staff.Lines != 5:
                    if (_partsByName.TryGetValue(s.Staff.VoiceName, out var part)
                        && Document.Parts.Contains(part) && !_mergedInto.ContainsValue(part))
                        part.StaffLines = s.Staff.Lines;
                    break;
                case Svg.Collector.GrandStaffRenderSpec g:
                    foreach (var m in g.GrandStaff.Members) Walk(m);
                    break;
            }
        }
        if (_playedSpec is { } spec)
            foreach (var item in spec.Items)
                Walk(item);
    }

    private void WriteTab(SyntaxTree tree)
    {
        var spec = _playedSpec;
        if (spec == null)
            return;
        var tabSpecs = new List<Svg.Collector.TabStaffSpec>();
        var notationParts = new HashSet<string>(StringComparer.Ordinal);
        void Walk(Svg.Collector.RenderItemSpec item)
        {
            switch (item)
            {
                case Svg.Collector.TabStaffSpec t: tabSpecs.Add(t); break;
                case Svg.Collector.SingleStaffSpec s: notationParts.Add(s.Staff.VoiceName); break;
                case Svg.Collector.GrandStaffRenderSpec g:
                    foreach (var m in g.GrandStaff.Members) Walk(m);
                    break;
            }
        }
        foreach (var item in spec.Items)
            Walk(item);
        if (tabSpecs.Count == 0)
            return;

        var page = PageModel(tree, spec);
        var tabStaves = page.StaffGroups.SelectMany(g => g.Staves).Where(s => s.IsTab && s.Tuning.HasValue).ToList();
        var byPart = Document.Parts.ToDictionary(p => p, p => PrintingsBySource(p));

        for (int t = 0; t < tabStaves.Count && t < tabSpecs.Count; t++)
        {
            var staff = tabStaves[t];
            int[] tuning = Tablature.Tunings.GetTuning(staff.Tuning!.Value);
            int shift = Tablature.Tunings.SoundingShift(staff.TabSourceClef, staff.Transposition);
            var items = staff.Voices
                .SelectMany(v => v.Measures.SelectMany(m => m.Items))
                .Where(i => i is Svg.Model.NoteItem or Svg.Model.ChordItem && i.SourcePosition >= 0)
                .ToList();

            // The part whose notes these are: the one that wrote the most of them.
            var part = Document.Parts
                .Select(p => (Part: p, Hits: items.Count(i => byPart[p].ContainsKey(i.SourcePosition))))
                .Where(x => x.Hits > 0)
                .OrderByDescending(x => x.Hits)
                .Select(x => x.Part)
                .FirstOrDefault();
            if (part == null || part.Tab != null)
                continue;
            part.Tab = new MusicXmlTab(tuning.ToArray(), notationParts.Contains(tabSpecs[t].Staff.VoiceName));
            // The tab's frets count from the capo (2026-11-13), so its <staff-details> says
            // where the capo is, whether or not the part carries a chord frame (WriteCapo).
            if (staff.TabCapo > 0 && part.Measures.Count > 0)
                (part.Measures[0].Attributes ??= new MusicXmlAttributes { Divisions = null }).Capo = staff.TabCapo;

            var bySource = byPart[part];
            var seen = new Dictionary<int, int>();
            var lastDrawn = new Dictionary<int, List<MusicXmlNote>>();
            foreach (var item in items)
            {
                seen.TryGetValue(item.SourcePosition, out int k);
                seen[item.SourcePosition] = k + 1;
                if (!bySource.TryGetValue(item.SourcePosition, out var printings) || k >= printings.Count)
                    continue;
                var notes = printings[k];
                lastDrawn[item.SourcePosition] = notes;
                switch (item)
                {
                    case Svg.Model.NoteItem note when !note.TabOutOfRange:
                        notes[0].Tab = Fretted(note.Midi, note.StringNumber);
                        break;
                    case Svg.Model.ChordItem chordItem:
                        var free = chordItem.Notes.ToList();
                        foreach (var xmlNote in notes)
                        {
                            int midi = WrittenMidi(xmlNote);
                            int at = free.FindIndex(cn => cn.Midi == midi);
                            if (at < 0)
                                continue;
                            xmlNote.Tab = Fretted(free[at].Midi, free[at].StringNumber);
                            free.RemoveAt(at);
                        }
                        break;
                }
            }

            // A printing the page does not draw — a percent repeat's repetitions, which the
            // file writes out and the page shows as the sign — plays the same notes on the
            // same strings as the last one it does.
            foreach (var (position, drawn) in lastDrawn)
                foreach (var printing in bySource[position].Skip(seen[position]))
                    for (int i = 0; i < printing.Count && i < drawn.Count; i++)
                        printing[i].Tab ??= drawn[i].Tab;

            // A grace note is no page item: the page frets it from its own pitch and written
            // \N alone (SharedRenderer.GraceNotes' tab digits), and so does the file.
            foreach (var measure in part.Measures)
                foreach (var note in measure.Notes)
                    if (note.IsGrace && !note.IsRest && !note.IsUnpitched && note.Step != null && note.Tab == null
                        // Where no string frets it, it has no fret, as a page note off the TAB's
                        // range has none (TabOutOfRange). Until session 1444 a grace below the
                        // lowest string was written at fret 0, which no string gives, and the
                        // reader said so of Lily#'s own file (four bass books of the corpus; Lab
                        // sessions/p1444); until session 1446 one above the 24th fret was written
                        // past it on the lowest string.
                        && Tablature.Tunings.IsFrettable(WrittenMidi(note) + shift, tuning))
                    {
                        int? written = note.Technicals.FirstOrDefault(t => t.Name.LocalName == "string") is { } s
                                       && int.TryParse(s.Value, out int n) ? n : null;
                        note.Tab = Fretted(WrittenMidi(note), written);
                    }

            (int, int)? Fretted(int writtenMidi, int? stringNumber)
            {
                var (s, fret) = Tablature.Tunings.CalculateFret(writtenMidi + shift, tuning, stringNumber ?? 0);
                return fret < 0 ? null : (s, fret);
            }
        }
    }

    /// <summary>The page's model of the exported score — the one the SVG renders, with the
    /// score's own fonts / paper / layout references (SvgGenerator.CollectFor) — collected once
    /// for the passes that read the page (<see cref="WriteTab"/>, <see cref="WriteLyrics"/>).</summary>
    private Svg.Model.MultiStaffScore PageModel(SyntaxTree tree, Svg.Collector.RenderSpec spec)
        => _pageModel ??= new Svg.Collector.MeasureCollector
        {
            FontsOverride = spec.FontsRef,
            PaperOverride = spec.PaperRef,
            LayoutOverride = spec.LayoutRef,
        }.CollectMultiStaff(tree, spec);

    private Svg.Model.MultiStaffScore? _pageModel;

    /// <summary>The tree being exported, for the page a bare <c>@diagram</c> is read off.</summary>
    private SyntaxTree? _tree;

    /// <summary>The shape the page found for a bare <c>@diagram</c> on a chord — its own notes, as the
    /// part's strings fret them (<see cref="Semantics.AnnotationValues.IsNotesDiagram"/>) — read off
    /// the page's diagram at the mark, the page collected only when one is written; null for any
    /// other mark.</summary>
    private string? PageFrameAt(MusicMarkSyntax mark)
        => Semantics.AnnotationValues.IsNotesDiagram(mark) && _tree is { } tree && _playedSpec is { } spec
            ? PageModel(tree, spec).Articulations
                .FirstOrDefault(a => a.Type == ArticulationType.FretFrame && a.SourcePosition == mark.SourceStart)?.FrameSpec
            : null;

    /// <summary>A part's exported pitched notes by where they were written, k-th printing by
    /// k-th printing — the side of the page match (<see cref="MusicXmlNote.SourcePosition"/>) a
    /// page item's own printing count indexes. A chord is its first note and the members that
    /// follow it. A syllable may stand on an unpitched note, which the page's tab has no use for.</summary>
    private static Dictionary<int, List<List<MusicXmlNote>>> PrintingsBySource(MusicXmlPart part, bool unpitchedToo = false)
    {
        var bySource = new Dictionary<int, List<List<MusicXmlNote>>>();
        List<MusicXmlNote>? chord = null;
        foreach (var measure in part.Measures)
            foreach (var note in measure.Notes)
            {
                if (note.IsChord && chord != null)
                {
                    chord.Add(note);
                    continue;
                }
                chord = null;
                if (note.SourcePosition < 0 || note.IsRest || note.IsGrace || note.IsBackup
                    || note.RawElement != null || (note.IsUnpitched && !unpitchedToo))
                    continue;
                if (!bySource.TryGetValue(note.SourcePosition, out var printings))
                    bySource[note.SourcePosition] = printings = new List<List<MusicXmlNote>>();
                printings.Add(chord = new List<MusicXmlNote> { note });
            }
        return bySource;
    }

    /// <summary>
    /// The syllables as <c>&lt;lyric&gt;</c>: the page binds each syllable to a note
    /// (<see cref="Svg.Collector.LyricCollector"/>), and the syllable is written on the exported
    /// note that stands for that page note. One reading, wherever the track is written.
    /// </summary>
    /// <remarks>
    /// Until 2026-11-04 a track written inside a section or part block had a count of its own,
    /// and the two readings parted over a bar with more syllables than notes (the file ran on
    /// into the next bar), words past the last bar (the page stacks them as a further row), a
    /// slur opened on a rest, a by-part track (nothing written) and <c>verse N { }</c> (the file
    /// sang the words "verse" and "N").
    /// <para>A track the score does not place is not on the page, and is not in the file either.
    /// An unbound row (the even-spread lead-sheet row) names no note, and a syllable needs one in
    /// this format: it is read as singing the staff above it, so its words are kept.</para>
    /// <para>The number is the verse: a <c>verse N { }</c>'s N, else the track's place among its
    /// part's tracks and not the page's row, so a section that sings only the second track does
    /// not call it 1.</para>
    /// ⚠️ A row singing a part the score does not engrave stands on that unseen melody's notes
    /// (SungSyllables, for the MIDI and the preview's voice), but the MusicXML has no part to
    /// write them on, so they are not written here.
    /// </remarks>
    private void WriteLyrics(SyntaxTree tree)
    {
        if (_playedSpec is not { } spec)
            return;
        var sung = Svg.Collector.SungSyllables.Read(tree, spec, _pageModel);
        if (sung.Count == 0)
            return;
        var byPart = Document.Parts.ToDictionary(p => p, p => PrintingsBySource(p, unpitchedToo: true));
        var hyphenBefore = new Dictionary<(string? Part, string? Track, int Verse), bool>();
        var trackPlaces = new Dictionary<(string? Part, string? Track), int>();
        foreach (var (lyric, item, k, sungPart, track, reading, _, _, _) in sung)
        {
            // The sung part's own note: a phrase two parts play stands at one source position.
            var (part, note) = byPart
                .OrderByDescending(p => p.Key.Name == sungPart)
                .Select(p => (p.Key, p.Value.TryGetValue(item.SourcePosition, out var printed) && k < printed.Count ? printed[k][0] : null))
                .FirstOrDefault(p => p.Item2 != null);
            if (note == null)
                continue;
            var trackKey = (part.Name, track);
            if (!trackPlaces.TryGetValue(trackKey, out int place))
                trackPlaces[trackKey] = place = trackPlaces.Keys.Count(t => t.Item1 == part.Name) + 1;
            int verse = (lyric.StanzaLabel > 0 ? lyric.StanzaLabel : place) + lyric.WrapRow;
            while (note.Lyrics.Any(l => l.Verse == verse))
                verse++;
            var key = (part.Name, track, verse);
            bool prevHyphen = hyphenBefore.GetValueOrDefault(key);
            bool hyphen = lyric.ConnectorType == Svg.Model.LyricConnectorType.Hyphen;
            note.Lyrics.Add((verse, lyric.Text,
                prevHyphen ? (hyphen ? "middle" : "end") : (hyphen ? "begin" : "single"),
                lyric.ConnectorType == Svg.Model.LyricConnectorType.Extender, reading));
            hyphenBefore[key] = hyphen;
        }
    }


    /// <summary>An exported note's written pitch as a MIDI number.</summary>
    private static int WrittenMidi(MusicXmlNote note)
    {
        int pc = note.Step switch
        {
            "C" => 0, "D" => 2, "E" => 4, "F" => 5, "G" => 7, "A" => 9, "B" => 11, _ => 0,
        };
        return ((note.Octave ?? 4) + 1) * 12 + pc + (int)Math.Round(note.Alter ?? 0);
    }

    /// <summary>
    /// The page's beams as <c>&lt;beam&gt;</c> elements: each part is collected the way the page
    /// collects it and its beam groups detected by the page's own <see cref="Svg.Collector.BeamDetector"/>
    /// (automatic beaming by the meter, written <c>[ ]</c>, the tuplet and voice bounds), and every
    /// member's levels are written on the exported note that stands for it.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 the file carried no <c>&lt;beam&gt;</c> at all, so a reader beamed by its own
    /// rules: MuseScore joined nine eighths of a 7/4 bar under one beam where the page beams by the
    /// beat (LilySharp-Omr docs/repro/musicxml-exporter-bugs.md #11, beams.lys).
    /// <para>
    /// THE MATCH: an exported note and a page item are the same written note when they share the
    /// syntax node's <c>SourceStart</c> (<see cref="MusicXmlNote.SourcePosition"/>) and are its
    /// k-th printing in the part, counted in measure order on both sides — a section printed twice
    /// is two sets of notes in both. A chord's <c>&lt;beam&gt;</c> rides its first note.
    /// </para>
    /// <para>
    /// THE LEVELS: a member with <c>BeamCount</c> beams, <c>BeamCountLeft</c> reaching its left
    /// neighbour and <c>BeamCountRight</c> its right, writes one element per level: a level both
    /// neighbours share on a side is joined there (<c>begin</c> / <c>continue</c> / <c>end</c>), a
    /// level joined on neither side is a beamlet (<c>forward hook</c> when it points right,
    /// <c>backward hook</c> otherwise) — the counts the renderer's segments are built from
    /// (BeamSubdivision.CalcBeamSegments).
    /// </para>
    /// </remarks>
    private void WriteBeams(SyntaxTree tree, bool hasSections)
    {
        var detector = new Svg.Collector.BeamDetector();
        foreach (var part in Document.Parts)
        {
            // Where each written note falls in the part, k-th printing by k-th printing.
            var xmlBySource = new Dictionary<int, List<MusicXmlNote>>();
            foreach (var measure in part.Measures)
                foreach (var note in measure.Notes)
                    if (note.SourcePosition >= 0 && !note.IsChord && !note.IsRest && !note.IsGrace)
                    {
                        if (!xmlBySource.TryGetValue(note.SourcePosition, out var list))
                            xmlBySource[note.SourcePosition] = list = new List<MusicXmlNote>();
                        list.Add(note);
                    }
            if (xmlBySource.Count == 0)
                continue;

            var score = new Svg.Collector.MeasureCollector().Collect(tree, hasSections ? part.Name : null);
            // The same count on the page: each item's printing, per voice, in measure order.
            var printing = new Dictionary<Svg.Model.MusicItem, int>(ReferenceEqualityComparer.Instance);
            foreach (var voice in score.Voices)
            {
                var seen = new Dictionary<int, int>();
                foreach (var measure in voice.Measures)
                    foreach (var item in measure.Items)
                        if (item is Svg.Model.NoteItem or Svg.Model.ChordItem && item.SourcePosition >= 0)
                        {
                            seen.TryGetValue(item.SourcePosition, out int k);
                            printing[item] = k;
                            seen[item.SourcePosition] = k + 1;
                        }
            }

            foreach (var group in detector.DetectBeamGroups(score))
            {
                var members = group.Members;
                for (int i = 0; i < members.Length; i++)
                {
                    var m = members[i];
                    var item = m.DetectedItem;
                    if (!printing.TryGetValue(item, out int k)
                        || !xmlBySource.TryGetValue(item.SourcePosition, out var notes) || k >= notes.Count)
                        continue;
                    var xmlNote = notes[k];
                    xmlNote.Beams.Clear();
                    for (int level = 1; level <= m.BeamCount; level++)
                    {
                        bool left = i > 0 && level <= m.BeamCountLeft && level <= members[i - 1].BeamCountRight;
                        bool right = i < members.Length - 1 && level <= m.BeamCountRight
                                     && level <= members[i + 1].BeamCountLeft;
                        string value = (left, right) switch
                        {
                            (true, true) => "continue",
                            (false, true) => "begin",
                            (true, false) => "end",
                            _ => level <= m.BeamCountRight && i < members.Length - 1 ? "forward hook" : "backward hook",
                        };
                        xmlNote.Beams.Add((level, value));
                    }
                    if (i == 0 && group.GrowDirection != 0)
                        xmlNote.BeamFan = group.GrowDirection > 0 ? "accel" : "rit";
                }
            }
        }
    }

    /// <summary>
    /// The file's capo (<c>capo N</c>) as <c>&lt;staff-details&gt;&lt;capo&gt;</c>
    /// in the opening attributes of every part whose harmonies carry a <c>&lt;frame&gt;</c>:
    /// the frames are the shapes PRESSED above the capo (HANDOFF §2 K2), and without this a
    /// reader fingers them at the nut. A part with no frame — a bass under the row, a part
    /// naming chords alone — says nothing, its <c>&lt;harmony&gt;</c> being the sounding chord.
    /// </summary>
    /// <remarks>Left open by 第665 (HANDOFF §1.0 K5); written last, once every part has its
    /// harmonies, the rows' included (<see cref="EmitPendingChordRows"/>).</remarks>
    private void WriteCapo()
    {
        int capo = DiagramCapo;
        if (capo <= 0)
            return;
        foreach (var part in Document.Parts)
        {
            if (part.Measures.Count == 0
                || !part.Measures.Any(m => m.Notes.Any(n => n.RawElement is { } raw && raw.Descendants("frame").Any())))
                continue;
            var first = part.Measures[0];
            first.Attributes ??= new MusicXmlAttributes { Divisions = null };
            first.Attributes.Capo = capo;
        }
    }

    private void CollectMetadata(SyntaxNode root)
    {
        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case MetadataDeclarationSyntax metadata:
                    // A score block's `title` / `composer` is that score's own header
                    // (RenderSpec.HeaderOverrides), applied below for the score being written.
                    // Until 2026-11-08 every score's was read here and the LAST in the file
                    // won: the default score's MusicXML carried `score another { title … }`'s
                    // title (session 1124, Lab sessions/p1124/utau/xml).
                    if (!IsInsideAScoreBlock(metadata))
                        ProcessMetadata(metadata);
                    break;
                // ⚠️ ONLY THE TOP-LEVEL ONES. This pass runs to the end of the file before a
                // single note is written, so an unguarded case left the document's opening
                // <attributes> holding the LAST value in the source rather than the first:
                // `test/keysig-treble` (D major, then G, then F) opened in F, and
                // `test/section-meter-resets-to-global` declared 4/4 over a 3/4 bar.
                // A key / time / clef inside a section, phrase or part block is a CHANGE,
                // written from its own position by the walk (SyncAttributes) — the same
                // split the collector makes, and for the same reason.
                case TimeSignatureSyntax timeSig:
                    if (!IsInsideMusicContent(timeSig)) ProcessTimeSignature(timeSig);
                    break;
                case TempoDeclarationSyntax tempo:
                    if (!IsInsideMusicContent(tempo)) ProcessTempo(tempo);
                    if (tempo.Parent?.Parent == null) _fileTempo = tempo.Value;
                    break;
                case KeySignatureSyntax key:
                    if (!IsInsideMusicContent(key)) ProcessKeySignature(key);
                    break;
                case ClefDeclarationSyntax clef:
                    if (!IsInsideMusicContent(clef)) ProcessClef(clef);
                    break;
                case OctaveDirectiveSyntax octaveDir:
                    // Top-level `octave absolute/relative` sets the file default.
                    if (!IsInsideMusicContent(octaveDir))
                    {
                        _octaveAbsolute = octaveDir.IsAbsolute;
                        _initialOctaveAbsolute = octaveDir.IsAbsolute;
                    }
                    break;
                case PhraseDeclarationSyntax phrase:
                    _variables[phrase.Name.Text] = phrase.Body;
                    break;
                case VariableDeclarationSyntax varDecl:
                    _variables[varDecl.Name.Text] = varDecl.Expression;
                    break;
            }
        }
        // LAST, so it wins: the written score's own header, the collector's road
        // (MeasureCollector.CollectDefinitions applies HeaderOverrides after its file-level
        // walk). A score that restates one of the two keeps the file's other.
        if (_playedSpec is { HeaderOverrides: { IsDefaultOrEmpty: false } overrides })
            foreach (var meta in overrides)
                ProcessMetadata(meta);
        // A header line written as Markdown (```md title …; owner's decision 2026-11-13): the
        // page draws it, and this document takes the line's string where one is written, else
        // the Markdown's words with the formatting stripped (Semantics.HeaderLineText).
        if (_document != null && LilySharp.Core.Semantics.HeaderLineText.AnyFence(root))
        {
            string? Line(string place) => LilySharp.Core.Semantics.HeaderLineText.NonPage(root, _playedSpec, place);
            _document.Title = Line("title");
            _document.Subtitle = Line("subtitle");
            _document.Composer = Line("composer");
            _document.Poet = Line("poet");
            _document.Arranger = Line("arranger");
            _document.Rights = Line("copyright");
        }
    }

    /// <summary>True when <paramref name="node"/> stands inside a <c>score</c> block — whose
    /// header is read through <see cref="RenderSpec.HeaderOverrides"/>, never from the file walk.</summary>
    private static bool IsInsideAScoreBlock(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is RenderDeclarationSyntax)
                return true;
        return false;
    }

    private void ProcessSections(SyntaxNode root)
    {
        var sectionDecls = root.DescendantNodes().OfType<SectionDeclarationSyntax>().ToList();
        // The form the caller asked for, else the primary one (`main`, else the first).
        var structure = Form ?? LilySharp.Core.Semantics.ScoreForms.Primary(root);
        _xmlForm = structure;

        if (structure == null)
        {
            // No structure block: emit the sections in declaration order.
            foreach (var section in sectionDecls)
            {
                BeginPrintedPlay();
                EmitSection(section);
            }
            FinishCarriedTies();
            return;
        }

        // A structure block carries the real playing ORDER and the REPEATS. Emit the
        // sections it names, in its order (so replays reappear), and bracket each
        // repeat span with forward/backward repeat barlines. Without this the MusicXML
        // was just the raw sections in declaration order, with no repeats at all.
        var byName = new Dictionary<string, List<SectionDeclarationSyntax>>(StringComparer.Ordinal);
        foreach (var s in sectionDecls)
        {
            if (!byName.TryGetValue(s.SectionName, out var list))
                byName[s.SectionName] = list = new List<SectionDeclarationSyntax>();
            list.Add(s);
        }
        WalkForm(structure, byName);
        // The marks after the last play (`… B dc al fine`) are that play's MarksAfter.
        if (_xmlPendingMarks.Count > 0 && _printedPlays.Count > 0)
            _printedPlays[^1] = _printedPlays[^1] with { MarksAfter = Svg.Collector.NavMarkStamp.Encode(_xmlPendingMarks) };
        _xmlPendingMarks.Clear();
        FinishCarriedTies();
    }

    // ---- ties carried over a section boundary (the section carry rule) ----------------
    //
    // A tie open at the end of a part's block is carried to the first note of EVERY play that
    // follows that play in the PLAYED order (Svg.Collector.PlayedOrder — the order MIDI plays):
    // the printed next one, back to a `|:`, into a later ending. The music is printed ONCE, so
    // each such note gets the tie's stop and the tied note keeps its start; a start nothing
    // stops is retracted (a start with no stop is a broken pair — CloseTies' remark).
    // LILYSHARP-OWN: a stop on a note the tied note does not PRINT before (the first note of
    // a repeat's body, of a later ending) is how this exporter writes LilyPond's \repeatTie —
    // MusicXML has no repeat-tie element; `<tie type="stop"/>` + `<tied type="stop"/>` with no
    // start before it on the page is the spelling that plays right when the repeat is honoured.

    // The printed plays, in emission order, with what each is to a form repeat.
    private readonly List<Svg.Collector.PrintedPlay> _printedPlays = new();
    // What the next printed play is to a form repeat (set by the form walk).
    private Svg.Model.SectionRepeatRole _xmlRole;
    private bool _xmlRunStart;
    private int _xmlRunCount;
    private bool _xmlRewind;
    // The passes the next printed play's ending bracket names ([1-2. B] is {1, 2}).
    private PassSet _xmlEndingPasses;
    // Per (part, printed play): the tie starts open at the block's end, and the block's first onset.
    private readonly Dictionary<(string Part, int Play), List<MusicXmlNote>> _openAtEnd = new();
    private readonly Dictionary<(string Part, int Play), List<MusicXmlNote>> _firstOnset = new();
    private string? _currentPartName;

    /// <summary>The printed play now being emitted (1-based; 0 before the first).</summary>
    private int _xmlPlaySerial => _printedPlays.Count;

    /// <summary>The slur and phrasing-slur marks the section carry rule refuses, by (the host
    /// note's source position, 0-based play, whether it is the close) — the page draws no
    /// slur for them (LYS4023), and neither does this document.</summary>
    private readonly HashSet<(int Position, int Play, bool Close)> _refusedSlurs = new();

    /// <summary>
    /// The page's hairpins (<c>HairpinEngraver.DetectHairpins</c> over the page's own collect of
    /// the exported score), by (the start mark's source position, 0-based play) and in the
    /// page's order — staff, bar, voice, item — so a mark written once and played more than
    /// once in a play (a phrase used twice) gives each playing its own.
    /// </summary>
    /// <remarks>
    /// ⚠️ Until session 1240 this document paired its wedges itself, with ONE open wedge for
    /// the whole file: any level, any other hairpin's start and any <c>@!cresc</c> closed it,
    /// whichever voice — or part — wrote it. Under <c>voice { c''1@cresc } { c'2@decresc
    /// c'2@!decresc } | … c''1@f</c> the upper voice's crescendo, which the page draws to the
    /// next bar's f, stopped at the lower voice's decrescendo with no length (Lab
    /// sessions/p1239/xml/x1), and a hairpin a section carried into its next play was closed
    /// by whatever the part written between the two blocks said. The pairs are the page's
    /// now — its voice's own end first, then its staff's (the rule and its reasons are
    /// DetectHairpins') — read from one place, as the cut at a section's end already was.
    /// A mark the page draws no hairpin from writes no wedge, and neither does a book the
    /// page cannot collect (<see cref="ReadCarryRefusals"/> finds no page then).
    /// </remarks>
    /// <para>
    /// ONE PAIRING IS NOT THE PAGE'S: a hairpin of a <c>condensedStaff</c> (owner's decision
    /// 2026-11-15). Its parts are one staff of the page, where any part's level ends a
    /// hairpin (<c>MusicMarkItem.HairpinEndsOnStaff</c>), and separate parts of this document,
    /// each read alone: there a wedge stops at ITS OWN part's next level, hairpin or stop
    /// (<c>OnStaffOfParts</c> below, <see cref="EndWedgesAt"/>). Under
    /// <c>a { c''2.@cresc c''4@f }</c> over <c>b { e'4 e'4@mf e'2 }</c> part a's crescendo
    /// stops at its f, the fourth beat — from session 1240 until then at the second, where
    /// part b writes the mf the page ends it at (Lab sessions/p1266/cs/c1).
    /// </para>
    private readonly Dictionary<(int Position, int Play), Queue<(Svg.Model.HairpinItem Item, int EndPlay, bool OnStaffOfParts)>> _pageHairpins = new();

    /// <summary>The page's hairpins a combined staff ends at a part's next one in the staff's
    /// other voice (<c>MusicMarkItem.MeetsVoice</c>): in this document each stops at its own
    /// part's next end, and where its part writes none — the unison's hairpin, kept for the
    /// other part, whose part plays on — where the page ends it, as before
    /// (<see cref="FinishOpenSpans"/>).</summary>
    private readonly HashSet<Svg.Model.HairpinItem> _meetsHairpins = new(ReferenceEqualityComparer.Instance);

    /// <summary>The nientes a hairpin's circled tip stands for on the page, by (source
    /// position, play): no <c>&lt;n/&gt;</c> is written for them, the wedge's
    /// <c>niente="yes"</c> is.</summary>
    private readonly HashSet<(int Position, int Play)> _circledNientes = new();

    /// <summary>Whether the page counts plays (more than one section play): its play numbers
    /// are this walk's then, else every key's play is 0.</summary>
    private bool _pageHasPlays;

    /// <summary>The page's plays (null when it counts none): what judges a condensed staff's
    /// hairpin carried past its section (<see cref="CloseCutWedge"/>).</summary>
    private Svg.Collector.SectionPlays? _pagePlays;

    /// <summary>The play the page files the music now being written under.</summary>
    private int PagePlay => _pageHasPlays ? _xmlPlaySerial - 1 : 0;

    /// <summary>A wedge whose start is written and whose stop is not: its part, the page's
    /// hairpin, the play its end is in, the start's direction and the number in the part of
    /// the bar it starts in. <c>EndsInItsPart</c>: a condensed staff's, which stops at its own
    /// part's next end and not at the page's (<see cref="_pageHairpins"/>).</summary>
    private sealed record OpenWedge(string Part, Svg.Model.HairpinItem Page, int EndPlay, MusicXmlDirection Start, int Bar,
        bool EndsInItsPart = false);

    private readonly List<OpenWedge> _openWedges = new();

    /// <summary>
    /// Where each thing that may end a hairpin was written — a level, a hairpin's start, a
    /// stop — by (source position, play): its part, the bar's number in the part, the bar and
    /// the offset, one entry a writing.
    /// </summary>
    /// <remarks>
    /// Two hairpins are stopped from here and not as their end is written. One ended by
    /// ANOTHER VOICE's level may meet its own start after that level is written: the first
    /// voice of a <c>voice { } { }</c> is walked first (<see cref="StartWedge"/>). And one
    /// ended by ANOTHER PART's level — two parts on a <c>condensedStaff</c> or a
    /// <c>combinedStaff</c> are one staff of the page, whose levels end its hairpins, and two
    /// parts of this document — never meets it in its own part (<see cref="FinishOpenSpans"/>).
    /// </remarks>
    private readonly Dictionary<(int Position, int Play), List<(string Part, int Bar, MusicXmlMeasure Measure, int Offset)>> _endsWritten = new();

    /// <summary>The stops of the hairpins nothing ends: each stands at its bar's line, an
    /// offset known once the bar is whole (<see cref="FinishOpenSpans"/>).</summary>
    private readonly List<(MusicXmlMeasure Measure, MusicXmlDirection Stop)> _barEndStops = new();

    /// <summary>The voice of its part being written: 0, or the index of the branch of a
    /// <c>voice { } { }</c> — a phrase played in a later branch is that branch's.</summary>
    private int _voiceLine;

    /// <summary>The number in the part of the first bar of the scratch stream a later voice is
    /// written into (0 in the part's own stream).</summary>
    private int _voiceBarBase;

    /// <summary>The number in its part of the bar being written, whichever stream it is in.</summary>
    private int BarInPart => _voiceBarBase + (_currentPart?.Measures.Count ?? 0);

    /// <summary>The source position of the note, chord or slash the last emitted onset came
    /// from (-1 when unknown) — what a slur walked as a SIBLING after it is refused by.</summary>
    private int _lastEmittedHost = -1;

    /// <summary>
    /// Reads the carry rule's refusals off the page's own collect of the exported score, so
    /// this document draws the spans the page draws and no other. ⚠️ Until 2026-09-29
    /// (HANDOFF §1.1 第663 ⒂) the exporter wrote every slur and hairpin as written — a slur the
    /// page refuses (carried into the next section and not closed there, or over a repeat) was
    /// a <c>&lt;slur type="start"&gt;</c> with its stop a section or a repeat away, and a
    /// hairpin the page cuts at its section's end ran on to the next dynamic.
    /// </summary>
    /// <remarks>
    /// The rule is <see cref="Svg.Collector.SectionPlayCursor"/>'s and the findings are the
    /// collect's (<see cref="MeasureCollector.SectionCarryWarnings"/>), for the reason
    /// <c>SectionCarryValidator</c> gives: one rule, read from one place. Keyed by PLAY as well
    /// as position: <c>form { C D C E }</c> refuses the second C's slur and draws the first's.
    /// A book with no section has no boundary and pays for no collect.
    /// </remarks>
    private void ReadCarryRefusals(SyntaxTree tree)
    {
        _refusedSlurs.Clear();
        _pageHairpins.Clear();
        _meetsHairpins.Clear();
        _circledNientes.Clear();
        _openWedges.Clear();
        _endsWritten.Clear();
        _barEndStops.Clear();
        _pageHasPlays = false;
        _pagePlays = null;
        bool sections = tree.GetRoot().DescendantNodes().OfType<SectionDeclarationSyntax>().Any();
        bool hairpins = tree.GetRoot().DescendantNodes<DynamicSyntax>()
            .Any(d => d.DynamicToken.Text is "cresc" or "decresc" or "dim");
        if (!sections && !hairpins)
            return;
        var collector = Semantics.SemanticValidation.TryCollect(tree, _playedSpec);
        if (collector == null)
            return;
        if (sections)
            foreach (var w in collector.SectionCarryWarnings)
                if (w.Kind is Svg.Collector.SectionSpanKind.Slur or Svg.Collector.SectionSpanKind.PhrasingSlur)
                    _refusedSlurs.Add((w.SourcePosition, w.Play, w.AtClose));
        if (!hairpins || collector.Collected is not { } page)
            return;
        var plays = Svg.Collector.SectionPlays.For(page);
        _pageHasPlays = plays != null;
        _pagePlays = plays;
        var circles = new List<Svg.Model.DynamicItem>();
        foreach (var h in Svg.Layout.HairpinEngraver.DetectHairpins(page.MusicMarks, page.Dynamics, plays)
                     .OrderBy(h => h.StaffIndex).ThenBy(h => h.StartMeasureIndex)
                     .ThenBy(h => h.VoiceIndex).ThenBy(h => h.StartItemIndex))
        {
            var key = (h.SourcePosition, plays?.PlayAt(h.StartMeasureIndex) ?? 0);
            if (!_pageHairpins.TryGetValue(key, out var playings))
                _pageHairpins[key] = playings = new();
            // (…and a combined staff's part's hairpin the page ends at that part's NEXT one,
            // which stands in the staff's other voice — MusicMarkItem.MeetsVoice — and may be
            // the other part's mark, the unison's: in this document it ends at its own part's
            // next start too, which is the same moment.)
            bool meets = h.EndVoiceIndex != h.VoiceIndex
                && page.MusicMarks.Any(m => m.MeetsVoice == h.VoiceIndex && m.SourcePosition == h.EndSourcePosition);
            bool onStaffOfParts = h.SourceIndex >= 0 && h.SourceIndex < page.MusicMarks.Length
                && page.MusicMarks[h.SourceIndex].HairpinEndsOnStaff || meets;
            if (meets)
                _meetsHairpins.Add(h);
            playings.Enqueue((h, plays?.PlayAt(h.EndMeasureIndex) ?? 0, onStaffOfParts));
            if (h.CircledNiente is { } circled)
            {
                _circledNientes.Add((circled.SourcePosition, plays?.PlayAt(circled.MeasureIndex) ?? 0));
                circles.Add(circled);
            }
        }
        // The hairpins a condensed staff prints ONCE for two of its parts
        // (MeasureCollector.JunkCondensedStaffDuplicateDynamics): the page holds the earlier
        // part's only, and the later part's own document still says its own. Paired here
        // beside the page's marks, each is queued AFTER the page's under its key — two parts
        // playing one phrase write one position, the earlier part first. ⚠️ Until session 1266
        // the later part wrote no wedge at all: `b { e'2@p@cresc e'2@f }` under the same in
        // part a was a p and an f with nothing between (Lab sessions/p1266/cs/c4).
        // …and the hairpins a combined staff's page drops with the notes it engraves for
        // nobody (the second part's in a unison): the part's own start, and its own `@!cresc`
        // beside it so the pairing finds an end. ⚠️ From session 1321, when the page began to
        // drop them, to session 1325 the second part wrote no wedge for the unison's hairpin
        // (Lab sessions/p1325/xml s2: part two's `d'@cresc … f'@!cresc` was nothing).
        var duplicates = collector.CondensedStaffDuplicateHairpinStarts;
        var unengraved = collector.CombinedStaffUnengravedHairpinMarks;
        if (duplicates.Count == 0 && unengraved.Count == 0)
            return;
        int pageMarks = page.MusicMarks.Length;
        // (…read with the later part's own levels the page prints once too: its niente is the
        // circle its own hairpin grows from or dies into. Until session 1439 the copy found none,
        // so the later part wrote a wedge without niente="yes" and a bare <n/> beside it — Lab
        // sessions/p1439/cs n1.)
        var levels = page.Dynamics.AddRange(collector.CondensedStaffDuplicateLevels);
        foreach (var h in Svg.Layout.HairpinEngraver.DetectHairpins(page.MusicMarks.AddRange(duplicates).AddRange(unengraved), levels, plays)
                     .Where(h => h.SourceIndex >= pageMarks)
                     .OrderBy(h => h.StaffIndex).ThenBy(h => h.StartMeasureIndex)
                     .ThenBy(h => h.VoiceIndex).ThenBy(h => h.StartItemIndex))
        {
            var key = (h.SourcePosition, plays?.PlayAt(h.StartMeasureIndex) ?? 0);
            if (!_pageHairpins.TryGetValue(key, out var playings))
                _pageHairpins[key] = playings = new();
            playings.Enqueue((h, plays?.PlayAt(h.EndMeasureIndex) ?? 0, true));
        }
        // A later part's niente beside the circle the staff prints for both parts is that circle
        // in its own part too: its wedge says niente="yes", and no <n/> stands beside it.
        foreach (var niente in collector.CondensedStaffDuplicateLevels)
            if (niente.Level == Syntax.DynamicLevel.Niente && niente.Moment is { } at
                && circles.Any(c => c.StaffIndex == niente.StaffIndex && c.MeasureIndex == niente.MeasureIndex && c.Moment == at))
                _circledNientes.Add((niente.SourcePosition, plays?.PlayAt(niente.MeasureIndex) ?? 0));
    }

    /// <summary>Whether the slur mark on the onset from <paramref name="host"/> — its open, or
    /// its close — is one the page refuses in the play being written.</summary>
    private bool RefusedSlur(int host, bool close)
        => host >= 0 && _refusedSlurs.Contains((host, _xmlPlaySerial - 1, close));

    /// <summary>Stops the part's open wedges the carry rule cuts, at the end of the last
    /// written bar of the block — where the page cuts the hairpin (HairpinEngraver.DetectHairpins:
    /// at the start of the play that follows).</summary>
    private void CloseCutWedge()
    {
        string part = _currentPartName ?? "";
        var measure = _currentMeasure is { Notes.Count: > 0 } m ? m
            : _currentPart is { Measures.Count: > 0 } p ? p.Measures[^1]
            : null;
        for (int i = 0; i < _openWedges.Count; i++)
        {
            var open = _openWedges[i];
            if (open.Part != part || !(open.Page.CutAtSectionEnd || CarryRefused(open)))
                continue;
            _openWedges.RemoveAt(i--);
            if (measure == null)
                continue;
            var stop = WedgeStop(open);
            stop.Offset = CurrentMeasurePosition(measure);
            measure.Directions.Add(stop);
        }
    }

    /// <summary>
    /// Whether a condensed staff's wedge still open at its play's end may run on into the next
    /// play, by the page's carry rule (<see cref="Svg.Collector.SectionPlays.Judge"/>): it stops at
    /// its own part's next end, which the page did not judge (the page ended the hairpin at the
    /// other part's level). Until session 1439 such a wedge ran over a repeat sign to its part's
    /// level in the next section, where no line of Lily#'s goes (Lab sessions/p1439/carry k1).
    /// </summary>
    private bool CarryRefused(OpenWedge open)
        => open.EndsInItsPart && _pagePlays is { } plays && PagePlay + 1 < plays.Count
           && plays.Judge(open.Page.StartMeasureIndex, plays.StartOf(PagePlay + 1)) != null;

    /// <summary>The stop of a wedge: on the side its start stands and under its number.</summary>
    private static MusicXmlDirection WedgeStop(OpenWedge open) => new()
    {
        WedgeType = "stop",
        Placement = open.Start.Placement ?? "below",
        WedgeVoice = open.Start.WedgeVoice,
        // A diminuendo the page ends in a niente: the circle at its tip (al niente).
        WedgeNiente = open.Page is { Direction: Svg.Model.HairpinDirection.Decrescendo, NienteAtEnd: not null },
    };

    /// <summary>
    /// Stops the part's open wedges the page ends at the thing written at
    /// <paramref name="position"/> — a level, a hairpin's start, a stop — and notes where it
    /// stands (<see cref="_endsWritten"/>). True when a wedge was stopped.
    /// </summary>
    /// <param name="position">The source position of the level or mark being written.</param>
    /// <param name="noteLength">For an end that includes its note (<c>@!cresc</c>), the note's
    /// length in divisions: the stop stands where the note ends.</param>
    private bool EndWedgesAt(int position, int noteLength = 0)
    {
        if (_currentMeasure == null || _inLaterTremoloPass || position < 0)
            return false;
        string part = _currentPartName ?? "";
        int play = PagePlay;
        if (!_endsWritten.TryGetValue((position, play), out var written))
            _endsWritten[(position, play)] = written = new();
        written.Add((part, BarInPart, _currentMeasure, CurrentMeasurePosition(_currentMeasure) + noteLength));
        bool ended = false;
        for (int i = 0; i < _openWedges.Count; i++)
        {
            var open = _openWedges[i];
            // The page's end — or, for a condensed staff's hairpin, whatever its own voice of
            // its own part writes next that ends one.
            bool ends = open.EndsInItsPart
                ? open.Start.WedgeVoice == _voiceLine
                : open.Page.EndSourcePosition == position && open.EndPlay == play;
            if (open.Part != part || !ends)
                continue;
            _openWedges.RemoveAt(i--);
            var stop = WedgeStop(open);
            AddDirection(stop);
            stop.Offset += noteLength;
            ended = true;
        }
        return ended;
    }

    /// <summary>
    /// Writes the start of the hairpin the page draws from the mark at <paramref name="position"/>,
    /// or nothing when the page draws none from it (an end not after its start).
    /// </summary>
    private void StartWedge(int position, string type, string placement)
    {
        if (_currentMeasure == null || _inLaterTremoloPass
            || !_pageHairpins.TryGetValue((position, PagePlay), out var playings) || playings.Count == 0)
            return;
        var (page, endPlay, onStaffOfParts) = playings.Dequeue();
        var start = new MusicXmlDirection
        {
            WedgeType = type,
            Placement = placement,
            WedgeVoice = _voiceLine,
            // A crescendo from a niente on its own note grows from nothing (dal niente).
            WedgeNiente = page is { Direction: Svg.Model.HairpinDirection.Crescendo, NienteAtStart: not null },
        };
        AddDirection(start);
        var open = new OpenWedge(_currentPartName ?? "", page, endPlay, start, BarInPart);
        if (page.EndSourcePosition < 0 && !page.CutAtSectionEnd)
        {
            // Nothing ends it: the page draws it to its bar's line.
            var stop = WedgeStop(open);
            AddDirection(stop);
            _barEndStops.Add((_currentMeasure, stop));
            return;
        }
        if (onStaffOfParts)
        {
            // A condensed staff's: open until its own part ends it (EndWedgesAt), whatever
            // the page ended it at; with no end of its own, settled in FinishOpenSpans. One
            // the page cuts at its section's end is cut there if still open (CloseCutWedge).
            _openWedges.Add(open with { EndsInItsPart = true });
            return;
        }
        // Ended by another voice's level that is written already — the first voice of a
        // `voice { } { }` is walked before the later ones: its stop stands where that level does,
        // the FIRST writing of it after this start (as FinishOpenSpans reads one). A phrase played
        // twice in the first voice writes its level twice before the later voice is walked, with
        // one source position and one play: the last writing is the second playing's, a bar on
        // (found session 1451, Lab sessions/p1451/hp w1 — the first crescendo stopped in bar 2).
        (string Part, int Bar, MusicXmlMeasure Measure, int Offset) end = default;
        if (page.EndSourcePosition >= 0 && page.EndVoiceIndex != page.VoiceIndex
            && _endsWritten.TryGetValue((page.EndSourcePosition, endPlay), out var written))
            foreach (var w in written)
                if (w.Part == open.Part
                    && (w.Bar > BarInPart || (w.Bar == BarInPart && w.Offset > start.Offset))
                    && (end.Measure == null || w.Bar < end.Bar || (w.Bar == end.Bar && w.Offset < end.Offset)))
                    end = w;
        if (end.Measure != null)
        {
            var stop = WedgeStop(open);
            stop.Offset = end.Offset;
            // In its own bar the stop follows its start in the document, as a reader pairs them.
            (end.Bar == BarInPart ? _currentMeasure : end.Measure).Directions.Add(stop);
            return;
        }
        _openWedges.Add(open);
    }

    /// <summary>Opens the next printed play with the repeat role the form walk set.</summary>
    private void BeginPrintedPlay()
    {
        _printedPlays.Add(new Svg.Collector.PrintedPlay(_xmlRole, _xmlRunStart,
            _xmlRunStart ? _xmlRunCount : 0, _xmlRewind, _xmlEndingPasses,
            Svg.Collector.NavMarkStamp.Encode(_xmlPendingMarks)));
        _xmlPendingMarks.Clear();
        _xmlRunStart = false;
        _xmlRewind = false;
        _xmlEndingPasses = PassSet.None;
    }

    // The form-level navigation marks met since the last printed play — the next play's
    // MarksBefore, or the last play's MarksAfter when the form ends on them (WalkForm): what
    // lets the played order follow the jump texts (Svg.Collector.PlayedOrder).
    private readonly List<NavigationMarkType> _xmlPendingMarks = new();

    /// <summary>Stops every carried tie on the plays that follow its play, retracts the
    /// starts nothing stops, and marks the start no arc leaves as the hanging tie the page
    /// draws there.</summary>
    /// <remarks>
    /// The page's rule (SectionTieCarry): the arc goes to the play printed next when that
    /// play is also played next; every other play that follows gets a repeat tie on its first
    /// note — here a <c>&lt;tie type="stop"/&gt;</c> with no start before it, the spelling
    /// <c>@repeatTie</c> gets — and when NO arc leaves the tied note (back to a <c>|:</c> at
    /// the body's end, into a later ending only) the note carries a hanging tie, the
    /// laissez-vibrer glyph. That last one is <c>&lt;tied type="let-ring"/&gt;</c>, the
    /// spelling <c>@laissezVibrer</c> gets (ApplyHalfTies), beside the sounding
    /// <c>&lt;tie type="start"/&gt;</c> the stop on the repeat's first note pairs with.
    /// ⚠️ Until 2026-09-29 (HANDOFF §1.1 第663 ⑽) the hanging tie never reached the document:
    /// the start stood alone, and a reader drew whatever it draws for a start with its stop
    /// earlier in the part.
    /// </remarks>
    private void FinishCarriedTies()
    {
        var alongTheColumn = CarryTiesAlongTheColumn();
        var successors = Svg.Collector.PlayedOrder.Successors(_printedPlays);
        foreach (var ((part, play), open) in _openAtEnd)
        {
            if (alongTheColumn.Contains(part))
                continue;
            var matched = new HashSet<MusicXmlNote>();
            bool inRange = play >= 1 && play <= successors.Length;
            // The play printed next (1-based play + 1 is 0-based play) is played next: the arc.
            bool arc = inRange && successors[play - 1].Contains(play);
            if (inRange)
                foreach (int s in successors[play - 1])
                {
                    if (!_firstOnset.TryGetValue((part, s + 1), out var targets))
                        continue;
                    foreach (var t in targets)
                        if (open.FirstOrDefault(n => SameNotehead(n, t)) is { } from)
                        {
                            t.TieStop = true;
                            matched.Add(from);
                        }
                }
            foreach (var n in open)
            {
                if (!matched.Contains(n))
                    n.TieStart = false;
                else if (!arc)
                    LetRing(n);
            }
        }
        _openAtEnd.Clear();
        _pendingRepeatStop.Clear();
        _firstOnset.Clear();
    }

    // The form this document plays (null: the sections in declaration order).
    private FormDeclarationSyntax? _xmlForm;
    // Per (part, measure index): the tie starts open when the bar was written.
    private readonly Dictionary<(MusicXmlPart Part, int Bar), List<MusicXmlNote>> _openAtBarEnd = new();
    // …and the bars among them that end a block of the part: the flow stops there, so the
    // tie is the carry rule's whatever follows.
    private readonly HashSet<(MusicXmlPart Part, int Bar)> _playEndBars = new();

    /// <summary>
    /// The carry rule for a book whose MUSIC writes repeat signs (docs/inline-repeat-design.md
    /// §7): the bar played after a bar is the score's sign column's answer
    /// (<see cref="RepeatStream.Next"/>), so a tie that ends a bar reaches the first note of
    /// every bar played after it — the head of the repeat a first ending returns to, the
    /// second ending a tie out of the body also enters — and not the note printed next when
    /// that bar is not played next. Returns the names of the parts read this way; the others
    /// (and every part of a book with no sign in its music) keep the form's reading.
    /// </summary>
    /// <remarks>
    /// The spellings are <see cref="FinishCarriedTies"/>': a stop on each target, the start
    /// kept when something stops it and retracted when nothing does, and the hanging tie
    /// (<c>let-ring</c>) where no arc leaves the tied note. A part is read this way when its
    /// measures are the column's bars one for one; a target is the first onset of its bar in
    /// the tied note's own voice.
    /// MEASURED before (2026-11-15, Lab sessions/p1247/probe): in <c>|: c1 | d1~ | [1. d1 :|
    /// [2. d1 ] |</c> the second ending's d carried no stop, and in <c>[1. c1~ :| [2. e1 ]</c>
    /// the tie back to the head was not written at all — where the same music spelled with
    /// the form's signs wrote both.
    /// </remarks>
    private HashSet<string> CarryTiesAlongTheColumn()
    {
        var alongTheColumn = TiesReadAlongTheColumn();
        _openAtBarEnd.Clear();
        _playEndBars.Clear();
        return alongTheColumn;
    }

    /// <summary>The tie starts open now are the ones the part's last written bar leaves
    /// (<see cref="_openAtBarEnd"/>) — asked whenever a bar has been written and the next opens.</summary>
    private void NoteTheTiesOpenAtTheBarsEnd()
    {
        if (_tieToNextNote && _tieOpen.Count > 0 && _currentPart is { Measures.Count: > 0 } part)
            _openAtBarEnd[(part, part.Measures.Count - 1)] = _tieOpen.ToList();
    }

    private HashSet<string> TiesReadAlongTheColumn()
    {
        var read = new HashSet<string>(StringComparer.Ordinal);
        if (_root == null || _openAtBarEnd.Count == 0 || !RepeatStream.InTheMusic(_root))
            return read;
        var stream = RepeatStream.For(_root, _xmlForm);
        var seams = new List<(MusicXmlPart Part, int Bar, List<MusicXmlNote> Open, IReadOnlyList<int> Next)>();
        foreach (var (name, part) in _partsByName)
        {
            if (part.Measures.Count != stream.Bars)
                continue;
            read.Add(name);
            foreach (var ((owner, bar), open) in _openAtBarEnd)
            {
                if (!ReferenceEquals(owner, part))
                    continue;
                var next = stream.Next(bar);
                // A bar followed by the bar printed next and by no other is the flow's own,
                // unless the part's block ends there.
                if (next.Count != 1 || next[0] != bar + 1 || _playEndBars.Contains((part, bar)))
                    seams.Add((part, bar, open, next));
            }
        }
        // The stop the flow gave the note printed next, where that bar is not played next…
        foreach (var (part, bar, open, next) in seams)
        {
            if (next.Contains(bar + 1) || bar + 1 >= part.Measures.Count)
                continue;
            foreach (var n in open)
                foreach (var t in FirstOnsetOfTheBar(part.Measures[bar + 1], n.Voice ?? 1))
                    if (!t.RepeatTieWritten && SameNotehead(n, t))
                        t.TieStop = false;
        }
        // …then every stop the column gives.
        foreach (var (part, bar, open, next) in seams)
        {
            var matched = new HashSet<MusicXmlNote>();
            foreach (int s in next)
            {
                if (s < 0 || s >= part.Measures.Count)
                    continue;
                foreach (var n in open)
                    foreach (var t in FirstOnsetOfTheBar(part.Measures[s], n.Voice ?? 1))
                        if (SameNotehead(n, t))
                        {
                            t.TieStop = true;
                            matched.Add(n);
                        }
            }
            bool arc = next.Contains(bar + 1);
            foreach (var n in open)
            {
                n.TieStart = matched.Contains(n);
                if (n.TieStart && !arc)
                    LetRing(n);
            }
        }
        return read;
    }

    /// <summary>The first onset of <paramref name="voice"/> in one measure: its first sounding
    /// note and that note's chord members, or nothing when the voice opens the bar with a rest.</summary>
    private static List<MusicXmlNote> FirstOnsetOfTheBar(MusicXmlMeasure measure, int voice)
    {
        var onset = new List<MusicXmlNote>();
        foreach (var n in measure.Notes)
        {
            if (n.RawElement != null || n.IsBackup || n.IsGrace || (n.Voice ?? 1) != voice)
                continue;
            if (onset.Count == 0)
            {
                if (n.IsRest)
                    return onset;
                onset.Add(n);
            }
            else if (n.IsChord)
                onset.Add(n);
            else
                return onset;
        }
        return onset;
    }

    /// <summary>The first onset of the notes emitted into <paramref name="part"/> from measure
    /// <paramref name="fromMeasure"/> on: the first sounding note and its chord members, or
    /// nothing when the block opens with a rest.</summary>
    private static List<MusicXmlNote> FirstOnset(MusicXmlPart part, int fromMeasure)
    {
        var onset = new List<MusicXmlNote>();
        for (int m = fromMeasure; m < part.Measures.Count; m++)
            foreach (var n in part.Measures[m].Notes)
            {
                if (n.RawElement != null || n.IsBackup || n.IsGrace)
                    continue;
                if (onset.Count == 0)
                {
                    if (n.IsRest)
                        return onset;
                    onset.Add(n);
                }
                else if (n.IsChord)
                    onset.Add(n);
                else
                    return onset;
            }
        return onset;
    }

    // The section's OWN key, if it states one beside its part blocks
    // (`section A { key d major  melody { … } }`). ⚠️ It sits outside every part block, so
    // the per-part music walk never reaches it — the collector says the same thing in the
    // same words (MeasureCollector.Form.cs, "NOT reached by the per-part music walk") and
    // applies it from there. Until 2026-08-17 this exporter did not, so a section key
    // changed neither the signature nor the phrase auto-transpose baseline: measured on
    // `test/keysig-treble`, whose three sections all came out in one key.
    private KeySignatureSyntax? _sectionKey;

    /// <summary>The section's HEADER meter — the twin of <see cref="_sectionKey"/>, and it
    /// answers the same boundary question: a section that states its own <c>time</c> opens
    /// at THAT meter, and one that does not reverts to the score's (see
    /// <see cref="Semantics.ScoreHomeMeter"/>).</summary>
    private TimeSignatureSyntax? _sectionTime;

    /// <summary>The section's HEADER pickup — the third of the family (<see cref="_sectionKey"/>,
    /// <see cref="_sectionTime"/>): <see cref="EmitPartMusic"/> arms it on the first bar of
    /// EVERY part's play of the section, the way the page shortens every part's first measure
    /// with it (MeasureCollector.Form.cs, <c>_sectionHeaderPartials</c>).</summary>
    private PartialDeclarationSyntax? _sectionPartial;

    /// <summary>The section's HEADER tempo — the fourth of the family: the piece's opening
    /// tempo when the part's first bar is this section's, a metronome direction at the
    /// section's start otherwise (the page's ProcessSectionPrologue draws the same line:
    /// "at the very first timestep the section tempo IS the piece's opening tempo").</summary>
    private TempoDeclarationSyntax? _sectionTempo;

    // The section HEADER registry, keyed by NAME — the reading the page, the MIDI and the
    // LilyPond twin all take (MeasureCollector.Definitions.cs, MidiExporter's
    // _sectionHeaderKeys / _sectionHeaderTimes / _sectionHeaderPartials, the twin's
    // BuildSectionHeaderRegistry): every declaration of a name that holds no inline music
    // contributes its first direct `key` / `time` / `tempo` / `partial`, first declaration
    // wins.
    // ⚠️ Keyed by name and not read off the declaration being played, because in a
    // by-part book the header is a DIFFERENT declaration from the cell: `section A
    // { partial 8 }` beside `part m { section A { … } }`. Until 2026-09-17 this exporter
    // scanned only the declaration in hand, so the standalone header's key, time and
    // pickup never reached the cell (MEASURED on LilySharp-Lab/sessions/p398/probes/
    // xml-partial: `key d major time 3/4` in the header exported fifths 0 in 4/4, and the
    // pickup of `test/chord-flag` exported as a full bar 1), while the header declaration
    // itself was emitted as music — under "Part 1" when no single engraved part owned it,
    // an EMPTY <part/> the schema forbids and the importer cannot read back.
    private Semantics.SectionHeaders _sectionHeaders = Semantics.SectionHeaders.Empty;

    /// <summary>Reads the header registry off every section declaration of the file (see the
    /// field's remarks): <see cref="Semantics.SectionHeaders"/>, the one spelling.</summary>
    private void BuildSectionHeaderRegistry(SyntaxNode root)
        => _sectionHeaders = Semantics.SectionHeaders.Read(root);

    /// <summary>True when the section is a HEADER and nothing else: a TOP-LEVEL declaration
    /// with no part, chord or lyrics block and no inline music — only directives
    /// (<c>section A { partial 8 }</c> in a by-part book). Its directives reach every play
    /// of the name through the registry, so the declaration itself has no music to emit.
    /// ⚠️ Top-level only, the line the LilyPond twin draws ("a header is exactly what it
    /// turns away", its section walk): a directives-only cell INSIDE a part —
    /// <c>part bl { section Body { } }</c> — is that part's play of the section, empty, and
    /// still opens the part (the bass corpus has one such book, an empty chord chart).</summary>
    private static bool IsHeaderOnly(SectionDeclarationSyntax section)
        => section.Parent is CompilationUnitSyntax
           && !Svg.Collector.MeasureCollector.SectionHasInlineMusic(section)
           && !DirectChildren(section).Any(c => c is PartBlockSyntax or ChordPartBlockSyntax or LyricsBlockSyntax);

    /// <summary>The octave shift written on the section REFERENCE currently being played
    /// (<c>~B'</c> = +1), read by <see cref="EmitPartMusic"/> when it arms the frame. It is
    /// a field rather than a parameter because the two things it moves are armed one level
    /// down, once per part block; <see cref="EmitSection"/> sets it for every section it
    /// emits — including the form-less path, which passes 0 — so it can never be left over
    /// from the previous play.</summary>
    private int _sectionOctaveOffset;

    private void EmitSection(SectionDeclarationSyntax section, int octaveOffset = 0)
    {
        _sectionOctaveOffset = octaveOffset;
        // A section is self-contained: its phrase auto-transpose baseline reverts
        // to the score's home key (a mid-section modulation cannot leak out).
        _ambientTonic = _homeTonic;
        // The section's header, by NAME (see the registry's remarks): the same header for the
        // by-section declaration that carries it and for a by-part cell whose header
        // is a standalone declaration.
        // ⚠️ ONLY A SECTION THAT WRAPS ITS MUSIC IN PART BLOCKS HAS A HEADER.
        // A by-part section holds its music INLINE, so a `key` or `time` written in the
        // MIDDLE of that music is also a direct child of the section node — and a scan of
        // the declaration read it as the section's header, applying it at the section's
        // FIRST bar. Measured 2026-08-31 on `section A { c'4 d e f | key g major g a b c | }`:
        // the page turns G major on at bar 2, the export claimed it from bar 1, and the
        // same book written by-section placed it correctly. The registry draws the
        // same line in the same words (MeasureCollector.SectionHasInlineMusic, which the
        // LilyPond exporter's BuildSectionHeaderRegistry already consults: "a declaration
        // with inline music walks its own directives as music and registers NOTHING").
        _sectionKey = _sectionHeaders.Keys.TryGetValue(section.SectionName, out var headerKey) ? headerKey : null;
        _sectionTime = _sectionHeaders.Times.TryGetValue(section.SectionName, out var headerTime) ? headerTime : null;
        _sectionTempo = _sectionHeaders.Tempos.TryGetValue(section.SectionName, out var headerTempo) ? headerTempo : null;
        _sectionPartial = _sectionHeaders.Partials.TryGetValue(section.SectionName, out var headerPartial) ? headerPartial : null;

        // The section's chord rows (owner's decisions 2026-09-29, EmitPendingChordRows): a
        // by-part chord track's section (`chords prog { section A { … } }`) holds a placed
        // row's bars and no part's music — remembered for this play, and nothing else of it
        // is written (until then it was walked as inline music under the bare-section owner
        // and wrote nothing but, on a lead sheet, an empty "Part 1"). A by-section cell
        // (`section A { … chords prog { C | F | } }`) is remembered beside its parts.
        if (section.Parent is ChordPartBlockSyntax byPartTrack)
        {
            if (byPartTrack.PartName is { } trackRow && _placedChordRows.Contains(trackRow))
                RememberChordRow(section.SectionName, trackRow, Svg.Collector.ChordNameCollector.SectionItems(section));
            return;
        }
        for (int i = 0; i < section.SlotCount; i++)
            if (section.GetChild(i) is ChordPartBlockSyntax { HasSections: false, PartName: { } cellRow } cell
                && _placedChordRows.Contains(cellRow))
                RememberChordRow(section.SectionName, cellRow, cell.Items);
        // A flat chord track gives this section the bars it prints (a repeat's are printed once, as here).
        foreach (var (flatRow, flatItems) in _flatRows.Take(_sectionBars.Canonical.GetValueOrDefault(section.SectionName)))
            RememberChordRow(section.SectionName, flatRow, flatItems);

        // Each section may contain part blocks
        var partBlocks = section.DescendantNodes().OfType<PartBlockSyntax>().ToList();

        if (partBlocks.Count > 0)
        {
            foreach (var partBlock in partBlocks)
                ProcessPartBlock(partBlock);
        }
        else if (IsHeaderOnly(section)
                 || (DirectChildren(section).Any() && DirectChildren(section).All(c => c is ChordPartBlockSyntax or LyricsBlockSyntax)))
        {
            // A standalone header (`section A { partial 8 }` beside the parts' cells): its
            // directives have already reached the registry, and it holds no music — emitting
            // it opened a part for it ("Part 1" when no single engraved part owned it) and
            // wrote nothing into it, an empty <part/>. A lead sheet's section — chord cells and
            // lyrics, no notes — is the same empty part (2026-09-29): its rows are remembered
            // above and get a part of their own (EmitRowAsItsOwnPart).
        }
        else
        {
            // No nested part blocks: the section holds its music INLINE — a by-part
            // `part m { section A { … } }` cell, or a standalone section (default part).
            // Emit it under the enclosing part's name; its lyrics map onto those notes.
            EmitGroupedByPartSection(section);
        }
    }

    private void EmitSectionByName(Dictionary<string, List<SectionDeclarationSyntax>> byName, string name,
        int octaveOffset = 0)
    {
        BeginPrintedPlay(); // one section play, whichever parts write it
        if (byName.TryGetValue(name, out var list))
        {
            foreach (var section in list)
                EmitSection(section, octaveOffset);
            PadPartsSilentInThisPlay(name, octaveOffset);
        }
    }

    /// <summary>
    /// The engraved parts that wrote NOTHING in the play just emitted get the section's bars
    /// as silence — the canonical count (<see cref="Svg.Collector.SectionBarCounts"/>) of empty
    /// <c>|</c> bars under the section's own header, the way the page pads their staves and
    /// the twin their voices — so every part's measure N stays the same bar, and a placed
    /// chord row over such a part has bars to stand in.
    /// </summary>
    /// <remarks>
    /// MEASURED 2026-09-29 (HANDOFF §1.1 第668's hole, Lab sessions/p684/probes): a bass with
    /// no block for section B exported B's two bars NOWHERE — its C followed its A, three
    /// measures against the melody's five (the twin and the MIDI had this right since
    /// 2026-09-29 / 2026-09-10) — and a row over a melody that wrote nothing in B lost B's
    /// harmonies, EmitPendingChordRows having no measure of that play to put them in.
    /// <para>
    /// Written through <see cref="EmitPartMusic"/> with the bars as its children, so the
    /// silent play is the same play as a written one to everything downstream: the part's
    /// header, the section's meter, key and pickup (the first bar is the pickup's length,
    /// as the twin's <c>s4 | s2. |</c>), the measure numbering, and the
    /// <c>_playStartMeasure</c> record the rows are placed by. A part with no <c>part</c>
    /// declaration (a lead sheet's rows) is not engraved and gets nothing.
    /// </para>
    /// </remarks>
    private void PadPartsSilentInThisPlay(string sectionName, int octaveOffset)
    {
        if (_playedSpec is not { } spec
            || !_sectionBars.Canonical.TryGetValue(sectionName, out int bars) || bars <= 0)
            return;
        foreach (var partName in spec.EngravedPartNames)
        {
            if (partName.Length == 0 || _playStartMeasure.ContainsKey((partName, _xmlPlaySerial)))
                continue;
            _sectionOctaveOffset = octaveOffset;
            // The bare bar line the author's own `| |` would be: ProcessNode's empty-bar rule
            // gives each a bar of silence (AddSilentBar), as PadVoice's padding does.
            var bar = new BarlineSyntax(new Syntax.InternalSyntax.BarlineGreen(
                new Syntax.InternalSyntax.SyntaxToken(SyntaxKind.Bar, "|"), null, null), null, 0);
            // Each bar in the score's meter there: another part's `time` at a bar's start is
            // written before it (SectionMeterPlan, HANDOFF §2 F-partmeter ⒜).
            var items = new List<SyntaxNode>(bars);
            for (int i = 0; i < bars; i++)
            {
                if (_meterPlan.ForeignChangeAt(sectionName, i, null) is { } time)
                    items.Add(time);
                items.Add(bar);
            }
            EmitPartMusic(partName, items);
            FitSilentPlayToWrittenBars(partName, sectionName);
        }
    }

    /// <summary>
    /// A silent play's bars take the length the parts that WROTE the play gave them. The
    /// padding writes each bar as a rest of the meter's length (<see cref="AddSilentBar"/>),
    /// the pickup excepted — but a section may end on a short bar its next play's pickup
    /// completes (<c>… | d'2 |</c> in 3/4, then <c>partial 4</c>), and the part with nothing
    /// in that section got a full <c>r2.</c> there: one beat longer than every other part's
    /// bar, numbered on as a bar of its own (<see cref="ContinueSplitBar"/> reads the length),
    /// and about 25 "parts will not align" warnings when the file was imported again
    /// (grammar evaluation 2, 2026-11-12, anthem.lys). Only shortened, and only where every
    /// writing part's bar is shorter: a bar somebody filled stays the meter's — an unmetered
    /// bar excepted, which has no meter to stay at.
    /// </summary>
    private void FitSilentPlayToWrittenBars(string partName, string sectionName)
    {
        if (!_partsByName.TryGetValue(partName, out var silent)
            || !_playStartMeasure.TryGetValue((partName, _xmlPlaySerial), out int start))
            return;
        int count = silent.Measures.Count - start;
        for (int i = 0; i < count; i++)
        {
            int written = 0;
            foreach (var ((otherName, play), otherStart) in _playStartMeasure)
            {
                if (play != _xmlPlaySerial || otherName == partName
                    || !_partsByName.TryGetValue(otherName, out var other)
                    || other.Measures.Count - otherStart != count)
                    continue;
                written = Math.Max(written, ElapsedTicks(other.Measures[otherStart + i]));
            }
            var rests = silent.Measures[start + i].Notes.Where(n => n.RawElement == null).ToList();
            // …and a bar under `time none` is as long as its music, longer than the meter's rest
            // too (grammar evaluation 3, 2026-11-13: five quarters against a whole rest).
            bool unmetered = _meterPlan.UnmeteredBarLength(sectionName, i) != null;
            if (written <= 0 || rests.Count != 1 || !rests[0].IsRest
                || (unmetered ? rests[0].Duration == written : rests[0].Duration <= written))
                continue;
            var (type, dots) = GetNoteType(new Fraction(written, 4 * _divisions));
            rests[0].Duration = written;
            rests[0].Type = type;
            rests[0].Dots = dots;
        }
    }

    // Segno / coda jump TARGETS wait here for the next section, whose first
    // measure they open (they mark where a jump lands).
    private readonly List<System.Xml.Linq.XElement> _pendingTargetDirections = new();

    /// <summary>Emits the structure's items in order: a section reference plays its
    /// section, a repeat block brackets its span with repeat barlines, a volta writes
    /// its <c>&lt;ending&gt;</c> brackets (<see cref="EmitVoltaRepeatBlock"/>) and a nav
    /// mark its <c>&lt;segno&gt;</c> / <c>&lt;coda&gt;</c> / <c>&lt;words&gt;</c>
    /// direction (<see cref="ApplyNavMark"/>, all ten <see cref="NavigationMarkType"/>),
    /// and a <c>_"text"</c> directive its own <c>&lt;words&gt;</c>
    /// (<see cref="ApplyCustomText"/>).</summary>
    private void WalkForm(SyntaxNode container, Dictionary<string, List<SectionDeclarationSyntax>> byName)
    {
        _pendingTargetDirections.Clear();
        _xmlPendingMarks.Clear();
        foreach (var item in FormWalk.Read(container))
        {
            switch (item)
            {
                // A plain and a silent (~) reference are the same emission — this
                // exporter writes no section label, so the tilde has nothing to hide.
                case FormWalk.SectionRef s:
                    EmitWithPendingTargets(() => EmitSectionByName(byName, s.Name, s.OctaveOffset));
                    break;
                case FormWalk.Repeat rb:
                    EmitWithPendingTargets(() => EmitRepeatBlock(rb, byName));
                    break;
                case FormWalk.Ending alt:
                    EmitWithPendingTargets(() =>
                    {
                        foreach (var s in alt.Sections)
                            EmitSectionByName(byName, s.Name, s.OctaveOffset);
                    });
                    break;
                case FormWalk.Other { Node: NavigationMarkSyntax nav }:
                    _xmlPendingMarks.Add(nav.MarkType);
                    ApplyNavMark(nav.MarkType);
                    break;
                case FormWalk.Other { Node: CustomTextSyntax custom }:
                    ApplyCustomText(custom.Text);
                    break;
                // A ':|' written in the form itself, outside any '|: … :|' block. It caps
                // the section just played, on every part — the barline is a score-level
                // object (MeasureCollector.SynchronizeBarlines), so it is not one part's.
                // A backward repeat with no matching forward one is MusicXML's own spelling
                // for "repeat from the beginning", which is the reading this grammar gives
                // a one-sided ':|', so nothing extra has to be written to say it.
                case FormWalk.LoneRepeatEnd:
                    _xmlRewind = true; // the piece so far plays again (PlayedOrder)
                    foreach (var p in Document.Parts)
                        if (p.Measures.Count > 0)
                            p.Measures[^1].RepeatBackward = true;
                    break;
            }
        }
    }

    /// <summary>Runs <paramref name="emit"/>, then opens each pending jump target
    /// (segno / coda) on the FIRST measure it produced.</summary>
    private void EmitWithPendingTargets(System.Action emit)
    {
        if (_pendingTargetDirections.Count == 0)
        {
            emit();
            return;
        }
        var startIdx = Document.Parts.ToDictionary(p => p, p => p.Measures.Count);
        emit();
        foreach (var p in Document.Parts)
        {
            int si = startIdx.GetValueOrDefault(p);
            if (p.Measures.Count <= si)
                continue;
            for (int k = _pendingTargetDirections.Count - 1; k >= 0; k--)
                p.Measures[si].Notes.Insert(0,
                    new MusicXmlNote { RawElement = new System.Xml.Linq.XElement(_pendingTargetDirections[k]) });
        }
        _pendingTargetDirections.Clear();
    }

    /// <summary>Places a structure navigation mark. Targets (segno / coda) are held
    /// for the next section's start; jump-from instructions (fine, to coda, D.C.,
    /// D.S. …) attach to the end of the section just played.</summary>
    private void ApplyNavMark(NavigationMarkType type)
    {
        var (dir, isTarget) = BuildNavDirection(type);
        if (dir == null)
            return;
        if (isTarget)
        {
            _pendingTargetDirections.Add(dir);
        }
        else
        {
            foreach (var p in Document.Parts)
                if (p.Measures.Count > 0)
                    p.Measures[^1].Notes.Add(
                        new MusicXmlNote { RawElement = new System.Xml.Linq.XElement(dir) });
        }
    }

    /// <summary>Places a form-level <c>_"text"</c> directive as a plain
    /// <c>&lt;words&gt;</c> direction, BELOW the staff, on the last measure emitted.</summary>
    /// <remarks>
    /// Neither the measure nor the side is chosen here; both are read off the engine that
    /// already draws this node.
    /// <list type="bullet">
    /// <item>MEASURE — MeasureCollector states the rule in as many words: free text between
    /// sections, "engraved like the jump-from navigation text at the END of the section just
    /// played", and it gives the item the same measure index those marks get
    /// (<c>CurrentMeasureIndex - 1</c>). That is what <see cref="ApplyNavMark"/>'s non-target
    /// branch already does here, so the attachment is shared rather than reinvented.</item>
    /// <item>SIDE — NOT shared, which is worth saying precisely because of the resemblance
    /// above. CustomTextEngraver's baseline is <c>2.0 - 5.5</c> Y-up from the staff middle,
    /// i.e. BELOW the staff; MusicMarkEngraver's is <c>2.0 - (-2.0)</c>, ABOVE it. The nav
    /// marks are rightly <c>placement="above"</c> and this one is <c>"below"</c>. Copying
    /// the whole of ApplyNavMark put it on the wrong side of the staff in the first draft,
    /// and nothing else in the suite reads placement.</item>
    /// </list>
    /// <para>
    /// No <c>&lt;sound&gt;</c>: unlike the ten navigation marks this carries no playback
    /// meaning, and a <c>&lt;sound&gt;</c> attribute would assert a jump nobody wrote. No
    /// empty-text guard either, for the same reason the side is not decided here — the
    /// collector adds the item whatever the string is, and a guard would make the two
    /// engines disagree about <c>_""</c>.
    /// </para>
    /// <para>
    /// ⚠️ The importer does not read <c>&lt;words&gt;</c> at all, so this does not round
    /// trip — but that is the state it was already in for the eight <c>&lt;words&gt;</c>
    /// navigation marks, not something this mapping introduces.
    /// </para>
    /// </remarks>
    private void ApplyCustomText(string text)
    {
        var dir = new System.Xml.Linq.XElement("direction",
            new System.Xml.Linq.XAttribute("placement", "below"),
            new System.Xml.Linq.XElement("direction-type",
                new System.Xml.Linq.XElement("words", text)));
        foreach (var p in Document.Parts)
            if (p.Measures.Count > 0)
                p.Measures[^1].Notes.Add(
                    new MusicXmlNote { RawElement = new System.Xml.Linq.XElement(dir) });
    }

    /// <summary>The MusicXML &lt;direction&gt; for a navigation mark, and whether it
    /// is a jump TARGET (segno / coda) rather than a jump-from instruction. Signs use
    /// &lt;segno&gt;/&lt;coda&gt;; the rest are &lt;words&gt;, each with the matching
    /// &lt;sound&gt; playback attribute so importers can follow the jumps.</summary>
    private static (System.Xml.Linq.XElement? dir, bool isTarget) BuildNavDirection(NavigationMarkType type)
    {
        static System.Xml.Linq.XElement Wrap(System.Xml.Linq.XElement inner, System.Xml.Linq.XElement sound)
            => new("direction", new System.Xml.Linq.XAttribute("placement", "above"),
                new System.Xml.Linq.XElement("direction-type", inner), sound);
        static System.Xml.Linq.XElement Words(string t) => new("words", t);
        static System.Xml.Linq.XElement Sound(string a, string v)
            => new("sound", new System.Xml.Linq.XAttribute(a, v));

        return type switch
        {
            NavigationMarkType.Segno => (Wrap(new("segno"), Sound("segno", "segno")), true),
            NavigationMarkType.Coda => (Wrap(new("coda"), Sound("coda", "coda")), true),
            NavigationMarkType.Fine => (Wrap(Words("Fine"), Sound("fine", "yes")), false),
            NavigationMarkType.ToCoda => (Wrap(Words("To Coda"), Sound("tocoda", "coda")), false),
            NavigationMarkType.DaCapo => (Wrap(Words("D.C."), Sound("dacapo", "yes")), false),
            NavigationMarkType.DaCapoAlFine => (Wrap(Words("D.C. al Fine"), Sound("dacapo", "yes")), false),
            NavigationMarkType.DaCapoAlCoda => (Wrap(Words("D.C. al Coda"), Sound("dacapo", "yes")), false),
            NavigationMarkType.DalSegno => (Wrap(Words("D.S."), Sound("dalsegno", "segno")), false),
            NavigationMarkType.DalSegnoAlFine => (Wrap(Words("D.S. al Fine"), Sound("dalsegno", "segno")), false),
            NavigationMarkType.DalSegnoAlCoda => (Wrap(Words("D.S. al Coda"), Sound("dalsegno", "segno")), false),
            _ => (null, false),
        };
    }

    /// <summary>A <c>|: … :|</c> repeat block. A <c>:|:</c> divider splits it into
    /// back-to-back repeat spans (each <c>:| |:</c>); every span is bracketed with a
    /// forward repeat on its first measure and a backward repeat on its last, per
    /// part — mirroring the inline-barline handling.</summary>
    private void EmitRepeatBlock(FormWalk.Repeat rb, Dictionary<string, List<SectionDeclarationSyntax>> byName)
    {
        // The block's plays are a repeat run: its body plays and endings (PlayedOrder).
        _xmlRunStart = true;
        _xmlRunCount = rb.ExplicitPlayCount ?? 0;
        if (rb.Children.Any(c => c is FormWalk.Ending))
            EmitVoltaRepeatBlock(rb, byName);
        else
            EmitPlainRepeatBlock(rb, byName);
        _xmlRole = Svg.Model.SectionRepeatRole.None;
        _xmlRunStart = false;
    }

    private void EmitPlainRepeatBlock(FormWalk.Repeat rb, Dictionary<string, List<SectionDeclarationSyntax>> byName)
    {
        var runs = new List<List<FormWalk.SectionRef>>();
        var cur = new List<FormWalk.SectionRef>();
        foreach (var child in rb.Children)
        {
            if (child is FormWalk.SectionRef s)
                cur.Add(s);
            else if (child is FormWalk.BothBar)
            {
                runs.Add(cur);
                cur = new List<FormWalk.SectionRef>();
            }
        }
        runs.Add(cur);

        foreach (var run in runs)
        {
            if (run.Count == 0)
                continue;
            _xmlRunStart = true; // a ':|:' divides two repeats
            _xmlRole = Svg.Model.SectionRepeatRole.Body;
            var startIdx = Document.Parts.ToDictionary(p => p, p => p.Measures.Count);
            foreach (var item in run)
                EmitSectionByName(byName, item.Name, item.OctaveOffset);
            foreach (var p in Document.Parts)
            {
                if (p.Measures.Count > startIdx.GetValueOrDefault(p))
                {
                    p.Measures[startIdx.GetValueOrDefault(p)].RepeatForward = true;
                    p.Measures[^1].RepeatBackward = true;
                    // `:|*4`: MusicXML's own count (the page prints "4×" over the bar). It was
                    // left off, so a reader played the riff twice (grammar evaluation 4, 2026-11-13).
                    p.Measures[^1].RepeatTimes = rb.ExplicitPlayCount ?? 0;
                }
            }
        }
    }

    /// <summary>A <c>|: BODY [1. E1] :| [2. E2]</c> volta repeat. The body opens the
    /// forward repeat; each ending gets a &lt;ending&gt; start/stop bracket — "stop" for a
    /// hooked end (<c>]</c>), "discontinue" for an open one (<c>-]</c>) or one its
    /// <c>voltaBracket N</c> cuts short; the backward repeat sits on the last measure before
    /// the <c>:|</c>.
    /// <para>
    /// A silent <c>~</c> ending is INDISTINGUISHABLE HERE, and that is the correct answer
    /// rather than a gap: the tilde binds to the section name and hides the section LABEL,
    /// and this exporter writes no section label at all — <c>EmitSectionByName</c> takes a
    /// name and emits music, so <c>~B</c> and <c>B</c> already reach it as the same call.
    /// Its ending bracket is emitted like any other.
    /// ⚠️ UNTIL 2026-08-25 THIS SUPPRESSED THE BRACKET, "as the engraving does" — and the
    /// engraving was wrong. The citation is what carried the defect across the output
    /// boundary; the quantity has three outputs and only one of them was ever right.
    /// </para></summary>
    private void EmitVoltaRepeatBlock(FormWalk.Repeat rb, Dictionary<string, List<SectionDeclarationSyntax>> byName)
    {
        bool forwardPending = true;
        // The last ending the block closes on returns when it plays a pass before the last
        // (RepeatPasses.EndingReturns): `[1,3. B] :| [2. C]` ends C in a backward repeat no ':|'
        // was written for. Until 2026-09-30 the file had none there.
        int highestPass = rb.Children.OfType<FormWalk.Ending>().Select(e => e.Node.Numbers.DefaultIfEmpty(0).Max()).DefaultIfEmpty(0).Max();
        int closingEnding = -1;
        for (int k = 0; k < rb.Children.Count; k++)
            if (rb.Children[k] is FormWalk.Ending)
                closingEnding = k;
            else if (rb.Children[k] is FormWalk.RepeatEnd)
                closingEnding = -1;

        for (int k = 0; k < rb.Children.Count; k++)
        {
            var child = rb.Children[k];
            if (child is FormWalk.Ending { Node: var alt } ending)
            {
                _xmlRole = Svg.Model.SectionRepeatRole.Ending;
                _xmlEndingPasses = PassSet.Of(alt.Numbers);
                var startIdx = Document.Parts.ToDictionary(p => p, p => p.Measures.Count);
                // One <ending> across all of the ending's sections: start on the first
                // measure of the first, stop on the last measure of the last.
                foreach (var s in ending.Sections)
                {
                    EmitSectionByName(byName, s.Name, s.OctaveOffset);
                    _xmlRole = Svg.Model.SectionRepeatRole.EndingContinued;
                }
                string num = EndingNumbers(alt);
                // END SHAPE and LENGTH (owner's design 2026-09-28, the page's reading in
                // MeasureCollector.EndingBracket): `]` stops with a hook ("stop"), `-]` without
                // one ("discontinue"); `voltaBracket N` puts the end at the ending's Nth bar,
                // always "discontinue" there — a cut bracket is not the ending's end.
                // ⚠️ `voltaBracket line` has no reading here: a MusicXML file carries no
                // system breaks of the page's, so the ending is written whole.
                var length = alt.LengthUnder(ScoreLayoutPlan().VoltaBracket);
                foreach (var p in Document.Parts)
                {
                    int first = startIdx.GetValueOrDefault(p);
                    if (p.Measures.Count <= first) continue;
                    int last = p.Measures.Count - 1;
                    int stopAt = length.LastBar(first, last);
                    p.Measures[first].EndingStartNumbers = num;
                    p.Measures[stopAt].EndingStopNumbers = num;
                    p.Measures[stopAt].EndingStopType = alt.EndsHooked && stopAt == last ? "stop" : "discontinue";
                    if (forwardPending) p.Measures[first].RepeatForward = true;
                    if (k == closingEnding && RepeatPasses.EndingReturns(alt.Numbers, highestPass))
                        p.Measures[last].RepeatBackward = true;
                }
                forwardPending = false;
            }
            else if (child is FormWalk.SectionRef s)
            {
                _xmlRole = Svg.Model.SectionRepeatRole.Body;
                var startIdx = Document.Parts.ToDictionary(p => p, p => p.Measures.Count);
                EmitSectionByName(byName, s.Name, s.OctaveOffset);
                if (forwardPending)
                {
                    foreach (var p in Document.Parts)
                        if (p.Measures.Count > startIdx.GetValueOrDefault(p))
                            p.Measures[startIdx.GetValueOrDefault(p)].RepeatForward = true;
                    forwardPending = false;
                }
            }
            else if (child is FormWalk.RepeatEnd)
            {
                // The :| repeats back to the |:; it caps the ending just played.
                foreach (var p in Document.Parts)
                    if (p.Measures.Count > 0)
                        p.Measures[^1].RepeatBackward = true;
            }
        }
    }

    /// <summary>Whether the item written right after <paramref name="ending"/> is a <c>:|</c>
    /// (or a <c>:|:</c>) — the bar line that closes an ending written without its <c>]</c>.</summary>
    private static bool NextIsRepeatEnd(InlineVoltaSyntax ending)
    {
        if (ending.Parent is not { } parent)
            return false;
        bool passed = false;
        foreach (var sibling in parent.ChildNodes())
        {
            if (passed)
                return sibling is BarlineSyntax { BarToken.Kind: SyntaxKind.RepeatEndBar or SyntaxKind.RepeatBothBar };
            passed = ReferenceEquals(sibling, ending);
        }
        return false;
    }

    /// <summary>
    /// A repeat sign or an ending written in ONE part's music is the score's
    /// (docs/inline-repeat-design.md §3.2): every part's same measure carries it, as every
    /// part carries the form's (<see cref="EmitRepeatBlock"/> writes each part). The page draws
    /// them on every staff and the MIDI repeats every part; until 2026-11-14 the document wrote
    /// them in the part that wrote them only (Lab sessions/p1243/stage0.md), so a reader that
    /// takes its repeats per part played the others straight through.
    /// </summary>
    private void SpreadRepeatSignsToEveryPart()
    {
        if (_document is not { Parts: { Count: >= 2 } parts })
            return;
        int bars = parts.Max(p => p.Measures.Count);
        for (int k = 0; k < bars; k++)
        {
            bool forward = false, backward = false;
            int times = 0;
            string? starts = null, stops = null, stopType = null;
            foreach (var part in parts)
            {
                if (k >= part.Measures.Count)
                    continue;
                var m = part.Measures[k];
                forward |= m.RepeatForward;
                backward |= m.RepeatBackward;
                times = Math.Max(times, m.RepeatTimes);
                starts ??= m.EndingStartNumbers;
                if (m.EndingStopNumbers != null && stops == null)
                    (stops, stopType) = (m.EndingStopNumbers, m.EndingStopType);
            }
            if (!forward && !backward && starts == null && stops == null)
                continue;
            foreach (var part in parts)
            {
                if (k >= part.Measures.Count)
                    continue;
                var m = part.Measures[k];
                m.RepeatForward |= forward;
                m.RepeatBackward |= backward;
                if (backward && times > m.RepeatTimes)
                    m.RepeatTimes = times;
                m.EndingStartNumbers ??= starts;
                if (m.EndingStopNumbers == null && stops != null)
                    (m.EndingStopNumbers, m.EndingStopType) = (stops, stopType);
            }
        }
    }

    // The navigation marks the parts' music writes, by the measure index they stand on.
    private readonly List<(int Bar, NavigationMarkType Type)> _musicNavMarks = new();

    /// <summary>
    /// A navigation mark written in ONE part's music is the score's: every part's same measure
    /// carries its sign or words and its <c>&lt;sound&gt;</c>, as every part carries the form's
    /// (<see cref="ApplyNavMark"/>). MEASURED before (2026-11-14, Lab sessions/p1244/probe/e-nav):
    /// a mark in the music was not written at all, while the page drew it and the MIDI followed it.
    /// </summary>
    private void WriteTheMusicsNavigationMarks()
    {
        if (_document == null)
            return;
        foreach (var (bar, type) in _musicNavMarks)
        {
            var (dir, isTarget) = BuildNavDirection(type);
            if (dir == null)
                continue;
            foreach (var part in _document.Parts)
            {
                if (bar >= part.Measures.Count)
                    continue;
                var note = new MusicXmlNote { RawElement = new System.Xml.Linq.XElement(dir) };
                if (isTarget)
                    part.Measures[bar].Notes.Insert(0, note);
                else
                    part.Measures[bar].Notes.Add(note);
            }
        }
    }

    /// <summary>The MusicXML <c>&lt;ending number&gt;</c> list for a volta: "1", a
    /// range <c>[1-3.]</c> → "1,2,3", a list <c>[1,3,5.]</c> → "1,3,5" — the passes every
    /// reader plays it by (<see cref="FormAlternativeSyntax.Numbers"/>).</summary>
    private static string EndingNumbers(FormAlternativeSyntax alt)
    {
        var passes = alt.Numbers.ToList();
        return passes.Count == 0 ? alt.AlternativeNumber.ToString() : string.Join(",", passes);
    }

    private void ProcessPartBlock(PartBlockSyntax partBlock)
    {
        // The score's meter (SectionMeterPlan): another part's `time` at a bar's start is this
        // part's <time> there too (StartNewMeasure).
        EmitPartMusic(partBlock.Name, DirectChildren(partBlock),
            (partBlock.Parent as SectionDeclarationSyntax)?.SectionName, partBlock);
        PadVoice(partBlock);
    }

    // The book's section voices (SectionBarCounts.BuildSemanticIndex), read once per Export.
    private Svg.Collector.SectionBarCounts.SemanticIndex _sectionBars = new();

    /// <summary>
    /// The silent measures that bring one part voice's span of a section up to the section's
    /// canonical bar count — what the page pads the short staff with (MeasureCollector's
    /// section padding), so every part's measure N is the same bar: without it a one-bar
    /// melody A beside a two-bar bass A exported melody with one measure fewer and its B
    /// beside bass's A (scratch/p363/pm-two-parts.lys: P1 2 measures, P2 3; MEASURED
    /// 2026-09-10). Written as the bare bar lines the author's own <c>| |</c> would be —
    /// <see cref="ProcessNode"/>'s empty-bar rule gives each a bar of silence
    /// (<see cref="AddSilentBar"/>) — with one extra when the voice's last bar is still open
    /// (that first bar line only closes it; the index says). The count is the SEMANTIC one
    /// (<c>R1*4</c> is four bars, a repeat its played length).
    /// </summary>
    private void PadVoice(SyntaxNode voice)
    {
        int missing = _sectionBars.Missing(voice, out bool open);
        if (missing <= 0)
            return;
        // Silence follows the part's last note: no tie is carried over it.
        if (_currentPartName != null && _openAtEnd.Remove((_currentPartName, _xmlPlaySerial), out var hanging))
            foreach (var n in hanging) n.TieStart = false;
        if (_currentMeasure == null)
        {
            // The number follows the part's last written bar: the empty measure the block's
            // closing bar line opened took a number and was dropped unwritten by
            // FlushCurrentMeasure, so the padding bar was numbered one too high (measured
            // 2026-09-29 on SectionVoicePaddingExportTests' ChordRowLonger: 1, 3, 3).
            _measureNumber = _currentPart is { Measures.Count: > 0 } p ? p.Measures[^1].Number + 1 : 1;
            StartNewMeasure();
        }
        var bar = new BarlineSyntax(new Syntax.InternalSyntax.BarlineGreen(
            new Syntax.InternalSyntax.SyntaxToken(SyntaxKind.Bar, "|"), null, null), null, voice.Position);
        var key = voice is MusicBlockSyntax { Parent: PartBlockSyntax block } ? block : voice;
        var written = _sectionBars.ByContainer.GetValueOrDefault(key);
        for (int i = 0; i < missing + (open ? 1 : 0); i++)
        {
            // The bar this bar line writes empty is in the score's meter there
            // (SectionMeterPlan, HANDOFF §2 F-partmeter ⒜): another part's `time` at its start
            // is written here too, as PadPartsSilentInThisPlay does.
            int at = (written?.Bars ?? 0) + i - (open ? 1 : 0);
            if (written != null && at >= written.Bars
                && _meterPlan.ForeignChangeAt(written.SectionName, at, key) is { } time)
                ProcessNode(time);
            ProcessNode(bar);
        }
    }

    // The meters other parts write into each section's bars (SectionMeterPlan), read once per Export.
    private Svg.Collector.SectionMeterPlan _meterPlan = Svg.Collector.SectionMeterPlan.Empty;

    // The play StartNewMeasure asks the plan for: its section (null: none), the voice
    // container whose own changes the plan leaves to it, the part and its first bar.
    private string? _planSection;
    private SyntaxNode? _planContainer;
    private MusicXmlPart? _planPart;
    private int _planFirstMeasure;

    /// <summary>A by-part section (<c>part m { section A { … } }</c>) holds its music
    /// INLINE — not in a nested part block — so it is emitted here under the ENCLOSING
    /// part's name (and clef/transpose), exactly like the by-section
    /// <c>section A { m { … } }</c> form. Without this the inline notes hit
    /// <see cref="ProcessNode"/>'s skip-declarations case and the part exported EMPTY.</summary>
    /// <remarks>
    /// ⚠️ A section inside NO part declaration is a BARE section, and the name it is emitted
    /// under decides which header it reads. It used to fall straight to "Part 1" — a name no
    /// declaration answers — so the music came out at the default anchor with no sounding
    /// shift, whatever the part it is drawn on says. The score is what says whose it is
    /// (see <see cref="_bareSectionOwner"/>); "Part 1" remains for a file that names nobody.
    /// </remarks>
    private void EmitGroupedByPartSection(SectionDeclarationSyntax section)
    {
        EmitPartMusic(
            EnclosingPartName(section) ?? _bareSectionOwner ?? "Part 1",
            DirectChildren(section),
            section.Parent is PartDeclarationSyntax ? section.SectionName : null, section);
        PadVoice(section);
    }

    /// <summary>The non-token child nodes of a container, in order.</summary>
    private static IEnumerable<SyntaxNode> DirectChildren(SyntaxNode node)
    {
        for (int i = 0; i < node.SlotCount; i++)
            if (node.GetChild(i) is { } child && child is not SyntaxTokenNode)
                yield return child;
    }

    /// <summary>The name of the <c>part</c> declaration a node sits inside, or null when it
    /// is not by-part (a standalone section maps to the default "Part 1").</summary>
    private static string? EnclosingPartName(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is PartDeclarationSyntax pd)
                return pd.Name.Text;
        return null;
    }

    /// <summary>Emits one span of a part's music (a by-section part block, or a
    /// by-part section's inline body) under <paramref name="partName"/>: sets up the
    /// part (clef / transpose / fresh frame), processes the music children, and maps any
    /// lyrics onto the notes just emitted.</summary>
    private void EmitPartMusic(string partName, IEnumerable<SyntaxNode> children,
        string? planSection = null, SyntaxNode? planContainer = null)
    {
        EnsurePart(partName);
        // The play's place in the score's meter (SectionMeterPlan): read by StartNewMeasure.
        _planSection = _meterPlan.IsEmpty ? null : planSection;
        _planContainer = planContainer;
        _planPart = _currentPart;
        _planFirstMeasure = _currentPart!.Measures.Count;
        // The score's own `transpose` on top of the part's, as the page composes them: the key
        // follows (EffectiveKeyFifths), and the harmonies (ScoreChordMove).
        _currentTranspose = PitchTransposer.NullIfIdentity(PitchTransposer.Compose(
            _root != null ? PartTranspose.Read(_root, partName) : null, _playedSpec?.ScoreTranspose));
        ApplyPartHeader(partName);
        _pedalPart = partName;
        _lastPitchedNote = null; // ho/po never pairs across parts

        // Reset state for this part's continuation. The relative frame starts at the part's
        // own anchor — the octave it PRINTS — not at a fixed middle C.
        // ⚠️ …moved by whatever the section REFERENCE that opened this play asked for
        // (`~B'` = +1). Both anchors move, because the two octave modes read different ones:
        // relative resolves nearest to _currentOctave, absolute measures from _octaveAnchor.
        // ApplyPartHeader re-arms _octaveAnchor on every call, so this adds and never
        // accumulates (OctaveContext.ResetForSection is the collector's spelling of it).
        _currentOctave = _partAnchorOctave + _sectionOctaveOffset;
        _octaveAnchor += _sectionOctaveOffset;
        _currentStep = RelativeOctave.FrameStartStep;
        _ambientTonic = _homeTonic; // each voice starts at the score's home key
        // ... and so does its SIGNATURE, before the section states one of its own. Both
        // halves of "a section is self-contained" have to be here: reverting the baseline
        // and not the fifths would let one section's key print over the next one's.
        // ⚠️ No measure is open across this point — the change belongs to the bar
        // StartNewMeasure is about to open, not to whatever the previous part left behind.
        _currentMeasure = null;
        // The part's home: its header's key, else the file's — what the page opens each of its
        // sections in before the section states a key of its own (MeasureCollector.ApplyPartHeaderKey).
        if ((PartHomeKey(partName) ?? _homeKey) is { } hk) (_keyFifths, _keyMode, _keyCustomXml) = hk;
        // ⚠️ THE METER REVERTS HERE TOO — the third half of "a section is self-contained".
        // A section that states no `time` of its own opens at the SCORE meter
        // (MeasureCollector.ProcessSectionPrologue; ScoreHomeMeter carries the rule), and
        // this exporter kept the previous section's mid-music change instead: measured
        // 2026-08-31, `section A { … time 3/4 … } section B { … }` exported every one of
        // B's bars in 3/4 while the page draws them in 4/4.
        // The bar the play BEFORE this one closed in — a bar full under its own meter leaves
        // nothing for this play's first bar to complete (ContinueSplitBar).
        int barTicksBefore = _bars.SenzaMisura ? 0 : MeterTicks();
        if (_sectionTime is null)
            _bars.RevertToHome();
        // ⚠️ AND A RESTORE HAS TO BE *WRITTEN*, not merely held. Both reverts above only
        // moved the running state; nothing marked the document dirty, so the next
        // StartNewMeasure's `else if (_attributesDirty)` arm never ran and the revert was
        // silent. SyncAttributes compares against _writtenKey/_writtenTime, so arming it
        // unconditionally emits exactly the boundaries that actually changed something.
        _attributesDirty = true;
        if (_sectionTime is { } st) ProcessTimeSignature(st);
        if (_sectionKey is { } sk) ProcessKeySignature(sk);
        _octaveAbsolute = _initialOctaveAbsolute; // restore file-level octave mode
        // THE SECTION CARRY RULE, for the tie: the open starts a part leaves at the end of a
        // block are matched with the first notes of the plays that follow it in the PLAYED
        // order once the whole document is written (FinishCarriedTies). Until 2026-09-28 they
        // were forgotten here unretracted, so a `c~ ||` into the next section's `c`, which the
        // page draws, was written as a tie start with no stop. A second block of the same part
        // in the SAME play continues it in the flow, as it always did.
        _tieToNextNote = false;
        _tieOpen.Clear();
        // The line a part's dynamics ride is the part's, and it runs on through its sections as
        // the page's does (DynamicLineSides.Resolve reads a staff's voice from end to end): a
        // hairpin written `.up` that the next section's level ends has that level above too.
        // Until 2026-11-28 the line was forgotten at every block, and the level was written
        // `below` under a page that draws it above (Lab sessions/p1405/cut s4).
        // (NO OBSERVER for the kept moment, session 1405's poison Q5: a block's first mark
        // stands in a bar the block before it did not write. Kept with the line it belongs to.)
        if (_currentPartName is { } leavingPart)
            _linesByPart[leavingPart] = (_line, _lineMoment, new(_laterVoiceLines));
        _currentPartName = partName;
        _laterVoiceLines.Clear();
        if (_linesByPart.TryGetValue(partName, out var ownLines))
        {
            (_line, _lineMoment) = (ownLines.Line, ownLines.Moment);
            foreach (var (voice, line) in ownLines.Later)
                _laterVoiceLines[voice] = line;
        }
        else
            (_line, _lineMoment) = (default, default);
        if (_openAtEnd.Remove((partName, _xmlPlaySerial), out var samePlay))
        {
            _tieOpen.AddRange(samePlay);
            _tieToNextNote = true;
        }
        _defaultDuration = Fraction.Quarter;

        // If this is the first measure for this part, add attributes
        bool isFirst = _currentPart!.Measures.Count == 0;
        // The section's header tempo, in the collector's order (time, tempo, key, partial):
        // read before the part's opening measure so that measure's direction carries it as
        // the piece's opening tempo, and after any later measure is opened so ProcessTempo
        // writes it as a metronome direction at the section's start. Until 2026-09-17 it
        // reached the document only because the header declaration was walked as music
        // (`section A { tempo 110 }` in the bass corpus's test.lys — 110 became 120 the
        // moment the header stopped being played).
        // The tempo a play's music states stands when the play ends, whichever part states it:
        // every part of the play starts from the section's head (the reset below), so the
        // standing tempo was the LAST part's, and a `tempo "Slower" 4 = 80` in the first
        // part's music was forgotten by the time the next section's header asked whether it
        // restates the tempo standing (grammar evaluation 4, r-14, found 2026-11-14).
        if (_tempoPlaySerial != _xmlPlaySerial)
        {
            if (_tempoStatedInThePlay is { } left)
                _tempoStanding = left;
            _tempoStatedInThePlay = null;
            _tempoPlaySerial = _xmlPlaySerial;
        }
        else
        {
            // A later part of the same play asks the head's questions of the tempo the head
            // left, not of one an earlier part's music stated since.
            _tempoStanding = _tempoAfterTheHead;
        }
        // A part opens at the piece's opening tempo, not at the one the parts walked before it
        // left running: `tempo "Slower" 4 = 80` in the first part's second bar was the second
        // part's opening tempo (grammar evaluation 4, 2026-11-13).
        if (isFirst)
            (_tempo, _tempoExact, _tempoStated, _tempoBeatUnit, _tempoBeatDots, _tempoHiddenWords, _tempoMarking, _tempoWordsAlone) = _openingTempo;
        if (_sectionTempo is { } sectionTempo && isFirst)
            ProcessTempo(sectionTempo);
        // The bar the play opens in — what a split bar's two halves must add up to.
        int barTicksAtStart = _bars.SenzaMisura ? 0 : MeterTicks();
        StartNewMeasure(addAttributes: isFirst);
        // …unless it restates the tempo standing: held over this section, it is no direction
        // (SectionHeaders.RestatesTempo; grammar evaluation 3, 2026-11-13).
        if (_sectionTempo is { } laterSectionTempo && !isFirst
            && !Semantics.SectionHeaders.RestatesTempo(laterSectionTempo, _tempoStanding))
            ProcessTempo(laterSectionTempo);
        // The page's standing tempo after a section's head (MeasureCollector._tempoStanding):
        // the header's; the file's where the part opens; else the one standing — a section
        // that states no tempo keeps it, and the document writes nothing there (the tempo is
        // not reset at a section: owner's decision 2026-08-31, HANDOFF §3).
        if (_sectionTempo == null && isFirst)
            _tempoStanding = _fileTempo;
        _tempoAfterTheHead = _tempoStanding;
        // The section's header pickup shortens this part's first bar of the section — the
        // page applies its registry at the same spot, after the section meter, so the pickup
        // restores to the section's own time when it closes (MeasureCollector.Form.cs).
        if (_sectionPartial is { } sectionPartial)
            ArmPickup(sectionPartial);

        // Process the music; the lyrics are written once every part is (WriteLyrics).
        int measuresBefore = _currentPart!.Measures.Count;
        // Where this play's bars of the part start — the home of a chord row's harmonies.
        _playStartMeasure.TryAdd((partName, _xmlPlaySerial), measuresBefore);
        _inPartMusic = true;
        foreach (var child in children)
            ProcessNode(child);
        _inPartMusic = false;

        // A hairpin the carry rule cuts stops at this play's end, before the bar is flushed.
        CloseCutWedge();
        FlushCurrentMeasure();
        ContinueSplitBar(measuresBefore, barTicksAtStart, barTicksBefore);

        // The block's first onset (what a tie carried into this play stops on), and what it
        // leaves open (FinishCarriedTies matches them once every play is written).
        _firstOnset.TryAdd((partName, _xmlPlaySerial), FirstOnset(_currentPart!, measuresBefore));
        if (_tieToNextNote && _tieOpen.Count > 0)
        {
            _openAtEnd[(partName, _xmlPlaySerial)] = _tieOpen.ToList();
            if (_currentPart is { Measures.Count: > 0 } written)
                _playEndBars.Add((written, written.Measures.Count - 1));
        }
        _tieOpen.Clear();
        _tieToNextNote = false;
    }

    private void EnsurePart(string name)
    {
        _barSeenInScope = false;
        // The written-attributes record is the part's own (its remark says why).
        if (_currentPart is { Name: { } leaving })
            _writtenByPart[leaving] = (_writtenKey, _writtenTime, _writtenClef);
        (_writtenKey, _writtenTime, _writtenClef) = _writtenByPart.TryGetValue(name, out var written)
            ? written
            : (null, null, null);
        if (_partsByName.TryGetValue(name, out var existing))
        {
            _currentPart = existing;
            // The number follows the part's LAST WRITTEN bar, as PadVoice's does — not the
            // count of its bars. The two differ by one whenever the part opened with a
            // pickup (bar 0): counted, `0 | 1 … 8` is nine bars, and the next play's first bar
            // was numbered 10 — `Greensleeves` skipped 9 and `I'm Your Man`, whose first
            // section is the pickup alone, went 0, 2, 3 (measured 2026-10-03, p756, over the
            // 998-book corpus: every by-section book with a header pickup skipped a number
            // at its second section).
            _measureNumber = existing.Measures.Count > 0 ? existing.Measures[^1].Number + 1 : 1;
        }
        else
        {
            _currentPart = new MusicXmlPart { Name = name };
            Document.Parts.Add(_currentPart);
            _partsByName[name] = _currentPart;
            _measureNumber = 1;
        }
    }

    private void FlushCurrentMeasure()
    {
        if (_currentMeasure != null && _currentMeasure.Notes.Count > 0 && _currentPart != null)
        {
            _currentPart.Measures.Add(_currentMeasure);
            NoteTheTiesOpenAtTheBarsEnd();
        }
        else if (_currentMeasure is { } dropped)
        {
            // A measure dropped UNWRITTEN hands its number back: the empty bar a block's
            // closing bar line opened took the next number, and the music after the block
            // was numbered past it — `voice { c'2 d | e2 f | } { … }` then a third bar went
            // 1, 2, 4 (test/multi-voice, and nine more books of the corpus, 2026-10-03,
            // p757). PadVoice and EnsurePart resume from the last written bar for the same
            // reason; this is the one spelling under them. Bar 0 (an implicit pickup never
            // written) hands nothing back — the count after it is 1 either way.
            if (dropped.Number >= 1)
                _measureNumber = dropped.Number;
            // A percent run that ends its block leaves its STOP on the empty bar its closing
            // bar line opened, which is not written: the stop moves to the part's next bar, in
            // the next play (StartNewMeasure), so the reader's repeat does not run on to the end.
            if (dropped.Attributes is { MeasureRepeat: "stop" } && _currentPartName != null)
                _pendingRepeatStop[_currentPartName] = dropped.Attributes.MeasureRepeatBars;
        }
        _currentMeasure = null;
        _bars.SpendPartial();
        _justAutoClosedPickup = false;
        _barClosedByBlock = false;
        _spanEndedOnBarLine = false;
        _barSeenInScope = false;
    }

    /// <summary>
    /// The bar an empty <c>| |</c> stands for: one bar of silence — the pickup's length while
    /// a <c>partial</c> is pending, the meter's otherwise — written as the rest the author's
    /// own <c>s1</c> would have produced (<see cref="ProcessRest"/>), so the two spellings
    /// stay one document (EmptyBarExportTests).
    /// </summary>
    /// <remarks>
    /// Owner's decision 2026-08-28: the page fills the bar with a full-measure spacer
    /// (MeasureBuilder.EmitEmptyMeasure) and the MIDI counts it (MidiExporter.MeasureTicks);
    /// this walk reused the empty measure and wrote NO bar, so <c>c1 | | e1</c> exported two
    /// measures where the page draws three, and an empty pickup <c>partial 4 | c4 …</c> pulled
    /// the <c>c4</c> into measure 0 (MEASURED 2026-09-09, scratch/p358/midi). Under
    /// <c>time none</c> the last metered length stands, as it does on the page.
    /// </remarks>
    private void AddSilentBar()
    {
        if (_currentMeasure == null) return;
        var length = _bars.BarLength;
        var (type, dots) = GetNoteType(length);
        _currentMeasure.Notes.Add(new MusicXmlNote
        {
            IsRest = true,
            Duration = FractionToTicks(length),
            Type = type,
            Dots = dots
        });
        _lastPitchedNote = null;
        _lastEmittedNotes.Clear();
        // The pickup, if one was pending, is this bar: spent.
        _bars.SpendPartial();
    }

    /// <summary>
    /// Anacrusis: the measure currently being built is a pickup of the declared length. Mark
    /// it implicit and arm the duration-based auto-close (no written barline required) — the
    /// ONE arm for a <c>partial</c> written in the music and for a section header's
    /// (<see cref="EmitPartMusic"/>). A LEADING pickup — the part's first measure — is bar 0,
    /// so the first FULL measure becomes 1; a pickup later in the part keeps the number it
    /// was dealt and the count runs on, which is how the page numbers it (Measure.IsPickup:
    /// "a LEADING pickup (index 0) is bar 0"; LayoutEngine.Annotations shifts the numbers by
    /// one only when measures[0] is the pickup). Until 2026-09-17 every pickup restarted the
    /// count at 0 — a mid-piece <c>partial</c> numbered the rest of the part from 1 again.
    /// LILYPOND-REF: ly/music-functions-init.ly:1697-1705 partial = context-spec-music 'Timing
    /// </summary>
    private void ArmPickup(PartialDeclarationSyntax partial)
    {
        if (_currentMeasure == null || _currentMeasure.Notes.Count != 0)
            return;
        _currentMeasure.Implicit = true;
        if (_currentPart != null && _currentPart.Measures.Count == 0)
        {
            _currentMeasure.Number = 0;
            _measureNumber = 1;
        }
        _bars.SetPartial(partial.ToFraction());
        _pickupAccumulated = Fraction.Zero;
    }

    /// <summary>Puts the pending pickup back as it stood: each voice of a span reads its own.</summary>
    private void RestorePickup(Fraction? partial, Fraction accumulated)
    {
        if (partial is { } pending)
            _bars.SetPartial(pending);
        else
            _bars.SpendPartial();
        _pickupAccumulated = accumulated;
    }

    /// <summary>
    /// While a 'partial' pickup is pending, accumulate the duration written into it and
    /// auto-close the implicit measure once it reaches the declared length — even
    /// with no written barline — mirroring MeasureBuilder.AddItem so MusicXML and SVG
    /// split the pickup identically. A bar line before that closes the bar and spends
    /// the pickup short (the bar-line arm of <see cref="ProcessNode"/>), as the page does.
    /// </summary>
    private void MaybeClosePickup(Fraction added)
    {
        if (_bars.Partial is not { } pickup)
            return;
        // A tuplet's note fills its share: a triplet pickup closed on its second eighth until
        // 2026-11-04, and its third note stood in a bar of its own (Chaminade, Pays bleu).
        int sounding = added.Numerator, over = added.Denominator;
        foreach (var (actual, normal) in _tupletStack)
        {
            sounding *= normal;
            over *= actual;
        }
        _pickupAccumulated += new Fraction(sounding, over);
        if (_pickupAccumulated >= pickup)
        {
            _bars.SpendPartial();
            if (_currentMeasure != null && _currentPart != null && _currentMeasure.Notes.Count > 0)
            {
                _currentPart.Measures.Add(_currentMeasure);
                StartNewMeasure();
                _justAutoClosedPickup = true;
            }
        }
    }

    /// <summary>
    /// Closes the open bar when a repeat pass ends on a FULL bar with no bar line written
    /// after it — a body <c>r2. | r2.</c> in 3/4 — as the page does (MeasureBuilder
    /// completes a bar when it reaches the time signature). Without it each pass ran on into
    /// the next: that body exported as <c>r | r r | r …</c>, two rests to a 3/4 bar.
    /// </summary>
    private void CloseFullBarAtPassEnd()
    {
        if (_currentMeasure is not { Notes.Count: > 0 } open || _currentPart == null
            || _bars.SenzaMisura || _bars.Partial is not null)
            return;
        int barTicks = MeterTicks();
        if (ElapsedTicks(open) < barTicks)
            return;
        _currentPart.Measures.Add(open);
        StartNewMeasure();
        _barClosedByBlock = true;
        _spanEndedOnBarLine = false;
    }

    // The time a measure's notes fill: the furthest point any voice reaches (a <backup>
    // rewinds for the next voice; chord members and grace notes take no time; raw elements
    // — directions, harmony — none either).
    /// <summary>
    /// The bar a section boundary splits is ONE bar for the numbering: a play whose first bar
    /// is the rest of the bar the play before it left short — the two together exactly one
    /// bar of the meter the play opens in, the bar before it no pickup — takes the number of
    /// that bar and is implicit (a reader displays no number on it), and the play's later
    /// bars follow from there. The page's rule (MeasureCollector.SectionBoundaryContinuations,
    /// BarNumberEngraver.NumberMeasures: <c>ContinuesBar</c>): written that way when a repeat
    /// sign or a volta bracket stands mid-bar — <c>|: A [1. B] :| [2. C]</c> where A ends on
    /// the half bar and every ending opens with the other half. The play's declared
    /// <c>partial</c> completes the bar before it the same way (the upbeat finishes the
    /// incomplete bar it follows, LilyPond's mid-piece <c>\partial</c>; until session 795 it
    /// was a pickup bar of its own, 1, 2, 3i, 4 for the page's 1 2 3 4 — now 1, 2, 2i, 3 for
    /// 1 2 2 3, the owner's decision for musical validity). A second ending's first bar
    /// follows the FIRST ending's last bar in this document (the body is written once, under
    /// repeat bar lines), which is a full bar, so it is numbered on — as the page numbers it
    /// ("bar numbers continue through alternatives"). Until 2026-10-03 (p759, owner's GO) the
    /// MusicXML numbered both halves: 1, 2, 3 where the page prints 1, 2, 2 and the twin's
    /// LilyPond 1, 2, 3.
    /// </summary>
    private void ContinueSplitBar(int firstIndex, int barTicks, int prevBarTicks)
    {
        var measures = _currentPart!.Measures;
        if (barTicks <= 0 || prevBarTicks <= 0 || firstIndex <= 0 || firstIndex >= measures.Count)
            return;
        var prev = measures[firstIndex - 1];
        var first = measures[firstIndex];
        if (prev.Implicit)
            return;
        int head = ElapsedTicks(prev), tail = ElapsedTicks(first);
        // The bar before is short under ITS meter (a 2/4 bar before a play in 4/4 is full,
        // whatever the halves add up to), and the halves make one bar of THIS play's.
        if (head <= 0 || tail <= 0 || head >= prevBarTicks || head >= barTicks || head + tail != barTicks)
            return;
        first.Implicit = true;
        for (int i = firstIndex; i < measures.Count; i++)
            measures[i].Number -= 1;
        _measureNumber -= 1;
    }

    /// <summary>
    /// The bar a SIGN written in the music cuts (<see cref="SignCutBars"/>: <c>g a b :| g4 |</c>,
    /// the repeat that takes its pickup with it) is one bar for the numbering too: its second
    /// half takes the first half's number and is implicit, and the bars after it follow from
    /// there — <see cref="ContinueSplitBar"/>'s spelling, for the same fact found on the
    /// score's sign column. Only the half printed right after its first half: a later ending
    /// that continues the body's bar is numbered on, as the page numbers it. A part whose
    /// measures are not the column's bars one for one is left as it was.
    /// MEASURED before (2026-11-15, Lab sessions/p1247/probe/m-a-pickup): 0, 1, 2, 3, 4 where
    /// the form's spelling of the same music (m-c-formtwin) wrote 0, 1, 2, 2 (implicit), 3.
    /// </summary>
    private void NumberTheBarsASignCuts()
    {
        if (_root == null || _document == null || SignCutBars.For(_root, _xmlForm) is not { IsEmpty: false } cuts)
            return;
        foreach (var part in _document.Parts)
        {
            var measures = part.Measures;
            if (measures.Count != cuts.Stream.Bars)
                continue;
            for (int bar = 1; bar < measures.Count; bar++)
            {
                if (cuts.ContinuedFrom(bar) != bar - 1 || measures[bar].Implicit || measures[bar - 1].Implicit)
                    continue;
                measures[bar].Implicit = true;
                for (int i = bar; i < measures.Count; i++)
                    measures[i].Number -= 1;
            }
        }
    }

    private static int ElapsedTicks(MusicXmlMeasure measure)
    {
        int at = 0, furthest = 0;
        foreach (var n in measure.Notes)
        {
            if (n.RawElement != null || n.IsChord || n.IsGrace)
                continue;
            at += n.IsBackup ? -n.Duration : n.Duration;
            furthest = Math.Max(furthest, at);
        }
        return furthest;
    }

    /// <summary>What the score's own <c>transpose</c> moves a chord's name by, or null.</summary>
    private (int Step, int Alter)? ScoreChordMove => PitchTransposer.ChordMoveOf(_playedSpec?.ScoreTranspose);

    /// <summary>The key signature as the DOCUMENT must spell it: the written fifths plus
    /// whatever the part's instrument transpose adds. One house, so the opening attributes
    /// and a later change cannot disagree about it.</summary>
    private int EffectiveKeyFifths()
        => _currentTranspose is { } trk
            ? _keyFifths + PitchTransposer.KeySignatureFifthsShift(trk.step, trk.alt) + KeyRespell()
            : _keyFifths;

    /// <summary>
    /// True while the part is on a percussion clef, which carries no key signature: the page
    /// draws none on a drum staff (MEASURED 2026-09-30: `key d major` and `key c major` over
    /// the same drum part render the same SVG), and a reader given one drew it — MuseScore put
    /// ♯s on the drum staff and a ♮ on the bass drum (LilySharp-Omr
    /// docs/repro/musicxml-exporter-bugs.md #9).
    /// </summary>
    private bool OnPercussionStaff => _clefSign == "percussion";

    private void StartNewMeasure(bool addAttributes = false)
    {
        // The score's meter (SectionMeterPlan, HANDOFF §2 F-partmeter ⒜): a `time` another part
        // writes at the start of this bar of the play's section is this part's meter from here.
        // Asked as each bar opens — not by rewriting the written items — so the bars a repeat,
        // a phrase reference or a voice span writes take it too (Lab sessions/p849/pm: those
        // three wrote the other part's 3/4 bars as 4/4 until 2026-10-06).
        if (_planSection != null && ReferenceEquals(_currentPart, _planPart)
            && _meterPlan.ForeignChangeAt(_planSection, _planPart!.Measures.Count - _planFirstMeasure, _planContainer) is { } foreign)
        {
            _bars.SetTime(foreign);
            _attributesDirty = true;
        }
        NoteTheTiesOpenAtTheBarsEnd();
        CarryTheKeyWrittenAtTheBarsEnd();
        _currentMeasure = new MusicXmlMeasure { Number = _measureNumber++ };

        if (addAttributes)
        {
            _currentMeasure.Attributes = new MusicXmlAttributes
            {
                Divisions = _divisions,
                TimeBeats = _bars.Meter.Beats,
                TimeBeatsText = _bars.Meter.BeatsText,
                TimeSenzaMisura = _bars.SenzaMisura,
                TimeBeatType = _bars.Meter.BeatType,
                KeyFifths = OnPercussionStaff ? null : EffectiveKeyFifths(),
                KeyCustom = OnPercussionStaff ? null : _keyCustomXml,
                KeyMode = OnPercussionStaff ? null : _keyMode,
                ClefSign = _clefSign,
                ClefLine = _clefLine > 0 ? _clefLine : null,
                ClefOctaveChange = _clefOctaveChange,
                TransposeSemitones = _partTransposeWritten != 0
                    ? _partTransposeWritten
                    : null
            };

            SetOpeningTempo(_currentMeasure);
            RecordWrittenAttributes();
            _attributesDirty = false;
        }
        else if (_attributesDirty)
        {
            SyncAttributes();
        }

        if (_currentPartName != null && _pendingRepeatStop.Remove(_currentPartName, out int stopBars))
            MarkMeasureRepeat(_currentMeasure, "stop", stopBars);
    }

    /// <summary>A percent run's STOP whose bar was never written, waiting for the part's next
    /// bar (<see cref="FlushCurrentMeasure"/>).</summary>
    private readonly Dictionary<string, int> _pendingRepeatStop = new();

    /// <summary>Remember what the measure just written says, so the next change is a change.</summary>
    private void RecordWrittenAttributes()
    {
        _writtenKey = (EffectiveKeyFifths(), _keyMode, _keyCustomXml);
        _writtenTime = RunningTime;
        _writtenClef = (_clefSign, _clefLine, _clefOctaveChange);
    }

    /// <summary>`key!` / `time!` / `clef!` seen since the last attributes were written: the
    /// page draws them though they change nothing (owner's decision 2026-10-02), so the
    /// document states them again. Held with <see cref="_attributesDirty"/> when they arrive
    /// after notes.</summary>
    private bool _forcedKey, _forcedTime, _forcedClef;

    /// <summary>Write an <c>&lt;attributes&gt;</c> for whatever the walk has changed since
    /// the document last said it — a key change, a meter change, a clef change — or forced
    /// with a `!` (<see cref="_forcedKey"/>). A restatement that changes nothing writes
    /// nothing, as the page draws nothing.</summary>
    /// <remarks>
    /// ⚠️ A measure carries ONE attributes slot and renders it at the bar's head, so a change
    /// seen after notes have been written would sound a bar early. Such a change is held
    /// (<see cref="_attributesDirty"/>) and written by the next <see cref="StartNewMeasure"/>
    /// instead — which is where a <c>time</c> or <c>key</c> at a bar line belongs anyway.
    /// ⚠️ Divisions are NOT repeated: the change block says only what changed, and a reader
    /// that saw <c>&lt;divisions&gt;</c> once keeps it.
    /// </remarks>
    private void SyncAttributes()
    {
        if (_currentMeasure == null || _currentPart == null) return;
        // (After a NOTE: what stands in the stream before the bar's first one — an instrument
        // change's <sound> and transpose — leaves the walk at the bar's head. Until 2026-11-28
        // any entry held the change, and `| instrument piccolo key d major d'1 |` in a piece's
        // last bar wrote no key at all: Lab sessions/p1404/key i1.)
        if (StandsInsideTheBar(_currentMeasure)) { _attributesDirty = true; return; }

        var key = (EffectiveKeyFifths(), _keyMode, _keyCustomXml);
        var time = RunningTime;
        var clef = (_clefSign, _clefLine, _clefOctaveChange);
        bool keyChanged = _forcedKey || _writtenKey is null || !_writtenKey.Value.Equals(key);
        bool timeChanged = _forcedTime || _writtenTime is null || !_writtenTime.Value.Equals(time);
        bool clefChanged = _forcedClef || _writtenClef is null || !_writtenClef.Value.Equals(clef);
        _attributesDirty = false;
        _forcedKey = _forcedTime = _forcedClef = false;
        if (!keyChanged && !timeChanged && !clefChanged) return;

        // Merge into this measure's own attributes when it already has one (the part's
        // opening bar, whose section states a key of its own): two <attributes> in one
        // measure would be a reader's coin toss.
        var attrs = _currentMeasure.Attributes;
        if (attrs == null)
            _currentMeasure.Attributes = attrs = new MusicXmlAttributes { Divisions = null };

        if (keyChanged && !OnPercussionStaff)
        {
            attrs.KeyFifths = key.Item1;
            attrs.KeyMode = _keyMode;
            attrs.KeyCustom = _keyCustomXml;
        }
        if (timeChanged)
        {
            attrs.TimeBeats = time.Beats;
            attrs.TimeBeatsText = time.BeatsText;
            attrs.TimeBeatType = time.BeatType;
            attrs.TimeSenzaMisura = time.Senza;
        }
        if (clefChanged)
        {
            attrs.ClefSign = _clefSign;
            attrs.ClefLine = _clefLine > 0 ? _clefLine : null;
            attrs.ClefOctaveChange = _clefOctaveChange;
        }
        RecordWrittenAttributes();
    }

    /// <summary>
    /// Runs the handler of one written note-like item and stamps the notes it added with the
    /// item's <c>SourceStart</c> (<see cref="MusicXmlNote.SourcePosition"/>) — the offset the
    /// page's items carry, so <see cref="WriteBeams"/> can find each exported note's place in
    /// the page's beam groups. Grace notes, backups and raw pseudo-entries are not the item's.
    /// A handler that starts a new measure leaves its notes in two lists; both are stamped.
    /// </summary>
    private void Stamped(SyntaxNode item, System.Action handle)
    {
        var before = _currentMeasure;
        int count = before?.Notes.Count ?? 0;
        handle();
        int source = item.SourceStart;
        if (before != null)
            StampFrom(before, count);
        if (_currentMeasure != null && !ReferenceEquals(_currentMeasure, before))
            StampFrom(_currentMeasure, 0);

        void StampFrom(MusicXmlMeasure measure, int from)
        {
            for (int i = from; i < measure.Notes.Count; i++)
            {
                var n = measure.Notes[i];
                if (n.SourcePosition < 0 && !n.IsGrace && !n.IsBackup && n.RawElement == null)
                    n.SourcePosition = source;
                // Inside `pass 2 { … }`: the passes the note sounds on.
                if (_xmlPassRegions.Count > 0 && n.TimeOnly == null && !n.IsBackup && n.RawElement == null)
                    n.TimeOnly = _xmlPassRegions.Peek().ToString();
                // After an instrument change: the instrument it sounds with.
                if (_xmlInstrumentId != null && n.InstrumentId == null && !n.IsBackup && n.RawElement == null)
                    n.InstrumentId = _xmlInstrumentId;
            }
        }
    }

    // The `pass N {` regions open in the walk, innermost on top (docs/eval4-features-design.md §3).
    private readonly Stack<PassSet> _xmlPassRegions = new();

    // The instrument each part has changed to in its music (`instrument piccolo`), by part. A
    // change holds to the end of its section, as a `key` or a `clef` in the music does: the
    // next span of the part goes back to its own (_xmlRestore).
    private readonly Dictionary<string, string> _xmlSwitched = new(StringComparer.Ordinal);
    // The <score-instrument> the current part's notes sound with (InstrumentPlaceholder-based),
    // null for its own.
    private string? _xmlInstrumentId;

    /// <summary>
    /// <c>instrument piccolo</c> (docs/eval4-features-design.md §1): the page's name as words
    /// over the change, the part's <c>&lt;score-instrument&gt;</c> for the preset (one each, made
    /// the first time) as <c>&lt;sound&gt;&lt;instrument-change&gt;</c> with its program, an
    /// <c>&lt;instrument&gt;</c> on the notes after, and — where the part is typed as written
    /// and the preset transposes otherwise — a <c>&lt;transpose&gt;</c> in the note stream.
    /// </summary>
    private void ProcessInstrumentSwitch(InstrumentSwitchSyntax change)
    {
        string preset = change.Preset;
        if (_currentMeasure == null || _currentPart == null || _currentPartName == null || preset.Length == 0)
            return;
        var direction = new MusicXmlDirection { Words = change.PrintedName, Placement = "above" };
        if (!Svg.Model.InstrumentDefaults.IsKnownInstrument(preset))
        {
            AddDirection(direction);
            return;
        }
        var part = _root != null ? ConcertPitch.FindPart(_root, _currentPartName) : null;
        var header = PartHeaderDefaults.Read(part);
        bool home = preset == header.Preset;
        if (home)
            _xmlSwitched.Remove(_currentPartName);
        else
            _xmlSwitched[_currentPartName] = preset;
        string? id = InstrumentIdOf(preset, home, out int? program);
        _xmlInstrumentId = home ? null : id;
        direction.InstrumentChangeId = id;
        direction.InstrumentChangeProgram = program;
        AddDirection(direction);

        // The transposition the document states. The document writes a part for its player
        // with a <transpose> to what sounds; a part typed at concert pitch is moved to the new
        // instrument's notation too (its letters sound whatever plays them), and its key with it.
        bool lettersConcert = ConcertPitch.PartMode(part) ?? (_root != null && ConcertPitch.FileIsConcert(_root));
        int written = home ? header.TranspositionSemitones : Svg.Model.InstrumentDefaults.GetTransposition(preset);
        if (written != _partTransposeWritten)
        {
            if (lettersConcert)
            {
                var spanTranspose = PitchTransposer.NullIfIdentity(PitchTransposer.Compose(
                    _root != null ? PartTranspose.Read(_root, _currentPartName) : null, _playedSpec?.ScoreTranspose));
                int delta = header.TranspositionSemitones - written;
                _currentTranspose = PitchTransposer.NullIfIdentity(PitchTransposer.Compose(spanTranspose,
                    delta == 0 ? null : PitchTransposer.IntervalFromSemitones(delta)));
                _attributesDirty = true;
                SyncAttributes();
            }
            else
                _partTransposeSemitones += written - _partTransposeWritten;
            _partTransposeWritten = written;
            _currentMeasure.Notes.Add(new MusicXmlNote
            {
                RawElement = new XElement("attributes", MusicXmlAttributes.TransposeElement(written)),
            });
        }
    }

    // The instrument the part's previous span ended on, when it was not its own: the document
    // goes back to the part's own sound (and transposition) before this span's first note.
    private string? _xmlRestore;

    /// <summary>A span after one that ended on another instrument: the part's own sound again,
    /// as a bare <c>&lt;sound&gt;&lt;instrument-change&gt;</c> (the page prints nothing there), and its
    /// own <c>&lt;transpose&gt;</c> (the span's pitches and key are its own already: EmitPartMusic).</summary>
    private void RestoreOwnInstrument()
    {
        string? was = _xmlRestore;
        _xmlRestore = null;
        if (was == null || _currentMeasure == null || _currentPart == null || _currentPartName == null)
            return;
        // A bare <sound> (a direction needs a direction-type, and the page prints none here).
        if (InstrumentIdOf("", home: true, out int? program) is { } id)
            _currentMeasure.Notes.Add(new MusicXmlNote
            {
                RawElement = new XElement("sound", new XElement("instrument-change", new XAttribute("id", id)),
                    program is int p ? new XElement("midi-instrument", new XAttribute("id", id), new XElement("midi-program", p + 1)) : null),
            });
        if (Svg.Model.InstrumentDefaults.GetTransposition(was) != _partTransposeWritten)
            _currentMeasure.Notes.Add(new MusicXmlNote
            {
                RawElement = new XElement("attributes", MusicXmlAttributes.TransposeElement(_partTransposeWritten)),
            });
    }

    /// <summary>The <c>&lt;score-instrument&gt;</c> id the current part sounds <paramref name="preset"/>
    /// with — its own (<c>-I1</c>) at home, else one made for the preset the first time — and that
    /// sound's program; null where the part names no sound.</summary>
    private string? InstrumentIdOf(string preset, bool home, out int? program)
    {
        var part = _currentPart!;
        if (home)
        {
            program = part.MidiProgram;
            return part.MidiProgram != null ? MusicXmlPart.InstrumentPlaceholder + "-I1" : null;
        }
        program = Svg.Model.InstrumentDefaults.GetMidiProgram(preset);
        string name = Svg.Model.InstrumentDefaults.PrintedName(preset) ?? preset;
        foreach (var made in part.ChangedInstruments)
            if (made.Name == name)
                return made.Id;
        string id = MusicXmlPart.InstrumentPlaceholder + "-I" + (part.ChangedInstruments.Count + 2);
        part.ChangedInstruments.Add((id, name, program));
        return id;
    }

    /// <summary>
    /// Puts a <c>&lt;measure-repeat&gt;</c> on a measure, INTO the attributes it already has.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 both ends were set with <c>Attributes ??= new …</c>, so a measure that
    /// already stated a clef, key or time — the measure after a section's percent run, which a
    /// section opening restates — kept its attributes and lost the mark: the file had
    /// <c>start</c>s and no <c>stop</c> (LilySharp-Omr docs/repro/musicxml-exporter-bugs.md #3).
    /// </remarks>
    private void MarkMeasureRepeat(MusicXmlMeasure measure, string type, int bars)
    {
        measure.Attributes ??= new MusicXmlAttributes { Divisions = _divisions };
        measure.Attributes.MeasureRepeat = type;
        measure.Attributes.MeasureRepeatBars = bars;
    }

    /// <summary>
    /// A percent repeat: the bars, then each mark as the bars again. Repeated measures carry
    /// their REAL notes (importers hide them behind the sign and strict ones see full bars, as
    /// MuseScore exports them); a one- or two-bar body runs under a
    /// <c>&lt;measure-style&gt;&lt;measure-repeat&gt;</c> — START on the first repeated measure,
    /// STOP on the measure the bar line after the run opens. A longer body is written out: the
    /// page draws LilyPond's slash there, which MusicXML has no element for.
    /// </summary>
    private void ProcessPercentRepeat(PercentRepeatSyntax percent)
    {
        int bars = percent.Bars;
        bool sign = bars is 1 or 2 && _currentPart != null;
        // Every repetition is the one copy the page draws, so each re-enters the frame the bars
        // opened in (the tremolo's rule above).
        var frame = (_currentOctave, _currentStep, _defaultDuration);
        var body = percent.BodyItems.ToList();
        int bodyEnd = percent.BodyEndBar.Position;
        bool afterBody = false, first = true;
        foreach (var child in percent.ChildNodes())
        {
            if (!afterBody)
            {
                ProcessNode(child);
                afterBody = child.Position == bodyEnd;
                continue;
            }
            if (child is not PercentMarkSyntax)
            {
                ProcessNode(child);
                continue;
            }
            (_currentOctave, _currentStep, _defaultDuration) = frame;
            int passStart = _currentPart?.Measures.Count ?? 0;
            var opened = _currentMeasure;
            // The repetition is the sign on the page, which prints none of the bars' dynamics
            // again (owner's decision 2026-11-15): neither does the file (HandleDynamicText).
            bool outerRepetition = _inPercentRepetition;
            _inPercentRepetition = true;
            foreach (var item in body)
                ProcessNode(item);
            _inPercentRepetition = outerRepetition;
            if (sign && first)
            {
                var start = _currentPart!.Measures.Count > passStart ? _currentPart.Measures[passStart] : opened;
                if (start != null)
                    MarkMeasureRepeat(start, "start", bars);
            }
            first = false;
        }
        // The STOP rides the part's next measure — "the first measure where the repeats are no
        // longer displayed" (MusicXML 4.0): the one the bar line after the run opens, or the next
        // section's first when the run ends its section (StartNewMeasure).
        if (sign && !first && _currentPartName != null)
            _pendingRepeatStop[_currentPartName] = bars;
    }

    private void ProcessNode(SyntaxNode node)
    {
        switch (node)
        {
            case CompilationUnitSyntax unit:
                foreach (var member in unit.Members)
                    ProcessNode(member);
                break;

            case LyricsBlockSyntax:
                // Written once every part is (WriteLyrics reads them off the page);
                // the default recursion here could misfire.
                break;

            case TimeSignatureSyntax timeSig:
                ProcessTimeSignature(timeSig);
                break;

            case TempoDeclarationSyntax tempo:
                ProcessTempo(tempo);
                break;

            case MetadataDeclarationSyntax metadata:
                ProcessMetadata(metadata);
                break;

            case KeySignatureSyntax key:
                ProcessKeySignature(key, inTheMusic: true);
                break;

            case ClefDeclarationSyntax clef:
                ProcessClef(clef);
                break;

            case OctaveDirectiveSyntax octaveDir:
                // Mid-stream octave-mode switch (affects subsequent pitches only).
                _octaveAbsolute = octaveDir.IsAbsolute;
                break;

            case MusicBlockSyntax block:
                foreach (var item in block.Items)
                    ProcessNode(item);
                break;

            // `pass 2 { … }`: the page's "2nd time only" as words over the first note, and the
            // passes on each note of the region (MusicXML's time-only, Stamped).
            case PassStartSyntax passStart:
                if (_currentMeasure != null && passStart.PrintedText is { } passText)
                    AddDirection(new MusicXmlDirection { Words = passText, Placement = "above" });
                _xmlPassRegions.Push(passStart.Passes);
                break;
            case PassEndSyntax:
                _xmlPassRegions.TryPop(out _);
                break;

            case InstrumentSwitchSyntax change:
                ProcessInstrumentSwitch(change);
                break;

            case NoteSyntax or ChordSyntax or RestSyntax or BareDurationSyntax or ChordRepetitionSyntax or DrumNoteSyntax or SlashNoteSyntax
                when _xmlRestore != null:
                RestoreOwnInstrument();
                ProcessNode(node);
                break;

            case NoteSyntax note:
                Stamped(note, () => ProcessNote(note));
                break;
            case DrumNoteSyntax drumNote:
                Stamped(drumNote, () => ProcessDrumNote(drumNote));
                break;

            case ChordSyntax chord:
                Stamped(chord, () => ProcessChord(chord));
                break;

            case ChordRepetitionSyntax rep:
                Stamped(rep, () => ProcessChordRepetition(rep));
                break;

            case SlashNoteSyntax slash:
                Stamped(slash, () => ProcessSlashNote(slash));
                break;

            case BareDurationSyntax bare:
                Stamped(bare, () => ProcessBareDuration(bare));
                break;

            case ArpeggioSyntax arpeggio:
                ProcessArpeggio(arpeggio);
                break;

            case RestSyntax rest:
                ProcessRest(rest);
                break;

            case PartialDeclarationSyntax partial:
                ArmPickup(partial);
                break;

            case BarlineSyntax barline:
                {
                    // A barline immediately after a pickup auto-close is redundant —
                    // the pickup measure already closed, so swallow it (no empty bar).
                    if (_justAutoClosedPickup)
                    {
                        _justAutoClosedPickup = false;
                        break;
                    }
                    string barText = (barline.GetChild(0) as SyntaxTokenNode)?.Text ?? "|";
                    // A bare `|` — or a `|:` that does not open the scope — with no time
                    // since the last boundary is an EMPTY BAR, not a redundant bar line:
                    // write the bar of silence it stands for before closing it (the rule
                    // MidiExporter.ProcessSequence and MeasureBuilder.HandleBarline share).
                    // ⚠️ A chord ROW's bar lines reach here too — the walk has no arm for
                    // ChordPartBlockSyntax, so the default arm visits its children — and
                    // they are the ROW's grid, not this part's bars: `Am | |` over a two-bar
                    // melody would have written two silent bars INTO the melody (measured on
                    // test/volta-chord-row the day this landed). The row's bars are read by
                    // nobody here; only its `|:` / `:|` flags below were ever reached.
                    bool inChordRow = false;
                    for (var anc = barline.Parent; anc != null; anc = anc.Parent)
                        if (anc is ChordPartBlockSyntax) { inChordRow = true; break; }
                    bool pairsHere = !inChordRow
                        && (barText == "|" || (barText == "|:" && _barSeenInScope));
                    if (!inChordRow)
                        _barSeenInScope = true;
                    // Right after a voice span the bar behind this line is the span's last,
                    // already written: this line closes IT (see _barClosedByBlock).
                    // …unless the span's own bar line closed it and this one pairs with that:
                    // then it is the empty bar below (see _spanEndedOnBarLine).
                    bool closesSpan = _barClosedByBlock && !inChordRow && !(pairsHere && _spanEndedOnBarLine)
                        && _currentMeasure is { Notes.Count: 0 } && _currentPart is { Measures.Count: > 0 };
                    if (!inChordRow)
                        _barClosedByBlock = _spanEndedOnBarLine = false;
                    bool timePassed = closesSpan || _currentMeasure is { Notes.Count: > 0 };
                    if (pairsHere && !closesSpan && _currentMeasure != null && _currentPart != null
                        && _currentMeasure.Notes.Count == 0)
                        AddSilentBar();   // worth the pickup while one is pending — read before it is spent
                    // The line closes a bar — one with time in it, the span's last, or the
                    // empty bar a bare `|` stands for — so a pending pickup is SPENT, short or
                    // not (the page's MeasureBuilder.ResetPerMeasureState at every measure close;
                    // MidiExporter.ProcessSequence's `pairsHere || timePassed`). A typed bar line
                    // on an empty span decorates and closes nothing, and leaves it pending.
                    if (!inChordRow && (pairsHere || timePassed))
                        _bars.SpendPartial();
                    var closing = closesSpan ? _currentPart!.Measures[^1] : _currentMeasure;
                    if (closing != null)
                    {
                        // Closing side: repeat sign / double / final / dashed.
                        if (barText is ":|" or ":|:")
                        {
                            closing.RepeatBackward = true;
                            // …with its written `*N` (the form's count is written the same way).
                            if (barline.HasExplicitRepeatCount)
                                closing.RepeatTimes = barline.RepeatCount;
                        }
                        else if (barText == "||")
                            closing.BarStyle = "light-light";
                        else if (barText == "|.")
                            closing.BarStyle = "light-heavy";
                        else if (barText == "!")
                            closing.BarStyle = "dashed";
                    }
                    if (_currentMeasure != null && _currentPart != null)
                    {
                        if (_currentMeasure.Notes.Count > 0)
                        {
                            // Close the current measure and open the next one.
                            _currentPart.Measures.Add(_currentMeasure);
                            StartNewMeasure();
                        }
                        // else: an empty current measure (e.g. a leading '|:' before
                        // any notes) — reuse it instead of emitting a blank bar.
                        if (barText is "|:" or ":|:")
                            _currentMeasure!.RepeatForward = true;
                    }
                }
                break;

            // A volta ending written in the music: its bracket over the bars it holds, as a
            // form's ending writes it (EmitRepeatBlock) — it starts on the bar it opens and stops
            // on the last bar it holds, closed where a `]` or its `:|` closes it.
            case InlineVoltaSyntax inlineEnding:
                {
                    string passes = string.Join(",", inlineEnding.Numbers);
                    if (_currentMeasure != null && passes.Length > 0)
                        _currentMeasure.EndingStartNumbers = passes;
                    foreach (var item in inlineEnding.Items)
                        ProcessNode(item);
                    var last = _currentMeasure is { Notes.Count: > 0 } ? _currentMeasure
                        : _currentPart is { Measures.Count: > 0 } ? _currentPart.Measures[^1] : _currentMeasure;
                    if (last != null && passes.Length > 0)
                    {
                        last.EndingStopNumbers = passes;
                        last.EndingStopType = inlineEnding.IsClosed || NextIsRepeatEnd(inlineEnding) ? "stop" : "discontinue";
                        // …and it goes back although no ':|' says so, when the next ending follows it.
                        if (SyntaxFacts.EndingGoesBackUnsaid(inlineEnding))
                            last.RepeatBackward = true;
                    }
                }
                break;

            // A navigation mark written in the music (docs/inline-repeat-design.md §3.6): a
            // target (segno, coda) heads the bar that follows it, a jump or a fine ends the bar
            // before it. Held by bar and written into every part once all have their bars
            // (WriteTheMusicsNavigationMarks) — the form's marks are every part's too (ApplyNavMark).
            case NavigationMarkSyntax nav when _currentPart != null:
                {
                    bool target = nav.MarkType is NavigationMarkType.Segno or NavigationMarkType.Coda;
                    bool inBar = _currentMeasure is { Notes.Count: > 0 };
                    int closed = _currentPart.Measures.Count;
                    int bar = target ? (inBar ? closed + 1 : closed) : (inBar ? closed : closed - 1);
                    if (bar >= 0 && !_musicNavMarks.Contains((bar, nav.MarkType)))
                        _musicNavMarks.Add((bar, nav.MarkType));
                }
                break;

            case DynamicSyntax dynamic:
                HandleDynamicText(dynamic.DynamicToken.Text, dynamic.SourceStart, dynamic.IsSubito, dynamic.ForcedAbove, dynamic.IsEditorial);
                break;

            case TieSyntax:
            case SlurSyntax:
                ApplyMarkerToLastEmitted(node);
                break;

            case GraceExpressionSyntax grace:
                ProcessGraceNotes(grace);
                break;

            case ParallelExpressionSyntax parallel:
                ProcessParallelVoices(parallel);
                break;

            case PercentRepeatSyntax percent:
                ProcessPercentRepeat(percent);
                break;

            case BeatRepeatSyntax beat:
                {
                    // A beat repeat, `{ … } % % %`: the figure's notes written for each mark — what
                    // sounds. (MusicXML's <beat-repeat> hides them behind a slash; the file states
                    // the notes, as it does for a body longer than two bars.) Every repetition is
                    // the one copy the page draws: it re-enters the frame the figure opened in, and
                    // prints none of its dynamics again (ProcessPercentRepeat).
                    var frame = (_currentOctave, _currentStep, _defaultDuration);
                    ProcessNode(beat.Figure);
                    bool outerRepetition = _inPercentRepetition;
                    _inPercentRepetition = true;
                    foreach (var _ in beat.Marks)
                    {
                        (_currentOctave, _currentStep, _defaultDuration) = frame;
                        ProcessNode(beat.Figure);
                    }
                    _inPercentRepetition = outerRepetition;
                }
                break;

            case PercentMarkSyntax stray:
                // A mark that repeats nothing (LYS1048): the bars it stands for, empty — an
                // unprinted whole-bar rest each, as the page draws them.
                for (int bar = 0; bar < Math.Max(1, stray.Bars) && _currentMeasure != null && _currentPart != null; bar++)
                {
                    if (bar > 0 && _currentMeasure.Notes.Count > 0)
                    {
                        _currentPart.Measures.Add(_currentMeasure);
                        StartNewMeasure();
                    }
                    var (type, dots) = GetNoteType(_bars.MeterLength);
                    _currentMeasure!.Notes.Add(new MusicXmlNote
                    {
                        IsRest = true,
                        IsMeasureRest = true,
                        PrintObject = false,
                        Duration = FractionToTicks(_bars.MeterLength),
                        Type = type,
                        Dots = dots,
                    });
                }
                break;

            case RepeatExpressionSyntax repeat:
                {
                    int repCount = int.TryParse(repeat.Count.Text, out int rc) ? Math.Max(1, rc) : 2;
                    // A repeat of an unknown word (refused by the parser) is its body once.
                    if (repeat.RepeatType.Text != "tremolo")
                        repCount = 1;
                    // A tremolo is ENGRAVED ONCE, so every pass has to be that one copy — which
                    // means re-entering the body in the frame it opened in, not the one the
                    // previous pass left. Without it a body that moves the frame climbs, and unlike
                    // the MIDI (which clamps at key 127) this file has no ceiling to hide it:
                    // MEASURED 2026-08-17 on `repeat tremolo 32 { g''64 a }`, whose page is one
                    // G5-A5 pair, the export ran G5 A5 G7 A7 G9 ... up to OCTAVE 67.
                    var frame = (_currentOctave, _currentStep, _defaultDuration);
                    var tremoloMeasure = _currentMeasure;
                    int tremoloFrom = _currentMeasure?.Notes.Count ?? 0;
                    int tremoloAt = _currentMeasure != null ? CurrentMeasurePosition(_currentMeasure) : 0;
                    for (int rep = 0; rep < repCount; rep++)
                    {
                        if (rep > 0)
                            (_currentOctave, _currentStep, _defaultDuration) = frame;
                        // The marks too are written once: a body's `@sustain` used to open a pedal
                        // on every pass.
                        _inLaterTremoloPass = rep > 0;
                        ProcessNode(repeat.Body);
                        CloseFullBarAtPassEnd();
                    }
                    _inLaterTremoloPass = false;
                    if (repeat.RepeatType.Text == "tremolo")
                        WriteTremoloOnce(tremoloMeasure, tremoloFrom, repCount, tremoloAt);
                }
                break;

            case TupletExpressionSyntax tuplet:
                // A tuplet plays TupletRatio notes in the time of BaseDivision
                // (triplet = 3 in 2). Scale durations and tag time-modification for
                // the body's notes; nested tuplets multiply.
                _tupletStack.Push((tuplet.TupletRatio, tuplet.BaseDivision));
                int tupletNumber = _tupletStack.Count;
                var tupletMeasure = _currentMeasure;
                int tupletFrom = _currentMeasure?.Notes.Count ?? 0;
                ProcessNode(tuplet.Body);
                _tupletStack.Pop();
                // Add the <tuplet> notation bracket (start on the body's first note,
                // stop on its last) alongside the <time-modification> already stamped.
                // Skipped when the body crossed a barline (rare) — no bracket beats a
                // wrong one.
                if (_currentMeasure != null && ReferenceEquals(_currentMeasure, tupletMeasure))
                {
                    var body = _currentMeasure.Notes;
                    int firstIdx = -1, lastIdx = -1;
                    for (int k = tupletFrom; k < body.Count; k++)
                    {
                        if (body[k].IsChord || body[k].RawElement != null)
                            continue; // chord members / <harmony> / <figured-bass> are not the tuplet's notes
                        if (firstIdx < 0) firstIdx = k;
                        lastIdx = k;
                    }
                    if (firstIdx >= 0)
                    {
                        body[firstIdx].ExtraNotations.Add(TupletNotation("start", tupletNumber, tuplet.IsBare));
                        body[lastIdx].ExtraNotations.Add(TupletNotation("stop", tupletNumber));
                    }
                }
                break;

            case VariableReferenceSyntax varRef:
                if (_variables.TryGetValue(varRef.Name.Text, out var varBody)
                    && _activePhrases.Add(varRef.Name.Text))
                {
                    // Phrase bodies evaluate in a fresh relative frame so a
                    // phrase reference means the same pitches at every call site
                    // (matches MeasureCollector's RelativeResetMarker). Trailing
                    // marks (Chorus' / Chorus,) shift that frame up or down.
                    // ⚠️ FRESH IS THE PART'S ANCHOR, NOT MIDDLE C — the same octave
                    // EmitPartMusic arms above, and what the collector's ResetToInitial
                    // means by "initial" (OctaveContext.InitialOctave is the voice's armed
                    // octave, which the clef sets). A literal 4 here put every phrase in a
                    // bass part an octave above its own page: MEASURED 2026-08-17 on a
                    // `part lh { clef bass }` whose music is one phrase — page and MIDI read
                    // C3 E3 C3 G3, this wrote C4 E4 C4 G4. The MIDI walk had it right all
                    // along (_partOctaveAnchor + varRef.OctaveOffset), which is why the
                    // disagreement needed two outputs side by side to see.
                    // ⚠️ …and the anchor is the SECTION's, not the part's (2026-08-31): a
                    // section quoted `~B'` is an octave up, phrase bodies inside it included.
                    // _sectionOctaveOffset is 0 for every play written without marks, and the
                    // collector says the same in one line (OctaveContext.ResetToInitial).
                    _currentOctave = _partAnchorOctave + _sectionOctaveOffset + varRef.OctaveOffset;
                    _currentStep = RelativeOctave.FrameStartStep;
                    _defaultDuration = Fraction.Quarter;
                    // Auto-transpose the movable phrase from the home key to the
                    // ambient key here (respelled), composed under any part
                    // transpose; restored after the body.
                    var savedTranspose = _currentTranspose;
                    _currentTranspose = PitchTransposer.Compose(PhraseTransposeTarget(), savedTranspose);
                    // The same marks in ABSOLUTE mode: there is no running frame to
                    // move, so the shift lands on the absolute anchor instead — the
                    // collector's OctaveBase, this walker's _octaveAnchor.
                    int savedAnchor = _octaveAnchor;
                    _octaveAnchor += varRef.OctaveOffset;
                    // The phrase's outgoing ANCHOR — its first note's bare
                    // letter resolved in the fresh frame above, the ambient
                    // tonic for a degree-opened body — captured before the
                    // body runs (a mid-body key change must not move it).
                    int? anchorStep = LilySharp.Core.Music.PhraseAnchor.Anchor(varBody,
                        n => _variables.TryGetValue(n, out var b) ? b : null, out var anchorShape);
                    if (anchorStep == LilySharp.Core.Music.PhraseAnchor.Tonic)
                        anchorStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                    // A body opening with a diagram(…) item: its lowest note, absolute.
                    var shapeAnchor = anchorStep == LilySharp.Core.Music.PhraseAnchor.Shape
                        ? ShapeAnchorOf(anchorShape) : null;
                    if (anchorStep == LilySharp.Core.Music.PhraseAnchor.Shape)
                        anchorStep = null;
                    int barsBeforePhrase = _currentPart?.Measures.Count ?? 0;
                    ProcessNode(varBody);
                    // A phrase that ends on its own bar line: the `|` written after the
                    // reference CONFIRMS that bar (the page: MeasureBuilder._confirmableBoundary;
                    // the MIDI's sequence around the reference finds time passed) — it is not
                    // the second of a pair. Until 2026-11-12 `p | d'1 | g'1 |` with
                    // `phrase p { c'1 | }` wrote four measures, a bar of rest after the phrase,
                    // where the page draws three (Lab sessions/p1226/md/eval2/left3).
                    if (_currentPart != null && _currentMeasure is { Notes.Count: 0 }
                        && _currentPart.Measures.Count > barsBeforePhrase && !_justAutoClosedPickup)
                    {
                        _barClosedByBlock = true;
                        _spanEndedOnBarLine = false;
                    }
                    _currentTranspose = savedTranspose;
                    _octaveAnchor = savedAnchor;
                    // Frame hand-off at the phrase's ANCHOR (matches the
                    // collector's ExitPhraseTranspose): the reference is ONE
                    // item, the chord rule — its interior never leaks, and its
                    // own marks shift what propagates, so a note after Melody'
                    // is relative to the shifted anchor. A pitchless body hands
                    // nothing off.
                    if (shapeAnchor is { } sa)
                    {
                        _currentStep = sa.Step;
                        _currentOctave = sa.Octave;
                    }
                    else if (anchorStep is { } astep)
                    {
                        int oct = RelativeOctave.Resolve(
                            RelativeOctave.FrameStartStep, _partAnchorOctave + _sectionOctaveOffset + varRef.OctaveOffset,
                            astep, 0);
                        _currentStep = astep;
                        _currentOctave = oct;
                    }
                    _activePhrases.Remove(varRef.Name.Text);
                }
                break;

            case PhraseDeclarationSyntax:
            case VariableDeclarationSyntax:
                // Skip declarations — a phrase is written where it is REFERENCED.
                break;

            case CueExpressionSyntax cue:
                // A cue clef is drawing only: the body is read in the running relative frame
                // (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave).
                // Every note and rest the body writes is MARKED as a cue (<cue/> and the cue
                // size, MusicXmlNote.IsCue; grammar evaluation 4, 2026-11-13): until then they
                // went out as the part's own notes, and another program printed them full size
                // and played them (Lab eval4 chamber, bigband r-14). The body writes into the
                // stream that is open here — the part's, or a later voice's scratch part — so
                // what is new in it afterwards is the cue's.
                {
                    var before = new HashSet<MusicXmlNote>(ReferenceEqualityComparer.Instance);
                    int firstMeasure = Math.Max(0, (_currentPart?.Measures.Count ?? 0) - 1);
                    foreach (var m in OpenMeasures(firstMeasure))
                        before.UnionWith(m.Notes);
                    ProcessNode(cue.Body);
                    foreach (var m in OpenMeasures(firstMeasure))
                        foreach (var n in m.Notes)
                            if (n.RawElement == null && !n.IsBackup && !before.Contains(n))
                                n.IsCue = true;

                    IEnumerable<MusicXmlMeasure> OpenMeasures(int from)
                    {
                        if (_currentPart != null)
                            for (int i = from; i < _currentPart.Measures.Count; i++)
                                yield return _currentPart.Measures[i];
                        if (_currentMeasure != null && _currentPart?.Measures.Contains(_currentMeasure) != true)
                            yield return _currentMeasure;
                    }
                }
                break;

            case PartDeclarationSyntax:
            case SectionDeclarationSyntax:
            case FormDeclarationSyntax:
                // Skip declarations — they're handled elsewhere
                break;

            default:
                for (int i = 0; i < node.SlotCount; i++)
                {
                    var child = node.GetChild(i);
                    if (child != null && child is not SyntaxTokenNode)
                        ProcessNode(child);
                }
                break;
        }
    }

    /// <summary>
    /// Multi-voice: voice 1 leads the measure stream; each further voice
    /// renders into a SCRATCH part and merges into the same measures behind a
    /// &lt;backup&gt; cursor rewind, tagged with its voice number — the
    /// MusicXML shape importers expect (the walk used to serialize voices
    /// SEQUENTIALLY, doubling the measure count).
    /// <para>
    /// ⚠️ IT REOPENS THE STREAM ON THE WAY OUT. Closing a measure here is right — the
    /// block is bar-aligned and every voice must merge into the SAME bars — but
    /// <see cref="FlushCurrentMeasure"/> also nulls the cursor, and every emitter in this
    /// file opens with <c>if (_currentMeasure == null) return;</c>. So until 2026-08-17 the
    /// music written AFTER a <c>voice { } { }</c> block was dropped in silence: measured on
    /// <c>test/multi-voice</c>, the page drew 3 bars and the MIDI sounded 14 notes while the
    /// MusicXML carried 2 bars and 8. The same book was a different piece depending on which
    /// output was asked.
    /// </para>
    /// </summary>
    private void ProcessParallelVoices(ParallelExpressionSyntax parallel)
    {
        var voices = parallel.Voices.ToList();
        if (voices.Count == 0) return;
        if (_currentPart == null)
        {
            foreach (var v in voices) ProcessNode(v);
            return;
        }

        // The frame the span OPENS in. Every voice reads from it, and so does the music
        // after the span: simultaneous music does not move the relative frame. That rule is
        // the collector's, stated where it is enforced (MeasureCollector.MusicWalk, the
        // ParallelExpressionSyntax case: "the frame at the span's OPENING is what every
        // voice reads from, and what the music after the span reads from"), and this walk
        // is a second reader of it — not a second rule.
        int spanOctave = _currentOctave, spanStep = _currentStep;
        // …and the note-value default is part of that frame (session 398, the same rule in
        // MeasureCollector.MusicWalk): every voice opens at it, and so does the music after.
        var spanDefault = _defaultDuration;

        // ...and so is a pending pickup: every voice's first bar is that pickup, or a later voice's
        // empty first bar wrote a whole bar of rest into it (Lab sessions/p1097/part4).
        var spanPartial = _bars.Partial;
        var spanPickupAccumulated = _pickupAccumulated;

        int startMeasure = _currentPart.Measures.Count;
        ProcessNode(voices[0]);
        // Did the first voice end on a bar line of its own (read before the flush clears it)?
        // An empty open bar behind a written one, that no pickup's auto-close and no block
        // but a span that itself ended on its line handed over (_spanEndedOnBarLine).
        bool leadEndedOnBarLine = !parallel.IsDrums
            && _currentMeasure is { Notes.Count: 0 } && _currentPart.Measures.Count > startMeasure
            && !_justAutoClosedPickup && (!_barClosedByBlock || _spanEndedOnBarLine);
        FlushCurrentMeasure(); // voice blocks are bar-aligned; settle voice 1
        int endMeasure = _currentPart.Measures.Count;

        // The first voice's `%` signs, and whether its last waits for its stop: a later voice's
        // scratch stream neither takes that stop nor leaves one of its own behind.
        var leadSigns = RepeatSigns(_currentPart.Measures, startMeasure, endMeasure);
        int? leadStop = _currentPartName != null && _pendingRepeatStop.Remove(_currentPartName, out int waiting) ? waiting : null;
        var laterSigns = new List<(List<(int At, string Type, int Bars)> Signs, bool Waits)>(voices.Count - 1);

        var temps = new List<MusicXmlPart>(voices.Count - 1);
        for (int v = 1; v < voices.Count; v++)
        {
            var savedPart = _currentPart;
            var savedMeasure = _currentMeasure;
            int savedMeasureNumber = _measureNumber;
            var savedOctave = _currentOctave;
            var savedStep = _currentStep;
            var savedDefault = _defaultDuration;
            var savedTie = _tieToNextNote;
            var savedTieOpen = _tieOpen.ToList(); // the open starts belong to the OUTER stream

            // The voice the scratch stream is, and where its first bar stands in the part
            // (what a hairpin's page pair is numbered and placed by).
            int savedVoiceLine = _voiceLine, savedVoiceBarBase = _voiceBarBase;
            _voiceLine = v;
            _voiceBarBase = savedVoiceBarBase + startMeasure;
            // The line its dynamics ride is the voice's own (DynamicLineSides: one line a voice).
            var outerLine = (_line, _lineBeforeLevel, _lineMoment, _momentLevel, _momentLevelWritten, _momentHairpin);
            (_line, _lineBeforeLevel, _lineMoment, _momentLevel, _momentLevelWritten, _momentHairpin)
                = _laterVoiceLines.GetValueOrDefault(v);

            var temp = new MusicXmlPart { Name = "voice-temp" };
            _currentPart = temp;
            _currentMeasure = null;
            StartNewMeasure(); // scratch stream needs an open measure for its notes
            // ⚠️ THE SPAN'S FRAME, not the part's default C4. Resetting here made every
            // sub-voice read its first bare letter from middle C, so `c'2 c' | voice { … }
            // { b, c, }` put the second voice an octave below the page's answer — and the
            // page's answer is the one the twin and the MIDI both give (measured
            // 2026-08-17: page/MIDI/LilyPond all read B3 C3 where this wrote B2 C2).
            _currentOctave = spanOctave;
            _currentStep = spanStep;
            // The DURATION default is the span's too (BuildExtraVoiceTracks reads the
            // recorded span's value; until session 398 both sides reset it to a quarter,
            // which drew `c8 voice { d e } { f g }`'s f g as crotchets).
            _defaultDuration = spanDefault;
            _tieToNextNote = false;
            _tieOpen.Clear();
            RestorePickup(spanPartial, spanPickupAccumulated);
            ProcessNode(voices[v]);
            FlushCurrentMeasure();

            _laterVoiceLines[v] = (_line, _lineBeforeLevel, _lineMoment, _momentLevel, _momentLevelWritten, _momentHairpin);
            (_line, _lineBeforeLevel, _lineMoment, _momentLevel, _momentLevelWritten, _momentHairpin) = outerLine;
            _voiceLine = savedVoiceLine;
            _voiceBarBase = savedVoiceBarBase;
            _currentPart = savedPart;
            _currentMeasure = savedMeasure;
            _measureNumber = savedMeasureNumber;
            _currentOctave = savedOctave;
            _currentStep = savedStep;
            _defaultDuration = savedDefault;
            _tieToNextNote = savedTie;
            _tieOpen.Clear();
            _tieOpen.AddRange(savedTieOpen);
            temps.Add(temp);
            laterSigns.Add((RepeatSigns(temp.Measures, 0, temp.Measures.Count),
                _currentPartName != null && _pendingRepeatStop.Remove(_currentPartName)));
        }
        KeepTheSignsEveryVoiceWrites(startMeasure, leadSigns, leadStop, laterSigns);

        // A later voice that runs past the first: voice 1 rests through its extra bars, as the
        // page pads it with empty ones (ProcessParallelSpan; owner's decision 2026-10-30) — until
        // then those bars were dropped here.
        int longest = temps.Select(t => t.Measures.Count).DefaultIfEmpty(0).Max();
        if (longest > endMeasure - startMeasure)
            leadEndedOnBarLine = false; // the span ends later than the first voice's line
        for (int i = endMeasure - startMeasure; i < longest; i++)
        {
            StartNewMeasure();
            AddSilentBar();
            FlushCurrentMeasure();
        }
        endMeasure = _currentPart.Measures.Count;

        for (int v = 1; v < voices.Count; v++)
        {
            var temp = temps[v - 1];
            for (int i = 0; i < temp.Measures.Count && startMeasure + i < endMeasure; i++)
            {
                var target = _currentPart.Measures[startMeasure + i];
                // Back up by the CURRENT cursor offset from the bar start, i.e. the
                // net forward advance already in this measure (forward notes minus
                // the backups already emitted). Summing every forward note would,
                // from the third voice on, rewind past the bar start because earlier
                // voices' notes are already merged in.
                int written = target.Notes
                        .Where(n => !n.IsChord && !n.IsGrace && !n.IsBackup)
                        .Sum(n => n.Duration)
                    - target.Notes.Where(n => n.IsBackup).Sum(n => n.Duration);
                foreach (var n in target.Notes)
                    if (!n.IsBackup)
                        n.Voice ??= 1;
                target.Notes.Add(new MusicXmlNote { IsBackup = true, Duration = written });
                foreach (var n in temp.Measures[i].Notes)
                {
                    n.Voice = v + 1;
                    target.Notes.Add(n);
                }
                // Until 2026-11-04 only the notes came across: a later voice's dynamics, hairpins,
                // pedals, octave lines and words went with its scratch stream.
                // …and they say whose they are (MusicXmlDirection.Voice).
                foreach (var d in temp.Measures[i].Directions)
                    d.Voice ??= v + 1;
                target.Directions.AddRange(temp.Measures[i].Directions);
            }
        }

        // Hand the stream back OPEN, so whatever is written after the block still has a
        // measure to land in (see the remark above). An empty one costs nothing: a measure
        // with no notes is never added by FlushCurrentMeasure, and a following barline
        // reuses it rather than emitting a blank bar.
        StartNewMeasure();
        _barClosedByBlock = true;
        _spanEndedOnBarLine = leadEndedOnBarLine;
        // ... and in the frame the span opened in, which is where the page reads the next
        // note from. Leaving voice 1's end here read `d` two octaves off in the probe.
        _currentOctave = spanOctave;
        _currentStep = spanStep;
        _defaultDuration = spanDefault;
    }

    /// <summary>The measure-repeat starts and stops on <paramref name="measures"/>
    /// [<paramref name="from"/>, <paramref name="to"/>), each at its bar counted from
    /// <paramref name="from"/>.</summary>
    private static List<(int At, string Type, int Bars)> RepeatSigns(List<MusicXmlMeasure> measures, int from, int to)
    {
        var signs = new List<(int At, string Type, int Bars)>();
        for (int i = from; i < to && i < measures.Count; i++)
            if (measures[i].Attributes is { MeasureRepeat: { } type } attributes)
                signs.Add((i - from, type, type == "start" ? attributes.MeasureRepeatBars : 0));
        return signs;
    }

    /// <summary>
    /// A <c>voice { } { }</c> span's measure-repeat signs: a sign is its STAFF's in MusicXML —
    /// every voice of the measure is the bars before again — so the first voice's sign stays
    /// only where every other voice writes the same one, from the same bar to the same bar.
    /// </summary>
    /// <remarks>
    /// Until session 1407 the first voice's <c>%</c> went out alone, over whatever the other
    /// voices play (<c>voice { c''1 | % | } { c'2 d'2 | e'1 | }</c>: a reader that honours the
    /// sign plays the second voice's first bar twice), its stop was taken by the next voice's
    /// scratch stream, and a later voice's stop was left for the part's next bar. A sign that
    /// goes leaves its notes, which are written behind it either way.
    /// </remarks>
    private void KeepTheSignsEveryVoiceWrites(
        int startMeasure, List<(int At, string Type, int Bars)> lead, int? leadStop,
        List<(List<(int At, string Type, int Bars)> Signs, bool Waits)> later)
    {
        // Each sign as the run it is: from its start to its stop, or open (-1) when the stop
        // waits for the bar after the span.
        static List<(int From, int Bars, int To)> Runs(List<(int At, string Type, int Bars)> signs, bool waits)
        {
            var runs = new List<(int From, int Bars, int To)>();
            (int From, int Bars)? open = null;
            foreach (var (at, type, repeated) in signs)
            {
                if (open is { } running)
                    runs.Add((running.From, running.Bars, at));
                open = type == "start" ? (at, repeated) : null;
            }
            if (open is { } last)
                runs.Add((last.From, last.Bars, waits ? -1 : int.MaxValue));
            return runs;
        }
        var others = later.Select(voice => Runs(voice.Signs, voice.Waits)).ToList();
        foreach (var run in Runs(lead, leadStop != null))
        {
            if (others.All(runs => runs.Contains(run)))
                continue;
            var measures = _currentPart!.Measures;
            measures[startMeasure + run.From].Attributes!.MeasureRepeat = null;
            if (run.To == -1)
                leadStop = null;
            else if (run.To != int.MaxValue && measures[startMeasure + run.To].Attributes is { MeasureRepeat: "stop" } stop)
                stop.MeasureRepeat = null;
        }
        if (leadStop is { } stopBars && _currentPartName != null)
            _pendingRepeatStop[_currentPartName] = stopBars;
    }

    private void ProcessTimeSignature(TimeSignatureSyntax timeSig)
    {
        // A metered `time` is the meter in force; `time none` keeps the last metered pair and
        // says senza misura (Semantics.BarContext.SetTime has the rule).
        _bars.SetTime(timeSig);
        _forcedTime |= timeSig.IsForced;
        _attributesDirty = true;
        SyncAttributes();
    }

    /// <summary>The running tempo as the file's top level leaves it (CollectMetadata), which
    /// every part opens at.</summary>
    private (int Tempo, double? Exact, bool Stated, int BeatUnit, int BeatDots, string? HiddenWords, string? Marking, string? WordsAlone) _openingTempo;

    // The last tempo stated where the walk stands, and the file's own, as written.
    private TempoValue? _tempoStanding, _fileTempo;
    // The play the standing tempo was last settled for, the tempo its head left standing, and
    // the last one its parts' music stated (ProcessPartBlock).
    private int _tempoPlaySerial = -1;
    private TempoValue? _tempoAfterTheHead, _tempoStatedInThePlay;
    private bool _inPartMusic;

    private void ProcessTempo(TempoDeclarationSyntax tempo)
    {
        var value = tempo.Value;
        _tempoStanding = value;
        if (_inPartMusic)
            _tempoStatedInThePlay = value;
        if (value.Bpm is not int bpm)
        {
            // Words and no count — `tempo "Largo"`, `tempo "a tempo"`: the page prints them
            // and the speed stays. Until 2026-11-12 this walk returned here and the document
            // carried nothing (Lab sessions/p1226/md/eval2/left3): they are a direction of
            // their own, at the opening (SetOpeningTempo), a section's head and in the music.
            if (string.IsNullOrEmpty(value.Marking))
                return;
            _tempoWordsAlone = value.Marking;
            if (_currentMeasure != null && (_currentMeasure.Notes.Count > 0 || _currentMeasure.Number > 1))
                AddDirection(new MusicXmlDirection { TempoWordsAlone = value.Marking });
            else
                RestateOpeningTempo();
            return;
        }
        _tempoWordsAlone = null;
        _tempo = bpm;
        _tempoExact = value.BpmExact;
        _tempoStated = true;
        _tempoBeatUnit = value.BeatUnit ?? 4;
        _tempoBeatDots = value.BeatDots;
        _tempoHiddenWords = value.CountHidden ? value.Marking ?? "" : null;
        _tempoMarking = value.CountHidden ? null : value.Marking;
        // A mid-piece tempo change emits a metronome direction at this point; the
        // initial tempo is carried by the first measure's attributes direction.
        if (_currentMeasure != null && (_currentMeasure.Notes.Count > 0 || _currentMeasure.Number > 1))
            AddDirection(TempoDirection());
        else
            RestateOpeningTempo();

        // A tempo written in the music before the part's first note is the opening tempo: the
        // first measure was opened with the file's (SetOpeningTempo) and takes this one in
        // its place. Until then it was dropped — the document opened at the file's `tempo 120`
        // and never said the 80 the MIDI starts at (grammar evaluation 4, 2026-11-13).
        void RestateOpeningTempo()
        {
            if (_currentMeasure is not { Notes.Count: 0, Number: <= 1 } opening
                || (opening.Direction == null && opening.SoundTempo == null))
                return;
            opening.Direction = null;
            opening.SoundTempo = null;
            SetOpeningTempo(opening);
        }
    }

    // The beat unit the running _tempo counts in (session 398): `tempo 2 = 60` is sixty
    // minims a minute, and the document writes that unit in its <metronome> and the
    // crotchet rate in <sound tempo>. Until then every metronome said "quarter".
    private int _tempoBeatUnit = 4;
    private int _tempoBeatDots;

    /// <summary>The running tempo as a direction — the ONE place the three numbers meet.</summary>
    private MusicXmlDirection TempoDirection()
        => new()
        {
            Tempo = _tempo, TempoExact = _tempoExact, TempoBeatUnit = _tempoBeatUnit, TempoBeatDots = _tempoBeatDots,
            TempoHiddenWords = _tempoHiddenWords, TempoMarking = _tempoMarking,
        };

    /// <summary>The words of the running tempo when its count is printed beside them
    /// (<c>tempo "Andante" 4 = 88</c>), or null. Until 2026-11-12 only the metronome was
    /// written — at the opening, at a section's head and in the music — and the words were lost.</summary>
    private string? _tempoMarking;

    /// <summary>The words of the running tempo when its count is played and not printed
    /// (<c>tempo "Tempo I" 4 = 92 bare</c>, 2026-11-12), or null for a printed count.</summary>
    private string? _tempoHiddenWords;

    /// <summary>True once the source has stated a tempo. Until then the running
    /// <see cref="_tempo"/> is only the playback default, which the page does not print.</summary>
    private bool _tempoStated;

    /// <summary>
    /// A part's opening tempo: the stated one as its metronome direction, or — no tempo
    /// stated — the playback default as a bare <c>&lt;sound tempo&gt;</c>, which sets the speed
    /// and prints nothing.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-30 the default was a full direction, so every part of a piece with no
    /// tempo opened with a ♩ = 120 the page never drew (LilySharp-Omr
    /// docs/repro/musicxml-exporter-bugs.md #7).
    /// </remarks>
    private void SetOpeningTempo(MusicXmlMeasure measure)
    {
        if (_tempoWordsAlone != null)
        {
            // Words alone open the part: the words, and the running speed as the bare sound.
            measure.Direction = new MusicXmlDirection { TempoWordsAlone = _tempoWordsAlone };
            measure.SoundTempo = _tempoExact ?? _tempo;
        }
        else if (_tempoStated)
            measure.Direction = TempoDirection();
        else
            measure.SoundTempo = _tempo;
    }

    /// <summary>The words of the running tempo when it is words alone (<c>tempo "Largo"</c>),
    /// or null: a counted tempo after it takes the mark over.</summary>
    private string? _tempoWordsAlone;

    private void ProcessMetadata(MetadataDeclarationSyntax metadata)
    {
        if (_document == null) return;

        var keyword = metadata.Keyword.ToLowerInvariant();

        if (keyword == "title" && metadata.StringValue is string title)
            _document.Title = title;
        else if (keyword == "composer" && metadata.StringValue is string composer)
            _document.Composer = composer;
        else if (keyword == "subtitle" && metadata.StringValue is string subtitle)
            _document.Subtitle = subtitle;
        else if (keyword == "poet" && metadata.StringValue is string poet)
            _document.Poet = poet;
        else if (keyword == "arranger" && metadata.StringValue is string arranger)
            _document.Arranger = arranger;
        else if (keyword == "copyright" && metadata.StringValue is string copyright)
            _document.Rights = copyright;
    }

    private void ProcessKeySignature(KeySignatureSyntax key, bool inTheMusic = false)
    {
        _forcedKey |= key.IsForced;
        (_keyFifths, string? mode, _keyCustomXml) = KeyStateOf(key, _keyMode);
        if (mode != null)
        {
            _keyMode = mode;
            // Advance the phrase auto-transpose baseline to this key's (written) tonic.
            _ambientTonic = KeyTonic.Of(key);
        }
        // (A later voice's bars are a scratch stream merged behind the first voice's: only its
        // notes reach the document, so its key is in the note stream wherever it stands.)
        // (NO OBSERVER for `inTheMusic`, session 1404's poison P3: a section's key written
        // here after the last bar's notes is carried to the next bar's head all the same —
        // CarryTheKeyWrittenAtTheBarsEnd. It is kept because a section's key is a bar head's.)
        if (inTheMusic && _currentPart != null && _currentMeasure is { } bar && (_voiceLine > 0 || StandsInsideTheBar(bar)))
        {
            WriteKeyHere();
            return;
        }
        _attributesDirty = true;
        SyncAttributes();
    }

    /// <summary>True when the walk stands after a note of <paramref name="bar"/>.</summary>
    private static bool StandsInsideTheBar(MusicXmlMeasure bar)
        => bar.Notes.Any(n => n.RawElement == null);

    /// <summary>A key written after a bar's last note — <c>c'1 key d major | d'1</c>, a full bar
    /// or one its bar line closes short — is the next bar's: it leaves the note stream for that
    /// bar's own attributes, where a key at a bar line belongs (<see cref="SyncAttributes"/>).
    /// Only the bar the walk is leaving; the piece's last bar and a later voice's keep theirs
    /// where they were written.</summary>
    private void CarryTheKeyWrittenAtTheBarsEnd()
    {
        if (_voiceLine > 0 || _currentMeasure is not { Notes.Count: > 0 } bar
            || bar.Notes[^1].RawElement is not { Name.LocalName: "attributes" } raw
            || raw.Element("key") == null)
            return;
        bar.Notes.RemoveAt(bar.Notes.Count - 1);
        _writtenKey = null;
        _attributesDirty = true;
    }

    /// <summary>A key written after the bar's first notes stands where it was written, as the
    /// page draws it: an <c>&lt;attributes&gt;</c> in the note stream (<see cref="WriteClefHere"/>
    /// is the clef's). A restatement that changes nothing writes nothing. Until 2026-11-28 it
    /// waited for the next bar's head — a bar late, never in the piece's last bar, and never
    /// from a later voice (MEASURED before, Lab sessions/p1404/key k1 k4: `c'2 key d major fis'2
    /// | g'1 | c'2 key bes major d'2 |` wrote 2 sharps at bar 2 and no flats at all). A key is
    /// its part's alone, so on a grand staff it names its staff (<see cref="MergeGrandStaves"/>).</summary>
    private void WriteKeyHere()
    {
        var key = (EffectiveKeyFifths(), _keyMode, _keyCustomXml);
        bool changed = _forcedKey || _writtenKey is null || !_writtenKey.Value.Equals(key);
        _forcedKey = false;
        if (!changed || OnPercussionStaff)
            return;
        _writtenKey = key;
        var attributes = new MusicXmlAttributes { Divisions = null, KeyFifths = key.Item1, KeyMode = _keyMode, KeyCustom = _keyCustomXml };
        _currentMeasure!.Notes.Add(new MusicXmlNote { RawElement = new XElement("attributes", attributes.ToXml().Element("key")) });
    }

    /// <summary>
    /// What a <c>key</c> states as the document writes it: its fifths, its mode and — for a
    /// signature with no tonic (<c>key custom …</c>, <c>key none</c>) — its encoded pitches.
    /// A custom signature states no mode: <paramref name="standingMode"/> stays.
    /// </summary>
    /// <remarks>One reading for the key met in the walk (<see cref="ProcessKeySignature"/>)
    /// and the two homes read off the declarations (<see cref="FileHomeKey"/>,
    /// <see cref="PartHomeKey"/>).</remarks>
    private static (int Fifths, string? Mode, string? Custom) KeyStateOf(KeySignatureSyntax key, string standingMode)
    {
        if (key.IsCustom)
            return (0, null, LilySharp.Core.Svg.Model.KeySignature.EncodeCustom(key.CustomAlterations));
        var pitch = key.Pitch?.ToFullString().Trim().ToLower();
        // MusicXML's <mode> takes the church-mode names directly.
        var mode = key.Mode.Text.ToLowerInvariant();
        // Delegate to KeySpelling (the single source of truth for tonic -> fifths);
        // an unrecognized tonic falls back to 0 (C), as before.
        return (KeySpelling.SharpsFor(pitch ?? "", mode) ?? 0, mode, null);
    }

    /// <summary>The key the FILE states — its top-level <c>key</c>, the last written — as
    /// (fifths, mode, custom); C major with none.</summary>
    private static (int Fifths, string Mode, string? Custom) FileHomeKey(SyntaxNode root)
    {
        (int Fifths, string Mode, string? Custom) home = (0, "major", null);
        foreach (var key in root.ChildNodes().OfType<KeySignatureSyntax>())
        {
            var (fifths, mode, custom) = KeyStateOf(key, home.Mode);
            home = (fifths, mode ?? home.Mode, custom);
        }
        return home;
    }

    /// <summary>The key a part's HEADER states (<c>part a { key d major }</c>), which is that
    /// part's home in every section, or null for a part that writes none: the file's is its home.</summary>
    private (int Fifths, string Mode, string? Custom)? PartHomeKey(string partName)
    {
        if (_root == null || Semantics.ConcertPitch.FindPart(_root, partName) is not { } part
            || part.ChildNodes().OfType<KeySignatureSyntax>().LastOrDefault() is not { } key)
            return null;
        string fileMode = _homeKey?.Mode ?? "major";
        var (fifths, mode, custom) = KeyStateOf(key, fileMode);
        return (fifths, mode ?? fileMode, custom);
    }

    /// <summary>
    /// Applies everything the part's HEADER says about pitch: the clef it reads in, the
    /// octave its bare letters anchor to, and its written→sounding transposition.
    /// </summary>
    /// <remarks>
    /// The walk only sees IN-MUSIC clef changes, so a header-only clef (the normal case)
    /// has to be applied here.
    /// <para>
    /// ⚠️ It used to read the <c>clef</c> PROPERTY and nothing else, which left this
    /// exporter answering for a header it had barely read: <c>instrument bass</c> exported a
    /// treble clef, every part exported at octave 4 whatever it printed, and no part ever
    /// carried a <c>transpose</c>. All three come off one reading
    /// (<see cref="PartHeaderDefaults"/>), the same one the MIDI exporter takes.
    /// </para>
    /// </remarks>
    private void ApplyPartHeader(string partName)
    {
        var header = PartHeaderDefaults.Read(
            _root?.DescendantNodes().OfType<PartDeclarationSyntax>()
                 .FirstOrDefault(pd => pd.Name.Text == partName));

        if (header.ClefWord != null)
            SetClef(header.ClefWord);

        // How this part's pedal marks are drawn, as the page reads it (Staff.ParsePedalStyle).
        _partPedalStyle = Svg.Model.Staff.ParsePedalStyle(_root?.DescendantNodes().OfType<PartDeclarationSyntax>()
                .FirstOrDefault(pd => pd.Name.Text == partName)?.Properties
                .FirstOrDefault(p => p.NameToken.Text.Equals("pedal", StringComparison.OrdinalIgnoreCase))
                ?.Values.OfType<SyntaxTokenNode>().FirstOrDefault()?.Text.ToLowerInvariant()) switch
        {
            Svg.Model.PedalStyle.Text => "text",
            Svg.Model.PedalStyle.Mixed => "mixed",
            _ => "bracket",
        };
        _partSostenutoStyle = _partPedalStyle == "bracket" ? "mixed" : _partPedalStyle;

        _partAnchorOctave = header.AnchorOctave;
        _octaveAnchor = header.AbsoluteBaseOctave;
        // The strings a symbol-less @chord(x32010) is named on (the page's reading, the same header).
        _partTuning = Tablature.Tunings.GetTuning(header.Tuning);
        // …and the fretted instrument its chord diagrams draw on when the layout names none.
        _partFrettedTuning = header.FrettedTuning;

        // The part's General MIDI sound, the one the .mid gives it (HANDOFF §2 F-midi).
        if (_currentPart != null)
        {
            _currentPart.MidiProgram = header.MidiProgram;
            // …and the channel it names (`midiChannel N`, owner's decision 2026-11-28), else none.
            _currentPart.MidiChannel = header.MidiChannel;
        }

        // The whole written→sounding distance, which the chord shapes are fretted through…
        _partTransposeSemitones = header.SoundingShiftSemitones;
        // …but the document splits it: the header clef's octave goes INTO the pitches
        // (MusicXML reads a <pitch> under its clef, <clef-octave-change> included — a
        // `treble_8` staff's middle line is B3, which is what the page draws there and what it
        // sounds), and <transpose> states only the instrument's share. From 2026-08-17 to
        // 2026-10-05 the pitches stayed as written on the plain clef and <transpose> carried the
        // clef's octave too: the sound was right, but a reader that honours the clef (MuseScore)
        // drew the staff and fretted the TAB an octave high (LilySharp-Omr feedback #17).
        // ⚠️ The importer undoes the same split — MusicXmlReader.ReadPart.
        _partTransposeWritten = header.TranspositionSemitones;
        if (_currentPart != null)
            _currentPart.PitchOctaveShift = header.ClefOctaveSemitones / 12;

        // An instrument change ends with its section: a span that follows one which ended on
        // another instrument goes back to the part's own before its first note (RestoreOwnInstrument).
        _xmlInstrumentId = null;
        _xmlRestore = _xmlSwitched.Remove(partName, out var switched) ? switched : null;
    }

    private void ProcessClef(ClefDeclarationSyntax clef)
    {
        var word = clef.ClefName?.Text.ToLower();
        SetClef(word);
        _forcedClef |= clef.IsForced;
        // A clef is drawing only: it moves no relative frame (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave).
        // ⚠️ Only the IN-MUSIC clef syncs. A header clef reaches the document through the
        // part's opening attributes, and syncing there would write a change on the bar a
        // second part happens to be starting.
        if (_currentMeasure is { Notes.Count: > 0 } && _currentPart != null)
        {
            WriteClefHere();
            return;
        }
        _attributesDirty = true;
        SyncAttributes();
    }

    /// <summary>A clef written after the bar's first notes stands where it was written: an
    /// <c>&lt;attributes&gt;</c> in the note stream, as a reader takes it, at its voice's moment.
    /// A restatement that changes nothing writes nothing, as the page draws nothing. Until
    /// 2026-11-04 it waited for the next bar's head (<see cref="SyncAttributes"/>'s remark, which
    /// still holds for a key and a meter). The staff's <c>number</c> is added where a part turns
    /// out to have two (<see cref="MergeGrandStaves"/>, the tab's measure writer).</summary>
    private void WriteClefHere()
    {
        var clef = (_clefSign, _clefLine, _clefOctaveChange);
        bool changed = _forcedClef || _writtenClef is null || !_writtenClef.Value.Equals(clef);
        _forcedClef = false;
        if (!changed)
            return;
        _writtenClef = clef;
        _currentMeasure!.Notes.Add(new MusicXmlNote
        {
            RawElement = new XElement("attributes", new XElement("clef",
                new XElement("sign", _clefSign),
                _clefLine > 0 ? new XElement("line", _clefLine) : null,
                _clefOctaveChange is { } octave ? new XElement("clef-octave-change", octave) : null)),
        });
    }

    /// <summary>The keys the two hands of a grand staff wrote inside one bar, as the one part
    /// says them: a key both hands state at one moment is the part's (said once, unnumbered,
    /// as its bar-head key is), and a key one hand states alone names that hand's staff — a
    /// key in the music is its part's alone.</summary>
    private static void SettleMidBarKeys(MusicXmlMeasure upper, MusicXmlMeasure lower)
    {
        static List<(MusicXmlNote Entry, XElement Key, int At)> KeysOf(MusicXmlMeasure measure)
        {
            var keys = new List<(MusicXmlNote, XElement, int)>();
            int at = 0;
            foreach (var n in measure.Notes)
            {
                if (n.RawElement is { Name.LocalName: "attributes" } raw && raw.Element("key") is { } key)
                    keys.Add((n, key, at));
                else if (n.RawElement == null && !n.IsChord && !n.IsGrace)
                    at += n.IsBackup ? -n.Duration : n.Duration;
            }
            return keys;
        }

        var lowerKeys = KeysOf(lower);
        foreach (var (_, key, at) in KeysOf(upper))
        {
            int twin = lowerKeys.FindIndex(k => k.At == at && XNode.DeepEquals(k.Key, key));
            if (twin >= 0)
            {
                lower.Notes.Remove(lowerKeys[twin].Entry);
                lowerKeys.RemoveAt(twin);
            }
            else
                key.SetAttributeValue("number", 1);
        }
        foreach (var (_, key, _) in lowerKeys)
            key.SetAttributeValue("number", 2);
    }

    /// <summary>The staff a clef written in the note stream stands on, in a part that has two.</summary>
    private static void NumberMidBarClefs(MusicXmlMeasure measure, int staff)
    {
        foreach (var note in measure.Notes)
            if (note.RawElement is { Name.LocalName: "attributes" } raw && raw.Element("clef") is { } clef)
                clef.SetAttributeValue("number", staff);
    }

    private void SetClef(string? clefName)
    {
        (_clefSign, _clefLine) = clefName switch
        {
            "treble" => ("G", 2),
            "treble_8" => ("G", 2),
            "treble^8" => ("G", 2),
            "bass" => ("F", 4),
            "bass_8" => ("F", 4),
            "alto" => ("C", 3),
            "tenor" => ("C", 4),
            "soprano" => ("C", 1),
            "mezzosoprano" => ("C", 2),
            "baritone" => ("C", 5),
            "percussion" => ("percussion", 0),
            _ => ("G", 2)
        };
        _clefOctaveChange = clefName switch
        {
            "treble_8" or "bass_8" => -1,
            "treble^8" => 1,
            _ => null,
        };
    }

    // Respells a written pitch for a transposed part (no-op otherwise). The
    // relative octave is resolved on the ORIGINAL pitch by the caller; this only
    // moves the printed step / alter / octave.
    /// <summary>
    /// The home→ambient interval for a movable phrase at the current reference
    /// site (nearest octave), or null when there is nothing to do — ambient
    /// equals home, or either key is custom/atonal.
    /// </summary>
    private (int step, int alt, int oct)? PhraseTransposeTarget()
        => _homeTonic.Valid && _ambientTonic.Valid
            ? PitchTransposer.MovableInterval(
                _homeTonic.Step, _homeTonic.Alter, _ambientTonic.Step, _ambientTonic.Alter)
            : null;

    private (string step, int alter, int octave) ApplyTranspose(
        PitchSyntax pitch, string step, int alter, int octave)
    {
        if (_currentTranspose is null)
            return (step, alter, octave);
        var (ns, na, no) = ApplyWrittenTransforms(
            RelativeOctave.StepIndex(pitch.BaseName), pitch.AccidentalOffset, octave);
        return ("CDEFGAB"[ns].ToString(), na, no);
    }

    /// <summary>MusicXML notehead value from a @notehead(...) mark, or the
    /// drum table style. XCircle serializes as "circle-x".</summary>
    private static string? NoteheadName(Svg.Model.NoteheadStyle style) => style switch
    {
        Svg.Model.NoteheadStyle.Cross => "x",
        Svg.Model.NoteheadStyle.Diamond => "diamond",
        Svg.Model.NoteheadStyle.Triangle => "triangle",
        Svg.Model.NoteheadStyle.Slash => "slash",
        Svg.Model.NoteheadStyle.XCircle => "circle-x",
        _ => null,
    };

    /// <summary>Glissando / slide lines pair their start (this note) with a stop on the next
    /// note written — a grace note's as a full-size one's (the page draws a line from or to a
    /// grace head, GraceBodySupport.IsCarriedGlissando; until session 1235 a grace note neither
    /// started one nor ended the one before it, whose stop went to the main note past it).</summary>
    private void WriteLine(IEnumerable<SyntaxNode> articulations, MusicXmlNote xmlNote)
    {
        if (_pendingLineStop is { } lineKind)
        {
            xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement(lineKind,
                new System.Xml.Linq.XAttribute("type", "stop"),
                new System.Xml.Linq.XAttribute("number", 1)));
            _pendingLineStop = null;
        }
        foreach (var art in articulations)
        {
            if (art is ArticulationSyntax { Type: ArticulationType.None } named
                && named.NameToken.Text is "glissando" or "slide")
            {
                string el = named.NameToken.Text.Equals("slide", StringComparison.Ordinal)
                    ? "slide" : "glissando";
                xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement(el,
                    new System.Xml.Linq.XAttribute("type", "start"),
                    new System.Xml.Linq.XAttribute("number", 1),
                    new System.Xml.Linq.XAttribute("line-type", el == "slide" ? "solid" : "wavy")));
                _pendingLineStop = el;
                break;
            }
        }
    }

    private static string? NoteheadFromMarks(IEnumerable<SyntaxNode> articulations)
    {
        foreach (var art in articulations)
            // `@dead` is the cross head (LilyPond's \deadNote), as `@notehead(cross)` is: the
            // page drew it and no <notehead> said so until session 1235.
            if (art is ArticulationSyntax { Type: ArticulationType.None } dead
                && dead.NameToken.Text.Equals("dead", StringComparison.Ordinal))
                return "x";
            else if (art is MusicMarkSyntax mark
                && mark.Name.Equals("notehead", StringComparison.Ordinal)
                && mark.HasArgumentList)
                return Semantics.AnnotationValues.Notehead(mark) switch
                {
                    "x" or "cross" => "x",
                    "diamond" => "diamond",
                    "triangle" => "triangle",
                    "slash" => "slash",
                    "xcircle" => "circle-x",
                    _ => null,
                };
        return null;
    }

    /// <summary>One drum of a chord as an unpitched note (ProcessDrumNote's placement and head).</summary>
    private MusicXmlNote DrumChordMember(DrumNoteSyntax drum, int durationTicks, string type, int dots,
        bool isChord, int? tupletActual, int? tupletNormal, bool chordParenthesized)
    {
        var info = DrumOverrides.Resolve(DrumOverridesMap, drum.DrumName);
        int idx = 6 + info.StaffPosition;
        var xmlNote = new MusicXmlNote
        {
            IsUnpitched = true,
            Step = "CDEFGAB"[((idx % 7) + 7) % 7].ToString(),
            Octave = 4 + (int)Math.Floor(idx / 7.0),
            Duration = durationTicks,
            Type = type,
            Dots = dots,
            IsChord = isChord,
            ActualNotes = tupletActual,
            NormalNotes = tupletNormal,
            Notehead = NoteheadName(info.Notehead),
            NoteheadParentheses = chordParenthesized || WritesParenthesize(drum.Articulations),
        };
        AddDrumMark(xmlNote, info);
        return xmlNote;
    }

    /// <summary>True when the list writes <c>@parenthesize</c>.</summary>
    private static bool WritesParenthesize(IEnumerable<SyntaxNode> articulations)
        => articulations.Any(a => a is ArticulationSyntax { Type: ArticulationType.None } p
                                  && p.NameToken.Text.Equals("parenthesize", StringComparison.Ordinal));

    /// <summary>Drum note → &lt;unpitched&gt; note: display position from the
    /// drums-style staff position mapped onto treble letters (middle line =
    /// B4), notehead from the same table — the one spelling a drum chord's member takes too
    /// (<see cref="DrumChordMember"/>; until session 1123 this method built the note a second
    /// time with the same fields).</summary>
    /// <remarks>LILYPOND-REF: ly/drumpitch-init.ly drums-style.</remarks>
    private void ProcessDrumNote(DrumNoteSyntax drum)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;

        var duration = GetDuration(drum.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);
        EmitPendingDynamic();

        var (tupletActual, tupletNormal) = CurrentTupletRatio();
        var xmlNote = DrumChordMember(drum, durationTicks, type, dots,
            isChord: false, tupletActual, tupletNormal, chordParenthesized: false);
        // The hit's own marks, as a drum chord's member takes them (ProcessChord) and as every
        // other note does. Until session 1313 this method wrote none: a lone drum note's
        // dynamic, hairpin, accent, fermata and text were on the page and not in the file
        // (`sn4@f sn@cresc sn sn@!cresc` had no <dynamics> and no <wedge>), while `<sn hh>4@f`
        // and `r4@f` on the same staff had theirs.
        ProcessArticulations(drum.Articulations, xmlNote, host: drum.SourceStart);
        _currentMeasure.Notes.Add(xmlNote);
        MaybeClosePickup(duration);
    }

    /// <summary>
    /// The mark a drum carries of itself (<see cref="DrumInfo.Mark"/>, LilyPond's style
    /// table, which the page draws — MeasureCollector's drum walk): <c>+</c> on the closed
    /// hi-hat and the muted hand drums as <c>&lt;technical&gt;&lt;stopped/&gt;</c>, <c>○</c> on
    /// the open ones as <c>&lt;technical&gt;&lt;open/&gt;</c>, and the guiros' staccato / tenuto.
    /// Until 2026-09-30 the file had neither, so <c>hho</c> and <c>hhc</c> read as one
    /// instrument (LilySharp-Omr docs/repro/musicxml-exporter-bugs.md #10).
    /// </summary>
    private static void AddDrumMark(MusicXmlNote note, DrumInfo info)
    {
        switch (info.Mark)
        {
            case "open" or "stopped":
                note.Technicals.Add(new System.Xml.Linq.XElement(info.Mark));
                break;
            case "staccato" or "tenuto":
                note.Articulations.Add(info.Mark);
                break;
        }
    }

    private void ProcessNote(NoteSyntax note)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        _lastEmittedHost = note.SourceStart;

        var (step, alter) = ParsePitch(note.Pitch);
        int targetOctave = ResolveRelativeOctave(note.Pitch);
        (step, alter, targetOctave) = ApplyTranspose(note.Pitch, step, alter, targetOctave);
        // Quarter tones: half-integer alter + an explicit accidental name.
        int quarter = note.Pitch.QuarterOffset;

        var duration = GetDuration(note.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);

        // `a4@rest` is a REST placed by a written pitch. It leaves here rather than earlier
        // because the four lines above are what it must still do: resolve the relative
        // octave (moving the frame on), apply the part's transpose — the page moves the rest
        // with it, MEASURED — and carry the duration. What follows is note work, and all of
        // it is wrong for a rest: until 2026-08-17 this method ran the lot and emitted
        // <pitch>, so `a'4@rest` was a SOUNDING NOTE in the MusicXML of a page that draws a
        // rest.
        if (Semantics.PitchedRest.Is(note))
        {
            EmitPitchedRest(step, alter, targetOctave, durationTicks, type, dots, duration);
            return;
        }

        // What a following bare duration copies (same contract as
        // _resolvedChordXmlNotes): the spelling this walk resolved.
        _resolvedNoteXml[note] = (step, alter, targetOctave, quarter);

        // A natural harmonic at a fret, `e,4@harmonic(12)` (owner-approved 2026-11-13, grammar
        // evaluation 3): the note written is the open string, and the file's <pitch> is what
        // the page's head shows — the pitch the harmonic sounds (MeasureCollector.CreateNoteItem;
        // the one table, Music.Harmonics). Its <technical> says which it is:
        // <harmonic><natural/><sounding-pitch/></harmonic>, beside the <string> and <fret>
        // the tab pass writes (the tab staff's own copy stands on the open string at the fret).
        int harmonicFret = Music.Harmonics.FretOn(note);
        if (Music.Harmonics.NaturalInterval(harmonicFret) is { } partial)
        {
            var (hs, ha, ho) = Semantics.PitchTransposer.Transpose(
                RelativeOctave.StepIndex(step[0]), alter, targetOctave, partial.Step, partial.Alter, partial.Octave);
            (step, alter, targetOctave) = ("CDEFGAB"[hs].ToString(), ha, ho);
        }

        // Emit pending dynamic as direction before the note
        EmitPendingDynamic();

        var (tupletActual, tupletNormal) = CurrentTupletRatio();
        var xmlNote = new MusicXmlNote
        {
            Step = step,
            Alter = quarter == 0 ? alter : alter + 0.5 * quarter,
            Octave = targetOctave,
            Duration = durationTicks,
            Type = type,
            Dots = dots,
            AccidentalName = QuarterToneAccidentalName(alter, quarter),
            // The note's own head mark, else the run's it stands in (@notehead(cross) … @!notehead).
            Notehead = harmonicFret > 0 ? "diamond"
                : NoteheadFromMarks(Semantics.ArticulationRuns.WithCovering(note, note.Articulations)),
            NoteheadParentheses = WritesParenthesize(note.Articulations),
            ActualNotes = tupletActual,
            NormalNotes = tupletNormal
        };

        if (harmonicFret > 0)
            xmlNote.Technicals.Add(new System.Xml.Linq.XElement("harmonic",
                new System.Xml.Linq.XElement("natural"), new System.Xml.Linq.XElement("sounding-pitch")));

        WriteStemTremolo(note.Tremolo, xmlNote);
        // Process articulations and slurs
        ProcessArticulations(Semantics.ArticulationRuns.WithCovering(note, note.Articulations), xmlNote, host: note.SourceStart);

        // Tie pairing: a preceding '~' ends on this note (tie-stop); a '~' on
        // this note (sibling or articulation) starts a tie to the next note.
        CloseTies([xmlNote]);
        if (note.Articulations.OfType<TieSyntax>().Any()) OpenTies([xmlNote]);

        WriteLine(note.Articulations, xmlNote);

        WriteCrossArpeggio(note, [xmlNote]);
        // A single note's own wavy line, drawn since 2026-11-12 (MeasureCollector.WithCrossArpeggio).
        if (!xmlNote.ExtraNotations.Any(n => n.Name.LocalName is "arpeggiate" or "non-arpeggiate")
            && WritesOwnWavyLine(note.Articulations))
            xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                new System.Xml.Linq.XAttribute("number", 1)));
        StampArpeggioDirection(note, [xmlNote]);
        // …and its own bracket, one head tall on the page and in LilyPond 2.26: until 2026-11-12
        // `c'2@arpeggio(bracket)` wrote nothing, a bracket's two ends wanting two chord members
        // (Lab sessions/p1226/md/eval2/left3).
        if (note.ChildNodes().OfType<MusicMarkSyntax>()
                .Any(mm => Semantics.AnnotationValues.ArpeggioWords(mm) is { Bracket: true, Cross: false }))
            AddBracketEnds(xmlNote, xmlNote, 1);
        _currentMeasure.Notes.Add(xmlNote);
        _lastPitchedNote = xmlNote;
        _lastEmittedNotes.Clear();
        _lastEmittedNotes.Add(xmlNote);
        MaybeClosePickup(duration);
    }

    /// <summary>The page's connected cross-staff arpeggios by source offset
    /// (<see cref="Svg.Collector.CrossArpeggios.Sources"/>), the page collected only for a
    /// book that writes <c>@arpeggio(cross)</c>; null for every other book.</summary>
    private (HashSet<int> Uppers, Dictionary<int, Svg.Model.SpanArpeggioPart> Reached, Dictionary<int, int> Arrows)? CrossArpeggioSources()
    {
        if (!_crossArpeggiosRead)
        {
            _crossArpeggiosRead = true;
            _crossArpeggios = _tree is { } tree && _playedSpec is { } spec
                && tree.GetRoot().DescendantNodes<MusicMarkSyntax>().Any(Semantics.AnnotationValues.IsArpeggioCross)
                    ? Svg.Collector.CrossArpeggios.Sources(PageModel(tree, spec))
                    : null;
        }
        return _crossArpeggios;
    }

    private (HashSet<int> Uppers, Dictionary<int, Svg.Model.SpanArpeggioPart> Reached, Dictionary<int, int> Arrows)? _crossArpeggios;
    private bool _crossArpeggiosRead;

    /// <summary>
    /// Writes the arpeggio of a note or chord that takes part in <c>@arpeggio(cross)</c> — the
    /// one that wrote it, and the notes and chords of the staff below the page ran its line
    /// down to (they wrote nothing): <c>&lt;arpeggiate&gt;</c> on every member, or, under a
    /// bracket, <c>&lt;non-arpeggiate&gt;</c> at the line's two ends — the top on the upper
    /// chord's highest note, the bottom on the lowest note below.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: the <c>number</c>. MusicXML says of it that chords "arpeggiated
    /// together" share one and chords arpeggiated separately take different ones, so the
    /// notes of a connected line carry 2 on both staves and every other arpeggio keeps the
    /// 1 this exporter always wrote. A mark with nothing below to connect to is written as
    /// the page draws it: the plain arpeggio, number 1.
    /// </remarks>
    private void WriteCrossArpeggio(SyntaxNode host, IReadOnlyList<MusicXmlNote> members)
    {
        if (members.Count == 0 || CrossArpeggioSources() is not { } sources)
            return;
        var written = Svg.Model.SpanArpeggioPart.None;
        foreach (var mark in host.ChildNodes().OfType<MusicMarkSyntax>())
            if (Semantics.AnnotationValues.ArpeggioWords(mark) is { Cross: true } words)
                written = words.Bracket ? Svg.Model.SpanArpeggioPart.Bracket : Svg.Model.SpanArpeggioPart.Wiggle;
        sources.Reached.TryGetValue(host.SourceStart, out var reached);
        if (written == Svg.Model.SpanArpeggioPart.None && reached == Svg.Model.SpanArpeggioPart.None)
            return;

        bool isUpper = written != Svg.Model.SpanArpeggioPart.None;
        bool connected = isUpper ? sources.Uppers.Contains(host.SourceStart) : true;
        int number = connected ? 2 : 1;
        if ((isUpper ? written : reached) == Svg.Model.SpanArpeggioPart.Wiggle)
        {
            foreach (var member in members)
                member.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                    new System.Xml.Linq.XAttribute("number", number)));
            return;
        }
        // The members stand lowest first, as the chord's own bracket reads them. (A bracket
        // drawn on its own single note has both ends on it — AddBracketEnds; until 2026-11-12
        // it was not written.)
        AddBracketEnds(!connected || !isUpper ? members[0] : null, !connected || isUpper ? members[^1] : null, number);
    }

    /// <summary>Whether the note or chord writes a wavy line of its own: <c>@arpeggio</c>, or
    /// the arrowed <c>@arpeggio(up)</c> / <c>@arpeggio(down)</c> (owner-approved 2026-11-13).
    /// The cross-staff spellings are <see cref="WriteCrossArpeggio"/>'s.</summary>
    private static bool WritesOwnWavyLine(IEnumerable<SyntaxNode> articulations)
        => articulations.Any(a => a is ArticulationSyntax { Type: ArticulationType.None } na
                                  && na.NameToken.Text.Equals("arpeggio", StringComparison.Ordinal)
                              || a is MusicMarkSyntax mm
                                  && Semantics.AnnotationValues.ArpeggioWords(mm) is { Cross: false, Bracket: false });

    /// <summary>
    /// Says the arrow of an arrowed arpeggio — <c>@arpeggio(up)</c>, <c>(down)</c>,
    /// <c>(cross up)</c>, <c>(cross down)</c> — on every <c>&lt;arpeggiate&gt;</c> already
    /// written for <paramref name="host"/>: <c>direction="up"</c> or <c>"down"</c>
    /// (owner-approved 2026-11-13, grammar evaluation 3). The notes a cross-staff line runs
    /// down to wrote nothing; they take the line's arrow off the page
    /// (<c>CrossArpeggios.Sources</c>).
    /// </summary>
    /// <remarks>MusicXML 4.0, <c>arpeggiate</c>: "The optional direction attribute is used
    /// if there is an arrow on the arpeggio sign."</remarks>
    private void StampArpeggioDirection(SyntaxNode host, IReadOnlyList<MusicXmlNote> members)
    {
        int arrow = 0;
        foreach (var mark in host.ChildNodes().OfType<MusicMarkSyntax>())
            if (Semantics.AnnotationValues.ArpeggioArrow(mark) is not 0 and var written)
                arrow = written;
        if (arrow == 0 && (CrossArpeggioSources() is not { } sources || !sources.Arrows.TryGetValue(host.SourceStart, out arrow)))
            return;
        foreach (var member in members)
            foreach (var arpeggiate in member.ExtraNotations.Where(n => n.Name.LocalName == "arpeggiate"))
                arpeggiate.SetAttributeValue("direction", arrow > 0 ? "up" : "down");
    }

    /// <summary>
    /// Writes an arpeggio bracket's ends, <c>&lt;non-arpeggiate type="bottom"&gt;</c> on its
    /// lowest note and <c>type="top"</c> on its highest (null: the end is another staff's).
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: a bracket one note tall — <c>c'2@arpeggio(bracket)</c> — carries BOTH
    /// ends on that note. MusicXML gives the element a required <c>type</c> of top or bottom
    /// and has no spelling for a one-note bracket; its <c>&lt;notations&gt;</c> is a repeatable
    /// choice (musicxml.xsd 4.0, complexType "notations"), so the two stand in one, and
    /// MusicXmlReader.ReadArpeggioBrackets reads them back as the bracket of that note.
    /// </remarks>
    private static void AddBracketEnds(MusicXmlNote? bottom, MusicXmlNote? top, int number)
    {
        bottom?.ExtraNotations.Add(new System.Xml.Linq.XElement("non-arpeggiate",
            new System.Xml.Linq.XAttribute("type", "bottom"),
            new System.Xml.Linq.XAttribute("number", number)));
        top?.ExtraNotations.Add(new System.Xml.Linq.XElement("non-arpeggiate",
            new System.Xml.Linq.XAttribute("type", "top"),
            new System.Xml.Linq.XAttribute("number", number)));
    }

    /// <summary>
    /// Emits an arpeggio (<c>&lt;&lt; c e g &gt;&gt;</c>) — a written-out broken chord — as
    /// SEQUENTIAL notes that EQUALLY SUBDIVIDE the group's total (an auto-tuplet, with
    /// time-modification + bracket, when the share is not a plain note value). The octaves
    /// stack above the first pitched member (the chord rule) and scale degrees
    /// (<c>&lt;&lt; c 3 5 &gt;&gt;</c>) resolve against the root and the key — mirroring
    /// MidiExporter / the collector.
    /// </summary>
    private void ProcessArpeggio(ArpeggioSyntax arpeggio)
    {
        // A diagram(…) member spread into its notes (the page's MeasureCollector.ProcessArpeggio).
        var members = Music.ArpeggioSpread.Of(arpeggio, ShapeNotesOf);
        if (members.Count == 0)
            return;

        // The group occupies its total (trailing `>>N`, or the inherited running duration);
        // its members split that into shares. An auto-tuplet fits the shares into the
        // P-note frame; a member's shares are written as ArpeggioSubdivision.SpellShares
        // spells them — one note, or tied notes.
        Fraction total = arpeggio.TotalDuration?.ToFraction() ?? _defaultDuration;
        var sub = ArpeggioSubdivision.Compute(Music.ArpeggioSpread.ShareCount(members), total);
        var tupletMeasure = _currentMeasure;
        int tupletFrom = _currentMeasure?.Notes.Count ?? 0;
        int tupletNumber = 0;
        if (sub.HasTuplet)
        {
            _tupletStack.Push((sub.TupletNum, sub.TupletBase));
            tupletNumber = _tupletStack.Count;
        }
        var savedDefault = _defaultDuration;
        // Octave marks after '>>' shift the whole group (like a chord's '<c e g>,'): applied
        // to the ROOT, inherited by the stacked members / degrees via the anchor octave.
        int groupOctave = arpeggio.OctaveOffset;

        // A dynamic on the group (`<< c e g >>@f`) sounds at its start: route it
        // through the shared dynamic/wedge funnel and emit before the first member.
        foreach (var a in arpeggio.Articulations)
            if (a is DynamicSyntax dyn)
                HandleDynamicText(dyn.DynamicToken.Text, dyn.SourceStart, dyn.IsSubito, dyn.ForcedAbove, dyn.IsEditorial);
        EmitPendingDynamic();
        // A string number on the group (`>>4\3`) is every pitched / degree member's that
        // names none of its own — the collector's groupString (a chord member inside the
        // group keeps to the chord's own pairing, as on the page).
        int? groupString = arpeggio.Articulations.OfType<StringNumberAnnotationSyntax>()
            .FirstOrDefault()?.StringNumber;

        // The root is the first PITCHED member (leading rests just advance time); it
        // resolves relatively and anchors the group. Subsequent PITCHED members stack above
        // it (absolute mode with the anchored octave), order-independently; rests keep the
        // normal frame; degrees stack on the root by diatonic steps in the key.
        bool savedAbsolute = _octaveAbsolute;
        int savedAnchor = _octaveAnchor;
        // The incoming frame, for a group with no pitched member (see the end).
        int frameStepIn = _currentStep, frameOctaveIn = _currentOctave;
        bool rootSet = false;
        int anchorOctave = 0;
        int rootStep = 0;
        foreach (var ((member, shares, slurStart, slurEnd, _, _), spreadNote) in members)
        {
            var parts = sub.SpellShares(shares);
            if (member is ScaleDegreeSyntax degree)
            {
                // Degrees anchor on the root — or, before any pitched member, on the
                // KEY TONIC (like an omitted-root degree chord), which then becomes
                // the group's anchor and outgoing reference. A custom/atonal key has
                // no tonic, so fall back to C.
                if (!rootSet)
                {
                    rootSet = true;
                    rootStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                    anchorOctave = RelativeOctave.Resolve(_currentStep, _currentOctave, rootStep, 0) + groupOctave;
                }
                EmitArpeggioXmlDegree(degree, rootStep, anchorOctave, parts, slurStart, slurEnd, groupString);
                continue;
            }

            char? letter = RelativeOctave.FirstPitchLetter(member);
            // The group octave shift applies to the ROOT member only; the stacked members
            // inherit it via the anchor octave the shifted root sets.
            bool isRoot = !rootSet && letter is not null;
            // Under `octave absolute` nothing stacks — every member is where it is written, and
            // the marks after '>>' move each (MeasureCollector.MusicWalk ProcessArpeggio;
            // grammar evaluation 4, 2026-11-13).
            if (rootSet && letter is { } l && !savedAbsolute)
            {
                _octaveAbsolute = true;
                _octaveAnchor = anchorOctave + (RelativeOctave.StepIndex(l) >= rootStep ? 0 : 1);
            }
            else
            {
                _octaveAbsolute = savedAbsolute; // the root, and any rest
            }
            if (member is PitchSyntax pitch)
                EmitArpeggioXmlPitch(pitch, isRoot || (savedAbsolute && spreadNote is null) ? groupOctave : 0, parts, slurStart, slurEnd, groupString);
            else if (member is ChordSyntax chord)
            {
                // A second part re-reads the chord, so the frame is put back to what the
                // first part read (the root chord folds the group's marks in on every read).
                var frame = (_octaveAbsolute, _octaveAnchor, _currentStep, _currentOctave);
                // A spread note plays as its diagram(…) item narrowed to that note (the page's rule).
                _spreadNote = spreadNote is { } sn ? (chord.Green, sn) : null;
                for (int k = 0; k < parts.Count; k++)
                {
                    bool first = k == 0, last = k == parts.Count - 1;
                    if (!first)
                        (_octaveAbsolute, _octaveAnchor, _currentStep, _currentOctave) = frame;
                    _defaultDuration = Fraction.FromNoteValue(parts[k].Value).Dotted(parts[k].Dots);
                    Stamped(chord, () => ProcessChord(chord, isRoot || (savedAbsolute && spreadNote is null) ? groupOctave : 0));
                    if (first && slurStart)
                        foreach (var n in _chordMembers) n.SlurStart = true;
                    if (last && slurEnd)
                        foreach (var n in _chordMembers) n.SlurStop = true;
                    if (!last)
                        OpenTies(_chordMembers);
                }
                _spreadNote = null;
            }
            else
            {
                foreach (var part in parts) // a rest: one per part, no tie
                {
                    _defaultDuration = Fraction.FromNoteValue(part.Value).Dotted(part.Dots);
                    ProcessNode(member);
                }
            }
            if (!rootSet && spreadNote is { } rootNote)
            {
                rootSet = true;
                anchorOctave = rootNote.Octave;
                rootStep = rootNote.Step;
            }
            else if (!rootSet && letter is { } rl)
            {
                rootSet = true;
                anchorOctave = _currentOctave;
                rootStep = RelativeOctave.StepIndex(rl);
            }
        }
        _octaveAbsolute = savedAbsolute;
        _octaveAnchor = savedAnchor;
        // Acts like one note: a trailing `>>N` carries N as the running duration.
        _defaultDuration = arpeggio.TotalDuration?.ToFraction() ?? savedDefault;
        // THE GROUP WRITES THE FRAME the way a chord does (user decision, 2026-09-27): the
        // next note is relative to the group's ANCHOR, the root's bare letter (or the tonic)
        // plus the marks after '>>'; a group of rests hands the incoming frame on, shifted
        // by the marks (MeasureCollector.MusicWalk ProcessArpeggio).
        bool anchored = rootSet && !savedAbsolute;
        _currentOctave = anchored ? anchorOctave : frameOctaveIn + groupOctave;
        _currentStep = anchored ? rootStep : frameStepIn;

        if (sub.HasTuplet)
        {
            _tupletStack.Pop();
            if (_currentMeasure != null && ReferenceEquals(_currentMeasure, tupletMeasure))
            {
                var body = _currentMeasure.Notes;
                int firstIdx = -1, lastIdx = -1;
                for (int k = tupletFrom; k < body.Count; k++)
                {
                    if (body[k].IsChord || body[k].RawElement != null) continue;
                    if (firstIdx < 0) firstIdx = k;
                    lastIdx = k;
                }
                if (firstIdx >= 0)
                {
                    body[firstIdx].ExtraNotations.Add(TupletNotation("start", tupletNumber));
                    body[lastIdx].ExtraNotations.Add(TupletNotation("stop", tupletNumber));
                }
            }
        }
    }

    /// <summary>A bare arpeggio pitch → one sequential note per written part (tied to one
    /// another when its shares take more than one), resolved once through the octave frame
    /// the caller set up. The member's own post-events and slur marks ride the first part;
    /// the last part is what a marker after <c>&gt;&gt;</c> hangs on (_lastEmittedNotes).
    /// The string number (the member's own, else <paramref name="groupString"/>) rides
    /// EVERY part, as it does on the page's items — each part is a note of its own.</summary>
    private void EmitArpeggioXmlPitch(PitchSyntax pitch, int octaveShift,
        IReadOnlyList<(int Value, int Dots)> parts, bool slurStart, bool slurEnd, int? groupString)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;

        int? stringNumber = pitch.Articulations.OfType<StringNumberAnnotationSyntax>()
            .FirstOrDefault()?.StringNumber ?? groupString;
        var (step, alter) = ParsePitch(pitch);
        // Stacked members arrive in forced-absolute mode (plain path). The ROOT, in
        // relative mode, is read as a single note — nearest, then its own '/, marks —
        // and where it sounds is the anchor the group stacks on and propagates (session 914).
        int targetOctave;
        if (_octaveAbsolute)
        {
            targetOctave = ResolveRelativeOctave(pitch) + octaveShift;
            _currentOctave += octaveShift; // so the anchor octave carries the group shift
        }
        else
        {
            int stepIdx = RelativeOctave.StepIndex(pitch.BaseName);
            int anchor = RelativeOctave.Resolve(_currentStep, _currentOctave, stepIdx, 0)
                + pitch.OctaveOffset + octaveShift;
            targetOctave = anchor;
            _currentStep = stepIdx;
            _currentOctave = anchor;
        }
        (step, alter, targetOctave) = ApplyTranspose(pitch, step, alter, targetOctave);
        int quarter = pitch.QuarterOffset;
        var (tupletActual, tupletNormal) = CurrentTupletRatio();

        for (int k = 0; k < parts.Count; k++)
        {
            bool first = k == 0, last = k == parts.Count - 1;
            var duration = Fraction.FromNoteValue(parts[k].Value).Dotted(parts[k].Dots);
            int durationTicks = FractionToTicks(duration);
            var (type, dots) = GetNoteType(duration);
            var xmlNote = new MusicXmlNote
            {
                Step = step,
                Alter = quarter == 0 ? alter : alter + 0.5 * quarter,
                Octave = targetOctave,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                AccidentalName = QuarterToneAccidentalName(alter, quarter),
                Notehead = NoteheadFromMarks(Semantics.ArticulationRuns.WithCovering(pitch, pitch.Articulations)),
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal,
                // The page's arpeggio note carries its MEMBER's offset (BuildArpeggioNoteItems),
                // not the group's — the beams find it by this (WriteBeams).
                SourcePosition = pitch.SourceStart,
            };
            if (first)
                ProcessArticulations(Semantics.ArticulationRuns.WithCovering(pitch,
                    pitch.Articulations.Where(a => a is not StringNumberAnnotationSyntax)), xmlNote);
            if (stringNumber is { } s)
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", s));
            if (first && slurStart) xmlNote.SlurStart = true;
            if (last && slurEnd) xmlNote.SlurStop = true;
            // A tie into the group, or from the previous part, ends here; a part that is not
            // the last ties on to the next.
            CloseTies([xmlNote]);
            if (!last) OpenTies([xmlNote]);
            _currentMeasure.Notes.Add(xmlNote);
            _lastPitchedNote = xmlNote;
            _lastEmittedNotes.Clear();
            _lastEmittedNotes.Add(xmlNote);
            MaybeClosePickup(duration);
        }
    }

    /// <summary>A scale-degree arpeggio member → one sequential note, stacked on the group's
    /// anchor (the root, or the key tonic when no pitched member precedes — the caller
    /// resolves it) by diatonic steps in the WRITTEN key, then transposed like a pitch.</summary>
    private void EmitArpeggioXmlDegree(ScaleDegreeSyntax degree, int rootStep, int anchorOctave,
        IReadOnlyList<(int Value, int Dots)> parts, bool slurStart, bool slurEnd, int? groupString)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;

        var (dstep, dalter, doctave) = ChordDegrees.Resolve(
            rootStep, anchorOctave, degree.Number, degree.Alteration, degree.OctaveOffset, _keyFifths);
        (dstep, dalter, doctave) = ApplyWrittenTransforms(dstep, dalter, doctave);
        var (tupletActual, tupletNormal) = CurrentTupletRatio();

        for (int k = 0; k < parts.Count; k++)
        {
            bool first = k == 0, last = k == parts.Count - 1;
            var duration = Fraction.FromNoteValue(parts[k].Value).Dotted(parts[k].Dots);
            int durationTicks = FractionToTicks(duration);
            var (type, dots) = GetNoteType(duration);
            var xmlNote = new MusicXmlNote
            {
                Step = "CDEFGAB"[dstep].ToString(),
                Alter = dalter,
                Octave = doctave,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal,
                SourcePosition = degree.SourceStart,   // the page's EmitArpeggioDegree item's
            };
            if (groupString is { } s)
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", s));
            if (first && slurStart) xmlNote.SlurStart = true;
            if (last && slurEnd) xmlNote.SlurStop = true;
            CloseTies([xmlNote]);
            if (!last) OpenTies([xmlNote]);
            _currentMeasure.Notes.Add(xmlNote);
            _lastPitchedNote = xmlNote;
            _lastEmittedNotes.Clear();
            _lastEmittedNotes.Add(xmlNote);
            MaybeClosePickup(duration);
        }
    }


    /// <summary>The written notes of every chord this walk has emitted, keyed by
    /// node — what a following <c>q</c> copies (post-transpose spelling; LP
    /// expands repetitions after \relative, so a q never re-reads the frame).</summary>
    private readonly Dictionary<ChordSyntax, List<(string Step, int Alter, int Octave, int Quarter, bool Struck)>> _resolvedChordXmlNotes = new();

    /// <summary>The resolved spelling of every pitched note this walk has
    /// emitted - what a following bare duration copies. Same contract as
    /// <see cref="_resolvedChordXmlNotes"/>.</summary>
    private readonly Dictionary<NoteSyntax, (string Step, int Alter, int Octave, int Quarter)> _resolvedNoteXml = new();

    /// <summary>A slash note: MusicXML's own reading is an UNPITCHED note with a
    /// slash head displayed on the middle line (B4 in every staff's display
    /// space), the same shape a drum note takes.</summary>
    private void ProcessSlashNote(SlashNoteSyntax slash)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        _lastEmittedHost = slash.SourceStart;

        var duration = GetDuration(slash.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);
        EmitPendingDynamic();

        var (tupletActual, tupletNormal) = CurrentTupletRatio();
        var xmlNote = new MusicXmlNote
        {
            IsUnpitched = true,
            Step = "B",
            Octave = 4,
            Duration = durationTicks,
            Type = type,
            Dots = dots,
            ActualNotes = tupletActual,
            NormalNotes = tupletNormal,
            Notehead = "slash",
        };
        ProcessArticulations(Semantics.ArticulationRuns.WithCovering(slash, slash.Articulations), xmlNote, host: slash.SourceStart);
        // A slash ties to the next slash exactly as a note ties to the next note (`/8~ | /4`,
        // the page's CreateSlashNoteItem reads the same `~`). ⚠️ Until 2026-09-29 (HANDOFF
        // §1.1 第662 ⑻) this arm paired no tie at all: the `~` on a slash wrote a start with
        // no stop, and once starts were retracted for want of a stop (2026-09-28) the tie
        // vanished from the document altogether. The pairing is SameNotehead's — an unpitched
        // slash joins only an unpitched slash.
        CloseTies([xmlNote]);
        if (slash.Articulations.OfType<TieSyntax>().Any()) OpenTies([xmlNote]);
        _currentMeasure.Notes.Add(xmlNote);
        _lastPitchedNote = null;
        // The onset just written, so a `~` walked as a SIBLING after the slash
        // (ApplyMarkerToLastEmitted) opens its tie here rather than on nothing.
        _lastEmittedNotes.Clear();
        _lastEmittedNotes.Add(xmlNote);
        MaybeClosePickup(duration);
    }

    /// <summary>A bare duration - the previous note, chord or slash again at the
    /// written length (LILYPOND-REF: lily/parser.yy music_embedded). The shape
    /// mirrors <see cref="ProcessChordRepetition"/>: resolved spellings recorded
    /// by this walk, the repetition's own post-events only.</summary>
    private void ProcessBareDuration(BareDurationSyntax bare)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        _lastEmittedHost = bare.SourceStart;

        var duration = GetDuration(bare.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);
        var (tupletActual, tupletNormal) = CurrentTupletRatio();

        switch (Music.BareDurations.OriginalOf(bare))
        {
            // A bare duration repeating a chord of drums (<bd hh>8 8): its drums again.
            case ChordSyntax drums when drums.DrumNames.Any() && !drums.Pitches.Any() && !drums.Degrees.Any():
            {
                EmitPendingDynamic();
                bool isFirst = true;
                foreach (var drum in drums.DrumNames)
                {
                    var xmlNote = DrumChordMember(drum, durationTicks, type, dots, !isFirst,
                        tupletActual, tupletNormal, WritesParenthesize(drums.Articulations));
                    if (isFirst)
                        ProcessArticulations(Semantics.ArticulationRuns.WithCovering(bare, bare.Articulations), xmlNote, host: bare.SourceStart);
                    isFirst = false;
                    _currentMeasure.Notes.Add(xmlNote);
                    _chordMembers.Add(xmlNote);
                }
                _lastPitchedNote = null;
                _lastEmittedNotes.Clear();
                _lastEmittedNotes.AddRange(_chordMembers);
                _chordMembers.Clear();
                MaybeClosePickup(duration);
                return;
            }
            case NoteSyntax note when _resolvedNoteXml.TryGetValue(note, out var m):
            {
                EmitPendingDynamic();
                var xmlNote = new MusicXmlNote
                {
                    Step = m.Step,
                    Alter = m.Quarter == 0 ? m.Alter : m.Alter + 0.5 * m.Quarter,
                    Octave = m.Octave,
                    Duration = durationTicks,
                    Type = type,
                    Dots = dots,
                    ActualNotes = tupletActual,
                    NormalNotes = tupletNormal
                };
                ProcessArticulations(Semantics.ArticulationRuns.WithCovering(bare, bare.Articulations), xmlNote, host: bare.SourceStart);
                CloseTies([xmlNote]);
                if (bare.Articulations.OfType<TieSyntax>().Any()) OpenTies([xmlNote]);
                _currentMeasure.Notes.Add(xmlNote);
                _lastPitchedNote = xmlNote;
                _lastEmittedNotes.Clear();
                _lastEmittedNotes.Add(xmlNote);
                MaybeClosePickup(duration);
                return;
            }
            case ChordSyntax chord when _resolvedChordXmlNotes.TryGetValue(chord, out var members)
                && members.Count > 0:
            {
                EmitPendingDynamic();
                // A run that reached here through a `q'` repeats the chord where that
                // q left it, the same as a following q would.
                int bareDisplacement = Music.BareDurations.DisplacementOf(bare);
                bool isFirst = true;
                foreach (var m in HeldFirst(members))
                {
                    var xmlNote = new MusicXmlNote
                    {
                        Step = m.Step,
                        Alter = m.Quarter == 0 ? m.Alter : m.Alter + 0.5 * m.Quarter,
                        AccidentalName = QuarterToneAccidentalName(m.Alter, m.Quarter),
                        Octave = m.Octave + bareDisplacement,
                        Duration = durationTicks,
                        Type = type,
                        Dots = dots,
                        IsChord = !isFirst,
                        ActualNotes = tupletActual,
                        NormalNotes = tupletNormal
                    };
                    if (m.Struck)
                        Strike(xmlNote, durationTicks);
                    if (isFirst)
                    {
                        ProcessArticulations(Semantics.ArticulationRuns.WithCovering(bare, bare.Articulations), xmlNote, host: bare.SourceStart);
                        isFirst = false;
                    }
                    _currentMeasure.Notes.Add(xmlNote);
                    _chordMembers.Add(xmlNote);
                }
                CloseTies(_chordMembers);
                if (bare.Articulations.OfType<TieSyntax>().Any()) OpenTies(_chordMembers);
                _lastEmittedNotes.Clear();
                _lastEmittedNotes.AddRange(_chordMembers);
                _chordMembers.Clear();
                MaybeClosePickup(duration);
                return;
            }
            case DrumNoteSyntax drum:
            {
                var info = DrumOverrides.Resolve(DrumOverridesMap, drum.DrumName);
                int idx = 6 + info.StaffPosition;
                int oct = 4 + (int)Math.Floor(idx / 7.0);
                string step = "CDEFGAB"[((idx % 7) + 7) % 7].ToString();
                EmitPendingDynamic();
                var drumNote = new MusicXmlNote
                {
                    IsUnpitched = true,
                    Step = step,
                    Octave = oct,
                    Duration = durationTicks,
                    Type = type,
                    Dots = dots,
                    ActualNotes = tupletActual,
                    NormalNotes = tupletNormal,
                    Notehead = NoteheadName(info.Notehead),
                    NoteheadParentheses = WritesParenthesize(bare.Articulations),
                };
                AddDrumMark(drumNote, info);
                _currentMeasure.Notes.Add(drumNote);
                _lastPitchedNote = null;
                _lastEmittedNotes.Clear();
                MaybeClosePickup(duration);
                return;
            }
            case SlashNoteSyntax:
            {
                EmitPendingDynamic();
                var xmlNote = new MusicXmlNote
                {
                    IsUnpitched = true,
                    Step = "B",
                    Octave = 4,
                    Duration = durationTicks,
                    Type = type,
                    Dots = dots,
                    ActualNotes = tupletActual,
                    NormalNotes = tupletNormal,
                    Notehead = "slash",
                };
                // The repeated slash ties as ProcessSlashNote's does (`/2~ | 4`): the copy
                // ends the tie the slash opened, and its own `~` opens the next.
                ProcessArticulations(Semantics.ArticulationRuns.WithCovering(bare, bare.Articulations), xmlNote, host: bare.SourceStart);
                CloseTies([xmlNote]);
                if (bare.Articulations.OfType<TieSyntax>().Any()) OpenTies([xmlNote]);
                _currentMeasure.Notes.Add(xmlNote);
                _lastPitchedNote = null;
                _lastEmittedNotes.Clear();
                _lastEmittedNotes.Add(xmlNote);
                MaybeClosePickup(duration);
                return;
            }
            default:
                // Nothing to repeat (the validator reports it): keep the time.
                _lastPitchedNote = null;
                _lastEmittedNotes.Clear();
                _currentMeasure.Notes.Add(new MusicXmlNote
                {
                    IsRest = true,
                    Duration = durationTicks,
                    Type = type,
                    Dots = dots
                });
                MaybeClosePickup(duration);
                return;
        }
    }

    /// <summary>
    /// Applies one tie/slur marker to the notes already emitted — the reading that says a
    /// post-event belongs to the music BEFORE it.
    /// </summary>
    /// <remarks>
    /// ⚠️ ONE HOME, BECAUSE THE MARKER CAN ARRIVE FROM TWO PLACES. The parser keeps the
    /// tree in the order the characters were typed (HANDOFF §2F ⑺), so a marker written
    /// before another post-event — <c>&lt;&gt;)@text("sul D")</c> — is a child of its host
    /// and reaches this through the host's own walk, while one written last is the next
    /// item and reaches it through the sequence switch. Spelling the rule twice is how the
    /// empty chord lost its slur stop: MEASURED 2026-08-30 on
    /// audit/lp-regression/lys/empty-chord.lys, whose MusicXML dropped
    /// <c>&lt;slur type="stop"/&gt;</c> because <see cref="ProcessChord"/> returns before
    /// reading post-events and the sequence arm no longer saw the <c>)</c>.
    /// </remarks>
    private void ApplyMarkerToLastEmitted(SyntaxNode marker)
    {
        switch (marker)
        {
            case TieSyntax:
                // Tie follows a note or chord — mark EVERY note just emitted as a
                // tie start (a chord ties all its members), and flag the next
                // note/chord so it emits the matching tie-stop.
                if (_lastEmittedNotes.Count > 0)
                    OpenTies(_lastEmittedNotes);
                else if (_currentMeasure != null && _currentMeasure.Notes.Count > 0)
                    OpenTies([_currentMeasure.Notes[^1]]);
                break;

            case SlurSyntax slur:
                // Slur follows a note — mark start/stop on the last note. Read off the SAME
                // record as the tie arm above: the notes just emitted, which outlive the
                // measure they were written into. Reading the current measure's last note
                // instead lost every slur opened on a pickup note — MaybeClosePickup closes
                // the pickup the moment its length is filled, BEFORE the `(` after the note
                // is walked, so the marker met an empty measure (MEASURED 2026-09-17 on
                // `partial 4  g'4( | c'4 d' e' f') |`: no slur start, one slur stop; the bass
                // corpus writes it under a header pickup, `dis,4( | d2.)`).
                var slurred = _lastEmittedNotes.Count > 0 ? _lastEmittedNotes[^1]
                    : _currentMeasure is { Notes.Count: > 0 } m ? m.Notes[^1]
                    : null;
                if (slurred != null && !RefusedSlur(_lastEmittedHost, close: !slur.IsOpen))
                {
                    if (slur.IsOpen)
                        slurred.SlurStart = true;
                    else
                        slurred.SlurStop = true;
                }
                break;
        }
    }

    /// <summary>
    /// Where ONE member of a chord sounds, and the frame it leaves behind.
    /// </summary>
    /// <remarks>
    /// THE one spelling of the chord's octave rule for this exporter: <c>ProcessChord</c>
    /// reads it for the main stream and <c>ProcessGraceNotes</c> for a chord inside a
    /// <c>grace { }</c> body (session 308). It was inline in the first when the second was
    /// written, and copying it would have made a fifth answer to a question this repository
    /// has already had to unify four times (see <c>ProcessGraceNotes</c>' remark on the grace
    /// group's own duration memory).
    /// <para>
    /// The first member is the ROOT, read as a single note (nearest, then its own marks); where
    /// it SOUNDS is the chord's ANCHOR, and every other member STACKS above the anchor — the
    /// same octave placement as a scale degree, so the chord's pitches are independent of the
    /// written order (<c>&lt;c e g&gt;</c> == <c>&lt;c 3 5&gt;</c> == <c>&lt;c g e&gt;</c>). A
    /// later member's own <c>'</c>/<c>,</c> marks are LOCAL to that one note; the root's move
    /// the anchor (session 914). A deliberate Lily# divergence from LilyPond, matching
    /// <c>MidiExporter</c> and <c>MeasureCollector</c>.
    /// </para>
    /// <para>
    /// ⚠️ THE CALLER DECIDES THE FRAME THE CHORD LEAVES. This advances the running state to
    /// the root's anchor while the members are placed; the caller then sets the frame to the
    /// chord's anchor (user decision 2026-09-27, <c>MeasureCollector.CreateChordItem</c>; the
    /// twin does the same). Session 394 changed the page and the twin and left this exporter
    /// and the MIDI one on the old rule for a day — four readers of one sentence, again.
    /// </para>
    /// </remarks>
    private (string Step, int Alter, int Octave) ResolveChordMemberPitch(
        PitchSyntax pitch, bool isFirst, int chordOctave,
        ref int firstStep, ref int firstOctave)
    {
        var (step, alter) = ParsePitch(pitch);
        int targetOctave;
        if (isFirst)
        {
            if (_octaveAbsolute)
            {
                targetOctave = ResolveRelativeOctave(pitch) + chordOctave; // advances state
                firstOctave = _currentOctave + chordOctave;
            }
            else
            {
                // The root where it SOUNDS — nearest, then its own '/, marks — is the
                // chord's ANCHOR (<c' e g> = C5 E5 G5, and the next note is relative to
                // C5; session 914).
                int stepIdx = RelativeOctave.StepIndex(pitch.BaseName);
                int anchor = RelativeOctave.Resolve(_currentStep, _currentOctave, stepIdx, 0)
                    + pitch.OctaveOffset + chordOctave;
                targetOctave = anchor;
                _currentStep = stepIdx;
                _currentOctave = anchor;
                firstOctave = anchor;
            }
            firstStep = _currentStep;
        }
        else if (_octaveAbsolute)
        {
            // Absolute mode: each member is a fixed pitch, no stacking.
            targetOctave = ResolveRelativeOctave(pitch) + chordOctave;
        }
        else
        {
            int stepIdx = RelativeOctave.StepIndex(pitch.BaseName);
            targetOctave = firstOctave + (stepIdx >= firstStep ? 0 : 1) + pitch.OctaveOffset;
        }
        return ApplyTranspose(pitch, step, alter, targetOctave);
    }

    /// <summary>A <c>diagram(…)</c> item's strings on the part's tuning (Music.ShapeChords — the
    /// page's reading); the capo raises the strings (2026-09-29).</summary>
    private System.Collections.Immutable.ImmutableArray<Music.ShapeNote> ShapeNotesOf(ChordSyntax chord)
        // A spread note of a << >> group (ArpeggioSpread) is the item narrowed to that one note.
        => _spreadNote is { } spread && ReferenceEquals(spread.Item, chord.Green)
            ? [spread.Note]
            : Music.ShapeChords.Notes(chord, _partFrettedTuning ?? TuningType.Guitar,
                _partTransposeSemitones - DiagramCapo, _keyFifths, DiagramCapo, _partFrettedTuning != null);

    /// <summary>The <c>diagram(…)</c> member of a <c>&lt;&lt; &gt;&gt;</c> group being written one
    /// note at a time and the note it writes now (the page's MeasureCollector._spreadNote).</summary>
    private (Syntax.InternalSyntax.GreenNode Item, Music.ShapeNote Note)? _spreadNote;

    /// <summary>A phrase's outgoing anchor when its body opens with a <c>diagram(…)</c> item
    /// (<see cref="Music.PhraseAnchor.Shape"/>): the item's lowest note as written, as
    /// (step, octave) — the page's MeasureCollector.EnterPhraseTranspose; null when the part's
    /// tuning has no shape for it.</summary>
    private (int Step, int Octave)? ShapeAnchorOf(ChordSyntax? shape)
        => shape != null && Music.ShapeChords.Lowest(ShapeNotesOf(shape)) is { } low ? (low.Step, low.Octave) : null;

    private void ProcessChord(ChordSyntax chord, int extraOctave = 0)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        _lastEmittedHost = chord.SourceStart;

        // A chord(…) item names itself as a bare @chord on it would (owner's decision 2026-10-31):
        // its <harmony>, and the <frame> of a shape written with it, before its notes.
        // Spread in a << >> group, once, over its first (lowest) note.
        if (chord.ShowsName && !chord.Articulations.Any(a => a is MusicMarkSyntax { Name: "chord" })
            && (_spreadNote is not { } spreadAt || !ReferenceEquals(spreadAt.Item, chord.Green)
                || spreadAt.Note == Music.ShapeChords.Notes(chord, _partFrettedTuning ?? TuningType.Guitar,
                    _partTransposeSemitones - DiagramCapo, _keyFifths, DiagramCapo, _partFrettedTuning != null).MinBy(n => n.SoundingMidi))
            && LilySharp.Core.Music.ShapeChords.Words(chord) is { IsBare: false } itemWords)
            WriteHarmony(itemWords with { Problems = [], FromShapeItem = true, FromChordItem = true }, chord);

        var pitches = chord.Pitches.ToList();
        // diagram(SYMBOL SHAPE): the shape's strings on the part's tuning (Music.ShapeChords —
        // the page's reading), each with its <technical><string>. No usable shape: a rest-
        // shaped silence keeps the time (the page's spacer, LYS1040).
        var shapeNotes = chord.IsShapeChord ? ShapeNotesOf(chord) : [];
        if (chord.IsShapeChord && shapeNotes.IsEmpty)
        {
            var spacerDuration = GetDuration(chord.Duration);
            var (spacerType, spacerDots) = GetNoteType(spacerDuration);
            _lastPitchedNote = null;
            _lastEmittedNotes.Clear();
            _currentMeasure.Notes.Add(new MusicXmlNote
            {
                IsRest = true,
                Duration = FractionToTicks(spacerDuration),
                Type = spacerType,
                Dots = spacerDots,
            });
            MaybeClosePickup(spacerDuration);
            return;
        }
        if (pitches.Count == 0 && !chord.Degrees.Any() && !chord.IsShapeChord && !chord.DrumNames.Any())
        {
            // An EMPTY chord emits no note of its own, so nothing downstream will read
            // its post-events — but a marker written on it still belongs to the music
            // before it (<>) closes the slur that opened two notes back).
            foreach (var postEvent in chord.Articulations)
                ApplyMarkerToLastEmitted(postEvent);
            // …and what stands at a moment stands at this one: a dynamic, a hairpin's end, words,
            // a pedal, an octave line — the documented way to mark a phrase call
            // (`<>@f@text("tutti") lick`). Until 2026-11-14 the document had none of them
            // (grammar evaluation 4, Lab sessions/p1226/md/eval4/bigband r-14).
            _markedNoteLength = 0;
            foreach (var postEvent in chord.Articulations)
            {
                if (postEvent is DynamicSyntax dynamic)
                    HandleDynamicText(dynamic.DynamicToken.Text, dynamic.SourceStart, dynamic.IsSubito, dynamic.ForcedAbove, dynamic.IsEditorial);
                else if (WriteTextSpan(postEvent))
                    continue;
                else if (postEvent is MusicMarkSyntax mark)
                    ProcessDirectionMark(mark);
                else if (postEvent is ArticulationSyntax { Type: ArticulationType.None } named)
                    ProcessDirectionName(named.NameToken.Text);
                // A script stands at this moment too: on the note that begins it, as the page
                // draws it (ProcessArticulations takes it), or — nothing following in the block
                // — a fermata over the bar line it ends on (FlushHeldScripts).
                else if (postEvent is ArticulationSyntax script)
                {
                    if (!_heldScripts.TryGetValue(_currentPartName ?? "", out var held))
                        _heldScripts[_currentPartName ?? ""] = held = (new List<ArticulationSyntax>(), null);
                    held.Scripts.Add(script);
                    _heldScripts[_currentPartName ?? ""] = held with { Bar = _currentMeasure };
                }
            }
            return;
        }
        var resolved = new List<(string Step, int Alter, int Octave, int Quarter, bool Struck)>();

        var duration = GetDuration(chord.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);

        // Emit pending dynamic as direction before the chord
        EmitPendingDynamic();

        // The first member is the ROOT, read as a single note; where it SOUNDS is the
        // chord's ANCHOR, and every other member STACKS above the anchor — the same
        // octave placement as a scale degree, so the chord's pitches are independent of
        // the written order (<c e g> == <c 3 5> == <c g e>). A later member's own '/,
        // marks are LOCAL to that one note; the root's move the anchor (session 914). A
        // deliberate Lily# divergence from LilyPond, matching MidiExporter and
        // MeasureCollector.
        // Octave marks after the closing '>' (<1 3 5>' / <c e g>,,) shift the whole
        // chord; folding it into firstOctave flows through every stacked/degree member,
        // matching MidiExporter and MeasureCollector. extraOctave is the enclosing
        // arpeggio's group shift when this chord is its root.
        int chordOctave = chord.ChordOctaveOffset + extraOctave;
        // THE CHORD WRITES THE FRAME (user decision, 2026-09-27): the note after the chord
        // is relative to its ANCHOR — MeasureCollector.CreateChordItem's frame update. The
        // incoming frame is kept for a chord that anchors nothing and for absolute mode.
        int frameStepIn = _currentStep, frameOctaveIn = _currentOctave;

        int firstStep = _currentStep, firstOctave = _currentOctave;
        var (tupletActual, tupletNormal) = CurrentTupletRatio();

        // String numbers OUTSIDE the brackets (<e dis'>\5\4) pair with the members in
        // written order: a member's own \N wins, each member without one takes the next
        // outside one, and the last outside one repeats once the list is exhausted —
        // the collector's rule (CreateChordItem), so <e dis'>\5\4 == <e\5 dis'\4>.
        // LILYPOND-REF: lily/articulations.cc:38-80 articulation_list — per note
        //   event, the note's own articulation wins; else articulation_events[j],
        //   j advancing only while more remain.
        List<int>? chordStrings = null;
        foreach (var a in chord.Articulations)
            if (a is StringNumberAnnotationSyntax sn)
                (chordStrings ??= new()).Add(sn.StringNumber);
        int nextChordString = 0;
        var tiedXmlNotes = new List<MusicXmlNote>();

        bool isFirst = true;
        // The chord's own marks ride its first held member: a struck one written first is moved
        // after the held ones below (the reader's clock moves by a chord's first note), and its
        // marks went with it onto a <chord/> note until session 1330 (`<g'@struck c'' e''>2.@accent`).
        var marksHost = pitches.FirstOrDefault(p => !Music.StruckNotes.IsStruck(p)) ?? pitches.FirstOrDefault();
        // The arpeggio is every member's, so it is known before the first.
        // (A cross-staff spelling is WriteCrossArpeggio's, once the members stand.)
        if (marksHost != null)
        {
            if (WritesOwnWavyLine(chord.Articulations))
                _chordArpeggio = "arpeggiate";
            else if (chord.Articulations.Any(a2 => a2 is MusicMarkSyntax mm
                         && Semantics.AnnotationValues.ArpeggioWords(mm) is { Bracket: true, Cross: false }))
                _chordArpeggio = "non-arpeggiate";
        }
        foreach (var pitch in pitches)
        {
            var (step, alter, targetOctave) = ResolveChordMemberPitch(
                pitch, isFirst, chordOctave, ref firstStep, ref firstOctave);
            resolved.Add((step, alter, targetOctave, pitch.QuarterOffset, Music.StruckNotes.IsStruck(pitch)));

            var xmlNote = new MusicXmlNote
            {
                Step = step,
                // A member's quarter tone, as a note's (found 2026-11-14: <cih' eeh'> went out as C and E).
                Alter = pitch.QuarterOffset == 0 ? alter : alter + 0.5 * pitch.QuarterOffset,
                AccidentalName = QuarterToneAccidentalName(alter, pitch.QuarterOffset),
                Octave = targetOctave,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                IsChord = !isFirst,
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal,
                // MusicXML parenthesizes a HEAD, not a chord: a whole chord's one pair
                // (ChordItem.Parenthesized) is each member's here.
                NoteheadParentheses = WritesParenthesize(chord.Articulations) || WritesParenthesize(pitch.Articulations),
                // A member's own head style, else the chord's (found 2026-11-13: neither was
                // written — `<c f@notehead(diamond)>`, a harmonic's touched note, lost its diamond).
                // …and the touched member of an artificial harmonic, `<c' f'@harmonic>`, is the
                // diamond (owner-approved 2026-11-13, grammar evaluation 3).
                Notehead = Music.Harmonics.IsTouchedMember(pitch) ? "diamond"
                    : NoteheadFromMarks(pitch.Articulations)
                        ?? NoteheadFromMarks(Semantics.ArticulationRuns.WithCovering(chord, chord.Articulations)),
            };

            // An artificial harmonic's two notes say which they are: the touched one
            // <harmonic><artificial/><touching-pitch/></harmonic>, the stopped one below it
            // <harmonic><artificial/><base-pitch/></harmonic> (Music.Harmonics.IsStoppedMember).
            if (Music.Harmonics.IsTouchedMember(pitch))
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("harmonic",
                    new System.Xml.Linq.XElement("artificial"), new System.Xml.Linq.XElement("touching-pitch")));
            else if (Music.Harmonics.IsStoppedMember(pitch))
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("harmonic",
                    new System.Xml.Linq.XElement("artificial"), new System.Xml.Linq.XElement("base-pitch")));

            // The member's own <technical> marks: its fingering, and its string number
            // (own, else paired from the outside list).
            int? memberString = null;
            foreach (var a in pitch.Articulations)
            {
                if (a is MusicMarkSyntax mm && Semantics.AnnotationValues.Finger(mm) is { } finger)
                    xmlNote.Technicals.Add(new System.Xml.Linq.XElement("fingering", finger));
                else if (a is StringNumberAnnotationSyntax own)
                    memberString ??= own.StringNumber;
            }
            if (memberString is null && chordStrings != null)
            {
                memberString = chordStrings[nextChordString];
                if (nextChordString + 1 < chordStrings.Count)
                    nextChordString++;
            }
            if (memberString is { } memberStringNumber)
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", memberStringNumber));
            // A member-level half-tie ties its own head (LP `<d\laissezVibrer g>`); the
            // chord-level one is written on every member below.
            ApplyHalfTies(pitch.Articulations, xmlNote);
            // A member's own script (`<e''@accent g''>4`), on that member's <note>, as the page draws
            // it on that head and a grace chord's member writes it (ProcessGraceScripts). Until
            // session 1347 a full-size chord's member wrote none (Lab sessions/p1347/grace g6).
            // Read as a chord member's (IsChord): the empty chord's scripts are the host's, below.
            var memberScripts = pitch.Articulations.Where(Semantics.GraceBodySupport.IsCarriedScript).ToList();
            if (memberScripts.Count > 0)
            {
                bool wasChord = xmlNote.IsChord;
                var (frameSpec, markedLength) = (_noteFrameSpec, _markedNoteLength);
                xmlNote.IsChord = true;
                ProcessArticulations(memberScripts, xmlNote, host: chord.SourceStart);
                xmlNote.IsChord = wasChord;
                (_noteFrameSpec, _markedNoteLength) = (frameSpec, markedLength);
            }
            // A slur mark written on this member (<c e( g>) is this note's <slur>, as the page
            // binds it to this head; the chord-level list below skips it.
            foreach (var (member, mark) in chord.MemberSlurs)
                if (member.SourceStart == pitch.SourceStart)
                {
                    if (mark.IsOpen)
                        xmlNote.SlurStart = !RefusedSlur(chord.SourceStart, close: false);
                    else
                        xmlNote.SlurStop = !RefusedSlur(chord.SourceStart, close: true);
                }
            if (chord.HasTiedMembers && chord.TiedMembers.Any(m => m.SourceStart == pitch.SourceStart))
                tiedXmlNotes.Add(xmlNote);

            // Add articulations + tie pairing only on the first note of the chord — its first
            // held one, which is the chord's first <note> once a struck one is moved behind.
            if (ReferenceEquals(pitch, marksHost))
            {
                bool wasChord = xmlNote.IsChord;
                xmlNote.IsChord = false;
                WriteStemTremolo(chord.Tremolo, xmlNote);
                // The outside string numbers were paired above, member by member.
                var memberMarks = chord.MemberSlurs.Select(ms => ms.Mark.SourceStart).ToHashSet();
                ProcessArticulations(
                    Semantics.ArticulationRuns.WithCovering(chord, chord.Articulations.Where(a => a is not StringNumberAnnotationSyntax
                        && !(a is SlurSyntax s && memberMarks.Contains(s.SourceStart)))), xmlNote,
                    host: chord.SourceStart);
                xmlNote.IsChord = wasChord;
            }
            isFirst = false;

            // Arpeggio marks: <arpeggiate> on EVERY member; the bracket form
            // puts <non-arpeggiate> on the two OUTER members only. A struck member is outside
            // the roll (Calamo request 32, ArpeggioEngraver.HeldSpan): it carries neither.
            if (_chordArpeggio == "arpeggiate" && !Music.StruckNotes.IsStruck(pitch))
                xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                    new System.Xml.Linq.XAttribute("number", 1)));

            // A STRUCK member (`<c e g@struck>2`, Music.StruckNotes; owner's decision 2026-11-19,
            // Calamo request 31): a sounding note of the cue size and a quarter's head, as long
            // as it sounds — never a <cue/>, which is silent.
            if (Music.StruckNotes.IsStruck(pitch))
                Strike(xmlNote, durationTicks);

            _currentMeasure.Notes.Add(xmlNote);
            _chordMembers.Add(xmlNote);
        }
        // …and it stands after the held members: a chord's first note is the one the reader's
        // clock moves by, and the others may be shorter, not longer.
        if (_chordMembers.Count > 1 && _chordMembers[0].IsStruck)
        {
            int at = _currentMeasure.Notes.Count - _chordMembers.Count;
            var ordered = _chordMembers.Where(n => !n.IsStruck).Concat(_chordMembers.Where(n => n.IsStruck)).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].IsChord = i > 0;
                _currentMeasure.Notes[at + i] = ordered[i];
                _chordMembers[i] = ordered[i];
            }
        }

        // diagram(SYMBOL SHAPE): lowest sounding first, each note's string in <technical>.
        foreach (var sn in Music.ShapeChords.Ascending(shapeNotes))
        {
            var (sstep, salter, soctave) = ApplyWrittenTransforms(sn.Step, sn.Alter, sn.Octave);
            string stepName = "CDEFGAB"[sstep].ToString();
            resolved.Add((stepName, salter, soctave, 0, false));
            var xmlNote = new MusicXmlNote
            {
                Step = stepName,
                Alter = salter,
                Octave = soctave,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                IsChord = !isFirst,
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal
            };
            if (sn.StringNumber > 0)
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", sn.StringNumber));
            if (isFirst)
            {
                if (WritesOwnWavyLine(chord.Articulations))
                    _chordArpeggio = "arpeggiate";
                else if (chord.Articulations.Any(a2 => a2 is MusicMarkSyntax mm
                             && Semantics.AnnotationValues.ArpeggioWords(mm) is { Bracket: true, Cross: false }))
                    _chordArpeggio = "non-arpeggiate";
                // Every note carries its own string: an outside \N has nothing left to pair with.
                ProcessArticulations(Semantics.ArticulationRuns.WithCovering(chord,
                    chord.Articulations.Where(a => a is not StringNumberAnnotationSyntax)), xmlNote);
                isFirst = false;
            }
            if (_chordArpeggio == "arpeggiate")
                xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                    new System.Xml.Linq.XAttribute("number", 1)));
            _currentMeasure.Notes.Add(xmlNote);
            _chordMembers.Add(xmlNote);
        }

        // Omitted root (<1 3 5> / <3 5>): anchor the degrees on the key's tonic
        // (degree 1 = tonic), resolved relatively like a written root.
        if (pitches.Count == 0 && chord.Degrees.Any())
        {
            int tonicStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
            firstOctave = RelativeOctave.Resolve(_currentStep, _currentOctave, tonicStep, 0) + chordOctave;
            firstStep = tonicStep;
            _currentStep = tonicStep;
            _currentOctave = firstOctave;
        }

        // Scale-degree members (<d 3 5 7,>): stack on the root by diatonic steps in
        // the (written) key, then apply the part transpose like any pitch. When the
        // root is omitted the FIRST degree is the chord's onset (no <chord/>).
        bool needsOnset = pitches.Count == 0;
        foreach (var degree in chord.Degrees)
        {
            var (dstep, dalter, doctave) = ChordDegrees.Resolve(
                firstStep, firstOctave, degree.Number, degree.Alteration,
                degree.OctaveOffset, _keyFifths);
            (dstep, dalter, doctave) = ApplyWrittenTransforms(dstep, dalter, doctave);
            resolved.Add(("CDEFGAB"[dstep].ToString(), dalter, doctave, 0, false));
            var xmlNote = new MusicXmlNote
            {
                Step = "CDEFGAB"[dstep].ToString(),
                Alter = dalter,
                Octave = doctave,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                IsChord = !needsOnset,
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal,
            };
            if (_chordArpeggio == "arpeggiate")
                xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                    new System.Xml.Linq.XAttribute("number", 1)));
            _currentMeasure.Notes.Add(xmlNote);
            _chordMembers.Add(xmlNote);
            needsOnset = false;
        }

        // Drum members (<bd hh>, <hh sn@parenthesize>): unpitched notes, placed and headed as
        // ProcessDrumNote writes a lone drum. Until 2026-10-11 a chord of drums alone counted as
        // EMPTY here — no note and no time, so every bar holding one came out short — and a
        // mixed chord lost its drums. The chord's own marks ride its first note when no pitch
        // took them.
        bool chordMarksTaken = pitches.Count > 0;
        foreach (var drum in chord.DrumNames)
        {
            var xmlNote = DrumChordMember(drum, durationTicks, type, dots, !needsOnset,
                tupletActual, tupletNormal, WritesParenthesize(chord.Articulations));
            if (!chordMarksTaken)
            {
                ProcessArticulations(
                    Semantics.ArticulationRuns.WithCovering(chord, chord.Articulations.Where(a => a is not StringNumberAnnotationSyntax)), xmlNote, host: chord.SourceStart);
                chordMarksTaken = true;
            }
            ProcessArticulations(drum.Articulations, xmlNote, host: drum.SourceStart);
            _currentMeasure.Notes.Add(xmlNote);
            _chordMembers.Add(xmlNote);
            needsOnset = false;
        }

        var rolled = Rolled(_chordMembers);
        WriteCrossArpeggio(chord, rolled);
        StampArpeggioDirection(chord, rolled);
        // (A chord of one member has both ends on it, as a single note has — AddBracketEnds.)
        if (_chordArpeggio == "non-arpeggiate" && rolled.Count >= 1)
            AddBracketEnds(rolled[0], rolled[^1], 1);
        _resolvedChordXmlNotes[chord] = resolved;

        // A chord-level half-tie ties EVERY head (the page's SemiTiesOf); ProcessArticulations
        // wrote it on the first member only.
        foreach (var member in _chordMembers)
            ApplyHalfTies(chord.Articulations, member);

        // Ties apply to EVERY member of the chord: <c e g>~ <c e g> ties all
        // voices, so tagging only the first note (the old behavior) dropped the
        // rest. Pair the stop from a preceding tie across all members too.
        CloseTies(_chordMembers);
        // ...unless the ties are written on members (<c f d~>), which are those notes' alone.
        if (chord.HasTiedMembers)
            OpenTies(tiedXmlNotes);
        else if (chord.Articulations.OfType<TieSyntax>().Any())
            OpenTies(_chordMembers);

        // Remember this chord's members so a following standalone '~' node ties
        // all of them (a chord tie), not just the last member.
        _lastEmittedNotes.Clear();
        _lastEmittedNotes.AddRange(_chordMembers);

        _chordArpeggio = null;
        _chordMembers.Clear();

        // The next note is relative to the chord's ANCHOR (the root's bare letter or the
        // tonic, plus the whole-chord marks); a chord that anchors nothing, and absolute
        // mode, hand the incoming frame on shifted by the marks.
        bool anchored = !_octaveAbsolute && (pitches.Count > 0 || chord.Degrees.Any());
        _currentStep = anchored ? firstStep : frameStepIn;
        _currentOctave = anchored ? firstOctave : frameOctaveIn + chordOctave;
        // A chord from a shape hands on its lowest sounding note, as written (the page's rule).
        if (Music.ShapeChords.Lowest(shapeNotes) is { } low && !_octaveAbsolute)
        {
            _currentStep = low.Step;
            _currentOctave = low.Octave;
        }
        MaybeClosePickup(duration);
    }

    /// <summary>A STRUCK member (<c>&lt;c e g@struck&gt;2</c>, Music.StruckNotes; owner's decision
    /// 2026-11-19, Calamo request 31): a sounding note of the cue size and a quarter's head, as long
    /// as it sounds — never a &lt;cue/&gt;, which is silent. The chord, a <c>q</c> and a bare
    /// duration repeating it write it alike.</summary>
    private void Strike(MusicXmlNote xmlNote, int durationTicks)
    {
        xmlNote.IsStruck = true;
        xmlNote.Duration = Math.Min(durationTicks, _divisions);
        if (durationTicks >= _divisions)
            (xmlNote.Type, xmlNote.ActualNotes, xmlNote.NormalNotes) = ("quarter", null, null);
        xmlNote.Dots = 0;
    }

    /// <summary>The members a chord's arpeggio covers: the held ones, a struck member being struck
    /// with the chord and let go, outside the roll (Calamo request 32; the page's
    /// ArpeggioEngraver.HeldSpan). The held stand first and keep their written order, so a
    /// bracket's ends are this list's first and last.</summary>
    private static List<MusicXmlNote> Rolled(List<MusicXmlNote> members)
        => members.Any(static n => n.IsStruck) && members.Any(static n => !n.IsStruck)
            ? members.Where(static n => !n.IsStruck).ToList()
            : members;

    /// <summary>A repeated chord's members with the struck ones behind the held, as the chord's own
    /// &lt;note&gt;s stand (ProcessChord): the first note is the one the reader's clock moves by, and
    /// it carries the repetition's marks.</summary>
    private static IEnumerable<(string Step, int Alter, int Octave, int Quarter, bool Struck)> HeldFirst(
        List<(string Step, int Alter, int Octave, int Quarter, bool Struck)> members)
        => members.Any(static m => m.Struck) && members.Any(static m => !m.Struck)
            ? members.Where(static m => !m.Struck).Concat(members.Where(static m => m.Struck))
            : members;

    /// <summary>A <c>q</c> chord repetition: the ORIGINAL chord's written notes at
    /// the repetition's own duration, with the repetition's own post-events. The
    /// octave frame is NOT touched — LP expands q after \relative resolution. A
    /// bad repetition (no chord before it) emits a rest of the written duration
    /// so the measure stays honest; the validator reports it.</summary>
    /// <remarks>LILYPOND-REF: scm/music-functions.scm:854-946 copy-repeat-chord + expand-repeat-chords!</remarks>
    private void ProcessChordRepetition(ChordRepetitionSyntax rep)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        _lastEmittedHost = rep.SourceStart;

        var duration = GetDuration(rep.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = GetNoteType(duration);

        if (ChordRepetitions.OriginalOf(rep) is not { } original
            || !_resolvedChordXmlNotes.TryGetValue(original, out var members)
            || members.Count == 0)
        {
            _lastPitchedNote = null;
            _lastEmittedNotes.Clear();
            _currentMeasure.Notes.Add(new MusicXmlNote
            {
                IsRest = true,
                Duration = durationTicks,
                Type = type,
                Dots = dots
            });
            MaybeClosePickup(duration);
            return;
        }

        EmitPendingDynamic();
        var (tupletActual, tupletNormal) = CurrentTupletRatio();
        // q' repeats the chord an octave up, accumulated along the q chain. MusicXML
        // spells the octave as a number, so the displacement is simply added to it —
        // the step and the alter do not move, which is why the spelling is preserved.
        int displacement = ChordRepetitions.DisplacementOf(rep);
        bool isFirst = true;
        foreach (var m in HeldFirst(members))
        {
            var xmlNote = new MusicXmlNote
            {
                Step = m.Step,
                Alter = m.Quarter == 0 ? m.Alter : m.Alter + 0.5 * m.Quarter,
                        AccidentalName = QuarterToneAccidentalName(m.Alter, m.Quarter),
                Octave = m.Octave + displacement,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
                IsChord = !isFirst,
                ActualNotes = tupletActual,
                NormalNotes = tupletNormal
            };
            if (m.Struck)
                Strike(xmlNote, durationTicks);
            if (isFirst)
            {
                // The repetition's OWN post-events only — LP copies note events,
                // not the original's articulations.
                ProcessArticulations(Semantics.ArticulationRuns.WithCovering(rep, rep.Articulations), xmlNote, host: rep.SourceStart);
                isFirst = false;
            }
            _currentMeasure.Notes.Add(xmlNote);
            _chordMembers.Add(xmlNote);
        }

        var rolled = Rolled(_chordMembers);
        WriteCrossArpeggio(rep, rolled);
        StampArpeggioDirection(rep, rolled);
        CloseTies(_chordMembers);
        if (rep.Articulations.OfType<TieSyntax>().Any()) OpenTies(_chordMembers);

        _lastEmittedNotes.Clear();
        _lastEmittedNotes.AddRange(_chordMembers);
        _chordMembers.Clear();
        MaybeClosePickup(duration);
    }

    /// <summary>Written pitch identity — what a tie joins. Two notes are the same notehead
    /// when the step, the accidental and the octave agree; an unpitched member (a drum in a
    /// chord) is never the same as anything, so it cannot be tied.</summary>
    private static bool SameNotehead(MusicXmlNote a, MusicXmlNote b)
        => a.IsUnpitched || b.IsUnpitched
            // The one unpitched head that ties is the slash (ProcessSlashNote): two slashes
            // are the same head; a slash and a pitched B4 — the slash's display place — are
            // not, and a drum member never is.
            ? a.IsUnpitched && b.IsUnpitched && a.Notehead == "slash" && b.Notehead == "slash"
            : a.Step != null && b.Step != null && a.Step == b.Step && a.Octave == b.Octave
              && (int)System.Math.Round(a.Alter ?? 0) == (int)System.Math.Round(b.Alter ?? 0);

    /// <summary>Start a tie on every member of the onset just written.</summary>
    private void OpenTies(IReadOnlyList<MusicXmlNote> from)
    {
        // One @tie(dashed) on a chord is every member's (the mark was read onto the first).
        string? lineType = null;
        foreach (var n in from) lineType ??= n.TiedLineType;
        // A struck member is let go: nothing ties on from it (Music.StruckNotes).
        foreach (var n in from) { if (n.IsStruck) continue; n.TieStart = true; n.TiedLineType = lineType; _tieOpen.Add(n); }
        _tieToNextNote = true;
    }

    /// <summary>End the open ties on the onset now arriving, PAIRED BY PITCH.</summary>
    /// <remarks>
    /// ⚠️ A tie joins two noteheads of the same pitch, so `&lt;c f g c&gt;~ &lt;c e g c&gt;`
    /// sustains the c, g and c, ENDS the f and ATTACKS the e — the corpus states the rule in
    /// `test/feature-tour` (「一部不一致なら共通分のみ」) and the MIDI walk plays it. Marking
    /// every arriving member as a stop instead wrote `&lt;tie type="stop"/&gt;` on a note with
    /// no start to stop, which is not a MusicXML document any importer can read as intended.
    /// ⚠️ THE START IS RETRACTED, not just left unmatched: it was written one onset ago, when
    /// what followed was still unknown, and a start with no stop is the same broken pair seen
    /// from the other end.
    /// </remarks>
    private void CloseTies(IReadOnlyList<MusicXmlNote> arriving)
    {
        if (!_tieToNextNote) return;
        _tieToNextNote = false;
        foreach (var m in arriving)
        {
            if (m.IsStruck) continue; // a new attack, always
            int k = _tieOpen.FindIndex(n => SameNotehead(n, m));
            if (k < 0) continue;
            m.TieStop = true;
            _tieOpen.RemoveAt(k);
        }
        foreach (var n in _tieOpen) n.TieStart = false; // nothing continued it
        _tieOpen.Clear();
    }

    /// <summary>
    /// The rest half of <see cref="ProcessNote"/>, for <c>a4@rest</c>: the resolved pitch
    /// becomes display-step / display-octave inside the <c>&lt;rest&gt;</c>.
    /// </summary>
    /// <remarks>
    /// The state it clears is <see cref="ProcessRest"/>'s, for <see cref="ProcessRest"/>'s
    /// reason — a rest breaks a hammer-on/pull-off pair and cannot be tied, so a following
    /// <c>~</c> must not tie the note before it.
    /// </remarks>
    private void EmitPitchedRest(string step, int alter, int octave,
        int durationTicks, string? type, int dots, Fraction duration)
    {
        if (_currentMeasure == null) return;
        _lastPitchedNote = null;
        _lastEmittedNotes.Clear();

        var (tupletActual, tupletNormal) = CurrentTupletRatio();
        _currentMeasure.Notes.Add(new MusicXmlNote
        {
            IsRest = true,
            RestHasDisplayPitch = true,
            Step = step,
            Octave = octave,
            Duration = durationTicks,
            Type = type,
            Dots = dots,
            ActualNotes = tupletActual,
            NormalNotes = tupletNormal,
        });
        MaybeClosePickup(duration);
    }

    private void ProcessRest(RestSyntax rest)
    {
        if (_currentMeasure == null) return;
        _justAutoClosedPickup = false;
        // A rest breaks a hammer-on/pull-off pair (no note is held into it) and
        // cannot be tied, so a following '~' must not tie the pre-rest note.
        _lastPitchedNote = null;
        _lastEmittedNotes.Clear();

        // A bare `R` lasts its bar (Music.BarRest) and leaves the running duration alone. A bar
        // no single note value spells (5/4) writes no <type>, as a whole-measure rest may.
        bool bare = Music.BarRest.IsBare(rest);
        var duration = bare ? _bars.BarLength : GetDuration(rest.Duration);
        int durationTicks = FractionToTicks(duration);
        var (type, dots) = bare && Music.BarRest.Shape(duration).Scale != 1
            ? ((string?)null, 0) : GetNoteType(duration);
        int bars = rest.MeasureCount;
        // `R4*5` in 5/4 is one whole-measure rest, `R4*40` eight (BarRest.WholeBars) — as the
        // page lays the run out; not whole bars, it stays N rests of its value.
        if (bars > 1 && !bare && rest.RestText == "R" && !_bars.SenzaMisura
            && Music.BarRest.WholeBars(duration, bars, _bars.BarLength) is int wholeBars)
        {
            bars = wholeBars;
            duration = _bars.BarLength;
            durationTicks = FractionToTicks(duration);
            (type, dots) = Music.BarRest.Shape(duration).Scale != 1 ? ((string?)null, 0) : GetNoteType(duration);
        }
        // A rest inside a tuplet plays its share like a note (the pitched rest above stamps
        // the same): without the ratio a reader sees a plain eighth where a triplet eighth
        // stands, and a bracket opening on the rest has no ratio to open with.
        var (tupletActual, tupletNormal) = CurrentTupletRatio();

        var xmlNote = new MusicXmlNote
        {
            IsRest = true,
            Duration = durationTicks,
            Type = type,
            Dots = dots,
            ActualNotes = tupletActual,
            NormalNotes = tupletNormal,
            // `R1*N` is N whole-measure rests (<rest measure="yes"/>), one a bar; a plain
            // `r1` is a rest at beat one, and the two are told apart by every reader.
            // `R1` alone is a whole-measure rest as well — it was written as `r1` until
            // 2026-09-30, so it came back from an import as one.
            IsMeasureRest = rest.RestText == "R",
            // A spacer holds its time and prints nothing: MusicXML has no spacer, so it is a
            // rest that is not printed. Until 2026-09-29 (HANDOFF §1.1 第662 ⑷) it was an
            // ordinary <rest/> — a rest drawn where the page draws nothing.
            PrintObject = rest.RestText != "s",
        };

        // The rest's post-events are read by the reader every note's are, so `r2@fermata`,
        // `R1*4@p`, `r1@chord(C x32010)` and `s1@chord(G)` all reach the document: the
        // <harmony> (with its <frame>) stands before the rest, at its moment (the page draws
        // it there since 2026-09-28 — owner's decision: a chord symbol belongs to the beat);
        // the fermata is the rest's <notations>; the dynamic a <direction> at its onset.
        // ⚠️ Until 2026-09-29 only the chord family was read here (第662 ⑷): the fermata and
        // the dynamic on a rest were dropped in silence while the page drew them.
        ProcessArticulations(rest.Articulations, xmlNote);

        _currentMeasure.Notes.Add(xmlNote);
        MaybeClosePickup(duration);
        if (bars <= 1)
            return;

        // LILYPOND-REF: lily/parser.yy:3117-3120 MULTI_MEASURE_REST — R<dur>*N is ONE event
        // spanning N measures. MusicXML says the same with <measure-style><multiple-rest>N
        // on the first of the N measures, and a whole-measure rest in each; the reader
        // (MeasureCollector.MusicWalk's RestSyntax arm) expands the same N. Until 2026-09-29
        // this arm wrote ONE rest for the N bars — a 17-bar part came out 13 (第662 ⑷) — and
        // the bar count no longer matched the page, the MIDI or the LilyPond twin.
        // The measures between the copies are closed here: the written bar line that
        // follows the rest closes only the LAST of them (the BarlineSyntax arm).
        if (_currentPart == null || _currentMeasure == null)
            return;
        var first = _currentMeasure.Notes.Count > 0 && _currentMeasure.Notes[^1] == xmlNote
            ? _currentMeasure
            : _currentPart.Measures.Count > 0 ? _currentPart.Measures[^1] : null;
        // One <multiple-rest> run cannot hold a meter change: where another part's `time`
        // lands inside the rest (StartNewMeasure writes it on that bar), the run ends before
        // it and a new one starts there — `R*8` with a 3/4 at its fourth bar is 3 + 5. Until
        // 2026-11-14 the first bar said 8 and a reader hid the change inside the rest.
        var runFirst = first;
        int runBars = 1;
        void CloseRun()
        {
            // A mid-piece measure carries no <attributes> unless something changed; the
            // multiple-rest is such a change, and a change block repeats no <divisions>.
            // A run of one bar is a bar's rest, not a multiple rest.
            if (runFirst == null || runBars < 2)
                return;
            runFirst.Attributes ??= new MusicXmlAttributes { Divisions = null };
            runFirst.Attributes.MultipleRest = runBars;
        }
        // The bars after a bare `R*N`'s first are whole bars of the meter, a pickup's or not.
        var meter = _bars.MeterLength;
        if (bare && duration != meter)
        {
            duration = meter;
            durationTicks = FractionToTicks(duration);
            (type, dots) = Music.BarRest.Shape(duration).Scale != 1 ? ((string?)null, 0) : GetNoteType(duration);
        }
        for (int i = 1; i < bars; i++)
        {
            if (_currentMeasure.Notes.Count > 0)
            {
                _currentPart.Measures.Add(_currentMeasure);
                StartNewMeasure();
                if (_currentMeasure!.Attributes is { } opened && (opened.TimeBeats.HasValue || opened.TimeSenzaMisura))
                {
                    CloseRun();
                    runFirst = _currentMeasure;
                    runBars = 0;
                }
            }
            runBars++;
            // …and of the meter THERE: StartNewMeasure has applied a `time` another part writes
            // at this bar (the score's meter), and the bar's rest lasts the new bar — it kept
            // the first bar's duration under a 7/8 or a 3/4 until 2026-11-14 (grammar evaluation 4).
            if (bare && !_bars.SenzaMisura && _bars.MeterLength != duration)
            {
                duration = _bars.MeterLength;
                durationTicks = FractionToTicks(duration);
                (type, dots) = Music.BarRest.Shape(duration).Scale != 1 ? ((string?)null, 0) : GetNoteType(duration);
            }
            _currentMeasure!.Notes.Add(new MusicXmlNote
            {
                IsRest = true,
                IsMeasureRest = true,
                PrintObject = xmlNote.PrintObject,
                Duration = durationTicks,
                Type = type,
                Dots = dots,
            });
            MaybeClosePickup(duration);
        }
        CloseRun();
    }

    /// <summary>The chord symbol and the figured bass a grace note or chord carries (session 964;
    /// GraceBodySupport.IsCarriedChordName / IsCarriedFiguredBass), written through the same
    /// reader a full-size note's are (<see cref="ProcessDirectionMark"/>) — a <c>&lt;harmony&gt;</c>
    /// and a <c>&lt;figured-bass&gt;</c> stand before their note, a grace's as any.</summary>
    private void EmitGraceDirectionMarks(IEnumerable<SyntaxNode> annotations)
    {
        foreach (var annotation in annotations)
            if (annotation is MusicMarkSyntax mark
                && (Semantics.GraceBodySupport.IsCarriedChordName(mark)
                    || Semantics.GraceBodySupport.IsCarriedFiguredBass(mark)))
                ProcessDirectionMark(mark);
        // The other <direction>s a grace column carries on the page (session 1235) — the
        // level, the hairpin's start, the text, and the spans that start or end on it (pedal,
        // ottava, a text spanner) — through the reader a full-size note's go through, before
        // the grace <note> they stand on. They write nothing on a note, so the note handed
        // over is nobody's; a grace takes no time, so a span's end is at the grace itself.
        // Until then the grace wrote none of them, and a span STARTED on a grace left its stop
        // alone in the file: `grace { d''16@sustain } e''4 f''@!sustain` was a <pedal
        // type="stop"/> with no start.
        ProcessArticulations(annotations.Where(annotation =>
            Semantics.GraceBodySupport.IsCarriedDynamic(annotation)
            || Semantics.GraceBodySupport.IsCarriedHairpinStart(annotation)
            || Semantics.GraceBodySupport.IsCarriedText(annotation)
            || Semantics.GraceBodySupport.IsCarriedTextSpan(annotation)
            || Semantics.GraceBodySupport.IsCarriedPedal(annotation)
            || Semantics.GraceBodySupport.IsCarriedOttava(annotation)), new MusicXmlNote { IsGrace = true });
    }

    /// <summary>The marks a grace note, chord or rest carries on its own column on the page —
    /// the scripts (the stem-side articulations, the fermata, the ornaments, the bowing marks:
    /// GraceBodySupport.IsCarriedScript), the thumb (IsCarriedThumb) and the gestures (scoop,
    /// plop, fall, doit, the bend-up: IsCarriedGesture / IsCarriedBendAfter) — written through
    /// the reader a full-size note's are (<see cref="ProcessArticulations"/>), so a grace
    /// <c>&lt;note&gt;</c> spells each as any note does. A mark the page drops in grace time
    /// (LYS4020 — <c>@trill(sharp)</c>, say) is not handed over and stays unwritten.</summary>
    /// <remarks>
    /// Until 2026-11-14 a grace <c>&lt;note&gt;</c> carried none of them (leftover of session
    /// 1227); then the four jazz gestures alone, through a second spelling of the
    /// <c>&lt;articulations&gt;</c> arm, while the page drew a grace's staccato, accent, fermata
    /// and trill and the XML had none (session 1232).
    /// </remarks>
    private void ProcessGraceScripts(IEnumerable<SyntaxNode> annotations, MusicXmlNote xmlNote, bool spacer = false)
    {
        // The scripts an empty chord before this grace wrote are its own: the grace begins at the
        // empty chord's moment, and the page (and LilyPond) draw them on its column. Until session
        // 1329 the main note after the grace took them here (ProcessArticulations passes graces
        // by), while the page drew `c''2 <>@accent grace { e''16 } d''2`'s accent on the e''
        // (Lab sessions/p1329/g s2).
        // (A grace spacer takes none, as a full one: owner's decision 2026-11-20.)
        if (!xmlNote.IsChord && !spacer && _heldScripts.Remove(_currentPartName ?? "", out var held))
            annotations = held.Scripts.Cast<SyntaxNode>().Concat(annotations).ToList();
        ProcessArticulations(annotations.Where(annotation =>
            Semantics.GraceBodySupport.IsCarriedScript(annotation)
            || Semantics.GraceBodySupport.IsCarriedThumb(annotation)
            || Semantics.GraceBodySupport.IsCarriedGesture(annotation)
            || Semantics.GraceBodySupport.IsCarriedBendAfter(annotation)
            // The other engravers' marks the page draws off a grace column (session 1235): the
            // level, the hairpin's start, the text, the digit, the letters, the half-tie, and the
            // spans that start or end on it.
            || Semantics.GraceBodySupport.IsCarriedFingering(annotation)
            || Semantics.GraceBodySupport.IsCarriedTabTechnique(annotation)
            || Semantics.GraceBodySupport.IsCarriedSemiTie(annotation)
            || Semantics.GraceBodySupport.IsCarriedPhrasingSlur(annotation)
            // The trill spanner's start or end is the note's own <wavy-line> (session 1236).
            || Semantics.GraceBodySupport.IsCarriedTrillSpan(annotation)
            // The breathing sign and the caesura stand after the grace that writes them, in
            // the run or at its end (CarriedBreath / InnerBreaths); a grace rest's is not drawn.
            || (!xmlNote.IsRest && annotation is ArticulationSyntax
                { Type: ArticulationType.Breath or ArticulationType.Caesura })), xmlNote);
    }

    /// <summary>
    /// Writes the grace notes of a <c>grace { … }</c> body.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE BODY IS READ THROUGH THE STATEMENT THE PAGE READS
    /// (<see cref="Semantics.GraceBodySupport"/>), so a phrase named in a grace body is
    /// expanded here exactly as <c>MeasureCollector.CollectGraceNotes</c> expands it. This
    /// walk used to take <c>grace.Body.Items</c> itself: MEASURED 2026-08-30 (session 301,
    /// scratch/p301/ab) <c>grace { G } c'4 c'2.</c> wrote NO <c>&lt;grace/&gt;</c> element at
    /// all where the inline spelling wrote two, on a page that engraves the two.
    /// <para>
    /// ⚠️ THE GRACE GROUP HAS ITS OWN DURATION MEMORY, opening at an EIGHTH. That is the
    /// LAYOUT's rule and it is read from there (<c>CollectGraceNotes</c>'
    /// <c>graceDefaultDuration</c>; LilyPond has no grace-specific default at all). This
    /// walker used to share <see cref="_defaultDuration"/> with the main stream, which made
    /// it the FOURTH answer to a question 2026-08-01 declared to have one home — MEASURED:
    /// <c>grace { c' } d'4</c> wrote <c>&lt;type&gt;quarter&lt;/type&gt;</c> where the page,
    /// the MIDI and the <c>.ly</c> twin all say an eighth. The main stream's memory is now
    /// left alone, the way the other three readers leave it alone.
    /// </para>
    /// </remarks>
    private void ProcessGraceNotes(GraceExpressionSyntax grace)
    {
        if (_currentMeasure == null) return;
        // An afterGrace with no main note is engraved nowhere (GraceBodyValidator says so).
        if (grace.IsAfterGrace && !Semantics.GraceBodySupport.AfterGraceHasMain(grace)) return;

        bool isAcciaccatura = grace.IsAcciaccatura;
        // An afterGrace takes the last quarter of the note before it — MusicXML's own words for it.
        int? stealPrevious = grace.IsAfterGrace ? 25 : null;
        // The grace group's own memory. Written duration threads WITHIN the group and the
        // main stream's is untouched, so `grace { d16 e } c4` leaves the c a quarter.
        Fraction graceDuration = Fraction.Eighth;
        // ⚠️ THIS WALKER'S MAIN STREAM HAS NO SUCH BUDGET either — see the same remark on
        // MidiExporter.ProcessGrace. MEASURED 2026-08-30 (scratch/p301/budget): on a doubling
        // phrase DAG the page truncates at the budget and says so (LYS1033) while this
        // exporter writes all 1,048,576 <note> elements, 192 MB, from 26 lines of source —
        // by decision (2026-09-08) the budget is the page's alone, and LYS1033 names this.
        int expansionBudget = Svg.Collector.MeasureCollector.DefaultExpansionBudgetCap;
        // What a phrase reference borrows and must give back — only what THIS reader reads.
        // ⚠️ ALLOCATED ONLY IF A REFERENCE IS ACTUALLY WRITTEN: a grace body naming a phrase
        // is rare (2 books in the whole 1754-book sweep) and this runs once per grace.
        Stack<((int step, int alt, int oct)? Transpose, int Anchor,
            int? AnchorStep, int Offset, (int Step, int Octave)? ShapeAnchor)>? phraseFrames = null;
        // The one slur a grace group carries: a `(` on its LAST element, closed on the main
        // note (`grace { d16( } e4)`) — the page engraves no other (LYS4020). A `(` followed
        // by another grace element is not that slur, so the next element clears it. Until
        // 2026-09-30 the `(` was not read here at all: the XML carried the main note's stop
        // with no start, and the import came back with a stray `)`.
        MusicXmlNote? lastGrace = null, graceSlurOn = null;

        foreach (var (item, _) in Semantics.GraceBodySupport.BodyElements(
                     grace,
                     name => _variables.TryGetValue(name, out var body) ? body : null,
                     () => expansionBudget-- > 0))
        {
            switch (item)
            {
                // The same fresh frame the main stream's reference opens (ProcessNode's
                // VariableReferenceSyntax arm), armed off the MARKER: the expander has
                // already read the octave marks and the anchor, and reading them a second
                // time here is how the two walks would drift apart.
                // ⚠️ IT IS THE SECOND SPELLING OF THAT ARM and cannot be folded into it (that
                // one takes a reference node and recurses; this one takes a flattened
                // marker), so per checklist 7.7 the pair carries a DIFFERENTIAL net:
                // MusicXmlExportShapeTests.APhraseInAGraceBody_HandsTheExportedChainBackAtItsAnchor
                // asks both spellings for the note after the same phrase and demands one answer.
                case Svg.Collector.RelativeResetMarker reset:
                {
                    int? anchorStep = reset.AnchorStep == Music.PhraseAnchor.Tonic
                        ? (_ambientTonic.Valid ? _ambientTonic.Step : 0)
                        : reset.AnchorStep == Music.PhraseAnchor.Shape ? null
                        : reset.AnchorStep;
                    var shapeAnchor = reset.AnchorStep == Music.PhraseAnchor.Shape
                        ? ShapeAnchorOf(reset.AnchorShape) : null;
                    (phraseFrames ??= new()).Push((_currentTranspose, _octaveAnchor,
                        anchorStep, reset.OctaveOffset, shapeAnchor));
                    // Section shift included, like the reference arm above.
                    _currentOctave = _partAnchorOctave + _sectionOctaveOffset + reset.OctaveOffset;
                    _currentStep = RelativeOctave.FrameStartStep;
                    _currentTranspose =
                        PitchTransposer.Compose(PhraseTransposeTarget(), _currentTranspose);
                    _octaveAnchor += reset.OctaveOffset;
                    // `grace { c'16 G }` gives G's undurated first note the group's eighth,
                    // the same note `grace { G }` gives it — the boundary restores what this
                    // reader reads, and a duration is one of those things.
                    graceDuration = Fraction.Eighth;
                    break;
                }

                case Svg.Collector.PhraseEndMarker:
                {
                    // The pair is emitted or omitted together (GraceBodySupport.Expand pays
                    // for a whole entry or none of it), so this cannot underflow. ⚠️ The
                    // guard is the PAGE's own shape rather than a fallback invented here —
                    // MeasureCollector.ExitPhraseTranspose guards all three of its saves with
                    // the same `Count > 0`.
                    if (phraseFrames is not { Count: > 0 })
                        break;
                    var (savedTranspose, savedAnchor, anchorStep, offset, shapeAnchor) = phraseFrames.Pop();
                    _currentTranspose = savedTranspose;
                    _octaveAnchor = savedAnchor;
                    // Hand-off at the phrase's ANCHOR — the reference is ONE item, the chord
                    // rule, so its interior never leaks into what follows.
                    if (shapeAnchor is { } sa)
                    {
                        _currentStep = sa.Step;
                        _currentOctave = sa.Octave;
                    }
                    else if (anchorStep is { } astep)
                    {
                        _currentStep = astep;
                        _currentOctave = RelativeOctave.Resolve(
                            RelativeOctave.FrameStartStep, _partAnchorOctave + offset, astep, 0);
                    }
                    break;
                }

                // A TUPLET IN A GRACE BODY IS A CONTAINER, AND THIS READER READS ITS RATIO
                // AS <time-modification> - the same stack the main stream's tuplet arm
                // pushes, read by the same CurrentTupletRatio(), so nothing is spelled twice.
                // MEASURED 2026-08-30 (session 302, scratch/p302/lp) on LilyPond's own \midi
                // (the WSL v2.27.3 binary, not the canonical 2.26.0 - see the note on
                // GraceTupletStartMarker; the ticks are qualitative and the MECHANISM is what
                // carries the weight): a grace body's tuplet scales the played length by
                // normal/actual exactly as one in the main stream does, so the ratio is a fact
                // about the music rather than about the page.
                // ⚠️ THE <notations><tuplet> BRACKET IS DELIBERATELY NOT WRITTEN, and this is
                // the one narrowing decision this arm makes. That element asks the reading
                // program to DRAW a bracket and a number, and those are exactly the two grobs
                // a grace column still cannot hold - GraceBodyValidator reports them as a
                // GraceDropKind.Bracket in the same book. Writing them here would put the two
                // readers that place grobs into disagreement and make the warning false for
                // one of them. The time is exported because MIDI exports it too; the ink is
                // not, because the page does not. ⇒ The day CollectGraceNotes learns the
                // bracket, this arm does what ProcessNode's TupletExpressionSyntax arm does:
                // remember _currentMeasure.Notes.Count at the open and, at the close, hang
                // TupletNotation("start") / ("stop") on the first and last note of that range.
                // (There is no shared helper to call: that arm is written inline, and pulling
                // it out is part of that trip rather than this one.) The drop kind goes with it.
                // ⚠️ THE SENTENCE ABOVE NAMED A HELPER THAT DOES NOT EXIST for one commit
                // (`StampTupletBracket`, session 302). A forward instruction is read by
                // somebody who cannot yet tell it from a real symbol, and no ratchet checks
                // C# names in prose the way LpReferenceCitationTests checks LilyPond ones.
                case Svg.Collector.GraceTupletStartMarker t:
                    _tupletStack.Push((t.Actual, t.Normal));
                    break;

                // ⚠️ UNGUARDED ON PURPOSE: the pair is emitted or omitted together
                // (GraceBodySupport.Expand pays for a whole entry or none of it), and since
                // _tupletStack is SHARED with the main stream a `Count > 0` guard could not
                // make an unpaired close safe anyway - it would pop an enclosing tuplet's
                // entry and report success. Checklist 7.7's "fallback that turns a bug green".
                case Svg.Collector.GraceTupletEndMarker:
                    _tupletStack.Pop();
                    break;

                case NoteSyntax note:
                {
                    var (step, alter) = ParsePitch(note.Pitch);
                    int targetOctave = ResolveRelativeOctave(note.Pitch);

                    if (note.Duration != null)
                        graceDuration = note.Duration.ToFraction();
                    var (type, _) = GetNoteType(graceDuration);
                    var (tupletActual, tupletNormal) = CurrentTupletRatio();

                    var xmlNote = new MusicXmlNote
                    {
                        IsGrace = true,
                        IsSlash = isAcciaccatura,
                        StealTimePrevious = stealPrevious,
                        Step = step,
                        Alter = note.Pitch.QuarterOffset == 0 ? alter : alter + 0.5 * note.Pitch.QuarterOffset,
                        AccidentalName = QuarterToneAccidentalName(alter, note.Pitch.QuarterOffset),
                        Octave = targetOctave,
                        Type = type,
                        ActualNotes = tupletActual,
                        NormalNotes = tupletNormal,
                        // The head marks the page draws on a grace head (IsCarriedHeadMark).
                        Notehead = NoteheadFromMarks(note.Articulations),
                        NoteheadParentheses = WritesParenthesize(note.Articulations),
                    };
                    // A grace's written \N, which the page frets it on (GraceHeadInfo.StringNumber);
                    // until 2026-09-30 only a grace CHORD's member carried it here.
                    foreach (var stringNumber in note.Articulations.OfType<StringNumberAnnotationSyntax>())
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", stringNumber.StringNumber));

                    // Its chord symbol and figures (session 964), as <harmony> / <figured-bass>
                    // before the grace <note>, exactly as before a full-size one.
                    EmitGraceDirectionMarks(note.Articulations);
                    ProcessGraceScripts(note.Articulations, xmlNote);
                    WriteLine(note.Articulations, xmlNote);
                    _currentMeasure.Notes.Add(xmlNote);
                    (lastGrace, graceSlurOn) = (xmlNote, null);
                    break;
                }

                // A flam's grace: an unpitched grace note, placed and headed as ProcessDrumNote
                // places a drum (since 2026-10-11; it was dropped, as on the page and in MIDI).
                case DrumNoteSyntax drum:
                {
                    var info = DrumOverrides.Resolve(DrumOverridesMap, drum.DrumName);
                    int idx = 6 + info.StaffPosition;
                    if (drum.Duration != null)
                        graceDuration = drum.Duration.ToFraction();
                    var (type, _) = GetNoteType(graceDuration);
                    var (tupletActual, tupletNormal) = CurrentTupletRatio();
                    var xmlNote = new MusicXmlNote
                    {
                        IsGrace = true,
                        IsSlash = isAcciaccatura,
                        StealTimePrevious = stealPrevious,
                        IsUnpitched = true,
                        Step = "CDEFGAB"[((idx % 7) + 7) % 7].ToString(),
                        Octave = 4 + (int)Math.Floor(idx / 7.0),
                        Type = type,
                        ActualNotes = tupletActual,
                        NormalNotes = tupletNormal,
                        Notehead = NoteheadName(info.Notehead),
                    };
                    ProcessGraceScripts(drum.Articulations, xmlNote);
                    _currentMeasure.Notes.Add(xmlNote);
                    (lastGrace, graceSlurOn) = (xmlNote, null);
                    break;
                }

                case SlurSyntax { IsOpen: true }:
                    graceSlurOn = lastGrace;
                    break;

                // A CHORD IN A GRACE BODY IS ONE COLUMN WITH N HEADS (session 308), and this
                // reader writes it the way it writes any chord: one <note> per member, with
                // <chord/> on every member but the first. The octave rule is
                // ResolveChordMemberPitch, the SAME statement ProcessChord reads — a grace
                // chord's pitches must not depend on which walk found them.
                // ⚠️ THE DURATION IS THE GRACE GROUP'S, not the main stream's. That is this
                // walker's own memory (see the remark above and what sharing it once cost),
                // and a chord threads it exactly as a note does.
                case ChordSyntax chord when Semantics.GraceBodySupport.CarriedChord(chord) != null:
                {
                    if (chord.Duration != null)
                        graceDuration = chord.Duration.ToFraction();
                    var (chordType, _) = GetNoteType(graceDuration);
                    var (chordActual, chordNormal) = CurrentTupletRatio();
                    // The chord's own symbol and figures (session 964) stand before its members.
                    EmitGraceDirectionMarks(chord.Articulations);
                    int graceChordAt = _currentMeasure.Notes.Count;
                    int chordOctave = chord.ChordOctaveOffset;
                    int frameStepIn = _currentStep, frameOctaveIn = _currentOctave;
                    int firstStep = _currentStep, firstOctave = _currentOctave;
                    bool firstMember = true;
                    // The members' strings, which the page frets them on (the grace column's heads
                    // are a ChordItem's members): a member's own \N, else the next one outside the
                    // brackets, as ProcessChord pairs a full-size chord's. Until session 1444 none
                    // was written, so `grace { <b\3 d'\2>16 }` put both on string 2 in the file's
                    // TAB and came back from import without its strings (Lab sessions/p1444/grace g3).
                    var graceChordStrings = chord.Articulations.OfType<StringNumberAnnotationSyntax>()
                        .Select(s => s.StringNumber).ToList();
                    int nextGraceChordString = 0;
                    foreach (var pitch in chord.Pitches)
                    {
                        var (cstep, calter, coctave) = ResolveChordMemberPitch(
                            pitch, firstMember, chordOctave, ref firstStep, ref firstOctave);
                        var memberNote = new MusicXmlNote
                        {
                            IsGrace = true,
                            IsSlash = isAcciaccatura,
                            StealTimePrevious = stealPrevious,
                            IsChord = !firstMember,
                            Step = cstep,
                            Alter = pitch.QuarterOffset == 0 ? calter : calter + 0.5 * pitch.QuarterOffset,
                            AccidentalName = QuarterToneAccidentalName(calter, pitch.QuarterOffset),
                            Octave = coctave,
                            Type = chordType,
                            ActualNotes = chordActual,
                            NormalNotes = chordNormal,
                            // The head marks the page draws on a grace chord's heads, a member's
                            // own or the chord's, as ProcessChord writes a full-size chord's
                            // (session 1236; a grace chord wrote none).
                            NoteheadParentheses = WritesParenthesize(chord.Articulations) || WritesParenthesize(pitch.Articulations),
                            Notehead = NoteheadFromMarks(pitch.Articulations) ?? NoteheadFromMarks(chord.Articulations),
                        };
                        // A member's own script (`<d f@accent>`), on that member's <note>.
                        ProcessGraceScripts(pitch.Articulations, memberNote);
                        int? memberString = pitch.Articulations.OfType<StringNumberAnnotationSyntax>().FirstOrDefault()?.StringNumber;
                        if (memberString is null && graceChordStrings.Count > 0)
                        {
                            memberString = graceChordStrings[nextGraceChordString];
                            if (nextGraceChordString + 1 < graceChordStrings.Count)
                                nextGraceChordString++;
                        }
                        if (memberString is int graceMemberString && graceMemberString > 0)
                            memberNote.Technicals.Add(new System.Xml.Linq.XElement("string", graceMemberString));
                        _currentMeasure.Notes.Add(memberNote);
                        firstMember = false;
                    }
                    // Scale-degree members (`grace { <d 3 5>16 }`): the same stacking the main
                    // stream's chord arm applies, so a degree chord written in a grace body
                    // sounds what the page draws.
                    if (chord.Pitches.Any() is false && chord.Degrees.Any())
                    {
                        int tonicStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                        firstOctave = RelativeOctave.Resolve(
                            _currentStep, _currentOctave, tonicStep, 0) + chordOctave;
                        firstStep = tonicStep;
                        _currentStep = tonicStep;
                        _currentOctave = firstOctave;
                    }
                    foreach (var degree in chord.Degrees)
                    {
                        var (dstep, dalter, doctave) = ChordDegrees.Resolve(
                            firstStep, firstOctave, degree.Number, degree.Alteration,
                            degree.OctaveOffset, _keyFifths);
                        (dstep, dalter, doctave) = ApplyWrittenTransforms(dstep, dalter, doctave);
                        _currentMeasure.Notes.Add(new MusicXmlNote
                        {
                            IsGrace = true,
                            IsSlash = isAcciaccatura,
                            StealTimePrevious = stealPrevious,
                            IsChord = !firstMember,
                            Step = "CDEFGAB"[dstep].ToString(),
                            Alter = dalter,
                            Octave = doctave,
                            Type = chordType,
                            ActualNotes = chordActual,
                            NormalNotes = chordNormal
                        });
                        firstMember = false;
                    }
                    // The chord's scripts and gestures are written on its first member.
                    if (_currentMeasure.Notes.Count > graceChordAt)
                        ProcessGraceScripts(chord.Articulations, _currentMeasure.Notes[graceChordAt]);
                    // The grace chord's arpeggio, which the page draws before it (session 1236;
                    // it was not written): <arpeggiate> on every member with its arrow, or the
                    // bracket's two ends, as ProcessChord writes a full-size chord's. The
                    // cross-staff spellings are not a grace's.
                    if (_currentMeasure.Notes.Count > graceChordAt)
                    {
                        var graceMembers = _currentMeasure.Notes.Skip(graceChordAt).ToList();
                        if (WritesOwnWavyLine(chord.Articulations))
                        {
                            foreach (var member in graceMembers)
                                member.ExtraNotations.Add(new System.Xml.Linq.XElement("arpeggiate",
                                    new System.Xml.Linq.XAttribute("number", 1)));
                            StampArpeggioDirection(chord, graceMembers);
                        }
                        else if (chord.Articulations.Any(a => a is MusicMarkSyntax mm
                                     && Semantics.AnnotationValues.ArpeggioWords(mm) is { Bracket: true, Cross: false }))
                            AddBracketEnds(graceMembers[0], graceMembers[^1], 1);
                    }
                    // A diagram(…) item in a grace body: its strings, as ProcessChord writes them.
                    var graceShape = chord.IsShapeChord ? ShapeNotesOf(chord) : [];
                    foreach (var sn in Music.ShapeChords.Ascending(graceShape))
                    {
                        var (sstep, salter, soctave) = ApplyWrittenTransforms(sn.Step, sn.Alter, sn.Octave);
                        var graceNote = new MusicXmlNote
                        {
                            IsGrace = true,
                            IsSlash = isAcciaccatura,
                            StealTimePrevious = stealPrevious,
                            IsChord = !firstMember,
                            Step = "CDEFGAB"[sstep].ToString(),
                            Alter = salter,
                            Octave = soctave,
                            Type = chordType,
                            ActualNotes = chordActual,
                            NormalNotes = chordNormal
                        };
                        if (sn.StringNumber > 0)
                            graceNote.Technicals.Add(new System.Xml.Linq.XElement("string", sn.StringNumber));
                        _currentMeasure.Notes.Add(graceNote);
                        firstMember = false;
                    }
                    // The chord's anchor is the next note's frame — ProcessChord's rule.
                    bool anchored = !_octaveAbsolute && (chord.Pitches.Any() || chord.Degrees.Any());
                    _currentStep = anchored ? firstStep : frameStepIn;
                    _currentOctave = anchored ? firstOctave : frameOctaveIn + chordOctave;
                    if (Music.ShapeChords.Lowest(graceShape) is { } graceLow && !_octaveAbsolute)
                    {
                        _currentStep = graceLow.Step;
                        _currentOctave = graceLow.Octave;
                    }
                    // The slur rides the chord's first <note>, as a main-stream chord's does.
                    if (_currentMeasure.Notes.Count > graceChordAt)
                        (lastGrace, graceSlurOn) = (_currentMeasure.Notes[graceChordAt], null);
                    break;
                }

                // A REST IN A GRACE BODY IS A COLUMN WITH NO HEAD (session 308), and this
                // reader writes it as a grace rest. It has SOUNDED since 2026-07-10 (the MIDI
                // walker gives it grace time and emits no note) and the page draws it now, so
                // this was the last of the four still dropping it.
                // ⚠️ A SPACER (`s`) IS STILL WRITTEN, as `<rest/>` with no ink implied: this
                // format has no separate spacer, and the page's own answer - hold the column,
                // draw nothing - has no MusicXML spelling either. The alternative is to omit
                // it, which would make the grace group's written rhythm wrong.
                case RestSyntax rest when Semantics.GraceBodySupport.CarriedRest(rest) != null:
                {
                    if (rest.Duration != null)
                        graceDuration = rest.Duration.ToFraction();
                    var (restType, _) = GetNoteType(graceDuration);
                    var (restActual, restNormal) = CurrentTupletRatio();
                    var graceRest = new MusicXmlNote
                    {
                        IsGrace = true,
                        IsSlash = isAcciaccatura,
                        StealTimePrevious = stealPrevious,
                        IsRest = true,
                        Type = restType,
                        ActualNotes = restActual,
                        NormalNotes = restNormal
                    };
                    // What stands at the grace rest's moment on the page — a level, a hairpin's
                    // start, words, a pedal, an octave line, a text spanner — before it, as
                    // before a grace note (session 1236: a span started on a grace rest left
                    // its stop alone in the file).
                    EmitGraceDirectionMarks(rest.Articulations);
                    // A grace rest's fermata, as the page draws it (a gesture on a rest is refused).
                    ProcessGraceScripts(rest.Articulations, graceRest, spacer: rest.RestText == "s");
                    _currentMeasure.Notes.Add(graceRest);
                    (lastGrace, graceSlurOn) = (graceRest, null);
                    break;
                }
            }
        }
        if (graceSlurOn != null)
            graceSlurOn.SlurStart = true;
    }

    /// <param name="host">The source position of the note, chord or slash the marks ride —
    /// what the carry rule's refusals of its slurs are keyed on (<see cref="RefusedSlur"/>);
    /// -1 where none can be refused.</param>
    private void ProcessArticulations(IEnumerable<SyntaxNode> articulations, MusicXmlNote xmlNote, int host = -1)
    {
        // The scripts an empty chord before this onset wrote are this onset's (the empty chord's
        // arm in ProcessChord). Until session 1328 the document had none of them, though the
        // page draws them on this note (Lab sessions/p1328/end e6, e7, e10).
        // A spacer takes none (owner's decision 2026-11-20): they go on to the next note, as the
        // page draws them and LYS4085 says.
        if (!xmlNote.IsGrace && !xmlNote.IsChord && !xmlNote.IsBackup && !(xmlNote.IsRest && !xmlNote.PrintObject)
            && _heldScripts.Remove(_currentPartName ?? "", out var held))
            articulations = held.Scripts.Cast<SyntaxNode>().Concat(articulations).ToList();
        // Pre-scan the frame spec so a chord symbol on the same note can
        // embed it, whichever order the marks were written in.
        // ⚠️ This read used to take whatever followed "frame." with NO gate, so a spec
        // Lily# refuses to draw still reached the XML. It asks the one reader now.
        _noteFrameSpec = null;
        // The note's length on the bar's clock, for an end that includes its note (@!ottava).
        _markedNoteLength = xmlNote.IsGrace || xmlNote.IsChord || xmlNote.IsBackup ? 0 : xmlNote.Duration;
        foreach (var artic in articulations)
            if (artic is MusicMarkSyntax fm
                // `chordDiagrams none`: no frame, an @diagram's included — as the page (2026-10-31).
                && DiagramTuning() is not null
                && (Semantics.AnnotationValues.Frame(fm) ?? PageFrameAt(fm)) is { } spec)
                _noteFrameSpec = spec;

        ApplyHalfTies(articulations, xmlNote);

        foreach (var artic in articulations)
        {
            // A gesture on a rest is refused (LYS4079) and written nowhere (2026-11-14).
            if (Semantics.GestureHosts.IsOnARest(artic))
                continue;
            // A text spanner's or a trill spanner's start or end (session 1236).
            if (WriteTextSpan(artic) || WriteTrillSpan(artic, xmlNote))
                continue;
            if (artic is ArticulationSyntax articulation)
            {
                // MergeGrandStaves reads it for the note's <staff>.
                if (articulation.NameToken.Text == "cross")
                    xmlNote.CrossStaff = true;
                // A bend let back (2026-11-13): MusicXML's <bend> with <release/>, the amount
                // negative — after the bend's own on the bent note, alone on the note after it.
                if (articulation.NameToken.Text == Semantics.BendReleases.Name
                    && Semantics.BendReleases.Of(articulation, out int letBack) != Svg.Model.BendRelease.None)
                    xmlNote.Technicals.Add(new System.Xml.Linq.XElement("bend",
                        new System.Xml.Linq.XElement("bend-alter", -letBack), new System.Xml.Linq.XElement("release")));
                // A fretted instrument's vibrato (owner-approved 2026-11-13, grammar evaluation
                // 3): the wavy line over its one note — MusicXML's <wavy-line>, started and
                // stopped on the note. (A sung part's '@vibrato' writes nothing: it is heard.)
                if (articulation.NameToken.Text == "vibrato" && Semantics.FrettedParts.Holds(articulation))
                    xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("ornaments",
                        new System.Xml.Linq.XElement("wavy-line", new System.Xml.Linq.XAttribute("type", "start"),
                            new System.Xml.Linq.XAttribute("number", 1)),
                        new System.Xml.Linq.XElement("wavy-line", new System.Xml.Linq.XAttribute("type", "stop"),
                            new System.Xml.Linq.XAttribute("number", 1))));
                // Single-word direction marks (@sustain, @sostenuto, @ottava, @loco)
                // parse as name-only articulations, not compound marks.
                if (articulation.Type == ArticulationType.None)
                    ProcessDirectionName(articulation.NameToken.Text);
                // MusicXML has no phrasing-slur element: a phrasing slur is a <slur> with a
                // number of its own, so it can overlap the ordinary slurs (number 1).
                if (Semantics.AnnotationValues.IsPhrasingSlurName(articulation.NameToken.Text)
                    && !RefusedSlur(articulation.SourceStart, close: false))
                {
                    var start = PhrasingSlurNotation("start");
                    if (articulation.ForcedAbove is { } above)
                        start.Add(new System.Xml.Linq.XAttribute("placement", above ? "above" : "below"));
                    xmlNote.ExtraNotations.Add(start);
                }

                // Guitar/TAB techniques → <technical> children. Hammer-on /
                // pull-off are exported as text technicals (the paired
                // start/stop form needs both notes; the letter is what TAB
                // readers print anyway).
                switch (articulation.Type)
                {
                    case ArticulationType.Tap:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("tap"));
                        break;
                    case ArticulationType.SnapPizz:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("snap-pizzicato"));
                        break;
                    case ArticulationType.Thumb:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("thumb-position"));
                        break;
                    case ArticulationType.Heel:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("heel"));
                        break;
                    case ArticulationType.Toe:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("toe"));
                        break;
                    case ArticulationType.Stopped:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("stopped"));
                        break;
                    // A bow's or a pick's stroke (2026-11-14, grammar evaluation 4: a guitar
                    // part's pick strokes were in no <technical>).
                    case ArticulationType.UpBow:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("up-bow"));
                        break;
                    case ArticulationType.DownBow:
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("down-bow"));
                        break;
                    case ArticulationType.HammerOn:
                        // Proper paired form: start on the PREVIOUS note (the
                        // one struck), stop on this one.
                        _lastPitchedNote?.Technicals.Add(new System.Xml.Linq.XElement("hammer-on",
                            new System.Xml.Linq.XAttribute("type", "start"),
                            new System.Xml.Linq.XAttribute("number", 1), "H"));
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("hammer-on",
                            new System.Xml.Linq.XAttribute("type", "stop"),
                            new System.Xml.Linq.XAttribute("number", 1)));
                        break;
                    case ArticulationType.PullOff:
                        _lastPitchedNote?.Technicals.Add(new System.Xml.Linq.XElement("pull-off",
                            new System.Xml.Linq.XAttribute("type", "start"),
                            new System.Xml.Linq.XAttribute("number", 1), "P"));
                        xmlNote.Technicals.Add(new System.Xml.Linq.XElement("pull-off",
                            new System.Xml.Linq.XAttribute("type", "stop"),
                            new System.Xml.Linq.XAttribute("number", 1)));
                        break;
                }

                var articName = MapArticulation(articulation.Type);
                if (articName != null)
                    xmlNote.Articulations.Add(articName);

                var ornamentName = MapOrnament(articulation.Type);
                if (ornamentName != null)
                    xmlNote.Ornaments.Add(ornamentName);
            }
            else if (artic is DynamicSyntax dynamic)
            {
                HandleDynamicText(dynamic.DynamicToken.Text, dynamic.SourceStart, dynamic.IsSubito, dynamic.ForcedAbove, dynamic.IsEditorial);
            }
            else if (artic is StringNumberAnnotationSyntax stringNumber)
            {
                // A written \N is the note's <technical><string>. Until 2026-09-08 this
                // reader had no arm for the node, so no note carried a string — the
                // page and the twin had read the same annotation since 2026-08-09.
                xmlNote.Technicals.Add(new System.Xml.Linq.XElement("string", stringNumber.StringNumber));
            }
            else if (artic is MusicMarkSyntax mark)
            {
                // @finger(N) is the note's <technical><fingering>; the direction-family
                // marks (pedal, ottava, chord symbol) go on to their own reader.
                if (Semantics.AnnotationValues.Finger(mark) is { } finger)
                    xmlNote.Technicals.Add(new System.Xml.Linq.XElement("fingering", finger));
                // @pluck(p) is the right hand's finger, MusicXML's <technical><pluck> (session
                // 1236; it was written on no note).
                if (Semantics.AnnotationValues.Pluck(mark) is { } pluck)
                    xmlNote.Technicals.Add(new System.Xml.Linq.XElement("pluck", pluck));
                // @slur(dashed) / @tie(dotted) (owner-approved 2026-11-13): the line-type of the
                // <slur> / <tied> that starts on this note. With none starting, nothing is written.
                if (Semantics.AnnotationValues.BowLineOf(mark, Semantics.AnnotationValues.SlurLineName) is { } slurLine and not Svg.Model.BowLine.Solid)
                    xmlNote.SlurLineType = slurLine == Svg.Model.BowLine.Dotted ? "dotted" : "dashed";
                if (Semantics.AnnotationValues.BowLineOf(mark, Semantics.AnnotationValues.TieLineName) is { } tieLine and not Svg.Model.BowLine.Solid)
                    xmlNote.TiedLineType = tieLine == Svg.Model.BowLine.Dotted ? "dotted" : "dashed";
                // @phrasingSlur(dashed) (owner-approved 2026-11-13): the phrasing slur's start as
                // the bare mark writes it — the <slur> numbered 2, with its side — and the
                // line-type on it, as on a slur's.
                if (Semantics.AnnotationValues.OpensPhrasingSlurWithALine(mark)
                    && !RefusedSlur(mark.SourceStart, close: false))
                {
                    var start = PhrasingSlurNotation("start");
                    if (mark.ForcedAbove is { } above)
                        start.Add(new System.Xml.Linq.XAttribute("placement", above ? "above" : "below"));
                    if (Semantics.AnnotationValues.BowLineOf(mark, Semantics.AnnotationValues.PhrasingSlurName) is { } phrasingLine and not Svg.Model.BowLine.Solid)
                        start.Add(new System.Xml.Linq.XAttribute("line-type", phrasingLine == Svg.Model.BowLine.Dotted ? "dotted" : "dashed"));
                    xmlNote.ExtraNotations.Add(start);
                }
                // @bend(full) is the note's <technical><bend>, its amount in semitones. Until
                // 2026-11-13 no bend reached the MusicXML; it is written now that its release is
                // (a <release/> with no bend before it says nothing). Inserted before a release
                // written ahead of it on the note, so the pair reads up, then back.
                if (Semantics.AnnotationValues.Bend(mark) is { } bendSemitones)
                {
                    var bend = new System.Xml.Linq.XElement("bend", new System.Xml.Linq.XElement("bend-alter", bendSemitones));
                    int releaseAt = xmlNote.Technicals.FindIndex(t => t.Name.LocalName == "bend");
                    if (releaseAt >= 0)
                        xmlNote.Technicals.Insert(releaseAt, bend);
                    else
                        xmlNote.Technicals.Add(bend);
                }
                // @trill(sharp) (2026-11-12): the ornament and, after it, its accidental-mark —
                // the pair MusicXML's <ornaments> holds (MusicXmlNote.ToXml splits the '=').
                if (Semantics.AnnotationValues.OrnamentAccidental(mark) is { } ornament
                    && MapOrnament(ornament.Ornament) is { } ornamentElement)
                {
                    xmlNote.Ornaments.Add(ornamentElement);
                    xmlNote.Ornaments.Add("accidental-mark=" + ornament.Accidental);
                }
                if (mark.IsSpanEnd && Semantics.AnnotationValues.IsPhrasingSlurName(mark.Name)
                    && !RefusedSlur(mark.SourceStart, close: true))
                    xmlNote.ExtraNotations.Add(PhrasingSlurNotation("stop"));
                ProcessDirectionMark(mark, xmlNote.IsGrace ? 0 : xmlNote.Duration);
            }
            else if (artic is SlurSyntax slur)
            {
                // A slur the carry rule refuses in this play is not written (the page draws
                // none, LYS4023) — its open, or its close.
                if (slur.IsOpen)
                    xmlNote.SlurStart = !RefusedSlur(host, close: false);
                else
                    xmlNote.SlurStop = !RefusedSlur(host, close: true);
            }
        }
    }

    /// <summary>
    /// The half-ties written on a note or chord member: <c>@laissezVibrer</c> is
    /// <c>&lt;tied type="let-ring"/&gt;</c>, <c>@repeatTie</c> a tie STOP with no start before
    /// it on the page — the spelling this exporter already writes for the repeat tie a tie
    /// carried back over a repeat sign draws (FinishCarriedTies' remark). Idempotent, so a
    /// chord-level and a member-level annotation on the same head write it once.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-28 neither annotation reached the MusicXML at all (every part and voice);
    /// the page and the LilyPond twin (<c>\laissezVibrer</c> / <c>\repeatTie</c>) had them.
    /// MusicXML 4.0 tied-type: start / stop / continue / let-ring.
    /// </remarks>
    private static void ApplyHalfTies(IEnumerable<SyntaxNode> articulations, MusicXmlNote xmlNote)
    {
        foreach (var a in articulations)
        {
            if (a is not ArticulationSyntax { Type: ArticulationType.None } named)
                continue;
            switch (named.NameToken.Text)
            {
                case "laissezVibrer":
                    LetRing(xmlNote);
                    break;
                case "repeatTie":
                    xmlNote.TieStop = true;
                    xmlNote.RepeatTieWritten = true;
                    break;
            }
        }
    }

    /// <summary>The laissez-vibrer half-tie, <c>&lt;tied type="let-ring"/&gt;</c>, once —
    /// written for <c>@laissezVibrer</c> and for the hanging tie a carried tie leaves
    /// (FinishCarriedTies).</summary>
    private static void LetRing(MusicXmlNote xmlNote)
    {
        if (!xmlNote.ExtraNotations.Any(e => e.Name.LocalName == "tied"
                && (string?)e.Attribute("type") == "let-ring"))
            xmlNote.ExtraNotations.Add(new System.Xml.Linq.XElement("tied",
                new System.Xml.Linq.XAttribute("type", "let-ring")));
    }

    /// <summary>A phrasing slur's <c>&lt;slur&gt;</c> end: number 2, the ordinary slurs
    /// being number 1 (MusicXmlNote), so the two may overlap as they do on the page.</summary>
    private static System.Xml.Linq.XElement PhrasingSlurNotation(string type)
        => new("slur", new System.Xml.Linq.XAttribute("type", type),
            new System.Xml.Linq.XAttribute("number", 2));

    /// <summary>A dynamic word: cresc/decresc/dim OPEN a &lt;wedge&gt; (they
    /// used to leak into &lt;dynamics&gt; as invalid &lt;cresc/&gt;) where the page draws a
    /// hairpin from them (<see cref="StartWedge"/>); a level mark closes the wedges the page
    /// ends at it (<see cref="EndWedgesAt"/>), then emits as a dynamics direction.</summary>
    /// <param name="position">The mark's source position: what the page's pairs are read by.</param>
    /// <param name="written">The side the mark writes (<c>.up</c> true, <c>.down</c> false),
    /// null for none: the staff's own then (<see cref="StaffDynamicsUp"/>).</param>
    private void HandleDynamicText(string text, int position = -1, bool subito = false, bool? written = null, bool editorial = false)
    {
        // A percent repeat's repetition writes its notes again and none of its dynamics: the
        // page draws the sign there and prints no level and no hairpin, and the document's
        // wedges are the page's (owner's decision 2026-11-15). Until then the levels were
        // written again and the hairpins not: `c4@p d e@cresc f | % | c1@f` said a p in the
        // middle of the crescendo that runs through the repeated bar (Lab sessions/p1262/w/w2).
        if (_inPercentRepetition)
            return;
        if (text == "niente")
        {
            HandleNiente(position);
            return;
        }
        // The side is the line's (Svg.Collector.DynamicLineSides, the page's rule): a new
        // moment first closes a line no hairpin keeps open.
        var here = (_currentMeasure, _currentMeasure == null ? 0 : CurrentMeasurePosition(_currentMeasure));
        if (here != _lineMoment)
        {
            _line.MomentEnds();
            _lineMoment = here;
            _momentLevel = null;
            _momentHairpin = false;
        }
        string placement;
        if (text is "cresc" or "decresc" or "dim")
        {
            if (_momentLevel is { } level)
            {
                // The level of this note was written first; LilyPond takes the hairpin of
                // a moment before its text, so the two join in that order.
                _line = _lineBeforeLevel;
                placement = _line.Join(written, StaffDynamicsUp) ? "above" : "below";
                _line.HairpinStarts();
                level.Placement = _line.Join(_momentLevelWritten, StaffDynamicsUp) ? "above" : "below";
            }
            else
            {
                placement = _line.Join(written, StaffDynamicsUp) ? "above" : "below";
                _line.HairpinStarts();
            }
            _momentHairpin = true;
            // The hairpins this one's start ends stop here, before it starts.
            EndWedgesAt(position);
            StartWedge(position, text == "cresc" ? "crescendo" : "diminuendo", placement);
            return;
        }
        // The hairpins this level ends (a wedge's stop stands on the side its start did).
        EndWedgesAt(position);
        // Written where it stands — its note's onset (a note's marks are read before the note
        // is added) — rather than held for the next note: a dynamic on a bar's last note used
        // to be written at the next bar's head, and one on a part's last note never (2026-09-29).
        _lineBeforeLevel = _line;
        placement = _line.Join(written, StaffDynamicsUp) ? "above" : "below";
        if (!_momentHairpin)
            _line.HairpinEnds();
        _momentLevelWritten = written;
        _momentLevel = new MusicXmlDirection { DynamicType = text, Placement = placement, Subito = subito, Editorial = editorial && text != "niente" };
        AddDirection(_momentLevel);
    }

    /// <summary>The bars being written are a percent repeat's repetition (ProcessPercentRepeat):
    /// the page draws the sign there, and none of the bars' dynamics.</summary>
    private bool _inPercentRepetition;

    // The line the part's dynamics ride, as the page reads it, and what the current moment
    // has written so far (a level written before its note's hairpin is re-read after it).
    private Svg.Collector.DynamicLineSides _line, _lineBeforeLevel;
    private (MusicXmlMeasure? Measure, int Offset) _lineMoment;
    private MusicXmlDirection? _momentLevel;
    private bool? _momentLevelWritten;
    private bool _momentHairpin;
    // The same of each later voice of the part (the branches of `voice { } { }`, by index),
    // kept while the first voice's stream is written: a voice's line is its own, as on the
    // page — until session 1260 the voices shared one, read in the order they are written.
    private readonly Dictionary<int, (Svg.Collector.DynamicLineSides Line, Svg.Collector.DynamicLineSides BeforeLevel,
        (MusicXmlMeasure? Measure, int Offset) Moment, MusicXmlDirection? Level, bool? LevelWritten, bool Hairpin)> _laterVoiceLines = new();
    // …and all of it for each part that is not being written, kept from its last block to its
    // next (ProcessPartBlock): the parts are written a section at a time, turn by turn.
    private readonly Dictionary<string, (Svg.Collector.DynamicLineSides Line, (MusicXmlMeasure? Measure, int Offset) Moment,
        Dictionary<int, (Svg.Collector.DynamicLineSides Line, Svg.Collector.DynamicLineSides BeforeLevel,
            (MusicXmlMeasure? Measure, int Offset) Moment, MusicXmlDirection? Level, bool? LevelWritten, bool Hairpin)> Later)> _linesByPart = new();

    /// <summary>
    /// Whether the part being written stands its dynamics and wedges ABOVE its staff on the
    /// page: a lyrics row folded directly under its staff in the played score — the page's own
    /// rule (MeasureCollector's <c>_staffDynamicsUp</c>, read off the same bindings; owner's
    /// decision 2026-11-11, docs/dynamics-above-lyrics-design.md D1).
    /// </summary>
    private bool StaffDynamicsUp
    {
        get
        {
            if (_currentPartName == null || _playedSpec == null)
                return false;
            if (_dynamicsUpParts == null)
            {
                _dynamicsUpParts = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in _playedSpec.GetVoiceBindings())
                    if (!binding.WithLyrics.IsDefaultOrEmpty)
                        _dynamicsUpParts.Add(binding.VoiceName);
            }
            return _dynamicsUpParts.Contains(_currentPartName);
        }
    }

    private HashSet<string>? _dynamicsUpParts;

    /// <summary>
    /// A <c>@niente</c>, as the page reads it (HairpinEngraver.DetectHairpins): it ends the
    /// hairpins the page ends at it — a diminuendo AL NIENTE, whose stop carries
    /// <c>niente="yes"</c> and stands for the niente; a crescendo starting on its note grows FROM
    /// it (dal niente, the start's <c>niente="yes"</c>, <see cref="StartWedge"/>); a niente no
    /// circled tip stands for is the dynamic <c>&lt;n/&gt;</c>.
    /// </summary>
    private void HandleNiente(int position)
    {
        if (_currentMeasure == null)
            return;
        if (EndWedgesAt(position))
            _line.HairpinEnds();
        if (_circledNientes.Contains((position, PagePlay)))
            return;
        AddDirection(new MusicXmlDirection { DynamicType = "n", Placement = "below" });
    }

    /// <summary>The length of the note whose marks are being read, in divisions (0 for a grace
    /// or a chord's later member): where an end that includes its note stands.</summary>
    private int _markedNoteLength;

    // ---- the text spanner and the trill spanner (session 1236) -------------------------
    //
    // Until then neither reached the document, on a note of any size: `c4@rit d e f@!rit` and
    // `c4@trillSpan d e@!trillSpan` wrote four and three bare notes, without a word. Both are
    // paired here as the page pairs them — in the order the music is written out, one open at
    // a time in a voice of a part, across a section's end — and not on the syntax, where a
    // span opened in one section and closed in the next has no partner.

    /// <summary>The text spanners open: the part, the voice, and the start's direction in its
    /// measure — taken back out if nothing closes it (<see cref="FinishOpenSpans"/>).</summary>
    private readonly List<(string Part, int Voice, MusicXmlMeasure Measure, MusicXmlDirection Start)> _openTextSpans = new();

    /// <summary>The trill spanners open: the part's name and document part, the voice, and the
    /// line's number.</summary>
    private readonly List<(string Part, int Voice, MusicXmlPart? Home, int Number)> _openTrills = new();

    /// <summary>The voice of its part a mark is written in: 0, or the index of its branch of a
    /// <c>voice { } { }</c> — the first branch is the voice the music around it runs in.</summary>
    private static int VoiceLineOf(SyntaxNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is MusicBlockSyntax { Parent: ParallelExpressionSyntax parallel })
            {
                int index = 0;
                foreach (var voice in parallel.Voices)
                {
                    if (ReferenceEquals(voice, p))
                        return index;
                    index++;
                }
            }
        return 0;
    }

    /// <summary>
    /// Writes the start or the end of a general text spanner — <c>@rit</c>, <c>@accel</c>,
    /// <c>@rall</c>, <c>@textSpan("…")</c>, a bare <c>@textSpan</c>, and the <c>@!</c> of each —
    /// and answers whether <paramref name="annotation"/> is one. The start is its word and
    /// MusicXML's <c>&lt;dashes type="start"/&gt;</c> in one direction at its note; the end a
    /// <c>&lt;dashes type="stop"/&gt;</c> where the note it is written on ends ("a ritardando
    /// over four notes", SYNTAX_REFERENCE — the end includes its note, as an octave line's does).
    /// </summary>
    /// <remarks>
    /// A spanner nobody closes draws nothing on the page, neither its line nor its word
    /// (LYS4018), so its start is taken back out of the document at the end
    /// (<see cref="FinishOpenSpans"/>). An end with nothing open writes nothing. The guitar lines (<c>@palmMute</c>, <c>@letRing</c>, <c>@barre</c>) are not
    /// read here: each is a <c>&lt;bracket&gt;</c> (ProcessOtherDirectionMark).
    /// </remarks>
    private bool WriteTextSpan(SyntaxNode annotation)
    {
        if (Semantics.SpanNames.Of(annotation) is not
            { Family: Svg.Model.MusicMarkType.TextSpanStop, Line: Svg.Model.TextSpanFamily.Text } span)
            return false;
        if (_currentMeasure == null || _inLaterTremoloPass)
            return true;
        string part = _currentPartName ?? "";
        int voice = VoiceLineOf(annotation);
        int open = _openTextSpans.FindLastIndex(s => s.Part == part && s.Voice == voice);
        if (span.IsEnd)
        {
            if (open < 0)
                return true;
            var stop = new MusicXmlDirection { DashesType = "stop", DashesNumber = _openTextSpans[open].Start.DashesNumber };
            AddDirection(stop);
            stop.Offset += _markedNoteLength;
            _openTextSpans.RemoveAt(open);
            return true;
        }
        // A second start in the voice is ignored, as the page ignores it (LYS4018, "spans do
        // not nest"): the one open runs on to its end.
        if (open >= 0)
            return true;
        // One is open at a time in a voice, so the voice numbers the line: two voices' lines
        // overlap in time though they are written one after the other.
        int number = voice + 1;
        string? words = annotation is MusicMarkSyntax written
            ? Semantics.AnnotationValues.TextSpan(written)
            : Svg.Model.MusicMarkItem.TextSpanSugarText(span.Name);
        bool? above = annotation switch
        {
            ArticulationSyntax a => a.ForcedAbove,
            MusicMarkSyntax m => m.ForcedAbove,
            _ => null,
        };
        var start = new MusicXmlDirection
        {
            Words = string.IsNullOrEmpty(words) ? null : words,
            DashesType = "start",
            DashesNumber = number,
            Placement = above == false ? "below" : null,
        };
        AddDirection(start);
        _openTextSpans.Add((part, voice, _currentMeasure, start));
        return true;
    }

    /// <summary>
    /// Writes the start or the end of a trill spanner on its note — <c>@trillSpan</c>,
    /// <c>@!trillSpan</c> — and answers whether <paramref name="annotation"/> is one. The start
    /// is the "tr" and the line's start, <c>&lt;trill-mark/&gt;&lt;wavy-line type="start"/&gt;</c>;
    /// the end a <c>&lt;wavy-line type="stop"/&gt;</c> on the last trilled note, the note it is
    /// written on (owner's decision 2026-10-28).
    /// </summary>
    /// <remarks>
    /// A new start while a trill runs ends the running one on the new start's note, before its
    /// own "tr" — the page's rule (MeasureCollector.PairTrillSpannerEvents); a trill nobody ends
    /// runs to the end of the score, so its stop goes on the part's last note
    /// (<see cref="FinishOpenSpans"/>). An end with nothing open writes nothing.
    /// </remarks>
    private bool WriteTrillSpan(SyntaxNode annotation, MusicXmlNote xmlNote)
    {
        bool starts = annotation is ArticulationSyntax { Name: Svg.Model.MusicMarkItem.TrillSpanName };
        if (!starts && annotation is not MusicMarkSyntax { IsSpanEnd: true, Name: Svg.Model.MusicMarkItem.TrillSpanName })
            return false;
        if (_currentMeasure == null || _inLaterTremoloPass)
            return true;
        string part = _currentPartName ?? "";
        int voice = VoiceLineOf(annotation);
        int open = _openTrills.FindLastIndex(t => t.Part == part && t.Voice == voice);
        if (open >= 0)
        {
            xmlNote.TrillLine.Add(WavyLine("stop", _openTrills[open].Number, null));
            _openTrills.RemoveAt(open);
        }
        if (!starts)
            return true;
        int number = voice + 1;
        string? placement = ((ArticulationSyntax)annotation).ForcedAbove switch
        {
            true => "above",
            false => "below",
            null => null,
        };
        xmlNote.TrillLine.Add(new System.Xml.Linq.XElement("trill-mark",
            placement is null ? null : new System.Xml.Linq.XAttribute("placement", placement)));
        xmlNote.TrillLine.Add(WavyLine("start", number, placement));
        _openTrills.Add((part, voice, _currentPart, number));
        return true;
    }

    private static System.Xml.Linq.XElement WavyLine(string type, int number, string? placement)
        => new("wavy-line", new System.Xml.Linq.XAttribute("type", type), new System.Xml.Linq.XAttribute("number", number),
            placement is null ? null : new System.Xml.Linq.XAttribute("placement", placement));

    /// <summary>The scripts of an empty chord no onset of its part took — it ends the piece on
    /// it (<see cref="_heldScripts"/>): a fermata stands over the bar line it ends on, as the page
    /// draws it; the rest go, as on the page.</summary>
    private void FlushHeldScripts()
    {
        foreach (var (scripts, bar) in _heldScripts.Values)
            if (scripts.Find(s => s.Type == ArticulationType.Fermata) is { } fermata && bar != null)
                bar.BarFermata = fermata.ForcedAbove == false ? "inverted" : "upright";
        _heldScripts.Clear();
    }

    /// <summary>The scripts an empty chord wrote, by part, waiting for that part's onset that
    /// begins at its moment — the next block's first, where the empty chord ends one (as the page
    /// draws it: the next bar's head) — and the bar it was written in.</summary>
    private readonly Dictionary<string, (List<ArticulationSyntax> Scripts, MusicXmlMeasure? Bar)> _heldScripts = new(StringComparer.Ordinal);

    /// <summary>Settles the spans still open once every part is written: a text spanner nobody
    /// closed is taken back out (the page draws none of it), and a trill nobody ended stops on
    /// its part's last note (the page runs it to the end of the score).</summary>
    private void FinishOpenSpans()
    {
        foreach (var span in _openTextSpans)
            span.Measure.Directions.Remove(span.Start);
        _openTextSpans.Clear();
        // A hairpin still open was ended on the page by ANOTHER PART's level — a part it
        // shares a staff of the page with (_endsWritten): its stop stands in its own part at
        // the bar and the offset that level was written at, the first such after its start.
        // A condensed staff's hairpin still open has no end in its own voice of its own part
        // (EndWedgesAt): it stops at the first thing ANOTHER VOICE OF ITS PART wrote after its
        // start that ends a hairpin — the part's own staff, were it read alone, as the page
        // pairs one (its voice's end first, then its staff's) — and with none at its bar's
        // line, what the page draws of a hairpin nothing ends.
        foreach (var open in _openWedges)
        {
            if (!_partsByName.TryGetValue(open.Part, out var home))
                continue;
            IEnumerable<(string Part, int Bar, MusicXmlMeasure Measure, int Offset)> written = open.EndsInItsPart
                ? _endsWritten.Values.SelectMany(w => w)
                : _endsWritten.TryGetValue((open.Page.EndSourcePosition, open.EndPlay), out var pagesEnd) ? pagesEnd : [];
            (string Part, int Bar, MusicXmlMeasure Measure, int Offset)? end = null;
            foreach (var w in written)
                if ((w.Part != open.Part) != open.EndsInItsPart
                    && (w.Bar > open.Bar || (w.Bar == open.Bar && w.Offset > open.Start.Offset))
                    && (end is not { } first || w.Bar < first.Bar || (w.Bar == first.Bar && w.Offset < first.Offset)))
                    end = w;
            // (A combined staff's hairpin met by a part's next one, whose own part ends it with
            // nothing: where the page ends it, as another part's end — _meetsHairpins.)
            if (end is null && open.EndsInItsPart && _meetsHairpins.Contains(open.Page)
                && _endsWritten.TryGetValue((open.Page.EndSourcePosition, open.EndPlay), out var others))
                foreach (var w in others)
                    if (w.Part != open.Part && (w.Bar > open.Bar || (w.Bar == open.Bar && w.Offset > open.Start.Offset))
                        && (end is not { } first || w.Bar < first.Bar || (w.Bar == first.Bar && w.Offset < first.Offset)))
                        end = w;
            var stop = WedgeStop(open);
            if (end is { } at && at.Bar < home.Measures.Count)
            {
                stop.Offset = at.Offset;
                home.Measures[at.Bar].Directions.Add(stop);
            }
            else if (open.EndsInItsPart && open.Bar < home.Measures.Count)
            {
                home.Measures[open.Bar].Directions.Add(stop);
                _barEndStops.Add((home.Measures[open.Bar], stop));
            }
        }
        _openWedges.Clear();
        // A hairpin nothing ends stops at its bar's line: the bar's length, now that it is whole.
        foreach (var (measure, stop) in _barEndStops)
        {
            int at = 0, length = 0;
            foreach (var n in measure.Notes)
            {
                if (n.RawElement != null || n.IsGrace || n.IsChord)
                    continue;
                at += n.IsBackup ? -n.Duration : n.Duration;
                length = Math.Max(length, at);
            }
            stop.Offset = length;
        }
        _barEndStops.Clear();
        foreach (var trill in _openTrills)
        {
            var last = trill.Home?.Measures.SelectMany(m => m.Notes)
                .LastOrDefault(n => n.RawElement == null && !n.IsBackup && !n.IsRest);
            last?.TrillLine.Add(WavyLine("stop", trill.Number, null));
        }
        _openTrills.Clear();
    }

    /// <summary>In the second or a later pass of a <c>repeat tremolo</c>, which is engraved once.</summary>
    private bool _inLaterTremoloPass;

    /// <summary>
    /// Folds the passes of a <c>repeat tremolo</c> into what MusicXML writes for it: the body once,
    /// each note with its share of the span and the whole span's <c>&lt;type&gt;</c>, a pair under
    /// <c>&lt;time-modification&gt;</c> 2:1 and <c>&lt;tremolo type="start|stop"&gt;</c>, one note
    /// under <c>type="single"</c>. The clock is unchanged. The sound-only spelling stays where the
    /// form is not one of these: a span crossing a bar, a span no single value spells, a body of
    /// more than two notes or holding anything but notes.
    /// </summary>
    /// <remarks>The last pass is the one kept, because a <c>~</c> in the body is open on it; a tie
    /// INTO the tremolo stands on the first pass, so it is carried across.</remarks>
    private void WriteTremoloOnce(MusicXmlMeasure? measure, int from, int passes, int start)
    {
        if (measure == null)
            return;
        var range = measure.Notes.Skip(from).ToList();
        if (passes < 1 || range.Any(n => n.RawElement != null || n.IsBackup || n.IsGrace
                || n.ActualNotes != null || n.Dots != 0))
            return;
        var heads = range.Where(n => !n.IsChord).ToList();
        int bodyHeads = heads.Count / passes;
        if (bodyHeads is not (1 or 2) || heads.Count != bodyHeads * passes)
            return;
        int span = heads.Sum(n => n.Duration);
        // In eighths of a quarter's quarter: the span's length whatever the score's divisions.
        (string Type, int Dots)? spanType = span * 4 % _divisions != 0 ? null : (span * 4 / _divisions) switch
        {
            24 => ("whole", 1),
            16 => ("whole", 0),
            12 => ("half", 1),
            8 => ("half", 0),
            6 => ("quarter", 1),
            4 => ("quarter", 0),
            3 => ("eighth", 1),
            2 => ("eighth", 0),
            _ => ((string, int)?)null,
        };
        int beams = BeamsOf(heads[0].Type);
        if (spanType is not { } written || beams == 0)
            return;
        // The first pass's marks stand on the body's notes, which now fill the whole span.
        foreach (var direction in measure.Directions.Where(d => d.Offset > start && d.Offset <= start + span / passes))
            direction.Offset = start + (direction.Offset - start) * passes;
        var kept = heads.Skip(heads.Count - bodyHeads).ToList();
        kept[0].TieStop |= heads[0].TieStop;
        measure.Notes.RemoveRange(from, measure.Notes.IndexOf(kept[0]) - from);
        for (int h = 0; h < bodyHeads; h++)
        {
            int at = measure.Notes.IndexOf(kept[h]);
            for (int i = at; i < measure.Notes.Count && (i == at || measure.Notes[i].IsChord); i++)
            {
                var note = measure.Notes[i];
                // A struck member keeps its own: one stroke, the first.
                if (note.IsStruck)
                {
                    // …under the head it draws: a quarter's, where the span's heads are longer.
                    if (written.Type != "eighth")
                        note.Type = "quarter";
                    note.Beams.Clear();
                    continue;
                }
                note.Duration = span / bodyHeads;
                note.Type = written.Type;
                note.Dots = written.Dots;
                note.Beams.Clear();
                if (bodyHeads == 2)
                {
                    note.ActualNotes = 2;
                    note.NormalNotes = 1;
                }
            }
            kept[h].Tremolo = (bodyHeads == 1 ? "single" : h == 0 ? "start" : "stop",
                bodyHeads == 1 ? beams - BeamsOf(written.Type) : beams);
        }
    }

    /// <summary>A value's beams (<c>16th</c> = 2), 0 for a quarter or longer.</summary>
    private static int BeamsOf(string? type) => type switch
    {
        "eighth" => 1,
        "16th" => 2,
        "32nd" => 3,
        "64th" => 4,
        "128th" => 5,
        _ => 0,
    };

    /// <summary>A stem tremolo (<c>c2:16</c>): as many marks as it adds to the note's own beams.</summary>
    private static void WriteStemTremolo(SyntaxTokenNode? tremolo, MusicXmlNote note)
    {
        if (tremolo != null && int.TryParse(tremolo.Text.TrimStart(':'), out int value) && value >= 8)
        {
            int beams = System.Numerics.BitOperations.Log2((uint)value) - 2;
            int marks = beams - BeamsOf(note.Type);
            if (marks > 0)
                note.Tremolo = ("single", marks);
        }
    }

    /// <summary>
    /// Adds a direction to the current measure at the position the stream has reached — the
    /// onset of the note about to be written, since a note's marks are read before it is
    /// added (<see cref="ProcessArticulations"/> precedes every <c>Notes.Add</c>). The measure
    /// writes its directions at its head with this as their <c>&lt;offset&gt;</c>
    /// (<see cref="MusicXmlDirection.Offset"/>): until 2026-09-29 every direction of a bar
    /// stood at its first beat (HANDOFF §1.1 第662 ⑹).
    /// </summary>
    private void AddDirection(MusicXmlDirection direction)
    {
        if (_currentMeasure == null || _inLaterTremoloPass)
            return;
        direction.Offset = CurrentMeasurePosition(_currentMeasure);
        if (direction.PedalType != null)
            direction.PedalStyle ??= _partPedalStyle;
        _currentMeasure.Directions.Add(direction);
    }

    /// <summary>The position the measure's note stream has reached, in divisions from the
    /// bar's head: the durations of its notes and rests, chord members and grace notes not
    /// counted, a backup subtracted.</summary>
    private static int CurrentMeasurePosition(MusicXmlMeasure measure)
    {
        int position = 0;
        foreach (var n in measure.Notes)
        {
            if (n.RawElement != null || n.IsGrace || n.IsChord)
                continue;
            position += n.IsBackup ? -n.Duration : n.Duration;
        }
        return position;
    }

    /// <summary>Direction-family compound marks attached to a note:
    /// pedal (@sustain / @!sustain / @sostenuto / @!sostenuto), ottava lines
    /// (@ottava / @ottava.bassa / @loco) and chord symbols (@chord(...)).
    /// Everything else stays with its specialized consumer.</summary>
    /// <param name="mark">The annotation.</param>
    /// <param name="noteTicks">The length of the note that carries it, in divisions — what the
    /// comma form of <c>@figuredBass</c> divides; 0 for a grace note or when none is known.</param>
    private void ProcessDirectionMark(MusicMarkSyntax mark, int noteTicks = 0)
    {
        // The chord symbol is read from the ANNOTATION, not from its dotted name:
        // its argument is a sub-language whose written text the argument node already
        // holds (VALUE_SITE_AUDIT §9.5.3 ⑴). A bare '@chord' names nothing HERE — the
        // symbol it derives from its notes is the collector's, not the exporter's —
        // and the empty string it answers with keeps it out of the <harmony> below,
        // exactly as `StartsWith("chord.")` did.
        // ⚠️ ChordSpelling.Canonical, deliberately: a <harmony> carries the chord as DATA and
        // BuildHarmony reads Lily#'s CANONICAL symbol back to build it, so a score that wrote
        // nothing at all — the default is LilyPond's symbols since 2026-09-12 — must not hand
        // this a "C°", which spells no
        // quality the parser knows. The rule `sectionLabels` and `partCombineText` keep: a
        // display switch moves the page, never MIDI and never MusicXML.
        // ⚠️ Only the TEXT is taken: a <harmony> has no typography to carry, so the raised
        // run the symbol would print with on the page (ChordSymbolText.SuperFrom) is the
        // page's and stops here, exactly as the spelling does.
        // ★ The chord DIAGRAM (owner's decisions 2026-09-28): the shape the page draws — one
        // WRITTEN for the tuning, or in a `chordDiagrams all` score the default (DiagramTuning:
        // the layout's, else the part's instrument, else the guitar; none under `chordDiagrams
        // none`), ChordAnnotation.Drawn — nested in
        // the <harmony> as its <frame>. A shape with no symbol
        // (`@chord(x32010)`) is named from its notes as the page names it; if they name
        // nothing there is no <harmony> for the <frame> to live in (MusicXML has no
        // free-standing frame) and nothing is written.
        if (_currentMeasure != null
            && LilySharp.Core.Semantics.ChordAnnotation.Of(mark) is { } words
            && WriteHarmony(words, mark))
            return;

        // Figured bass is read from the annotation too, and for the same reason: it is a
        // sub-language, so it parses the argument TOKENS (§9.5.3 ⑴). This used to sit in
        // the default arm of the dotted-name switch below, which is now left with the
        // marks that really are named by a dotted name.
        if (_currentMeasure != null
            && LilySharp.Core.Semantics.AnnotationValues.FigureGroups(mark) is { } groups
            && BuildFiguredBass(groups[0]) is { } figuredBass)
        {
            // A change of figure over one held note (`a2@figuredBass(4, 3)`, owner-approved
            // 2026-11-13): one <figured-bass> a group, each with the <duration> of its equal
            // share — MusicXML's own way to say it ("the optional duration element is used to
            // indicate changes of figures under a note", figured-bass in the 4.0 schema). A
            // share that is no whole number of divisions asks for finer ones (NeedDivisions),
            // as a tuplet's note does; on a grace note the first group stands alone (LYS1068).
            if (groups.Length > 1 && noteTicks > 0)
            {
                NeedDivisions(noteTicks, (long)groups.Length * _divisions);
                int given = 0;
                for (int g = 0; g < groups.Length; g++)
                {
                    if (BuildFiguredBass(groups[g]) is not { } part)
                        continue;
                    int upTo = (int)((long)noteTicks * (g + 1) / groups.Length);
                    part.Add(new System.Xml.Linq.XElement("duration", upTo - given));
                    given = upTo;
                    _currentMeasure.Notes.Add(new MusicXmlNote { RawElement = part });
                }
                return;
            }
            // <figured-bass> sits before its bass note, like <harmony>.
            _currentMeasure.Notes.Add(new MusicXmlNote { RawElement = figuredBass });
            return;
        }
        ProcessOtherDirectionMark(mark);
    }

    /// <summary>The <c>&lt;harmony&gt;</c> (and its <c>&lt;frame&gt;</c>) <paramref name="words"/>
    /// write at <paramref name="site"/> — an <c>@chord</c> mark's, or a <c>chord(…)</c> item's
    /// (owner's decision 2026-10-31) — as <see cref="ProcessDirectionMark"/> describes; false when
    /// they name nothing to write.</summary>
    private bool WriteHarmony(LilySharp.Core.Semantics.ChordAnnotation words, SyntaxNode site)
    {
        if (_currentMeasure == null)
            return false;
        {
            var diagramTuning = DiagramTuning();
            LilySharp.Core.Music.ChordStructure? derived = null;
            string? chordText =
                LilySharp.Core.Semantics.AnnotationValues.Chord(
                    words, LilySharp.Core.Semantics.ChordSpelling.Canonical, out var named)
                    is { Text.Length: > 0 } chordSymbol
                    ? chordSymbol.Text
                    : words.NamingShape(diagramTuning, _partTuning) is { } naming
                      && (derived = LilySharp.Core.Semantics.ChordAnnotation.NameFromFrets(
                          naming.Frets, naming.Tuning, _keyFifths)) != null
                        ? derived.PrintedSymbol(LilySharp.Core.Semantics.ChordSpelling.Canonical).Text
                        : null;
            // In a `chordDiagrams all` score every name draws: the written shape, else the
            // default of its chord (a symbol-less shape's, the one its frets name); a chord the
            // file's chordShapes table lists draws the table's shape (per the section the mark is in).
            // The score's own `transpose` moves the name with the notes; a written shape is the
            // written chord's (ChordAnnotation.DrawnMoved).
            var move = ScoreChordMove;
            if (move is { } m && (named ?? derived) is { } written)
            {
                if (named != null)
                    named = named.TransposedBy(m.Step, m.Alter);
                else
                    derived = written.TransposedBy(m.Step, m.Alter);
                chordText = (named ?? derived)!.PrintedSymbol(LilySharp.Core.Semantics.ChordSpelling.Canonical).Text;
            }
            var diagram = diagramTuning is not { } dt ? null
                : move != null && (named ?? derived) is { } movedChord
                    ? words.DrawnMoved(dt, DiagramsAll, movedChord, DiagramTable,
                        DiagramTable != null ? Semantics.ChordDiagramScores.SectionNameOf(site) : null, DiagramCapo)
                    : words.Drawn(dt, DiagramsAll, derived, DiagramTable,
                        DiagramTable != null ? Semantics.ChordDiagramScores.SectionNameOf(site) : null, DiagramCapo);
            if (chordText != null)
            {
                if (BuildHarmony(chordText, named ?? derived) is { } harmony)
                {
                    // The @chord's own diagram, else a @diagram on the same note — both nest
                    // inside the harmony (MusicXML <frame> is a harmony child).
                    string? fspec = diagram != null
                        ? diagram.FrameSpec
                        : _noteFrameSpec;
                    if (fspec != null && BuildFrame(fspec) is { } frameEl)
                        harmony.Add(frameEl);
                    _currentMeasure.Notes.Add(new MusicXmlNote { RawElement = harmony });
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>The direction-family marks after the chord symbol and the figures
    /// (<see cref="ProcessDirectionMark"/>): free text, a rehearsal mark, the dotted names.</summary>
    private void ProcessOtherDirectionMark(MusicMarkSyntax mark)
    {

        // Free text and the rehearsal mark ON A NOTE (2026-09-29, HANDOFF §1.1 第672's hole:
        // both fell through to the one-word table below, whose names they are not, and
        // were dropped in silence). Each is read from the ANNOTATION like the chord and the
        // figures above, by the same reader the page draws from
        // (MeasureCollector.Annotations: `@text` is a TextScript, below unless `.up`;
        // `@mark` a RehearsalMark, above). A direction at the note's own offset, as the
        // dynamics are. On a multi-measure rest the text stands on the run's first bar,
        // which is the bar the page prints it in.
        if (_currentMeasure != null
            && LilySharp.Core.Semantics.AnnotationValues.Text(mark) is { } freeText)
        {
            AddDirection(new MusicXmlDirection
            {
                Words = freeText,
                Placement = mark.ForcedAbove == true ? "above" : "below",
            });
            return;
        }
        if (_currentMeasure != null
            && LilySharp.Core.Semantics.AnnotationValues.Rehearsal(mark, out _) is { } rehearsal)
        {
            AddDirection(new MusicXmlDirection { Rehearsal = rehearsal });
            return;
        }

        // '@!X' is a TERMINATOR, and its NAME is the name of what it ENDS — so handing it to
        // the table below would emit that thing's START: '@!ottava' would OPEN an octave
        // shift. The families are told apart here instead.
        if (mark.IsSpanEnd)
        {
            // ⚠️ EVERY TERMINATOR MUSICXML HAS A SPELLING FOR MUST BE ANSWERED HERE, because
            // the moment a family gains '@!' its stop stops arriving at the table below. Both
            // of these used to be ordinary marks the table answered — '@loco' and
            // '@!sustain' — and both would have been dropped in silence by an early return.
            if (_currentMeasure != null)
                switch (Svg.Model.MusicMarkItem.ParseSpanEndName(mark.Name))
                {
                    // The end INCLUDES its note (owner's decision 2026-10-28): the stop stands
                    // where the note ends, after it — where MusicXML's own stop stands.
                    case Svg.Model.MusicMarkType.OttavaStop:
                    {
                        var stop = new MusicXmlDirection { OctaveShiftType = "stop", OctaveShiftSize = _octaveShiftSize };
                        AddDirection(stop);
                        stop.Offset += _markedNoteLength;
                        break;
                    }
                    // MusicXML has ONE pedal stop for the sustain and the sostenuto.
                    case Svg.Model.MusicMarkType.SustainOff:
                        AddDirection(new MusicXmlDirection { PedalType = "stop", Placement = "below" });
                        if (_pedalPart != null)
                            _sustainDown.Remove(_pedalPart);
                        break;
                    case Svg.Model.MusicMarkType.SostenutoOff:
                        AddDirection(new MusicXmlDirection { PedalType = "stop", Placement = "below", PedalStyle = _partSostenutoStyle });
                        break;
                    // The una corda is no MusicXML pedal: its release is the words a score
                    // prints, as its start is (ProcessDirectionName; 2026-09-29 — it used to
                    // be a <pedal type="stop"> with no start before it).
                    case Svg.Model.MusicMarkType.UnaCordaOff:
                        AddDirection(new MusicXmlDirection { Words = "tre corde", Placement = "below", SoftPedal = false });
                        break;
                    // '@!cresc' / '@!decresc' / '@!dim' (LilyPond's \!): the wedge runs to this
                    // note's right edge (SYNTAX_REFERENCE), so the stop stands where the note ends.
                    // Until 2026-11-04 it stood at the note's start, a note short.
                    // It ends the hairpins the page ends at it (EndWedgesAt), and no other.
                    case Svg.Model.MusicMarkType.HairpinStop:
                        if (EndWedgesAt(mark.SourceStart, _markedNoteLength))
                            _line.HairpinEnds();
                        break;
                    // The end of a palm mute, a let ring or a barre (2026-11-13): the bracket's
                    // stop, where the note it is written on ends.
                    case Svg.Model.MusicMarkType.TextSpanStop
                        when Svg.Model.MusicMarkItem.TextSpanFamilyOf(mark.Name) is var line and not Svg.Model.TextSpanFamily.Text:
                    {
                        var stop = new MusicXmlDirection { GuitarLineType = "stop", GuitarLineNumber = (int)line };
                        AddDirection(stop);
                        stop.Offset += _markedNoteLength;
                        break;
                    }
                    // The general text spanner's end is WriteTextSpan's, read before this.
                }
            return;
        }

        // '@barre(7)': its label, and the line's start when an '@!barre' closes it — with none
        // it is the label on its one note (TextSpannerEngraver.PairTextSpanners).
        if (_currentMeasure != null && LilySharp.Core.Semantics.AnnotationValues.Barre(mark) is { } barre)
        {
            AddDirection(new MusicXmlDirection
            {
                Words = Svg.Model.MusicMarkItem.BarreText(barre.Fret, barre.Half),
                GuitarLineNumber = (int)Svg.Model.TextSpanFamily.Barre,
                GuitarLineType = LilySharp.Core.Semantics.SpanNames.EndOf(mark) != null ? "start" : null,
            });
            return;
        }

        ProcessDirectionName(mark.MarkName);
    }

    private void ProcessDirectionName(string name)
    {
        if (_currentMeasure == null) return;
        // A playing-technique word (@pizz → "pizz.": Semantics.PlayingTechniques): the words the page prints, above.
        if (LilySharp.Core.Semantics.PlayingTechniques.Printed(name) is { } techniqueText)
        {
            AddDirection(new MusicXmlDirection { Words = techniqueText, Placement = "above" });
            return;
        }
        // Matched as written: names are case-sensitive (owner's decision 2026-09-27).
        switch (name)
        {
            // An '@sustain' while the pedal is down is a change — lifted and taken again, as the
            // page draws its notch and the MIDI plays it. A <pedal type="change"> where the part's
            // pedal draws a line; where it is the signs alone (MusicXML: change is for lines), the
            // stop and the start. Until 2026-11-22 it was a second start with no stop before it
            // (evaluation 5, piano r-10).
            case "sustain":
                if (_pedalPart != null && !_sustainDown.Add(_pedalPart))
                {
                    if (_partPedalStyle == "text")
                        AddDirection(new MusicXmlDirection { PedalType = "stop", Placement = "below" });
                    else
                    {
                        AddDirection(new MusicXmlDirection { PedalType = "change", Placement = "below" });
                        break;
                    }
                }
                AddDirection(new MusicXmlDirection { PedalType = "start", Placement = "below" });
                break;
            case "sostenuto":
                AddDirection(new MusicXmlDirection { PedalType = "sostenuto", Placement = "below", PedalStyle = _partSostenutoStyle });
                break;
            // The una corda (2026-09-29, HANDOFF §1.1 第662 ⑴ — it wrote nothing): MusicXML
            // has no pedal type for it, so it is the words a score prints, and '@treCorde' —
            // its release written as a word rather than as '@!' — the same words as '@!unaCorda'.
            // Since 2026-11-13 the direction also SAYS it: <sound soft-pedal="yes"/> … "no"
            // (MusicXmlDirection.SoftPedal — there is no <pedal type="soft"> in MusicXML 4.0).
            case "unaCorda":
                AddDirection(new MusicXmlDirection { Words = "una corda", Placement = "below", SoftPedal = true });
                break;
            case "treCorde":
                AddDirection(new MusicXmlDirection { Words = "tre corde", Placement = "below", SoftPedal = false });
                break;
            // The palm mute and the let ring (owner-approved 2026-11-13, grammar evaluation 3):
            // the word and a dashed bracket, closed by the stop '@!palmMute' / '@!letRing' writes.
            case "palmMute":
            case "letRing":
                AddDirection(new MusicXmlDirection
                {
                    Words = Svg.Model.MusicMarkItem.TextSpanSugarText(name),
                    GuitarLineType = "start",
                    GuitarLineNumber = (int)Svg.Model.MusicMarkItem.TextSpanFamilyOf(name),
                });
                break;
            case "8va":
                // 8va above: MusicXML octave-shift "down" (written an octave
                // below the sounding pitch).
                _octaveShiftSize = 8;
                AddDirection(new MusicXmlDirection { OctaveShiftType = "down" });
                break;
            case "8vb":
                _octaveShiftSize = 8;
                AddDirection(new MusicXmlDirection { OctaveShiftType = "up", Placement = "below" });
                break;
            // The quindicesima (2026-09-29, 第662 ⑴): the same line two octaves wide — size 15,
            // on its stop too.
            case "15ma":
                _octaveShiftSize = 15;
                AddDirection(new MusicXmlDirection { OctaveShiftType = "down", OctaveShiftSize = 15 });
                break;
            case "15mb":
                _octaveShiftSize = 15;
                AddDirection(new MusicXmlDirection { OctaveShiftType = "up", OctaveShiftSize = 15, Placement = "below" });
                break;
        }
    }

    /// <summary>The size of the octave line running (8, or 15 for a quindicesima): what its
    /// <c>@!ottava</c> stop is written with.</summary>
    private int _octaveShiftSize = 8;

    /// <summary>A &lt;figured-bass&gt; from a parsed continuo figure group. Each
    /// figure emits a &lt;figure-number&gt; with the accidental as a &lt;suffix&gt;
    /// (6♯), a bare accidental as a &lt;prefix&gt;, and a held figure as
    /// &lt;extend&gt;. Element order follows the MusicXML DTD: prefix, number,
    /// suffix, extend.</summary>
    private static System.Xml.Linq.XElement? BuildFiguredBass(
        System.Collections.Immutable.ImmutableArray<LilySharp.Core.Svg.Model.FiguredBassFigure> figures)
    {
        if (figures.IsDefaultOrEmpty)
            return null;

        var fb = new System.Xml.Linq.XElement("figured-bass");
        foreach (var f in figures)
        {
            var figure = new System.Xml.Linq.XElement("figure");
            string? acc = f.Alteration switch
            {
                1 => "sharp",
                -1 => "flat",
                2 => "natural",
                _ => null,
            };
            if (f.Held)
                figure.Add(new System.Xml.Linq.XElement("extend",
                    new System.Xml.Linq.XAttribute("type", "continue")));
            else if (f.Number > 0)
            {
                figure.Add(new System.Xml.Linq.XElement("figure-number", f.Number));
                if (acc != null)
                    figure.Add(new System.Xml.Linq.XElement("suffix", acc));
            }
            else if (acc != null)
                figure.Add(new System.Xml.Linq.XElement("prefix", acc));
            else
                continue;

            fb.Add(figure);
        }
        return fb.HasElements ? fb : null;
    }

    /// <summary>&lt;harmony&gt; from a chord display text ("Cm7", "B♭maj7",
    /// "C/E"): root step + alter, a kind from the common-suffix map, optional bass. A
    /// quality the map lacks is written from its TONES when <paramref name="chord"/> gives
    /// them (session 967, HANDOFF §2 E ⑹ (a) ④): the nearest base kind, then one
    /// <c>&lt;degree&gt;</c> per tone added, altered or taken away — <c>C7♭9</c> is
    /// <c>dominant</c> + degree 9 add −1, <c>C9sus4</c> is <c>suspended-fourth</c> + 7 and 9
    /// added, <c>C7omit3</c> is <c>dominant</c> − 3 — with the printed suffix as the kind's
    /// <c>text</c>. Only a quality with no tone set keeps kind "other".</summary>
    /// <remarks>
    /// MusicXML 4.0 harmony.mod: a degree-alter of type <c>add</c> is relative to a DOMINANT
    /// chord (major and perfect intervals, a minor seventh), of type <c>alter</c> or
    /// <c>subtract</c> relative to the degree the kind already holds — which is why the
    /// seventh's natural is 10 semitones here and the kind's own fifth is the base of a ♭5.
    /// </remarks>
    private static System.Xml.Linq.XElement? BuildHarmony(string chordText, LilySharp.Core.Music.ChordStructure? chord = null)
    {
        string text = chordText;
        string? bass = null;
        // The bass's slash, not a 6/9 chord's own (F6/9, 2026-11-13).
        int slash = LilySharp.Core.Music.ChordSymbolText.BassSlash(text);
        if (slash > 0)
        {
            bass = text[(slash + 1)..];
            text = text[..slash];
        }
        if (text.Length == 0 || text[0] < 'A' || text[0] > 'G')
            return null;
        string rootStep = text[..1];
        int rootAlter = 0;
        int qi = 1;
        if (text.Length > 1 && (text[1] == '♭' || text[1] == 'b')) { rootAlter = -1; qi = 2; }
        else if (text.Length > 1 && (text[1] == '♯' || text[1] == '#')) { rootAlter = 1; qi = 2; }
        string suffix = text[qi..];

        string kind = suffix switch
        {
            "" => "major",
            "m" => "minor",
            "7" => "dominant",
            "m7" => "minor-seventh",
            "maj7" => "major-seventh",
            "dim" => "diminished",
            "dim7" => "diminished-seventh",
            "aug" => "augmented",
            "sus4" => "suspended-fourth",
            "sus2" => "suspended-second",
            "6" => "major-sixth",
            "m6" => "minor-sixth",
            "9" => "dominant-ninth",
            "maj9" => "major-ninth",
            "m9" => "minor-ninth",
            "mmaj7" => "major-minor",
            _ => "other",
        };

        var root = new System.Xml.Linq.XElement("root",
            new System.Xml.Linq.XElement("root-step", rootStep));
        if (rootAlter != 0)
            root.Add(new System.Xml.Linq.XElement("root-alter", rootAlter));

        // A quality the map lacks, and every ASSEMBLED one (its printed suffix may read as a
        // mapped kind — C7omit3 prints "7" — while its tones say more).
        List<System.Xml.Linq.XElement>? degrees = null;
        if ((kind == "other" || chord?.Formula != null) && chord is { RawSuffix: null } && chord.ToneSpecs.Count > 0)
            kind = HarmonyKindOf(chord.ToneSpecs, out degrees);
        var kindEl = new System.Xml.Linq.XElement("kind", kind);
        if (kind == "other" || degrees != null)
            kindEl.Add(new System.Xml.Linq.XAttribute("text", suffix));

        var harmony = new System.Xml.Linq.XElement("harmony", root, kindEl);
        if (bass is { Length: > 0 } && bass[0] >= 'A' && bass[0] <= 'G')
        {
            var bassEl = new System.Xml.Linq.XElement("bass",
                new System.Xml.Linq.XElement("bass-step", bass[..1]));
            if (bass.Length > 1 && (bass[1] == '♭' || bass[1] == 'b'))
                bassEl.Add(new System.Xml.Linq.XElement("bass-alter", -1));
            else if (bass.Length > 1 && (bass[1] == '♯' || bass[1] == '#'))
                bassEl.Add(new System.Xml.Linq.XElement("bass-alter", 1));
            harmony.Add(bassEl);
        }
        if (degrees != null)
            foreach (var degree in degrees)
                harmony.Add(degree);
        return harmony;
    }

    /// <summary>The MusicXML kind nearest a tone set, and the degrees that make up the
    /// difference (<see cref="BuildHarmony"/>'s remark): the base is chosen by the third
    /// (or the suspension), the fifth and the seventh; every other tone is an addition
    /// relative to the dominant chord's intervals; a fifth the base does not have is an
    /// alteration of it; a third or fifth not sounded is subtracted.</summary>
    private static string HarmonyKindOf(IReadOnlyList<LilySharp.Core.Music.ChordToneSpec> tones,
        out List<System.Xml.Linq.XElement> degrees)
    {
        degrees = new();
        var bySt = new Dictionary<int, int>();
        foreach (var t in tones)
            bySt[t.DiatonicStep] = t.Semitone;
        int? third = bySt.TryGetValue(2, out int th) ? th : null;
        int? fifth = bySt.TryGetValue(4, out int fi) ? fi : null;
        int? seventh = bySt.TryGetValue(6, out int se) ? se : null;
        var used = new HashSet<int> { 0 };

        string kind;
        int baseFifth = 7;
        int? baseSeventh = null;
        if (third == null && seventh == null && fifth == 7 && tones.Count == 2)
        {
            kind = "power";
        }
        else if (third == null && (bySt.ContainsKey(3) || bySt.ContainsKey(1)))
        {
            // A suspension: the fourth wins when both are there (the second is then added).
            bool four = bySt.ContainsKey(3);
            kind = four ? "suspended-fourth" : "suspended-second";
            used.Add(four ? 3 : 1);
        }
        else
        {
            int t3 = third ?? 4;
            (kind, baseFifth, baseSeventh) = (t3, seventh, fifth) switch
            {
                (4, null, 8) => ("augmented", 8, (int?)null),
                (3, null, 6) => ("diminished", 6, (int?)null),
                (3, 10, 6) => ("half-diminished", 6, (int?)10),
                (4, 10, 8) => ("augmented-seventh", 8, (int?)10),
                (3, 9, _) => ("diminished-seventh", 6, (int?)9),
                (4, 10, _) => ("dominant", 7, (int?)10),
                (4, 11, _) => ("major-seventh", 7, (int?)11),
                (3, 10, _) => ("minor-seventh", 7, (int?)10),
                (3, 11, _) => ("major-minor", 7, (int?)11),
                (3, _, _) => ("minor", 7, (int?)null),
                _ => ("major", 7, (int?)null),
            };
            if (third != null)
                used.Add(2);
            else
                degrees.Add(Degree(3, 0, "subtract"));
            if (seventh != null && baseSeventh == null)
            {
                // A seventh on a triad base (a diminished-seventh's base is its own).
                degrees.Add(Degree(7, seventh.Value - 10, "add"));
                used.Add(6);
            }
            else if (seventh is int written && baseSeventh is int ofKind)
            {
                if (written != ofKind)
                    degrees.Add(Degree(7, written - ofKind, "alter"));
                used.Add(6);
            }
        }
        if (fifth == null)
            degrees.Add(Degree(5, 0, "subtract"));
        else
        {
            if (fifth != baseFifth)
                degrees.Add(Degree(5, fifth.Value - baseFifth, "alter"));
            used.Add(4);
        }
        if (kind is "suspended-fourth" or "suspended-second" or "power")
        {
            if (seventh != null)
            {
                degrees.Add(Degree(7, seventh.Value - 10, "add"));
                used.Add(6);
            }
        }
        // Everything else is added, relative to the dominant chord's intervals.
        foreach (var t in tones)
            if (!used.Contains(t.DiatonicStep))
                degrees.Add(Degree(t.DiatonicStep + 1, t.Semitone - DominantInterval(t.DiatonicStep), "add"));
        return kind;

        static System.Xml.Linq.XElement Degree(int value, int alter, string type)
            => new("degree",
                new System.Xml.Linq.XElement("degree-value", value),
                new System.Xml.Linq.XElement("degree-alter", alter),
                new System.Xml.Linq.XElement("degree-type", type));

        // The dominant chord's semitones by 0-based step: the major scale, a minor seventh.
        static int DominantInterval(int step)
        {
            int[] major = [0, 2, 4, 5, 7, 9, 10];
            return major[step % 7] + 12 * (step / 7);
        }
    }

    /// <summary>&lt;frame&gt; from a diagram spec ("x32010", LOW string
    /// first): frame-note per sounding string (string 1 = highest pitch),
    /// muted strings omitted per the schema.</summary>
    /// <remarks>
    /// The fret is read by the page's one reader (<c>FretFrameGeometry.FretAt</c>), so the
    /// frets 10–15 a chosen voicing can use (spelled a–f inside the spec) come out as numbers.
    /// <c>frame-frets</c> is the rows the page draws and <c>first-fret</c> the fret they start
    /// at when the shape is shifted (the page's "Nfr" label) — MusicXML's own spelling of both.
    /// A predefined shape's detail (the spec's suffix, <c>FretFrameGeometry.Detailed</c>) is
    /// data the frame carries whole: each fingered note's <c>&lt;fingering&gt;</c>, and a barre's
    /// <c>&lt;barre type="start"&gt;</c> on its lowest-pitched string (the highest string
    /// number) and <c>stop</c> on its highest — MusicXML's frame-note children in schema order.
    /// </remarks>
    private static System.Xml.Linq.XElement? BuildFrame(string spec)
    {
        int strings = Svg.Layout.FretFrameGeometry.Strings(spec);
        if (strings < 4) return null;
        var frame = new System.Xml.Linq.XElement("frame",
            new System.Xml.Linq.XElement("frame-strings", strings),
            new System.Xml.Linq.XElement("frame-frets", Svg.Layout.FretFrameGeometry.RowCount(spec)));
        if (Svg.Layout.FretFrameGeometry.BaseFret(spec) is > 1 and var firstFret)
            frame.Add(new System.Xml.Linq.XElement("first-fret", firstFret));
        var barres = Svg.Layout.FretFrameGeometry.Barres(spec);
        for (int i = 0; i < strings; i++)
        {
            int fret = Svg.Layout.FretFrameGeometry.FretAt(spec, i);
            if (fret < 0) continue;
            var note = new System.Xml.Linq.XElement("frame-note",
                new System.Xml.Linq.XElement("string", strings - i),
                new System.Xml.Linq.XElement("fret", fret));
            if (fret > 0 && Svg.Layout.FretFrameGeometry.FingerAt(spec, i) is > 0 and var finger)
                note.Add(new System.Xml.Linq.XElement("fingering", finger));
            foreach (var b in barres)
                if (b.From == i || b.To == i)
                    note.Add(new System.Xml.Linq.XElement("barre",
                        new System.Xml.Linq.XAttribute("type", b.From == i ? "start" : "stop")));
            frame.Add(note);
        }
        return frame;
    }

    // ---- chord rows as <harmony> (owner's decisions 2026-09-29, HANDOFF §2 K5 ①) ------------
    //
    // MusicXML has no chord-only part: a <harmony> lives in a part's <measure> at a musical
    // position. So a placed `chords NAME` row is written into the part of the staff DIRECTLY
    // UNDER it in the score's order (the next staff after the row, else the score's first —
    // the page's own rule, "a row directly above a staff aligns over it"), each symbol at its
    // slot's <offset> from the bar's head; a lead sheet with no staff at all gets a part of
    // whole rests named "ROW (chords)" (the MIDI's track name) to hold them. An @chord of the
    // SAME chord at the SAME moment is dropped (the page joins the two names on one line); a
    // different one stands beside the row's. A rest (N.C.) and a leading '.' write nothing,
    // as a rest carrying no symbol writes no harmony. Every written symbol is written again
    // (`C | C |` is two harmonies), as the MIDI strikes it again. The harmony is the SOUNDING
    // chord (a degree resolved in the key at its bar, a capo score's written name); the
    // <frame> is the shape the page draws under the symbol (ChordShapes.Drawn on the target
    // staff's tuning — pressed, under a capo), fingers and barre included.
    // LILYSHARP-OWN: LilyPond's ChordNames context is engraved and exports nothing; MusicXML's
    // own lead sheets carry their harmonies in the melody's part, which is what this mirrors.

    /// <summary>One placed chord row's bars in one printed play, with the section state its
    /// symbols are read in (the meter the section opens with, and of each of its bars for the
    /// slot grid — <see cref="Meters"/>; key for a degree; the pickup that cuts its first bar).</summary>
    private sealed record PendingChordRow(int Play, string Row, List<SyntaxNode> Items,
        int Beats, int BeatType, Fraction? Pickup, int TonicStep, int Sharps,
        (int Fifths, string Mode, string? Custom) Key, IReadOnlyList<(int Beats, int BeatType)> Meters)
    {
        /// <summary>The score's meter at bar <paramref name="bar"/> of the play
        /// (<see cref="Svg.Collector.SectionMeterPlan.MeterOfBar"/>): a <c>time</c> a part writes
        /// inside the section moves the grid of the bars from there. Past the bars the section
        /// prints, the last holds. Until 2026-11-07 every bar took the opening meter, so a row's
        /// <c>G . A</c> under a <c>time 3/4</c> written in the music put A at offset 8/3 of a
        /// 3-beat bar (Lab sessions/p1120/probe/m-flat).</summary>
        public (int Beats, int BeatType) MeterOf(int bar)
            => Meters.Count == 0 ? (Beats, BeatType) : Meters[Math.Min(bar, Meters.Count - 1)];

        /// <summary>The key the row's degrees are read in at bar <paramref name="bar"/>: the play's,
        /// then the row's own <c>key</c> from its bar (owner's decision 2026-11-16).</summary>
        public (int TonicStep, int Sharps) KeyOf(int bar)
        {
            var key = (TonicStep, Sharps);
            foreach (var (at, k) in ChordRowBarLines.KeysAtBars(Items))
                if (at <= bar && ChordRowBarLines.KeyOf(k) is { } own)
                    key = own;
            return key;
        }
    }

    private readonly List<PendingChordRow> _pendingChordRows = new();

    /// <summary>
    /// The repeat signs and endings a chords row writes, on the measures of its play
    /// (<paramref name="measureAt"/>, by bar of the play; null past them): a <c>|:</c> opens the
    /// bar after it, a <c>:|</c> closes the bar before it with its <c>*N</c>, and an ending
    /// brackets the bars from its <c>[N.</c> to its <c>]</c>, its <c>:|</c> or the next ending
    /// (docs/inline-repeat-design.md §3.2: the signs are the score's, whichever voice writes
    /// them — <see cref="SpreadRepeatSignsToEveryPart"/> then gives them to every part).
    /// MEASURED before (2026-11-14, Lab sessions/p1244/probe/f-chords, i-chordvolta): a row's
    /// signs were not written at all, while the page drew them and the MIDI played them.
    /// </summary>
    /// <remarks>The bars are counted by <see cref="ChordRowBarLines"/>, as <see cref="RowBars"/>
    /// counts them. A row's ending stands flat among its chords (an empty
    /// <see cref="InlineVoltaSyntax"/> and a <see cref="VoltaEndSyntax"/>).</remarks>
    private void WriteRowSigns(IReadOnlyList<SyntaxNode> items, Func<int, MusicXmlMeasure?> measureAt)
    {
        int bars = 0;
        bool holds = false;
        (string Passes, int From)? open = null;
        void Close(bool stops)
        {
            int to = bars + (holds ? 1 : 0);
            if (open is { } ending && to > ending.From && measureAt(ending.From) is { } first && measureAt(to - 1) is { } last)
            {
                first.EndingStartNumbers ??= ending.Passes;
                if (last.EndingStopNumbers == null)
                    (last.EndingStopNumbers, last.EndingStopType) = (ending.Passes, stops ? "stop" : "discontinue");
            }
            open = null;
        }
        // The endings that follow another with no ':|' between them: the one before goes back.
        var unsaid = ChordRowBarLines.EndingsAfterAnUnsaidRepeat(items);
        foreach (var item in items)
        {
            switch (item)
            {
                case BarlineSyntax line:
                    if (ChordRowBarLines.Closes(line, holds))
                        bars++;
                    holds = false;
                    var kind = line.BarToken.Kind;
                    if (kind is SyntaxKind.RepeatEndBar or SyntaxKind.RepeatBothBar)
                    {
                        Close(stops: true);
                        if (measureAt(bars - 1) is { } closed)
                        {
                            closed.RepeatBackward = true;
                            if (line.HasExplicitRepeatCount && line.RepeatCount > closed.RepeatTimes)
                                closed.RepeatTimes = line.RepeatCount;
                        }
                    }
                    if (kind is SyntaxKind.RepeatStartBar or SyntaxKind.RepeatBothBar && measureAt(bars) is { } opened)
                        opened.RepeatForward = true;
                    break;
                case ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax:
                    holds = true;
                    break;
                // A `tempo` at a bar's head (owner's decision 2026-11-16): the score's, a direction
                // at the head of the bar it opens, as a part's music writes one.
                case TempoDeclarationSyntax tempo when !holds && measureAt(bars) is { } head:
                    {
                        var was = _currentMeasure;
                        _currentMeasure = head;
                        int before = head.Directions.Count;
                        ProcessTempo(tempo);
                        for (int d = before; d < head.Directions.Count; d++)
                            head.Directions[d].Offset = 0;
                        _currentMeasure = was;
                    }
                    break;
                case InlineVoltaSyntax ending:
                    Close(stops: false);
                    if (unsaid.Contains(ending) && !holds && measureAt(bars - 1) is { } wentBack)
                        wentBack.RepeatBackward = true;
                    if (string.Join(",", ending.Numbers) is { Length: > 0 } passes)
                        open = (passes, bars + (holds ? 1 : 0));
                    break;
                case VoltaEndSyntax end:
                    // With no bar line after it, it closes its bar (ChordRowBarLines.EndCloses).
                    if (ChordRowBarLines.EndCloses(end, holds))
                        (bars, holds) = (bars + 1, false);
                    Close(stops: true);
                    break;
            }
        }
        Close(stops: false);
    }
    private FlatChordRows _flatRows = FlatChordRows.None;
    /// <summary>The measure index a part's bars of a printed play begin at.</summary>
    private readonly Dictionary<(string Part, int Play), int> _playStartMeasure = new();
    private HashSet<string> _placedChordRows = new(StringComparer.Ordinal);
    private RenderSpec? _playedSpec;

    /// <summary>Remembers a placed row's bars of the section being emitted, with the section's
    /// meter (its opening one, and each bar's — <see cref="PendingChordRow.MeterOf"/>), key
    /// and pickup — the state <see cref="EmitPartMusic"/> applies to its parts (the section's
    /// header, else the score's home).</summary>
    private void RememberChordRow(string sectionName, string row, IEnumerable<SyntaxNode> items)
    {
        int beats = _bars.Meter.Beats, beatType = _bars.Meter.BeatType;
        if (_sectionTime is { } st)
        {
            if (!st.IsSenzaMisura)
                (beats, beatType) = (st.Beats, st.BeatType);
        }
        else if (!_bars.HomeSenzaMisura)
            (beats, beatType) = (_bars.HomeMeter.Beats, _bars.HomeMeter.BeatType);
        var (fifths, mode, custom) = _homeKey ?? (_keyFifths, _keyMode, _keyCustomXml);
        var tonic = _homeTonic;
        if (_sectionKey is { } sk)
        {
            tonic = KeyTonic.Of(sk);
            if (sk.IsCustom)
                (fifths, custom) = (0, LilySharp.Core.Svg.Model.KeySignature.EncodeCustom(sk.CustomAlterations));
            else
            {
                mode = sk.Mode.Text.ToLowerInvariant();
                fifths = KeySpelling.SharpsFor(sk.Pitch?.ToFullString().Trim().ToLower() ?? "", mode) ?? 0;
                custom = null;
            }
        }
        var list = items.ToList();
        int bars = RowBars(list).Count;
        var meters = new List<(int Beats, int BeatType)>(bars);
        for (int k = 0; k < bars; k++)
            meters.Add(_meterPlan.MeterOfBar(sectionName, k, (beats, beatType)));
        _pendingChordRows.Add(new PendingChordRow(_xmlPlaySerial, row, list, beats, beatType,
            _sectionPartial?.ToFraction(), tonic.Valid ? tonic.Step : 0, fifths, (fifths, mode, custom), meters));
    }

    /// <summary>A row's items split into bars, as the page and the MIDI split them
    /// (<c>MidiExporter.PlayChordRow</c>): every bar line closes a bar — a <c>|</c> opening the
    /// run closes an EMPTY one — except <c>|:</c>, which only closes what is pending.</summary>
    private static List<List<SyntaxNode>> RowBars(IReadOnlyList<SyntaxNode> items)
    {
        var bars = new List<List<SyntaxNode>>();
        var bar = new List<SyntaxNode>();
        foreach (var item in items)
        {
            if (item is BarlineSyntax barline)
            {
                if (ChordRowBarLines.Closes(barline, bar.Count > 0))
                {
                    bars.Add(bar);
                    bar = new List<SyntaxNode>();
                }
                continue;
            }
            if (item is VoltaEndSyntax end && ChordRowBarLines.EndCloses(end, bar.Count > 0))
            {
                bars.Add(bar);
                bar = new List<SyntaxNode>();
                continue;
            }
            if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
                bar.Add(item);
        }
        if (bar.Count > 0)
            bars.Add(bar);
        // A `%` bar (owner's decision 2026-11-16) is the bar before it again: its harmonies are
        // written again, as a reader plays them.
        for (int k = 1; k < bars.Count; k++)
            if (bars[k] is [PercentMarkSyntax])
                bars[k] = bars[k - 1];
        return bars;
    }

    /// <summary>
    /// The part a row's harmonies go to. A part written with a <c>&lt;transpose&gt;</c> carries its
    /// harmonies in written pitch and a reader shows them as that part's player reads them, so the
    /// harmonies go where the page agrees (owner's decision 2026-10-28, <see cref="Semantics.ChordTrackPitch"/>):
    /// the part the row or its track is <c>for</c>, when the score engraves it; else, among the
    /// staff the row is folded over, the first staff after it and the score's first staff, the
    /// first that does not transpose — and failing that, the first of them. Null when the score
    /// engraves no staff at all (<paramref name="scoreHasStaff"/> false: a lead sheet, whose row
    /// gets a part of its own).
    /// </summary>
    private string? RowTargetPart(string row, out bool scoreHasStaff)
    {
        scoreHasStaff = false;
        if (_playedSpec is not { } spec)
            return null;
        var items = spec.Items;
        int rowAt = -1;
        string? rowFor = null, folded = null;
        for (int i = 0; i < items.Length; i++)
        {
            if (rowAt < 0 && items[i] is ChordRowSpec r && r.PartName == row)
            {
                rowAt = i;
                rowFor = r.For;
            }
            if (folded == null && items[i] is SingleStaffSpec { Staff.WithChords: { } attached } s && attached == row)
            {
                folded = s.Staff.VoiceName;
                rowFor ??= s.Staff.ChordFor;
            }
        }
        var engraved = new List<(int At, string Name)>();
        for (int i = 0; i < items.Length; i++)
            if (FirstEngravedPart(items[i]) is { } name)
                engraved.Add((i, name));
        scoreHasStaff = engraved.Count > 0;
        if (!scoreHasStaff)
            return null;
        if (_root != null && Semantics.ChordTrackPitch.ReaderOfRow(_root, row, rowFor) is { } reader
            && spec.BindsVoice(reader))
            return reader;
        var candidates = new List<string>();
        if (folded != null)
            candidates.Add(folded);
        if (engraved.FirstOrDefault(e => e.At > rowAt).Name is { } after)
            candidates.Add(after);
        candidates.Add(engraved[0].Name);
        foreach (var name in candidates)
            if (WrittenDrop(PartHeaderDefaults.Read(_root == null ? null : Semantics.ConcertPitch.FindPart(_root, name)).TranspositionSemitones) == 0)
                return name;
        return candidates[0];
    }

    /// <summary>The first part a score item engraves on a staff, or null (a row, an ossia).</summary>
    private static string? FirstEngravedPart(RenderItemSpec item) => item switch
    {
        SingleStaffSpec s => s.Staff.VoiceName,
        TabStaffSpec t => t.Staff.VoiceName,
        GrandStaffRenderSpec g => g.GrandStaff.Members.Select(FirstEngravedPart).FirstOrDefault(n => n != null),
        CondensedStaffSpec c => c.PartNames.FirstOrDefault(),
        CombinedStaffSpec cb => cb.PartNames.FirstOrDefault(),
        _ => null,
    };

    /// <summary>
    /// A flat chord track's bars past the music (owner's decision 2026-11-07): one more printed
    /// play of as many bars as the longest track has left, every engraved part silent in it —
    /// bars of the SCORE's meter in the home key, as a section that states no meter opens, and
    /// as the page pads its staves (MeasureCollector.ExtendStavesToTheRows) and the MIDI sounds
    /// them — and each track's leftover remembered as a row of that play, so
    /// <see cref="EmitPendingChordRows"/> writes its harmonies into those measures (or into the
    /// row's own part on a lead sheet). Until then the document stopped at the music's last bar
    /// while the page's lead sheet, the MIDI and the twin went on.
    /// </summary>
    private void EmitFlatRowsPastTheMusic()
    {
        var pastTheMusic = _flatRows.Rest().ToList();
        int bars = 0;
        foreach (var (_, items) in pastTheMusic)
            bars = Math.Max(bars, RowBars(items).Count);
        if (bars == 0)
            return;
        _xmlRole = Svg.Model.SectionRepeatRole.None;
        BeginPrintedPlay();
        (_sectionKey, _sectionTime, _sectionTempo, _sectionPartial) = (null, null, null, null);
        _sectionOctaveOffset = 0;
        if (_playedSpec is { } spec)
        {
            var bar = new BarlineSyntax(new Syntax.InternalSyntax.BarlineGreen(
                new Syntax.InternalSyntax.SyntaxToken(SyntaxKind.Bar, "|"), null, null), null, 0);
            var silent = Enumerable.Repeat<SyntaxNode>(bar, bars).ToList();
            foreach (var partName in spec.EngravedPartNames)
                if (partName.Length > 0)
                    EmitPartMusic(partName, silent);
        }
        foreach (var (row, items) in pastTheMusic)
            RememberChordRow("", row, items);
    }

    /// <summary>Writes every remembered row into its target part's measures of its play, or
    /// into a part of its own on a lead sheet.</summary>
    private void EmitPendingChordRows()
    {
        if (_pendingChordRows.Count == 0)
            return;
        DiagramTuning();   // reads the score's chordDiagrams word (the tuning is per target part)
        foreach (var pending in _pendingChordRows)
        {
            var bars = RowBars(pending.Items);
            string? target = RowTargetPart(pending.Row, out bool scoreHasStaff);
            // A track typed in a transposing part's letters is read to what sounds first.
            int typedDrop = _root == null ? 0
                : Semantics.ChordTrackPitch.TypedDrop(_root, pending.Row, Semantics.ConcertPitch.FileIsConcert(_root));
            if (target != null)
            {
                // The part wrote nothing in this play: no bar of its holds the harmony.
                if (!_partsByName.TryGetValue(target, out var part)
                    || !_playStartMeasure.TryGetValue((target, pending.Play), out int start))
                    continue;
                var header = PartHeaderDefaults.Read(
                    _root?.DescendantNodes().OfType<PartDeclarationSyntax>().FirstOrDefault(pd => pd.Name.Text == target));
                DiagramTuning();
                var tuning = Semantics.ChordDiagramsKey.Resolve(_diagramsWord.Scope, _diagramsWord.TuningWord, header.FrettedTuning);
                for (int k = 0; k < bars.Count && start + k < part.Measures.Count; k++)
                {
                    var measure = part.Measures[start + k];
                    AddRowHarmonies(measure, bars[k], k, pending, tuning, k == 0 && measure.Implicit ? pending.Pickup : null,
                        // The file's top-level `transpose` moves the row's names with the piece (FileTranspose.RowDrop).
                        Semantics.FileTranspose.RowDrop(WrittenDrop(header.TranspositionSemitones),
                            _root != null ? Semantics.FileTranspose.ReadSemitones(_root) : 0), typedDrop);
                }
                WriteRowSigns(pending.Items, k => k >= 0 && start + k < part.Measures.Count ? part.Measures[start + k] : null);
            }
            else if (!scoreHasStaff)
                EmitRowAsItsOwnPart(pending, bars, typedDrop);
        }
        _pendingChordRows.Clear();
    }

    /// <summary>
    /// One bar's symbols as harmonies at the head of <paramref name="measure"/>'s stream, each
    /// with its slot's offset — the grid every reader of a row shares
    /// (<see cref="Svg.Collector.ChordNameCollector.SlotGroups"/>), on the meter of THAT bar
    /// (<see cref="PendingChordRow.MeterOf"/>, bar <paramref name="barIndex"/> of the play) —
    /// dropping an @chord of the same chord at the same moment. A pickup bar
    /// (<paramref name="pickup"/>, its length) is gridded on the beats it has, as the page and
    /// the MIDI read it (<see cref="Svg.Collector.ChordRhythm.BeatsOf"/>): until 2026-11-14 the
    /// whole meter's grid was cut at the pickup's length, so <c>C7 F |</c> over two beats of
    /// pickup wrote C7 alone and three slots over three beats stood at 0, 1⅓ and 2⅔ beats.
    /// </summary>
    private void AddRowHarmonies(MusicXmlMeasure measure, List<SyntaxNode> bar, int barIndex, PendingChordRow pending,
        TuningType? tuning, Fraction? pickup, int drop = 0, int typedDrop = 0)
    {
        if (bar.Count == 0)
            return;
        var existing = HarmoniesWithOnsets(measure);
        int insertAt = 0;
        var (beats, beatType) = pending.MeterOf(barIndex);
        var (tonicStep, sharps) = pending.KeyOf(barIndex);
        // A measure its `|` closes SHORT (the bar line is the bar, LYS2001) holds the row's bar
        // spread over its length, share for share, as the page fits a row's bar to the music's
        // (MeasureCollector.FitRowsToMusicBars), the MIDI and the LilyPond twin too. MEASURED before
        // (2026-11-17, Lab sessions/p1290/mylife/m5): `D A` over a one-beat bar wrote the A at 48
        // divisions of 24 — two beats past the measure's end.
        double scale = 1;
        if (pickup == null && MeasureLength(measure) is var length && length > 0)
        {
            int meterTicks = FractionToTicks(new Fraction(beats, beatType));
            if (length < meterTicks)
                scale = (double)length / meterTicks;
        }
        foreach (var (node, timing, _) in Svg.Collector.ChordNameCollector.SlotGroups(bar, beats, beatType, out _, pickup))
        {
            if (node is not ChordEntrySyntax entry)
                continue;   // N.C. and a bar-head '.' write nothing
            if (Svg.Collector.ChordNameCollector.StructureOf(entry.SymbolText, tonicStep, sharps) is not { } typed)
                continue;
            var chord = Semantics.ChordTrackPitch.Sounding(typed, entry.SymbolText, typedDrop, sharps);
            // A part written with a <transpose> carries its harmonies in WRITTEN pitch, as it does
            // its notes (a reader adds the <transpose> to both): the row is sounding, so a B♭
            // trumpet's harmony is the chord a major second up — the name its page prints
            // (ConcertPitch.ChordNameDrop). The diagram stays the sounding chord's.
            var named = drop == 0 ? chord : chord.Pressed(drop, sharps);
            // The score's own `transpose` moves the row with the notes, and its diagrams (a written
            // shape is the written chord's), as the page does.
            var move = ScoreChordMove;
            if (move is { } moved)
                named = named.TransposedBy(moved.Step, moved.Alter);
            if (BuildHarmony(named.PrintedSymbol(LilySharp.Core.Semantics.ChordSpelling.Canonical).Text, named) is not { } harmony)
                continue;
            if (tuning is { } t)
            {
                var shapes = Semantics.ChordDiagramScores.ShapesOf(entry).Shapes;
                var drawn = move is { } m
                    ? Music.ChordShapes.Drawn(t, [], DiagramsAll || shapes.Length > 0, chord.TransposedBy(m.Step, m.Alter), DiagramTable,
                        DiagramTable != null ? Semantics.ChordDiagramScores.SectionNameOf(entry) : null, DiagramCapo)
                    : Music.ChordShapes.Drawn(t, shapes, DiagramsAll, chord, DiagramTable,
                        DiagramTable != null ? Semantics.ChordDiagramScores.SectionNameOf(entry) : null, DiagramCapo);
                if (drawn != null && BuildFrame(drawn.FrameSpec) is { } frame)
                    harmony.Add(frame);
            }
            int offset = (int)Math.Round(FractionToTicks(timing) * scale);
            if (offset > 0)
                harmony.Add(new System.Xml.Linq.XElement("offset", offset));
            foreach (var (note, onset) in existing)
                if (onset == offset && note.RawElement is { } other && SameChord(other, harmony))
                    measure.Notes.Remove(note);
            measure.Notes.Insert(insertAt++, new MusicXmlNote { RawElement = harmony });
        }
    }

    /// <summary>How many semitones down a sounding chord is written in a part whose
    /// <c>&lt;transpose&gt;</c> is <paramref name="soundingShift"/> (written to sounding): 0..11.</summary>
    private static int WrittenDrop(int soundingShift) => ((soundingShift % 12) + 12) % 12;

    /// <summary>
    /// A bar is as long as the longest the parts write there (owner's decision 2026-11-17): a
    /// measure a part's `|` closes short beside one another part writes whole (its notes, or an
    /// empty bar `| |`) is filled out with a <c>&lt;forward&gt;</c> — silent after its music — as
    /// the MIDI plays it and the twin writes it (`d,4 s2.`). Measures are matched by place, and
    /// only where every part has as many (a part that writes nothing there is padded to the
    /// section's bars already, PadVoice); a pickup (implicit) measure is left as it is.
    /// MEASURED before (Lab sessions/p1290/mylife/m9): the bass's measure 5 held 24 divisions
    /// and the guitar's empty bar 96.
    /// </summary>
    private void FillTheShortMeasuresOthersWriteWhole()
    {
        var parts = Document.Parts.Where(p => p.Measures.Count > 0).ToList();
        if (parts.Count < 2 || parts.Any(p => p.Measures.Count != parts[0].Measures.Count))
            return;
        for (int i = 0; i < parts[0].Measures.Count; i++)
        {
            if (parts.Any(p => p.Measures[i].Implicit))
                continue;
            var lengths = parts.Select(p => MeasureLength(p.Measures[i])).ToList();
            int whole = lengths.Max();
            for (int k = 0; k < parts.Count; k++)
                if (lengths[k] > 0 && lengths[k] < whole)
                    parts[k].Measures[i].Notes.Add(new MusicXmlNote
                    {
                        RawElement = new System.Xml.Linq.XElement("forward",
                            new System.Xml.Linq.XElement("duration", whole - lengths[k]))
                    });
        }
    }

    /// <summary>How long the measure's music is, in divisions: the furthest its notes reach
    /// (backups taken back, a <c>&lt;forward&gt;</c> taken on, chord members and graces taking
    /// no time); 0 for none.</summary>
    private static int MeasureLength(MusicXmlMeasure measure)
    {
        int position = 0, furthest = 0;
        foreach (var n in measure.Notes)
        {
            if (n.RawElement is { Name.LocalName: "forward" } forward)
            {
                position += (int?)forward.Element("duration") ?? 0;
                furthest = Math.Max(furthest, position);
                continue;
            }
            if (n.RawElement != null || n.IsGrace || n.IsChord)
                continue;
            position += n.IsBackup ? -n.Duration : n.Duration;
            furthest = Math.Max(furthest, position);
        }
        return furthest;
    }

    /// <summary>The measure's harmonies with the position (divisions from the bar's head) each
    /// stands at: its place in the stream, plus its own offset.</summary>
    private static List<(MusicXmlNote Note, int Onset)> HarmoniesWithOnsets(MusicXmlMeasure measure)
    {
        var list = new List<(MusicXmlNote, int)>();
        int position = 0;
        foreach (var n in measure.Notes)
        {
            if (n.RawElement is { } raw)
            {
                if (raw.Name.LocalName == "harmony")
                    list.Add((n, position + ((int?)raw.Element("offset") ?? 0)));
                continue;
            }
            if (n.IsBackup)
            {
                position -= n.Duration;
                continue;
            }
            if (n.IsGrace || n.IsChord)
                continue;
            position += n.Duration;
        }
        return list;
    }

    /// <summary>Two harmonies naming one chord: the same root, kind and bass (the frame and the
    /// offset are not the chord).</summary>
    private static bool SameChord(System.Xml.Linq.XElement a, System.Xml.Linq.XElement b)
    {
        static bool Same(System.Xml.Linq.XElement? x, System.Xml.Linq.XElement? y)
            => x == null ? y == null : y != null && System.Xml.Linq.XNode.DeepEquals(x, y);
        return Same(a.Element("root"), b.Element("root"))
            && Same(a.Element("kind"), b.Element("kind"))
            && Same(a.Element("bass"), b.Element("bass"));
    }

    /// <summary>A lead sheet's row (a score with no staff): a part named "ROW (chords)" — the
    /// MIDI's track name — of one whole rest a bar (the pickup's length for a pickup bar), the
    /// harmonies at their offsets, in the treble clef, the section's key and meter.</summary>
    private void EmitRowAsItsOwnPart(PendingChordRow pending, List<List<SyntaxNode>> bars, int typedDrop)
    {
        EnsurePart(RowsOwnPart(pending.Row));
        // The page draws it as its automatic one-line staff, with no name (_rowsStaffLines).
        if (_rowsStaffLines)
        {
            _currentPart!.StaffLines = 1;
            _currentPart.UnprintedName ??= RowsOwnPart(pending.Row);
        }
        _currentTranspose = null;
        _partTransposeSemitones = 0;
        _partTransposeWritten = 0;
        SetClef("treble");
        // A part of its own has no notes to carry the score's `transpose`: the key takes it here.
        _keyFifths = pending.Key.Fifths + (ScoreChordMove is { } moved ? PitchTransposer.KeySignatureFifthsShift(moved.Step, moved.Alter) : 0);
        _keyMode = pending.Key.Mode;
        _keyCustomXml = pending.Key.Custom;
        _bars.SetMeter(new Semantics.Meter(pending.Beats, pending.BeatType));
        _attributesDirty = true;
        DiagramTuning();
        var tuning = Semantics.ChordDiagramsKey.Resolve(_diagramsWord.Scope, _diagramsWord.TuningWord, null);
        for (int k = 0; k < bars.Count; k++)
        {
            bool first = _currentPart!.Measures.Count == 0;
            // The score's meter at this bar (PendingChordRow.MeterOf): a change inside the section
            // is this part's <time> from here, as it is every staff's.
            var (beats, beatType) = pending.MeterOf(k);
            if (beats != _bars.Meter.Beats || beatType != _bars.Meter.BeatType)
            {
                _bars.SetMeter(new Semantics.Meter(beats, beatType));
                _attributesDirty = true;
            }
            StartNewMeasure(addAttributes: first);
            var length = new Fraction(beats, beatType);
            Fraction? cut = null;
            if (k == 0 && pending.Pickup is { } pickup && pickup < length)
            {
                length = pickup;
                cut = pickup;
                _currentMeasure!.Implicit = true;
                if (first)
                {
                    _currentMeasure.Number = 0;
                    _measureNumber = 1;
                }
            }
            var (type, dots) = GetNoteType(length);
            _currentMeasure!.Notes.Add(new MusicXmlNote { IsRest = true, Duration = FractionToTicks(length), Type = type, Dots = dots });
            AddRowHarmonies(_currentMeasure, bars[k], k, pending, tuning, cut, typedDrop: typedDrop);
            _currentPart.Measures.Add(_currentMeasure);
            _currentMeasure = null;
        }
        var own = _currentPart!;
        WriteRowSigns(pending.Items, k => k >= 0 && k < bars.Count ? own.Measures[own.Measures.Count - bars.Count + k] : null);
    }

    /// <summary>Nothing to emit since 2026-09-29: <see cref="HandleDynamicText"/> writes a
    /// dynamic where it stands (<see cref="AddDirection"/>). Kept as the one line every
    /// note-writing site calls before its note, so the order "direction, then note" stays
    /// stated where the note is written.</summary>
    private static void EmitPendingDynamic()
    {
    }

    private static string? MapArticulation(ArticulationType type)
    {
        return type switch
        {
            ArticulationType.Staccato => "staccato",
            ArticulationType.Scoop => "scoop",
            ArticulationType.Plop => "plop",
            // The jazz marks that leave a note, and the two breathing signs: all four are
            // children of <articulations> in MusicXML 4.0. Until 2026-11-14 none was written
            // (grammar evaluation 4: 40 '@breath' and 4 '@caesura' of a choral score, every
            // '@fall' of a big-band chart).
            ArticulationType.Fall => "falloff",
            ArticulationType.Doit => "doit",
            ArticulationType.Breath => "breath-mark",
            ArticulationType.Caesura => "caesura",
            ArticulationType.Staccatissimo => "staccatissimo",
            ArticulationType.Accent => "accent",
            ArticulationType.Tenuto => "tenuto",
            ArticulationType.Marcato => "strong-accent",
            ArticulationType.Fermata => "fermata",
            ArticulationType.Portato => "detached-legato",
            _ => null
        };
    }

    private static string? MapOrnament(ArticulationType type)
    {
        return type switch
        {
            ArticulationType.Trill => "trill-mark",
            ArticulationType.Mordent => "mordent",
            ArticulationType.Prall => "inverted-mordent",
            ArticulationType.Turn => "turn",
            ArticulationType.InvertedTurn => "inverted-turn",
            ArticulationType.PrallTriller => "inverted-mordent",
            _ => null
        };
    }

    private (string step, int alter) ParsePitch(PitchSyntax pitch)
    {
        string step = char.ToUpper(pitch.BaseName).ToString();
        return (step, pitch.AccidentalOffset);
    }

    /// <summary>
    /// Resolves the absolute octave of a pitch using LilyPond's relative-octave
    /// rule (nearest octave to the previous pitch, within a fourth), then applies
    /// the explicit ' / , offset. Mirrors <c>MidiExporter.CalculateRelativeMidiPitch</c>
    /// so MIDI and MusicXML octaves agree. Updates the running step/octave state.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/pitch.cc — relative octave (closest interval).</remarks>
    private int ResolveRelativeOctave(PitchSyntax pitch)
    {
        int noteName = StepIndex(pitch.BaseName);

        // Absolute mode: '/, are offsets from a fixed C4 anchor (bare c = C4),
        // stateless. Relative mode (default): closest-octave rule + '/, offset,
        // shared with the collector and the MIDI exporter (RelativeOctave is the
        // single source of truth). Matches MeasureCollector exactly.
        int targetOctave = _octaveAbsolute
            ? _octaveAnchor + pitch.OctaveOffset
            : RelativeOctave.Resolve(
                _currentStep, _currentOctave, noteName, pitch.OctaveOffset);

        _currentStep = noteName;
        _currentOctave = targetOctave;
        return targetOctave;
    }

    /// <summary>True when <paramref name="node"/> is nested inside a phrase / section / part
    /// body (music content) rather than a top-level declaration — a part HEADER's directive is
    /// read here (ApplyPartHeader applies it again per part). The one spelling is
    /// <see cref="Semantics.DeclarationScope"/>.</summary>
    private static bool IsInsideMusicContent(SyntaxNode node)
        => Semantics.DeclarationScope.IsInsideMusicContent(node, partHeaderIsMusic: false);

    /// <summary>MusicXML's name for a quarter-tone accidental — the one table both the note
    /// and the arpeggio's member read (session 1123); null for a whole-tone alteration, which
    /// the reader derives from <c>&lt;alter&gt;</c>.</summary>
    private static string? QuarterToneAccidentalName(int alter, int quarter) => (alter, quarter) switch
    {
        (0, 1) => "quarter-sharp",
        (1, 1) => "three-quarters-sharp",
        (0, -1) => "quarter-flat",
        (-1, -1) => "three-quarters-flat",
        _ => null,
    };

    private static int StepIndex(char baseName) => RelativeOctave.StepIndex(baseName);

    private Fraction GetDuration(DurationSyntax? duration)
    {
        if (duration == null) return _defaultDuration;
        _defaultDuration = duration.ToFraction();
        return _defaultDuration;
    }

    private int FractionToTicks(Fraction frac)
    {
        // In quarters, as a fraction: each enclosing tuplet shrinks it to normal/actual.
        long quarters = frac.Numerator * 4L, over = frac.Denominator;
        foreach (var (actual, normal) in _tupletStack)
        {
            quarters *= normal;
            over *= actual;
        }
        NeedDivisions(quarters, over);
        return (int)(quarters * _divisions / over);
    }

    /// <summary>Asks for divisions that say <paramref name="quarters"/> / <paramref name="over"/>
    /// of a quarter exactly: their least common multiple with what is asked already.</summary>
    private void NeedDivisions(long quarters, long over)
    {
        if (over == 0)
            return;
        long reduced = over / (long)System.Numerics.BigInteger.GreatestCommonDivisor(quarters, over);
        long common = (long)System.Numerics.BigInteger.GreatestCommonDivisor(_neededDivisions, reduced);
        if (_neededDivisions <= MostDivisions)
            _neededDivisions = _neededDivisions / common * reduced;
    }

    /// <summary>A bar of the meter in force, in divisions — asked for exactly, as a note's length
    /// is (until session 1433 a bar of 3/64 was cut to the division below; review 2026-12-21).</summary>
    private int MeterTicks()
    {
        NeedDivisions(4L * _bars.Meter.Beats, _bars.Meter.BeatType);
        return (int)(4L * _divisions * _bars.Meter.Beats / _bars.Meter.BeatType);
    }

    /// <summary>
    /// The cumulative tuplet ratio to stamp on a note as &lt;time-modification&gt;:
    /// the product of actual/normal across all enclosing tuplets (null when none).
    /// </summary>
    private (int? Actual, int? Normal) CurrentTupletRatio()
    {
        if (_tupletStack.Count == 0)
            return (null, null);
        int actual = 1, normal = 1;
        foreach (var (a, n) in _tupletStack) { actual *= a; normal *= n; }
        return (actual, normal);
    }

    /// <summary>A &lt;tuplet&gt; notation bracket (start / stop) for the visual
    /// bracket + ratio number, alongside the note's &lt;time-modification&gt;.</summary>
    private static System.Xml.Linq.XElement TupletNotation(string type, int number, bool bare = false)
    {
        var tuplet = new System.Xml.Linq.XElement("tuplet",
            new System.Xml.Linq.XAttribute("type", type),
            new System.Xml.Linq.XAttribute("number", number));
        // `tuplet 3/2 bare`: MusicXML's own way to draw neither, on the start.
        if (bare)
        {
            tuplet.Add(new System.Xml.Linq.XAttribute("bracket", "no"));
            tuplet.Add(new System.Xml.Linq.XAttribute("show-number", "none"));
        }
        return tuplet;
    }

    private (string type, int dots) GetNoteType(Fraction duration)
    {
        int dots = 0;
        int baseDenom = (int)duration.Denominator;

        // A k-dotted note reduces to numerator (2^(k+1) - 1) — 3, 7, 15, 31, … — over
        // the base value's denominator scaled by 2^k (e.g. dotted quarter 3/8, double
        // 7/16, triple 15/32). Recover the dot count from that pattern; previously only
        // single/double dots were special-cased, so a triple-dotted note mis-exported as
        // an undotted shorter value (15/64 -> "64th" instead of a triple-dotted eighth).
        for (int k = 1; k <= 8; k++)
        {
            if (duration.Numerator == (1L << (k + 1)) - 1 && duration.Denominator % (1L << k) == 0)
            {
                dots = k;
                baseDenom = (int)(duration.Denominator >> k);
                break;
            }
        }

        // A breve (2/1) or longa (4/1) has denominator 1 and numerator >= 2. Without
        // this they collapse to baseDenom 1 => "whole" with double/quadruple ticks;
        // the switch's "breve" arm is otherwise unreachable (Denominator is never 0).
        if (duration.Denominator == 1 && duration.Numerator >= 2)
            return (duration.Numerator >= 4 ? "long" : "breve", 0);

        string type = baseDenom switch
        {
            0 => "breve",
            1 => "whole",
            2 => "half",
            4 => "quarter",
            8 => "eighth",
            16 => "16th",
            32 => "32nd",
            64 => "64th",
            128 => "128th",
            _ => "quarter"
        };

        return (type, dots);
    }
}
