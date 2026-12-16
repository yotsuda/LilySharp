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
    /// Parse a top-level section declaration: <c>section Name ["label"] { ... }</c>. The label
    /// is what every play of the section prints unless its form reference writes its own
    /// (2026-10-09) — in a file grouped by part, <c>section A2 "A'" { }</c> beside the parts.
    /// </summary>
    private SectionDeclarationGreen ParseSectionDeclaration()
    {
        var keyword = Expect(SyntaxKind.SectionKeyword);
        var tilde = ReportDeclarationTilde();
        var name = ExpectPartName();
        var label = Check(SyntaxKind.StringLiteral) ? Advance() : null;
        var openBrace = Expect(SyntaxKind.OpenBrace);

        var items = ParseList(SyntaxKind.CloseBrace, ParseSectionItem);
        GroupPercentRepeats(items);

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new SectionDeclarationGreen(keyword, tilde, name, label, openBrace, [.. items], closeBrace);
    }

    /// <summary>
    /// A label on a section inside a part or a track (<c>part p1 { section A2 "A'" { … } }</c>):
    /// REPORTED (LYS0039) and kept for its width. Null when there is none.
    /// </summary>
    /// <remarks>
    /// Every part plays the same section, so a label per part would be one property with as
    /// many homes as parts — the reason the declaration's tilde went (LYS0033). The message
    /// names the two places a label does belong.
    /// </remarks>
    private SyntaxToken? ReportSectionLabelInside(string where, SyntaxToken sectionName)
    {
        if (!Check(SyntaxKind.StringLiteral))
            return null;
        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth, Current.Text.Length);
        string label = Current.Text;
        string name = sectionName.Text;
        _diagnostics.Error(span, DiagnosticCodes.SectionLabelInsidePart,
            $"A section inside {where} takes no label. Declare it once at the top level — "
            + $"section {name} {label} {{ }} — or write it at the form reference: form {{ {name} {label} }}.");
        return Advance();
    }

    /// <summary>
    /// A <c>~</c> between <c>section</c> and its name: REPORTED (LYS0033) and kept, so the
    /// name parses and every later offset stays true. Null when there is none.
    /// </summary>
    /// <remarks>
    /// Asked by all four section parsers (top level, by-part, lyric and chord tracks), so
    /// the answer does not depend on where the declaration stands. The message names where the
    /// tilde does belong — the form reference — because <c>form { ~A }</c> is the analogy
    /// that makes <c>section ~A</c> look writable.
    /// </remarks>
    private SyntaxToken? ReportDeclarationTilde()
    {
        if (!Check(SyntaxKind.Tilde))
            return null;
        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth, 1);
        var name = IsPartNameToken(Peek(1)) ? Peek(1).Text : "A";
        _diagnostics.Error(span, DiagnosticCodes.SectionDeclarationTilde,
            $"A section declaration takes no '~'. To play a section without its rehearsal "
            + $"label, write the '~' on the form reference: form {{ ~{name} }}.");
        return Advance();
    }

    private GreenNode? ParseSectionItem()
    {
        return Current.Kind switch
        {
            // A `using` includes a whole FILE, so only the file level can hold one. Reported
            // and PARSED — falling through to ParseList's `else Advance()` dropped the
            // directive's width and slid every source offset after it (LYS0029).
            SyntaxKind.UsingKeyword => ParseMisplacedUsing("a section"),
            // A text printed above the system this section begins (docs/markdown-text-design.md).
            SyntaxKind.FencedText => new MarkdownTextGreen(Advance()),
            SyntaxKind.KeyKeyword => ParseKeySignature(),
            SyntaxKind.TempoKeyword => ParseTempoDeclaration(),
            SyntaxKind.TimeKeyword => ParseTimeSignature(),
            SyntaxKind.PartialKeyword => ParsePartialDeclaration(),
            // A lyrics track always has a name (owner's decision 2026-12-01; LYS4089 in ParseLyricsBlock).
            SyntaxKind.LyricsKeyword => ParseLyricsBlock(),
            SyntaxKind.ChordsKeyword => ParseChordPartBlock(),
            // A section-level grob directive (by-section): `override Grob.prop = value`
            // is a default for this section on every staff. revert/once parse too, then a
            // validator rejects them (they belong in a music stream).
            SyntaxKind.OverrideKeyword => ParseOverrideDeclaration(),
            SyntaxKind.RevertKeyword => ParseRevertDeclaration(),
            SyntaxKind.OnceKeyword => ParseOnceModifier(),
            // An identifier opens a part cell.
            SyntaxKind.Identifier => ParsePartBlock(),
            // So does any other bare word a part may be named — a clef word, a dynamic, a
            // pitch letter, `q`, a drum name (SyntaxFacts.IsPartNameToken; owner's decision
            // 2026-10-03) — WHEN A BRACE FOLLOWS. The brace is what tells a cell `p { … }`
            // from the bare music the arm below reads (`p` alone is a stray item there), and
            // the words that open a brace of their own in a music stream (`grace {`,
            // `voice {`, `cue {`) are in the reserved list, so they never reach this arm.
            // Until 2026-10-03 only the four clef words took this route.
            _ when IsPartNameStart() && Peek(1)?.Kind == SyntaxKind.OpenBrace
                => ParsePartBlock(),
            // Bare music (a note / rest / chord / …) in a section body. Parse it PROPERLY as
            // music rather than dropping the tokens (plain pitches used to be skipped silently;
            // notes carrying an @annotation were even mis-read as a part cell named after the
            // annotation). This keeps it in the tree so SectionMusicNeedsPartValidator can report
            // it in a by-part file (it belongs to no part).
            _ when IsMusicItemStart() => ParseMusicItem(),
            // Anything else: reported and KEPT (LYS0030). This arm used to be `null`, and
            // ParseList's shared `else Advance()` then dropped the token's width — measured
            // 2026-08-16 on `section A { "oops" melody { … } }`: `No errors found.` and an
            // SVG byte-identical to the same book WITHOUT the token, data-pos included.
            // ⚠️ The message names where a PART setting goes, because two of the four that
            // land here are exactly that (`instrument`, `transpose`) and the old text left
            // them with nowhere to be. The other two (`clef`, `octave`) never reach this arm
            // — they are music items, so the arm above claims them, and LYS1035 is what says
            // the same thing about them.
            // The directive words are SyntaxFacts.SectionSettingVocabulary — the list the
            // editor's section-header popup reads too, so the two cannot name different sets.
            _ => ReportStrayItem("a section",
                    "A section body holds per-part cells ('melody { … }'), its own directives "
                    + "(" + string.Join(", ", SyntaxFacts.SectionSettingVocabulary) + "), a named 'lyrics NAME { … }' or "
                    + "'chords NAME { … }' track, or bare music for a single-part piece. A "
                    + "setting that belongs to ONE part - clef, instrument, transpose, octave "
                    + "- goes on the part ('part NAME { … }'), not here.")
        };
    }

    /// <summary>The words of a lyrics block's header, never its name (owner's decision 2026-12-01).</summary>
    private static readonly HashSet<string> LyricsHeaderWords = new(StringComparer.Ordinal)
    {
        Music.LyricLanguage.Keyword, "sings", Music.LyricSinger.Keyword,
    };

    /// <summary>
    /// Parse lyrics block: lyrics NAME { syllable syllable | syllable | }
    /// </summary>
    /// <remarks>
    /// Lyrics are aligned with notes by measure:
    /// - Space separates syllables (each maps to next note)
    /// - Hyphen at end connects syllables within a word
    /// - ~ indicates melisma (syllable extends to next note)
    /// - _ skips a note (no lyric)
    /// - | marks measure boundary
    /// </remarks>
    private LyricsBlockGreen ParseLyricsBlock()
    {
        var keyword = GlueTrackExpressions(Expect(SyntaxKind.LyricsKeyword));
        // The track's name: `lyrics words { … }`. A PART NAME, not just an identifier: the clef
        // words are legal part names. A lyrics track ALWAYS has one (owner's decision 2026-12-01:
        // parts, singer lines and score rows refer to it by it — the unnamed one could be referred
        // to only by writing nothing), and the header's words are never it (LYS4089).
        var name = IsPartNameToken(Current) && !IsLyricsLanguageClause() ? Advance() : (SyntaxToken?)null;
        if (name == null || LyricsHeaderWords.Contains(name.Text))
        {
            string word = name?.Text ?? (Current.Kind == SyntaxKind.Identifier && LyricsHeaderWords.Contains(Current.Text) ? Current.Text : "");
            const string Example = "lyrics words language japanese { … }";
            _diagnostics.Error(name != null ? new TextSpan(_textPosition - name.FullWidth + name.LeadingTriviaWidth, name.Width)
                    : new TextSpan(_textPosition - keyword.FullWidth + keyword.LeadingTriviaWidth, keyword.Width),
                DiagnosticCodes.LyricsNeedsName,
                word.Length > 0
                    ? $"'{word}' is a header word, not a name: {Example}"
                    : "A lyrics track needs a name: lyrics words { … } — parts, singer lines and score rows refer to it by that name.");
        }
        // `language english`: what the words are written in. Contextual: an ordinary
        // identifier everywhere else, claimed only between a track name and its brace.
        var clauses = new List<SyntaxToken?>();
        if (IsLyricsLanguageClause())
        {
            clauses.Add(Advance());
            clauses.Add(ParseLanguageName());
        }
        var openBrace = Expect(SyntaxKind.OpenBrace);

        var items = new List<GreenNode?>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // By-part lyric track: a `lyrics` block may hold its own `section`
            // blocks (dual of a part's inner sections), so a verse can be written per
            // section and replayed by the structure —
            //   lyrics { section A { Twin- kle | } section B { how | } }
            if (Check(SyntaxKind.SectionKeyword))
            {
                items.Add(ParseLyricInnerSection());
                continue;
            }

            // A verse: `verse 1 { … } verse 2 { … }` — different words each time the
            // enclosing section is sung (a repeat/reprise).
            if (IsLyricVerseStart())
            {
                items.Add(ParseLyricVerse());
                continue;
            }

            var measure = ParseLyricMeasure();
            if (measure != null)
                items.Add(measure);
            else
                Advance();
        }

        var closeBrace = Expect(SyntaxKind.CloseBrace);

        return new LyricsBlockGreen(keyword, name, [.. clauses], openBrace, [.. items], closeBrace);
    }

    /// <summary>
    /// The number of tokens, from <paramref name="i"/> tokens ahead, that are expressions glued
    /// on the token before them — <c>@whisper@dark</c> in <c>lyrics@whisper@dark words {</c>: each
    /// an <c>@</c> and a word, with no space anywhere (Music.LyricExpressions; owner's decision
    /// 2026-12-01). 0 when none is.
    /// </summary>
    private int GluedExpressionTokensAt(int i)
    {
        int n = 0;
        while (Peek(i + n - 1) is { TrailingTriviaWidth: 0 }
               && Peek(i + n) is { Kind: SyntaxKind.At, LeadingTriviaWidth: 0, TrailingTriviaWidth: 0 }
               && Peek(i + n + 1) is { LeadingTriviaWidth: 0 } word && word.Text.Length > 0 && word.Text.All(char.IsAsciiLetter))
            n += 2;
        return n;
    }

    /// <summary>
    /// A track block's expressions, glued to its KEYWORD — <c>lyrics@whisper words { … }</c>,
    /// <c>lyrics@whisper@dark words { … }</c> (owner's decision 2026-12-01; Cantoria's
    /// request 4): they become one token with <paramref name="keyword"/>, so the name, the
    /// <c>language</c> and the brace stay in the slots every reader finds them by
    /// (<c>LyricsBlockSyntax.Expressions</c> reads them back). Wrong words are LYS4088, as on a verse.
    /// </summary>
    private SyntaxToken GlueTrackExpressions(SyntaxToken keyword)
    {
        int count = GluedExpressionTokensAt(0);
        if (count == 0 || keyword.Width == 0)
            return keyword;
        int start = _textPosition;
        var text = new System.Text.StringBuilder(keyword.Text);
        SyntaxToken last = keyword;
        for (int k = 0; k < count; k++)
        {
            last = Advance();
            text.Append(last.Text);
        }
        string tail = text.ToString()[keyword.Text.Length..];
        var (_, problem) = Music.LyricExpressions.Read(tail, keyword.Text + tail, block: "track");
        if (problem != null)
            _diagnostics.Error(new TextSpan(start, _textPosition - last.TrailingTriviaWidth - start), DiagnosticCodes.LyricExpression, problem);
        return new SyntaxToken(SyntaxKind.LyricsKeyword, text.ToString(), keyword.LeadingTrivia, last.TrailingTrivia);
    }

    /// <summary>Refuses, at the word, one that is neither <c>male</c> nor <c>female</c>. Called right after advancing past it.</summary>
    private void CheckSingerGender(SyntaxToken gender)
    {
        if (!Music.LyricSinger.Genders.Contains(gender.Text))
            _diagnostics.Error(new TextSpan(_textPosition - gender.FullWidth + gender.LeadingTriviaWidth, Math.Max(1, gender.Width)),
                DiagnosticCodes.SingerGenderUnknown,
                $"'{gender.Text}' is no gender of a singer, and no language: write male or female, and a language ({string.Join(", ", Music.LyricLanguage.Names)}), before the voice — singer male \"diffsinger/TIGER\", singer alice female japanese.");
    }

    /// <summary>The singer's string; an empty one is refused (LYS4039), a name is the engine's to resolve.
    /// One voice a line: a <c>+</c> in it is refused too (owner's decision 2026-11-18). Cantoria took
    /// voices joined by one until then, and such a string reached it unread; the part's lyric event
    /// joins its lines' voices by that sign (<see cref="Music.LyricSinger.Joiner"/>), so a name
    /// cannot hold one.</summary>
    private SyntaxToken ParseSingerName(bool allowEmpty)
    {
        var value = Advance();
        string name = Music.LyricSinger.ValueOf(value.Text);
        if (!allowEmpty && name.Length == 0)
            _diagnostics.Error(new TextSpan(_textPosition - value.FullWidth + value.LeadingTriviaWidth, Math.Max(1, value.Width)),
                DiagnosticCodes.SingerEmpty,
                "'singer' names a voice as engine/name, singer \"diffsinger/Qixuan\" sings WORDS.");
        else if (name.Contains(Music.LyricSinger.Joiner))
            _diagnostics.Error(new TextSpan(_textPosition - value.FullWidth + value.LeadingTriviaWidth, Math.Max(1, value.Width)),
                DiagnosticCodes.SingerEmpty,
                "A singer line names one voice. To have two voices sing a part together, write a line for each: "
                + "singer \"diffsinger/Qixuan\" on PART, and under it singer \"diffsinger/TIGER\" on PART.");
        return value;
    }

    /// <summary><c>singer [S] sings …</c> at the top level or in a score: the word with <c>sings</c>,
    /// a name or a gender after it, so a bare word <c>singer</c> keeps its other readings.</summary>
    private bool IsSingerDeclaration()
        => Current.Text == Music.LyricSinger.Keyword && Peek(1) is { } next
            && (next.Text == "sings" || next.Kind == SyntaxKind.StringLiteral
                || (next.Kind == SyntaxKind.Identifier && (Music.LyricSinger.Genders.Contains(next.Text) || Peek(2)?.Text == "sings" || Peek(2)?.Kind == SyntaxKind.StringLiteral
                    // singer NAME male "…" sings: the singer's own name before the gender.
                    // …and a line that forgot its `sings` (`singer alice female on lead`, `singer alice
                    // on lead`) is still a singer line, to be told so — not music at the top level.
                    || SingsOnTheLine()
                    || (Peek(2) is { Kind: SyntaxKind.Identifier } gender && Music.LyricSinger.Genders.Contains(gender.Text))
                    || Peek(2)?.Text == "on"
                    || (Peek(2) is { Kind: SyntaxKind.Identifier, Text: not "sings" }
                        && (Peek(3)?.Text == "sings" || Peek(3)?.Kind == SyntaxKind.StringLiteral)))));

    /// <summary>A line of the top level that is <c>singer</c> and bare words or a voice's string
    /// to its end, with no <c>on</c> and no <c>sings</c>: a singer line still being written.</summary>
    private bool IsLoneSingerHead()
    {
        if (Current.Text != Music.LyricSinger.Keyword || Current.Kind != SyntaxKind.Identifier || BeginsLine(1))
            return false;
        for (int ahead = 1; ahead <= 5; ahead++)
        {
            if (Peek(ahead) is not { } token || token.Kind == SyntaxKind.EndOfFile)
                return ahead > 1;
            if (BeginsLine(ahead))
                return ahead > 1;
            if (token.Kind is not (SyntaxKind.Identifier or SyntaxKind.StringLiteral))
                return false;
        }
        return false;
    }

    /// <summary>Whether <c>sings</c> stands among the next words of this line: a singer line by
    /// its verb, whatever the head before it holds (a name, a gender, a voice, a language).</summary>
    private bool SingsOnTheLine()
    {
        for (int ahead = 1; ahead <= 7 && !BeginsLine(ahead) && Peek(ahead) is { } token; ahead++)
        {
            // …or by its `on` (`singer alice female on lead`): the part first, and no words named.
            if (token.Kind == SyntaxKind.Identifier && token.Text is "sings" or "on")
                return true;
            // The head holds bare words and a voice's string: anything else is another statement's
            // (a score's `singer staff lead lyrics w on lead` is two MIDI-only parts and a row).
            if (token.Kind is not (SyntaxKind.Identifier or SyntaxKind.StringLiteral))
                return false;
        }
        return false;
    }

    /// <summary>Parses <c>singer [S] sings [NAME] [on PART]</c>; the order is fixed.</summary>
    /// <param name="endsItsLine">At the file's top level a singer line is the whole of its line:
    /// what else stands on it is an error, said at the word and kept in the line. ⚠️ Until
    /// 2026-11-12 the rest was read as the NEXT statement — <c>singer … on lead transpose 3</c>
    /// ended the singer line at <c>lead</c> and transposed the file by the 3, with no word said
    /// (owner's report). Inside a score the items follow one another on a line.</param>
    private SingerDeclarationGreen ParseSingerDeclaration(bool endsItsLine = false)
    {
        var tokens = new List<SyntaxToken> { Advance() };
        if (Current.Text != "sings")
        {
            // singer [NAME] [male|female] [LANGUAGE] ["voice"] (owner's decisions 2026-11-12). A
            // first word that is neither a gender nor a language is the singer's own name — a
            // singer is somebody, and a score prints what somebody sings. The words after it say
            // what the singer is, each a bare word as the gender always was: `female`, and
            // `japanese` — the language sung, which of a part's several lyrics a line that names
            // none sings (Music.LyricSinger.LinesOf). In either order; a word that is neither is
            // said (LYS4040).
            bool IsHeadWord() => Check(SyntaxKind.Identifier) && Current.Text is not ("sings" or "on");
            if (IsHeadWord() && !Music.LyricSinger.Genders.Contains(Current.Text.ToLowerInvariant())
                && Music.LyricLanguage.CodeOf(Current.Text) == null)
                tokens.Add(Advance());
            bool gendered = false, spoken = false;
            while (IsHeadWord())
            {
                var word = Advance();
                bool language = Music.LyricLanguage.CodeOf(word.Text) != null;
                // Each once: `singer aya female male` said two genders and kept the first, unsaid.
                if (language ? spoken : gendered && Music.LyricSinger.Genders.Contains(word.Text))
                    _diagnostics.Error(new TextSpan(_textPosition - word.FullWidth + word.LeadingTriviaWidth, Math.Max(1, word.Width)),
                        DiagnosticCodes.SingerGenderUnknown,
                        language ? $"'{word.Text}': a singer line says one language." : $"'{word.Text}': a singer line says one gender.");
                else if (!language)
                    CheckSingerGender(word);
                if (language)
                    spoken = true;
                else
                    gendered = true;
                tokens.Add(word);
            }
            if (Check(SyntaxKind.StringLiteral))
            {
                tokens.Add(ParseSingerName(allowEmpty: gendered));
                // What the singer is comes BEFORE the voice: said where it is written after it
                // (`singer aya "x/y" female on lead` was "neither on nor sings is here").
                while (IsHeadWord() && (Music.LyricSinger.Genders.Contains(Current.Text) || Music.LyricLanguage.CodeOf(Current.Text) != null))
                {
                    _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, Current.Text.Length)),
                        DiagnosticCodes.SingerGenderUnknown,
                        $"'{Current.Text}' comes before the voice's name: singer aya {Current.Text} \"engine/voice\" on PART.");
                    tokens.Add(Advance());
                }
            }
        }
        // The line's two clauses: `on PART`, whose notes are sung, and `sings [WORDS]`, which words.
        // THE PART FIRST (owner's decision 2026-11-12: "the part before the words — once the part
        // is said, the words it names can be listed"): `singer alice female on lead`, and
        // `… on lead sings en` where the words have to be named. Then `sings` is only for naming
        // them: a part that names its words needs none. The words first, `sings [WORDS] [on
        // PART]`, is the other order, and the only one for a line with no part.
        bool partFirst = Current.Text == "on" && !BeginsLine();
        if (partFirst)
        {
            tokens.Add(Advance());
            // The part is on the line: `singer alice on` with nothing after it does not take the
            // next line's first word for its part (the line below is often another singer's).
            if (BeginsLine() || Check(SyntaxKind.EndOfFile))
            {
                _diagnostics.Error(new TextSpan(Math.Max(0, _textPosition - 1), 1), DiagnosticCodes.ExpectedToken,
                    "'on' is followed by the part whose notes are sung: singer alice on lead.");
                tokens.Add(new SyntaxToken(SyntaxKind.Identifier, "", null, null));
            }
            else
                tokens.Add(ExpectPartName());
        }
        if (Check(SyntaxKind.Identifier) && Current.Text == "sings" && !(partFirst && BeginsLine()))
            tokens.Add(Advance());
        else if (partFirst)
        {
            // `on PART` and no `sings`: the words the part names (Music.LyricSinger.LinesOf).
            goto place;
        }
        else
        {
            _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, Current.Text.Length)),
                DiagnosticCodes.SingerNeedsSings,
                "A singer line says whose notes are sung, and the words where they have to be named: "
                + "'singer S on PART', 'singer S on PART sings WORDS'. Neither 'on' nor 'sings' is here.");
            // The rest of the line is the line's: read as statements of their own, `on lead in
            // Verse` was music at the top level and seven errors about it (owner's report 2026-11-12).
            while (endsItsLine && !BeginsLine() && !Check(SyntaxKind.EndOfFile))
                tokens.Add(Advance());
            return new SingerDeclarationGreen([.. tokens]);
        }
        if (IsPartNameToken(Current) && Current.Text != "on" && !IsLanguageDeclaration() && !IsSingerWith() && !IsSingerPlace())
            tokens.Add(Advance());
        // A string where the words are named is a syllable every note is sung on (owner's decision
        // 2026-11-18): `sings "la"`. Its text, quotes and all, is the track's name
        // (Music.GeneratedLyrics.IsSyllable).
        else if (Check(SyntaxKind.StringLiteral) && !BeginsLine())
            tokens.Add(ParseSyllable("singer female on PART sings \"la\""));
        if (!partFirst && Current.Text == "on")
        {
            tokens.Add(Advance());
            tokens.Add(ExpectPartName());
        }
    place:
        ParseSingerPlace(tokens);
        if (IsSingerWith())
            ParseSingerSettings(tokens);
        if (endsItsLine && !BeginsLine() && !Check(SyntaxKind.EndOfFile))
        {
            string word = Current.Text;
            _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, word.Length)),
                DiagnosticCodes.SingerPlaceMalformed,
                word == "transpose"
                    ? "'transpose' is not a word of a singer line. To have the voice sing higher or lower than its part, "
                      + "write 'up 3' (a third above, in the key), 'down 6' or 'octave -1' after the part."
                    : word == "sings"
                    ? "'sings WORDS' comes right after the part, before what of it is sung: singer S on PART sings WORDS up 3 in Chorus."
                    : word == "on"
                    ? "'on PART' comes before what of the part is sung: singer S on PART up 3 in Chorus."
                    : $"'{word}' is not a word of a singer line: after the part come 'up N' or 'down N', 'octave N' and "
                      + "'in SECTION …', in any order, then 'with' and the voice's settings. Another statement goes on a line of its own.");
            while (!BeginsLine() && !Check(SyntaxKind.EndOfFile))
                tokens.Add(Advance());
        }
        return new SingerDeclarationGreen([.. tokens]);
    }

    /// <summary>The string written where words are named — the syllable every note takes — which
    /// has to say one: an empty string is an error here, and stays the token it is.</summary>
    private SyntaxToken ParseSyllable(string example)
    {
        var token = Advance();
        if (string.IsNullOrWhiteSpace(StringLiteral.Value(token.Text)))
            _diagnostics.Error(new TextSpan(_textPosition - token.FullWidth + token.LeadingTriviaWidth, Math.Max(1, token.Width)),
                DiagnosticCodes.ExpectedToken,
                $"The string is the syllable every note is sung on, and this one is empty: {example}.");
        return token;
    }

    /// <summary>
    /// Whether the current word begins one of the clauses that say WHAT of the part a voice
    /// sings (owner's decisions 2026-11-12): <c>up N</c> / <c>down N</c> with a number after
    /// it, <c>octave N</c> with a number or a sign, <c>in NAME</c> with a section's name — each
    /// on the singer's own line. So a lyrics track may still be called up, down or in
    /// (<c>sings up on lead</c>): no number follows it.
    /// </summary>
    private bool IsSingerPlace()
    {
        if (BeginsLine() || BeginsLine(1) || Peek(1) is not { } next)
            return false;
        return Current.Text switch
        {
            SyntaxFacts.SingerUpWord or SyntaxFacts.SingerDownWord => next.Kind == SyntaxKind.IntegerLiteral,
            SyntaxFacts.SingerOctaveWord => next.Kind is SyntaxKind.IntegerLiteral or SyntaxKind.Minus or SyntaxKind.Plus,
            SyntaxFacts.SingerInWord => IsSettingWord(next) && next.Text != "on",
            _ => false,
        };
    }

    /// <summary>
    /// <c>[up N | down N] [octave N] [in SECTION …]</c> after the part and its words, IN ANY ORDER
    /// (owner's decision 2026-11-12, after the evaluation scores: <c>in Chorus up 3</c> is how it
    /// is said, and was two errors), each once: a word of the line and its value made plain
    /// identifiers and numbers for the readers (<see cref="SingerDeclarationSyntax.Interval"/>,
    /// <c>Octaves</c>, <c>Sections</c>).
    /// </summary>
    private void ParseSingerPlace(List<SyntaxToken> tokens)
    {
        bool interval = false, octave = false, sections = false;
        while (IsSingerPlace())
        {
            string word = Current.Text;
            bool again = word switch
            {
                SyntaxFacts.SingerUpWord or SyntaxFacts.SingerDownWord => interval,
                SyntaxFacts.SingerOctaveWord => octave,
                _ => sections,
            };
            if (again)
                _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, word.Length)), DiagnosticCodes.SingerPlaceMalformed,
                    word is SyntaxFacts.SingerUpWord or SyntaxFacts.SingerDownWord
                        ? "A singer line says one interval: 'up N' or 'down N', once."
                        : $"'{word}' is written twice on this singer line.");
            if (word is SyntaxFacts.SingerUpWord or SyntaxFacts.SingerDownWord)
            {
                interval = true;
                tokens.Add(AdvanceAsWord());
                tokens.Add(Advance());
            }
            else if (word == SyntaxFacts.SingerOctaveWord)
            {
                octave = true;
                tokens.Add(AdvanceAsWord());
                if (Check(SyntaxKind.Minus) || Check(SyntaxKind.Plus))
                    tokens.Add(Advance());
                if (Check(SyntaxKind.IntegerLiteral) && !BeginsLine())
                    tokens.Add(Advance());
                else
                    _diagnostics.Error(new TextSpan(_textPosition - 1, 1), DiagnosticCodes.SingerPlaceMalformed,
                        "'octave' on a singer line takes how many: octave -1 sings an octave lower.");
            }
            else
            {
                sections = true;
                tokens.Add(AdvanceAsWord());
                // Every section named: to the end of the line, to the voice's settings, or to
                // the next of these clauses.
                while (IsSettingWord(Current) && !BeginsLine() && !IsSingerWith() && !IsSingerPlace())
                    tokens.Add(AdvanceAsWord());
            }
        }
    }

    /// <summary><c>with NAME …</c> on the singer's own line: the word, and a setting's name after it
    /// on the same line (a lyrics track may still be called with: <c>sings with on lead</c>).</summary>
    private bool IsSingerWith()
        => Current.Text == SyntaxFacts.SingerWithWord && Check(SyntaxKind.Identifier) && !BeginsLine()
            && Peek(1) is { Text: not "on" } next && IsSettingWord(next) && !BeginsLine(1);

    /// <summary>
    /// Whether <paramref name="token"/> is a bare word: what a setting's name or its word value
    /// may be. ⚠️ A word the language keeps for itself too — <c>transpose</c> is an engine's own
    /// setting and a keyword here — because the names after <c>with</c> are the ENGINE's, not
    /// Lily#'s. Until 2026-11-12 only an identifier was taken: <c>with transpose 3</c> ended the
    /// singer line at <c>with</c> (LYS4056) and the rest was read as the FILE's <c>transpose 3</c>,
    /// which moved every note of the piece (found on the owner's report that the number would
    /// not step).
    /// </summary>
    private static bool IsSettingWord(SyntaxToken token)
    {
        if (token.Kind == SyntaxKind.StringLiteral || token.Text.Length == 0)
            return false;
        if (!char.IsLetter(token.Text[0]) && token.Text[0] != '_')
            return false;
        foreach (char c in token.Text)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
                return false;
        }
        return true;
    }

    /// <summary>Takes the current token as a plain word: an identifier, whatever the lexer made
    /// of its spelling (<see cref="IsSettingWord"/>), so that every reader of the line meets one kind.</summary>
    private SyntaxToken AdvanceAsWord()
    {
        var token = Advance();
        return token.Kind == SyntaxKind.Identifier
            ? token
            : new SyntaxToken(SyntaxKind.Identifier, token.Text, token.LeadingTrivia, token.TrailingTrivia);
    }

    /// <summary>True when a line break stands between the token <paramref name="ahead"/> of the
    /// current one and the token before it.</summary>
    private bool BeginsLine(int ahead = 0)
    {
        int at = _position + ahead;
        return at > 0 && at < _tokens.Count
            && ((_tokens[at - 1].TrailingTrivia?.ToFullString().Contains('\n') ?? false)
                || (_tokens[at].LeadingTrivia?.ToFullString().Contains('\n') ?? false));
    }

    /// <summary>
    /// <c>with NAME VALUE NAME VALUE …</c> at the end of a singer line (owner's decisions
    /// 2026-11-12): how the voice sings, by the names its engine takes. A name is a word, or
    /// words joined by dots (<c>mix.Sweet</c>, <c>diffsinger.velocity</c>); a value is a number
    /// (signed, whole or decimal), a word or a quoted string. No commas: name and value
    /// alternate, as a part's own settings do. The settings end with the LINE - a value may be a
    /// word, so the next line's first two words would read as one more setting.
    /// </summary>
    private void ParseSingerSettings(List<SyntaxToken> tokens)
    {
        tokens.Add(Advance());      // with
        bool any = false;
        while (IsSettingWord(Current) && !BeginsLine())
        {
            any = true;
            int nameAt = _textPosition + Current.LeadingTriviaWidth;
            string name = Current.Text;
            tokens.Add(AdvanceAsWord());
            while (Check(SyntaxKind.Dot) && Peek(1) is { } part && IsSettingWord(part) && !BeginsLine())
            {
                tokens.Add(Advance());
                name += "." + Current.Text;
                tokens.Add(AdvanceAsWord());
            }
            bool here = !BeginsLine();
            if (here && Check(SyntaxKind.Minus) && Peek(1) is { Kind: SyntaxKind.IntegerLiteral or SyntaxKind.DecimalLiteral })
            {
                tokens.Add(Advance());
                tokens.Add(Advance());
            }
            else if (here && (Check(SyntaxKind.IntegerLiteral) || Check(SyntaxKind.DecimalLiteral)
                || Check(SyntaxKind.StringLiteral)))
            {
                tokens.Add(Advance());
            }
            else if (here && IsSettingWord(Current))
            {
                tokens.Add(AdvanceAsWord());
            }
            else
            {
                _diagnostics.Error(new TextSpan(nameAt, Math.Max(1, name.Length)), DiagnosticCodes.SingerSettingMalformed,
                    $"'{name}' needs its value: a setting is a name and a value, with {name} 0.3 (a number, a word, or \"default\").");
                return;
            }
        }
        if (!any)
            _diagnostics.Error(new TextSpan(_textPosition - 1, 1), DiagnosticCodes.SingerSettingMalformed,
                "'with' is followed by the voice's settings, each a name and a value: with breathiness 0.3.");
    }

    /// <summary><c>on PART</c> on a score's lyrics row: the word with a part's name after it.</summary>
    private bool IsRowOnClause() => Current.Text == "on" && Peek(1) is { } next && IsPartNameToken(next);

    /// <summary><c>[hidden] [sounds voice|instrument|both]</c> at the end of a staff or tab item:
    /// the score's say on how the part sounds (docs/lyrics-singer-design.md §5).</summary>
    private void ConsumeStaffSound(List<SyntaxToken> tokens)
    {
        // `capo N` before them (owner-approved 2026-11-13, grammar evaluation 3): the capo this
        // ITEM is read with, over the file's `capo N` — `tab gtr capo 2`. The word is taken
        // only with a number after it, so a part named capo is still one (`staff gtr capo` is
        // part gtr and the MIDI-only part capo, as before). What it means on which item is
        // Semantics.ItemCapoValidator's.
        if (Current.Text == Semantics.CapoDirective.Keyword && Peek(1) is { Kind: SyntaxKind.IntegerLiteral })
        {
            tokens.Add(Advance());
            tokens.Add(Advance());
        }
        if (Current.Text == "hidden")
            tokens.Add(Advance());
        if (Current.Text == "sounds" && Peek(1) is { Kind: not (SyntaxKind.CloseBrace or SyntaxKind.EndOfFile) })
        {
            tokens.Add(Advance());
            tokens.Add(Advance());
        }
    }

    /// <summary>The file's <c>language NAME</c>: contextual, so a part may still be called language.</summary>
    private bool IsLanguageDeclaration()
        => Current.Text == Music.LyricLanguage.Keyword && Peek(1)?.Kind == SyntaxKind.Identifier;

    /// <summary><c>language NAME</c> in a lyrics head: the word with a bare word after it. A
    /// <c>language</c> with none (<c>lyrics language { … }</c>) is no track's name either: it is
    /// LYS4089 (owner's decision 2026-12-01).</summary>
    private bool IsLyricsLanguageClause()
        => Check(SyntaxKind.Identifier) && Current.Text == Music.LyricLanguage.Keyword
            && Peek(1) is { Kind: SyntaxKind.Identifier };

    /// <summary>The language's name, refused (LYS4038) unless it is one of the closed vocabulary.</summary>
    private SyntaxToken ParseLanguageName()
    {
        var value = Advance();
        if (Music.LyricLanguage.CodeOf(value.Text) == null)
            _diagnostics.Error(new TextSpan(_textPosition - value.FullWidth + value.LeadingTriviaWidth, Math.Max(1, value.Width)),
                DiagnosticCodes.LyricLanguageUnknown,
                $"'{value.Text}' is not a language: write one of {string.Join(", ", Music.LyricLanguage.Names)}.");
        return value;
    }

    /// <summary>A lyric track's inner section (by-part grouping): <c>section NAME {
    /// syllables }</c>. Its body is lyric measures bound to this lyric track; reuses
    /// <see cref="SectionDeclarationGreen"/> so it resolves through the same
    /// section-name machinery as instrument parts.</summary>
    private SectionDeclarationGreen ParseLyricInnerSection()
    {
        var keyword = Expect(SyntaxKind.SectionKeyword);
        var tilde = ReportDeclarationTilde();
        var name = ExpectPartName();
        var label = ReportSectionLabelInside("a lyrics track", name);
        var openBrace = Expect(SyntaxKind.OpenBrace);
        var measures = new List<GreenNode?>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // A verse `verse 1 { … } verse 2 { … }`: this section's words for its 1st,
            // 2nd, … play.
            if (IsLyricVerseStart())
            {
                measures.Add(ParseLyricVerse());
                continue;
            }

            var measure = ParseLyricMeasure();
            if (measure != null)
                measures.Add(measure);
            else
                break; // no syllable/barline consumed → at the section's close
        }
        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new SectionDeclarationGreen(keyword, tilde, name, label, openBrace, [.. measures], closeBrace);
    }


    // chords [name] { C | G7 C | } — a chord-symbol stream: an independent chord
    // part, placed in a score as a row (`chords name` — above the staff it stands
    // directly over, or a lead-sheet row on its own). The UNNAMED block (2026-10-09) is
    // the file's default track, placed by a bare `chords` row — still a row the score
    // writes, never the removed `chordnames` auto-alignment above "the co-written part's
    // staff" (LYS0032, 2026-08-19), whose association no text stated.
    private ChordPartBlockGreen ParseChordPartBlock()
    {
        var keyword = Expect(SyntaxKind.ChordsKeyword);
        // No name before `for`: the unnamed track.
        var name = Check(SyntaxKind.Identifier)
            && !(Current.Text == Semantics.ChordTrackPitch.ForWord && Peek(1)?.Kind != SyntaxKind.OpenBrace)
            ? Advance() : (SyntaxToken?)null;
        // `chords tpc for tp { … }`: the track is typed in tp's letters (owner's decision
        // 2026-10-28, Semantics.ChordTrackPitch). Contextual like the lyrics' `sings`.
        SyntaxToken? forKeyword = null, forTarget = null;
        if (Check(SyntaxKind.Identifier) && Current.Text == Semantics.ChordTrackPitch.ForWord
            && Peek(1)?.Kind != SyntaxKind.OpenBrace)
        {
            forKeyword = Advance();
            forTarget = IsPartNameToken(Current) ? Advance() : null;
        }
        var openBrace = Expect(SyntaxKind.OpenBrace);
        var items = new List<GreenNode?>();
        List<(int At, TextSpan Span)>? breaks = null;

        // The row's sound at the block's head, as a part header writes it (owner's decision 2026-12-03):
        // `chords prog { midiInstrument "string ensemble 1"  sound "HALion Sonic/Warm Pad" }` — the General
        // MIDI sound its track plays and the VST3 sound Suonatore plays it with (Semantics.ChordRowSettings).
        // Written once, a block of them alone at the top level; ChordPartBlockSyntax.Properties reads them,
        // Items passes them by.
        while (Check(SyntaxKind.Identifier) && Semantics.ChordRowSettings.IsSetting(Current.Text))
            items.Add(ParsePartProperty());

        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // By-part chord track: a `chords` block may hold its own `section`
            // blocks (dual of a part's inner sections), so a chord progression can be
            // written per section and replayed by the structure —
            //   chords harmony { section A { c1 | f1 } section B { c1 } }
            if (Check(SyntaxKind.SectionKeyword))
            {
                items.Add(ParseChordInnerSection());
                continue;
            }

            AddChordBodyItem(items, ref breaks);
        }

        ReportChordBreaksInsideABar(items, breaks);
        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new ChordPartBlockGreen(keyword, name, openBrace, [.. items], closeBrace, forKeyword, forTarget);
    }

    /// <summary>Reads one item of a chords body into <paramref name="items"/> — a stray token
    /// reported and kept (<see cref="SkipStrayChordToken"/>) — noting where each break
    /// directive stands for <see cref="ReportChordBreaksInsideABar"/>.</summary>
    private void AddChordBodyItem(List<GreenNode?> items, ref List<(int At, TextSpan Span)>? breaks)
    {
        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, Current.Width));
        var item = ParseChordBodyItem();
        if (item is BreakGreen)
            (breaks ??= new List<(int, TextSpan)>()).Add((items.Count, span));
        // A `time` after an entry of its bar: the row writes a meter at a bar's head only.
        if (item is TimeSignatureGreen or TempoDeclarationGreen or KeySignatureGreen && ChordSlotBefore(items, items.Count))
        {
            var (word, what, example) = item switch
            {
                TimeSignatureGreen => ("time", "meter", "| time 2/4 C |"),
                TempoDeclarationGreen => ("tempo", "tempo", "| tempo 72 C |"),
                _ => ("key", "key", "| key d major I |"),
            };
            _diagnostics.Error(span, DiagnosticCodes.ChordsTimeInsideBar,
                $"'{word}' stands inside a bar of a chords track, after a chord of it. A chords track "
                + $"changes the {what} at a bar's head only: write it right after the '|' ({example}).");
        }
        items.Add(item ?? SkipStrayChordToken());
    }

    /// <summary>
    /// A chords track takes <c>break</c> / <c>noBreak</c> / <c>pageBreak</c> /
    /// <c>noPageBreak</c> AT A BAR LINE (owner's decision 2026-11-13) — before it
    /// (<c>F break |</c>) or after it (<c>| break G</c>), the two places a part's music reads as
    /// "after this bar" (<c>MeasureBuilder.SetBreak</c>'s two arms). With chords on both sides
    /// of it in one bar (<c>C break F |</c>) the word would be the bar-splitting break of a
    /// part's music, which a chords track does not have: reported here (LYS1069), kept in the
    /// tree, and read by nobody (<c>Svg.Collector.ChordTrackBreaks</c> passes it by).
    /// </summary>
    private void ReportChordBreaksInsideABar(List<GreenNode?> items, List<(int At, TextSpan Span)>? breaks)
    {
        if (breaks == null)
            return;
        foreach (var (at, span) in breaks)
        {
            if (!ChordBreakStandsInsideABar(items, at))
                continue;
            string word = ((SyntaxToken)items[at]!.GetSlot(0)!).Text;
            _diagnostics.Error(span, DiagnosticCodes.ChordsBreakInsideBar,
                $"'{word}' stands inside a bar of a chords track, with chords on both sides of it. "
                + $"A chords track takes '{word}' at a bar line only: write it before or after the '|' "
                + "(F break | or | break G), or inside the bar in a part's music, where it breaks the bar.");
        }
    }

    /// <summary>True when a chord, a rest or a <c>.</c> of the same bar stands before
    /// <paramref name="at"/> (a bar line or an inner section closes the bar).</summary>
    internal static bool ChordSlotBefore(IReadOnlyList<GreenNode?> items, int at)
    {
        for (int i = at - 1; i >= 0; i--)
            switch (items[i]?.Kind)
            {
                case SyntaxKind.ChordEntry or SyntaxKind.Rest or SyntaxKind.ChordExtend or SyntaxKind.PercentMarkItem:
                    return true;
                case SyntaxKind.Barline or SyntaxKind.SectionDeclaration:
                    return false;
            }
        return false;
    }

    /// <summary>True when the break directive at <paramref name="at"/> has a chord, a rest or a
    /// <c>.</c> of the same bar on BOTH sides — other break directives and stray tokens between
    /// are passed over, a bar line, an inner section or the list's end closes the bar.</summary>
    internal static bool ChordBreakStandsInsideABar(IReadOnlyList<GreenNode?> items, int at)
    {
        return Slot(-1) && Slot(+1);

        bool Slot(int step)
        {
            for (int i = at + step; i >= 0 && i < items.Count; i += step)
                switch (items[i]?.Kind)
                {
                    case SyntaxKind.ChordEntry or SyntaxKind.Rest or SyntaxKind.ChordExtend or SyntaxKind.PercentMarkItem:
                        return true;
                    case SyntaxKind.Barline or SyntaxKind.SectionDeclaration:
                        return false;
                }
            return false;
        }
    }

    /// <summary>A chord track's inner section (by-part grouping): <c>section NAME {
    /// chord-entries }</c>. Its body is chord entries + barlines (not general music),
    /// bound to this chord part; reuses <see cref="SectionDeclarationGreen"/> so it
    /// resolves through the same section-name machinery as instrument parts.</summary>
    private SectionDeclarationGreen ParseChordInnerSection()
    {
        var keyword = Expect(SyntaxKind.SectionKeyword);
        var tilde = ReportDeclarationTilde();
        var name = ExpectPartName();
        var label = ReportSectionLabelInside("a chords track", name);
        var openBrace = Expect(SyntaxKind.OpenBrace);
        var items = new List<GreenNode?>();
        List<(int At, TextSpan Span)>? breaks = null;
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
            AddChordBodyItem(items, ref breaks);
        ReportChordBreaksInsideABar(items, breaks);
        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new SectionDeclarationGreen(keyword, tilde, name, label, openBrace, [.. items], closeBrace);
    }

    /// <summary>
    /// A token a chord block's body cannot read: REPORTED, and then kept in the tree.
    /// </summary>
    /// <remarks>
    /// ⚠️ KEEPING IT IS THE WHOLE POINT. Consuming it with a bare <c>Advance()</c> — what
    /// this did until 2026-08-11 — drops the token's WIDTH, and every source offset after
    /// it shifts by that much. Measured on a real file: a
    /// <c>chords prog { C | F | G | C }</c> lost 8 characters (four uppercase roots and
    /// their spaces), so a later <c>score</c>'s title carried a data-pos 8 short and
    /// clicking that title in the preview put the caret on the <c>title</c> keyword
    /// instead of inside its string. NOTHING reported it — the only symptom was that the
    /// tree stopped round-tripping. Same lesson as the part-header <c>key</c>
    /// (ParsePartDeclaration): a parser that silently skips a token breaks every
    /// position-based feature downstream, and <c>ToFullString() == source</c> is the
    /// detector.
    /// </remarks>
    private int _strayChordRunEnd = -1;

    private SyntaxToken SkipStrayChordToken()
    {
        string text = Current.Text;
        int ink = _textPosition + Current.LeadingTriviaWidth;
        var span = new TextSpan(ink, text.Length);
        // One report per GLUED run: a stray like 'a:m' is several adjacent tokens, and
        // three errors for one chord would bury the one message that matters.
        bool continuesRun = ink == _strayChordRunEnd;
        _strayChordRunEnd = ink + text.Length;
        if (continuesRun)
            return Advance();
        // One message for every stray (owner decision 2026-09-15).
        _diagnostics.Error(span, DiagnosticCodes.ChordBlockBadMember,
            $"'chords' takes chord symbols ('Am', 'G7'), '.', 'r'/'R' (N.C.) and barlines; "
            + $"'{text}' is none of these.");
        return Advance();
    }

    /// <summary>One item of a chord-block body: a barline, a chord symbol, a slot
    /// extension <c>.</c>, or a bare rest — or null for a stray token (the caller
    /// reports and keeps it).</summary>
    private GreenNode? ParseChordBodyItem()
    {
        if (SyntaxFacts.IsMeasureBarlineKind(Current.Kind))
            return ParseBarline();
        // `break` / `noBreak` / `pageBreak` / `noPageBreak` at a bar line, meaning what they
        // mean in a part's music (owner's decision 2026-11-13: a chord chart's line breaks had
        // nowhere to be written but a form). Where in the bar it may stand:
        // ReportChordBreaksInsideABar.
        if (Current.Kind is SyntaxKind.BreakKeyword or SyntaxKind.NoBreakKeyword
            or SyntaxKind.PageBreakKeyword or SyntaxKind.NoPageBreakKeyword)
            return ParseBreak();
        // A volta ending, as a part's music writes it (docs/inline-repeat-design.md): `[1.`
        // opens it and `]` closes it — two marks among the row's items, the chords between
        // them the row's own (VoltaEndSyntax says why it is not a node around them).
        if (Check(SyntaxKind.OpenBracket)
            && (Peek(1).Kind == SyntaxKind.IntegerLiteral
                || (Peek(1).Kind == SyntaxKind.DecimalLiteral && Peek(2).Kind == SyntaxKind.Dot)))
        {
            var openBracket = Advance();
            var (number, separator, endNumber, more, dot) = ParseVoltaPasses();
            return new InlineVoltaGreen(openBracket, number, separator, endNumber, more, dot, [], null);
        }
        if (Check(SyntaxKind.CloseBracket))
            return new VoltaEndGreen(Advance());
        // `time 2/4` at a bar's head (Orecchiante's request 13, owner's decision 2026-11-16): the meter
        // from that bar, for the whole score, as a part's music writes it. Where in the bar it may
        // stand: ReportChordTimeInsideABar.
        if (Check(SyntaxKind.TimeKeyword))
            return ParseTimeSignature();
        // `tempo "Slower" 4 = 72` at a bar's head, the same rule as `time` (owner's decision
        // 2026-11-16): the score's tempo from there, as a part's music writes it.
        if (Check(SyntaxKind.TempoKeyword))
            return ParseTempoDeclaration();
        // `key d major` at a bar's head (owner's decision 2026-11-16): THIS ROW's key from that bar
        // — the key its degrees are read in — as a part's `key` is that part's alone.
        if (Check(SyntaxKind.KeyKeyword))
            return ParseKeySignature();
        // `%`: the bar before, again (owner's decision 2026-11-16) — the chart's bar-repeat sign.
        // A bar of its own: `| G C | % | % |`. Where it may stand: ReportChordPercents.
        if (Check(SyntaxKind.PercentMark))
            return new PercentMarkGreen(Advance());
        // A navigation mark, as a part's music writes it: a chart's segno, coda and D.S.
        if (Current.Kind is SyntaxKind.SegnoKeyword or SyntaxKind.FineKeyword or SyntaxKind.CodaKeyword
            or SyntaxKind.DcKeyword or SyntaxKind.DsKeyword or SyntaxKind.ToKeyword)
            return ParseNavigationMark();
        // '.' — the previous entry holds through one more slot of the measure's
        // beat grid (GRAMMAR_AUDIT 8.1: measure-relative placement, no durations).
        if (Check(SyntaxKind.Dot))
            return new ChordExtendGreen(Advance());
        // A chord symbol as it prints: an UPPERCASE root opens a glued token run
        // (Am, F#m, C7-9, Cmaj7/E). 'R' is not a root — the rest arm below has it,
        // which is what keeps "uppercase = root" and "R = rest" out of each
        // other's way (GRAMMAR_AUDIT 9, the R1 measurement).
        if (Current.Kind == SyntaxKind.Identifier
            && Current.Text.Length > 0 && Current.Text[0] is >= 'A' and <= 'G')
            return ParseChordEntry();
        // …or a ROMAN degree of the key (Imaj7, V7, IIm7, bVII, #IVm7-5, V7/V, I/3). The two
        // spellings cannot collide: an absolute root is A-G and a numeral is I or V, so
        // this arm decides only what it alone can start. Which KEY it means is not the
        // parser's business — ChordNameCollector resolves it against the key at the bar.
        if (StartsRomanChordEntry())
            return ParseChordEntry();
        // r / R in a chord row: a rest prints the no-chord symbol and occupies ONE
        // SLOT of the grid (no duration — a glued digit falls to the stray-token
        // report like any other).
        // LILYPOND-REF: scm/scheme-engravers.scm:1520-1527 Current_chord_text_engraver
        //   — general-rest-event sets currentChordText to noChordSymbol.
        // ⚠️ NOT `s` (owner decision 2026-09-04, HANDOFF §3): a silent slot is spelled
        // '.' — at a bar's head too — and an empty bar '| |', so a spacer would say nothing
        // those two do not; it falls to the stray report.
        if (Current.Kind is SyntaxKind.RestR or SyntaxKind.RestR_Full)
        {
            var rest = Advance();
            // `r@todo("…")`: a doubt about a no-chord slot (ChordRowMarks).
            return new RestGreen(rest, null, articulations: ChordRowMarks(rest));
        }
        return null;
    }

    /// <summary>
    /// The marks GLUED to a chords-row entry or rest — <c>G@todo</c>, <c>Am7@todo("Am7 or
    /// C?")</c>, <c>F(133211)@todo(o12 "…")</c>, <c>r@todo</c> — read as a note's marks are
    /// (<see cref="ParseArticulations"/>), or null when none is written.
    /// </summary>
    /// <remarks>
    /// Owner's decision 2026-10-11 (docs/todo-memo-design.md §5): a chord chart has no notes,
    /// so a doubt about a chord had nowhere to go. A chords row takes <c>@todo</c> and nothing
    /// else; any other mark is KEPT in the tree (so it still spells the source) and reported by
    /// TodoValidator, not dropped here. The marks are child NODES after the entry's tokens, so
    /// everything that reads the symbol or its shapes from the entry's direct tokens
    /// (<c>ChordEntrySyntax.SymbolText</c>, <c>ShapeWords</c>, the stepping key) never sees them.
    /// A '@' after a space belongs to no entry and stays the stray it always was.
    /// </remarks>
    private GreenNode?[]? ChordRowMarks(SyntaxToken last)
        => last.TrailingTriviaWidth == 0 && Check(SyntaxKind.At) ? ParseArticulations() : null;

    /// <summary>True when the token run starting here opens a ROMAN degree entry: a
    /// numeral (I… / V…), or an accidental prefix GLUED to one (<c>bVII</c>, <c>#IV</c>).
    /// </summary>
    /// <remarks>
    /// ⚠️ The flat prefix is where this needs a second token. <c>#</c> lexes as a BadToken
    /// (tolerated inside a chords body) and <c>b</c> as a PITCH — the lowercase note — so
    /// neither says "chord" on its own, and a bare <c>b</c> must keep falling through to
    /// the stray report (a lowercase entry is no chord symbol). Only when the next
    /// token is glued AND is a numeral does the run open. The numeral test is a first
    /// letter, not a full parse: the string grammar is
    /// <c>ChordStructure.TryParseRomanEntry</c>'s, and this only decides where the run
    /// begins (the same division of labour <see cref="IsChordSymbolToken"/> has).
    /// </remarks>
    private bool StartsRomanChordEntry()
    {
        // A numeral, possibly behind flat prefixes: `bVII` lexes as ONE identifier (the
        // lowercase b is not a pitch token here — MEASURED: the stray report quoted the
        // whole word, and took its non-pitch arm), so the accidental is stripped from the
        // TEXT rather than looked for in an earlier token.
        if (Current.Kind == SyntaxKind.Identifier && StartsWithNumeral(Current.Text))
            return true;
        // `#` is the one prefix that stays its own token: it lexes as a BadToken, which the
        // chords-body region tolerates, and glues onto the numeral through the run.
        return Current.Kind == SyntaxKind.BadToken && Current.Text == "#"
            && Current.TrailingTriviaWidth == 0
            && Peek(1) is { Kind: SyntaxKind.Identifier } next && StartsWithNumeral(next.Text);

        // First letter only. The string grammar is ChordStructure.TryParseRomanEntry's;
        // this decides where the RUN begins, the same division IsChordSymbolToken keeps.
        static bool StartsWithNumeral(string text)
        {
            int i = 0;
            while (i < text.Length && (text[i] == 'b' || text[i] == '♭' || text[i] == '♯'))
                i++;
            return i < text.Length && (text[i] == 'I' || text[i] == 'V');
        }
    }

    // A token a chord-symbol run may continue with, GLUED to the previous one:
    // letters/digits (Am, G7, maj7), '#' and the chart glyphs ♭ ♯ ° △ (BadTokens
    // everywhere else — tolerated by the Parser constructor's chords-body region),
    // '+'/'-' alterations (C7-9, C+), '/' bass. The STRING grammar is
    // ChordStructure.TryParseChordEntry's; this set only bounds the run.
    private static bool IsChordSymbolToken(SyntaxToken token) => token.Kind switch
    {
        SyntaxKind.Identifier or SyntaxKind.IntegerLiteral
            or SyntaxKind.Minus or SyntaxKind.Plus or SyntaxKind.Slash => true,
        SyntaxKind.BadToken => Music.ChordSymbolSpelling.IsSymbolGlyph(token.Text),
        _ => false,
    };

    // A degree entry's flat bass digit, `IV/b7`: the lowercase `b` after the '/' lexes as a
    // note (`b`, or `b7` with its "duration"), which no chord run takes otherwise — only
    // straight after a '/' does it continue one (owner's decision 2026-10-14, session 905:
    // `/` + a digit is the bass, `/` + a numeral the function's target).
    private static bool IsFlatBassDigitAfterSlash(SyntaxToken prev, SyntaxToken token)
        => prev.Kind == SyntaxKind.Slash
           && token.Text.Length > 0 && token.Text.TrimStart('b').All(char.IsAsciiDigit)
           && token.Text[0] == 'b';

    // One printed chord symbol: the glued run from its uppercase root. The run,
    // not the token, is the entry (the MarkArgument rule): ChordEntrySyntax
    // re-joins the texts and the collector hands them to the ONE string parser.
    private ChordEntryGreen ParseChordEntry()
    {
        var tokens = new List<GreenNode?>();
        var prev = Advance();
        tokens.Add(prev);
        while (prev.TrailingTriviaWidth == 0
               && (IsChordSymbolToken(Current) || IsFlatBassDigitAfterSlash(prev, Current)))
        {
            prev = Advance();
            tokens.Add(prev);
        }
        // The chord diagram's shapes, in parentheses GLUED to the symbol (owner's design
        // 2026-09-28, HANDOFF §2 K1): `F(133211)`, `F(133211 2010)`,
        // `F(guitar 133211 ukulele 2010)`, `F/A(x03211)`. The words inside are read by
        // Music.ChordShapes.ParseWords, the grammar @chord's words share; the parser only
        // bounds them. '(' meant nothing in a chords body before (it fell to the stray-token
        // report), so no spelling changes meaning. A '(' after a space is still a stray.
        // A SECOND glued group (session 967): the first may be the symbol's alteration list
        // — `C7(b9, #11)(x32310)` — which ChordEntrySyntax tells from the shapes by its
        // words (Music.ChordSymbolSpelling.IsAlterationList); the parser bounds up to two.
        for (int group = 0; group < 2 && prev.TrailingTriviaWidth == 0 && Check(SyntaxKind.OpenParen); group++)
        {
            tokens.Add(Advance());
            while (!Check(SyntaxKind.CloseParen) && !Check(SyntaxKind.CloseBrace)
                   && !Check(SyntaxKind.OpenBrace) && !Check(SyntaxKind.EndOfFile)
                   && !SyntaxFacts.IsMeasureBarlineKind(Current.Kind))
                tokens.Add(Advance());
            prev = Expect(SyntaxKind.CloseParen);
            tokens.Add(prev);
            // The bass after the alteration list, as a chart prints it: `C7(b9)/E` — a glued
            // '/' continues the symbol's run (and the shapes may still follow in a group).
            if (group == 0 && prev.TrailingTriviaWidth == 0 && Check(SyntaxKind.Slash))
            {
                prev = Advance();
                tokens.Add(prev);
                while (prev.TrailingTriviaWidth == 0
                       && (IsChordSymbolToken(Current) || IsFlatBassDigitAfterSlash(prev, Current)))
                {
                    prev = Advance();
                    tokens.Add(prev);
                }
            }
        }
        // `G@todo("…")` — after the symbol, or after its shapes (ChordRowMarks).
        if (ChordRowMarks(prev) is { } marks)
            tokens.AddRange(marks);
        return new ChordEntryGreen([.. tokens]);
    }

    /// <summary>Any barline token that ends a lyric measure (excludes the dashed
    /// barline, matching the chord-block set).</summary>
    private static bool IsLyricBarline(SyntaxKind kind) => SyntaxFacts.IsMeasureBarlineKind(kind);

    /// <summary>
    /// Does a verse open here: the contextual word <c>verse</c>, then a header
    /// (<c>~</c>? number ((<c>,</c>|<c>-</c>) number)*), then <c>{</c>? Contextual like
    /// <c>sings</c>: a lyric syllable "verse" followed by anything else stays a syllable, and
    /// a part or track may still be named <c>verse</c>.
    /// </summary>
    private bool IsLyricVerseStart()
    {
        if (!Check(SyntaxKind.Identifier) || Current.Text != "verse")
            return false;
        int i = 1;
        if (Peek(i).Kind == SyntaxKind.Tilde) i++;
        if (Peek(i).Kind != SyntaxKind.IntegerLiteral) return false;
        i++;
        while (Peek(i).Kind is SyntaxKind.Comma or SyntaxKind.Minus && Peek(i + 1).Kind == SyntaxKind.IntegerLiteral)
            i += 2;
        while (IsVerseExpressionAt(i))
            i += 2;
        return Peek(i).Kind == SyntaxKind.OpenBrace;
    }

    /// <summary>An expression on a verse's header at <paramref name="i"/> tokens ahead — an
    /// <c>@</c> and the word after it (<c>verse 2@whisper {</c>; Music.LyricExpressions).</summary>
    private bool IsVerseExpressionAt(int i)
        => Peek(i).Kind == SyntaxKind.At
           && Peek(i + 1).Kind is not (SyntaxKind.OpenBrace or SyntaxKind.CloseBrace or SyntaxKind.EndOfFile or SyntaxKind.At);

    /// <summary>Parse a lyric verse: <c>verse 1 { syllable syllable | … }</c> (owner's design
    /// 2026-11-01). The header names the section's play(s) — a single number, a comma list
    /// (<c>verse 1,3 { }</c>), a dash range (<c>verse 1-2 { }</c>), with an optional leading
    /// <c>~</c> that HIDES the stanza number (<c>verse ~1 { }</c>) while the words still apply
    /// — so a repeated or reprised section carries different words each time; the body is
    /// ordinary lyric measures.</summary>
    private LyricVerseGreen ParseLyricVerse()
    {
        var opener = Advance();   // the `verse` word

        // Header: `~? number ((',' | '-') number)*`. A leading `~` hides the stanza
        // number (the words still apply to the listed plays); ',' lists, '-' ranges.
        var header = new List<GreenNode?>();
        if (Check(SyntaxKind.Tilde))
            header.Add(Advance());
        header.Add(Expect(SyntaxKind.IntegerLiteral));
        while (Check(SyntaxKind.Comma) || Check(SyntaxKind.Minus))
        {
            header.Add(Advance());                       // ',' or '-'
            header.Add(Expect(SyntaxKind.IntegerLiteral));
        }

        // The verse's expressions (`verse 2@whisper {`, Music.LyricExpressions; Cantoria's request 4):
        // each syllable inside sings them, LyricSyllableReader.VerseExpressions reads them back.
        if (IsVerseExpressionAt(0))
        {
            int start = _textPosition + Current.LeadingTriviaWidth, end = start;
            var tail = new System.Text.StringBuilder();
            while (IsVerseExpressionAt(0))
            {
                var at = Advance();
                var name = Advance();
                header.Add(at);
                header.Add(name);
                tail.Append('@').Append(name.Text);
                end = _textPosition - name.TrailingTriviaWidth;
            }
            string written = "verse " + string.Concat(header.OfType<SyntaxToken>().Select(t => t.Text));
            var (_, problem) = Music.LyricExpressions.Read(tail.ToString(), written, block: "verse");
            if (problem != null)
                _diagnostics.Error(new TextSpan(start, end - start), DiagnosticCodes.LyricExpression, problem);
        }

        var openBrace = Expect(SyntaxKind.OpenBrace);

        var measures = new List<GreenNode?>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            var measure = ParseLyricMeasure();
            if (measure != null)
                measures.Add(measure);
            else
                break;
        }

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        return new LyricVerseGreen(opener, [.. header], openBrace, [.. measures], closeBrace);
    }

    /// <summary>
    /// Parse a single lyric measure: syllable syllable ... |
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/lyric-engraver.cc:167 stop_translation_timestep
    /// </remarks>
    private LyricMeasureGreen? ParseLyricMeasure()
    {
        var syllables = new List<GreenNode?>();

        while (!IsLyricBarline(Current.Kind) && !Check(SyntaxKind.CloseBrace)
            && !Check(SyntaxKind.EndOfFile))
        {
            var syllable = ParseLyricSyllable();
            if (syllable != null)
            {
                syllables.Add(syllable);
            }
            else
            {
                // Unknown token - skip to prevent infinite loop (error recovery)
                Advance();
            }
        }

        // Any barline kind ends a lyric measure — single `|`, compound `||`/`|.`,
        // or a repeat bar — so a measure break is honored however it's written.
        if (IsLyricBarline(Current.Kind))
        {
            var barline = Advance();
            return new LyricMeasureGreen([.. syllables], barline);
        }

        // No barline found - might be at end of block
        if (syllables.Count > 0)
        {
            // Create a synthetic, zero-width barline token. This is a NON-error
            // path (a valid lyrics block whose last measure omits the trailing
            // '|' before '}'), so the token must add no width or every following
            // node's Position would drift and ToFullString would emit a phantom '|'.
            var syntheticBar = new SyntaxToken(SyntaxKind.Bar, "", null, null);
            return new LyricMeasureGreen([.. syllables], syntheticBar);
        }

        return null;
    }

    /// <summary>
    /// Parse a single lyric syllable.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/lyric-engraver.cc:60-88 process_music
    ///
    /// Handles:
    /// - Identifier: syllable text (e.g., "Hap", "py")
    /// - Identifier + Minus, GLUED: word continuation (e.g., "Hap-")
    /// - Minus Minus, GLUED: syllable break marker (--)
    /// - Tilde: melisma (~)
    /// - Underscore: extender (_)
    ///
    /// ⚠️ "GLUED" is load-bearing, not decoration. Both of those arms build a NEW
    /// token out of two, keeping only the pair's outer trivia — so whatever sat
    /// between them is not stored anywhere, and a green width is what every later
    /// position is summed from. Taking a DETACHED hyphen is how `la -- la` came
    /// back out of the tree as `la-- la`. A detached '-' is simply the next
    /// syllable's connector; LyricSyllableReader.Classify reads it the same way.
    /// </remarks>
    private LyricSyllableGreen? ParseLyricSyllable()
    {
        // Melisma: ~
        if (Check(SyntaxKind.Tilde))
        {
            return new LyricSyllableGreen(Advance());
        }

        // Skip/Extender: _
        if (Check(SyntaxKind.Underscore))
        {
            return new LyricSyllableGreen(Advance());
        }

        // Hyphen connector: -- (syllable break marker)
        // In Lilypond, -- separates syllables within a word
        if (Check(SyntaxKind.Minus))
        {
            var first = Advance();
            // The two hyphens fuse into ONE "--" token only when they are ADJACENT.
            // The fused token carries the pair's OUTER trivia, so fusing a detached
            // pair ("- -") would silently swallow the space between them — the very
            // width this arm's comment promises to keep. A detached second '-' is
            // just the next syllable's connector, and Classify reads two Hyphen
            // markers exactly as it reads one.
            if (Check(SyntaxKind.Minus)
                && first.TrailingTriviaWidth == 0 && Current.LeadingTriviaWidth == 0)
            {
                var second = Advance(); // consume second minus
                // Return as special marker token, preserving the outer trivia of
                // the two consumed minuses so the tree round-trips (adjacent "--").
                return new LyricSyllableGreen(
                    new SyntaxToken(SyntaxKind.Identifier, "--",
                        first.LeadingTrivia, second.TrailingTrivia));
            }
            // Single minus - treat as connector (rare but handle gracefully)
            return new LyricSyllableGreen(first);
        }

        // Text syllable: an identifier, OR any word that merely happens to lex as
        // a reserved token. Inside a lyrics block everything up to | or } is free
        // text, so syllables like "to", "time", "key" (keywords elsewhere) and
        // single letters that look like pitches ("a".."g") or dynamics ("f","p")
        // must still render. The special lyric tokens (~ _ -) are handled above
        // and the measure delimiters (| }) are stopped by the caller, so anything
        // reaching here is a syllable — normalize it to a plain identifier token.
        int inkStart = _textPosition + Current.LeadingTriviaWidth;
        var text = Advance();
        var word = new System.Text.StringBuilder(text.Text);

        // A word can lex as several ADJACENT tokens (no whitespace between them):
        // an apostrophe splits "'ry"/"don't", a letter run, etc. Glue any
        // immediately-following token onto the syllable so one written word is one
        // syllable (else the stray "'" consumes a note of its own and shifts every
        // following syllable). Whitespace lives as TRAILING trivia on the previous
        // token, so "no space between" means the previous token has no trailing
        // trivia. Stop at a connector (- ~ _) or a delimiter (| }).
        var prev = text;
        bool merged = false;
        while (true)
        {
            if (prev.TrailingTriviaWidth != 0 || Current.LeadingTriviaWidth != 0)
                break;
            var k = Current.Kind;
            if (k is SyntaxKind.Bar or SyntaxKind.CloseBrace or SyntaxKind.EndOfFile
                or SyntaxKind.Minus or SyntaxKind.Underscore)
                break;
            if (k == SyntaxKind.Tilde)
            {
                // An INTERIOR '~' (glued on both sides: "va~ga") is a lyric
                // ELISION and belongs to the word; a '~' at a word boundary
                // stays the melisma marker.
                // LILYPOND-REF: lyric tie "va~ga".
                var nxt = Peek(1);
                bool interior = Current.TrailingTriviaWidth == 0
                    && nxt != null && nxt.LeadingTriviaWidth == 0
                    && nxt.Kind != SyntaxKind.Bar && nxt.Kind != SyntaxKind.CloseBrace
                    && nxt.Kind != SyntaxKind.EndOfFile && nxt.Kind != SyntaxKind.Minus
                    && nxt.Kind != SyntaxKind.Tilde && nxt.Kind != SyntaxKind.Underscore;
                if (!interior)
                    break;
            }
            prev = Advance();
            word.Append(prev.Text);
            merged = true;
        }

        // A READING glued to the word — 漢[かん] (Music.LyricReading; owner's decision
        // 2026-11-08): '[' and ']' lex as their own tokens and the loop above glued them on, so
        // the word is read here for its shape. Malformed brackets (a '[' after a space, an
        // unclosed or empty reading, a stray ']') are an error on the syllable, which still
        // prints as written. A quoted syllable is its words and nothing else, brackets included.
        // (A reading that is not kana, in Japanese words, is a warning — LYS4037 — and not said
        // here since 2026-11-18: the words' language is the tree's to say, not the syllable's.
        // Semantics.LyricReadingKanaValidator.)
        // EXPRESSIONS glued last — ゆ@breathy, き@whisper@breathOut (Music.LyricExpressions;
        // Cantoria's request 4, 2026-12-01) — are read in the same place: an unknown word, a mark
        // of the note's, a word before a bracket is LYS4088. '@' in a lyric was plain text until
        // then, and no file wrote one; a quoted syllable ("a@b") still prints it.
        string raw = word.ToString();
        if (Music.LyricReading.HasMarks(raw) && !Syntax.StringLiteral.IsClosed(raw))
        {
            var span = new TextSpan(inkStart, _textPosition - prev.TrailingTriviaWidth - inkStart);
            var parsed = Music.LyricReading.Parse(raw);
            if (parsed.ReadingProblem != null)
                _diagnostics.Error(span, DiagnosticCodes.LyricReadingMalformed, parsed.ReadingProblem);
            if (parsed.ExpressionProblem != null)
                _diagnostics.Error(span, DiagnosticCodes.LyricExpression, parsed.ExpressionProblem);
        }

        // Trailing hyphen (word continuation, e.g. "Hap-"). Keep the first token's
        // leading trivia and the hyphen's trailing trivia so the tree round-trips.
        //
        // ⚠️ ONLY when the hyphen is GLUED to the word. This branch used to take any
        // following '-', and the glued token keeps only the word's LEADING trivia and
        // the hyphen's TRAILING trivia — so on `la -- la` the space between the word
        // and the mark went into neither and left the tree. The syllable came back
        // out as `la--`, the block was two characters short, and a green width is
        // what every later position is summed from: measured 2026-08-16, the first
        // note of `section A { lyrics L { la -- la -- } v { c4 d e f | } }` stands at
        // 49 and its SVG data-pos said 47. A DETACHED '-' / '--' is the connector
        // spelling and belongs to the next syllable, where the Minus arm above stores
        // both characters with their trivia. Nothing downstream can tell the two
        // apart — LyricSyllableReader.Classify folds `la-`+`-` and `la`+`--` onto the
        // same Hyphen connector on the same syllable — which is why only the tree's
        // own text, and no engraving, ever showed this.
        if (Check(SyntaxKind.Minus)
            && prev.TrailingTriviaWidth == 0 && Current.LeadingTriviaWidth == 0)
        {
            var hyphen = Advance();
            return new LyricSyllableGreen(
                new SyntaxToken(SyntaxKind.Identifier, word.Append(hyphen.Text).ToString(),
                    text.LeadingTrivia, hyphen.TrailingTrivia));
        }

        // A lone identifier is returned verbatim so its trivia is preserved exactly.
        if (!merged && text.Kind == SyntaxKind.Identifier)
            return new LyricSyllableGreen(text);

        // Otherwise rebuild as one identifier, keeping the outer trivia.
        return new LyricSyllableGreen(
            new SyntaxToken(SyntaxKind.Identifier, word.ToString(),
                text.LeadingTrivia, prev.TrailingTrivia));
    }

    /// <summary>
    /// Parse part block: partName [options] { ... }
    /// </summary>
    private PartBlockGreen ParsePartBlock()
    {
        var partName = ExpectPartName();

        // Parse optional options (transpose, octave, instrument, clef)
        var options = new List<GreenNode?>();
        while (IsPartOption())
        {
            options.Add(ParsePartOption());
        }

        // A strokes part's cell reads a bare value as a stroke (_strokesBody), wherever the
        // `strokes NAME` declaration stands in the file (_strokesNames).
        bool wasStrokes = _strokesBody;
        _strokesBody = _strokesNames.Contains(partName.Text);
        try
        {
            // Body can be: { ... } or variable reference
            GreenNode body;
            if (Check(SyntaxKind.OpenBrace))
            {
                body = ParseMusicBlock();
            }
            else if (Check(SyntaxKind.Identifier))
            {
                // Variable reference: partName { existingVariable }
                body = new VariableReferenceGreen(Advance());
            }
            else
            {
                // Error recovery: tokens between the cell's name and its '{' on the same line
                // are named once and kept, so the cell's braces still pair and the rest of the
                // file parses as written. Anything else: expect a block.
                int stray = 0;
                while (Peek(stray).Kind is not (SyntaxKind.OpenBrace or SyntaxKind.CloseBrace or SyntaxKind.EndOfFile)
                       && (stray == 0 || !LineBreakBetween(Peek(stray - 1), Peek(stray))))
                    stray++;
                if (stray > 0 && Peek(stray).Kind == SyntaxKind.OpenBrace
                    && !LineBreakBetween(Peek(stray - 1), Peek(stray)))
                {
                    int inkStart = _textPosition + Current.LeadingTriviaWidth;
                    var words = new List<string>();
                    for (int i = 0; i < stray; i++)
                    {
                        words.Add(Current.Text);
                        options.Add(Advance());
                    }
                    int inkEnd = _textPosition - _tokens[_position - 1].TrailingTriviaWidth;
                    _diagnostics.Error(new TextSpan(inkStart, Math.Max(1, inkEnd - inkStart)), DiagnosticCodes.StrayItemToken,
                        $"'{string.Join(" ", words)}' does not belong before the '{{' of part '{partName.Text}': "
                        + $"a part cell is written '{partName.Text} {{ … }}'.");
                }
                body = ParseMusicBlock();
            }

            return new PartBlockGreen(partName, [.. options], body);
        }
        finally
        {
            _strokesBody = wasStrokes;
        }
    }

    private bool IsPartOption()
    {
        return Current.Kind is SyntaxKind.TransposeKeyword
            or SyntaxKind.OctaveKeyword
            or SyntaxKind.InstrumentKeyword
            or SyntaxKind.ClefKeyword;
    }

    private GreenNode ParsePartOption()
    {
        var keyword = Advance(); // transpose, octave, instrument, or clef
        // Attributes are written bare ('transpose d'), matching the top-level
        // part-property form (ParsePartProperty).
        var value = Advance(); // value token
        return new PropertyAssignmentGreen(keyword, null, [value]);
    }
}
