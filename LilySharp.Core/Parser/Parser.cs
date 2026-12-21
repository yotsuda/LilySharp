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

using LilySharp.Core.Syntax;
using LilySharp.Core.Syntax.InternalSyntax;

namespace LilySharp.Core.Parser;

/// <summary>
/// Recursive descent parser for LilySharp.
/// </summary>
internal sealed partial class Parser
{
    private readonly List<SyntaxToken> _tokens;
    private readonly DiagnosticBag _diagnostics = new();
    private readonly IncrementalReuseMap? _reuse;
    private int _position;
    private int _textPosition; // Tracks position in source text
    private bool _topLevelMusicReported; // LYS0020 is reported once per file, not per note

    // Inside a strokes part's music (owner's design 2026-11-01: "the first pitch of a strokes
    // section is a slash", so `4 8 8 4 4` needs no '/'): a bare value is a STROKE
    // (ParseStrokeOfBareValue), not a bare duration. Set for a `strokes NAME { … }` body and for
    // a section's cell of a strokes part, whose names StrokesNamesOf reads off the token stream
    // first — a cell may stand above its declaration.
    private bool _strokesBody;
    private readonly HashSet<string> _strokesNames;

    /// <summary>The names every <c>strokes NAME</c> in the stream declares — read before the
    /// parse, so a section's cell under that name parses as strokes wherever the declaration
    /// stands. <see cref="SyntaxTree.ParseIncremental"/> compares the old and new sets: a changed
    /// set reparses every member, since an adopted cell would keep its old reading.</summary>
    internal static HashSet<string> StrokesNamesOf(IReadOnlyList<SyntaxToken> tokens)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        int depth = 0;   // a `strokes NAME` inside braces is a score's item, not a declaration
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            switch (tokens[i].Kind)
            {
                case SyntaxKind.OpenBrace: depth++; break;
                case SyntaxKind.CloseBrace: depth = Math.Max(0, depth - 1); break;
                case SyntaxKind.StrokesKeyword when depth == 0
                    && SyntaxFacts.IsPartNameToken(tokens[i + 1].Kind, tokens[i + 1].Text):
                    names.Add(tokens[i + 1].Text);
                    break;
            }
        }
        return names;
    }

    public Parser(IEnumerable<SyntaxToken> tokens)
        : this(tokens, reuse: null)
    {
    }

    /// <summary>
    /// Creates a parser that may adopt unchanged top-level green nodes from a
    /// previous tree instead of re-parsing them (incremental reparse).
    /// </summary>
    internal Parser(IEnumerable<SyntaxToken> tokens, IncrementalReuseMap? reuse)
    {
        _tokens = tokens.ToList();
        _reuse = reuse;
        _position = 0;
        _textPosition = 0;
        AdoptNamesThatLexAsMusic();
        _strokesNames = StrokesNamesOf(_tokens);

        // Unknown characters lex to BadToken and no parse rule consumes them —
        // they were dropped in complete silence (a typo like `b??` compiled
        // clean and simply lost the "??"). Flag each one up front.
        //
        // Exception: '#' (a BadToken everywhere, since Lily# deliberately avoids
        // Scheme's '#') is LEGAL inside a @chord(...) / @figuredBass(...) argument AND in
        // a chords { } body, where it means "sharp" — sharp roots (C#/F#),
        // altered tensions (7#9, #11), and sharp figures (#6). It flows through
        // MusicMarkSyntax.MarkName / the chord-symbol token run to the chord /
        // figured-bass parsers. Track those regions so a '#' there is not
        // flagged; every other BadToken (and '#' anywhere else) is. The same regions
        // tolerate the chart glyphs a symbol prints with — ♭ ♯ ° △ (session 967,
        // Music.ChordSymbolSpelling.IsSymbolGlyph); Δ ø Ø are letters and need no exception.
        int scanPos = 0;
        int argDepth = 0;  // paren depth inside a @chord/@figuredBass argument (0 = outside)
        int stage = 0;     // 0 = idle, 1 = saw '@', 2 = saw '@chord'/'@figuredBass' name
        int chordsDepth = 0;   // brace depth inside a chords { } body (0 = outside)
        int chordsStage = 0;   // 0 = idle, 1 = saw 'chords', 2 = saw its name
        // The chord-shape table `chordShapes { … }`: chord symbols there spell sharps with '#'
        // as a chords body does (`C#m7 x46654`).
        int tableDepth = 0;    // brace depth inside the table (0 = outside)
        bool tableHead = false; // saw `chordShapes`; its brace comes next
        // An expression map `expression "…" [from "…"] { … }`: a keyswitch's note name spells its sharp with '#' (`key C#0`).
        int mapDepth = 0;      // brace depth inside the map (0 = outside)
        int mapHead = 0;       // 0 idle; 1 saw `expression`; 2 its target; 3 `from`; 4 the file — its brace comes next
        // A lyrics { } body is free text: a '?' or ';' written against a syllable is part
        // of the word (ParseLyricSyllable glues it on — "you?", "gent-ly;"), so it is not a
        // stray character there. Until 2026-09-26 it was flagged as one, an ERROR, though
        // the syllable kept it (found writing a hymn probe). 0 = outside, else brace depth.
        int lyricsDepth = 0;
        int lyricsHead = 0;  // tokens still allowed between 'lyrics' and its '{' (name, 'sings', part)
        SyntaxToken? previous = null;
        bool afterNote = false;  // the previous token was the tail of a note
        foreach (var t in _tokens)
        {
            // GLUED = nothing at all between this token and the previous one. The
            // lexer hands an inter-token space run to the PREVIOUS token as
            // TRAILING trivia, so both sides have to be checked — the same test
            // CurrentGluedToPrevious makes for the parse rules.
            bool glued = previous is not null
                && previous.TrailingTriviaWidth == 0 && t.LeadingTriviaWidth == 0;

            // Start of the token's own text. FullWidth - Text.Length is NOT this
            // offset: it is leading PLUS trailing trivia, so a flagged token that
            // happens to be followed by a space was reported one column too far
            // right (`d? e` pointed at the space, not the '?').
            int inkPos = scanPos + t.LeadingTriviaWidth;

            bool inChordFigArg = argDepth > 0 || chordsDepth > 0 || tableDepth > 0 || mapDepth > 0;
            // A '^' glued after a '-' is LilyPond's marcato shorthand, which the music parse
            // reports as one (Parser.Music ReportLilyPondScript) — not a second error here.
            bool scriptShorthandTail = t.Text == "^" && glued && previous?.Kind == SyntaxKind.Minus;
            if (t.Kind == SyntaxKind.BadToken && !(inChordFigArg && Music.ChordSymbolSpelling.IsSymbolGlyph(t.Text))
                && lyricsDepth == 0
                && !scriptShorthandTail)
            {
                // '?' is LilyPond's cautionary accidental; Lily# has no such
                // shorthand, so point at the annotation form instead of a bare
                // "unexpected character".
                string message = t.Text == "?"
                    ? "Unexpected '?' — Lily# has no LilyPond-style cautionary accidental; "
                      + "write @courtesy (cautionary) or @editorial after the note."
                    // A sharp glued to a bare pitch letter: the pitch's name is what was meant.
                    : t.Text == "#" && glued && previous is { Text: [>= 'a' and <= 'g'] }
                        ? $"'{previous.Text}#' is not a valid note — did you mean the pitch '{previous.Text}is'?"
                    : $"Unexpected character '{t.Text}' — it has no meaning here and is ignored";
                _diagnostics.Error(
                    new TextSpan(inkPos, t.Text.Length),
                    DiagnosticCodes.UnexpectedCharacter,
                    message);
            }

            // '!' is the DASHED BARLINE (LilyPond's \bar "!"), so `cis!` closes the
            // measure right there. In LilyPond '!' on a note is the forced
            // accidental, so that is what a LilyPond author means by it — and what
            // came back was a bar-length complaint about a measure they never wrote,
            // with the '!' mentioned nowhere. Silently doing the wrong thing is worse
            // than erroring, so name it.
            //
            // The '!' keeps its meaning: this is a diagnostic ONLY. That is exactly
            // why keying it on adjacency is safe here, where making adjacency CHANGE
            // the meaning was rejected (3e4188b) — spacing decides nothing, it only
            // decides whether we say something.
            if (t.Kind == SyntaxKind.DashedBar && glued && afterNote)
            {
                _diagnostics.Warning(
                    new TextSpan(inkPos, t.Text.Length),
                    DiagnosticCodes.DashedBarGluedToNote,
                    "This '!' is a dashed barline (LilyPond's \\bar \"!\"), so the measure "
                    + "ends here. Lily# has no forced-accidental shorthand: write "
                    + "@courtesy after the note for a parenthesized accidental, or "
                    + "@editorial for a small one above the head. If a dashed barline is "
                    + "what you meant, put a space before it and this warning goes away.");
            }

            // Is `t` the tail of a note, i.e. could a '!' glued AFTER it have been
            // meant as an accidental? A note is a pitch token (the accidental is
            // part of it: `cis` is one token) followed by octave marks, a duration
            // and dots — each GLUED to the one before, which is what makes them
            // part of the note rather than separate music. Anything else — a
            // barline, a bracket, the start of a line — resets it, so `| !` and a
            // '!' opening a line say nothing.
            afterNote =
                SyntaxFacts.IsPitchKind(t.Kind)
                || (afterNote && glued && t.Kind is SyntaxKind.Apostrophe
                    or SyntaxKind.Comma or SyntaxKind.IntegerLiteral or SyntaxKind.Dot);

            if (argDepth > 0)
            {
                if (t.Kind == SyntaxKind.OpenParen) argDepth++;
                else if (t.Kind == SyntaxKind.CloseParen) argDepth--;
            }
            else if (t.Kind == SyntaxKind.At)
                stage = 1;
            else if (stage == 1 && t.Kind == SyntaxKind.Identifier
                     && (t.Text.Equals("chord", StringComparison.Ordinal)
                         || t.Text.Equals("figuredBass", StringComparison.Ordinal)))
                stage = 2;
            // The shape-chord ITEM, diagram(C#m7 x46654): its words are an @chord's (session 967).
            else if (stage == 0 && t.Kind == SyntaxKind.Identifier
                     && IsShapeChordWord(t.Text))
                stage = 2;
            else if (stage == 2 && t.Kind == SyntaxKind.OpenParen)
            {
                argDepth = 1;
                stage = 0;
            }
            else
                stage = 0;

            // A chords { } BODY (braces included: inner `section X { }` blocks are
            // part of it). A `chords NAME` score row has no brace, so the region
            // arms only when the brace actually follows the keyword (+ its name).
            if (chordsDepth > 0)
            {
                if (t.Kind == SyntaxKind.OpenBrace) chordsDepth++;
                else if (t.Kind == SyntaxKind.CloseBrace) chordsDepth--;
            }
            else if (t.Kind == SyntaxKind.ChordsKeyword)
                chordsStage = 1;
            else if (chordsStage >= 1 && t.Kind == SyntaxKind.OpenBrace)
            {
                chordsDepth = 1;
                chordsStage = 0;
            }
            // `chords [NAME] for PART {` (2026-10-28): the pair sits between the name and the brace.
            else if (chordsStage is 1 or 2 && t.Kind == SyntaxKind.Identifier
                     && t.Text == Semantics.ChordTrackPitch.ForWord)
                chordsStage = 3;
            else if (chordsStage == 1 && t.Kind == SyntaxKind.Identifier)
                chordsStage = 2;
            else if (chordsStage == 3 && t.Kind != SyntaxKind.CloseBrace)
                chordsStage = 4;
            else
                chordsStage = 0;

            // The shape table — the top-level `chordShapes { … }`: the word, then the brace;
            // any other token disarms it.
            if (tableDepth > 0)
            {
                if (t.Kind == SyntaxKind.OpenBrace) tableDepth++;
                else if (t.Kind == SyntaxKind.CloseBrace) tableDepth--;
            }
            else if (t.Kind == SyntaxKind.Identifier
                     && t.Text.Equals(Semantics.ChordShapesDirective.Keyword, StringComparison.Ordinal))
                tableHead = true;
            else if (tableHead && t.Kind == SyntaxKind.OpenBrace)
            {
                tableDepth = 1;
                tableHead = false;
            }
            else
                tableHead = false;

            // The expression map: the word, its quoted target, `from` and its file or not, then the brace.
            if (mapDepth > 0)
            {
                if (t.Kind == SyntaxKind.OpenBrace) mapDepth++;
                else if (t.Kind == SyntaxKind.CloseBrace) mapDepth--;
            }
            else if (t.Kind == SyntaxKind.Identifier && t.Text == Semantics.ExpressionMaps.Keyword)
                mapHead = 1;
            else if (mapHead == 1 && t.Kind == SyntaxKind.StringLiteral)
                mapHead = 2;
            else if (mapHead == 2 && t.Kind == SyntaxKind.Identifier && t.Text == Semantics.ExpressionMaps.FromWord)
                mapHead = 3;
            else if (mapHead == 3 && t.Kind == SyntaxKind.StringLiteral)
                mapHead = 4;
            else if (mapHead is 2 or 4 && t.Kind == SyntaxKind.OpenBrace)
            {
                mapDepth = 1;
                mapHead = 0;
            }
            else
                mapHead = 0;

            // A lyrics { } BODY. The score row `lyrics NAME on PART` has no brace, so the
            // region arms only on a '{' that follows the head (name, `language` and its word).
            if (lyricsDepth > 0)
            {
                if (t.Kind == SyntaxKind.OpenBrace) lyricsDepth++;
                else if (t.Kind == SyntaxKind.CloseBrace) lyricsDepth--;
            }
            else if (t.Kind == SyntaxKind.LyricsKeyword)
                lyricsHead = 4;   // up to three head tokens, then the brace
            else if (lyricsHead > 0 && t.Kind == SyntaxKind.OpenBrace)
            {
                lyricsDepth = 1;
                lyricsHead = 0;
            }
            else if (lyricsHead > 0 && (t.Kind == SyntaxKind.At || previous?.Kind == SyntaxKind.At))
            {
                // `lyrics@whisper words {`: the track's expressions are no head word.
            }
            else if (lyricsHead > 0)
                // The name, `sings` and the part, whatever they lex as (a part may be
                // named `bass`); a fourth token means this was a score row, not a body.
                // `section` is what can follow a part's `lyrics NAME` and bring a brace of its own.
                lyricsHead = t.Kind is SyntaxKind.CloseBrace or SyntaxKind.EndOfFile or SyntaxKind.SectionKeyword ? 0 : lyricsHead - 1;

            scanPos += t.FullWidth;
            previous = t;
        }
    }

    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>How many top-level items this parse ADOPTED wholesale from the previous
    /// tree (incremental reuse). Purely an observation — the reuse RATE is invisible to
    /// every correctness test, yet it is what an over-cautious reuse-map change silently
    /// spends, so a before/after of this number is the evidence such a change must carry
    /// (surfaced as <c>SyntaxTree.AdoptedTopLevelItems</c>; Probe's <c>reuse</c> command
    /// reads it per keystroke).</summary>
    internal int AdoptedMembers { get; private set; }

    private SyntaxToken Current => _position < _tokens.Count
        ? _tokens[_position]
        : _tokens[^1]; // EOF

    private SyntaxToken Peek(int offset = 1) => _position + offset < _tokens.Count
        ? _tokens[_position + offset]
        : _tokens[^1];

    private SyntaxToken Advance()
    {
        var token = Current;
        if (_position < _tokens.Count - 1)
        {
            _textPosition += token.FullWidth;
            _position++;
        }
        return token;
    }

    private bool Check(SyntaxKind kind) => Current.Kind == kind;
    private bool CheckAny(params SyntaxKind[] kinds) => kinds.Contains(Current.Kind);

    /// <summary>True when <see cref="Current"/> is GLUED to the previous token —
    /// no whitespace or comment between them. Adjacency carries meaning in music:
    /// a duration belongs to what it touches (<c>c4</c>, <c>&lt;c e g&gt;4</c>),
    /// while a spaced number is a scale degree inside brackets and nothing outside.
    /// (The lexer attaches an end-of-line comment/space run as the PREVIOUS
    /// token's trailing trivia, so both sides are checked.)</summary>
    private bool CurrentGluedToPrevious =>
        Current.LeadingTriviaWidth == 0
        && _position > 0 && _tokens[_position - 1].TrailingTriviaWidth == 0;

    private SyntaxToken Expect(SyntaxKind kind)
    {
        if (Check(kind))
            return Advance();

        // Report error
        var span = new TextSpan(_textPosition, Current.FullWidth);
        _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
            $"Expected '{kind}', found '{Current.Kind}'");

        // Error recovery: create a zero-width missing token. It must carry NO trivia:
        // the parser does not Advance past Current, so Current keeps its own leading
        // trivia and contributes it when later consumed. Borrowing it here too would
        // count that trivia twice and break the root.FullWidth == text.Length invariant
        // (and round-tripping). Matches every hand-written synthetic token below.
        return new SyntaxToken(kind, "", null, null);
    }

    /// <summary>
    /// A whole number the music is multiplied or divided by — a multi-measure rest's or a
    /// repeat's count, a tuplet's or a meter's numbers. A written 0 is refused with
    /// <paramref name="message"/>, as <c>partial 8*0</c> and <c>%0</c> are: until session 1433
    /// (review 2026-12-21) <c>R1*0</c> was one bar, <c>:|*0</c> two plays, <c>tuplet 0/2</c>
    /// no ratio at all and <c>tuplet 3/0</c> a length of zero, each with nothing said.
    /// </summary>
    private SyntaxToken ExpectCount(string message)
    {
        var token = Expect(SyntaxKind.IntegerLiteral);
        RefuseZero(token, message);
        return token;
    }

    /// <summary>The refusal of <see cref="ExpectCount"/>, for a count token just consumed.</summary>
    private void RefuseZero(SyntaxToken token, string message)
    {
        if (token.Text.Length > 0
            && int.TryParse(token.Text, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n)
            && n == 0)
        {
            int end = _textPosition - token.TrailingTriviaWidth;
            _diagnostics.Error(new TextSpan(end - token.Width, token.Width), DiagnosticCodes.ExpectedToken, message);
        }
    }

    private SyntaxToken Expect(params SyntaxKind[] kinds)
    {
        if (CheckAny(kinds))
            return Advance();

        // Report error
        var span = new TextSpan(_textPosition, Current.FullWidth);
        var expected = string.Join(" or ", kinds.Select(k => $"'{k}'"));
        _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
            $"Expected {expected}, found '{Current.Kind}'");

        // Error recovery: create a zero-width missing token with NO trivia (see the
        // single-kind Expect above — borrowing Current's trivia double-counts it).
        return new SyntaxToken(kinds[0], "", null, null);
    }

    /// <summary>
    /// Parse the entire source into a compilation unit.
    /// </summary>
    public CompilationUnitGreen ParseCompilationUnit()
    {
        var members = new List<GreenNode?>();

        while (!Check(SyntaxKind.EndOfFile))
        {
            // Incremental reparse: adopt an unchanged top-level item from the
            // previous tree wholesale (greens are position-free). Adoption is
            // VERIFIED against the fresh token stream — an edit can change how
            // FOLLOWING text lexes (a new "//" or "/*" rewrites everything up
            // to the line end / comment close), so position math alone is not
            // safe; this mirrors why Roslyn's Blender compares tokens. On any
            // mismatch we fall back to ordinary parsing of that item.
            //
            // Only when the parser is in its DEFAULT state: a top-level note whose
            // post-events queued markers (`c4( @staccato`) leaves
            // _pendingPostEventMarkers non-empty, and those must be REPLAYED as the
            // next items (a full parse does) before any adoption. Adoption advances
            // tokens without running ParseMusicItem, so it would strand them. The
            // music-block loops already drain the queue first in their while-condition;
            // do the same here so the top level is not the one place that skips it.
            //
            // Nor while LYS0020 is still unreported and the item is top-level music: it is
            // reported ONCE per file, at the first such item, so every later one is
            // diagnostic-free and adoptable — delete the first and the adopted second would
            // carry the file's only music with no error (HANDOFF §2 R12⒜, session 571).
            if (_pendingPostEventMarkers.Count == 0
                && _reuse != null && _reuse.TryGet(_textPosition, out var reused)
                && (_topLevelMusicReported || !IsTopLevelMusicStart())
                && TryAdoptTokens(reused))
            {
                members.Add(reused);
                AdoptedMembers++;
                continue;
            }

            var member = ParseTopLevelItem();
            if (member != null)
                members.Add(member);
            else
            {
                // A token the file level cannot place: reported and KEPT, like the three
                // brace-delimited containers and the music block (LYS0030). This was a bare
                // `Advance()` until 2026-08-16, and the file level is where the loss was
                // widest — every position in the whole document after the token moved.
                // WarnIfClefNameUsedAsStaff names one shape of this mistake far better than
                // the general message can, so when it speaks the general one stays quiet.
                if (WarnIfClefNameUsedAsStaff())
                    members.Add(Advance());
                else
                    members.Add(ReportStrayItem("a file",
                        "A file holds declarations — 'part', 'phrase', 'section', 'form', "
                        + "'score', 'using' — and the file-wide defaults 'title', 'subtitle', "
                        + "'composer', 'poet', 'arranger', 'copyright', 'clef', 'key', 'time', 'tempo', 'octave'."));
            }
        }

        var eof = Expect(SyntaxKind.EndOfFile);
        // Music written at the top level (reported, LYS0020) is still read as written there.
        GroupPercentRepeats(members);
        return new CompilationUnitGreen([.. members], eof);
    }

    /// <summary>
    /// A newcomer reaching for a grand staff often writes the intuitive
    /// <c>treble { … } bass { … }</c>, treating a clef name like a staff block.
    /// Bare clef names aren't top-level items, so they get skipped silently and
    /// the <c>{ … }</c> blocks collapse onto one default-clef staff with no
    /// diagnostic. Catch the giveaway — a clef name immediately followed by a
    /// music block at the top level — and point at the real grand-staff form.
    /// Runs only on the skip path, so a legitimate <c>clef treble</c> (consumed
    /// by ParseClefDeclaration) never reaches here.
    /// </summary>
    /// <returns>Whether it recognised the shape and spoke. The caller uses this to stay
    /// quiet with its own general message (LYS0030): naming the grand staff is strictly
    /// more use to this reader than saying the file cannot place a clef word.</returns>
    private bool WarnIfClefNameUsedAsStaff()
    {
        if (SyntaxFacts.IsClefKeyword(Current.Kind)
            && Peek(1)?.Kind == SyntaxKind.OpenBrace)
        {
            var name = Current.Text;
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Warning(span, DiagnosticCodes.ClefNameAsStaff,
                $"'{name}' is not a staff here. For multiple staves, put each part on its own " +
                $"staff in a grand staff -- score \"...\" {{ grandStaff {{ staff ... staff ... }} }} -- " +
                $"and set a part's clef with 'clef {name}'.");
            return true;
        }
        return false;
    }

    /// <summary>
    /// Consumes the tokens covered by a candidate node IF the fresh token
    /// stream matches the node's own tokens exactly; otherwise restores the
    /// parser position and reports failure.
    /// </summary>
    private bool TryAdoptTokens(GreenNode node)
    {
        int savePosition = _position;
        int saveTextPosition = _textPosition;

        // Depth-first token walk with an explicit stack (nested iterators are
        // far too slow for a per-edit hot path).
        var stack = new Stack<GreenNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var green = stack.Pop();
            if (green.IsToken)
            {
                if (!TokenMatches(Current, (SyntaxToken)green))
                {
                    _position = savePosition;
                    _textPosition = saveTextPosition;
                    return false;
                }
                Advance();
                continue;
            }
            for (int i = green.SlotCount - 1; i >= 0; i--)
            {
                if (green.GetSlot(i) is { } child)
                    stack.Push(child);
            }
        }

        if (_textPosition != saveTextPosition + node.FullWidth)
        {
            _position = savePosition;
            _textPosition = saveTextPosition;
            return false;
        }

        // The node's own tokens match, but a top-level production can GROW to the
        // right: a note/chord/rest absorbs a trailing `@`-articulation or post-event
        // marker (`( ) ~ [ ]`) as a post-event. If the edit left one of those glued
        // to the node's end, a fresh parse would fold it in, but adoption consumed
        // only the node's tokens and would strand it as an orphaned item — the tree
        // then loses that width (a data-pos shift with identical geometry). Reject the
        // adoption and re-parse when the following token could still extend the node.
        // (Symmetric to the item-immediately-before-damage rule in IncrementalReuseMap:
        // both guard against a top-level item greedily consuming following tokens.)
        if (Current.Kind == SyntaxKind.At || IsPostEventMarkerKind(Current.Kind))
        {
            _position = savePosition;
            _textPosition = saveTextPosition;
            return false;
        }

        return true;
    }

    private static bool TokenMatches(SyntaxToken a, SyntaxToken b)
    {
        if (ReferenceEquals(a, b)) // common: the token interning cache hit
            return true;
        return a.Kind == b.Kind
            && a.FullWidth == b.FullWidth
            && a.Text == b.Text
            && TriviaTextEquals(a.LeadingTrivia, b.LeadingTrivia)
            && TriviaTextEquals(a.TrailingTrivia, b.TrailingTrivia);
    }

    private static bool TriviaTextEquals(GreenNode? x, GreenNode? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (x == null || y == null)
            return false;
        return x.FullWidth == y.FullWidth && x.ToFullString() == y.ToFullString();
    }

    /// <summary>
    /// Whether the current token opens MUSIC at the top level. A file is a set of
    /// DECLARATIONS — notes live in a part, reached through a section — so every one of
    /// these is an error (<see cref="DiagnosticCodes.TopLevelMusic"/>).
    /// </summary>
    /// <remarks>
    /// ⚠️ This mirrors the music-producing arms of <see cref="ParseTopLevelItem"/>; the two
    /// must be kept in step when an arm is added. The <c>false</c> arms are the tokens
    /// <see cref="IsMusicItemStart"/> also claims but which an EARLIER arm of the switch
    /// dispatches as file-level declarations, so they are not music here.
    /// </remarks>
    private bool IsTopLevelMusicStart() => Current.Kind switch
    {
        SyntaxKind.OpenBrace => true,                                    // { … } music block
        SyntaxKind.GraceKeyword or SyntaxKind.AcciaccaturaKeyword
            or SyntaxKind.AppoggiaturaKeyword or SyntaxKind.AfterGraceKeyword => true,
        SyntaxKind.TupletKeyword => true,
        SyntaxKind.BreakKeyword or SyntaxKind.NoBreakKeyword
            or SyntaxKind.PageBreakKeyword or SyntaxKind.NoPageBreakKeyword => true,

        SyntaxKind.TimeKeyword or SyntaxKind.TempoKeyword or SyntaxKind.KeyKeyword
            or SyntaxKind.ClefKeyword or SyntaxKind.OctaveKeyword
            or SyntaxKind.PartialKeyword or SyntaxKind.LyricsKeyword
            or SyntaxKind.OverrideKeyword or SyntaxKind.RevertKeyword
            or SyntaxKind.OnceKeyword => false,
        SyntaxKind.Identifier when Peek(1)?.Kind == SyntaxKind.Equals => false,
        SyntaxKind.Identifier when Current.Text == Semantics.CheckPragma.Keyword => false,
        SyntaxKind.Identifier when Current.Text == Semantics.CapoDirective.Keyword => false,
        SyntaxKind.Identifier when Current.Text == Semantics.ChordShapesDirective.Keyword => false,
        SyntaxKind.Identifier when Current.Text == Semantics.MixPlanReader.Keyword => false,
        SyntaxKind.Identifier when Current.Text == Semantics.ExpressionMaps.Keyword => false,
        SyntaxKind.Identifier when IsLanguageDeclaration() => false,
        SyntaxKind.Identifier when IsSingerDeclaration() || IsLoneSingerHead() => false,
        // A bare clef or dynamic word is a phrase reference INSIDE a music stream
        // (IsBareReferenceKind), and nothing at the file level: it keeps falling to the
        // skip path, where `treble { … }` gets its grand-staff hint (LYS0011) and anything
        // else the file-level stray report, as before the dynamics joined the set.
        _ when IsBareReferenceKind(Current.Kind) => false,

        _ => IsMusicItemStart(),
    };

    /// <summary>
    /// Reports top-level music ONCE per file. A note stream produces one of these per item,
    /// and a three-hundred-note file saying the same thing three hundred times buries the
    /// one sentence that fixes it.
    /// </summary>
    private void ReportTopLevelMusic()
    {
        if (_topLevelMusicReported)
            return;
        _topLevelMusicReported = true;
        _diagnostics.Error(
            new TextSpan(_textPosition, Current.FullWidth),
            DiagnosticCodes.TopLevelMusic,
            "Music cannot go at the top level — a file declares parts, sections and scores, "
            + "and the notes live inside a part. Wrap this music:\n"
            + "  part melody\n"
            + "  section A { melody { … } }\n"
            + "  form { ~A }\n"
            + "  score { staff melody }\n"
            + "Leading 'clef' / 'key' / 'time' / 'tempo' stay at the top level — they are "
            + "the file's defaults.");
    }

    private GreenNode? ParseTopLevelItem()
    {
        // Parse the item anyway once reported: the tree stays complete so the editor keeps
        // working (highlighting, completion, incremental reparse) on a file being typed.
        if (IsTopLevelMusicStart())
            ReportTopLevelMusic();

        return Current.Kind switch
        {
            // New section-oriented structure
            SyntaxKind.SectionKeyword => ParseSectionDeclaration(),
            // A text for the page, written as Markdown (docs/markdown-text-design.md).
            SyntaxKind.FencedText => new MarkdownTextGreen(Advance()),
            SyntaxKind.FormKeyword => ParseFormDeclaration(),
            SyntaxKind.UsingKeyword => ParseUsingDirective(),
            // `score [ "basename" ] { layout }` — a printable score (visual
            // layout). The output format/extension is a CLI choice, not source.
            SyntaxKind.ScoreKeyword => ParseRenderDeclaration(),
            SyntaxKind.PhraseKeyword => ParsePhraseDeclaration(),
            SyntaxKind.PartKeyword => ParsePartDeclaration(),  // New part syntax
            // A strokes part (owner's design 2026-11-01): a part declaration under its own
            // keyword, read everywhere as a part whose music is strokes alone
            // (PartDeclarationSyntax.IsStrokes; Semantics.StrokesContentValidator refuses a pitch).
            SyntaxKind.StrokesKeyword => ParsePartDeclaration(),
            // A top-level chord track — the by-part dual of an in-section chords
            // block: `chords name { section A { c1 } section B { c1 } }`.
            SyntaxKind.ChordsKeyword => ParseChordPartBlock(),
            SyntaxKind.DrummapKeyword => ParseDrummapDeclaration(),

            // `identifier = { ... }` is no declaration: reported, and kept (LYS0007)
            SyntaxKind.Identifier when Peek(1)?.Kind == SyntaxKind.Equals => ParseNewVariableDeclaration(),
            // `check voiceLeading s a t b` — a check the file turns on (Semantics.CheckPragma).
            SyntaxKind.Identifier when Current.Text == Semantics.CheckPragma.Keyword => ParseCheckPragma(),
            // `capo 3` and `chordShapes { … }` — the file's capo and its chord-shape table, the
            // piece's data (owner's decision 2026-10-31; Semantics.CapoDirective, ChordShapesDirective).
            SyntaxKind.Identifier when Current.Text == Semantics.CapoDirective.Keyword => ParseCapoDirective(),
            SyntaxKind.Identifier when Current.Text == Semantics.ChordShapesDirective.Keyword => ParseChordShapesDeclaration(),
            // `mix [NAME] { melody volume -3dB }` — how loud each line sounds (Semantics.MixPlanReader).
            SyntaxKind.Identifier when Current.Text == Semantics.MixPlanReader.Keyword => ParseMixDeclaration(),
            // `expression "HALion Sonic/Solo Violin" { staccato key 26 }` — what a VST3 sound does with the
            // score's marks (Semantics.ExpressionMaps; Suonatore reads it).
            SyntaxKind.Identifier when Current.Text == Semantics.ExpressionMaps.Keyword => ParseExpressionDeclaration(),
            // `language japanese` — what the file's lyrics are written in (Music.LyricLanguage).
            SyntaxKind.Identifier when IsLanguageDeclaration() => new LanguageDeclarationGreen(Advance(), ParseLanguageName()),
            // `singer female sings words on sop` — who sings what (Music.LyricSinger).
            // …and a line that holds a singer's head and nothing else (`singer aya`, `singer aya
            // female "x/y"`) is one too, at the file's top level: it is told what it lacks, where
            // it was "music at the top level" (2026-11-12).
            SyntaxKind.Identifier when IsSingerDeclaration() || IsLoneSingerHead() => ParseSingerDeclaration(endsItsLine: true),

            SyntaxKind.TitleKeyword or SyntaxKind.ComposerKeyword
                or SyntaxKind.SubtitleKeyword or SyntaxKind.PoetKeyword
                or SyntaxKind.ArrangerKeyword or SyntaxKind.CopyrightKeyword => ParseMetadataDeclaration(),
            SyntaxKind.FontsKeyword => ParseFontDeclaration(),
            SyntaxKind.PaperKeyword => ParsePaperDeclaration(),
            SyntaxKind.LayoutKeyword => ParseLayoutDeclaration(),
            SyntaxKind.TimeKeyword => ParseTimeSignature(),
            SyntaxKind.TempoKeyword => ParseTempoDeclaration(),
            SyntaxKind.PartialKeyword => ParsePartialDeclaration(),
            SyntaxKind.KeyKeyword => ParseKeySignature(),
            SyntaxKind.ClefKeyword => ParseClefDeclaration(),
            SyntaxKind.OctaveKeyword => ParseOctaveDirective(),
            SyntaxKind.TransposeKeyword => ParseTopLevelTranspose(),
            SyntaxKind.PitchKeyword => ParsePitchDirective(),

            SyntaxKind.GraceKeyword or SyntaxKind.AcciaccaturaKeyword or
            SyntaxKind.AppoggiaturaKeyword or SyntaxKind.AfterGraceKeyword => ParseGraceExpression(),

            SyntaxKind.LyricsKeyword => ParseLyricsBlock(),
            SyntaxKind.BreakKeyword or SyntaxKind.NoBreakKeyword
                or SyntaxKind.PageBreakKeyword or SyntaxKind.NoPageBreakKeyword => ParseBreak(),
            SyntaxKind.TupletKeyword => ParseTupletExpression(),
            SyntaxKind.OverrideKeyword => ParseOverrideDeclaration(),
            SyntaxKind.RevertKeyword => ParseRevertDeclaration(),
            SyntaxKind.OnceKeyword => ParseOnceModifier(),
            SyntaxKind.OpenBrace => ParseMusicBlock(),
            SyntaxKind.Backslash => ParseLilypondBackslashCommand(),
            // The same exclusion IsTopLevelMusicStart makes: a bare clef or dynamic word is
            // not a file-level item, and the caller's skip path names the mistake.
            _ when IsBareReferenceKind(Current.Kind) => null,
            _ when IsMusicItemStart() => ParseMusicItem(),
            _ => null
        };
    }
}
