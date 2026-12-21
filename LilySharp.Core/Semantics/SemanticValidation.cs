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
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// A semantic validator: runs over a parsed tree and exposes the diagnostics it
/// found. Every validator has the same shape, so a single registry can drive them
/// all (previously the CLI and the LSP each hand-listed the same set — and drifted,
/// e.g. DurationValidator was registered in only one of them).
/// </summary>
public interface ISemanticValidator
{
    /// <summary>Runs the validator over the parsed tree, collecting diagnostics.</summary>
    void Validate(SyntaxTree tree);

    /// <summary>The diagnostics found by the most recent <see cref="Validate"/> call.</summary>
    IReadOnlyList<Diagnostic> Diagnostics { get; }
}

/// <summary>
/// A validator whose diagnostics come from warnings recorded as a side effect of a
/// single-staff <see cref="MeasureCollector.Collect"/>. <see cref="SemanticValidation.Run(SyntaxTree, System.Threading.CancellationToken)"/>
/// supplies ONE shared, lazily-computed collector so several such validators don't
/// each re-walk the whole score.
/// </summary>
internal interface ISharedCollectValidator : ISemanticValidator
{
    /// <summary>Emit diagnostics from the shared collector (null if it failed).</summary>
    /// <remarks>
    /// ⚠️ The TREE comes along with the collect, and exactly one implementer needs both:
    /// <see cref="RehearsalMarkEngravedValidator"/> asks which WRITTEN marks the collect
    /// never produced, and a mark in music this score does not play is precisely one the
    /// collector never saw — so the question cannot be asked of the collect alone. Every
    /// other implementer ignores the parameter.
    /// </remarks>
    void ValidateWith(SyntaxTree tree, Lazy<MeasureCollector?> sharedCollect);
}

/// <summary>
/// The single source of truth for which semantic validators run, and a helper to
/// run them all. Both the CLI's <c>check</c> and the LSP's live diagnostics call
/// <c>Run</c> (the two overloads share one body) so they can never diverge.
/// </summary>
public static class SemanticValidation
{
    /// <summary>Creates one fresh instance of every semantic validator, in run order.</summary>
    public static IReadOnlyList<ISemanticValidator> CreateAll() => new ISemanticValidator[]
    {
        new SymbolReferenceValidator(),     // undefined variable / phrase / section
        new PhraseCycleValidator(),         // a phrase referencing itself (x -> y -> x)
        new MeasureValidator(),             // measure fullness / cross-part length / empty `| |` placeholders
        new RestRunFractionValidator(),     // `R1*5/4`: LilyPond's fraction, read as a run and a slash note
        new DurationValidator(),            // invalid note values (5, 3, 6, …)
        new AnnotationNameValidator(),      // unknown @annotation names
        new TodoValidator(),                // every @todo mark, its arguments, a key written twice
        new DrummapValidator(),             // drummap { } parts that are silently ignored
        new CrossStaffValidator(),          // an @cross on a part no score draws beside another staff
        new CrossArpeggioValidator(),       // an @arpeggio(cross) with no chord below it to run down to
        new GuitarMarkValidator(),          // a @barre that names no barre
        new GestureHostValidator(),         // a @scoop, @plop, @fall, @doit or @bend(…) on a rest
        new StruckNoteValidator(),          // an @struck with no chord held under it; a tie from one
        new SpacerScriptValidator(),        // a script on an empty chord before a spacer
        new HarmonicOpenStringValidator(),  // a @harmonic(12) on a note that is no open string
        new EditorialDynamicValidator(),    // @cresc(editorial), @niente(editorial): the parentheses are a level's
        new BowLineValidator(),             // a @slur(dashed) / @tie(dashed) that names no line, or with no slur / tie beginning there
        new ItemCapoValidator(),            // `staff NAME capo N` (a tab's clause), a tab's capo out of range or apart from its part's shapes
        new CustomTuningValidator(),        // a tuning written out ("d, a, d g a d'") that spells none
        new SymbolCaseValidator(),          // wrong-case / unknown header symbols
        new TransposeValueValidator(),      // every `transpose` value: a pitch or a number (+ sharp/flat)
        new KeyTonicValidator(),            // `key WORD mode` where WORD is not a note
        new FormDeclarationValidator(),// at most one structure per scope
        new LyricSyllableValidator(),       // more syllables than notes
        new LyricReadingKanaValidator(),    // a reading that is not kana, in Japanese words
        new UnsungSyllableValidator(),      // a syllable a Japanese voice cannot sing, in words a singer line sings
        new TrackNeedsSectionsValidator(),  // by-part lyrics/chords track must use sections
        new LyricSingsValidator(),          // sings bindings: unknown target / conflict / attachment
        new ChordForValidator(),            // chord-track `for`: unknown part / conflict
        new ChordRowSettingsValidator(),    // a chord row's midiInstrument / sound written twice with two values
        new LyricPlainVerseShadowedValidator(), // a plain verse fully shadowed by [N.] verses
        new FormJumpTargetValidator(),      // a form's jump text with no segno / fine / to coda / coda to work with
        new TabTieStringValidator(),        // a tie naming two tab strings
        new TieTargetValidator(),           // a tie whose next note is not the tied pitch
        new ChordRepetitionValidator(),     // a `q` with no chord before it to repeat
        new BareDurationValidator(),        // a bare duration with nothing before it to repeat
        new SlurPairingValidator(),         // a slur mark that pairs with nothing
        new BeamPairingValidator(),         // a manual beam bracket that pairs with nothing
        new HarvestFailureValidator(),      // the unshown parts' marks could not be read
        new SpanPairingValidator(),         // a span mark ('@rit', '@ottava', '@!') that pairs with nothing
        new SpanEndNameValidator(),         // a '@!' not named as its span was opened ('@8va … @!15ma')
        new ArticulationRunValidator(),     // a '@!staccato' with no '@staccato' before it; a phrase called inside a run
        new SectionCarryValidator(),        // a slur/tie/hairpin carried over a section boundary it may not cross (every score's form)
        new RehearsalMarkEngravedValidator(),// a written '@mark("A")' this score does not print
        new ShadowedRehearsalMarkValidator(),// a '@mark' at a bar a section label opens (the label is printed)
        new DoubleDynamicValidator(),       // a second dynamic on one note (the first is printed)
        new NienteHairpinValidator(),       // a '@niente' at a hairpin's thick end
        new CondensedStaffChangeValidator(),// a later part's differing key/time/clef on a condensed staff (the first part's stands)
        new ChordRowGridValidator(),        // a chord-row bar off the beat grid / a bar-head '.'
        new ChordDisplayModeValidator(),    // `chords X as WORD` where WORD is not a display
        new ChordRowSymbolValidator(),      // a chords-row entry that is no chord Lily# reads (C7b9) — printed, its root played
        new ChordDiagramValidator(),        // a chords-row shape that cannot be used (wrong length, unknown tuning, …)
        new ChordToneValidator(),           // a <…> member that is not a tone of the @chord written on it (information)
        new ShapeChordValidator(),          // a diagram(…) item: its words, no usable shape (a spacer), the shape vs the symbol
        new TabRenderVocabularyValidator(), // `tab [TUNING] X as WORD` — the same clause's other half
        new RepeatStructureScopeValidator(),// a repeat barline / volta ending written in music
        new RepeatPairingValidator(),       // a '|:' that no ':|' closes (score-expanded)
        new RepeatSignAgreementValidator(), // two parts writing different repeat signs on one bar line
        new MusicRepeatValidator(),         // a repeat, an ending or a mark written in the music: nesting, passes, a sign inside a bar
        new InstrumentSwitchValidator(),    // an `instrument X` in the music naming no preset, or one the page cannot follow
        new PassRegionValidator(),          // a `pass N { … }` naming no pass or a pass twice; one inside another
        new VerseRepeatValidator(),        // the verses of a section that repeats: a pass none names, a verse never sung, a pass named twice, words in a bar the pass does not play
        new ExpansionBudgetValidator(),     // expansion truncated at the collector's site budget
        new MidBarBreakValidator(),         // a mid-bar break the page could not split the bar at
        new BreakConflictValidator(),       // a bar line one part gives a break and another a noBreak
        new TabRangeValidator(),            // notes clamped outside the tab range
        new DuplicateScoreNameValidator(),  // two score blocks with the same name
        new SectionLabelConflictValidator(), // two top-level declarations giving one section two labels
        new StaffClefWordPartValidator(),   // staff/ossia X Y where X is a declared part and a clef word
        new InstrumentPresetPropertyValidator(), // an octave or a tuning that slips against the part's preset
        new InstrumentRangeValidator(),     // a note the part's instrument cannot sound
        new ChordFingeringValidator(),      // a chord a fretted part's player cannot finger
        new ChordUnisonValidator(),         // one pitch twice in a <…> chord
        new TupletMeterValidator(),         // a time or partial in a tuplet's body
        new TupletVoiceValidator(),         // a voice { } { } in a tuplet's body
        new PercentRepeatValidator(),       // a % mark that repeats nothing
        new EmptyScoreValidator(),          // a score block with no staff to engrave
        new MissingScoreValidator(),        // a book with music and no score block at all
        new CondensedStaffValidator(),      // a condensedStaff with <2 parts, or a non-part member
        new CombinedStaffValidator(),       // a combinedStaff that does not name exactly two parts
        new DuplicateCellValidator(),       // a (section × part) cell filled twice
        new DuplicateTrackSectionValidator(),// a chords/lyrics track names a section twice
        new RevertContextValidator(),       // a revert/once outside a music stream
        new OverrideVocabularyValidator(),  // an override/revert naming a property the engine never reads
        new PartialScopeValidator(),        // a partial (pickup) outside a section
        new LoneVoiceValidator(),           // a span with a single (transparent) voice block
        new DrumChartValidator(),           // hits in a drums { } chart no drummer can play at once
        new DrumLevelValidator(),           // two levels in a drum staff's voices at one moment
        new VoiceSpanLengthValidator(),     // a later voice of a span running more bars than its first
        new StrokesContentValidator(),      // a pitch in a strokes part (slash heads alone)
        new HairpinTargetValidator(),       // a hairpin whose next level goes the other way
        new CueRegionValidator(),           // a nested cue, or a voice span inside a cue
        new CueSpanBoundaryValidator(),     // a slur/tie with one end inside a cue
        new GraceBodyValidator(),           // grace { } body content that is not engraved
        new SectionMusicNeedsPartValidator(), // loose music in a by-part top-level section
        new ScoreSettingInPartHeaderValidator(), // tempo/time as a part header property
        new PartSettingInSectionHeaderValidator(), // clef/octave beside a section's part cells
        new DuplicateGlobalSettingValidator(), // a top-level tempo/time/key/title/… written twice
        new DuplicateHeaderPropertyValidator(), // one part / score header, or the file, setting a property twice
        new FontEmbedWarningValidator(),    // an embedded font with a restricted/unverified license
        new FontBindingValidator(),         // a fonts { } entry naming no such role, or one twice
        new PaperValidator(),               // a paper { } entry naming no such key, or a bad unit
        new LayoutValidator(),              // a layout { } entry naming no such key, or a bad word
        new ChordShapesValidator(),         // a `capo N` line's fret; a chordShapes { } table's entries and its shape
        new MixValidator(),                 // a mix { } row naming no line of the file, or a level off the fader
        new ExpressionValidator(),          // an expression "…" { } row that is no row, or a keyswitch off 0-127
        new CheckPragmaValidator(),         // a `check` line naming no check, or no such part
        new MarkdownTextValidator(),        // a fenced text whose opening line says something Lily# does not read
        new VoiceLeadingValidator(),        // under `check voiceLeading`: parallels, crossing, spacing (information)
    };

    /// <summary>
    /// Runs every semantic validator and returns the combined diagnostics. Does NOT
    /// include the parser's own <c>tree.Diagnostics</c> — callers prepend those if
    /// they want them (the LSP converts the two sets separately).
    /// </summary>
    public static IReadOnlyList<Diagnostic> Run(SyntaxTree tree)
        => Run(tree, System.Threading.CancellationToken.None);

    /// <summary>
    /// <see cref="Run(SyntaxTree)"/> with a cancellation token observed BETWEEN
    /// validators: the language server runs this pass after every settled keystroke, and a
    /// keystroke arriving mid-pass makes the rest of the pass worthless (its document version
    /// is already stale) while it keeps sharing the machine with the render the new
    /// keystroke started. Throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public static IReadOnlyList<Diagnostic> Run(SyntaxTree tree, System.Threading.CancellationToken token)
        => Run(tree, token, previewCollect: null);

    /// <summary>
    /// <see cref="Run(SyntaxTree, System.Threading.CancellationToken)"/> with a collect the
    /// caller already has: <paramref name="previewCollect"/> is asked ONCE, lazily, the first
    /// time a collector-backed validator needs the collect, and a non-null answer stands in
    /// for <see cref="TryCollect(SyntaxTree)"/>. Null (nothing to lend) falls through to
    /// that fresh collect, so the answer is never worse than without it.
    /// </summary>
    /// <remarks>
    /// The language server is the lender: a keystroke starts TWO computations over the same
    /// tree — the preview's incremental compile and, debounced behind it, this pass — and
    /// until session 399 the pass began with its own full collect of the whole book, no
    /// resume, no probe, on top of the collect the preview had just finished (HANDOFF §2
    /// R13⒜). What is lent must be THE collect this pass would have made: the same tree
    /// and the FIRST render block, the one <see cref="TryCollect(SyntaxTree)"/> takes —
    /// <see cref="Svg.IncrementalCompiler.CollectFor"/> answers null for a session
    /// previewing any other block (a named render), so a validator asked of "the first
    /// score" (<see cref="DiagnosticCodes.UnengravedRehearsalMark"/>'s remarks) keeps
    /// being asked of the first score whichever block the picker shows.
    /// <c>PreviewCollectSharingTests</c> hold both halves: the lent collect's diagnostics
    /// equal a fresh collect's across the edit-resume net's synthetic edits, and the
    /// server actually lends (and declines) where this says.
    /// </remarks>
    public static IReadOnlyList<Diagnostic> Run(SyntaxTree tree, System.Threading.CancellationToken token,
        Func<MeasureCollector?>? previewCollect)
    {
        var result = new List<Diagnostic>();
        // ONE diagnostic per (severity, span, code, message): a validator that reads the
        // collect sees a section once per time the form plays it, and reported the same
        // finding once per play — ChatGPT's 02_paper_satellites_song_form.lys listed ten lyric
        // overflows twice, and Holiday.lys a bar-length warning twice (sweep of 991 books,
        // 2026-09-25). Identical findings say nothing the first did not.
        var reported = new HashSet<(DiagnosticSeverity, int, int, string, string)>();
        // One shared single-staff collect, computed at most once and reused by every
        // collector-backed validator (previously each re-ran the full collector).
        var sharedCollect = new Lazy<MeasureCollector?>(
            () => previewCollect?.Invoke() ?? TryCollect(tree));
        foreach (var v in CreateAll())
        {
            token.ThrowIfCancellationRequested();
            if (v is ISharedCollectValidator sc)
                sc.ValidateWith(tree, sharedCollect);
            else
                v.Validate(tree);
            foreach (var d in v.Diagnostics)
                if (reported.Add((d.Severity, d.Span.Start, d.Span.Length, d.Code, d.Message)))
                    result.Add(d);
        }
        return result;
    }

    /// <summary>
    /// The PAGE checks: what is known only once a score is laid out and drawn. Not part of
    /// <see cref="Run(SyntaxTree)"/>, which the language server runs after every settled
    /// keystroke and which must not lay a score out (the keystroke's cost was audited in
    /// sessions 1108-1110); <c>lysc check</c> runs them after it, and the language server on
    /// its own pass once the text has rested. There is one: a note <c>@cross</c> moved into
    /// the other staff's own notes (<see cref="CrossStaffCollisionValidator"/>, LYS4078).
    /// </summary>
    /// <remarks>
    /// The cost is a collect, a layout and a paintless drawing of each score that needs one —
    /// none for a file <see cref="HasPageChecks"/> answers false for. Given up between those
    /// steps when <paramref name="token"/> is cancelled (throws
    /// <see cref="OperationCanceledException"/>).
    /// </remarks>
    public static IReadOnlyList<Diagnostic> RunPageChecks(SyntaxTree tree,
        System.Threading.CancellationToken token = default)
    {
        if (!HasPageChecks(tree))
            return [];
        var crossStaff = new CrossStaffCollisionValidator();
        crossStaff.Validate(tree, token);
        return crossStaff.Diagnostics;
    }

    /// <summary>Whether <see cref="RunPageChecks"/> has anything to ask of
    /// <paramref name="tree"/> — a scan of its text, so a caller can skip scheduling the
    /// pass.</summary>
    public static bool HasPageChecks(SyntaxTree tree) => CrossStaffCollisionValidator.Concerns(tree);

    /// <summary>
    /// Collects the score the way the RENDER path does, swallowing collector failures (a
    /// malformed score surfaces its real error through the parser / other validators).
    /// Returns null on failure.
    /// </summary>
    /// <remarks>
    /// Public because it has a second consumer outside this assembly: the CLI's
    /// <c>check --pitches</c>. That reporter used to build its own bare
    /// <c>new MeasureCollector().Collect(tree)</c>, which is a DIFFERENT collect — no
    /// RenderSpec — and the difference was visible: with no spec the relative-octave
    /// chain runs once through the tree in source order, so the SECOND part block in a
    /// section inherits the first one's chain instead of starting at its own clef's
    /// anchor. Measured 2026-08-16 on `test/grandstaff-high-bass`: swapping the two part
    /// blocks moved the bass part's first note from C6 to C4 in that report while the
    /// rendered SVG stayed character-identical (data-pos masked) — the picture is
    /// order-independent, the report was not. One house, so they cannot disagree again.
    /// </remarks>
    public static MeasureCollector? TryCollect(SyntaxTree tree)
        => TryCollect(tree, RenderSpecParser.FindFirst(tree));

    /// <summary>
    /// The same collect against a NAMED score, for callers that must cover more than the
    /// first one. Pass null to collect with no spec (what a scoreless file gets).
    /// </summary>
    public static MeasureCollector? TryCollect(SyntaxTree tree, RenderSpec? renderSpec)
    {
        try
        {
            // Collect the way the render path does (honoring `staff X with lyrics NAME`),
            // so a validator reading back the collector's recorded warnings sees exactly
            // what renders. A scoreless file has no RenderSpec and falls through to the
            // single-staff collect with no attach — nothing is auto-attached.
            var collector = new MeasureCollector
            {
                ScoreTranspose = renderSpec?.ScoreTranspose,
                ScoreConcert = renderSpec?.ScoreConcert,
                StaffPitch = renderSpec?.StaffPitch,
            };
            collector.Collected = Svg.SvgGenerator.CollectScore(collector, tree, renderSpec);
            return collector;
        }
        catch
        {
            return null;
        }
    }
}
