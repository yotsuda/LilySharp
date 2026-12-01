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

namespace LilySharp.Core.Syntax.InternalSyntax;

/// <summary>
/// A list of Green nodes (used for children).
/// </summary>
internal sealed class GreenNodeList : GreenNode
{
    private readonly GreenNode[] _nodes;

    public GreenNodeList(GreenNode[] nodes)
        : base(SyntaxKind.None, nodes)
    {
        _nodes = nodes;
    }

    public int Count => _nodes.Length;
    public GreenNode this[int index] => _nodes[index];
}

/// <summary>
/// Base class for syntax nodes (non-token internal nodes).
/// </summary>
internal abstract class GreenSyntaxNode : GreenNode
{
    protected GreenSyntaxNode(SyntaxKind kind, GreenNode?[] children)
        : base(kind, children)
    {
    }
}

/// <summary>
/// Compilation unit - the root node.
/// </summary>
internal sealed class CompilationUnitGreen : GreenSyntaxNode
{
    public CompilationUnitGreen(GreenNode?[] members, SyntaxToken endOfFile)
        : base(SyntaxKind.CompilationUnit, [.. members, endOfFile])
    {
    }
}

/// <summary>
/// A music block: { ... }
/// </summary>
internal sealed class MusicBlockGreen : GreenSyntaxNode
{
    public MusicBlockGreen(SyntaxToken openBrace, GreenNode?[] items, SyntaxToken closeBrace)
        : base(SyntaxKind.MusicBlock, [openBrace, .. items, closeBrace])
    {
    }
}

/// <summary>
/// A pitch with optional octave marks: c, cis', des,,
/// </summary>
internal sealed class PitchGreen : GreenSyntaxNode
{
    public PitchGreen(SyntaxToken pitchToken, GreenNode?[] octaveMarks)
        : base(SyntaxKind.Pitch, [pitchToken, .. octaveMarks])
    {
    }

    /// <summary>
    /// Pitch + articulations (used inside chord brackets for per-pitch annotations
    /// like fingering or ties).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/parser.yy — chord_body grammar accepts post-event
    /// articulations on each pitch.
    /// </remarks>
    public PitchGreen(SyntaxToken pitchToken, GreenNode?[] octaveMarks, GreenNode?[] articulations)
        : base(SyntaxKind.Pitch, [pitchToken, .. octaveMarks, .. articulations])
    {
    }
}

/// <summary>
/// A duration: 4, 8., 16..
/// </summary>
internal sealed class DurationGreen : GreenSyntaxNode
{
    public DurationGreen(SyntaxToken number, GreenNode?[] dots)
        : base(SyntaxKind.Duration, [number, .. dots])
    {
    }
}

/// <summary>
/// A note: pitch + optional duration + optional tremolo + articulations
/// </summary>
internal sealed class NoteGreen : GreenSyntaxNode
{
    public NoteGreen(PitchGreen pitch, DurationGreen? duration, SyntaxToken? tremolo, GreenNode?[] articulations)
        : base(SyntaxKind.Note, [pitch, duration, tremolo, .. articulations])
    {
    }
}

/// <summary>
/// drummap { hh: position 6 notehead x … } — per-score overrides of the
/// built-in drum table. The body tokens are stored verbatim; the red node
/// interprets the entry list (name: key value …).
/// </summary>
internal sealed class DrummapDeclarationGreen : GreenSyntaxNode
{
    public DrummapDeclarationGreen(SyntaxToken keyword, SyntaxToken openBrace, GreenNode?[] tokens, SyntaxToken closeBrace)
        : base(SyntaxKind.DrummapDeclaration, [keyword, openBrace, .. tokens, closeBrace])
    {
    }
}

/// <summary>
/// Error-recovery wrapper for a voice { } opened INSIDE another voice's body
/// (flagged LYS0010): keeps the tokens for full source fidelity while staying
/// a NEUTRAL node — every walker sees the inner notes as plain descendants,
/// so the content INLINES into the enclosing voice instead of spawning a
/// phantom parallel voice.
/// </summary>
internal sealed class NestedVoiceRecoveryGreen : GreenSyntaxNode
{
    public NestedVoiceRecoveryGreen(SyntaxToken voiceKeyword, SyntaxToken? name, GreenNode block)
        : base(SyntaxKind.NestedVoiceRecovery, [voiceKeyword, name, block])
    {
    }
}

/// <summary>
/// A drum note (bd4, sn8, hh): name + optional duration + optional tremolo +
/// articulations — the same trailing shape as NoteGreen.
/// LILYPOND-REF: \drummode note events.
/// </summary>
internal sealed class DrumNoteGreen : GreenSyntaxNode
{
    public DrumNoteGreen(SyntaxToken name, DurationGreen? duration, SyntaxToken? tremolo, GreenNode?[] articulations,
        bool isChordMember = false)
        : base(SyntaxKind.DrumNote, [name, duration, tremolo, .. articulations])
    {
        IsChordMember = isChordMember;
    }

    /// <summary>A member of a chord (<c>&lt;bd hh&gt;</c>), not an item of its own: the music
    /// gather walks INTO a chord (for the marks written on it) and must not collect these as
    /// notes (MeasureCollector.MusicSiteRule). Until 2026-10-11 it did, and every drum chord
    /// drew its drums twice — the chord, then each member as a note of its own.</summary>
    public bool IsChordMember { get; }
}

/// <summary>
/// A rest: r, s, R + optional duration + optional <c>*N</c> measure-count multiplier.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/parser.yy — multi-measure rest grammar (R1*N)
/// LILYPOND-REF: lily/multi-measure-rest.cc — Multi_measure_rest grob
/// The <c>*N</c> multiplier applies only to <c>R</c> (full-measure rest) and
/// expands into N consecutive measure-rests semantically.
/// </remarks>
internal sealed class RestGreen : GreenSyntaxNode
{
    public RestGreen(SyntaxToken restToken, DurationGreen? duration,
                     SyntaxToken? asterisk = null, SyntaxToken? measureCount = null,
                     GreenNode?[]? articulations = null)
        : base(SyntaxKind.Rest, [restToken, duration, asterisk, measureCount, .. articulations ?? []])
    {
    }
}

/// <summary>
/// A chord: <c>&lt; pitch pitch ... &gt;</c> + optional duration + optional tremolo
/// </summary>
internal sealed class ChordGreen : GreenSyntaxNode
{
    public ChordGreen(
        SyntaxToken openAngle,
        GreenNode?[] pitches,
        SyntaxToken closeAngle,
        GreenNode?[] octaveMarks,
        DurationGreen? duration,
        SyntaxToken? tremolo,
        GreenNode?[] articulations)
        : base(SyntaxKind.Chord,
            [openAngle, .. pitches, closeAngle, .. octaveMarks, duration, tremolo, .. articulations])
    {
    }

    /// <summary>
    /// A chord FROM A SHAPE: <c>diagram(SYMBOL SHAPE)</c> + the same tail a <c>&lt;…&gt;</c>
    /// chord takes (owner's decision 2026-09-28, HANDOFF §2 K5). The words between the
    /// parentheses are kept as raw tokens, read the way an <c>@chord(…)</c> argument is
    /// (<see cref="MarkArgument"/> runs); the pitches are not in the tree — they depend on the
    /// tuning of the part that plays the item (<see cref="Music.ShapeChords"/>). The
    /// <c>octaveMarks</c> slot holds marks written after <c>)</c>, which the parser refuses.
    /// </summary>
    public ChordGreen(
        SyntaxToken chordWord,
        SyntaxToken openParen,
        GreenNode?[] shapeTokens,
        SyntaxToken closeParen,
        GreenNode?[] octaveMarks,
        DurationGreen? duration,
        SyntaxToken? tremolo,
        GreenNode?[] articulations)
        : base(SyntaxKind.Chord,
            [chordWord, openParen, .. shapeTokens, closeParen, .. octaveMarks, duration, tremolo, .. articulations])
    {
    }
}

/// <summary>
/// A chord repetition: <c>q</c> + optional duration + optional tremolo +
/// articulations — the same trailing shape as NoteGreen, with the <c>q</c>
/// identifier token in place of a pitch. The previous chord's notes are filled
/// in by the shared resolver at walk time, never in the tree.
/// LILYPOND-REF: scm/music-functions.scm:923-946 expand-repeat-chords!
/// </summary>
internal sealed class ChordRepetitionGreen : GreenSyntaxNode
{
    public ChordRepetitionGreen(
        SyntaxToken qToken,
        GreenNode?[] octaveMarks,
        DurationGreen? duration,
        SyntaxToken? tremolo,
        GreenNode?[] articulations)
        : base(SyntaxKind.ChordRepetition, [qToken, .. octaveMarks, duration, tremolo, .. articulations])
    {
    }
}

/// <summary>
/// A slash note: <c>/</c> + optional duration + optional tremolo + articulations —
/// the same trailing shape as NoteGreen, with the slash token in place of a pitch.
/// A pitchless note drawn as a slash head on the middle staff line (rhythm /
/// comping notation). Silent in playback.
/// </summary>
internal sealed class SlashNoteGreen : GreenSyntaxNode
{
    public SlashNoteGreen(SyntaxToken slashToken, DurationGreen? duration, SyntaxToken? tremolo, GreenNode?[] articulations)
        : base(SyntaxKind.SlashNote, [slashToken, duration, tremolo, .. articulations])
    {
    }
}

/// <summary>
/// A bare duration: a spaced duration standing alone in a music sequence,
/// repeating the previous note, chord or slash with the new length. The tree
/// holds no pitches — the shared resolver maps the node to its original at
/// walk time, like <see cref="ChordRepetitionGreen"/>.
/// LILYPOND-REF: lily/parser.yy music_embedded — "duration post_events" builds
/// a NoteEvent with no pitch property; the preceding note's or chord's pitches
/// are used when typeset (measured 2.26.0: byte-identical to the explicit
/// spelling for a note, for a chord, and across intervening rests).
/// </summary>
internal sealed class BareDurationGreen : GreenSyntaxNode
{
    public BareDurationGreen(DurationGreen duration, SyntaxToken? tremolo, GreenNode?[] articulations)
        : base(SyntaxKind.BareDuration, [duration, tremolo, .. articulations])
    {
    }
}

/// <summary>
/// An arpeggio: <c>&lt;&lt; note note ... &gt;&gt;</c> — the inner notes play in SEQUENCE
/// (each with its own duration), but their octaves anchor to the FIRST note like a chord.
/// An optional duration after <c>&gt;&gt;</c> is the group's target total (auto-tuplet).
/// </summary>
internal sealed class ArpeggioGreen : GreenSyntaxNode
{
    public ArpeggioGreen(
        SyntaxToken openAngles,
        GreenNode?[] members,
        SyntaxToken closeAngles,
        GreenNode?[] octaveMarks,
        DurationGreen? totalDuration,
        GreenNode?[] articulations)
        : base(SyntaxKind.Arpeggio,
            [openAngles, .. members, closeAngles, .. octaveMarks, totalDuration, .. articulations])
    {
    }
}

/// <summary>
/// A scale-degree chord member: a degree number (an <c>IntegerLiteral</c>, or a
/// <c>ScaleDegree</c> token when an accidental is glued on — <c>3</c> / <c>3is</c>)
/// followed by octave marks (<c>7,</c> / <c>5'</c>). Resolved against the chord's
/// root and the current key into an actual pitch. See
/// <see cref="LilySharp.Core.Music.ChordDegrees"/>.
/// </summary>
internal sealed class ScaleDegreeGreen : GreenSyntaxNode
{
    public ScaleDegreeGreen(SyntaxToken degree, GreenNode?[] octaveMarks)
        : base(SyntaxKind.ChordDegree, [degree, .. octaveMarks])
    {
    }
}

/// <summary>
/// A barline: |, ||, |., |:, :| with an optional <c>*N</c> explicit repeat
/// count on a <c>:|</c> end-repeat (e.g. <c>:|*3</c> = play the span 3 times).
/// </summary>
/// <remarks>
/// The <c>*N</c> multiplier reuses the <c>R1*N</c> idiom and applies only to the
/// <c>:|</c> repeat-end barline; it sets the volta-repeat play count (default 2).
/// </remarks>
internal sealed class BarlineGreen : GreenSyntaxNode
{
    public BarlineGreen(SyntaxToken barToken, SyntaxToken? asterisk = null, SyntaxToken? count = null)
        : base(SyntaxKind.Barline, [barToken, asterisk, count])
    {
    }
}

/// <summary>
/// A tie: ~
/// </summary>
internal sealed class TieGreen : GreenSyntaxNode
{
    public TieGreen(SyntaxToken tilde)
        : base(SyntaxKind.Tie, [tilde])
    {
    }
}

/// <summary>
/// Slur markers: ( or )
/// </summary>
internal sealed class SlurGreen : GreenSyntaxNode
{
    public SlurGreen(SyntaxToken parenToken)
        : base(SyntaxKind.Slur, [parenToken])
    {
    }
}

/// <summary>
/// Beam markers: [ or ]
/// </summary>
internal sealed class BeamMarkerGreen : GreenSyntaxNode
{
    public BeamMarkerGreen(SyntaxToken bracketToken)
        : base(SyntaxKind.BeamMarker, [bracketToken]) { }
}

/// <summary>
/// An inline volta ending inside a <c>|: … :|</c> repeat: <c>[1. … ]</c> (or
/// a range/list <c>[1-2. …]</c> / <c>[1,3. …]</c>). Holds the volta number(s)
/// and the ending's music. Distinct from <see cref="FormAlternativeGreen"/>,
/// which references a named section rather than carrying literal music.
/// </summary>
/// <remarks>
/// Slot layout: <c>[</c>, number, separator?, endNumber?, (<c>,</c> number)… of a list's
/// </remarks>
internal sealed class InlineVoltaGreen : GreenSyntaxNode
{
    public InlineVoltaGreen(
        SyntaxToken openBracket,
        SyntaxToken number,
        SyntaxToken? separator,
        SyntaxToken? endNumber,
        SyntaxToken[] morePasses,
        SyntaxToken dot,
        GreenNode?[] items,
        SyntaxToken? closeBracket)
        : base(SyntaxKind.InlineVolta, [openBracket, number, separator, endNumber, .. morePasses, dot, .. items, closeBracket])
    {
    }
}

/// <summary>
/// The <c>]</c> closing a volta ending of a chords row (<see cref="SyntaxKind.VoltaEnd"/>).
/// </summary>
internal sealed class VoltaEndGreen : GreenSyntaxNode
{
    public VoltaEndGreen(SyntaxToken closeBracket)
        : base(SyntaxKind.VoltaEnd, [closeBracket]) { }
}

/// <summary>
/// Property assignment: name: value
/// </summary>
internal sealed class PropertyAssignmentGreen : GreenSyntaxNode
{
    public PropertyAssignmentGreen(SyntaxToken name, SyntaxToken? colon, GreenNode?[] valueTokens)
        : base(SyntaxKind.PropertyAssignment, [name, colon, .. valueTokens])
    {
    }
}

/// <summary>
/// Time signature: time 4/4
/// </summary>
internal sealed class TimeSignatureGreen : GreenSyntaxNode
{
    // In a part/staff header the keyword takes a colon ('time: 4/4'); in the music
    // stream it is a bare command ('time 4/4'), so the colon slot is null there.
    public TimeSignatureGreen(SyntaxToken timeKeyword, SyntaxToken? bang, SyntaxToken? colon, SyntaxToken numerator, SyntaxToken slash, SyntaxToken denominator)
        : base(SyntaxKind.TimeSignature, [timeKeyword, bang, colon, numerator, slash, denominator])
    {
    }

    // Senza misura (time none): just the keyword and the "none" word.
    public TimeSignatureGreen(SyntaxToken timeKeyword, SyntaxToken? bang, SyntaxToken? colon, SyntaxToken noneWord)
        : base(SyntaxKind.TimeSignature, [timeKeyword, bang, colon, noneWord])
    {
    }

    // Additive meter (time 3+2/8): extra (+, int)* tokens follow the first
    // numerator IN SOURCE ORDER, before the slash.
    // A beat grouping (time 7/8 (2+2+3)) follows the denominator: '(' int ('+' int)* ')'.
    public TimeSignatureGreen(SyntaxToken timeKeyword, SyntaxToken? bang, SyntaxToken? colon, GreenNode?[] numeratorTokens, SyntaxToken slash, SyntaxToken denominator, GreenNode?[]? grouping = null)
        : base(SyntaxKind.TimeSignature, [timeKeyword, bang, colon, .. numeratorTokens, slash, denominator, .. grouping ?? []])
    {
    }
}

/// <summary>
/// Tempo declaration: tempo "Allegro" 4 = 120 or tempo 120
/// </summary>
internal sealed class TempoDeclarationGreen : GreenSyntaxNode
{
    // Colon slot is non-null only in a part/staff header ('tempo: 120'); a bare
    // music-stream 'tempo 120' command leaves it null.
    public TempoDeclarationGreen(SyntaxToken tempoKeyword, SyntaxToken? colon, GreenNode?[] values)
        : base(SyntaxKind.TempoDeclaration, [tempoKeyword, colon, .. values])
    {
    }
}

/// <summary>
/// Partial (anacrusis) declaration: partial 4 — the next measure is a pickup of
/// the given duration. The value is a Duration node (number + optional dots), so
/// 'partial 2.' and 'partial 8' reuse the note-duration grammar.
/// </summary>
internal sealed class PartialDeclarationGreen : GreenSyntaxNode
{
    public PartialDeclarationGreen(SyntaxToken partialKeyword, GreenNode duration, SyntaxToken? asterisk = null, SyntaxToken? count = null)
        : base(SyntaxKind.PartialDeclaration, [partialKeyword, duration, asterisk, count])
    {
    }
}

/// <summary>
/// Metadata declaration: title "value" or tempo 120
/// </summary>
internal sealed class MetadataDeclarationGreen : GreenSyntaxNode
{
    public MetadataDeclarationGreen(SyntaxToken keyword, GreenNode?[] valueTokens)
        : base(SyntaxKind.MetadataDeclaration, [keyword, .. valueTokens])
    {
    }
}

/// <summary>
/// Font directive: fonts { KEY VALUE… }
/// </summary>
internal sealed class FontDeclarationGreen : GreenSyntaxNode
{
    public FontDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.FontDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>
/// Paper directive: paper { KEY VALUE… }, tokens kept flat like the font block's.
/// </summary>
internal sealed class PaperDeclarationGreen : GreenSyntaxNode
{
    public PaperDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.PaperDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>
/// Layout directive: layout { KEY VALUE… }, tokens kept flat like the paper block's.
/// </summary>
internal sealed class LayoutDeclarationGreen : GreenSyntaxNode
{
    public LayoutDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.LayoutDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>
/// The file's chord-shape table: chordShapes { Cm7 x35343  G  section Chorus { C x35553 } },
/// tokens kept flat like the layout block's (braces included); the reader
/// (Semantics.ChordShapesDirective) re-joins the chord symbols by adjacency.
/// </summary>
internal sealed class ChordShapesDeclarationGreen : GreenSyntaxNode
{
    public ChordShapesDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.ChordShapesDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>
/// A mix: mix [NAME] { LINE SETTING VALUE… }, or a score's reference mix NAME [{ … }] —
/// tokens kept flat like the layout block's; the reader (Semantics.MixPlanReader) re-joins a
/// value's glued run (-3dB, 20L) by adjacency.
/// </summary>
internal sealed class MixDeclarationGreen : GreenSyntaxNode
{
    public MixDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.MixDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>
/// <c>expression "TARGET" { … }</c>: the word, the quoted target, then the block's tokens FLAT, as a
/// mix's (<see cref="MixDeclarationGreen"/>) — its rows are a reader's (<c>Semantics.ExpressionMaps</c>).
/// </summary>
internal sealed class ExpressionDeclarationGreen : GreenSyntaxNode
{
    public ExpressionDeclarationGreen(SyntaxToken keyword, GreenNode?[] tokens)
        : base(SyntaxKind.ExpressionDeclaration, [keyword, .. tokens])
    {
    }
}

/// <summary>Who sings what: singer [S] sings [NAME] [on PART] (Music.LyricSinger).</summary>
internal sealed class SingerDeclarationGreen : GreenSyntaxNode
{
    public SingerDeclarationGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.SingerDeclaration, tokens)
    {
    }
}

/// <summary>The words a part sings, in its header: lyrics NAME (Music.LyricBindings).</summary>
internal sealed class PartLyricsDeclarationGreen : GreenSyntaxNode
{
    public PartLyricsDeclarationGreen(SyntaxToken keyword, SyntaxToken name)
        : base(SyntaxKind.PartLyricsDeclaration, [keyword, name])
    {
    }
}

/// <summary>The language of the file's lyrics: language japanese (Music.LyricLanguage).</summary>
internal sealed class LanguageDeclarationGreen : GreenSyntaxNode
{
    public LanguageDeclarationGreen(SyntaxToken keyword, SyntaxToken value)
        : base(SyntaxKind.LanguageDeclaration, [keyword, value])
    {
    }
}

/// <summary>A text written as Markdown in a fence (docs/markdown-text-design.md): the one token.</summary>
internal sealed class MarkdownTextGreen : GreenSyntaxNode
{
    public MarkdownTextGreen(SyntaxToken fence)
        : base(SyntaxKind.MarkdownText, [fence])
    {
    }
}

/// <summary>
/// <c>name = { ... }</c> — no Lily# declaration: the parser reports it (LYS0007) and keeps
/// this node so the name still resolves.
/// </summary>
internal sealed class VariableDeclarationGreen : GreenSyntaxNode
{
    public VariableDeclarationGreen(
        SyntaxToken name,
        SyntaxToken equals,
        GreenNode expression)
        : base(SyntaxKind.VariableDeclaration, [name, equals, expression])
    {
    }
}

/// <summary>
/// Phrase declaration: phrase name { ... }
/// </summary>
internal sealed class PhraseDeclarationGreen : GreenSyntaxNode
{
    public PhraseDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken name,
        GreenNode body)
        : base(SyntaxKind.PhraseDeclaration, [keyword, name, body])
    {
    }
}

/// <summary>
/// Part declaration: part name { props }
/// </summary>
internal sealed class PartDeclarationGreen : GreenSyntaxNode
{
    // With body: part name { ... }
    public PartDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken? name,
        SyntaxToken openBrace,
        GreenNode?[] properties,
        SyntaxToken closeBrace)
        : base(SyntaxKind.PartDeclaration, [keyword, name, openBrace, .. properties, closeBrace])
    {
    }

    // Without body: part name
    public PartDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken? name)
        : base(SyntaxKind.PartDeclaration, [keyword, name])
    {
    }

    // With inline display name, no body: part name "display"
    public PartDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken? name,
        SyntaxToken displayName)
        : base(SyntaxKind.PartDeclaration, [keyword, name, displayName])
    {
    }

    // With inline display name and body: part name "display" { props }
    public PartDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken? name,
        SyntaxToken displayName,
        SyntaxToken openBrace,
        GreenNode?[] properties,
        SyntaxToken closeBrace)
        : base(SyntaxKind.PartDeclaration, [keyword, name, displayName, openBrace, .. properties, closeBrace])
    {
    }

    // With a display name AND a short one (`part vn1 "Violin I" "Vn. I"`, 2026-10-13), with or
    // without a body: the short name is the slot after the display name.
    public PartDeclarationGreen(
        SyntaxToken keyword,
        SyntaxToken? name,
        SyntaxToken displayName,
        SyntaxToken shortName,
        SyntaxToken? openBrace,
        GreenNode?[] properties,
        SyntaxToken? closeBrace)
        : base(SyntaxKind.PartDeclaration, openBrace is null
            ? [keyword, name, displayName, shortName]
            : [keyword, name, displayName, shortName, openBrace, .. properties, closeBrace])
    {
    }
}

/// <summary>
/// Variable reference: a bare phrase name. A phrase reference may
/// carry trailing octave marks (<c>Chorus'</c> / <c>Chorus,</c>, same spelling
/// as a pitch's <c>c'</c> / <c>c,</c>) that shift where the movable phrase lands.
/// </summary>
internal sealed class VariableReferenceGreen : GreenSyntaxNode
{
    public VariableReferenceGreen(SyntaxToken name)
        : base(SyntaxKind.VariableReference, [name])
    {
    }

    public VariableReferenceGreen(SyntaxToken name, GreenNode?[] octaveMarks)
        : base(SyntaxKind.VariableReference, [name, .. octaveMarks])
    {
    }
}

/// <summary>
/// Articulation: @staccato, @accent, etc.
/// </summary>
internal sealed class ArticulationGreen : GreenSyntaxNode
{
    // Slots: '@', name, '.', direction, then any tokens the parser REJECTED but
    // still consumed (a second '.up'/'.down' — an error, not a silent drop).
    //
    // dotToken is the '.' of the '.up' / '.down' placement qualifier. It is a
    // slot of its own because a token the parser eats without storing is a token
    // the TREE NO LONGER CONTAINS: `@staccato.up` came back out of the tree as
    // `@staccatoup` (round trip broken, no diagnostic), and — worse — every node
    // after it reported a source position one character too early, because a
    // node's position is the running sum of the green widths before it. That
    // drives data-pos in the SVG, the LSP's jump targets and the layout
    // converter that WRITES .lys back out. HANDOFF §5.2.1⑤.
    public ArticulationGreen(
        SyntaxToken atToken,
        SyntaxToken nameToken,
        SyntaxToken? dotToken = null,
        SyntaxToken? directionToken = null,
        params SyntaxToken[] rejectedTokens)
        : base(SyntaxKind.Articulation, [atToken, nameToken, dotToken, directionToken, .. rejectedTokens])
    {
    }
}

/// <summary>
/// Dynamic mark: \p, \f, \cresc, etc.
/// </summary>
internal sealed class DynamicGreen : GreenSyntaxNode
{
    // Slots: '@', name, '.', direction (or 'subito'), then the '.' and the direction
    // written after a '.subito' (`@p.subito.up`). An editorial level (`@p(editorial)`,
    // 2026-11-13) leaves slots 2-3 empty and holds '(', 'editorial', ')' in 4-6, with the
    // '.' and the direction written after it (`@p(editorial).up`) in 7-8.
    // dotToken exists for the same reason as ArticulationGreen's: see there.
    public DynamicGreen(
        SyntaxToken backslashToken,
        SyntaxToken dynamicToken,
        SyntaxToken? dotToken = null,
        SyntaxToken? directionToken = null,
        params SyntaxToken[] placementAfterSubito)
        : base(SyntaxKind.Dynamic, [backslashToken, dynamicToken, dotToken, directionToken, .. placementAfterSubito])
    {
    }
}

/// <summary>
/// Repeat expression: <c>repeat tremolo 8 { ... }</c> — an abbreviation for notes; a repeat that changes the playing order is the form's
/// <c>|: … :|</c>. (LilyPond's <c>\alternative</c> clause was carried as a fifth slot until
/// 2026-09-17, read by the MIDI alone; the word is an ordinary identifier now.)
/// </summary>
internal sealed class RepeatExpressionGreen : GreenSyntaxNode
{
    public RepeatExpressionGreen(
        SyntaxToken repeatKeyword,
        SyntaxToken repeatType,
        SyntaxToken count,
        MusicBlockGreen body)
        : base(SyntaxKind.RepeatExpression, [repeatKeyword, repeatType, count, body])
    {
    }
}

/// <summary>
/// A percent mark as an item of music: <c>%</c> or <c>%N</c> (docs/percent-repeat-design.md).
/// </summary>
internal sealed class PercentMarkGreen : GreenSyntaxNode
{
    public PercentMarkGreen(SyntaxToken mark)
        : base(SyntaxKind.PercentMarkItem, [mark])
    {
    }
}

/// <summary>
/// A percent repeat: the items of the bars it repeats, the bar line before its first mark, and
/// its marks with the bar lines between them — the source's own nodes in their order, so the
/// grouping moves no position (docs/percent-repeat-design.md §3).
/// </summary>
internal sealed class PercentRepeatGreen : GreenSyntaxNode
{
    public PercentRepeatGreen(GreenNode?[] children)
        : base(SyntaxKind.PercentRepeat, children)
    {
    }
}

/// <summary>
/// A beat repeat: the figure's block, then its marks — the source's own nodes in their order
/// (<c>{ c16 d e f } % % %</c>; docs/percent-repeat-design.md §5).
/// </summary>
internal sealed class BeatRepeatGreen : GreenSyntaxNode
{
    public BeatRepeatGreen(GreenNode figure, GreenNode?[] marks)
        : base(SyntaxKind.BeatRepeat, [figure, .. marks])
    {
    }
}

/// <summary>
/// Parallel expression: <c>&lt;&lt; expr \\ expr &gt;&gt;</c>
/// </summary>
internal sealed class ParallelExpressionGreen : GreenSyntaxNode
{
    public ParallelExpressionGreen(
        SyntaxToken openAngle,
        GreenNode?[] voices,
        SyntaxToken closeAngle)
        : base(SyntaxKind.ParallelExpression, [openAngle, .. voices, closeAngle])
    {
    }
}

/// <summary>
/// Key signature: key c major, key g minor
/// </summary>
internal sealed class KeySignatureGreen : GreenSyntaxNode
{
    public KeySignatureGreen(
        SyntaxToken keyKeyword,
        SyntaxToken? bang,
        GreenNode pitch,
        SyntaxToken mode)
        : base(SyntaxKind.KeySignature, [keyKeyword, bang, pitch, mode])
    {
    }

    // Non-traditional signature: `key custom fis cis …` — the altered pitches
    // in print order. LILYPOND-REF: keyAlterations; MusicXML key-step/key-alter.
    public KeySignatureGreen(
        SyntaxToken keyKeyword,
        SyntaxToken? bang,
        SyntaxToken customWord,
        GreenNode?[] pitches)
        : base(SyntaxKind.KeySignature, [keyKeyword, bang, customWord, .. pitches])
    {
    }
}

/// <summary>
/// Clef declaration: clef treble, clef bass
/// </summary>
internal sealed class ClefDeclarationGreen : GreenSyntaxNode
{
    public ClefDeclarationGreen(
        SyntaxToken clefKeyword,
        SyntaxToken? bang,
        SyntaxToken clefName)
        : base(SyntaxKind.ClefDeclaration, [clefKeyword, bang, clefName])
    {
    }
}

/// <summary>
/// Octave mode directive: <c>octave absolute</c> / <c>octave relative</c>.
/// Switches how <c>'</c>/<c>,</c> marks are resolved.
/// </summary>
internal sealed class OctaveDirectiveGreen : GreenSyntaxNode
{
    public OctaveDirectiveGreen(
        SyntaxToken octaveKeyword,
        SyntaxToken mode)
        : base(SyntaxKind.OctaveDirective, [octaveKeyword, mode])
    {
    }
}

/// <summary>
/// Tuplet expression: tuplet 3/2 { ... }
/// </summary>
internal sealed class TupletExpressionGreen : GreenSyntaxNode
{
    public TupletExpressionGreen(
        SyntaxToken tupletKeyword,
        SyntaxToken numerator,
        SyntaxToken slash,
        SyntaxToken denominator,
        SyntaxToken? appearance,
        GreenNode body)
        : base(SyntaxKind.TupletExpression, [tupletKeyword, numerator, slash, denominator, appearance, body])
    {
    }
}

/// <summary>
/// Grace expression: grace { notes } or acciaccatura { notes }
/// </summary>
internal sealed class GraceExpressionGreen : GreenSyntaxNode
{
    public GraceExpressionGreen(
        SyntaxToken graceKeyword,
        GreenNode body)
        : base(SyntaxKind.GraceExpression, [graceKeyword, body])
    {
    }
}

/// <summary>
/// Cue expression: <c>cue { notes }</c> or <c>cue &lt;clef&gt; { notes }</c>.
/// </summary>
/// <remarks>
/// The clef slot is always present and may be null — <see cref="GreenNode"/>'s child array
/// admits nulls — so the body is always child 2 and no index shifts with the option.
/// </remarks>
internal sealed class CueExpressionGreen : GreenSyntaxNode
{
    public CueExpressionGreen(
        SyntaxToken cueKeyword,
        SyntaxToken? clefKeyword,
        GreenNode body)
        : base(SyntaxKind.CueExpression, [cueKeyword, clefKeyword, body])
    {
    }
}

// ============================================================
// Tablature Green Nodes
// ============================================================

/// <summary>
/// String number annotation: \1, \2, etc.
/// </summary>
internal sealed class StringNumberAnnotationGreen : GreenSyntaxNode
{
    public StringNumberAnnotationGreen(SyntaxToken stringNumber)
        : base(SyntaxKind.StringNumberAnnotation, [stringNumber])
    {
    }
}

// ============================================================
// New Section-Oriented Green Nodes

/// <summary>
/// Section declaration: section Name { ... }
/// </summary>
internal sealed class SectionDeclarationGreen : GreenSyntaxNode
{
    /// <param name="tilde">
    /// The <c>~</c> of <c>section ~A { … }</c>, or null. It means nothing: a declaration takes
    /// no tilde (LYS0033 — the label is hidden at a form reference, <c>form { ~A }</c>), and
    /// the stray token is kept here only so its width stays in the tree. The slot is always
    /// present so the name and the items keep fixed offsets.
    /// </param>
    /// <param name="label">
    /// The quoted label of <c>section A2 "A'" { … }</c>, or null — the text every play of the
    /// section prints unless its form reference writes its own (2026-10-09). Only a top-level
    /// section's label means anything; one inside a part or a track is LYS0039 and kept here
    /// for its width. Always a slot, like the tilde.
    /// </param>
    public SectionDeclarationGreen(
        SyntaxToken sectionKeyword,
        SyntaxToken? tilde,
        SyntaxToken name,
        SyntaxToken? label,
        SyntaxToken openBrace,
        GreenNode?[] items,
        SyntaxToken closeBrace)
        : base(SyntaxKind.SectionDeclaration, [sectionKeyword, tilde, name, label, openBrace, .. items, closeBrace])
    {
    }
}

/// <summary>
/// Include directive: using "file.lys"
/// </summary>
internal sealed class UsingDirectiveGreen : GreenSyntaxNode
{
    public UsingDirectiveGreen(SyntaxToken keyword, SyntaxToken path)
        : base(SyntaxKind.UsingDirective, [keyword, path])
    {
    }
}

/// <summary>
/// Part block inside section: guitar { ... }
/// </summary>
internal sealed class PartBlockGreen : GreenSyntaxNode
{
    public PartBlockGreen(
        SyntaxToken partName,
        GreenNode?[] options,
        GreenNode body)
        : base(SyntaxKind.PartBlock, [partName, .. options, body])
    {
    }
}

/// <summary>
/// Form declaration: <c>form [Name] { ... }</c> — and, inside a score, the score's own
/// <c>form { ... }</c> or its reference <c>form Name</c> (no braces, so both are null).
/// </summary>
internal sealed class FormDeclarationGreen : GreenSyntaxNode
{
    public FormDeclarationGreen(
        SyntaxToken formKeyword,
        SyntaxToken? name,
        SyntaxToken? openBrace,
        GreenNode?[] items,
        SyntaxToken? closeBrace)
        : base(SyntaxKind.FormDeclaration,
            name != null
                ? [formKeyword, name, openBrace, .. items, closeBrace]
                : [formKeyword, openBrace, .. items, closeBrace])
    {
    }
}

/// <summary>
/// Section reference in structure: SectionName, SectionName', SectionName, "label"
/// </summary>
/// <remarks>
/// The trailing octave marks sit BETWEEN the name and the label because that is where
/// the source writes them (<c>B' "reprise"</c>), and a green's slot order IS its text
/// order — every later offset in the file is computed by walking these slots. The name
/// stays at slot 0 so the readers that address it by index keep working; the LABEL is
/// found by KIND (SectionReferenceSyntax.DisplayLabel), since the marks now push it off
/// any fixed index.
/// </remarks>
internal sealed class SectionReferenceGreen : GreenSyntaxNode
{
    public SectionReferenceGreen(SyntaxToken identifier, GreenNode?[] octaveMarks, SyntaxToken? displayLabel = null)
        : base(SyntaxKind.SectionReference, [identifier, .. octaveMarks, displayLabel])
    {
    }
}

/// <summary>
/// Silent section reference in structure: ~SectionName (no label displayed)
/// </summary>
/// <remarks>The name stays at slot 1 — the marks follow it, so
/// <c>SectionReferenceFinder</c>, <c>SectionSymbols</c> and <c>FormWalk</c> keep
/// reading it there.</remarks>
internal sealed class SilentSectionReferenceGreen : GreenSyntaxNode
{
    public SilentSectionReferenceGreen(SyntaxToken tilde, SyntaxToken identifier, GreenNode?[] octaveMarks, SyntaxToken? displayLabel = null)
        : base(SyntaxKind.SilentSectionReference, [tilde, identifier, .. octaveMarks, displayLabel])
    {
    }
}

/// <summary>
/// Custom text in structure: _"text"
/// </summary>
internal sealed class CustomTextGreen : GreenSyntaxNode
{
    public CustomTextGreen(SyntaxToken underscore, SyntaxToken text)
        : base(SyntaxKind.CustomText, [underscore, text])
    {
    }
}

/// <summary>
/// Music mark: @rit, @!rit, @8va, @textSpan("…"), etc.
/// </summary>
internal sealed class MusicMarkGreen : GreenSyntaxNode
{
    public MusicMarkGreen(GreenNode?[] parts)
        : base(SyntaxKind.MusicMark, parts)
    {
    }
}


/// <summary>
/// Repeat block in structure: |: ... :| or |: ... :|*3
/// </summary>
internal sealed class FormRepeatBlockGreen : GreenSyntaxNode
{
    // |: items [1. A] :|*3 [2. B] :| [3. C]. The count is the SAME spelling the inline music
    // stream uses on its own end-repeat bar line (Parser.Music.cs ParseBarline), which is LilyPond's `R1*20`
    // multiplier idiom. It was `x3` until 2026-08-03, which was a second spelling of one thing
    // AND unreachable: the lexer glues `x3` into one identifier, so the parser branch that read
    // it never fired and the count landed as an undefined section reference instead.
    public FormRepeatBlockGreen(
        SyntaxToken repeatStart,
        GreenNode?[] items,
        SyntaxToken repeatEnd,
        GreenNode? finalAlternative,
        SyntaxToken? asterisk,
        SyntaxToken? repeatCount,
        GreenNode?[] furtherAlternatives)
        : base(SyntaxKind.FormRepeatBlock, BuildChildren(repeatStart, items, repeatEnd, finalAlternative, asterisk, repeatCount, furtherAlternatives))
    {
    }

    private static GreenNode?[] BuildChildren(
        SyntaxToken repeatStart,
        GreenNode?[] items,
        SyntaxToken repeatEnd,
        GreenNode? finalAlternative,
        SyntaxToken? asterisk,
        SyntaxToken? repeatCount,
        GreenNode?[] furtherAlternatives)
    {
        var children = new List<GreenNode?> { repeatStart };
        children.AddRange(items);
        children.Add(repeatEnd);
        // ⚠️ THE COUNT SITS ON THE BAR LINE, so it goes in right after it and BEFORE any final
        // ending — `|: A [1. B] :|*3 [2. C]`. Children are in source order or ToFullString
        // reorders the text, which is what the parser round-trip tests read.
        if (asterisk != null)
        {
            children.Add(asterisk);
            children.Add(repeatCount);
        }
        if (finalAlternative != null)
        {
            children.Add(finalAlternative);
        }
        // A THIRD, FOURTH … ending, already interleaved with the ':|' that precedes each one
        // — `|: A [1. B] :| [2. C] :| [3. D]`. Kept as flat children in source order like
        // everything above, which is what lets FormWalk read the block by walking slots
        // rather than by fixed indices, and what keeps ToFullString round-tripping.
        children.AddRange(furtherAlternatives);
        return [.. children];
    }
}



/// <summary>
/// Volta ending in a form: [1. A] or [1-3. A] or [1,3. A] or [1. ~A "label"] or [1. A' B],
/// holding one or more section references under one bracket.
/// </summary>
internal sealed class FormAlternativeGreen : GreenSyntaxNode
{
    // Slot layout, fixed at both ends: [openBracket, number, separator?, endNumber?,
    // (comma, number)… of a list's further passes ([1,3,5.), dot, section…, openEnd?,
    // closeBracket?, annotation?]. Absent slots are null, so the dot is slot 4 unless a list
    // runs past two numbers, and the LAST THREE slots are always the
    // `-` of a `-]`, the `]`, and the `@voltaBracket(…)` glued to it. Each section is an
    // ordinary SectionReference / SilentSectionReference node (octave marks and label
    // included), which is what keeps a range separator — the Comma in `[1,3. B]` — from being
    // read as a mark.
    public FormAlternativeGreen(
        SyntaxToken openBracket,
        SyntaxToken number,
        SyntaxToken? separator,
        SyntaxToken? endNumber,
        SyntaxToken[] morePasses,
        SyntaxToken dot,
        GreenNode?[] sections,
        SyntaxToken? openEnd,
        SyntaxToken? closeBracket,
        GreenNode? annotation)
        : base(SyntaxKind.FormAlternative,
            [openBracket, number, separator, endNumber, .. morePasses, dot, .. sections, openEnd, closeBracket, annotation])
    {
    }
}

/// <summary>
/// Navigation mark: segno, fine, coda, dc, ds, etc.
/// </summary>
internal sealed class NavigationMarkGreen : GreenSyntaxNode
{
    // Simple: segno, fine, coda, dc, ds
    public NavigationMarkGreen(SyntaxToken keyword)
        : base(SyntaxKind.NavigationMark, [keyword])
    {
    }

    // Two parts: to coda, dc al, ds al
    public NavigationMarkGreen(SyntaxToken keyword1, SyntaxToken keyword2)
        : base(SyntaxKind.NavigationMark, [keyword1, keyword2])
    {
    }

    // Three parts: dc al fine, dc al coda, ds al fine, ds al coda
    public NavigationMarkGreen(SyntaxToken keyword1, SyntaxToken keyword2, SyntaxToken keyword3)
        : base(SyntaxKind.NavigationMark, [keyword1, keyword2, keyword3])
    {
    }
}

/// <summary>
/// Render declaration: render Name "file.svg" { ... }
/// </summary>
internal sealed class RenderDeclarationGreen : GreenSyntaxNode
{
    public RenderDeclarationGreen(
        SyntaxToken renderKeyword,
        SyntaxToken? name,
        GreenNode?[] options,
        SyntaxToken openBrace,
        GreenNode?[] items,
        SyntaxToken closeBrace)
        : base(SyntaxKind.RenderDeclaration,
            BuildChildren(renderKeyword, name, options, openBrace, items, closeBrace))
    {
    }

    // The name and the score options (`transpose <pitch>`, `pitch concert`) are
    // all optional and precede the brace, so assemble the child list rather than
    // enumerate every combination. Source order is preserved (the options come after
    // the name, before the brace, in the order written).
    private static GreenNode?[] BuildChildren(
        SyntaxToken renderKeyword, SyntaxToken? name,
        GreenNode?[] options, SyntaxToken openBrace, GreenNode?[] items, SyntaxToken closeBrace)
    {
        var children = new List<GreenNode?> { renderKeyword };
        if (name != null) children.Add(name);
        children.AddRange(options);
        children.Add(openBrace);
        children.AddRange(items);
        children.Add(closeBrace);
        return [.. children];
    }
}

/// <summary>
/// Staff render: staff [clef] partName  or  staff [clef] { partName }
/// (clef defaults to the part definition; braces are optional).
/// </summary>
internal sealed class StaffRenderGreen : GreenSyntaxNode
{
    public StaffRenderGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.StaffRender, tokens)
    {
    }
}

/// <summary>
/// Chord-row render: <c>chords name</c> inside a score — places a chord part as an
/// independent row. Tokens: [chordsKeyword, partName].
/// </summary>
internal sealed class ChordRowRenderGreen : GreenSyntaxNode
{
    public ChordRowRenderGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.ChordRowRender, tokens)
    {
    }
}

/// <summary>
/// Lyrics-row render: <c>lyrics name</c> inside a score — places a lyrics part as
/// an independent row. Tokens: [lyricsKeyword, partName].
/// </summary>
internal sealed class LyricsRowRenderGreen : GreenSyntaxNode
{
    public LyricsRowRenderGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.LyricsRowRender, tokens)
    {
    }
}

/// <summary>
/// Grand staff render: grandStaff { staff staff ... } — the members are
/// <c>staff</c> items and, between them, bound <c>lyrics NAME</c> rows (score =
/// a vertical stack of bands, inside a group as outside — a chorale's words
/// between the sopranos and the altos). A bad member survives as its kept
/// tokens, width-preserving (see Parser.ParseGrandStaffRender).
/// </summary>
internal sealed class GrandStaffRenderGreen : GreenSyntaxNode
{
    public GrandStaffRenderGreen(
        SyntaxToken grandStaffKeyword,
        SyntaxToken openBrace,
        GreenNode[] members,
        SyntaxToken closeBrace)
        : base(SyntaxKind.GrandStaffRender, [grandStaffKeyword, openBrace, ..members, closeBrace])
    {
    }
}

/// <summary>
/// Condensed-staff render: <c>condensedStaff { partA partB … }</c> — bare part names, not
/// <c>staff</c> items, because the result is ONE staff however many parts go in. Before the
/// brace, after the optional clef word: the staff's name and short name, none, one or two strings.
/// </summary>
internal sealed class CondensedStaffRenderGreen : GreenSyntaxNode
{
    public CondensedStaffRenderGreen(
        SyntaxToken condensedStaffKeyword,
        SyntaxToken? clef,
        SyntaxToken[] names,
        SyntaxToken openBrace,
        SyntaxToken[] partNames,
        SyntaxToken closeBrace)
        : base(SyntaxKind.CondensedStaffRender,
               clef is null
                   ? [condensedStaffKeyword, ..names, openBrace, ..partNames, closeBrace]
                   : [condensedStaffKeyword, clef, ..names, openBrace, ..partNames, closeBrace])
    {
    }
}

/// <summary>
/// Combined-staff render: <c>combinedStaff { partA partB }</c> — the same bare part names as
/// <c>condensedStaff</c>, because the result is one staff either way. What differs is that
/// this one MERGES: the parts share a notehead where they agree.
/// </summary>
internal sealed class CombinedStaffRenderGreen : GreenSyntaxNode
{
    public CombinedStaffRenderGreen(
        SyntaxToken combinedStaffKeyword,
        SyntaxToken? clef,
        SyntaxToken[] names,
        SyntaxToken openBrace,
        SyntaxToken[] partNames,
        SyntaxToken closeBrace)
        : base(SyntaxKind.CombinedStaffRender,
               clef is null
                   ? [combinedStaffKeyword, ..names, openBrace, ..partNames, closeBrace]
                   : [combinedStaffKeyword, clef, ..names, openBrace, ..partNames, closeBrace])
    {
    }
}

/// <summary>
/// Ossia render: ossia [clef] { partName }
/// LILYPOND-REF: ly/engraver-init.ly — ossia staves use reduced fontSize
/// </summary>
internal sealed class OssiaRenderGreen : GreenSyntaxNode
{
    public OssiaRenderGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.OssiaRender, tokens)
    {
    }
}

/// <summary>
/// Tab render: tab [tuning] partName  or  tab [tuning] { partName }
/// (tuning defaults to the part definition; braces are optional).
/// </summary>
internal sealed class TabRenderGreen : GreenSyntaxNode
{
    public TabRenderGreen(params SyntaxToken[] tokens)
        : base(SyntaxKind.TabRender, tokens)
    {
    }
}

/// <summary>
/// MIDI part render: partName channel:1 instrument:25
/// </summary>
internal sealed class MidiPartRenderGreen : GreenSyntaxNode
{
    public MidiPartRenderGreen(
        SyntaxToken partName,
        GreenNode?[] options)
        : base(SyntaxKind.MidiPartRender, [partName, .. options])
    {
    }
}

/// <summary>
/// Line break: break
/// </summary>
internal sealed class BreakGreen : GreenSyntaxNode
{
    public BreakGreen(SyntaxToken breakKeyword)
        : base(SyntaxKind.Break, [breakKeyword])
    {
    }
}

/// <summary>
/// <c>pass 2 {</c> / <c>pass 1 3 bare {</c>: music of some passes only begins. Slots: the word,
/// the numbers, <c>bare</c> or null, the brace.
/// </summary>
internal sealed class PassStartGreen : GreenSyntaxNode
{
    public PassStartGreen(SyntaxToken passWord, IReadOnlyList<SyntaxToken> numbers, SyntaxToken? bare, SyntaxToken openBrace)
        : base(SyntaxKind.PassStart, [passWord, .. numbers, bare, openBrace])
    {
    }
}

/// <summary>
/// <c>instrument piccolo</c> / <c>instrument clarinet "Cl. in A"</c> in the music: the part
/// changes instrument here. Slots: the keyword, then the value tokens as a part header's
/// <c>instrument</c> takes them (the words of the preset, hyphen segments, a quoted label).
/// </summary>
internal sealed class InstrumentSwitchGreen : GreenSyntaxNode
{
    public InstrumentSwitchGreen(SyntaxToken keyword, IReadOnlyList<SyntaxToken> values)
        : base(SyntaxKind.InstrumentSwitch, [keyword, .. values])
    {
    }
}

/// <summary>The <c>}</c> that ends music of some passes only.</summary>
internal sealed class PassEndGreen : GreenSyntaxNode
{
    public PassEndGreen(SyntaxToken closeBrace)
        : base(SyntaxKind.PassEnd, [closeBrace])
    {
    }
}

// ================================================================================
// Lyrics
// ================================================================================

/// <summary>
/// A lyrics block: lyrics { syllable syllable | syllable | }
/// </summary>
internal sealed class LyricsBlockGreen : GreenSyntaxNode
{
    // `lyrics [name] { clause } { … }` — the optional name binds the lyrics to a
    // same-named voice or part; each clause is a pair of tokens in source order, the word
    // and its value (`sings part` binds the track to the named part's melody at the
    // DEFINITION, `language english` says what its words are written in). Slot 1 is the
    // name or null, the clauses are pairs from slot 2 (a value that is missing is a null),
    // so the red side reads them by position whatever their order and finds the brace by kind.
    public LyricsBlockGreen(
        SyntaxToken lyricsKeyword,
        SyntaxToken? name,
        SyntaxToken?[] clauses,
        SyntaxToken openBrace,
        GreenNode?[] measures,
        SyntaxToken closeBrace)
        : base(SyntaxKind.LyricsBlock, Slots(lyricsKeyword, name, clauses, openBrace, measures, closeBrace))
    {
    }

    private static GreenNode?[] Slots(SyntaxToken kw, SyntaxToken? name, SyntaxToken?[] clauses,
        SyntaxToken open, GreenNode?[] measures, SyntaxToken close)
    {
        var head = new List<GreenNode?> { kw, name };
        head.AddRange(clauses);
        head.Add(open);
        head.AddRange(measures);
        head.Add(close);
        return head.ToArray();
    }
}

/// <summary>
/// A lyric measure: syllable syllable syllable |
/// </summary>
internal sealed class LyricMeasureGreen : GreenSyntaxNode
{
    public LyricMeasureGreen(GreenNode?[] syllables, SyntaxToken barline)
        : base(SyntaxKind.LyricMeasure, [.. syllables, barline])
    {
    }
}

/// <summary>
/// A verse of a lyric section: <c>verse 1 { syllable syllable | … }</c> — the words for the
/// section's Nth play, so a repeated or reprised section carries different words each time
/// (owner's design 2026-11-01). The header names the play(s): a single number
/// (<c>verse 1 { }</c>), a comma list (<c>verse 1,3 { }</c>), a dash range (<c>verse 1-2 { }</c>),
/// with an optional leading <c>~</c> that HIDES the stanza number while the words still apply
/// (<c>verse ~1 { }</c>). The body is lyric measures, exactly like a plain verse's.
/// </summary>
/// <remarks>Slot layout: the <c>verse</c> word, header tokens (<c>~</c>? number ((<c>,</c>|<c>-</c>)
/// number)*), <c>{</c>, measures…, <c>}</c>. Readers find the header's end by the kind of the
/// <c>{</c> token, never by its text. (Until 2026-11-08 the pre-2026-11-01 bracket <c>[1. … ]</c>
/// was parsed into this shape with <c>[</c> <c>.</c> <c>]</c> in the punctuation slots and an
/// error; dropped so <c>[</c> is free in lyrics.)</remarks>
internal sealed class LyricVerseGreen : GreenSyntaxNode
{
    public LyricVerseGreen(
        SyntaxToken verseWord,
        GreenNode?[] header,
        SyntaxToken openBrace,
        GreenNode?[] measures,
        SyntaxToken? closeBrace)
        : base(SyntaxKind.LyricVerse, [verseWord, .. header, openBrace, .. measures, closeBrace])
    {
    }
}

/// <summary>
/// A lyric syllable: text, melisma (~), or skip (_)
/// </summary>
internal sealed class LyricSyllableGreen : GreenSyntaxNode
{
    public LyricSyllableGreen(SyntaxToken token)
        : base(SyntaxKind.LyricSyllable, [token])
    {
    }
}

/// <summary>
/// An independent chord part block: <c>chords name { c | g:7 c | }</c>. Same chord
/// entry grammar as <see cref="ChordEntryGreen"/>, but carries a (required)
/// name binding it to a chord row placed via <c>chords name</c> in a score. The
/// name sits between the keyword and the brace (mirrors LyricsBlockGreen).
/// </summary>
internal sealed class ChordPartBlockGreen : GreenSyntaxNode
{
    // `chords [name] [for part] { … }` — the optional `for part` pair says whose letters the
    // track is typed in (Semantics.ChordTrackPitch). Present-or-absent slots, as LyricsBlockGreen's
    // `sings`: the red side finds the brace by kind.
    public ChordPartBlockGreen(
        SyntaxToken keyword,
        SyntaxToken? name,
        SyntaxToken openBrace,
        GreenNode?[] items,
        SyntaxToken closeBrace,
        SyntaxToken? forKeyword = null,
        SyntaxToken? forTarget = null)
        : base(SyntaxKind.ChordPartBlock, Slots(keyword, name, forKeyword, forTarget, openBrace, items, closeBrace))
    {
    }

    private static GreenNode?[] Slots(SyntaxToken kw, SyntaxToken? name, SyntaxToken? forKw,
        SyntaxToken? forTarget, SyntaxToken open, GreenNode?[] items, SyntaxToken close)
    {
        var head = new List<GreenNode?> { kw };
        if (name != null) head.Add(name);
        if (forKw != null) head.Add(forKw);
        if (forTarget != null) head.Add(forTarget);
        head.Add(open);
        head.AddRange(items);
        head.Add(close);
        return head.ToArray();
    }
}

/// <summary>
/// A single chord entry inside a <c>chords</c> body: the SYMBOL as it prints
/// (GRAMMAR_AUDIT 8.1) — a glued token run such as <c>Am</c> (one Identifier),
/// <c>F#m</c> (Identifier '#' Identifier) or <c>Cmaj7/E</c>. The tree keeps the
/// tokens in source order; <c>ChordEntrySyntax.SymbolText</c> re-joins them for
/// <c>ChordStructure.TryParseChordEntry</c>, so the block and <c>@chord</c> read
/// one format.
/// </summary>
internal sealed class ChordEntryGreen : GreenSyntaxNode
{
    public ChordEntryGreen(GreenNode?[] tokens)
        : base(SyntaxKind.ChordEntry, tokens)
    {
    }
}

/// <summary>
/// A chord-row slot extension: a lone <c>.</c> in a <c>chords</c> body. The
/// previous entry (or rest) holds through one more slot of the measure's beat
/// grid — <c>| C . . G7 |</c> in 4/4 is C for three beats, then G7.
/// </summary>
internal sealed class ChordExtendGreen : GreenSyntaxNode
{
    public ChordExtendGreen(SyntaxToken dot)
        : base(SyntaxKind.ChordExtend, [dot])
    {
    }
}

/// <summary>
/// Override declaration: override Grob.property = value
/// LILYPOND-REF: lily/context-property.cc (push)
/// </summary>
internal sealed class OverrideDeclarationGreen : GreenSyntaxNode
{
    public OverrideDeclarationGreen(
        SyntaxToken overrideKeyword,
        SyntaxToken grobName,
        SyntaxToken dot,
        SyntaxToken propertyName,
        SyntaxToken equals,
        SyntaxToken value)
        : base(SyntaxKind.OverrideDeclaration, [overrideKeyword, grobName, dot, propertyName, equals, value])
    {
    }
}

/// <summary>
/// Revert declaration: revert Grob.property
/// LILYPOND-REF: lily/context-property.cc (pop)
/// </summary>
internal sealed class RevertDeclarationGreen : GreenSyntaxNode
{
    public RevertDeclarationGreen(
        SyntaxToken revertKeyword,
        SyntaxToken grobName,
        SyntaxToken dot,
        SyntaxToken propertyName)
        : base(SyntaxKind.RevertDeclaration, [revertKeyword, grobName, dot, propertyName])
    {
    }
}

/// <summary>
/// Once modifier: once override/revert ...
/// LILYPOND-REF: lily/context-property.cc (temporary_override)
/// </summary>
internal sealed class OnceModifierGreen : GreenSyntaxNode
{
    public OnceModifierGreen(
        SyntaxToken onceKeyword,
        GreenNode command)
        : base(SyntaxKind.OnceModifier, [onceKeyword, command])
    {
    }
}