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

internal sealed partial class Parser
{
    /// <summary>
    /// Parse form declaration: <c>form [Name] { ... }</c>; in a score also the reference
    /// <c>form Name</c>.
    /// </summary>
    private FormDeclarationGreen ParseFormDeclaration(bool inScore = false)
    {
        var keyword = Expect(SyntaxKind.FormKeyword);   // the `form` keyword

        // `form { … }` is the file's default form — the one a score plays when it picks
        // none; `form Name { … }` is a named one a score picks with `form Name`
        // (docs/anonymous-blocks-design.md, owner's decision 2026-10-09). Names are
        // case-sensitive (like every Lily# symbol).
        SyntaxToken? name = Check(SyntaxKind.OpenBrace) ? null : Advance();

        // In a score, a bare `form Name` is a reference: no braces.
        if (inScore && name != null && !Check(SyntaxKind.OpenBrace))
            return new FormDeclarationGreen(keyword, name, null, [], null);

        var openBrace = Expect(SyntaxKind.OpenBrace);

        var items = ParseList(SyntaxKind.CloseBrace, ParseFormItem);

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new FormDeclarationGreen(keyword, name, openBrace, [.. items], closeBrace);
    }

    private GreenNode? ParseFormItem()
    {
        return Current.Kind switch
        {
            SyntaxKind.Tilde => ParseSilentSectionReference(),
            SyntaxKind.At => ParseMusicMark(),
            SyntaxKind.Underscore => ParseCustomText(),
            SyntaxKind.RepeatStartBar => ParseFormRepeatBlock(),
            // A ':|' HERE is not the close of a '|: … :|' block — that one is consumed by
            // ParseFormRepeatBlock's Expect. This is a repeat barline written in the form
            // itself, and it needs a node before anything can give it meaning: without this
            // arm ParseFormItem returned null and ParseList's shared `else Advance()` — the
            // same guard whose part-header twin was LYS0025 — dropped it. Measured
            // 2026-08-15 on `form { … Solo :| }`: the MIDI hash, the SVG hash, the
            // MusicXML repeat count and the LilyPond twin were all byte-identical to not
            // writing it, with no diagnostic. It is the same BarlineSyntax the music stream
            // uses, so ':|*N' comes along for free.
            SyntaxKind.RepeatEndBar => ParseBarline(),
            // Every OTHER barline, for the same reason as the ':|' arm above: it needs a
            // node before anything can give it meaning, and a bare Advance() dropped its
            // width. A plain '|' is kept as an inert divider, the rest as engraved
            // barlines — see ParseFormBarline for the measurement behind the split
            // (user decision 2026-08-16).
            _ when SyntaxFacts.IsBarlineKind(Current.Kind) => ParseFormBarline(),
            SyntaxKind.OpenBracket => ParseVoltaBracket(),
            // `break` / `noBreak` between sections force / forbid a system break at
            // that point in the played sequence, `pageBreak` / `noPageBreak` a page break
            // (layout directives, so no '@').
            SyntaxKind.BreakKeyword or SyntaxKind.NoBreakKeyword
                or SyntaxKind.PageBreakKeyword or SyntaxKind.NoPageBreakKeyword => ParseBreak(),
            SyntaxKind.SegnoKeyword or SyntaxKind.FineKeyword or SyntaxKind.CodaKeyword
                or SyntaxKind.DcKeyword or SyntaxKind.DsKeyword or SyntaxKind.ToKeyword
                => ParseNavigationMark(),
            // Same guard as the ':|' arm above, for `using` (LYS0029).
            SyntaxKind.UsingKeyword => ParseMisplacedUsing("a form"),
            // Section reference with optional per-occurrence display label:
            //   form { First Second First "First (reprise)" }
            // Any word a section may be NAMED (SyntaxFacts.IsPartNameToken — the rule a
            // declaration uses, so a declared name is always referenceable): an identifier,
            // a clef word, a dynamic, `q` … The form's own words (navigation marks, breaks)
            // are reserved as names, which is what lets this arm stand after theirs.
            _ when IsPartNameStart() => ParseSectionReference(),
            // Anything else: reported and KEPT (LYS0030) — the general case of the two
            // arms above, which were added one silent spelling at a time. Measured
            // 2026-08-16 on `form { A section B }`: the `section` keyword was dropped
            // in silence, and the (correct) `Undefined section: 'B'` was then reported at
            // column 15, ON that keyword, with `B` standing at column 23.
            _ => ReportStrayItem("a form",
                    "A form body holds section references (bare names, '~name' to hide a "
                    + "label, a trailing ' or , to shift the octave), repeat blocks "
                    + "('|: … :|'), volta endings ('[1. … ]'), "
                    + "navigation marks (segno, fine, ds al coda), '@' marks, '_' texts and "
                    + "break/noBreak/pageBreak/noPageBreak.")
        };
    }

    /// <summary>A barline standing in a <c>form</c> body. Every one of them is KEPT — a
    /// bare <c>Advance()</c> dropped the width and slid every later source offset — but
    /// they are kept as two different things, because they mean two different things.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ A plain <c>|</c> is kept as the RAW TOKEN, not as a <see cref="BarlineSyntax"/>:
    /// it contributes its width and nothing else, exactly like the tokens
    /// <see cref="ReportStrayItem"/> keeps. Sections already abut, so a <c>|</c> between
    /// form items asks for nothing the page does not already do — and made into a barline
    /// NODE it asks for something the author did not write. Measured 2026-08-16:
    /// <c>form { A | B }</c> engraved THREE bars where <c>form { A B }</c>
    /// engraves two, because section A's music already closes with <c>|</c> and the
    /// language's own rule is that "an empty measure is always an explicit <c>| |</c> pair"
    /// (MeasureCollector.Form ProcessSectionPrologue). Both books in the tree that write
    /// this spell it as a divider before a <c>[1. …]</c> ending, which is not an empty bar.
    /// </para>
    /// <para>
    /// ⚠️ Every OTHER barline IS a request for a glyph, and parsing it as the ordinary
    /// <see cref="BarlineSyntax"/> the music stream uses grants it. Measured on
    /// <c>scratch/…/blogger.lys</c>, whose form writes <c>… to coda || D …</c>: the page
    /// gained exactly ONE element — the single <c>&lt;rect x="59.82"&gt;</c> became the pair
    /// <c>x="59.51"</c> / <c>x="60.00"</c>, 0.49 apart, which is a double barline — with
    /// every other difference being the respacing that one glyph causes, and the bar count
    /// and MIDI unchanged. Before this it was dropped, and <c>A || B</c> engraved
    /// byte-identically to <c>A B</c>.
    /// </para>
    /// <para>
    /// ⚠️ The <c>|:</c> and <c>:|</c> arms above are reached first and keep their own
    /// meanings; this is the rest of the family, which had none.
    /// </para>
    /// </remarks>
    private GreenNode ParseFormBarline() =>
        Current.Text == "|" ? Advance() : ParseBarline();

    /// <summary>
    /// Parse a plain section reference: <c>Chorus</c>, <c>Chorus'</c>, <c>Chorus, "label"</c>.
    /// </summary>
    /// <remarks>
    /// The trailing <c>'</c> / <c>,</c> are the SAME marks a phrase reference carries
    /// (<see cref="ParsePhraseOctaveMarks"/>) and mean the same thing: they move the frame
    /// this PLAY of the section resolves in. Written out rather than left inline in
    /// <see cref="ParseFormItem"/>'s switch because three tokens now have to be taken in
    /// source order — name, marks, label — and a switch arm's argument list gives no place
    /// to put the middle one.
    /// </remarks>
    private SectionReferenceGreen ParseSectionReference()
    {
        var name = Advance();
        var marks = ParsePhraseOctaveMarks();
        return new SectionReferenceGreen(
            name, marks, Check(SyntaxKind.StringLiteral) ? Advance() : null);
    }

    /// <summary>
    /// Parse silent section reference: ~SectionName or ~SectionName "label".
    /// The optional label is kept on the node but NOT displayed (the '~' hides it);
    /// it lets an author park a label text and reveal it later by dropping the '~'.
    /// The octave marks ride here too — the tilde hides the LABEL, never the music, and
    /// the marks are part of the music.
    /// </summary>
    private SilentSectionReferenceGreen ParseSilentSectionReference()
    {
        var tilde = Expect(SyntaxKind.Tilde);
        var name = ExpectPartName();
        var marks = ParsePhraseOctaveMarks();

        // '~B "alt"' — a label parked on a tilde reference. Kept, never dropped.
        // Its warning (LYS0012) is FormDeclarationValidator's, which asks the label rule
        // (is this play shown?) rather than the surface (is there a tilde?).
        SyntaxToken? label = Check(SyntaxKind.StringLiteral) ? Advance() : null;

        return new SilentSectionReferenceGreen(tilde, name, marks, label);
    }

    /// <summary>
    /// Parse music mark: @segno, @fine, @ds.al.fine, etc.
    /// </summary>
    private MusicMarkGreen ParseMusicMark()
    {
        var at = Expect(SyntaxKind.At);
        // '@!X' — the terminator form, read here for the same reason the music stream reads
        // it (Parser.Music ParseArticulations): kept on the node, stepped over by Name /
        // MarkName. A form body is not where a text spanner is written, but refusing the
        // spelling HERE would report a lexical surprise ("expected a mark name") for what is
        // really a placement mistake — the annotation validator names that one properly.
        var bang = Check(SyntaxKind.DashedBar) ? Advance() : null;
        int nameStart = _textPosition; // the mark name starts here, before we consume it
        var name = ExpectMarkName();

        // `@` modifies the note it follows; a navigation mark (segno/coda/fine/D.S./
        // D.C./to coda) is a standalone landmark, not a note modifier, so it is BARE.
        // Reject the `@`-prefixed form (recover by parsing it anyway).
        if (name.Kind is SyntaxKind.SegnoKeyword or SyntaxKind.FineKeyword or SyntaxKind.CodaKeyword
            or SyntaxKind.DcKeyword or SyntaxKind.DsKeyword or SyntaxKind.ToKeyword)
        {
            // Squiggle the mark name itself, not the token after it (name is already
            // consumed, so _textPosition/Current now point one token past it).
            var span = new TextSpan(nameStart, Math.Max(1, name.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.NavigationMarkIsBare,
                $"A navigation mark is bare, not '@', and it is written in the form, between the section names (e.g. 'form {{ A segno B ds al coda }}') — '@' modifies a note.");
        }

        // Handle compound marks like @ds.al.fine
        var parts = bang is null
            ? new List<SyntaxToken> { at, name }
            : new List<SyntaxToken> { at, bang, name };
        while (Check(SyntaxKind.Dot))
        {
            parts.Add(Advance()); // .
            parts.Add(ExpectMarkName());
        }

        return new MusicMarkGreen([.. parts]);
    }

    /// <summary>
    /// Expect a mark name (identifier or navigation keyword)
    /// </summary>
    private SyntaxToken ExpectMarkName()
    {
        // Two callers: the form-level '@' item (ParseMusicMark — @ds.al.fine and friends, and
        // every part after a '.') and the music stream's terminator '@!X' (ParseArticulations).
        if (Current.Kind is SyntaxKind.Identifier
            or SyntaxKind.SegnoKeyword or SyntaxKind.FineKeyword or SyntaxKind.CodaKeyword
            or SyntaxKind.DcKeyword or SyntaxKind.DsKeyword or SyntaxKind.ToKeyword
            or SyntaxKind.AlKeyword)
        {
            return Advance();
        }
        // Any other WORD glued to the '@' / '@!' / '.' is a mark name too — a letter the lexer
        // reads as a pitch ('f') or a rest ('s', 'r'), a dynamic ('mf', 'p'), a number ('6') —
        // so the annotation validator names it ("unknown annotation" / "nothing of that name
        // can be ended") instead of the parser reporting a token kind. Until session 571 this
        // was a list of three kinds (IntegerLiteral, RestS, PitchF): '@!f' drew the validator's
        // warning while '@!mf', '@!p' and '@!r' drew "Expected 'Identifier', found 'DynamicMF'".
        if (CurrentGluedToPrevious && IsWordText(Current.Text))
            return Advance();
        return Expect(SyntaxKind.Identifier);
    }

    private static bool IsWordText(string text)
    {
        if (text.Length == 0) return false;
        foreach (char c in text)
            if (!char.IsLetterOrDigit(c) && c != '_') return false;
        return true;
    }

    /// <summary>
    /// Parse custom text: _"text"
    /// </summary>
    private CustomTextGreen ParseCustomText()
    {
        var underscore = Expect(SyntaxKind.Underscore);
        var text = Expect(SyntaxKind.StringLiteral);
        return new CustomTextGreen(underscore, text);
    }

    /// <summary>
    /// Parse volta bracket: [1. Section] or [1,3. Section] or [1-3. Section] or [1. ~Section]
    /// or [1. B C] — one or more sections under one bracket — closed by <c>]</c> (hooked end)
    /// or <c>-]</c> (straight end), optionally followed by <c>@voltaBracket(…)</c>.
    /// </summary>
    private FormAlternativeGreen ParseVoltaBracket()
    {
        var openBracket = Expect(SyntaxKind.OpenBracket);
        var (number, separator, endNumber, more, dot) = ParseVoltaPasses();

        // The ending's sections, played in order under one bracket: [1. B C] — each an
        // ordinary section reference, written exactly as in the form body (`~B` hides that
        // play's label, `B'` opens it an octave up, `B "label"` relabels it). They are the
        // SAME nodes, so everything that reads a reference reads these too.
        var sections = new List<GreenNode?> { ParseEndingSection() };
        while (IsEndingSectionStart(Current))
            sections.Add(ParseEndingSection());

        // RANGE, then END SHAPE (owner's design 2026-09-28 — the two are separate questions):
        //   `]`   delimits the ending; its bracket's right end hooks down.
        //   `-]`  delimits it too; the right end stays straight (open).
        //   none  only when a ':|' follows at once — `|: A [1. B C :| [2. D]`: the first
        //         ending is the last thing before the ':|', so the ':|' delimits it, and the
        //         end hooks. Anywhere else a missing ']' is the ordinary "Expected" error
        //         (an unclosed LAST ending used to hold its first section alone; retired).
        // ⚠️ `-]` IS TWO TOKENS, Minus and CloseBracket, and it cannot be misread: '-' never
        // lexes into an identifier or a number (Lexer.ScanTokenCore returns it bare), so after
        // an ending's sections a Minus has no other reading. It must be GLUED to its ']'.
        SyntaxToken? openEnd = null;
        SyntaxToken? closeBracket = null;
        if (Check(SyntaxKind.Minus) && Peek(1).Kind == SyntaxKind.CloseBracket
            && Current.TrailingTriviaWidth == 0 && Peek(1).LeadingTriviaWidth == 0)
        {
            openEnd = Advance();
            closeBracket = Advance();
        }
        else if (Check(SyntaxKind.CloseBracket))
            closeBracket = Advance();
        else if (!Check(SyntaxKind.RepeatEndBar))
            closeBracket = Expect(SyntaxKind.CloseBracket);

        // LENGTH: `[1. B C]@voltaBracket(3)` — the ending's own override of the layout's
        // `voltaBracket`, glued to its `]`. Written as an ordinary '@name(…)' annotation node,
        // so the annotation validator reads its name and value (AnnotationNameValidator).
        // ⚠️ Only after a written `]` / `-]`: an ending closed by its ':|' has no ']' to
        // glue it to — write the ']' (`[1. B]@voltaBracket(line) :|`).
        GreenNode? annotation = null;
        if (closeBracket is { Text.Length: > 0 } && Check(SyntaxKind.At)
            && closeBracket.TrailingTriviaWidth == 0 && Current.LeadingTriviaWidth == 0)
            annotation = ParseEndingAnnotation();

        return new FormAlternativeGreen(openBracket, number, separator, endNumber, more, dot, [.. sections],
            openEnd, closeBracket, annotation);
    }

    /// <summary>The <c>@name(…)</c> glued to an ending's <c>]</c>: the '@', a name, and a glued
    /// parenthesised argument list when one follows — the shape
    /// <see cref="ParseArticulations"/> gives a valued annotation.</summary>
    private MusicMarkGreen ParseEndingAnnotation()
    {
        var parts = new List<SyntaxToken> { Advance() };   // @
        var name = CurrentGluedToPrevious && IsWordText(Current.Text) ? Advance() : Expect(SyntaxKind.Identifier);
        parts.Add(name);
        if (Check(SyntaxKind.OpenParen) && CurrentGluedToPrevious)
        {
            parts.Add(Advance()); // (
            while (!Check(SyntaxKind.CloseParen) && !Check(SyntaxKind.EndOfFile)
                   && !Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.RepeatEndBar))
                parts.Add(Advance());
            parts.Add(Expect(SyntaxKind.CloseParen));
        }
        return new MusicMarkGreen([.. parts]);
    }

    /// <summary>
    /// The passes an ending names, up to and including its point: <c>1.</c>, <c>1-3.</c> or
    /// <c>1,3.</c> — shared by the form's ending (<see cref="ParseVoltaBracket"/>) and the
    /// inline one in the music (<c>ParseInlineVolta</c>), which are the same bracket.
    /// </summary>
    /// <remarks>
    /// <c>[1.3.</c> — the passes written with the points the bracket PRINTS ("1. 3.") — lexes
    /// <c>1.3</c> as one DecimalLiteral, and until session 715 it drew five "Expected" errors
    /// per ending (and crashed the pass reader on the empty number the recovery left). It is
    /// reported once here, naming both spellings, and the decimal stays in the number slot so
    /// the tree keeps every character; <see cref="Syntax.SyntaxFacts.VoltaPassNumbers"/> reads
    /// it as the list it was meant to be, so no follow-on pass error piles up.
    /// <para>
    /// A LIST runs on: <c>[1,3,5.</c> is passes 1, 3 and 5 (LilyPond's <c>\volta 1,3,5</c>),
    /// its third and later numbers each a <c>,</c> and a number in <c>More</c>, between the end
    /// number and the point — so the tree keeps every character in order, and the sections /
    /// items after the point, which their readers find by kind, stay where they were read.
    /// Until session 716 a list stopped at two and <c>[1,3,5.</c> drew a cascade of eleven
    /// errors. A RANGE is two numbers: a <c>,</c> after <c>1-3</c> is the "Expected 'Dot'"
    /// it was.
    /// </para>
    /// </remarks>
    private (SyntaxToken Number, SyntaxToken? Separator, SyntaxToken? EndNumber,
             SyntaxToken[] More, SyntaxToken Dot)
        ParseVoltaPasses()
    {
        if (Check(SyntaxKind.DecimalLiteral) && Peek(1).Kind == SyntaxKind.Dot)
        {
            string written = Current.Text;
            _diagnostics.Error(new TextSpan(_textPosition, Current.FullWidth + Peek(1).FullWidth),
                DiagnosticCodes.VoltaPassesWithPoints,
                $"An ending's passes are separated by ',' or '-', not by points: write "
                + $"'[{written.Replace('.', ',')}.' for passes {written.Replace(".", " and ")}, "
                + $"or '[{written.Replace('.', '-')}.' for the range. The bracket prints the "
                + "points itself.");
            var decimalNumber = Advance();
            return (decimalNumber, null, null, [], Advance());
        }

        var number = Expect(SyntaxKind.IntegerLiteral);

        // Check for range or list: [1-3. ] or [1,3. ] — and a list's further numbers, [1,3,5. ]
        SyntaxToken? separator = null;
        SyntaxToken? endNumber = null;
        var more = new List<SyntaxToken>();
        if (Check(SyntaxKind.Minus) || Check(SyntaxKind.Comma))
        {
            separator = Advance();
            endNumber = Expect(SyntaxKind.IntegerLiteral);
            while (separator.Kind == SyntaxKind.Comma && Check(SyntaxKind.Comma))
            {
                more.Add(Advance());
                more.Add(Expect(SyntaxKind.IntegerLiteral));
            }
        }

        return (number, separator, endNumber, [.. more], Expect(SyntaxKind.Dot));
    }

    /// <summary>LYS1041 — a repeat run (from its <c>|:</c> or <c>:|:</c>) that names no section
    /// before its first ending or its <c>:|</c>. Underlines the run's opening bar.</summary>
    private void ReportEmptyRepeatRun(TextSpan openingBar, bool withEnding) =>
        _diagnostics.Error(openingBar, DiagnosticCodes.EmptyRepeatBody, withEnding
            ? "A repeat with endings needs music before its first ending — the part every "
              + "pass plays: write a section after the repeat's opening bar, e.g. "
              + "'|: A [1. B] :| [2. C]'."
            : "This repeat has nothing to repeat: write a section between its bars, "
              + "e.g. '|: A :|'.");

    // A `~` or any word a section may be named (the same rule as ParseFormItem's reference
    // arm; the ending's own delimiters `]`, `-]` and `:|` are not words).
    private static bool IsEndingSectionStart(SyntaxToken token) =>
        token.Kind == SyntaxKind.Tilde || IsPartNameToken(token);

    /// <summary>One section of an ending: a plain or <c>~</c> reference, the same node the
    /// form body builds. A missing name is reported once and kept as an empty reference, so
    /// an ending always holds at least one section.</summary>
    private GreenNode ParseEndingSection()
    {
        if (Check(SyntaxKind.Tilde))
            return ParseSilentSectionReference();
        if (IsEndingSectionStart(Current))
            return ParseSectionReference();
        return new SectionReferenceGreen(Expect(SyntaxKind.Identifier), [], null);
    }

    /// <summary>
    /// Parse repeat block: |: ... :| or |: ... :|*3
    /// </summary>
    private FormRepeatBlockGreen ParseFormRepeatBlock()
    {
        int startPosition = _textPosition;
        var startBar = Expect(SyntaxKind.RepeatStartBar);

        var items = new List<GreenNode?>();

        // Parse items until :| — or until the first ending, which is the last thing before it.
        // ⚠️ AND STOP AT THE FORM'S OWN `}`. Without that stop an unclosed `|:` ate the rest
        // of the FILE looking for a `:|` that was never coming: `form { ~Body |: A }`
        // reported `}`, `score`, `{`, `staff`, `}` as five things "a form cannot hold" and
        // only then said "Expected RepeatEndBar, found EndOfFile" — five wrong errors before
        // the true one, and the score block declared garbage. Reported 2026-08-31 on
        // scratch/ベースタブLy/Venus.lys, where the author had moved the repeat's OPEN into
        // the form and left its `:|` in the section's music.
        // Every run — from the '|:', or from a ':|:' that opens the next — has to name a
        // section before it closes or reaches its first ending (LYS1041): the body is what
        // every pass plays, and a run with none repeats nothing.
        var runBar = startBar.Text.Length > 0
            ? new TextSpan(startPosition + startBar.LeadingTriviaWidth, startBar.Text.Length)
            : new TextSpan(startPosition, 1);
        bool runHasSection = false;

        while (!Check(SyntaxKind.RepeatEndBar) && !Check(SyntaxKind.EndOfFile)
               && !Check(SyntaxKind.CloseBrace))
        {
            // ':|:' back-to-back repeat: closes this repeat and immediately opens
            // the next, sharing one barline. Keep it as a divider token in the item
            // list; ProcessRepeatBlock expands it to ':|' + '|:' (which fuse into the
            // RepeatBoth glyph), so 'A |: B :|: C :|' == 'A |: B :| |: C :|'.
            if (Check(SyntaxKind.RepeatBothBar))
            {
                if (!runHasSection)
                    ReportEmptyRepeatRun(runBar, withEnding: false);
                runBar = new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length);
                runHasSection = false;
                items.Add(Advance());
                continue;
            }

            var item = ParseFormItem();
            if (item != null)
                items.Add(item);
            else
                Advance();
            if (item is SectionReferenceGreen or SilentSectionReferenceGreen)
                runHasSection = true;

            // The repeat barline stands BETWEEN the endings — |: … [1. D] :| [2. Outro] — so
            // the first ending closes the body and the next token has to be its ':|'. Anything
            // else there gets the ordinary "Expected" error below.
            if (item is FormAlternativeGreen)
            {
                if (!runHasSection)
                    ReportEmptyRepeatRun(runBar, withEnding: true);
                runHasSection = true; // reported once
                break;
            }
        }
        if (!runHasSection && Check(SyntaxKind.RepeatEndBar))
            ReportEmptyRepeatRun(runBar, withEnding: Peek(1).Kind == SyntaxKind.OpenBracket
                || (Peek(1).Kind == SyntaxKind.Asterisk && Peek(3).Kind == SyntaxKind.OpenBracket));

        // ⚠️ THE PAIRING USED TO CROSS THE FORM/MUSIC LINE IN ONE DIRECTION ONLY, and saying
        // so was the whole value of this message: a `|:` written in a SECTION could be closed
        // by a `:|` the form wrote (which is why LYS4017 is raised only after score
        // expansion), while the reverse never held, because a form repeat is a BRACKETED
        // construct. That one-sidedness stands again since 2026-11-15, when the music took
        // its repeat signs back (from 2026-08-31 to then a repeat could only be written here,
        // LYS1034, and neither direction existed).
        SyntaxToken endBar;
        if (Check(SyntaxKind.RepeatEndBar))
        {
            endBar = Advance();
        }
        else if (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // Stopped by an ending that something other than ':|' follows. The block ends
            // here, unclosed: what follows is read as ordinary form items, so no later
            // ending is taken as one of this repeat's.
            endBar = Expect(SyntaxKind.RepeatEndBar);
            return new FormRepeatBlockGreen(startBar, [.. items], endBar, null, null, null, []);
        }
        else
        {
            _diagnostics.Error(new TextSpan(startPosition, Math.Max(1, _textPosition - startPosition)),
                DiagnosticCodes.UnpairedRepeat,
                "this form repeat '|:' is never closed — add the matching ':|' before the "
                + "form's '}'. A repeat opens and closes in the form; a ':|' written in a "
                + "section's music does not close it.");
            endBar = new SyntaxToken(SyntaxKind.RepeatEndBar, "", null, null);
        }

        // Explicit play count, written ON the bar line: `:|*3`. The SAME spelling the inline
        // music stream takes (Parser.Music.cs ParseBarline), which is LilyPond's `R1*20`
        // multiplier idiom — one thing, one spelling, in both places it can be written.
        // ⚠️ IT WAS `x3` UNTIL 2026-08-03 AND COULD NEVER HAVE WORKED: the lexer reads `x3` as
        // ONE identifier, so the `Current.Text == "x"` test never matched and the count fell
        // through to the form's item list as a section reference nobody declared (LYS1005).
        // Two ParserTests wrote `:| x4` and passed the whole time, because they assert only that
        // nothing is a SYNTAX error and that the tree round-trips — never that the count
        // arrived. `*` also cannot begin an identifier, so `*3` has no such ambiguity to have.
        SyntaxToken? asterisk = null;
        SyntaxToken? repeatCount = null;
        if (Check(SyntaxKind.Asterisk))
        {
            asterisk = Advance();
            repeatCount = Expect(SyntaxKind.IntegerLiteral);
        }

        // Final ending after :| — "[2. A2]", so a structure repeat reads exactly like the
        // inline volta:
        //   |: Intro2 B C A2 [1. D] :| [2. Outro]
        GreenNode? finalAlternative = Check(SyntaxKind.OpenBracket) ? ParseVoltaBracket() : null;

        // A THIRD ENDING, AND A FOURTH: `:| [3. C]` again, as many times as it is written.
        // ⚠️ This arm exists because of LYS1034 (2026-08-31). The music stream could spell
        // `|: X | [1. A] :| [2. B] :| [3. C]` and the form could not — it took ONE ending
        // after its `:|` and dropped the rest, which then warned LYS6008 ("no repeat opens
        // this ending") and engraved as a plain reference. That was survivable only while
        // the music spelling existed. MEASURED before writing this: 13 of the author's 326
        // books and one tracked book (audit/lpreg/voltasky) write a third or later ending,
        // so banning the music spelling without this arm would have left them NO spelling.
        // ⚠️ …AND WITH NO ':|' BEFORE IT (owner's decision 2026-11-15, session 1256):
        // `|: A [1. B] :| [2. C] [3. D]` is three passes, as the same music written in a
        // section already was — an ending standing right after the run's last one can only be
        // a further pass. The ':|' the writer left out is put in as an EMPTY token, so every
        // reader of the block still finds the sign between two endings (the page draws it,
        // the twin and MusicXML write it, the MIDI goes back at it). Until then the block
        // ended with '[2.', and '[3.' was an ending no repeat opens (LYS6008): two passes and
        // D once — 11 books of the owner's corpus, each `\repeat volta 3` with three
        // alternatives in its LilyPond original.
        var furtherAlternatives = new List<GreenNode?>();
        while (finalAlternative != null
               && (Check(SyntaxKind.OpenBracket)
                   || (Check(SyntaxKind.RepeatEndBar) && Peek(1).Kind == SyntaxKind.OpenBracket)))
        {
            furtherAlternatives.Add(Check(SyntaxKind.RepeatEndBar)
                ? Advance()   // the ':|' between this ending and the next
                : new SyntaxToken(SyntaxKind.RepeatEndBar, "", null, null));
            furtherAlternatives.Add(ParseVoltaBracket());
        }

        return new FormRepeatBlockGreen(startBar, [.. items], endBar, finalAlternative, asterisk, repeatCount, [.. furtherAlternatives]);
    }

    /// <summary>
    /// Parse navigation mark: segno, fine, coda, dc, ds, etc.
    /// </summary>
    private NavigationMarkGreen ParseNavigationMark()
    {
        var first = Advance();

        // Single keyword: segno, fine, coda
        if (first.Kind is SyntaxKind.SegnoKeyword or SyntaxKind.FineKeyword or SyntaxKind.CodaKeyword)
        {
            return new NavigationMarkGreen(first);
        }

        // "to coda", two words — the one spelling (Lexer.GetKeywordKind's note on `to`).
        if (first.Kind == SyntaxKind.ToKeyword)
        {
            var coda = Expect(SyntaxKind.CodaKeyword);
            return new NavigationMarkGreen(first, coda);
        }

        // dc/ds alone or with "al fine/coda"
        if (first.Kind is SyntaxKind.DcKeyword or SyntaxKind.DsKeyword)
        {
            if (Check(SyntaxKind.AlKeyword))
            {
                var al = Advance();
                var target = Expect(SyntaxKind.FineKeyword, SyntaxKind.CodaKeyword);
                return new NavigationMarkGreen(first, al, target);
            }
            return new NavigationMarkGreen(first);
        }

        return new NavigationMarkGreen(first);
    }

    /// <summary>
    /// Parses a printable-score declaration: <c>score [Name] [options] { … }</c>.
    /// </summary>
    // The name is the score's own (`score another` writes <input>-another; the unnamed
    // score writes <input>); the form it plays is a `form` item in its body (2026-10-09).
    // Multiple `score` blocks emit multiple files, e.g. a full score plus part extracts.
    private RenderDeclarationGreen ParseRenderDeclaration()
    {
        var keyword = Expect(SyntaxKind.ScoreKeyword);

        SyntaxToken? scoreName = Check(SyntaxKind.OpenBrace)
            || Check(SyntaxKind.TransposeKeyword)
            || Check(SyntaxKind.PitchKeyword)
            || Check(SyntaxKind.StringLiteral)
            ? null : Advance();

        // A quoted name (`score "tab"`) is LYS0038. The token is kept, and its text reads as
        // the name when no bare one was written (RenderDeclarationSyntax.ScoreNameText), so
        // the error is the book's only complaint and the preview still picks the right score.
        SyntaxToken? quotedName = null;
        if (Check(SyntaxKind.StringLiteral))
        {
            int inkStart = _textPosition + Current.LeadingTriviaWidth;
            quotedName = Advance();
            string text = StringLiteral.Value(quotedName.Text);
            _diagnostics.Error(new TextSpan(inkStart, quotedName.Text.Length),
                DiagnosticCodes.ScoreNameQuoted,
                scoreName != null
                    ? $"A score has one name, a bare word: delete the quoted \"{text}\" — "
                      + $"'score {scoreName.Text}' is the name."
                    : $"A score's name is a bare word, not a string: write 'score {SyntaxFacts.ScoreNameFor(text)}'.");
        }

        // Optional per-score options, in either order: `transpose <pitch>` (stored as a
        // transpose property, the shape the part header uses) and `pitch transposed|concert`
        // (how this score prints a transposing part — Semantics.ConcertPitch).
        var options = new List<GreenNode?>();
        while (Check(SyntaxKind.TransposeKeyword) || Check(SyntaxKind.PitchKeyword))
            options.Add(Check(SyntaxKind.TransposeKeyword) ? ParsePartProperty() : ParsePitchDirective(page: true));

        var openBrace = Expect(SyntaxKind.OpenBrace);

        var items = ParseList(SyntaxKind.CloseBrace, ParseRenderItem);

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new RenderDeclarationGreen(keyword, scoreName, quotedName, [.. options], openBrace, [.. items], closeBrace);
    }


    /// <summary>
    /// Check if current token can be a part name: any bare word outside
    /// <see cref="SyntaxFacts.PartNameReservedVocabulary"/>.
    /// </summary>
    private bool IsPartNameStart() => IsPartNameToken(Current);

    // Delegates to the one home for the rule — the render nodes read the same predicate
    // when deciding which of their kept tokens are members (see SyntaxFacts).
    private static bool IsPartNameToken(SyntaxToken? token) =>
        token is { } t && SyntaxFacts.IsPartNameToken(t.Kind, t.Text);

    /// <summary>
    /// Whether the token AFTER the current one is a part name — the lookahead that reads a
    /// clef word or a tuning word before it as an override (<c>staff bass melody</c>,
    /// <c>tab bass5 melody</c>) rather than as the part itself (<c>staff bass</c>).
    /// </summary>
    /// <remarks>
    /// ⚠️ The selector word <c>as</c> is excluded by TEXT: it lexes as the Dutch A-flat, which
    /// is a bare word and so a legal part name since 2026-10-03, and without the exclusion
    /// <c>staff bass as lines 1</c> would read <c>bass</c> as a clef and <c>as</c> as the part.
    /// ⚠️ And <c>capo</c> with a number after it is the item's capo clause
    /// (<see cref="ConsumeStaffSound"/>, 2026-11-13), not a part: without the exclusion
    /// <c>tab gtr capo 2</c> would read <c>gtr</c> as a tuning and <c>capo</c> as the part.
    /// </remarks>
    private bool IsPartNameAhead() =>
        Peek(1) is { } next && IsPartNameToken(next)
        && !string.Equals(next.Text, "as", System.StringComparison.Ordinal)
        && !(next.Text == Semantics.CapoDirective.Keyword && Peek(2) is { Kind: SyntaxKind.IntegerLiteral });

    /// <summary>
    /// The token after the <c>-</c> in a hyphenated part-header value (<c>instrument
    /// piano-left</c>): any BARE WORD, whatever else that word is reserved for.
    /// </summary>
    /// <remarks>
    /// ⚠️ A separate predicate from <see cref="IsPartNameToken(SyntaxToken?)"/> on purpose.
    /// That one answers "may this word name a part?" and was standing in for this question
    /// until 2026-08-19, which made <c>voice-soprano</c> — a published preset that
    /// <c>GetInstrument</c> reads — impossible to write, while <c>voice-alto</c>,
    /// <c>voice-tenor</c> and <c>voice-bass</c> compiled because their tails are clef words
    /// and <c>soprano</c> is not. The rule asks the token's TEXT rather than its kind: what
    /// makes a tail legal is being a word, and no set of kinds says that without being
    /// re-checked every time a keyword is added. (The part-name rule asks the text too since
    /// 2026-10-03, but still refuses the structural keywords, which a preset's tail may be.)
    /// </remarks>
    private static bool IsHyphenatedValueTail(SyntaxToken? token) =>
        token is { } t && SyntaxFacts.IsBareWord(t.Text);

    /// <summary>
    /// Expect a part name: any bare word outside
    /// <see cref="SyntaxFacts.PartNameReservedVocabulary"/> (a clef word, a dynamic,
    /// <c>q</c>, a drum name … all qualify; owner's decision 2026-10-03).
    /// </summary>
    private SyntaxToken ExpectPartName()
    {
        if (IsPartNameStart())
            return Advance();

        // A name written with a leading digit — `phrase 2foo { … }` — lexes as an
        // IntegerLiteral GLUED to the name token (numbers are durations / scale
        // degrees, so the digit run splits off first). Report the real cause once
        // and RECOVER by consuming the whole `2foo` as the name: without this the
        // stray digit and identifier cascade into three more unrelated errors
        // ("expected {", "detached duration", "undefined variable 'foo'").
        if (Check(SyntaxKind.IntegerLiteral)
            && IsPartNameToken(Peek(1))
            && Current.TrailingTriviaWidth == 0 && Peek(1).LeadingTriviaWidth == 0)
        {
            // Span the combined ink `2foo` (skip the digit's leading trivia).
            int inkStart = _textPosition + Current.LeadingTriviaWidth;
            var digits = Advance();          // "2"
            var rest = Advance();            // "foo" (glued)
            var name = digits.Text + rest.Text;
            _diagnostics.Error(new TextSpan(inkStart, name.Length),
                DiagnosticCodes.NameStartsWithDigit,
                $"A name cannot start with a digit: '{name}' — a leading number is a "
                + "duration or scale degree in Lily#; start the name with a letter.");
            // Merge into one Identifier so the rest of the declaration parses cleanly
            // (leading trivia from the digit, trailing from the name — round-trips).
            return new SyntaxToken(SyntaxKind.Identifier, name,
                digits.LeadingTrivia, rest.TrailingTrivia);
        }

        // Report error. If a reserved word (voice/staff/time/…) was written where a
        // name belongs, name the actual word and flag it as reserved — clearer than
        // the internal token kind. The words are SyntaxFacts.PartNameReservedVocabulary,
        // the one list a writer can be pointed at.
        var span = new TextSpan(_textPosition, Current.FullWidth);
        string found = !string.IsNullOrEmpty(Current.Text) && char.IsLetter(Current.Text[0])
            ? $"'{Current.Text}', a reserved word — pick another name (the words a name "
              + $"cannot be: {string.Join(", ", SyntaxFacts.PartNameReservedVocabulary.Concat(SyntaxFacts.PartNameContextualWords))})"
            : $"'{Current.Kind}'";
        _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
            $"Expected a name, found {found}");

        // A word refused only by its CONTEXT (`as`) is a bare word the rest of the declaration
        // is written around: take it as the name so "part as { … }" says one thing, not
        // "music at the top level" for the A-flat the lexer also reads it as.
        if (SyntaxFacts.PartNameContextualWords.Contains(Current.Text, StringComparer.Ordinal))
        {
            var refused = Advance();
            return new SyntaxToken(SyntaxKind.Identifier, refused.Text, refused.LeadingTrivia, refused.TrailingTrivia);
        }

        // Zero-width missing token with NO trivia (Current keeps its own; borrowing it
        // here would double-count — see Expect).
        return new SyntaxToken(SyntaxKind.Identifier, "", null, null);
    }

    /// <summary>
    /// A NAME the lexer cannot read as one word — <c>part a1</c>, <c>part as1</c>,
    /// <c>voice s1 { }</c>, <c>phrase hc1 { }</c> — is reported once, as what it is, and read as
    /// the name for the rest of the parse (LYS0045). A pitch, a rest, a drum name and
    /// <c>q</c> take a glued duration, so the lexer hands <c>a1</c> over as the note
    /// <c>a</c> and the number <c>1</c>; until 2026-11-14 the declaration then said "Music
    /// cannot go at the top level" or "Expected 'OpenBrace', found 'RestS'" with a cascade
    /// behind it, and never that the name had been split (grammar evaluation 4).
    /// </summary>
    /// <remarks>
    /// Done on the token stream before the parse (as <see cref="StrokesNamesOf"/> reads its
    /// names), because the name is used far from where it is declared and each use would
    /// cascade on its own. A glued word + number is taken for a name in three places, none of
    /// which music can stand in: after a word that takes a name (<see cref="TakesAName"/>),
    /// before a <c>{</c>, and — for a name already refused — anywhere inside a
    /// <c>score</c> or <c>form</c>. In MUSIC the same letters stay the note they are: a
    /// phrase named <c>b1</c> cannot be referred to, which the one error says.
    /// The tree keeps the lexer's own tokens (<c>SyntaxTree.Tokens</c>), so an incremental
    /// reparse runs this again and an adopted node is checked against the merged stream.
    /// </remarks>
    private void AdoptNamesThatLexAsMusic()
    {
        // Pass 1: the sites that can only be a name, and what they spell.
        List<(int Start, int End)>? sites = null;
        HashSet<string>? names = null;
        for (int i = 0; i < _tokens.Count; i++)
        {
            int end = GluedNameRunEnd(i);
            if (end < 0) continue;
            if ((i > 0 && TakesAName(_tokens[i - 1].Kind))
                || (_tokens[end].Kind == SyntaxKind.OpenBrace && !OpensABeatRepeatsFigure(end)))
            {
                (sites ??= []).Add((i, end));
                (names ??= new HashSet<string>(StringComparer.Ordinal)).Add(GluedText(i, end));
            }
            i = end - 1;
        }
        if (sites is null || names is null) return;

        // Pass 2: merge them, and the refused names where a score or a form uses them.
        var merged = new List<SyntaxToken>(_tokens.Count);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        int site = 0, depth = 0, textPosition = 0;
        bool opener = false, inScoreOrForm = false;
        for (int i = 0; i < _tokens.Count; i++)
        {
            var token = _tokens[i];
            int end = GluedNameRunEnd(i);
            bool isSite = site < sites.Count && sites[site].Start == i;
            if (end >= 0 && (isSite || (inScoreOrForm && names.Contains(GluedText(i, end)))))
            {
                if (isSite) site++;
                string name = GluedText(i, end);
                if (reported.Add(name))
                    _diagnostics.Error(new TextSpan(textPosition + token.LeadingTriviaWidth, name.Length),
                        DiagnosticCodes.NameReadsAsMusic, NameReadsAsMusicMessage(name, token, _tokens[i + 1].Text));
                merged.Add(new SyntaxToken(SyntaxKind.Identifier, name, token.LeadingTrivia, _tokens[end - 1].TrailingTrivia));
                for (; i < end; i++) textPosition += _tokens[i].FullWidth;
                i = end - 1;
                continue;
            }

            switch (token.Kind)
            {
                case SyntaxKind.ScoreKeyword or SyntaxKind.FormKeyword when depth == 0: opener = true; break;
                case SyntaxKind.OpenBrace:
                    if (depth++ == 0) (inScoreOrForm, opener) = (opener, false);
                    break;
                case SyntaxKind.CloseBrace:
                    depth = Math.Max(0, depth - 1);
                    if (depth == 0) inScoreOrForm = false;
                    break;
            }
            merged.Add(token);
            textPosition += token.FullWidth;
        }
        _tokens.Clear();
        _tokens.AddRange(merged);
    }

    /// <summary>
    /// Whether the <c>{</c> at <paramref name="open"/> opens a beat repeat's figure: its
    /// <c>}</c> is followed by a <c>%</c> (<c>c4 { d8 e } %</c> — docs/percent-repeat-design.md
    /// §5). The one place music stands before a <c>{</c>: the note before the figure stays a
    /// note, where <c>a1 { … }</c> with no mark after it is a name that reads as music.
    /// </summary>
    private bool OpensABeatRepeatsFigure(int open)
    {
        int depth = 0;
        for (int i = open; i < _tokens.Count; i++)
        {
            if (_tokens[i].Kind == SyntaxKind.OpenBrace)
                depth++;
            else if (_tokens[i].Kind == SyntaxKind.CloseBrace && --depth == 0)
                return i + 1 < _tokens.Count && _tokens[i + 1].Kind == SyntaxKind.PercentMark;
        }
        return false;
    }

    /// <summary>The words a NAME follows, in a declaration or in a score's row.</summary>
    private static bool TakesAName(SyntaxKind kind) => kind is SyntaxKind.PartKeyword or SyntaxKind.PhraseKeyword
        or SyntaxKind.SectionKeyword or SyntaxKind.StrokesKeyword or SyntaxKind.VoiceKeyword or SyntaxKind.LyricsKeyword
        or SyntaxKind.ChordsKeyword or SyntaxKind.StaffKeyword or SyntaxKind.TabKeyword or SyntaxKind.OssiaKeyword;

    /// <summary>
    /// Where the run of GLUED word and number tokens starting at <paramref name="start"/>
    /// ends (exclusive), or -1 when the token there is not a word with a number glued to it.
    /// An ordinary identifier keeps its digits (<c>alto1</c> is one token), so a word the
    /// lexer split from its number is one that takes a duration: a pitch, a rest, a drum
    /// name, <c>q</c>.
    /// </summary>
    private int GluedNameRunEnd(int start)
    {
        static bool IsNumber(SyntaxToken t) => t.Kind == SyntaxKind.IntegerLiteral && t.Text.All(char.IsDigit);
        static bool IsWord(SyntaxToken t) => t.Kind != SyntaxKind.IntegerLiteral && SyntaxFacts.IsBareWord(t.Text) && char.IsLetter(t.Text[0]);
        bool Glued(int i) => _tokens[i - 1].TrailingTriviaWidth == 0 && _tokens[i].LeadingTriviaWidth == 0;

        if (start + 2 >= _tokens.Count || !IsWord(_tokens[start]) || !IsNumber(_tokens[start + 1]) || !Glued(start + 1))
            return -1;
        if (start > 0 && Glued(start) && (IsWord(_tokens[start - 1]) || IsNumber(_tokens[start - 1])))
            return -1;   // the middle of a longer run
        int end = start + 2;
        while (end < _tokens.Count - 1 && Glued(end) && (IsWord(_tokens[end]) || IsNumber(_tokens[end])))
            end++;
        return end;
    }

    private string GluedText(int start, int end)
    {
        var text = new System.Text.StringBuilder();
        for (int i = start; i < end; i++) text.Append(_tokens[i].Text);
        return text.ToString();
    }

    private static string NameReadsAsMusicMessage(string name, SyntaxToken word, string number)
    {
        string reading = word.Kind switch
        {
            SyntaxKind.RestS => $"the spacer rest '{word.Text}'",
            SyntaxKind.RestR => $"the rest '{word.Text}'",
            SyntaxKind.RestR_Full => $"the whole-bar rest '{word.Text}'",
            _ when SyntaxFacts.IsPitchKind(word.Kind) => $"the note '{word.Text}'",
            _ when word.Text == "q" => "the chord repetition 'q'",
            _ when Syntax.DrumNameRegistry.Contains(word.Text) => $"the drum '{word.Text}'",
            _ => $"the word '{word.Text}'",
        };
        return $"'{name}' cannot be a name: it reads as {reading} with the duration {number}. A name may not be "
            + "a note, a rest or a drum name followed by a number (a1, b1, as1, es2, s1, r2, hc1) - those are music "
            + "wherever they stand. Spell the name out so that it is one word: alto1, bari1, sop1, tbn1.";
    }

    private GreenNode? ParseRenderItem()
    {
        return Current.Kind switch
        {
            // Who sings in THIS score: over the top level's lines for the same part (Music.LyricSinger).
            SyntaxKind.Identifier when IsSingerDeclaration() => ParseSingerDeclaration(),
            // THIS score's text, over the top level's for the same place (docs/markdown-text-design.md).
            SyntaxKind.FencedText => new MarkdownTextGreen(Advance()),
            SyntaxKind.StaffKeyword => ParseStaffRender(),
            // `strokes NAME`: the strokes part's one-line staff (2026-11-01) — a staff item
            // under its own keyword (StaffRenderSyntax.IsStrokes).
            SyntaxKind.StrokesKeyword => ParseStaffRender(),
            SyntaxKind.ChordsKeyword => ParseChordRowRender(),
            SyntaxKind.LyricsKeyword => ParseLyricsRowRender(),
            SyntaxKind.GrandStaffKeyword => ParseGrandStaffRender(),
            SyntaxKind.StaffGroupKeyword => ParseGrandStaffRender(),
            SyntaxKind.ChoirStaffKeyword => ParseGrandStaffRender(),
            SyntaxKind.CondensedStaffKeyword => ParseCondensedStaffRender(),
            SyntaxKind.CombinedStaffKeyword => ParseCombinedStaffRender(),
            SyntaxKind.TabKeyword => ParseTabRender(),
            SyntaxKind.OssiaKeyword => ParseOssiaRender(),
            // A per-score header: `score { title "…" composer "…" staff … }`
            // restates the file's title/subtitle/composer/poet/arranger/copyright for THIS score only. Parsed as
            // the ordinary metadata node so it round-trips and keeps its source spans —
            // an unrecognised token here falls to ParseList's Advance(), which drops
            // the token's width and shifts every following source offset.
            SyntaxKind.TitleKeyword or SyntaxKind.ComposerKeyword
                or SyntaxKind.SubtitleKeyword or SyntaxKind.PoetKeyword
                or SyntaxKind.ArrangerKeyword or SyntaxKind.CopyrightKeyword => ParseMetadataDeclaration(),
            // `fonts NAME` / `paper NAME` — this score's reference to a named top-level
            // block, optionally with an override block of its own. Parsed by the same
            // functions as the declarations (the node is one shape; position says which
            // reading it gets), with the in-score flag choosing the shape errors.
            SyntaxKind.FontsKeyword => ParseFontDeclaration(inScore: true),
            SyntaxKind.PaperKeyword => ParsePaperDeclaration(inScore: true),
            // `layout NAME` — the third reference of that shape: THIS score's display
            // switches (Semantics.LayoutPlanReader), replacing the file's unnamed default.
            SyntaxKind.LayoutKeyword => ParseLayoutDeclaration(inScore: true),
            // `mix NAME` / `mix { … }` — the mix THIS score sounds with (Semantics.MixPlanReader).
            // Before the bare-part-name arm: a part named `mix` is rendered by `staff mix`.
            SyntaxKind.Identifier when Current.Text == Semantics.MixPlanReader.Keyword => ParseMixDeclaration(inScore: true),
            // `form Name` / `form { … }` — which form THIS score plays: a reference to a
            // named top-level form, or its own written in place.
            SyntaxKind.FormKeyword => ParseFormDeclaration(inScore: true),
            // The same drop this comment names, for the one keyword that reads most like it
            // belongs here: `using` includes a FILE, not a staff (LYS0029).
            SyntaxKind.UsingKeyword => ParseMisplacedUsing("a score"),
            _ when IsPartNameStart() => ParseMidiPartRender(),
            // Anything else: reported and KEPT (LYS0030) — the drop the comment four lines
            // above already named, now neither silent nor width-losing.
            // ⚠️ This vocabulary is the ONE list a writer actually reads — it arrives at the
            // moment of the mistake — so it has to name every branch above. It omitted the two
            // staff groups and the bare-part-name item, and advertised braces `ossia` does not
            // take, until DocKeywordListTests grew a machine for it.
            _ => ReportStrayItem("a score",
                    "A score body holds render items — 'staff NAME', 'tab NAME', 'strokes NAME', "
                    + "'grandStaff { … }', 'staffGroup { … }', 'choirStaff { … }', "
                    + "'condensedStaff { … }', 'combinedStaff { … }', 'ossia NAME', "
                    + "'chords NAME', 'lyrics NAME' — its own 'title'/'subtitle'/'composer'/'poet'/'arranger'/'copyright', "
                    + "'form NAME' or 'form { … }', a 'fonts' / 'paper' / 'layout' / 'mix' reference or "
                    + "block, and a bare part name to render that part to MIDI only.")
        };
    }

    /// <summary>
    /// Parse staff render: staff [clef] { partName }
    /// </summary>
    private StaffRenderGreen ParseStaffRender()
    {
        // staff [~] [clef] part ["display name"] [as lines N] [removeEmpty V]   (no braces; one `as`)
        // — or `strokes part …`, the strokes part's one-line staff (2026-11-01).
        var tokens = new List<SyntaxToken> { Check(SyntaxKind.StrokesKeyword) ? Advance() : Expect(SyntaxKind.StaffKeyword) };

        // `staff ~flute` suppresses the default instrument name label.
        if (Check(SyntaxKind.Tilde))
            tokens.Add(Advance());

        // A clef keyword followed by a part name is an override.
        if (IsClefKeyword() && IsPartNameAhead())
            tokens.Add(Advance());

        // A bare `staff` renders the file's unnamed part (SyntaxFacts.UnnamedPartName,
        // 2026-10-09): no name to expect. ⚠️ So a bare word after it is always the part.
        if (IsPartNameStart() && !(Current.Text == "sounds" && Peek(1)?.Text is "voice" or "instrument" or "both"))
            tokens.Add(Advance());

        // `staff flute "津田さん"` overrides the displayed instrument name. QUOTED ONLY
        // (2026-08-23, user-approved — GRAMMAR_AUDIT section 3.1): the bare form this
        // branch used to accept (`staff flute 津田さん`) was position-dependent, because a
        // ScoreItem may also be a BARE PART NAME — the MIDI-only part, played and never
        // engraved, beginning with no keyword at all. So `staff flute click` took `click`
        // as the label of flute's staff and the click track silently stopped being played;
        // GRAMMAR.md section 7 had to teach a word-order workaround. A trailing bare
        // identifier now falls through to the ScoreItem loop and reads as that MIDI-only
        // part reference — the meaning the grammar could never reach from this position.
        //
        // Measured 2026-08-21 across the 571 .lys in samples/ audit/ Fixtures/: the bare
        // form was written NOWHERE, and the quoted form nowhere either (the tests that use
        // a display name build their source in C#). The one pin was
        // ScoreRowFoldingTests.TheRetiredWithSpelling_ReadsAsADisplayNameAndARow —
        // `staff vocal with lyrics ja` degrading into a staff labelled "with" plus a row,
        // graceful decay of a retired, never-released clause; it now pins the new reading.
        if (Check(SyntaxKind.StringLiteral))
            tokens.Add(Advance());

        ConsumeStaffSelectors(tokens);
        ConsumeStaffSound(tokens);
        return new StaffRenderGreen([.. tokens]);
    }

    /// <summary>
    /// Parse chord-row render: <c>chords partName [as roman|names]</c> (places a
    /// chord part as a row, with an optional display selector).
    /// </summary>
    private ChordRowRenderGreen ParseChordRowRender()
    {
        var tokens = new List<SyntaxToken> { Expect(SyntaxKind.ChordsKeyword) };
        // A bare `chords` places the file's unnamed chord track (2026-10-09). ⚠️ So a bare
        // word right after it is always the track's name, never a MIDI-only part.
        if (IsPartNameStart() && !string.Equals(Current.Text, "as", System.StringComparison.Ordinal)
            && !IsChordRowFor() && !IsChordRowPlays() && !IsChordRowSilent())
            tokens.Add(Advance());
        // `chords prog for tp`: this row prints the chords as tp's player reads them on this
        // page (Semantics.ChordTrackPitch.ReaderOfRow) — before or after the `as` selector.
        // `chords prog plays rhythm` (2026-11-01): the row's chords sound at the strokes part's
        // strokes, whose one-line staff stands under the row — the same places as `for`.
        ConsumeChordRowFor(tokens);
        ConsumeChordRowPlays(tokens);
        ConsumeAsSelector(tokens);
        ConsumeChordRowFor(tokens);
        ConsumeChordRowPlays(tokens);
        // `chords harmony silent` (2026-11-23): printed, not sounded — the item's last word.
        if (IsChordRowSilent())
            tokens.Add(Advance());
        return new ChordRowRenderGreen([.. tokens]);
    }

    // `silent` in a chords row is always the word (a row cannot be placed by the name `silent`).
    private bool IsChordRowSilent()
        => Check(SyntaxKind.Identifier) && Current.Text == SyntaxFacts.ChordRowSilentWord;

    private bool IsChordRowPlays()
        => Check(SyntaxKind.Identifier) && Current.Text == SyntaxFacts.ChordRowPlaysWord
           && Peek(1) is { } next && IsPartNameToken(next);

    private void ConsumeChordRowPlays(List<SyntaxToken> tokens)
    {
        if (!(Check(SyntaxKind.Identifier) && Current.Text == SyntaxFacts.ChordRowPlaysWord))
            return;
        tokens.Add(Advance());
        tokens.Add(ExpectPartName());
    }

    private bool IsChordRowFor()
        => Check(SyntaxKind.Identifier) && Current.Text == Semantics.ChordTrackPitch.ForWord
           && Peek(1) is { } next && IsPartNameToken(next);

    private void ConsumeChordRowFor(List<SyntaxToken> tokens)
    {
        if (!(Check(SyntaxKind.Identifier) && Current.Text == Semantics.ChordTrackPitch.ForWord))
            return;
        tokens.Add(Advance());
        tokens.Add(ExpectPartName());
    }

    /// <summary>Consumes an optional <c>as WORD</c> selector, appending its two tokens.
    /// Shared by the chord display mode (<c>as roman | names</c>) and the tab
    /// style (<c>as numbers | full</c>). NB: <c>as</c> also lexes as the Dutch A-flat
    /// pitch, so match it by TEXT, not token kind; the mode word follows. This position
    /// (right after the target name) is unambiguous — a bare pitch there is meaningless —
    /// so the match is safe.</summary>
    private void ConsumeAsSelector(List<SyntaxToken> tokens)
    {
        if (string.Equals(Current.Text, "as", System.StringComparison.Ordinal) && Peek(1) != null)
        {
            tokens.Add(Advance()); // as
            tokens.Add(Advance()); // roman | names
        }
    }

    /// <summary>
    /// Consumes the optional presentation selectors of a staff or ossia render item: ONE
    /// <c>as</c>, then any of <c>lines N</c> and <c>removeEmpty true|all|false</c>, in any
    /// order (<c>staff m as lines 1 removeEmpty all</c>). Both are properties of THIS
    /// rendering, not of the part: the line count moved off the part header on 2026-08-19
    /// and hara-kiri on 2026-09-08 (user decisions), because the same part prints five-lined
    /// in the full score and one-lined in a lead sheet, and hides its empty systems in the
    /// full score while its own part sheet never hides — LilyPond's
    /// <c>\RemoveEmptyStaves</c> is likewise a context mod written in the score's
    /// <c>\layout</c> or a staff's <c>\with</c>, never on the music
    /// (LILYPOND-REF: ly/context-mods-init.ly — RemoveEmptyStaves / RemoveAllEmptyStaves).
    /// Matched by TEXT like <see cref="ConsumeAsSelector"/>: <c>as</c> also lexes as the
    /// Dutch A-flat pitch, and the selector words are ordinary words, not keywords. The
    /// range check keeps the part-header era's message word for word (SymbolCaseValidator's
    /// CheckWholeNumber, retired with the property), and the <c>removeEmpty</c> vocabulary is
    /// read from its one home (<see cref="Semantics.SymbolCaseValidator.RemoveEmptyValueVocabulary"/>),
    /// Ordinal like every other symbol.
    /// </summary>
    private void ConsumeStaffSelectors(List<SyntaxToken> tokens, bool ossia = false)
    {
        if (!string.Equals(Current.Text, "as", System.StringComparison.Ordinal)
            || Peek(1) is null)
            return;

        tokens.Add(Advance()); // as
        bool any = false;
        while (true)
        {
            if (string.Equals(Current.Text, "lines", System.StringComparison.Ordinal))
            {
                tokens.Add(Advance()); // lines
                string valueText = Check(SyntaxKind.IntegerLiteral) ? Current.Text : "";
                if (!(int.TryParse(valueText, out int n)
                    && n >= Semantics.LanguageVocabulary.MinStaffLines
                    && n <= Semantics.LanguageVocabulary.MaxStaffLines))
                    _diagnostics.Error(
                        new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
                        DiagnosticCodes.UnknownSymbolCase,
                        $"'{Current.Text}' is not a staff-line count. 'lines' takes a whole number " +
                        $"from {Semantics.LanguageVocabulary.MinStaffLines} to {Semantics.LanguageVocabulary.MaxStaffLines}.");
                if (Check(SyntaxKind.IntegerLiteral))
                    tokens.Add(Advance()); // N
                any = true;
                continue;
            }
            // (A bare word in the value slot is consumed even when unknown, so a typo is
            // reported once there and not a second time as a MIDI-only part reference.)
            if (ConsumeRemoveEmpty(tokens))
            {
                any = true;
                continue;
            }
            // `pitch transposed|concert`: how THIS staff prints its part — for the player or as
            // it sounds — over the score's own `pitch` (owner's decision 2026-10-11:
            // Semantics.ConcertPitch.PageMode).
            if (string.Equals(Current.Text, Semantics.ConcertPitch.Property, System.StringComparison.Ordinal))
            {
                var pitchSpan = new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length);
                tokens.Add(Advance()); // pitch
                // An ossia prints its part as the part's staff does: a second answer here
                // would be one the page cannot draw beside the first.
                if (ossia)
                    _diagnostics.Error(
                        pitchSpan,
                        DiagnosticCodes.UnknownSymbolCase,
                        "An ossia prints its part the way the part's staff does - write 'as pitch …' on that staff.");
                var modes = Semantics.ConcertPitch.PageModes;
                if (!modes.Contains(Current.Text, System.StringComparer.Ordinal))
                    _diagnostics.Error(
                        new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
                        DiagnosticCodes.UnknownSymbolCase,
                        Semantics.ConcertPitch.MisplacedMessage(Current.Text, page: true)
                        ?? $"'{Current.Text}' is not a pitch mode. A staff's 'pitch' takes " +
                           $"{string.Join(" or ", modes)}.");
                if (Check(SyntaxKind.Identifier))
                    tokens.Add(Advance()); // transposed | concert
                any = true;
                continue;
            }
            // A second `as` before another selector (`as pitch transposed as lines 1`): one `as`
            // takes them all (owner's decision 2026-10-24, LYS0042). Said once, here, and read
            // past, so the selector after it counts and is not reported as a stray item.
            if (any && string.Equals(Current.Text, "as", System.StringComparison.Ordinal)
                && Peek(1) is { } afterAs
                && (afterAs.Text is "lines" or "removeEmpty"
                    || string.Equals(afterAs.Text, Semantics.ConcertPitch.Property, System.StringComparison.Ordinal)))
            {
                _diagnostics.Error(
                    new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
                    DiagnosticCodes.RepeatedStaffSelectorAs,
                    $"One 'as' takes every selector after it - delete this 'as' and write '{afterAs.Text} …' "
                    + "after the first: 'as pitch transposed lines 1'.");
                tokens.Add(Advance()); // the extra as
                continue;
            }
            break;
        }
        if (!any)
            _diagnostics.Error(
                new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
                DiagnosticCodes.UnknownSymbolCase,
                $"'{Current.Text}' is not a staff selector. 'as' takes 'lines N' " +
                $"({Semantics.LanguageVocabulary.MinStaffLines}..{Semantics.LanguageVocabulary.MaxStaffLines}), " +
                "'removeEmpty true|all|false' and/or 'pitch transposed|concert'.");
    }

    /// <summary>
    /// Parse lyrics-row render: <c>lyrics partName [on partName]</c> (prints a lyrics part as
    /// a row; the optional <c>on</c> names the melody THIS ROW follows).
    /// </summary>
    private LyricsRowRenderGreen ParseLyricsRowRender()
    {
        var tokens = new List<SyntaxToken> { Expect(SyntaxKind.LyricsKeyword) };
        // A bare `lyrics` places the file's unnamed track (SyntaxFacts.UnnamedLyricsName,
        // 2026-10-09). ⚠️ So a bare word right after it is always the track's name.
        if (IsPartNameStart() && !IsRowOnClause())
            tokens.Add(Advance());
        // A string in the name's place is a syllable printed under every note (owner's decision
        // 2026-11-18; Music.GeneratedLyrics.IsSyllable): `lyrics "la" on sop`.
        else if (Check(SyntaxKind.StringLiteral))
            tokens.Add(ParseSyllable("lyrics \"la\" on PART"));
        if (IsRowOnClause())
        {
            tokens.Add(Advance());
            tokens.Add(ExpectPartName());
        }
        return new LyricsRowRenderGreen([.. tokens]);
    }

    /// <summary>
    /// Parse a bracket/brace staff-group render: grandStaff / staffGroup /
    /// choirStaff { staff staff ... }. The leading keyword (already the current
    /// token) is kept on the green node so the collector can pick the group type.
    /// A `condensedStaff { … }` / `combinedStaff { … }` is a member too: each
    /// engraves one staff. A `lyrics NAME` row is a member too (score = a vertical stack of bands,
    /// inside a group as outside): a bound row under the staff it sings folds
    /// into that staff's verses (RenderSpecParser.FoldAdjacentRows), which is
    /// how a chorale writes the words between the sopranos and the altos.
    /// A row that sings no adjacent staff is LYS6012 (validator). Anything else
    /// is LYS6011, reported at the member for the reason recorded on
    /// ParseBarePartNameMembers, and its tokens are KEPT (width-preserving).
    /// </summary>
    private GrandStaffRenderGreen ParseGrandStaffRender()
    {
        var grandStaffKeyword = Advance(); // grandStaff | staffGroup | choirStaff
        var openBrace = Expect(SyntaxKind.OpenBrace);

        var members = new List<GreenNode>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            if (Check(SyntaxKind.StaffKeyword))
            {
                members.Add(ParseStaffRender());
                continue;
            }
            if (Check(SyntaxKind.LyricsKeyword))
            {
                members.Add(ParseLyricsRowRender());
                continue;
            }
            // A condensed or combined staff ENGRAVES ONE STAFF, however many parts it
            // carries, so it is a member of a group exactly as a `staff` item is — the
            // woodwind bracket over `condensedStaff { fl1 fl2 }` and `staff ob`
            // (user decision, session 376). The group's model reads it as one staff
            // (GrandStaffSpec.Members), so nothing below the parser learns about nesting.
            if (Check(SyntaxKind.CondensedStaffKeyword))
            {
                members.Add(ParseCondensedStaffRender());
                continue;
            }
            if (Check(SyntaxKind.CombinedStaffKeyword))
            {
                members.Add(ParseCombinedStaffRender());
                continue;
            }
            // A group inside a group — the piano inside the orchestra's bracket, the violins'
            // sub-bracket inside the strings — of any type, at any depth, drawn as WRITTEN: each
            // delimiter stands left of the one around it (user decision, session 376, "respect
            // the .lys the user wrote"; LilyPond draws every such nesting the same way).
            if (Check(SyntaxKind.GrandStaffKeyword) || Check(SyntaxKind.StaffGroupKeyword)
                || Check(SyntaxKind.ChoirStaffKeyword))
            {
                members.Add(ParseGrandStaffRender());
                continue;
            }

            _diagnostics.Error(
                new TextSpan(_textPosition, Current.FullWidth),
                DiagnosticCodes.StaffGroupBadMember,
                $"'{grandStaffKeyword.Text}' cannot contain '{Current.Text}' — a staff group "
                + "holds 'staff NAME', 'condensedStaff { … }' and 'combinedStaff { … }' items, "
                + "'grandStaff', 'staffGroup' and 'choirStaff' groups and, between them, "
                + "'lyrics NAME' rows. "
                + "A chords row stands above the group, outside the braces.");

            // Keep the offending tokens (the whole ITEM — its bare tokens, then a
            // braced body if it has one) so the report is one per item, not one
            // per token — and a bare Advance() would drop their width and shift
            // every later source offset (see ParseBarePartNameMembers).
            members.Add(Advance());
            while (!Check(SyntaxKind.StaffKeyword) && !Check(SyntaxKind.LyricsKeyword)
                && !Check(SyntaxKind.CondensedStaffKeyword) && !Check(SyntaxKind.CombinedStaffKeyword)
                && !Check(SyntaxKind.GrandStaffKeyword) && !Check(SyntaxKind.StaffGroupKeyword)
                && !Check(SyntaxKind.ChoirStaffKeyword)
                && !Check(SyntaxKind.OpenBrace) && !Check(SyntaxKind.CloseBrace)
                && !Check(SyntaxKind.EndOfFile))
            {
                members.Add(Advance());
            }
            if (Check(SyntaxKind.OpenBrace))
            {
                int depth = 0;
                do
                {
                    if (Check(SyntaxKind.OpenBrace)) depth++;
                    else if (Check(SyntaxKind.CloseBrace)) depth--;
                    members.Add(Advance());
                }
                while (depth > 0 && !Check(SyntaxKind.EndOfFile));
            }
        }

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new GrandStaffRenderGreen(grandStaffKeyword, openBrace, [.. members], closeBrace);
    }

    /// <summary>
    /// Parse a condensed-staff render: <c>condensedStaff { partA partB … }</c>.
    /// </summary>
    /// <remarks>
    /// The members are BARE part names, like <c>tab m</c> / <c>ossia m</c> / <c>chords p</c>
    /// and unlike <c>grandStaff { staff a staff b }</c> — a grand staff really does contain
    /// staves, while everything written here ends up as a VOICE of the one staff that comes
    /// out. Source order is voice order: the first part is voice 1 (stems up), exactly as the
    /// first block of a <c>voice { … } { … }</c> span.
    /// The arity rule (two or more) is enforced semantically, not here, so a half-typed
    /// <c>condensedStaff { fl1 }</c> still produces a tree for the editor.
    /// A clef word before the brace (<c>condensedStaff bass { vla vc }</c>) is the staff's
    /// clef, as in <c>staff bass x</c> (owner's decision 2026-10-13, grammar feedback B7):
    /// the brace that must follow makes it unambiguous, part names living inside.
    /// One or two strings before the brace name the staff (<see cref="ParseSharedStaffNames"/>).
    /// </remarks>
    private CondensedStaffRenderGreen ParseCondensedStaffRender()
    {
        var keyword = Expect(SyntaxKind.CondensedStaffKeyword);
        var clef = ParseSharedStaffClef();
        var names = ParseSharedStaffNames();
        var openBrace = Expect(SyntaxKind.OpenBrace);
        var partNames = ParseBarePartNameMembers(
            "condensedStaff", DiagnosticCodes.CondensedStaffBadMember,
            "Everything inside becomes a VOICE of the one staff it produces, and a staff or "
            + "a group of staves is not a voice.");
        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new CondensedStaffRenderGreen(keyword, clef, names, openBrace, [.. partNames], closeBrace);
    }

    /// <summary>The optional clef word of <c>condensedStaff bass { … }</c> /
    /// <c>combinedStaff bass { … }</c>: taken only when the brace — or the staff's name, which
    /// stands between the two (<c>condensedStaff bass "Vc. / Cb." { … }</c>) — follows it.</summary>
    private SyntaxToken? ParseSharedStaffClef() =>
        IsClefKeyword() && Peek(1).Kind is SyntaxKind.OpenBrace or SyntaxKind.StringLiteral ? Advance() : null;

    /// <summary>The name a condensed or combined staff prints, before its brace: none, one string
    /// (the first system's name) or two (the short name of the later systems after it) — the
    /// order of <c>part vn1 "Violin I" "Vn. I"</c> (owner's decision 2026-11-15, grammar
    /// evaluation 4). A third string is left for the brace's own "expected" error.</summary>
    private SyntaxToken[] ParseSharedStaffNames()
    {
        var names = new List<SyntaxToken>(2);
        while (names.Count < 2 && Check(SyntaxKind.StringLiteral))
            names.Add(Advance());
        return [.. names];
    }

    /// <summary>
    /// Parse a combined-staff render: <c>combinedStaff { partA partB }</c>.
    /// </summary>
    /// <remarks>
    /// Same shape as <see cref="ParseCondensedStaffRender"/> — bare part names, one staff
    /// out. The arity (exactly two) is enforced semantically so a half-typed
    /// <c>combinedStaff { fl1 }</c> still produces a tree for the editor. A clef word may
    /// stand before the brace, as for the condensed staff.
    /// </remarks>
    private CombinedStaffRenderGreen ParseCombinedStaffRender()
    {
        var keyword = Expect(SyntaxKind.CombinedStaffKeyword);
        var clef = ParseSharedStaffClef();
        var names = ParseSharedStaffNames();
        var openBrace = Expect(SyntaxKind.OpenBrace);
        var partNames = ParseBarePartNameMembers(
            "combinedStaff", DiagnosticCodes.CombinedStaffBadMember,
            "It combines two PARTS — it has to see each part's own music to decide, moment "
            + "by moment, whether they are playing the same thing.");
        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new CombinedStaffRenderGreen(keyword, clef, names, openBrace, [.. partNames], closeBrace);
    }

    /// <summary>
    /// The body shared by <c>condensedStaff</c> and <c>combinedStaff</c>: bare part names
    /// until the closing brace, with anything else reported and skipped.
    /// </summary>
    /// <remarks>
    /// A non-part member is reported HERE rather than left to the brace mismatch: stopping
    /// the loop and failing on the missing '}' produces "Expected 'CloseBrace'", which
    /// describes the parser's predicament and not the writer's mistake.
    /// <c>condensedStaff { staff a staff b }</c> is the first thing a grandStaff user tries,
    /// so it has to answer well.
    /// </remarks>
    private List<SyntaxToken> ParseBarePartNameMembers(
        string containerName, string diagnosticCode, string why)
    {
        var members = new List<SyntaxToken>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            if (IsPartNameStart())
            {
                members.Add(ExpectPartName());
                continue;
            }

            _diagnostics.Error(
                new TextSpan(_textPosition, Current.FullWidth),
                diagnosticCode,
                $"'{containerName}' cannot contain '{Current.Text}' — write bare part names, "
                + $"e.g. {containerName} {{ flute1 flute2 }}. " + why);

            // Pass over the offending item — the keyword, then a braced body if it has one
            // — but KEEP every token it spans.
            // ⚠️ Reporting is not enough: consuming these with a bare Advance() dropped
            // their WIDTH, so every source offset after the block shifted left and the
            // preview's click-to-jump landed short (measured — a `condensedStaff { staff
            // fl1 staff fl2 }` lost the two `staff ` words and moved a later score's title
            // data-pos off its string). The tokens are kept as members of the green node
            // and filtered out where the names are read (SyntaxFacts.IsPartNameToken
            // in CondensedStaffRenderSyntax / CombinedStaffRenderSyntax), so they cost
            // nothing but the width they are here to preserve.
            members.Add(Advance());
            if (Check(SyntaxKind.OpenBrace))
            {
                int depth = 0;
                do
                {
                    if (Check(SyntaxKind.OpenBrace)) depth++;
                    else if (Check(SyntaxKind.CloseBrace)) depth--;
                    members.Add(Advance());
                }
                while (depth > 0 && !Check(SyntaxKind.EndOfFile));
            }
        }
        return members;
    }

    private bool IsClefKeyword() => SyntaxFacts.IsClefKeyword(Current.Kind);

    /// <summary>
    /// Parse ossia render: ossia [clef] partName — bare, exactly like staff
    /// (the braces of the old form only ever held the one name).
    /// LILYPOND-REF: ly/engraver-init.ly — ossia staves use reduced fontSize
    /// </summary>
    private OssiaRenderGreen ParseOssiaRender()
    {
        var tokens = new List<SyntaxToken> { Expect(SyntaxKind.OssiaKeyword) };

        // A clef keyword followed by a part name is an override; alone it IS
        // the part name (clef words are legal part names, as for staff).
        if (IsClefKeyword() && IsPartNameAhead())
            tokens.Add(Advance());

        tokens.Add(ExpectPartName());
        ConsumeStaffSelectors(tokens, ossia: true);
        return new OssiaRenderGreen([.. tokens]);
    }

    /// <summary>
    /// Parse tab render: <c>tab [tuning] part [as numbers|full]</c>. The tuning is a word, or
    /// a quoted list of open strings (<c>tab "d, a, d g a d'" gtr</c>, owner-approved 2026-11-13).
    /// </summary>
    /// <remarks>
    /// ⚠️ TWO WORDS BEFORE THE SELECTOR ARE KEPT AS WRITTEN AND NOT NAMED HERE. Which of
    /// them is the tuning and which the part depends on what the file DECLARES —
    /// <c>tab bass click</c> is part <c>bass</c>'s tab plus the MIDI-only part <c>click</c>
    /// when a part named <c>bass</c> exists, and the <c>bass</c> tuning over part
    /// <c>click</c> when none does (owner's decision 2026-10-03, after a book whose bass tab
    /// silently drew the click track's notes). A parser sees one token at a time and the
    /// declarations may come after the score, so the reading is the node's
    /// (<see cref="TabRenderSyntax.PartToken"/>), against the whole tree.
    /// </remarks>
    private TabRenderGreen ParseTabRender()
    {
        // tab [tuning] part   (tuning optional; no braces)
        var tokens = new List<SyntaxToken> { Expect(SyntaxKind.TabKeyword) };

        // A bare word followed by another bare word: the first is a tuning override or the
        // part (the node decides), the second the part or a MIDI-only part. A lone word is
        // the part and the tuning comes from the part definition.
        if (IsPartNameStart() && IsPartNameAhead())
            tokens.Add(Advance());
        // …or a CUSTOM tuning, in the tuning's place: a quoted list of the open strings
        // (`tab "d, a, d g a d'" gtr`, owner-approved 2026-11-13, grammar evaluation 3). A
        // quoted thing cannot be a part, so the node reads it as the tuning whatever the file
        // declares (TabRenderSyntax.TuningToken); what it spells is CustomTuningValidator's.
        else if (Current.Kind == SyntaxKind.StringLiteral)
            tokens.Add(Advance());

        // A bare `tab` renders the file's unnamed part (2026-10-09).
        if (IsPartNameStart() && !string.Equals(Current.Text, "as", System.StringComparison.Ordinal))
            tokens.Add(Advance());
        ConsumeTabSelectors(tokens);
        ConsumeStaffSound(tokens);
        return new TabRenderGreen([.. tokens]);
    }

    /// <summary>
    /// A tab's selectors after ONE <c>as</c>, in any order: the style (<c>numbers | full</c>) and
    /// the octave the tab is played in (<c>8va | 8vb | 15ma | 15mb</c>, owner's decision
    /// 2026-10-28 — <c>tab bass5 melody as 8vb numbers</c>), the shape of a staff's
    /// <c>as lines 1 removeEmpty all</c>. A first word that is neither is still taken, so
    /// TabRenderVocabularyValidator names it rather than the score's stray-item report.
    /// </summary>
    private void ConsumeTabSelectors(List<SyntaxToken> tokens)
    {
        if (!string.Equals(Current.Text, "as", System.StringComparison.Ordinal) || Peek(1) == null)
            return;
        tokens.Add(Advance()); // as
        // …and hara-kiri, as a staff's (`tab bass as removeEmpty true`, owner's request
        // 2026-11-20): the same word and values, read the same way (ConsumeRemoveEmpty).
        if (!ConsumeRemoveEmpty(tokens))
            tokens.Add(Advance()); // the first word, known or not
        while (true)
        {
            if (Semantics.TabRenderVocabularyValidator.IsSelectorWord(Current.Text))
                tokens.Add(Advance());
            else if (!ConsumeRemoveEmpty(tokens))
                break;
        }
    }

    /// <summary><c>removeEmpty true|all|false</c> at the cursor, consumed with its value: a
    /// staff's selector, and a tab's (2026-11-20). An unknown value is reported here and still
    /// consumed when it is a bare word, so a typo is said once. False when the word is not there.</summary>
    private bool ConsumeRemoveEmpty(List<SyntaxToken> tokens)
    {
        if (!string.Equals(Current.Text, "removeEmpty", System.StringComparison.Ordinal))
            return false;
        tokens.Add(Advance()); // removeEmpty
        var known = Semantics.SymbolCaseValidator.RemoveEmptyValueVocabulary;
        if (!known.Contains(Current.Text, System.StringComparer.Ordinal))
            _diagnostics.Error(
                new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
                DiagnosticCodes.UnknownSymbolCase,
                $"Unknown removeEmpty '{Current.Text}'. removeEmpty values are case-sensitive; known: " +
                $"{string.Join(", ", known)}.");
        if (Check(SyntaxKind.Identifier))
            tokens.Add(Advance()); // true | all | false
        return true;
    }

    /// <summary>
    /// Parse MIDI part render: a BARE PART NAME and nothing else — GRAMMAR §7's
    /// <c>ScoreItem = … | PartRef</c>, the part played to MIDI and never engraved.
    /// </summary>
    /// <remarks>
    /// ⚠️ It also consumed <c>instrument X</c> / <c>octave N</c> pairs, repeatedly, until
    /// 2026-09-12 — a leftover of the retired <c>instrument:25</c> colon era (the shape the
    /// node's own comment still described, and the reason <see cref="ConsumeRejectedColon"/>
    /// was called from here). They were DEAD, measured three ways: nothing read them
    /// (<c>MidiPartRenderSyntax</c> exposes only its name), <c>MidiExporter</c> takes both
    /// from the PART's properties, and six spellings exported identical notes, timbres and
    /// channels. GRAMMAR §7 never listed them.
    /// ⚠️ Removing them is safe to the letter: all 27,095 <c>.lys</c> files on this machine
    /// were parsed — the tracked corpus, the audit books and the owner's own scratch corpus
    /// — and of the 128 MIDI-only rows in them, NOT ONE carries an option (2026-09-12).
    /// Owner's call, on the standing rule that a pre-release language owes no compatibility
    /// to a spelling nobody writes. The words now fall to the score body's stray-item
    /// report (LYS0030), which names what a score body does hold.
    /// </remarks>
    private MidiPartRenderGreen ParseMidiPartRender()
        => new(ExpectPartName(), []);
}
