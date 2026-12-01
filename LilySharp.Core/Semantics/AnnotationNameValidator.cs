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

using System.Linq;
using LilySharp.Core.Music;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// Warns about <c>@name</c> annotations the collector does not recognize.
/// Unknown names previously fell through <c>CollectArticulations</c> silently,
/// so a typo like <c>@glisando</c> simply produced no output. This validator
/// mirrors every name the collector consumes; when adding a new annotation,
/// add its name here too (the all-samples sweep test pins the sync).
/// </summary>
internal sealed class AnnotationNameValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    /// <summary>
    /// Plain <c>@name</c> annotations consumed outside ArticulationRegistry and
    /// MusicMarkItem.ParseMarkName (trill spanners, courtesy accidentals,
    /// glissando, cue notes, cross-staff, arpeggio, l.v./repeat ties).
    /// </summary>
    // Case-sensitive, each name in its one canonical spelling (owner's decision 2026-09-27).
    private static readonly HashSet<string> ExtraPlainNames =
        new(StringComparer.Ordinal)
        {
            // The trill spanner's start; its end is the terminator '@!trillSpan'.
            "trillSpan",
            "courtesy", "editorial",
            "glissando",
            "cross",
            "arpeggio",
            "laissezVibrer", "repeatTie",
            // A sung note's vibrato (a trial: heard from a DiffSinger voice, not drawn; AnnotationValues.Vibrato).
            "vibrato",
            "dead",
            // A bend let back (2026-11-13; BendReleases, GuitarMarkValidator).
            "release",
            // A head in parentheses — a drummer's ghost note (MeasureCollector.IsParenthesizeMark).
            "parenthesize",
            // A chord member struck and let go: the small black head (Music.StruckNotes).
            "struck",
            "rest",
            "stemUp", "stemDown", "shiftOff",
            "hammerOn", "pullOff", "tap", "snapPizz", "slide", "stopped",
            "thumb", "heel", "toe", "scoop", "plop",
            // A mark left to check (TodoAnnotation); '@todo(…)' is its argument form.
            "todo",
            // The chords a chords-row symbol may be instead (OrAnnotation); '@or(Bm Dm)'.
            "or",
            // The playing-technique words (PlayingTechniques, owner's decision 2026-12-01): '@pizz … @arco', '@conSord'.
            "pizz", "colLegno", "sulPont", "sulTasto", "flautando", "arco", "conSord", "senzaSord", "flz", "ordinario",
        };

    /// <summary>
    /// The names above, for tooling: the editor's '@' completion has to offer
    /// every annotation the collector consumes, and a test pins that against
    /// this set (plus ArticulationRegistry and the dynamics table). Adding a
    /// name here without adding a completion item fails that test.
    /// </summary>
    internal static IReadOnlyCollection<string> PlainFeatureNames => ExtraPlainNames;

    /// <summary>
    /// Mark names accepted by <see cref="MusicMarkItem.ParseMarkName"/> plus the
    /// compound families — used only to power "did you mean" suggestions
    /// (validity itself is checked against the real parsers).
    /// </summary>
    private static readonly string[] SuggestionCandidates =
    [
        "staccato", "accent", "tenuto", "marcato", "fermata", "portato",
        "staccatissimo", "upBow", "downBow", "harmonic", "flageolet",
        "sfz", "sf", "fp", "sfp", "rf", "rfz", "fz", "sffz",
        "pppp", "ppppp", "ffff", "fffff", "niente",
        "trill", "mordent", "prall", "turn", "reverseTurn", "pralltriller",
        "trillSpan", "courtesy", "editorial", "glissando", "parenthesize",
        // ⚠️ The navigation marks (segno, coda, fine, ds, dc, to coda) are NOT
        // here: they are bare landmarks, not '@' names.
        // ⚠️ "cue" is NOT here: a cue is a REGION (`cue { … }`), not a note annotation —
        // LilyPond's cue is the CueVoice context and nothing attaches to a note. An `@cue`
        // now falls through to the ordinary unknown-annotation diagnostic, which is the
        // intended message. See docs/cue-context-design.md §5.
        "cross", "arpeggio", "laissezVibrer", "repeatTie",
        // The text spanner: the three sugar words and the general spelling. Their
        // TERMINATOR is not a separate candidate — '@!rit' reports the name "rit"
        // (MusicMarkSyntax.Name steps over the '!'), so one entry serves both ends.
        "rit", "accel", "rall", "textSpan",
        // The guitar lines (2026-11-13): the barre is written with its fret.
        "palmMute", "letRing", "barre.7",
        "cresc", "decresc", "dim",
        // Spelled exactly as they must be WRITTEN — names are case-sensitive. The typo
        // matcher still lowercases both sides, so '@hammron' finds '@hammerOn'.
        // The ottava lines, each ended by its own name ('@!8va'). Every candidate in this
        // list must compile (EverySuggestionCandidate_CompilesAsWritten).
        "8va", "8vb", "15ma", "15mb",
        // The pedals, each closed by '@!' (session 289).
        "sustain", "sostenuto", "unaCorda", "treCorde",
        // The phrasing slur, closed by '@!phrasingSlur' (session 482).
        "phrasingSlur",
        // ⚠️ No feather.* candidate: a writer who mistypes inside '@feather( )' reaches for
        // tempo words, and edit distance points 'rit' at 'right' — the opposite direction.
        // An unknown '@feather(…)' gets the plain message.
        "mark.A", "finger.1",
        "notehead.x", "notehead.diamond", "notehead.slash",
        "figuredBass.6", "chord.C",
    ];

    /// <summary>The candidates above, for the test that pins every one of them to
    /// a spelling a user can actually type.</summary>
    internal static IReadOnlyList<string> SuggestionNames => SuggestionCandidates;

    /// <summary>
    /// A mark name as it must be TYPED. Internally a compound annotation is one
    /// dotted string — "sost.off", "notehead.x", "figuredBass.6.4" — because that is the
    /// collector's lookup key, but it is NOT source syntax: the source puts the
    /// argument in parentheses, and stacked figures are separated by spaces.
    /// Diagnostics have to speak the typeable form; printed raw, "did you mean
    /// '@sost.off'?" sends the reader straight into "Undefined variable or
    /// phrase: 'off'".
    /// </summary>
    internal static string SourceSpelling(string markName)
    {
        int dot = markName.IndexOf('.');
        if (dot < 0)
            return markName;

        var name = markName.Substring(0, dot);
        var arguments = markName.Substring(dot + 1).Replace('.', ' ');
        return $"{name}({arguments})";
    }

    /// <summary>
    /// The kinds <see cref="CheckNode"/>'s switch has a case for. The list mirrors that
    /// switch, and <c>AnnotationKindsTests</c> is the net that keeps the two in step: it
    /// walks every net book and asks that the nodes these kinds yield are, one for one and
    /// in the same order, the nodes the switch would match.
    /// </summary>
    /// <remarks>
    /// A kind list rather than the type switch's own walk because the walk visited the whole
    /// book to reach a tenth of it — 234,030 nodes for 24,000 marks on perf-fingbeam1k, on
    /// every settled keystroke (measured, session 408). It is a second spelling of the
    /// switch's cases, which is why the net above exists; the same trade session 401 made
    /// for <see cref="SymbolReferenceValidator"/>.
    /// </remarks>
    internal static readonly SyntaxKind[] AnnotationKinds =
        [SyntaxKind.Articulation, SyntaxKind.MusicMark];

    /// <summary>
    /// Validates all <c>@name</c> annotations in a syntax tree.
    /// </summary>
    public void Validate(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        _root = root;
        _sungParts = null;
        // root is a CompilationUnit — it never matches an annotation-bearing case,
        // so it is not checked separately (the old CheckNode(root) was a no-op).
        foreach (var node in root.DescendantNodesOfKinds(AnnotationKinds))
            CheckNode(node);
    }

    private void CheckNode(SyntaxNode node)
    {
        switch (node)
        {
            case ArticulationSyntax art:
            {
                var name = art.NameToken.Text;
                if (!IsKnownPlainName(name))
                    WarnUnknown(art, name);
                // '@rest' makes a NOTE print as a rest at that pitch, so it has a pitch
                // to read only on a note. Written anywhere else it would be silently
                // dropped — the failure this whole validator exists to give a voice to.
                else if (name.Equals("rest", StringComparison.Ordinal)
                         && art.Parent is not NoteSyntax)
                    _diagnostics.Error(
                        art.Span,
                        DiagnosticCodes.UnknownAnnotation,
                        "'@rest' prints a NOTE as a rest at that note's pitch, so it belongs "
                        + "on a note (a4@rest). For an ordinary rest write 'r'.");
                // A bare '@todo' on the group rings its first member (owner's request 2026-10-31).
                else if (OnArpeggioGroup(art) && TodoAnnotation.Of(art) == null)
                    WarnArpeggioUnsupported(art, name);
                else if (name.Equals(VibratoName, StringComparison.Ordinal))
                    WarnVibratoNobodySings(art);
                break;
            }
            case MusicMarkSyntax mark when mark.Parent is FormAlternativeSyntax
                                           || mark.Name == VoltaBracketLength.Key:
                CheckEndingAnnotation(mark);
                break;
            case MusicMarkSyntax mark:
            {
                if (!mark.IsSpanEnd && AnnotationValues.Vibrato(mark) != null)
                    WarnVibratoNobodySings(mark);
                if (mark is { Name: FiguredBassName, IsSpanEnd: false })
                {
                    RefuseSecondFigureGroup(mark);
                    RefuseDividedFiguresOnAGrace(mark);
                }
                // ⚠️ The dotted MarkName is BUILT on every read — it joins the name tokens
                // through a list — and every branch below that needs it is a branch that is
                // about to report something. On the settled-keystroke path almost no mark
                // reports anything, so reading it once at the top built a string for every
                // mark and gave it to nobody: 24,000 of them per diagnostics pass in
                // perf-fingbeam1k, 3.1 MB and a fifth of this validator's time (measured
                // session 408, HANDOFF §2 R13⒩). It is now read inside the branches that
                // name it, and the three '@chord' tests ask the PARENT first — a reference
                // test against a string the node has to build. Both sides are pure, so the
                // order changes only what gets built.
                //
                // '@!X' is a TERMINATOR, and only the families that have one may be written
                // with it. Asking IsKnownCompoundName here would answer about '@X' — so
                // '@!sustainOn' would read as "known" and then be dropped by the collector
                // in silence, which is the one failure this validator exists to prevent.
                if (mark.IsSpanEnd)
                {
                    var name = mark.MarkName;
                    if (name == MusicMarkItem.TrillSpanName)
                    {
                        // The trill spanner's end — paired by the collector's trill events,
                        // not a MusicMarkItem, so ParseSpanEndName does not know it.
                    }
                    else if (name == PlayingTechniques.TechName)
                    {
                        // '@!tech': a library's technique held until here ends (PlayingTechniques, 2026-12-01).
                    }
                    else if (ArticulationRuns.IsRunEndName(name))
                    {
                        // The end of a run of marks, '@staccato … @!staccato' (2026-11-12), or of
                        // a head style, '@notehead(cross) … @!notehead' (2026-11-15) — paired on
                        // the syntax by ArticulationRuns, whose validator says when it closes
                        // nothing.
                    }
                    else if (MusicMarkItem.ParseSpanEndName(name) is null
                        && AnnotationNames.CaseOnlyMatch(name) is { } canonical
                        && MusicMarkItem.ParseSpanEndName(canonical) is not null)
                        _diagnostics.Warning(
                            mark.Span,
                            DiagnosticCodes.UnknownAnnotation,
                            $"Unknown annotation '@!{name}' — it is ignored. "
                            + CaseHint($"@!{canonical}"));
                    // '@figuredBass(7!)': a '!' among the figures is no terminator of anything
                    // — "'@!figuredBass.7' is ignored: nothing of that name can be ended" sent
                    // the writer looking for a span (grammar evaluation 3, 2026-11-13).
                    else if (mark is { Name: FiguredBassName, HasArgumentList: true })
                        WarnUnknown(mark, name);
                    else if (MusicMarkItem.ParseSpanEndName(name) is null)
                        _diagnostics.Warning(
                            mark.Span,
                            DiagnosticCodes.UnknownAnnotation,
                            $"'@!{name}' is ignored: nothing of that name can be ended. "
                            + "The spans with a terminator: a text spanner ('@!rit', '@!accel', "
                            + "'@!rall', '@!textSpan'), a guitar line ('@!palmMute', '@!letRing', '@!barre'), "
                            + "an ottava ('@!8va', '@!8vb', '@!15ma', '@!15mb'), "
                            + "a pedal ('@!sustain', '@!sostenuto', '@!unaCorda'), a phrasing "
                            + "slur ('@!phrasingSlur'), a trill span ('@!trillSpan'), a hairpin "
                            + "('@!cresc', '@!decresc', '@!dim'), a run of marks ('@!staccato', "
                            + "'@!staccatissimo', '@!tenuto', '@!accent', '@!marcato') and a run of a "
                            + "head style ('@!notehead', written with no style).");
                }
                else if (!IsKnownCompoundName(mark))
                {
                    // A chord symbol with a good ROOT but a quality nobody registered is
                    // not a typo in the annotation's NAME, and "unknown annotation" sends
                    // the reader to look at '@chord'. Name the real problem instead.
                    if (string.Equals(mark.Name, "chord", StringComparison.Ordinal)
                        && UnregisteredChordQuality(mark) is { } quality)
                        WarnUnregisteredChordQuality(mark, quality);
                    // An ornament's argument that is not one of its three words: the mark is
                    // dropped whole (no sign either), and the reader is told the words.
                    else if (AnnotationValues.IsOrnamentName(mark.Name) && mark.HasArgumentList)
                        _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
                            $"'{string.Join(" ", mark.Arguments.Select(a => a.Text))}' is not a value of '@{mark.Name}' - the mark is ignored. "
                            + $"An ornament takes its accidental, the small sign drawn above it: '@{mark.Name}(sharp)', "
                            + $"'@{mark.Name}(flat)' or '@{mark.Name}(natural)'; '@{mark.Name}' alone is the plain ornament.");
                    // An arpeggio's words that are not its four (or one of them twice, both
                    // directions, or a direction on a bracket): the mark is dropped whole, and the
                    // reader is told what the parentheses take.
                    // (A word in the wrong case is WarnUnknown's: it names the spelling.)
                    else if (string.Equals(mark.Name, "arpeggio", StringComparison.Ordinal) && mark.HasArgumentList
                             && !mark.Arguments.Any(a => AnnotationValues.ArpeggioArgumentWords.Any(w =>
                                 w != a.Text && w.Equals(a.Text, StringComparison.OrdinalIgnoreCase))))
                        _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
                            $"'{string.Join(" ", mark.Arguments.Select(a => a.Text))}' is not a value of '@arpeggio' - the mark is ignored. "
                            + "An arpeggio takes 'up' or 'down' (the wavy line ends in an arrow head, the way the chord is "
                            + "rolled: '@arpeggio(up)', '@arpeggio(down)'), 'bracket' (the chord is not rolled: "
                            + "'@arpeggio(bracket)'), 'cross' (one line on through the chord of the staff below in a grand "
                            + "staff: '@arpeggio(cross)'), or 'cross' with one of the others: '@arpeggio(cross bracket)', "
                            + "'@arpeggio(cross up)'. A bracket takes no direction; '@arpeggio' alone is the wavy line on "
                            + "its own chord.");
                    else
                        WarnUnknown(mark, mark.MarkName);
                }
                else if (AnnotationValues.Rehearsal(mark, out var labelIsQuoted) is not null
                         && !labelIsQuoted)
                    _diagnostics.Error(
                        mark.Span,
                        DiagnosticCodes.MarkLabelNotQuoted,
                        "a rehearsal mark label must be quoted: write @mark(\"A\") not @mark(A).");
                else if (ChordDiagramProblem(mark) is { } diagramProblem)
                    _diagnostics.Warning(mark.Span, DiagnosticCodes.ChordDiagramNotDrawn, diagramProblem);
                else if (ShapeNameSpelling(mark) is { } spelling)
                    _diagnostics.Warning(mark.Span, DiagnosticCodes.ChordNameOfAShape, spelling);
                else if (DiagramStringsProblem(mark) is { } strings)
                    _diagnostics.Warning(mark.Span, DiagnosticCodes.ChordDiagramNotDrawn, strings);
                // A bare @chord on a single note has no chord to name (owner's request
                // 2026-10-31): the page drew nothing and said nothing — say so, as on a rest.
                else if (mark.Parent is NoteSyntax && mark.MarkName == "chord"
                         && AnnotationValues.Chord(mark, ChordSpelling.Default, out _) is { Text.Length: 0 })
                    _diagnostics.Warning(
                        mark.Span,
                        DiagnosticCodes.ChordNotRecognized,
                        "@chord on a single note has no chord to name, so nothing is drawn; write the "
                        + "name, e.g. @chord(C), or put it on a chord (<c e g>1@chord).");
                else if (mark.Parent is ChordSyntax chord && mark.MarkName == "chord" && !CanNameChord(chord))
                    _diagnostics.Warning(
                        chord.Span,
                        DiagnosticCodes.ChordNotRecognized,
                        "@chord can't name this chord — its notes match no known chord quality; "
                        + "use the explicit form, e.g. @chord(Cmaj7).");
                else if (mark.Parent is ChordRepetitionSyntax rep && mark.MarkName == "chord"
                         && Music.ChordRepetitions.OriginalOf(rep) is { } orig && !CanNameChord(orig))
                    _diagnostics.Warning(
                        rep.Span,
                        DiagnosticCodes.ChordNotRecognized,
                        "@chord can't name this chord repetition — the repeated chord's notes "
                        + "match no known chord quality; use the explicit form, e.g. @chord(Cmaj7).");
                // A bare @chord on a rest or a spacer has no notes to name (owner's decision
                // 2026-09-28): the page draws nothing there, so say so and name the fix.
                // @chord() — the completion's leftover — is bare too (AnnotationValues.Chord
                // answers "" for both).
                else if (mark.Parent is RestSyntax restHost
                         && AnnotationValues.Chord(mark, ChordSpelling.Default, out _) is { Text.Length: 0 })
                    _diagnostics.Warning(
                        mark.Span,
                        DiagnosticCodes.ChordNotRecognized,
                        $"@chord on a {(restHost.RestText == "s" ? "spacer" : "rest")} has no notes "
                        + "to name a chord from, so nothing is drawn; write the name, e.g. @chord(C).");
                else if (mark.Parent is ArpeggioSyntax arp && mark.MarkName == "chord" && !CanNameArpeggio(arp))
                    _diagnostics.Warning(
                        arp.Span,
                        DiagnosticCodes.ChordNotRecognized,
                        "@chord can't name this arpeggio — its notes match no known chord quality; "
                        + "use the explicit form, e.g. @chord(Cmaj7).");
                else if (OnArpeggioGroup(mark))
                {
                    // Chord names work on the group; other marks belong on a member.
                    var name = mark.MarkName;
                    // An @diagram too: it stands over the first note, with the name (review 2026-10-31, D2).
                    // And a @todo: it rings the first note (owner's request the same day).
                    if (name != "chord" && mark.Name != "diagram" && TodoAnnotation.Of(mark) == null
                        && AnnotationValues.Chord(mark, ChordSpelling.Default, out _) == null)
                        WarnArpeggioUnsupported(mark, name);
                }
                break;
            }
        }
    }

    /// <summary>
    /// The annotation an ending carries after its <c>]</c> — <c>@voltaBracket(all|line|N)</c>,
    /// the only one — and <c>@voltaBracket</c> written anywhere else. Warnings, like every
    /// annotation the page ignores (LYS1008): the ending still engraves, with the layout's
    /// <c>voltaBracket</c>.
    /// </summary>
    private void CheckEndingAnnotation(MusicMarkSyntax mark)
    {
        const string key = VoltaBracketLength.Key;
        string written = Written(mark, mark.MarkName);
        if (mark.Parent is not FormAlternativeSyntax)
        {
            _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
                $"'{written}' is ignored: '@{key}' belongs on a form ending, glued to its ']' "
                + $"- [1. B C]@{key}(line).");
            return;
        }
        if (mark.Name != key || mark.IsSpanEnd)
        {
            _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
                $"Unknown annotation '{written}' on an ending - it is ignored. "
                + (key.Equals(mark.Name, StringComparison.OrdinalIgnoreCase) && !mark.IsSpanEnd
                    ? CaseHint($"@{key}({ArgumentText(mark)})")
                    : $"An ending takes '@{key}(…)': [1. B C]@{key}(2)."));
            return;
        }
        if (mark.ArgumentTokens is [var only] && VoltaBracketLength.Parse(only.Text) is not null)
            return;
        _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
            $"Unknown annotation '{written}' - it is ignored. "
            + (mark.ArgumentTokens is [var one] && VoltaBracketLength.CaseOnlyMatch(one.Text) is { } canonical
                ? $"Values are case-sensitive: write '@{key}({canonical})'."
                : $"'@{key}' {VoltaBracketLength.Takes}: @{key}(line), @{key}(2)."));

        static string ArgumentText(MusicMarkSyntax m) => string.Join(" ", m.ArgumentTokens.Select(t => t.Text));
    }

    /// <summary>
    /// True iff a plain (dot-free) annotation name is consumed somewhere in the
    /// collector: an articulation/ornament, a music mark, or one of the named
    /// feature annotations.
    /// </summary>
    public static bool IsKnownPlainName(string name) =>
        ArticulationRegistry.IsKnown(name)
        || MusicMarkItem.ParseMarkName(name) != null
        || ExtraPlainNames.Contains(name);

    /// <summary>
    /// True iff a compound annotation is consumed somewhere: a music mark (incl.
    /// <c>mark.*</c> rehearsal marks), a trill-spanner event, fingering, feathered
    /// beams, figured bass, or a chord name.
    /// </summary>
    /// <remarks>
    /// ⚠️ This method is the reason <see cref="AnnotationValues"/> exists: it answers
    /// "does anything consume this?", which can only be answered by knowing what the
    /// consumers accept — so every family was spelled here a second time, and the
    /// audit counted it as the tenth restatement of the same ten readings
    /// (VALUE_SITE_AUDIT §9.3). Every family now ASKS its one reader, the figured bass
    /// included (§9.5.3 ⑴ — it reads the argument tokens, being a sub-language). What is
    /// left below is the dotted NAMES, which are not arguments at all.
    /// </remarks>
    public static bool IsKnownCompoundName(MusicMarkSyntax mark)
    {
        if (AnnotationValues.Finger(mark) is not null
            || AnnotationValues.Pluck(mark) is not null
            || AnnotationValues.Bend(mark) is not null
            || AnnotationValues.Vibrato(mark) is not null
            || AnnotationValues.Sing(mark) is not null
            || AnnotationValues.Notehead(mark) is not null
            || AnnotationValues.IsTextAnnotation(mark)
            // A library's technique, '@tech("Leg Agile")' (PlayingTechniques, 2026-12-01): an expression map plays it.
            || mark is { Name: PlayingTechniques.TechName, IsSpanEnd: false }
            || AnnotationValues.IsTextSpanAnnotation(mark)
            // A barre, read or not: GuitarMarkValidator says what a miswritten one lacks (LYS4065).
            || mark is { Name: MusicMarkItem.BarreName, IsSpanEnd: false }
            // A natural harmonic's fret, read or not: GuitarMarkValidator says why (LYS4070–4073).
            || AnnotationValues.IsFretHarmonic(mark)
            // A slur's or a tie's line, read or not: BowLineValidator says what a miswritten one lacks (LYS4074, LYS4075).
            || mark is { Name: AnnotationValues.SlurLineName or AnnotationValues.TieLineName, IsSpanEnd: false, HasArgumentList: true }
            // …and a phrasing slur's, which opens the curve whatever its word (LYS4074).
            || AnnotationValues.OpensPhrasingSlurWithALine(mark)
            || AnnotationValues.Feather(mark) != 0
            || AnnotationValues.ArpeggioWords(mark) is not null
            || AnnotationValues.OrnamentAccidental(mark) is not null
            || AnnotationValues.Frame(mark) is not null
            || AnnotationValues.IsNotesDiagram(mark)
            // The spelling cannot change WHETHER a mark names a chord, only how it prints.
            || AnnotationValues.Chord(mark, ChordSpelling.Default, out _) is not null
            // …and a written-out diagram alone names its chord from its notes
            // (@chord(x32010)); what it cannot draw is ChordDiagramProblem's to say.
            || ChordAnnotation.Of(mark) is { NamesFromDiagram: true }
            // …and one whose only shape is miswritten (@chord(x-x-16-12-13-11),
            // @chord(X32010)) is a shape too: ChordDiagramProblem names the fix, where
            // "unknown annotation" would send the reader to '@chord' (2026-09-28).
            || ChordAnnotation.Of(mark) is { Symbol: null, QuotedText: null, IsBare: false, Problems.IsEmpty: false }
            || AnnotationValues.Rehearsal(mark, out _) is not null
            || AnnotationValues.Figures(mark) is not null
            // Malformed arguments too: TodoValidator names the shape (LYS4027).
            || TodoAnnotation.Of(mark) is not null
            // …and so are an @or's (LYS4083).
            || OrAnnotation.Of(mark) is not null)
            return true;

        // What remains: a mark the name table answers.
        return MusicMarkItem.ParseMarkName(mark.MarkName) != null;
    }


    /// <summary>
    /// Whether a bare <c>@chord</c> can auto-name this chord. Only pure named-pitch
    /// chords are checked (their recognition is key-independent); scale-degree
    /// chords, which need the running key, are left to the collector and never
    /// warned here.
    /// </summary>
    private static bool CanNameChord(ChordSyntax chord)
    {
        if (chord.Root is null || chord.Degrees.Any() || chord.DrumNames.Any())
            return true;

        return CanName(chord.Pitches);
    }

    /// <summary>
    /// Whether SOME root names this set of members — the question this validator asks,
    /// and the only one it can answer.
    /// </summary>
    /// <remarks>
    /// ⚠️ The members go in WRITTEN order, not sounding order, and that is deliberate:
    /// whether a set names a chord does not depend on which member is lowest, only
    /// WHICH root wins and whether there is a slash bass do. Those need the resolved
    /// octaves, which the collector has and this validator does not — so the collector
    /// decides the name and this decides only whether to warn. Asking the same recognizer
    /// keeps the two from disagreeing about what is nameable, which is how a chord came
    /// to be warned about here and named there.
    /// </remarks>
    private static bool CanName(IEnumerable<PitchSyntax> pitches)
    {
        var members = pitches
            .Select(p => (Step: RelativeOctave.StepIndex(p.PitchName.ToLowerInvariant()[0]),
                          Alter: p.AccidentalOffset))
            .ToList();
        return members.Count == 0 || ChordStructure.TryRecognize(members, out _);
    }

    /// <summary>
    /// Whether a bare <c>@chord</c> can auto-name this broken chord. The same
    /// stance as <see cref="CanNameChord"/>: only pure named-pitch members (a
    /// nested chord contributes its pitches) are checked key-independently; any
    /// scale degree defers to the collector and is never warned here.
    /// </summary>
    private static bool CanNameArpeggio(ArpeggioSyntax arp)
    {
        var pitches = new List<PitchSyntax>();
        foreach (var member in arp.Members)
        {
            switch (member)
            {
                case ScaleDegreeSyntax:
                    return true; // key-dependent — the collector's call
                case ChordSyntax { IsShapeChord: true }:
                    return true; // its notes depend on the part's tuning — the collector's call
                case PitchSyntax p:
                    pitches.Add(p);
                    break;
                case ChordSyntax c:
                    if (c.Degrees.Any())
                        return true;
                    pitches.AddRange(c.Pitches);
                    break;
            }
        }
        if (pitches.Count == 0)
            return true; // nothing to derive from — the collector shows nothing
        return CanName(pitches);
    }

    /// <summary>True for an annotation sitting on a <c>&lt;&lt; … &gt;&gt;</c> group
    /// ITSELF (after the <c>&gt;&gt;</c>). A mark on a member — a bare pitch's
    /// <c>@accent</c>, <c>@finger(1)</c>, <c>@f</c>, a string number — is applied to that
    /// member since 2026-09-07 (MeasureCollector.MusicWalk.ProcessArpeggio and the three
    /// exporters), and a nested chord member keeps the chord's own handling.</summary>
    private static bool OnArpeggioGroup(SyntaxNode annotation) =>
        annotation.Parent is ArpeggioSyntax;

    private void WarnArpeggioUnsupported(SyntaxNode node, string name)
        => _diagnostics.Warning(node.Span, DiagnosticCodes.ArpeggioAnnotationUnsupported,
            $"'@{name}' on a '<< >>' group is not applied - on the group only a dynamic (@f), "
            + "a chord name (@chord), a diagram (@diagram), a @todo and a string number (\\3) work; write the mark on the "
            + "member it belongs to: << c@accent e g >>.");

    /// <summary>
    /// The quality of a <c>@chord(…)</c> whose ROOT parses but whose quality is not
    /// registered, or null when the argument is not that shape (quoted free text, no
    /// argument, or a root that does not parse — those stay ordinary unknown names).
    /// </summary>
    private static string? UnregisteredChordQuality(MusicMarkSyntax mark)
    {
        // The SYMBOL is the first word; the words after it choose a diagram (ChordAnnotation).
        var written = ChordAnnotation.Of(mark)?.Symbol ?? "";
        if (written.Length == 0 || StringLiteral.IsQuoted(written))
            return null;
        int slash = written.IndexOf('/');
        string main = slash >= 0 ? written[..slash] : written;
        return ChordStructure.TryParseSymbolPitch(main, out _, out _, out var quality)
               && quality.Length > 0
            ? quality
            : null;
    }

    /// <summary>
    /// What is wrong with an <c>@chord</c>'s shapes, or null (LYS1038) — the first problem of
    /// its words (<see cref="ChordAnnotation.Problems"/>: a word that is neither a shape nor a
    /// tuning, a shape of the wrong length, two unnamed shapes of one length), then — for a
    /// shape with no name — whether its notes name a chord.
    /// </summary>
    /// <remarks>
    /// A symbol-less shape is named on a diagram tuning it fits (of the scores that draw its
    /// part — <see cref="ChordDiagramScores.TuningsOfMark"/>), else on the PART's tuning
    /// (<see cref="ChordAnnotation.NamingShape"/>, the page's reading).
    /// ⚠️ Outside every part (a phrase), with parts tuned differently, the part's tuning is not
    /// the tree's to say (<see cref="ChordAnnotation.PartTuningOf"/> answers null) and the name
    /// is not checked: the page, which knows the part, still names or does not.
    /// Whether a chord has a shape on a score's tuning at all is
    /// <see cref="ChordDiagramValidator"/>'s, which knows the scores.
    /// </remarks>
    private static string? ChordDiagramProblem(MusicMarkSyntax mark)
    {
        if (ChordAnnotation.Of(mark) is not { } chord)
            return null;
        // A word the grammar does not take is reported whether or not a score draws diagrams:
        // `@chord(C m7)` is neither a shape nor a tuning (it named Cm7 before 2026-09-27), and
        // `@chord(C 7)` a shape no tuning has strings for.
        if (!chord.Problems.IsEmpty)
            return chord.Problems[0].Message;
        if (!chord.NamesFromDiagram)
            return null;
        var diagramTuning = ChordDiagramScores.TuningsOfMark(mark)
            .Select(t => t.Word).OfType<string>().Distinct(System.StringComparer.Ordinal)
            .Select(Tablature.Tunings.Parse)
            .Cast<TuningType?>()
            .FirstOrDefault(t => ChordShapes.WrittenFor(t!.Value, chord.Shapes) != null);
        var partTuning = ChordAnnotation.PartTuningOf(mark);
        if (partTuning == null && diagramTuning == null)
            return null;
        if (chord.NamingShape(diagramTuning, partTuning ?? []) is not { } naming)
            return null;
        return ChordAnnotation.NameFromFrets(naming.Frets, naming.Tuning, 0) is null
            ? ChordAnnotation.NoDerivedName(chord.Shapes[0].Shape)
            : null;
    }

    /// <summary>
    /// A chord's name asked of a shape in two words (owner's decisions 2026-10-31, LYS1056,
    /// docs/chord-syntax-design.md): a bare <c>@chord</c> beside an <c>@diagram(x32010)</c>,
    /// whose name and diagram are drawn apart. One word says it: <c>@chord(NAME x32010)</c> over
    /// the note, or <c>chord(x32010)</c> in its place to hear the shape too. (<c>@chord(x32010)</c>,
    /// a shape alone in an <c>@chord</c>, is one word for the name read off the shape and its
    /// diagram: not warned.) Null for anything else.
    /// <para>
    /// Not on a <c>&lt;…&gt;</c> chord (owner's report 2026-10-31): there the bare <c>@chord</c>
    /// names the chord's NOTES and the <c>@diagram(SHAPE)</c> is one way to hold them — what a step
    /// from a bare <c>@diagram</c> writes. No one word says that, and a shape the notes left is
    /// LYS1057's to warn.
    /// </para>
    /// </summary>
    private static string? ShapeNameSpelling(MusicMarkSyntax mark)
    {
        if (mark.Name != "chord" || mark.Parent is null or ChordSyntax { IsShapeChord: false } || !mark.Arguments.IsEmpty
            || mark.Parent.ChildNodes().OfType<MusicMarkSyntax>().FirstOrDefault(m => AnnotationValues.Frame(m) != null)
                is not { } diagram)
            return null;
        string shape = diagram.Arguments[0].Text, name = "NAME";
        if (ChordAnnotation.PartTuningOf(mark) is { } partTuning
            && ChordAnnotation.Parse([shape]).NamingShape(null, partTuning) is { } naming
            && ChordAnnotation.NameFromFrets(naming.Frets, naming.Tuning, 0) is { } named)
            name = ChordShapes.SourceSymbol(named) ?? name;
        return $"@diagram({shape})@chord draws the name apart from the diagram: write @chord({name} {shape}) "
            + $"for the name over its diagram, or chord({shape}) in place of the note to hear the shape with "
            + "its name and diagram.";
    }

    /// <summary>
    /// An <c>@diagram(SHAPE)</c> whose string count is not its part's fretted instrument's
    /// (owner's request 2026-10-31, LYS1038): <c>@diagram(0x32010)</c> on a guitar drew seven
    /// strings and said nothing. A part with no fretted instrument may draw any diagram.
    /// </summary>
    private static string? DiagramStringsProblem(MusicMarkSyntax mark)
    {
        if (AnnotationValues.Frame(mark) is null || mark.Arguments.Length != 1
            || FrettedPartOf(mark) is not { FrettedTuning: { } tuning, FrettedTuningWord: { } word })
            return null;
        string shape = mark.Arguments[0].Text;
        int strings = Tablature.Tunings.GetStringCount(tuning);
        return ChordShapes.StringCount(shape) == strings ? null
            : ChordShapes.WrongLengthNamed(shape, word, strings);
    }

    /// <summary>The header of the part <paramref name="node"/> is written in, read from the
    /// syntax as <see cref="ChordAnnotation.PartTuningOf"/> does; null outside every part.</summary>
    private static PartHeaderDefaults? FrettedPartOf(SyntaxNode node)
    {
        SyntaxNode root = node;
        while (root.Parent != null)
            root = root.Parent;
        for (var p = node.Parent; p != null; p = p.Parent)
        {
            if (p is PartDeclarationSyntax declared)
                return PartHeaderDefaults.Read(declared);
            if (p is PartBlockSyntax block)
                return ConcertPitch.FindPart(root, block.Name) is { } part ? PartHeaderDefaults.Read(part) : null;
        }
        return null;
    }

    /// <summary>
    /// Says which half of the symbol Lily# could not read, and states the alteration
    /// rule — because the row and the annotation used to answer differently here, and a
    /// reader who has just seen the same symbol print in a <c>chords</c> row needs to be
    /// told why the note refuses it.
    /// </summary>
    private void WarnUnregisteredChordQuality(MusicMarkSyntax mark, string quality)
    {
        // The spelling grammar names what it refused on purpose (C-5, C7b9, a word in the
        // parentheses that is no alteration — ChordSymbolSpelling); else the general rule.
        string? refusal = null;
        if (ChordAnnotation.Of(mark)?.Symbol is { } symbol)
            ChordStructure.TryParseChordEntry(symbol, out _, out refusal);
        var message =
            $"'{quality}' is not a chord quality Lily# knows, so this @chord names nothing "
            + "and is ignored. "
            + (refusal ?? "An altered tension is spelled with '+' or '-' (C7-9, C7+11) or in parentheses "
                + "(C7(b9), C7(#11)) - '#' and 'b' after a letter belong to the root and the bass alone, "
                + "which is what keeps 'Bb9' unambiguous.");

        var altered = quality.Replace('b', '-').Replace('#', '+');
        if (!string.Equals(altered, quality, StringComparison.Ordinal)
            && ChordQualityRegistry.TryResolve(altered, out _))
            message += $" Did you mean '{altered}'?";

        _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation, message);
    }

    /// <summary>What another program's word for a mark is in Lily#, where no spelling guess
    /// finds it (found writing a piano piece to try the grammar, 2026-11-12: <c>@ped</c> and
    /// <c>@atempo</c> were "unknown, ignored" and the mark left the page in silence).</summary>
    private static string? OtherSpelling(string name) => name.ToLowerInvariant() switch
    {
        "ped" or "pedal" or "sustainon" => "The sustain pedal is '@sustain' … '@!sustain' ('@sustain' again where it is changed).",
        "atempo" or "tempoprimo" or "tempoi" => "A tempo word is a tempo: tempo \"a tempo\" before the note (words alone print and change no speed).",
        "8" or "ottava" or "octava" => "An ottava is '@8va' … '@!8va' (also '@8vb', '@15ma', '@15mb').",
        "stacc" or "staccatto" => "Did you mean '@staccato'?",
        "ten" => "Did you mean '@tenuto'?",
        "legato" or "slur" => "A slur is written with parentheses: c4( d e f). A dashed one adds '@slur(dashed)' on its first note: c4@slur(dashed)( d e f).",
        "tie" => "A tie is written with a tilde: c2~ c2. A dashed one adds '@tie(dashed)' on its first note: c2@tie(dashed)~ c2.",
        _ => null,
    };

    private const string VibratoName = "vibrato";
    private SyntaxNode? _root;
    // The parts a voice sings or words are set to (WarnVibratoNobodySings), read when first asked.
    private HashSet<string>? _sungParts;

    /// <summary>
    /// <c>@vibrato</c> on a part nobody sings: said, where it was accepted and did nothing.
    /// </summary>
    /// <remarks>
    /// <c>@vibrato</c> is a SINGER's mark (<see cref="AnnotationValues.Vibrato"/>): a singing voice
    /// performs it, and it draws nothing. On a guitar's note it was accepted without a word and
    /// neither drew nor sounded (grammar evaluation 3, 2026-11-13, a guitar piece — where
    /// vibrato is an everyday marking and the writer waited for a wavy line). LILYSHARP-OWN.
    /// A part is taken as sung where a <c>singer</c> line sings it, words are set to it (its
    /// header's <c>lyrics</c>, a score's lyrics row) or it is a part Lily# made of a singer's
    /// lines; music in no part (a phrase's body) is not asked.
    /// </remarks>
    private void WarnVibratoNobodySings(SyntaxNode mark)
    {
        // On a fretted instrument it is the wavy line (2026-11-13; GuitarMarkValidator says a
        // numbered one there).
        if (_root == null || FrettedParts.Holds(mark))
            return;
        string? part = null;
        for (var p = mark.Parent; p != null && part == null; p = p.Parent)
            part = p switch
            {
                PartBlockSyntax block => block.Name,
                PartDeclarationSyntax declaration => declaration.Name.Text,
                _ => null,
            };
        if (part == null)
            return;
        if (_sungParts == null)
        {
            _sungParts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in _root.DescendantNodes<LyricsRowRenderSyntax>())
                if (Svg.Collector.RenderSpecParser.RowTarget(row) is { } target)
                    _sungParts.Add(target);
            foreach (var line in Music.LyricSinger.LinesOf(_root))
                if (line.Part is { } sung)
                    _sungParts.Add(sung);
            foreach (var declaration in _root.ChildNodes().OfType<PartDeclarationSyntax>())
                if (declaration.ChildNodes().OfType<PartLyricsDeclarationSyntax>().Any()
                    || Music.LyricSinger.IsMadePart(_root, declaration.Name.Text))
                    _sungParts.Add(declaration.Name.Text);
        }
        if (_sungParts.Contains(part))
            return;
        _diagnostics.Warning(mark.Span, DiagnosticCodes.UnknownAnnotation,
            $"'@vibrato' is a singer's mark — a singing voice performs it — and part '{part}' is not sung "
            + "(no words are set to it and no 'singer' line sings it): it is ignored here, drawn nowhere and not played. "
            + "For the word on the page write '@text(\"vib.\")'.");
    }

    private const string FiguredBassName = "figuredBass";

    /// <summary>
    /// <c>a2@figuredBass(4)@figuredBass(3)</c>: a second figure group on one note. Both were
    /// drawn on one spot, and the LilyPond twin and MusicXML kept the first alone (grammar
    /// evaluation 3, 2026-11-13). The writer meant a change of figure OVER the held bass — the
    /// 4–3 of a cadence — which LilyPond writes as two figure events against one note
    /// (<c>&lt;4&gt;4 &lt;3&gt;4</c> under <c>a2</c>).
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: the change of figure is ONE annotation whose comma divides the note —
    /// <c>a2@figuredBass(4, 3)</c> (owner-approved 2026-11-13, the same evaluation;
    /// <c>FiguredBassItem.ParseGroups</c>) — so two annotations on one note stay an error, and
    /// the message names that form. Until the comma form existed it advised two tied notes
    /// with a figure each. The first annotation stands, as it did in the exports.
    /// </remarks>
    private void RefuseSecondFigureGroup(MusicMarkSyntax mark)
    {
        if (mark.Parent is not { } owner)
            return;
        for (int i = 0; i < owner.SlotCount; i++)
            if (owner.GetChild(i) is MusicMarkSyntax { Name: FiguredBassName, IsSpanEnd: false } earlier
                && earlier.Span.Start < mark.Span.Start)
            {
                _diagnostics.Error(mark.Span, DiagnosticCodes.SecondFigureGroupOnANote,
                    "a second @figuredBass on one note - the figures of one bass note are ONE group, top to bottom "
                    + "(@figuredBass(6 4)). For a change of figure over a held bass (4 then 3), write ONE annotation "
                    + "with a comma between the groups: a2@figuredBass(4, 3) - the comma divides the note's length "
                    + "into equal parts, one group each.");
                return;
            }
    }

    /// <summary>
    /// <c>grace { a8@figuredBass(4, 3) }</c>: the comma form on a grace note. The comma divides
    /// the note's LENGTH into equal parts, and a grace note takes no time from its bar — there
    /// is nothing to divide and no column for the second group to stand on (owner-approved
    /// spelling 2026-11-13, grammar evaluation 3). The first group is drawn at the grace.
    /// </summary>
    private void RefuseDividedFiguresOnAGrace(MusicMarkSyntax mark)
    {
        if (AnnotationValues.FigureGroups(mark) is not { Length: > 1 })
            return;
        for (var p = mark.Parent; p != null; p = p.Parent)
            if (p is GraceExpressionSyntax)
            {
                _diagnostics.Error(mark.Span, DiagnosticCodes.DividedFiguresOnAGraceNote,
                    "@figuredBass with a comma on a grace note - the comma divides the note's length into equal "
                    + "parts, one figure group each, and a grace note has no length to divide. Write one group "
                    + "(@figuredBass(4)); only the first is drawn here.");
                return;
            }
    }

    /// <summary>What <c>@figuredBass(…)</c> reads, as an unknown figure group's diagnostic says it
    /// (and docs/GRAMMAR_FOR_LLM.md, word for word in substance).</summary>
    internal const string FiguredBassVocabulary =
        "Figures are written top to bottom with spaces between them: a digit 0-9 ('6', '6 4', '7 5 3'); "
        + "'s', 'f' or 'n' after a digit for its sharp, flat or natural ('6 s', '4 f', '7 n'); "
        + "'#' before a digit for its sharp ('#6'), or with no digit after it for a sharp alone, the raised third ('#', '7 #'); "
        + "'_' for a figure held from the note before; "
        + "a ',' between groups for a change of figure over one held note ('4, 3': the note's length in equal parts, one group each). "
        + "Not read: 'b', '+', '-', '/', '!', '♯', '♭', the words 'sharp' and 'flat', and a letter with no digit before it.";

    private void WarnUnknown(SyntaxNode node, string name)
    {
        // An expression of the voice on a note (Cantoria's request 4, 2026-12-01): one thing is
        // written in one place, and the words of the voice are on the word it sings.
        if (Music.LyricExpressions.Canonical(name) is { } expression)
        {
            _diagnostics.Error(node.Span, DiagnosticCodes.LyricExpression,
                $"'@{name}' is an expression of the voice, written on the word it colours — write it on the SYLLABLE in the lyrics "
                + (expression == Music.LyricExpressions.Ord ? "(き@ord, inside a verse)" : $"(ゆ@{expression}, or a whole verse: verse 2@{expression} {{ … }})")
                + "; a note takes the marks the page draws");
            return;
        }
        // A REAL name written without its argument — '@bend', or the '@bend.half' that
        // reaches here as a bare '@bend' after the parser has left the '.half' alone.
        // "Unknown annotation" sends the reader to check the spelling of a word they
        // spelled correctly, and it is the line they read first when one such typo
        // produces three diagnostics at once. A dotted MarkName ('ds.al.fine') is not in
        // the vocabulary and falls through to the ordinary path, which is right: those
        // are names, not names missing an argument.
        if (node is not MusicMarkSyntax { HasArgumentList: true }
            && SyntaxFacts.IsArgumentTakingAnnotationName(name))
        {
            _diagnostics.Warning(
                node.Span,
                DiagnosticCodes.UnknownAnnotation,
                $"'@{name}' takes its argument in parentheses — write '@{name}(…)'. "
                + "A '.' after an annotation name is the '.up' / '.down' placement "
                + "qualifier, not an argument.");
            return;
        }

        // Both the name and the suggestion are shown as they are TYPED, not as the
        // collector keys them: the reader has to be able to copy what they read.
        //
        // ⚠️ The annotation itself is quoted from the SOURCE, not rebuilt from the
        // dotted name. SourceSpelling is a reconstruction and cannot be faithful: it
        // turns every '.' into a ' ', so it reported '@fig(6.4)' as '@fig(6 4)' — and
        // '@fig(6 4)' was VALID, i.e. the message named a working spelling as the broken
        // one. (It mis-punctuated dotted NAMES the same way: '@ds.al.fien' came out as
        // '@ds(al fien)'.) A candidate has no source text, so the suggestion below is
        // still rendered from its internal name, which is what that reconstruction is for.
        var message = $"Unknown annotation '{Written(node, name)}' — it is ignored.";

        // Figures no reader of '@figuredBass(…)' takes: what it does take, in place of a guess
        // ("Did you mean '@figuredBass(6)'?" answered '6+', '6 b', 'n' and '♭' alike —
        // grammar evaluation 3, 2026-11-13). The vocabulary is FiguredBassItem.ParseFigures'.
        if (node is MusicMarkSyntax { Name: FiguredBassName, HasArgumentList: true } && CaseCorrected(node, name) is null)
        {
            _diagnostics.Warning(node.Span, DiagnosticCodes.UnknownAnnotation, message + " " + FiguredBassVocabulary);
            return;
        }

        // A name that differs from a real one only in case gets that spelling, not a typo
        // guess: names are case-sensitive (owner's decision 2026-09-27).
        if (CaseCorrected(node, name) is { } corrected)
            message += " " + (SameHead(corrected, Written(node, name))
                ? $"Values are case-sensitive: write '{corrected}'."
                : CaseHint(corrected));
        else if (OtherSpelling(name) is { } spelled)
            message += " " + spelled;
        else if (FindSuggestion(name) is { } suggestion)
            message += $" Did you mean '@{SourceSpelling(suggestion)}'?";
        // A word the page was to print — dolce, espressivo — is no annotation of its own.
        else if (name.All(char.IsLetter) && name.Length > 2)
            message += $" A word to print at the note is '@text(\"{name}\")'.";

        _diagnostics.Warning(
            node.Span,
            DiagnosticCodes.UnknownAnnotation,
            message);
    }


    /// <summary>Whether two written annotations share their name — the part before '(' —
    /// i.e. the correction is in the VALUE, not the name.</summary>
    private static bool SameHead(string corrected, string written)
    {
        int a = corrected.IndexOf('('), b = written.IndexOf('(');
        return a > 0 && a == b && string.CompareOrdinal(corrected, 0, written, 0, a) == 0;
    }

    /// <summary>The sentence that names the canonical spelling of a wrong-case name.</summary>
    internal static string CaseHint(string canonicalWritten)
        => $"Names are case-sensitive: write '{canonicalWritten}'.";

    /// <summary>
    /// The annotation as it should have been written when its name differs from a
    /// canonical one only in case (<c>@hammeron</c> → <c>@hammerOn</c>,
    /// <c>@Mark("A")</c> → <c>@mark("A")</c>, <c>@ottava(BASSA)</c> →
    /// <c>@ottava(bassa)</c>), or null.
    /// </summary>
    private static string? CaseCorrected(SyntaxNode node, string name)
    {
        // The whole dotted name first — a compound name (@ds(al fine)) is one name.
        if (AnnotationNames.CaseOnlyMatch(name) is { } whole)
            return $"@{SourceSpelling(whole)}";
        // Then the head alone, keeping the argument as written: @FiguredBass(6 4).
        if (node is MusicMarkSyntax mark && !string.Equals(mark.Name, name, StringComparison.Ordinal)
            && AnnotationNames.CaseOnlyMatch(mark.Name) is { } head)
        {
            var written = Written(node, name);
            return written.StartsWith("@" + mark.Name, StringComparison.Ordinal)
                ? "@" + head + written[(1 + mark.Name.Length)..]
                : $"@{head}";
        }
        // Then a VALUE word in the wrong case — the values are case-sensitive too:
        // @notehead(TRIANGLE) → @notehead(triangle), @diagram(X32010) → @diagram(x32010).
        // Every value vocabulary is lower case, so the lowered spelling is the only
        // candidate; it is offered only when it would be known. Not @chord (its case is
        // its meaning) nor the free-text annotations.
        if (node is MusicMarkSyntax { HasArgumentList: true } valued
            && valued.Name is not ("chord" or "text" or "mark" or "textSpan" or "todo" or "or")
            && AnnotationNames.All.Contains(valued.Name))
        {
            var written = Written(node, name);
            int open = written.IndexOf('(');
            if (open > 0)
            {
                var lowered = written[..open] + written[open..].ToLowerInvariant();
                if (!string.Equals(lowered, written, StringComparison.Ordinal) && IsKnownWritten(lowered))
                    return lowered;
            }
        }
        return null;
    }

    /// <summary>Whether <paramref name="annotation"/> (written, from its '@') reads as a
    /// known annotation — parsed on a note, the way the source would carry it.</summary>
    private static bool IsKnownWritten(string annotation)
        => SyntaxTree.Parse("melody { c4" + annotation + " }").GetRoot().DescendantNodes()
            .OfType<MusicMarkSyntax>().FirstOrDefault() is { } parsed
           && IsKnownCompoundName(parsed);

    /// <summary>
    /// The annotation exactly as it was written.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: a message, so there is nothing in LilyPond to port. The guard is
    /// on the node's text INCLUDING its leading trivia (<c>ToFullString</c> is what this
    /// repo has for a node's source): whitespace trims away and an annotation then starts
    /// at its '@', but a comment written between the note and the '@' would not, and
    /// quoting that would be worse than reconstructing. It falls back to the internal
    /// name there, i.e. to the behaviour every message had before. That fallback is
    /// unexercised rather than unreachable: an annotation only carries leading trivia
    /// when it is written apart from its note, and across the 80-book corpus and 219
    /// fixtures not one line begins with '@' (measured 2026-08-15).
    /// </remarks>
    private static string Written(SyntaxNode node, string name)
    {
        var source = node.ToFullString().Trim();
        return source.StartsWith('@') ? source : $"@{SourceSpelling(name)}";
    }

    /// <summary>
    /// Returns the closest known name that is a plausible TYPO of <paramref name="name"/>,
    /// or null when nothing is close enough to suggest.
    /// </summary>
    /// <remarks>
    /// "Close" is relative to the length of what was written (owner's decision 2026-09-28):
    /// the allowed edit distance is <see cref="AllowedTypoDistance"/> — none for a name of
    /// one or two letters (only a swapped pair, <c>@fs</c> → <c>@sf</c>), one for three to
    /// five letters, two from six letters up. With a flat "distance ≤ 2" every two-letter
    /// word was within reach of some two-letter dynamic: <c>@ho</c> answered
    /// "did you mean '@sf'?", which is noise, not a typo. A swap of two adjacent letters
    /// counts as one edit (<c>@tenuot</c> → <c>@tenuto</c>).
    /// </remarks>
    private static string? FindSuggestion(string name) => ClosestTypo(name, SuggestionCandidates);

    /// <summary>
    /// The candidate <paramref name="name"/> is a plausible TYPO of, by the rule
    /// <see cref="FindSuggestion"/> states (a length-scaled edit distance, a swapped pair one
    /// edit), or null — shared so every "did you mean" in the language measures closeness alike.
    /// </summary>
    internal static string? ClosestTypo(string name, IEnumerable<string> candidates)
    {
        var written = name.ToLowerInvariant();
        int allowed = AllowedTypoDistance(written.Length);
        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (var candidate in candidates)
        {
            var known = candidate.ToLowerInvariant();
            int d = allowed == 0
                ? (IsAdjacentSwap(written, known) ? 1 : int.MaxValue)
                : TypoDistance(written, known, allowed + 1);
            // d == 0 means the name IS this candidate — never suggest it back to
            // itself ("did you mean '@harmonic'?" for '@harmonic'); only real typos are useful.
            if (d >= 1 && d <= Math.Max(allowed, 1) && d < bestDistance)
            {
                bestDistance = d;
                best = candidate;
            }
        }
        return best;
    }

    /// <summary>How many edits a written name of <paramref name="length"/> characters may be
    /// from a known one and still read as its typo: a third of its length, at most two.
    /// Zero for one or two letters, where only a swapped pair is a typo.</summary>
    internal static int AllowedTypoDistance(int length) => Math.Min(2, length / 3);

    /// <summary>Whether <paramref name="a"/> is <paramref name="b"/> with exactly one pair of
    /// adjacent letters swapped.</summary>
    private static bool IsAdjacentSwap(string a, string b)
    {
        if (a.Length != b.Length)
            return false;
        int i = 0;
        while (i < a.Length && a[i] == b[i])
            i++;
        return i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i]
               && string.CompareOrdinal(a, i + 2, b, i + 2, a.Length - i - 2) == 0;
    }

    /// <summary>Bounded optimal-string-alignment distance — Levenshtein plus the swap of two
    /// adjacent letters as one edit (returns <paramref name="cap"/> when reaching it).</summary>
    private static int TypoDistance(string a, string b, int cap)
    {
        if (Math.Abs(a.Length - b.Length) >= cap)
            return cap;

        var prev2 = new int[b.Length + 1];
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
            prev[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            int rowMin = curr[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int d = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d = Math.Min(d, prev2[j - 2] + 1);
                curr[j] = d;
                rowMin = Math.Min(rowMin, d);
            }
            if (rowMin >= cap)
                return cap;
            (prev2, prev, curr) = (prev, curr, prev2);
        }
        return Math.Min(prev[b.Length], cap);
    }
}
