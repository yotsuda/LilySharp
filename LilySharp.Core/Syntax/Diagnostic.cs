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

namespace LilySharp.Core.Syntax;

/// <summary>
/// Severity of a diagnostic.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>Suppressed diagnostic — not surfaced to the user.</summary>
    Hidden,
    /// <summary>Informational message; no problem implied.</summary>
    Info,
    /// <summary>Warning — a potential problem that does not stop compilation.</summary>
    Warning,
    /// <summary>Error — a problem that prevents successful compilation.</summary>
    Error
}

/// <summary>
/// Another place in the source that one diagnostic is about — LSP's
/// <c>DiagnosticRelatedInformation</c>: the editor lists it under the diagnostic and each
/// entry jumps to its span.
/// </summary>
/// <param name="Span">Where it is.</param>
/// <param name="Message">What it is, in one line (e.g. <c>part 'oboe': 8 bars</c>).</param>
public readonly record struct DiagnosticRelated(TextSpan Span, string Message);

/// <summary>
/// Represents a diagnostic message (error, warning, etc.)
/// </summary>
public sealed class Diagnostic
{
    /// <summary>
    /// Initializes a new diagnostic with the given severity, source location, code, and message.
    /// </summary>
    public Diagnostic(DiagnosticSeverity severity, TextSpan span, string code, string message,
        IReadOnlyList<DiagnosticRelated>? related = null)
    {
        Severity = severity;
        Span = span;
        Code = code;
        Message = message;
        Related = related ?? [];
    }

    /// <summary>
    /// The other places this diagnostic is about — empty for most. One diagnostic that names
    /// several places (a section whose layers disagree in length) lists them here rather
    /// than being reported once per place.
    /// </summary>
    public IReadOnlyList<DiagnosticRelated> Related { get; }

    /// <summary>
    /// The severity of this diagnostic.
    /// </summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>
    /// The location in source.
    /// </summary>
    public TextSpan Span { get; }

    /// <summary>
    /// Diagnostic code (e.g., "LYS001").
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// The diagnostic message.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Returns a human-readable representation of this diagnostic.
    /// </summary>
    public override string ToString()
    {
        var severityStr = Severity switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Warning => "warning",
            DiagnosticSeverity.Info => "info",
            _ => "hidden"
        };
        return $"{severityStr} {Code}: {Message} at {Span}";
    }

    // Factory methods

    /// <summary>
    /// Creates an error diagnostic.
    /// </summary>
    public static Diagnostic Error(TextSpan span, string code, string message)
        => new(DiagnosticSeverity.Error, span, code, message);

    /// <summary>
    /// Creates a warning diagnostic.
    /// </summary>
    public static Diagnostic Warning(TextSpan span, string code, string message)
        => new(DiagnosticSeverity.Warning, span, code, message);

    /// <summary>
    /// Creates an informational diagnostic.
    /// </summary>
    public static Diagnostic Info(TextSpan span, string code, string message)
        => new(DiagnosticSeverity.Info, span, code, message);
}

/// <summary>
/// A collection of diagnostics.
/// </summary>
public sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _diagnostics = [];

    /// <summary>
    /// Adds a diagnostic to the bag.
    /// </summary>
    public void Add(Diagnostic diagnostic) => _diagnostics.Add(diagnostic);

    /// <summary>
    /// Adds a sequence of diagnostics to the bag.
    /// </summary>
    public void AddRange(IEnumerable<Diagnostic> diagnostics) => _diagnostics.AddRange(diagnostics);

    /// <summary>
    /// Adds an error diagnostic to the bag.
    /// </summary>
    public void Error(TextSpan span, string code, string message)
        => Add(Diagnostic.Error(span, code, message));

    /// <summary>
    /// Adds a warning diagnostic to the bag.
    /// </summary>
    public void Warning(TextSpan span, string code, string message)
        => Add(Diagnostic.Warning(span, code, message));

    /// <summary>
    /// Adds a warning that names other places too (see <see cref="Diagnostic.Related"/>).
    /// </summary>
    public void Warning(TextSpan span, string code, string message, IReadOnlyList<DiagnosticRelated> related)
        => Add(new Diagnostic(DiagnosticSeverity.Warning, span, code, message, related));

    /// <summary>
    /// Adds an informational diagnostic to the bag.
    /// </summary>
    public void Info(TextSpan span, string code, string message)
        => Add(Diagnostic.Info(span, code, message));

    /// <summary>
    /// Returns the diagnostics as a read-only list.
    /// </summary>
    public IReadOnlyList<Diagnostic> ToList() => _diagnostics;

    /// <summary>
    /// Gets a value indicating whether the bag contains any error diagnostics.
    /// </summary>
    public bool HasErrors => _diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// Gets the number of diagnostics in the bag.
    /// </summary>
    public int Count => _diagnostics.Count;

    /// <summary>
    /// Gets the error diagnostics in the bag.
    /// </summary>
    public IEnumerable<Diagnostic> Errors => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// Gets the warning diagnostics in the bag.
    /// </summary>
    public IEnumerable<Diagnostic> Warnings => _diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning);
}

/// <summary>
/// Standard diagnostic codes for LilySharp.
/// </summary>
/// <remarks>
/// <para>
/// ⚠️ RETIRED NUMBERS — never reused, and listed here rather than at eight scattered
/// deletion sites so the next author picking a number sees them all at once:
/// </para>
/// <para>
/// <c>LYS0001</c> UnexpectedToken · <c>LYS0005</c> InvalidNumber · <c>LYS0013</c> the
/// removed <c>version</c> directive · <c>LYS1002</c> DuplicateVariable · <c>LYS1003</c>
/// InvalidPitch · <c>LYS1006</c> UndefinedPhrase · <c>LYS1015</c> MultipleFormDeclarations
/// · <c>LYS2003</c> NoTimeSignature · <c>LYS2008</c> EmptyPlaceholderMeasure ·
/// <c>LYS2014</c> PercentBodyTooLong (2026-08-29: it named a picture Lily# invented — one
/// percent per repeated measure for a body of three or more whole measures — and once the
/// repetition became LilyPond's one slash over blank measures, it had nothing to warn
/// about) · <c>LYS8007</c> FontOneLinerRemoved ·
/// <c>LYS6009</c> LyricsAttachmentUnbound and <c>LYS6010</c> LyricsAttachmentWrongStaff
/// (both guarded the <c>with lyrics</c> clause and died with it, 2026-08-19: at top
/// level a bound row folds only onto the staff it sings, a row for another part is a
/// legal independent band, an unbound row is the lead-sheet row; the surviving refusal
/// is the group case, <see cref="GroupRowNotBoundToStaffAbove"/>) ·
/// <c>LYS0031</c> WithClauseRemoved — the clause removal's own migration error, retired
/// the same day it was born (2026-08-19, user decision, still before the first tag):
/// with every book already respelled, <c>with</c> stopped being a keyword at all (the
/// LYS8007 / <c>font</c> precedent below), so the old spelling reads as ordinary
/// tokens — a bare display name, then a row — and the error had nothing left to catch. ·
/// <c>LYS1010</c> VoltaRepeatBarlinePlacement and <c>LYS1011</c> VoltaBracketRequired
/// (2026-09-28, owner policy: no acceptance kept for old Lily# spellings): they refused the
/// old form endings <c>|: A [1. D] [2. O] :|</c> and the bracketless <c>:| 2. O</c> /
/// <c>|: A | 1. A1 :| 2. A2</c> but still built the ending, so both kept rendering. The
/// grammar no longer has either shape: the first ending closes a repeat's body (anything
/// but <c>:|</c> after it is <see cref="ExpectedToken"/>), and a bare <c>2.</c> is a
/// stray form item (<see cref="StrayItemToken"/>). Written by 0 of the 1,163 tracked and
/// Lab-corpus books when they were retired. ·
/// <c>LYS0032</c> NamelessChordsRemoved (2026-10-09, owner's decision, docs/anonymous-blocks-design.md):
/// an unnamed <c>chords { … }</c> is the file's default track now, placed by a bare
/// <c>chords</c> row — still a row the score writes, not the removed co-writing association. ·
/// <c>LYS0047</c> ShiftRetired, <c>LYS1047</c> RepeatPercentRemoved, <c>LYS0038</c>
/// ScoreNameQuoted, <c>LYS0042</c> RepeatedStaffSelectorAs and <c>LYS1022</c>
/// NavigationMarkIsBare (2026-11-30, owner's decision: no guiding errors for Lily#'s own
/// dropped spellings).
/// </para>
/// <para>
/// LYS8007 lived for one day. It refused the one-line <c>font "NAME"</c> and told the
/// writer the block to write instead — a migration path for a spelling that could not have
/// reached anyone, since Lily# has never been released. The keyword was renamed to
/// <c>fonts</c> the same day (user decision 2026-08-18) and <c>font</c> stopped being a
/// keyword at all, which made the code unreachable as well as unnecessary.
/// </para>
/// <para>
/// All but LYS0013 were retired together on 2026-08-16, when the question was first asked
/// of the SET rather than one code at a time: 96 declared, 89 named by a caller, seven
/// named by nobody — no symbol reference, no string-literal reference, no test, no doc.
/// A code nothing raises is a rule the language does not have; the two most telling were
/// LYS1015, which says a file holds one form (<c>test/multi-movement.lys</c> declares
/// three), and LYS1006, whose subject IS validated but folded into
/// <see cref="UndefinedVariable"/>'s message ("Undefined variable or phrase").
/// <c>DiagnosticCodeTests.CodesThatNothingEmits_DoNotGrow</c> is the machine that keeps
/// the list from refilling.
/// </para>
/// </remarks>
public static class DiagnosticCodes
{
    // Parser errors (LYS0xxx)

    /// <summary>Parser error: an expected token was missing.</summary>
    public const string ExpectedToken = "LYS0002";
    /// <summary>Parser error: a string literal was not terminated.</summary>
    public const string UnterminatedString = "LYS0003";
    /// <summary>A fenced text with no closing fence: it runs to the end of the file
    /// (docs/markdown-text-design.md).</summary>
    public const string UnterminatedFence = "LYS0043";
    /// <summary>Parser error: a comment was not terminated.</summary>
    public const string UnterminatedComment = "LYS0004";
    /// <summary>Parser error: a string literal holds an escape C# does not define (<c>"\p"</c>),
    /// or a <c>\u</c>/<c>\U</c>/<c>\x</c> without its hex digits — Lily#'s strings follow C#'s
    /// grammar (owner's decision 2026-09-30; <see cref="StringLiteral"/>).</summary>
    public const string InvalidEscape = "LYS0036";
    /// <summary>Parser error: LilyPond's <c>\repeat volta</c> spelling was written in the
    /// music. A Lily# repeat that changes the playing order lives in the form
    /// (<c>|: A [1. B] :| [2. C]</c>); the message points there. Kept as a code of its own
    /// because it guides a writer who knows LilyPond (GRAMMAR_AUDIT §1.1), not because the
    /// spelling was ever Lily#'s.</summary>
    public const string LilyPondRepeatVolta = "LYS0006";
    /// <summary>Parser error: a declaration written as an assignment (<c>name = { … }</c>);
    /// a Lily# declaration is a keyword, a name and braces (<c>phrase name { … }</c>).</summary>
    public const string AssignmentDeclaration = "LYS0007";
    /// <summary>Parser error: LilyPond's <c>&lt;&lt; … \\ … &gt;&gt;</c> polyphony was written; Lily#
    /// writes parallel voices as <c>voice { … } { … }</c>.</summary>
    public const string ParallelSyntaxRemoved = "LYS0008";
    /// <summary>Parser error: a LilyPond-style backslash command was used.</summary>
    public const string LilypondBackslashCommand = "LYS0009";
    /// <summary>Parser error: a voice block was nested where not allowed.</summary>
    public const string NestedVoiceBlock = "LYS0010";

    /// <summary>Parser error: the <c>voice</c> keyword was written again inside a span
    /// (<c>voice { … } voice { … }</c>). It opens the span ONCE; the other voices are
    /// further blocks (<c>voice { … } { … }</c>). It gets its own code because it
    /// still parses: a second <c>voice</c> opens a
    /// SECOND span, and two one-voice spans play in sequence rather than together — so
    /// without this the file holds different music and says nothing.</summary>
    public const string RepeatedVoiceKeyword = "LYS0019";

    /// <summary>Parser warning: a bare clef name (treble/bass/…) was used like a
    /// staff block at the top level (e.g. <c>treble { … }</c>), which the grammar
    /// silently drops. Points to the real grand-staff form.</summary>
    public const string ClefNameAsStaff = "LYS0011";

    /// <summary>Parser warning: a silent section reference carries a display label
    /// that is hidden by the <c>~</c> (e.g. <c>~B "alt"</c>). The label text is
    /// kept in the source but not shown; a nudge that it is currently hidden.</summary>
    public const string HiddenSectionLabel = "LYS0012";

    /// <summary>Parser warning: a key gave no mode (<c>key bes</c>). The mode is
    /// assumed to be <c>major</c>; write it explicitly (<c>key bes major</c>) to be
    /// clear. A warning, not an error, so the piece still renders.</summary>
    public const string KeyModeAssumedMajor = "LYS0014";

    /// <summary>Parse error: a duration written on a chord/arpeggio member
    /// (<c>&lt;c e g2&gt;</c>). Members share one duration, written after the
    /// closing bracket (<c>&lt;c e g&gt;2</c>, <c>&lt;&lt; c e g &gt;&gt;2</c>).
    /// The adjacency rule tells it apart from a scale degree: a GLUED number
    /// (<c>g2</c>) is a duration, a spaced one (<c>g 2</c>) is a degree.</summary>
    public const string DurationInsideChord = "LYS0015";

    /// <summary>Semantic error: a bare duration with nothing before it to
    /// repeat. Until 2026-08-19 EVERY spaced number in music was this error;
    /// now that <c>bes8 8 8</c> is the repeat spelling (GRAMMAR §BareDuration),
    /// the code survives for the one shape that still has no meaning — a
    /// repeat with no note, chord or slash before it.</summary>
    public const string DetachedDuration = "LYS0016";

    /// <summary>Parse error: a declaration name (part/section/phrase/…) starts with
    /// a digit. Numbers are already durations (<c>c4</c>) and scale degrees
    /// (<c>&lt;1 3 5&gt;</c>) in Lily#, so a name must start with a letter.</summary>
    public const string NameStartsWithDigit = "LYS0017";

    /// <summary>Parse error: a declaration name the lexer reads as MUSIC — <c>part a1</c>
    /// (the note a, a whole note), <c>part as1</c>, <c>voice s1</c> (a spacer rest),
    /// <c>phrase hc1</c> (a drum). A pitch, a rest, a drum name and <c>q</c> take a glued
    /// duration, so such a word cannot be a name. Said once a name, and the glued text is read
    /// as the name from there on (<c>Parser.AdoptNamesThatLexAsMusic</c>; grammar evaluation
    /// 4, 2026-11-14 — it was "Music cannot go at the top level" and a cascade).</summary>
    public const string NameReadsAsMusic = "LYS0045";

    /// <summary>Parse error: a meter of two denominators, <c>time 2/4+3/8</c>. A time signature
    /// has one; the message says the one-denominator spelling of the same bar
    /// (<c>time 7/8 (4+3)</c>, or <c>time 2+3/4</c> when the note value is the same), and the
    /// bars under it are measured as that bar (<c>Parser.ParseSecondDenominator</c>; grammar
    /// evaluation 4, 2026-11-14 — it was LYS0030 at the '+', LYS1004 and LYS0016).</summary>
    public const string MeterOfTwoDenominators = "LYS0046";
    /// <summary>Parser error: a drum steps chart (<c>steps { hh "x.x. x.x." }</c>,
    /// docs/drum-steps-design.md) that cannot be read — a step that is not one of
    /// <c>. x X g o f</c>, a beat of a length no beat splits into, rows of different bars or
    /// beats, a row that names no drum. The message names the row, the bar and the beat.</summary>
    public const string StepsPattern = "LYS0048";
    /// <summary>Parser warning: a step that means nothing on its row — <c>o</c> (open the
    /// hi-hat) on a row that is not <c>hh</c>. It is played as <c>x</c>.</summary>
    public const string StepsMeaningless = "LYS0049";
    /// <summary>Lexer error: a whole number too large to read (it does not fit a 32-bit
    /// integer). Until session 1433 (review 2026-12-21) such a number was read as its
    /// place's default — a duration of 4, a count of 1 — with nothing said.</summary>
    public const string NumberTooLarge = "LYS0050";

    /// <summary>Lexer error: an unexpected character was encountered.</summary>
    /// <remarks>
    /// ⚠️ Was LYS0014, which <see cref="KeyModeAssumedMajor"/> already held — this and the
    /// three above had been appended UNDER the LYS7xxx heading, where the next free number
    /// in this band is not in view. That is the whole mechanism of the collision, so they
    /// are back in the band they number. LYS0013 is retired — it, and the seven retired
    /// with it, are listed once on <see cref="DiagnosticCodes"/> itself.
    /// </remarks>
    public const string UnexpectedCharacter = "LYS0018";

    /// <summary>Parse error: MUSIC was written at the top level of a file (a note stream,
    /// a <c>{ … }</c> block, a grace/tuplet group, a <c>break</c>, or a phrase
    /// reference). A file is a set of DECLARATIONS; notes belong to a part, reached through
    /// a section. The top-level <c>clef</c>/<c>key</c>/<c>time</c>/<c>tempo</c> directives
    /// stay — with no music beside them they are unambiguously the file defaults, which is
    /// the point: the same spelling never means "default" or "change" depending on
    /// whether a note happens to precede it.</summary>
    /// <remarks>
    /// The headerless note stream was never a documented form — <c>GRAMMAR.md</c>'s
    /// <c>TopLevelItem</c> has never listed music and <c>GRAMMAR_FOR_LLM.md</c>'s "minimal
    /// document" is the four-line structured one — it was only ever a permissive parse.
    /// It also skipped measure validation, so a miscounted bar in such a file said nothing.
    /// </remarks>
    public const string TopLevelMusic = "LYS0020";

    /// <summary>Parse error: a decimal number appeared in a music stream, where the
    /// only number that means anything is a duration — and a duration is whole
    /// (<c>c4</c>, <c>c8</c>), lengthened by dots (<c>c4.</c>), never fractional.</summary>
    /// <remarks>
    /// This exists because the alternative was SILENCE. Before the lexer had a decimal
    /// literal, <c>c4.5</c> lexed as <c>c</c> + <c>4</c> + <c>.</c> + <c>5</c> and read as
    /// a dotted quarter followed by a stray <c>5</c> that the music loop dropped without
    /// a word — the file said one thing and rendered another. Now the whole <c>4.5</c> is
    /// one token, and one token can be pointed at.
    /// </remarks>
    public const string FractionalDuration = "LYS0021";

    /// <summary>Parse error: a decimal appeared in a <c>tempo</c> value run, which has
    /// no fractional position — a metronome mark is a whole number of beats per minute
    /// and a beat unit is a note value (<c>tempo 4. = 116</c>).</summary>
    /// <remarks>
    /// Its own code rather than <see cref="FractionalDuration"/>: the decimal is inside
    /// a tempo, and the reader needs to be told about the tempo. Before the lexer had a
    /// decimal literal, <c>tempo 4.5 = 116</c> read its beat unit as a 5.
    /// </remarks>
    public const string FractionalTempoValue = "LYS0022";

    /// <summary>Parse error: a '.' in a music stream that belongs to nothing — no rule
    /// claimed it, e.g. an augmentation dot with no number in front of it
    /// (<c>c4 g.</c>).</summary>
    /// <remarks>
    /// <para>
    /// The duration half: LILYPOND-REF <c>lily/parser.yy</c> — <c>steno_duration</c> is
    /// <c>UNSIGNED dots</c> or <c>DURATION_IDENTIFIER dots</c>, so a bare '.' cannot
    /// begin one. MEASURED on 2.26.0: <c>\new Staff { c'4 g'. a'4 }</c> fails with
    /// <c>syntax error, unexpected '.'</c> and the file is refused outright.
    /// </para>
    /// <para>
    /// This exists because the alternative was SILENCE — and worse silence than
    /// <see cref="FractionalDuration"/>'s. The lone dot reached no rule, so the music
    /// loop's skip recovery dropped it from the TREE: <c>c4 g. a4</c> spelled itself
    /// back out as <c>c4 ga4</c>, which is not the same music, and every node after
    /// the dot stood one character early (the shape HANDOFF §1 第168 ⑴ measured for
    /// <c>@staccato.up</c>). The dot is therefore KEPT, and only its meaning is
    /// refused. No book writes either form: measured over the 80-book corpus and 219
    /// fixtures, first by spelling every book back out of its tree and then by counting
    /// this diagnostic across all 1,443 .lys files on disk — the 23 that raise it are
    /// stale <c>scratch/</c> and <c>output/</c> artefacts with a dotted annotation argument,
    /// 12 of which the parser already refused for other reasons.
    /// </para>
    /// <para>
    /// ⚠️ Reading a bare dot as "inherit the number, add a dot" was considered and
    /// rejected: inheritance already carries the dots (<c>c4. g</c> is two dotted
    /// quarters, measured), so after a dotted note <c>g.</c> would have two readings —
    /// 4. and 4.. — with nothing to choose between them.
    /// </para>
    /// <para>
    /// ⚠️ The dots that DO belong to something never reach here: a placement qualifier
    /// (<c>@staccato.up</c>), a subito (<c>@p.subito</c>) and a duration's own dots (<c>c4.</c>) are all consumed by the rule that owns them.
    /// </para>
    /// </remarks>
    public const string UnclaimedDot = "LYS0023";

    /// <summary>Warning: part of a <c>drummap { }</c> entry is ignored — an unknown drum
    /// name, an unknown setting, or a value outside its range or vocabulary.</summary>
    /// <remarks>
    /// <para>
    /// One code for the whole block, like <see cref="UnknownAnnotation"/>: what varies is
    /// which part was dropped, and that belongs in the message and the span rather than in
    /// four codes a reader would have to tell apart.
    /// </para>
    /// <para>
    /// ⚠️ This exists because the alternative was SILENCE, and total silence: a drummap in
    /// which the drum name, the setting key, the range and the value word were ALL wrong
    /// rendered byte-for-byte as if the block were absent and reported "No errors found"
    /// (measured 2026-08-15, data-pos aside). Nothing accepted or refused changed when this
    /// was added — see <c>DrummapValidator</c>, whose remarks also record the two shapes it
    /// still cannot see and why.
    /// </para>
    /// </remarks>
    public const string DrummapEntryIgnored = "LYS0024";

    /// <summary>Parser error: a token in a PART HEADER that the header cannot place — not a
    /// property name, a <c>key</c>, an inner <c>section</c>, or a grob directive. The header
    /// loop used to drop such a token silently (<c>else Advance()</c>), which is how
    /// <c>part m { bass }</c> came to mean exactly <c>part m { }</c> — MEASURED byte-identical
    /// output and "No errors found" — and a bare clef word reads so much like a clef that the
    /// silence was the whole trap. Distinct from <see cref="UnknownSymbolCase"/> (a name in
    /// property POSITION that is not a known property) and from
    /// <see cref="PartPropertyMissingValue"/> (a known name with no value).</summary>
    public const string PartHeaderStrayToken = "LYS0025";

    /// <summary>Parser error: a part-header property with no value (<c>part m { clef }</c>).
    /// The value used to be consumed unconditionally, so the property ate the closing brace
    /// and everything below was parsed INSIDE the part — surfacing as a complaint about a
    /// line far away (<c>Undefined variable or phrase: 'm'</c>), or, with another part after
    /// it, as <c>Unknown clef '}'</c>: the brace itself reported as a clef name. A value is
    /// no longer taken from a brace or from end-of-file.</summary>
    public const string PartPropertyMissingValue = "LYS0026";

    /// <summary>Parser error: a <c>\N</c> tab string number standing in the music sequence
    /// instead of on a note.</summary>
    /// <remarks>
    /// <para>
    /// A string number is a post-event: it names the string the note before it is played
    /// on. One that reaches the sequence belongs to nothing, and the music-item loop used
    /// to drop it — which on a tab staff is the worst kind of silence, because the page
    /// still shows a fret. The automatic chooser simply answers instead, and its answer is
    /// a real fret on a real string, so nothing looks wrong: <c>c( g')\2</c> printed the
    /// first string open where LilyPond prints the fifth fret of the second (measured on
    /// 2.26.0, 2026-08-16, on the twin of the reader's own file).
    /// </para>
    /// <para>
    /// ⚠️ That spelling is no longer a stray — a post-event may follow the note's slur, tie
    /// and beam marks, which is what LilyPond's unordered <c>post_events</c> means and what
    /// <c>Parser.IsPostEventStart</c> now says. This code is the net UNDER that fix: it
    /// catches a string number written where no note precedes it at all, and any shape that
    /// slips past the ordering rule next time.
    /// </para>
    /// <para>
    /// ⚠️ The token is KEPT in the tree (like <see cref="UnclaimedDot"/>): dropping it would
    /// move every following node one character early and break the round trip.
    /// </para>
    /// </remarks>
    public const string StrayStringNumber = "LYS0027";

    /// <summary>Warning: a <c>using "file.lys"</c> naming a file that cannot be read, or
    /// naming nothing at all (<c>using ""</c>). The directive contributes no text.</summary>
    /// <remarks>
    /// <para>
    /// This was the last spelling in the grammar that names something which may not exist
    /// and reported NOTHING when it did not. Measured 2026-08-16: a book whose only
    /// difference from its twin was <c>using "meta.lys"</c> misspelt as <c>using
    /// "metaa.lys"</c> passed <c>lysc check</c> as <c>No errors found.</c>, and its SVG —
    /// with <c>data-pos</c> masked, since the line's own length shifts those — was
    /// CHARACTER-IDENTICAL to the same book with the <c>using</c> line deleted. The title
    /// and tempo the included file carried were simply absent.
    /// </para>
    /// <para>
    /// ⚠️ The two halves of the failure are not equally visible, which is why the silent
    /// half needed a name. When the missing file declared something the score REFERENCES,
    /// the reader does get errors — but they point at the wrong lines: the misspelt include
    /// produced <c>Undefined section: 'A'</c> and <c>Undefined part: 'shared'</c> against
    /// the two lines that were CORRECT, and said nothing about the one line that was wrong.
    /// When it declared only unreferenced things (a title, a tempo, an override), there was
    /// no diagnostic at all.
    /// </para>
    /// <para>
    /// ⚠️ A WARNING, not an error, deliberately: <see cref="Parser.UsingExpander"/> declares
    /// that "a missing using never aborts the render", and the LSP preview resolves includes
    /// from disk on every keystroke — a sibling that is momentarily unsaved or not yet
    /// created must not blank the preview. The warning removes the silence without touching
    /// that contract, and <c>UsingTests.MissingFile_IsSkipped</c> stays green.
    /// </para>
    /// <para>
    /// ⚠️ A <c>using</c> whose file was ALREADY included (the diamond / cycle cases) is not
    /// this: it resolved, it is simply deduplicated, and it must stay quiet.
    /// </para>
    /// </remarks>
    public const string UsingFileUnreadable = "LYS0028";

    /// <summary>Parser error: a <c>using "file.lys"</c> written anywhere but the top level —
    /// inside a section, a score, a form, a part header or a music block. It includes a whole
    /// FILE, so only the file level can hold one; nested, it can never do anything.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ The silence was only half of it, and the louder half was the one nobody looked at.
    /// The tokens were consumed with a bare <c>Advance()</c>, which drops their WIDTH from the
    /// green tree — and a node's position is the running sum of the green widths before it, so
    /// EVERY source position after the directive slid left by the length of what was dropped.
    /// Measured 2026-08-16 on <c>section A { using "n.lys" &lt;notes&gt; }</c>: the tree spelled
    /// itself back 16 characters short, every <c>data-pos</c> in the SVG pointed 16 characters
    /// early (52/55/57/59/61 — the offsets the same book has with the line DELETED — against
    /// notes truly at 68/71/73/75/77), and <c>check --pitches</c> named the <c>using</c> line
    /// itself as the music, reporting <c>g</c>, <c>n</c>, <c>lys</c>, <c>s</c> where the file
    /// says <c>c d e f</c>. That report is the instrument RULES §5.3 判定法⑶ tells every
    /// session to run over a synthesized book before filing anything.
    /// </para>
    /// <para>
    /// ⚠️ FIVE spellings, and the one that already spoke was assumed to be fine. A part header
    /// reported <see cref="PartHeaderStrayToken"/> — and dropped the width anyway, so the noisy
    /// case corrupted positions exactly like the four silent ones (section body 16, score body
    /// 14, form body 14, part header 14, music block 14). Reporting and keeping are different
    /// repairs; this code does both, and folds the part header's cascading second error (about
    /// the quoted path) into one message.
    /// </para>
    /// <para>
    /// ⚠️ An ERROR, not a warning like <see cref="UsingFileUnreadable"/>. That one is a warning
    /// because the skip is DECLARED design (<c>UsingExpander</c>: "a missing using never aborts
    /// the render", pinned by <c>UsingTests.MissingFile_IsSkipped</c>) — a file that is briefly
    /// unsaved must not blank the preview. No such contract covers a misplaced one: no state of
    /// the file system can make it mean anything.
    /// </para>
    /// <para>
    /// ⚠️ <c>UsingExpander.HasUsings</c> still reads the ROOT'S CHILDREN ONLY, and must: it is
    /// asked on every keystroke, and the directives it looks for are the ones
    /// <c>UsingExpander.FindUsings</c> resolves — also root children. A nested directive now
    /// exists as a node but is never expanded, which is what this error says. The invariant
    /// that keeps the cheap spelling honest is stated as a test:
    /// <c>UsingTests.EveryUsingHasUsingsSkips_IsReported</c>.
    /// </para>
    /// </remarks>
    public const string UsingMustBeTopLevel = "LYS0029";

    /// <summary>Parser error: a token that the container it stands in has no item rule for —
    /// something written directly inside a <c>section</c> body, a <c>form</c> body, a
    /// <c>score</c> body or a music block that is none of the things that container holds.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ Until 2026-08-16 all four containers consumed such a token with a bare
    /// <c>Advance()</c> and said NOTHING. Measured on four probe books that differ from a
    /// control only by an inserted <c>"oops"</c> (7 characters): <c>lysc check</c> answered
    /// <c>No errors found.</c> for every one, and all five SVGs — <c>data-pos</c> INCLUDED —
    /// were byte-identical to the control. That equality is the defect stated twice: the
    /// token contributed nothing, and every source offset after it pointed 7 characters
    /// early, at the offsets the book has with the token DELETED.
    /// </para>
    /// <para>
    /// ⚠️ The width is the half that reaches a reader who never mistypes. A node's position
    /// is the running sum of the green widths before it, so a dropped token slides
    /// <c>data-pos</c>, the LSP's jump targets, <c>check --pitches</c>' line numbers and the
    /// editor's write-back. It also corrupts OTHER diagnostics: measured on
    /// <c>form { A section B }</c>, the (correct) <c>Undefined section: 'B'</c> was
    /// reported at column 15 — on the dropped <c>section</c> keyword — where <c>B</c> stands
    /// at column 23.
    /// </para>
    /// <para>
    /// ⚠️ Reported AND kept, like <see cref="UnclaimedDot"/>,
    /// <see cref="StrayStringNumber"/> and <see cref="ChordBlockBadMember"/>: the token
    /// stands in the item list contributing its width and nothing else. Every consumer of
    /// these item lists selects POSITIVELY by node type (counted 2026-08-16 across the 35
    /// files that name the three declaration nodes), and all three containers already hold
    /// token children — the keyword, the name and the braces — so one more token child is
    /// structurally indistinguishable from what they already skip.
    /// </para>
    /// <para>
    /// ⚠️ An ERROR, not a warning (user decision, 2026-08-16), on the same ground as
    /// <see cref="UsingMustBeTopLevel"/>: <see cref="UsingFileUnreadable"/> is a warning
    /// because its silence was DECLARED design and pinned by a test, and no such contract
    /// covers a token that no rule of the language can place.
    /// </para>
    /// </remarks>
    public const string StrayItemToken = "LYS0030";

    /// <summary>Syntax error: a <c>~</c> between <c>section</c> and the name
    /// (<c>section ~A { … }</c>). A section's rehearsal label is hidden at a form reference,
    /// <c>form { ~A }</c>; the declaration takes no tilde.</summary>
    /// <remarks>
    /// <para>
    /// <c>form { ~A }</c> is the analogy that makes <c>section ~A</c> look writable, so
    /// a writer reaches for it — and without this the parser's
    /// answer is "expected a name, found '~'", which is true and says nothing about where the
    /// tilde goes. Reported and KEPT (like <see cref="StrayItemToken"/>): the name after it
    /// parses and every later offset stays true.
    /// </para>
    /// <para>
    /// Why the declaration takes none (owner's decision 2026-09-24): in by-part grouping the
    /// one property would have one home per part (<c>part p1 { section ~A }</c> beside
    /// <c>part p2 { section A }</c>), and a form line could not be read without the
    /// declarations.
    /// </para>
    /// </remarks>
    public const string SectionDeclarationTilde = "LYS0033";

    /// <summary>Warning: the note value after a tempo's feel word is neither 8 nor 16
    /// (<c>tempo 120 swing 4</c>). Only eighths (the bare word's meaning) and sixteenths are
    /// swung; the equation is drawn for the nearer of the two (sixteenths from 16 up,
    /// eighths below), and <c>swing 0</c> draws none.</summary>
    /// <remarks>Before this the number was taken without a word and drawn as eighths or
    /// sixteenths whatever it said (reported 2026-09-26).</remarks>
    public const string UnsupportedSwingValue = "LYS0034";

    /// <summary>Warning: a tempo's <c>bare</c> that leaves nothing on the page or hides nothing —
    /// <c>tempo 4 = 92 bare</c> (the count is hidden and there are no words: the tempo sounds and
    /// prints nothing) or <c>tempo "Tempo I" bare</c> (no count to hide). The message says what to
    /// write. Owner's decision 2026-11-12, grammar evaluation 2.</summary>
    public const string TempoBareHidesNothing = "LYS0044";

    /// <summary>Error: octave marks after a chord-from-a-shape's <c>)</c> — <c>diagram(C x32013)'</c>.
    /// The item's notes are where the strings are (owner's decision 2026-09-28: absolute, never
    /// moved by marks, the relative frame or <c>octave absolute</c>); the marks are ignored and
    /// the message names the fix (another shape, higher up the neck).</summary>
    public const string ShapeChordOctaveMarks = "LYS0035";

    /// <summary>Parser error: an ending's passes written with the printed points —
    /// <c>[1.3. B]</c>, where the spelling is <c>[1,3. B]</c> (a list) or <c>[1-3. B]</c> (a
    /// range). The lexer reads <c>1.3</c> as one decimal number, so without this report the
    /// ending drew a cascade of "Expected" errors that never named the separator.</summary>
    public const string VoltaPassesWithPoints = "LYS0037";

    /// <summary>Parser error: a label on a section inside a part or a lyrics / chords track —
    /// <c>part p1 { section A2 "A'" { … } }</c>. A section's label is declared once, on the
    /// top-level section (<c>section A2 "A'" { }</c>, a body that may be empty), or written at
    /// a form reference (<c>form { A2 "A'" }</c>): every part plays the same section, so a
    /// label per part would be one property with as many homes as parts (the reason the
    /// declaration's <c>~</c> went, <see cref="SectionDeclarationTilde"/>). The token is kept
    /// for its width and means nothing (owner's decision 2026-10-09).</summary>
    public const string SectionLabelInsidePart = "LYS0039";

    /// <summary>Parser error: music written straight into a <c>drums { }</c> chart —
    /// <c>drums { hh8 hh … }</c>. A chart holds LINES, each a phrase name or a <c>{ … }</c>
    /// block (owner's design 2026-10-11); the stray item is kept as a line of its own so it
    /// still sounds and the source keeps its width.</summary>
    public const string DrumsLineNotALine = "LYS0040";

    /// <summary>Error: a beat grouping after a meter whose terms do not add up to its numerator
    /// (<c>time 7/8 (2+3)</c>), or one written after an additive numerator, which groups the
    /// beats itself (<c>time 3+2+2/8 (2+2+3)</c>). Owner's decision 2026-10-12.</summary>
    public const string BeatGroupingMismatch = "LYS0041";

    // Semantic errors (LYS1xxx)

    /// <summary>Semantic error: reference to an undefined variable.</summary>
    public const string UndefinedVariable = "LYS1001";
    /// <summary>Semantic error: an invalid duration was specified.</summary>
    public const string InvalidDuration = "LYS1004";
    /// <summary>Semantic error: reference to an undefined section.</summary>
    public const string UndefinedSection = "LYS1005";
    /// <summary>Semantic error: a phrase/variable reference cycle — a phrase references
    /// itself, directly or through a chain (x -> y -> x, or x -> y -> z -> x). It can
    /// never expand to a finite piece, so it is reported rather than silently truncated.</summary>
    public const string PhraseReferenceCycle = "LYS1027";
    /// <summary>Syntax error: a <c>chords { … }</c> body holds something that is neither a
    /// chord entry nor a barline — most often a chord symbol written the way it PRINTS
    /// (<c>C</c>), where a root is written lowercase (GRAMMAR §ChordEntry: <c>c</c>=C).</summary>
    /// <remarks>
    /// ⚠️ Reported at all only since 2026-08-11. The token used to be skipped in silence,
    /// which also dropped its WIDTH, shifting every source offset after it — see
    /// Parser.Sections.SkipStrayChordToken for what that cost.
    /// </remarks>
    public const string ChordBlockBadMember = "LYS1028";

    /// <summary>Semantic error: reference to an undefined part.</summary>
    public const string UndefinedPart = "LYS1007";
    /// <summary>Semantic error: an unknown annotation was used.</summary>
    public const string UnknownAnnotation = "LYS1008";
    /// <summary>Semantic error: a rehearsal mark label was not quoted
    /// (<c>@mark(A)</c> instead of <c>@mark("A")</c>).</summary>
    public const string MarkLabelNotQuoted = "LYS1009";
    /// <summary>Semantic error: a second unnamed <c>form</c> — the unnamed one is the file's
    /// default, so there is one (2026-10-09; until then every form had to be named).</summary>
    public const string UnnamedForm = "LYS1016";
    /// <summary>Semantic error: two forms share the same name.</summary>
    public const string DuplicateFormName = "LYS1017";
    /// <summary>Semantic error: a score's <c>form NAME</c> names no top-level form, a score
    /// writes more than one <c>form</c>, or writes <c>form NAME { … }</c> (a score's own form
    /// is unnamed).</summary>
    public const string UnknownFormReference = "LYS1018";
    // LYS1010 (VoltaRepeatBarlinePlacement) and LYS1011 (VoltaBracketRequired) are
    // RETIRED — see the class remarks' retired-numbers list.

    /// <summary>Syntax error: a form repeat run names no section — <c>|: [1. X] :| [2. Y]</c>
    /// (nothing before the first ending), <c>|: :|</c>, or an empty run between a <c>|:</c>
    /// and a <c>:|:</c>. The body is what every pass plays; a run without one repeats
    /// nothing. Reported at the run's opening bar (<c>|:</c> or <c>:|:</c>).</summary>
    /// <remarks>
    /// Until 2026-09-28 all three compiled in silence (the empty form got LYS6007 only because
    /// the whole form was empty). Written by one Lab book (<c>ベースタブLy/repeat.lys</c>,
    /// <c>|: [1. B] :| [2. C D]</c>) and no tracked book.
    /// </remarks>
    public const string EmptyRepeatBody = "LYS1041";

    /// <summary>Error: a form repeat with endings writes a play count — <c>|: A [1. B] :|*3 [2. C]</c>.
    /// The endings' numbers say which passes there are; a count beside them says it twice, and
    /// where the two disagree the page shows one reading and plays another. Write every pass
    /// as a number instead (<c>[1-2. B] :| [3. C]</c>). Reported at the <c>*N</c>.</summary>
    /// <remarks>
    /// Owner's decision 2026-09-30 (HANDOFF §1.1 第710): until then the count won and a pass no
    /// ending named replayed the LAST ending — <c>[1. B] :|*3 [2. C]</c> printed "1." "2." and
    /// played A B A C A C, a C followed by a return no bar line shows — while LilyPond reads the
    /// same shape as "1. 2." "3.", A B A B A C. A repeat WITHOUT endings keeps <c>:|*N</c>: there
    /// is no number to write the count on. Written by no book of the owner's corpus.
    /// </remarks>
    public const string RepeatCountWithEndings = "LYS1042";

    /// <summary>Error: a pass of a form repeat is named by no ending, or by two —
    /// <c>|: A [1. B] :| [3. C]</c> (pass 2), <c>|: A [1-2. B] :| [2. C]</c> (pass 2 twice).
    /// Each pass from 1 to the highest number plays exactly one ending. Reported at the ending
    /// after the gap, or at the second one naming the pass.</summary>
    /// <remarks>Owner's decision 2026-09-30, with <see cref="RepeatCountWithEndings"/>: a pass
    /// the numbers leave out, or name twice, has no reading the page can show.</remarks>
    public const string EndingPassNotNamedOnce = "LYS1043";

    /// <summary>Warning: a <c>tab X Y</c> item whose first word names a PART of this file and
    /// is also a tuning word — <c>tab bass click</c> beside <c>part bass</c>. The part wins
    /// (<see cref="TabRenderSyntax.PartToken"/>): the item is part X's tab, and Y a part played
    /// to MIDI only. Reported at X, naming the tuning's synonym (<c>tab bass4 click</c>) for a
    /// writer who meant the tuning.</summary>
    /// <remarks>Owner's decision 2026-10-03, after a big-band book whose bass tab silently drew
    /// the click track's notes and nothing said so (session 762). A book with no part named X
    /// keeps the tuning reading and never sees this.</remarks>
    public const string TabPartNameIsAlsoATuning = "LYS1044";

    /// <summary>Warning: two top-level declarations of one section give it different labels
    /// (<c>section A "Verse" { key g major }</c> and <c>section A "Chorus" { }</c>). The FIRST
    /// one's label is the section's; the warning sits on the later one.</summary>
    public const string SectionLabelConflict = "LYS1045";

    /// <summary>Warning: a <c>staff X Y</c> / <c>ossia X Y</c> item whose first word names a PART
    /// of this file and is also a clef word — <c>staff bass click</c> beside <c>part bass</c>.
    /// The part wins (<c>StaffTargets</c>, the reading <see cref="TabPartNameIsAlsoATuning"/>
    /// gave the tab item): the item is part X's staff, and Y a part played to MIDI only.
    /// Reported at X, saying how to write either meaning plainly.</summary>
    /// <remarks>2026-10-09: until then the clef reading won in silence — part X was not drawn,
    /// part Y was drawn on X's clef, and Y stopped being MIDI-only. A book with no part named X
    /// keeps the clef reading and never sees this.</remarks>
    public const string StaffPartNameIsAlsoAClef = "LYS1046";

    /// <summary>Error: a percent mark (<c>%</c>, <c>%N</c>) that repeats nothing — not written
    /// alone between bar lines, fewer than N written bars before it, right after marks of
    /// another length, or a count that is no number of bars. It is read as N empty bars.</summary>
    public const string PercentMarkUngrouped = "LYS1048";

    /// <summary>Error: a bar a percent mark repeats is not a whole bar of the meter (a pickup, a
    /// short or a long bar). A mark is whole bars — the sign stands for them, and the
    /// repetition is as long as they are.</summary>
    public const string PercentBodyNotWholeBars = "LYS1049";

    /// <summary>Parse error: a <c>{ … }</c> written in the music with no <c>%</c> after it. Braces
    /// there are a beat repeat's figure, repeated by the marks after it
    /// (<c>{ c16 d e f } % %</c>). The block is read as its music once.</summary>
    /// <remarks>Owner's decision 2026-11-19 (Calamo's request 27): the beat repeat, gone since
    /// 2026-10-14, is written where it is drawn — the figure, then a mark a repetition.</remarks>
    public const string BeatRepeatMisspelled = "LYS1074";

    /// <summary>Semantic error: a <c>pass N { … }</c> that names no pass (<c>pass 0</c>) or one
    /// pass twice (<c>pass 2 2</c>). A pass is counted from 1; the region sounds on the passes
    /// that are passes (docs/eval4-features-design.md §3).</summary>
    public const string PassNumberInvalid = "LYS1075";

    /// <summary>Semantic error: a <c>pass N { … }</c> written inside another. The inner one's
    /// passes are not read: its notes sound on the outer region's.</summary>
    public const string PassInsidePass = "LYS1076";

    /// <summary>Semantic warning: a <c>pass N { … }</c> none of whose notes is ever played — the
    /// music never makes any of its passes there (a <c>pass 2</c> outside a repeat, a
    /// <c>pass 3</c> in a repeat played twice). Read off the MIDI as it plays
    /// (<c>MidiExporter.SilentPassRegions</c>).</summary>
    public const string PassNeverPlayed = "LYS1077";

    /// <summary>Semantic warning: an instrument change in a part that writes a short name
    /// (<c>part fl "Flute" "Fl."</c>) writes none — the later systems from the change print no
    /// name for the staff, rather than the instrument the player has put down. The fix writes
    /// the names: <c>instrument piccolo "Piccolo" "Picc."</c>.</summary>
    public const string InstrumentChangeHasNoShortName = "LYS1078";

    /// <summary>Warning: a part's <c>octave N</c> below the default 3 under an <c>instrument</c> preset,
    /// where the part already sounds an octave or more below the page — <c>instrument bass
    /// octave 2</c>: a bare <c>c</c> is written C2 and sounds C1. The octave is the WRITTEN
    /// register; the preset's transposition moves the sound, so writing the octave down as well
    /// lowers the part twice. Reported at the octave's number, naming both pitches.</summary>
    /// <remarks>Owner's request 2026-10-24, after asking whether <c>octave</c> and
    /// <c>transposition</c> together lower a part two octaves (they do when the octave is
    /// written as if it were the sound).</remarks>
    public const string OctaveBelowTransposingPreset = "LYS1050";

    /// <summary>Warning: a part's <c>tuning</c> of another family than its <c>instrument</c>
    /// preset's strings — <c>instrument ukulele tuning guitar</c>. The tuning wins (the tab and
    /// the chord diagrams fret on it), which is right for an override within the family
    /// (<c>instrument guitar tuning guitarDropD</c>) and most often a slip across families.
    /// Reported at the tuning word, naming both sets of strings.</summary>
    /// <remarks>Owner's request 2026-10-24. The families are <see cref="Tablature.Tunings.Family"/>'s.</remarks>
    public const string TuningOfAnotherInstrument = "LYS1051";

    /// <summary>Warning: a note the part's <c>instrument</c> preset cannot sound — its SOUNDING
    /// pitch below or above the instrument's range (<see cref="Svg.Model.InstrumentDefaults.SoundingRange"/>).
    /// Reported at the note, once per note, naming the pitch and the range.</summary>
    /// <remarks>Owner's request 2026-10-25: "instrument に指定した楽器で弾けない音高の音符に警告を出して".
    /// Read off the notes the MIDI export plays, so transpositions, repeats and phrases count.</remarks>
    public const string NoteOutsideInstrumentRange = "LYS1052";

    /// <summary>Warning: a chord a fretted part's player cannot finger — no string for each of its
    /// notes within a hand's reach — named with a voicing of the same notes that can be held, as a
    /// chord diagram writes it (owner's request 2026-10-30; <c>Semantics.ChordFingeringValidator</c>).</summary>
    public const string ChordNotFingerable = "LYS1055";

    /// <summary>Error: the top-level <c>capo N</c> line (<c>Semantics.CapoDirective</c>; owner's
    /// grammar 2026-10-31) takes one fret, 1 to 11 — nothing after the word, a word, a fret of 0 or
    /// above 11, or a second value is refused, and the capo stays unset. A second <c>capo</c> line
    /// is LYS4005 (the last one wins).</summary>
    public const string CapoDirectiveBadValue = "LYS1058";

    /// <summary>Error: <c>chordShapes</c> written without its block — the file's chord-shape
    /// table is <c>chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }</c> (owner's grammar
    /// 2026-10-31). Mirrors <see cref="LayoutNeedsABlock"/>. What is wrong INSIDE the table is
    /// LYS1038 / LYS1039 for an entry and <see cref="ChordShapesTableBroken"/> for the table.</summary>
    public const string ChordShapesNeedsABlock = "LYS1059";

    /// <summary>Error: a <c>chordShapes { }</c> table refused as a whole — a stray brace, a
    /// <c>section</c> with no name or block, a section inside a section, a token after the
    /// closer (<c>Semantics.ChordShapesDirective</c>); the table then lists nothing. Also the
    /// warning of a chord listed twice in one scope and of a section no declaration names.</summary>
    public const string ChordShapesTableBroken = "LYS1060";

    // (LYS1061, the old `chordDiagrams` spelling named and rewritten, lived for the hours of
    // 2026-10-31 it took the owner to decide against it: no backward compatibility, and no
    // machinery for it. The number is not reused.)

    /// <summary>Warning: a chord's name asked of a shape in two words — a bare <c>@chord</c> beside
    /// an <c>@diagram(x32010)</c>, whose name and diagram are drawn apart — named with the one word
    /// that says it: <c>@chord(C x32010)</c> over the note, <c>chord(x32010)</c> in its place
    /// (owner's decisions 2026-10-31, docs/chord-syntax-design.md). Still drawn as before. Not on a
    /// <c>&lt;…&gt;</c> chord, whose bare <c>@chord</c> names its notes.</summary>
    public const string ChordNameOfAShape = "LYS1056";

    /// <summary>Warning: an <c>@diagram(SHAPE)</c> on a <c>&lt;…&gt;</c> chord of a fretted part whose
    /// shape does not sound the chord's notes — a diagram left behind when the notes were edited.
    /// A shift of every note alike (a capo, a transposing part) is not one. The quick fix writes the
    /// chord's own shape, the one a bare <c>@diagram</c> draws (owner's decision 2026-10-31;
    /// <c>Semantics.ChordFingeringValidator</c>).</summary>
    public const string DiagramNotTheChord = "LYS1057";

    /// <summary><c>cb</c> in a book with no drum in it: the cowbell, a drum name read as a drum
    /// note in ANY part, drawn with a cross on a treble staff and passing in silence where
    /// C flat was meant (found 2026-11-02, the sibling <c>ab4</c> being an error). Its quick fix
    /// writes <c>ces</c>.</summary>
    public const string CowbellWithNoDrumPart = "LYS1062";

    /// <summary>Two notes of a chord written on one string, each playable there: `s1 f0` and
    /// `s1 f15` were drawn on one line of the tab, which no hand can play and which passed in
    /// silence (found 2026-11-02; `&lt;e' g'&gt;4\1` numbers every member alike).</summary>
    public const string TabChordNotesOnOneString = "LYS1063";

    /// <summary>One pitch twice in a <c>&lt;…&gt;</c> chord, which sounds as one: dragging a triad's
    /// note onto another makes <c>&lt;b' a, b&gt;</c>, where the marks hide it (owner's decision
    /// 2026-11-03; <c>Semantics.ChordUnisonValidator</c>).</summary>
    public const string ChordSamePitchTwice = "LYS1064";

    /// <summary>A <c>time</c> or <c>partial</c> in a tuplet's body: write it before the tuplet
    /// (owner's decision 2026-11-05; <c>Semantics.TupletMeterValidator</c>).</summary>
    public const string MeterInTuplet = "LYS1065";

    /// <summary>A <c>voice { } { }</c> in a tuplet's body: write a tuplet inside each voice
    /// (owner's decision 2026-11-05; <c>Semantics.TupletVoiceValidator</c>).</summary>
    public const string VoiceInTuplet = "LYS1066";

    /// <summary>A second <c>@figuredBass</c> on one note: the figures of a bass note are one
    /// group, and a change of figure over a held bass is one annotation with a comma between
    /// the groups, <c>a2@figuredBass(4, 3)</c>
    /// (grammar evaluation 3, 2026-11-13; <c>Semantics.AnnotationNameValidator</c>).</summary>
    public const string SecondFigureGroupOnANote = "LYS1067";

    /// <summary>The comma form of <c>@figuredBass</c> (<c>(4, 3)</c>: the note's length in equal
    /// parts, one figure group each) on a grace note, which has no length to divide
    /// (owner-approved 2026-11-13, grammar evaluation 3; <c>Semantics.AnnotationNameValidator</c>).
    /// The first group is drawn.</summary>
    public const string DividedFiguresOnAGraceNote = "LYS1068";

    /// <summary>A <c>break</c> / <c>noBreak</c> / <c>pageBreak</c> / <c>noPageBreak</c> written
    /// INSIDE a bar of a <c>chords</c> track, with chords on both sides of it
    /// (<c>C break F |</c>). A chords track takes the four words at a bar line only (owner's
    /// decision 2026-11-13): the bar-splitting break is a part's music's, where the notes say
    /// what may be cut. The word is kept in the tree and breaks nothing.</summary>
    public const string ChordsBreakInsideBar = "LYS1069";

    /// <summary>A <c>time</c>, a <c>tempo</c> or a <c>key</c> stands after a chord, a rest or a <c>.</c> of its bar
    /// in a chords track (<c>C time 2/4 F |</c>). A row writes either at a bar's head only (Orecchiante's request 13,
    /// owner's decision 2026-11-16): the bar it opens is a bar of that meter. Kept in the tree, read
    /// by nobody.</summary>
    public const string ChordsTimeInsideBar = "LYS1073";

    /// <summary>Two parts (or a part and a chords row) write DIFFERENT repeat signs on the same
    /// bar line of a section — <c>|:</c> in one and <c>:|</c> in the other, or <c>:|*2</c> and
    /// <c>:|*3</c>. A repeat is the score's (docs/inline-repeat-design.md §3.2): a part that
    /// writes a plain <c>|</c> there follows the sign another writes, but two signs that
    /// disagree leave no reading (owner's decision 2026-11-14). The same of two parts' endings
    /// opening on one bar line (other passes, or another length) and of two parts' different
    /// navigation marks on one (session 1251).</summary>
    public const string RepeatSignsDisagree = "LYS1070";

    /// <summary>Error: a volta ending or a navigation mark written INSIDE a bar of a section's
    /// music — <c>g a [1. b c :|</c>, <c>d2 segno e2</c>. A sign stands on a bar line
    /// (docs/inline-repeat-design.md §3.5, §3.6); the bar it cuts is written with a line there
    /// and read as one bar (<c>Semantics.SignCutBars</c>).</summary>
    public const string SignInsideABar = "LYS1071";

    /// <summary>Error: a <c>|:</c> written in a section's music opens a repeat while the
    /// <c>|:</c> before it — the music's or the form's, in this section or an earlier one — is
    /// still open. Repeats do not nest (docs/inline-repeat-design.md §3.3); read on the score's
    /// sign column, per form.</summary>
    public const string NestedRepeat = "LYS1072";

    /// <summary>Warning: the verses of a lyric section do not fit the repeat its section's music
    /// writes (docs/inline-repeat-design.md §6, owner's rules 2026-11-14) — a pass no verse
    /// names (it sings the last verse written), a verse for a pass the repeat does not have (it
    /// is printed and not sung), or a pass two verses name (the first is sung). A warning: the
    /// book plays as the sentence says, and each has a quick fix.</summary>
    public const string VerseAgainstRepeat = "LYS4080";
    /// <summary>Warning: a numeric <c>transpose</c>'s <c>sharp</c> / <c>flat</c> changes nothing — the
    /// key it lands in has no twin (<c>Semantics.TransposeValueValidator</c>, 2026-11-16).</summary>
    public const string TransposeSpellingUnused = "LYS4081";
    /// <summary>Information: a chord still undecided — an <c>@or</c> on a chords-row symbol, with its
    /// candidates (<c>Semantics.OrAnnotation</c>; Orecchiante request 17, owner's decisions 2026-11-17).
    /// Information, as a <see cref="TodoMark"/> is: F8 and the Problems list reach every chord left
    /// to decide.</summary>
    public const string OrMark = "LYS4082";
    /// <summary>Warning: an <c>@or</c> whose arguments are not chord symbols, or that stands where no
    /// chords-row symbol is (<c>Semantics.TodoValidator</c>).</summary>
    public const string OrArgument = "LYS4083";

    /// <summary>Warning: a <c>chords</c> row entry that is no chord Lily# reads — <c>C7b9</c>,
    /// <c>C-5</c>, a misspelled quality. The row still prints it as written and plays only its
    /// root (a root that is no A–G is the parser's error); the message names the spelling's fix, as the
    /// same symbol in an <c>@chord</c> does (LYS1008).</summary>
    /// <remarks>Owner's decision 2026-10-26: the row had said nothing, so a slip in a chart's
    /// spelling sounded as a bare root with no word of it.</remarks>
    public const string ChordSymbolNotRead = "LYS1053";

    /// <summary>Information: a member of a <c>&lt;…&gt;</c> chord is not a tone of the chord
    /// symbol written on that chord (<c>&lt;c' e' f'&gt;4@chord(C)</c>: F) — naming the chord the
    /// notes spell, when they spell one (<c>Semantics.ChordToneValidator</c>).</summary>
    /// <remarks>Owner's decisions 2026-10-27: on a chord's own <c>@chord</c> only (a melody note's
    /// non-chord tones are the music), extra notes only (a voicing leaves tones out), and
    /// information, not a warning (a voicing may hold a tension its name leaves out).</remarks>
    public const string ChordToneOutsideSymbol = "LYS1054";

    /// <summary>Error: a bare word that reads like an English accidental (<c>eb</c>, <c>gflat</c>)
    /// and names no declared phrase — a mistyped pitch (<c>SymbolReferenceValidator</c>). The
    /// constant's name is from the days of the <c>$</c> sigil.</summary>
    public const string BareReferenceRequiresDollar = "LYS1012";

    /// <summary>Semantic error: a <c>revert</c> or <c>once</c> was written outside a music
    /// stream (at the top level or in a <c>part {}</c> header). Both are positional — they
    /// act from a point in the music forward — so they only make sense where notes flow; a
    /// structural context has no such position. Set a default with a plain <c>override</c>
    /// there instead, and revert inside a section/voice.</summary>
    public const string RevertOutsideMusic = "LYS1023";

    /// <summary>Semantic error: a <c>partial</c> (pickup) was written outside a section — at
    /// the top level, in a <c>part {}</c> header, or nested inside a part block/voice. A pickup
    /// shortens the opening bar for EVERY part of a section at once, so it belongs to the section,
    /// not the piece and not one voice. Write it as a section directive: <c>section A { partial 4
    /// … }</c>. (Bare music with no sections is a plain note stream, so a <c>partial</c> there is
    /// fine.)</summary>
    public const string PartialOutsideSection = "LYS1024";

    /// <summary>Semantic: in a BY-PART file, a top-level <c>section</c> holds section-wide
    /// directives and cells for DECLARED parts only. Loose music there (<c>section A { c d e }</c>)
    /// belongs to no part — the parser reads the first pitch as a part-cell name, so it shows up
    /// as a cell naming an undeclared part. Put the music inside a part instead.</summary>
    public const string SectionMusicNeedsPart = "LYS1025";

    /// <summary>Semantic: <c>tempo</c> / <c>time</c> written as a PART header property
    /// (<c>part melody { tempo 120 … }</c>). These are score-level — every part shares one
    /// tempo and meter — so they cannot belong to a single part. Put them at the top level (the
    /// piece's opening value) or in a section header (a mid-piece change that applies to every
    /// part).</summary>
    public const string ScoreSettingInPartHeader = "LYS1026";

    /// <summary>Semantic: an <c>override</c> / <c>revert</c> names a grob property the engine
    /// does not read (<c>override Beam.thickness = 9</c>), or mis-cases one it does
    /// (<c>stem.direction</c>). The grammar accepts any <c>Grob.property</c>, so such a line
    /// used to engrave byte-for-byte identically to writing nothing, silently. The supported
    /// vocabulary is <see cref="Svg.Model.SupportedGrobOverrides"/> — a list of what is
    /// IMPLEMENTED, which grows; each addition turns this diagnostic off for one more
    /// spelling, so a file rejected today compiles unchanged the day its property lands.</summary>
    public const string OverridePropertyUnsupported = "LYS1029";

    /// <summary>Semantic: a <c>phrase</c> is declared under a name a bare reference in a
    /// music stream cannot reach, so the phrase could never be played. The music-item
    /// dispatch claims some bare words before they can be a reference: <c>q</c> repeats the
    /// previous chord and the drum vocabulary (<c>sn</c>, <c>bd</c>, <c>hh</c>, …) becomes a
    /// drum note — on ANY part, not just a percussion one. The declaration side accepts
    /// both (a drum name is an ordinary identifier to <c>ExpectPartName</c>), which is how
    /// the name gets written in the first place.
    /// <para>The four clef words are deliberately NOT here. They were unreachable for the
    /// same reason until 2026-08-22, but nothing claims a bare clef word in a music stream,
    /// so the fix there was to make the stream read it as a reference rather than to refuse
    /// the name (Parser.Music.cs); the eight dynamic kinds (<c>p</c>, <c>mf</c> …) joined
    /// them 2026-10-03 the same way. <c>q</c> and the drum vocabulary are real music items,
    /// so no such fix exists for them and the declaration is the only place left to speak —
    /// and since a part may be named almost any word (2026-10-03), so is every OTHER keyword
    /// a phrase is named for, and the pitch letters (<c>phrase f</c>: a bare <c>f</c> is the
    /// note F).</para>
    /// <para>⚠️ This is reported at the DECLARATION, not the reference, on purpose: the
    /// reference does not fail loudly. Measured 2026-08-22 — <c>phrase sn { c4 d e f | }</c>
    /// played as bare <c>sn</c> turns the whole staff into a <c>DrumStaff</c> holding one
    /// note and emits nothing but a short-measure warning. Naming it here is the only place
    /// the writer is told before the picture changes under them.</para></summary>
    public const string PhraseNameUnreachable = "LYS1030";

    /// <summary>Semantic warning: a bare duration's repeat reaches back across a
    /// barline — the event it repeats is in an earlier measure. Within a measure
    /// the spelling is the idiom (<c>bes8 8 8 8</c>); a measure that OPENS on a
    /// bare number is also exactly what a dropped pitch letter looks like
    /// (<c>4 g f e</c> meant as <c>a4 g f e</c>) — the one silent misreading the
    /// spelling bought, accepted knowingly in HANDOFF §3 with this diagnostic as
    /// the agreed receiver (GRAMMAR_AUDIT §3.3). A warning, not an error: the
    /// repeat is legal and renders; writing the event itself silences it. A chain
    /// after the crossing (<c>… | 4 4 4</c>) is anchored by its first bare
    /// duration, so the crossing is reported once.</summary>
    public const string BareDurationAcrossBarline = "LYS1031";

    /// <summary>Semantic error: a <c>tab</c> render item names a style that is not
    /// <c>numbers</c>/<c>full</c>, or a tuning outside <c>LanguageVocabulary.TuningNames</c>
    /// (seven words when this was written, thirty-two since LilyPond's whole
    /// string-tunings-init.ly landed 2026-09-13). Both used to fall through a
    /// <c>_ =&gt;</c> arm — the style to full notation, the tuning to guitar — so a typo
    /// re-fretted the music and said nothing.</summary>
    public const string UnknownTabRenderWord = "LYS1032";

    /// <summary>Semantic warning: the score's expansion — nested phrase references,
    /// repeat passes (<c>|: … :|</c>, <c>| % |</c>), <c>R1*N</c> — ran past the collector's
    /// per-collect site budget (<c>MeasureCollector.ExpansionBudgetCap</c>) and was
    /// cut off there, so the picture is TRUNCATED. The blowup is real, not a limit
    /// being fussy: <c>phrase p2 { p1 p1 } … p30 { p29 p29 }</c> is 2^29 sites from
    /// 30 written lines, and without the cut-off the per-keystroke collect hung the
    /// preview outright. Reported once per collect, at the first construct that ran
    /// out.</summary>
    public const string ExpansionBudgetExceeded = "LYS1033";

    /// <summary>Syntax error: a metadata value (title/composer) must be a quoted string.</summary>
    public const string MetadataValueMustBeQuoted = "LYS1013";

    /// <summary>Semantic error: an unknown or wrong-case symbol (property name or a
    /// clef/instrument/tuning value); symbols are case-sensitive.</summary>
    public const string UnknownSymbolCase = "LYS1014";

    /// <summary>Syntax error: a DEGREE-anchored chord (opening with a number, so it
    /// measures from the key tonic and moves with the key) holds a named pitch —
    /// which would not move, half-transposing the chord. Anchor it on a pitch
    /// (<c>&lt;c 3 g&gt;</c> — a letter-anchored chord mixes freely) or write degrees
    /// only (<c>&lt;1 3 5&gt;</c>).</summary>
    public const string ChordMixesPitchesAndDegrees = "LYS1019";

    /// <summary>Warning: a bare <c>@chord</c> can't name its chord — the notes match
    /// no known chord quality. Use the explicit form <c>@chord(Cmaj7)</c>.</summary>
    public const string ChordNotRecognized = "LYS1020";

    /// <summary>Syntax error: a scale degree is 1-based (1 = root/unison), so
    /// <c>&lt;0 …&gt;</c> is invalid.</summary>
    public const string InvalidScaleDegree = "LYS1021";

    /// <summary>Semantic error: a repeat barline (<c>|:</c> <c>:|</c> <c>:|:</c>), a volta
    /// ending (<c>[1. … ]</c>) or a navigation mark (<c>segno</c>, <c>ds al coda</c>, …)
    /// written in a PHRASE. A section's music, a <c>chords</c> row and the <c>form</c> write
    /// them; a phrase is played wherever it is named, so a sign in it has no one place.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ THE CODE'S HISTORY, since its number is quoted all over the tree. 2026-08-31 (user
    /// decision): the repeat signs and endings were legal in a <c>form</c> ALONE, because a
    /// <c>|:</c> meant two things — MEASURED that day on a two-part book with the repeat in
    /// the upper part only, the MIDI unfolded THAT PART (8 notes over 4) and the page drew the
    /// score's repeat. 2026-10-04 (owner's decision, session 793): the navigation marks joined,
    /// as the route (<c>Semantics.FormRoute</c>) was read off the form alone and a mark in the
    /// music was drawn and never followed. 2026-11-14 (owner's decision, session 1243,
    /// docs/inline-repeat-design.md): both withdrawn — a sign in the music is the SCORE's,
    /// read by every reader off one column (<c>Semantics.RepeatStream</c>) — and on 2026-11-15
    /// (session 1249) the rule narrowed to the phrase.
    /// </para>
    /// <para>
    /// The percent mark <c>%</c> and <c>repeat tremolo</c> are not in this rule: they
    /// abbreviate notes and the order is unchanged. LilyPond's <c>repeat volta</c> is
    /// refused where it stands (<see cref="LilyPondRepeatVolta"/>).
    /// </para>
    /// <para>
    /// ⚠️ TWO SPELLINGS THIS MUST NOT CATCH: a LYRIC verse <c>verse 1 { … }</c> is a
    /// <c>LyricVerse</c> node — the words for the Nth play, not a repeat — and a lyric row's
    /// barline is a raw token inside <c>LyricMeasureGreen</c>, not a
    /// <see cref="Syntax.BarlineSyntax"/> at all. Both are invisible to this rule by
    /// construction rather than by an exclusion list, which is why the rule is written on the
    /// NODE TYPES and not on the source text.
    /// </para>
    /// </remarks>
    public const string RepeatStructureInPhrase = "LYS1034";

    /// <summary>Semantic error: a PART setting (<c>clef</c>, <c>octave</c>) written in the
    /// header position of a section that holds part cells. It belongs to no cell there, so
    /// nothing reads it.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ USER DECISION 2026-08-31 (§3), in the author's words: a clef written there "seems
    /// like a useless instruction". This code says so instead of dropping it.
    /// </para>
    /// <para>
    /// ⚠️ WHAT THIS FIXES IS AN ASYMMETRY, NOT A MISSING RULE. Four part settings can be
    /// written in that position and only two of them were refused: <c>instrument</c> and
    /// <c>transpose</c> reach <c>ReportStrayItem</c> (LYS0030) because nothing claims them,
    /// while <c>clef</c> and <c>octave</c> are listed in <c>IsMusicItemStart</c> — they are
    /// real music items elsewhere — so <c>ParseSectionItem</c>'s music arm takes them and
    /// they become BARE MUSIC BELONGING TO NO PART. That is why they were silent.
    /// </para>
    /// <para>
    /// ⚠️ MEASURED 2026-08-31, and the two are silent in different ways.
    /// <c>clef</c> does nothing at all: the page draws only the part's clef, the LilyPond
    /// twin writes only <c>\clef "treble"</c>, and the resolved pitches keep the part's
    /// anchor. <c>octave</c> is WORSE THAN NOTHING: the resolved pitches do not move (three
    /// sections all read relative — G4 throughout) while the twin's wrapper for the WHOLE
    /// part flips from <c>\relative c'</c> to <c>\fixed c'</c>. One reader changes its octave
    /// model and the others do not, which is a disagreement rather than a no-op.
    /// </para>
    /// <para>
    /// ⚠️ THE POSITION IS THE WHOLE RULE, and the two shapes that DO work are why the
    /// predicate asks whether the section holds cells: <c>part m { section A { clef bass … } }</c>
    /// (by-part — the section body IS that part's music) and
    /// <c>section A { clef bass c'4 … }</c> (a single-part piece writing bare music, which
    /// GRAMMAR.md allows) both engrave the clef correctly. Only a section that holds part
    /// cells has nowhere to put a loose one.
    /// </para>
    /// <para>
    /// ⚠️ NOT COVERED, and open: the same four words can also be written as PART-BLOCK
    /// OPTIONS (<c>section A { m clef bass { … } }</c> — <c>Parser.Sections.IsPartOption</c>,
    /// which GRAMMAR.md's <c>PartBlock</c> production does not mention at all). There three
    /// are silently ignored and <c>transpose</c> is read at the WRONG SCOPE — written on one
    /// section's cell it transposes the whole part. That last one moves output, so it is a
    /// defect of its own rather than a spelling to refuse. HANDOFF §2 F ⒭.
    /// </para>
    /// </remarks>
    public const string PartSettingInSectionHeader = "LYS1035";

    /// <summary>Reference error: a <c>form</c> plays a section whose EVERY declaration is
    /// a directives-only header, so the name is declared but no part gives it music and
    /// the play engraves nothing.</summary>
    /// <remarks>
    /// <para>
    /// LYS1005's sibling, and the gap between them is the whole point. <c>form { ~Z }</c>
    /// with no <c>section Z</c> anywhere is already LYS1005 <c>Undefined section</c>; this is
    /// the case where the name IS declared — <c>section A { key g major }</c> — but every
    /// declaration of it is a bare header (<see cref="Editing.SectionSymbols.IsBareHeader"/>).
    /// </para>
    /// <para>
    /// ⚠️ MEASURED 2026-08-31, and the two readers disagreed about it. The page ARMS the
    /// header's key and carries it into the NEXT section's bar (a header-only section engraves
    /// no bar, so the section boundary that would restore the score key never fires); the
    /// LilyPond twin writes no key at all. §3's decision — key and meter return to score level
    /// at every section boundary — was written about sections that HAVE bars, and neither
    /// reader is wrong so much as the spelling is (owner's decision 2026-08-31: refuse it,
    /// rather than pick which silence is right). HANDOFF §2 F ⒰.
    /// </para>
    /// <para>
    /// ⚠️ ASKED OF THE NAME, NOT OF ONE PART — the predicate is "does ANY declaration of
    /// this name carry music", because a section legitimately belongs to a part this score
    /// does not draw. <c>part fl { section A { … } }</c> beside a score of <c>part m</c>
    /// alone is a correct book: m is spacer-filled across A. Asking "does THIS part declare
    /// it" would refuse that (MEASURED: scratch/p306/u3, two bars, clean).
    /// </para>
    /// </remarks>
    public const string SectionPlaysNothing = "LYS1036";

    /// <summary>Layout warning: a <c>break</c> / <c>pageBreak</c> written INSIDE a bar (music
    /// on both sides of it) that the page could not break the bar at, so the break fell to
    /// the next bar line — the reading every mid-bar break had before session 356.</summary>
    /// <remarks>
    /// <para>
    /// A mid-bar break splits the bar into two model measures in EVERY voice of the score
    /// (<see cref="Svg.Collector.MidBarBreakTable"/>), and that is refused where some voice
    /// holds a note, chord or rest SOUNDING across the break's moment (LilyPond breaks under
    /// it and draws the remainder empty — MEASURED, 2.26.0, scratch/p357/lp/mb2.ly — Lily#
    /// has no measure holding an item longer than itself; the divergence is declared as the
    /// table's own — see <see cref="Svg.Collector.MidBarBreakTable"/>), where a beam, a tuplet
    /// or a percent repeat runs across it, in an unmetered bar, or for a second break in one
    /// bar. The message names the voice and the reason.
    /// </para>
    /// <para>
    /// The <c>.ly</c> twin writes the <c>\break</c> where it stands and LilyPond honours it,
    /// so a book carrying this warning breaks differently in the two — the warning is the
    /// only place that says so. HANDOFF §3 2026-09-09.
    /// </para>
    /// </remarks>
    public const string MidBarBreakNotSplit = "LYS1037";

    /// <summary>Warning: a chord diagram's shape cannot be used — a shape of the wrong length,
    /// a word that is neither a shape nor a tuning, two unnamed shapes of one length, a tuning
    /// given two — or a symbol-less shape's notes name no chord — or, in a
    /// <c>chordDiagrams all</c> score, a chord with no shape on the score's tuning.</summary>
    /// <remarks>
    /// Owner's design, 2026-09-27/28: the diagram then draws nothing and the NAME still draws
    /// when there is one; each message names the fix (<c>Music.ChordShapes</c>,
    /// <c>Semantics.ChordDiagramValidator</c>). A name with NO shape written is not warned
    /// about: it draws no diagram by design (owner's decision 2026-09-28) — save in an
    /// <c>all</c> score, where it should draw the default and a chord with none is warned once
    /// per symbol and tuning.
    /// </remarks>
    public const string ChordDiagramNotDrawn = "LYS1038";

    /// <summary>Warning: a WRITTEN chord shape disagrees with the chord symbol it is written
    /// for — it sounds a note that is not a chord tone, or lacks a required tone (every tone but
    /// the root and the perfect fifth; for X/Y, a Y that is neither). The bass is not checked.
    /// One per shape, listing every problem and naming the fix.</summary>
    /// <remarks>
    /// Owner's decision 2026-09-28, reversing the earlier "a written shape is the writer's
    /// call" (<c>Semantics.ChordDiagramValidator</c>, <c>Music.ChordShapes.Mismatch</c>). The
    /// diagram still draws the shape as written — a code of its own, since LYS1038 says a shape
    /// is NOT used.
    /// </remarks>
    public const string ChordShapeMismatch = "LYS1039";

    /// <summary>Warning: a <c>diagram(…)</c> item has no shape its part's tuning can play —
    /// none written (<c>diagram(C)</c>), or none of the written ones usable (a problem LYS1038
    /// names, or a length the tuning does not have). The item keeps its time as a SPACER, so
    /// the bars still add up, and draws and sounds nothing.</summary>
    /// <remarks>Owner's decision 2026-09-28 (HANDOFF §2 K5): the shape is REQUIRED for now; the
    /// message names the fix (<c>diagram(C x32010)</c>).</remarks>
    public const string ShapeChordNoShape = "LYS1040";

    // Measure errors (LYS2xxx)

    /// <summary>Measure error: a measure has fewer beats than the time signature requires.</summary>
    public const string MeasureIncomplete = "LYS2001";
    /// <summary>Measure error: a measure has more beats than the time signature allows.</summary>
    public const string MeasureOverflow = "LYS2002";
    /// <summary>Measure error: a measure's total duration does not match the time signature.</summary>
    public const string MeasureDurationMismatch = "LYS2004";
    /// <summary>Measure error: conflicting time signatures were declared.</summary>
    public const string ConflictingTimeSignatures = "LYS2005";
    /// <summary>Measure warning: the same section spans a different number of bars in
    /// different parts, so the shorter parts are padded to align (often a miscount).</summary>
    public const string SectionBarCountMismatch = "LYS2007";
    // LYS2008 (EmptyPlaceholderMeasure) was retired, and an empty `| |` measure reports
    // NOTHING: the engine fills it with one full-measure spacer (user decision
    // 2026-08-28, MeasureBuilder.EmitEmptyMeasure) and MeasureModel prices it as a
    // full bar, so neither LYS2001 nor any other code picks it up (MeasureValidator).

    /// <summary>Measure warning: a <c>partial</c> written inside <c>time none</c>. The clock
    /// stands still in an unmetered span (MeasureBuilder's frozen clock), so there is no bar
    /// length for the pickup to shorten: the page ignores it, and the LilyPond twin does not
    /// write it. LilyPond's <c>\partial</c> under <c>\cadenzaOn</c> would set the frozen
    /// measurePosition instead (mid-piece: measureLength − dur, lily/timing-translator.cc:149-160
    /// pre_process_music), so its next <c>\cadenzaOff \time</c> returns mid-measure — a different
    /// book. MEASURED (2.26.0, scratch/p359/lp/partial-senza.ly): the bar check after the
    /// cadenza fails at 3/4 and an automatic bar line lands inside the following whole note.</summary>
    public const string PartialUnderTimeNone = "LYS2015";

    /// <summary>Measure error: a bar rest with no duration (<c>R</c>, <c>R*N</c>) that does not
    /// open its bar, or stands under <c>time none</c> — it lasts its bar (<see cref="Music.BarRest"/>),
    /// and there it has no bar to last. The page reads it as the rest of the bar; write a
    /// duration (<c>R2</c>).</summary>
    public const string BareBarRestNeedsABar = "LYS2016";

    /// <summary>Measure error: a span between two bar lines (or after the last one) holds two or
    /// more whole bars, within a quarter of a bar — a bar line looks to be missing. The page and
    /// the playback keep every note, in bars of the meter (<see cref="Semantics.WrittenBar"/>),
    /// but a bar line is never inferred silently: Lily#'s bar lines are the bars (owner's
    /// decision, 2026-10-14). A <c>time</c> written after music in a span is the same error — the
    /// bar line before it is left out. Any other span longer than its bar is LYS2002, and what
    /// starts past the bar's end is not drawn or played.</summary>
    public const string MissingBarLine = "LYS2017";

    /// <summary>Measure error: a rest run with LilyPond's FRACTION for a multiplier
    /// (<c>R1*5/4</c>), which Lily# reads as two things — the run <c>R1*5</c> and the slash note
    /// <c>/4</c> — and drew so without a word until the slash overflowed its bar. Lily# writes a
    /// run as one duration and a count (<c>R4*5</c> is one 5/4 bar); the message says which
    /// (<see cref="Semantics.RestRunFractionValidator"/>), and the editor offers to write it.
    /// Owner's decision 2026-10-17: the fraction is not added to the grammar.</summary>
    public const string RestRunFraction = "LYS2018";

    /// <summary>Measure warning: a rendered score holds NO BARS AT ALL — every part it
    /// draws is empty, so the file compiles to a blank page.
    /// <para>
    /// It is a warning rather than an error because the page is a legitimate thing to
    /// ask for (a template being filled in). What is not legitimate is saying nothing:
    /// <c>lysc check</c> answered "No errors found." for a book whose every staff was
    /// blank, which is the same silence that let a mis-spelled <c>staff bass</c> print
    /// fifteen empty systems (2026-08-28). LilyPond does not keep quiet either — a
    /// zero-duration score warns "skipping zero-duration score / consider adding a
    /// spacer rest" and prints no page at all (MEASURED, 2.27.3).
    /// </para>
    /// <para>
    /// A score with SOME music is never reported, however lopsided; a part that is empty
    /// beside a part that is not is the cross-part pass's business
    /// (<see cref="SectionBarCountMismatch"/>), not this one.
    /// </para></summary>
    public const string ScoreHasNoMusic = "LYS2013";

    // ⚠️ LYS2014 (PercentBodyTooLong) IS RETIRED — session 286, and the number is not reused.
    // It warned that a `repeat percent` body of three or more whole measures earned a sign
    // that could not say what it repeated. That was true of the sign Lily# was drawing — one
    // percent per repeated measure — and of nothing else: LilyPond's iterator has two
    // equality tests and one else, and the else engraves ONE slash for the whole repetition
    // with its remaining measures blank. Lily# draws that now, so the warning has no subject.

    /// <summary>Measure warning: a chord-row bar's slot count does not fit the
    /// meter's beat grid. Entries and <c>.</c> extensions are measure-relative
    /// (GRAMMAR_AUDIT 8.1): one slot takes the whole bar, a beat-count multiple
    /// subdivides each beat, a divisor groups whole beats — anything else (three
    /// slots in 4/4, say) matches no beat and the row falls back to dividing the
    /// bar equally, which this warning names (write <c>.</c> to reach a beat
    /// count: <c>| C F G |</c> → <c>| C F G . |</c>).</summary>
    public const string ChordSlotMismatch = "LYS2009";

    // ⚠️ LYS2010 (ChordExtendAtBarHead) IS RETIRED — 2026-09-04, owner decision (HANDOFF §3),
    // and the number is not reused. It refused a `.` at the head of a chord-row bar as
    // having nothing to extend. That `.` IS the spelling for a slot with no chord now
    // (`| . C |`; an empty bar is `| |`, and `r` prints N.C.), so the `s` spacer, whose only
    // job that was, went with it (Parser.Sections' chord-row arm names the retired spelling).

    /// <summary>Chord error: a top-level chords track in a by-part file is written
    /// flat; it must group its bars by section (<c>chords prog { section A { … } }</c>).
    /// The lyrics twin is <see cref="LyricTrackNeedsSections"/> — one validator emits both,
    /// because a flat top-level track of either kind has the same defect: no section to
    /// anchor to, so its bars run from bar 0 across whatever the form plays.</summary>
    public const string ChordTrackNeedsSections = "LYS2011";

    /// <summary>Chord error: the word after <c>as</c> on a chord row is not a display.
    /// The displays are <c>roman</c> and <c>names</c>; omitting <c>as</c> means names.
    /// An error and not a fall-through to names: a typo that silently printed names would
    /// change the picture and say nothing. The message names the two displays and the
    /// default.</summary>
    public const string UnknownChordDisplayMode = "LYS2012";

    // Lyric diagnostics (LYS4xxx — warnings, plus one error)

    /// <summary>Lyric warning: more lyric syllables than available notes.</summary>
    public const string LyricSyllableOverflow = "LYS4001";
    /// <summary>Lyric error: a top-level lyrics track in a by-part file is written
    /// flat; it must group its verses by section (<c>lyrics { section A { … } }</c>).</summary>
    public const string LyricTrackNeedsSections = "LYS4002";
    // LYS4003 is free: NavigationMarkMidMeasure until 2026-10-04, then LyricVerseBracketRetired
    // (the pre-2026-11-01 verse spelling `[N. … ]` read with an error) until 2026-11-08, when the
    // owner dropped that reading so `[` means nothing in lyrics (session 1138).
    /// <summary>Lyric warning: a section's plain (unnumbered) words are fully shadowed
    /// by its <c>verse N { … }</c> verses — every written-out play already has a numbered
    /// verse, so the plain line (a fallback for uncovered plays) never renders.</summary>
    public const string LyricPlainVerseShadowed = "LYS4004";

    /// <summary>Warning: a top-level single-value global setting (tempo / time / key /
    /// octave / title / composer / font) is written more than once. Only the LAST
    /// occurrence takes effect; each earlier one is silently overwritten.</summary>
    public const string DuplicateGlobalSetting = "LYS4005";
    // LYS4006 (LyricUnattached) retired: a top-level lyrics block that no score
    // references is silently ignored rather than flagged — an unused/unnamed lyrics
    // block is not a diagnosable error. The code number is left unreused.
    /// <summary>Warning: the item after a tie (<c>~</c>) does not repeat the tied
    /// pitch (a different note, a chord with no matching pitch, or a rest). A tie
    /// joins two notes of the SAME pitch; different pitches connect with a slur.</summary>
    public const string TieTargetMismatch = "LYS4007";
    /// <summary>Warning: a <c>!</c> written GLUED to a note (<c>cis!</c>). <c>!</c> is
    /// the dashed barline (LilyPond's <c>\bar "!"</c>), so it ends the measure there —
    /// but someone arriving from LilyPond writes it meaning a forced accidental and
    /// gets a bar-length complaint that never mentions the <c>!</c>. The behavior is
    /// unchanged (it stays a barline); this only names what happened. Written with a
    /// space before it, the barline is unambiguous and nothing is reported.</summary>
    public const string DashedBarGluedToNote = "LYS4009";
    /// <summary>Warning: a slur mark that pairs with nothing — a <c>(</c> that is never
    /// closed, or a <c>)</c> with no <c>(</c> open. Either way no slur is drawn, and
    /// nothing else says so. A slur's marks also do not cross a voice boundary
    /// (LilyPond's Slur_engraver lives in the Voice context), so one left open when the
    /// voice ends is unpaired too.</summary>
    public const string UnpairedSlur = "LYS4010";

    /// <summary>Music warning: a manual beam bracket that pairs with nothing — a <c>[</c>
    /// never closed, or a <c>]</c> with none open. Unlike an unpaired slur, the score is not
    /// left bare: BeamDetector discards the bracket and the notes fall back to AUTOMATIC
    /// beaming, so the engraved grouping is simply not the written one. MEASURED on a bar
    /// where the two differ (<c>c8[ d8 e8 f8 g8] a8 b8 c8</c> in 4/4 — five beamed, which
    /// automatic beaming never produces): dropping either bracket makes the output
    /// byte-identical to the same notes with no bracket at all.</summary>
    public const string UnpairedBeam = "LYS4016";

    /// <summary>Error: a <c>|:</c> that no <c>:|</c> ever closes — a repeat whose end
    /// nobody wrote. The four walks disagree about what that means and always have
    /// (MEASURED 2026-08-15 on a lone <c>|:</c> in section music: the page draws a
    /// start-repeat bar; MIDI is byte-identical to no repeat at all; the LilyPond twin wraps
    /// everything to the end of the stream in <c>\repeat volta 2</c> and so plays it twice),
    /// and nothing said so. The OTHER half is not an error: a <c>:|</c> with no <c>|:</c>
    /// open means "repeat from the beginning of the piece", which is the ordinary reading of
    /// the sign.
    /// <para>
    /// ⚠️ Only decidable AFTER score expansion, which is why it is raised from the collected
    /// measures and not from the text: a section is not a piece of music on its own, so a
    /// <c>|:</c> written in a section may be closed by a <c>:|</c> the <c>form</c> writes.
    /// Books in the wild are spelled that way.
    /// </para></summary>
    public const string UnpairedRepeat = "LYS4017";
    /// <summary>A span mark that pairs with nothing, so no span is drawn — a START
    /// (<c>@rit</c>, <c>@textSpan("…")</c>, <c>@ottava</c>, <c>@sustain</c>) that no
    /// <c>@!</c> closes, a <c>@!rit</c> with no span open in its voice, or — for the TEXT
    /// spanner only — a second START written while one is open.
    /// <para>
    /// ⚠️ ONE CODE, THREE FAMILIES: the text spanner, the ottava and the pedal. They share
    /// this code because they share the rule — see <see cref="Semantics.SpanPairingValidator"/>,
    /// which is the one place that turns a <c>SpanKind</c> and a <c>SpanPairingFault</c> into
    /// a report. Only the text spanner can raise <c>StartWhileOpen</c>: a second
    /// <c>@ottava</c> changes the octavation and a second <c>@sustain</c> is re-pedalling,
    /// so for those two a start inside an open span is the writing, not a mistake.
    /// </para>
    /// <para>
    /// ⚠️ ONE CODE, TWO SEVERITIES, and the split is GRAMMAR.md's rather than a judgement
    /// call (owner's decision 2026-08-31). An UNTERMINATED span is an ERROR in all three
    /// families: the grammar says an end is REQUIRED, nothing is drawn either way, and while
    /// this was a warning a book with a dropped <c>@!rit</c> passed <c>lysc check</c> and
    /// shipped with its <c>rit.</c> silently absent. The other two faults stay WARNINGS
    /// because the grammar does not speak to them — a <c>@!</c> that closes nothing, and a
    /// second start inside an open span, are different mistakes.
    /// </para>
    /// <para>
    /// ⚠️ The WORD goes with the line. LilyPond's <c>Text_spanner_engraver</c> ends an
    /// unterminated span with <c>suicide()</c> (lily/text-spanner-engraver.cc:117-127), not
    /// by shortening it, so an unclosed <c>@rit</c> prints nothing at all — which is why this
    /// is reported rather than given a silent default length. Lily# had one until session
    /// 289: a bare <c>@rit</c> covered one measure, and nothing said that the length was the
    /// engine's guess rather than the writer's instruction.
    /// </para>
    /// <para>
    /// ⚠️ FOR THE OTHER TWO FAMILIES, REFUSING TO DRAW IS THE LANGUAGE'S ANSWER AND NOT A
    /// PORT, and it is declared as such: <c>Ottava_spanner_engraver::finalize</c> neither
    /// warns nor suicides, and <c>Piano_pedal_engraver::finalize</c> sets the right bound to
    /// the current command column and typesets. Both DRAW to the end of the music, in
    /// silence (read in the source and then measured on 2.26.0: an unclosed <c>\ottava #1</c>
    /// over four bars draws 49.98 of dashed bracket and emits no warning).
    /// </para>
    /// <para>
    /// ⚠️ The pairing is per (staff, VOICE), because LilyPond keeps that engraver in the
    /// Voice context (ly/engraver-init.ly:375) — a terminator in another voice reaches
    /// nothing and is reported here as having no start.
    /// </para></summary>
    public const string UnpairedSpan = "LYS4018";
    /// <summary>Warning: a rehearsal mark (<c>@mark("A")</c>) that is WRITTEN but that this
    /// score does not print, reported at the mark.
    /// <para>
    /// ⚠️ THIS EXISTS BECAUSE THE FAMILY WAS SILENT FOR 200 SESSIONS. A mark written inside a
    /// container that owns its own walk — an inline ending, a tuplet, a repeat, a cue — was
    /// dropped by the collector and nothing said so; 45 of one reader's books were missing
    /// 120 letters before anyone looked (session 293, <c>docs/HANDOFF.md</c> §2 U7). The drop
    /// is fixed; this is the reader's decision (2026-08-30) that the family should answer the
    /// question the way <see cref="UnpairedSpan"/> does — <b>if it is not drawn, say where</b>
    /// — so that the NEXT way to lose one cannot be silent either.
    /// </para>
    /// <para>
    /// What it still catches, measured the day it was written: a mark in a <c>section</c> no
    /// form plays, a mark in a <c>part</c> no score renders, and a mark on a GRACE note —
    /// that last one because <c>CollectGraceNotes</c> reads pitch and duration only, so a
    /// grace note carries no annotation of any kind (<c>@staccato</c> and <c>@text</c> are
    /// dropped there too). Measured over the 263 books on disk that write <c>@mark</c>:
    /// 2244 written, 2242 drawn, and the two that are not are books whose <c>@mark</c> does
    /// not parse at all and already report three errors each. So this warns on nothing that
    /// is working today.
    /// </para>
    /// <para>
    /// ⚠️ It is asked of ONE score — the first, the one <c>SemanticValidation.TryCollect</c>
    /// renders. A file whose later <c>score</c> blocks name parts the first one omits would
    /// be told its marks are not printed, which is true of that score and misleading about
    /// the file. No book on disk has that shape; if one appears, the fix is to ask the
    /// question per score rather than to weaken the answer.
    /// </para></summary>
    public const string UnengravedRehearsalMark = "LYS4019";
    /// <summary>Warning: something written inside a <c>grace { }</c> body that Lily# does
    /// not engrave, reported at what was written.
    /// <para>
    /// ⚠️ THE BODY IS PARSED WHOLE AND READ NARROW. A grace body goes through the ordinary
    /// <c>ParseMusicBlock</c>, so it accepts everything a music block accepts;
    /// <c>MeasureCollector.CollectGraceNotes</c> then reads a COLUMN's pitches and duration
    /// value and nothing else. MEASURED 2026-08-30 (session 298), each spelling rendered
    /// against a control and compared with <c>data-pos</c> masked: a chord, a rest or a
    /// tuplet contributed no grace column at all — a body made only of those drew NO grace
    /// — and dots, slur/beam/tie markers, <c>@staccato</c>, <c>@text</c>, <c>@f</c>,
    /// <c>@finger</c>, <c>@trill</c>, <c>@sustain</c>, <c>@rit</c> and <c>@cresc</c> were
    /// each dropped in silence. LilyPond 2.26.0 draws every one of them.
    /// </para>
    /// <para>
    /// ⚠️ FOUR OF THAT LIST HAVE LEFT IT, so the paragraph above is the state it was WRITTEN
    /// in rather than the state today: the DOT (session 299), a PHRASE REFERENCE (300), a
    /// TUPLET's notes (302 — its bracket and number stay, as a separate kind) and a CHORD
    /// (308, which is one column with N heads: see <c>Svg.Model.GraceColumnInfo</c>). What is
    /// left is the REST and the annotations. <c>Semantics.GraceBodySupport</c>, not this doc,
    /// is where that list is kept honest — the collector and the validator both read it, and
    /// a list only a diagnostic's doc holds is one nothing goes red about.
    /// </para>
    /// <para>
    /// ⚠️ It is a WARNING because each of these is valid LilyPond and each is what Lily#
    /// should draw once a grace note has an address to hang an annotation off; the report is
    /// "not drawn yet", not "do not write this". Scope when it was written: 0 of the reader's
    /// 326 books and 0 of the 581 tracked <c>.lys</c> write anything a grace body drops.
    /// </para>
    /// <para>
    /// ⚠️ THE REHEARSAL MARK IS NOT REPORTED HERE, because it is now drawn: its grob is the
    /// SCORE's (ly/engraver-init.ly:729,764 Mark_engraver), not the note's, so a grace being
    /// a Voice of its own never stood between them. See
    /// <c>MeasureCollector.CollectGraceBarLevelMarks</c>.
    /// </para></summary>
    public const string UnengravedGraceContent = "LYS4020";
    /// <summary>Warning: a rehearsal mark (<c>@mark("A")</c>) written at a bar that a
    /// section label opens. One mark is engraved at a moment and it is the LABEL; the
    /// <c>@mark</c> is not printed, and this says so at the mark.
    /// <para>
    /// LILYPOND-REF: lily/mark-tracking-translator.cc:185-192 Mark_tracking_translator::listen_ad_hoc_mark
    /// — every <c>\mark \markup</c> is an ad-hoc mark event and the first one a timestep
    /// hears is kept; lily/stream-event.cc:103-117 warn_reassign_event_ptr — the second is
    /// dropped with "conflict with event" at the kept one and "discarding event" at the
    /// dropped one. The twin writes the label's <c>\mark</c> first, so LilyPond keeps the
    /// label; the page keeps the same one (<c>Svg.Layout.MusicMarkEngraver.ShadowedBySectionLabel</c>),
    /// and this is LilyPond's second warning in Lily#'s words. Owner's decision, session 558.
    /// </para>
    /// <para>
    /// ⚠️ Until session 558 the page drew BOTH, stacked (the reader's `Hold the Line`: a
    /// boxed "Solo" over a boxed "Solo"), which is a picture LilyPond cannot make. Under
    /// <c>layout { sectionLabels none }</c> no label is engraved, the <c>@mark</c> is, and
    /// nothing is reported; the silent reference (<c>~Name</c> in the form) does the same
    /// for one section.
    /// </para></summary>
    public const string RehearsalMarkShadowedBySectionLabel = "LYS4021";
    /// <summary>Warning: a second dynamic on one note (<c>c4@f@sfz</c>). A note takes one
    /// dynamic; the first is engraved and the later one is not, and this says so at it.
    /// <para>
    /// LILYPOND-REF: lily/dynamic-engraver.cc:66-70 Dynamic_engraver::listen_absolute_dynamic —
    /// <c>assign_event_once</c>, so the first absolute-dynamic-event of a timestep is kept and a
    /// second is dropped with "conflict with event" / "discarding event"
    /// (lily/stream-event.cc:103-117 warn_reassign_event_ptr). Until 2026-09-26 the page drew
    /// both, stacked — a picture LilyPond cannot make (Lab probes/complex-lys/05). Owner's
    /// decision, session 645: the same rule as <see cref="RehearsalMarkShadowedBySectionLabel"/>.
    /// </para></summary>
    public const string DoubleDynamic = "LYS4022";
    /// <summary>Warning: a <c>key</c>, <c>time</c> or <c>clef</c> change in a LATER part of a
    /// <c>condensedStaff { … }</c>, at a moment where an earlier part of the same staff already
    /// wrote a DIFFERENT change of that kind. One staff takes one key, one meter and one clef
    /// at a moment — the first part's — so this one is not applied, and this says so at it.
    /// An equal change (both parts write the section's <c>time 12/8</c>) is dropped in silence.
    /// <para>
    /// LILYPOND-REF: lily/key-engraver.cc:125-130 Key_engraver::listen_key_change — one key event
    /// a timestep, kept by assign_event_once; lily/stream-event.cc:103-117 warn_reassign_event_ptr
    /// — an equal event is dropped without a word, a different one warns "conflict with event" /
    /// "discarding event". The rule <see cref="DoubleDynamic"/> follows for a note's second dynamic.
    /// Until 2026-10-03 the page drew both parts' changes side by side (the meter twice, two keys
    /// on top of each other — the owner's bohemian-rhapsody, section G of its <c>tab2</c> score).
    /// </para></summary>
    public const string CondensedStaffChangeConflict = "LYS4024";
    /// <summary>Warning: a jump text in a <c>form</c> asks for a landmark the form does not
    /// write where the route looks for it — a <c>ds</c> with no <c>segno</c> before it (the
    /// jump is not followed: the mark is printed and the MIDI plays on), an <c>al fine</c>
    /// with no <c>fine</c> on the replayed stretch (the replay runs to the jump and the
    /// piece ends there), an <c>al coda</c> with no <c>to coda</c> on that stretch (the replay
    /// runs to the jump before going to the coda) or with no <c>coda</c> after the jump (the
    /// first pass resumes right after it). Reported at the jump text.
    /// <para>
    /// ⚠️ THE FAULTS ARE THE ROUTE'S OWN. <c>Semantics.FormRoute.Of</c> is the one reader of a
    /// form's jump texts (the MIDI plays what it says), and it names each fallback it takes as
    /// it takes it; <c>FormJumpTargetValidator</c> only puts those into words. A rule spelled a
    /// second time here would be the fourth reader of the form's played order that the route's
    /// remarks warn against. Until session 790 every one of these fallbacks was silent — the
    /// route's remarks said what happened and nothing told the writer (owner's choice among
    /// the three candidates of session 775).
    /// </para>
    /// <para>
    /// A WARNING, not an error: each form still has a reading (the one the MIDI plays), the
    /// page prints every mark as written, and a lead sheet that writes <c>ds al coda</c> for
    /// the player's eye without a <c>segno</c> is a book, not a mistake the compiler refuses.
    /// Scope when written: 0 of the 8 forms on disk with a jump text (2026-10-03's count).
    /// </para></summary>
    public const string JumpTargetMissing = "LYS4025";
    /// <summary>Information (since 2026-10-12, owner's decision; a warning before — a mark left to check is not a
    /// problem in the music): a <c>@todo</c> mark — a note, rest or chord the writer (or a tool
    /// such as an OMR reader) has left to check, with its memo when it has one
    /// (<c>TODO: …</c>). It changes neither the page nor the playback; the preview shows the
    /// marked head in red. <c>lysc check --todo-as-error</c> makes it an error and
    /// <c>--no-todo</c> drops it (<c>Semantics.TodoAnnotation</c>, LilySharp-Omr proposal A1,
    /// owner's decision 2026-10-05).</summary>
    public const string TodoMark = "LYS4026";
    /// <summary>Warning: a <c>@todo(…)</c> whose arguments are not <c>key</c>,
    /// <c>"memo"</c> or <c>key "memo"</c> — the mark still counts as a todo, its arguments
    /// are not read.</summary>
    public const string TodoArgument = "LYS4027";
    /// <summary>Warning: a <c>@todo</c> key written twice in one file. A key names ONE mark
    /// (the side file an OMR reader writes is keyed by it), so the second one is ambiguous.</summary>
    public const string TodoKeyRepeated = "LYS4028";
    /// <summary>Warning: a <c>@niente</c> at a hairpin's THICK end — a crescendo that ends on
    /// it, or a decrescendo that starts from it. Niente is the silence a hairpin's thin end
    /// fades to (<c>@decresc … @niente</c>) or grows from (<c>@niente@cresc</c>), where the tip
    /// is drawn as a circle; at the loud end it contradicts the wedge. The wedge is drawn plain
    /// and the word printed (owner's decision, 2026-10-06).</summary>
    public const string NienteAtThickEnd = "LYS4029";

    /// <summary>Semantic warning: hits in a <c>drums { }</c> chart no drummer can play at once —
    /// three or more kit pieces for the hands, three or more for the feet, or the closed and the
    /// open hi-hat together (owner's rule 2026-10-11). The chart still plays and draws them;
    /// lines that merely meet (a hi-hat and a snare on one beat) are not reported.</summary>
    public const string DrumsUnplayable = "LYS4030";

    /// <summary>Semantic warning: an <c>@cross</c> on a note whose part no score draws beside
    /// another staff. <c>@cross</c> moves the note to the OTHER staff (a grand staff's, or the
    /// next staff of the score — <c>CrossStaffEngraver</c>), and a score with one staff has
    /// nowhere to move it: the note is drawn where it stands and nothing said so until
    /// session 966 (owner's decision 2026-10-23, after the owner's own <c>blues.lys</c> wrote
    /// <c>b4@cross</c> for an x head on a lead sheet). The message names the x head's
    /// spellings (<c>@dead</c>, <c>@notehead(cross)</c>), the mistake that prompted it.</summary>
    public const string CrossStaffWithoutPartner = "LYS4031";

    /// <summary>Semantic warning: an <c>@arpeggio(cross)</c> with nothing to run down to — its
    /// part is not in a grand staff with a staff below it, or nothing begins on that staff at
    /// the chord's moment (a rest, a held note, another rhythm). The arpeggio is drawn on its
    /// own chord, and the message says which of the three it was (owner's decision 2026-11-12,
    /// grammar evaluation 2; read off the collected score, <c>CrossArpeggios.WhyAlone</c>).</summary>
    public const string CrossArpeggioWithoutPartner = "LYS4064";

    /// <summary>Error: a <c>@barre</c> that names no barre — written with no fret
    /// (<c>@barre</c>), with a fret outside 1 to 24, or with a second word that is not
    /// <c>half</c> (owner-approved 2026-11-13, grammar evaluation 3: <c>@barre(7) … @!barre</c>,
    /// <c>@barre(7 half)</c>; <c>Semantics.GuitarMarkValidator</c>). Nothing is drawn for it.</summary>
    public const string BarreMalformed = "LYS4065";

    /// <summary>Error: <c>@vibrato(…)</c> with numbers on a fretted instrument's note. There
    /// <c>@vibrato</c> is the wavy line over the note (owner-approved 2026-11-13, grammar
    /// evaluation 3) and takes none; the numbers are a sung note's depth and rate.</summary>
    public const string VibratoNumbersOnAnInstrument = "LYS4066";

    /// <summary>Error: a <c>@release</c> with no bend to let back — no <c>@bend(…)</c> on its own
    /// note and none on the note before it in its voice (owner-approved 2026-11-13, grammar
    /// evaluation 3; <c>Semantics.BendReleases</c>). Nothing is drawn for it.</summary>
    public const string ReleaseWithoutBend = "LYS4067";

    /// <summary>Error: a tuning written out — the quoted list of open strings in a tuning word's
    /// place, <c>tuning "d, a, d g a d'"</c> on a part or <c>tab "d, a, d g a d'" NAME</c> on a
    /// tab item (owner-approved 2026-11-13, grammar evaluation 3) — that spells no tuning: a
    /// word that is not a pitch name, fewer than three strings or more than eight
    /// (<c>Tablature.Tunings.TryReadStrings</c>; <c>Semantics.CustomTuningValidator</c>). The
    /// tab falls back to the guitar's strings. Warning, same code: a bass part's list written
    /// an octave above its strings' sound.</summary>
    public const string CustomTuningMalformed = "LYS4068";

    /// <summary>A score item's own capo, <c>tab gtr capo 2</c> (owner-approved 2026-11-13,
    /// grammar evaluation 3; <c>Semantics.ItemCapoValidator</c>). Error: the clause on a
    /// <c>staff</c> item, which shows its notes as they sound and reads no capo (the message
    /// names the tab's spelling and the file's); a tab's fret outside 0 to 11. Warning: a tab
    /// whose own capo is not the file's, under a part that writes chord shapes — the shapes
    /// are pressed above the file's capo, so diagram and tab show different frets.</summary>
    public const string ItemCapo = "LYS4069";

    /// <summary>Error: a <c>@harmonic(…)</c> that names no natural harmonic — its argument is
    /// not one of the frets a harmonic is written at, 12, 7, 19, 5, 24, 4, 9, 16 or 3, as a plain
    /// integer (owner-approved 2026-11-13, grammar evaluation 3: <c>e,4@harmonic(12)</c>;
    /// <c>Music.Harmonics.Frets</c>, <c>Semantics.GuitarMarkValidator</c>). The note is drawn
    /// and played as written.</summary>
    public const string HarmonicFretMalformed = "LYS4070";

    /// <summary>Error: a <c>@harmonic(12)</c> on a part that is no fretted instrument's: the
    /// fret names a place on a string, and the part has no strings to read it on
    /// (<c>Semantics.FrettedParts.Holds</c>). The note is drawn and played as written.</summary>
    public const string HarmonicFretNotFretted = "LYS4071";

    /// <summary>Error: a <c>@harmonic(12)</c> written on something other than a single note — a
    /// chord, a member of one, a rest: a natural harmonic at a fret is one open string's, and
    /// is written as that string's note. Nothing is changed by it.</summary>
    public const string HarmonicFretNotOnANote = "LYS4072";

    /// <summary>Error: a <c>@harmonic(12)</c> on a note that is not an open string of its part's
    /// tuning. The writer writes the OPEN STRING the harmonic is played on
    /// (<c>e,4@harmonic(12)</c> on a guitar's sixth string) and the page shows what it sounds;
    /// read off the collect, where the note's pitch is known
    /// (<c>Semantics.HarmonicOpenStringValidator</c>). The harmonic is drawn and sounded all
    /// the same, the partial above the note written.</summary>
    public const string HarmonicNotAnOpenString = "LYS4073";

    /// <summary>Error: a <c>@slur(…)</c>, <c>@tie(…)</c> or <c>@phrasingSlur(…)</c> whose argument is not one word,
    /// <c>dashed</c> or <c>dotted</c> (owner-approved 2026-11-13, grammar evaluation 3:
    /// <c>c4@slur(dashed)( d e)</c>; <c>Semantics.BowLineValidator</c>). The curve is drawn solid.</summary>
    public const string BowLineMalformed = "LYS4074";

    /// <summary>Error: a <c>@slur(dashed)</c> on a note no slur begins on, or a
    /// <c>@tie(dashed)</c> on a note no tie begins on — a rest and one member of a chord
    /// included: the annotation says how the curve that BEGINS on its note is drawn, and there
    /// is none (read off the collect, <c>Semantics.BowLineValidator</c>). Nothing is drawn by it.</summary>
    public const string BowLineWithoutBow = "LYS4075";

    /// <summary>Error: <c>(editorial)</c> on a hairpin or a niente — <c>@cresc(editorial)</c>,
    /// <c>@niente(editorial)</c>: the parentheses are a dynamic LEVEL's, "(p)" (owner-approved
    /// 2026-11-13, grammar evaluation 3; <c>Semantics.EditorialDynamicValidator</c>). The mark
    /// is drawn as the plain one.</summary>
    public const string EditorialNotALevel = "LYS4076";

    /// <summary>Warning: one bar line is given a <c>break</c> by one part or chords track and a
    /// <c>noBreak</c> by another (or <c>pageBreak</c> against <c>noPageBreak</c>). A break is
    /// the score's, taken from every part and chords track of the piece (owner's decision
    /// 2026-11-13), so the two meet: the break wins, and this says so at the word that lost,
    /// naming the other (read off the collect, <c>Semantics.BreakConflictValidator</c>).</summary>
    public const string BreakAgainstNoBreak = "LYS4077";

    /// <summary>Warning: a note <c>@cross</c> moved to the other staff runs, on the laid-out
    /// page, into that staff's own notes — a notehead, a stem, a beam, a rest (owner's decision
    /// 2026-11-13, on a left hand whose moved notes met the right hand's beam and half note).
    /// The page draws what is written, as LilyPond does, and this says so at the note, naming
    /// what it met and the ways out (<c>Semantics.CrossStaffCollisionValidator</c>, which lays
    /// the score out to know; LilyPond says nothing here).</summary>
    public const string CrossStaffRunsIntoOtherStaff = "LYS4078";

    /// <summary>Error: a gesture that bends a note's pitch — <c>@scoop</c>, <c>@plop</c>,
    /// <c>@fall</c>, <c>@doit</c>, <c>@bend(…)</c> — written on a rest (<c>r4@scoop</c>;
    /// 2026-11-14, <c>Semantics.GestureHostValidator</c>). Nothing is drawn or exported
    /// for it.</summary>
    public const string GestureNotOnANote = "LYS4079";

    /// <summary>Error: an <c>@struck</c> with no chord to be struck with — on a single note, on
    /// a whole chord, on a member of a written-out arpeggio, or on every member of its chord
    /// (owner's decision 2026-11-19, Calamo request 31: <c>&lt;gis cis' gis'@struck&gt;</c>;
    /// <c>Music.StruckNotes</c>, <c>Semantics.StruckNoteValidator</c>). The note is drawn and
    /// played as written.</summary>
    public const string StruckWithNothingHeld = "LYS4084";

    /// <summary>Warning: a script (an accent, a staccato, a fermata…) on an empty chord whose next
    /// item is a spacer — <c>c''2 &lt;&gt;@accent s4 d''4</c> (owner's decision 2026-11-20;
    /// <c>Semantics.SpacerScriptValidator</c>). A spacer is no note, so the script goes on to the
    /// next note in every output.</summary>
    public const string ScriptBeforeASpacer = "LYS4085";

    /// <summary>Warning: a tie from an <c>@struck</c> member — <c>&lt;c e g@struck&gt;2~</c> or
    /// <c>&lt;c e g@struck~&gt;</c> (owner's decision 2026-11-20). The page draws it, as LilyPond
    /// does, but the member is let go, so the tie does not sound (MIDI) and MusicXML does not tie
    /// it (<c>Semantics.StruckNoteValidator</c>).</summary>
    public const string TieFromAStruckNote = "LYS4086";

    /// <summary>Error: a syllable a <c>singer</c> line sings in Japanese that a voice singing kana
    /// cannot sing — a word in Latin letters not in <c>Music.LatinKana</c>'s table, a kanji with
    /// no reading (Orecchiante's request 29, 2026-11-27). The voice rests on its note
    /// (<c>Semantics.UnsungSyllableValidator</c>).</summary>
    public const string UnsungSyllable = "LYS4087";

    /// <summary>Lyric error: an expression of the voice written in the wrong place or not in the
    /// vocabulary (Cantoria's request 4, 2026-12-01; <see cref="Music.LyricExpressions"/>) — on a
    /// syllable, an unknown word, a mark the page draws on a note (<c>ゆ@scoop</c>: write it on the
    /// note), a word before a bracket, two of one axis, an amount; on a note, an expression word
    /// (<c>c'4@breathy</c>: write it on the syllable). The parser, and
    /// <c>Semantics.AnnotationNameValidator</c> for a note. The word is not sung.</summary>
    public const string LyricExpression = "LYS4088";

    /// <summary>Lyric error: a lyrics track with no name — <c>lyrics { … }</c>, a score's bare
    /// <c>lyrics</c> row — or one whose name is a header word (<c>language</c>, <c>sings</c>,
    /// <c>singer</c>). A lyrics track always has a name (owner's decision 2026-12-01): parts, singer
    /// lines and score rows refer to it by that name. The parser; such words print and sing nowhere.</summary>
    public const string LyricsNeedsName = "LYS4089";

    /// <summary>Warning: reading the parts a score does not show failed, so the score lacks
    /// the rehearsal marks, tempos, navigation marks, repeats and voltas they write
    /// (Svg.Collector.HarvestFailureWarning; external review 2026-12-21, item 20 — the failure
    /// was swallowed in silence). Not a fault of the file: an error of Lily#'s, said so that
    /// the missing marks are not taken for the file's.</summary>
    public const string StructureHarvestFailed = "LYS4090";

    /// <summary>Error: a span end whose name is not the one the span was opened with —
    /// <c>@8va … @!15ma</c> (owner's decision 2026-10-28: a span is closed by its own name;
    /// <c>Semantics.SpanNames</c>). The quick fix writes the start's name.</summary>
    public const string SpanEndName = "LYS4032";

    /// <summary>Warning: a later voice of a <c>voice { } { }</c> span or a <c>drums { }</c> chart runs
    /// more bars than the span's first voice; the section runs on to its end, the others silent there
    /// (owner's report and decision 2026-10-30; <c>Semantics.VoiceSpanLengthValidator</c>).</summary>
    public const string VoiceRunsPastSpan = "LYS2019";

    /// <summary>Warning: a tuplet's notes sound a length no note value writes (<c>tuplet 3/2 { g8 }</c>,
    /// 1/12 of a whole note) — the bracket holds the wrong notes, as when a scan leaves a note it
    /// covers outside it (owner's question 2026-11-01; <c>Semantics.MeasureValidator.JudgeTuplet</c>).</summary>
    public const string TupletNotANoteValue = "LYS2020";

    /// <summary>Error: a strokes part (<c>strokes NAME { … }</c>, owner's design 2026-11-01) holds
    /// a pitch — a note, a chord, a drum, a <c>q</c> — where only strokes (<c>/4</c>, a bare
    /// value), rests, ties, bar lines and repeat marks may stand (<c>Semantics.StrokesContentValidator</c>).</summary>
    public const string StrokesHoldNoPitch = "LYS2021";

    /// <summary>Warning: a section opens on a <c>partial</c> right after a section played before it ends
    /// on a whole bar, so the pickup is a short bar of its own in the middle of the piece and the beat
    /// stumbles (Zundamon-to-Metan-no-Jikoshoukai, 2026-11-11: a chorus's eighth-note pickup after the
    /// pre-chorus's full last bar; <c>Semantics.MeasureValidator.ReportPickupsAfterWholeBars</c>). A
    /// predecessor ending a pickup short is the split bar <c>SectionBoundaryBars</c> already accepts.</summary>
    public const string PickupAfterAWholeBar = "LYS2022";

    /// <summary>A <c>key</c> written in the music of some parts of a section and not of the
    /// others (a warning): a key in the music is that part's alone, where a <c>time</c> or a
    /// <c>tempo</c> is every part's, so the others stay in the old key and say nothing.</summary>
    public const string KeyChangeInSomeParts = "LYS2023";
    /// <summary>Measure warning: a drum steps chart counting quarters in a compound meter —
    /// <c>steps { hh "x.x. x.x. x.x." }</c> in 6/8 fills the bar with three quarters, each split
    /// in two, where the meter's beat is a dotted quarter split in three. The chart's beat is its
    /// own (docs/drum-steps-design.md §2), so the bar's length cannot tell; the message says to
    /// write <c>steps 4. { }</c>.</summary>
    public const string StepsBeatOffMeter = "LYS2024";

    /// <summary>Chord error: a chord row's sound (<c>midiInstrument</c> or <c>sound</c> at a <c>chords</c> block's head, owner's
    /// decision 2026-12-03) written again with another value. A row sounds one way; the first stands. The message says to
    /// write it once, in a block of its own at the top level.</summary>
    public const string ChordRowSettingConflict = "LYS2025";

    /// <summary>Warning: a key whose signature has more than seven sharps or flats — <c>key des
    /// minor</c> is eight flats, B double-flat in the signature — named with the enharmonic key that
    /// sounds the same (<c>key cis minor</c>, four sharps). Owner's review 2026-10-30: a composed
    /// piece in D-flat minor wrote every A as B double-flat. <c>Semantics.KeyTonicValidator</c>.</summary>
    public const string TheoreticalKey = "LYS4034";

    /// <summary>Warning: a hairpin whose next level goes the other way — <c>@decresc</c> leading to a
    /// louder level than the one it starts from, <c>@cresc</c> to a softer one (owner's review
    /// 2026-10-30: <c>@decresc … @fff</c> after <c>@ff</c>). <c>Semantics.HairpinTargetValidator</c>.</summary>
    public const string HairpinAgainstItsLevel = "LYS4035";

    /// <summary>Lyric error: a syllable's brackets are not a reading — <c>漢[かん]</c> is the
    /// shape (owner's decision 2026-11-08; <see cref="Music.LyricReading"/>): a <c>[</c> after a
    /// space, a reading with no word before it, an empty, nested or unclosed one, or a <c>]</c>
    /// on its own. The syllable still prints as written. The parser.</summary>
    public const string LyricReadingMalformed = "LYS4036";

    /// <summary>Lyric warning: a reading (<c>漢[kan]</c>) is not kana, which the Japanese voices
    /// sing; it is still handed to the voice as written. The parser.</summary>
    public const string LyricReadingNotKana = "LYS4037";

    /// <summary>Lyric error: <c>language</c> names no language of the closed vocabulary
    /// (<see cref="Music.LyricLanguage"/>). The parser.</summary>
    public const string LyricLanguageUnknown = "LYS4038";

    /// <summary>Lyric error: a lyrics track's or row's <c>singer ""</c> names nobody, or its
    /// string names more than one voice (a <c>+</c> in it)
    /// (<see cref="Music.LyricSinger"/>). The parser.</summary>
    public const string SingerEmpty = "LYS4039";

    /// <summary>Lyric error: the word between <c>singer</c> and its name is neither <c>male</c> nor
    /// <c>female</c> (<see cref="Music.LyricSinger.Genders"/>). The parser.</summary>
    public const string SingerGenderUnknown = "LYS4040";

    /// <summary>A <c>singer</c> line with no <c>sings</c> (docs/lyrics-singer-design.md).</summary>
    public const string SingerNeedsSings = "LYS4041";

    /// <summary>A <c>singer … with</c> setting that is not a name and a value
    /// (<c>with breathiness 3 gender -0.2</c>). The parser.</summary>
    public const string SingerSettingMalformed = "LYS4056";

    /// <summary>A fenced text whose opening line is not one Lily# reads: no <c>md</c>, a word
    /// that is none of its own, or one that does not belong where the fence stands
    /// (docs/markdown-text-design.md).</summary>
    public const string FencedTextWord = "LYS4057";

    /// <summary>Something a fenced text writes that the page does not draw — a table, a code
    /// block, a heading or a list until they are built — or a text in a place that prints
    /// none yet (docs/markdown-text-design.md). A warning: it is read, and said.</summary>
    public const string FencedTextNotDrawn = "LYS4058";

    /// <summary>A singer line's <c>up N</c> / <c>down N</c> / <c>octave N</c> / <c>in SECTION …</c>
    /// that cannot be sung as written: no number, an interval that is none, a section the file
    /// does not have (docs/lyrics-singer-design.md §12).</summary>
    public const string SingerPlaceMalformed = "LYS4059";

    /// <summary>A score's <c>staff NAME</c> whose staff cannot be made of that singer's lines:
    /// nobody is called so, a part is, the lines sing one voice of a part, or their music calls
    /// a phrase (docs/lyrics-singer-design.md §13, <c>Editing.SingerParts</c>).</summary>
    public const string SingerNotPrinted = "LYS4060";

    /// <summary>A singer whose own name is a part's (<c>singer lead female sings on lead up 3</c>
    /// beside <c>part lead</c>): a score's <c>staff lead</c> is the part, so what she sings could
    /// not be printed. Not said where the part is her notes written out, sung as it stands
    /// (docs/lyrics-singer-design.md §13).</summary>
    public const string SingerNamedAsPart = "LYS4061";

    /// <summary>Lines of one singer's name that say two genders, or two voices in one language
    /// (a warning): one of them is a slip, or they are two singers.</summary>
    public const string SingerSaidTwoWays = "LYS4062";

    /// <summary>A singer line that says a language its words are not in (a warning):
    /// <c>singer aya english on her</c> where her words are Japanese.</summary>
    public const string SingerLanguageNotTheWords = "LYS4063";

    /// <summary><c>singer … sings NAME</c> where no lyrics track has that name.</summary>
    public const string SingerWordsUnknown = "LYS4042";

    /// <summary><c>singer … sings NAME</c> with no <c>on</c>, and nothing says whose notes it sings.</summary>
    public const string SingerPartUnresolved = "LYS4043";

    /// <summary>Two <c>singer</c> lines giving one part different words in one section, in one
    /// scope. Other words in other sections (<c>in Verse</c>, <c>in Chorus</c>) stand together.</summary>
    public const string SingerDuplicatePart = "LYS4044";

    /// <summary><c>on NAME</c> where NAME is a voice two parts share.</summary>
    public const string SingerVoiceAmbiguous = "LYS4045";

    /// <summary><c>sounds</c> takes voice, instrument or both.</summary>
    public const string StaffSoundUnknown = "LYS4046";

    /// <summary><c>sounds voice</c> or <c>both</c> on a staff whose part no <c>singer</c> line sings.</summary>
    public const string StaffSoundNeedsSinger = "LYS4047";

    /// <summary>A track named <c>on</c>, <c>hum</c> or <c>solfege</c>.</summary>
    public const string LyricsNameReserved = "LYS4048";

    /// <summary>Lyrics written inside a part.</summary>
    public const string LyricsInsidePart = "LYS4049";

    /// <summary>A score row <c>lyrics hum</c>: humming has no words to print.</summary>
    public const string LyricsHumNotPrinted = "LYS4050";

    /// <summary>A lyrics row with no <c>on</c> directly under a staff of several parts.</summary>
    public const string LyricsRowNeedsOn = "LYS4051";

    /// <summary>Every staff of a score is <c>hidden</c>: it would draw nothing.</summary>
    public const string ScoreAllStavesHidden = "LYS4052";

    /// <summary>Warning: the same voice written twice on the same words of a part.</summary>
    public const string SingerRepeated = "LYS4053";

    /// <summary><c>singer … sings on PART</c> with no name, where the part names several tracks
    /// (docs/lyrics-singer-design.md §10).</summary>
    public const string SingerWordsAmbiguous = "LYS4054";

    /// <summary>Warning: a <c>singer</c> line or a score row gives a part a track that part does
    /// not list, where it lists any (docs/lyrics-singer-design.md §10).</summary>
    public const string TrackNotListedByPart = "LYS4055";

    /// <summary>Warning: a drum staff's voices write two different levels at one moment —
    /// <c>@f</c> on the hands' line and <c>@p</c> on the feet's (owner's decision 2026-10-30).
    /// One drummer plays one level; the same level in both lines prints once
    /// (<c>Layout.DynamicEngraver.DrumDoubles</c>), two different ones both print.</summary>
    public const string DrumLevelsConflict = "LYS4033";

    /// <summary>A slur, phrasing slur, tie or hairpin — and, since 2026-09-29, a text spanner,
    /// ottava, pedal or trill span — that breaks the SECTION CARRY RULE
    /// (owner's decisions, 2026-09-28): a span open when a section ends is carried into the
    /// section the form plays next and must end there. Four faults, checked per form, per part
    /// and per play (<c>Svg.Collector.SectionPlayCursor</c>): carried in and not ended in that
    /// next section, a close at a section's start with nothing carried in, carried into a
    /// section the part does not play, and — every family but the tie — carried over
    /// a repeat sign, volta edge or jump. The span is not drawn (a hairpin and the four
    /// mark-paired families are cut at the end of their own section; the mark-paired families
    /// are judged over the score's plays, <c>Svg.Collector.SectionPlays</c>, which has no
    /// "section the part does not play" — that fault is the item-paired families' only).
    /// <para>
    /// ⚠️ ONE CODE, TWO SEVERITIES, as <see cref="UnpairedSpan"/>: a slur, phrasing slur or
    /// hairpin crossing a repeat, volta or jump is FORBIDDEN (for now — the test is
    /// <c>SectionPlayCursor.Carries</c> alone) and is an error; the other three are the
    /// unpaired-span mistakes this rule adds places for, and are warnings like
    /// <see cref="UnpairedSlur"/>. A TIE may cross any of them (owner's second decision of the
    /// day, after the corpus sweep): it is carried to the first note of every play that follows
    /// in the PLAYED order, and a target on another pitch is <see cref="TieTargetMismatch"/>.
    /// A span never carried at all keeps its family's own code (a '(' opened in the last
    /// section and never closed is still LYS4010).
    /// </para></summary>
    public const string SpanAcrossSectionBoundary = "LYS4023";
    /// <summary>Warning: a span that opens exactly ONE unnamed <c>voice { … }</c>. The
    /// block is then entirely transparent — stem forcing needs a second voice, so the
    /// music engraves as if the braces were not there. Someone who wrote it meaning
    /// "polyphonic from here" gets a single-voice score with nothing said. A NAMED lone
    /// voice is exempt: its name is what a <c>lyrics NAME { … }</c> block binds to.</summary>
    public const string LoneVoiceBlock = "LYS4011";
    /// <summary>Error: a slur or a tie with ONE end inside a <c>cue { … }</c> and the other
    /// outside it. LilyPond cannot spell this at all — a cue is a Voice context of its own, and
    /// both the Slur_engraver and the Tie_engraver live in the Voice — so the span it engraves
    /// is not the one that was written. MEASURED on LilyPond 2.26.0 against the four spellings
    /// (probe scratch/cue-span-probe): a slur crossing either way is dropped with
    /// "cannot end slur" / "unterminated slur"; a tie INTO a cue is dropped with
    /// "unterminated tie"; and a tie OUT of a cue is dropped WITHOUT A WORD — that book
    /// engraves byte-for-byte as the same bar with no tie written at all.
    /// <para>
    /// ⚠️ An error rather than a warning because Lily# is pre-release and this is the only
    /// direction that closes later: a spelling accepted today cannot be rejected after books
    /// exist, while `error → warning → drawn` costs nobody anything. Lily# DRAWS the curve
    /// (the renderer pairs across the boundary), so this is not a report of ink that went
    /// missing — it is a report of ink LilyPond will never make.
    /// </para></summary>
    public const string SpanCrossesCueBoundary = "LYS4012";
    /// <summary>Error: a <c>cue { … }</c> inside another <c>cue { … }</c>. LilyPond's cue is
    /// a CONTEXT with one <c>fontSize</c>, so a second one nested inside the first says
    /// nothing the outer one has not already said. Forbidden while the shape is young —
    /// opening it later is cheap, un-opening it is not.</summary>
    public const string NestedCueBlock = "LYS4013";
    /// <summary>Warning: a <c>q</c> chord repetition with no chord before it in its
    /// body — there is nothing to repeat, so it occupies its time silently.
    /// LILYPOND-REF: scm/music-functions.scm:941 expand-repeat-chords! — warning "Bad chord repetition".</summary>
    public const string BadChordRepetition = "LYS4015";
    /// <summary>Error: a <c>voice { … } { … }</c> span inside a <c>cue { … }</c>.
    /// LilyPond can spell it, but the meaning doubles up — a cue is already a voice of its
    /// own — and nothing in Lily# decides which of the two the polyphony forcing belongs to.
    /// Forbidden until there is a book that needs it.</summary>
    public const string VoiceInsideCue = "LYS4014";
    /// <summary>Warning: an annotation on a broken-chord group
    /// (<c>&lt;&lt; … &gt;&gt;@staccato</c>) or on one of its bare pitch members is
    /// not applied — only a dynamic (<c>@f</c>) and a chord name (<c>@chord</c>)
    /// work on the group so far. Surfaced so nothing is dropped in silence.</summary>
    public const string ArpeggioAnnotationUnsupported = "LYS4008";
    /// <summary>An underfull FIRST measure with no `partial` declaration - a
    /// bare anacrusis is indistinguishable from a miscount, so nudge toward
    /// declaring it (which also numbers it as bar 0).</summary>
    public const string PickupWithoutPartial = "LYS2006";

    // Opt-in checks (LYS3xxx): what a `check` line turns on (Semantics.CheckPragma, owner's
    // decision 2026-10-28). The findings are information: a style's rule, not an error.

    /// <summary>Error: a <c>check</c> line that names no check Lily# has, a part the file does not
    /// declare, a part twice, or too few parts for its check.</summary>
    public const string CheckPragma = "LYS3001";

    /// <summary>Information (<c>check voiceLeading</c>): two voices a perfect fifth or an octave
    /// (or unison) apart that both move to the same perfect interval again — parallel fifths or
    /// octaves, contrary motion included.</summary>
    public const string ParallelPerfectIntervals = "LYS3002";

    /// <summary>Information (<c>check voiceLeading</c>): a lower voice above the voice over it.</summary>
    public const string VoiceCrossing = "LYS3003";

    /// <summary>Information (<c>check voiceLeading</c>): two neighbouring upper voices more than an
    /// octave apart, or the lowest two more than a twelfth.</summary>
    public const string VoiceSpacing = "LYS3004";

    /// <summary>Information (<c>check voiceLeading</c>): a voice moving past where its neighbour
    /// just was — the lower above the upper's last note, or the upper below the lower's.</summary>
    public const string VoiceOverlap = "LYS3005";

    /// <summary>Information (<c>check voiceLeading</c>): the outer voices moving the same way into
    /// a perfect fifth or octave with a leap in the top voice — hidden (direct) fifths and octaves.</summary>
    public const string HiddenPerfectInterval = "LYS3006";

    // Tablature warnings (LYS5xxx)

    /// <summary>Tablature warning: a tie conflicts with the assigned string.</summary>
    public const string TabTieStringConflict = "LYS5001";
    /// <summary>Tablature warning: a fret position is out of range for the instrument.</summary>
    public const string TabOutOfRange = "LYS5002";
    /// <summary>Tablature warning: a written string number (<c>\N</c>) cannot fret its pitch
    /// (the fret would be negative or above 24), so it is ignored and the string chosen
    /// again — LilyPond's own answer, which it warns about too ("Requested string for pitch
    /// requires negative fret … Ignoring string request and recalculating",
    /// scm/translation-functions.scm:745-756).</summary>
    public const string TabStringUnplayable = "LYS5003";
    /// <summary>Tablature advice: a tab in another tuning than its part's (<c>tab bass5 melody</c>)
    /// leaves many notes off the strings, and a whole octave or two would put every one on —
    /// written with the tab's octave word (<c>as 8vb</c>), offered as a quick fix (owner's
    /// decision 2026-10-28: the writer chooses; the tab never moves by itself).</summary>
    public const string TabOctaveAdvice = "LYS5004";
    /// <summary>Tablature warning: a slide (<c>@slide</c>, <c>@glissando</c>) between two
    /// single notes that no one string of the tuning plays within the fretboard, so the tab
    /// shows its ends on two strings. A slide is one finger along one string (owner's decision
    /// 2026-11-13, grammar evaluation 4): wherever a string plays both notes the tab keeps
    /// them on it, guitar and bass; this is the case it cannot.</summary>
    public const string TabSlideAcrossStrings = "LYS5005";

    /// <summary>Tab warning: a chord member the strings play, but every string that plays it
    /// already sounds another member — left out of the tab, as LilyPond warns "No string for
    /// pitch" and kills the note (scm/translation-functions.scm determine-frets). It was put
    /// past the fret range or on a taken string in silence (external review 2026-12-21, item 21).</summary>
    public const string TabNoStringForPitch = "LYS5006";

    // Render/score declaration errors (LYS6xxx)

    /// <summary>Render error: a score name was declared more than once.</summary>
    public const string DuplicateScoreName = "LYS6001";

    /// <summary>Render error: a <c>score</c> block holds no render item (no
    /// <c>staff</c> / <c>grandStaff</c> / <c>tab</c> / <c>ossia</c> / <c>chords</c> /
    /// <c>lyrics</c> row), so it engraves a page with no music on it. Reported
    /// rather than shipped, because an empty page looks like a layout failure.</summary>
    public const string EmptyScore = "LYS6002";

    /// <summary>Render error: a book with music (a section) and no <c>score</c> block at all.
    /// The score is the one place a book says what is engraved (owner's decision 2026-10-09):
    /// until then such a book rendered its FIRST part alone and dropped the rest in silence.
    /// The quick fix writes <c>Editing.ScoreSkeleton</c>'s score. A file without sections (a
    /// library of phrases or part headers) is not reported.</summary>
    public const string MissingScore = "LYS6014";

    /// <summary>Render error: a <c>condensedStaff { … }</c> names fewer than two parts.
    /// Condensing one part onto one staff is what <c>staff NAME</c> already is.</summary>
    /// <remarks>
    /// Its own code rather than a reuse of <see cref="EmptyScore"/>: <c>grandStaff</c> drops
    /// an under-filled group silently and lets the score report "its body declares no staff"
    /// about a body that plainly declares one, which names neither the container nor the
    /// rule it broke.
    /// </remarks>
    public const string CondensedStaffNeedsTwoParts = "LYS6003";

    /// <summary>Render error: a <c>condensedStaff { … }</c> contains something other than a
    /// part name — a staff group, or another condensed staff. Everything inside it becomes a
    /// VOICE of the one staff that comes out, and a bracketed group of staves is not a
    /// voice.</summary>
    public const string CondensedStaffBadMember = "LYS6004";

    /// <summary>Render error: a <c>combinedStaff { … }</c> does not name exactly two parts.
    /// Its own code rather than a reuse of <see cref="CondensedStaffNeedsTwoParts"/>: the
    /// rules differ (two or more there, exactly two here) and so does the way out.</summary>
    /// <remarks>
    /// Two is not an arbitrary limit. Combining is defined pairwise — at each moment the
    /// analysis asks what THESE TWO parts are doing relative to each other — and every one
    /// of its answers ("a2", "Solo", "Solo II") names one of two parts.
    /// LILYPOND-REF: scm/part-combiner.scm:339-342 determine-split-list — two event lists.
    /// </remarks>
    public const string CombinedStaffNeedsTwoParts = "LYS6005";

    /// <summary>Render error: a <c>combinedStaff { … }</c> contains something other than a
    /// part name.</summary>
    public const string CombinedStaffBadMember = "LYS6006";

    /// <summary>Render error: a <c>form</c> names no section, so the piece it arranges has
    /// nothing in it. The same failure as <see cref="EmptyScore"/> reached through the OTHER
    /// container: a book engraves what its form sequences, and a form that sequences nothing
    /// engraves nothing.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ The outcome is WORSE than LYS6002's blank page, which is why it needed its own
    /// arm rather than being left to the score check. MEASURED 2026-08-16: with no section
    /// reference anywhere in the form, <c>SvgDocumentContext.Assemble</c> takes its
    /// <c>_pages.Count == 0</c> arm and returns the empty string, so <c>lysc svg</c> writes a
    /// ZERO-BYTE file while printing "Created: … Font embedded: Yes" and exiting 0, and
    /// <c>lysc check</c> said "No errors found."
    /// </para>
    /// <para>
    /// ⚠️ THE REACH, subtracted rather than guessed (HANDOFF §5.0 — "wider than it was" is not
    /// "all of them"). Every form item GRAMMAR §StructureItem allows was enumerated and put
    /// through the engraver, alone and beside a real reference: <b>46 shapes, 16 of which
    /// engrave zero bytes, 15 of them caught here</b> (an empty body; a body holding only
    /// barlines <c>| || |. ! :|</c>, only navigation marks <c>segno fine coda dc ds</c>, only
    /// <c>break</c>/<c>noBreak</c>, only <c>@mark("X")</c>, or only <c>_"text"</c>).
    /// <b>The sixteenth shape — <c>form { [1. A] }</c>, a volta ending that no repeat
    /// opens — is no longer one of them.</b> It NAMES a section, so this check was right to
    /// stay quiet; what was wrong was the ENGRAVER dropping it, and that half is now fixed
    /// (the ending engraves as its plain section, so the body is no longer zero bytes).
    /// The surviving half of that claim is <see cref="VoltaEndingWithoutRepeat"/>.
    /// </para>
    /// <para>
    /// Its own code rather than a reuse of <see cref="EmptyScore"/>, following the reasoning
    /// recorded on <see cref="CondensedStaffNeedsTwoParts"/>: LYS6002's message says "its body
    /// declares no staff", which names neither this container nor the way out. A form is not
    /// fixed by adding a staff — it is fixed by naming a section.
    /// </para>
    /// <para>
    /// ⚠️ "Names a section" counts ALL THREE spellings of a form's section reference — plain
    /// <c>A</c>, silent <c>~A</c>, and a volta alternative <c>[1. A]</c> — by asking
    /// <c>SectionReferenceFinder</c>, which is where that list already lives. A fourth copy of
    /// it here would drift the day a spelling is added (HANDOFF §5.2.1②).
    /// </para>
    /// </remarks>
    public const string EmptyForm = "LYS6007";

    /// <summary>Render WARNING: a volta ending that no repeat block opened —
    /// <c>form { A [1. B] }</c>. It engraves as its plain section, so the number the
    /// author wrote prints nothing at all.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ A WARNING, not an error, and the two halves of that decision come from different
    /// places. What it DOES is LilyPond's, and it is in LP's source, not merely in its
    /// output:
    /// LILYPOND-REF: lily/alternative-sequence-iterator.cc:83-84 — Alternative_sequence_iterator::analyze defaults repeat-count to 1
    /// when no enclosing repeat has set it, so an alternative outside a repeat plays exactly
    /// once and nothing spans a second pass. CONFIRMED on 2.26.0 (2026-08-16):
    /// <c>\alternative { \volta 1 { … } }</c> with no <c>\repeat volta</c> in front of it
    /// renders BYTE-IDENTICALLY to writing the music plainly — no bracket, no number — while
    /// the same book with the <c>\repeat</c> restored hashes differently.
    /// LP itself says nothing; breaking that silence is the Lily# half (user decision,
    /// 2026-08-16), on the same reasoning as <see cref="UsingFileUnreadable"/>: a construct
    /// that draws nothing is worth a word even when the output is right.
    /// </para>
    /// <para>
    /// ⚠️ Measure the shape you are actually asking about. An alternative written with no
    /// volta NUMBER (<c>\alternative { { … } }</c>) does draw a warning out of LP — "missing
    /// volta specification on alternative element" — but that is about the missing number,
    /// not the missing repeat. Reading only that shape gives the opposite answer to the
    /// question this code exists for.
    /// </para>
    /// <para>
    /// ⚠️ THE PREDICATE is the engraver's — a <c>FormAlternativeSyntax</c> with no
    /// <c>FormRepeatBlockSyntax</c> ancestor — and NOT "the form has no repeat block", which
    /// is what the ticket proposed. The weaker rule misses <c>|: A :| B [1. B]</c>, which has
    /// a repeat block and whose ending was dropped just the same, because the ending is a
    /// child of the FORM (measured on the tree: ink and MIDI byte-identical to
    /// <c>|: A :| B B</c>). The legitimate <c>|: A [1. D] :| [2. O]</c> is never accused:
    /// the ending after the <c>:|</c> fills ParseFormRepeatBlock's finalAlternative slot, so
    /// BOTH endings are children of the repeat block (measured, not assumed).
    /// </para>
    /// <para>
    /// ⚠️ Its own code rather than a reuse of <see cref="EmptyForm"/>: LYS6007 says the form
    /// names no section, and this form does name one. It is also not the same severity — the
    /// page LYS6007 describes does not exist, while this one is correct and merely less than
    /// what the author appears to have asked for.
    /// </para>
    /// <para>
    /// Written by <b>0 of 1025</b> books in the tree when this was added (counted by walking
    /// every <c>.lys</c> and applying the predicate above; the same walk found 1019 form
    /// declarations and 16 alternatives, and a positive control of 4 hand-written books was
    /// picked up 4/4 — so the zero is a zero and not a blind instrument).
    /// </para>
    /// </remarks>
    public const string VoltaEndingWithoutRepeat = "LYS6008";

    // LYS6009 (LyricsAttachmentUnbound) and LYS6010 (LyricsAttachmentWrongStaff)
    // are RETIRED — see the class remarks' retired-numbers list.

    /// <summary>Render error: a staff group (<c>grandStaff</c> / <c>staffGroup</c> /
    /// <c>choirStaff</c>) contains something other than a <c>staff</c> item or a
    /// <c>lyrics NAME</c> row. Reported at the member rather than left to the brace
    /// mismatch, for the reason recorded on <see cref="CondensedStaffBadMember"/>:
    /// "Expected 'CloseBrace'" describes the parser's predicament, not the writer's
    /// mistake.</summary>
    public const string StaffGroupBadMember = "LYS6011";

    /// <summary>Render error: a <c>lyrics NAME</c> row with no <c>on</c> inside a staff group
    /// and no plain staff directly above it to be the verse of. A row that says
    /// <c>on PART</c> stands anywhere in the group, on its own band.</summary>
    public const string GroupRowNotBoundToStaffAbove = "LYS6012";

    /// <summary>Render warning: one group places the same lyrics on the same part twice, so
    /// the same words print twice.</summary>
    public const string GroupRowPlacedTwice = "LYS6015";


    // Structure / section-part grid errors (LYS7xxx)

    /// <summary>Structure error: a section-part grid cell was declared more than once.</summary>
    public const string DuplicateCell = "LYS7001";
    /// <summary>Structure error: a chords/lyrics track names the same section twice.</summary>
    public const string DuplicateTrackSection = "LYS7002";

    /// <summary>Structure error: one header sets the same property twice — a part header
    /// (<c>part m { clef bass clef treble }</c>), a score header (<c>score s transpose d
    /// transpose e { … }</c>), or the file's top-level <c>transpose</c> / <c>pitch</c>. Each
    /// property holds ONE value, and which of the two won was not even consistent between
    /// properties — MEASURED: <c>clef bass clef treble</c> engraved as treble (the LAST), while
    /// <c>lines 5 lines 3</c> engraved as five lines (the FIRST, byte-identical to
    /// <c>lines 5</c> alone). Rather than freeze either accident as the rule, the
    /// duplicate is refused.</summary>
    public const string DuplicateHeaderProperty = "LYS7003";

    /// <summary>Track error: <c>lyrics N on T</c> where T names no declared part.</summary>
    public const string SingsTargetUnknown = "LYS7004";

    /// <summary>Track error: <c>chords N for P</c> (a definition or a score row) where P names
    /// no declared part (Semantics.ChordTrackPitch).</summary>
    public const string ChordForUnknown = "LYS7006";

    /// <summary>Track error: two definition blocks of the same chord track name different
    /// <c>for</c> parts — the letters of one track are typed one way. A score row's <c>for</c>
    /// is not this: it says only whose reading that row prints.</summary>
    public const string ChordForConflict = "LYS7007";

    /// <summary>Track error: a lyrics track has the name of a part or of a named voice. A track's
    /// name only names it; who sings is <c>sings</c> (owner's decision 2026-11-10).</summary>
    public const string LyricsNamedAsSinger = "LYS7008";

    // Font warnings (LYS8xxx)
    // (LYS6xxx is already taken by the render/score-declaration band above.)

    /// <summary>Font warning: a font requested for embedding is under an unverified
    /// license (gray) — only clearly-free fonts (OFL/Apache/…) are auto-cleared.</summary>
    public const string FontEmbedLicenseUnclear = "LYS8001";
    /// <summary>Font warning: a font requested for embedding has a restricted fsType
    /// that forbids embedding, so it will not be embedded.</summary>
    public const string FontEmbedForbidden = "LYS8002";
    /// <summary>Font warning: a font requested for embedding is not installed on this
    /// system, so it cannot be embedded.</summary>
    public const string FontNotFound = "LYS8003";

    /// <summary>Font error: a <c>fonts { }</c> entry names a key that is not a text role,
    /// a role group, or a generic family. Refused rather than ignored — a binding nobody
    /// reads looks exactly like one that works.</summary>
    public const string UnknownFontRole = "LYS8004";

    /// <summary>Font warning: one <c>fonts { }</c> block binds the same key twice. The
    /// LAST one takes effect, like every other repeated setting in the language; the
    /// earlier one is named so it is not silently dropped.</summary>
    public const string DuplicateFontBinding = "LYS8005";

    /// <summary>Font error: a <c>fonts { }</c> entry names a key but no face — the value
    /// must be one or more quoted names, or a generic family (<c>serif</c> /
    /// <c>sans</c>).</summary>
    public const string FontBindingMissingValue = "LYS8006";

    /// <summary>Font error: <c>fonts</c> written with a bare value instead of a block —
    /// <c>fonts "Georgia"</c>. Every other metadata keyword takes a bare value, so this is
    /// a plausible first guess and gets the block to write, with the writer's own face name
    /// in it, rather than "Expected 'OpenBrace'".</summary>
    public const string FontsNeedsABlock = "LYS8008";

    /// <summary>Font error: a score references a fonts block name no top-level
    /// <c>fonts NAME { }</c> declares. Refused rather than ignored — a reference that
    /// reaches nothing looks exactly like one that works; the message lists the
    /// declared names.</summary>
    public const string UnknownFontsBlockName = "LYS8009";

    /// <summary>Font error: two top-level <c>fonts NAME { }</c> declarations share a
    /// name, so a reference would bind to whichever the reader finds first — the same
    /// reasoning as a duplicate score name.</summary>
    public const string DuplicateFontsBlockName = "LYS8010";

    /// <summary>Font warning: a named <c>fonts NAME { }</c> block no score references.
    /// A declaration nobody reads looks exactly like one that works — every page just
    /// comes out in the default faces.</summary>
    public const string UnreferencedNamedFonts = "LYS8011";

    /// <summary>Font error: a top-level <c>fonts NAME</c> without a block. A named
    /// block at the top level is a DECLARATION, so it takes a block; the reference
    /// form (<c>fonts NAME</c>, optionally with an override block) lives inside a
    /// score.</summary>
    public const string NamedFontsNeedsABlock = "LYS8012";

    /// <summary>Font error: an unnamed <c>fonts { }</c> inside a score. A score's
    /// fonts item REFERENCES a named top-level block — <c>fonts NAME</c>, or
    /// <c>fonts NAME { role "FACE" }</c> to override part of it for this score.</summary>
    public const string ScoreFontsNeedsAName = "LYS8013";

    /// <summary>Font warning: one score references fonts twice; the LAST one wins,
    /// like every other repeated single-value setting.</summary>
    public const string DuplicateFontsReference = "LYS8014";

    /// <summary>Font error: a size or style attribute (<c>step</c> / <c>size</c> /
    /// <c>bold</c> / <c>italic</c> / <c>regular</c>) written where no role reads it — on a
    /// generic family key (<c>serif step +1</c>: a family is a face table, not a role) or
    /// before any key at all. Refused rather than ignored, the reasoning of
    /// <see cref="UnknownFontRole"/>: an attribute nobody reads looks exactly like one that
    /// works.</summary>
    public const string FontAttributeMisplaced = "LYS8015";

    /// <summary>Font error: a <c>step</c> or <c>size</c> whose value is not a number, or is
    /// outside the range the engraving can set (<c>step</c> −12…+12, <c>size</c>
    /// 0.5…20 staff spaces).</summary>
    public const string FontSizeOutOfRange = "LYS8016";

    /// <summary>Font error: one entry writes both <c>step</c> and <c>size</c>. They answer
    /// the same question two ways — relative to the role's default and absolute — and the
    /// engraving cannot honour both; the writer picks one.</summary>
    public const string FontSizeAndStepBothGiven = "LYS8017";

    /// <summary>Font warning: a size or style attribute on a role whose size or style the
    /// engraving does not read from the plan in this version (<c>TextRoles.PlanReach</c>).
    /// Warned rather than silently ignored — the page would come out unchanged and the
    /// writer would have no way to tell the attribute from one that works.</summary>
    public const string FontAttributeNotFollowed = "LYS8018";

    /// <summary>Font warning: <c>fonts { music "NAME" }</c> names a music font that is not
    /// bundled and whose SMuFL metadata is installed nowhere the specification says to look.
    /// The score is engraved in Emmentaler, and the message lists every place looked —
    /// a warning, as a missing text face is (<see cref="FontNotFound"/>): the page still
    /// comes out, in the default font.</summary>
    public const string MusicFontNotFound = "LYS8019";

    // Paper diagnostics (LYS9xxx)

    /// <summary>Paper error: a <c>paper { }</c> entry names a key that is not in the paper
    /// vocabulary. Refused rather than ignored, the same reasoning as
    /// <see cref="UnknownFontRole"/>: a setting nobody reads looks exactly like one that
    /// works. When the stray key is a unit word (<c>mm</c>), the message shows the glued
    /// spelling (<c>210mm</c>) instead of the vocabulary list.</summary>
    public const string UnknownPaperKey = "LYS9001";

    /// <summary>Paper warning: one <c>paper { }</c> block sets the same key twice. The
    /// LAST one takes effect, like every other repeated setting in the language; the
    /// earlier one is named so it is not silently dropped.</summary>
    public const string DuplicatePaperKey = "LYS9002";

    /// <summary>Paper error: a <c>paper { }</c> entry has no usable value — a key with
    /// nothing after it, a scalar where the key wants a nested spacing block (or the
    /// reverse), or a stray token that is neither a key nor a number.</summary>
    public const string PaperEntryMissingValue = "LYS9003";

    /// <summary>Paper error: a number carries a glued suffix that is not a unit of this
    /// language — the units are <c>mm</c>, <c>cm</c> and <c>in</c>, and a bare number is
    /// staff spaces.</summary>
    public const string UnknownPaperUnit = "LYS9004";

    /// <summary>Paper error: <c>paper</c> written without a block. Mirrors
    /// <see cref="FontsNeedsABlock"/> — the block to write is in the message.</summary>
    public const string PaperNeedsABlock = "LYS9005";

    /// <summary>Paper error: a physical unit on a unitless quantity —
    /// <c>stretchability</c> is a spring flexibility, not a length.</summary>
    public const string PaperUnitOnUnitless = "LYS9006";

    /// <summary>Paper error: a score references a paper block name no top-level
    /// <c>paper NAME { }</c> declares. Mirrors <see cref="UnknownFontsBlockName"/>.</summary>
    public const string UnknownPaperBlockName = "LYS9007";

    /// <summary>Paper error: two top-level <c>paper NAME { }</c> declarations share a
    /// name. Mirrors <see cref="DuplicateFontsBlockName"/>.</summary>
    public const string DuplicatePaperBlockName = "LYS9008";

    /// <summary>Paper warning: a named <c>paper NAME { }</c> block no score references.
    /// Mirrors <see cref="UnreferencedNamedFonts"/>.</summary>
    public const string UnreferencedNamedPaper = "LYS9009";

    /// <summary>Paper error: a top-level <c>paper NAME</c> without a block — a named
    /// declaration takes a block; the reference form lives inside a score. Mirrors
    /// <see cref="NamedFontsNeedsABlock"/>.</summary>
    public const string NamedPaperNeedsABlock = "LYS9010";

    /// <summary>Paper error: an unnamed <c>paper { }</c> inside a score — a score's
    /// paper item references a named top-level block. Mirrors
    /// <see cref="ScoreFontsNeedsAName"/>.</summary>
    public const string ScorePaperNeedsAName = "LYS9011";

    /// <summary>Paper warning: one score references paper twice; the LAST one wins.
    /// Mirrors <see cref="DuplicateFontsReference"/>.</summary>
    public const string DuplicatePaperReference = "LYS9012";

    /// <summary>Paper error: <c>size "NAME"</c> names a paper size that is not in the
    /// table (LilyPond's documented-paper-alist, plus the Lily#-own jisb5). The
    /// message lists every name, so the fix is one read.</summary>
    public const string UnknownPaperSizeName = "LYS9013";

    // Layout diagnostics (LYS91xx) — the `layout { }` block, mirroring the paper ones.

    /// <summary>Layout error: a <c>layout { }</c> entry names a key that is not in the
    /// layout vocabulary (<c>marks</c>, <c>barNumbers</c>). Refused rather than ignored,
    /// <see cref="UnknownPaperKey"/>'s reasoning.</summary>
    public const string UnknownLayoutKey = "LYS9101";

    /// <summary>Layout warning: one <c>layout { }</c> block sets the same key twice; the
    /// LAST one takes effect.</summary>
    public const string DuplicateLayoutKey = "LYS9102";

    /// <summary>Layout error: a <c>layout { }</c> entry's value is not one the key takes —
    /// a key with nothing after it, a word outside the key's vocabulary, an <c>every</c>
    /// with no count (or one below 1), or a stray token after a complete value.</summary>
    public const string LayoutEntryBadValue = "LYS9103";

    /// <summary>Layout error: <c>layout</c> written without a block. Mirrors
    /// <see cref="PaperNeedsABlock"/>.</summary>
    public const string LayoutNeedsABlock = "LYS9104";

    /// <summary>Layout error: a score references a layout block name no top-level
    /// <c>layout NAME { }</c> declares. Mirrors <see cref="UnknownPaperBlockName"/>.</summary>
    public const string UnknownLayoutBlockName = "LYS9105";

    /// <summary>Layout error: two top-level <c>layout NAME { }</c> declarations share a
    /// name. Mirrors <see cref="DuplicatePaperBlockName"/>.</summary>
    public const string DuplicateLayoutBlockName = "LYS9106";

    /// <summary>Layout warning: a named <c>layout NAME { }</c> block no score references.
    /// Mirrors <see cref="UnreferencedNamedPaper"/>.</summary>
    public const string UnreferencedNamedLayout = "LYS9107";

    /// <summary>Layout error: a top-level <c>layout NAME</c> without a block. Mirrors
    /// <see cref="NamedPaperNeedsABlock"/>.</summary>
    public const string NamedLayoutNeedsABlock = "LYS9108";

    /// <summary>Layout error: an unnamed <c>layout { }</c> inside a score — a score's
    /// layout item references a named top-level block. Mirrors
    /// <see cref="ScorePaperNeedsAName"/>.</summary>
    public const string ScoreLayoutNeedsAName = "LYS9109";

    /// <summary>Layout warning: one score references layout twice; the LAST one wins.
    /// Mirrors <see cref="DuplicatePaperReference"/>.</summary>
    public const string DuplicateLayoutReference = "LYS9110";

    // Mix diagnostics (LYS92xx) — the `mix { }` block (docs/mix-engine-design.md §4), the name
    // layer mirroring the layout ones.

    /// <summary>Mix error: a row of a <c>mix { }</c> block names a line the file does not have —
    /// no part (or chord track) of that name. Refused rather than ignored: a row that reaches
    /// nothing looks exactly like one that works.</summary>
    public const string UnknownMixLine = "LYS9201";

    /// <summary>Mix error: a word of a <c>mix { }</c> block that is neither a line nor a
    /// setting where it stands — a value with no setting before it, a line with no name
    /// (<c>voice</c> alone where the file's parts are named).</summary>
    public const string MixRowBadWord = "LYS9202";

    /// <summary>Mix error: a setting's value is not one it takes — <c>volume</c> without a
    /// level in dB (<c>-3dB</c>) or out of the fader's range, <c>pan</c> without a place
    /// (<c>20L</c>, <c>20R</c>, <c>C</c>).</summary>
    public const string MixSettingBadValue = "LYS9203";

    /// <summary>Mix warning: one <c>mix { }</c> block sets the same setting of the same line
    /// twice; the LAST one takes effect.</summary>
    public const string DuplicateMixSetting = "LYS9204";

    /// <summary>Mix error: <c>mix</c> written alone at the top level — it takes a name and a
    /// block. Mirrors <see cref="LayoutNeedsABlock"/>.</summary>
    public const string MixNeedsABlock = "LYS9205";

    /// <summary>Mix error: a score references a mix no top-level <c>mix NAME { }</c> declares.
    /// Mirrors <see cref="UnknownLayoutBlockName"/>.</summary>
    public const string UnknownMixName = "LYS9206";

    /// <summary>Mix error: two top-level <c>mix NAME { }</c> declarations share a name. Mirrors
    /// <see cref="DuplicateLayoutBlockName"/>.</summary>
    public const string DuplicateMixName = "LYS9207";

    /// <summary>Mix error: a top-level <c>mix NAME</c> without a block. Mirrors
    /// <see cref="NamedLayoutNeedsABlock"/>.</summary>
    public const string NamedMixNeedsABlock = "LYS9208";

    /// <summary>Mix error: a score's <c>mix</c> written alone — it names its mix. Mirrors
    /// <see cref="ScoreLayoutNeedsAName"/>.</summary>
    public const string ScoreMixNeedsAName = "LYS9209";

    /// <summary>Mix warning: one score names a mix twice; the LAST one wins. Mirrors
    /// <see cref="DuplicateLayoutReference"/>.</summary>
    public const string DuplicateMixReference = "LYS9210";

    /// <summary>Mix error: a <c>mix { }</c> block with no name, at the top level or in a score.
    /// Every mix has a name (owner's decision 2026-11-28): a score sounds with the one it names,
    /// and with none as written — there is no mix of the file's own for an unnamed block to be.</summary>
    public const string MixNeedsAName = "LYS9211";

    /// <summary>Expression map error: <c>expression { … }</c> with no quoted target — the sound it is for, <c>"PLUGIN/SOUND"</c>, or
    /// <c>"PLUGIN"</c> for all of an instrument's (owner's decisions 2026-12-01; Suonatore docs/expression-design.md).</summary>
    public const string ExpressionNeedsATarget = "LYS9212";

    /// <summary>Expression map error: a word that is no row — <c>dynamics cc N</c> / <c>dynamics velocity</c>, or a technique and its
    /// keyswitch, <c>staccato key 26</c> — or a row's value missing or off its range (0–127).</summary>
    public const string ExpressionRowBadWord = "LYS9213";

    /// <summary>Expression map warning: one map writes the same row twice; the last one is read.</summary>
    public const string ExpressionRowTwice = "LYS9214";
}