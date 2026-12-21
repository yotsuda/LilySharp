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
    // ========== Repeat and Parallel ==========

    private RepeatExpressionGreen ParseRepeatExpression()
    {
        int startPos = _textPosition;
        var repeatKeyword = Expect(SyntaxKind.RepeatKeyword);

        // The repeat kind is a plain word — tremolo (SyntaxFacts.RepeatKindVocabulary) — read
        // by its text, not by a keyword kind.
        SyntaxToken repeatType;
        if (Check(SyntaxKind.Identifier))
        {
            repeatType = Advance();

            // LilyPond's `\repeat volta` is not a `repeat` kind: a repeat that changes the
            // playing order is written with the repeat bar lines. Say so where the word
            // stands, and go on parsing the count and the body so nothing cascades.
            // ⚠️ THE HINT NAMES SPELLINGS THE COMPILER TAKES, and it has to: from 2026-08-31
            // to 2026-11-15 (LYS1034, form-only) it named the form alone, after a version
            // that advertised the then-refused '[1. …] [2. …]' in the music — an error
            // message advertising an error. The music's spelling is first now: the writer is
            // looking at bars.
            if (repeatType.Text == "volta")
            {
                var voltaSpan = new TextSpan(startPos, Math.Max(1, _textPosition - startPos));
                _diagnostics.Error(voltaSpan, DiagnosticCodes.LilyPondRepeatVolta,
                    "'repeat volta' is LilyPond's spelling. In Lily# a repeat is written with "
                    + "repeat bar lines round the bars: '|: c4 d e f :|' (explicit count "
                    + "':|*N', volta endings '|: … [1. … :| [2. … ]'). Whole sections repeat "
                    + "in the form: 'form { |: A :| }'.");
            }
            // Any other word that is not a repeat kind: said at the word, and the count and the
            // body parsed as for a known one (the readers take the body once), so nothing cascades.
            else if (!Syntax.SyntaxFacts.RepeatKindVocabulary.Contains(repeatType.Text))
            {
                var wordSpan = new TextSpan(_textPosition - repeatType.Width - repeatType.TrailingTriviaWidth,
                    Math.Max(1, repeatType.Width));
                _diagnostics.Error(wordSpan, DiagnosticCodes.ExpectedToken,
                    $"Unknown repeat type '{repeatType.Text}': a repeat takes "
                    + $"{string.Join(", ", Syntax.SyntaxFacts.RepeatKindVocabulary)} ('repeat tremolo 8 {{ c32 }}'). "
                    + "Bars played again go between repeat bar lines, '|: c4 d e f :|'; a bar repeated "
                    + "as a sign is a percent mark after it, 'c4 d e f | % |'.");
            }
        }
        else
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                $"Expected repeat type ({string.Join(", ", Syntax.SyntaxFacts.RepeatKindVocabulary)})");
            // Missing token: zero-width so root.FullWidth == text.Length holds
            // (matches Expect); the diagnostic above already reported the error.
            repeatType = new SyntaxToken(SyntaxKind.Identifier, "", null, null);
        }

        // Expect count
        var count = ExpectCount("'repeat' needs a count of at least 1, such as 'repeat unfold 2 { … }'.");

        // Parse body
        var body = ParseMusicBlock();

        return new RepeatExpressionGreen(repeatKeyword, repeatType, count, body);
    }

    /// <summary>Tracks whether the parser is inside a voice { } body, so a
    /// nested voice keyword can be flagged (it would silently become a
    /// parallel SIBLING voice, not an inner one).</summary>
    private int _voiceBodyDepth;

    /// <summary>drummap { hh: position 6 notehead x … } — the body is stored
    /// token-for-token; the red node reads the entries.</summary>
    private DrummapDeclarationGreen ParseDrummapDeclaration()
    {
        var keyword = Expect(SyntaxKind.DrummapKeyword);
        var open = Expect(SyntaxKind.OpenBrace);
        var tokens = new List<GreenNode?>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
            tokens.Add(Advance());
        var close = Expect(SyntaxKind.CloseBrace);
        return new DrummapDeclarationGreen(keyword, open, [.. tokens], close);
    }

    /// <summary>Flags a voice block opened INSIDE another voice's body, then
    /// recovers by INLINING its content into the enclosing voice (the braces
    /// read as transparent): no phantom parallel voice, no voice renumbering,
    /// no cascading measure warnings — the LYS0010 error alone marks the
    /// defect. A chain of nested voice blocks recovers one wrapper each.</summary>
    private GreenNode ParseVoiceBlocksCheckingNesting()
    {
        if (_voiceBodyDepth > 0)
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.NestedVoiceBlock,
                "voice { } blocks do not nest — close the enclosing voice's braces first; "
                + "the voices are blocks of ONE voice keyword: voice { … } { … }.");
            var voiceKeyword = Advance();
            SyntaxToken? name = Check(SyntaxKind.Identifier) ? Advance() : null;
            var block = ParseMusicBlock();
            return new NestedVoiceRecoveryGreen(voiceKeyword, name, block);
        }
        return ParseVoiceBlocks();
    }

    /// <summary>
    /// A voice span: the <c>voice</c> keyword ONCE, then one block per voice —
    /// <c>voice { … } { … }</c>, or <c>voice sop { … } alt { … }</c> when the voices are
    /// named (a name binds a <c>lyrics NAME { }</c> block to that voice).
    /// </summary>
    /// <remarks>
    /// A name is an ordinary identifier, which in a music stream is also a PHRASE
    /// REFERENCE, so the two are told apart by the token after it: an identifier followed
    /// by <c>{</c> opens a named voice, anything else is a reference and ends the span.
    /// </remarks>
    private ParallelExpressionGreen ParseVoiceBlocks()
    {
        var firstVoice = Expect(SyntaxKind.VoiceKeyword);
        var children = new List<GreenNode?>();
        do
        {
            if (Check(SyntaxKind.Identifier)) children.Add(Advance()); // optional voice name
            _voiceBodyDepth++;
            children.Add(ParseMusicBlock());
            _voiceBodyDepth--;
        }
        while (StartsAnotherVoiceBlock());

        // `voice { … } voice { … }` — the keyword written again. It is reported rather than
        // left alone because it still PARSES: the second `voice` would open a SECOND span, and two one-voice spans sound one after
        // the other instead of together, so the file would quietly hold different music.
        while (Check(SyntaxKind.VoiceKeyword))
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.RepeatedVoiceKeyword,
                "'voice' opens the span once — write the other voices as further blocks: "
                + "voice { … } { … } (named: voice sop { … } alt { … }). Repeating the keyword "
                + "would start a SECOND span, and two one-voice spans play one after the other, "
                + "not together.");
            Advance(); // recover INTO this span, so the music stays what was meant
            do
            {
                if (Check(SyntaxKind.Identifier)) children.Add(Advance());
                _voiceBodyDepth++;
                children.Add(ParseMusicBlock());
                _voiceBodyDepth--;
            }
            while (StartsAnotherVoiceBlock());
        }

        // ParallelExpression carries an open/close token; voice blocks have no
        // closing delimiter, so reuse the opening `voice` keyword as the open
        // marker and a synthetic empty close. ParallelExpressionSyntax.Voices
        // only reads the MusicBlock children, so the markers are inert.
        var close = new SyntaxToken(SyntaxKind.VoiceKeyword, "", null, null);
        return new ParallelExpressionGreen(firstVoice, [.. children], close);
    }

    /// <summary>True when the next tokens open another voice of the span: a <c>{</c>, or a
    /// name followed by one. A bare identifier NOT followed by <c>{</c> is a phrase
    /// reference in the enclosing stream and ends the span.</summary>
    private bool StartsAnotherVoiceBlock()
        => Check(SyntaxKind.OpenBrace)
           || (Check(SyntaxKind.Identifier) && Peek().Kind == SyntaxKind.OpenBrace);

    /// <summary>
    /// Reports LilyPond's <c>&lt;&lt; … \\ … &gt;&gt;</c> polyphony, which Lily# writes as
    /// <c>voice { … } { … }</c>, then recovers by parsing that shape into the same
    /// ParallelExpression so the rest of the file still parses.
    /// </summary>
    private ParallelExpressionGreen ParseRemovedParallelExpression()
    {
        int startPos = _textPosition;
        var open = Expect(SyntaxKind.DoubleOpenAngle);

        var children = new List<GreenNode?> { ParseRemovedVoiceContent() };
        while (Check(SyntaxKind.Backslash) && Peek().Kind == SyntaxKind.Backslash)
        {
            children.Add(Advance()); // first \
            children.Add(Advance()); // second \
            children.Add(ParseRemovedVoiceContent());
        }

        var close = Expect(SyntaxKind.DoubleCloseAngle);

        var span = new TextSpan(startPos, Math.Max(1, _textPosition - startPos));
        // Worded for LilyPond newcomers, who reach for << … \\ … >> by habit: state the
        // Lily# form.
        _diagnostics.Error(span, DiagnosticCodes.ParallelSyntaxRemoved,
            "Lily# writes parallel voices as 'voice { … }' blocks, not '<< … \\\\ … >>' "
            + "— e.g. 'voice { c d } { e f }'.");

        return new ParallelExpressionGreen(open, [.. children], close);
    }

    private GreenNode ParseRemovedVoiceContent()
    {
        if (Check(SyntaxKind.OpenBrace))
            return ParseMusicBlock();

        // Bare inline voice (no braces): consume items up to \\ or >>.
        var items = new List<GreenNode?>();
        while (!Check(SyntaxKind.DoubleCloseAngle) && !Check(SyntaxKind.EndOfFile)
               && !(Check(SyntaxKind.Backslash) && Peek().Kind == SyntaxKind.Backslash))
        {
            var item = ParseMusicItem();
            if (item != null) items.Add(item);
            else break;
        }
        var openBrace = new SyntaxToken(SyntaxKind.OpenBrace, "", null, null);
        var closeBrace = new SyntaxToken(SyntaxKind.CloseBrace, "", null, null);
        return new MusicBlockGreen(openBrace, [.. items], closeBrace);
    }

    /// <summary>
    /// A leading backslash — a reflex for readers coming from LilyPond, where every
    /// command carries one and Lily# carries none. Reported (LYS0009, with the Lily# form
    /// named where there is one to name) and the <c>\</c> is KEPT as an inert token; the
    /// word after it is left for the next turn of the caller's loop, which parses it as
    /// whatever it is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ⚠️ The <c>\</c> used to be swallowed on every path, and swallowing it moved every
    /// later node one character early. Measured 2026-08-16 on
    /// <c>melody { \foo c4 d e f | }</c>: <c>c4</c> reported at 37 where the source has it
    /// at 38. The recovery is now one shape instead of three — consume the <c>\</c>, keep
    /// it, and let the loop handle the word — which also fixed <c>\noBreak</c>, whose
    /// keyword the old structural branch dropped even though <c>noBreak</c> is a real
    /// Lily# spelling that the very next dispatch would have parsed.
    /// </para>
    /// <para>
    /// ⚠️ No backslash spelling is valid Lily# (measured 2026-08-16: <c>\tabStaff</c> reports
    /// "Undefined variable or phrase: 'tabStaff'", and NO book in the tree writes one). An
    /// unrecognised <c>\word</c> gets the general hint rather than nothing, because a leading
    /// backslash is wrong in Lily# whatever follows it.
    /// </para>
    /// </remarks>
    private GreenNode ParseLilypondBackslashCommand()
    {
        string word = Peek(1).Text;
        string hint = word switch
        {
            "new" => "Lily# has no '\\new'; declare 'part name { … }' and lay it out with "
                + "'staff { … }' / 'voice { … }'.",
            "relative" => "Lily# is relative by default — drop '\\relative …'; switch modes "
                + "with 'octave absolute'.",
            "addlyrics" => "Lily# writes lyrics as 'lyrics words { … }', not '\\addlyrics'.",
            // The fraction is the other way up, which no "drop the backslash" can say (found
            // writing a piano piece to try the grammar, 2026-11-12: seven errors, none of them this).
            "times" => "A tuplet is 'tuplet 3/2 { … }' in Lily#: three in the time of two — the fraction of "
                + "'\\times 2/3' turned over, as LilyPond's own '\\tuplet 3/2' has it.",
            "tuplet" => "Lily# commands take no leading backslash — write 'tuplet 3/2 { … }', not '\\tuplet 3/2 { … }'.",
            // The break family is LilyPond's own spelling minus the backslash (`noBreak`,
            // `pageBreak`, `noPageBreak` — owner's decision 2026-09-02), so it takes the
            // general command hint like `tempo` does.
            "tempo" or "clef" or "key" or "time" or "transpose" or "octave"
                or "break" or "noBreak" or "pageBreak" or "noPageBreak"
                => $"Lily# commands take no leading backslash — write '{word} …', not '\\{word} …'.",
            // A phrase reference is the commonest thing a LilyPond habit puts a backslash
            // on, and it is written bare, so that is what the general hint says. It is
            // right for any word: nothing in Lily# takes a leading backslash.
            _ => $"Lily# has no leading backslash — write '{word}', not '\\{word}' "
                + "(a phrase reference is the bare name).",
        };

        int startPos = _textPosition;
        var backslash = Advance();
        var span = new TextSpan(startPos, Math.Max(1, _textPosition - startPos));
        _diagnostics.Error(span, DiagnosticCodes.LilypondBackslashCommand, hint);
        // No `topLevel` switch: the word after the backslash is parsed by whichever loop
        // called this, at its own level, on its next turn.
        return backslash;
    }

    // ========== Key, Clef, Tuplet ==========

    /// <summary>
    /// The <c>!</c> right after a <c>key</c>, <c>time</c> or <c>clef</c> keyword — draw this even
    /// if it changes nothing (<c>key! ees major</c>; without it an unchanged signature or clef is
    /// not drawn). Read here and only here, so it is unambiguous with or without a space: the
    /// keyword must be followed by its value, so no dashed bar line (<c>!</c>, the same token) can
    /// stand there. A <c>!</c> AFTER the value is still that bar line — a trailing mark would have
    /// let spacing decide between the two, which was rejected for <c>c!</c> (owner's decision
    /// 2026-10-02, HANDOFF §1.1 第737).
    /// </summary>
    private SyntaxToken? ParseForceMark() => Check(SyntaxKind.DashedBar) ? Advance() : null;

    private KeySignatureGreen ParseKeySignature()
    {
        var keyKeyword = Expect(SyntaxKind.KeyKeyword);
        var bang = ParseForceMark();

        // Non-traditional signature: key custom fis cis … (altered pitches in
        // print order; naturals allowed for explicit cancels).
        if (Current.Kind == SyntaxKind.Identifier
            && Current.Text.Equals("custom", StringComparison.OrdinalIgnoreCase))
        {
            var customWord = Advance();
            var pitches = new List<GreenNode?>();
            // The list ends at the first NOTE-like token: a pitch followed by
            // octave marks or a duration belongs to the music, not the key
            // (custom-signature pitches are written plain: fis, bes, …).
            while (IsPitchStart()
                   && Peek(1)?.Kind is not (SyntaxKind.Apostrophe or SyntaxKind.Comma
                       or SyntaxKind.IntegerLiteral))
                pitches.Add(ParsePitch());
            return new KeySignatureGreen(keyKeyword, bang, customWord, [.. pitches]);
        }

        // No signature: key none (owner's decision 2026-11-15, grammar evaluation 4) — the
        // custom signature of no pitches, by its own word (KeySignatureSyntax.IsNone). It
        // takes nothing after it: a pitch that follows is the music's.
        if (Current.Kind == SyntaxKind.Identifier
            && Current.Text == KeySignatureSyntax.NoneWord)
            return new KeySignatureGreen(keyKeyword, bang, Advance(), []);

        var pitch = ParsePitch();

        SyntaxToken mode;
        // The nine mode kinds, read from SyntaxFacts.KeyModeVocabulary (one list; the
        // message below and the editor's completion read the same one).
        if (SyntaxFacts.IsKeyModeKeyword(Current.Kind))
        {
            mode = Advance();
        }
        else if (Current.Kind == SyntaxKind.Identifier)
        {
            // A bare word here is an unknown / wrong-case mode (e.g. `Major`). Modes
            // are case-sensitive, so keep the word IN the key node — this preserves
            // the round-trip AND stops it leaking into the music as a stray phrase
            // reference — but flag it clearly instead of the generic "use $Major".
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.UnknownSymbolCase,
                $"Unknown mode '{Current.Text}'. Modes are case-sensitive: " +
                string.Join(", ", SyntaxFacts.KeyModeVocabulary) + ".");
            mode = Advance();
        }
        else
        {
            // No mode written (`key bes`): assume major and WARN (not an error) — the
            // most common key is major, so this stays valid and renders. The span
            // points just past the pitch, where the mode would go.
            var span = new TextSpan(_textPosition, 0);
            _diagnostics.Warning(span, DiagnosticCodes.KeyModeAssumedMajor,
                $"No mode given for 'key {pitch.ToFullString().Trim()}'; assuming major. " +
                $"Write 'key {pitch.ToFullString().Trim()} major' to be explicit.");
            // Missing token: zero-width to preserve round-trip. Kind stays
            // MajorKeyword and SharpsFor("") resolves to major, so the recovery
            // default is unchanged.
            mode = new SyntaxToken(SyntaxKind.MajorKeyword, "", null, null);
        }

        return new KeySignatureGreen(keyKeyword, bang, pitch, mode);
    }

    private ClefDeclarationGreen ParseClefDeclaration()
    {
        var clefKeyword = Expect(SyntaxKind.ClefKeyword);
        var bang = ParseForceMark();

        SyntaxToken clefName;
        if (SyntaxFacts.IsClefKeyword(Current.Kind))
        {
            clefName = Advance();
        }
        else
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            // The names come from SyntaxFacts, which DERIVES them from the very predicate
            // tested three lines above. A message that lists what it does not gate is how
            // these five words came to have four unconnected spellings — and the second
            // clause is the part the old message left out, which is what a writer who just
            // wrote a legal `clef percussion` in a part header needs to hear.
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                $"Expected clef name ({string.Join(", ", SyntaxFacts.ClefNameVocabulary)}). "
                + $"A part header also takes {string.Join(", ", SyntaxFacts.PartOnlyClefNameVocabulary)}"
                + "; a clef inside music does not.");
            // Missing token: zero-width to preserve round-trip (diagnostic above).
            clefName = new SyntaxToken(SyntaxKind.TrebleKeyword, "", null, null);
        }

        return new ClefDeclarationGreen(clefKeyword, bang, clefName);
    }

    /// <summary>
    /// Parse an octave mode directive: <c>octave absolute</c> / <c>octave relative</c>.
    /// The mode switches how <c>'</c>/<c>,</c> octave marks resolve (relative is
    /// the default; absolute makes each mark an offset from a fixed C4 anchor).
    /// </summary>
    private OctaveDirectiveGreen ParseOctaveDirective()
    {
        var octaveKeyword = Expect(SyntaxKind.OctaveKeyword);

        SyntaxToken mode;
        if (Check(SyntaxKind.Identifier) &&
            (Current.Text == "absolute" || Current.Text == "relative"))
        {
            mode = Advance();
        }
        else
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                "Expected octave mode (absolute or relative)");
            // Missing token: zero-width to preserve round-trip. An empty mode is
            // read as neither "absolute" nor "relative", so it falls back to the
            // relative default — unchanged recovery behavior.
            mode = new SyntaxToken(SyntaxKind.Identifier, "", null, null);
        }

        return new OctaveDirectiveGreen(octaveKeyword, mode);
    }

    private TupletExpressionGreen ParseTupletExpression()
    {
        var tupletKeyword = Expect(SyntaxKind.TupletKeyword);
        const string tupletZero = "'tuplet' needs two numbers of at least 1, such as 'tuplet 3/2'.";
        var numerator = ExpectCount(tupletZero);
        var slash = Expect(SyntaxKind.Slash);
        var denominator = ExpectCount(tupletZero);
        // How the tuplet looks, one word in this place and no other (owner's decision 2026-11-03):
        // `bare` draws no number and no bracket. A word here takes no name from anything.
        var appearance = Current.Kind == SyntaxKind.Identifier && Current.Text == TupletExpressionSyntax.BareWord ? Advance() : null;
        var body = ParseMusicBlock();

        return new TupletExpressionGreen(tupletKeyword, numerator, slash, denominator, appearance, body);
    }
    private GraceExpressionGreen ParseGraceExpression()
    {
        var keyword = Advance(); // grace, acciaccatura, appoggiatura, or afterGrace
        var body = ParseMusicBlock();
        return new GraceExpressionGreen(keyword, body);
    }

    /// <summary>
    /// Parses <c>cue { … }</c> or <c>cue &lt;clef&gt; { … }</c>.
    /// </summary>
    /// <remarks>
    /// The clef is the same vocabulary a <c>clef</c> declaration takes
    /// (<see cref="SyntaxFacts.IsClefKeyword"/>), and it is LilyPond's <c>\cueClef</c> —
    /// a property of the REGION, not of any note. See docs/cue-context-design.md.
    /// </remarks>
    private CueExpressionGreen ParseCueExpression()
    {
        var keyword = Advance(); // cue
        SyntaxToken? clef = SyntaxFacts.IsClefKeyword(Current.Kind) ? Advance() : null;
        var body = ParseMusicBlock();
        return new CueExpressionGreen(keyword, clef, body);
    }


    // ========== Section-Oriented Parsing ==========

    /// <summary>
    /// Recovers <c>identifier = { ... }</c>, which is no Lily# declaration: an error, and the
    /// node kept so the name still resolves.
    /// </summary>
    private VariableDeclarationGreen ParseNewVariableDeclaration()
    {
        int startPos = _textPosition;
        var name = Expect(SyntaxKind.Identifier);
        var equals = Expect(SyntaxKind.Equals);

        // Body is always a music block
        var body = ParseMusicBlock();

        // Lily# has no '=' assignment — declarations are written 'keyword name { … }'.
        // Reject neutrally (don't presume which keyword was meant — phrase, section, …)
        // and recover by keeping the parsed node so a reference to the name still resolves.
        var span = new TextSpan(startPos, Math.Max(1, _textPosition - startPos));
        _diagnostics.Error(span, DiagnosticCodes.AssignmentDeclaration,
            $"'{name.Text} = …' is not valid; Lily# declarations use a keyword and braces, " +
            $"e.g. 'phrase {name.Text} {{ … }}' or 'section {name.Text} {{ … }}'.");

        return new VariableDeclarationGreen(name, equals, body);
    }

    /// <summary>
    /// Parse a using directive: <c>using "file.lys"</c>. The expander resolves
    /// the file before collection; here it is parsed as an inert top-level marker.
    /// </summary>
    private UsingDirectiveGreen ParseUsingDirective()
    {
        var keyword = Expect(SyntaxKind.UsingKeyword);
        var path = Expect(SyntaxKind.StringLiteral);
        return new UsingDirectiveGreen(keyword, path);
    }

    /// <summary>
    /// A <c>using</c> written somewhere only the FILE level can hold one — inside a section,
    /// a score, a form, a part header or a music block. Reported as
    /// <see cref="DiagnosticCodes.UsingMustBeTopLevel"/>, then parsed as the directive it is
    /// so its tokens stay in the tree.
    /// </summary>
    /// <param name="container">
    /// Where it was written, named the way the reader wrote it ("a section", "a score", …);
    /// it goes into the message so the error says which brace to move it out of.
    /// </param>
    /// <remarks>
    /// ⚠️ Parsing it — rather than reporting and consuming with <c>Advance()</c> — is half the
    /// repair, and the half that has no diagnostic of its own. A dropped token takes its WIDTH
    /// out of the green tree, and a node's position is the running sum of the widths before it,
    /// so every source offset after the directive slides left: measured, a <c>using</c> inside
    /// a section moved every <c>data-pos</c> in the rest of the file 16 characters early and
    /// made <c>check --pitches</c> read the directive's own letters as the music. The part
    /// header already reported (LYS0025) and still did this. See
    /// <see cref="DiagnosticCodes.UsingMustBeTopLevel"/> for the measurements.
    /// </remarks>
    private UsingDirectiveGreen ParseMisplacedUsing(string container)
    {
        // Span the keyword's INK (its leading trivia belongs to the line above it).
        _diagnostics.Error(
            new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length),
            DiagnosticCodes.UsingMustBeTopLevel,
            $"a 'using' cannot go inside {container} — it includes a whole FILE, so it belongs "
            + "at the top level, beside the parts and sections it brings in. Written here it "
            + "does nothing at all.");
        return ParseUsingDirective();
    }

    /// <summary>
    /// Parse phrase declaration: phrase name { ... }
    /// </summary>
    private PhraseDeclarationGreen ParsePhraseDeclaration()
    {
        var keyword = Expect(SyntaxKind.PhraseKeyword);
        int namePosition = _textPosition + Current.LeadingTriviaWidth;
        var name = ExpectPartName();
        RejectUnreachablePhraseName(name, namePosition);
        var body = ParseMusicBlock();

        return new PhraseDeclarationGreen(keyword, name, body);
    }

    /// <summary>
    /// A phrase whose name a bare reference cannot reach is reported HERE (LYS1030) — the
    /// declaration is the only point at which the writer is told.
    /// </summary>
    /// <remarks>
    /// The set is the gap between the two sides of the same name: <c>ExpectPartName</c>
    /// (<see cref="SyntaxFacts.IsPartNameToken"/>) accepts any bare word outside the
    /// structural keywords (owner's decision 2026-10-03), while a music stream turns only an
    /// IDENTIFIER, the four clef words and the dynamic kinds into a reference
    /// (<see cref="IsBareReferenceKind"/>) — and claims <c>q</c>, <c>chord</c> and the drum
    /// vocabulary out of the identifiers before it gets there (Parser.Music.cs, the
    /// music-item dispatch). So the unreachable names are those three families plus every
    /// other kind a part may be named: a pitch letter (<c>f</c> is the note F, not the
    /// forte the dynamics table knows by text), a rest letter, a navigation word, a mode, a
    /// clef the music stream does not read bare (<c>treble_8</c>) … Both halves are read
    /// from their own source here rather than listed, so the set cannot drift from them.
    /// ⚠️ The failure modes differ and the message says which: a reserved word is a loud
    /// error at the reference, a pitch letter is a NOTE, a drum name silently rewrites the
    /// staff (measured 2026-08-22 — see <see cref="DiagnosticCodes.PhraseNameUnreachable"/>).
    /// </remarks>
    private void RejectUnreachablePhraseName(SyntaxToken name, int position)
    {
        string text = name.Text;
        if (text.Length == 0)   // a synthesized name token is zero-width; the caller already reported it
            return;

        string? why =
            text == "q"
                ? "'q' repeats the previous chord in a music stream, so it can never be "
                  + "read as a phrase to play"
            // Reserved 2026-09-28 with the chord-from-a-shape item (Parser.ParseShapeChord).
            : IsShapeChordWord(text)
                ? $"'{text}' opens a chord from a shape in a music stream ({text}(C x32010)4), so "
                  + "it can never be read as a phrase to play"
            : DrumNameRegistry.Contains(text)
                ? $"'{text}' is a drum-kit name, so a music stream reads it as a drum note "
                  + "on ANY part — the staff would silently become a drum staff"
            : SyntaxFacts.IsPitchKind(name.Kind)
                ? $"a bare '{text}' in a music stream is the note {text}, so it can never be "
                  + "read as a phrase to play"
            : name.Kind != SyntaxKind.Identifier && !IsBareReferenceKind(name.Kind)
                ? $"'{text}' is a reserved word, and a music stream reads it as its own item, "
                  + "never as a phrase to play (a part may be named it; a phrase cannot)"
            : null;

        if (why != null)
            _diagnostics.Error(new TextSpan(position, text.Length),
                DiagnosticCodes.PhraseNameUnreachable,
                $"a phrase cannot be named '{text}' — {why}. Pick another name.");
    }
}
