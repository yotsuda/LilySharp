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
using LilySharp.Core.Syntax;
using InternalSyntax = LilySharp.Core.Syntax.InternalSyntax;

namespace LilySharp.Core.Svg.Collector;

// Structure expansion for MeasureCollector: unfolding structure/section/repeat
// blocks and music containers into the flat music-node stream, expanding phrase
// variable references, and the synthetic-barline helper. Split out of
// MeasureCollector.cs as a partial class; same instance state, no behavior change.
public sealed partial class MeasureCollector
{
    private async ValueTask ProcessRepeatBlock(FormRepeatBlockSyntax repeat, Func<MusicSiteList, ValueTask> processNodes, MeasureBuilder builder)
    {
        // Checkpoint/resume (finding 3-4): a repeat block's bookkeeping (the volta
        // start/end pairing below, the synthesized barlines between sections) lives
        // in locals no checkpoint captures, so no boundary INSIDE the block is a
        // resume point — the depth counter suppresses capture and splice there
        // (TryCaptureWalkCheckpoint / the splice-attempt gate). Boundaries before
        // and after the block resume normally: everything the block emitted is in
        // the watermarked tables and measures. This replaces the old wholesale
        // "form-repeat-block" walk ineligibility, which zeroed reuse for every
        // band book with a `|: … :|` in its form.
        _formRepeatDepth++;
        // No slur, phrasing slur or hairpin is carried INTO a repeat block (the body's first
        // play follows the section before the block once and the body's own end every other
        // time) nor OUT of one. A tie is carried along the played order instead
        // (SectionPlayGraph), which the roles stamped below let a reader rebuild.
        MarkFormEdge(SectionPlayEdge.Repeat);
        _pendingRunStart = true;
        _pendingRunCount = Syntax.FormWalk.ExplicitPlayCount(repeat) ?? 0;
        try
        {
            await ProcessRepeatBlockCore(repeat, processNodes, builder);
        }
        finally
        {
            _formRepeatDepth--;
            _pendingRole = SectionRepeatRole.None;
            _pendingRunStart = false;
        }
        // …EXCEPT out of the block's LAST ending when it plays on the last pass only: the
        // section after the block follows it once, linearly, as any section follows another —
        // a crescendo in the second ending landing on the next letter's dynamic is everyday
        // chart writing (owner's decision 2026-11-14, musical validity; grammar evaluation 4
        // met it as LYS4023 "a hairpin may not cross there"). The run a form-level `:|:` opens
        // already read it so (`A :|: B [1. C] :| [2. D] E`: no edge is raised after D). An
        // ending that RETURNS (`[1,3. B] :| [2. C]`) raised its own Repeat edge above, and a
        // block that closes on `:|` leaves its body two ways.
        if (!ClosesOnItsLastPass(repeat))
            MarkFormEdge(SectionPlayEdge.Repeat);
    }

    /// <summary>True when the block's last item is an ending that plays on the last pass alone
    /// — what is played after it is the section after the block, every time it is played.</summary>
    private static bool ClosesOnItsLastPass(FormRepeatBlockSyntax repeat)
    {
        for (int i = repeat.SlotCount - 1; i >= 0; i--)
        {
            if (repeat.GetChild(i) is not { } child)
                continue;
            if (child is FormAlternativeSyntax alt)
                return IsLastWrittenEnding(repeat, i) && alt.Numbers.Any()
                    && !Semantics.RepeatPasses.EndingReturns(alt.Numbers, HighestPass(repeat));
            if (child is SyntaxTokenNode bar && SyntaxFacts.FormBarText(bar) is ":|" or ":|:" || child is SectionReferenceSyntax || child.Kind == SyntaxKind.SilentSectionReference)
                return false;
        }
        return false;
    }

    // What the NEXT section play is to a form repeat (MusicItem.SectionRepeatRole and its
    // siblings) — set by the repeat walk and the form's one-sided `:|`, consumed by
    // ProcessSection with the edge. Bookkeeping only, set live or not, like _pendingFormEdge.
    private SectionRepeatRole _pendingRole;
    private bool _pendingRunStart;
    private int _pendingRunCount;
    private bool _pendingRewind;
    // The passes the NEXT play's ending bracket names ([1-2. B] is {1, 2}); none for a body.
    private Semantics.PassSet _pendingPasses;
    // The form-level navigation marks met since the last play — stamped on the next play as
    // MarksBefore; those left when the form ends are the last play's MarksAfter
    // (_formTrailingMarks, stamped when the voice is finished: StampTrailingMarks).
    private readonly List<NavigationMarkType> _pendingMarks = new();
    private string? _formTrailingMarks;

    private async ValueTask ProcessRepeatBlockCore(FormRepeatBlockSyntax repeat, Func<MusicSiteList, ValueTask> processNodes, MeasureBuilder builder)
    {
        bool afterRepeatStart = false;
        var pendingVoltaBrackets = new List<VoltaBracketItem>();

        // A form barline CONFIRMS the boundary it lands on; it is never the second of a
        // written pair, because the author did not write two barlines next to each other —
        // one is the section's own close and this one is the structure's. See
        // MeasureBuilder.ArmBoundaryForStructuralBarline for what it cost to learn that.
        async ValueTask PushFormBarline(string barText, int position, TextSpan read)
        {
            builder.ArmBoundaryForStructuralBarline();
            _formBarRead = read;
            try
            {
                await processNodes(MusicSiteList.Preset([new GreenSite(CreateBarlineSyntax(barText, position))]));
            }
            finally
            {
                _formBarRead = null;
            }
        }

        // LilyPond's alternatives each count their bars from where the first began (the
        // builder's BeginAlternatives / EndAlternative, called at every ending).
        for (int i = 0; i < repeat.SlotCount; i++)
        {
            var child = repeat.GetChild(i);

            if (child is SyntaxTokenNode token)
            {
                // The sign the token is — a ':|' the writer left out between two endings too.
                string sign = SyntaxFacts.FormBarText(token);
                if (sign is "|:" or ":|" or ":|:")
                    MarkFormEdge(SectionPlayEdge.Repeat);
                // `:|:` closes one run and opens the next (MIDI plays them B B C C).
                if (token.Text == ":|:")
                    _pendingRunStart = true;
                if (token.Text == "|:")
                {
                    await PushFormBarline(token.Text, token.SourceStart, token.Span);
                    afterRepeatStart = true;
                }
                else if (sign == ":|")
                {
                    await PushFormBarline(sign, token.SourceStart, token.Span);
                    // `:|*4`: the count is printed over this bar (MusicMarkType.RepeatCount).
                    AddRepeatCountMark(Syntax.FormWalk.ExplicitPlayCount(repeat) ?? 0, token.SourceStart, builder);
                }
                else if (token.Text == ":|:")
                {
                    // Back-to-back repeat divider: close the current repeat and open
                    // the next. The adjacent ':|' + '|:' fuse into the RepeatBoth
                    // glyph at render time, and the following section is still marked
                    // as a repeat (StartBarline = RepeatStart) — exactly ':| |:'.
                    await PushFormBarline(":|", token.SourceStart, token.Span);
                    await PushFormBarline("|:", token.SourceStart, token.Span);
                    afterRepeatStart = true;
                }
            }
            else if (afterRepeatStart)
            {
                // Resume gates (finding 3-4), mirroring ProcessForm's top-level arms:
                // during the pre-restore skip (and after a splice) the block's
                // bookkeeping must not run — RecordSectionStart / the labels would
                // read a pre-restore (or post-splice) builder, and the volta pairing
                // below would flush garbage indices into the cumulative table on top
                // of the adopted entries. ProcessSection is still entered: its own
                // visit gate does the skipping.
                bool live = _resumePending == null && !_suffixSpliced;
                if (child is BreakSyntax brk)
                {
                    // A break directive inside the repeat flags the section just played
                    // (MeasureBuilder.ApplyBreak — the same dispatch as outside the block).
                    // Resume: the flag is baked into the adopted measures (both sides).
                    if (live)
                        builder.ApplyBreak(brk.Directive, brk.SourceStart);
                }
                else if (child is SectionReferenceSyntax reference)
                {
                    if (_sectionState.Sections.TryGetValue(reference.SectionName, out var section))
                    {
                        if (live)
                        {
                            RecordSectionStart(reference.SectionName, builder.CurrentMeasureIndex);
                            builder.SectionLabel = LabelForReference(reference);
                            builder.SectionLabelPosition = SectionDeclPos(reference.SectionName);
                        }
                        _pendingRole = SectionRepeatRole.Body;
                        await ProcessSection(section, processNodes, builder, reference.OctaveOffset);
                    }
                }
                else if (child is { Kind: SyntaxKind.SilentSectionReference } silent
                         && silent.GetChild(1) is SyntaxTokenNode silentName
                         && _sectionState.Sections.TryGetValue(silentName.Text, out var silentSection))
                {
                    // ~Name inside a repeat: render the section's music but show NO
                    // label. The top-level silent-reference case skips in-repeat nodes
                    // (IsInsideRepeatBlock), so without this the section's measures
                    // were dropped entirely, not just its label.
                    if (live)
                    {
                        RecordSectionStart(silentName.Text, builder.CurrentMeasureIndex);
                        builder.SectionLabel = LabelForSilentReference(silent, silentName.Text);
                        builder.SectionLabelPosition = SectionDeclPos(silentName.Text);
                    }
                    _pendingRole = SectionRepeatRole.Body;
                    await ProcessSection(silentSection, processNodes, builder,
                        SyntaxFacts.NetOctaveMarks(silent));
                }
                else if (child is FormAlternativeSyntax alt)
                {
                    MarkFormEdge(SectionPlayEdge.Volta);
                    _pendingRole = SectionRepeatRole.Ending;
                    _pendingPasses = Semantics.PassSet.Of(alt.Numbers);
                    // The ending's sections the book declares, in order: [1. C D] plays C
                    // then D on the same pass, under ONE bracket.
                    var sections = new List<(SyntaxNode Reference, string Name, SectionDeclarationSyntax Section)>();
                    foreach (var endingRef in alt.Sections)
                        if (Editing.SectionSymbols.ReferencedName(endingRef)?.Text is { } refName
                            && _sectionState.Sections.TryGetValue(refName, out var declared))
                            sections.Add((endingRef, refName, declared));
                    if (sections.Count > 0)
                    {
                        if (live)
                            builder.BeginAlternatives();
                        // Track measure index before processing this alternative
                        int startMeasureIndex = builder.CurrentMeasureIndex;

                        foreach (var (endingRef, refName, section) in sections)
                        {
                            if (live)
                            {
                                RecordSectionStart(refName, builder.CurrentMeasureIndex);
                                // `~` BINDS TO THE SECTION NAME, NOT TO THE ENDING — the
                                // tilde is the same one the plain `~Name` item carries and it
                                // hides the same thing: the section LABEL. The bracket, its
                                // number and its caps are the ending's own and are not the
                                // tilde's to take.
                                // ⚠️ UNTIL 2026-08-25 THIS ARM APPLIED IT TO THE OTHER LINE:
                                // the label was written unconditionally here while the bracket
                                // was gated on the tilde below, so `|: [1. ~B :|` printed B's
                                // label and drew no ending at all — exactly inverted (user
                                // report, scratch/ベースタブLy/repeat-disappear.lys).
                                builder.SectionLabel = LabelForEndingSection(endingRef);
                                builder.SectionLabelPosition = SectionDeclPos(refName);
                            }
                            // An ending's section IS a section reference with a bracket around
                            // it, marks included: `[1. B']` opens B an octave up for that
                            // ending only.
                            await ProcessSection(section, processNodes, builder, SyntaxFacts.NetOctaveMarks(endingRef));
                            // The next section of the SAME ending follows this one on the same
                            // pass: a plain sequential edge (a slur may run from C into D).
                            _pendingRole = SectionRepeatRole.EndingContinued;
                        }
                        if (live)
                        {
                            bool lastEnding = true;
                            for (int j = i + 1; j < repeat.SlotCount; j++)
                                if (repeat.GetChild(j) is FormAlternativeSyntax)
                                {
                                    lastEnding = false;
                                    break;
                                }
                            builder.EndAlternative(lastEnding);
                        }

                        // Track measure index after processing
                        int endMeasureIndex = builder.CurrentMeasureIndex;
                        // If we're mid-measure, include that measure
                        if (builder.CurrentItemCount > 0)
                            endMeasureIndex++;

                        // Collect the volta bracket's span — ONE bracket over every section.
                        // endMeasureIndex is exclusive (one-past-end); convert to inclusive
                        // for VoltaBracketItem which stores the last measure index
                        // ⚠️ NOT gated on a tilde — see the label above. Writing an ending
                        // with no bracket already has a spelling, and it is the one without
                        // the ending: `|: A :|` engraves the repeat and no volta.
                        // Resume: gated like every emission above — a skipped block's
                        // brackets are in the adopted table slice, and the frozen
                        // builder would pair (0, 0) here.
                        if (live)
                        {
                            int lastMeasure = Math.Max(startMeasureIndex, endMeasureIndex - 1);
                            pendingVoltaBrackets.Add(EndingBracket(alt, startMeasureIndex, lastMeasure));
                        }

                        // The last written ending returns when it plays on a pass before the last:
                        // `|: A [1,3. B] :| [2. C]` goes back to A after C (pass 3 plays B), and
                        // `[2-3. C]` after its pass-2 C — so it ends in the ':|' the author had no
                        // place to write; every reader plays that return (RepeatPasses). Until
                        // 2026-09-30 the page alone drew none.
                        // (Semantics.RepeatPasses.EndingReturns; measured: LilyPond 2.26 draws ':|'
                        // after "2." in the first shape, Lab sessions/p710/volta/lp-printed.png.)
                        if (IsLastWrittenEnding(repeat, i) && Semantics.RepeatPasses.EndingReturns(alt.Numbers, HighestPass(repeat)))
                        {
                            MarkFormEdge(SectionPlayEdge.Repeat);
                            await PushFormBarline(":|", alt.SourceStart, alt.Span);
                        }
                    }
                }
            }
        }

        // Each ending's right end follows its source (`]` hooks, `-]` stays straight) unless
        // its length cuts it short; the engraver's segment splitter opens only line-break
        // pieces of a hooked one.
        foreach (var bracket in pendingVoltaBrackets)
            AddVoltaBracket(bracket);
    }

    /// <summary>True when neither an ending nor a written <c>:|</c> follows the child at
    /// <paramref name="index"/> — the ending the block closes on, with no bar of its own.</summary>
    private static bool IsLastWrittenEnding(FormRepeatBlockSyntax repeat, int index)
    {
        for (int j = index + 1; j < repeat.SlotCount; j++)
            if (repeat.GetChild(j) is FormAlternativeSyntax || repeat.GetChild(j) is SyntaxTokenNode later && SyntaxFacts.FormBarText(later) == ":|")
                return false;
        return true;
    }

    /// <summary>The last pass of a repeat with endings: its highest ending number (the numbers
    /// are the passes — LYS1042, LYS1043).</summary>
    private static int HighestPass(FormRepeatBlockSyntax repeat)
    {
        int highest = 0;
        for (int j = 0; j < repeat.SlotCount; j++)
            if (repeat.GetChild(j) is FormAlternativeSyntax a)
                highest = Math.Max(highest, a.Numbers.DefaultIfEmpty(0).Max());
        return highest;
    }

    /// <summary>
    /// Adds an ending's bracket unless the score already has it — the same ending (its source
    /// position and number) at the same bar.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/engraver-init.ly:767 — Volta_engraver is consisted in the Score
    ///   context, so a score engraves ONE bracket per ending however many staves it has.
    /// The form is walked once per staff this score draws, and every walk reaches the same
    /// endings; until session 692 each walk added its own copy, so a staff + tab or grand-staff
    /// score drew every bracket once per staff, stacked on the same place (test/grandstaff-repeat,
    /// ABC.lys "both"). The harvest of omitted parts deduped by this same key; now every path does.
    /// </remarks>
    private void AddVoltaBracket(VoltaBracketItem volta)
    {
        foreach (var v in _voltaBrackets)
            if (v.StartMeasureIndex == volta.StartMeasureIndex
                && v.VoltaText == volta.VoltaText && v.SourcePosition == volta.SourcePosition)
                return;
        _voltaBrackets.Add(volta);
    }

    /// <summary>
    /// The bracket a form ending over bars <paramref name="first"/>..<paramref name="last"/>
    /// engraves — ONE HOME for the three separate settings (owner's design 2026-09-28): the
    /// RANGE is the bars given, the LENGTH is the ending's <c>@voltaBracket(…)</c> else the
    /// score's <c>layout { voltaBracket … }</c>, and the END SHAPE is <c>]</c> (hook) or
    /// <c>-]</c> (straight) — straight whenever the length cuts the bracket short.
    /// </summary>
    private VoltaBracketItem EndingBracket(FormAlternativeSyntax alt, int first, int last)
    {
        var length = alt.LengthUnder(_v.Meta.LayoutPlan.VoltaBracket);
        int lastCovered = length.LastBar(first, last);
        bool cut = lastCovered < last;
        return new VoltaBracketItem(first, lastCovered, alt.PrintedText,
            IsClosed: alt.EndsHooked && !cut, alt.SourceStart,
            FirstSystemOnly: length.Mode == Semantics.VoltaBracketLengthMode.Line,
            CutEndingLastMeasureIndex: cut ? last : -1);
    }

    /// <param name="octaveOffset">The net octave shift written on the REFERENCE that
    /// opened this play (<c>~B'</c> = +1, <c>~B,</c> = -1). It belongs to the play, not to
    /// the declaration, so it is threaded from the form walk rather than read off the
    /// section — the same section referenced twice can open at two different octaves.</param>
    private async ValueTask ProcessSection(SectionDeclarationSyntax section, Func<MusicSiteList, ValueTask> processNodes, MeasureBuilder builder, int octaveOffset = 0)
    {
        // Checkpoint/resume gate (CollectWalkProbe): a section wholly before the
        // resume target is in the adopted prefix — prologue, music and epilogue —
        // so it is skipped whole. The TARGET section skips only its prologue (it
        // ran inside the prefix); the container walk below restores the checkpoint
        // at the target invocation and runs the tail live. Section visits and
        // per-section invocation ordinals are deterministic per document, so a
        // recording and a resume of the same document address the same boundary.
        int visit = _sectionVisit++;
        _invocationInSection = 0;
        // Consumed at every play, live or skipped, so a resumed walk reads the same edges.
        var playStamp = new SectionPlayStamp(_pendingFormEdge, section.SectionName, _pendingRole,
            _pendingRunStart, _pendingRunStart ? _pendingRunCount : 0, _pendingRewind, _pendingPasses,
            NavMarkStamp.Encode(_pendingMarks));
        _pendingFormEdge = SectionPlayEdge.Sequential;
        _pendingRunStart = false;
        _pendingRewind = false;
        _pendingPasses = default;
        _pendingMarks.Clear();
        // A spliced walk adopted every remaining section — prologue, music,
        // padding epilogue — inside the recorded tail (the end checkpoint
        // carries the section maps and metadata the prologue would write).
        if (_suffixSpliced)
            return;
        // Record mode (cross-edit resume): the prologue consumes this section's
        // NAME (label + its data-pos) and header directives (the _sectionHeader*
        // map values are sourced from these direct children). Deliberately NOT
        // folded into MaxSourceRead — declarations often sit BELOW the music they
        // reference, so a scalar max would reject every checkpoint of every
        // phrase-style book. Recorded as discrete header-read spans instead; the
        // planner validates each checkpoint's read prefix span-by-span
        // (VoiceWalkRecording.HeaderReads).
        if (_probeRecording != null)
        {
            _walkHeaderReads.Add(new HeaderRead(section.Name.Span, ValueOnly: false));
            // The section's SHAPE (see HeaderRead.Structure): which kinds of children it
            // holds, in order, music runs collapsed — a node typed at section level is
            // a change every block's prologue sees, and no span below covers it.
            _walkHeaderReads.Add(new HeaderRead(section.FullSpan, ValueOnly: true, Structure: section));
            foreach (var child in section.ChildNodes())
                if (child is KeySignatureSyntax or TimeSignatureSyntax or TempoDeclarationSyntax
                    or PartialDeclarationSyntax or ClefDeclarationSyntax or OctaveDirectiveSyntax
                    or OverrideDeclarationSyntax or RevertDeclarationSyntax or OnceModifierSyntax)
                    _walkHeaderReads.Add(new HeaderRead(child.FullSpan, ValueOnly: false));
            // THE SECOND SOURCE: the prologue's key / time / tempo / partial come from the
            // header REGISTRY (Semantics.SectionHeaders, keyed by NAME), which is read off
            // EVERY declaration of the name the definitions walk offered it — a standalone
            // header (`section A { key g major }`) beside this by-part body is one. Until
            // session 794 only the node being played was read, so a keystroke inside a
            // header standing BELOW the part (where no checkpoint's read extent reaches)
            // resumed every bar of the play with the old key (MEASURED: 4 of 4 shapes
            // stale — key value, key value with a length change, a second section's key,
            // a `partial` typed into the header). Each other declaration of the name is a
            // structure read (a directive typed in or taken out, a body turned inline or
            // back, changes what the registry holds) and, when it registers, its first
            // key / time / tempo / partial a position-sensitive read like the node's own
            // (KeyDataPos and the tempo's PiecePositions burn their positions). A header
            // ABOVE the part costs nothing (stable under every edit below it); one BELOW
            // the part rejects the prefix under a length-changing edit above it — 0 of
            // 891 books on disk stand that way (p794's census; 17 stand above).
            RecordRegistrySourcesOf(section);
        }
        if (_resumePending is { } plan)
        {
            if (visit < plan.Checkpoint!.SectionVisit) // _resumePending is only armed with a prefix target
                return;
        }
        else
        {
            await ProcessSectionPrologue(section, builder, octaveOffset);
            // The play's first timed item carries the edge (MusicItem.BeginsSectionPlay).
            // Armed with the prologue, so a resume inside this play finds it in the
            // builder's checkpoint if no item has taken it yet.
            builder.ArmSectionPlay(playStamp);
        }

        int startMeasure = builder.CurrentMeasureIndex;
        _sectionStartMeasureForResume = startMeasure;
        await ProcessSectionBody(section, processNodes, builder, startMeasure);
    }

    /// <summary>The section-boundary prologue: frame/duration/meter/key/override
    /// reverts and the section's own header directives. Extracted verbatim from
    /// <see cref="ProcessSection"/> so the resume gate can skip it as one unit
    /// (it ran inside the adopted prefix when the resume target sits mid-section).</summary>
    private async ValueTask ProcessSectionPrologue(SectionDeclarationSyntax section, MeasureBuilder builder, int octaveOffset = 0)
    {
        // Reset the relative frame (and revert the octave mode to the file
        // default) at each section boundary. The default DURATION resets too, so a
        // section is self-contained: an un-numbered first note starts a quarter
        // regardless of the preceding section's last duration. Without this the
        // reprise `A` after `~B` (`g'1`) inherited B's whole-note and rendered its
        // quarter-note melody as whole notes.
        //
        // The reset stays and the CARRY is given by notation (user decision,
        // 2026-08-31): the reference's own trailing marks say which octave this play
        // opens in, so `~B'` re-anchors a whole octave up without touching B or any
        // other play of it. That is the whole of what the marks do — the duration and
        // the meter/key reverts below are unaffected, and a section's first note still
        // states its own value.
        _v.Octave.ResetForSection(octaveOffset);
        // An instrument change holds to the end of its section (ApplyInstrumentChange): each
        // play starts in the part's own transposition. Asked only of a book that writes one.
        if (_voiceName is { } changedPart && _root is { } changedRoot && Semantics.OnsetMarks.HasInstrumentChanges(changedRoot))
            ApplyTranspose(GetPartDefaults(changedRoot, changedPart, PagePitchOf(changedPart), _fileIsConcert, FileShiftInterval).transpose);
        _v.DefaultDuration = Fraction.Quarter;
        _v.DefaultDots = 0;

        // A bar the last play left open (music after its last bar line) is closed with silence
        // here — unless this section opens with a pickup (`partial`), which completes it: the
        // one way a section starts inside a bar (LYS2022). A bar being written at the end of a
        // section (`… | f1 | g4`) otherwise took the next section's bars into it, and a part that
        // writes nothing there was never padded (owner's report 2026-11-17, Lab
        // sessions/p1290/mylife/m3). The piece's last bar, with no play after it, is left as written,
        // and so is a PICKUP still pending (`section P { partial 2 }` whose body is `r8`): the next
        // section's music fills the rest of it (SectionBoundaryMeterRevertTests).
        if (_voiceName != null && builder.HasMeasureContent && !builder.PickupPending
            && !_sectionHeaders.Partials.ContainsKey(section.SectionName))
            await CloseOpenBar(builder, section.SourceStart);

        // A section is self-contained: settle the boundary so a section that OPENS with a
        // `|` closes an EMPTY measure of its own (owner's decision, 2026-08-28) rather than
        // pairing with — or anchoring against — whatever the previous section wrote.
        builder.ResetMeasureBoundary();

        // What is in force BEFORE the reset below, for the section head's restatements
        // (MeasureBuilder.SectionHead: one equal to this is no change, and is not drawn).
        builder.ArmSectionHead(new MeasureBuilder.SectionHeadState(
            builder.MeterInForce, new KeySignature(_v.Meta.KeySharps, _v.Meta.KeyCustom),
            _v.AmbientTonicStep, _v.AmbientTonicAlter, _v.AmbientTonicValid, ParseClefType(_v.Meta.Clef)));

        // The phrase auto-transpose baseline reverts with the key: a mid-section
        // modulation must not carry into the next section (nor a reused copy).
        // Unconditional — the running tonic can differ from home even when the
        // sharp count matches (A minor → C major both have 0 sharps).
        // …and THAT is also a key change the revert below must draw, so it is read first.
        bool tonicLeftHome = _v.AmbientTonicValid
            && (_v.AmbientTonicStep != _v.Meta.KeyTonicStep || _v.AmbientTonicAlter != _v.Meta.KeyTonicAlter);
        ResetAmbientTonicToHome();

        // Time and key revert to the SCORE level too, for the same self-containment:
        // a mid-section meter/key change must not leak past the section end (nor into
        // the same section reused elsewhere by the form). A section that wants a
        // different meter/key states it at its own start, which overrides this.
        //
        // Only redraw when a prior section actually left a different meter/key — so
        // the common case (nothing changed) emits nothing, and the first section
        // (running == score level) is a no-op. The redraw makes the revert visible
        // instead of silently leaving the previous signature on the staff.
        int sectionPos = section.Name.Span.Start;

        // Grob overrides reset to the part default at each section boundary (self-
        // containment, like clef/key/time): a section-internal override does not leak into
        // the next section. For each grob property the PREVIOUS section changed in-music,
        // restore the part-default value here, or revert when the part has no default.
        // (`once` overrides auto-pop, so they are never tracked here.)
        if (_sectionActiveGrobProps.Count > 0)
        {
            foreach (var (grob, prop) in _sectionActiveGrobProps)
            {
                if (_sectionResetOverrides.TryGetValue((grob, prop), out var defaultValue))
                    _grobOverrides.Add(new GrobOverride(grob, prop, defaultValue,
                        builder.CurrentMeasureIndex, builder.CurrentItemCount, false, _v.Cursor.StaffIndex));
                else
                    _grobReverts.Add(new GrobRevert(grob, prop,
                        builder.CurrentMeasureIndex, builder.CurrentItemCount, _v.Cursor.StaffIndex));
            }
            _sectionActiveGrobProps.Clear();
        }

        // A by-section section can carry its OWN grob directive
        // (`section A { override … melody {…} }`): a default for THIS section on every
        // staff. Collect it here — once per voice, staff-scoped — at the section start, and
        // track it so it resets at the next boundary (and re-applies on a reprise). An
        // inline-music section walks its override as music instead, so it is excluded.
        if (!SectionHasInlineMusic(section))
        {
            // Direct children only — the old descendant walk re-read the section's whole
            // music body to apply a filter (`child.Parent == section`) that IS the
            // direct-child test, so the narrowing is an identity (session 145: that walk
            // enumerated 234k nodes per keystroke per part on perf-fingbeam1k). The kind is
            // read off the green slot, and only an override's red is built (session 521).
            var green = section.Green;
            for (int i = 0; i < green.SlotCount; i++)
            {
                if (green.GetSlot(i)?.Kind != SyntaxKind.OverrideDeclaration)
                    continue;
                var secOv = (OverrideDeclarationSyntax)section.GetChild(i)!;
                CollectOverride(secOv, builder.CurrentMeasureIndex, builder.CurrentItemCount,
                    isOnce: false, staffIndex: _v.Cursor.StaffIndex);
                _sectionActiveGrobProps.Add((secOv.GrobName.Text, secOv.PropertyName.Text));
            }
        }

        // Clef reverts to the part default the same way: a section that opens without its
        // own `clef` uses the part clef, so a mid-section clef change in a prior section
        // (or the same section played earlier) does not leak in. A section that opens with
        // its own `clef` overrides this at the music walk. Only redraw when it actually
        // differs (first section is a no-op). The octave frame is not touched: a clef is
        // drawing only (InstrumentDefaults.DefaultAnchorOctave).
        if (_v.Meta.Clef != _sectionResetClef)
        {
            _v.Meta.Clef = _sectionResetClef;
            await AddItemAsync(builder, new ClefChangeItem(ParseClefType(_sectionResetClef), sectionPos));
        }

        // A section can state its own time (by-section or a standalone header): apply
        // it and re-arm the measure length; otherwise revert to the score meter.
        if (_sectionHeaders.Times.TryGetValue(section.SectionName, out var sectionTime)
            && builder.AtPieceOpening)
        {
            // The section that OPENS the piece states the piece's opening meter: it
            // replaces the initial signature, exactly as a `time` written before the first
            // note does in the music walk (TimeSignatureSyntax, AtPieceOpening). Adding a
            // change item here printed the meter twice — the initial one and the change —
            // "C C" for a `section A { time 4/4 … }` that opens the form (2026-09-26).
            // LILYPOND-REF: lily/time-signature-engraver.cc:94-122 process_music — one
            //   TimeSignature per timestep.
            _v.Meta.TimeBeats = sectionTime.Beats;
            _v.Meta.TimeBeatsText = sectionTime.BeatsText;
            _v.Meta.TimeGrouping = sectionTime.Grouping;
            _v.Meta.TimeBeatType = sectionTime.BeatType;
            _v.Meta.TimeSenzaMisura = sectionTime.IsSenzaMisura;
            builder.SetMeter(new Meter(sectionTime.Beats, sectionTime.BeatType, sectionTime.BeatsText, sectionTime.Grouping),
                sectionTime.IsSenzaMisura);
            builder.MeterInForce = new TimeSignature(sectionTime.Beats, sectionTime.BeatType,
                sectionTime.BeatsText, sectionTime.IsSenzaMisura, sectionTime.Grouping);
        }
        else if (sectionTime is not null)
        {
            var headerTime = new TimeSignature(sectionTime.Beats, sectionTime.BeatType,
                sectionTime.BeatsText, sectionTime.IsSenzaMisura, sectionTime.Grouping);
            // A header restating the meter the section before left is no change unless written
            // `time!` (MeasureBuilder.SectionHead, LILYSHARP-OWN): no reset stands here yet, so
            // there is nothing to withdraw.
            if (builder.SectionHead is { } head && head.SameMeter(headerTime) && !sectionTime.IsForced)
                builder.MeterInForce = headerTime;
            else
                // A `time none` header carries no ink and no width — TimeSignatureChangeItem.Blanked.
                await AddItemAsync(builder, new TimeSignatureChangeItem(headerTime, sectionPos)
                {
                    Blanked = sectionTime.IsSenzaMisura,
                });
            builder.SetMeter(new Meter(sectionTime.Beats, sectionTime.BeatType, sectionTime.BeatsText, sectionTime.Grouping),
                sectionTime.IsSenzaMisura);
        }
        else
        {
            // No section meter: revert the running meter to the SCORE level — the home the
            // builder was armed with (MeasureBuilder.SetHomeMeter, from _scoreTime: not
            // _v.Meta.Time, which a mid-music `time` in a prior section has mutated). Redrawn
            // only when the previous section left a different meter (MeasureBuilder.RevertMeterToHome).
            builder.RevertMeterToHome(sectionPos);
        }

        // A section can state its own tempo, printed as a metronome mark at its start.
        if (_sectionHeaders.Tempos.TryGetValue(section.SectionName, out var sectionTempo))
        {
            // At the very first timestep the section tempo IS the piece's opening tempo,
            // so it REPLACES the score's initial metronome mark rather than stacking a
            // second one on top of it (the initial time signature collapses the same
            // way). Anywhere else it prints a metronome mark at the section start.
            // ProcessSection runs once PER PART; a section tempo is a score-level mark
            // that must engrave ONCE — without this guard a grand staff printed the
            // metronome mark twice, stacked (mirrors the navigation-mark guard).
            // A loop, not Any: the predicate captured builder and sectionPos, which made this
            // method's environment a class built on every section, plus a delegate
            // (session 535).
            bool tempoAlready = false;
            foreach (var m in _musicMarks)
                if (m.Type == MusicMarkType.Tempo
                    && m.MeasureIndex == builder.CurrentMeasureIndex
                    && m.SourcePosition == sectionPos)
                {
                    tempoAlready = true;
                    break;
                }
            if (builder.AtPieceOpening)
                CollectTempo(sectionTempo);
            else if (tempoAlready)
            {
                // already emitted for an earlier staff of this section
            }
            else if (_sectionHeaders.RestatesTempo(section.SectionName, _tempoStanding))
            {
                // The tempo already standing, held over this section: it changes nothing and
                // draws nothing (SectionHeaders.RestatesTempo; `tempo!` draws it anyway).
            }
            else if (SectionTempoMark(sectionTempo, builder.CurrentMeasureIndex, sectionPos,
                         builder.CurrentItemCount, builder.CurrentDuration) is { } tempoMark)
                _musicMarks.Add(tempoMark);
            _tempoStanding = sectionTempo.Value;
        }
        else if (builder.AtPieceOpening)
        {
            // Every staff's walk starts from the file's own tempo. A LATER section that states
            // none keeps the tempo standing: a tempo is the piece's flow and not a section's
            // (THE TEMPO IS NOT RESET AT A SECTION — owner's decision 2026-08-31, HANDOFF §3;
            // from 2026-11-12 to 2026-11-15 such a section went back to the file's tempo and
            // printed it, which the owner had not decided and took back).
            _tempoStanding = _fileTempo;
        }

        // A section's own starting key sits beside the part blocks (by-section) or in
        // a standalone by-part header (`section A { key g major }`) — either way it is
        // NOT reached by the per-part music walk. Apply it here (transposed per voice,
        // printed on every staff); it overrides the score-level revert below. Keyed by
        // section NAME so a standalone header applies whichever node represents the
        // section. An inline-music section walks its `key` as music, so it is not mapped.
        if (_sectionHeaders.Keys.TryGetValue(section.SectionName, out var sectionKey))
        {
            await ApplyKeySignatureChange(sectionKey, builder);
        }
        // ⚠️ THE TONIC COUNTS, NOT ONLY THE SIGNATURE: a section in E minor followed by one at
        // the score's G major is a key change with the same one sharp, and the twin restores
        // it (LilyPondExporter: `_keySharps != _restoreKeySharps || _tonic != _homeTonic`),
        // which LilyPond engraves as a KeySignature. Until session 733 only the sharps were
        // compared here, so the page kept silent where the twin's page redrew the sharp.
        // LILYPOND-REF: lily/key-engraver.cc:141-152 process_music — a key event creates the
        //   visible KeySignature (create_key (false)) whatever its alterations.
        else if (_v.Meta.KeySharps != _sectionResetKeySharps || _v.Meta.KeyCustom != _sectionResetKeyCustom
                 || tonicLeftHome)
        {
            var previousKey = new KeySignature(_v.Meta.KeySharps, _v.Meta.KeyCustom);
            _v.Meta.KeySharps = _sectionResetKeySharps;
            _v.Octave.KeyRespell = _sectionResetKeyRespell;
            _v.Meta.KeyCustom = _sectionResetKeyCustom;
            // The revert is a key change for the Roman-numeral degrees too: a section after
            // one that wrote `key f major` is back in the home key, and `chords … as roman`
            // read it in F until session 905 (C showed as V). A custom home key has no tonic.
            // The rows' home is the FILE's key where one was taken (a part's header key is that
            // part's home, not the score's — owner's decision 2026-11-20, session 1336).
            if (_sectionResetKeyCustom == null)
                RecordKeyAtMeasure(builder.CurrentMeasureIndex, _fileKeyTonicStep ?? _v.Meta.KeyTonicStep,
                    _fileKeyTonicStep != null ? _v.Meta.InitialKeySharps : _sectionResetKeySharps);
            await AddItemAsync(builder, new KeySignatureChangeItem(
                new KeySignature(_v.Meta.KeySharps, _v.Meta.KeyCustom), previousKey, sectionPos)
            {
                // The section's clef revert above has already run, so this is the new clef.
                Clef = ParseClefType(_v.Meta.Clef),
            });
        }

        // A section can begin with a pickup (`section A { partial 4  melody { … } }`):
        // shorten its first measure, per part. Applied after any section meter so the
        // pickup restores to the section's own time when it closes.
        if (_sectionHeaders.Partials.TryGetValue(section.SectionName, out var sectionPartial))
            builder.SetPartial(sectionPartial.ToFraction());

    }

    /// <summary>The section's container walk and padding epilogue — the part of
    /// <see cref="ProcessSection"/> after the prologue (see the resume gate there).</summary>
    private async ValueTask ProcessSectionBody(SectionDeclarationSyntax section,
        Func<MusicSiteList, ValueTask> processNodes, MeasureBuilder builder, int startMeasure)
    {
        bool matched = false;
        // The block this voice's music for the section was walked from (null: none) — where a
        // bar it does not write yet is to be written (BlockEndForTyping, the padding below).
        SyntaxNode? walkedBlock = null;
        // The score's meter in this section (SectionMeterPlan): armed for the play, so the
        // walk and the padding below apply what other parts write at each bar's start.
        var meterChanges = _voiceName != null ? MeterPlan().ChangesOf(section.SectionName) : null;
        if (meterChanges != null)
            _meterCursor = new MeterCursor(section.SectionName, VoiceContainerOf(section), builder.LogicalMeasureIndex, -1);
        // Direct children only: a PartBlockSyntax is produced exclusively by
        // ParseSectionItem (Parser.Sections.cs — the Identifier and clef-keyword arms),
        // so every part block is a DIRECT child of its section declaration. The old
        // descendant walk visited part v's entire music body before reaching sibling
        // part w — O(section) per part, per section, per keystroke.
        // The scan reads the KIND off each green slot and builds a red only for a part
        // block: ChildNodes() built one for every direct child to type-test it, and in a
        // single-part book (`section A { c d e }`) the direct children ARE the music —
        // MEASURED (session 521, Release, the owner's corpus, 232 books × eight forward
        // keystrokes): 512 reds a keystroke, 358 of them notes, built here to be asked
        // "are you a part block?" and, for the bars the resume adopts, nothing else.
        var sectionGreen = section.Green;
        for (int i = 0; i < sectionGreen.SlotCount; i++)
        {
            if (sectionGreen.GetSlot(i)?.Kind != SyntaxKind.PartBlock)
                continue;
            var partBlock = (PartBlockSyntax)section.GetChild(i)!;
            if (_voiceName == null || partBlock.Name == _voiceName)
            {
                await ProcessMusicContainer(partBlock, processNodes);
                matched = true;
                walkedBlock = partBlock;

                // One part block per voice name; stop looking. (A null voice
                // is single-staff and legitimately concatenates every block.)
                if (_voiceName != null) break;
            }
        }

        // A SECOND DECLARATION of the name holds this voice's block: `section A { p { … } }`
        // and, further down, `section A { q { … } }`. One declaration is the representative
        // and only its blocks were walked, so q's staff was empty bars and nothing was said
        // — where the MIDI, the MusicXML and the LilyPond twin, which gather every declaration
        // of the name, played q (grammar evaluation 3, 2026-11-13). LILYSHARP-OWN: the grid's
        // rule is that a section gathers its parts' music wherever it is declared, each
        // (section, part) cell once (DuplicateCellValidator, LYS7001) — so the page gathers too.
        if (!matched && _voiceName != null
            && _sectionState.BySectionCells.TryGetValue((section.SectionName, _voiceName), out var elsewhere)
            && elsewhere.Parent != section)
        {
            await ProcessMusicContainer(elsewhere, processNodes);
            matched = true;
            walkedBlock = elsewhere;
        }

        // By-part fallback: this section's music for the current voice is not a
        // part-block here but lives inside `part <voice> { section <name> { ... } }`.
        if (!matched && _voiceName != null
            && _sectionState.GroupedByPartCells.TryGetValue((section.SectionName, _voiceName), out var cell))
        {
            await ProcessMusicContainer(cell, processNodes);
            matched = true;
            walkedBlock = cell;
        }

        // Single-part shorthand: bare music written straight into a top-level section
        // (`part bl { clef bass } section A { c d e }`) is the lone part's music for this
        // section — no part cell wraps it. Walk the section's OWN direct music (expanding
        // phrase refs) for the current voice. (In a by-part file this loose music belongs
        // to no part and is reported by SectionMusicNeedsPartValidator; rendering it here is
        // harmless.) Only a GENUINE top-level section — a by-part section lives inside a
        // part and its inline music is that part's alone, so other voices must spacer-fill it.
        if (!matched && section.Parent is CompilationUnitSyntax && SectionHasInlineMusic(section))
        {
            // The section's direct children as lazy sites — the same two shapes
            // ProcessMusicContainer hands a part block's music in (a lazy list the resumed
            // collect seeks into by slot path, an eager one for the recording collect), on
            // a rule that collects the direct children and descends into nothing. Until
            // session 521 this arm wrapped the children ALREADY RED ("preset"): every note
            // of a single-part section was materialised on every keystroke, adopted prefix
            // included, and a preset list has no gather root, so no checkpoint could seek.
            if (WalkProbe is { IsRecording: false } resumer)
            {
                var lazySites = RentGatherSites();
                await processNodes(MusicSiteList.Lazy(section, s_inlineSiteRule,
                    InlineSectionSites(section), GatherContainerSiteDelegate, resumer, lazySites));
                GiveGatherSites(lazySites);
            }
            else
            {
                var inline = RentGatherSites();
                foreach (var site in InlineSectionSites(section))
                    GatherContainerSite(site, inline);
                await processNodes(MusicSiteList.Eager(inline, section));
                GiveGatherSites(inline);
            }
        }

        // Pad this voice up to the section's canonical bar count so every staff stays
        // aligned — whether this voice does not define the section AT ALL (fill it
        // whole) or defines it with TOO FEW bars (fill only the shortfall). Without
        // this the section is short here, the staff ends up under-length, and every
        // part after it drifts out of alignment. The filler is invisible spacer rests
        // (`s`, not `R`, so they never collapse into a multi-measure rest); the
        // caller's pending SectionLabel still lands on the first filled measure, so
        // the section mark shows on this staff too. Only pad at a clean bar boundary
        // (a mid-measure section is malformed and flagged elsewhere).
        // A mid-section resume restored the builder AFTER startMeasure was read off
        // the pre-restore builder; the checkpoint carries the section's true start.
        if (_resumeRestoredSectionStart is { } resumedStart)
        {
            startMeasure = resumedStart;
            _resumeRestoredSectionStart = null;
        }

        // "A clean bar boundary" is a bar with nothing TIMED in it yet — not a bar with no
        // items: the prologue's own `time` / `key` change items stand there for a part that
        // writes nothing in the section. Until session 844 this asked CurrentItemCount == 0,
        // so a section opening with `time 3/4` or `key …` was not padded at all in a part
        // that did not write it — the page lost the whole section from that staff and every
        // later bar slid left (HANDOFF §2 F-hdrsilent: 4 bars drawn of 6, `lysc check`
        // silent). Each filler bar is worth what an empty bar is worth HERE (BarLength: the
        // header's meter, its pickup first), not the score meter in _v.Meta.
        // A bar this voice left OPEN at the section's end — music after its last bar line, as a
        // bar being written is (`… | g1 | d,4` while the next note is still to come) — is closed
        // with silence when the section has bars past it, so the padding below fills them: the
        // open bar cannot be a short bar the next play's pickup completes, with bars still to
        // come in this play. Owner's report 2026-11-17 (My Life, a bass line written by hand under
        // a chord chart): without its `|` the padding was skipped, the bar never closed, and every
        // later section's bars fell into it — the staff ended at the section, the chords of the
        // rest of the piece crowded over its last bars (Lab sessions/p1290/mylife/m1).
        if (_voiceName != null && builder.HasMeasureContent && ExpansionBudgetExceededAt == null)
        {
            int canonicalBars = GetCanonicalSectionBars(section);
            if (_probeRecording != null)
            {
                _walkMaxSourceRead = Math.Max(_walkMaxSourceRead, section.SourceStart + 1);
                _walkCanonicalReads.Add((section.SectionName, canonicalBars));
            }
            if (builder.CurrentMeasureIndex - startMeasure + 1 < canonicalBars)
                await CloseOpenBar(builder, section.SourceStart);
        }

        if (_voiceName != null && !builder.HasMeasureContent)
        {
            // Record mode: the canonical bar count is a function of EVERY part's
            // music for this section — and of the phrase bodies they reference — and
            // the decision "no padding needed" reads it just as much as the padding.
            // It is recorded as a VALUE read (VoiceWalkRecording.CanonicalReads), which
            // the resume re-counts on the edited text. ⚠️ It used to fold the whole
            // section span and every part's cell of the section into MaxSourceRead: in a
            // by-part book (`part bass { section A { … } }` — 327 of the owner's 333)
            // another part's cells sit further down the file, so every checkpoint after
            // the first section end read past an edit to this part, and the resume
            // restarted from the walk's head (MEASURED session 592: 429 of 1,064 far
            // restore points). The padding's spacers still cite the section's start, a
            // POSITION, so that one stays in the read extent.
            if (_probeRecording != null)
                _walkMaxSourceRead = Math.Max(_walkMaxSourceRead, section.SourceStart + 1);
            int produced = builder.CurrentMeasureIndex - startMeasure;
            // A collect that overran its expansion budget is truncated music: what it drew
            // is shorter than any count of the source (`R1*1000` under a cap of 10 draws 11
            // bars), so padding it up to the count would draw the truncation as silence.
            int canonical = ExpansionBudgetExceededAt == null ? GetCanonicalSectionBars(section) : 0;
            if (_probeRecording != null)
                _walkCanonicalReads.Add((section.SectionName, canonical));
            // The section's last bar as the parts that write it leave it: short, when the next
            // play's pickup completes it (SectionShortEnds). Another value every part's music
            // decides, recorded beside the count for the same reason.
            var shortEnd = produced < canonical ? ShortEndOf(section.SectionName) : null;
            if (_probeRecording != null && produced < canonical && _sectionHeaders.Partials.Count > 0)
                _walkCanonicalReads.Add((section.SectionName + ShortEndRead, ShortEndCode(shortEnd)));
            // Where a bar this part does not write yet is to be written (owner's request
            // 2026-11-20: a bass line added by ear under a chord chart — a click on the next bar
            // of the bass staff went to the section's head): the end of the part's block in this
            // section, where the next bar would be typed. The spacers keep citing the section's
            // start (the resume reads that); the bar's written place (Measure.WrittenStart) is
            // what the preview's click goes to. No block here: the section's head, as before.
            int typeAt = produced < canonical && walkedBlock != null ? BlockEndForTyping(walkedBlock) : -1;
            if (typeAt >= 0 && _probeRecording != null)
                _walkMaxSourceRead = Math.Max(_walkMaxSourceRead, typeAt + 1);
            for (int i = produced; i < canonical; i++)
            {
                if (typeAt >= 0)
                    builder.NoteWrittenStart(typeAt);
                // A padding bar is a bar of the score's meter there (SectionMeterPlan).
                await ApplyPlannedMeter(builder);
                // …and under `time none` a bar as long as the part that writes it makes it,
                // closed here: no clock closes an unmetered bar (SectionMeterPlan.UnmeteredBarLength;
                // grammar evaluation 3, 2026-11-13 — the padding ended a bar short).
                if (builder.SenzaMisura)
                {
                    if (MeterPlan().UnmeteredBarLength(section.SectionName, builder.LogicalMeasureIndex - startMeasure) is { } unmetered
                        && unmetered > Fraction.Zero)
                        await AddItemAsync(builder, new RestItem(unmetered, 0, section.SourceStart) { IsSpacer = true });
                    builder.HandleBarline(BarlineType.Single, section.SourceStart);
                    continue;
                }
                if (i == canonical - 1 && shortEnd is { } cut && cut < builder.CurrentMeasureLength)
                {
                    // Shorter than the bar's clock, so closed here, as the writing parts' own
                    // bar line closes theirs.
                    await AddItemAsync(builder, new RestItem(cut, 0, section.SourceStart) { IsSpacer = true });
                    builder.HandleBarline(BarlineType.Single, section.SourceStart);
                    continue;
                }
                await AddItemAsync(builder, new RestItem(builder.CurrentMeasureLength, 0, section.SourceStart) { IsSpacer = true });
            }
        }
        _meterCursor = null;
    }

    /// <summary>
    /// Where the next bar of a part's block is typed: just after the block's last token before
    /// its closing brace — its last bar line, say — and one space further when a space follows
    /// it there (<c>c1 | ⏎</c> → after <c>"| "</c>, ready for the next note). Just after the
    /// opening brace for an empty block. -1 when the block has no closing brace.
    /// </summary>
    internal static int BlockEndForTyping(SyntaxNode block)
    {
        // The closing brace: the block's last token (descending into its last child).
        var close = LastToken(block);
        if (close == null || close.Kind != SyntaxKind.CloseBrace || close.Span.Length == 0)
            return -1;
        var before = TokenBefore(close);
        if (before == null)
            return -1;
        int at = before.Span.End;
        // The text between the two (trailing trivia of one, or leading trivia of the other).
        string full = before.ToFullString();
        int trail = before.Span.End - before.FullSpan.Start;
        char next = trail < full.Length ? full[trail]
            : close.Span.Start > close.FullSpan.Start ? close.ToFullString()[0] : '\0';
        return next is ' ' or '\t' ? at + 1 : at;
    }

    private static SyntaxTokenNode? LastToken(SyntaxNode node)
    {
        for (int i = node.SlotCount - 1; i >= 0; i--)
        {
            var child = node.GetChild(i);
            if (child is SyntaxTokenNode t)
            {
                if (t.Span.Length > 0)
                    return t;
                continue;
            }
            if (child != null && LastToken(child) is { } inner)
                return inner;
        }
        return null;
    }

    private static SyntaxTokenNode? TokenBefore(SyntaxNode token)
    {
        for (SyntaxNode? node = token; node?.Parent is { } parent; node = parent)
        {
            // (the node's own slot: the parent caches its reds, so the same instance comes back)
            int slot = parent.SlotCount - 1;
            while (slot >= 0 && !ReferenceEquals(parent.GetChild(slot), node))
                slot--;
            for (int i = slot - 1; i >= 0; i--)
            {
                var sibling = parent.GetChild(i);
                if (sibling is SyntaxTokenNode t)
                {
                    if (t.Span.Length > 0)
                        return t;
                    continue;
                }
                if (sibling != null && LastToken(sibling) is { } inner)
                    return inner;
            }
        }
        return null;
    }

    /// <summary>
    /// Closes the bar a voice left open — music after its last bar line — with a silent spacer
    /// to the bar's length (under <c>time none</c>, where no clock fills a bar, with a bar line
    /// where it stands): what the bar holds is drawn, the rest of it stays empty, as a bar still
    /// being written is. The model of the bars reads such a bar the same way — one bar, a short
    /// one (LYS2001 says so) — and so does the cross-part check that pads the rest of the section.
    /// </summary>
    private async ValueTask CloseOpenBar(MeasureBuilder builder, int sourcePosition)
    {
        if (!builder.SenzaMisura)
        {
            var left = builder.CurrentMeasureLength - builder.CurrentDuration;
            if (left > Fraction.Zero)
                await AddItemAsync(builder, new RestItem(left, 0, sourcePosition) { IsSpacer = true });
        }
        if (builder.HasMeasureContent)
            builder.HandleBarline(BarlineType.Single, sourcePosition);
    }

    // The short last bar of each section a silent part was padded through (SectionShortEnds),
    // and the book's semantic voices it is read from: built on first use per collect, cleared
    // with _canonicalByName (Reset). Nothing is read unless some section's header has a
    // `partial` — the only thing that completes a short bar.
    private Dictionary<string, Fraction?>? _shortEnds;
    private (List<SectionBarCounts.SemanticVoice> Voices, IReadOnlyDictionary<string, SyntaxNode> Phrases)? _shortEndVoices;

    /// <summary>The suffix of a short-end read's name in <see cref="VoiceWalkRecording.CanonicalReads"/>
    /// (no section is named with it).</summary>
    private const string ShortEndRead = "\u0001end";

    private static int ShortEndCode(Fraction? end)
        => end is { } f ? checked((int)f.Numerator * 65536 + (int)f.Denominator) : 0;

    private Fraction? ShortEndOf(string section)
    {
        if (_root == null || _sectionHeaders.Partials.Count == 0)
            return null;
        _shortEnds ??= new Dictionary<string, Fraction?>(StringComparer.Ordinal);
        if (_shortEnds.TryGetValue(section, out var known))
            return known;
        if (_shortEndVoices == null)
        {
            var phraseBodies = SectionBarCounts.PhraseBodies(_root);
            _shortEndVoices = (SectionBarCounts.SemanticVoices(_root, phraseBodies), phraseBodies);
        }
        var (voices, phrases) = _shortEndVoices.Value;
        int most = 0;
        foreach (var voice in voices)
            if (voice.SectionName == section && !voice.IsChords && !voice.IsLyrics && voice.Bars > most)
                most = voice.Bars;
        var opening = _sectionHeaders.Times.TryGetValue(section, out var time) && !time.IsSenzaMisura
            ? new Fraction(time.Beats, time.BeatType)
            : SectionShortEnds.HomeMeter(_root);
        return _shortEnds[section] = most == 0
            ? null
            : SectionShortEnds.OfSection(voices, phrases, section, most, opening, MeterPlan());
    }

    /// <summary>The voice's place in a section play under <see cref="SectionMeterPlan"/>: the
    /// section, the container this voice writes it in (null when it writes none), the bar
    /// the play began at and the last bar the plan was applied to.</summary>
    private readonly record struct MeterCursor(string Section, SyntaxNode? Container, int StartBar, int AppliedBar);

    private MeterCursor? _meterCursor;

    /// <summary>The container this collect's voice writes <paramref name="section"/> in — its
    /// part block, its by-part cell — or null when it writes none.</summary>
    private SyntaxNode? VoiceContainerOf(SectionDeclarationSyntax section)
    {
        foreach (var child in section.ChildNodes())
            if (child is PartBlockSyntax block && block.Name == _voiceName)
                return block;
        if (_voiceName != null && _sectionState.BySectionCells.TryGetValue((section.SectionName, _voiceName), out var elsewhere))
            return elsewhere;
        return _voiceName != null
            && _sectionState.GroupedByPartCells.TryGetValue((section.SectionName, _voiceName), out var cell)
            ? cell : null;
    }

    /// <summary>
    /// <c>instrument piccolo</c> on the page (docs/eval4-features-design.md §1): where the page
    /// moves a part away from its letters, it moves it by the instrument in force — from here
    /// to the end of the section, as a <c>key</c> written in the music holds. A part typed at
    /// concert pitch is printed for the instrument that plays it (−its transposition: the
    /// piccolo an octave under what it sounds, a B♭ clarinet a tone over); a score that prints a
    /// part typed as written at concert pitch moves it by the instrument's chromatic share
    /// (ConcertPitch.OutputShift). The key the part prints follows, drawn here where it changes;
    /// a part typed as written and printed for its player — the ordinary book — moves nothing.
    /// </summary>
    private async ValueTask ApplyInstrumentChange(InstrumentSwitchSyntax change, MeasureBuilder builder)
    {
        string preset = change.Preset;
        if (_voiceName is not { } part || _root is not { } root || preset.Length == 0
            || !InstrumentDefaults.IsKnownInstrument(preset)
            || ConcertPitch.FindPart(root, part) is not { } decl)
            return;
        var header = PartHeaderDefaults.Read(decl);
        bool lettersConcert = ConcertPitch.PartMode(decl) ?? _fileIsConcert;
        bool pageConcert = PagePitchOf(part) ?? lettersConcert;
        int to = InstrumentDefaults.GetTransposition(preset);
        int chromatic = to % 12 == 0 ? 0 : to;
        int delta = (lettersConcert ? header.TranspositionSemitones - to : 0)
            + (pageConcert ? chromatic - header.ConcertShiftSemitones : 0);
        // The part's own transpose (the header's, as GetPartDefaults composes it) with the
        // instrument's difference on it, then the score's — ApplyTranspose's composition.
        var (_, _, _, partTranspose, _, _) = GetPartDefaults(root, part, PagePitchOf(part), _fileIsConcert, FileShiftInterval);
        var target = ComposeTranspose(
            PitchTransposer.NullIfIdentity(PitchTransposer.Compose(partTranspose,
                delta == 0 ? null : PitchTransposer.IntervalFromSemitones(delta))),
            ScoreTranspose);
        if (target == _v.Octave.GetTranspose())
            return;
        int printedBefore = _v.Meta.KeySharps;
        int source = printedBefore - _v.Octave.KeyShift;
        _v.Octave.SetTranspose(target);
        if (_v.Meta.KeyCustom != null)
            return; // a custom key is not respelled by a transpose
        int printed = _v.Octave.ArmKey(source);
        _v.Meta.KeySharps = printed;
        if (printed == printedBefore)
            return;
        _v.MeasureAccidentals.Clear();
        ShareKeyWithSpanBranches();
        if (builder.AtPieceOpening)
        {
            _openingKeyOverride = (printed, null);
            return;
        }
        await AddItemAsync(builder, new KeySignatureChangeItem(new KeySignature(printed), new KeySignature(printedBefore), change.SourceStart)
        {
            Clef = ParseClefType(_v.Meta.Clef),
        });
    }

    /// <summary>
    /// Apply a key-signature change at the builder's current position: update the running
    /// key metadata (transposed for this voice), advance the phrase auto-transpose baseline
    /// and the per-measure key map, and emit the <see cref="KeySignatureChangeItem"/>.
    /// Shared by a mid-music <c>key</c> and a by-section section's own <c>key</c>.
    /// </summary>
    private async ValueTask ApplyKeySignatureChange(KeySignatureSyntax keySig, MeasureBuilder builder)
    {
        var previousKey = new KeySignature(_v.Meta.KeySharps, _v.Meta.KeyCustom);
        var (previousTonicStep, previousTonicAlter, previousTonicValid)
            = (_v.AmbientTonicStep, _v.AmbientTonicAlter, _v.AmbientTonicValid);
        KeySignature newKey;
        if (keySig.IsCustom)
        {
            // Custom signature: alterations as written (transpose does not respell a
            // custom map). A custom key has no tonic — phrases placed here are unshifted.
            _v.Meta.KeySharps = 0;
            _v.Octave.KeyRespell = 0;
            _v.Meta.KeyCustom = KeySignature.EncodeCustom(keySig.CustomAlterations);
            newKey = new KeySignature(0, _v.Meta.KeyCustom);
            _v.AmbientTonicValid = false;
        }
        else
        {
            int newSharps = _v.Octave.ArmKey(CalculateKeySharps(keySig));
            _v.Meta.KeySharps = newSharps;
            _v.Meta.KeyCustom = null;
            newKey = new KeySignature(newSharps);
            // Advance the phrase auto-transpose baseline to this key's (written) tonic.
            _v.AmbientTonicStep = Math.Max(0,
                LilySharp.Core.Music.KeySpelling.StepOf(keySig.Pitch.BaseName));
            _v.AmbientTonicAlter = keySig.Pitch.AccidentalOffset;
            _v.AmbientTonicValid = true;
            // Record the modulation for Roman-numeral chord degrees at this bar onward
            // (per-voice walk, so the SortedDictionary dedups by measure).
            RecordKeyAtMeasure(builder.CurrentMeasureIndex,
                Math.Max(0, LilySharp.Core.Music.KeySpelling.StepOf(keySig.Pitch.BaseName)), newSharps);
        }
        // A key statement empties the accidental memory — even one that changes nothing.
        // LILYPOND-REF: lily/accidental-engraver.cc:108-130 Accidental_engraver::update_local_key_signature —
        //   localAlterations is set to a copy of the new keyAlterations in this context and every
        //   child, and process_music (:495-500) calls it whenever the key event handed over a new
        //   alist, which every \key does. A head after the change is judged against the key alone:
        //   `f'4 \key d \major f'` prints the natural on the second f' (LilyPond 2.26.0, Lab
        //   sessions/p971/probe5/p6-key-resets-memory).
        _v.MeasureAccidentals.Clear();
        // The key is the staff's: inside a span the other branches read it from here on, and
        // their memories empty too (stage ⑥ of the moment-order walk; LilyPond's Key_engraver
        // sits in Staff and the reset above walks the Staff's children).
        ShareKeyWithSpanBranches();

        // A key change at the very opening (bar 0, before any note sounds) IS the piece's
        // opening key, not a change within it — e.g. a top-level `key d major` overridden by
        // the first section's `key a major`. Fold it into the initial signature so the first
        // measure shows the FINAL key from the start, with no redundant change drawn. This
        // mirrors the opening time signature, which already collapses this way
        // (CaptureScoreContent takes _v.Meta.TimeBeats after the section's own time). The
        // running key state above is left as set, so mid-piece changes still draw normally.
        // Recorded PER VOICE (not the shared _v.Meta.InitialKeySharps): in a multi-staff
        // score each staff keeps its own opening key, so `part a { key c … }` and
        // `part b { key a … }` do not overwrite each other.
        if (builder.AtPieceOpening)
        {
            _openingKeyOverride = (_v.Meta.KeySharps, _v.Meta.KeyCustom);
            return;
        }

        // A key that changes nothing — signature AND tonic, as the section reset compares them —
        // is not drawn unless written `key!` (MeasureBuilder.SectionHead, LILYSHARP-OWN). At a
        // section head "nothing" is what the section before left, and the reset standing there
        // is withdrawn with it; elsewhere it is the key in force.
        var head = builder.SectionHead;
        bool unchanged = head is { } h
            ? h.Key == newKey && (newKey.Custom != null
                || (h.TonicValid && h.TonicStep == _v.AmbientTonicStep && h.TonicAlter == _v.AmbientTonicAlter))
            : previousKey == newKey && (newKey.Custom != null
                || (previousTonicValid && previousTonicStep == _v.AmbientTonicStep
                    && previousTonicAlter == _v.AmbientTonicAlter));
        if (unchanged && !keySig.IsForced)
        {
            if (head != null)
                builder.WithdrawStanding<KeySignatureChangeItem>();
            return;
        }

        // The TONIC's token, not the declaration's Position — see KeyDataPos.
        await AddItemAsync(builder, new KeySignatureChangeItem(newKey, previousKey, KeyDataPos(keySig))
        {
            Clef = ParseClefType(_v.Meta.Clef),
        });
    }

    /// <summary>
    /// True when the section has a direct-child MUSIC node (note / phrase reference /
    /// rest / …), as opposed to only directives (<c>key</c> / <c>time</c> / …) and part /
    /// chord / lyric blocks. An inline-music section walks its own <c>key</c> as music;
    /// a by-section or directives-only header does not.
    /// </summary>
    /// <remarks>
    /// THE ONE SPELLING — the MIDI exporter, the LilyPond exporter and
    /// MeasureValidator all read this predicate (2026-08-28, review ⑫). They used to
    /// carry their own copies, and the MIDI copy drifted: it did not exclude
    /// override/revert/once, so a header carrying a page directive beside its
    /// <c>key</c> (<c>section A { key g major  override … }</c>) was classed as
    /// inline music there, the key registration was skipped, and the .mid played the
    /// phrase in the home key while the page engraved it in the section's
    /// (MidiTests.SectionHeaderWithGrobOverride_StillRegistersItsKey). A
    /// section-level override IS a directive: this collector arms it as a section
    /// default at the section start and resets it at the next boundary (see the
    /// section-start collection above) — it never makes the section inline music.
    /// </remarks>
    internal static bool SectionHasInlineMusic(SectionDeclarationSyntax section)
    {
        // Read on the green slots: the answer is a function of the children's KINDS
        // (1:1 with the red types — SyntaxNode.CreateRed), and asking GetChild of every
        // slot built a red for each — the keyword and brace tokens and, in a single-part
        // book, the first note, three times a section a keystroke (session 521). The net
        // is SectionDirectChildrenGreenTests, which holds this to the red spelling.
        var green = section.Green;
        for (int i = 0; i < green.SlotCount; i++)
        {
            var child = green.GetSlot(i);
            if (child is null || child.IsToken)
                continue;
            if (IsSectionBlockOrDirectiveKind(child.Kind))
                continue; // a part / chord / lyrics block, or a directive — a section-level grob override doesn't make it inline
            return true; // a music node
        }
        return false;
    }

    /// <summary>Record mode: the header reads of every OTHER declaration of
    /// <paramref name="played"/>'s name that <c>CollectDefinitions</c> offered the header
    /// registry (<see cref="Semantics.SectionHeaders"/>) — the registry's input set, a
    /// grouped track's cells left out as the registry leaves them out. Each is a structure
    /// read (a cell that loses its last note and starts registering is a shape change —
    /// <c>CollectResumePlanner.ShapeWalk</c> tells a directive-only run from one with
    /// music); one that registers (no inline music) is read whole, position-sensitive: it
    /// holds nothing but directives, every one of which the prologue may apply, and a
    /// directive typed beside another is invisible to the shape (both runs collapse to one
    /// kind). Walk-order count: one pass over the file's declarations per section play,
    /// string compares only.</summary>
    private void RecordRegistrySourcesOf(SectionDeclarationSyntax played)
    {
        string name = played.SectionName;
        foreach (var decl in _sectionDeclarationsInOrder)
        {
            if (ReferenceEquals(decl, played) || decl.SectionName != name || IsInsideGroupedByPartTrack(decl))
                continue;
            _walkHeaderReads.Add(new HeaderRead(decl.FullSpan, ValueOnly: true, Structure: decl));
            if (!SectionHasInlineMusic(decl))
                _walkHeaderReads.Add(new HeaderRead(decl.FullSpan, ValueOnly: false));
        }
    }

    /// <summary>True for a STANDALONE HEADER: a section declaration holding only header
    /// directives — no part, chord or lyrics block and no inline music (<c>section A { partial 2 }</c>
    /// beside the cells or the by-part bodies that play A). Its directives reach every play of
    /// A through <see cref="Semantics.SectionHeaders"/>; it holds nothing to walk.</summary>
    internal static bool IsStandaloneHeader(SectionDeclarationSyntax section)
    {
        if (SectionHasInlineMusic(section))
            return false;
        var green = section.Green;
        for (int i = 0; i < green.SlotCount; i++)
        {
            var child = green.GetSlot(i);
            if (child is null || child.IsToken)
                continue;
            if (child.Kind is SyntaxKind.PartBlock or SyntaxKind.ChordPartBlock or SyntaxKind.LyricsBlock)
                return false;
        }
        return true;
    }

    /// <summary>The direct-child kinds that do NOT make a section inline music: its part,
    /// chord and lyrics blocks and its header directives.</summary>
    internal static bool IsSectionBlockOrDirectiveKind(SyntaxKind kind) => kind is
        SyntaxKind.PartBlock or SyntaxKind.ChordPartBlock or SyntaxKind.LyricsBlock
            or SyntaxKind.KeySignature or SyntaxKind.TimeSignature or SyntaxKind.TempoDeclaration
            or SyntaxKind.PartialDeclaration or SyntaxKind.ClefDeclaration or SyntaxKind.OctaveDirective
            or SyntaxKind.OverrideDeclaration or SyntaxKind.RevertDeclaration or SyntaxKind.OnceModifier;

    /// <summary>The inline arm's gather rule: a section's DIRECT children that are music
    /// candidates (collectable kinds and variable references — what
    /// <see cref="GatherContainerSite"/> sorts), descending into none of them. The one rule
    /// both shapes of the inline list and a checkpoint's seek (<see cref="MusicSiteList.TrySeek"/>)
    /// walk by.</summary>
    private static readonly GreenSiteRule s_inlineSiteRule = static g => (IsMusicCandidateKind(g.Kind), false);

    /// <summary>A top-level section's inline music as lazy sites — its direct music
    /// candidates in slot order, no red built until a site is consumed. Internal for the
    /// net (SectionDirectChildrenGreenTests) that holds it to the red spelling it replaced.</summary>
    internal static IEnumerable<GreenSite> InlineSectionSites(SectionDeclarationSyntax section)
        => section.GreenSitesLazy(s_inlineSiteRule);

    /// <summary>
    /// The canonical bar count of a section: the greatest bar count among every part
    /// that defines it (by-part cells across parts, or the sibling part blocks of a
    /// by-section section) AND every named chord track that writes it (a by-part
    /// chord-track cell, or a named chord block inside a by-section section). A
    /// section spans as many bars as its longest voice, so shorter parts pad up to this
    /// to stay aligned. A chord row is a voice of the section too: were it left out, a
    /// row longer than its melody would spill its trailing chords onto the next section's
    /// first bars, beside that section's own chords. The cross-part validator
    /// (<c>CrossPartMeasureValidator</c>, LYS2007) counts the same voices.
    /// </summary>
    private int GetCanonicalSectionBars(SectionDeclarationSyntax section)
    {
        // One answer per section per collect: the count is a pure function of the
        // syntax (GroupedByPartCells is filled once by CollectDefinitions), yet every
        // part's walk — and every reprise of the section in a form — re-counted every
        // part's bars from scratch, O(parts² × section syntax) per keystroke.
        if (_canonicalSectionBars.TryGetValue(section, out int cached))
            return cached;

        // THE ONE HOUSE (SectionBarCounts): every voice of the name — by-part cells,
        // chord-track cells, a by-section declaration's part blocks and named chord
        // blocks, the single-part shorthand — folded by name, once per collect (one green
        // walk over the section declarations). The page keeps the SYNTACTIC counter (its
        // remarks say what it undercounts and why the exporters use the semantic one).
        // Until 2026-09-10 this method folded the collector's own cell registry (parts only).
        // …over the section declarations the definitions walk met (every one, in the
        // pre-order the count's own KindSites walk would visit them) and the phrase table
        // it built, so the count costs this collect no walk of the tree: three whole-tree
        // green walks per collect before, paid on every keystroke (MEASURED, session 400).
        int max = CanonicalByName().TryGetValue(section.SectionName, out int bars) ? bars : 0;

        _canonicalSectionBars[section] = max;
        return max;
    }

    /// <summary>
    /// The prefix checkpoint <paramref name="plan"/> may restore, given that the canonical
    /// section bar counts its padding read (<see cref="VoiceWalkRecording.CanonicalReads"/>)
    /// must still hold on this collect's text: the planned target when all of them do,
    /// otherwise the last checkpoint taken before the first count that moved (null when none
    /// qualifies — the walk then runs live from its head, and may still splice).
    /// </summary>
    /// <remarks>
    /// Checked at walk entry and not in the planner because the count needs this collect's
    /// section and phrase tables (<see cref="CanonicalByName"/>). An earlier checkpoint
    /// passes every planner guard the target passed — the read extent and the header reads
    /// only grow along the walk — except the address shift, re-checked here.
    /// </remarks>
    private WalkCheckpoint? PrefixTargetWithStableCanonicalBars(VoiceResumePlan plan, CollectWalkProbe probe)
    {
        var target = plan.Checkpoint!;
        var reads = plan.Recording.CanonicalReads;
        if (target.CanonicalReadCount == 0)
            return target;
        if (reads == null)
            return null;
        var counts = CanonicalByName();
        int stable = 0;
        while (stable < target.CanonicalReadCount && stable < reads.Count
               && (reads[stable].Section.EndsWith(ShortEndRead, StringComparison.Ordinal)
                   ? ShortEndCode(ShortEndOf(reads[stable].Section[..^ShortEndRead.Length]))
                   : counts.GetValueOrDefault(reads[stable].Section)) == reads[stable].Bars)
            stable++;
        if (stable >= target.CanonicalReadCount)
            return target;

        var window = new CollectTailShifter.Window(probe.WindowPrefix, probe.WindowSuffixStart, probe.WindowDelta);
        WalkCheckpoint? best = null;
        foreach (var ck in plan.Recording.Checkpoints)
        {
            if (ReferenceEquals(ck, target) || ck.CanonicalReadCount > stable)
                break;
            if (ck.MeasureCount > 0 && window.TryShift(ck.NodeStart, out _))
                best = ck;
        }
        return best;
    }

    // section name -> canonical bar count for the whole book (SectionBarCounts.CanonicalByNameSyntactic);
    // computed on first use per collect, cleared with _canonicalSectionBars (Reset).
    private Dictionary<string, int>? _canonicalByName;

    private Dictionary<string, int> CanonicalByName()
        => _canonicalByName ??= SectionBarCounts.CanonicalByNameSyntactic(_sectionDeclarationsInOrder, _phraseGreens!);

    /// <summary>The page's canonical bar counts as this collect computes them — for the net
    /// that holds them equal to the whole-tree count on every book.</summary>
    internal Dictionary<string, int> CanonicalByNameForTest() => CanonicalByName();

    // The score's meter in each section (SectionMeterPlan): built on first use per collect,
    // cleared with _canonicalByName (Reset). Empty — one walk over the book's `time` nodes —
    // unless some `time` stands inside music.
    private SectionMeterPlan? _meterPlan;

    private SectionMeterPlan MeterPlan()
        => _meterPlan ??= _root != null ? SectionMeterPlan.Build(_root) : SectionMeterPlan.Empty;

    /// <summary>
    /// Bar count of a music scope (a part block or a by-part section cell),
    /// mirroring <see cref="MeasureBuilder.HandleBarline"/>'s bare-barline rules: a
    /// barline after music closes a bar; a <c>|</c> on an empty span closes an EMPTY
    /// measure — the one that OPENS the scope included, so <c>{ | | | | }</c> is four
    /// bars (owner's decision, 2026-08-28); a TYPED barline on an empty span is a
    /// decoration. A trailing partial bar (music after the last barline) counts. (Chords/lyrics tracks keep their own slot-style counting — see
    /// <see cref="ChordNameCollector.CountBars(LilySharp.Core.Syntax.ChordPartBlockSyntax)"/>
    /// — their barlines ARE the structure.)
    /// A <c>&lt;&lt; \\ &gt;&gt;</c> polyphonic span counts as ONLY its first voice's
    /// bars: the main stream advances by that voice while the others overlay the same
    /// measures, so counting every voice's barlines would multiply the bar count.
    /// </summary>
    internal static int CountBarsInScope(SyntaxNode scope)
        => CountBarsInScope(scope, out _, phrases: null);

    /// <summary>As <see cref="CountBarsInScope(SyntaxNode)"/>, and whether the last bar is
    /// still OPEN — music after the last bar line, counted as a bar of its own; a reader
    /// that appends bar lines to pad the scope closes it with its first one.</summary>
    internal static int CountBarsInScope(SyntaxNode scope, out bool trailingOpen)
        => CountBarsInScope(scope, out trailingOpen, phrases: null);

    /// <summary>
    /// As above, with the book's PHRASE table (name → the phrase's body green, or a
    /// variable's expression green): a phrase reference counts its body's bars, in a fresh
    /// bar frame (a phrase's edge closes an open bar, as the collector's phrase boundary
    /// does). Without the table a reference counts nothing — the shape the equivalence net
    /// (green ≡ red) still runs on. <c>R1*N</c> counts N bars and a <c>repeat</c> its
    /// body's bars COUNT times either way (2026-09-10; the count used to be one token, one
    /// bar, so a section written as three phrases read as ZERO bars — measured on 97
    /// sections of the fixture net, SectionVoicePaddingExportTests'
    /// SyntacticCanonical_MatchesSemantic_OnEveryNetBook).
    /// </summary>
    internal static int CountBarsInScope(SyntaxNode scope, out bool trailingOpen, PhraseBarTable? phrases)
    {
        int bars = 0;
        bool pendingMusic = false;
        bool confirmable = false; // the scope-start boundary is CONSUMED: a `|` there is a bar
        // The walk's own budget, the collector's cap (DefaultExpansionBudgetCap): phrase
        // ENTRIES it will still follow, and the bar count's ceiling. A phrase DAG doubling
        // per level (ExpansionBudgetTests' DagBook) or `R1*2000000000` must neither hang
        // this walk nor hand the page a count to pad up to — a collect that overran its
        // budget pads nothing (ProcessSection), so the ceiling only has to keep the sum sane.
        int budget = DefaultExpansionBudgetCap;
        var meter = ScoreMeterBefore(scope);
        WalkBars(scope.Green, ref bars, ref pendingMusic, ref confirmable, ref meter, phrases, activeRefs: null, ref budget);
        trailingOpen = pendingMusic;
        return Math.Min(DefaultExpansionBudgetCap, bars + (pendingMusic ? 1 : 0));
    }

    /// <summary>
    /// The meter in force where <paramref name="scope"/> opens — what a run <c>R4*40</c> is
    /// whole bars of (the walks' Rest arm, <see cref="Music.BarRest.WholeBars"/>): the last
    /// score-level <c>time</c> written before the scope's top-level declaration, as the
    /// semantic count arms it (<see cref="SectionBarCounts.SemanticVoices"/>); 4/4 with none;
    /// null under <c>time none</c>. The walk itself meets a section's or a part block's own
    /// <c>time</c>, and every one in the music. For the root (the whole book) there is nothing
    /// before: the walk meets them all.
    /// </summary>
    private static Semantics.Fraction? ScoreMeterBefore(SyntaxNode scope)
    {
        Semantics.Fraction? meter = Semantics.DurationCalculator.ParseTimeSignature(4, 4);
        var top = scope;
        while (top.Parent is { } parent && parent is not CompilationUnitSyntax)
            top = parent;
        if (top.Parent is not CompilationUnitSyntax root)
            return meter;
        foreach (var child in root.ChildNodes())
        {
            if (child == top)
                break;
            if (child is TimeSignatureSyntax time)
                meter = MeterOf(time);
        }
        return meter;
    }

    /// <summary>A <c>time</c>'s bar length, or null for <c>time none</c>.</summary>
    private static Semantics.Fraction? MeterOf(TimeSignatureSyntax time)
        => time.IsSenzaMisura ? null : Semantics.DurationCalculator.ParseTimeSignature(time.Beats, time.BeatType);

    /// <summary>
    /// <see cref="MeterOf(TimeSignatureSyntax)"/> off the green (the walk builds no red): the
    /// numerator tokens' sum (<c>3+2/8</c> is 5) over the denominator — the slots
    /// <see cref="TimeSignatureSyntax.Beats"/> and <c>BeatType</c> read — null for
    /// <c>time none</c> (the numerator slot a word) or a broken one.
    /// </summary>
    private static Semantics.Fraction? MeterOf(InternalSyntax.GreenNode time)
    {
        int beats = 0, beatType = 0;
        bool any = false, pastSlash = false;
        for (int i = 3; i < time.SlotCount; i++)
        {
            if (time.GetSlot(i) is not InternalSyntax.SyntaxToken t)
                continue;
            if (t.Kind == SyntaxKind.Slash) { pastSlash = true; continue; }
            if (t.Kind == SyntaxKind.OpenParen)
                break; // the beat grouping
            if (!int.TryParse(t.Text, out int v))
            {
                if (!pastSlash && t.Kind == SyntaxKind.Identifier)
                    return null; // `time none`
                continue;
            }
            if (!pastSlash) { beats += v; any = true; }
            else if (beatType == 0) beatType = v;
        }
        return any && beatType > 0 ? Semantics.DurationCalculator.ParseTimeSignature(beats, beatType) : null;
    }

    /// <summary>
    /// The phrase table the bar-counting walk reads: every <c>phrase NAME { … }</c> body and
    /// <c>NAME = …</c> expression under the root as greens (last declaration wins, the
    /// collector's <c>_variables</c> rule), plus the walk's memo of what each body counted.
    /// A body's count is a pure function of the body and the ONE bit of walk state that
    /// reaches into it (whether a leading <c>|</c> would confirm a close made just before
    /// the reference), so a phrase referenced from a hundred sections is walked once or
    /// twice per collect, not a hundred times — MEASURED before the memo (Release, 120
    /// sections × 2 parts × 3 references over 40 eight-bar phrases): +8.4% / +3.9% on the
    /// whole compile in the two orders, against a ±4% control (scratch/p363/perf-phrases.txt).
    /// </summary>
    internal sealed class PhraseBarTable
    {
        public Dictionary<string, InternalSyntax.GreenNode> Greens { get; } = new(StringComparer.Ordinal);
        /// <summary>(name, confirmable at entry, the meter at entry) → (bars the body adds, whether it
        /// leaves a bar open, the meter at its exit — a `time` in the body arms what follows).</summary>
        public Dictionary<(string Name, bool Confirmable, Semantics.Fraction? Meter), (int Bars, bool Pending, Semantics.Fraction? MeterOut)> Memo { get; } = new();
    }

    /// <inheritdoc cref="PhraseBarTable"/>
    internal static PhraseBarTable PhraseGreens(SyntaxNode root)
        => PhraseGreens(
            root.KindSites(SyntaxKind.PhraseDeclaration).OfType<PhraseDeclarationSyntax>(),
            root.KindSites(SyntaxKind.VariableDeclaration).OfType<VariableDeclarationSyntax>());

    /// <summary>The table over declarations a caller already holds, in document order — the
    /// collector's definitions walk meets every one and feeds them here (its fields say why).
    /// Every phrase, then every variable, a later declaration of a name winning.</summary>
    internal static PhraseBarTable PhraseGreens(
        IEnumerable<PhraseDeclarationSyntax> phrases, IEnumerable<VariableDeclarationSyntax> variables)
    {
        var table = new PhraseBarTable();
        foreach (var ph in phrases)
            table.Greens[ph.Name.Text] = ph.Body.Green;
        foreach (var vd in variables)
            table.Greens[vd.Name.Text] = vd.Expression.Green;
        return table;
    }

    /// <summary>
    /// The bar-counting walk, on GREENS. Session 155: after the flat-list
    /// gather went lazy, this was the walk that INHERITED the whole-book red
    /// first-touch (the session-152 remark's inheritance chain, third
    /// occurrence — stack samples put ~99% of the keystroke's remaining red
    /// creation here on perf-plain1k). The count is a pure function of kinds
    /// plus the bar token's text, all green-readable; kinds are 1:1 with the
    /// red types the old spelling switched on (<c>SyntaxNode.CreateRed</c>).
    /// The net is CanonicalBarsEquivalence (green count ≡ red-spelling count
    /// on every scope of every fixture book) — the old red walk stays below
    /// as its oracle.
    /// </summary>
    private static void WalkBars(InternalSyntax.GreenNode node, ref int bars, ref bool pendingMusic, ref bool confirmable,
        ref Semantics.Fraction? meter, PhraseBarTable? phrases, HashSet<string>? activeRefs, ref int budget)
    {
        for (int i = 0; i < node.SlotCount; i++)
        {
            var child = node.GetSlot(i);
            if (child == null || child.IsToken)
                continue; // the old walk recursed into tokens as a no-op (no slots)
            switch (child.Kind)
            {
                case SyntaxKind.Rest:
                    // `R1*N` is N bars written as one token (RestGreen's slot 3 is the count):
                    // N−1 here, the last one when the bar closes or stays pending. A run with
                    // a written value is dur × N in WHOLE BARS OF THE METER — `R4*5` in 5/4 is
                    // one bar, `R4*40` eight (BarRest.WholeBars, the collector's and
                    // MeasureModel's reading; counted as 40, the page padded 32 empty bars
                    // after it — the OMR's report, 2026-10-16). A bare `R*N` is N bars of
                    // whatever the meter is.
                    pendingMusic = true;
                    if (child.GetSlot(3) is InternalSyntax.SyntaxToken count
                        && int.TryParse(count.Text, out int n) && n > 1)
                    {
                        if (child.GetSlot(0)!.Text == "R"
                            && new DurationReading(child.GetSlot(1)) is { IsPresent: true } written
                            && Music.BarRest.WholeBars(
                                Semantics.Fraction.FromNoteValue(written.Value).Dotted(written.DotCount), n, meter) is int whole)
                            n = whole;
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + n - 1);
                    }
                    break;
                case SyntaxKind.TimeSignature:
                    // The meter the runs after it are whole bars of: a section's or a part
                    // block's own `time`, or one in the music.
                    meter = MeterOf(child);
                    break;
                case SyntaxKind.RepeatExpression:
                    // Played length, MeasureModel's reading (its class remarks): the body's
                    // bars COUNT times for every type but tremolo, which is one metric item
                    // (the page expands an in-music `repeat volta 2` into two bars too:
                    // audit/lpreg/voltagrace-probe.lys draws 2). Without durations this walk
                    // can only multiply the body's CLOSED bars: a body with no bar line at all
                    // is music like a note (a beat repeat of `c16 d e f` is a beat, not a
                    // bar — audit/lpreg/slashprobe.lys drew 4 bars for 1 when a turn counted
                    // as a bar), an open tail carries over ONCE, and music pending at the
                    // entry is absorbed by the body's first close (`grace { f8 } repeat volta
                    // 2 { b1 | }` is 2 bars, not 3). Under, never over: the page pads other
                    // voices up to this count, so an overcount pads them wrongly.
                    {
                        var type = (InternalSyntax.SyntaxToken)child.GetSlot(1)!;
                        if (type.Text == "tremolo")
                        {
                            pendingMusic = true;
                            break;
                        }
                        // A repeat of an unknown word is refused by the parser and played once.
                        const int turns = 1;
                        int bodyBars = 0; bool bodyPending = false; bool bodyConfirmable = false;
                        if (child.GetSlot(3) is { } body)
                            WalkBars(body, ref bodyBars, ref bodyPending, ref bodyConfirmable, ref meter, phrases, activeRefs, ref budget);
                        if (bodyBars == 0)
                        {
                            pendingMusic = true;
                            break;
                        }
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + (long)turns * bodyBars);
                        pendingMusic = bodyPending;
                        // The alternative clause's endings are written bars of their own.
                        if (child.GetSlot(4) is { } alternative)
                            WalkBars(alternative, ref bars, ref pendingMusic, ref confirmable, ref meter, phrases, activeRefs, ref budget);
                        // A closed body's exit is a bar boundary: a `|` right after it confirms
                        // the close (a body `c4 e g e |` played twice, then `|`, is two bars, not three).
                        confirmable = !pendingMusic;
                    }
                    break;
                case SyntaxKind.PercentMarkItem:
                    // A percent mark is the N bars it repeats, as `R1*N` is (a percent repeat
                    // is walked child by child: its body and bar lines are written bars).
                    pendingMusic = true;
                    if (PercentMarkSyntax.LengthOf(child.GetSlot(0)!.Text) is int markBars and > 1)
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + markBars - 1);
                    break;
                case SyntaxKind.VariableReference:
                    // A phrase reference is its body's bars, walked where it stands (the
                    // collector expands it there, ExpandVariable). Nothing without the table;
                    // a cycle is walked once; past the budget nothing (a DAG doubling per
                    // level is 2^19 entries from twenty lines — ExpansionBudgetTests).
                    if (phrases != null
                        && child.GetSlot(0) is InternalSyntax.SyntaxToken nameTok
                        && phrases.Greens.TryGetValue(nameTok.Text, out var phraseBody)
                        && budget > 0)
                    {
                        budget--;
                        // The body's count depends on the walk's state only through
                        // `confirmable` (a leading `|` confirms or counts) and the meter (a
                        // run's whole bars); pending music at the entry is closed by the body's
                        // first bar line exactly as a leading empty bar would count, so the
                        // memo is keyed on that bit and the meter.
                        var key = (nameTok.Text, confirmable, meter);
                        if (!phrases.Memo.TryGetValue(key, out var counted))
                        {
                            activeRefs ??= new HashSet<string>(StringComparer.Ordinal);
                            if (!activeRefs.Add(nameTok.Text))
                                break; // a cycle: walked once, nothing on re-entry
                            int bodyBars = 0; bool bodyPending = false; bool bodyConfirmable = confirmable;
                            var bodyMeter = meter;
                            WalkBars(phraseBody, ref bodyBars, ref bodyPending, ref bodyConfirmable, ref bodyMeter, phrases, activeRefs, ref budget);
                            activeRefs.Remove(nameTok.Text);
                            counted = (bodyBars, bodyPending, bodyMeter);
                            phrases.Memo[key] = counted;
                        }
                        meter = counted.MeterOut;
                        if (counted.Bars == 0 && !counted.Pending)
                            break; // an empty body touches nothing
                        bars = Math.Min(DefaultExpansionBudgetCap, bars + counted.Bars);
                        pendingMusic = counted.Pending;
                        // LEAVING a body that closed its last bar makes the next `|` a
                        // confirmation of that close: `x | x` is two bars
                        // (EmptyMeasureValidatorTests PhraseBoundary_RendersTwoBars). An
                        // OPEN tail stays open — a phrase can be a beat (`phrase p1 { c4 }`,
                        // ExpansionBudgetTests' DagBook: 32 of them are eight bars, not 32)
                        // and this walk has no durations to close it by; under, never over.
                        // ENTERING changes nothing: a leading `|` inside the body closes an
                        // empty bar, as a section's own.
                        confirmable = !pendingMusic;
                    }
                    break;
                case SyntaxKind.Barline:
                    if (pendingMusic)
                    {
                        bars++; // closes the bar of music before it
                        pendingMusic = false;
                        confirmable = false;
                    }
                    // The bar token is slot 0 (BarlineSyntax.BarToken's shape).
                    else if (((InternalSyntax.SyntaxToken)child.GetSlot(0)!).Text != "|")
                    {
                        confirmable = false; // a typed bar decorates the boundary
                    }
                    else if (confirmable)
                    {
                        confirmable = false; // it CONFIRMS a close this walk just made
                    }
                    else
                    {
                        bars++; // an empty span between two boundaries: an empty measure
                    }
                    break;
                case SyntaxKind.Note:
                // A drum note is music as a note is (2026-10-30: uncounted, a drum part's bars
                // were its bar lines alone, and its section's length came from the other parts).
                case SyntaxKind.DrumNote:
                case SyntaxKind.Chord:
                case SyntaxKind.ChordRepetition:
                case SyntaxKind.SlashNote:
                case SyntaxKind.BareDuration:
                case SyntaxKind.ChordEntry:
                case SyntaxKind.ChordExtend:
                    pendingMusic = true;
                    break;
                case SyntaxKind.ParallelExpression:
                    {
                        // The first voice is walked on (ParallelExpressionSyntax.Voices: the
                        // MusicBlock slots between the << >> tokens); a later voice that runs
                        // longer lengthens the span by its extra bars, the first voice padded
                        // with spacer bars there (ProcessParallelSpan; owner's decision 2026-10-30).
                        int before = bars, longest = 0;
                        bool entryPending = pendingMusic, entry = confirmable, walkedFirst = false;
                        var entryMeter = meter;
                        for (int v = 1; v < child.SlotCount - 1; v++)
                        {
                            if (child.GetSlot(v) is not { Kind: SyntaxKind.MusicBlock } voice)
                                continue;
                            if (!walkedFirst)
                            {
                                WalkBars(voice, ref bars, ref pendingMusic, ref confirmable, ref meter, phrases, activeRefs, ref budget);
                                walkedFirst = true;
                                continue;
                            }
                            int voiceBars = 0; bool voicePending = false; bool voiceConfirmable = entry;
                            var voiceMeter = entryMeter;
                            WalkBars(voice, ref voiceBars, ref voicePending, ref voiceConfirmable, ref voiceMeter, phrases, activeRefs, ref budget);
                            longest = Math.Max(longest, voiceBars + (voicePending ? 1 : 0));
                        }
                        // Only a span opening and closing on a bar line: a mid-bar one is not padded.
                        if (!entryPending && !pendingMusic && longest > bars - before)
                        {
                            bars = Math.Min(DefaultExpansionBudgetCap, before + longest);
                            confirmable = true;
                        }
                        // A drum chart (the opener is slot 0) whose line closed a bar: the bar
                        // line after the chart confirms it, as after a phrase that ended its bar
                        // (ProcessParallelSpan's exit; MeasureModel's ChartExitMarker — counted
                        // as a pair, the page padded every other part by a bar, 2026-11-12).
                        if (child.GetSlot(0)?.Kind == SyntaxKind.DrumsOpener && !pendingMusic && bars > before)
                            confirmable = true;
                    }
                    break;
                default:
                    WalkBars(child, ref bars, ref pendingMusic, ref confirmable, ref meter, phrases, activeRefs, ref budget);
                    break;
            }
        }
    }

    /// <summary>
    /// The old RED bar-counting spelling, verbatim. ⚠️ No production caller
    /// since <see cref="WalkBars"/> went green — kept internal as the
    /// REFERENCE SPELLING the equivalence net (CanonicalBarsEquivalence in
    /// MusicSitesEquivalenceTests) runs against. Do not re-grow production
    /// callers: every red descendant it materializes is the whole-book
    /// first-touch cost the green walk exists to avoid.
    /// </summary>
    internal static int CountBarsInScopeRed(SyntaxNode scope)
    {
        int bars = 0;
        bool pendingMusic = false;
        bool confirmable = false;
        var meter = ScoreMeterBefore(scope);
        WalkBarsRed(scope, ref bars, ref pendingMusic, ref confirmable, ref meter);
        return bars + (pendingMusic ? 1 : 0);
    }

    // (the meter: the one addition since — a run's whole bars, as the green walk's Rest arm)
    private static void WalkBarsRed(SyntaxNode node, ref int bars, ref bool pendingMusic, ref bool confirmable,
        ref Semantics.Fraction? meter)
    {
        for (int i = 0; i < node.SlotCount; i++)
        {
            var child = node.GetChild(i);
            switch (child)
            {
                case null:
                    break;
                case TimeSignatureSyntax time:
                    meter = MeterOf(time);
                    break;
                case BarlineSyntax bar:
                    if (pendingMusic)
                    {
                        bars++;
                        pendingMusic = false;
                        confirmable = false;
                    }
                    else if (bar.BarText != "|")
                    {
                        confirmable = false;
                    }
                    else if (confirmable)
                    {
                        confirmable = false;
                    }
                    else
                    {
                        bars++;
                    }
                    break;
                case RestSyntax rest:
                    pendingMusic = true;
                    if (rest.MeasureCount > 1)
                    {
                        int n = rest.MeasureCount;
                        if (rest.RestText == "R" && rest.Duration is { } written
                            && Music.BarRest.WholeBars(written.ToFraction(), n, meter) is int whole)
                            n = whole;
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + n - 1);
                    }
                    break;
                case PercentMarkSyntax mark:
                    pendingMusic = true;
                    if (mark.Bars > 1)
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + mark.Bars - 1);
                    break;
                case RepeatExpressionSyntax rep:
                    if (rep.RepeatType.Text == "tremolo")
                    {
                        pendingMusic = true;
                        break;
                    }
                    {
                        const int turns = 1;
                        int bodyBars = 0; bool bodyPending = false; bool bodyConfirmable = false;
                        WalkBarsRed(rep.Body, ref bodyBars, ref bodyPending, ref bodyConfirmable, ref meter);
                        if (bodyBars == 0)
                        {
                            pendingMusic = true;
                            break;
                        }
                        bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)bars + (long)turns * bodyBars);
                        pendingMusic = bodyPending;
                        confirmable = !pendingMusic;
                    }
                    break;
                case NoteSyntax:
                case DrumNoteSyntax:
                case ChordSyntax:
                case ChordRepetitionSyntax:
                case SlashNoteSyntax:
                case BareDurationSyntax:
                case ChordEntrySyntax:
                case ChordExtendSyntax:
                    pendingMusic = true;
                    break;
                case ParallelExpressionSyntax parallel:
                    {
                        // The first voice walked on, a longer later voice's extra bars added (WalkBars).
                        int before = bars, longest = 0;
                        bool entryPending = pendingMusic, entry = confirmable, walkedFirst = false;
                        var entryMeter = meter;
                        foreach (var voice in parallel.Voices)
                        {
                            if (!walkedFirst)
                            {
                                WalkBarsRed(voice, ref bars, ref pendingMusic, ref confirmable, ref meter);
                                walkedFirst = true;
                                continue;
                            }
                            int voiceBars = 0; bool voicePending = false; bool voiceConfirmable = entry;
                            var voiceMeter = entryMeter;
                            WalkBarsRed(voice, ref voiceBars, ref voicePending, ref voiceConfirmable, ref voiceMeter);
                            longest = Math.Max(longest, voiceBars + (voicePending ? 1 : 0));
                        }
                        if (!entryPending && !pendingMusic && longest > bars - before)
                        {
                            bars = (int)Math.Min(DefaultExpansionBudgetCap, (long)before + longest);
                            confirmable = true;
                        }
                        // A drum chart's exit confirms the bar its line closed (WalkBars).
                        if (parallel.IsDrums && !pendingMusic && bars > before)
                            confirmable = true;
                    }
                    break;
                default:
                    WalkBarsRed(child, ref bars, ref pendingMusic, ref confirmable, ref meter);
                    break;
            }
        }
    }

    /// <summary>
    /// Process the music inside a container node — a <c>part-block</c> (by-section)
    /// or a by-part inner <c>section</c>. Both expose their music as descendants.
    /// </summary>
    private async ValueTask ProcessMusicContainer(SyntaxNode container, Func<MusicSiteList, ValueTask> processNodes)
    {
        // Collect all music sites, expanding variable references. MusicSitesLazy
        // walks the green tree and yields only candidate sites outside processed
        // containers (tuplet/repeat/grace/inline volta/parallel — their content
        // is processed by those handlers, so an inline volta passes through as
        // ONE wrapper node, or the bracket ([1. ]/[2.]) is lost while its notes
        // leak out flat; a << \\ >> span likewise travels as one node). No red
        // node is created here — only the consumption points in ProcessNodes
        // materialize, so an adopted prefix / spliced tail stays red-free.
        //
        // A RESUMED collect gathers on demand (MusicSiteList.Lazy): the walk is pulled
        // only as far as ProcessNodes reads, and a prefix restore enters it at the
        // checkpoint's site by its recorded slot path — so a keystroke that adopts a
        // prefix and splices a tail never gathers the adopted bars (session 402, R13:
        // the whole gather on every keystroke was 2.9 ms / 9000 sites on perf-plain1k,
        // 12.2 ms / 33000 on perf-fingbeam1k, with every bar adopted). The RECORDING
        // collect gathers whole, as it always did: it consumes every site anyway, and
        // the expansion budget is charged in GATHER order there — every reference of
        // the container before any of its music is processed — which is the order the
        // full collect's truncation point (ExpansionBudgetExceededAt, what the page
        // draws past the cap) is defined by. The lazy list interleaves those charges
        // with the walk's own (unfolded repeats, multi-measure rests); that is
        // unobservable only in resume mode, where a spent budget aborts to the full
        // collect (ChargeExpansion) before anything is drawn from it.
        if (WalkProbe is { IsRecording: false } resumer && !IsUnderProcessedContainer(container, includeParallel: true))
        {
            var lazySites = RentGatherSites();
            await processNodes(MusicSiteList.Lazy(container, MusicSiteRule(includeParallel: true),
                MusicSitesLazy(container, includeParallel: true), GatherContainerSiteDelegate, resumer, lazySites));
            GiveGatherSites(lazySites);
            return;
        }

        var musicNodes = RentGatherSites();
        foreach (var site in MusicSitesLazy(container, includeParallel: true))
            GatherContainerSite(site, musicNodes);
        await processNodes(MusicSiteList.Eager(musicNodes, container));
        GiveGatherSites(musicNodes);
        // The container's whole text, gaps between its sites included, as a value read every
        // later prefix checkpoint stands on (HeaderRead.PrefixOnly says why).
        if (_probeRecording != null)
            _walkHeaderReads.Add(new HeaderRead(container.FullSpan, ValueOnly: true, PrefixOnly: true));
    }

    /// <summary>
    /// The buffer one container's gather lands in — its sites, in walk order — lent from one
    /// list the thread keeps between containers rather than built per container.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): the two arms of <see cref="ProcessMusicContainer"/> built 6.58 + 1.37 of these
    /// a keystroke at 89.43 / 103.27 sites each (max 885 / 1,410), and every one of the 14,681
    /// lists was unreachable by the time the render that built it returned (a weak handle a
    /// build, a forced blocking gen2 collection at each render boundary). The lists and their
    /// growth ladders were 55,484 + 13,310 = 68,794 B a keystroke, 1.72% of it.
    /// <para>
    /// WHY IT IS SAFE TO PARK: the list is read by exactly one call — the
    /// <c>processNodes</c> walk the factory's result is handed to — and nothing that outlives
    /// that call holds either. A checkpoint records an INDEX and a slot path
    /// (<see cref="MusicSiteList.PathOf"/> returns a fresh array), never the list; the sites
    /// themselves are green nodes the tree owns. The buffer goes back after the walk returns,
    /// which is the line the gather's whole lifetime ends on.
    /// </para>
    /// <para>
    /// RENTING TAKES THE LIST OUT OF THE DRAWER — session 421's idiom for
    /// <c>VerticalSkyline</c>'s scratch buffers. A container reached while another's walk is
    /// live would gather into a list of its own; a second thread collecting a second score has
    /// its own drawer. THE CLEARING IS ON GIVE, not on rent (session 456), so a buffer parked
    /// dirty is observable — and it is observed loudly: the poison that skips the clear does
    /// not merely redden the suite, it stops it RETURNING (the buffer grows across every
    /// render the process makes), while one net says the same thing in two seconds —
    /// <c>IncrementalCompilerTests.FirstRender_EqualsFullGenerate</c>.
    /// </para>
    /// <para>
    /// ⚠️ WHY THE RENT MUST EMPTY THE DRAWER IS THE THROW, NOT NESTING, and the poison is
    /// what says which (session 458; the reading below was written first and was half wrong).
    /// <see cref="ProcessMusicContainer"/> is reached from <see cref="ProcessSectionBody"/>
    /// alone, which runs from <see cref="ProcessSection"/> — the form's item loop, a repeat
    /// block's section arms, the by-section loop — all OUTSIDE any <c>processNodes</c>
    /// call, and nothing inside the walk reaches back here (the gather's
    /// <c>ExpandVariable</c> only appends to the list it was handed). So no container nests
    /// inside another. What DOES happen is the abort: the walk throws
    /// <c>CollectResumeAbortException</c> (a drifted address bails to a full collect) between
    /// the rent and the give, and because the rent emptied the drawer the half-filled buffer
    /// goes with it instead of being handed to the next container. A poison that parks that
    /// buffer on the abort path ALONE reddens exactly one net —
    /// <c>CollectEditResumeTests.BarLineTypedBeforePhraseReferences_DoesNotResumeInsideTheExpansion</c>
    /// — and it is the same single net the "renting leaves the slot filled" poison reddens.
    /// </para>
    /// <para>
    /// WHAT IT RETAINS is one list a thread at that thread's largest container — 1,410
    /// entries over the whole corpus, well inside the 85 KB boundary a large-object
    /// allocation would cross — and its entries are cleared, so it pins no syntax tree.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<GreenSite>? t_gatherSites;

    /// <summary>Takes the thread's gather buffer, or makes the thread's first.</summary>
    private static List<GreenSite> RentGatherSites()
    {
        var sites = t_gatherSites;
        if (sites is null)
            return new List<GreenSite>();
        t_gatherSites = null;
        return sites;
    }

    /// <summary>Puts a finished container's gather buffer back, emptied, with its capacity.</summary>
    private static void GiveGatherSites(List<GreenSite> sites)
    {
        sites.Clear();
        t_gatherSites = sites;
    }

    /// <summary><see cref="GatherContainerSite"/> as the delegate the lazy site lists take,
    /// made once per collector: the method group was a fresh delegate per container
    /// (session 535: Action&lt;GreenSite, List&lt;GreenSite&gt;&gt;, 276 B a keystroke).</summary>
    private Action<GreenSite, List<GreenSite>> GatherContainerSiteDelegate
        => _gatherContainerSite ??= GatherContainerSite;
    private Action<GreenSite, List<GreenSite>>? _gatherContainerSite;

    /// <summary>One gathered site of a container into the flat list: a reference expands
    /// in place (its red is materialized — the name and marks live on it), a collectable
    /// site is the entry itself, anything else is nothing. The one spelling behind the
    /// eager and the lazy gather of <see cref="ProcessMusicContainer"/>.</summary>
    private void GatherContainerSite(GreenSite site, List<GreenSite> musicNodes)
    {
        if (site.Kind == SyntaxKind.VariableReference)
        {
            var varRef = (VariableReferenceSyntax)site.Node;
            ExpandVariable(varRef.Name.Text, varRef.OctaveOffset, musicNodes, varRef);
        }
        else if (IsCollectableMusicKind(site.Kind))
            musicNodes.Add(site);
    }

    private void ExpandVariable(string name, int octaveOffset, List<GreenSite> musicNodes,
        SyntaxNode? callSite = null)
        => ExpandVariable(name, octaveOffset, musicNodes, new HashSet<string>(), callSite);

    /// <param name="callSite">The reference node being expanded (its full span is the
    /// address the expansion's markers carry — see <see cref="RelativeResetMarker.For"/>);
    /// null for an expansion with no reference of its own.</param>
    private void ExpandVariable(string name, int octaveOffset, List<GreenSite> musicNodes,
        HashSet<string> activeRefs, SyntaxNode? callSite = null)
    {
        if (!_variables.TryGetValue(name, out var expression))
            return;

        // Guard a reference cycle (x -> y -> x, or a three-way x -> y -> z -> x):
        // a phrase already open on the active chain is not re-expanded, so nesting
        // can never recurse forever. The cycle itself is reported once, statically,
        // by PhraseCycleValidator; here we simply render the acyclic prefix.
        if (!activeRefs.Add(name))
            return;

        // The DAG guard the cycle guard cannot be: activeRefs.Remove below means a
        // SIBLING reference re-expands, so an acyclic chain doubles per level (2^29
        // sites from 30 written lines). Charging one unit per phrase ENTRY — not
        // just per music site — matters: a DAG of EMPTY phrases emits only marker
        // pairs, which are sites all the same. On a spent budget the phrase emits
        // nothing (no reset marker, no end marker — balanced by omission).
        if (!ChargeExpansion(1, expression.SourceStart))
        {
            activeRefs.Remove(name);
            return;
        }

        // Each phrase reference evaluates its body in a FRESH relative frame
        // (default octave / pitch / duration): a phrase's pitches must not
        // depend on what happened to be played before the reference, or the
        // same phrase would render differently at every call site. This is
        // the moral equivalent of LilyPond variables carrying their own
        // \relative block. What flows OUT is the phrase's ANCHOR — its first
        // note's bare letter, the `<c e g>` chord rule — never its interior,
        // so a note after the reference does not depend on how the body ends.
        // Trailing marks on the reference (Chorus' / Chorus,) shift that fresh
        // frame, and shift the outgoing anchor with them.
        int? anchorStep = Music.PhraseAnchor.Anchor(expression,
            n => _variables.TryGetValue(n, out var nested) ? nested : null, out var anchorShape);
        musicNodes.Add(new GreenSite(RelativeResetMarker.For(octaveOffset, anchorStep,
            callSite?.Span, name, anchorShape)));

        // A phrase body may itself reference other phrases (phrase x { y }): expand a
        // nested reference IN PLACE — recursing into its own fresh frame — instead of
        // dropping it, so SVG stays in step with the MIDI / MusicXML exporters (which
        // already recurse). A bare music node is collected as before; container
        // expressions travel as ONE wrapper each (inner content skipped).
        void Emit(GreenSite s)
        {
            if (s.Kind == SyntaxKind.VariableReference)
            {
                var nestedRef = (VariableReferenceSyntax)s.Node;
                ExpandVariable(nestedRef.Name.Text, nestedRef.OctaveOffset, musicNodes,
                    activeRefs, nestedRef);
            }
            else if (IsCollectableMusicKind(s.Kind)
                && ChargeExpansion(1, expression.SourceStart))
                musicNodes.Add(s);
        }

        // The declaration's own expression node is a stored red — preset site.
        if (expression is VariableReferenceSyntax || IsCollectableMusicNode(expression))
            Emit(new GreenSite(expression));
        foreach (var s in MusicSitesLazy(expression, includeParallel: true))
            Emit(s);

        // Close the phrase so its auto-transpose is dropped before any inline
        // notes that follow the reference (paired with the reset marker above).
        // The reference's SPAN (trivia excluded), so the end marker and the next
        // reference's reset marker never share a position — two zero-width markers at
        // one address would satisfy the resume's address check for each other.
        musicNodes.Add(new GreenSite(PhraseEndMarker.At(callSite?.Span.End ?? 0, name)));
        activeRefs.Remove(name);
    }

    private static BarlineSyntax CreateBarlineSyntax(string barText, int position)
    {
        var kind = barText switch
        {
            "|:" => SyntaxKind.RepeatStartBar,
            ":|" => SyntaxKind.RepeatEndBar,
            "||" => SyntaxKind.DoubleBar,
            "|." => SyntaxKind.FinalBar,
            _ => SyntaxKind.Bar
        };

        var token = new LilySharp.Core.Syntax.InternalSyntax.SyntaxToken(kind, barText);
        var green = new LilySharp.Core.Syntax.InternalSyntax.BarlineGreen(token);
        return new BarlineSyntax(green, null, position);
    }

    /// <summary>
    /// A section header's tempo as the metronome mark printed at the section's start — the
    /// count (<c>tempo 4 = 120</c>), or the marking and/or the swing equation alone
    /// (<c>tempo "Grave"</c>, <c>tempo swing</c>). Null when the header states none of the
    /// three: nothing to print. ONE HOME for the staff walk (<see cref="ProcessSection"/>) and
    /// the rows-only walk (<see cref="EnsureSectionStartsForRows"/>): until session 787 only
    /// the staff walk built it, so a chord grid with a section tempo printed no mark at all.
    /// </summary>
    private static MusicMarkItem? SectionTempoMark(TempoDeclarationSyntax sectionTempo,
        int measureIndex, int sectionPos, int anchorItemIndex = -1, Fraction anchorTiming = default)
    {
        // The PRINTED count: a `bare` tempo's mark is its words (TempoValue.PrintedBpm).
        if (sectionTempo.PrintedBpm is int bpm)
            return new MusicMarkItem(MusicMarkType.Tempo,
                Layout.MetronomeMarkGeometry.CountText(bpm, sectionTempo.Value.IsApproximate),
                measureIndex, sectionPos, anchorItemIndex, anchorTiming)
            {
                TempoText = sectionTempo.Marking,
                TempoBeatUnit = sectionTempo.BeatUnit ?? 4,
                TempoDots = sectionTempo.BeatDots,
                SwingSubdivision = sectionTempo.SwingSubdivision,
                TempoPieces = PiecePositions(sectionTempo),
            };
        if (sectionTempo.Marking != null || sectionTempo.SwingSubdivision != 0)
            return new MusicMarkItem(MusicMarkType.Tempo, "",
                measureIndex, sectionPos, anchorItemIndex, anchorTiming)
            {
                TempoText = sectionTempo.Marking,
                SwingSubdivision = sectionTempo.SwingSubdivision,
                TempoPieces = PiecePositions(sectionTempo),
                // A `bare` count, for the twin alone (MusicMarkItem.HiddenTempoCount).
                HiddenTempoCount = sectionTempo.Value.CountHidden && sectionTempo.Bpm is int played
                    ? (played, sectionTempo.BeatUnit ?? 4, sectionTempo.BeatDots) : null,
            };
        return null;
    }

    // The pair below moved here from the main part (review 2026-08-26 appendix E-9):
    // EnsureSectionStartsForRows is the self-declared SECOND SPELLING of the form walk's
    // section-start bookkeeping — kept unfolded (a net holds the pair), placed next to
    // its twin so the two spellings are edited in one file.
    /// <summary>
    /// Rows-only scores reach row collection with an EMPTY section-start
    /// table — sections normally register while MUSIC is processed. Derive
    /// the starts from the row blocks themselves: replay the form's PLAYBACK
    /// order (or, with no form, declaration order), advancing by each
    /// section's widest row block (chord bars preferred, lyric bars
    /// otherwise). Without this a two-section chord grid printed both
    /// sections' symbols from bar 0, overlapped. No-op when music already
    /// filled the table.
    /// </summary>
    /// <remarks>
    /// ⚠️ SECOND SPELLING of <see cref="ProcessForm"/> (HANDOFF §5.2.1②). The two must
    /// agree on the ORDER and the OCCURRENCE COUNT of every section and differ only in
    /// what they advance — a bar cursor over the row grid here, a <c>MeasureBuilder</c>
    /// over real music there. They cannot be folded into one: a part-less chord grid
    /// (<c>chords X { section A { … } }</c>) declares its sections inside the TRACK, so
    /// there is no music for <see cref="ProcessForm"/> to walk. The seam has a net
    /// instead — <c>RowsOnlyFormOrderTests</c> renders the same book with and without a
    /// staff and compares the section starts bar for bar.
    /// <para>
    /// Before that net existed this walk skipped <c>|: … :|</c> blocks whole (every arm
    /// was gated on <c>!IsInsideRepeatBlock</c> and no arm handled the block itself) and
    /// collapsed a section's second occurrence onto its first (a <c>ContainsKey</c> guard
    /// that also REWOUND the cursor). So a staffless <c>form { A B A }</c> engraved
    /// 6 bars instead of 10 with the reprise's syllables landing on top of the first A's,
    /// which is what the "lyrics overlap" report was.
    /// </para>
    /// </remarks>
    private void EnsureSectionStartsForRows(SyntaxNode root)
    {
        // Not `Sections.Count == 0`: a rows-only score's sections live INSIDE the chord / lyric
        // tracks (chords X { section A { … } }) and are deliberately kept out of the structure
        // Sections map, so bailing on an empty map stacked every section at bar 0.
        if (_sectionState.StartMeasure.Count > 0)
            return;

        // Walk the structure's children IN SOURCE ORDER so navigation marks
        // (segno / to coda / D.S. …) interleave with the section references at
        // the right bars — a rows-only score never runs ProcessForm, so
        // the band grid lost exactly the signs a band chart needs. Labels are
        // stamped onto the grid row's measures afterwards.
        int cur = 0;
        void AdvanceSection(string name, string? label, int pos)
        {
            int secBars = RowGridSectionBars(root, name);
            // An unknown name — neither a track cell nor a structure section — has nothing to place.
            if (secBars == 0 && !_sectionState.Sections.ContainsKey(name))
                return;
            // EVERY occurrence, not just the first — the same call ProcessForm makes.
            // RecordSectionStart keeps the first pass in StartMeasure and APPENDS each
            // pass to AllStarts, which is what the row collectors read to place a
            // reprise's cells (LyricsCollector / ChordNameCollector's StartsFor). This
            // used to write StartMeasure directly and never touch AllStarts, so both
            // collectors fell through to their single-anchor fallback and a section the
            // form names twice was engraved once.
            RecordSectionStart(name, cur);
            if (label != null)
                _sectionState.RowLabels.Add((cur, label, pos));
            // The section's own tempo, as the staff walk prints it (ProcessSection's arm): at
            // the piece's opening it IS the opening tempo and replaces the score's initial
            // metronome mark; anywhere else it is a mark at the section's first bar. Every
            // pass gets one, as every pass of ProcessSection does. Until session 787 this walk
            // had no arm for it, so a rows-only score drew only its HEADER tempo and a
            // `section Chorus { tempo 4 = 120 … }` was silent on the page (its `.ly` twin
            // and its MIDI already carried it).
            if (_sectionHeaders.Tempos.TryGetValue(name, out var sectionTempo))
            {
                // Anchored at the bar's FIRST moment (item 0, timing 0), as the staff walk's
                // mark is at a section's first bar: a default anchor timing is not a zero and
                // sent the mark past the bar's end through GetXForTiming.
                if (cur == 0)
                    CollectTempo(sectionTempo);
                else if (_sectionHeaders.RestatesTempo(name, _tempoStanding))
                {
                    // held over this section: nothing to draw (SectionHeaders.RestatesTempo)
                }
                else if (SectionTempoMark(sectionTempo, cur, pos, 0, Fraction.Zero) is { } tempoMark)
                    _musicMarks.Add(tempoMark);
                _tempoStanding = sectionTempo.Value;
            }
            // (A section that states none keeps the tempo standing — ProcessSectionPrologue.)
            // …and the cursor moves FORWARD by this pass's width. It used to be assigned
            // `StartMeasure[name] + secBars`, which REWOUND the grid to the section's
            // first occurrence, so every bar after a reprise overprinted bars already written.
            cur += secBars;
        }

        // The two barline edits ProcessRepeatBlock gets for free by pushing a BarlineSyntax
        // through MeasureBuilder.HandleBarline — restated here against a bar cursor because
        // a rows-only score has no builder. Both mirror that method's own branches:
        //   `|:` (RepeatStart)  -> HandleBarline sets _pendingStartBarline, i.e. it opens the
        //                          NEXT measure, which at this point in the walk is `cur`.
        //   `:|` on an empty span -> HandleBarline retro-applies the type to _measures[^1],
        //                          i.e. it closes the PREVIOUS measure, `cur - 1`.
        // An adjacent `:|` + `|:` is left as two edits on two measures; the renderer fuses
        // them into the RepeatBoth glyph, which is what `:|:` means (Form.cs:59-66).
        void OpenRepeatAt(int measure)
        {
            var (s, e) = _rowsOnlyFormBars.TryGetValue(measure, out var p) ? p : (BarlineType.None, BarlineType.None);
            _rowsOnlyFormBars[measure] = (Stronger(s, BarlineType.RepeatStart), e);
        }
        void CloseRepeatBefore(int measure)
        {
            if (measure <= 0)
                return;
            var (s, e) = _rowsOnlyFormBars.TryGetValue(measure - 1, out var p) ? p : (BarlineType.None, BarlineType.None);
            _rowsOnlyFormBars[measure - 1] = (s, Stronger(e, BarlineType.RepeatEnd));
        }

        // `|: … :|` — the slot walk ProcessRepeatBlock does (MeasureCollector.Form.cs:42-129),
        // with the music build removed: the block's own bars are raw tokens rather than
        // BarlineSyntax, and only the nodes AFTER the opening `|:` are played. A barline
        // occupies no bar, so the cursor is moved by the section arms alone.
        void AdvanceRepeatBlock(FormRepeatBlockSyntax repeat)
        {
            bool afterRepeatStart = false;
            for (int i = 0; i < repeat.SlotCount; i++)
            {
                var child = repeat.GetChild(i);
                if (child is SyntaxTokenNode token)
                {
                    // ':|:' closes one repeat and opens the next, so it arms the gate too.
                    if (token.Text is "|:" or ":|:")
                    {
                        if (token.Text == ":|:")
                            CloseRepeatBefore(cur);
                        OpenRepeatAt(cur);
                        afterRepeatStart = true;
                    }
                    else if (SyntaxFacts.FormBarText(token) == ":|")
                    {
                        CloseRepeatBefore(cur);
                    }
                    continue;
                }
                if (!afterRepeatStart)
                    continue;
                switch (child)
                {
                    case SectionReferenceSyntax r:
                        AdvanceSection(r.SectionName, LabelForReference(r), SectionDeclPos(r.SectionName));
                        break;
                    case FormAlternativeSyntax alt:
                        // The bracket spans the bars this ending occupies, so it is measured
                        // ACROSS the advance — the same start/end pair ProcessRepeatBlock
                        // reads off the builder (Form.cs:105-125).
                        int altStart = cur;
                        foreach (var reference in alt.Sections)
                        {
                            if (Editing.SectionSymbols.ReferencedName(reference)?.Text is not { } refName)
                                continue;
                            AdvanceSection(refName, LabelForEndingSection(reference), SectionDeclPos(refName));
                        }
                        // ⚠️ NOT gated on a tilde — a `~` hides the section's LABEL, never the
                        // bracket (ProcessRepeatBlock's rule since 2026-08-25). This walk kept
                        // the old gate until 2026-09-29 (第663 ⑿), so a staffless
                        // `|: A [1. ~D] :| [2. ~O]` drew no ending at all.
                        if (cur > altStart)
                            AddVoltaBracket(EndingBracket(alt, altStart, cur - 1));
                        // The unwritten ':|' of a returning last ending, as ProcessRepeatBlockCore.
                        if (IsLastWrittenEnding(repeat, i) && Semantics.RepeatPasses.EndingReturns(alt.Numbers, HighestPass(repeat)))
                            CloseRepeatBefore(cur);
                        break;
                    case { Kind: SyntaxKind.SilentSectionReference } silent
                            when silent.GetChild(1) is SyntaxTokenNode silentName:
                        AdvanceSection(silentName.Text, LabelForSilentReference(silent, silentName.Text), SectionDeclPos(silentName.Text));
                        break;
                    // A break inside the block flags the section just played (the
                    // top-level arm's rule; ProcessRepeatBlock's builder.ApplyBreak).
                    case BreakSyntax brk:
                        if (cur > 0)
                            _rowsOnlyFormBreaks[cur - 1] = brk.Directive;
                        break;
                }
            }
        }

        // Form-level bars and the endings of a run a form-level `:|:` opens — ProcessForm's
        // reading (MeasureCollector.cs: the BarlineSyntax arm, SetTopLevelRole and the ending
        // arm): a `:|` closes the bar before it (a rewind, or the run's close), a `:|:` closes
        // it and opens the next, and the run's endings — up to the plain reference after its
        // `:|` — take brackets as a block's do. ⚠️ Until 2026-09-29 (第663 ⒁) this walk had
        // no arm for either, so a staffless `A :|: B [1. C] :| [2. D]` drew no repeat bar and
        // no bracket while its staffful twin drew the bars.
        bool dividerOpen = false, dividerClosed = false;
        (FormAlternativeSyntax Node, int Start)? dividerEnding = null;
        void CloseDividerEndingAfter(SyntaxNode reference)
        {
            if (reference.Parent is not FormAlternativeSyntax parent)
            {
                dividerClosed = false; // a plain reference after the run's `:|` ends the run
                return;
            }
            if (dividerEnding is not { } pending || parent.Position != pending.Node.Position
                || parent.Sections[^1].Position != reference.Position)
                return;
            dividerEnding = null;
            if (cur > pending.Start)
                AddVoltaBracket(EndingBracket(pending.Node, pending.Start, cur - 1));
        }

        if (_form != null)
        {
            foreach (var child in _form.DescendantNodes())
            {
                switch (child)
                {
                    case SectionReferenceSyntax r when !IsInsideRepeatBlock(r):
                        AdvanceSection(r.SectionName, LabelForReference(r), SectionDeclPos(r.SectionName));
                        CloseDividerEndingAfter(r);
                        break;
                    // `break` / `noBreak` / `pageBreak` / `noPageBreak` flag the bar before
                    // them — MeasureBuilder.ApplyBreak's boundary arm, restated against the
                    // cursor (session 783; a rows-only form's breaks were ignored before).
                    case BreakSyntax brk when !IsInsideRepeatBlock(brk):
                        if (cur > 0)
                            _rowsOnlyFormBreaks[cur - 1] = brk.Directive;
                        break;
                    // The arm ProcessForm has and this walk did not. Every other arm is
                    // gated on !IsInsideRepeatBlock, so without this one the whole block
                    // was stepped over: its sections took no bars and everything after it
                    // was laid on top of what came before.
                    case FormRepeatBlockSyntax repeat:
                        dividerClosed = false;
                        AdvanceRepeatBlock(repeat);
                        break;
                    case BarlineSyntax formBar when !IsInsideRepeatBlock(formBar):
                        if (formBar.BarText == ":|:")
                        {
                            CloseRepeatBefore(cur);
                            OpenRepeatAt(cur);
                            dividerOpen = true;
                            dividerClosed = false;
                        }
                        else if (formBar.BarText.StartsWith(":|", StringComparison.Ordinal))
                        {
                            CloseRepeatBefore(cur);
                            if (dividerOpen)
                            {
                                dividerOpen = false;
                                dividerClosed = true;
                            }
                        }
                        break;
                    // An ending of the divider run: its bracket spans its sections, which the
                    // reference arms advance; the arm that advances its last section closes it.
                    case FormAlternativeSyntax alt when !IsInsideRepeatBlock(alt) && (dividerOpen || dividerClosed):
                        dividerEnding = (alt, cur);
                        break;
                    // A volta ending that NO repeat block opened — `form { A [1. B] }` —
                    // plays exactly once and engraves no bracket (see ProcessForm for the
                    // LilyPond reference that settles the play count). Its sections are
                    // ordinary reference nodes, advanced by the reference arms as this walk
                    // meets them.
                    // ~Name — its bars are played, its label is not shown.
                    case { Kind: SyntaxKind.SilentSectionReference } silent
                            when !IsInsideRepeatBlock(silent)
                              && silent.GetChild(1) is SyntaxTokenNode nameTok:
                        AdvanceSection(nameTok.Text, LabelForSilentReference(silent, nameTok.Text), SectionDeclPos(nameTok.Text));
                        CloseDividerEndingAfter(silent);
                        break;
                    case NavigationMarkSyntax nav when !IsInsideRepeatBlock(nav):
                        // Same anchoring as ProcessForm: targets (segno/coda)
                        // at the NEXT section's start, jump text at the end of
                        // the section just played.
                        var navMark = NavigationToMusicMark(nav.MarkType);
                        bool target = navMark is MusicMarkType.Segno or MusicMarkType.Coda;
                        int navMeasure = target ? cur : Math.Max(0, cur - 1);
                        _musicMarks.Add(new MusicMarkItem(navMark, navMeasure, nav.SourceStart));
                        break;
                    case CustomTextSyntax custom when !IsInsideRepeatBlock(custom):
                        _customTexts.Add(new CustomTextItem(
                            custom.Text, Math.Max(0, cur - 1), custom.SourceStart));
                        break;
                }
            }
        }
        else
        {
            foreach (var s in _sectionState.Sections.Values.OrderBy(s => s.Name.Span.Start))
                AdvanceSection(s.SectionName, s.SectionName, s.Name.Span.Start);
            // (No form, no repeat block — _rowsOnlyFormBars stays empty on this branch.)
        }

        // The grid the walk laid out. Bounds the synthetic structure voice so it never
        // claims a bar the rows do not have.
        _rowsOnlyFormGridBars = cur;
    }

    /// <summary>
    /// The bar span section <paramref name="name"/> occupies in the chord / lyric ROW grid. A
    /// rows-only score never runs ProcessForm, so the section starts are laid out from here — and
    /// the section must be counted however it is written: as a by-part chord / lyric TRACK
    /// inner section (<c>chords X { section NAME { … } }</c>), whose bars live on the section
    /// itself (the block is its ancestor, not a descendant), OR as chord / lyric blocks nested in
    /// a by-section section. The descendant-only count missed the track form, so a rows-only
    /// score with several sections stacked every section at bar 0.
    /// </summary>
    private int RowGridSectionBars(SyntaxNode root, string name)
    {
        int bars = 0;

        // By-part TRACKS: the section sits INSIDE the chord / lyric block.
        foreach (var block in root.KindSites(SyntaxKind.ChordPartBlock).OfType<ChordPartBlockSyntax>())
            if (block.HasSections)
                foreach (var sec in block.Sections)
                    if (sec.SectionName == name)
                        bars = Math.Max(bars, ChordNameCollector.CountSectionBars(sec));
        foreach (var block in root.KindSites(SyntaxKind.LyricsBlock).OfType<LyricsBlockSyntax>())
            if (block.HasSections)
                foreach (var sec in block.Sections)
                    if (sec.SectionName == name)
                        bars = Math.Max(bars, LyricSyllableReader.CountBars(sec));

        // By-section: the chord / lyric blocks are nested in the (registered) section itself.
        if (_sectionState.Sections.TryGetValue(name, out var representative))
        {
            foreach (var block in representative.KindSites(SyntaxKind.ChordPartBlock).OfType<ChordPartBlockSyntax>())
                bars = Math.Max(bars, ChordNameCollector.CountBars(block));
            foreach (var block in representative.KindSites(SyntaxKind.LyricsBlock).OfType<LyricsBlockSyntax>())
                bars = Math.Max(bars, LyricSyllableReader.CountBars(block));
        }

        return bars;
    }

    private static bool IsInsideRepeatBlock(SyntaxNode node) => node.IsInside<FormRepeatBlockSyntax>();

}
