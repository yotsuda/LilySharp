# Lily# Grammar Specification
# Version: 1.0.0
# Date: 2026-07-01

> The canonical, always-current single-file spec is [`GRAMMAR_FOR_LLM.md`](GRAMMAR_FOR_LLM.md)
> (compressed, every example parse-verified). This file is the formal EBNF; when the two
> disagree, `GRAMMAR_FOR_LLM.md` and the parser are authoritative.

## Design Principles

1. Single-pass compilation  - No forward references, immediate error detection
2. Explicit over implicit   - No hidden state, clear structure
3. Locality                 - Each element independently parsable
4. Visual correspondence    - Corresponds to sheet music visually
5. LilyPond inspiration     - Inherit practical conventions, not Scheme complexity
6. Section-oriented         - Organize by musical sections, not just by parts
7. AI-friendly              - Unambiguous grammar for both human and AI authoring

Lily# is **not** LilyPond. Backslash constructs are rejected — `\relative`,
`\repeat volta`, `\new Staff`, `\version`, `<< … \\ … >>`, `\p`/`\f` dynamics, etc.
The one annotation prefix is `@`; backslash is reserved for tablature only
(`\3` string numbers, `\tuning`).

================================================================================
## 1. Lexical Grammar
================================================================================

### Whitespace & Comments

Whitespace     = { ' ' | '\t' | '\r' | '\n' } ;
LineComment    = '//' , { any except '\n' } , '\n' ;
BlockComment   = '/*' , { any except '*/' } , '*/' ;
Trivia         = { Whitespace | LineComment | BlockComment } ;

### Literals

Integer        = Digit , { Digit } ;
Decimal        = Digit , { Digit } , '.' , Digit , { Digit } ;
Digit          = '0' | '1' | '2' | '3' | '4' | '5' | '6' | '7' | '8' | '9' ;
String         = RegularString | VerbatimString ;
RegularString  = '"' , { StringChar | Escape } , '"' ;
VerbatimString = '@"' , { any except '"' | '""' } , '"' ;
StringChar     = any except '"' | '\' ;
Escape         = '\' , ( '"' | "'" | '\' | '0' | 'a' | 'b' | 'f' | 'n' | 'r' | 't' | 'v'
                 | 'u' , Hex4 | 'U' , Hex8 | 'x' , Hex1to4 ) ;

(* C#'s string grammar (owner's decision 2026-09-30). A regular string decodes the escapes
   above; any other backslash is LYS0036. A verbatim string takes every character as written,
   a backslash and a line break included, and '""' is one quote. `@"` is the verbatim opener
   only — a bare '@' before a name is an annotation. The one reader is
   LilySharp.Core.Syntax.StringLiteral.
   ⚠️ `$"…"` is NOT a string form: it is reserved for interpolation (`$"… {name} …"`), C#'s
   spelling, should Lily# ever take it (owner's confirmation 2026-09-30). `@"…"` stays
   verbatim only, so adding `$"…"` later cannot change what an existing file means. *)

(* A Decimal REQUIRES a digit after the point, and that is what keeps it out of every
   dot the grammar already spells: the augmentation dot (c4. / R2.*3 / partial 2. /
   tempo 4. = 116) is followed by a space, a '*', an '=' or end-of-line, and the grob
   property separator by a letter. So `4.` is Integer + '.', while `4.5` is one Decimal.
   A leading point is not a number either: `.5` is '.' followed by Integer.
   A Decimal is only accepted in a VALUE position (see OverrideValue and the part
   properties) — a duration, a tuplet ratio, a volta number and a repeat count are whole
   by construction, and writing `c4.5` is LYS0021 rather than a silent dotted quarter. *)

### Identifiers

Identifier     = IdentStart , { IdentCont } ;
IdentStart     = UnicodeLetter | '_' ;          (* any Unicode letter, e.g. 動機 *)
IdentCont      = IdentStart | Digit ;
(* A name may CONTAIN or END with digits (melody2, foo2bar) but must not START
   with one: a leading digit is a duration (c4) or scale degree (<1 3 5>), so
   'phrase 2foo { }' is rejected with LYS0017 "a name cannot start with a digit". *)
(* ⚠️ A word that takes a glued DURATION is not an identifier once a number follows it:
   a pitch (a1, b2, as1, es2, cis4), a rest (r1, s1, R1), a drum name (hc1, sn4) and the
   chord repetition (q4) lex as that word and the number. So 'part a1', 'voice s1 { }' and
   'phrase hc1 { }' are rejected with LYS0045 "'a1' cannot be a name: it reads as the note
   'a' with the duration 1" — once a name; the glued text is then read as the name where
   only a name can stand (after a declaring word, before a '{', in a score and a form), so
   nothing else is said. alto1, sop1 and bari1 are one word each and legal. *)
(* ⚠️ IdentCont listed '-' until 2026-08-19 and that was never true: the lexer scans
   letters, digits and '_' and stops at a hyphen (Lexer.ScanWord). Measured the same day —
   'part foo-bar { }' errors at every one of the four positions it is written in, so no
   name in the language has ever contained a hyphen. The ONE place a '-' joins two words
   is InstrumentPreset below, where the parser stitches them deliberately.
   Held by IdentifierCannotContainAHyphen in DocKeywordListTests. *)

### Pitch Names

PitchBase      = 'c' | 'd' | 'e' | 'f' | 'g' | 'a' | 'b' ;
Accidental     = 'is' | 'es' | 'isis' | 'eses'     (* sharp / flat / double *)
               | 'ih' | 'eh' | 'isih' | 'eseh' ;   (* quarter tones: a quarter sharp / flat, three
                                                      quarters sharp / flat — LilyPond's names. On
                                                      a NOTE only: a key's tonic, a 'transpose'
                                                      target and a chord symbol take the first
                                                      four. Printed on every such note, played by
                                                      a 50-cent pitch bend, MusicXML <alter> ±0.5 /
                                                      ±1.5 (SYNTAX_REFERENCE *Quarter tones*) *)
OctaveUp       = { '\'' }+ ;
OctaveDown     = { ',' }+ ;
Octave         = OctaveUp | OctaveDown | ε ;
PitchToken     = ( PitchBase , [ Accidental ] | Contraction ) , Octave ;
Contraction    = 'es' | 'as' | 'eses' | 'ases' ;   (* = ees / aes / eeses / aeses, as LilyPond's nederlands;
                                                      no quarter-tone contraction: eeh, aeseh *)

(* Octaves default to RELATIVE: each bare pitch lands in the octave nearest the
   previous pitch (an interval of a fourth or less), then any '/',' marks shift it;
   the frame resets to the part's base at each section boundary and phrase call.
   `octave absolute` (top-level, or in a part's music — at its start or mid-music, to the
   section's end; NOT in a `part` declaration, which sets the base) switches to ABSOLUTE
   mode: bare c = C3, and '/',' are absolute offsets from that anchor (c' = C4, middle C,
   c, = C2) with NO carry between notes — octave mistakes cannot cascade, which
   is the recommended mode for AI-generated scores. The base is the part's anchor,
   the SAME as in relative mode: `part X { octave N }`, else 3 — LilyPond's octaves, for
   every instrument (owner's decision 2026-10-28; from 2026-10-13 an `instrument` preset
   moved it, and before that the default was C4). A fresh relative frame starts at F3, as
   LilyPond's pitchless \relative does. E.g. a bass part with `octave 2` writes its low notes
   bare. Section boundaries restore the file-level mode. *)

### Duration

DurationBase   = '1' | '2' | '4' | '8' | '16' | '32' | '64' | '128' ;
Dots           = { '.' }+ ;
Tremolo        = ':' , ( '8' | '16' | '32' ) ;    (* stem tremolo: 1-3 beams *)
                 (* THE SOUND: the note is struck once a stroke — '<fis b dis' fis'>2.:8' six
                    eighths, 'c2:16' eight sixteenths — each shaped by the note's marks as a
                    note that long (owner's decision 2026-11-20, Calamo request 33; LILYSHARP-OWN:
                    LilyPond's MIDI holds one note). A struck member ('@struck') sounds once; a tie
                    goes on from the last stroke. A stroke as long as the note ('c8:8') is the note.
                    '@portato' on it is the old prints' arc over one dot a stroke ('2.:8@portato'
                    six dots), over the stem's tip whatever the stem ('.down' puts it under), each
                    stroke played portato; MusicXML writes <detached-legato/>, the twin a markup.
                    Read by Music.TremoloStrokes. *)
DurationToken  = DurationBase , [ Dots ] , [ Tremolo ] ;

### Keywords

Keyword = 'title' | 'subtitle' | 'composer' | 'poet' | 'arranger' | 'copyright' | 'tempo' | 'time' | 'key' | 'clef'
        | 'part' | 'strokes' | 'phrase' | 'section' | 'form' | 'score'
        | 'staff' | 'grandStaff' | 'staffGroup' | 'choirStaff'
        | 'condensedStaff' | 'combinedStaff' | 'tab' | 'ossia' | 'voice'
        | 'lyrics' | 'chords' | 'tuning' | 'instrument' | 'percussion' | 'drummap'
        | 'transpose' | 'octave' | 'pitch' | 'using' | 'break' | 'noBreak' | 'pageBreak' | 'noPageBreak' | 'partial'
        | 'tuplet' | 'grace' | 'acciaccatura' | 'appoggiatura' | 'afterGrace' | 'cue'
        | 'repeat' | 'embedded' | 'fonts' | 'paper' | 'layout'
        | 'override' | 'revert' | 'once'
        | 'major' | 'minor' | 'ionian' | 'dorian' | 'phrygian' | 'lydian' | 'mixolydian'
        | 'aeolian' | 'locrian'
        | 'treble' | 'bass' | 'alto' | 'tenor' | 'treble_8' | 'bass_8'
        | 'soprano' | 'mezzosoprano' | 'baritone'
        | 'segno' | 'fine' | 'coda' | 'dc' | 'ds' | 'al' | 'to'
        | 'ppp' | 'pp' | 'p' | 'mp' | 'mf' | 'ff' | 'fff'
        ;

(* A PART or SECTION may be named any of these except the structural ones (PartName,
   §3 — e.g. 'part p', 'part bass', 'part percussion' compile); a PHRASE only for a word a
   music stream reads back as a reference — the four clef-name words and the dynamic words
   ppp pp p mp mf ff fff (PhraseName, §4). Single letters a-g are pitches ('f' is a pitch,
   not a keyword — @f resolves the dynamic from text); r / R / s are rests. A variable name
   is an identifier. 'swing'/'shuffle' are NOT reserved
   (tempo value words). Articulation, ornament, dynamic-text and mark NAMES
   (staccato, tr, sfz, cresc, dim, …) are resolved from the '@name' text and are
   NOT reserved. 'using' is the multi-file include ('using "other.lys"', UsingDecl below —
   implemented, top level only: LYS0029 elsewhere).

   RESERVED IN MUSIC ONLY (claimed by the music-item dispatch, not by the lexer, so they
   are not in the list above): 'q' (ChordRepetition), 'chord' and 'diagram' (ShapeChord) and
   the drum-kit names. A phrase cannot be named any of them (LYS1030 — a music stream
   would read the reference as the item); a part, a section, a fonts key and '@chord' are
   untouched. Measured before 'chord' was claimed: 0 identifiers 'chord' outside strings
   and comments in the repo's 703 .lys and the Lab corpora's 503.

   ⚠️ 'volta' and 'alternative' are NOT reserved either (2026-09-17). LilyPond's
   'repeat volta 2 { … }' is refused by the word's TEXT after 'repeat' (LYS0006 points at
   the form), 'fonts { volta "TeX Gyre Schola" }' binds the volta-bracket face — a fonts
   key, read by text like every other — and LilyPond's 'alternative' is an ordinary
   identifier that falls to whatever a stray word gets. One word, two positions, opposite
   answers is why the editor's grammar paints nothing as an error: a per-line regular
   expression cannot tell the two apart, and only a diagnostic knows where a word stands
   (EditorColouringTests, 2026-08-18).

   ⚠️ This list is one table in the implementation (Lexer.GetKeywordKind) and was
   MEASURED against it on 2026-08-16, word by word, by asking whether each can name a
   part: 'structure', 'use' and 'let' were listed here and are NOT reserved (they name
   a part fine),
   and sixteen words that ARE reserved were missing. The words a-g reach that table
   only through the '@name' path, which is why 'f' is in it and not here. *)

### Operators & Punctuation

Punctuation    = '{' | '}' | '(' | ')' | '<' | '>' | '[' | ']'
               | '|' | '~' | ':' | '=' | '/' | '@' | '_' | '\' | '-' | '.' | '$'
               | '|:' | ':|' | ':|:' | '||' | '|.'
               ;

================================================================================
## 2. File Structure
================================================================================

### 2.1 Top-Level Structure

File           = { TopLevelItem } ;

TopLevelItem   = MetadataDecl                     (* title, subtitle, composer, poet, arranger, copyright *)
               | FontDecl                         (* text fonts, per role *)
               | PaperDecl                        (* page dimensions *)
               | LayoutDecl                       (* display switches *)
               | MixDecl                          (* how loud each line sounds, and where it stands *)
               | ExpressionDecl                   (* what a VST3 sound does with the marks *)
               | GlobalSetting                    (* tempo, time, key *)
               | PartDecl                         (* part definitions *)
               | PhraseDecl                       (* reusable music fragments *)
               | SectionDecl                      (* musical sections - REQUIRED *)
               | StructureDecl                    (* song form - optional *)
               | ScoreDecl                        (* output definitions - REQUIRED *)
               | OverrideDecl                     (* engraving overrides *)
               | UsingDecl                        (* multi-file include - top level only *)
               | CheckDecl                        (* a check the file turns on - a pragma *)
               | CapoDecl                         (* the capo every pressed shape is relative to *)
               | ChordShapesDecl                  (* the chord-shape table: the shape each chord draws *)
               | LanguageDecl                     (* the language the file's lyrics are written in *)
               | SingerDecl                       (* who sings which words, on which part *)
               | MarkdownText                     (* a text for the page, written as Markdown *)
               ;

(* MUSIC IS NOT A TopLevelItem, and is rejected with LYS0020: a note stream, a bare
   '{ … }' block, a grace/tuplet group, a 'break', and a phrase reference all belong
   inside a part, reached through a section. The parser accepted a headerless note stream
   for a long time without the grammar ever listing it; that permissiveness is closed.

   This is what makes GlobalSetting unambiguous. A top-level clef/key/time/tempo is ALWAYS
   the file default, because no music can stand beside it to make the same spelling mean a
   mid-music change instead — which is exactly what it used to mean when written after a
   top-level note, and what each of the four directives was independently got wrong. *)

### 2.2 Metadata

MetadataDecl   = MetadataKey , String ;
MetadataKey    = 'title' | 'subtitle' | 'composer' | 'poet' | 'arranger' | 'copyright' ;

(* LilyPond's \header fields of the same names, drawn where its bookTitleMarkup draws them
   (ly/titling-init.ly:68-97): the title centred, the subtitle centred on the line below it,
   \large \bold, the poet at the left end and the composer at the right end of the next line,
   at text size, and the arranger at the right end of the line under that one, at the same
   size (the left of that line is LilyPond's meter, which Lily# does not have).
   The copyright is LilyPond's \header copyright, drawn where its oddFooterMarkup draws it:
   centred at the foot of the FIRST page only, at text size, its lowest ink on the bottom
   margin, and the systems of that page keep clear of it as of a footer
   (owner's decision 2026-11-13). *)

MarkdownText   = FenceOpen , { FenceWord } , NewLine , { TextLine } , FenceClose ;
FenceOpen      = '```' , { '`' } , ( 'md' | 'markdown' ) ;
FenceWord      = 'start' | 'end' | 'box' | 'center'
               | 'xMargin' , FenceLength , [ FenceLength ]      (* left, right — one is both *)
               | 'yMargin' , FenceLength , [ FenceLength ]      (* above, below — one is both *)
               | HeaderPlace ;
                 (* in any order, each at most once — at the top level and in a score. One
                    place word a fence: 'start', 'end' or a HeaderPlace (LYS4057 for a second).
                    'start' (owner decision 2026-11-14) names the place a fence with no place
                    word takes, under the title and above the first system, and changes nothing
                    else. It takes the shape words as a bare fence does. *)
HeaderPlace    = 'title' | 'subtitle' | 'composer' | 'poet' | 'arranger' | 'copyright' ;
                 (* A HEADER LINE WRITTEN AS MARKDOWN (owner decisions 2026-11-13,
                    docs/markdown-text-design.md section 9). A fence whose opening line names one
                    of these is that header line: drawn where and as the line is, at its size and
                    weight, with the emphasis the Markdown adds (italic, bold) and its lines ended
                    by hand, each aligned as the place is and a baseline-skip at that size apart.
                    The header grows (for the copyright, the first page footer) and the music
                    moves. Alone on the opening line: no 'start', 'end', 'box', 'center' or margins, and
                    one place word (LYS4057). One fence a header line in the file and one in each
                    score (LYS4057 for a second). It takes inline text: a heading, a list, a quote,
                    code or an image is warned (LYS4058) and drawn as plain lines. With the
                    plain word written too the page draws the fence and the string serves the
                    rest (MusicXML, the MIDI copyright), and alone it gives them its words with
                    the formatting stripped. In a score it restates the line for that score,
                    taking away both spellings of the file. The twin writes it as \markup in
                    \header, several lines a \center-column, \right-column or \left-column. *)
FenceLength    = Number , [ 'mm' | 'cm' | 'in' ] ;
                 (* the unit glued to the number, as a paper block writes a length, and a bare
                    number is staff spaces. Never negative. *)
FenceClose     = (* a line that begins, after blanks, with as many backticks as the opening, and holds nothing else *) ;
                 (* A TEXT FOR THE PAGE (owner's idea and decisions 2026-11-12,
                    docs/markdown-text-design.md): the lines between the fences are read as
                    Markdown (CommonMark), and NOTHING between them is Lily# — the fence is one
                    token, so a brace, a '//' and a quote there mean nothing. The closing fence's
                    indentation is taken off each line (a C# raw string's rule). A fence of four
                    backticks holds a text that writes three.

                    At the top level the text is printed under the title rows, above the first
                    system ('start' on the opening line, or no place word); with 'end', under
                    the last system — the last
                    system of the LAST page, or a page of its own after it when that page has
                    no room. Two fences
                    for one place print one after the other. Inside 'score { }' a fence replaces
                    the file's text for the same place in that score (an empty one leaves that
                    place with none) — the rule of a score's own 'title'. A text belongs to the
                    piece, so it prints with nothing written in the score.

                    PRINTED so far: paragraphs, **bold**, *italic*, a line ended by hand; headings
                    ('#' bold at the subtitle's size, '##' and deeper bold one LilyPond font-size
                    step smaller; a skip of white over one, a quarter under); bullet and numbered
                    lists, nested, tight or loose as CommonMark reads them (each level 1.5 em in,
                    the marker hanging flush right half an em before the words, a numbered list
                    counting on from its first number) — LILYSHARP-OWN, 2026-11-13,
                    docs/markdown-text-design.md section 5.2. What else the Markdown writes — a
                    table, a code block, a block quote, a rule, an image, HTML
                    — is read for what it is and said where it is written (LYS4058); a code span's
                    words and a link's words stay in the sentence. A fence directly in a
                    top-level section is read (its opening line takes a printing: '2', '1,3',
                    '2-3', 'all') and not printed yet (LYS4058).

                    THE PAGE: the text is set at the poet / composer line's size (fonts key 'md'),
                    from the left margin to the right one (THE SHAPE, below), ragged right; the lines break at
                    spaces, and between characters in Japanese, Chinese and Korean, never before
                    a stop or a closing bracket, never after an opening one (LILYSHARP-OWN:
                    LilyPond's \wordwrap breaks no text without spaces). It is a line of the
                    page's chain, spaced as LilyPond spaces a top-level markup list — by the paper
                    block's markupMarkupSpacing, markupSystemSpacing and scoreMarkupSpacing — each
                    line a box two thirds of the baseline-skip (3) over its baseline and one third
                    under; a paragraph stands half a skip further off (LILYSHARP-OWN). MEASURED
                    2026-11-12 on LilyPond 2.26.0 (with no margin, today's 'yMargin 0' — THE
                    SHAPE, below): the composer line to the first line 2.9705, the
                    last system's middle line to the closing text 12.0000. The twin writes the
                    page's own lines as '\markuplist \column-lines { … }'.
                    A character the text's face does not have is reserved its em square and
                    drawn AT that square, a piece of its own (grammar evaluation 4, 2026-11-13:
                    a bold or italic Japanese run drawn as one string ended short under a face
                    with narrower kana, a wide gap after it); the machine's face draws it
                    unmeasured, so under such a face the characters stand a little apart.

                    THE SHAPE (owner-approved 2026-11-13). 'xMargin LEFT [RIGHT]' is white at the
                    text's left and right INSIDE the line width — the text is broken that much
                    narrower and begins that much further right, and one length is both sides.
                    WITH NO xMargin a text, boxed or not, runs from the left margin to the right
                    one, as a top-level markup of LilyPond's does; 'xMargin 0' is the same text
                    (the owner, 2026-11-14 — for a day such a text stood on the staff of the
                    system beside it; 'xMargin 15mm' puts it on a default first system's staff).
                    'yMargin TOP [BOTTOM]' is the white above and below the text, one length
                    both; with none written a text keeps 1.0 each way (LILYSHARP-OWN), and
                    'yMargin 0' is LilyPond's own spacing of a markup list. The margin is part
                    of the text's extent in the page's chain: it moves the text where the
                    chain's padding rules (under the composer's line, over a system whose clef
                    reaches up) and is taken out of a basic-distance that already holds more
                    (the 12.0 from the last staff's middle line to an 'end' text). At most 50.
                    'center' sets each line in the middle of the text's width (a paragraph and a
                    line ended by hand alike, and a line wider than the text keeps the left edge).
                    'box' rules a frame around the whole text, LilyPond's \box — a rule 0.1 thick
                    outside the padded extent (scm/stencil.scm box-stencil) — with a padding of
                    1.0 around the lines' boxes (LILYSHARP-OWN: LilyPond's 0.2 hugs one word). The
                    frame's outer edge stands on the side margins' edges, so the text inside is
                    inset by 1.1 and broken narrower again; the margin above and below is outside
                    the frame. The words combine, and the text under the title and the
                    'end' text each read their own opening line. Two fences for one place are
                    two BLOCKS, each set as its own opening line says and stacked in written
                    order, extent to extent — the first one's white below and the next one's
                    white above between them (a boxed note, then a centred dedication;
                    LILYSHARP-OWN, grammar evaluation 4, 2026-11-13: it was one text set as the
                    first said, a shape on the second an error). A fence with no shape word
                    after a block with none is that block's next paragraph, as it always was.
                    The twin writes every block into the one list. It writes the side margin as \hspace,
                    the centring as \fill-line in an overridden line-width, the frame as \box
                    around a \column given the page's extent, and the margin above and below as
                    the first and last lines' \with-dimension #Y. MEASURED 2026-11-13 on LilyPond
                    2.26.0: the frame at the left margin 8.5358 and 102.4299 wide, 3.1000 over
                    the first baseline, the last staff's middle line to a boxed closing text's
                    first baseline 12.0000; the composer line to a plain text's first line
                    3.9705 at the default, 2.9705 at 'yMargin 0', 5.9705 at 'yMargin 3 1'.

                    Not in MusicXML or MIDI. An opening line that is not 'md', or a word that is
                    not its place's — also a word written twice, a margin with no length, a
                    negative length, a unit that is not mm, cm or in, an xMargin that leaves the
                    text less than 10 staff spaces of the line width where the fence stands, a
                    yMargin over 50 staff spaces — is
                    LYS4057. A fence never closed is LYS0043. *)

UsingDecl      = 'using' , String ;
                 (* 'using "other.lys"': the named file's declarations join this file's
                    before validation (UsingExpander). Top level only — inside a section
                    or a score it is LYS0029. Looked for beside the file first, then in the
                    library (decided 2026-12-01): the folders of lilysharp.library.folders,
                    then Documents\Lily#\Library. The path is written whole, its extension
                    too: a file's path is a string, and what it names is plain (a bare
                    name would read as something declared). In the editor, typing the path
                    lists the files beside the book and in the library, and Ctrl+click on
                    it opens its file in an editor. *)

CheckDecl      = 'check' , CheckRule , { PartRef } ;   (* to the end of its line *)
CheckRule      = 'voiceLeading' ;
                 (* A PRAGMA (owner's decision 2026-10-28): it turns a check on and changes
                    nothing that is drawn, played or exported — what the check finds is
                    information (blue), the way '#pragma warning' turns a warning on in C#.
                    'check voiceLeading s a t b' compares the parts named, HIGHEST VOICE
                    FIRST: parallel fifths and octaves (LYS3002), a lower voice above the one
                    over it (LYS3003), neighbouring upper voices more than an octave apart or
                    the lowest two more than a twelfth (LYS3004), a voice past its neighbour's
                    last note (LYS3005), the outer voices leaping the same way into a fifth or
                    octave (LYS3006) — by the sounding pitches,
                    every transposition applied. A part may be several voices: its
                    'voice { } { }' branches (first highest), or the notes of its chords from the
                    top when most of its onsets are chords. A rule Lily# does not have, a part the file
                    does not declare, a part named twice, or fewer than two parts is LYS3001.
                    Top level only, any number of lines. 'check' is no keyword: a part may
                    still be named check. docs/voice-leading-design.md. *)

CapoDecl       = 'capo' , Integer ;                    (* 1..11; to the end of its line *)
ChordShapesDecl = 'chordShapes' , ShapeTable ;
LanguageDecl   = 'language' , LanguageName ;
SingerDecl     = 'singer' , [ SingerValue ] , SingerSung ,                                      (* SingerValue: below *)
                 { SingerPlace } ,                      (* each of the three once, in any order *)
                 [ 'with' , SingerSetting , { SingerSetting } ] ;
SingerSung     = 'on' , PartRef , [ 'sings' , [ Identifier | String ] ]      (* the part, then its words *)
               | 'sings' , [ Identifier | String ] , [ 'on' , PartRef ] ;    (* the words, then a part if any *)
                 (* TWO ORDERS, both current. WHOSE NOTES, THEN WHICH WORDS (owner's decision
                    2026-11-12): 'singer alice female on lead', and 'sings NAME' after the part
                    only where the words have to be named — a part that names its words needs no
                    'sings'. Once the part is said the editor lists the words that part names.
                    The words first — 'singer alice sings verse1', with 'on PART' after them or
                    not — is the only way to write a line with no part. A line with neither 'on'
                    nor 'sings' is LYS4041. *)
SingerPlace    = ( 'up' | 'down' ) , Integer | 'octave' , [ '-' | '+' ] , Integer
               | 'in' , Identifier , { Identifier } ;
SingerSetting  = Word , { '.' , Word } , ( [ '-' ] , Number | Word | String ) ;
                 (* WHAT OF THE PART THE VOICE SINGS (owner's decisions 2026-11-12,
                    docs/lyrics-singer-design.md §12) — a band's way of saying it: this section A
                    sings, this one B, and here C comes in a third above.
                    'in A B' names the sections the voice sings in, every time they are played;
                    with none, the whole part. 'up 3' / 'down 3' sings an interval above or
                    below the part's notes ALONG THE KEY in force (a third is 3; 2 to 15) — by
                    the key signature, so a minor key steps along its natural scale, and a note
                    that is not of the scale is read as the degree it most often alters (a
                    raised first, fourth or fifth, a lowered third or seventh) and answered
                    with the scale's own note. 'octave -1' sings octaves below (1 to 3 either
                    way). Lily# moves the notes before any voice sees them, so every engine
                    sings it alike; a score prints the harmony where it names the singer
                    ('staff NAME', a ScoreItem). Several lines on one
                    part sing together, each its own sections and its own interval.
                    The three come in ANY ORDER, each once (2026-11-12: 'in Chorus up 3' reads as
                    'up 3 in Chorus' does) — a second one, or a second 'on' or 'sings' after
                    them, is an error that says so.
                    An interval or an octave that is none, and a section the file does not
                    have, are LYS4059. The four words are words only here: a track or a part may
                    still be called up, down or in.
                    'with' and after it the voice's own SETTINGS, each a name and a value, to the
                    end of the line: the names are the voice's ENGINE's, so any bare word names
                    one — a word Lily# keeps for itself too. *)
SingerValue    = [ SingerName ] , { SingerGender | LanguageName } , [ String ] ;
                 (* What the singer is, in bare words before the voice: the gender, and the
                    LANGUAGE sung ('singer alice female japanese "sinsy/nitech_jp_song070_f001" on lead'),
                    each once, in either order. The language narrows the voices the editor
                    offers, as the gender does, and — of a part that names SEVERAL lyrics — a
                    line that names none sings the ones in it: the line's own language, else the
                    file's (2026-11-12). None or several in it: LYS4054. A word that is neither
                    a gender nor a language is LYS4040. *)
SingerName     = Identifier ;   (* the singer's OWN name: a word that is no gender, or the
                                   first of two words. Lines of one name are one singer — the
                                   voice said on one is the others' too, where they sing the
                                   language that line sings (a voice is a voice of a language),
                                   and so is the gender. Two genders, or two voices in one
                                   language, under one name are a warning (LYS4062), as is a
                                   language the line's words are not in (LYS4063) — and a score prints
                                   what a named singer sings ('staff NAME' and 'lyrics NAME';
                                   a part's name is LYS4061, but for the part that is the
                                   singer's notes written out, sung as it stands;
                                   docs/lyrics-singer-design.md §13) *)
SingerGender   = 'male' | 'female' ;
                 (* WHO SINGS WHAT, in this order (docs/lyrics-singer-design.md). 'lyrics' rows
                    print; only this line sings. At the file's top level it is every score's
                    default; inside a score it replaces, in that score, the top level's lines of the
                    same singer where it is named (the file's other singers go on), and the top
                    level's lines for its part where it is not. The value is a voice as engine/name ('diffsinger/Qixuan') or a
                    gender; with nothing, the part's own default voice. Each line is one voice:
                    several lines with the same words on one part sing it together.
                    A gender before a name narrows what the editor offers; with no name (or an
                    empty one, LYS4039 otherwise) that gender's default voice sings. A name is
                    one voice's: a '+' in it is LYS4039 too (two voices are two lines). It is
                    never checked against a machine: a voice that is not there sings as the
                    default voice of the part's gender, said once. A default voice's gender is
                    the line's word, else the instrument's, else the clef's: bass, baritone,
                    tenor and treble_8 clefs are male, others female. Another word before a name
                    is LYS4040.
                    With no name it sings the track the part names ('lyrics NAME' in its header;
                    LYS4054 if it names several), else the file's only lyrics track; with several,
                    LYS4042 asks for 'sings NAME' (owner's decision 2026-12-01: a lyrics track
                    always has a name, so there is no unnamed one to fall back on). A name the part does
                    not list, where it lists any, is warned about (LYS4055). 'on' names the part,
                    or a voice of one; with none, the file's only part, else the one part every score prints
                    the words under, else LYS4043. One part sings one set of words IN A SECTION, in a
                    scope: lines that sing other words in other sections ('in Verse', 'in Chorus')
                    stand together — a verse in Japanese, a chorus in English — and two sets in
                    one section are LYS4044 (the same voice twice on them is warned about, LYS4053); a voice
                    two parts share is LYS4045, words no lyrics defines LYS4042. *)
LanguageName   = 'japanese' | 'english' | 'chinese' | 'korean' | 'latin' ;
                 (* What the lyrics are written in: a fact of the words, not of who sings them.
                    A track's own 'language' (LyricsBlock) wins, nothing written is japanese, the
                    last line wins if the file repeats it. Another word is an error (LYS4038).
                    'language' is no keyword: a part or a track may still be named language. *)
ShapeTable     = '{' , { ShapeEntry | 'section' , Identifier , '{' , { ShapeEntry } , '}' } , '}' ;
ShapeEntry     = ChordSymbol , { ShapeWord } ;        (* ShapeWords: a ChordRowEntry's, §4 *)
                 (* THE PIECE'S CHORD DATA (owner's grammar 2026-10-31, docs/ROADMAP.md
                    "Chord diagrams: one key doing four jobs" — the chord data is the piece's,
                    not a layout's, so one key does one job). Each is written
                    once, at the top level, beside 'time' and 'key'; a second is LYS4005 and the
                    last wins. Neither word is a keyword: a part may still be named capo.

                    'capo N' puts a capo on fret N: every PRESSED shape in the file — written at
                    a chord, listed in the table — is relative to it, the printed chord names are
                    the pressed chords' ('chordNames', §2.6), a 'diagram(Eb x32010)' item sounds
                    N semitones higher, and "Capo N" stands at the head of every score that prints
                    diagrams or pressed names. Not a layout key: the capo changes what an item
                    SOUNDS, and a sound must not change with the edition. 'capo 0' is refused
                    (leave the line out), as is a fret above 11, a word, or a second value
                    (LYS1058). The rest of the capo's rules are under 'chordNames' in §2.6.

                    'chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }' lists the chords
                    that draw a diagram wherever they are named, with the shape each draws. An
                    entry is a chord symbol and its shapes, the words a ChordRowEntry writes after
                    its symbol (several shapes route by string count or by a tuning word:
                    'F guitar 133211 ukulele 2010'); a name alone draws the usual shape. A
                    'section NAME { … }' block's entries apply to the chords WRITTEN in that
                    section (an @chord's note, a row's bar, a by-part row's inner section); the
                    others to the whole piece — the keyword keeps a section named A or C from
                    reading as a chord. Which shape a chord draws, strongest first: the shape
                    written at the chord, the section's entry, the song's, then (under
                    'chordDiagrams all') the usual shape. An entry whose shapes fit no tuning a
                    score draws on is not used there. The table's shapes are PRESSED shapes under
                    the capo. A symbol that is no chord, a shape that is none, a shape before any
                    symbol (LYS1038) and a chord listed twice in one scope (the last wins,
                    LYS1060) are warnings that leave the rest standing; a section nothing declares
                    warns; a table shape that disagrees with its chord is LYS1039 (on the guitar,
                    on each fretted instrument the parts play, and on each 'chordTuning' a layout
                    block writes). A brace where none belongs, a 'section' with no name or block
                    and a 'section' inside a section refuse the whole table (LYS1060); the word
                    with no block is LYS1059. The chord symbols spell sharps with '#' as a chords
                    row does. *)

### 2.3 Global Settings

GlobalSetting  = TempoDecl | TimeDecl | KeyDecl | PartialDecl | OctaveDecl | PitchDecl
               | TransposeDecl ;
                 (* The display switches — how the marks are arranged, which bars carry a
                    number — are NOT here: they are the 'layout { }' block, §2.6. *)

PartialDecl    = 'partial' , DurationToken , [ '*' , Integer ] ;
                 (* "the bar this stands in is this long". A section's opening pickup is
                    a SECTION directive, for every part at once (§6) — `section A {
                    partial 4 … }`, or a standalone `section A { partial 4 }` beside
                    cells grouped by part — and only there: written in a part's or voice's
                    music within the section's first bar it is refused (LYS1024) with the
                    header spelling (owner's decision 2026-09-15). Later in the music
                    (§8.1) it shortens the bar it stands in, mid-section
                    (`… | partial 2. r2. | …`), written at the bar's start and in EVERY
                    part sharing the bar — LilyPond's \partial moves one clock for all
                    staves (Timing = Score), Lily# keeps a bar length per voice (owner's
                    decision 2026-09-08; a mid-music `time` is the score's since
                    2026-10-06, TimeDecl below). At the top
                    level of a structured file, or in a part header, there is no bar for
                    it and it is refused (LYS1024); in a bare note stream a leading
                    `partial` is that music's pickup. A bare underfull first bar gets a
                    warning suggesting this. A length no one note value spells takes a
                    count, as in LilyPond: `partial 8*5` is five eighths (owner's decision
                    2026-11-04). *)
OctaveDecl     = 'octave' , ( 'absolute' | 'relative' ) ;
PitchDecl      = 'pitch' , PitchMode ;
PitchMode      = 'written' | 'concert' ;     (* the top level and a part header: how notes are TYPED *)
PagePitchMode  = 'transposed' | 'concert' ;  (* a score header and a staff: how a page PRINTS *)
                 (* Which convention the note letters follow for a TRANSPOSING instrument.
                    'written' (the default): the letters are what the player reads, and
                    playback moves (InstrumentDefaults' sounding shift — a B♭ clarinet's c
                    sounds b♭). 'concert': the letters are what SOUNDS, and play as written.
                    The same word at every level means the same thing (owner's decision
                    2026-10-11): on a part header, that part's letters; on a score
                    (ScoreDecl, §7), that score's PAGE, in its own words (PagePitchMode) — 'pitch transposed' prints every
                    chromatically transposing part the way its player reads it, pitches AND
                    key signature together (a concert-pitch book's E♭ alto saxophone c'
                    prints as a', in A major when the piece is in C), 'pitch concert' prints
                    it as it sounds. A score that writes none INHERITS: each part prints in
                    its letters' own convention and nothing moves — so a concert-pitch book's
                    own score is a sounding score, and the players' parts say 'pitch
                    written'. Octave-only transposers (bass, piccolo, a 'transposition 8vb')
                    keep their notation under both, as a concert score keeps them. A third
                    word is refused at the word, and each place refuses the other place's word
                    with the fix: 'written' is how notes are typed, 'transposed' how a page
                    prints (owner's decision 2026-10-11, option D — until then both places took
                    'written'). Semantics.ConcertPitch holds the rule. One 'pitch' a place: a
                    second at the top level, in one part header or in one score header is
                    LYS7003 (until 2026-12-21 the first won in silence). *)
TransposeDecl  = 'transpose' , TransposeValue ;
TransposeValue = PitchToken
               | [ '+' | '-' ] , Integer , [ 'sharp' | 'flat' ] ;
                 (* The whole piece moved (owner's decision 2026-11-16; Semantics.FileTranspose):
                    every pitched part — its own 'transpose'
                    and a transposing instrument's shift included, composed INSIDE this — with
                    its key signatures, the chord rows, '@chord' annotations and 'diagram(…)'
                    items, on the page and in the sound alike; drum notes are not pitches and
                    stay. TWO FORMS, one interval. A pitch is LilyPond's \transpose c PITCH: the
                    interval from c UP to the pitch ('bes' a minor seventh up, 'bes,' a tone
                    down, 'd'' a ninth). A number is semitones, -11..11, turned into ONE interval
                    before anything moves: the file's first 'key' (C major without one) moved N
                    semitones and brought into five flats … six sharps (sharp at the tritone)
                    names the target key — C major +1 is D-flat major (c→des), −1 is B major, +6
                    is F-sharp major. Where that key has a twin (B / C♭, F♯ / G♭, D♭ / C♯ and their
                    minors) 'sharp' / 'flat' after the number takes the one asked for
                    ('transpose +6 flat' is G-flat); anywhere else the word changes nothing and is
                    warned (LYS4081). A row's WRITTEN chord shapes belong to the written chord, so
                    under a transpose its diagrams draw the moved chord's usual shape instead (the
                    "refret"; a capo is the writer's own 'capo N' line). 12 or more is refused at
                    the number. It is not how a transposing instrument is declared — that is the
                    preset (the 'transposition' note under PartProperty). The same TransposeValue is a part header's 'transpose'
                    (that part, its number spelled from the file's first key) and a score
                    header's (that score, outside the file's, its number spelled from the key the
                    file's transpose lands in). One 'transpose' a place, as 'pitch': a second
                    is LYS7003. *)

TempoDecl      = 'tempo' , [ '!' ] , [ Marking ] , [ DurationBase , [ Dots ] , '=' ] , [ Integer ] ,
                 [ FeelWord , [ Integer ] ] , [ 'bare' ] ;
Marking        = String | Identifier ;      (* a bare word only in the FIRST position *)
FeelWord       = 'swing' | 'shuffle' ;      (* contextual, NOT reserved words *)
                 (* tempo 120 / tempo "Allegro" / tempo "Allegro" 120 /
                    tempo "Andante" 4 = 96 / tempo "Lively" 4. = 116 /
                    tempo Comodo 4 = 84 — a bare word is a marking only where a marking
                    can start, so a trailing feel word is never swallowed by it.
                    'tempo 120 swing' draws a shuffle-feel equation; 'swing 16' = 16th
                    swing; a bare feel word means eighths. The equation is LilyPond's
                    \rhythm { 8[ 8] } = \rhythm { \tuplet 3/2 { 4 8 } } (16ths: 16[ 16] =
                    \tuplet 3/2 { 8 16 }). With no bpm ('tempo swing', 'tempo "Medium"
                    shuffle') it prints alone or after the marking. A swung value other
                    than 8 or 16 is LYS0034 (a warning; drawn as the nearer of the two,
                    'swing 0' as none). *)
                 (* A section HEADER's tempo that states again the tempo standing — the same
                    words, count, unit, swing and 'bare' as the last tempo before it — draws
                    nothing and sends nothing (LILYSHARP-OWN, 2026-11-13), as a 'key', 'time'
                    or 'clef' that changes nothing. The '!' right after the keyword draws it
                    all the same. *)
                 (* ⚠️ A TEMPO IS NOT RESET AT A SECTION (owner's decision 2026-08-31): unlike
                    the key and the meter, which go back to the file's where a section states
                    none, a tempo holds until the next one is stated — form { A B A } with a
                    tempo in B's header plays the returning A at B's tempo, and nothing is
                    printed there. A return is written: a tempo in A's header. *)
                 (* 'bare', the run's LAST word (owner's decision 2026-11-12, the word a tuplet
                    takes for no number and no bracket): the count is PLAYED and NOT PRINTED.
                    tempo "Tempo I" 4 = 92 bare sounds at 92 and prints the words alone, with no
                    metronome equation and no parentheses — at the top level, in a section
                    header and in the music alike. A swing equation in the same run is still
                    drawn. It needs words and a count: with no words the tempo would print
                    nothing, with no count there is nothing to hide — LYS0044, a warning, either
                    way. Contextual, NOT a reserved word: read only after the run's first value
                    (in the first position it is a marking spelled that way) and not before an
                    '=' (a variable of that name declared on the next line). LilyPond:
                    \once \set Score.tempoHideNote = ##t. MusicXML: the words and the sound
                    tempo, no metronome element. *)
                 (* HOW THE RUN IS READ (one pass, LysValue's neighbour TempoValue):
                    - bpm        = the LAST integer, stopping at a feel word, so the 16
                                   of `swing 16` is not the tempo. Last, not first,
                                   because `4 = 120` puts the beat unit first.
                    - beat unit  = the last integer BEFORE the '=', a quarter if the '='
                                   has none before it, and ABSENT with no '=' at all —
                                   `tempo 140` is a speed, not a 140th-note beat.
                    - beat dots  = the dots after that unit.
                    - marking    = the bare word in the first position, else the string.
                    Every one of those is pinned in TempoValueTests; changing one changes
                    what existing scores mean. A Decimal is the COUNT with a fraction where
                    the count stands — after the '=' (`tempo 4 = 131.8`) or alone
                    (`tempo 131.8`), a tempo read off a recording (owner's decision
                    2026-11-16): the sound keeps the fraction (MIDI, MusicXML's sound and
                    per-minute), the page prints it rounded after a wave, "♩ ≈ 132" (a
                    metronome mark is printed in whole beats; LILYSHARP-OWN), and the
                    LilyPond twin writes the whole count. Anywhere else — a beat unit
                    (`tempo 4.5 = 116`), a swung value — it is LYS0022. *)
TimeDecl       = 'time' , [ '!' ] , Integer , { '+' , Integer } , '/' , Integer , [ BeatGrouping ]
               | 'time' , [ '!' ] , 'none' ;
BeatGrouping   = '(' , Integer , { '+' , Integer } , ')' ;
                 (* 	ime 7/8 (2+2+3) (owner's decision 2026-10-12): the signature prints 7/8 and
                    the beats group 2+2+3 — the beams, LilyPond's \time 2,2,3 7/8. The terms add up
                    to the numerator, and an additive numerator (3+2+2/8, which groups by its own
                    terms) takes none: LYS0041 otherwise. The same meter grouped otherwise mid-piece
                    prints no signature and regroups the beams from there. *)
                 (* A meter of TWO denominators — 'time 2/4+3/8' — is not in the language: LYS0046,
                    once, at the 'time', naming the one-denominator spelling of the same bar
                    ('time 7/8 (4+3)'; 'time 2+3/4' for 2/4+3/4). The '+ N/D' terms are read into
                    the node and its bars are measured as that bar, so nothing else is said. *)
                 (* 'time none' is SENZA MISURA — unmetered music, LilyPond's \cadenzaOn.
                    From it to the next 'time N/M' the engine builds no automatic measure
                    boundary: a measure ends only at a WRITTEN '|', which still draws the
                    bar line and still lets the line break there; no time signature is
                    drawn for it; the beat clock is FROZEN at the reading it had when
                    'time none' arrived, so automatic beams come only where LilyPond's
                    would — a span opened at a bar line (or at a beat the meter ends
                    beams on) makes none (write them: c8[ d e f]), while a beam already
                    building when 'time none' arrived mid-bar runs on to the next rest,
                    longer note or written bar line, and so does every run after it
                    (measured on 2.26.0, session 358); the measure-length checks are
                    off; a 'partial' inside the span shortens nothing and is reported
                    (LYS2015); and the bar number does not advance
                    across the span — the measure after the unmetered ones is numbered as
                    they are (LilyPond's Timing.timing = ##f freezes currentBarNumber;
                    measured on 2.26.0, session 353). Written here it is the file default,
                    in a section header the section's meter, in the music a mid-piece
                    change — the SCORE's, like any 'time' (below). The twin writes \cadenzaOn, a
                    '|' inside it as \bar "|", and \cadenzaOff before the returning \time
                    — followed by \partial <bar> when the span opened mid-bar, since
                    LilyPond's frozen measurePosition is not reset by \cadenzaOff. *)
                 (* RESTS UNDER 'time none'. A part silent while another plays its unmetered
                    bar writes an EMPTY bar — '|' alone — which is as long as that bar is in
                    the other parts and draws nothing (2026-11-13: it was a bar of the meter before), or is
                    left out of the section and padded the same way. Rests are counted like
                    notes: r1 r1 | against two whole notes of cadenza, a different total being
                    LYS2004. A bare R has no bar to last (LYS2016) and takes its duration
                    there: R1 R1 | . *)
                 (* A 'time' IN THE MUSIC IS THE SCORE'S METER (owner's decision 2026-10-06):
                    written at the start of a bar in ONE part, it is the meter of every part
                    from that bar to the end of the section (the next section starts on its
                    own header's meter, or the score's, as before) — LilyPond's Timing, which
                    lives in the Score. So a part can be written in pieces: a part that writes
                    nothing in the bar, or is short of the section, is padded with bars of
                    that meter and shows the change on its staff, and a part that writes
                    music there is measured against it (no need to restate it). Where two
                    parts write DIFFERENT meters at the start of the same bar, the first in
                    the file stands for every part and the other warns (LYS2005). A 'time'
                    written after music in its bar stays its own part's. *)
KeyDecl        = 'key' , [ '!' ] , ( PitchBase , [ Accidental-text ] , Mode | 'none' ) ;
                 (* 'key none' (2026-11-15): no key signature, on EVERY page — a transposed
                    one too, where a file that writes no key prints the transposition of
                    C major (a B♭ clarinet's part in D major). Every accidental is written at
                    its note; under 'transpose' and on a transposed page the notes move
                    and the signature stays empty; there is no tonic for a degree chord or a phrase's
                    auto-transpose to stand on. It stands wherever a key does (the file, a
                    section's head, a part header — that part alone —, the music) and takes
                    nothing after it. MusicXML: an empty <key/>, read back as 'key none';
                    the twin: \set Staff.keyAlterations = #`(). 'lysc review' says "no key"
                    and guesses none. *)
                 (* A 'time', 'key' or 'clef' that changes nothing draws nothing — at a
                    section's start, compared with what the section before it left
                    (LILYSHARP-OWN, 2026-10-02; LilyPond engraves every \time and \key).
                    The '!' right after the keyword draws it all the same. It goes there, not
                    after the value, because a '!' after the value is the dashed barline
                    (`key ees major !` is a key, then a dashed bar); a space before it is
                    allowed. The twin writes a forced clef with \set Staff.forceClef = ##t. *)

Mode           = 'major' | 'minor' | 'ionian' | 'dorian' | 'phrygian'
               | 'lydian' | 'mixolydian' | 'aeolian' | 'locrian' ;

(* Example:
   title "My Song"
   composer "Jane Doe"
   tempo 120
   time 4/4
   key c major
*)

### 2.4 Text Fonts

FontDecl       = 'fonts' , [ Identifier ] , FontBlock ;
FontBlock      = '{' , { FontEntry } , '}' ;
FontEntry      = FontKey , { FontAttribute }
               | 'music' , String , { String }   (* the MUSIC font, by name; several = a per-glyph fallback chain *)
               | 'embedded' ;
FontAttribute  = String                          (* a face; several = a fallback chain *)
               | 'as' , GenericFamily            (* follow a generic family instead      *)
               | 'step' , [ '+' | '-' ] , Number (* LilyPond font-size steps, relative   *)
               | 'size' , Number                 (* an absolute em in staff spaces       *)
               | 'bold' | 'italic' | 'regular' ;
FontKey        = GenericFamily | RoleGroup | Role ;
GenericFamily  = 'serif' | 'sans' | 'sans-serif' ;
RoleGroup      = 'header' | 'lyrics' | 'chords' | 'marks' | 'numbers' | 'notation' ;
Role           = 'title' | 'subtitle' | 'composer' | 'poet'
               | 'instrument'                                 (* header  *)
               | 'stanza'                                     (* lyrics  *)
               | 'chord' | 'diagram' | 'figuredBass'          (* chords  *)
               | 'tempo' | 'mark' | 'pedal' | 'navigation'
               | 'text' | 'dynamics' | 'partCombineText'      (* marks   *)
               | 'barNumbers' | 'finger' | 'tuplet' | 'volta'
               | 'ottava' | 'bend' | 'tabTechnique'           (* numbers *)
               | 'clefOctave' | 'time' | 'tab' ;              (* notation *)

(* A KEY IS SPELLED AS THE SOURCE WRITES WHAT IT STYLES (2026-09-27): `@chord` -> `chord`,
   `time 6/8` -> `time`, a `tab` staff -> `tab`; a key with no single source word names the
   family (`pedal`, `navigation`, `dynamics`, `tabTechnique`) or the printed text (`stanza`,
   `volta`, `clefOctave`). The lyric SYLLABLES have no key of their own: `lyrics` is the
   group (syllables and stanza numbers), and since the narrower spelling wins,
   `lyrics "X"  stanza "Y"` binds the two apart.

   WHICH FACE A STRING IS DRAWN IN is decided in this order, first hit winning:
     1. the role's own binding          fonts { stanza "Charis SIL" }
     2. its group's binding             fonts { lyrics "Charis SIL" }
     3. the generic family it belongs to    fonts { serif "Georgia" }
     4. the bundled face                (TeX Gyre Schola / Heros)
   The NARROWER spelling wins wherever both are written, in either source order, so
   `marks "Georgia"  tempo "Playfair Display"` needs no special case. Keys and attribute
   words are case-sensitive: `barnumbers` is refused (LYS8004) with "write 'barNumbers'".

   THE WHOLE DOCUMENT is step 3 for BOTH generic families — the two bound together:
     fonts { serif "Georgia"  sans "Georgia" }

   THE MUSIC FONT IS THE `music` ENTRY (2026-10-08): `fonts { music "Bravura" }` names the
   font the GLYPHS are drawn and measured from — note heads, clefs, accidentals, rests,
   flags, the time signature's digits, the dynamics letters, Ped., the brace — where every
   other key names a text face. The default is `"Emmentaler"` (LilyPond's own; the name is
   compared without regard to case). The bundled SMuFL fonts are Bravura, Petaluma and
   Leland; another SMuFL font is found where the SMuFL specification says its metadata is
   installed. It takes quoted names only: `as`, `step`, `size` and a style on it are refused
   (LYS8015 — a glyph's size is its grob's, `layout { NoteHead.scale }`). A name found
   nowhere WARNS (LYS8019, listing every place looked) and the next name, or Emmentaler,
   is used. SEVERAL NAMES ARE PER GLYPH: each glyph is drawn from the first font that has
   it, and a glyph none of them has (Leland has no figured-bass digits, styled heads,
   heel/toe or thumb; no SMuFL font has Emmentaler's own `feta.` shapes) is drawn in
   Emmentaler, the render warning once per glyph. THE FIRST FONT'S engravingDefaults set the
   line thicknesses the score does not write (staff line, stem, ledger line and its reach,
   beam, thin and thick bar line): a `layout { }` key or a `--set` wins, even one written at
   LilyPond's own value. `lysc --set music=NAME` lays a name over the file's. The LilyPond twin cannot
   follow it (2.26 reads no SMuFL font) and says so. The text that is really notation —
   tab fret numbers, the `treble_8` digit, a compound meter's `+` — stays under `notation`.
   A CHORD SYMBOL FOLLOWS THE MUSIC FONT (2026-10-09): its ♭ ♯ △ ° ø + are the font's
   chord-symbol glyphs (SMuFL `csym*`) where it has them, and under Petaluma its letters are
   the bundled Petaluma Script — unless `chord`, `chords` or the `sans` family names a face,
   or an `as` redirect says which family to follow. The rehearsal marks and the header
   (`title`, `subtitle`, `composer`, `poet`) free text (`@text(...)`, the text spanners), the tempo and the navigation words
   (D.S., D.C., Fine, To Coda), the dynamic and pedal words, the instrument names and the part-combine labels (a2, Solo) follow it the same way: under Petaluma they are
   Petaluma Script unless the role, its group (`marks`, `header`) or `serif` names a face.
   In any SMuFL font a dynamic LEVEL's letters (p m f r s z n) are the font's own dynamic
   glyphs (U+E520-U+E526), not text, unless `dynamics` names a face. Emmentaler keeps its text.

   ⚠️ THE KEYWORD IS `fonts`, PLURAL, AND IT TAKES A BLOCK. The block is an alist of
   family -> face, which is what LilyPond calls `fonts` too
   (define-grob-properties.scm:395, paper-defaults-init.ly:169-178
   property-defaults.fonts.serif). There is no `font` keyword — that word is free, and a
   part may be named it. A bare value, `fonts "Georgia"`, is LYS8008, whose message quotes
   the writer's own face name back inside the block to write instead.

   ⚠️ NOTATION IS OUTSIDE STEPS 3 AND 4. The octave digit under `treble_8`, a compound
   time signature's '+', and tab fret numbers are notation that happens to be drawn as text, so a
   `serif`/`sans` binding does NOT restyle them; they follow a face only when `notation`
   or the leaf itself is named. (A size or a style has no family layer at all, so for those
   the named entry is the only door there is — see the reach list below.)

   SEVERAL NAMES ARE A FALLBACK CHAIN, most preferred first — a Latin face for the words
   and a CJK face for the syllables it has no glyph for. SVG hands the whole list to the
   viewer; PNG and PDF take the first name that resolves on this machine.

   AN ENTRY IS A KEY FOLLOWED BY ATTRIBUTES, in any order, and ends at the next key — the
   attribute words (`as step size bold italic regular`) and the keys are closed vocabularies
   and a face is always quoted, so no separator is needed. `mark "Charis SIL" step +1 bold`
   binds a face, a size and a weight in one entry; a later entry on the same key replaces
   the whole binding (warned, LYS8005).

   A ROLE MAY POINT AT A GENERIC FAMILY instead of naming a face (`chord as sans`),
   which also moves what the LAYOUT measures it against — the only way to do that, since
   both sides are faces this engine ships. ⚠️ THE FAMILY WORD FOLLOWS `as` (2026-09-08):
   a bare word after a key is the NEXT KEY, so a bare `chord serif` opens an empty
   `serif` entry and is refused with the `as` form to write. A generic family itself takes only quoted names: `serif as sans`
   would be a re-classification, not a face choice, and is refused; so are a size or a
   style on it (LYS8015) — a family is a face table, not a role.

   SIZE: `step ±n` is LilyPond's `font-size` — n magsteps (2^(n/6)) relative to the role's
   ENGRAVING default, so `barNumbers step +1` means "one step larger than a bar number is",
   and it survives the default moving when a port lands. It is the primary form for a
   second reason: the LilyPond twin writes it as `\override BarNumber.font-size = #1`
   (`lysc ly`), so a score that uses it stays comparable. `size n` is the absolute em in
   staff spaces (0.5..20) for the writer who needs a number; the twin cannot write it
   (there is no LilyPond spelling that composes with the grob's own size) and warns, so
   its geometry is NOT reproduced by the twin. One entry takes one of the two (LYS8017);
   a step outside ±12 or a size outside the range is LYS8016.

   STYLE: `bold`, `italic`, `regular` — `bold italic` combine, `regular` clears; the last
   word decides. A written style REPLACES the engraving's decision for that role rather
   than adding to it: `tempo italic` sets the marking italic, not bold-italic, and
   `text regular` turns a TextScript's italic off.

   RESOLUTION, per attribute: the role's own entry, then its group's, then the engraving's
   default — the same narrower-wins rule as the face, applied to the size and to the style
   independently, so `lyrics step -1` and `stanza bold` compose (a small bold stanza
   number). A leaf that writes any size ends the search: `stanza size 3` is not scaled by
   `lyrics step -1`.

   ⚠️ NOT EVERY ROLE READS ITS SIZE AND STYLE FROM THE PLAN YET. The face reaches every
   role; the size and the style reach the roles whose every reader — the draw, the space
   reserved for it, the collision skyline — asks the plan (TextRoles.PlanReachOf, held to
   the page by a test): title, subtitle, composer, poet, instrument, the lyric syllables
   (through `lyrics`), stanza, chord, diagram, tempo, mark, pedal, navigation, text,
   dynamics, partCombineText, barNumbers, tuplet, volta, ottava, bend, tabTechnique,
   clefOctave, tab, time — size and style both; finger and figuredBass — size only: they
   are Emmentaler digit runs, so a `step` moves the glyph's own font-size (design, em and
   box together, as LilyPond's font-size does) and a style has nothing to act on. `tab`
   moves the fret digit and everything measured from
   it (the column it is given, the bite out of its string line, the stem's near end, a tie's
   clearance) and NOT the string spacing, as LilyPond's `TabNoteHead.font-size` leaves the
   TabStaff's `staff-space` alone; `clefOctave` moves the drawn digit, which is reserved
   nowhere; `time` moves the compound numerator's '+' (the one piece of a time signature
   drawn as text — its digits are Emmentaler glyphs and do not step) together with the
   column width the signature is booked at. A style on a size-only role is a WARNING
   (LYS8018) rather than a silent no-op — the face on the same entry still binds. A group
   warns only when none of its roles follows.

   A chord symbol's accidental (an Emmentaler glyph one step under the name) and the
   metronome mark's note glyph (\smaller of the mark) step with their text, as they do
   under a LilyPond font-size override; the boxed label's frame padding scales with its
   step (LilyPond's box-padding × magstep). The sustain pedal's "Ped." is a glyph run and
   does not follow `pedal step`.

   `mono` is NOT a key: no text in this engine is monospace, and a binding that reaches
   nothing looks exactly like one that works. An unknown key is an ERROR for the same
   reason; a key bound twice in one block is a warning and the last one wins.
   (LilyPond's third family IS `typewriter`; the two layers above are otherwise LilyPond's
   own — `\paper { property-defaults.fonts.serif = "…" }` for the broad one and
   `\override GROB.font-name` for the narrow one. The GROUPS are this language's addition.
   Verified against the 2.26 tree on 2026-08-18: input/regression/font-family-override.ly
   and font-name.ly.)

   A NAMED FACE THIS MACHINE DOES NOT HAVE is a WARNING, with or without `embedded` —
   whether a font is installed is a property of the machine and not of the source, so an
   error would let a runner's contents fail an author's score. (Until 2026-08-18 only a
   directive that also said `embedded` was checked, so a face nobody had was accepted in
   silence when it did not.)

   A BOUND FACE IS MEASURED, not only drawn — since 2026-08-18. The layout reserves space
   with the same file the string is drawn in, so a title in a wide face gets a wide box.
   Before that the reservation always used the bundled face and the two disagreed by −2.05
   to +3.61 staff spaces on ordinary strings (measured 2026-08-18 at 2.2 ss).

   ⚠️ THIS MAKES THE PAGE DEPEND ON THE MACHINE, for a score that names a face: where the
   face is not installed the reservation falls back to the bundled one, and the page is
   spaced differently. That is LilyPond's own exposure and for the same reason — a
   `font-name` there goes to fontconfig — and it is why a missing face WARNS rather than
   passing in silence. A score that names no face is unaffected: the bundled files ship.

   ⚠️ `embedded` DOES ONE THING: it subsets the named faces into an exported PDF. It is not
   a switch on how anything is measured or drawn.

   Weight and slant and size ARE the score's since 2026-09-08 — `bold` / `italic` /
   `regular` and `step` / `size` above — for the roles that read them. *)

(* NAMED BLOCKS, AND THE PER-SCORE REFERENCE (fonts and paper share this shape).
   Without a name the block is the FILE DEFAULT — one per file, every score that
   references nothing inherits it. With a name it is a DECLARATION and binds nothing
   by itself: a score references it as a ScoreItem, optionally overriding part of it —

     fonts house { serif "Georgia"  lyrics "Charis SIL" }
     score  { fonts house  staff melody }
     score parts { fonts house { lyrics "Noto Serif CJK JP" }  staff melody }

   The reference REPLACES the file default (resolved = built-in defaults + the named
   block + the override block, never a hidden chain through the unnamed default), and
   the override block reads as if its entries were written at the END of the named
   block: the last same-key entry wins, with no duplicate warning across the two
   blocks — overriding a key is the block's purpose. ⚠️ The narrower-spelling rule
   keeps winning WHICHEVER block a binding came from: a house block's role binding
   (stanza) survives a score overriding the group (lyrics), deliberately — a house
   style's deliberate role choices outlive a score swapping the broad base, and a
   role is overridden by writing the same or a narrower key.

   An unknown reference name is an error naming the declared blocks, a reference
   that resolves to nothing binds nothing (the score keeps the file default), two
   declarations sharing a name is an error, a named block no score references is a
   warning, and a second reference in one score warns — the last wins. *)

(* Example:
   fonts {
     serif     "Georgia"
     lyrics    "Charis SIL" "Noto Serif CJK JP" step -1
     stanza    bold
     chord     as serif
     title     "Cormorant" size 3.8 bold
     mark      "Charis SIL" step +1
     tempo     italic
     embedded
   }
*)

### 2.5 Paper

PaperDecl      = 'paper' , [ Identifier ] , PaperBlock ;
PaperBlock     = '{' , { PaperEntry } , '}' ;
PaperEntry     = 'size' , ( SizeName | String ) (* a whole page by name - see below *)
               | PaperScalarKey , Length
               | 'staffSpace' , Number , LengthUnit           (* the unit is required - see below *)
               | 'shortestDurationSpace' , Number             (* unitless, > 0 *)
               | PageCountKey , Integer                        (* >= 1 *)
               | 'raggedRight' | 'raggedBottom' | 'breaksOnly'   (* bare flags - see below *)
               | SpacingKey , SpacingBlock ;
SizeName       = Word-run ;                     (* the GLUED tokens after 'size' read
                                                   as one word - b5 lexes as a pitch
                                                   and a duration, 17x11 as a number
                                                   and a word, and adjacency joins
                                                   them back into the name they spell *)
PaperScalarKey = 'paperWidth' | 'paperHeight'
               | 'leftMargin' | 'rightMargin' | 'topMargin' | 'bottomMargin'
               | 'indent' | 'shortIndent'
               | 'spacingIncrement' ;
PageCountKey   = 'systemsPerPage' | 'minSystemsPerPage' | 'maxSystemsPerPage'
               | 'measuresPerSystem' ;
SpacingKey     = 'systemSystemSpacing' | 'scoreSystemSpacing' | 'markupSystemSpacing'
               | 'scoreMarkupSpacing' | 'markupMarkupSpacing' | 'topSystemSpacing'
               | 'lastBottomSpacing'
               | 'staffStaffSpacing' | 'staffGroupStaffSpacing'
               | 'defaultStaffStaffSpacing'
               | 'nonStaffRelatedStaffSpacing' | 'nonStaffUnrelatedStaffSpacing'
               | 'nonStaffNonStaffSpacing' ;
SpacingBlock   = '{' , { SpacingEntry } , '}' ;
SpacingEntry   = ( 'basicDistance' | 'minimumDistance' | 'padding' ) , Length
               | 'stretchability' , SignedNumber ;
Length         = SignedNumber , [ LengthUnit ] ;
LengthUnit     = 'mm' | 'cm' | 'in' ;
SignedNumber   = [ '-' ] , ( Integer | Decimal ) ;

(* THE PAGE'S DIMENSIONS — paper size, margins, indents, and the vertical spacing
   specs. One UNNAMED block per file (a second one warns and the last wins, like
   every repeated global). A NAMED block is a per-score declaration — the reference
   shape, the replace-the-default rule and the override reading are the fonts
   block's, spelled out in the note at the end of 2.4:

     paper wide { paperWidth 250mm }
     score  { paper wide  staff melody }
     score parts { paper wide { topMargin 12mm }  staff melody }

   The vocabulary is LilyPond's \paper variables camelCased, and every
   default equals LilyPond's a4 default.

   SIZE IS A WHOLE PAGE BY NAME: `size b5` sets the width, the height, AND the four
   margins, scaled the way LilyPond's set-paper-size scales them (scm/paper.scm
   set-paper-dimensions) — each margin default multiplied by the size's ratio to a4
   (horizontal by width, vertical by height) and rounded to whole millimetres. So
   `size a4` is the identity, and `size b5` gives 13mm sides and 8mm top/bottom.
   The name is BARE — a closed vocabulary's values are bare in this language, like a
   clef's or a tuning's — and the quoted form is the escape for the few names that
   carry a SPACE (`size "ansi a"`), the lyric syllable's rule (a quoted single word
   is accepted the same way). The names are LilyPond's documented-paper-alist,
   transcribed whole (a4..a10, b0..b10, c0..c10, letter, legal, tabloid, and the
   rest), PLUS `jisb5` (182 x 257) which is Lily#-OWN: the ISO b5 is not the
   Japanese B5, Japanese sheet music commonly uses JIS B5, and LilyPond has no JIS
   entries. An unknown name is an error listing the table.

   `size` reads at its position like every other key — a later `topMargin` overrides
   its margin, a later `size` overrides an earlier margin. That second half is a
   deliberate divergence from LilyPond, whose set-paper-size preserves an earlier
   left-margin while clobbering an earlier top-margin (an artifact of its module
   mechanics): Lily# keeps the block's one rule, later wins, for every key alike.
   Write `size` first and the two engines agree everywhere.

     paper { size jisb5 }
     paper concert { size b4  raggedRight }
     score parts { paper concert { size a4 } }

   A BARE NUMBER IS STAFF SPACES — the unit everything else in this language is
   measured in. A physical unit is a word GLUED to its number, one quantity:
   210mm, 29.7cm, 8.5in (LilyPond spells the same thing 210\mm). A spaced
   `210 mm` reads as a key named mm and is refused with the glued spelling in the
   message. The conversion is 1 staff space = 5 TeX points = 127/72.27 mm, rounded
   to six decimals — exactly how the engine's own defaults were computed, so a book
   that states a default IS the default, byte for byte.

   THE STAFF-SPACING FAMILY LIVES HERE, not in override, although LilyPond keeps it
   on grobs (StaffGrouper.staff-staff-spacing) and contexts: every one of these
   quantities is applied score-wide in one pass, and paper is the spelling whose
   meaning IS score-wide, while an override would drag in a scope machinery (once,
   staff tags) that would parse and then silently not apply (user decision
   2026-08-23, GRAMMAR_AUDIT 2.1/2.2).

   THE STAFF'S SIZE, THE PAGE COUNTS AND THE SHORTEST NOTE'S SPACE (owner's decision
   2026-10-05; they came in from `lysc --set`, LilySharp-Omr's proposals P2/P3):
   `staffSpace 1.5mm` is the distance between two staff lines on the paper (LilyPond's
   set-global-staff-size; the default 20pt staff is 1.757299mm). The page keeps its
   millimetres — the paper, the margins, the indents, every length written in mm/cm/in —
   so a smaller staff puts more music on the page, and the outputs keep the paper's size.
   It needs its unit (a bare number would be staff spaces, the unit it sets) and is read
   AHEAD of its block's other entries, whose millimetres it converts wherever it stands.
   `systemsPerPage N` / `minSystemsPerPage N` / `maxSystemsPerPage N` are LilyPond's
   \paper variables with LilyPond's meaning (the lines are re-broken to fill the pages; a
   floor binds no last page); one block writing systemsPerPage beside either of the others
   is an error, and a later block writing one clears the other. `measuresPerSystem N` is
   Lily#-own: exactly N bars to every system, the written break / pageBreak giving way.
   `shortestDurationSpace` is LilyPond's SpacingSpanner.shortest-duration-space, in spacing
   increments, beside spacingIncrement.

   NOT HERE, deliberately: the line/page-breaking algorithm switches (engine tuning, not a
   dimension of the picture). `raggedRight` and `raggedBottom` are bare flags — writing one turns it on.
   `raggedRight` keeps every line at its ideal width (LilyPond's ragged-right);
   `raggedBottom` keeps every PAGE's systems at their natural spacing (LilyPond's
   ragged-bottom). Without it only the LAST page is ragged (LilyPond's ragged-last-bottom
   default), so a `pageBreak` that leaves one system on a first page justifies that system
   to the page bottom, half a page below the title — both engines do, by default.
   `breaksOnly` (owner's decision 2026-10-05) breaks lines and pages ONLY at the written
   `break` / `pageBreak`: every other bar line is closed to both (LilyPond's
   line-break-permission and page-break-permission ##f on the Score's columns). For a score
   copied from a page — an OMR reader writes the original's breaks and this flag — so its
   systems and pages fall where the original's did. A line that cannot hold its bars is
   squeezed and a page that cannot hold its systems runs over, as in LilyPond; a plain
   `break` is not a page break under it.

   `stretchability` is unitless (a spring flexibility), so a physical unit on it is
   refused. paperHeight 0 keeps the single content-driven page.

   An unknown key is an ERROR, the fonts block's reasoning: a setting nobody reads
   looks exactly like one that works. A key set twice in one block warns and the
   last one wins. *)

(* Example:
   paper {
     paperWidth 210mm
     paperHeight 297mm
     leftMargin 15mm
     raggedRight
     systemSystemSpacing { basicDistance 12  stretchability 60 }
   }
*)

### 2.6 Layout

LayoutDecl     = 'layout' , [ Identifier ] , LayoutBlock ;
LayoutBlock    = '{' , { LayoutEntry } , '}' ;
LayoutEntry    = 'markTempo' , MarkArrangement
               | 'barNumbers' , BarNumberPolicy
               | 'accidentals' , AccidentalStyle
               | 'sectionLabels' , SectionLabelStyle
               | 'sectionLabelAlign' , ( 'center' | 'left' )
               | 'partCombineText' , Boolean
               | 'chordQualities' , ChordQualityStyle
               | 'minorChords' , MinorChordCase
               | 'chordDiagrams' , ( 'written' | 'none' | 'all' )   (* which chords draw a diagram; default written *)
               | 'chordTuning' , TuningName            (* the tab's 'tuning' words: the tuning a chord with no fretted part draws on; default guitar *)
               | 'chordNames' , ChordNameMode
               | 'chordList' , Boolean
               | 'compressRests' , Boolean
               | 'ottavaLine' , ( 'dashed' | 'wave' )   (* an ottava's line: dashes and a hook (default), or a wave with no hook *)
               | 'restStyle' , ( 'default' | 'classical' | 'z' )   (* the shape of the quarter rest: the modern one (default), a mirrored eighth rest, or a z with a knob at each end *)
               | 'headStyle' , ( 'default' | 'old' )   (* the shape of the half-note head: the modern one (default), or an old engraving's thick, tilted head with a thin slit *)
               | 'clefStyle' , ( 'default' | 'old' )   (* the shape of the G and F clefs: the modern ones (default), or an old engraving's *)
               | 'tremoloBeams' , ( 'gapped' | 'joined' )   (* a two-note tremolo's beams: kept off the stems (default), or reaching both stems *)
               | 'voltaBracket' , VoltaLength        (* VoltaLength: 'all' | 'line' | Integer >= 1 — §6 StructureVolta *)
               | StyleKey , Number                     (* > 0, no unit *)
               | ( 'Beam.damping' | 'Dots.padding' | 'Accidental.rightPadding' ) , Number   (* >= 0 *)
               | 'LedgerLine.thickness' , Number , Number    (* >= 0, not both 0 *)
               | 'cueSize' , [ '-' ] , Number ;             (* -8..0: LilyPond's font-size step, default -4 *)
StyleKey       = 'lineThickness' | 'StaffLine.thickness' | 'LedgerLine.lengthFraction'
               | 'Stem.thickness' | 'Stem.lengthFraction' | 'Beam.thickness' | 'NoteHead.scale'
               | 'BarLine.thinThickness' | 'BarLine.thickThickness' ;   (* a dotted key is a word, a
                                                   dot and a word with nothing between *)
ChordNameMode  = 'shape' | 'sounding' | 'both' ;
MarkArrangement = 'stacked' | 'beside' ;
BarNumberPolicy = 'lines' | 'none' | 'every' , Integer ;
AccidentalStyle = 'default' | 'modern' | 'modernCautionary' | 'forget' | 'noReset' ;
SectionLabelStyle = 'boxed' | 'plain' | 'none' ;
ChordQualityStyle = 'symbols' | 'words' ;
MinorChordCase = 'upper' | 'lower' ;
Boolean        = 'true' | 'false' ;   (* the language's one boolean spelling, as removeEmpty *)
ShapeTable     = '{' , { ShapeEntry | 'section' , Identifier , '{' , { ShapeEntry } , '}' } , '}' ;
ShapeEntry     = ChordSymbol , { [ TuningName ] , Shape } ;   (* the symbol and shapes a ChordRowEntry writes; a name alone: the usual shape *)

(* THE SCORE-WIDE DISPLAY SWITCHES — closed vocabularies that say how a class of symbol
   is drawn or arranged: no unit, no grob scope, one answer for the whole page. The
   third block of the 'fonts' / 'paper' shape, with the same two tiers: one UNNAMED block
   per file is the default (a second one warns and the last wins, like every repeated
   global), a NAMED block is a per-score declaration a score references — the reference
   REPLACES the file's default, and an override block on the reference reads as if
   written at the end of the named block (the note at the end of 2.4):

     layout chart { markTempo beside  barNumbers every 4 }
     score  { layout chart  staff melody }
     score parts { layout chart { barNumbers lines }  staff melody }

   THE LINE AGAINST 'paper' (user decision 2026-09-11): a quantity with a UNIT — a
   length, a justification flag — is the page's and lives in paper; a switch among a few
   drawings lives here. The one family of NUMBERS here is the engraving style (owner's
   decision 2026-10-05): how thick the lines are and how long the stems — LilyPond's
   \layout { \context { \Score \override Stem.thickness = … } }, score-wide — each a multiple
   of a line thickness or staff spaces, never a page length. lineThickness (0.1 staff
   space) is the line every other is a multiple of; StaffLine.thickness (1.0) the staff's
   lines, and every line stated in them follows (stems, ledger lines, ties, slurs, hairpins,
   brackets) while the bar lines read lineThickness alone, as LilyPond's do;
   LedgerLine.thickness 1.0 0.1 staff line thicknesses plus staff spaces;
   LedgerLine.lengthFraction (0.25) how far a ledger line reaches past its head on each
   side, in head widths — the spacing does not move, as LilyPond's; Stem.thickness
   (1.3) in staff line thicknesses; Stem.lengthFraction (1.0) every stem's length, a grace's
   and a cue's keep their own; Beam.thickness (0.48) in staff spaces — the beams are placed
   for it; Beam.damping (1) how much a beam's slope is flattened, LilyPond's: the slope
   stays under 0.6 / damping, 0 leaves it undamped and 10000 or more lays the beam flat;
   Dots.padding (one dot's width, 0.45) the gap before a note's or rest's first dot, in staff
   spaces; Accidental.rightPadding (0.15) the gap an accidental keeps from its head beyond
   LilyPond's fixed 0.2 — both reach the spacing, as LilyPond's do; NoteHead.scale (1.0) the
   note heads' size, a factor — LilyPond's NoteHead.font-size, 6·log2 of it: the stems, ledger
   lines, dots, accidentals, ties and the spacing follow the heads, a grace head keeps its own
   size and a cue head takes both; BarLine.thinThickness (1.9) and BarLine.thickThickness (6.0) in line
   thicknesses; cueSize (-4) a cue { }'s size as LilyPond's font-size step, -8 to 0 — the one
   number written with a sign — which every grob the cue prints follows (heads, stems, flags,
   beams, rests, dots, accidentals, its clef): -4 is 0.63 of the staff's size, LilyPond's
   CueVoice; -2 is 0.79, about a Sibelius part's (owner's decision 2026-10-31). The twin writes
   them as those overrides (cueSize as the \CueVoice context's fontSize and length-fractions).
   indent / raggedRight / spacingIncrement stay in paper on that
   rule (LilyPond accepts them in \paper too). NOT an 'override': an override reads a
   once / section scope that a whole-score switch would silently ignore.

   markTempo — how a boxed section label and the tempo mark standing at the SAME bar are
   arranged. 'stacked' (the default) is LilyPond's: the label break-aligns to the
   key/clef column and the metronome mark to the meter column, each on its own anchor,
   and where their inks meet the label stacks over the tempo. 'beside' is the chart's
   one line: the label's box stands at the line-start edge (indent + 0.3; after the
   '|:' when the line opens on a drawn repeat bar) and the tempo sits to its right, the
   digits on the label's own baseline — "[Chorus] ♩ = 132" (Lily#-OWN; user decision
   2026-09-02, HANDOFF §3; LilyPond has no such pair). A mid-line label is centred on
   its bar either way, and a mid-measure 'tempo' keeps its note column either way. The
   .ly twin cannot spell 'beside' and warns; the picture is the page's. (The key names
   the pair it arranges, a mark and a tempo, apart from the font GROUP
   'fonts { marks "Georgia" }'.)

   barNumbers — which bars carry a printed number, in LilyPond's own vocabulary.
   'lines' (the default) is LilyPond's: the first bar of every line after the first
   (barNumberVisibility = first-bar-number-invisible-and-no-parenthesized-bar-numbers,
   kept to line starts by BarNumber's break-visibility = begin-of-line-visible).
   'none' is \remove Bar_number_engraver. 'every N' is every-nth-bar-number-visible
   with break-visibility opened to end-of-line-invisible: every bar whose number is a
   multiple of N, wherever it stands in the line — and ONLY those, so under 'every 2' a
   line that opens on bar 3 opens with no number, exactly as LilyPond prints it. The
   count is a whole number of at least 1 ('every 1' numbers every bar, the first
   included). The .ly twin writes the same LilyPond words into its \layout block.

   accidentals — which notes carry a printed accidental, LilyPond's \accidentalStyle
   table transcribed for the styles whose context is the staff. 'default' (the default)
   is the 18th-century one Lily# has always drawn: an alteration holds to the bar line,
   in its own octave. 'modern' is Kurt Stone's — the same, plus cancellation in other
   octaves and in the next measure (autoAccidentals = same-octave 0, any-octave 0,
   same-octave 1), and no restore-natural (extraNatural #f). 'modernCautionary' is
   'modern' with the accidentals Stone ADDS printed in parentheses (they are its
   autoCautionaries). 'forget' remembers nothing, so every note is read against the key
   signature alone (laziness -1). 'noReset' never forgets: an accidental holds until
   something overrides it, possibly many measures later (laziness #t).

   NOT HERE, and as absences rather than approximations: LilyPond's voice / piano /
   choral families name a Voice / GrandStaff / ChoirStaff CONTEXT, and a layout switch
   is score-wide with no context to name; its neo-modern, teaching and dodecaphonic
   families need rules that are not make-accidental-rule. A style this table does not
   hold is refused at the word. The .ly twin writes `\accidentalStyle <name>` (LilyPond's
   hyphenated spelling) at the head of each part's music, where the function's own
   default context is the Staff — a book that writes no style writes nothing there.

   sectionLabelAlign — where a mid-line section name stands on its bar line. 'center' (the
   default) centres it there, as the twin's RehearsalMark is: half of it stands over the end
   of the bar before. 'left' puts its left edge on the bar line, LilyPond's own SectionLabel
   (self-alignment-X LEFT), clear of the bar before; the twin writes
   \once \override Score.RehearsalMark.self-alignment-X = #LEFT before the \mark. A name that
   opens a line stands alike either way (owner's decision 2026-10-30: a bend's "full" on the
   last note of a solo ran into the centred "LastChorus").

   sectionLabels — how a form section's name is drawn. 'boxed' (the default) is the
   frame Lily# has always drawn, and it is Lily#-OWN: LilyPond's SectionLabel grob draws
   the bare string, and the twin reaches Lily#'s picture by writing \mark \markup \box.
   'plain' drops the frame and engraves the name alone, which IS LilyPond's own picture,
   and the twin then writes \mark \markup without the \box. 'none' engraves no name at
   all — the part sheet's answer — and the twin then writes no \mark either, so the two
   pictures stay one picture. It is a DISPLAY switch: the form still plays the section,
   and MIDI / MusicXML are untouched.

   partCombineText — whether a combinedStaff prints the 'a2' / 'Solo' / 'Solo II' words.
   'true' is the default and LilyPond's; 'false' is its printPartCombineTexts = ##f, which
   the twin writes. With the words off the engraver makes no text item at all, so nothing is
   drawn and nothing is reserved. The COMBINING itself is unchanged — this switch is the
   words, not the merge.

   chordQualities — NOT the same question as 'chords NAME as names|roman', and the two
   cannot be merged either way. That clause says WHICH QUANTITY a row shows — the absolute
   chord, or its degree in the key — and it is written per ROW because one score writes
   both at once (see SHOWING ONE TRACK TWO WAYS); a layout key is score-wide by admission,
   so it could not carry a setting one score needs two values of. This key says how the
   QUALITY of whatever that clause chose is spelled. They compose: a degrees row is
   byte-identical under either vocabulary, because a Roman degree already spells the same
   four qualities its own way (° ø7 + °7) and overrides them.

   How a chord's QUALITY is spelled after the root. 'symbols' is the DEFAULT and is
   LilyPond's own picture: the four qualities its exception table names print C°, C+, Cø,
   C°7 (ly/chord-modifiers-init.ly ignatzekExceptionMusic) and a major seventh prints its
   drawn triangle (whiteTriangleMarkup) — with its number after it since 2026-11-13
   (C△7, C△9, C△13), where LilyPond prints the triangle alone for the seventh. 'words'
   spells the qualities out instead — Cdim, Caug, Cm7(♭5), Cdim7, Cmaj7 — which is the
   lead-sheet convention, and what every Lily# book printed before 2026-09-12. How the rest
   of a name is built is the same under both words (AssembledQuality's remark below).

   minorChords — whether a chord with a MINOR THIRD prints an uppercase root with its 'm'
   ('upper', the default and LilyPond's ##f) or a lowercase root with the 'm' dropped
   ('lower' = LilyPond's chordNameLowercaseMinor, which the twin writes on the ChordNames
   context). The test is the THIRD, so a diminished chord lowercases too and a 'sus' chord
   never does; the slash BASS keeps its capital, as LilyPond's chordNoteNamer does.

   MEASURED (2026-09-11, LilyPond 2.26.0, scratch/p372/probe-symbols): with both keys set
   Lily# spells c° / C+ / cø / c°7 / a7/C — character for character what LilyPond prints
   for the same chords. The rest of LilyPond's picture is in the default too: everything
   after the root is RAISED and a major seventh is the triangle polygon, both ported
   2026-09-11, and the chord row then lands on LilyPond's own 5.659653422 under the staff
   refpoint (audit/lp-geometry lyrics.chord-run.staff-to-chord, exact). Neither key reaches
   MIDI or MusicXML: a <harmony> carries the chord as data, and asks for the words.

   chordDiagrams — WHICH chords of the score draw a CHORD DIAGRAM (owner's grammar
   2026-10-31: one key, one question — the tuning, the capo and the shape table are
   'chordTuning', the top-level 'capo N' and 'chordShapes { }').
   'written' (the default): a chord with a shape — WRITTEN at it (ChordArgument,
   ChordRowEntry) or LISTED in the file's 'chordShapes { }' table (§2.2) — draws it; a name
   alone draws none (owner's decision 2026-09-28, HANDOFF §2 K). 'all': EVERY chord name draws,
   its written or listed shape else the usual one (a chord with no shape on the tuning warns
   once per symbol and tuning, LYS1038). 'none': no diagram at all, written shapes and
   '@diagram's included — one source makes a piano score and a guitar score. The twin writes a
   FretBoards context under a row's ChordNames when some entry draws (every row with 'all').

   chordTuning — the tuning a chord with NO fretted part draws its diagram on: a TuningName
   (the tab's 'tuning' words), the guitar when unset. A diagram draws on ONE tuning, strongest
   first: the fretted instrument of its part — the part an @chord's note is in, the staff a row
   stands directly above (a tab: its own tuning) — else this word, else the guitar (owner's
   decisions 2026-09-28, 2026-10-31: the part first). A chord's shape that fits no tuning a
   score draws on is not used there.

   THE CAPO (the top-level 'capo N' line, §2.2; owner's design 2026-09-28, HANDOFF §2 K2;
   the file's own line, 2026-10-31). The music
   still writes the SOUNDING chords (a row's 'Eb', '@chord(Eb)'); every shape — written at the
   chord, listed in the table, the usual one — is the shape PRESSED above the capo, drawn
   capo-relative ('Eb(x32010)' is the C shape, and its check, LYS1039, reads the pressed chord:
   the sounding chord that many semitones down); the usual shape is the pressed chord's; a
   'diagram(SYMBOL SHAPE)' item's strings sound that many semitones higher. The printed NAME is
   the pressed chord's — 'C' for a sounding E♭ — spelled in the key that many semitones below
   the key at the bar (the key's own letter for the note, else a natural, else the key's side of
   the accidental; the tritone falls to F♯: owner's decision 2026-09-29), and "Capo 3" stands at
   the score's head on the header's instrument line (the poet / instrument / composer row of
   LilyPond's bookTitleMarkup) — in a score that prints diagrams ('chordDiagrams' not 'none')
   or pressed names ('chordNames shape | both'); a score of sounding names with no diagrams
   shows the capo nowhere, so it prints no line. A Roman degree is the sounding key's and is
   not moved. The .ly twin writes the pressed chords into \chordmode (so LilyPond prints the
   same names) and 'instrument = "Capo 3"' in \header; MusicXML's <harmony> stays the sounding
   chord, its <frame> the pressed shape; the MIDI plays the sounding music.

   chordNames — what a chord name shows under a capo: 'shape' (the default) the pressed
   chord's name, 'sounding' the sounding chord's, 'both' the sounding name first and the
   pressed one in brackets — "E♭m7 (Cm7)", each name with its own raised quality (the one
   symbol carries two raised runs, ChordSymbolText.BracketSuperFrom). Without a capo the three
   print the same name. The twin cannot spell 'both' (LilyPond 2.26 has no capo on its
   ChordNames) and names the sounding chord, with a warning.

   THE CAPO SUGGESTION is the editor's, not the language's: after the top-level 'capo' the
   completion lists the frets 0..7 ranked by how many of the file's chords would take a barre
   there on their usual shape (CapoAdvisor; fewest first — on the first 'chordTuning' a layout
   block writes, else the guitar), and hovering the 'capo N' line shows the same ranking. The
   writer reads it and writes a fret; there is no 'capo auto'.

   chordList — 'true' puts the CHORD LIST at the score's head, under the title rows and above
   the first system (2026-09-29, HANDOFF §2 K5 ⑤): every chord the score names — its chords
   rows and every @chord, a bare @chord by the name it derives, a degree by the chord it
   resolves to — each once, in order of first appearance, as the name the score prints (a
   capo's pressed name) over the diagram it draws there; a chord that draws no diagram in the
   score shows its usual shape here (the list is where a shape is looked up), on the layout's
   'chordTuning', else the guitar; 'chordDiagrams none' lists the names alone. The cells stand
   ChordListCellGap (3 ss) apart in the FEWEST rows that fit the line width with as nearly
   EQUAL counts as those rows allow (16 chords where 12 fit a row make 8 + 8), each row
   CENTRED on the page (owner's decision 2026-09-29, after seeing a left-set row and a 12 + 4
   split). LILYSHARP-OWN: LilyPond has no chord list; the twin writes the rows as top-level
   \markup lines of \center-column { "NAME" \fret-diagram-terse … } before the score, the
   names as plain text.

   compressRests — 'true' engraves whole-bar rests written one after another (`R1 | R1 | R1`,
   a part's sections it sits out) as ONE rest with its count, as if written `R1*3`
   (2026-10-13, user decision; grammar feedback B5). A bar's rest continues the run before it
   in its voice unless something stands between them: a section label (unless
   'sectionLabels none'), any music mark at the bar (an end mark on the bar before), a volta
   starting there, a text, anything on that staff's rest (a dynamic, a fermata), a bar line
   other than the plain one, a written break / noBreak, a key / time / clef change, a pickup.
   The run's first rest may carry its own marks, as R1*4@fermata does. A bar still joins the
   engraved run only where every staff rests. LILYSHARP-OWN: LilyPond's \compressMMRests
   leaves separately written rests apart (one Multi_measure_rest per written event — measured
   on 2.26.0); the twin defines a music function, lysCompressRests, that merges the events on
   the same rule, and wraps each part's music in it.

   restStyle — which QUARTER REST the score draws (OMR request 26, built 2026-11-13). The
   words are LilyPond's Rest.style values: 'default' the modern rest (rests.2), 'classical' a
   mirrored eighth rest (rests.2classical), 'z' a z with a knob at each end, an old French
   print's (rests.2z). The quarter rest ALONE changes (lily/rest.cc Rest::glyph_name appends
   the style for that duration only), so every other rest, and a multi-measure rest, keeps its
   glyph. Every reader of the rest's extent reads the chosen glyph's box, as LilyPond's
   do — MEASURED on 2.26.0: (0 . 0.95) x (-1.25 . 1.5624) by default, (0 . 1.0) x
   (-1.05 . 0.82) classical, (0 . 1.125) x (-0.82 . 0.82) z — so the columns after the rest
   stand further right by the wider box, a dot stands 0.45 past its right edge, and a lower
   voice's rest under the other voice's chord stands half a space higher than the modern one
   (-4.5 against -5.0 on the request's repro). A SMuFL music font draws its own
   restQuarterOld / restQuarterZ. A DISPLAY switch: the rest's value, the MIDI and the
   MusicXML are untouched. The twin writes the same word as an override of Rest.style in the
   \Score context of its \layout block. NOT HERE: LilyPond's mensural and neomensural
   styles, which change other durations and need another font's glyphs.

   headStyle — which HALF-NOTE HEAD the score draws (Calamo request 34, built 2026-11-30).
   'default' the modern head (noteheads.s1); 'old' a 19th-century engraver's, after the 1879
   Schirmer print: a thick, steeply tilted oval whose hole is only a thin slit. LILYSHARP-OWN:
   LilyPond has no such head (its NoteHead.style words are mensural heads), so the head is
   Lily#'s own outline, in no font, and the twin writes nothing. The half and the dotted half
   ALONE change; the whole note, the breve and a styled head (@notehead.…) keep theirs. The old
   head is drawn into the modern head's box, with its advance and stem anchors, so nothing on
   the page moves. A DISPLAY switch: the note's value, the MIDI and the MusicXML are untouched.

   clefStyle — which G AND F CLEFS the score draws (Calamo request 34, built 2026-11-30).
   'default' the modern clefs; 'old' a 19th-century engraver's, after the same print: the G
   clef's lower curl (the ball under the staff) smaller, the F clef's two dots close together
   near its body, and the small change F clef the same clef made smaller, as dark. LILYSHARP-OWN, as
   headStyle: Lily#'s own outlines, and the twin writes nothing. The line-start clefs, the
   change clefs and a cue's clef change; the C, percussion and tab clefs, and an octave clef's
   digit (placed as today), do not. Each old clef stands in the modern clef's box, advance and
   skyline profile, so nothing on the page moves.

   tremoloBeams — how the beams of a TWO-NOTE TREMOLO ('repeat tremolo N { a b }') meet its
   stems (Calamo request 28, built 2026-11-19). 'gapped' (the default) is LilyPond's: the beams
   nearest the heads stop 0.8 short of each stem, so the figure is not read as an ordinary
   beam. 'joined' is an old print's: the beams reach both stems — LilyPond's Beam.gap at 0
   through the same lines (lily/beam.cc Beam::get_gaps), so a whole-note pair's beams run from
   one head's inner edge to the other's, and still keep the accidental-padding off the last
   chord's accidentals. A pair of half notes has no gapped beam under either word. A DISPLAY
   switch: the notes' values, the spacing, the MIDI and the MusicXML are untouched. The twin
   writes '\override Beam.gap = #0' in the \Score context of its \layout block.

   voltaBracket — how far a form ending's volta bracket reaches (2026-09-28). 'all' (the
   default) covers every bar of the ending; 'line' stops at the end of the system the
   bracket starts in; a whole number N covers the ending's first N bars (all of them when
   the ending is shorter), continuing across a system break if N reaches past it. An
   ending's own '@voltaBracket(…)' after its ']' overrides the key. A bracket cut short
   always ends straight — the hook means "the ending ends here". The twin writes
   VoltaBracket.musical-length for N and kills the later pieces for 'line'; MusicXML stops
   the <ending> at the Nth bar as "discontinue" (a MusicXML file carries no system breaks,
   so 'line' writes the whole ending there).

   The keys are case-sensitive (a paper key's rule; a wrong-case key is refused with its
   right spelling); the value words are the language's closed vocabulary, canonical case
   only. Neither the keys nor the
   words are reserved — 'part markTempo { … }' compiles. An unknown key is an ERROR, the
   fonts block's reasoning: a switch nobody reads looks exactly like one that works. A
   key set twice in one block warns and the last one wins. A brace inside the block is
   refused where it stands: no layout key opens a block. *)

(* Example:
   capo 3
   chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }
   layout {
     markTempo beside
     barNumbers every 4
     accidentals modern
     sectionLabels none
     partCombineText false
     chordQualities words
     minorChords lower
     chordDiagrams all
     chordTuning ukulele
     chordNames both
     chordList true
     voltaBracket line
     compressRests true
     restStyle z
     headStyle old
     clefStyle old
     tremoloBeams joined
   }
*)

### 2.7 Mix

MixDecl        = 'mix' , Identifier , MixBlock ;    (* every mix has a name *)
MixBlock       = '{' , { MixRow } , '}' ;
MixRow         = MixLine , MixSetting , { MixSetting } ;
MixLine        = PartRef                            (* a part's instrument *)
               | 'chords' , [ Identifier ]          (* a chord track's sound - alone, the unnamed track's *)
               | 'voice' , [ PartRef ]              (* the voice that sings the part - alone, the unnamed part's *)
               | 'audio'                            (* the recording beside the file - the mixer's AUDIO *)
               | 'score'                            (* the score's sound as a whole: everything but the recording *)
               ;
MixSetting     = 'volume' , Level
               | 'pan' , Place
               ;
Level          = [ '+' | '-' ] , Number , 'dB' ;    (* glued: -3dB, +2.5dB, 0dB *)
Place          = Integer , ( 'L' | 'R' ) | 'C' ;    (* glued: 20L, 100R - or C, the middle *)

(* HOW LOUD EACH LINE SOUNDS, AND WHERE IT STANDS (owner's decisions 2026-11-28,
   docs/mix-engine-design.md §4) - the preview's and the exports' sound, written in the file. The
   printed page does not read it. A block of the 'fonts' / 'paper' / 'layout' kind with one
   difference - EVERY MIX HAS A NAME, and there is no unnamed block for a file's default:

     mix stage { melody volume -3dB pan 20L   bass volume +2dB } a mix, by its name
     score        { staff melody  tab bass }                   names no mix: sounds as written
     score live   { mix stage  staff melody  tab bass }        sounds with 'stage'
     score lesson { mix stage { bass volume +6dB }  tab bass } 'stage', its bass louder here

   - A score sounds with the mix it NAMES among its items. A block after the name lays its rows
     over that mix for this score alone: it changes the settings it writes and leaves the
     others. A score that names no mix sounds as written - every line at 0dB, in the middle.
   - A block with no name is an error, at the top level and as a score's item alike (LYS9211,
     "a mix has a name"). A named mix no score names is fine: the preview's list and
     'lysc wav --mix NAME' can choose it.
   - A ROW is a line and its settings. Rows are cut by their WORDS, not by lines: a word that is
     no setting opens the next row - so a part named 'volume', 'pan', 'on' or 'off' cannot be a
     row. The unnamed part is 'part', the unnamed chord track 'chords' alone.
   - 'volume' is the line's fader, in dB over the level it is written at: 0dB changes nothing,
     -6dB is half, +6dB (the top) twice, and -60dB (the bottom) is SILENCE. The unit is glued to
     its number and spelled 'dB'. 'pan' is the place between the speakers: 1-100 toward the left
     (L) or the right (R), or C. A setting not written leaves the line as it is.
   - 'on' and 'off' are a line's SWITCH (owner's decision 2026-11-28), words with no value among
     a row's settings: 'bass volume +2dB off', 'drums off', 'harmony on'. 'off' - the line does
     not sound, its volume and pan kept ('volume -60dB' silences a line too, and loses its
     level). 'on' - it sounds, in every score that sounds with the mix: ALSO a part the score
     does not sound (one not among its staves), a voice it does not sing, the instrument of a
     part it only sings. Neither written: as the score has it. They are a part's, a chord
     track's and a voice's; the recording and the score take none (LYS9202).
   - A mix is shared by the file's scores: a row whose part a score does not sound is nothing
     there - unless the row turns the part 'on'. A row naming NO line of the file is an error
     (LYS9201).
   - 'mix' is no keyword: a part may be named mix ('staff mix' renders it; a bare 'mix' in a
     score is the mix item), and a singer's setting is still spelled 'mix.NAME'. A name stands on
     the word's own line.
   - Errors: a word that is neither a line nor a setting where it stands, or a brace inside the
     block (LYS9202; a row that sets nothing is its warning), a value the setting does not take
     or a level off the fader (LYS9203), a bare 'mix' at the top level (LYS9205: it takes a name
     and a block; a named one without its block LYS9208), a score's bare 'mix' (LYS9209: it
     names its mix), a block with no name (LYS9211), a reference to no declared mix
     (LYS9206), a name declared twice (LYS9207). Warnings: a line's setting written twice in one
     block (LYS9204), two mix items in one score (LYS9210) - the last takes effect.
*)

### 2.8 Expression Map

ExpressionDecl = 'expression' , String , [ 'from' , String ] , [ '{' , { ExpressionRow } , '}' ] ;
                                                  (* a block, or a from file, or both *)
ExpressionRow  = 'dynamics' , ( 'velocity' | 'cc' , Integer )   (* the controller 0-127 *)
               | Techniques , Action , { Action } ;
Techniques     = Technique , { '+' , Technique } ;              (* called up together *)
Technique      = 'natural' | 'legato' | 'tremolo' | ArticulationName
               | TechniqueWord                                  (* pizz, conSord, ... *)
               | String ;                                       (* a library's, as @tech("...") *)
Action         = 'key' , Key , [ 'vel' , Integer ]              (* a keyswitch, its velocity 1-127 *)
               | 'cc' , Integer , Integer                       (* a controller and its value *)
               | 'program' , Integer                            (* a program change 0-127 *)
               | 'channel' , Integer ;                          (* the notes move to it, 1-16 *)
Key            = Integer | NoteName ;                           (* 0-127, or C-2..G8 with C3 = 60 *)

(* WHAT A VST3 SOUND DOES WITH THE SCORE'S TECHNIQUES (owner's decisions 2026-12-01; Suonatore
   docs/expression-design.md) - read by Suonatore, the player of a part's 'sound "PLUGIN/SOUND"'.
   The printed page, the .mid and the preview do not read it.

     expression "HALion Sonic/Solo Violin" {
       dynamics cc 11            the dynamics as a curve on CC11 (default: velocity alone)
       natural key C0            a note with nothing else on: the keyswitch C0 (24)
       legato key C#0            a note under a slur
       staccato key 26 vel 100   an articulation, by its name (@harmonic is the flageolet)
       tremolo key E0            a tremolo note (c2:32): one long note, the restrikes joined
       pizz key F0               a technique word held (@pizz ... @arco)
       pizz + conSord key F0 key F#0    both on at once: this sound, sending two keyswitches
       "Leg Agile" cc 32 40      a library's own, called up by @tech("Leg Agile")
       colLegno program 5 channel 2
     }
     expression "BBC Strings/Violins" from "Violins - BBC.expressionmap"
     expression "HALion Sonic" from "halion.expressionmap" { tremolo key 30 }

   - The string names one sound ("PLUGIN/SOUND") or an instrument ("PLUGIN": all its sounds). A
     part takes the map for its sound before the one for its instrument; of two for the same,
     the first - a book's own wins over one a 'using' brings (its text is appended after).
   - A note's techniques: the articulations written on it, a tremolo, legato under a slur, the
     technique words held (@pizz until @arco: §6) - natural always - and the library's technique
     held (@tech("...") until another or @!tech). It plays the sound whose techniques are ALL on,
     the one with the most; of two alike, the first. A technique no sound has is passed over.
   - Keyswitches are MIDI note numbers or note names read with C3 = 60, as Steinberg's
     instruments show them (C0 is 24); the number is the same in every DAW.
   - 'from "FILE.expressionmap"': the sounds of a Cubase expression map, looked for as a using's
     file is (beside the book, then the library), both its forms (Cubase 15's too). Its
     articulations are matched to the techniques by Cubase 15's technique ID (pt.staccato), else by
     their names with case, punctuation and a parenthesised tail aside ("Legato (Vel E R)" is
     legato; "Long" and "Sustain" are natural); the others are the library's, called up by
     @tech("...") with the name. The block's rows replace the file's sounds of the same techniques
     or add to them. Not read: remote keys, note changers, groups, off-messages.
     The lightbulb on it, "Write the map in Lily#", writes the file's sounds and the block's rows
     over the declaration as rows of Lily#'s own (from left out): the book is whole in one file,
     and the map reads and changes as text. A Cubase map is never embedded as its XML.
   - A common map stands in a file of the library (Documents\Lily#\Library, or the folders of
     lilysharp.library.folders) and a book brings it with 'using "halion-sonic.lys"'.
   - 'expression' is a word, not a reserved one: matched at the head of a top-level item.
   - Errors: no quoted target (LYS9212), a word that is no row, a value missing or off its range,
     a row sending nothing, or a brace inside the block (LYS9213). Warning: a row written twice in
     one map (LYS9214) - the last is read. A from file not found or unreadable is said by the
     song (its Problem), not here.
*)

================================================================================
## 3. Part Definition
================================================================================

(* Parts declare instruments/voices. Header attributes are written BARE — the same
   command form as the top-level commands (name then value, NO '='). *)

PartDecl       = ( 'part' | 'strokes' ) , [ PartName ] , [ String ] , [ PartBody ] ;  (* String = display name *)
                 (* 'strokes NAME { … }' (owner's design 2026-11-01) is a part that holds a
                    RHYTHM and no pitch: VALUES ('4 8 8 4 4' - each a slash note whose '/' goes
                    unwritten, the part having no other head: Parser.ParseStrokeOfBareValue,
                    for a by-part body and a section's cell alike, '/4' still read as itself),
                    rests, ties, bar lines and the repeat marks '%'. A note, a chord, a drum, a
                    'q' inside it is LYS2021 (Semantics.StrokesContentValidator). The score
                    draws it as a ONE-LINE staff with no clef, key or name only where it writes
                    'strokes NAME' (StaffRender). A chords row that PLAYS it ('chords NAME plays
                    STROKES', ScoreItem) says how the row SOUNDS - the MIDI strikes the row's
                    chord at each stroke - and draws nothing of the strokes. A row 'lyrics … on
                    STROKES' puts words under the strokes. It needs no 'instrument' (the
                    composition checks pass it by). *)
                 (* An UNNAMED 'part { … }' (2026-10-09) is allowed only as the file's ONE
                    part (LYS1007 otherwise). A score's bare 'staff' / 'tab' renders it, a
                    section's bare music is its music, and a lyrics row under it sings it.
                    A file that declares no part at all writes its music straight into its
                    sections, and a bare 'staff' renders that the same way. *)

(* A PART NAME — and a section's — is ANY BARE WORD except the structural keywords
   (owner's decision 2026-10-03; until then an identifier and the four clef words
   treble/bass/alto/tenor). The words a name cannot be are the ones that open a block
   of their own where a name could stand, and the section settings: voice lyrics chords
   section part phrase form score tab staff ossia grandStaff staffGroup choirStaff
   condensedStaff combinedStaff layout paper fonts grace acciaccatura appoggiatura afterGrace cue
   key time tempo partial override revert once using title subtitle composer poet arranger copyright, and
   the words a form body reads as items of its own — segno fine coda dc ds al to and
   break noBreak pageBreak noPageBreak — since a section is named by the same rule
   (SyntaxFacts.PartNameReservedVocabulary — the refusal names the list). So 'part p', 'part bass',
   'part percussion', 'part q' and 'part c' all compile; a name never stands bare in a
   music stream, so a pitch letter or a dynamic is no ambiguity there. *)
PartName       = BareWord ;        (* minus the reserved words above *)
PartBody       = '{' , { PartProperty | PartLyrics } , '}' ;
PartLyrics     = 'lyrics' , Identifier ;
                 (* The words this part sings: names a track (every lyrics track has a name,
                    owner's decision 2026-12-01) and defines nothing, one statement
                    a track. A track named on a singer line or a row for a part that lists
                    others is LYS4055, hum and solfege included.
                    docs/lyrics-singer-design.md §10. *)
PartProperty   = 'clef'          , PartClefName
               | 'instrument'    , ( InstrumentPreset , [ String ] | String )
               | 'transpose'     , PitchToken
               | 'transposition' , ( TranspositionMarker | PitchToken )
               | 'range'         , PitchToken , PitchToken   (* lowest, highest — as they sound *)
               | 'tuning'        , Tuning
               | 'octave'        , Integer
               | 'pitch'         , PitchMode        (* this part's convention — own wins
                                                       over the top-level PitchDecl, §2.3 *)
               | 'pedal'         , PedalStyleName
               | 'beaming'       , 'syllabic'       (* a sung part: an automatic beam joins
                                                       only the notes of one syllable - the
                                                       notes a slur or a tie holds - and every
                                                       note that starts a syllable keeps its
                                                       own flag. A manual beam bracket still
                                                       joins what it brackets. The notes are
                                                       read, not the lyrics. Without the
                                                       property the meter beams. *)
               | 'midiChannel' , Integer           (* the MIDI channel the part plays on,
                                                       1-16 as a DAW numbers them (owner's
                                                       decision 2026-11-28): the .mid's track,
                                                       the MIDI output and the MusicXML's
                                                       midi-channel. The parts that name none
                                                       share out the channels left, the kit's
                                                       10 stepped over. Warned: two parts on
                                                       one channel with two sounds, a pitched
                                                       part on 10, a drum part naming another
                                                       (its kit stays on 10). Not in the twin:
                                                       LilyPond has no per-staff channel. *)
               | 'sound' , String                  (* "PLUGIN/SOUND": the VST3 instrument and
                                                       its saved sound Suonatore plays the part
                                                       with, written as the voice of a singer
                                                       line is (decided 2026-12-01). "PLUGIN"
                                                       alone: its first state. The step keys on
                                                       it walk the saved sounds of the instrument.
                                                       Nothing else reads it: the preview, the
                                                       .mid and the exports keep the General
                                                       MIDI sound. *)
               | 'midiInstrument' , String         (* the General MIDI sound: one of
                                                       LilyPond's 128 names, e.g.
                                                       midiInstrument "acoustic guitar (nylon)";
                                                       default = the preset's, else
                                                       "acoustic grand". It is also the
                                                       stand-in for a sung part: in the .mid,
                                                       and in the preview while no voice is
                                                       there; a sung part with no sound of
                                                       its own stands in with "choir aahs".
                                                       docs/lyrics-singer-design.md. *) ;
               (* 'lines' left this list 2026-08-19 and 'removeEmpty' 2026-09-08 (user
                  decisions): the staff-line count and hara-kiri are presentation, not
                  music, so the SCORE item that renders the part carries them —
                  'staff m as lines 1 removeEmpty all' (StaffRender, §7). The same part
                  can print five-lined in the full score and one-lined in a lead sheet,
                  and hide its empty systems in the full score while its own part sheet
                  never hides — which one part-global value could not spell. LilyPond
                  agrees: \RemoveEmptyStaves is a context mod written in a score's
                  \layout or a staff's \with, never on the music. 'pedal' stays: LilyPond's
                  pedalSustainStyle is a context property a \set may write anywhere, a
                  house style rather than a per-score choice. *)
               (* 'key' is per-part too, but the parser takes it as a KeySignature rather
                  than a PartProperty, so it is not an alternative here. *)

(* A preset is ONE word that may be spelled with hyphens (piano-right, voice-bass).
   The tail after each '-' is any BARE WORD, whatever else that word is reserved for:
   until 2026-08-19 the parser gated it on "may this word name a part?", which admitted
   an identifier and the four clef words bass/treble/alto/tenor — so voice-alto and
   voice-tenor were writable and voice-soprano was not, for no reason anybody chose. *)
InstrumentPreset = BareWord , { '-' , BareWord } ;
BareWord         = ( UnicodeLetter | Digit | '_' ) , { UnicodeLetter | Digit | '_' } ;
                   (* i.e. SyntaxFacts.IsBareWord — a KEYWORD qualifies, which is the point *)

ClefName       = 'treble' | 'bass' | 'alto' | 'tenor' | 'treble_8' ;

PartClefName   = ClefName
               | 'treble^8' | 'bass_8'
               | 'soprano' | 'mezzosoprano' | 'baritone' | 'percussion' ;

TuningName     = 'guitar' | 'guitar7' | 'guitarDropD' | 'guitarDropC'
               | 'guitarOpenG' | 'guitarOpenD' | 'guitarDadgad' | 'guitarLute'
               | 'guitarAsus4'
               | 'bass' | 'bass4' | 'bassDropD' | 'bass5' | 'bass6'
               | 'violin' | 'viola' | 'cello' | 'doubleBass' | 'mandolin'
               | 'banjoOpenG' | 'banjoC' | 'banjoModal' | 'banjoOpenD'
               | 'banjoOpenDm' | 'banjoDoubleC' | 'banjoDoubleD'
               | 'ukulele' | 'ukuleleD' | 'tenorUkulele' | 'baritoneUkulele' ;
                   (* LilyPond's whole ly/string-tunings-init.ly (2026-09-13): its symbol
                      without the `-tuning` suffix, with `<n>-string` written as the digit
                      and the words camelCased — so `bass-five-string-tuning` is `bass5` and
                      `guitar-drop-d-tuning` is `guitarDropD`. `bass4`,
                      `doubleBass` and `mandolin` are LilyPond's own second spellings of
                      tunings it also lists as `bass` and `violin`. Tablature.Tunings holds
                      the strings and is the one reader of these words. *)

Tuning         = TuningName | TuningList ;

TuningList     = String ;
                   (* A tuning WRITTEN OUT [owner approved 2026-11-13, grammar evaluation 3],
                      where a TuningName stands - a part header's `tuning` and a tab item:
                      tuning "d, a, d g a d'"   and   tab "d, a, d g a d'" gtr   (DADGAD).
                      The quoted list is the open strings from the HIGHEST STRING NUMBER
                      (usually the lowest string) to string 1, spaced, each an absolute pitch
                      name as a note is written under `octave absolute` - c is the C below
                      middle C, a quote mark raises an octave, a comma lowers one, fis and bes
                      are the black keys - at the pitch the string SOUNDS. Four to eight
                      strings. The order is the strings' and not the pitches', so a re-entrant
                      tuning is written as it is strung: "g' c' e' a'" is a ukulele. A bass
                      part is written an octave above its sound, so its strings are an octave
                      below its notes: "e,, a,, d, g," - a list with no string above c is a
                      bass's (fingered as one, no capo). A list that spells no tuning is
                      LYS4068, and the tab is the guitar's. Not a value of `chordTuning`.
                      LilyPond: stringTunings = \stringTuning <d, a, d g a d'>. *)

RemoveEmptyValue = 'true' | 'all' | 'false' ;

PedalStyleName = 'bracket' | 'text' | 'mixed' ;
                 (* 'bracket' (the default) is the SUSTAIN pedal's picture alone since 2026-11-13
                    (owner's decision): under it a @sostenuto span is "Sost. Ped." and its line
                    and an @unaCorda span the words "una corda" … "tre corde" — LilyPond's own
                    defaults for the two (pedalSostenutoStyle 'mixed, pedalUnaCordaStyle 'text) —
                    so no two pedals share an unlabelled bracket. 'text' and 'mixed' style all
                    three alike. MIDI: sustain CC 64, sostenuto CC 66, una corda CC 67. *)

TranspositionMarker = '8va' | '8vb' | '15ma' | '15mb' ;

(* ⚠️ Every one of these value words is case-SENSITIVE, `removeEmpty` included. It was the
   one exception until 2026-08-19 — and it was an exception because nobody checked it at
   all: `removeEmpty banana` compiled and was read as off, and so did `lines banana` (five
   lines), `octave banana`, `transpose banana` and `transposition banana` (no shift). The
   value each of those five names was silently the default. They are refused now.
   ⚠️ The document is a SECOND reader of these lists, so RemoveEmptyValue, PedalStyleName,
   TuningName, PartClefName and TranspositionMarker are all held to LilySharp.Core by
   DocKeywordListTests. The `octave` line above is why: it read
   `( 'absolute' | 'relative' | Integer )` for a long time, and the two words are the
   OctaveDecl directive's, not this property's. Written in a part header they parsed as a
   value no reader could read and changed nothing at all (measured 2026-08-19 against a
   control that proves the instrument can see `octave`). Nothing bound that alternation
   to anything, so nothing said so. *)

(* The three C clefs beyond alto and tenor are named for their line: `soprano` the first,
   `mezzosoprano` the second, `baritone` the FIFTH (MusicXML C on line 5). `clef baritone` is
   therefore not what a baritone singer reads — that is `instrument baritone`, whose preset
   brings treble_8, or `clef bass`. LilyPond's varbaritone, subbass and french are not names
   here. *)

(* ⚠️ ClefName and PartClefName are two vocabularies and were one production until
   2026-08-19, when the difference was measured in both directions. A PART HEADER takes
   all eleven; `clef` INSIDE MUSIC, and `staff`/`ossia` in a score, take the five of
   ClefName and refuse the other six ("Expected clef name (treble, treble_8, alto,
   tenor, bass)"). Writing the eleven as ClefName told a reader that `staff percussion X`
   is legal, and writing the five told the editor to leave `clef treble^8` uncoloured in
   the one place it is legal — both happened. *)

(* Display name: an optional quoted string right after the part name is the part's
   default printed label (the staff-left name), shared by every score that renders
   the part — `part vln1 "Violin I" { … }`. Same `symbol "label"` idiom as a
   structure section (`A "A2"`) and a staff render (`staff X "…"`). A score's
   `staff X "…"` overrides it for that score. Priority for the shown label:
   `staff X "…"` (per-score) > part display name > `instrument`'s own quoted label >
   the preset's printed name > the capitalized part identifier — the last two only
   with two or more instruments (below). (There is no `name` property — the inline
   string replaced it.) A SECOND string is the short name (`part vln1 "Violin I" "Vn. I"`,
   2026-10-13): printed from the second system on, LilyPond's shortInstrumentName; on the
   part only, and silenced with the long one by `staff ~X`. *)

(* instrument: a bare preset word (violin, cello, piano-right, …) drives the
   default clef/tuning and the MIDI timbre (never the octave), and names the staff by the
   preset's PRINTED name (InstrumentDefaults.PrintedName: alto-sax → "Alto
   Saxophone", both piano hands → "Piano"; a bare name is its family's common
   member, "Clarinet" the B♭ one, and the others name their key, "Clarinet in A").
   That name follows the ensemble default (owner's decision 2026-10-11; until then
   the preset WORD printed on every staff): it shows only when the score engraves two
   or more INSTRUMENTS — a staff is one, a grandStaff is one (a name its staves share
   prints once, centred across the brace), a staffGroup / choirStaff is its members,
   a tab or a row none. Shown or not, it is MusicXML's <part-name> (print-object="no"
   where the page prints none).
   An optional trailing quoted string overrides just the shown name, keeping the
   preset's defaults: `instrument cello "Cello I"` = cello defaults, label "Cello I",
   printed wherever the staff stands. A quoted string alone is a free-text name with
   no preset (default clef). *)

(* octave: the octave a part's bare letters are anchored to
   (`octave 2` puts a bare `c` at C2). The anchor is `octave N`, else 3; an `instrument`
   preset never moves it (owner's decision 2026-10-28). THE CLEF IS NOT A STEP
   (user decision 2026-09-15, reversing 2026-08-17): a clef in a part header, mid-music,
   on a cue or on a score's `staff bass x` only says how the staff is drawn and moves no
   pitch, as LilyPond's \clef never moves \relative. Absolute mode reads the same anchor. *)

(* Hara-kiri (removeEmpty) is NOT a part property: it is the score item's
   'as removeEmpty true|all|false' selector — see StaffRender, §7. *)

(* transposition: the part's written->sounding shift, BEYOND the octave the part's bare
   letters start from ('octave N', else 3 — never the preset or the clef, above). 'transpose' moves the written pitches; 'transposition' states
   that the written pitches sound elsewhere. A chromatic transposer's shift comes from
   its 'instrument' preset (clarinet −2, alto-sax −9, …); a concert-pitch part on a
   page for its player ('score … pitch transposed', §2.3) is PRINTED by that same shift, negated.
   A written 'transposition' REPLACES the preset's shift (explicit > preset > the tuning's), so
   'instrument clarinet transposition 8vb' sounds an octave below the page and is no longer in
   B♭. It takes an octave marker or a PITCH: the pitch a written middle C
   sounds, named absolutely (c' is middle C) — LilyPond's \transposition. 'transposition bes' is
   a B♭ instrument (−2), 'bes,' a bass clarinet or a tenor saxophone (−14), 'a' a clarinet in A,
   'g' an alto flute, 'f' a horn or a cor anglais, 'ees' an alto saxophone, "ees'" an E♭
   clarinet (+3), "c'" none (a preset's shift taken away); 'c' is 8vb and "c''" 8va. Only the
   semitones are kept (ais = bes). Case-sensitive like every value here: 'Bes' is refused. So a
   transposing instrument with no preset is its family's preset and its own transposition:
   'part bcl { instrument clarinet  transposition bes,  range d, bes'' }'. *)

(* range: the lowest and the highest pitch the part SOUNDS, named absolutely (c' is middle C),
   the lower first: 'range d, bes''' is D2 to B♭5. It replaces the preset's range for the
   out-of-range warning (LYS1052), and gives a part with no preset one ('part kids { range c' g' }').
   As it sounds, like the presets' table: a transposing part's range is not what it writes. A
   preset's range does NOT move with a written 'transposition' — the part that states one states
   the other. A tuning does not move a written range. Nothing is drawn or played differently,
   but a chord(…) item's close voicing is lifted into the range as into a preset's. *)

(* pedal: how a sustain span is drawn - the 'Ped.' text, a bracket, or 'mixed'
   (text at the start, bracket for the hold). *)

(* Examples:

   part melody                        // minimal
   part melody { clef treble }        // bare attribute: name then value
   part bass   { clef bass  instrument "Cello" }
   part fill   { clef bass  pedal text }        // pedal style is the part's
   // hara-kiri is the score's: score { staff fill as removeEmpty all }
*)

================================================================================
## 4. Phrase Definition
================================================================================

(* Reusable music fragments, referenced by bare name. Defined before use. A phrase body
   evaluates in a fresh frame (default octave/pitch/duration), so a reference means the same
   notes at every call. A phrase body MAY reference other phrases (phrase x { y }); the
   reference expands in place (its own fresh frame). What it must NOT do is reference
   itself, directly or around a ring (x -> y -> x, x -> y -> z -> x): a cycle would never
   expand to a finite piece and is rejected with LYS1027. *)

PhraseDecl     = 'phrase' , PhraseName , MusicBlock ;
PhraseName     = PartName ;
                 (* NARROWER than a part name in practice, because a phrase is played by a
                    BARE reference in a music stream and the stream reads only an identifier,
                    the four clef words and the dynamic words ppp pp p mp mf ff fff as a
                    reference (Parser.IsBareReferenceKind). A phrase named for any other
                    keyword, for 'f' (the note F), for 'q', 'chord' or a drum name is refused
                    at the declaration (LYS1030) — the reference would never reach it. *)

(* Example:
   phrase theme { c4 d e f | g a b c' | }
   section Main { melody { theme g2 g | } }
*)

================================================================================
## 5. Section Definition
================================================================================

(* Musical sections bind music to each part by name. At least one is required. *)

SectionDecl    = 'section' , PartName , [ String ] , '{' , { SectionItem } , '}' ;   (* the same name rule as a part *)

(* THE DECLARED LABEL (2026-10-09). The optional String is the text every play of the section
   prints instead of its name — written ONCE, so several forms need not repeat 'A2 "A''"':
     section A2 "A'" { }                    -- in a file grouped by part: the body may be empty
     part p1 { section A2 { c d e r } }
     part p2 { section A2 { e f g r } }
     form { A2 }                            -- prints A'
     form { A2 "A''" }                      -- the reference's own label wins: prints A''
   Only a TOP-LEVEL section takes it. A section inside a part, a lyrics track or a chords track
   is LYS0039 (every part plays the same section, so a label per part would be one property
   with as many homes as parts). Two top-level declarations that give one section different
   labels warn (LYS1045) and the first wins. A '~' on the reference still hides the label, and
   an empty declared label ('section A ""') suppresses the mark like an empty reference label. *)

(* A SECTION'S LABEL IS HIDDEN AT THE FORM REFERENCE, NOWHERE ELSE (2026-09-24). Every
   play of a section prints its rehearsal label unless that reference carries '~':
     form { A |: B [1. ~B1] :| [2. ~B2] C }   -- B1 and B2 play without a label
   A declaration takes no tilde: 'section ~A { … }' is LYS0033 (an error that names the
   form spelling). The label is a property of the PLAY, so it is read off the form line
   alone - and in a file grouped by part, where every part declares its own 'section A', there
   is no second place for it to disagree. A section with no form plays in declaration
   order and labels itself. An empty quoted label ('A ""') also suppresses the mark, and a
   label written on a '~' play is LYS0012. *)

SectionItem    = SectionSetting
               | OverrideDecl                     (* section-scoped: a default for this section on every staff *)
               | PartBlock                        (* partName MusicBlock *)
               | VoiceBlock                       (* multi-voice on one staff *)
               | LyricsBlock                      (* named lyrics track; a score places it as a 'lyrics NAME' row *)
               | ChordsBlock                      (* named chord part; a score places it as a 'chords NAME' row *)
               ;

(* A section-level setting applies to the WHOLE section — its key / meter / tempo / pickup
   prints on every part of the section, not just one voice. A section whose body is ONLY
   settings (no part blocks) is a standalone header: in a file grouped by part it states a
   section's key/meter/tempo once, parallel to the 'part' blocks, e.g.
     part melody { section A { c d e f } }
     section A { key g major }              (* applies to every part playing A *)

   ⚠️ THE FOUR ARE THE WHOLE LIST, and a setting that belongs to ONE PART is refused here
   (user decision, 2026-08-31): clef, instrument, transpose and octave go on the part
   ('part NAME { clef bass }'), and a clef change mid-piece goes in the music. Beside a
   section's part cells they belong to no cell, so nothing reads them.
     section A { clef bass  melody { c4 d e f | } }     -- LYS1035
     section A { octave absolute  melody { … } }        -- LYS1035
     section A { instrument "Tuba"  melody { … } }      -- LYS0030
   ⚠️ THE POSITION IS THE RULE, NOT THE KEYWORD. Where a section's body IS a music stream
   the same clef is ordinary music and engraves — 'part m { section A { clef bass c4 … } }'
   (grouped by part) and 'section A { clef bass c4 … }' (a single-part piece writing bare music)
   are both correct. Only a section holding CELLS has nowhere to put a loose one.

   ⚠️ THE SAME FOUR ARE REFUSED ON A PART CELL, which is the OTHER position they can be
   written in (user decision, 2026-08-31): 'section A { m clef bass { … } }'. A cell
   declares one part's music for one section; it is not where a part is declared, so a
   part setting on it has no home either. This production has never listed options on a
   PartBlock and now nothing accepts them:
     section A { m clef bass      { … } }   -- LYS1035
     section A { m octave absolute{ … } }   -- LYS1035
     section A { m instrument "…" { … } }   -- LYS1035
     section A { m transpose d    { … } }   -- LYS1035
   ⚠️ 'transpose' was the one that MOVED OUTPUT rather than being ignored: written on ONE
   section's cell it transposed the WHOLE part. Scoping it to the cell was considered and
   declined for the reason 'transpose' is not a section feature at all — the case that
   wants it (the last chorus up a semitone) is a mark on the REFERENCE, not on the
   declaration, and a cell is a declaration. *)

SectionSetting = KeyDecl | TempoDecl | TimeDecl | PartialDecl ;

PartBlock      = PartName , MusicBlock ;
                 (* A keyword name opens a cell only when the brace follows it directly —
                    'p { … }' is part p's cell, a bare 'p' is the music the arm below reads.
                    The words that open a brace of their own in music (grace, voice, cue …)
                    are reserved, so the two shapes never meet. *)

(* A lyrics track is WORDS ALONE (owner's decision 2026-11-10, docs/lyrics-singer-design.md):
   what it follows is the SCORE's to say, and who sings it the file's SingerDecl (§2).
   A score row PRINTS the words (§7) —
     - directly BELOW the staff it follows, the row IS that staff's verse: the
       syllables sit under the engraved melody, and a run of such rows stacks as
       verses in written order;
     - with 'on PART' under another part's staff, it is an independent ROW at that
       melody's rhythm WITHOUT engraving the melody (a part sheet carrying the
       chorus words — LilyPond's shape is \lyricsto over a NullVoice: the moments
       join the spacing, the notes print nothing).
   One verse is placed under every staff of a chorale
   ('staff sop  lyrics verse  staff alt  lyrics verse  …'). A target may be a part's
   named VOICE ('lyrics en on alt' over 'voice alt { }'): the words then follow that
   voice's rhythm, under its staff or as a row. A track's NAME binds nothing: the name
   of a part or of a named voice is refused for a track (LYS7008, owner's decision
   2026-11-10), as are 'on', 'hum' and 'solfege' (LYS4048). A track's body inside a part
   is LYS4049; the part's header names the track with 'lyrics NAME' (PartLyrics). A
   row with neither a staff above it nor 'on' follows the part that names its track
   when exactly one does, and otherwise keeps the even-spread lead-sheet reading (§7).

   'hum' and 'solfege' need no definition: they are made from the notes they follow.
   'singer S on PART sings hum' hums each note on ん ('lyrics hum' is LYS4050: there is
   nothing to print). 'singer S on PART sings solfege' sings the note names, and the row
   'lyrics solfege' prints them under the notes (it needs a staff above it or 'on', LYS4051).
   A STRING where a track is named is a syllable put on every note (owner's decision
   2026-11-18): 'singer S on PART sings "la"' sings them all on la, and the row
   'lyrics "la" on PART' prints it under each (the same LYS4051 with no notes to follow).
   Any syllable: "ラ", "ル", "ah", "doo" — written in the script the voice sings, in the
   file's language. The string, quotes and all, is the track's name, so it is no track to
   define or for a part to list; an empty one is an error. A part's header does not take
   one ('part p { lyrics "la" }' is not this form).
   Movable do: the key signature's major tonic is do, so a minor key's tonic is la, and a
   'key' change moves it. An altered note takes the name of its letter. The file's
   'language' picks the words: ドレミファソラシ, do re mi fa sol la ti, 哆来咪发唆拉西,
   도레미파솔라시. One name a note: a tied-into note, a rest and a grace note take none, a
   chord takes its top note. Under written words the names stand on the next row. *)
LyricsBlock    = 'lyrics' , { '@' , Expression } , Identifier , [ 'language' , LanguageName ] , '{' , { LyricMeasure | LyricVerse } , '}' ;
                 (* A lyrics track ALWAYS HAS A NAME (owner's decision 2026-12-01): parts, singer
                    lines and score rows refer to a track by its name, and the unnamed one
                    (2026-10-09 to 2026-12-01) could be referred to only by writing nothing. An
                    unnamed 'lyrics { … }' is LYS4089, as is a name that is a header word —
                    'language', 'sings', 'singer': 'lyrics language japanese { }' writes no name,
                    'lyrics language { }' names nothing; write 'lyrics words language japanese { … }'.
                    The part and chords keep their unnamed forms. A track's language is the first
                    block of that name that writes one. *)
                 (* The block's EXPRESSIONS are glued to the KEYWORD (owner's decision
                    2026-12-01): 'lyrics@whisper words language japanese { … }',
                    'lyrics@whisper@dark words { … }'. They cover every syllable inside THIS
                    block's braces — another block of the same track, in another section, has its
                    own or none. Not after the name: the name and 'language' keep their places.
                    '@ord' here is LYS4088, as on a verse (Expression, below). *)
LyricMeasure   = { LyricSyllable } , '|' ;
LyricVerse     = 'verse' , [ '~' ] , Integer , { ( ',' | '-' ) , Integer } , { '@' , Expression } , '{' , { LyricMeasure } , '}' ;
                 (* A VERSE: the words for the Nth time the section is SUNG — 'verse 1 { … }
                    verse 2 { … }' (owner's design 2026-11-01). 'verse' is contextual, like
                    'sings': a syllable elsewhere, and a legal part or track name. A list or
                    a range covers several times ('verse 1,3 { }', 'verse 1-2 { }'). The number
                    prints as the stanza number ('1.'); a leading '~' keeps the words and
                    hides it ('verse ~1 { }'). WHERE THE WORDS GO follows from the form, and
                    the number is never a row: under '|: B :|' the section prints once, so
                    its verses stack under it in order, each with its number; a section the
                    form sings again WRITTEN OUT ('Verse Verse') takes each verse at its own
                    printing, on the FIRST line under the staff, with its number before it —
                    '2.' before the second printing's words (until that day the number chose
                    the line, and the second printing drew an empty first line over its words).
                    Words with no 'verse' are sung every time. Not a repeat ending: a lyric
                    row never changes the playing order (the REPEAT STRUCTURE note in §8.1).
                    '[' and ']' mean nothing in a lyrics block. An '@' after the numbers is the
                    verse's expressions (Expression, below). *)
LyricSyllable  = LyricText , [ '-' ] | '--' | '-' | '~' | '_' ;
LyricText      = { Word , [ '[' , Reading , ']' ] } , [ '[/' , Phoneme , { '.' , Phoneme } , '/]' ] , { '@' , Expression } ;
Expression     = 'breathy' | 'whisper' | 'tense' | 'relaxed' | 'dark' | 'bright' | 'breathOut' | 'crisp' | 'kobushi' | 'ord' ;
                 (* EXPRESSIONS of the voice, glued LAST on the syllable, after its reading and
                    its phonemes (Cantoria's request 4, 2026-12-01; Music.LyricExpressions):
                    'ゆ@breathy', '漢[かん]@whisper', '병[/pp.y.eo.NG/]@crisp', chained
                    'き@whisper@breathOut'; mid-word, before the hyphen: 'Twin@crisp- kle'. On a
                    verse, after its numbers: 'verse 2@whisper { … }' covers every syllable inside;
                    on a track block, glued to its keyword: 'lyrics@whisper words { … }' (LyricsBlock).
                    Axes: breathy whisper (breath), tense relaxed (tension), dark bright (colour) —
                    one of each at a time; breathOut crisp kobushi happen once. Layers: track block <
                    verse < syllable — on each axis the innermost wins; 'き@ord' takes the words of
                    both blocks off that syllable; other axes stack, and a once-word on a block is
                    sung on every syllable in it; nothing carries on past the syllable or its block.
                    Read in any case, sent canonical. The page, the MusicXML, the LilyPond twin, the
                    .mid and the VSQX write none of them; the sung voice (lilysharp/sung, lysc wav
                    --singer) puts "expressions" on the syllable's note, never on a melisma's.
                    LYS4088 (the word is not sung): an unknown word, a mark the page draws on a
                    note ('ゆ@scoop' — write it on the note), an expression on a NOTE ('c4@breathy'
                    — write it on the syllable), a bracket after the '@', two of one axis, a word
                    twice, an amount ('@breathy(2)' — for an amount, c4@sing(breathiness 6)), an '@'
                    with no syllable before it, '@ord' on a verse or a track block. Until 2026-12-01 an '@' in a lyric
                    was plain text; a syllable that truly holds one is QUOTED: "a@b". *)
                 (* PHONEMES glued last on the syllable, before any expression (Cantoria's request 1, 2026-11-22;
                    session 1375): the voice's own symbols it is sung by — '병[/pp.y.eo.NG/]'
                    prints 병 and a DiffSinger voice sings pp y eo NG; '漢[かん][/k.a.N/]' prints
                    漢, an engine that reads words sings かん. The symbols are separated by '.'
                    (a space ends the syllable) and are the VOICE'S: another singer may not know
                    them, and says so. They reach the sung voice only (lilysharp/sung, lysc wav
                    --singer: the score's "phonemes"), on the syllable's note and never on a
                    melisma's; the page, the MusicXML, the LilyPond twin, the .mid and the VSQX
                    do not write them. Music.LyricReading.Phonemes. Unclosed, not last, with
                    nothing before them, empty ('[/pp..y/]') or holding a bracket: LYS4036, and
                    the syllable prints as written. *)
                 (* A READING glued to the word it reads (owner's decision 2026-11-08): the page
                    prints the word, a singing engine sings the reading — '漢[かん]' prints 漢 and
                    sings かん; '大[おお]空[ぞら]' prints 大空 and sings おおぞら; a stretch with no
                    reading sings as written. The MusicXML and the LilyPond twin carry the
                    PRINTED word (neither format has a reading); the .mid's lyric events (lysc
                    midi, Export as MIDI), the sung voice (lilysharp/sung, lysc wav --singer) and
                    the VSQX carry the reading (owner's decision 2026-11-12: a .mid's words are
                    as sung, lyrics-singer-design.md §16).
                    Music.LyricReading. A reading is of the stretch right before it: a '[' after
                    a space, a reading with no word before it, an empty, nested or unclosed one,
                    or a ']' on its own is an error on the syllable (LYS4036), which still prints
                    as written; a reading that is not kana, in Japanese words, is a warning (LYS4037; in another language a reading is what its voices read — pinyin, a Hangul syllable — and no warning). In Japanese words a singer line sings, a word in Latin letters with no reading is sung as kana when it is one of a small table (Ah, Oh, yeah, la, baby …; Music.LatinKana), and any other syllable that is not kana is an error (LYS4087): the voice rests on its note. A QUOTED
                    syllable keeps its brackets, as it keeps every character. *)
                 (* MEASURED 2026-08-16 — and the spacing is part of the rule, because
                    the two arms that fuse tokens keep only the pair's OUTER trivia:
                      GLUED to the word   "Hap- py"   continues that word (one syllable);
                      DETACHED  "la -- la" / "la - la" is a separate connector syllable.
                    Both spellings put the same hyphen on the same syllable — Classify
                    folds them — so the difference is only which node holds the text.
                    '~' GLUED on both sides ("va~ga") is an elision, otherwise a melisma.
                    A QUOTED syllable is its words and nothing else: "-", "~", "_", "|" and
                    "la-" print those characters, and take a note like any word. A hyphen
                    after the closing quote is the connector: "a"- or "a" --. A quoted BLANK
                    ("" or " ") takes its note and prints nothing, as in LilyPond.
                    WHICH NOTE A SYLLABLE TAKES is LilyPond's \lyricsto (2026-09-24): a
                    note the voice reaches inside a SLUR (after its first note, up to the
                    closing one) or at the end of a TIE takes no syllable — the melisma is
                    the slur's. A grace note takes none, and a slur or tie that opens on one
                    does not hold the main note after it. '__' is the extender LINE and takes
                    no note; '_' and a detached '~' take one note each, holding the previous
                    syllable. A SUNG voice holds a vowel only where it is written so: a note
                    with no syllable of its own that no '_', detached '~', slur or tie holds is
                    not sung — the voice rests there (owner's decision 2026-12-01: words that
                    end before the music, a bar written empty '| |', a quoted blank). To hold,
                    write '_'. *)

ChordsBlock    = 'chords' , [ Identifier ] , [ 'for' , PartRef ] , '{' , { ChordRowEntry | ChordExtend | ChordRowRest | Barline | ChordRowBreak | ChordRowTime | ChordRowTempo | ChordRowKey | ChordRowRepeat } , '}' ;
                 (* The UNNAMED track (2026-10-09) is placed by a score's bare 'chords' row. *)
                 (* 'for PART' (owner's decision 2026-10-28, Semantics.ChordTrackPitch): the track
                    is typed in PART's letters — under PART's 'pitch', so the player's letters of
                    a transposing part by default — and it sounds what those letters mean
                    ('chords tpc for tp { G6 }' sounds F6 for a B♭ trumpet). It is also the
                    track's default reader: a score row prints it as PART's player reads it on
                    that page. A track with no 'for' is SOUNDING pitch, printed as written: no
                    'pitch' moves it, and neither does the staff a row stands above. Any one
                    block of a name says it - another may repeat it or omit it, and a different
                    part is LYS7007; a PART that is no part is LYS7006. 'for' is contextual,
                    as a SingerDecl's 'sings' is. Switching PART's typed 'pitch' (the step keys)
                    respells the track with PART's notes. *)
ChordRowEntry  = ( ChordEntry | RomanEntry ) , [ '(' , ShapeWords , ')' ] , { TodoMark | OrMark } ;   (* '(' GLUED to the symbol;
                                                                    the symbol's own '(' list (C7(b9, #11)) comes
                                                                    first, the shapes in a second group *)
ChordRowRest   = ( 'r' | 'R' ) , [ TodoMark ] ;
TodoMark       = Annotation ;   (* GLUED: '@todo', '@todo(key)', '@todo("memo")', '@todo(key "memo")',
                                   with '.up' / '.down' after the argument *)
                 (* A MARK ON A CHORD (owner's decision 2026-10-11, docs/todo-memo-design.md §5):
                    a chord chart has no notes, so a doubt about a chord sits on its symbol —
                    `Am7@todo("Am7 or C?")`, `F(133211)@todo(o12 "barre?")`, `r@todo`. The mark is
                    read as a note's marks are; a chords row takes @todo and @or (OrMark, below) and
                    NO OTHER annotation (one written there is LYS1028). It is
                    reported as a note's @todo (LYS4026) and ringed in the preview round the
                    symbol's ink. A '@' after a space belongs to no entry (the stray report). *)
OrMark         = '@or' , '(' , ChordSymbolText , { ChordSymbolText } , ')' ;   (* GLUED, the candidates
                    space-separated: F@or(Bm Dm), C@or(F#m7b5 C/E) *)
                 (* A CHORD STILL UNDECIDED (Orecchiante request 17, owner's decisions 2026-11-17): the
                    chords the symbol may be instead. The symbol written is the chord — it prints
                    and plays; the candidates change nothing on paper or in the sound. Reported as
                    information (LYS4082); a candidate that is not a chord symbol, or an @or that is
                    not on a chords-row symbol, is LYS4083. The preview shows it as a GREY @todo
                    whose memo is the first candidate (`or Bm?`); beside a @todo the todo's red ring
                    stands and the candidate follows its memo. Ctrl+Shift+Up / Down rotates the
                    candidates through the symbol's place (F@or(Bm Dm) → Bm@or(Dm F) / Dm@or(F Bm))
                    and sounds the chord that came forward; the quick fixes keep one and delete it. *)
                 (* The chord diagram's shapes (owner's design 2026-09-28): F(133211),
                    F(133211 2010), F(guitar 133211 ukulele 2010), F/A(x03211). ShapeWords
                    is ChordArgument's (§8.4): each unnamed shape goes to the diagram tuning
                    with as many strings; a TuningName binds the next one by name. Only an
                    entry that writes a shape — or that the file's 'chordShapes { }' lists —
                    draws a diagram (every entry under a layout's 'chordDiagrams all', the
                    usual shape if none), on the instrument of the staff the row stands
                    above, else the layout's 'chordTuning', else the guitar. A '(' after a
                    space is a stray token, as it always was. *)
                 (* A named chord part; a score places it as a 'chords NAME' row —
                    directly above a staff, or as a lead-sheet row on its own.
                    The NAMELESS form (auto-attach above "the co-written part's
                    staff") was removed before the first tag (LYS0032): its
                    association was stated nowhere and broke down the moment a
                    section held two parts. *)
ChordRowBreak  = 'break' | 'noBreak' | 'pageBreak' | 'noPageBreak' ;
                 (* AT A BAR LINE (decided by the owner, 2026-11-13), meaning what the word means
                    in the music of a part - a break after the bar it stands in. After the chords
                    of its bar ('F break |') it belongs to that bar, and with no chord of its bar
                    before it ('| break G', '| break |', after the last bar line) to the bar
                    before, the two places a 'break' in MusicItem reads as a bar-line break. With
                    chords on both sides of it in one bar ('C break F |') it is LYS1069: the
                    break that splits a bar belongs to the music of a part. A 'lyrics' track
                    takes none of the four words. A break belongs to the SCORE: every score of
                    the piece breaks where any part, shown or not, or any chords track says, and
                    a 'break' against a 'noBreak' at one bar line is LYS4077, the break winning. *)
ChordRowTime   = TimeSignature ;
                 (* AT A BAR'S HEAD (Orecchiante's request 13, decided by the owner 2026-11-16):
                    right after a bar line, or at the row's start - '| G | time 2/4 C | time 4/4 D |'.
                    It is the SCORE'S meter from that bar to the section's end, as a 'time' in the
                    music of a part (SectionMeterPlan): the page engraves it, the row's slots grid
                    on it, a part that writes no 'time' there reads it, a part that writes a
                    different one is LYS2005, and the sound and the exports follow. After a chord,
                    a rest or a '.' of its bar it is LYS1073. 'partial' stays the section
                    header's: a pickup opens a section, and the header says it once. *)
ChordRowKey    = KeyDecl ;
                 (* AT A BAR'S HEAD, by ChordRowTime's rule (decided by the owner 2026-11-16), but
                    THE ROW'S ALONE, as a 'key' in the music of a part is that part's: the key the
                    row's degrees (I, V7) are read in from that bar to the end of the row's run (its
                    section). A chord spelled by its root (G, D7) is not moved by it. A chart of
                    one-line staves says "Key: D" over the bar (KeyNameMarks); a pitched part of the
                    section that changes key nowhere in it is told, as a part that does not follow
                    another's key is. After a chord of its bar it is LYS1073. *)
ChordRowRepeat = '%' ;
                 (* THE BAR BEFORE, AGAIN (decided by the owner 2026-11-16), the chart's bar-repeat
                    sign: '| G C | % | % | D |' is G C three times. Alone between two bar lines (the
                    row's end closes the last), after a bar of its row - a '%' too. The page prints
                    the sign in the bar and no names; the MIDI sounds the bar again; the MusicXML and
                    the LilyPond twin write its chords again (a ChordNames context has no percent
                    engraver). One bar at a time: '%N' is a part's. A misplaced one is LYS1048,
                    saying why. *)
ChordRowTempo  = TempoDecl ;
                 (* AT A BAR'S HEAD, by ChordRowTime's rule (decided by the owner 2026-11-16):
                    '| G | tempo "Slower" 4 = 60 C |'. The SCORE'S tempo from that bar, as a
                    'tempo' in the music of a part: the mark over the bar it opens (one a bar, a
                    part's first), and the MIDI, the MusicXML and the LilyPond twin from there. Like
                    any tempo it holds past the section (it is not reset there). The MIDI hears it
                    when the score places the row. After a chord, a rest or a '.' of its bar it is
                    LYS1073. *)
ChordEntry     = ChordRoot , [ Quality ] , [ '(' , AlterationList , ')' ] , [ '/' , ChordRoot ] ;
ChordRoot      = ( 'A' | 'B' | 'C' | 'D' | 'E' | 'F' | 'G' ) , [ '#' | 'b' | '♯' | '♭' ] ;
ChordExtend    = '.' ;
Quality        = RegisteredQuality | AssembledQuality | SpelledQuality ;
AlterationList = Alteration , { ( ',' | ' ' ) , Alteration } ;   (* spaces and commas inside the
                                                                    parentheses, glued to the symbol:
                                                                    C7(b9, #11), Cm7(b5), C(add9) *)
Alteration     = ( 'b' | '#' | '♭' | '♯' | '-' | '+' ) , ( '5' | '9' | '11' | '13' )
               | 'add' , ( '2' | '4' | '6' | '9' | '11' | '13' )
               | ( 'omit' | 'no' ) , ( '3' | '5' )
               | 'sus' | 'sus2' | 'sus4' | 'alt'
               | MajorWord , [ '7' | '9' | '11' | '13' ]         (* Cm(maj7), C(maj9) *)
               | '2' | '4' | '6' | '7' | '9' | '11' | '13' ;     (* a BARE number: the extension
                                                                    when the quality has a seventh
                                                                    (C7(9) = C9, C7(13) = C13,
                                                                    Cmaj7(9) = Cmaj9), else an added
                                                                    tone (C(9) = Cadd9, C6(9) = C69) *)
MajorWord      = 'maj' | 'Maj' | 'MAJ' | 'Ma' | 'MA' | 'M' | 'Δ' | '△' ;
SpelledQuality = (* THE PRINTED SPELLINGS (owner's decisions 2026-10-23, HANDOFF §2 E ⑹ "a+e"),
                    each read as the canonical quality above — one tone set, one structure, one
                    printed name (the name of the canonical form: Cø7 prints as Cm7(♭5) or
                    Cø by the chordQualities vocabulary, exactly as Cm7-5 does):
                    MajorWord [N]        the major seventh: CΔ, CΔ7, C△7, CM7, CMa7, CMaj7, CΔ9 (maj9)
                    'ø' | 'Ø' | '0' [7]  the half-diminished seventh: Cø, Cø7, CØ7, C07 (= Cm7-5)
                    '°' | 'o' [7]        diminished: C°, C°7, Co7 (= Cdim, Cdim7)
                    '+' [7 | MajorWord]  augmented: C+, C+7, C+maj7 — before any OTHER digit the
                                         '+' keeps its other reading, the altered tension (C+5 =
                                         Caug, C+9 = C with a ♯9)
                    '-'                  straight after the root: the MINOR third — C-, C-7, C-9,
                                         C-Δ7 (= Cm, Cm7, Cm9, Cmmaj7). ⚠️ C-5 is REFUSED and
                                         names C(b5): a "minor fifth" is nobody's reading.
                    'mi' | 'Mi' | 'MI'   minor (Cmi7); 'min' as before
                    'no' N               omit: C7no3, Cno5 (= C7omit3, Comit5)
                    '♭' | '♯'            the glyphs of 'b' / '#' wherever they are written —
                                         root, bass, parentheses (B♭7/D♭, C7(♭9)).
                    These compose: C-Δ7, CmM7, F♯ø7, B♭Δ7/D. STILL REFUSED: 'b' / '#' GLUED after
                    a letter or digit inside the quality (C7b9, C7#9, Cm7b5) — after a letter the
                    two are the root's and the bass's (Bb5 is B♭'s power chord), and the rule is
                    kept one rule: write C7(b9) / C7-9, Cm7(b5) / Cm7-5. The parenthesized list
                    is ONE WORD of the symbol, in a chords row (C7(b9, #11)/E, then the shapes in
                    a SECOND group: C7(b9)(x32310)) and in '@chord(…)' / 'diagram(…)' alike; a
                    row tells the list from a shape group by its words (a shape is x/o/digits
                    four or more long or dashed, a tuning a name). A symbol that is no chord is
                    warned with its fix: an '@chord' names nothing (LYS1008); a chords row prints
                    it as written and plays its root alone (LYS1053, owner's decision 2026-10-26 —
                    the row had said nothing). On a <…> chord, a member that is no tone of the
                    symbol is noted as information, naming what the notes spell (LYS1054,
                    owner's decisions 2026-10-27). *)
                 (* RegisteredQuality: m min dim aug + 7 maj7 maj m7 min7 mmaj7 dim7
                    m7-5 6 m6 9 maj9 m9 sus2 sus4 sus 7sus4 7-5 7+5 7-9 7+9 7+11
                    add9 11 13 m11 m13 maj13 (and min6 min9 min11 min13). *)
AssembledQuality = [ 'm' | 'min' | 'dim' | 'aug' ] , [ 'maj' ]
                 , [ '5' | '6' | '69' | '7' | '9' | '11' | '13' ]
                 , { '-5' | '+5' | '-9' | '+9' | '+11' | '-13'
                   | 'add2' | 'add4' | 'add6' | 'add9' | 'add11' | 'add13'
                   | 'omit3' | 'omit5' | 'sus2' | 'sus4' | 'sus' | 'alt' } ;
                 (* THE OPEN ENTRY (2026-10-06, HANDOFF §2 E ⑹): C9sus4, Cm7-5-9,
                    Cmaj7+11, C7alt, C5, C69, Cadd2, C7omit3, Cmmaj9. The modifiers
                    come in any order, each once. '5' alone is the power chord;
                    'alt' (or '7alt') is the altered dominant, LilyPond's own
                    <c e g bes des' ees' fis' aes'>; a 13 leaves out the 11 unless
                    'add11' asks; 'maj' alone is the major seventh; '-9' with '+9'
                    is 'alt''s (refused alone). A spelling whose tones are a
                    registered quality's IS that quality (C7+9 = the table's 7+9).
                    THE NAME is the common jazz spelling, built from the tones by rule
                    (owner's decision 2026-11-13, overriding the Ignatzek names of
                    2026-10-06 — LilyPond printed C7(#9, b13) as C7♯9add♭13 and Cadd2 as
                    Csus2add3): the highest unaltered extension names a seventh chord
                    (C13(♭9), C13 for C7add13); a major seventh is the triangle and its
                    number (C△7, C△9); the alterations ♭5 ♯5 ♭9 ♯9 ♯11 ♭13 stand ascending
                    in one pair of parentheses (C7(♯9♭13)); 'add' is said only without a
                    seventh (Cadd9, Cm(add9)); a sixth with a ninth is C6/9, whose slash is
                    not a bass's (a bass is a note letter: F6/9/A — and 'F6/9' is read back
                    as F69); the signs ° + ø °7, 'alt', the power chord's 5 and the sus
                    names are as before, and an omission prints nothing. 'lysc ly' writes
                    every tone explicitly (c:1.4.5.7.9) and LilyPond names the twin by ITS
                    rules, so the twin's names are LilyPond's, not the page's. *)
                 (* THE ENTRY IS THE SYMBOL AS IT PRINTS (decided 2026-08-21,
                    GRAMMAR_AUDIT 8.1): C, Am, G7, F#m, Bb7, Gm7-5, Cmaj7/E. The
                    case is the grammar — an UPPERCASE letter is a root, so 'R'
                    (the rest) never collides, and 'b' after a root is a FLAT,
                    which is why every altered tension spells '+'/'-' or sits in
                    parentheses (Bb5 is B-flat's power chord; B's flat five is
                    B(b5)). A SLASH BASS that is a chord tone is an INVERSION
                    (the tone sounds once, below: C/E plays E3 G3 C4), one outside
                    the chord an ADDED note under the whole chord (C/D) — LilyPond's
                    own reading of '/', and the twin writes '/+' for the latter
                    (2026-10-23, HANDOFF §2 E ⑹ (a) ③). Placement is
                    MEASURE-RELATIVE, no durations: a bar's written slots —
                    entries, rests, '.' — divide it on the meter's own beat grid
                    (the beams' grid). One slot takes the bar. Slots = beats sit
                    one per beat, an integer multiple splits each beat equally,
                    a divisor groups whole beats — anything else warns (LYS2009)
                    and divides equally. A PICKUP bar ('partial') is a bar of
                    the beats it has, the meter's last ones: three beats of
                    pickup in 4/4 take 1, 3 or 6 slots, and 2 or 4 warn as they
                    do in 3/4 (2026-11-14; every output reads the same grid,
                    ChordRhythm.BeatsOf). '.' holds the previous chord one more
                    slot ('| C . . G7 |' in 4/4 = C for three beats) and never
                    crosses a barline: at a bar's head it is the bar's SILENT
                    slot ('| . C |' = no chord, then C on the second beat), and
                    '| |' is an empty bar. r/R print N.C. in their slot — each
                    occupies one. There is no 's'. *)

(* Example (the words beside their melody; the score prints them under that staff —
   or, as 'lyrics words on melody' under another part's staff, ONLY the words at the
   melody's rhythm, e.g. a horn part carrying the chorus lyrics):
   section Verse {
     key g major
     melody { c4 d e f | g2 g | }
     lyrics words { Twin- kle twin- kle | lit- tle star | }
   }
   form { Verse }
   score { staff melody  lyrics words }
*)

### 5.1 Multi-voice (one staff)

VoiceBlock     = 'voice' , VoicePart , { VoicePart } ;
VoicePart      = [ Identifier ] , MusicBlock ;
(* 'voice' opens the span ONCE; every further voice is another block. Repeating the
   keyword ('voice { … } voice { … }') is LYS0019 — it would open a SECOND span, and
   two one-voice spans play in sequence rather than together. A voice NAME is an
   ordinary identifier, told apart from a phrase reference by the '{' after it. *)

(* Example (each voice { } is a simultaneous voice; NOT the LilyPond '<< \\ >>' form):
   section Main { piano { voice { c'2 d } { e2 f } } }
   // Lyrics follow a named voice by a row's 'on':
   //   voice sop { … } alt { … }   +   score { staff piano  lyrics high on sop  lyrics low on alt } *)

(* The FIRST voice carries the staff's timeline: it is engraved inline, its barlines are
   the staff's barlines, and music written after the span continues in the bar it left
   off in. The other voices sound alongside it, starting from the instant the span opened
   (mid-bar spans included), and add no bars of their own. The bar check counts them the
   same way, so both 'voice { c d e f } e f g a' and the same music without the braces
   report the one overfull bar they engrave.

   ONE voice { } is transparent — up/down stem forcing needs a second voice — so it
   engraves exactly like the music without it, and an UNNAMED lone voice warns (LYS4011).
   A named one does not: its name is what a row's or a SingerDecl's 'on' follows. *)

### 5.2 Drum chart (one drum staff)

DrumChart      = 'drums' , '{' , DrumLine , { DrumLine } , '}' ;
DrumLine       = [ 'up' | 'down' ] , ( PhraseRef | MusicBlock ) ;
(* 'drums' is a word only before '{' (a phrase may still be named drums and played bare).
   Its LINES — each a phrase or a '{ … }' — play together from the chart's start, as the
   voices of a VoiceBlock do; the page then draws them as a drummer reads them, in TWO
   voices: every hand's hit on stems up, merged into chords where the lines meet, and every
   foot's (bd, bda, hhp) on stems down. 'up' / 'down' before a line puts all of it on that
   side. A line holds drum notes, drum chords, bare durations, rests, bar lines, 'tuplet'
   and percent repeats; a chart whose lines hold anything else (a pitched note, a
   nested tuplet, two tuplets crossing in one voice) is drawn as written, a voice a line.
   A flam's grace (acciaccatura { sn16 } sn4) is drawn before the item its hit joins.
   Music written straight into the chart, not in a line, is LYS0040. Hits no drummer can
   play at once — three for the hands, three for the feet, the closed and the open hi-hat
   together — warn (LYS4030). MIDI plays every line; the LilyPond and MusicXML exports
   write a voice a line. Owner's design, 2026-10-11. *)

(* Example (three patterns, a triplet fill; phrases of one bar each):
   phrase hats { hh8 8 8 8 8 8 hho hh | }
   phrase back { r4 sn r sn@accent | }
   phrase kick { bd4 r8 bd bd4 r | }
   phrase fill { r2 tuplet 3/2 { sn8 sn sn  tomh tomml tomfh } | }
   part kit { clef percussion }
   section A { kit { drums { hats back kick }  drums { { hh4 hh r2 | } fill kick } } }
   form { ~A }
   score { staff kit }
*)

### 5.3 Drum chart as steps

StepsChart     = 'steps' , [ StepsBeat ] , '{' , StepsRow , { StepsRow } , '}' ;
StepsBeat      = Integer , [ '.' ] ;          (* 1 2 4 8 16, dotted or not; 4 when none *)
StepsRow       = DrumName , String ;
(* 'steps' is a word only before '{' or a beat (a phrase may still be named steps). A drum
   chart written as a step sequencer writes it (Orecchiante's request 24, owner's decision
   2026-11-26, docs/drum-steps-design.md): each ROW is a drum and its pattern in quotes, one
   character a step — '.' strikes nothing, 'x' strikes, 'X' with an accent, 'g' a ghost note
   (parenthesized, struck softly), 'o' the open hi-hat (hh row; elsewhere a warning, LYS0049,
   played as x), 'f' a flam. A run of steps between spaces is one BEAT and the spaces are
   required; '|' parts the bars. A beat is the chart's StepsBeat long — a quarter unless
   written, 'steps 4.' for 6/8 and 12/8, 'steps 8' for beats of an eighth (7/8 in any grouping),
   'steps 2' for 2/2 — and its step count says how finely it splits: 1 2 4 8 evenly, 3 or 6 as
   a triplet; a dotted beat splits into 1, 3 or 6 with no triplet. A hit lasts to the next hit
   of its beat or to the beat's end; the steps before a beat's first hit are a rest; a beat
   whose hits sit on a coarser grid is written on that grid (x..x.. is two eighths); empty
   beats are rests, an empty bar one rest, an empty half of a four-beat bar a half rest.
   The chart IS the DrumChart of those lines: the parser replaces each pattern by the drum
   notes, rests, triplets and graces it stands for, each hit on its own character, so the
   page, MIDI, MusicXML and LilyPond read it as they read 'drums { }'. The beat is the
   chart's own, never the meter's, so a phrase reads the same wherever it is played; a chart
   that does not fill its bar is measured as any music is, the warning saying its beats against
   the bar's, and one counting quarters in a compound meter warns (LYS2024). Every row writes the same bars
   of the same beats. What cannot be read is LYS0048, naming the row, the bar, the beat and
   the step. *)

(* Example:
   part kit { clef percussion }
   phrase beat {
     steps {
       hh "x.x. x.x. x.x. x.o."
       sn ".... x... ..g. x..f"
       bd "x... ..x. x.x. ...."
     }
   }
   section A { kit { beat | % | steps { hh "xxx xxx xxx xxx" bd "x.. x.. x.. x.." } | } }
   form { ~A }
   score { staff kit }
*)

================================================================================
## 6. Structure Definition
================================================================================

(* Song form: print/playback order of sections. Optional — omitting it plays sections
   in declaration order. Only section references and navigation marks (no inline music). *)

(* ⚠️ The keyword is 'form'. A production is not an Example, so DocExamplesParseTests never
   reads it: the whole item list below was measured (2026-08-16) by putting each spelling in
   a form and running `lysc check`.
   THE NAME IS OPTIONAL since 2026-10-09 (owner's decision, docs/anonymous-blocks-design.md):
   the unnamed form is the file's DEFAULT — the one a score plays when it picks none — and
   there is one (a second is LYS1016). A named form is played by a score that picks it with
   'form NAME' (§7). With no unnamed form a score that picks none plays the first declared;
   with no form at all the sections play in declaration order. *)

StructureDecl  = 'form' , [ Identifier ] , '{' , { StructureItem } , '}' ;

StructureItem  = SectionRef                        (* Identifier , { OctaveMark } , [ String ]
                                                      — the string is this occurrence's
                                                      display label *)
               | '~' , Identifier , { OctaveMark } , [ String ]
                                                    (* same section, label hidden (LYS0012) *)
               | NavMark                            (* segno / coda / fine / dc / ds / to coda —
                                                      bare words *)
               | '_' , String                       (* custom text — the string is GLUED:
                                                      _"text" is taken, _ "text" is not *)
               | StructureRepeat                    (* |: … :| *)
               | StructureVolta                     (* a repeat volta ending *)
               | Barline | RepeatBarline            (* '||' '|.' '!' ':|' ':|:' engrave; a plain
                                                      '|' is kept as an inert divider. A
                                                      section's music writes the repeat
                                                      halves too — §8.1 *)
               | ( 'break' | 'noBreak' )            (* force / forbid a system break here *)
               | ( 'pageBreak' | 'noPageBreak' )    (* force / forbid a PAGE break here. A forced
                                                      page break forces the system break too,
                                                      as LilyPond's \pageBreak carries both
                                                      permissions *)
               ;

(* A repeat block. The endings go BETWEEN the barlines — |: … [1. D] :| [2. O] :| [3. E] —
   and the play count rides on the closing bar the way the music stream spells it. The first
   ending is the last item before the ':|': anything else after it is the ordinary
   "Expected 'RepeatEndBar'" error, and the block ends there, unclosed.
   Every RUN — from the '|:', or from a ':|:' that opens the next — names at least one
   section before its first ending or its ':|' (LYS1041): the body is what every pass plays,
   so |: [1. X] :| [2. Y], |: :| and |: A :|: :| are errors.
   With endings the numbers are the passes: a '*' Integer beside them is an error (LYS1042),
   and each pass from 1 to the highest number is named by exactly one ending (LYS1043). *)
StructureRepeat = '|:' , { StructureItem } , ':|' , [ '*' , Integer ] ,
                  [ StructureVolta , { [ ':|' ] , StructureVolta } ] ;
(* The ':|' before a third or later ending may be left out — |: A [1. B] :| [2. C] [3. D] —
   and is read all the same: an ending standing right after the run's last one is a further
   pass (three passes here), and the page draws the repeat bar at the end of C. Writing it
   is the plain spelling. *)

(* A repeat volta ending inside a |: … :| repeat, naming one or more sections that play in
   order under ONE bracket:
   form { |: A [1. D] :| [2. O] }
   form { |: A [1. B C] :| [2. D] }       -- the first pass plays A B C, the second A D
   Each section is written exactly as in the form body: '~' hides that play's label, octave
   marks and a quoted label ride on it ([1. ~B C' "C2"]).
   RANGE, END SHAPE and LENGTH are three separate settings (2026-09-28):
   - RANGE: the ']' delimits the ending. It may be left off only where a ':|' follows at once
     — |: A [1. B C :| [2. D] holds B C, the ':|' closing it. Anywhere else a missing ']'
     is the ordinary "Expected 'CloseBracket'" error, an unclosed LAST ending included.
   - END SHAPE: ']' hooks the bracket's right end down ("the ending ends here"); '-]' (one
     glued symbol) leaves it straight: |: A [1. B] :| [2. C D -]. An ending closed by its
     ':|' hooks. '-' never lexes into a name or a number, so '-]' is unambiguous.
   - LENGTH: layout { voltaBracket all|line|N } (§2.6), or the ending's own
     '@voltaBracket(all|line|N)' glued to its ']' / '-]', which wins:
     |: A [1. B C]@voltaBracket(2) :| [2. D]. 'all' (default) covers every bar, 'line'
     stops at the end of the system the bracket starts in, N covers the first N bars (all
     of them when the ending is shorter). A bracket CUT SHORT always ends straight,
     whatever ']' / '-]' says. An ending closed only by its ':|' takes no annotation (there
     is no ']' to glue it to). A bad value, or another annotation on an ending, is warned
     (LYS1008) and ignored.

   An ending that NO repeat opens — form { A [1. B] } — is accepted and engraves as
   the plain reference B: no bracket, no number, played once. That is LilyPond's answer
   (measured, 2.26.0: an \alternative with no \repeat in front renders byte-identically to
   the bare music), and it is warned about (LYS6008) because the number prints nothing.
   ⚠️ "Opened by a repeat" is about the TREE, not the text: in |: A [1. D] :| [2. O] the
   ending after the ':|' belongs to the repeat block, while in |: A :| B [1. B] the ending
   does not — that second one warns even though the form has a repeat in it. *)
StructureVolta = '[' , Integer , [ '-' , Integer | ',' , Integer , { ',' , Integer } ] , '.' ,
                 EndingSection , { EndingSection } ,
                 ( ( ']' | '-]' ) , [ '@voltaBracket(' , VoltaLength , ')' ]
                 | (* nothing — only when ':|' follows at once *) ) ;
VoltaLength    = 'all' | 'line' | Integer ;          (* Integer >= 1 *)
EndingSection  = [ '~' ] , Identifier , { OctaveMark } , [ String ] ;

(* OCTAVE MARKS ON A SECTION REFERENCE (2026-08-31). A trailing ' or , moves the frame THAT
   PLAY of the section opens in, one octave per mark — the same spelling, and the same
   meaning, a phrase reference carries:
     form { Intro Main ~Main' Coda }        -- the reprise sounds an octave higher
     form { |: A [1. B' ] :| [2. C ] }      -- an ending takes them too
   The shift is the OCCURRENCE's: `~Main ~Main'` is one section played at two octaves, the
   declaration never moves, and the reference after it is back at the part's anchor. Both
   spellings take them (the tilde hides the label, not the music), and they mean the same
   thing under `octave absolute`.
   ⚠️ THE RANGE SEPARATOR OF AN ENDING IS ALSO A COMMA — [1,3. B] — and it is not a mark:
   it stands BEFORE the dot. Only the marks after the section NAME count. *)
OctaveMark     = "'" | ',' ;

NavMark        = 'segno' | 'coda' | 'fine' | 'to' 'coda'
               | 'dc' [ 'al' ( 'fine' | 'coda' ) ]
               | 'ds' [ 'al' ( 'fine' | 'coda' ) ] ;

(* Section reuse and a custom label:
   form { Intro Verse Verse "Verse (reprise)" Coda } *)

(* Navigation: signs (segno/coda) engrave at the START of the following section; text
   directives (fine, to coda, dc/ds, dc al fine, ds al coda) engrave at the END of the
   section just played:
   form { A segno  B to coda  C ds al coda  coda D }
   A section's music writes the same marks at its own bar lines (§8.1 "Repeat signs in the
   music"), so a landmark inside a section needs no cut. *)

================================================================================
## 7. Score (Output) Definition
================================================================================

(* A printable layout. 'score' is the keyword; the optional Identifier is the score's
   name. Multiple 'score' blocks emit multiple files. A book with music (a section) and no score is an error
   (LYS6014, 2026-10-09): the score is the one place a book says what is engraved, and a
   score-less book used to render its first part alone. The quick fix writes a staff per part.
   A file of phrases or part headers only (a library) is not reported. MIDI has NO source block —
   it is a CLI output: `lysc midi song.lys song.mid`. *)

ScoreDecl      = 'score' , [ Identifier ] , { ScoreOption } , '{' , { ScoreItem } , '}' ;
ScoreOption    = 'transpose' , PitchToken       (* this score's transpose, composed on each part's own; it moves
                                                   the score's chord rows, its '@chord's and all it sounds too,
                                                   name by name as the notes, and a written shape draws the moved
                                                   chord's usual shape, a named 'diagram(…)' item's too (owner's
                                                   decisions 2026-11-03). A shape with no name to move
                                                   ('diagram(x32010)', '@diagram') stays *)
               | 'pitch' , PagePitchMode ;      (* how THIS score's page reads: 'concert' shows every
                                                   chromatically transposing part at what it sounds (the
                                                   conductor's score), 'transposed' as its player reads it
                                                   (a part sheet). None written: each part in its
                                                   letters' own convention — nothing moves (§2.3).
                                                   Each option once: a second is LYS7003. *)
                 (* The Identifier is THE SCORE'S OWN NAME. The unnamed score is the file's default: it
                    writes <input>.svg, the preview shows it first and lists it as '(Default)',
                    and a second unnamed score is an error (LYS6001). 'score NAME' writes
                    <input>-NAME.svg and answers to NAME in --score and the picker. The name is
                    a bare word like every declaration's; a string in Lily# is text printed on
                    the page. The form a score plays is its 'form' item (ScoreItem):
                    its own 'form { … }', or 'form NAME' for a named top-level form, else the
                    file's default form (§6). At least one render item is required — a score with an empty body
                    engraves a page with no music, so it is an error (LYS6002). *)

ScoreItem      = StaffRender                        (* staff partName — BARE, no braces.
                                                        The name may be a SINGER's (SingerName,
                                                        no part being called so): the staff of
                                                        what that singer sings — the notes of the
                                                        singer's lines, moved as they say, in the
                                                        sections they say, bars of rest elsewhere.
                                                        A 'lyrics' row may name a singer too: the
                                                        words that singer sings, a verse under
                                                        the singer's staff and a row of its own
                                                        elsewhere. A score prints what it says:
                                                        the staff, the words, or both. LYS4060
                                                        where the staff cannot be made *)
               | 'strokes' , PartRef , [ DisplayName ] , [ 'as' , StaffSelector , { StaffSelector } ]
                                                     (* a strokes part on ONE line, no clef, key
                                                        or name - a StaffRender under its own
                                                        keyword ('as lines 5' widens it,
                                                        a String names it). The only item that
                                                        DRAWS a strokes part: a row's 'plays'
                                                        sounds it and draws nothing *)
               | 'grandStaff' , StaffGroupBody      (* a BRACE  — one instrument, two staves *)
               | 'staffGroup' , StaffGroupBody      (* a BRACKET, bar lines drawn through *)
               | 'choirStaff' , StaffGroupBody      (* a BRACKET, bar lines NOT drawn through *)
               | CondensedStaff                     (* several parts on ONE staff *)
               | CombinedStaff                      (* two parts on one staff, MERGED *)
               | 'tab' , [ [ Tuning ] , PartRef ] , [ 'as' , TabSelector , { TabSelector } ] , [ ItemCapo ] , StaffSound
                                                     (* tablature: tab partName, or
                                                        tab bass5 partName to override the
                                                        part header's own `tuning`, or the
                                                        strings written out in its place -
                                                        Tuning is a TuningName or a
                                                        TuningList, 2026-11-13. ItemCapo is
                                                        this tab's own capo, below.
                                                        ⚠️ Of two words, the FIRST is the
                                                        part when the file declares a part
                                                        by that name, and the second is then
                                                        a MIDI-only PartRef (2026-10-03):
                                                        'tab bass click' beside 'part bass'
                                                        is bass's tab plus the click track.
                                                        A tuning word that is also a part
                                                        reports LYS1044 naming the synonym
                                                        ('tab bass4 click'). No such part,
                                                        or the same word twice ('tab bass
                                                        bass'), and the first is the tuning.
                                                        The style word is TabStyle, below.
                                                        With no clause the SCORE answers.
                                                        ⚠️ NO SEMICOLONS IN HERE — the doc
                                                        tests cut the block at the first
                                                        one, and this comment cost three
                                                        red tests on 2026-08-29 *)
               | 'ossia' , [ ClefName ] , PartRef , [ 'as' , StaffSelector , { StaffSelector } ]
                                                     (* ossia partName — BARE, like staff,
                                                        with the same selectors (StaffRender).
                                                        PLACE: directly ABOVE the nearest
                                                        staff, tab or staff group written
                                                        BEFORE it in the score (LilyPond
                                                        alignAboveContext) — a lyrics row
                                                        between them does not count, and one
                                                        written before any staff is the top
                                                        of the system. Never inside a group
                                                        (LYS6011). Drawn small, with no clef
                                                        or meter, only over the bars where
                                                        the part has notes: its other bars
                                                        are written empty. The ClefName
                                                        places the notes as a staff's does
                                                        and is not drawn. An ossia is
                                                        silent in MIDI (LILYSHARP-OWN,
                                                        2026-11-13) unless the part is
                                                        also a bare row of the score.
                                                        ⚠️ keep semicolons out of comments
                                                        inside this production — the doc
                                                        tests cut the block at the first *)
               | 'chords' , [ PartRef ] , [ 'for' , PartRef ] , [ 'as' , ( 'roman' | 'names' ) ] , [ 'plays' , PartRef ] , [ 'silent' ]
                                                     (* independent chord ROW (lead sheet) - bare,
                                                        the unnamed chords track. The optional
                                                        'for' (before or after 'as') names the
                                                        part whose player's reading THIS ROW
                                                        prints on this page, over the track's
                                                        own 'for' - without either the row prints
                                                        what sounds. 'plays STROKES' (before or
                                                        after 'as') is how the row SOUNDS: the
                                                        MIDI strikes the row's chord at each
                                                        stroke of that strokes part - without
                                                        it a row holds each chord over its slot.
                                                        It draws nothing: the strokes' one-line
                                                        staff is the 'strokes NAME' item.
                                                        'silent' (the item's last word,
                                                        2026-11-23): the row is printed and
                                                        sounds nothing - a band score whose
                                                        keyboard plays the chords already. Its
                                                        MusicXML harmonies are written. A row
                                                        cannot be placed by the name silent *)
               | 'lyrics' , ( PartRef | String ) , [ 'on' , PartRef ]
                                                     (* lyrics ROW: where the words are PRINTED,
                                                        naming the track (a bare 'lyrics' row
                                                        is LYS4089: a track always has a name,
                                                        owner's decision 2026-12-01).
                                                        it sounds nothing (SingerDecl sings).
                                                        Directly below a staff the row is that
                                                        staff's verse. 'on' names the melody
                                                        THIS ROW follows instead, so one track
                                                        can be placed under several parts, each
                                                        row naming its own (an unknown target
                                                        is LYS7004). With no staff above and no
                                                        'on', the even-spread lead-sheet row.
                                                        Directly below a staff of several parts,
                                                        'on' is required (LYS4051). *)
               | ( 'title' | 'subtitle' | 'composer' | 'poet' | 'arranger' | 'copyright' ) , String
                                                     (* THIS score's own header — see below *)
               | 'form' , ( Identifier | '{' , { StructureItem } , '}' )
                                                     (* THIS score's form: a named top-level
                                                        form, or its own written in place
                                                        (unnamed). One per score. 'form A'
                                                        is a REFERENCE, never the section A -
                                                        that is 'form { A }' *)
               | 'fonts' , ( Identifier , [ FontBlock ] | FontBlock )
                                                     (* THIS score's faces: a reference to a
                                                        named top-level block, the optional
                                                        block overriding part of it - or a
                                                        bare block, overriding the file's
                                                        unnamed default *)
               | 'paper' , ( Identifier , [ PaperBlock ] | PaperBlock )
                                                     (* THIS score's page, same shape *)
               | 'layout' , ( Identifier , [ LayoutBlock ] | LayoutBlock )
                                                     (* THIS score's display switches
                                                        (§2.6), same shape: the reference
                                                        replaces the file's unnamed default
                                                        for this score alone *)
               | 'mix' , Identifier , [ MixBlock ]
                                                     (* the mix THIS score sounds with (§2.7),
                                                        by its name - a block with no name is
                                                        LYS9211, and with no mix item the score sounds as written *)
               | PartRef                            (* a bare part name: MIDI only — see below *)
               ;

TabSelector    = TabStyle | TabOctave | 'removeEmpty' , RemoveEmptyValue ;
                 (* one 'as' takes them all, in any order, each once. 'removeEmpty' is a
                    staff's hara-kiri (StaffSelector), for a tab too (owner's request
                    2026-11-20: 'tab bass as removeEmpty true' - a bass tab written by ear
                    under a chord chart hides where it has nothing yet). *)
TabOctave      = '8vb' | '15mb' | '8va' | '15ma' ;
                 (* The octave the tab is PLAYED in (owner's decision 2026-10-28): 'tab bass5
                    melody as 8vb' frets a guitar line an octave below what it sounds, on a
                    five-string bass - 'as 8va' a bass line an octave up on a ukulele. The
                    words are a part's 'transposition' and the '@8vb' mark, read the same way.
                    Only the tab's frets move: the part sounds, and its staff prints, as
                    written. The tab never picks an octave by itself (one stray low E-flat
                    would move it the wrong way). A tab that names its own tuning and leaves
                    a quarter or more of its notes off the strings, where an octave or two
                    would put every one on, is told the word (LYS5004, with a quick fix).
                    A note that stays off is LYS5002 and is not drawn. *)
TabStyle       = 'numbers' | 'full' ;
                 (* How much of the rhythm a tab staff draws.
                    'numbers' is LilyPond's plain TabStaff: fret DIGITS only, with no time
                    signature, stems, flags, beams, dots, rests, tuplet brackets or ties.
                    The tie's TARGET still drops its fret number, which is how a numbers tab
                    says "keep holding" -- the absent number, not a bow.
                    'full' is LilyPond's \tabFullNotation, less the key signature: a tab has
                    no note letters for a key signature to alter, and LilyPond removes the
                    Key_engraver from the context outright rather than hiding its stencil,
                    so no LilyPond mode prints one either. Slurs print in BOTH styles, which
                    is also LilyPond's answer -- the same block that hides the tie keeps the
                    slur.
                    WITH NO CLAUSE THE SCORE ANSWERS (user decision, 2026-08-29): a tab
                    beside a notation staff of the same part is 'numbers', because that staff
                    already carries the rhythm; a tab standing alone is 'full', because it
                    has to carry the rhythm itself. A condensed, combined or grand staff
                    counts as a notation staff; an ossia does not.
                    NOT YET DRAWN in 'full': beams. Stems, flags, dots, rests, the time
                    signature and ties are all there. *)
                 (* WHAT A TAB FRETS. The tuning is the item's own word, else the part's
                    `tuning`, else its instrument's, else the guitar's. Strings are chosen by
                    the tab (frets 0-24). A written \N asks for string N, 1 the highest — one
                    the tuning lacks, or one that cannot play the note, is LYS5003 and the
                    string is chosen again. A tie keeps its string, and so does a @glissando
                    or @slide where one string plays both notes, on a bass too (2026-11-13;
                    where none does the slide crosses strings and is LYS5005). A slur does not. Under the
                    file's `capo N` the frets count FROM the capo (2026-11-13), a note below
                    the capo on every string is LYS5002 and left off, and the tab of a bass
                    ignores the capo. @dead prints a cross for the number - a note, one chord
                    member, or every member when the chord carries it (2026-11-13). *)


StaffGroupBody = '{' , { StaffRender | CondensedStaff | CombinedStaff
                        | 'grandStaff' , StaffGroupBody   (* any group in any group, *)
                        | 'staffGroup' , StaffGroupBody   (* at any depth, drawn as   *)
                        | 'choirStaff' , StaffGroupBody   (* written                  *)
                        | 'lyrics' PartRef [ 'on' PartRef ] } , '}' ;
                 (* Several staves engraved as ONE GROUP. All three take one-staff items —
                    `staff`, and a `condensedStaff { … }` / `combinedStaff { … }`, each of
                    which engraves ONE staff however many parts it carries, so the woodwind
                    bracket reads `staffGroup { condensedStaff { fl1 fl2 }  staff ob }` —
                    with `lyrics NAME` rows between them — inside the braces as outside,
                    a row directly below the staff it follows is that staff's verse
                    (the chorale writes its words between the sopranos and the altos,
                    and ONE verse serves every staff: `staff alt  lyrics verse`). A row
                    with its own 'on' may stand anywhere in the group, on a band of its own at
                    that part's rhythm (LilyPond's Lyrics context between the staves: the group's
                    delimiter and span bars run from staff to staff, through the band). A row with
                    no 'on' and no plain staff directly above it is LYS6012 (a row under a condensed
                    or combined member needs an 'on': that staff carries several parts, and a verse
                    is ONE part's). The same words on the same part twice in one group are
                    warned about (LYS6015). Anything else is LYS6011. A group may stand inside a group — the
                    piano inside the orchestra's bracket, the violins' sub-bracket inside the
                    strings — of any type and at any depth, and it is drawn AS WRITTEN: each
                    group's brace or bracket stands just left of the one around it, so
                    `staffGroup { grandStaff { … } }` puts the brace outside the bracket and
                    `grandStaff { staffGroup { … } }` the bracket outside the brace (LilyPond
                    draws both the same way). A staff crossing into or out of a nested group
                    keeps the wider group distance, and bar lines are drawn through a gap
                    when any group holding both staves is a `grandStaff` or `staffGroup`.
                    They differ only in what is drawn down the left edge, and
                    each is the LilyPond context of the same name (engraver-init.ly):

                      grandStaff    a BRACE, and bar lines drawn through the gap between
                                    the staves — the piano/harp reading of two staves as
                                    one instrument (LilyPond `GrandStaff`); its staves
                                    share their dynamics in the playback (a `@pp` in
                                    either hand sounds in both)
                      staffGroup    a BRACKET, bar lines drawn through — an orchestral
                                    family, e.g. the woodwinds (LilyPond `StaffGroup`)
                      choirStaff    a BRACKET, bar lines NOT drawn through: each staff
                                    keeps its own, so singers read independent lines
                                    (LilyPond `ChoirStaff`)

                    ⚠️ The word order of `staffGroup` is deliberate and is NOT a slip for
                    `groupStaff`. The other four `…Staff` items each PRODUCE a staff, or are
                    the established name of one; a staff group produces a GROUP OF STAVES and
                    says so. LilyPond spells its own contexts the same way, and for the same
                    reason: of its seventeen staff contexts, `StaffGroup` is the only one that
                    is not a musical term.

                    CROSS-STAFF NOTES: a note of a part drawn in a group may be moved to the
                    OTHER staff with `@cross` (`rh { e''2 a,,2@cross }` draws the a,, on the
                    left hand's staff — LilyPond's `\change Staff` for one note; in a two-staff
                    grandStaff it is always the other hand, and elsewhere among more than two
                    staves the next staff down, the last staff's the one above). It is a note annotation,
                    not a head style: `@cross` is NOT an x notehead (that is `@dead` or
                    `@notehead(cross)`). On a part that no score draws beside another staff it
                    moves nothing and is a warning, LYS4031, naming those two spellings. A moved
                    note is drawn where it is written (as LilyPond draws it); where it runs into
                    the other staff's own notes on the laid-out page - a notehead, a stem, a beam,
                    a rest - nothing is moved and a warning says so, LYS4078: one a bar of the
                    part, one for the part when more than five of its bars do. `lysc check` and
                    the editor (once the text has rested) say it; a moved grace note is not
                    judged. A REST moves the same way (`lh { c4 r4@cross c2 }`; owner's decision
                    2026-11-21, docs/cross-rest-design.md): it sits where the other staff's notes
                    leave it room, as LilyPond's Rest_collision there places it; inside a grace
                    run it moves when the run does and it writes `@cross` itself. *)

CondensedStaff = 'condensedStaff' , [ ClefName ] , [ DisplayName , [ DisplayName ] ] , '{' , PartRef , PartRef , { PartRef } , '}' ;
                 (* A CONDENSED score: the named parts, each of which would otherwise be its
                    own staff, share ONE staff — one voice each, in source order, so the
                    first part is voice 1 (stems up) exactly as the first block of a
                    `voice { … } { … }` span. Two or more parts are required (one part on one
                    staff is what `staff NAME` already is — LYS6003), and the members are
                    BARE part names: everything inside becomes a voice, and a `staff` item or
                    a braced group of staves is not a voice (LYS6004).

                    Because it is a SCORE-level item, one source can print both forms:
                      score full  { condensedStaff { fl1 fl2 } }
                      score parts { staff fl1  staff fl2 }

                    This is plain condensation. Unisons are NOT merged into one notehead and
                    no "a2"/"Solo" text is printed — that is `combinedStaff`, below.

                    One staff takes ONE key, meter and clef at a moment: where every part
                    writes the section's `time 12/8`, it is drawn once; where a later part
                    writes a `key` / `time` / `clef` that differs from the first part's at
                    the same moment, the first part's stands and the other warns (LYS4024).
                    The staff's clef is the ClefName written before the brace, else the
                    first part's, and every part is placed under it (a cello on a viola's
                    alto staff reads its own pitches there, ledger lines and all), as on a
                    `combinedStaff`. A clef change one part writes is the staff's, and every
                    part's later notes stand under it, as a \clef in any voice is LilyPond's
                    Staff's. `condensedStaff bass { vla vc }` puts both on a bass
                    staff, as `staff bass x` does for one part (user decision 2026-10-13);
                    the brace that must follow tells the clef from a part named `bass`
                    (`condensedStaff { bass vc }`).

                    NAME (owner's decision 2026-11-15): one or two strings before the brace,
                    after the clef word, name the staff — `condensedStaff "Tpts 1-2" "Tpts"
                    { tp1 tp2 }`, `condensedStaff bass "Vc. / Cb." { vc cb }`. The first is
                    printed left of the first system and the second, the short name, left of
                    each later one, as a part's two names are (`part vn1 "Violin I" "Vn. I"`).
                    With one string the later systems print none. With none the staff is
                    unnamed: it never takes its parts' names or a default. The same on a
                    `combinedStaff`. The name is the page's — LilyPond's instrumentName in
                    the `.ly`; MusicXML keeps the parts as parts and does not carry it.

                    DYNAMICS (2026-11-13): what the parts share at a moment is printed once.
                    Where two parts differ — @mf in one over @p in the other, a crescendo
                    against a diminuendo — the upper part takes the side above the staff for
                    its level and hairpin and the lower part the side below, as LilyPond does
                    with \dynamicUp on the upper voice. A side the writer chose is kept. *)

CombinedStaff  = 'combinedStaff' , [ ClefName ] , [ DisplayName , [ DisplayName ] ] , '{' , PartRef , PartRef , '}' ;
                 (* The clef as for `condensedStaff`: written, else the first part's. The
                    name and short name as for `condensedStaff` too: `combinedStaff "Flutes"
                    "Fl." { fl1 fl2 }`. *)
                 (* The part COMBINER: exactly two parts on one staff, merged wherever they
                    agree. At each moment the two are compared —

                      the same notes                  -> one notehead, marked "a2"
                      different notes, same rhythm,
                        within a ninth                -> ONE voice of two-note chords
                      only part one sounding          -> one voice, marked "Solo";
                                                         part two's rests are not engraved
                      only part two sounding          -> one voice, marked "Solo II"
                      anything else                   -> two voices, stems up and down

                    Exactly two, because combining is defined pairwise and every label it
                    prints names one of two parts (LYS6005 — for more, use `condensedStaff`).
                    Members are bare part names, as for `condensedStaff` (LYS6006).

                    ⚠️ The chord case is the common one, not the exception: two parts a third
                    or a sixth apart with the same rhythm come out as chords in a single
                    voice, which is what an orchestral part looks like. Use `condensedStaff`
                    when the two lines must stay visibly separate.

                    Score-level like `condensedStaff`, so one source prints both:
                      score full  { combinedStaff { fl1 fl2 } }
                      score parts { staff fl1  staff fl2 } *)

StaffRender    = 'staff' , [ [ ClefName ] , PartRef ] , [ DisplayName ] ,
                  [ 'as' , StaffSelector , { StaffSelector } ] , StaffSound ;
ItemCapo       = 'capo' , Integer ;
                 (* A TAB item's own capo [owner approved 2026-11-13, grammar evaluation 3]:
                    tab gtr capo 2 counts that tab's frets from fret 2 instead of from the file's
                    CapoDecl - 0 is no capo on a tab of a capoed file, 0 to 11, LYS4069 otherwise.
                    Only the tab's numbers move: the notes are written as they sound, the sound
                    is the same, and the chord diagrams, the pressed names and the Capo N line at
                    the head read the file's capo - a tab whose own capo is not the file's under
                    a part that writes chord shapes warns LYS4069. The word is taken only with a
                    number after it, so a part may still be named capo. Written on a staff item
                    - staff gtr capo 2 - it parses and is an ERROR, LYS4069: a staff shows its
                    notes as they sound and reads no capo. MusicXML: the tab staff's capo. The
                    twin frets the TabStaff from it. *)
StaffSound     = [ 'hidden' ] , [ 'sounds' , ( 'voice' | 'instrument' | 'both' ) ] ;
                 (* How the part sounds in THIS score (docs/lyrics-singer-design.md §5). With no
                    'sounds', a part a SingerDecl sings is a voice and any other its instrument;
                    two staves of one part add up. 'sounds voice' or 'both' on a part no singer
                    sings is LYS4047, another word LYS4046. 'hidden' sounds the part and draws
                    nothing; a score whose every staff is hidden is LYS4052. A part with no
                    staff in the score does not sound. *)
                 (* ⚠️ A CLEF WORD IS ALSO A PART NAME, so two words read by what the file
                    declares (2026-10-09, the tab item's rule since 2026-10-03): 'staff bass
                    melody' is the bass clef over part melody — unless the file declares a part
                    named 'bass', when it is part bass's staff and 'melody' after it a part played
                    to MIDI only (LYS1046 says so, and how to write either meaning plainly). The
                    same word twice ('staff bass bass') is the clef over that part. A lone word
                    is always the part. 'ossia' reads the same way. Until then the clef always
                    won, and 'staff bass click' beside 'part bass' drew click on a bass clef and
                    dropped part bass, in silence. *)
StaffSelector  = 'lines' , Integer
               | 'removeEmpty' , RemoveEmptyValue
               | 'pitch' , PagePitchMode ;
                 (* 'pitch' (2026-10-11, owner's decision): how THIS staff prints its part,
                    over the score's own 'pitch' (§2.3) — a sounding full score with one
                    transposing staff in its player's key: 'staff tp as pitch transposed'. The
                    first staff of a part that writes one decides for that part in that score
                    (Semantics.ConcertPitch.PageMode). An 'ossia' refuses it: it prints its
                    part as the part's staff does. *)
                 (* ONE 'as', then any of the selectors in any order:
                    'staff melody as lines 1 removeEmpty all'. They are properties
                    of THIS rendering, not of the part. 'lines N' (1..5) is the
                    staff's line count, so a lead sheet can write
                    'staff melody as lines 1' while the full score keeps five.
                    'removeEmpty' is hara-kiri (2026-09-08, user decision — a part
                    property until then): hide this staff in systems where it only
                    rests. 'true' keeps the FIRST system (LilyPond
                    \RemoveEmptyStaves), 'all' hides the first system too
                    (\RemoveAllEmptyStaves), 'false' never hides (the default). A
                    system stays visible if ANY voice of the staff plays. So the
                    full score hides the empty systems and the part sheet of the same
                    part never does — LilyPond's own placement, where
                    \RemoveEmptyStaves is a context mod in \layout or a staff's \with.
                    'as' and the selector words are matched by text — 'as' also lexes
                    as the Dutch A-flat, the selector words are ordinary words. A word
                    after 'as' that is neither selector, or a value outside its
                    vocabulary (case included), is refused. Ossia takes the same
                    selectors (its removeEmpty changes nothing — an ossia is hara-kiri
                    on every system by construction); a tab item takes neither. *)
                 (* A staff renders ONE part; what belongs with it hangs by ORDER —
                    score = a vertical stack of bands (user decision, 2026-08-19,
                    before the first tag). A bound 'lyrics NAME' row directly below
                    the staff is its verse; a 'chords NAME' row directly above it
                    aligns the symbols over it. A staff takes no clause, and 'with'
                    is not a keyword.
                    The same chord part can also feed a lead-sheet row, so a
                    progression is written once. *)
                 (* ⚠️ THE CLEF IS OPTIONAL, THE PART IS NOT — so a LONE clef word is
                    the PART NAME, not a clef with the name left off: 'staff bass'
                    renders a part literally named 'bass' (whose clef then comes from
                    its own definition), and reports LYS1007 when no such part is
                    declared. The words this can happen to are the five ClefName words,
                    and since 2026-10-03 every bare word is a legal part name
                    (SyntaxFacts.IsPartNameToken), so 'staff percussion' names a part
                    called percussion. The reading is RenderSpecParser.ParseStaff's and
                    ParseOssia's; until 2026-08-28 the REFERENCE scan disagreed with both
                    and collected nothing, so 'score { staff bass }' over a part named
                    'bassline' engraved a blank staff and 'lysc check' said "No errors
                    found". *)
PartRef        = PartName ;
DisplayName    = String ;
                 (* 'staff flute "津田さん"': overrides the instrument label for THIS
                    score only. QUOTED ONLY (2026-08-23, user decision — the bare form
                    was position-dependent: a ScoreItem may also be a bare MIDI-only
                    part name, so 'staff flute click' silently ate the click track as
                    a label. A trailing bare identifier is now always that part
                    reference; GRAMMAR_AUDIT §3.1. Also uniform with 'part X "Violin I"',
                    which was already quoted-only.) *)

(* THIS SCORE'S OWN HEADER: 'title' / 'subtitle' / 'composer' / 'poet' / 'arranger' / 'copyright' written inside a score
   restate the file's metadata for that score alone — the same words as the top-level
   MetadataDecl, in a score body. A part-extract score can be headed with the part's name while the full score
   keeps the work's title. *)

(* A BARE PART NAME renders that part to MIDI ONLY: it is played and not engraved, which is
   how a click track or a cue part is carried without appearing on the page. Because it puts
   nothing on the page, a score of nothing but bare names has nothing to engrave and is the
   empty-body error (LYS6002) — a bare name accompanies staves, it does not replace them.
   A bare word after 'staff NAME' is this too — 'staff flute click' is flute's staff plus
   the click track. (Until 2026-08-23 that word was read as the staff's display name and
   the click track silently stopped playing; a paragraph here taught word order as the
   workaround. Display names are quoted-only now, so position no longer matters.) *)

(* A 'score' may carry its OWN 'form { … }' to render a different arrangement
   (e.g. a practice excerpt); it overrides the top-level structure for that score only. *)

(* Examples:

   score {                             // the file's default, written to <input>.svg
     grandStaff { staff rightHand  staff leftHand }
   }

   score practice { form practice  staff melody }   // <input>-practice.svg, its own form

   score satb {                        // a bracket, each staff keeping its own bar lines
     choirStaff { staff sop  staff alt  staff ten  staff bas }
   }                                   // (not 'soprano': of the clef names, only
                                       //  treble/bass/alto/tenor may also name a part)

   score winds {                       // a bracket with bar lines drawn through
     staffGroup { staff flute  staff oboe  staff clarinet }
     title "Woodwinds"                 // this score's own header
     click                             // played, never engraved
   }
*)

### 7.1 Lead sheets (chords and/or lyrics, no staff)

(* A 'chords NAME { … }' / 'lyrics NAME { … }' part placed in a score with
   'chords NAME' / 'lyrics NAME' (instead of 'staff NAME') renders WITHOUT a staff:
   a grid of measure barlines, chord symbols between the bars (at their timing), and
   lyrics below. Source barlines ( | || |. ) are drawn, and follow the
   bare-barline rule (below): every written '|' closes one bar, the one that OPENS
   the run included, so '| C | F |' is an empty bar and then two.
   A chord row writes the score's repeat signs like any music (§8.1 "Repeat signs in the
   music"): '|:' ':|' ':|:' ':|*N', an ending '[1. … ]' and the navigation marks. A sign in
   the row is the SCORE's — the melody over the row repeats with it — and the repeat barlines
   a form composes reach the row too, drawn as real barline types (the claim
   LilySharp.Tests/Fixtures/test/lead-sheet-repeat.lys pins). A row's ending is written flat:
   '[1.' and its ']' or ':|' stand between the row's bars ('-]' and '@voltaBracket(…)' are
   not read in a row). A LYRIC row is different: its barline is a plain measure delimiter
   that never played anything, and its 'verse N { … }' is a VERSE (LyricVerse) — the words
   for the Nth time through. *)

(* Example:
   section Main {
     chords prog  { C G7 | Am F | C | }
     lyrics words { Twin- kle | lit- tle | star | }
   }
   form { Main }
   score sheet { chords prog lyrics words }
*)

(* THE STRUM'S RHYTHM (owner's design 2026-11-01: a song to sing and play yourself whose
   chords sounded on beat 1 only). A chord row holds each chord over its slot - a keyboard's
   reading, kept as the default. A guitar's strum is a 'strokes' part, written once and
   played by the row:

     strokes rhythm { section A { 4 8 8 4 4 | % | % | % | } }
     chords harmony { section A { D | A | Bm | G | } }
     score { chords harmony plays rhythm  staff singer  lyrics words }

   'plays' is how the row SOUNDS: the MIDI strikes D at the quarter, the two eighths, and
   the two quarters - the chord in force at each stroke, held to the next stroke or the
   slot's end - and the page is the lead sheet it was. The strokes are VALUES alone, each a
   slash head (a strokes part has no other, so the '/' goes unwritten - '/4' still reads as
   itself), with rests, ties and '%' for the previous bar ('%N' the previous N bars, as in
   music). A strokes part holds no pitch (LYS2021). To PRINT the strum, place the part:
   'strokes rhythm' draws it as a one-line staff of slashes (no clef, key or name), and a
   chords row written above that item stands over it:

     score { staff singer  lyrics words  chords harmony plays rhythm  strokes rhythm }

   'lyrics strum on rhythm' on a score's row puts words under the strokes, one syllable a stroke,
   which is how a verse's words are placed when the tune is not written out.
   WHAT A ROW SOUNDS (owner's request 2026-12-15): where the score being played draws a diagram
   under the row's chord ('chordDiagrams all', a written shape 'B7(x21202)', the chordShapes
   table), the row sounds that diagram's strings - each open string plus the capo plus its fret,
   a muted one silent - held or at each stroke alike; with no diagram drawn, the chord's tones
   close, as a keyboard voices them. A row moved from what it writes (a transpose, a row typed for
   a transposing part) draws another chord's diagram and keeps the close voicing
   (MidiExporter.DrawnRowShape). *)

(* WRITING THE CHORDS AS DEGREES. An entry may be an absolute symbol (C, Am, G7, F#m,
   Bb7/D) or a ROMAN DEGREE of the key at that bar:

     chords prog { section A { Imaj7 | V7 | IIm7 | bVII | } }

   In C that is Cmaj7 G7 Dm7 B♭; in E♭ the same source is E♭maj7 B♭7 Fm7 D♭. The two
   spellings cannot collide — an absolute root is A-G and a numeral is I or V — and both
   resolve to the same chord, so the WRITTEN form and the DISPLAYED form are independent:
   a degree chart prints names by default and degrees under 'as roman', and a name chart
   does the same. A mid-piece 'key' rebases every degree after it.
   The degree grammar: an optional accidental 'b'/'#' (as many as needed), a numeral
   I II III IV V VI VII, the ordinary quality in any of its spellings (Imaj7, IIm7, V7,
   VIIdim, Vaug, IIm7-5, IIø7, V7(b9), IΔ7 — SpelledQuality and AlterationList above),
   and an optional '/' after it: a NUMERAL there is the target of a SECONDARY function,
   read in the major key on that degree (V7/V = D7 in C, IIm7/IV = Gm7, VIIdim7/V =
   F#dim7, V7/bVII = F7), and a DIGIT 1-7 with an optional 'b'/'#' is the BASS as the key's
   scale degree, the Nashville-number spelling (I/3 = C/E, V7/7 = G7/B, IV/b7 = F/Bb). Both
   may stand together, the bass last (V7/V/#4 = D7/F#). One target only (no V7/V/V).
   'as roman' prints a secondary as written and every slash bass as its digit, so a G/B
   written by name shows V/7. (Owner's decision 2026-10-14.)
   ⚠️ Written with the ASCII 'b' and '#'. The PRINTED accidentals (♭ ♯) and the printed
   roman quality symbols (° ø) are refused by the lexer, so a degree cannot be pasted
   back into the source from the score it came out of — write 'bVII', not '♭VII', and
   'VIIdim', not 'VII°'. *)

(* SHOWING ONE TRACK TWO WAYS. A chord row takes 'as roman' (degrees for the key) or
   'as names' (the default). There is no third mode: to show BOTH, place the track twice —

     score sheet { chords prog as roman  chords prog as names  lyrics words on melody }

   which is two rows, in the order written, each its own band — never one symbol with the
   degree stacked above the name. ⚠️ A slot with no chord (an 'r' printing N.C.) has no
   degree, so a roman row shows its NAME there, and that slot reads once per row.
   Anything else after 'as' is an error (LYS2012). *)

(* WHERE A TRACK'S CELLS GO. The example above is GROUPED BY SECTION: each track block
   sits inside the section whose bars it fills, so the binding is where it is written. The
   spelling GROUPED BY PART puts the track at the top level and names the sections inside it:

     chords prog  { section A { C G7 | } section B { Am F | } }
     lyrics words { section A { Twin- kle | } section B { lit- tle | } }

   In a file grouped by part a top-level track MUST be written that way. A flat top-level
   track has no section to anchor to, so its cells would run from bar 0 across whatever
   the form plays and every section after the first would get nothing. That is an error:
   LYS4002 for lyrics, LYS2011 for chords. A file grouped by section, or one with no sections, is not
   affected, and neither is a track block written inside a part or a section. *)

================================================================================
## 8. Music Expression
================================================================================

### 8.1 Music Block

MusicBlock     = '{' , { MusicItem } , '}' ;

MusicItem      = Note | Rest | Chord | Arpeggio | Barline | PhraseRef
               | SlashNote | BareDuration | PercentMark | BeatRepeat
               | Slur | Tie | Beam | Tuplet | Grace | Cue | Pass | MidMusicCommand
               | DrumChart                        (* §5.2 *)
               | InlineVolta | NavMark            (* a section's music and a chords row;
                                                      not a phrase — see below *)
               | BlockEnd ;
BlockEnd       = SpanEndMark , { SpanEndMark } ;  (* written against a block's '}', no space *)
SpanEndMark    = '@!' , MarkName ;

(* AN ENDING MARK ON A BLOCK'S BRACE (Calamo request 29; owner's decision 2026-11-19).
   'repeat tremolo 12 { a64 b }@!sustain' lifts the pedal when the tremolo is over;
   'tuplet 3/2 { d8 e f }@!cresc' ends the crescendo where the tuplet ends. What the mark
   ends, ends where the block ends: it is read as an EMPTY CHORD written after the block,
   '} <>@!sustain', which takes no time — the same page, sound, twin and MusicXML. Any block
   of music that closes with a brace takes it (repeat tremolo, tuplet, grace, cue, the last
   voice of a 'voice { } { }'; not a beat repeat's figure, whose '%' must follow its brace).
   ENDING marks alone: '}@f' or '}@sustain' could mean "after
   the block" or "all of it", and a mark on a phrase's name is read BEFORE the call — those
   are errors that name the empty chord ('} <>@f'). A space before the '@' ('} @!sustain')
   is a mark on nothing, an error as before. LILYSHARP-OWN in spelling: LilyPond takes
   '\repeat tremolo 12 { … } \sustainOff' with a warning (Unattached SustainEvent) and lifts
   at the same moment. *)
InlineVolta    = '[' , Integer , [ '-' , Integer | ',' , Integer , { ',' , Integer } ] , '.' ,
                 { MusicItem } , [ ( ']' | '-]' ) , [ '@voltaBracket(' , VoltaLength , ')' ] ] ;
                 (* The passes and the bracket's length as StructureVolta's, §6. The ending
                    ends at its ']' ('-]': the bracket is left open), or at the ':|' that
                    sends the pass back. *)

(* REPEAT SIGNS IN THE MUSIC (owner's decision, 2026-11-14; in force 2026-11-15). A section's
   music — a part's bars and a 'chords' row — writes the repeat barlines ('|:' ':|' ':|:'
   ':|*N'), the endings ('[1. … ]') and the navigation marks (NavMark, §6: segno, coda, fine,
   to coda, dc, ds and the al forms), as the paper has them, in the flow of the bars. A form
   writes them too, as before (StructureRepeat / StructureVolta, §6); the two spellings are
   read as ONE column of signs and mean the same thing.

     section A { m { |: c4 d e f | [1. g2 g :| [2. g2 c ] } }
       — the first bar, the first ending, the first bar again, the second ending.

   1. THE SIGN IS THE SCORE'S. It stands at a bar line counted from the section's head, and
      every part follows it, whichever part wrote it: a repeat written in the chords row
      alone repeats the melody. A part that does not write it is right ('|:' against a plain
      '|' is no disagreement). Two parts writing DIFFERENT repeat barlines at the same bar
      line ('|:' against ':|', ':|*2' against ':|*3') is an error (LYS1070, with quick fixes
      that write one part's sign into the other). The same holds of the other signs: two
      parts' endings opening on one bar line name the same passes and run the same bars, and
      two parts' navigation marks on one bar line are the same marks (LYS1070). A mark, and
      the "N×" of a ':|*N', is PRINTED ONCE at its bar line however many parts write it, and
      on a score that does not draw the part that wrote it; a chords row's are printed too.
   2. THE PAIRS ARE READ ON THE FORM, not in the section. The sections are laid out in the
      order the form prints them, the form's own signs among them, and the rules are the
      form's: a '|:' is closed by a later ':|' — in a later section, or by the form
      (LYS4017 when nothing closes it); a ':|' with nothing open repeats from the end of the
      repeat before it, or from the beginning of the piece; a '|:' inside an open repeat is
      an error (LYS1072 — repeats do not nest, and a form's '|: A :|' around a section that
      opens its own is that case); the endings' pass numbers are the form's rules
      (LYS1041–1043, LYS6008). A file with no form is read in declaration order.
   3. A SIGN STANDS AT A BAR LINE. An ending that opens inside a bar, or a navigation mark
      with notes on both sides of it in its bar, is an error (LYS1071). A sign may CUT a bar
      between two passes: 'g a b :| g4 |' after a one-beat pickup is one bar, as the same
      music cut into sections is, wherever every part writes it so.
   4. '|:' IS A WRITTEN BAR LINE like '|': 'C | |: G' has an empty bar between the two, as
      'C | | G' has. Write one sign per bar line of the paper ('f |: g'). The one exception
      is the head of a section's music, where '|:' closes nothing ('|: c d e f :|' is one bar).
   5. NOTHING RESETS at a sign. The section is not cut, so the relative pitch, the duration,
      the key, the meter and the clef carry through a repeat and its endings.
   6. A TIE at a sign goes to the note played NEXT, as at a form's sign: into the second
      ending, or back to the repeat's head (where a short arc is drawn on the note it lands on).
   7. WORDS: with a repeat in the section, a lyric 'verse N' is the Nth pass of that repeat
      (without one it is the Nth time the form plays the section). A pass with no verse sings
      the last one written. A verse is sung in the bars its pass plays: a first ending takes
      verse 1's words, a second verse 2's, a bar outside the repeat verse 1's — words in any
      other bar are printed and not sung. LYS4080 warns of a verse missing, spare or doubled
      and of such words, with fixes.

   ⚠️ A PHRASE TAKES NONE OF THEM (LYS1034): a phrase is played wherever it is named, and a
   sign in it would stand in a different repeat each time. Write the sign where the phrase is
   played — '|: riff :|' in the section's music. The percent mark '%' and `repeat tremolo` are
   not signs (they abbreviate notes) and a phrase keeps them.
   The navigation marks are landmarks, never note modifiers, so they are bare words with no
   '@'; segno and coda stand at the head of the bar after their bar line, the others at
   the end of the bar before it. A jump whose landmark nothing writes (ds with no segno
   before it, al fine with no fine, al coda with no to coda or no coda after it) warns
   (LYS4025) and names the fallback the route takes. Every reader — page, sound, exports —
   takes the repeat from one column (Semantics.RepeatStream), so a sign in a part's music
   is the score's repeat. *)

(* Mid-music commands change context here. clef/key/time use the bare COMMAND form
   — distinct from a part header which uses the same bare form to set the
   INITIAL value. *)
MidMusicCommand = 'clef' , [ '!' ] , ClefName       (* '!' forces a clef that changes
                                                      nothing — see KeyDecl §2. A clef is the
                                                      staff's: whichever voice writes it, every
                                                      voice stands in it from that moment, as in
                                                      LilyPond; a tuplet's body may hold one. *)
               | 'key' , [ '!' ] , PitchBase , [ Accidental-text ] , Mode
               | 'time' , [ '!' ] , Integer , '/' , Integer
               | 'instrument' , Preset , [ String , [ String ] ]   (* THE PLAYER CHANGES INSTRUMENT here
                                                      (docs/eval4-features-design.md §1;
                                                      2026-11-22): from here to the end of the
                                                      section — as a 'key' or a 'clef' written in
                                                      the music holds — the part sounds the
                                                      preset (its MIDI program and its
                                                      transposition) and is checked against its
                                                      range; the next section starts on the
                                                      part's own instrument. The page prints its
                                                      name (the first String, else the preset's)
                                                      over the next note or rest, as
                                                      '@text("…").up'. The notes and the clef are
                                                      as written: write 'clef' yourself if it
                                                      changes, and 'to Picc.' with @text in the
                                                      rest before (not printed for you). Back to
                                                      the part's own: 'instrument flute'.
                                                      Where the page moves the part away from its
                                                      letters it follows the instrument, key and
                                                      all: a part typed at concert pitch printed
                                                      for its players is printed for the
                                                      instrument that plays it (a B-flat
                                                      clarinet's sounding c'' as d'', in D major
                                                      in a piece in C); a part typed as written
                                                      that a score prints at concert pitch is
                                                      printed as the new instrument sounds. A
                                                      part typed as written and printed for its
                                                      player - the ordinary book - prints exactly
                                                      what is written, its key included.
                                                      The second String is its SHORT name: the
                                                      staff's later systems in the section are
                                                      headed by it, as a part's own short name
                                                      heads them ('part fl "Flute" "Fl."'). A
                                                      part that writes a short name and a change
                                                      that writes none: those systems print no
                                                      name (LYS1078, a warning) - save a change
                                                      back to the part's own instrument with no
                                                      names, which takes the part's own names
                                                      again. Error: a preset that is none (the
                                                      part header's message). MusicXML writes the
                                                      change as <sound><instrument-change> with
                                                      its program, <instrument> on the notes, a
                                                      <transpose> and the key; the twin writes
                                                      the name (not the moving page). *)
               | 'time' , [ '!' ] , 'none'          (* unmetered from here to the next
                                                      'time N/M' — see TimeDecl §2 *)
               | 'partial' , DurationToken         (* this bar is that long — at a bar's
                                                      start after the section's first bar,
                                                      per part; see PartialDecl §2 *)
               | 'break' | 'noBreak'                (* force / forbid a system break after
                                                      this measure. A 'break' written INSIDE
                                                      a bar, with music on both sides of it,
                                                      breaks the bar there: its first half
                                                      ends the system with no bar line, its
                                                      second opens the next with no bar line
                                                      and no bar number, and every voice, row
                                                      and empty `| |` gap of the score is cut
                                                      at the same beat (LilyPond's \break).
                                                      Where some voice holds a note sounding
                                                      across that beat, or a beam, tuplet or
                                                      percent repeat runs across it, the bar
                                                      is not split — the break falls to the
                                                      next bar line, LYS1037 names the voice
                                                      and the reason (tie the note, or move
                                                      the break). One break per bar. Written
                                                      in ANY part, shown by the score or not,
                                                      it breaks the score - see ChordRowBreak
                                                      for a chords track and for LYS4077. *)
               | 'pageBreak' | 'noPageBreak' ;      (* force / forbid a page break after this
                                                      measure — the forced one breaks the
                                                      system too (LilyPond's \pageBreak), and
                                                      splits a bar exactly as 'break' does *)

### 8.2 Notes, Rests, Chords

Note           = PitchToken , [ DurationToken ] , { Annotation } ;
Rest           = ( 'r' | 's' | 'R' ) , [ DurationToken ] , [ '*' , Integer ] , { Annotation } ;
                 (* r = plain rest, s = invisible spacer, R = full-measure rest.
                    A bare 'R' lasts its bar whatever the meter, 'R*N' N bars of it. A RUN
                    'R<dur>*N' is dur × N of silence in WHOLE BARS OF THE METER, as LilyPond
                    reads it: 'R1*4' four bars of 4/4, 'R4*5' ONE bar of 5/4, 'R4*40' eight of
                    them, 'R1*3' in 3/4 four bars (2026-10-16 — until then it was N bars of
                    dur, so 'R4*5' drew five quarter rests under LYS2001 and 'R4*40' left 32
                    empty bars after it; found by the OMR). Where dur × N is not whole bars
                    ('R4*3' in 5/4) it is N rests of dur, which the bar check reports; a run
                    opening mid-bar is read the same way. One rule, one place:
                    Music.BarRest.WholeBars (the collector, MeasureModel, the bar-count walk,
                    the validator and the MusicXML writer all ask it).
                    ⚠️ LilyPond's FRACTION on a run ('R1*5/4') is not read: it is the run 'R1*5'
                    and the slash note '/4', and a slash glued to the count is an ERROR naming
                    the spelling Lily# has for it (LYS2018, 'write R4*5'; the editor offers it).
                    Owner's decision 2026-10-17 — one spelling per instruction, and '/' is the
                    slash note's; Semantics.RestRunFractionValidator. *)

(* RHYTHM (COMPING) NOTATION, 2026-08-19. A SLASH NOTE is a pitchless note drawn
   as a slash head on the MIDDLE staff line — the token depicts the printed ink,
   the way '|' depicts a barline (HANDOFF §3 records the sigil-rule decision).
   Duration carry, stems, beams, ties and post-events behave as on an ordinary
   note; playback is SILENT; on a one-line staff (part property `lines 1`) the
   head sits on the line. The other spellings of '/' are untouched: `time 4/4`,
   `tuplet 3/2` and a chord entry's `c/g` never reach the note position.
   LILYPOND-REF: ly/property-init.ly improvisationOn — LilyPond's spelling of
   the same page (slash heads, no accidentals) on a written pitch; the twin
   exports exactly that form on the clef's middle-line pitch. *)
SlashNote      = '/' , [ DurationToken ] , { Annotation } ;

(* A BARE DURATION repeats the previous note, chord or slash at the new length:
   `bes8 8 8 8` is the electric-bass pump written once. The number is a WRITTEN
   duration — it sets the running default like any other. Rests and the empty
   chord <> are transparent to the run; a `q` threads as the chord it resolves
   to; an ARPEGGIO breaks the run (its members subdivide a total, so "again at
   a new length" has no single answer — LYS0016, loudly, instead of a guess);
   a bare duration with nothing before it to repeat is LYS0016. The repeated
   event carries the ORIGINAL's absolute pitches (expansion happens after
   relative resolution, like `q`), re-derives accidentals through the measure's
   own state, and takes only its OWN post-events.
   WHAT IS "PREVIOUS" — for a bare duration and for `q` alike: the item WRITTEN
   before it in its own body, in the order of the text. A part, section, phrase or
   part cell body starts with nothing; a phrase CALLED is not looked into (`<c e g>4
   p q` repeats the C chord, whatever p ends on) — LILYSHARP-OWN, so that a phrase
   means the same wherever it is called and the repeated item stands above it in the
   text; LilyPond would read the variable's music in place. Within one body the run
   goes on in document order through `voice { } { }` and grace notes, as LilyPond's
   fold does (scm/music-functions.scm:943-945): a second voice's opening `q` repeats
   the first voice's last chord. (ChordRepetitionTests; external review 2026-12-21,
   item 22.)
   LILYPOND-REF: lily/parser.yy music_embedded — "duration post_events" builds a
   NoteEvent with no pitch; MEASURED against 2.26.0 (byte-identical SVGs): the
   pitch of a note, the FULL chord of a chord, and reads through rests.
   ⚠️ What this spelling trades away, decided knowingly (HANDOFF §3): `c 4` is
   no longer the detached-duration error — a dropped pitch letter (`4 g f e`
   meant as `a4 g f e`) now compiles as a repeat. The extra-time class still
   trips the bar check; the duration-preserving class is the price LilyPond
   pays for the same spelling. Since 2026-08-23 the CROSS-BARLINE shape of
   that class warns (LYS1031): a repeat reaching back across a barline is the
   shape the dropped letter takes, so a measure opening on a bare number is
   named — a warning, because the repeat is legal. Within-measure runs are
   the idiom and stay silent (GRAMMAR_AUDIT 3.3), and so does a repeated SLASH
   (`/4 4 4 4 | 4 4 4 4`), which has no pitch letter to drop (2026-10-12).
   ⚠️ '[' , Integer , '.' stays an INLINE VOLTA: a beamed run that opens on a
   DOTTED bare duration spells the slash or the pitch (`[/4. 8]`, `[bes4. 8]`). *)
BareDuration   = DurationToken , { Annotation } ;
                 (* spaced — a GLUED number is the previous item's duration *)

(* A PITCHED rest is a Note carrying the '@rest' annotation: it prints as a rest, at
   the height the written pitch would have had. The pitch is a POSITION and nothing
   else — it does not sound, prints no accidental, and does not enter the measure's
   accidental memory. Everywhere else a rest finds its own height (the middle line,
   or the voiced position inside a voice span, moved clear of the notes sounding with
   it); '@rest' replaces that whole calculation, and no collision moves it afterwards.
   '@rest' on anything but a note is an error — there is no pitch there to read.
   Example: two voices whose rests would collide, each rest placed by hand:

     voice { g'8 g' g' r8 r2 | } { a,4@rest c r2 | } *)

(* ADJACENCY RULE: a DurationToken (number + dots) is GLUED to what it lengthens —
   c4, r2., <c e g>4, << c e g >>2. A glued number on a chord/arpeggio MEMBER is a
   misplaced duration (LYS0015: members share one, written after the bracket). A
   SPACED number inside brackets is a scale degree — the adjacency is what tells
   <c e g2> (mistake) from <c e g 2> (degree). A spaced number OUTSIDE brackets is
   a BARE DURATION (above; LYS0016 is a bare duration with nothing to repeat). *)
(* A chord is EITHER letter mode — a pitch anchor followed by any mix of pitches and
   scale degrees ('<c e g>', '<c 3 5>', '<c 3 g>'; every degree measures from the
   ANCHOR, so '<c e 5>' == '<c e g>') — or degree mode: degrees only, anchored on the
   key TONIC ('<1 3 5>', '<2 4 6>'). A named pitch inside a DEGREE-anchored chord is an
   error (LYS1019): the degrees move with the key, the letter would not, so the chord
   would half-transpose. Octave marks may follow the closing '>', BEFORE the duration:
   <c e g>'4 . *)
Chord          = '<' , ( ChordNote , { ChordNote | ScaleDegree }
                       | ScaleDegree , { ScaleDegree } )
               , '>' , { "'" | ',' } , [ DurationToken ] , { Annotation } ;
ChordNote      = PitchToken , { Annotation } ;

(* Chord/arpeggio OCTAVES — the anchor model. Two rules: a chord is READ AS ITS FIRST
   NOTE, and a mark on a later member moves only that member.
   - ANCHOR: letter mode anchors where the FIRST member SOUNDS — its bare letter resolved
     nearest in the incoming relative frame, then its own '/, marks — exactly as a single
     note is read; degree mode anchors on the key TONIC (degree 1), resolved nearest the
     same way. The anchor is where the group SITS, and it is the FRAME the group hands on
     (user decision, 2026-09-27): a group is ONE item of the relative chain, like a note,
     so what follows it is relative to its anchor. In 'g1 | <c e g>1 | <f a c>1' the f
     reads the chord's c; rewriting 'g1' as 'f1' moves neither chord. ⚠️ Between
     2026-09-16 and 2026-09-27 a group read the frame and never wrote it, and that rule
     made exactly that edit move the SECOND chord an octave while the first stayed put —
     the note after a chord was relative to the note two items back. The price of the
     chain is the price single notes already pay: '<c e g> | <d f a> | <g b d> | <c e g>'
     climbs an octave like 'c d g c', '<g b d>,' brings it down like 'g,', and
     '<c, e g> <c, e g>' falls an octave like 'c, c,' — write the mark once.
     ⚠️ From 2026-09-27 to 2026-10-18 the anchor was the first member's BARE letter and
     its own marks were local to it: '<c' e g>' was C5 E4 G4 with the next bare c at C4,
     and 'g2 <c,, f>' put the f at F3 where 'g2 <d, f>' had F2 — lowering the root RAISED
     the rest, because a bare c resolves above g while a bare d resolves below it (the
     owner's report, session 914). The owner's decision (2026-10-18, "users are few;
     compatibility is no cost"): the chord is its first note. The exception that kept a
     pasted '<c, e g>' from falling was one more rule to learn, and single notes fall anyway.
     Why the TONIC in degree mode, not the first degree written: degrees are STACKED
     upward from the tonic, never chosen nearest, so handing on the first degree climbs —
     '<1 3 5> <5 7 2> <1 3 5>' would end on C5.
   - MEMBERS place themselves at-or-above the anchor: a letter takes the same-letter
     pitch in the octave at/above it; degree N sits N−1 diatonic steps above it (8/9/13
     carry upward, no special case). A LATER member's own '/, marks shift THAT ONE note
     from its stacked spot: <c e g'> = C3 E3 G4; <c' e g> = C4 E4 G4 (the first member's
     mark moved the floor); <c' e' g'> = C4 E5 G5 (each later mark counts from its stacked
     spot — the close chord an octave up is <c' e g> or <c e g>'). Letter mode is
     order-independent except the first slot (<c e g> = <c g e>, but <g c e> anchors on
     g); degree mode is FULLY order-independent (<2 4 6> = <6 2 4> = D F A in C major, and
     degrees follow the key: Dm in C, D-major shapes in D). LilyPond measures each member
     from the one written before it (its chain); Lily# measures every member from the
     first, which is what frees the order — for an ascending chord the two readings agree.
   - Marks AFTER '>' / '>>' move the WHOLE group an octave each, anchor included, so
     they DO propagate: <c e g>' c = C5 E5 G5 then C5 — the same sound and the same frame
     as <c' e g> c. A group with no pitched member ('<< r r >>', '<>') anchors nothing and
     hands the incoming frame on, shifted by its marks. (A deliberate Lily# divergence
     from LilyPond's per-member relative chain; LilyPond's frame leaves a chord on its
     FIRST MEMBER's sounding pitch, as Lily#'s does, and an arpeggio on its LAST — the
     twin exporter tracks the two frames apart and spells the difference onto the next
     event.) In 'octave absolute' mode every member is a fixed pitch — no stacking, no
     frame — and the trailing marks STILL shift the whole group, so <c e g>' is C5 E5 G5
     and <c e g>, is C3 E3 G3 there too. Read off the page: noteheads at y 13.85/12.85/11.85 and 20.85/19.85/18.85
     against treble staff lines 12.35…16.35, and each absolute book's SVG is identical
     to its relative twin's (data-pos masked).
     ⚠️ This paragraph said the opposite between 2026-08-16 and 2026-08-16 — "they do
     not … measured … the mark is parsed and then dropped" — and the word "measured"
     was true of the instrument, not of the engine: the reading came from
     'lysc check --pitches', which answered C4 E4 G4 for all three spellings while the
     page drew three different chords. The trace entry was written by
     ResolveAbsolutePitch as it resolved, and absolute mode applied the group shift to
     the value that call had already returned, so the drawn note moved and the reported
     one did not. Fixed by folding the shift into the octave BEFORE resolution, which is
     what relative mode had always done (it adds the same shift into the chord's anchor).
     ⇒ A claim about the engine that was measured only through a report is a claim about
     the report. The page is the arbiter, and reading it costs one hash. *)

(* A CHORD FROM A SHAPE (owner's decisions 2026-09-28, HANDOFF §2 K5): the notes a fretted
   shape sounds, written as a chord. The words between the parentheses are an '@chord(…)'
   argument's — a chord symbol and a shape (ChordShapes.TryRead: one character per string,
   or the dash form for frets 10-15), a tuning word binding a shape by name, or a shape
   alone, or a symbol alone. TWO WORDS (owner's decision 2026-10-31, docs/chord-syntax-design.md):
   the word says what is seen — 'chord(…)' prints the NAME (and the diagram of a shape written
   with it), 'diagram(…)' the DIAGRAM only (a symbol written there is data: the shape is checked
   against it, the step keys walk its shapes). Both are claimed by the music-item dispatch only
   (reserved in music, like 'q': a phrase cannot be named either; '@chord', '@diagram' and a
   part so named are untouched); the '(' may follow after a space. The tail is a chord's:
   duration, dots, tremolo, post-events.
   - PITCHES: each unmuted string's open pitch + fret, on the tuning of the PART playing
     the item — its fretted instrument (the tuning its tab frets on), else the standard
     guitar. They are SOUNDING pitches; the staff writes them less the part's
     written→sounding shift (a guitar part's treble_8 octave), exactly as the part writes
     any sounding pitch, and the written pitch then takes a note's path (the part's
     'transpose' included). ABSOLUTE: no relative frame, 'octave absolute' or mark moves
     them; octave marks after ')' are an error (LYS0035) and ignored.
   - ANCHOR RULE: the item hands on its LOWEST sounding note (as written) as the relative
     frame — as a '<…>' chord hands on its anchor — so the note after it is read from
     there. In 'octave absolute' nothing changes. (The twin writes the notes lowest first,
     so LilyPond's frame after the chord, its first note, is the same note.)
   - Each note carries its string number, as 'c\3' would; a muted string gives no note.
   - NO SHAPE ('chord(F)', 'diagram(F)', 2026-10-31): 'chord(F)' plays the chord's notes as the
     completion writes them, close, the root written from G3 to F#4 (an octave lower on a
     'treble_8' / 'bass_8' staff, so it stands by middle C as drawn; moved with the clef's middle
     line on any other staff; an octave up while below the instrument's range, or — on a fretted
     part — while no hand holds it), with no string numbers, on every part (ShapeChords.
     PlaysUsualShape: it shows no diagram, so it plays none) — and it draws none, even under
     'chordDiagrams all' (a diagram is a score's, the notes are the part's). 'diagram(F)' plays
     and draws its instrument's usual shape (pressed above a capo), the guitar's on a part with no
     fretted instrument: it plays the shape it shows.
     A shape written badly, or only for another string count, does not fall back: the item is
     a SPACER of its length and warns (LYS1040). The words' own diagnostics are LYS1038 / LYS1039's.
   - The item draws its shape's diagram on the page and in the twin, unless the score's
     'chordDiagrams none' turns diagrams off or an '@chord' / '@diagram' on it draws its own;
     'chord(…)' prints its name over it, a symbol-less 'chord(x32010)' the name its notes spell.
     A bare '@chord' on a 'diagram(…)' item reads the ITEM's words, as '@chord(SYMBOL SHAPE)'.
   - Strum after strum, an item's diagram and name stand where the chord CHANGES (another
     shape or name, or any other chord in the voice between) and again at the head of each
     system; a repeat takes no room in its bar (ItemDiagramRuns, LayoutEngine.ItemDiagramsAtChanges;
     the twin asks LilyPond's breaks the same question).
   LILYSHARP-OWN: LilyPond has no such item; the twin writes the chord out. *)
ShapeChord     = ( 'chord' | 'diagram' ) , '(' , ChordArgument , ')'    (* ChordArgument: 8.4, not QuotedText *)
               , [ DurationToken ] , { Annotation } ;

(* Arpeggio: a written-out broken chord. Members carry NO duration of their own — they play
   in SEQUENCE and EQUALLY SUBDIVIDE the group's total, so a bare number is always a scale
   degree (never a duration): '<< c 3 5 >>' = c e g. The share becomes an auto-tuplet when it
   is not a plain note value, spelled by engraving convention (Gould): the members take the
   plain value that fills the total with the largest power of two not above M, and the
   bracket is M against it — 3 in a quarter are eighths under 3:2 (the picture of
   'tuplet 3/2 { c8 e g }'), 5, 6 and 7 are sixteenths under 5:4, 6:4, 7:4, 9 are
   thirty-seconds under 9:8; 4 in a quarter are four plain sixteenths with no bracket. A
   dotted total frames on 3·2^k, nearest M: 2 in a dotted quarter are eighths under 2:3,
   4 are eighths under 4:3, 3 are three plain eighths.
   A trailing DurationToken sets the total; without one the group inherits the
   running duration and acts like a single note. Octaves follow the chord anchor model
   (above): the anchor is where the first pitched member sounds — or the key tonic when
   the group opens with degrees, so a descending figure needs no marks: << 8 5 3 1 >> =
   C4 G3 E3 C3. A later member's own marks shift that member from its stacked spot; the
   root's, and marks after '>>', shift the whole group and propagate. In 'octave absolute'
   mode nothing stacks, as in a chord: every pitched member is a fixed pitch, and the marks
   after '>>' shift each (until 2026-11-13 the later members were stacked there too, so
   << fis' a' d'' >> was fis' a'' d''''). Members may be
   pitches, scale degrees, chords or rests.
   A bare pitch member carries post-events like a note ('<< c@accent e\3 g@finger(1) >>':
   scripts, fingering, a dynamic, a string number) and a slur mark after it ('<< c( e g) >>').
   A SHARE DOT — '.' written spaced, as its own token after a member — holds that member one
   more share of the total: '<< c . d >>4' is 2:1 (spelled 'tuplet 3/2 { c4 d8 }'),
   '<< c . . d >>4' is 3:1 ('c8. d16'); the tuplet is spelled from the total shares. Glued
   ('c.', '3.') or leading, the dot is reported (LYS0023). A tie '~' or beam mark inside is
   reported with the spelling to use instead.
   Annotations after '>>': a dynamic (@f) applies to the whole group, a chord name
   (@chord / @chord(Am7)) labels it, a diagram (@diagram) stands over its first note, a
   '@todo' rings its FIRST member (owner's request 2026-10-31: the mark points at one item,
   and the group's is the first), a string number (\3) is every member's; a tie or slur
   mark after '>>' hangs on the LAST member. Any other annotation on the group is not
   applied and warns (LYS4008) — write it on the member. A nested chord member keeps its own
   annotation handling ('<< <c e>@arpeggio g >>' is fine).
   This reuses '<< … >>' (LilyPond's parallel-voice form, which Lily# writes as
   'voice { }'); a '\\' inside is reported as the removed-polyphony form, not an arpeggio.
   A ShapeChord member is SPREAD (owner's decision 2026-09-30): its notes, lowest sounding
   first, each one member — '<< diagram(C x32010) >>2' is five notes under 5:4. Each is absolute
   with its string number; the first before any pitched member is the group's root (the
   frame after the group is its lowest note, the item's rule). Its share dots go to its last
   note, a '(' after it to its first, a ')' to its last; with no shape on the part's tuning it
   is a silence of one share (LYS1040). *)
ArpMember      = PitchToken | ScaleDegree | Chord | ShapeChord | Rest ;   (* no DurationToken on a member *)
ScaleDegree    = Integer , [ 'is' | 'isis' | 'es' | 'eses' ] , { "'" | ',' } ;
                 (* anchor-relative degree: 1 = root/tonic, 3 = third, 8 = octave; also the '<c 3 5>' chord form *)
ArpItem        = ArpMember | '.' | '(' | ')' ;               (* '.' = one more share for the member before it *)
Arpeggio       = '<<' , ArpMember , { ArpItem } , '>>' , { "'" | ',' } , [ DurationToken ] ;

Barline        = '|' | '||' | '|.' | '!' ;           (* MUSIC: the divisions *)
RepeatBarline  = '|:' | ':|:' | RepeatEnd ;          (* FORM ONLY — changes the playing order *)
RepeatEnd      = ':|' , [ '*' , Integer ] ;          (* :|*N plays the span N times, default 2;
                                                        not beside endings (LYS1042). N above 2
                                                        prints "N×" over the bar it closes, in
                                                        a form and in the music alike, once a
                                                        score however many parts write it
                                                        (LILYSHARP-OWN: LilyPond prints none) *)

(* THE BAR LINES ARE THE BARS (owner's decision, 2026-10-14). Unlike LilyPond, where '|' is
   only a check and Timing draws the bars, a written bar line ends a bar and nothing else does:
     - a bar with too much in it is still ONE bar — what starts past its end is neither drawn
       nor played (LYS2002, a warning); a note sounding across the end is drawn whole and
       cut in the playback;
     - a span within a quarter of a bar of two or more whole bars, with no bar line inside,
       is a bar line LEFT OUT: an ERROR (LYS2017), drawn and played in bars of the meter with
       every note kept until the bar line is written;
     - a 'time' written after music in a span stands where a bar line was left out: the same
       error (LYS2017), every note kept;
     - a phrase body inlined into the bar is music like any other, held to the written bar it
       plays in (its own bar lines are bar lines);
     - a tuplet's notes add up to the ratio's count of one value ('tuplet 3/2 { c8 d e }', or
       '{ c4 d8 }'), so the group sounds a note value; one that does not — 'tuplet 3/2 { g8 }'
       sounds 1/12 — is WARNED at the bracket (LYS2020; a scan's bracket missing a note), each
       tuplet once, nested ones each on their own (Semantics.MeasureValidator.JudgeTuplet);
     - where no bar line can be written — inside an 'R1*N' or a '%N' — the bars still close
       where the beats fill;
     - between two percent marks in a row the bar line MAY BE LEFT OUT (owner's decision,
       2026-10-18): '% % %' is read as '% | % | %', the written spelling, which is what the
       tools write and the editor's space after a mark types for you (see PercentMark).
   The playback re-syncs every part at every bar line: a short bar is filled with silence.
   One rule, one place: Semantics.WrittenBar (page: MeasureBuilder, playback: MidiExporter).
   (A bar a repeat sign cuts between two passes is one bar: §8.1 "Repeat signs in the music".) *)

(* REPEAT BARLINES are the score's signs, written in a section's music, a chords row or the
   form — the rules are in §8.1 "Repeat signs in the music". In short:
     - ':|' with no '|:' open REPEATS FROM THE END OF THE REPEAT BEFORE IT, or from the
       beginning of the piece. Not an error.
     - '|:' that no ':|' closes IS AN ERROR — where it ends is undefined (LYS4017, decided on
       the LAID-OUT score rather than on the text, since the ':|' may stand in a later
       section or in the form).
     - a '|:' in the music may be closed by a ':|' the form writes. The reverse does not
       hold: a form's '|: … :|' is a bracketed construct that opens and closes in the form.
   A repeat barline belongs to the SCORE, not to one part: it is drawn on every staff and
   PLAYED on every staff, whichever part wrote it. A phrase writes none (LYS1034). *)

(* '!' is the DASHED barline (LilyPond's \bar "!"), and like every other barline it
   CLOSES THE BAR it follows. Write it spaced ('c4 d e f ! g4 …'). Glued to a note
   ('cis!') it is still the dashed barline, but LilyPond spells the FORCED ACCIDENTAL
   that way, so that form is warned about (LYS4009): Lily# has no forced-accidental
   shorthand — use '@courtesy' (parenthesized) or '@editorial' (small, above the head). *)

(* BARE-BARLINE SEMANTICS (music). ONE SENTENCE: a written '|' CLOSES EXACTLY ONE
   MEASURE, and a measure with nothing in it is an empty one. So '|' after music closes
   that bar; a '|' on an empty span closes an EMPTY bar — the one that OPENS a block
   included, which is what makes `{ | | | | }` four bars and `{ | c1 }` two. An empty bar
   holds a slot to keep parts aligned and renders as an empty full-width bar; IT IS NOT
   DIAGNOSED, because the engine fills it with one full-measure SPACER of the meter in
   force — the `s1` (or `s2.`, …) the author would otherwise have had to type — so `| |`
   and `| s1 |` are the same music, on the page and in playback alike. Any zero-duration
   DIRECTIVE written in that span (a 'time' or 'key' change) belongs to the bar and goes
   with it.
   (Owner's decision, 2026-08-28, in two parts. First: the empty bar stopped being built
   with no contents and a duration of ZERO carrying the underfull warning LYS2001 — the
   zero was audible, since a gap written in one part pulled everything after it a whole
   bar early against the others, the engraver walking BARS and the MIDI exporter
   DURATIONS. Then: a leading '|' stopped being an ANCHOR that created nothing. Under
   that older reading `{ | c1 | c1 | }` == `{ c1 | c1 }` and an empty bar had to be
   spelled as the PAIR `| |`; it cost a bar wherever an author fenced a block, measured
   on the author's own books — a lead sheet written four bars to the line came out three
   in the two blocks that opened with '|', and a chord row that fenced its pickup bar
   printed every chord one bar early with none on the last.)
   TYPED BARLINES CLOSE NOTHING. A TYPED barline ('||', '|.') on an empty span DECORATES
   the bar behind it — it retro-types that bar's end and creates nothing (with no bar behind
   it there is nothing to decorate, so it closes its own span like any other written bar:
   `{ || }` is one empty bar).
   ⚠️ A '|:' IS A WRITTEN BAR LINE TOO, and does not decorate: it OPENS the bar in front of
   it, so it makes an empty bar whenever a written bar had closed the span it left behind —
   `c1 | |: d1 :|` is THREE bars where `c1 |: d1 :|` is two (owner's decision 2026-11-14:
   the rule of '|' stays whole; a chords row counts the same way, Semantics.ChordRowBarLines).
   Measured when the signs were form-only: 87 such ghost bars across 72 of the author's 326
   books, almost all spelled `… | break |: …` — so write ONE sign per bar line of the paper.
   A FORM's own '|:' is different: the collector ARMS the boundary the structural barline
   lands on (MeasureBuilder.ArmBoundaryForStructuralBarline), so it confirms a boundary
   instead of opening a bar. And a '|' landing on a boundary
   something else JUST CLOSED merely confirms it: the auto-fill that closes a full bar at
   the meter (which is what keeps a trailing 'c1 |' one bar, not two), a form's own
   '|:' / ':|', and the EXIT of a phrase reference — so 'phrase x { c d e f | }' used as
   'x | x' is two content bars, not two + a gap. ENTERING a phrase body changes nothing,
   so a '|' at the body's head closes an empty bar exactly as one at a section's head
   does; otherwise extracting a section into a phrase would silently lose a bar.
   LYRICS AND CHORD ROWS FOLLOW THE SAME RULE, counting every written bar: '| きら |
   ひかる |' is "bar 1 has no syllables" followed by two sung bars, one bar longer than
   'きら | ひかる'. That is how a verse skips a rest bar the melody opens with. *)

(* '[' followed by an integer opens an ending (InlineVolta, §8.1 — its body is MUSIC, where
   a form's ending NAMES the sections that hold it); any other '[' is the manual beam group. *)
Beam           = '[' | ']' ;
PhraseRef      = PhraseName , { "'" | ',' } ;
                 (* A reference is the BARE NAME — there is no sigil ('$theme' is an
                    unexpected character followed by a reference — LYS0018 names it).
                    Three name families are closed on their own terms: drum vocabulary
                    and 'q' are refused as phrase names at the DECLARATION (LYS1030,
                    since a bare reference would read as a drum note and silently turn
                    the staff into a DrumStaff); the clef words (bass, treble, alto,
                    tenor) are reachable bare because 'clef bass' reaches its clef
                    through its own keyword, so the music stream reads them as
                    references; and so are the dynamic words (ppp pp p mp mf ff fff —
                    not f, the note).
                    A movable phrase: it lands in the AMBIENT key at the reference
                    site; trailing marks shift whole octaves (Chorus' / Chorus,).
                    The marks shift in BOTH octave modes: relative moves the running
                    frame, absolute moves the anchor a bare 'c' is measured from, and the
                    two spellings resolve identically (measured over plain / ' / , — same
                    page, same MIDI, same MusicXML, same reported pitches; the LilyPond
                    twin writes '\fixed c''' where the relative one writes
                    '\relative c''', and LilyPond 2.26.0 renders those two byte-identically).
                    ⚠️ Absolute mode DROPPED them until 2026-08-16, in silence in three of
                    the four outputs — only the LilyPond twin said anything, warning that
                    the body was "exported UNSHIFTED". This paragraph and
                    GRAMMAR_FOR_LLM.md both taught the shift the whole time; the
                    implementation and one code comment (MeasureCollector.EnterDefaultFrame,
                    which declared the absence deliberate) disagreed with them, and no book
                    in the tree writes the spelling, so nothing ever brought the two
                    together.
                    ⚠️ There is NO per-reference transposition (user decision
                    2026-08-28): a diatonic interval glued after the marks would ask a
                    reader to hold two non-obvious rules to read one token, and a single
                    SPACE would turn it into a reference followed by a slur. 'transpose'
                    is a part property and chromatic, so a motif quoted a third higher is
                    written out; '3' is not a valid duration, so Melody'(3) stops at two
                    hard errors on the number.
                    A reference is ONE item to the relative chain — the chord rule
                    (a chord hands on its anchor too — "Chord/arpeggio OCTAVES" above):
                    the note that follows is relative to the phrase's ANCHOR (its
                    first note's bare letter, shifted with the reference's marks),
                    never to its interior, so how the body ends — or is
                    later edited — cannot move the music after a reference. A body
                    evaluates in the
                    default frame; a pitchless body (rests only) hands nothing off. A
                    body that opens with a 'diagram(…)' item anchors on that item's
                    LOWEST note as written — what the item hands on — and the
                    reference's marks do not move it (owner's decision 2026-09-30). *)

### 8.3 Ties, Slurs, Beams

Tie            = '~' ;            (* same pitch across notes/barline: c4~ | c4. A tie binds to
                                     the IMMEDIATELY following note/chord, which must repeat the
                                     tied pitch — a different pitch or a rest there ties nothing
                                     and warns (LYS4007); different pitches connect with a slur.
                                     After a chord it ties every note the next item repeats:
                                     <c f d>8.~ <c f d>16. Written on a MEMBER inside the brackets it
                                     ties that note alone, and the others sound again:
                                     <c f d~>8. <c f d>16 (OMR request 16, 2026-11-01; LilyPond's
                                     chord_body). A chord takes its ties on its members
                                     or on the whole chord, not both. *)
Slur           = '(' | ')' ;      (* over notes OR chords: c4( d e) , <c e>4( <d f>) . A slur mark
                                     goes AFTER the note it belongs to, so a '(' written before any
                                     note belongs to none. Marks pair innermost-first and do not
                                     carry into another voice; one that pairs with nothing draws no
                                     slur and warns (LYS4010). *)
Beam           = '[' | ']' ;      (* manual; beaming is automatic otherwise. One beam is open at a
                                     time, as in LilyPond: a '[' while one is open is dropped and the
                                     next ']' ends the open beam ('c8[ d[ e] f]' beams c to e); a
                                     bracket that pairs with nothing, or a nested '[', warns (LYS4016) *)

(* SECTION CARRY RULE (owner's decisions 2026-09-28; the '@' spans 2026-09-29): a slur, phrasing
   slur, tie or hairpin — and a text spanner ('@rit' … '@!rit'), an ottava, a pedal and a trill
   span — still open when a section ends is carried into the section the FORM plays next — per
   form, per part, per play — and must end there. Carried and not ended in that next section, a
   close at a section's start with nothing carried in, or carried into a section the part does
   not play: warning (LYS4023). Any of them but a tie carried over a repeat sign, into or out of
   a volta ending, or over a jump mark: error (LYS4023). The span is not drawn (a hairpin, a text
   spanner, an ottava, a pedal and a trill span are cut at their own section's end — the notes
   under a cut ottava are written at pitch from there). A TIE may cross all of those: it is carried to the first
   note of every section PLAYED after its own (the MIDI's order — the body at each pass, that
   pass's ending), each of which must repeat the tied pitch (else LYS4007); an arc where that
   section is also printed next, else a hanging tie on the tied note and an automatic repeat tie
   on the target. A beam and every other span never cross a section boundary; the running state
   (frame, value, meter, key, clef, overrides) still resets there.
   ONE edge of a repeat is an ordinary boundary (owner's decision 2026-11-14): out of its LAST
   ending, when that ending plays on the last pass only, into the section after the repeat
   ('|: A [1. B] :| [2. C] D') — D follows C every time C is played, so a slur, a phrasing slur
   or a hairpin open at C's end is carried into D as over any boundary. *)

### 8.4 Annotations (@name, glued to an item with a place in time)

Annotation     = '@' , [ '!' ] , AnnotationName , [ '(' , Arg , { ( ' ' | ',' ) , Arg } , ')' ] , [ Placement ] ;
Placement      = '.up' | '.down' ;   (* force above / below; default is automatic *)

(* WHERE '@' GOES (owner's decision 2026-10-11): an annotation is GLUED to an item with a
   place in time — a note, a rest, a chord or a '<< >>' group, and a chords row's symbol or
   its no-chord 'r' (which take '@todo' only, LYS1028). Nothing else takes one: not a lyric
   syllable (its text is its own), not a 'key', 'time', 'tempo' or 'clef', not a form's
   section reference. The one exception is a form's volta bracket, '…]@voltaBracket(N)', a
   modifier of the bracket glued to its ']'. '@todo' stays inside this rule: it prints and
   plays nothing, but it points at ONE item, which is what the preview rings and an OMR key
   names; a doubt about a key, a meter or a form is a '//' comment. *)

(* @chord's argument: its Args are WORDS (owner's decisions 2026-09-27 / 28). The symbol's
   parenthesized alteration list is ONE word whatever it holds — '@chord(C7(b9, #11) x32310)'
   is the symbol C7(b9,#11) and one shape (2026-10-23): inside a '(' … ')' neither whitespace
   nor ',' separates, in every '@name(…)' argument (MarkArgument). *)
ChordArgument  = ChordEntry , ShapeWords                         (* the name + its diagram's shapes *)
               | Shape , { Shape }                               (* the name comes from its notes:
                                                                    '@chord(x32010)' prints C over its diagram *)
               | QuotedText ;                                    (* @chord("N.C.") *)
ShapeWords     = { [ TuningName ] , Shape } ;                    (* also a chords row's F(…) *)
Shape          = OneCharShape | DashShape ;                      (* LOW string first; an unnamed
                                                                    Shape goes to the diagram tuning
                                                                    with as many strings as it has
                                                                    characters / items (4 to 8 —
                                                                    any other count warns), a named
                                                                    one to its TuningName and must
                                                                    fit it *)
OneCharShape   = ShapeChar , { ShapeChar } ;                     (* no '-': one character per
                                                                    string — x32010 *)
ShapeChar      = 'x' | 'o' | Digit ;                             (* x muted, o / 0 open *)
DashShape      = Segment , '-' , Segment , { '-' , Segment } ;
                                                                 (* for frets 10-15: a '-' each
                                                                    side of a two-digit fret —
                                                                    8xx88-11, xx-10-12-13-11,
                                                                    8-10-10-888 — or between every
                                                                    item, x-x-10-12-13-11 (2026-09-28) *)
Segment        = TwoDigitFret | OneCharShape ;                   (* EXACTLY two digits: ONE fret;
                                                                    else one character per string *)
TwoDigitFret   = Digit , Digit ;                                 (* 10-15 *)
(* A written shape holding '-' is a DashShape, read by SEGMENTS (the word split on '-'); one
   without is a OneCharShape. A segment of exactly two digits is always one
   fret, so frets 10, 9, 9 are '10-9-9' — a '99' segment is fret 99 and '00'-'09' no fret: both
   warn LYS1038 naming the split ('10-9-9'). The item count is the string count ('8xx88-11' is
   six). Lower case only ('X', 'O' warn with the case fix); a leading, trailing or doubled '-'
   and a fret above 15 warn LYS1038 naming the fix. Inside '@chord(…)' / '@diagram(…)' and a
   row's F(…) the tokens of 'x-x-10' are GLUED, so they are one word — never a negative number
   or an articulation; a space still separates words. The chord symbol's own '-' (Cm7-5) comes
   before the '(' and is the symbol's. A WRITER (the editor's step, the hover) spells one
   character per string when every fret is 9 or less, else the compact form: single characters
   run together, a '-' each side of every two-digit fret, and two lone single digits between
   dashes separated ('10-9-9', never '10-99'). *)
(* A word after the symbol is a Shape, never a voicing index or a mute word:
   '@chord(C 7)' is C with a one-character Shape — LYS1038, the name still draws. A diagram
   draws only where a Shape is written or the file's 'chordShapes { }' lists the chord (or,
   under 'chordDiagrams all', for every name); which of them applies is the tuning of the
   part's fretted instrument, else the one 'layout { chordTuning … }' names (§2.6
   LayoutEntry), else the guitar; 'chordDiagrams none' draws none. *)
(* A value-bearing annotation puts its argument(s) in parentheses (space- or
   comma-separated); '.' is reserved for the .up / .down placement suffix. *)
(* '@!X' is the TERMINATOR: it ends what '@X' opened, and it reports the SAME name, so the
   vocabulary and the "did you mean" list stay ONE list. Only families that HAVE an end
   accept it — today the text spanner (@!rit, @!accel, @!rall, @!textSpan); any other name
   written with '!' is reported rather than dropped. A span nobody ends draws NOTHING
   (LYS4018) — LilyPond's own answer, not a shortening. *)

(* The '@' prefix is the ONLY annotation prefix; '\name' is rejected (backslash is
   tablature-only). AnnotationName is resolved from text — it is NOT a reserved keyword,
   so names like 'tr' remain usable as identifiers. It is CASE-SENSITIVE, one spelling
   per name as listed below: '@hammeron' is unknown (LYS1008 names '@hammerOn') and draws
   nothing. A name of several words is camelCase WHATEVER LilyPond spells it — '@upBow',
   '@shortFermata', '@reverseTurn' for LilyPond's \upbow, \shortfermata, \reverseturn
   (owner's decision 2026-09-27: one rule a reader can apply without knowing LilyPond);
   a one-word name is lowercase ('@staccato', '@pralltriller' — a German word, not
   prall + triller). Categories: *)

(* - Articulations: @staccato @staccatissimo @accent @tenuto @marcato @fermata @portato  (.up/.down ok)
   - Strings:       @upBow @downBow @flageolet  (always above)
                    (* @harmonic on a note or a whole chord is @flageolet, the small circle.
                       On a MEMBER of a chord it is that head [owner-approved 2026-11-13,
                       grammar evaluation 3]: <c f@harmonic>4 is an artificial harmonic, the
                       touched note drawn with the open diamond at every duration, undotted,
                       with no circle - LilyPond harmonic on a chord member. MIDI sounds one
                       pitch for the pair where the diamond is a perfect fourth above the
                       stopped note (two octaves above it), a perfect fifth (an octave and a
                       fifth) or a major third (two octaves and a third), and the two written
                       notes otherwise - LILYSHARP-OWN. MusicXML: notehead diamond and a
                       harmonic element, artificial, touching-pitch on the touched note and
                       base-pitch on the stopped one. On a tab the touched fret stands in
                       angle brackets. *)
   - Ornaments:     @trill @mordent @prall @turn @reverseTurn
                    (* an ACCIDENTAL on the ornament, in parentheses glued to the name:
                       c2@trill(sharp) , @turn(flat) , @mordent(natural) — also @prall
                       @reverseTurn @pralltriller [owner decision 2026-11-12]. The small
                       accidental is drawn above the ornament sign, in its script column,
                       and says how the auxiliary note is inflected. The three words are
                       sharp , flat , natural — any other word is LYS1008 and the mark is
                       ignored. Only a WORD against the parenthesis is the argument:
                       c2@trill( d e) and c2@trill(d e) are a trill and a slur, as before.
                       Ornaments are not played, so the sound is unchanged. MusicXML: the
                       ornament and its accidental-mark, both ways. LilyPond: the ornament
                       with a small accidental markup over it. LILYSHARP-OWN placement. *)
   - Dynamics:      @ppppp @pppp @ppp @pp @p @mp @mf @f @ff @fff @ffff @fffff @sfz @sffz @sf @fp @sfp @rf @rfz @fz   (the whole list — SyntaxFacts.DynamicTextLevels; default below, above over a lyrics row directly under the staff; @f.up / @f.down forces side; @p.subito prints "sub. p", plays p - @p(editorial) prints the level in parentheses, plays p, and takes a side after it as @p(editorial).up - a hairpin or @niente takes no (editorial): LYS4076)
   - Hairpins:      @cresc @decresc @dim  (start note → next dynamic, or to @!cresc / @!decresc /
                 @!dim on a later note — LilyPond's \! — which ends whichever is open; written after
                 the start on ONE note, @cresc@!cresc, it spans that note's length; a hairpin is its VOICE's — in a staff of two voices it ends at its own voice's next dynamic, hairpin or stop, at the staff's next only when its voice writes none, and on a condensedStaff, whose parts share one copy of a level, always at the staff's next; the staff's side as a level's; @cresc.up / @cresc.down gives its line the side,
                 and the marks after it on that line that write none follow, as LilyPond's do;
                 played: each note is struck at the level the hairpin has reached — from its first
                 note to the next level when that lies its way, else two dynamics on, which then
                 stands; every voice of the part follows it, and both hands of a grandStaff)
   - Niente:        @niente  (a hairpin's thin end on it is a circle: @decresc … @niente,
                    @niente@cresc; alone the italic word; at the thick end LYS4029)
   - Stem:          @stemUp @stemDown      (a beam's shared direction wins)
   - Column:        @shiftOff              (in 'voice { } { }', this note's column keeps its voice
                    group's first slot instead of standing aside by its voice number; a third
                    voice's head can stand under the voice above. The twin writes \once \shiftOff)
   - Accidental:    @courtesy (cautionary) @editorial (musica ficta)
   - Arpeggio:      <c e g>4@arpeggio , <c e g>4@arpeggio(bracket) , <c e g>4@arpeggio(cross) ,
                    <c e g>4@arpeggio(up) , <c e g>4@arpeggio(down)
                    (* (bracket) is the chord NOT rolled, a straight bracket. (cross) is ONE
                       line across both staves of a grandStaff [owner decision 2026-11-12]:
                       written on the UPPER staff chord or single note, it runs down through
                       every note or chord that begins at the same moment on the staff directly
                       below it in the same grandStaff. The lower staff writes nothing. The two
                       words combine, spaced, in either order: @arpeggio(cross bracket) is one
                       bracket across both staves. With nothing to run down to - the part is in
                       no grandStaff, it is the lowest staff, or the staff below begins nothing
                       at that moment (a rest, a held note, another rhythm) - the arpeggio is
                       drawn on its own chord and LYS4064 says which. (up) and (down) are the
                       wavy line ending in an arrow head, at its top or at its bottom [owner
                       approved 2026-11-13, grammar evaluation 3] - LilyPond arpeggioArrowUp and
                       arpeggioArrowDown: @arpeggio(up) , @arpeggio(down) , and with cross
                       @arpeggio(cross up) , @arpeggio(cross down). A bracket takes no
                       direction. Any other word, one word twice, both directions, or a
                       direction on a bracket is LYS1008 and the mark is ignored. Not played as a roll
                       (no arpeggio is). LilyPond: connectArpeggios or connectChordBrackets
                       set once at the chord, and the arpeggio written on both staves.
                       MusicXML: arpeggiate on the notes of both staves with one number.
                       An arrow is the Arpeggio grob arpeggio-direction set once for the chord
                       - in the GrandStaff for a connected line - and direction=up or down on
                       every arpeggiate of the line. *)
   - Glissando:     c4@glissando d
                    (* c4@slide d is the same line, a guitarist's name for it; MusicXML writes
                       <slide> for it. *)
   - Dashed curve:  c4@slur(dashed)( d e) , c2@tie(dashed)~ c2
                    (* BowLine = '@slur' '(' Line ')' | '@tie' '(' Line ')'
                       Line    = 'dashed' | 'dotted'
                       On the note where the slur begins, or whose tie it is - after a chord, all
                       its ties. One annotation is one curve, drawn as the dash-definition of
                       slurDashed and slurDotted cuts it. Another word is LYS4074. With no slur
                       or tie beginning on that note - a rest, one note inside a chord - it is
                       an error (LYS4075). The word must stand against the parenthesis: after
                       these two names any other parenthesis opens the slur itself. *)
   - Dashed phrasing slur:  c4@phrasingSlur(dashed) d e f@!phrasingSlur
                    (* PhrasingLine = '@phrasingSlur' '(' Line ')' [ '.up' | '.down' ]
                       The opening mark of a phrasing slur with the Line of a dashed curve. The
                       closing mark is unchanged and the bare opening mark is solid. The curve is
                       cut as a dashed slur is, on both sides of a line break, and the slurs
                       inside it stay solid. Another word is LYS4074 and the curve is drawn
                       solid. The word must stand against the parenthesis: any other parenthesis
                       after the name opens a slur on the same note. LilyPond: phrasingSlurDashed
                       or phrasingSlurDotted set once before the note. MusicXML: line-type on
                       the slur numbered 2. *)
   - Figured bass:  c4@figuredBass(6) , d4@figuredBass(6 4)
                    (* FigureGroup = { Figure } ;  top to bottom, spaces between
                       Figure      = Digit [ 's' | 'f' | 'n' ]   — 6 , 6 s = 6 sharp, 4 f, 7 n
                                   | '#' Digit                   — #6 = 6 s
                                   | '#'                         — no digit after it: a sharp
                                                                   alone, the raised third, at
                                                                   any row: # , 7 # , 7 5 #
                                   | '_' ;                       — held from the note before
                       Digit = '0'..'9' ('0' an empty row). Anything else (b7, 6+, 6-, 6/, 7!,
                       a bare s/f/n, a word) makes the whole group unknown: LYS1008, which
                       lists this vocabulary, and the group is ignored.
                       A change of figure over ONE held note is a comma between groups:
                       FigureArgument = FigureGroup { ',' FigureGroup }  — a2@figuredBass(4, 3)
                       The comma divides the length of the note into equal parts, one group each
                       (4 on the first half, 3 on the second - three groups are thirds), and
                       a later group stands at its moment inside the note, on a column of its
                       own. An empty part ( 4, ) is unknown (LYS1008) and on a grace note the
                       comma form is an error (LYS1068). ONE annotation a note: a second
                       @figuredBass on the same note is an error (LYS1067) that names the
                       comma form. *)
   - Chord diagram: c4@diagram(x32010) , c4@diagram(x32010).down
                    (* a guitar fret diagram: a position string, one character per string
                    low -> high — a digit is the fret ('0' or 'o' open), 'x' muted — or the
                    DashShape of §8.4 for frets 10-15 (c4@diagram(xx-10-12-13-11)); 4 to 8
                    strings (anything else warns as unknown and is ignored). Above the note
                    whatever the stem; '.down' puts it below. The twin writes
                    \fret-diagram-terse; MusicXML a <frame> inside the <harmony> of an
                    '@chord' on the same note. Sized by 'fonts { diagram … }'. *)
   - Guitar bend:   c4@bend(half) , c4@bend(full) , c4@bend(3)
                    (* a bend-up arrow labelled in steps: half = 1 semitone, full = 2, N =
                    1..12 semitones. Silent in MIDI. The twin drops it with a warning,
                    MusicXML writes bend and bend-alter. *)
   - Bend release:  a4@bend(full)@release , a4@bend(full) a4@release
                    (* owner-approved 2026-11-13. On the bent note: up and back within the
                    note, the arrow up then an arrow down. On the note after a bent note of
                    the same voice: the arrow down to that note. With no bend on its own note
                    or the note before it is an error, LYS4067. MusicXML: a bend with a
                    release element. *)
   - Natural harmonic:  e4@harmonic(12)
                    (* owner-approved 2026-11-13, grammar evaluation 3. A natural harmonic at a
                    fret, on a fretted part. The note written is the OPEN STRING it is played
                    on, the argument the fret touched: 12 , 7 , 19 , 5 , 24 , 4 , 9 , 16 or 3,
                    an integer. The staff shows what it sounds under the harmonic head (open
                    down to the half note, filled from the quarter): 12 an octave above the
                    open string, 7 and 19 an octave and a fifth, 5 and 24 two octaves, 4 9 and
                    16 two octaves and a major third, 3 two octaves and a fifth. The tab shows
                    the fret in angle brackets on that string, and MIDI plays the sounding
                    pitch. The relative frame goes on from the note written. Only a NUMBER
                    glued against the parenthesis, with its closing one glued after it, is the
                    fret: e4@harmonic(d c) is the circle and a slur, as before. Errors: an
                    argument that is no such fret LYS4070, a part that is not fretted LYS4071,
                    a chord or a chord member LYS4072, a note that is not an open string of the
                    part tuning LYS4073 (under a file capo the open strings are the capo ones,
                    written as they sound). LilyPond: harmonicByFret round the open string
                    note, with its string. MusicXML: the sounding pitch, notehead diamond, a
                    harmonic element natural with sounding-pitch, and string and fret on the
                    tab staff. *)
   - Playing techniques:  c4@pizz d e f@arco , c1@conSord … c1@senzaSord ,
                    @colLegno @sulPont @sulTasto @flautando @flz … @ordinario ,
                    c4@tech("Leg Agile") … c4@!tech
                    (* owner's decision 2026-12-01 (option C; Semantics.PlayingTechniques).
                    Each word prints its text above the staff, as @text("pizz.").up does
                    (pizz., arco, col legno, sul pont., sul tasto, flautando, con sord.,
                    senza sord., flz., ord.; .down puts it below), in the page, LilyPond and
                    MusicXML alike, and holds from its note until another of its line or the
                    word that ends it: @arco ends pizz., col legno, sul pont., sul tasto and
                    flautando; @ordinario those and flz.; @senzaSord the mute. A technique a
                    library names and these words do not is @tech("…"): it prints nothing
                    and holds until another @tech or @!tech. An expression map (§2.8) plays
                    them all. *)
   - Guitar lines:  e8@palmMute e e e@!palmMute , e8@letRing b e g@!letRing ,
                    b8@barre(7) fis b d@!barre , b8@barre(7 half) … @!barre
                    (* owner-approved 2026-11-13. Text spanners of their own, each closed by
                    its own name on the LAST note it covers, each ending in a hook: P.M.,
                    let ring, and C with the fret 1..24 as a Roman numeral (CVII, with half
                    a leading one-half sign). They run under one another and beside @rit.
                    A barre with no end is its label on its one note. Malformed barre:
                    LYS4065. MIDI: a palm mute halves each note, a let ring holds each note
                    to the end of the run. Above the staff, and above a tab standing alone. *)
   - Vibrato:       c4@vibrato
                    (* on a fretted instrument's part the wavy line over the note, on staff
                    and tab, sound unchanged, no numbers (LYS4066). On any other part the
                    singer's mark, @vibrato(depth, rate), heard and not drawn. *)
   - Tab letters:   @hammerOn (H) , @pullOff (P) , @tap (T)
                    (* small italic letters opposite the stem (.up/.down force), drawn on
                    a tab staff too; the twin writes a text script -\markup { \italic "H" },
                    MusicXML <hammer-on> / <pull-off> (from the previous note) and <tap/>. *)
   - Chord name:    c4@chord(C) , d4@chord(Dm)   (* the SYMBOL as it prints — the same
                    ChordEntry format as a chords row: Am7, G7, F#m, Bb7/D, and every
                    printed spelling of a quality (CΔ7, Cø7, C°7, C-7, CM7, C7(b9, #11),
                    B♭7 — SpelledQuality / AlterationList in the chords section). A
                    lowercase ':' entry ('@chord(a:m)') is NOT a chord name — LYS1008 warns
                    and the symbol is not engraved. A bare '@chord' derives it from the notes.
                    The words after the symbol are the shapes of its chord DIAGRAM
                    (ChordArgument above): c4@chord(Cm7 x3x546) ,
                    c4@chord(F guitar 133211 ukulele 2010). Only a written shape (or a chord
                    the file's 'chordShapes { }' lists) draws a diagram under the name, on the
                    part's fretted instrument, else the layout's 'chordTuning', else the
                    guitar (SYNTAX_REFERENCE *Chord Diagrams*); a name alone draws none, save
                    under 'chordDiagrams all' (the usual shape — a bare '@chord' by the name
                    it derives).
                    ⚠️ Words are NOT concatenated: '@chord(C 7)' is C with
                    a one-character shape (LYS1038), not C7. *)
   - Fingering:     <c@finger(1) e@finger(3)>4
   - Rehearsal mark: c4@mark("A")   (label is a quoted string)
   - Free text:      c4@text("dolce") , c4@text("pizz.").up   (italic; below by default)
   - Left to check:  c4@todo , c4@todo("F# or F natural?") , c4@todo(o12) , c4@todo(o12 "memo")
                     (* on a note, rest or chord. Draws nothing and plays nothing: the
                     compiler reports it (LYS4026 "TODO: memo"; 'lysc check --todo-as-error'
                     makes it an error, '--no-todo' drops it), the preview draws the head red,
                     and resolving it is deleting it. A QUOTED argument is the memo, a BARE one
                     the key — a letter, then letters, digits, '_' and '-' — which a tool's
                     side file links the mark by (an OMR reader's x.omr.json); the SVG carries
                     it as data-todo on the head. Other arguments: LYS4027; a key twice in a
                     file: LYS4028. *)
   - Half ties:     c4@laissezVibrer (l.v. into silence) , c4@repeatTie (from a repeat)
   - Effects:       @dead (x notehead; '@notehead(cross)' is the same head — '@cross' is NOT:
                    it moves the note to the OTHER staff of a grand staff, and on a single
                    staff does nothing and warns, LYS4031, naming these two) , @parenthesize (the head in
                    parentheses, a ghost note; on a chord one pair round it, on a member
                    its own; LilyPond's \parenthesize — the parentheses take no room) ,
                    @fall @doit (jazz bends; on a chord ONE curve off its top head —
                    a section's fall-off — where LilyPond draws none) , @scoop @plop (the
                    curves INTO the note from the left, rising from below / falling from
                    above; LILYSHARP-OWN — LilyPond has neither, its twin drops them with a
                    warning; MusicXML writes all four; any of the four, or a @bend(…),
                    on a rest is LYS4079 and draws nothing; a SINGER sings the four, and a
                    @glissando / @slide to the next sung note, as a bend — Cantoria's request
                    2, a trial a DiffSinger voice sings: Midi.SungVoices.Bend, the score's
                    "bend"; an instrument plays plain) , @breath @caesura
                    (* a CUE is not an annotation — it is a region, 'cue { … }', below *)
   - A chord member struck and let go: <c e g@struck>2   [owner decision 2026-11-19, Calamo request 31]
                     (* one member of a <…> chord, struck with the chord while the rest is held —
                        the small black head old piano prints hang on a chord's stem (Kücken
                        Op.47-3 bar 70: 'repeat tremolo 24 { <gis cis' gis'@struck>64 gis'64 }',
                        the gis' struck once at the ffp). THE PAGE: that member's head is a
                        quarter's black one at the cue size ('layout { cueSize }', -4), on the
                        chord's stem with its stem-side edge where a full head's would be; it
                        takes no dot; its accidental is full size; its ledger is its own head's.
                        THE SOUND: it begins with the chord and lasts a quarter, or the chord's
                        length where that is shorter; in a 'repeat tremolo' it sounds at the
                        first stroke only; nothing ties into it or on from it. Written anywhere
                        else — a single note, a whole chord, a member of '<< >>', every member of
                        its chord — there is nothing held under it: LYS4084, and the note is
                        drawn and played as written. A tie that reaches it ('<c e g@struck>2~',
                        '<c e g@struck~>') is drawn, as LilyPond draws it, but does not sound:
                        LYS4086 (a warning; tie the held members, '<c~ e~ g@struck>'). The
                        chord's '@arpeggio' (and '@arpeggio(bracket)', its MusicXML ends too)
                        covers the held members only — it is outside the roll (Calamo request
                        32; LilyPond's plain \arpeggio reaches the small head, the twin sets
                        Arpeggio.positions). Read by Music.StruckNotes.
                        LILYSHARP-OWN in the sound. The twin writes the picture, three tweaks
                        of that head ('\tweak font-size #-4 \tweak duration-log #2 \tweak
                        Dots.stencil ##f'), and LilyPond's own MIDI holds the note as long as
                        the chord; MusicXML writes a sounding note of the cue size after the
                        held ones ('<type size="cue">quarter</type>', its <duration> the time
                        it sounds, never a <cue/>). It is NOT a cue: 'cue { }' is another
                        instrument's notes, silent, with stems of their own. *)
   - Feathered beam: c16@feather(right) … (accel) / @feather(left) (rit)
                     (* sixteenths or shorter: one beam cannot fan; drawn only *)
   - A mark over a RUN of notes: c8@staccato d e f@!staccato   [owner decision 2026-11-12]
                     (* @staccato @staccatissimo @tenuto @accent @marcato, each ended by
                        @!NAME written on the LAST note of the run: every note and chord
                        from the opening one to that one, both included, carries the mark,
                        drawn and played on each exactly as if each had been written @NAME
                        (a forced side, @staccato.up, is the whole run too). With no @!NAME
                        after it a mark is one note, as it always was. The end closes the
                        NEAREST @NAME before it in its own music — one part in one section,
                        one phrase, one branch of voice { } { } — so a run opens and closes
                        in the section it opens in, and an @!NAME with no @NAME before it
                        there is an error (LYS4018). Rests in the run carry nothing. Grace
                        notes, another voice, and the notes of a phrase CALLED inside the
                        run are not covered (the call is warned of, LYS4018). Read on the
                        syntax by Semantics.ArticulationRuns. LilyPond has no such span:
                        its twin, and MusicXML, write the mark on each note. *)
   - A head style over a RUN of notes: c8@notehead(cross) d e f@!notehead   [owner decision 2026-11-15]
                     (* the same run, opened by an @notehead(STYLE) naming a style Lily# draws
                        and ended by a bare @!notehead (an end takes no argument): every note
                        and chord from the opening one to that one has the head, on the page,
                        in the .ly (\once \override NoteHead.style on each) and in MusicXML
                        (<notehead> on each), exactly as if each had been written
                        @notehead(STYLE). The rules are the run of marks' — the nearest opening
                        in its own music, LYS4018 for an end with none, rests / grace notes /
                        another voice / a called phrase not covered. A note's own @notehead(…)
                        inside the run wins, as does @dead; a note in two runs takes the inner
                        one's. A run of marks and a run of a head are told apart by name, so
                        they nest and cross freely. The sound is not changed. LILYSHARP-OWN. *)
   - Spanners:       @textSpan("poco rit.") … @!textSpan   [sugar: @rit @accel @rall,
                     each ended by @!rit / @!accel / @!rall — an end is REQUIRED]
                     @8va … @!8va, @8vb … @!8vb, @15ma … @!15ma, @15mb … @!15mb
                     [the label the page prints; a span is closed by the name it was
                      opened with, LYS4032 otherwise]
                     (* an end is REQUIRED here too; there is no '@loco' — the end closes
                        the span, and LilyPond has no such command either *)
                     @palmMute … @!palmMute , @letRing … @!letRing , @barre(7) … @!barre
                     [the guitar lines, see "Guitar lines" above]
                     @trillSpan … @!trillSpan ,
                     [an ottava's and a trill's end stands on the LAST note the line
                      covers: c4@8va d e f@!8va moves f too]
                     @sustain … @!sustain , @sostenuto … @!sostenuto ,
                     @unaCorda … @!unaCorda   [@treCorde = @!unaCorda, the printed word]
                     (* a pedal CHANGE is the start again while the pedal is down:
                        c4@sustain … g4@sustain … c4@!sustain — the second releases and
                        re-presses; c4@!sustain@sustain on one note means the same *)
                     (* a pedal mark INSIDE a tremolo's body is one mark, in the sound as on
                        the page, where its note's head stands in the figure: the first
                        note's at the tremolo's start, the second's at its half
                        (owner's decision 2026-11-19). When the tremolo is over: }@!sustain,
                        §8.1 BlockEnd. *)
                     @phrasingSlur … @!phrasingSlur   [LilyPond's \( … \); an end is
                     REQUIRED; one open per voice, ordinary slurs ( ) may sit inside;
                     @phrasingSlur(dashed) or (dotted) opens a dashed or dotted one] *)

(* Example: c4@staccato.up d4@accent@p <e g>4@arpeggio | *)

### 8.5 Tuplets and Grace notes

Tuplet         = 'tuplet' , Integer , '/' , Integer , [ 'bare' ] , MusicBlock ;   (* nesting allowed *)
                 (* The body may hold a 'clef', 'key', 'tempo', 'octave', 'override', 'revert' or
                    'once', each standing at its member's moment, and a phrase reference, a 'cue'
                    or a '<< >>', whose notes it scales like its own. A 'voice { } { }' in the body,
                    written there or in a phrase it names, is an error (LYS1066; owner's decision
                    2026-11-05): write a tuplet inside each voice. A tuplet of the same ratio over
                    the same notes as the one around it is that tuplet, drawn once, as in LilyPond
                    (tuplet-engraver.cc:74-77). A 'time' or 'partial' in the body is an error (LYS1065;
                    owner's decision 2026-11-05): write it before the tuplet, at its bar's start.
                    LilyPond takes \time inside \tuplet; Lily# does not, on purpose. *)
                 (* 'bare' (owner's decision 2026-11-03): drawn with NO NUMBER AND NO BRACKET, as
                    engravers leave them off where the music plainly runs in threes. The durations,
                    the beams and the sound are the same. It is a word of this place alone: a part
                    may be called bare. The twin writes \once \omit TupletNumber \once \omit
                    TupletBracket, MusicXML bracket="no" show-number="none". *)
Grace          = ( 'grace' | 'acciaccatura' | 'appoggiatura' | 'afterGrace' ) , MusicBlock ;
                 (* 'afterGrace' follows its MAIN note — the note, chord or rest written just
                    before it, past any tie/slur/beam mark — and its run takes that note's last
                    quarter (LilyPond afterGraceFraction 3/4); anywhere else it is not engraved
                    (LYS4020). *)
                 (* THE BLOCK IS FULL AND THE ENGRAVING IS NARROW. The body parses as any
                    music block, but only a BARE NOTE is engraved, and of it only the pitch
                    and the duration VALUE. A chord, a rest, a tuplet, a phrase reference,
                    a dot, a manual beam mark and every note-anchored annotation are
                    dropped and reported (LYS4020) — a body with no bare note in it draws
                    no grace at all. The two annotations that DO come through are the ones
                    that want no column: '@mark("A")' (its grob is the Score's) and the
                    string number '\N' (it is the tab resolver's input, not a grob).
                    A SLUR mark '(' ')' is not dropped: it is an ordinary slur wherever it
                    stands in grace time — inside the body, out to the main note, or in
                    from a main note — DOWN when it starts in the body unless the voice
                    fixes the side (session 725). A TIE mark '~' is not dropped either: it
                    ties a grace note to the very next note, the next grace note or the
                    main note — 'grace { g16~ } g4' (session 916). The stem-side SCRIPTS
                    '@staccato' '@staccatissimo' '@accent' '@marcato' '@tenuto' '@portato'
                    are drawn on a grace note too, at the grace size, and so are the fermatas
                    and the ornaments (and, session 923, the bowing marks '@upBow'
                    '@downBow', '@flageolet' '@stopped' '@snapPizz'), a dynamic level and
                    an '@text' at full size
                    (session 916), and a fingering '@finger(N)' at the grace's -8
                    (session 917), and a hairpin start '@cresc' '@decresc' '@dim', the
                    wedge opening at the grace note (session 918), and an '@arpeggio' on
                    a grace chord at full size (session 919), and a glissando from or into
                    a grace note, bound at the grace head (session 920), and a text
                    spanner's start or end '@rit' '@!rit' (session 921), and a pedal's
                    engage or release '@sustain' '@!sustain' (and the sostenuto and una
                    corda), bound and supported by the grace column (session 922), and a
                    trill spanner's '@trillSpan' '@!trillSpan' (session 924), and an
                    ottava's '@8va' '@!8va' (session 925: a stop on a grace ends the
                    span before it), and a phrasing slur's '@phrasingSlur'
                    '@!phrasingSlur' (session 926), and a '@courtesy' accidental in
                    parentheses (session 927), and an '@editorial' accidental above
                     the grace head (session 928), and a half-tie's '@laissezVibrer'
                     '@repeatTie' off the grace head (session 930), and the head's
                     '@dead' / '@notehead(x)' cross and '@parenthesize' (session 931), and
                     the head's other '@notehead(…)' styles (session 932), and a
                     '@stemUp' / '@stemDown' on a grace note or chord, which turns that
                     stem (session 933; a beam over stems that disagree is a knee,
                     session 935), and a '@breath' /
                     '@caesura' on the body's LAST note or chord, a column of its own
                     between the run and the main note (session 934; on an inner grace
                     or an afterGrace it is reported). '@cross' on EVERY note of the body
                     moves the run to the neighbouring staff whole, read under that
                     staff's clef (session 1122, as LilyPond's \change Staff inside
                     \grace); on only some of them it is reported (LYS4020) and the run
                     stays. Nothing else is known to be reported (session 968 counted;
                     '@diagram(…)' and '@pluck(…)' are drawn). *)
Repeat         = 'repeat' , 'tremolo' , Integer , MusicBlock ;
                 (* a tremolo: the note, or the two notes, alternated Integer times.
                    Volta repeats use the repeat bar lines |: … :|, NOT a 'repeat' keyword;
                    a percent repeat is the PercentMark below. Any other word after 'repeat'
                    is an unknown repeat type (an error at the word). *)
PercentMark    = '%' , [ Integer ] ;                 (* no space: '%2' *)
                 (* ONE REPETITION of the N bars written just before it ('%' is '%1'), and
                    it occupies those N bars (docs/percent-repeat-design.md):
                      c4 d e f | % | % | % |      the bar four times
                      a2 b | c' d' | %2 | %2 |    the two bars three times
                    A mark is the only thing in its bar — written between two bar lines
                    (the closing one may be the music's end; a 'break' may stand beside
                    it). Marks in a row repeat the SAME bars; a mark of another length
                    right after them is an error, since the bars a mark repeats are
                    WRITTEN bars. The bar line BETWEEN two marks in a row may be left
                    out (owner's decision, 2026-10-18): 'c4 d e f | % % % |' reads as
                    'c4 d e f | % | % | % |' — only between two marks with nothing but
                    space between them ('% break %' and 'c4 % %' are LYS1048 as before).
                    The written spelling is the canonical one: it is what the quick fix
                    and the page write, and the editor types the '| ' after
                    a mark by itself. The parser puts the bar line left out into the tree
                    where it is read, a '|' of no width (BarlineSyntax.IsLeftOut), so every
                    reader sees the bars as written and no position moves. "The bars before it" are counted back over the bar lines
                    of the same music (a block, a part cell, a section's music, an
                    ending); the directives at the head of the first of them ('break',
                    'key', 'time', 'clef' …) are written before the bars, not repeated.
                    A mark that cannot be read so is LYS1048; bars that are not whole bars
                    of the meter (a pickup, a short bar) are LYS1049. The parser groups a
                    run of marks with its bars (PercentRepeatSyntax: the bars, the bar line
                    closing them, the marks and the bar lines between them — the source's
                    own nodes, so every position stands).
                    WHICH SIGN a mark prints is the BODY'S LENGTH, and LilyPond decides it
                    once (percent-repeat-iterator.cc's next_element). There are TWO tests
                    and one else — no more:
                      '%'           -> the single % in the repeated measure
                      '%2'          -> ONE double-% on the bar line between the pair,
                                       so 'r1 | r1 | %2 | %2 | %2' is three double
                                       signs, not six single ones
                      '%3' and up   -> ONE repeat slash where the repetition starts, and
                                       the rest of that repetition's measures are BLANK.
                                       'c1 | c1 | c1 | %3' is three written measures, one
                                       slash, and two empty bars.
                    How many slashes that last sign carries comes from the body's WRITTEN
                    durations (calc-repeat-slash-count): all equal gives a plain slash,
                    unequal gives the double slash. A body shorter than a bar — LilyPond's
                    beat repeat — is a BeatRepeat, below.
                    A SIGN IS ITS STAFF'S BAR: the page draws it at the bar's middle and
                    nothing else of the staff there. So a mark beside music of the same
                    staff's own in that bar is drawn WRITTEN OUT — the bars it repeats, as
                    notes — and the sign is kept for the bars every one of them marks: one
                    part of a 'condensedStaff' / 'combinedStaff' beside another's notes
                    (2026-11-13), and one voice of 'voice { } { }' beside another's
                    (2026-11-28: 'voice { c''1 | % | } { c'2 d'2 | e'1 | }' draws c'' again
                    over the e'). A mark in the body of a phrase the voice plays is the
                    voice's mark there: written out at that reference, and still a sign
                    wherever the phrase is played with no other music beside it. The sound
                    is the same either way; the MusicXML writes the sign under the same
                    rule. *)
BeatRepeat     = MusicBlock , PercentMark , { PercentMark } ;      (* each mark a plain '%' *)
                 (* A FIGURE SHORTER THAN A BAR, repeated inside the bar (owner's decision
                    2026-11-19; docs/percent-repeat-design.md §5): the figure in braces, then
                    one '%' a repetition —
                      c4 { d8 e } % %                the figure three times: one bar of 4/4
                      fis16 { <fis b>64 dis' <fis b> dis' } % % %   …a sixteenth, four times
                    The braces say what is repeated; a figure written out before them is
                    ordinary music ('d8 e { d8 e } % %'). Each mark is as long as the
                    figure, sounds it again from the frame the figure opened in, and prints
                    LilyPond's beat slash: as many slashes as the figure's notes have beams
                    when they are of one value, the double slash with dots when they are not
                    (calc-repeat-slash-count). The figure and its marks stand in ONE bar — they
                    count toward it like notes, and a bar they overfill is told as any other
                    (LYS2002). Bars are repeated by '| % |', not by this.
                    Only a plain '%' joins a figure: '%2' counts bars (LYS1048 says so).
                    Braces no mark follows are a parse error (LYS1074), read as their music
                    once. A note written right before the figure stays a note ('c4 { … } %'),
                    where 'a1 { … }' with no mark after it is a name that reads as music
                    (LYS0045).
                    The twin writes \repeat percent N { … } (N = marks + 1); MusicXML and MIDI
                    carry the notes of every repetition. *)
Cue            = 'cue' , [ ClefName ] , MusicBlock ;
                 (* Small cue notes. A cue is a REGION, not a note annotation — it maps
                    onto LilyPond's CueVoice context, whose size is a context property,
                    so there is no '@cue': write 'c4 d cue { e4 f } g4 |'.
                    The optional ClefName is the clef the QUOTED instrument reads in —
                    LilyPond's \cueClef / \cueClefUnset, which the twin emits as a pair.
                    Its notes are written in that clef and the staff's own clef returns
                    after the region. *)
                 (* A cue is SILENT: it shows the player what another instrument plays, and
                    that instrument plays it. Its notes take their time and sound nothing —
                    in the MIDI, the WAV, the preview and a sung voice — its dynamics and
                    pedals change nothing, and MusicXML writes them as cue notes (<cue/>,
                    the cue size). A pitched cue in a drum part leaves the kit a kit. *)
                 (* ⚠️ A slur or tie may not cross the region's edge: a cue is a voice of
                    its own, so LilyPond drops such a span entirely (LYS4012). Close it
                    inside the cue, or keep both ends outside — a slur passing OVER a whole
                    cue is fine. Two cue blocks written side by side are two voices, so a
                    span may not run from one into the next either, both ends being cued. *)

(* Example: c4 d cue { e4 f } g4 | *)

(* Example: c4 d cue bass { e4 f } g4 | *)

Pass           = 'pass' , Integer , { Integer } , [ 'bare' ] , '{' , { MusicItem } , '}' ;
                 (* MUSIC OF SOME PASSES ONLY (docs/eval4-features-design.md §3; 2026-11-22).
                    The notes inside sound on the passes named and are a rest of their length
                    on the others — "2nd time only", "tacet 1st x". A pass is counted as a
                    'verse N' is: the time through the repeat around the region (the form's
                    '|: … :|', the music's '|: … :|', ':|*N', a lone ':|'); outside a repeat
                    the music is played once, on pass 1. A D.S. or D.C. return is the last pass.
                    Not an ending: an ending is SKIPPED (it takes no time on the other passes),
                    a pass region is SILENT (it takes its time on every pass).
                    The page prints the notes once, under an italic text over the first note
                    or rest (the picture of '@text("…").up'): 'pass 2' "2nd time only", 'pass 1'
                    "1st time only", 'pass 1 3' "1st & 3rd time", 'pass 1 2 4' "1st, 2nd & 4th
                    time" (English, owner's decision 2026-11-15). 'bare' prints no text.
                    MIDI, the preview, the WAV and a sung voice drop the notes on the other
                    passes (a word under a dropped note is not sung); the region's dynamics and
                    pedals stand on every pass. MusicXML writes the text as <words> and the
                    passes on each note (time-only="2"); the twin writes the text only
                    ('<>^\markup { \italic "2nd time only" }').
                    'pass' is a word only before a number: a phrase may still be named pass.
                    The region is two marks among the music's items, not a block: a beam, a
                    tie, a slur and a bar line are drawn across its braces as if they were not
                    there, and it may span bar lines. A tie across a brace is not HEARD across it:
                    the note after the brace is struck again (a note of some passes only and one
                    of every pass cannot be one sound).
                    Errors: a pass below 1 or a pass named twice (LYS1075), a region inside
                    another (LYS1076). Warning: a region none of whose notes the music ever plays
                    — 'pass 2' outside a repeat, 'pass 3' in a repeat played twice (LYS1077). *)

(* Example: |: c'4 d' pass 2 { e' f' } :| *)

(* Example: |: c'2 pass 1 3 { d'2 } :|*3 *)

================================================================================
## 9. Override / Revert (engraving properties)
================================================================================

OverrideDecl   = [ 'once' ] , 'override' , Grob , '.' , Property , '=' , OverrideValue
               | 'revert' , Grob , '.' , Property ;
OverrideValue  = Number | '-' Number | Identifier | String ;
Number         = Integer | Decimal ;
                 (* the value form fits the property: a length/position is a number,
                    whole or fractional (LilyPond's own grob values are routinely
                    fractional — padding 0.5, thickness 0.45); a direction/symbol is an
                    identifier (up, red); a colour is a string ("red"). *)

(* The value is carried as a TYPE, not as text: LysValue.Int / Real / Str / Symbol,
   built once where the value is collected. A quoted value is therefore NOT a number —
   `= "10"` is the string "10" and answers nothing to a consumer asking for a double. *)

(* The SYNTAX above accepts any Grob.property, but the consumed vocabulary is four pairs —
   NoteHead.transparent, Stem.transparent, NoteHead.color, Stem.color. Anything else is
   refused (LYS1029, "not supported in this version") rather than silently doing nothing,
   so the examples below are limited to the four; the list grows, and each addition removes
   one error. ALL FOUR TAKE EFFECT — the vocabulary and the engine agree in both
   directions since 2026-08-23: color's live reader gained its rows (it had been refused
   while working, GRAMMAR_AUDIT §4.2), and NoteColumn.force-hshift left the vocabulary
   (its reader sits disabled behind ElementCoordinator's ForceHshiftEnabled = false, so
   the spelling was accepted and then silently ignored — GRAMMAR_AUDIT §4.3; it errs
   honestly until the per-voice implementation lands, and then returns). *)

(* Example:
   override NoteHead.color = red               // named colour, or a "#rrggbb" string
   override Stem.color = "#8000ff"
   c4 d e f |
   revert NoteHead.color
   once override Stem.transparent = true       // applies to the next note only
*)

================================================================================
## 10. Complete Example
================================================================================

```lilysharp
title "Demo"
composer "Jane Doe"
tempo 120
time 4/4
key c major

part melody { clef treble }
phrase riff { c4 d e f | }

section Verse {
  melody { riff | g4@p a( b c') | }
  lyrics words { Sing a song now | one two __ | }   // `two` is held over the slur
}

// A staff-less lead sheet (chords + lyrics, no notes). Its lyric row is its
// own track (no staff above it, no `on`): with no melody, the syllables spread evenly.
section Sheet {
  chords prog  { C Am | }
  lyrics sheetWords { Twin- kle twin- kle | }
}
// The repeated half is its own section, because the repeat is written in the form.
section SheetLoop {
  chords prog  { F G7 | C | }
  lyrics sheetWords { lit- tle | star | }
}

form  { Verse }
form sheet { ~Sheet |: ~SheetLoop :| }

score       { staff melody  lyrics words }
score sheet { form sheet chords prog lyrics sheetWords }
```

MIDI export: `lysc midi demo.lys demo.mid` (no score block needed).

================================================================================
## 11. Error Detection
================================================================================

⚠️ **The two tables below are a SAMPLE, not the set** (recorded 2026-08-21).
`Diagnostic.cs` declares **131 codes**; these twelve rows are the structural ones a reader
meets first and have never been the whole list — so a rule absent here is not a rule the
language lacks. The set itself is `LilySharp.Core/Syntax/Diagnostic.cs`, which carries each
code's reason and the retired numbers.

### Required / structural

| Error              | Description                                              |
|--------------------|----------------------------------------------------------|
| No section         | File must contain at least one `section` block           |
| No score           | File must contain at least one `score` block             |
| Unnamed form       | `form` written without a name (LYS1016) — `form { … }` |
| Duplicate form     | Two `form`s share a name (LYS1017). SEVERAL forms are fine — one score each |
| Inline music       | `{ }` music in a `form` (not allowed — section refs only) |
| Undefined ref      | Section / phrase / part referenced but not defined       |
| Forward reference  | Phrase used before its definition                        |
| Missing fine/segno/coda | `dc al fine` without `fine`, `ds` without `segno`, `to coda` without `coda` |

### Warnings

| Warning            | Description                                               |
|--------------------|-----------------------------------------------------------|
| Unused section     | Section defined but named by no form                      |
| Unused phrase      | Phrase defined but never referenced                       |
| Incomplete measure | Measure duration doesn't match the time signature         |
| Excess lyrics      | More lyric syllables than notes in a bar (extras dropped) |
