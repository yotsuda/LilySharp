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
/// Defines all syntax kinds (tokens and nodes) in LilySharp.
/// </summary>
public enum SyntaxKind : ushort
{
    // === Special ===
    /// <summary>The absence of any syntax kind.</summary>
    None = 0,
    /// <summary>The end-of-file marker token.</summary>
    EndOfFile,
    /// <summary>An unrecognized or invalid token.</summary>
    BadToken,

    // === Trivia ===
    /// <summary>Whitespace trivia between tokens.</summary>
    WhitespaceTrivia,
    /// <summary>A single-line comment trivia.</summary>
    LineCommentTrivia,
    /// <summary>A block comment trivia.</summary>
    BlockCommentTrivia,
    /// <summary>An end-of-line trivia.</summary>
    EndOfLineTrivia,

    // === Literals ===
    /// <summary>An integer literal token.</summary>
    IntegerLiteral,
    /// <summary>
    /// A decimal literal token (<c>0.45</c>, <c>-0.15</c> once the parser folds the sign).
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="IntegerLiteral"/> rather than a widened one, because the
    /// grammar's numbers are mostly NOT reals: a duration, a tuplet ratio, a volta number
    /// and a repeat count are whole by construction, and the places that accept a real are
    /// the value positions (an <c>override</c> value, a part property). Keeping the kinds
    /// apart means every one of those sites says which it takes, instead of accepting
    /// <c>3.5</c> and truncating it somewhere downstream.
    /// </remarks>
    DecimalLiteral,
    /// <summary>A string literal token.</summary>
    StringLiteral,
    /// <summary>A fenced text, whole: the opening backticks and words, the lines, the closing
    /// backticks (docs/markdown-text-design.md).</summary>
    FencedText,

    // === Identifiers ===
    /// <summary>An identifier token.</summary>
    Identifier,

    // === Pitch Names ===
    /// <summary>The pitch-name token <c>c</c>.</summary>
    PitchC,
    /// <summary>The pitch-name token <c>d</c>.</summary>
    PitchD,
    /// <summary>The pitch-name token <c>e</c>.</summary>
    PitchE,
    /// <summary>The pitch-name token <c>f</c>.</summary>
    PitchF,
    /// <summary>The pitch-name token <c>g</c>.</summary>
    PitchG,
    /// <summary>The pitch-name token <c>a</c>.</summary>
    PitchA,
    /// <summary>The pitch-name token <c>b</c>.</summary>
    PitchB,

    // === Accidentals (suffixes, not separate tokens) ===
    // Handled as part of pitch token

    // === Duration ===
    /// <summary>A duration dot (<c>.</c>).</summary>
    Dot,

    // === Structure Keywords (no backslash) ===
    /// <summary>The <c>section</c> keyword.</summary>
    SectionKeyword,
    /// <summary>The <c>form</c> keyword (the piece's play and print order).</summary>
    FormKeyword,
    /// <summary>The <c>using</c> keyword.</summary>
    UsingKeyword,
    /// <summary>The <c>score</c> keyword.</summary>
    ScoreKeyword,
    /// <summary>The <c>part</c> keyword.</summary>
    PartKeyword,
    /// <summary>The <c>staff</c> keyword.</summary>
    StaffKeyword,
    /// <summary>The <c>grandStaff</c> keyword.</summary>
    GrandStaffKeyword,
    /// <summary>The <c>staffGroup</c> keyword (bracket, spanning barlines).</summary>
    StaffGroupKeyword,
    /// <summary>The <c>choirStaff</c> keyword (bracket, disconnected barlines).</summary>
    ChoirStaffKeyword,
    /// <summary>The <c>condensedStaff</c> keyword: several parts, each of which would be
    /// its own staff, put onto ONE staff as separate voices (a condensed score).</summary>
    CondensedStaffKeyword,
    /// <summary>The <c>combinedStaff</c> keyword: exactly two parts put onto one staff and
    /// MERGED — unisons become one notehead, a solo drops the other part's rests.</summary>
    CombinedStaffKeyword,
    /// <summary>The <c>tab</c> keyword.</summary>
    TabKeyword,
    /// <summary>The <c>ossia</c> keyword.</summary>
    OssiaKeyword,
    /// <summary>The <c>voice</c> keyword.</summary>
    VoiceKeyword,
    /// <summary>The <c>phrase</c> keyword.</summary>
    PhraseKeyword,
    /// <summary>The <c>repeat</c> keyword (<c>repeat tremolo</c>).</summary>
    RepeatKeyword,
    /// <summary>The <c>title</c> keyword.</summary>
    TitleKeyword,
    /// <summary>The <c>composer</c> keyword.</summary>
    ComposerKeyword,
    /// <summary>The <c>subtitle</c> keyword.</summary>
    SubtitleKeyword,
    /// <summary>The <c>poet</c> keyword.</summary>
    PoetKeyword,
    /// <summary>The <c>arranger</c> keyword (owner's decision 2026-11-13).</summary>
    ArrangerKeyword,
    /// <summary>The <c>copyright</c> keyword (owner's decision 2026-11-13).</summary>
    CopyrightKeyword,
    /// <summary>The <c>fonts</c> keyword — the block that binds a face per text role.</summary>
    FontsKeyword,
    /// <summary>The <c>paper</c> keyword — the block that sets the page's dimensions.</summary>
    PaperKeyword,
    /// <summary>The <c>layout</c> keyword — the block of score-wide display switches
    /// (<c>markTempo stacked|beside</c>, <c>barNumbers lines|none|every N</c>): a file default
    /// at the top level, a named declaration a score references, like <c>paper</c>.</summary>
    LayoutKeyword,
    /// <summary>The <c>embedded</c> keyword.</summary>
    EmbeddedKeyword,
    /// <summary>The <c>tempo</c> keyword.</summary>
    TempoKeyword,
    /// <summary>The <c>time</c> keyword.</summary>
    TimeKeyword,
    /// <summary>The <c>key</c> keyword.</summary>
    KeyKeyword,
    /// <summary>The <c>clef</c> keyword.</summary>
    ClefKeyword,
    /// <summary>The <c>major</c> keyword.</summary>
    MajorKeyword,
    /// <summary>The <c>minor</c> keyword.</summary>
    MinorKeyword,
    /// <summary>The <c>tuplet</c> keyword.</summary>
    TupletKeyword,
    /// <summary>The <c>treble</c> clef keyword.</summary>
    TrebleKeyword,
    /// <summary>The <c>bass</c> clef keyword.</summary>
    BassKeyword,
    /// <summary>The <c>alto</c> clef keyword.</summary>
    AltoKeyword,
    /// <summary>The <c>tenor</c> clef keyword.</summary>
    TenorKeyword,
    /// <summary>The <c>treble_8</c> clef keyword (G clef sounding an octave lower).</summary>
    Treble8Keyword,
    /// <summary>The <c>soprano</c> clef keyword (C clef on line 1).</summary>
    SopranoKeyword,
    /// <summary>The <c>mezzoSoprano</c> clef keyword (C clef on line 2).</summary>
    MezzoSopranoKeyword,
    /// <summary>The <c>baritone</c> clef keyword (C clef on line 5).</summary>
    BaritoneKeyword,
    /// <summary>The <c>bass_8</c> clef keyword (F clef sounding an octave lower).</summary>
    Bass8Keyword,
    /// <summary>The percussion clef keyword (unpitched percussion clef).</summary>
    PercussionKeyword,
    /// <summary>The <c>treble^8</c> clef keyword (G clef sounding an octave higher).</summary>
    Treble8UpKeyword,
    /// <summary>The <c>grace</c> keyword.</summary>
    GraceKeyword,
    /// <summary>The <c>acciaccatura</c> grace-note keyword.</summary>
    AcciaccaturaKeyword,
    /// <summary>The <c>appoggiatura</c> grace-note keyword.</summary>
    AppoggiaturaKeyword,
    /// <summary>The <c>afterGrace</c> keyword: grace notes AFTER the note before it (LilyPond's
    /// <c>\afterGrace</c>; owner's decision 2026-10-12, grammar feedback A4).</summary>
    AfterGraceKeyword,
    /// <summary>
    /// The <c>cue</c> keyword, which opens a REGION of cue-sized music
    /// (<c>cue { … }</c>, optionally <c>cue &lt;clef&gt; { … }</c>).
    /// </summary>
    /// <remarks>
    /// Named for LilyPond's FEATURE, not its context class: LilyPond's own user-facing
    /// commands are all <c>cue*</c> (<c>cueDuring</c>, <c>cueClef</c>, …) and
    /// <c>CueVoice</c> is the internal context, whose description says it is
    /// "usually left to be created implicitly". Lily# already drops the structural
    /// suffix elsewhere — <c>tab</c> for TabStaff, <c>chords</c> for ChordNames.
    /// See docs/cue-context-design.md §2.
    /// </remarks>
    CueKeyword,
    /// <summary>The <c>lyrics</c> keyword.</summary>
    LyricsKeyword,
    /// <summary>The <c>chords</c> keyword (independent chord part: <c>chords name { ... }</c> plus a score row).</summary>
    ChordsKeyword,
    /// <summary>The <c>strokes</c> keyword (owner's design 2026-11-01): a part of strokes alone —
    /// slash heads, no pitches — <c>strokes name { section A { /4 8 8 4 4 | } }</c>, drawn on a
    /// one-line staff by a score's <c>strokes name</c> item or under a chord row's
    /// <c>chords name plays STROKES</c>, whose chords then sound at the strokes.</summary>
    StrokesKeyword,
    /// <summary>The <c>tuning</c> keyword.</summary>
    TuningKeyword,
    /// <summary>The <c>transpose</c> keyword.</summary>
    TransposeKeyword,
    /// <summary>The <c>octave</c> keyword.</summary>
    OctaveKeyword,
    /// <summary>The <c>pitch</c> keyword (<c>pitch concert</c> / <c>pitch written</c>: whether
    /// the file's note letters are sounding pitches or the pitches the player reads; on a
    /// score header, how that score prints them). See <c>Semantics.ConcertPitch</c>.</summary>
    PitchKeyword,
    /// <summary>The <c>instrument</c> keyword.</summary>
    InstrumentKeyword,
    /// <summary>The <c>break</c> keyword (line break).</summary>
    BreakKeyword,
    /// <summary>The <c>noBreak</c> keyword (forbid a line break here). LilyPond's <c>\noBreak</c>.</summary>
    NoBreakKeyword,
    /// <summary>The <c>pageBreak</c> keyword (force a page break — and the line break it
    /// implies — here). LilyPond's <c>\pageBreak</c>, spelled the way <c>noBreak</c>
    /// spells <c>\noBreak</c>.</summary>
    PageBreakKeyword,
    /// <summary>The <c>noPageBreak</c> keyword (forbid a page break here). LilyPond's
    /// <c>\noPageBreak</c>.</summary>
    NoPageBreakKeyword,
    /// <summary>The <c>partial</c> keyword (anacrusis / pickup measure).</summary>
    PartialKeyword,


    // === Navigation Keywords (structure block) ===
    /// <summary>The <c>segno</c> keyword.</summary>
    SegnoKeyword,
    /// <summary>The <c>fine</c> keyword.</summary>
    FineKeyword,
    /// <summary>The <c>coda</c> keyword.</summary>
    CodaKeyword,
    /// <summary>The <c>dc</c> (da capo) keyword.</summary>
    DcKeyword,
    /// <summary>The <c>ds</c> (dal segno) keyword.</summary>
    DsKeyword,
    /// <summary>The <c>al</c> keyword.</summary>
    AlKeyword,
    /// <summary>The <c>to</c> keyword.</summary>
    ToKeyword,

    // === Mode Keywords ===
    /// <summary>The <c>ionian</c> mode keyword (equivalent to major).</summary>
    IonianKeyword,
    /// <summary>The <c>dorian</c> mode keyword.</summary>
    DorianKeyword,
    /// <summary>The <c>phrygian</c> mode keyword.</summary>
    PhrygianKeyword,
    /// <summary>The <c>lydian</c> mode keyword.</summary>
    LydianKeyword,
    /// <summary>The <c>mixolydian</c> mode keyword.</summary>
    MixolydianKeyword,
    /// <summary>The <c>aeolian</c> mode keyword.</summary>
    AeolianKeyword,
    /// <summary>The <c>locrian</c> mode keyword.</summary>
    LocrianKeyword,

    // === Rest ===
    /// <summary>The rest token <c>r</c>.</summary>
    RestR,
    /// <summary>The spacer-rest token <c>s</c>.</summary>
    RestS,
    /// <summary>The full-measure rest token <c>R</c>.</summary>
    RestR_Full,

    // === String Number (for tablature) ===
    /// <summary>A tablature string number (<c>\1</c> through <c>\6</c>).</summary>
    StringNumber,

    // === Punctuation ===
    /// <summary>An opening brace <c>{</c> token.</summary>
    OpenBrace,
    /// <summary>A closing brace <c>}</c> token.</summary>
    CloseBrace,
    /// <summary>An opening parenthesis <c>(</c> token.</summary>
    OpenParen,
    /// <summary>A closing parenthesis <c>)</c> token.</summary>
    CloseParen,
    /// <summary>An opening angle bracket <c>&lt;</c> token.</summary>
    OpenAngle,
    /// <summary>A closing angle bracket <c>&gt;</c> token.</summary>
    CloseAngle,
    /// <summary>An opening square bracket <c>[</c> token.</summary>
    OpenBracket,
    /// <summary>A closing square bracket <c>]</c> token.</summary>
    CloseBracket,
    /// <summary>A bar-line <c>|</c> token.</summary>
    Bar,
    /// <summary>A double bar-line <c>||</c> token.</summary>
    DoubleBar,
    /// <summary>A final bar-line <c>|.</c> token.</summary>
    FinalBar,
    /// <summary>A repeat-start bar-line <c>|:</c> token.</summary>
    RepeatStartBar,
    /// <summary>A repeat-end bar-line <c>:|</c> token.</summary>
    RepeatEndBar,
    /// <summary>A back-to-back repeat bar-line <c>:|:</c> token (end-then-start,
    /// rendered as the RepeatBoth glyph with dots on both sides).</summary>
    RepeatBothBar,
    // LineBreakBar removed - use BreakKeyword instead
    /// <summary>A tilde <c>~</c> token (tie).</summary>
    Tilde,
    /// <summary>A plus <c>+</c> token (additive meters, e.g. <c>time 3+2/8</c>).</summary>
    Plus,
    /// <summary>A dashed bar-line <c>!</c> token (LilyPond <c>\bar "!"</c>).</summary>
    DashedBar,
    /// <summary>An asterisk <c>*</c> token (multi-measure rest count, e.g. <c>R1*N</c>).</summary>
    Asterisk,
    /// <summary>A colon <c>:</c> token.</summary>
    Colon,
    /// <summary>A tremolo-beam suffix (<c>:8</c>, <c>:16</c>, <c>:32</c>).</summary>
    TremoloSuffix,
    /// <summary>An equals <c>=</c> token.</summary>
    Equals,
    /// <summary>A slash <c>/</c> token.</summary>
    Slash,
    /// <summary>An at-sign <c>@</c> token.</summary>
    At,
    /// <summary>An underscore <c>_</c> token.</summary>
    Underscore,
    /// <summary>A backslash <c>\</c> token.</summary>
    Backslash,
    /// <summary>A comma <c>,</c> token.</summary>
    Comma,
    /// <summary>A minus <c>-</c> token.</summary>
    Minus,
    /// <summary>An apostrophe <c>'</c> token.</summary>
    Apostrophe,
    /// <summary>A dollar-sign <c>$</c> token.</summary>
    Dollar,
    /// <summary>A scale-degree number with a glued accidental (chord degree
    /// notation, e.g. <c>3is</c> / <c>3es</c> inside <c>&lt;d 3is 5&gt;</c>). A plain
    /// degree number stays an <see cref="IntegerLiteral"/>.</summary>
    ScaleDegree,
    /// <summary>A double opening angle <c>&lt;&lt;</c> token (parallel-music start).</summary>
    DoubleOpenAngle,
    /// <summary>A double closing angle <c>&gt;&gt;</c> token (parallel-music end).</summary>
    DoubleCloseAngle,

    // Articulation/ornament names (staccato, tr, mordent, cresc, dim, …) are no
    // longer reserved keywords: they are written as '@name' and resolved from text
    // by ArticulationRegistry / the mark registry. Only the dynamic level marks
    // below remain distinct tokens (some share spelling with pitch letters).

    // === Override/Revert Keywords (no backslash, follows LilySharp convention) ===
    /// <summary>The <c>override</c> keyword.</summary>
    OverrideKeyword,
    /// <summary>The <c>revert</c> keyword.</summary>
    RevertKeyword,
    /// <summary>The <c>once</c> keyword.</summary>
    OnceKeyword,

    // === Dynamics (with backslash) ===
    /// <summary>The <c>\ppp</c> dynamic token (pianississimo).</summary>
    DynamicPPP,
    /// <summary>The <c>\pp</c> dynamic token (pianissimo).</summary>
    DynamicPP,
    /// <summary>The <c>\p</c> dynamic token (piano).</summary>
    DynamicP,
    /// <summary>The <c>\mp</c> dynamic token (mezzo-piano).</summary>
    DynamicMP,
    /// <summary>The <c>\mf</c> dynamic token (mezzo-forte).</summary>
    DynamicMF,
    /// <summary>The <c>\f</c> dynamic token (forte).</summary>
    DynamicF,
    /// <summary>The <c>\ff</c> dynamic token (fortissimo).</summary>
    DynamicFF,
    /// <summary>The <c>\fff</c> dynamic token (fortississimo).</summary>
    DynamicFFF,

    // === Nodes: Top Level ===
    /// <summary>The compilation-unit root node.</summary>
    CompilationUnit,
    /// <summary>A metadata declaration node.</summary>
    MetadataDeclaration,
    /// <summary>A font directive declaration node.</summary>
    FontDeclaration,
    /// <summary>A paper directive declaration node (<c>paper { KEY VALUE… }</c>).</summary>
    PaperDeclaration,
    /// <summary>A layout directive declaration node (<c>layout { KEY VALUE… }</c>).</summary>
    LayoutDeclaration,
    /// <summary>The file's chord-shape table (<c>chordShapes { Cm7 x35343  section A { … } }</c>),
    /// a top-level block (owner's decision 2026-10-31).</summary>
    ChordShapesDeclaration,
    /// <summary>A mix (<c>mix [NAME] { melody volume -3dB pan 20L }</c>): how loud each line
    /// sounds and where it stands — a file default at the top level, a named declaration a
    /// score references, like <c>layout</c> (docs/mix-engine-design.md §4).</summary>
    MixDeclaration,
    /// <summary>An expression map (<c>expression "HALion Sonic/Solo Violin" { dynamics cc 11  staccato key 26 }</c>):
    /// what a VST3 sound does with the score's marks — read by Suonatore alone (owner's decisions 2026-12-01).</summary>
    ExpressionDeclaration,
    /// <summary>The language of the file's lyrics (<c>language japanese</c>).</summary>
    LanguageDeclaration,
    /// <summary>Who sings what, at the top level of a file (<c>singer female sings words on sop</c>).</summary>
    SingerDeclaration,
    /// <summary>A text written as Markdown in a fence: at the top level, in a section, in a score.</summary>
    MarkdownText,
    /// <summary>The words a part sings, in its header (<c>part sop { lyrics words }</c>).</summary>
    PartLyricsDeclaration,
    /// <summary>A <c>name = { ... }</c> node: no Lily# declaration, kept after its error (LYS0007).</summary>
    VariableDeclaration,
    /// <summary>A phrase declaration node (<c>phrase name { ... }</c>).</summary>
    PhraseDeclaration,
    /// <summary>A part declaration node (<c>part name { props }</c>).</summary>
    PartDeclaration,
    /// <summary>A variable reference node.</summary>
    VariableReference,

    // === Nodes: Sections, Forms, Scores ===
    /// <summary>A section declaration node (<c>section Name { ... }</c>).</summary>
    SectionDeclaration,
    /// <summary>A form declaration node (<c>form Name { ... }</c>).</summary>
    FormDeclaration,
    /// <summary>A using directive node (<c>using "file.lys"</c>).</summary>
    UsingDirective,
    /// <summary>A render declaration node (<c>render Name "file.svg" { ... }</c>).</summary>
    RenderDeclaration,
    /// <summary>A part block node (e.g. <c>guitar { ... }</c> inside a section).</summary>
    PartBlock,
    /// <summary>A lyrics block node (<c>lyrics { ... }</c> inside a section).</summary>
    LyricsBlock,
    /// <summary>A lyric measure node (<c>syllable syllable |</c> inside lyrics).</summary>
    LyricMeasure,
    /// <summary>A single lyric syllable node.</summary>
    LyricSyllable,
    /// <summary>A verse inside a lyric section — the words for the section's Nth play:
    /// <c>verse 1 { syllables | } verse 2 { syllables | }</c> (owner's design 2026-11-01).</summary>
    LyricVerse,
    /// <summary>A chord-names block node (<c>chordnames { ... }</c> inside a section).</summary>
    ChordNamesBlock,
    /// <summary>A chord part block node (<c>chords name { ... }</c> inside a section; an independent chord part).</summary>
    ChordPartBlock,
    /// <summary>A chord entry node — the symbol as it prints (<c>Am</c>, <c>G7</c>,
    /// <c>F#m7-5/C#</c>), a glued token run inside a <c>chords</c> body.</summary>
    ChordEntry,
    /// <summary>A chord-row slot extension (<c>.</c> inside a <c>chords</c> body):
    /// the previous entry holds through one more slot of the measure's beat grid.</summary>
    ChordExtend,
    /// <summary>A staff render node (<c>staff { guitar }</c> inside render).</summary>
    StaffRender,
    /// <summary>A grand-staff render node (<c>grandStaff { staff staff }</c> inside render).</summary>
    GrandStaffRender,
    /// <summary>A condensed-staff render node (<c>condensedStaff { fl1 fl2 }</c> inside
    /// score): the named parts share ONE staff, one voice each.</summary>
    CondensedStaffRender,
    /// <summary>A combined-staff render node (<c>combinedStaff { fl1 fl2 }</c> inside
    /// score): two parts share one staff and are COMBINED where they agree.</summary>
    CombinedStaffRender,
    /// <summary>A tablature render node (<c>tab guitar { guitar }</c> inside render).</summary>
    TabRender,
    /// <summary>An ossia render node (<c>ossia treble { alternative }</c> inside render).</summary>
    OssiaRender,
    /// <summary>A chord-row render node (<c>chords name</c> inside score; places a chord part as a row).</summary>
    ChordRowRender,
    /// <summary>A lyrics-row render node (<c>lyrics name</c> inside score; places a lyrics part as a row).</summary>
    LyricsRowRender,
    /// <summary>A MIDI part render node (<c>guitar channel:1</c> inside render).</summary>
    MidiPartRender,
    // === Nodes: Structure Block Items ===
    /// <summary>A section reference node (a section name in a structure).</summary>
    SectionReference,
    /// <summary>A silent section reference node (<c>~section name</c>, no label).</summary>
    SilentSectionReference,
    /// <summary>A custom-text node (<c>_"text"</c> in a structure).</summary>
    CustomText,
    /// <summary>A structure repeat block node (<c>|: ... :|</c> in a structure).</summary>
    FormRepeatBlock,
    /// <summary>A structure alternative node (<c>1. A, 2. B</c> in a structure).</summary>
    FormAlternative,
    /// <summary>A navigation mark node — a bare landmark word (<c>segno</c>, <c>fine</c>,
    /// <c>coda</c>, <c>to coda</c>, <c>dc</c>, <c>ds al fine</c>, …).</summary>
    NavigationMark,
    /// <summary>A music mark node — an <c>@</c> annotation that names a mark or a span
    /// (<c>@rit</c>, <c>@!rit</c>, <c>@8va</c>, <c>@sustain</c>, <c>@textSpan("…")</c>).</summary>
    MusicMark,

    // === Nodes: Music Content ===
    /// <summary>A music block node.</summary>
    MusicBlock,

    // === Nodes: Notes and Rests ===
    /// <summary>A note node.</summary>
    Note,
    /// <summary>A drum-kit note node (e.g. <c>bd4</c>, <c>sn8</c>, <c>hh</c>; resolved via DrumNameRegistry).</summary>
    DrumNote,
    /// <summary>A nested-voice recovery node (an erroneous <c>voice{}</c> inside a voice body whose content is inlined).</summary>
    NestedVoiceRecovery,
    /// <summary>A drum-map declaration node (<c>drummap { hh: position 6 notehead x … }</c>).</summary>
    DrummapDeclaration,
    /// <summary>The <c>drummap</c> keyword.</summary>
    DrummapKeyword,
    /// <summary>A rest node.</summary>
    Rest,
    /// <summary>A chord node.</summary>
    Chord,
    /// <summary>A chord-repetition node (<c>q</c>): repeats the previous chord's
    /// notes with its own duration and post-events.
    /// LILYPOND-REF: scm/music-functions.scm expand-repeat-chords!</summary>
    ChordRepetition,
    /// <summary>A slash note (<c>/4</c>): a pitchless note drawn as a slash head on
    /// the middle staff line — rhythm (comping) notation. Silent in playback.</summary>
    SlashNote,
    /// <summary>A bare-duration node (<c>c4 4</c>, <c>&lt;c e g&gt;4 4</c>, <c>/4 4</c>):
    /// repeats the previous note, chord or slash with its own duration.
    /// LILYPOND-REF: lily/parser.yy music_embedded — a duration alone makes a
    /// pitchless NoteEvent whose pitch is the preceding note's or chord's.</summary>
    BareDuration,
    /// <summary>An arpeggio node (<c>&lt;&lt; c e g &gt;&gt;</c>): sequential notes with
    /// chord-style octave anchoring to the first note.</summary>
    Arpeggio,
    /// <summary>A pitch node.</summary>
    Pitch,
    /// <summary>A scale-degree chord member (<c>3</c> / <c>3is</c> / <c>7,</c>): a
    /// degree number, optional glued accidental, and octave marks.</summary>
    ChordDegree,
    /// <summary>A duration node.</summary>
    Duration,

    // === Nodes: Articulations ===
    /// <summary>An articulation node.</summary>
    Articulation,
    /// <summary>A dynamic node.</summary>
    Dynamic,

    // === Nodes: Other Music ===
    /// <summary>A bar-line node.</summary>
    Barline,
    /// <summary>A line-break node.</summary>
    Break,
    /// <summary>Where music of some passes only begins: <c>pass 2 {</c> (docs/eval4-features-design.md §3).</summary>
    PassStart,
    /// <summary>The <c>}</c> that ends music of some passes only.</summary>
    PassEnd,
    /// <summary>An instrument change in the music: <c>instrument piccolo</c> (docs/eval4-features-design.md §1).</summary>
    InstrumentSwitch,
    /// <summary>A tie node.</summary>
    Tie,
    /// <summary>A slur node.</summary>
    Slur,
    /// <summary>A beam marker node.</summary>
    BeamMarker,

    // === Nodes: Repeat and Parallel ===
    /// <summary>A repeat expression node.</summary>
    RepeatExpression,
    /// <summary>A parallel expression node.</summary>
    ParallelExpression,
    /// <summary>An inline volta node (<c>[1. ...]</c> inline volta ending inside a <c>|: :|</c> repeat).</summary>
    InlineVolta,
    /// <summary>The <c>]</c> that closes a volta ending opened in a chords row, where an ending
    /// is a pair of marks among the row's items and not a node around them.</summary>
    VoltaEnd,

    // === Nodes: Properties ===
    /// <summary>A property assignment node.</summary>
    PropertyAssignment,
    /// <summary>A time-signature node.</summary>
    TimeSignature,
    /// <summary>A tempo declaration node.</summary>
    TempoDeclaration,
    /// <summary>A partial (anacrusis / pickup measure) declaration node.</summary>
    PartialDeclaration,
    /// <summary>A key-signature node.</summary>
    KeySignature,
    /// <summary>A clef declaration node.</summary>
    ClefDeclaration,
    /// <summary>An octave directive node.</summary>
    OctaveDirective,

    // === Nodes: Tuplet and Grace ===
    /// <summary>A tuplet expression node.</summary>
    TupletExpression,
    /// <summary>A grace expression node.</summary>
    GraceExpression,
    /// <summary>A cue expression node: <c>cue { … }</c> / <c>cue &lt;clef&gt; { … }</c>.</summary>
    CueExpression,

    // === Nodes: Tablature ===
    /// <summary>A tablature staff declaration node.</summary>
    TabStaffDeclaration,
    /// <summary>A string-number annotation node.</summary>
    StringNumberAnnotation,

    // === Nodes: Override/Revert ===
    /// <summary>An override declaration node (<c>override Grob.property = value</c>).</summary>
    OverrideDeclaration,
    /// <summary>A revert declaration node (<c>revert Grob.property</c>).</summary>
    RevertDeclaration,
    /// <summary>A once modifier node (<c>once override/revert ...</c>).</summary>
    OnceModifier,

    // === Drums ===
    /// <summary>The <c>drums</c> word opening a drum chart, <c>drums { hats  back  kick }</c>.
    /// Lexed as an identifier and re-kinded by the parser, so <c>drums</c> stays an ordinary
    /// name everywhere else.</summary>
    DrumsOpener,
    /// <summary>The <c>up</c> / <c>down</c> word before a line of a drum chart, overriding
    /// the stem side its kit pieces would take (hands up, feet down).</summary>
    DrumsLineDirection,

    // === Passes (docs/eval4-features-design.md §3) ===
    /// <summary>The <c>pass</c> word opening music of some passes only, <c>pass 2 { … }</c>.
    /// Lexed as an identifier and re-kinded by the parser (only before a number), so
    /// <c>pass</c> stays an ordinary name everywhere else.</summary>
    PassOpener,

    // === Percent repeat (docs/percent-repeat-design.md) ===
    /// <summary>A percent mark token, <c>%</c> or <c>%N</c>: one repetition of the N bars
    /// written before it.</summary>
    PercentMark,
    /// <summary>A percent mark as an item of music. Inside a <see cref="PercentRepeat"/> it is
    /// one repetition; standing alone it is one the parser could not group with the bars it
    /// repeats, and the validator says why.</summary>
    PercentMarkItem,
    /// <summary>A percent repeat: the bars it repeats, then its marks (<c>c4 d e f | % | %</c>),
    /// the source's own nodes grouped in their order.</summary>
    PercentRepeat,
    /// <summary>A beat repeat: a figure shorter than a bar in braces, then one <c>%</c> a
    /// repetition, inside the bar (<c>{ c16 d e f } % % %</c>; owner's decision 2026-11-19,
    /// Calamo's request 27).</summary>
    BeatRepeat,

    // === Drum steps (docs/drum-steps-design.md) ===
    /// <summary>The drum naming a row of a steps chart, <c>steps { hh "x.x. x.x." }</c> —
    /// lexed as an identifier and re-kinded by the parser, so no reader takes it for a note.</summary>
    StepsRowName,
    /// <summary>The beat a steps chart's groups each fill, <c>steps 4. { … }</c> (the number
    /// and its dot), re-kinded by the parser.</summary>
    StepsBeat,
    /// <summary>The steps of a steps pattern that strike nothing: the <c>.</c> a hit or a rest
    /// lasts over, kept as trivia of the note it lengthens (Parser.Steps).</summary>
    StepsHoldTrivia,
}
