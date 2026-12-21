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
    // ========== Structure Declarations ==========

    private PartDeclarationGreen ParsePartDeclaration()
    {
        // A strokes body reads a bare value as a stroke (_strokesBody); a part's reads it as a
        // bare duration, whatever block this declaration stands in.
        bool wasStrokes = _strokesBody;
        _strokesBody = Check(SyntaxKind.StrokesKeyword);
        try
        {
            return ParsePartDeclarationBody();
        }
        finally
        {
            _strokesBody = wasStrokes;
        }
    }

    private PartDeclarationGreen ParsePartDeclarationBody()
    {
        // `strokes NAME { … }` is a part declaration under its own keyword (2026-11-01).
        var keyword = Check(SyntaxKind.StrokesKeyword) ? Advance() : Expect(SyntaxKind.PartKeyword);
        // names may be clef-name words (bass/treble/...). `part { … }` / `part "Violin" { … }`
        // is the file's unnamed part (SyntaxFacts.UnnamedPartName, 2026-10-09): the slot
        // stays, empty, so every later slot keeps its index.
        var name = Check(SyntaxKind.OpenBrace) || Check(SyntaxKind.StringLiteral)
            ? null : ExpectPartName();

        // Optional inline display name: `part melody "Violin I"`. This is the label
        // printed for the part in every score that renders it (a score's
        // `staff X "…"` overrides it per-score). Same `symbol "label"` idiom as a
        // structure section (`A "A2"`) and a staff render (`staff X "…"`).
        SyntaxToken? displayName = Check(SyntaxKind.StringLiteral) ? Advance() : (SyntaxToken?)null;
        // …and an optional SHORT name after it (`part vn1 "Violin I" "Vn. I"`), printed from the
        // second system on (LilyPond's shortInstrumentName; grammar feedback B6, 2026-10-13).
        SyntaxToken? shortName = displayName != null && Check(SyntaxKind.StringLiteral) ? Advance() : null;

        // Check if there's a body
        if (!Check(SyntaxKind.OpenBrace))
        {
            // No body: part name ["display"]
            if (shortName is { } snn)
                return new PartDeclarationGreen(keyword, name, displayName!, snn, null, [], null);
            return displayName is { } dnn
                ? new PartDeclarationGreen(keyword, name, dnn)
                : new PartDeclarationGreen(keyword, name);
        }

        // With body: part name ["display"] { props }
        var openBrace = Expect(SyntaxKind.OpenBrace);

        var properties = new List<GreenNode?>();
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // By-part grouping: a `part` may hold its own `section` blocks
            //   part bass { clef bass  section A { c d } section B { e f } }
            // Each inner section's music belongs to THIS part (cell = section x part).
            if (Check(SyntaxKind.SectionKeyword))
            {
                properties.Add(ParsePartInnerSection());
                continue;
            }

            // A part-body grob directive: `override Grob.prop = value` is a default for
            // this part's staff (revert/once are parsed too, then rejected by a validator —
            // they belong in a music stream, not a part header).
            if (Check(SyntaxKind.OverrideKeyword)) { properties.Add(ParseOverrideDeclaration()); continue; }
            if (Check(SyntaxKind.RevertKeyword)) { properties.Add(ParseRevertDeclaration()); continue; }
            if (Check(SyntaxKind.OnceKeyword)) { properties.Add(ParseOnceModifier()); continue; }

            // A part-header key sets this part's default key (unlike time/tempo, which are
            // score-wide, a key is legitimately per-part — e.g. transposing instruments).
            // Parse it faithfully as a KeySignature so its tokens keep their source
            // positions; without this the bare `key …` fell through to a skipped token,
            // dropping its width and shifting every following note's source offset.
            if (Check(SyntaxKind.KeyKeyword)) { properties.Add(ParseKeySignature()); continue; }

            // `lyrics NAME` says which words are this part's (docs/lyrics-singer-design.md §10).
            if (Check(SyntaxKind.LyricsKeyword)) { properties.Add(ParsePartLyrics()); continue; }

            // A `using` here already spoke — as the generic stray token below — and STILL lost
            // its width to that `Advance()`, so the loud spelling corrupted source positions
            // exactly like the four silent ones. Its own name (LYS0029) says which brace to
            // move it out of, keeps its tokens, and stops the quoted path cascading into a
            // second stray-token error about a string that was never the mistake.
            if (Check(SyntaxKind.UsingKeyword))
            {
                properties.Add(ParseMisplacedUsing("a part header"));
                continue;
            }

            var prop = ParsePartProperty();
            if (prop != null)
            {
                properties.Add(prop);
                continue;
            }

            // A token the header cannot place. This used to be a bare `Advance()`, and the
            // silence was the trap: `part m { bass }` engraved byte-for-byte as `part m { }`
            // and said "No errors found", even though a bare clef word is exactly what a
            // reader would try. (`bass` lexes as BassKeyword, not ClefKeyword, so it never
            // reached ParsePartProperty at all — it fell straight to this line.)
            // ⚠️ It is REPORTED AND KEPT since 2026-08-16. Reporting came first, in 2026-08,
            // and for months this spoke while still dropping the token's WIDTH — the noisy
            // spelling corrupting positions exactly like the silent ones (§1 第183 measured
            // 14 characters for a `using` written here, WHILE this error was raised).
            // Kept in the property list, where it contributes width and nothing else:
            // PartDeclarationSyntax reads its display name and brace by INDEX before the
            // body and its properties by TYPE inside it, so a token among them is invisible
            // to both. Still consumed, so one stray does not cascade into the rest.
            var strayspan = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(strayspan, DiagnosticCodes.PartHeaderStrayToken,
                $"'{Current.Text}' is not a part property. A part header holds properties "
                + "written bare (e.g. 'clef bass', 'instrument \"Violin\"'), a 'key', "
                + "'override'/'revert', or an inner 'section'. "
                + "A clef needs its keyword: write 'clef bass', not 'bass'.");
            properties.Add(Advance());
        }

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        if (shortName is { } sn)
            return new PartDeclarationGreen(keyword, name, displayName!, sn, openBrace, [.. properties], closeBrace);
        return displayName is { } dn
            ? new PartDeclarationGreen(keyword, name, dn, openBrace, [.. properties], closeBrace)
            : new PartDeclarationGreen(keyword, name, openBrace, [.. properties], closeBrace);
    }

    /// <summary>
    /// Parse a section nested inside a part (by-part grouping). Unlike a top-level
    /// section — whose body is per-part blocks — an inner section's body is the
    /// music itself, implicitly bound to the enclosing part. Built faithfully
    /// (no synthesized tokens) so source positions stay exact.
    /// </summary>
    private SectionDeclarationGreen ParsePartInnerSection()
    {
        var keyword = Expect(SyntaxKind.SectionKeyword);
        var tilde = ReportDeclarationTilde();
        var name = ExpectPartName();
        var label = ReportSectionLabelInside("a part", name);
        var openBrace = Expect(SyntaxKind.OpenBrace);

        var items = RentSectionItems();
        while (_pendingPostEventMarkers.Count > 0
               || (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile)))
        {
            var item = ParseMusicItem();
            if (item != null)
                items.Add(item);
            else
                Advance();
        }

        var closeBrace = Expect(SyntaxKind.CloseBrace);
        GroupPercentRepeats(items);
        // `[.. items]` COPIES, so the buffer is finished with here and not one line later.
        var section = new SectionDeclarationGreen(
            keyword, tilde, name, label, openBrace, [.. items], closeBrace);
        GiveSectionItems(items);
        return section;
    }

    /// <summary>
    /// The buffer <see cref="ParsePartInnerSection"/> gathers a section's items into, lent from
    /// one list the thread keeps between sections.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457, Release, the reader's corpus, eight forward keystrokes a book):
    /// 5.67 inner sections a keystroke at 111.36 items each (max 1,389), and all 10,480 of the
    /// lists built were unreachable by the time the render that built them returned - a weak
    /// handle a build and a forced blocking gen2 collection at each render boundary. The lists
    /// and their arrays were 15,187 + 181 = 15,368 B a keystroke, 0.38% of it.
    /// <para>
    /// WHY IT IS SAFE TO PARK: the collection expression on the line above COPIES the buffer
    /// into the green node's own array, so nothing that outlives this method has seen the list.
    /// </para>
    /// <para>
    /// RENTING TAKES THE LIST OUT OF THE DRAWER - the idiom session 421 wrote for
    /// <c>VerticalSkyline</c>'s scratch buffers. A `part` declaration reached from inside a
    /// section would find the drawer empty and gather into a list of its own; a second thread
    /// parsing a second document has its own drawer; a parse that throws loses its buffer
    /// instead of mixing it. THE CLEARING IS ON GIVE, not on rent (session 456), so a buffer
    /// parked dirty is observable.
    /// </para>
    /// <para>
    /// WHAT IT RETAINS is one list a thread at that thread's largest section - 1,389 entries,
    /// about 11 KB, over the whole corpus, which is on the near side of the 85 KB boundary a
    /// large-object allocation would cross.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<GreenNode?>? t_sectionItems;

    /// <summary>Takes the thread's section-item buffer, or makes the thread's first.</summary>
    private static List<GreenNode?> RentSectionItems()
    {
        var items = t_sectionItems;
        if (items is null)
            return new List<GreenNode?>();
        t_sectionItems = null;
        return items;
    }

    /// <summary>Puts a finished section's buffer back, emptied, with its capacity.</summary>
    private static void GiveSectionItems(List<GreenNode?> items)
    {
        items.Clear();
        t_sectionItems = items;
    }

    /// <summary>
    /// A token the container it stands in has no item rule for: REPORTED (LYS0030), and
    /// then kept in the tree.
    /// </summary>
    /// <param name="container">What the container is, named the way a reader would name
    /// it ("a section", "a form", "a score") — it goes into the message.</param>
    /// <param name="vocabulary">One sentence listing what that container DOES hold.</param>
    /// <remarks>
    /// ⚠️ KEEPING IT IS HALF THE REPAIR, and the half a reader who never mistypes still
    /// pays for. A bare <c>Advance()</c> — what all three <see cref="ParseList"/> callers
    /// and <c>ParseMusicBlock</c> did until 2026-08-16 — drops the token's WIDTH, and a
    /// node's position is the running sum of the green widths before it, so every source
    /// offset after the token slides. Measured: four books differing from a control only by
    /// an inserted <c>"oops"</c> rendered SVGs byte-identical to it, <c>data-pos</c>
    /// included, while <c>lysc check</c> said <c>No errors found.</c> — and on
    /// <c>form { A section B }</c> the resulting <c>Undefined section: 'B'</c> pointed
    /// at column 15, the dropped <c>section</c> keyword, with <c>B</c> at column 23.
    /// Same shape and same fix as <see cref="SkipStrayChordToken"/>,
    /// <see cref="ReportUnclaimedDot"/> and <see cref="ReportStrayStringNumber"/>;
    /// <c>ToFullString() == source</c> is the detector for all of them.
    /// <para>
    /// ⚠️ Keeping it is also FASTER on the keystroke path, which nobody had measured.
    /// <see cref="IncrementalReuseMap"/> locates reusable items by accumulating
    /// <c>item.FullWidth</c>, so a dropped token put every later item's key out by its
    /// width and the lookup missed. Measured base-build against HEAD-build over 240
    /// simulated keystrokes, counting reference-equal green members (the count is
    /// deterministic — asserted identical across five runs): with one unplaceable token
    /// in another section, reuse went <b>4.00 → 5.00</b> members per keystroke; on clean
    /// books, where typing itself makes a transient stray, <b>4.67 → 5.00</b>
    /// (<c>perf-plain1k</c>, <c>perf-slur1k</c>) and <b>2.67 → 3.00</b>
    /// (<c>perf-fingbeam1k</c>). No configuration reused LESS.
    /// </para>
    /// </remarks>
    private SyntaxToken ReportStrayItem(string container, string vocabulary)
    {
        string text = Current.Text;
        int start = _textPosition + Current.LeadingTriviaWidth;
        // A RUN of one token written with nothing between (`--------`, a divider line) is one
        // mistake and is said once, over the run: until 2026-11-12 each character was its own
        // error, eight identical lines for one line of the file (grammar evaluation 2). The
        // later tokens of the run are still kept, one by one, as every stray token is.
        if (start < _strayRunEnd)
            return Advance();
        int run = 1;
        while (text.Length > 0 && _position + run < _tokens.Count - 1
            && Peek(run).Kind == Current.Kind && Peek(run).Text == text
            && Peek(run).LeadingTriviaWidth == 0 && Peek(run - 1).TrailingTriviaWidth == 0)
            run++;
        var span = new TextSpan(start, Math.Max(1, text.Length * run));
        _strayRunEnd = span.End;
        _diagnostics.Error(span, DiagnosticCodes.StrayItemToken,
            $"'{string.Concat(Enumerable.Repeat(text, run))}' is not something {container} can hold. {vocabulary}");
        return Advance();
    }

    // Where the run of stray tokens ReportStrayItem last spoke of ends: its later tokens say nothing.
    private int _strayRunEnd;

    /// <summary>
    /// Parses items with <paramref name="parseItem"/> until <paramref name="close"/>
    /// or EOF. A null result skips one token (the single infinite-loop guard shared
    /// by every brace-delimited list).
    /// </summary>
    /// <remarks>
    /// ⚠️ The <c>Advance()</c> below is a LOOP GUARD, not a recovery rule. All three item
    /// rules this list is given (<c>ParseSectionItem</c>, <c>ParseFormItem</c>,
    /// <c>ParseRenderItem</c>) now end in <see cref="ReportStrayItem"/>, so a token the
    /// container cannot place no longer arrives here at all. What still can is a token a
    /// rule reported and deliberately declined to keep — the music-item reports reached
    /// through <c>ParseSectionItem</c>'s music arm — and a rule that consumed nothing;
    /// dropping one token is the only thing that keeps this from spinning. It is kept for
    /// that reason, not because a token may be dropped in silence.
    /// </remarks>
    private List<GreenNode?> ParseList(SyntaxKind close, System.Func<GreenNode?> parseItem)
    {
        var items = new List<GreenNode?>();
        while (!Check(close) && !Check(SyntaxKind.EndOfFile))
        {
            var item = parseItem();
            if (item != null)
                items.Add(item);
            else
                Advance();
        }
        return items;
    }

    /// <summary><c>lyrics NAME</c> in a part header. A <c>lyrics</c> with a body is parsed as the
    /// block it is, for <c>LyricSingsValidator</c> to refuse there (LYS4049).</summary>
    private GreenNode ParsePartLyrics()
    {
        if (IsLyricsBodyAhead())
            return ParseLyricsBlock();
        var keyword = Advance();
        if (IsPartNameToken(Current))
            return new PartLyricsDeclarationGreen(keyword, Advance());
        // No name: said here, and the header still closes where it was written (as ParsePartProperty does).
        _diagnostics.Error(new TextSpan(_textPosition, Current.FullWidth), DiagnosticCodes.PartPropertyMissingValue,
            "'lyrics' has no name. A part names its words, 'lyrics NAME'.");
        return new PartLyricsDeclarationGreen(keyword, new SyntaxToken(SyntaxKind.Identifier, "", null, null));
    }

    /// <summary>Whether the <c>lyrics</c> at the caret opens a body: <c>[NAME] [language L] {</c>.</summary>
    private bool IsLyricsBodyAhead()
    {
        bool IsLanguage(int at) => Peek(at) is { Kind: SyntaxKind.Identifier, Text: Music.LyricLanguage.Keyword }
            && Peek(at + 1) is { Kind: SyntaxKind.Identifier };
        int i = 1 + GluedExpressionTokensAt(1);     // `lyrics@whisper words {`: the track's expressions
        if (IsPartNameToken(Peek(i)) && !IsLanguage(i))
            i++;
        if (IsLanguage(i))
            i += 2;
        return Peek(i) is { Kind: SyntaxKind.OpenBrace };
    }

    private GreenNode? ParsePartProperty()
    {
        // In a part/staff header every attribute is written BARE ('name value'),
        // including time and tempo (which keep their richer value grammars). This matches
        // the bare music-stream forms.
        if (Current.Kind == SyntaxKind.TimeKeyword)
            return ParseTimeSignature();
        if (Current.Kind == SyntaxKind.TempoKeyword)
            return ParseTempoDeclaration();

        // clef treble, instrument "Violin", tuning guitar, transpose d
        if (Current.Kind == SyntaxKind.Identifier ||
            Current.Kind == SyntaxKind.ClefKeyword ||
            Current.Kind == SyntaxKind.InstrumentKeyword ||
            Current.Kind == SyntaxKind.TuningKeyword ||
            Current.Kind == SyntaxKind.OctaveKeyword ||
            Current.Kind == SyntaxKind.TransposeKeyword ||
            Current.Kind == SyntaxKind.PitchKeyword)   // pitch concert|written: this part's convention
        {
            var propName = Advance();

            // The value used to be taken unconditionally, which meant a property with none
            // ate whatever followed — including the closing brace. `part m { clef }` then
            // parsed the whole rest of the file INSIDE the part and complained about a line
            // far below ("Undefined variable or phrase: 'm'"); with another part after it,
            // the brace itself was reported as a clef name ("Unknown clef '}'"). Neither
            // named the missing value, and neither pointed at this line.
            if (Check(SyntaxKind.CloseBrace) || Check(SyntaxKind.EndOfFile))
            {
                var missingSpan = new TextSpan(_textPosition, Current.FullWidth);
                _diagnostics.Error(missingSpan, DiagnosticCodes.PartPropertyMissingValue,
                    $"'{propName.Text}' has no value. Part properties are written bare, "
                    + $"name then value — e.g. '{propName.Text} …'.");
                // Return the property with a zero-width missing value rather than consuming
                // the brace, so the header still closes here and the file below parses as
                // written. Same shape as Expect()'s synthetic token: no trivia, or the
                // root.FullWidth == text.Length invariant breaks.
                return new PropertyAssignmentGreen(propName, null,
                    [new SyntaxToken(SyntaxKind.Identifier, "", null, null)]);
            }

            // `transpose +3 flat` (2026-11-16): a number of semitones and its spelling.
            if (propName.Kind == SyntaxKind.TransposeKeyword && StartsTransposeAmount())
                return new PropertyAssignmentGreen(propName, null, [.. ParseTransposeAmount()]);

            var value = Advance(); // identifier, string, number, or pitch
            // A transpose target may carry octave marks (transpose d' / c,);
            // harmless for the other properties, which never have trailing marks.
            // A hyphenated bare value ('instrument piano-left') is ONE word:
            // keep consuming minus+word pairs — it used to truncate silently
            // to "bass". (Lyrics/chords never reach this header-only path, so
            // merging hyphens here is safe.)
            // ⚠️ The gate was IsPartNameKind until 2026-08-19, and that was a BORROWED
            // predicate: it answers "may this word name a part?", which admits an identifier
            // and the four clef words that are legal part names (bass/treble/alto/tenor). The
            // question here is a different one — "is this the second half of one hyphenated
            // word?" — and the two coincided closely enough to look right. `voice-soprano` is
            // where they parted: it is in KnownInstruments and GetInstrument reads it, yet it
            // truncated to `voice` and errored, while its three siblings voice-alto /
            // voice-tenor / voice-bass compiled for no better reason than that THEIR second
            // halves happen to be clef words. Measured 2026-08-19: 0 of the 567 tracked books
            // write voice-soprano, and a part header holds a hyphen at exactly one site in the
            // whole corpus (`instrument electric-bass`), so widening this cannot change a book
            // that compiles today — only spellings that are errors today. User decision.
            var values = new List<GreenNode?> { value };
            while (Check(SyntaxKind.Apostrophe) || (Check(SyntaxKind.Comma) && propName.Text != Music.LyricSinger.Keyword)
                   || (Check(SyntaxKind.Minus) && IsHyphenatedValueTail(Peek(1))))
            {
                if (Check(SyntaxKind.Minus))
                {
                    values.Add(Advance()); // -
                    values.Add(Advance()); // word
                }
                else
                {
                    values.Add(Advance());
                }
            }
            // `range LOW HIGH` (2026-11-15) takes a SECOND pitch with its marks. Only a word
            // that is a pitch is taken, so a range of one pitch leaves the next property where
            // it stands and SymbolCaseValidator says what is missing — no property is named
            // like a pitch.
            if (propName.Text == Semantics.PartHeaderDefaults.RangeProperty
                && Semantics.PitchTransposer.TryParseTarget(Current.Text, out _, out _))
            {
                values.Add(Advance());
                while (Check(SyntaxKind.Apostrophe) || Check(SyntaxKind.Comma))
                    values.Add(Advance());
            }
            // An instrument preset may carry a quoted display-name label:
            // `instrument violin "1st Violin"` — the preset drives clef/octave/tuning
            // defaults while the quoted label overrides the shown instrument name.
            if (propName.Kind == SyntaxKind.InstrumentKeyword && Check(SyntaxKind.StringLiteral))
                values.Add(Advance());
            return new PropertyAssignmentGreen(propName, null, [.. values]);
        }
        return null;
    }

    // ========== Properties and Metadata ==========

    // Top-level `transpose d` (bare, like `time 4/4` / `key c major`): the whole piece moved
    // (Semantics.FileTranspose). Octave marks (transpose d' / c,) are allowed on the target;
    // `transpose +3 flat` is the numeric form (ParseTransposeAmount).
    private PropertyAssignmentGreen ParseTopLevelTranspose()
    {
        var keyword = Advance(); // transpose
        if (StartsTransposeAmount())
            return new PropertyAssignmentGreen(keyword, null, [.. ParseTransposeAmount()]);
        var value = Advance();   // target pitch
        var values = new List<GreenNode?> { value };
        while (Check(SyntaxKind.Apostrophe) || Check(SyntaxKind.Comma))
            values.Add(Advance());
        return new PropertyAssignmentGreen(keyword, null, [.. values]);
    }

    // Whether a `transpose` value is the numeric form: a sign or a number.
    private bool StartsTransposeAmount()
        => Check(SyntaxKind.Plus) || Check(SyntaxKind.Minus) || Check(SyntaxKind.IntegerLiteral);

    // `transpose +3`, `transpose -2 flat` (owner's decision 2026-11-16): a sign, a number of
    // semitones (−11…+11) and, optionally, `sharp` / `flat` — which of a twin key it lands in
    // (Semantics.FileTranspose). The value is checked HERE, as `pitch`'s is: a missing number or
    // one past eleven is reported at the word, and the node still carries what was written so the
    // round trip holds. The spelling word is taken only when it is one of the two.
    private List<GreenNode?> ParseTransposeAmount()
    {
        var values = new List<GreenNode?>();
        if (Check(SyntaxKind.Plus) || Check(SyntaxKind.Minus))
            values.Add(Advance());
        if (Check(SyntaxKind.IntegerLiteral))
        {
            if (!int.TryParse(Current.Text, out int n) || n > Semantics.FileTranspose.Max)
                _diagnostics.Error(new TextSpan(_textPosition, Math.Max(1, Current.FullWidth)), DiagnosticCodes.ExpectedToken,
                    $"'transpose {Current.Text}' is an octave or more. A number takes -{Semantics.FileTranspose.Max} to "
                    + $"+{Semantics.FileTranspose.Max} semitones; an octave is a pitch with an octave mark (transpose c-apostrophe), or the part's 'octave N'.");
            values.Add(Advance());
            if (Current.Kind == SyntaxKind.Identifier
                && Current.Text is Semantics.TransposeValue.SharpWord or Semantics.TransposeValue.FlatWord)
                values.Add(Advance());
        }
        else
        {
            _diagnostics.Error(new TextSpan(_textPosition, Math.Max(1, Current.FullWidth)), DiagnosticCodes.ExpectedToken,
                "A number of semitones goes after the sign, e.g. 'transpose +1' (up a semitone) or 'transpose -2' (down a tone).");
        }
        return values;
    }

    // `pitch concert` / `pitch written` — at the top level, whether the file's note letters
    // are SOUNDING pitches (a transposing part is then printed transposed) or the pitches
    // the player reads (the default); on a score header, how THAT score prints them
    // (Semantics.ConcertPitch is the reader). The same property-node shape as the
    // top-level `transpose`, so the readers that walk top-level properties need no new
    // node kind. The value is checked HERE, as `octave absolute|relative` is: a word
    // outside the two is refused at the word, and the node still carries it so the
    // round trip holds.
    /// <param name="page">A score header's <c>pitch</c> (how the score PRINTS: transposed |
    /// concert) rather than the top level's (how the notes are TYPED: written | concert).</param>
    private PropertyAssignmentGreen ParsePitchDirective(bool page = false)
    {
        var keyword = Advance(); // pitch
        var modes = page ? Semantics.ConcertPitch.PageModes : Semantics.ConcertPitch.NotesModes;
        SyntaxToken mode;
        if (Check(SyntaxKind.Identifier)
            && modes.Contains(Current.Text))
        {
            mode = Advance();
        }
        else if (Check(SyntaxKind.Identifier))
        {
            // A wrong word: report it where it stands and keep it, so the offsets after
            // it are unmoved (the recovery rule every header property follows). The other
            // place's word gets the fix (ConcertPitch.MisplacedMessage).
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                Semantics.ConcertPitch.MisplacedMessage(Current.Text, page)
                ?? $"'{Current.Text}' is not a pitch mode. 'pitch' takes "
                   + $"{string.Join(" or ", modes)} here — e.g. 'pitch concert'.");
            mode = Advance();
        }
        else
        {
            var span = new TextSpan(_textPosition, Current.FullWidth);
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                $"Expected pitch mode ({string.Join(" or ", modes)})");
            // Zero-width missing token, as ParseOctaveDirective recovers: an empty mode
            // reads as neither word, i.e. the written-pitch default.
            mode = new SyntaxToken(SyntaxKind.Identifier, "", null, null);
        }
        return new PropertyAssignmentGreen(keyword, null, [mode]);
    }


    // `check voiceLeading s a t b` — a check the file turns on (Semantics.CheckPragma, owner's
    // decision 2026-10-28: a pragma, general, so later checks are written the same way). The
    // same property-node shape as `pitch`. It reads to the end of its LINE: the rule and the
    // part names are bare words, and so are the words that open the next top-level item
    // (`clef`, `octave`), which a newline keeps out. The rule and the parts are judged by
    // CheckPragmaValidator, so a line being typed (`check voi`) parses without an error.
    private PropertyAssignmentGreen ParseCheckPragma()
    {
        var keyword = Advance(); // check
        var values = new List<GreenNode?>();
        SyntaxToken last = keyword;
        while (Current.Kind != SyntaxKind.EndOfFile
               && !LineBreakBetween(last, Current)
               && (Current.Kind == SyntaxKind.Identifier || SyntaxFacts.IsPartNameToken(Current.Kind, Current.Text)))
        {
            last = Advance();
            values.Add(last);
        }
        if (values.Count == 0)
            _diagnostics.Error(new TextSpan(_textPosition - keyword.FullWidth + keyword.LeadingTriviaWidth, keyword.Width),
                DiagnosticCodes.CheckPragma,
                $"'check' names the check to turn on: {Semantics.CheckPragma.RuleList} — e.g. 'check voiceLeading s a t b'.");
        return new PropertyAssignmentGreen(keyword, null, [.. values]);
    }

    // `capo 3` — the file's capo, a top-level line (owner's decision 2026-10-31, docs/ROADMAP.md
    // "Chord diagrams: one key doing four jobs" §4 Q2): the fret every pressed shape in the file
    // is relative to — the shapes written in the music, the `chordShapes { }` table — and what a
    // `diagram(Eb x32010)` item sounds; so it is the piece's data, beside `time` and `key`, not a
    // layout switch (a sound must not change with the edition). The same property-node shape as
    // `check`, read to the end of its line; the fret is judged by ChordShapesValidator
    // (Semantics.CapoDirective.Read), so a line being typed parses without an error.
    private PropertyAssignmentGreen ParseCapoDirective()
    {
        var keyword = Advance(); // capo
        var values = new List<GreenNode?>();
        SyntaxToken last = keyword;
        while (Current.Kind != SyntaxKind.EndOfFile
               && !LineBreakBetween(last, Current)
               && (Current.Kind is SyntaxKind.IntegerLiteral or SyntaxKind.DecimalLiteral or SyntaxKind.Identifier
                   or SyntaxKind.Minus || SyntaxFacts.IsPartNameToken(Current.Kind, Current.Text)))
        {
            last = Advance();
            values.Add(last);
        }
        return new PropertyAssignmentGreen(keyword, null, [.. values]);
    }

    /// <summary>
    /// <c>chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }</c> — the file's chord-shape
    /// table, a top-level block (owner's decision 2026-10-31). Only BOUNDED here
    /// (<see cref="ParseLayoutShapeTable"/>): its tokens stay flat in the node and
    /// <c>Semantics.ChordShapesDirective</c> reads them. Without a block the directive is refused
    /// (LYS1050) and kept, like a blockless <c>layout</c>, so no position slides.
    /// </summary>
    private ChordShapesDeclarationGreen ParseChordShapesDeclaration()
    {
        var keyword = Advance(); // chordShapes
        var tokens = new List<GreenNode?>();
        if (Check(SyntaxKind.OpenBrace))
        {
            ParseLayoutShapeTable(tokens, Semantics.ChordShapesDirective.Keyword);
            return new ChordShapesDeclarationGreen(keyword, [.. tokens]);
        }
        var span = new TextSpan(_textPosition - keyword.FullWidth + keyword.LeadingTriviaWidth, Math.Max(1, keyword.Width));
        _diagnostics.Error(span, DiagnosticCodes.ChordShapesNeedsABlock,
            "'chordShapes' lists the shape each chord draws, so it takes a block: "
            + "chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }.");
        return new ChordShapesDeclarationGreen(keyword, []);
    }

    /// <summary>Whether a line ends between two tokens: in the trailing trivia of the first or the
    /// leading trivia of the second.</summary>
    private static bool LineBreakBetween(SyntaxToken previous, SyntaxToken next)
        => HasEndOfLine(previous.TrailingTrivia) || HasEndOfLine(next.LeadingTrivia);

    private static bool HasEndOfLine(GreenNode? trivia)
    {
        if (trivia == null)
            return false;
        if (trivia.Kind == SyntaxKind.EndOfLineTrivia)
            return true;
        for (int i = 0; i < trivia.SlotCount; i++)
            if (HasEndOfLine(trivia.GetSlot(i)))
                return true;
        return false;
    }

    private MetadataDeclarationGreen ParseMetadataDeclaration()
    {
        var keyword = Advance();
        var valueTokens = new List<GreenNode?>();

        // The value is a quoted string — like score names and other free-text values
        // (title "Song", composer "Name"); a bare, unquoted value is rejected.
        if (Check(SyntaxKind.StringLiteral))
        {
            valueTokens.Add(Advance());
        }
        else
        {
            var span = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.MetadataValueMustBeQuoted,
                $"The {keyword.Text} value must be a quoted string, e.g. {keyword.Text} \"…\".");
            // Recover by consuming the unquoted run so the rest still parses.
            while (Check(SyntaxKind.StringLiteral) ||
                   Check(SyntaxKind.IntegerLiteral) ||
                   Check(SyntaxKind.Identifier) ||
                   IsPitchStart() ||
                   Check(SyntaxKind.MajorKeyword) ||
                   Check(SyntaxKind.MinorKeyword) ||
                   Check(SyntaxKind.Slash))
            {
                valueTokens.Add(Advance());
            }
        }

        return new MetadataDeclarationGreen(keyword, [.. valueTokens]);
    }

    /// <summary>
    /// <c>fonts { KEY VALUE… }</c>, optionally named — <c>fonts NAME { … }</c> declares
    /// a reusable block at the top level, and inside a score <c>fonts NAME</c>
    /// references one (with an optional override block).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The block's tokens are kept FLAT, like every other declaration in this file: the
    /// entries are read back by <c>FontDeclarationSyntax.Entries</c> rather than shaped
    /// here, so a role vocabulary that grows does not grow the green tree. The parser's
    /// only job is to find the block's extent and to refuse a value that is neither a
    /// quoted name nor a bare word.
    /// </para>
    /// <para>
    /// ⚠️ A VALUE WITHOUT A BLOCK IS STILL WORTH A SENTENCE. <c>fonts "Georgia"</c> is a
    /// plausible first guess — every other metadata keyword in the language takes a bare
    /// value — so it is answered with the block to write rather than with
    /// "Expected 'OpenBrace'", which describes the parser's predicament and not the
    /// writer's mistake.
    /// </para>
    /// <para>
    /// ⚠️ The shape errors that are POSITIONAL are anchored after the keyword, not on
    /// it: <c>score {{ fonts }}</c> reports on the token where the name belongs,
    /// the same convention as <c>staff</c> missing its part — a word with a real branch
    /// that lacks its arguments is not a stray item (DocKeywordListTests reads exactly
    /// this distinction).
    /// </para>
    /// </remarks>
    private FontDeclarationGreen ParseFontDeclaration(bool inScore = false)
    {
        var keyword = Advance(); // fonts

        // `fonts NAME` — a declaration's name at the top level, a reference in a score.
        // A bare word can never be the removed one-line form's face (faces are quoted),
        // so the reading is unambiguous.
        SyntaxToken? name = null;
        if (!Check(SyntaxKind.OpenBrace) && !Check(SyntaxKind.EmbeddedKeyword)
            && IsWordLikeToken(Current))
            name = Advance();

        if (Check(SyntaxKind.OpenBrace))
        {
            // A score's bare block overrides the file's unnamed default (2026-10-09).
            return ParseFontBlock(keyword, name);
        }

        if (name != null)
        {
            if (inScore)
                return new FontDeclarationGreen(keyword, [name]); // a pure reference

            // At the top level a named block is a DECLARATION, so it takes a block.
            var nameSpan = new TextSpan(_textPosition - name.FullWidth + name.LeadingTriviaWidth,
                Math.Max(1, name.Text.Length));
            _diagnostics.Error(nameSpan, DiagnosticCodes.NamedFontsNeedsABlock,
                $"A named fonts block is a declaration, so it takes a block: fonts "
                + $"{name.Text} {{ serif \"Georgia\" }} — a score then references it as "
                + $"'fonts {name.Text}'. (A quoted face belongs inside a block: "
                + $"fonts {{ serif \"{name.Text}\" }}.)");
            return new FontDeclarationGreen(keyword, [name]);
        }

        // The tokens are KEPT, not dropped: a declaration that loses them slides every
        // later `data-pos`, the LSP's jump targets and the columns of the diagnostics that
        // follow (RULES §5.1).
        var tokens = new List<GreenNode?>();
        string? face = Check(SyntaxKind.StringLiteral) ? StringLiteral.Value(Current.Text) : null;

        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth,
            Math.Max(1, Current.Text.Length));
        if (inScore)
            _diagnostics.Error(span, DiagnosticCodes.ScoreFontsNeedsAName,
                "A score's fonts item takes a block or a name: fonts { role \"FACE\" } over the file's default, "
                + "fonts NAME for a named top-level block, or fonts NAME { … } to override part of it here.");
        else
            _diagnostics.Error(span, DiagnosticCodes.FontsNeedsABlock,
                face is { Length: > 0 }
                    // The writer's own face name, so the fix is a copy rather than a reading.
                    ? $"'fonts' binds a face per text role, so it takes a block: "
                      + $"fonts {{ serif \"{face}\"  sans \"{face}\" }} for the whole document's "
                      + "text, or one role at a time, e.g. lyrics \"Charis SIL\"."
                    : "'fonts' takes a block of role bindings: fonts { serif \"Georgia\" }.");

        // Consume the stray value so one mistake does not cascade into the rest of the file.
        while (Check(SyntaxKind.StringLiteral) ||
               Check(SyntaxKind.IntegerLiteral) ||
               Check(SyntaxKind.Identifier))
        {
            tokens.Add(Advance());
        }
        if (Check(SyntaxKind.EmbeddedKeyword))
            tokens.Add(Advance());

        return new FontDeclarationGreen(keyword, [.. tokens]);
    }

    // fonts { serif "Georgia"  lyrics "Charis SIL" "Noto Serif CJK JP"  embedded }
    //
    // House style, the same as a part header: bare KEY, bare VALUEs, no colons and no
    // commas, entries separated by nothing but whitespace. That is also why an entry's
    // extent is found by looking for the NEXT key rather than by a terminator — there
    // isn't one, and inventing a ';' here would be a second punctuation convention in a
    // language that has none.
    private FontDeclarationGreen ParseFontBlock(SyntaxToken keyword, SyntaxToken? name = null)
    {
        var tokens = new List<GreenNode?>();
        if (name != null)
            tokens.Add(name);
        tokens.Add(Advance()); // {
        bool sawWord = false;
        while (!Check(SyntaxKind.CloseBrace) && !Check(SyntaxKind.EndOfFile))
        {
            // A key is any word: role names like `text` and `mark` lex as identifiers,
            // while `title`, `lyrics`, `chords`, `tempo`, `instrument`, `tuplet` and
            // `volta` are already KEYWORDS of the language. Matching by token kind would
            // therefore need the keyword list mirrored here — a second home for it — so
            // the key is matched by its TEXT, in FontDeclarationSyntax, against the one
            // vocabulary in TextRoles. The attribute words (`as step size bold italic
            // regular`) are words too, and are told apart from keys in the same place.
            if (Check(SyntaxKind.StringLiteral) || IsWordLikeToken(Current))
            {
                sawWord = true;
                tokens.Add(Advance());
                continue;
            }
            // A number, signed or not, is `step`'s or `size`'s operand (`step +1`,
            // `step -1`, `size 3.8`) and is kept for the reader — once a word has opened an
            // entry for it to belong to. Before any word it belongs to nothing.
            if (sawWord && (Check(SyntaxKind.Plus) || Check(SyntaxKind.Minus)
                || Check(SyntaxKind.IntegerLiteral) || Check(SyntaxKind.DecimalLiteral)))
            {
                tokens.Add(Advance());
                continue;
            }
            // Anything else inside the block is refused where it stands, and skipped, so
            // one stray token does not swallow the rest of the score.
            var span = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.FontBindingMissingValue,
                "A 'fonts { }' entry is a key followed by quoted face names and attributes " +
                "(as serif|sans, step +N, size N, bold, italic, regular), e.g. " +
                "lyrics \"Charis SIL\" step -1 — '" + Current.Text + "' is none of these.");
            tokens.Add(Advance());
        }
        if (Check(SyntaxKind.CloseBrace))
            tokens.Add(Advance());
        else
            _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken,
                "This 'fonts {' has no closing '}'.");
        return new FontDeclarationGreen(keyword, [.. tokens]);
    }

    /// <summary>
    /// <c>paper { KEY VALUE… }</c>, optionally named — <c>paper NAME { … }</c> declares
    /// a reusable block at the top level, and inside a score <c>paper NAME</c>
    /// references one (with an optional override block). Same shape as the fonts
    /// directive, including where the positional errors anchor.
    /// </summary>
    /// <remarks>
    /// The block's tokens are kept FLAT, like the font block's: the entries are read back
    /// by <c>PaperDeclarationSyntax.Entries</c> and judged by <c>PaperPlanReader</c>, so a
    /// growing paper vocabulary grows a table and not the green tree. The parser's only
    /// jobs are the block's extent, the one nested brace level a spacing entry may open,
    /// and refusing a token that could never be a key, a number, or a sign.
    /// </remarks>
    private PaperDeclarationGreen ParsePaperDeclaration(bool inScore = false)
    {
        var keyword = Advance(); // paper

        // `paper NAME` — a declaration's name at the top level, a reference in a score.
        SyntaxToken? name = null;
        if (!Check(SyntaxKind.OpenBrace) && IsWordLikeToken(Current))
            name = Advance();

        if (Check(SyntaxKind.OpenBrace))
        {
            // A score's bare block overrides the file's unnamed default (2026-10-09).
            return ParsePaperBlock(keyword, name);
        }

        if (name != null)
        {
            if (inScore)
                return new PaperDeclarationGreen(keyword, [name]); // a pure reference

            var nameSpan = new TextSpan(_textPosition - name.FullWidth + name.LeadingTriviaWidth,
                Math.Max(1, name.Text.Length));
            _diagnostics.Error(nameSpan, DiagnosticCodes.NamedPaperNeedsABlock,
                $"A named paper block is a declaration, so it takes a block: paper "
                + $"{name.Text} {{ paperWidth 210mm }} — a score then references it as "
                + $"'paper {name.Text}'.");
            return new PaperDeclarationGreen(keyword, [name]);
        }

        // The tokens are KEPT, not dropped, for the same reason the font one-liner keeps
        // its own: a declaration that loses them slides every later `data-pos` (RULES §5.1).
        var tokens = new List<GreenNode?>();
        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth,
            Math.Max(1, Current.Text.Length));
        if (inScore)
            _diagnostics.Error(span, DiagnosticCodes.ScorePaperNeedsAName,
                "A score's paper item takes a block or a name: paper { topMargin 12mm } over the file's default, "
                + "paper NAME for a named top-level block, or paper NAME { … } to override part of it here.");
        else
            _diagnostics.Error(span, DiagnosticCodes.PaperNeedsABlock,
                "'paper' sets the page's dimensions, so it takes a block: "
                + "paper { paperWidth 210mm  paperHeight 297mm }.");

        // Consume the stray value so one mistake does not cascade into the rest of the file.
        while (Check(SyntaxKind.StringLiteral) ||
               Check(SyntaxKind.IntegerLiteral) ||
               Check(SyntaxKind.DecimalLiteral) ||
               Check(SyntaxKind.Identifier))
        {
            tokens.Add(Advance());
        }

        return new PaperDeclarationGreen(keyword, [.. tokens]);
    }

    // paper { paperWidth 210mm  raggedRight  systemSystemSpacing { basicDistance 12 } }
    //
    // House style, the same as the font block: bare KEY, bare VALUEs, no colons and no
    // commas, entries separated by nothing but whitespace. A unit is a word GLUED to its
    // number (210mm — one quantity, LilyPond's 210\mm); gluedness is judged by the
    // reader from token spans, so here a unit word is just another word.
    private PaperDeclarationGreen ParsePaperBlock(SyntaxToken keyword, SyntaxToken? name = null)
    {
        var tokens = new List<GreenNode?>();
        if (name != null)
            tokens.Add(name);
        tokens.Add(Advance()); // {
        int depth = 0; // nested spacing blocks: at most one level
        while (!Check(SyntaxKind.EndOfFile))
        {
            if (Check(SyntaxKind.CloseBrace))
            {
                tokens.Add(Advance());
                if (depth == 0)
                    return new PaperDeclarationGreen(keyword, [.. tokens]);
                depth = 0;
                continue;
            }
            if (Check(SyntaxKind.OpenBrace))
            {
                if (depth == 0)
                {
                    depth = 1;
                    tokens.Add(Advance());
                    continue;
                }
                // A second nesting level exists for nothing in the vocabulary; refused
                // where it stands so the walker upstairs can stay one level deep.
                var braceSpan = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
                _diagnostics.Error(braceSpan, DiagnosticCodes.PaperEntryMissingValue,
                    "A spacing block's entry is a key followed by a number, e.g. "
                    + "basicDistance 12 — it does not open another block.");
                tokens.Add(Advance());
                continue;
            }
            // A quoted string is a value too: `size "b5"` takes the paper NAME quoted,
            // because `b5` bare would lex as a pitch and a duration — and LilyPond
            // quotes the same name in #(set-paper-size "b5").
            if (Check(SyntaxKind.IntegerLiteral) || Check(SyntaxKind.DecimalLiteral) ||
                Check(SyntaxKind.Minus) || Check(SyntaxKind.StringLiteral) ||
                IsWordLikeToken(Current))
            {
                tokens.Add(Advance());
                continue;
            }
            // Anything else is refused where it stands, and skipped, so one stray token
            // does not swallow the rest of the score.
            var span = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.PaperEntryMissingValue,
                "A 'paper { }' entry is a key followed by a number (paperWidth 210mm), a "
                + "quoted paper name (size \"a4\"), a bare flag (raggedRight), or a "
                + "spacing block (systemSystemSpacing { basicDistance 12 }) — '"
                + Current.Text + "' is none of these.");
            tokens.Add(Advance());
        }
        _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken,
            "This 'paper {' has no closing '}'.");
        return new PaperDeclarationGreen(keyword, [.. tokens]);
    }

    /// <summary>
    /// <c>layout { KEY VALUE… }</c>, optionally named — the third block of the
    /// <c>fonts</c> / <c>paper</c> shape: <c>layout NAME { … }</c> declares a reusable
    /// block at the top level, and inside a score <c>layout NAME</c> references one (with
    /// an optional override block). The positional errors anchor where the paper ones do.
    /// </summary>
    /// <remarks>
    /// The block's tokens are kept FLAT, like the paper block's: the entries are read back
    /// by <c>LayoutDeclarationSyntax.Entries</c> and judged by <c>LayoutPlanReader</c>. The
    /// parser's only jobs are the block's extent and refusing a token that could never be a
    /// key or a value — no key opens a block (the shape table is the top-level
    /// <c>chordShapes { }</c>, <see cref="ParseLayoutShapeTable"/>); a brace inside is refused
    /// where it stands.
    /// </remarks>
    private LayoutDeclarationGreen ParseLayoutDeclaration(bool inScore = false)
    {
        var keyword = Advance(); // layout

        // `layout NAME` — a declaration's name at the top level, a reference in a score.
        SyntaxToken? name = null;
        if (!Check(SyntaxKind.OpenBrace) && IsWordLikeToken(Current))
            name = Advance();

        if (Check(SyntaxKind.OpenBrace))
        {
            // A score's bare block overrides the file's unnamed default (2026-10-09).
            return ParseLayoutBlock(keyword, name);
        }

        if (name != null)
        {
            if (inScore)
                return new LayoutDeclarationGreen(keyword, [name]); // a pure reference

            var nameSpan = new TextSpan(_textPosition - name.FullWidth + name.LeadingTriviaWidth,
                Math.Max(1, name.Text.Length));
            _diagnostics.Error(nameSpan, DiagnosticCodes.NamedLayoutNeedsABlock,
                $"A named layout block is a declaration, so it takes a block: layout "
                + $"{name.Text} {{ markTempo beside }} — a score then references it as "
                + $"'layout {name.Text}'.");
            return new LayoutDeclarationGreen(keyword, [name]);
        }

        // The tokens are KEPT, not dropped, for the reason the paper one-liner keeps its
        // own: a declaration that loses them slides every later `data-pos` (RULES §5.1).
        var tokens = new List<GreenNode?>();
        var span = new TextSpan(_textPosition + Current.LeadingTriviaWidth,
            Math.Max(1, Current.Text.Length));
        if (inScore)
            _diagnostics.Error(span, DiagnosticCodes.ScoreLayoutNeedsAName,
                "A score's layout item takes a block or a name: layout { markTempo beside } over the file's default, "
                + "layout NAME for a named top-level block, or layout NAME { … } to override part of it here.");
        else
            _diagnostics.Error(span, DiagnosticCodes.LayoutNeedsABlock,
                "'layout' sets the score's display switches, so it takes a block: "
                + "layout { markTempo beside  barNumbers every 4 }.");

        // Consume the stray value so one mistake does not cascade into the rest of the file.
        while (Check(SyntaxKind.StringLiteral) ||
               Check(SyntaxKind.IntegerLiteral) ||
               Check(SyntaxKind.DecimalLiteral) ||
               Check(SyntaxKind.Identifier))
        {
            tokens.Add(Advance());
        }

        return new LayoutDeclarationGreen(keyword, [.. tokens]);
    }

    // layout { markTempo beside  barNumbers every 4 }
    //
    // House style, the same as the paper block: bare KEY, bare VALUEs, no colons and no
    // commas, entries separated by nothing but whitespace. The values are closed
    // vocabularies (Semantics.MarkArrangement, Semantics.BarNumberPolicy) and an integer;
    // which word is a key and which a value is the reader's question, so here a word is a
    // word.
    private LayoutDeclarationGreen ParseLayoutBlock(SyntaxToken keyword, SyntaxToken? name = null)
    {
        var tokens = new List<GreenNode?>();
        if (name != null)
            tokens.Add(name);
        tokens.Add(Advance()); // {
        while (!Check(SyntaxKind.EndOfFile))
        {
            if (Check(SyntaxKind.CloseBrace))
            {
                tokens.Add(Advance());
                return new LayoutDeclarationGreen(keyword, [.. tokens]);
            }
            if (Check(SyntaxKind.OpenBrace))
            {
                // No layout key opens a block: refused where it stands and skipped with what
                // it holds, its closer and any block inside it too, so the walker upstairs
                // stays one level deep.
                var braceSpan = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
                _diagnostics.Error(braceSpan, DiagnosticCodes.LayoutEntryBadValue,
                    "A 'layout { }' entry is a key followed by its word (markTempo beside, "
                    + "barNumbers every 4) — it does not open a block.");
                int depth = 0;
                do
                {
                    if (Check(SyntaxKind.OpenBrace)) depth++;
                    else if (Check(SyntaxKind.CloseBrace)) depth--;
                    tokens.Add(Advance());
                }
                while (depth > 0 && !Check(SyntaxKind.EndOfFile));
                continue;
            }
            // …and a sign, as the paper block takes one: `cueSize -2` is LilyPond's font-size
            // step, below zero (the reader joins the sign to its number, LayoutPlanReader.ReadStyle).
            if (Check(SyntaxKind.IntegerLiteral) || Check(SyntaxKind.DecimalLiteral) ||
                Check(SyntaxKind.Minus) || Check(SyntaxKind.StringLiteral) || IsWordLikeToken(Current))
            {
                tokens.Add(Advance());
                continue;
            }
            // `Stem.thickness 1.5` — a GROB'S PROPERTY, the one dotted key shape: the dot glued
            // to a word on each side. The entry walker (LayoutDeclarationSyntax.Entries) reads
            // the three tokens back as one key.
            if (Check(SyntaxKind.Dot) && tokens.Count > 0 && tokens[^1] is SyntaxToken before
                && IsWordLikeToken(before) && before.TrailingTriviaWidth == 0
                && Current.LeadingTriviaWidth == 0 && Current.TrailingTriviaWidth == 0
                && IsWordLikeToken(Peek()) && Peek().LeadingTriviaWidth == 0)
            {
                tokens.Add(Advance());
                continue;
            }
            // Anything else is refused where it stands, and skipped, so one stray token
            // does not swallow the rest of the score.
            var span = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.LayoutEntryBadValue,
                "A 'layout { }' entry is a key followed by its word — markTempo stacked|beside, "
                + "barNumbers lines|none|every N — and '" + Current.Text + "' is neither.");
            tokens.Add(Advance());
        }
        _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken,
            "This 'layout {' has no closing '}'.");
        return new LayoutDeclarationGreen(keyword, [.. tokens]);
    }

    /// <summary>
    /// <c>expression "TARGET" { ROW… }</c> — an expression map (owner's decisions 2026-12-01: in the book, or in a file a
    /// <c>using</c> brings): the target a quoted string (a VST3 sound, <c>"PLUGIN/SOUND"</c>, or an instrument,
    /// <c>"PLUGIN"</c>), then a block whose tokens are kept FLAT, as a mix's, for <c>Semantics.ExpressionMaps</c> to read.
    /// <c>expression</c> is a word, not a reserved one, matched at the head of a top-level item as <c>mix</c> is.
    /// </summary>
    private ExpressionDeclarationGreen ParseExpressionDeclaration()
    {
        var keyword = Advance(); // expression
        int keywordStart = _textPosition - keyword.FullWidth + keyword.LeadingTriviaWidth;
        var tokens = new List<GreenNode?>();
        if (Check(SyntaxKind.StringLiteral) && !LineBreakBetween(keyword, Current))
            tokens.Add(Advance());
        else
            _diagnostics.Error(new TextSpan(keywordStart, Math.Max(1, keyword.Text.Length)), DiagnosticCodes.ExpressionNeedsATarget,
                "An expression map names the sound it is for, in quotes: expression \"HALion Sonic/Solo Violin\" { staccato key 26 } "
                + "- or the instrument alone, for all its sounds: expression \"HALion Sonic\" { … }.");
        // `from "Strings.expressionmap"`: the sounds of a Cubase expression map; the block is then optional.
        bool from = false;
        if (tokens.Count == 1 && Check(SyntaxKind.Identifier) && Current.Text == Semantics.ExpressionMaps.FromWord
            && !LineBreakBetween((SyntaxToken)tokens[0]!, Current) && Peek(1)?.Kind == SyntaxKind.StringLiteral)
        {
            tokens.Add(Advance());
            tokens.Add(Advance());
            from = true;
        }
        if (!Check(SyntaxKind.OpenBrace))
        {
            if (!from)
                _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, Current.Text.Length)), DiagnosticCodes.ExpectedToken,
                    "An expression map takes a block of rows - expression \"HALion Sonic/Solo Violin\" { dynamics cc 11  staccato key C0 } - "
                    + "or the Cubase map it is read from: expression \"HALion Sonic/Solo Violin\" from \"Violin.expressionmap\".");
            return new ExpressionDeclarationGreen(keyword, [.. tokens]);
        }
        tokens.Add(Advance()); // {
        while (!Check(SyntaxKind.EndOfFile))
        {
            if (Check(SyntaxKind.CloseBrace))
            {
                tokens.Add(Advance());
                return new ExpressionDeclarationGreen(keyword, [.. tokens]);
            }
            if (Check(SyntaxKind.OpenBrace))
            {
                // No row opens a block: refused where it stands and skipped with what it holds.
                _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, 1), DiagnosticCodes.ExpressionRowBadWord,
                    "An expression map's row is a mark and what it does (staccato key 26) or the dynamics (dynamics cc 11) - it does not open a block.");
                int depth = 0;
                do
                {
                    if (Check(SyntaxKind.OpenBrace)) depth++;
                    else if (Check(SyntaxKind.CloseBrace)) depth--;
                    tokens.Add(Advance());
                }
                while (depth > 0 && !Check(SyntaxKind.EndOfFile));
                continue;
            }
            tokens.Add(Advance());
        }
        _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken, "This 'expression {' has no closing '}'.");
        return new ExpressionDeclarationGreen(keyword, [.. tokens]);
    }

    /// <summary>
    /// <c>mix [NAME] { LINE SETTING VALUE… }</c> — the fifth block of the <c>fonts</c> /
    /// <c>paper</c> / <c>layout</c> shape (docs/mix-engine-design.md §4), but always NAMED
    /// (owner's decision 2026-11-28): <c>mix NAME { … }</c> declares one a score references as
    /// <c>mix NAME</c>, with an optional block of rows laid over it (<c>mix NAME { … }</c>). A
    /// block with no name is refused (LYS9211) and read all the same.
    /// </summary>
    /// <remarks>
    /// <c>mix</c> is a word, not a reserved one (it is a singer's setting too, <c>mix.Sweet</c>):
    /// matched by its text at the head of a top-level item and of a score's item, the way
    /// <c>capo</c> and <c>chordShapes</c> are. The block's tokens are kept FLAT and read back as
    /// words (<c>MixDeclarationSyntax.Words</c>) by <c>Semantics.MixPlanReader</c>: which word is
    /// a line, a setting or a value is the reader's question. The parser's jobs are the block's
    /// extent and refusing a brace inside it.
    /// </remarks>
    private MixDeclarationGreen ParseMixDeclaration(bool inScore = false)
    {
        var keyword = Advance(); // mix
        int keywordStart = _textPosition - keyword.FullWidth + keyword.LeadingTriviaWidth;

        // The name stands on the word's own line: `mix` alone on a line (being typed, or
        // refused) does not take the next item's first word for its name.
        SyntaxToken? name = null;
        if (!Check(SyntaxKind.OpenBrace) && IsWordLikeToken(Current) && !LineBreakBetween(keyword, Current))
            name = Advance();

        if (Check(SyntaxKind.OpenBrace))
        {
            var tokens = new List<GreenNode?>();
            if (name != null)
                tokens.Add(name);
            else
                // Refused, and still read as a block: its rows are coloured and checked, and it
                // is no score's mix (MixPlanReader.ReadReference).
                _diagnostics.Error(new TextSpan(keywordStart, Math.Max(1, keyword.Text.Length)), DiagnosticCodes.MixNeedsAName,
                    inScore
                        ? "A score's mix item names its mix: mix NAME for a top-level 'mix NAME { ... }', "
                          + "or mix NAME { bass volume +3dB } to change part of it here."
                        : "A mix has a name: mix stage { melody volume -3dB pan 20L } - a score sounds with it "
                          + "by writing 'mix stage' among its items. A score that names no mix sounds as written.");
            tokens.Add(Advance()); // {
            while (!Check(SyntaxKind.EndOfFile))
            {
                if (Check(SyntaxKind.CloseBrace))
                {
                    tokens.Add(Advance());
                    return new MixDeclarationGreen(keyword, [.. tokens]);
                }
                if (Check(SyntaxKind.OpenBrace))
                {
                    // No row opens a block: refused where it stands and skipped with what it
                    // holds, its closer too, so the reader's words stay one level deep.
                    _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, 1),
                        DiagnosticCodes.MixRowBadWord,
                        "A 'mix { }' row is a line and its settings (melody volume -3dB pan 20L) - "
                        + "it does not open a block.");
                    int depth = 0;
                    do
                    {
                        if (Check(SyntaxKind.OpenBrace)) depth++;
                        else if (Check(SyntaxKind.CloseBrace)) depth--;
                        tokens.Add(Advance());
                    }
                    while (depth > 0 && !Check(SyntaxKind.EndOfFile));
                    continue;
                }
                tokens.Add(Advance());
            }
            _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken,
                "This 'mix {' has no closing '}'.");
            return new MixDeclarationGreen(keyword, [.. tokens]);
        }

        if (name != null)
        {
            if (inScore)
                return new MixDeclarationGreen(keyword, [name]); // a pure reference

            var nameSpan = new TextSpan(_textPosition - name.FullWidth + name.LeadingTriviaWidth,
                Math.Max(1, name.Text.Length));
            _diagnostics.Error(nameSpan, DiagnosticCodes.NamedMixNeedsABlock,
                $"A named mix is a declaration, so it takes a block: mix {name.Text} "
                + $"{{ melody volume -3dB }} - a score then references it as 'mix {name.Text}'.");
            return new MixDeclarationGreen(keyword, [name]);
        }

        var span = new TextSpan(keywordStart, Math.Max(1, keyword.Text.Length));
        if (inScore)
            // Anchored where the name or the block is missing, as the layout item's is.
            _diagnostics.Error(new TextSpan(_textPosition + Current.LeadingTriviaWidth, Math.Max(1, Current.Text.Length)),
                DiagnosticCodes.ScoreMixNeedsAName,
                "A score's mix item names its mix: mix NAME for a top-level 'mix NAME { ... }', "
                + "or mix NAME { ... } to change part of it here.");
        else
            _diagnostics.Error(span, DiagnosticCodes.MixNeedsABlock,
                "'mix' sets how loud each line sounds and where it stands, so it takes a name and a block: "
                + "mix stage { melody volume -3dB pan 20L  bass volume +2dB }.");
        return new MixDeclarationGreen(keyword, []);
    }

    /// <summary>
    /// The shape table's block — <c>{ Cm7 x35343  G  section Chorus { C x35553 } }</c> after the
    /// top-level <c>chordShapes</c>. Only BOUNDED here: its tokens stay flat in the node, braces included, and
    /// <c>Semantics.ChordShapesDirective</c> reads them — a chord symbol's glued run
    /// (<c>C#m7-5/G</c>: the <c>#</c> is a BadToken, <c>-</c> and <c>/</c> their own tokens, as in
    /// a chords row) is re-joined by adjacency there. A <c>section NAME { … }</c> nests one level.
    /// <paramref name="opener"/> names the directive in the unclosed-brace message.
    /// </summary>
    private void ParseLayoutShapeTable(List<GreenNode?> tokens, string opener)
    {
        tokens.Add(Advance()); // {
        int depth = 1;
        while (!Check(SyntaxKind.EndOfFile) && depth > 0)
        {
            if (Check(SyntaxKind.OpenBrace))
            {
                depth++;
                tokens.Add(Advance());
                continue;
            }
            if (Check(SyntaxKind.CloseBrace))
            {
                depth--;
                tokens.Add(Advance());
                continue;
            }
            if (Check(SyntaxKind.IntegerLiteral) || Check(SyntaxKind.DecimalLiteral)
                || Check(SyntaxKind.StringLiteral) || IsWordLikeToken(Current)
                || Check(SyntaxKind.Minus) || Check(SyntaxKind.Plus) || Check(SyntaxKind.Slash)
                || (Check(SyntaxKind.BadToken) && Current.Text == "#")
                // A symbol's parenthesised alterations — A7(b9), C7(#9,b13) — as a chords row
                // and `chord()` take them (found 2026-11-13, grammar evaluation 3: the table
                // refused '(' and ')', LYS9103). Glued back into the symbol with the rest, and
                // read by the one reader of chord names (ChordStructure.TryParseChordEntry).
                || Check(SyntaxKind.OpenParen) || Check(SyntaxKind.CloseParen) || Check(SyntaxKind.Comma))
            {
                tokens.Add(Advance());
                continue;
            }
            var span = new TextSpan(_textPosition, Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.LayoutEntryBadValue,
                "A chord-diagram table lists chord names with their shapes — Cm7 x35343, "
                + "F 133211 2010, section Chorus { … } — and '" + Current.Text + "' is neither.");
            tokens.Add(Advance());
        }
        if (depth > 0)
            _diagnostics.Error(new TextSpan(_textPosition, 1), DiagnosticCodes.ExpectedToken,
                $"This '{opener} {{' has no closing '}}'.");
    }

    // A token that reads as a bare WORD, judged by its text rather than by its kind:
    // several role keys (title / lyrics / chords / tempo / instrument / tuplet / volta)
    // are already keywords of the language, and `sans-serif` carries a hyphen. Asking
    // the lexer's classification instead would mean mirroring the keyword list here — a
    // second home for it — and the key is validated against TextRoles anyway.
    private static bool IsWordLikeToken(SyntaxToken token)
    {
        string t = token.Text;
        if (string.IsNullOrEmpty(t) || !char.IsLetter(t[0]))
            return false;
        foreach (char c in t)
            if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                return false;
        return true;
    }

    // 'time 4/4' is written bare everywhere — as a music-stream command and as a
    // part/staff-header attribute.
    private TimeSignatureGreen ParseTimeSignature()
    {
        int meterStart = _textPosition + Current.LeadingTriviaWidth;
        var timeKeyword = Expect(SyntaxKind.TimeKeyword);
        var bang = ParseForceMark();
        // Senza misura: `time none` — unmeasured music (no signature printed,
        // no bar-length validation). MusicXML <senza-misura/>.
        if (Current.Kind == SyntaxKind.Identifier
            && Current.Text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return new TimeSignatureGreen(timeKeyword, bang, null, Advance());
        }
        const string meterZero = "'time' needs numbers of at least 1, such as 'time 3/4'.";
        var numerator = ExpectCount(meterZero);
        // Additive meter: time 3+2/8 — MusicXML <beats>3+2</beats>.
        if (Check(SyntaxKind.Plus))
        {
            var numTokens = new List<GreenNode?> { numerator };
            while (Check(SyntaxKind.Plus))
            {
                numTokens.Add(Advance()); // +
                numTokens.Add(ExpectCount(meterZero));
            }
            var addSlash = Expect(SyntaxKind.Slash);
            var addDen = ExpectCount(meterZero);
            return new TimeSignatureGreen(timeKeyword, bang, null, [.. numTokens], addSlash, addDen,
                ParseSecondDenominator(meterStart) ?? ParseBeatGrouping(null));
        }
        var slash = Expect(SyntaxKind.Slash);
        var denominator = ExpectCount(meterZero);
        return new TimeSignatureGreen(timeKeyword, bang, null, [numerator], slash, denominator,
            ParseSecondDenominator(meterStart) ?? ParseBeatGrouping(int.TryParse(numerator.Text, out int beats) ? beats : null));
    }

    // `time 2/4+3/8` — a meter of two denominators, which Lily# does not have (LYS0046). Until
    // 2026-11-14 the meter ended at `2/4` and the rest was "'+' is not something a section can
    // hold", "Invalid duration '3'" and "A bare duration repeats…", none of which said so
    // (grammar evaluation 4). The `+ N/D` terms are read INTO the node, after its denominator,
    // and the one error says what to write; TimeSignatureSyntax then reads the bar's whole
    // length off them (Beats / BeatType), so the bars under it are measured as what was meant.
    // Null when no such term follows.
    private GreenNode?[]? ParseSecondDenominator(int meterStart)
    {
        bool TermAhead() => Check(SyntaxKind.Plus) && Peek(1).Kind == SyntaxKind.IntegerLiteral
            && Peek(2).Kind == SyntaxKind.Slash && Peek(3).Kind == SyntaxKind.IntegerLiteral;
        if (!TermAhead())
            return null;
        int firstTerm = _position;
        while (firstTerm > 0 && _tokens[firstTerm - 1].Kind is SyntaxKind.IntegerLiteral or SyntaxKind.Slash or SyntaxKind.Plus)
            firstTerm--;
        var tokens = new List<GreenNode?>();
        while (TermAhead())
            for (int i = 0; i < 4; i++)
                tokens.Add(Advance());
        string written = string.Concat(_tokens.Skip(firstTerm).Take(_position - firstTerm).Select(t => t.Text));
        int inkEnd = _textPosition - _tokens[_position - 1].TrailingTriviaWidth;
        _diagnostics.Error(new TextSpan(meterStart, Math.Max(1, inkEnd - meterStart)), DiagnosticCodes.MeterOfTwoDenominators,
            $"'time {written}' is not a meter Lily# has: a time signature has ONE denominator. "
            + (Syntax.TimeSignatureSyntax.OneDenominatorSpelling(written) is { } spelling
                ? $"Write the whole bar over one note value, its groups after it or in the numerator: {spelling}."
                : "Write the whole bar over one note value, its groups after it: time 7/8 (4+3) for a bar of 2/4 and 3/8."));
        return [.. tokens];
    }

    // The beat grouping after a meter — 	ime 7/8 (2+2+3) (owner's decision 2026-10-12): the
    // signature prints 7/8 and the beats are grouped 2+2+3, LilyPond's \time 2,2,3 7/8. Null
    // when no '(' follows; the sum is checked by TimeSignatureValidator.
    // `beats` is the plain numerator; null after an additive one, which groups the beats itself.
    private GreenNode?[]? ParseBeatGrouping(int? beats)
    {
        if (!Check(SyntaxKind.OpenParen))
            return null;
        int start = _textPosition;
        var tokens = new List<GreenNode?> { Advance() };
        int sum = 0;
        var first = Expect(SyntaxKind.IntegerLiteral);
        tokens.Add(first);
        sum += int.TryParse(first.Text, out int v0) ? v0 : 0;
        while (Check(SyntaxKind.Plus))
        {
            tokens.Add(Advance());
            var term = Expect(SyntaxKind.IntegerLiteral);
            tokens.Add(term);
            sum += int.TryParse(term.Text, out int v) ? v : 0;
        }
        tokens.Add(Expect(SyntaxKind.CloseParen));
        var span = new TextSpan(start, System.Math.Max(1, _textPosition - start));
        if (beats is null)
            _diagnostics.Error(span, DiagnosticCodes.BeatGroupingMismatch,
                "an additive numerator groups the beats itself (3+2+2/8 beams 3+2+2) - write the grouping "
                + "there, or a plain meter with the grouping after it: time 7/8 (3+2+2).");
        else if (sum != beats)
            _diagnostics.Error(span, DiagnosticCodes.BeatGroupingMismatch,
                $"the beat grouping adds up to {sum}, and the meter has {beats} beats - its terms are the "
                + $"beats of each group, together the whole bar (a 7/8 grouped 2+2+3: time 7/8 (2+2+3)).");
        return [.. tokens];
    }

    // 'tempo 120' is written bare everywhere (music-stream command and part/staff
    // attribute alike).
    private TempoDeclarationGreen ParseTempoDeclaration()
    {
        var tempoKeyword = Expect(SyntaxKind.TempoKeyword);
        // `tempo! …`: print this even where it restates the tempo standing (a section's head —
        // SectionHeaders.RestatesTempo), the mark `key!`, `time!` and `clef!` take. It leads
        // the node's value run (TempoDeclarationSyntax.ForceMark; Values leaves it out).
        var bang = ParseForceMark();
        var valueTokens = new List<GreenNode?>();

        // A single unquoted word right after `tempo` is the marking —
        // `tempo Comodo 4 = 84` — matching the bare-identifier rule used for
        // staff display names (quotes stay available for multi-word text).
        // Only the FIRST value position, so a following swing word or the
        // music that comes after the declaration is never swallowed.
        if (Check(SyntaxKind.Identifier) && !IsSwingWord(Current.Text))
            valueTokens.Add(Advance());

        // Collect value tokens: "marking" duration = bpm, plus an optional trailing
        // 'swing' / 'shuffle' feel word (kept as a value token; TempoValue reads the
        // whole run). These are NOT reserved words, so they stay usable as names.
        string? feelWord = null;
        bool subdivisionRead = false;
        bool sawWords = valueTokens.Count > 0, sawCount = false, sawEquals = false;
        while (Check(SyntaxKind.StringLiteral) ||
               Check(SyntaxKind.IntegerLiteral) ||
               // a dotted beat unit: "tempo \"Lively\" 4. = 116" lexes as
               // IntegerLiteral + Dot at declaration level — without accepting
               // the dot the parser stopped there and ". = 116" was dropped.
               Check(SyntaxKind.Dot) ||
               Check(SyntaxKind.Equals) ||
               Check(SyntaxKind.DecimalLiteral) ||
               (Check(SyntaxKind.Identifier) && IsSwingWord(Current.Text)))
        {
            // A decimal is taken INTO the run and then refused, rather than left to
            // end it. Ending the run there would drop the rest of the declaration on
            // the floor — `tempo 4.5 = 116` would keep neither the '=' nor the 116 —
            // and the reader would be told about a stray number somewhere after a
            // tempo instead of about the tempo.
            // …except as the COUNT (owner's decision 2026-11-16): `tempo 4 = 131.8`, `tempo 131.8`
            // — a tempo read off a recording. The page prints it rounded after "≈"
            // (TempoValue.IsApproximate); the sound keeps the fraction. Still refused as a beat
            // unit (before an `=`: `tempo 4.5 = 116`) and as a swung value (after the feel word).
            bool decimalCount = Check(SyntaxKind.DecimalLiteral) && feelWord == null
                && (sawEquals || Peek(1)?.Kind is not (SyntaxKind.Equals or SyntaxKind.Dot));
            if (Check(SyntaxKind.DecimalLiteral) && !decimalCount)
            {
                var span = new TextSpan(_textPosition, System.Math.Max(1, Current.FullWidth));
                _diagnostics.Error(span, DiagnosticCodes.FractionalTempoValue,
                    $"'{Current.Text}' is not a tempo value here - a beat unit is a note value, dotted "
                    + "with a dot (tempo 4. = 116), and a swung value is 8 or 16; only the count may "
                    + "have a fraction (tempo 4 = 131.8).");
            }
            sawEquals |= Check(SyntaxKind.Equals);
            // The swung note value — the FIRST integer after the feel word, as TempoValue
            // reads it — is 8 or 16; anything else used to be drawn as one of them silently.
            sawWords |= Check(SyntaxKind.StringLiteral);
            sawCount |= feelWord == null && (Check(SyntaxKind.IntegerLiteral) || decimalCount);
            if (Check(SyntaxKind.Identifier))
                feelWord ??= Current.Text;
            else if (feelWord != null && !subdivisionRead && Check(SyntaxKind.IntegerLiteral))
            {
                subdivisionRead = true;
                if (Current.Text is not ("8" or "16"))
                {
                    var span = new TextSpan(_textPosition, System.Math.Max(1, Current.FullWidth));
                    _diagnostics.Warning(span, DiagnosticCodes.UnsupportedSwingValue,
                        $"'{feelWord} {Current.Text}' is not a swing value - only eighths (the bare "
                        + $"word, or '{feelWord} 8') and sixteenths ('{feelWord} 16') are swung.");
                }
            }
            valueTokens.Add(Advance());
        }

        // `bare` ends the run: the count is played and not printed — `tempo "Tempo I" 4 = 92
        // bare` prints the words alone (owner's decision 2026-11-12, grammar evaluation 2; the
        // word a tuplet takes for "no number, no bracket"). Not a reserved word, so it is read
        // only HERE: after at least one value (in the first position a bare word is the
        // marking, `tempo bare`), and not before an `=`, where it is a variable called `bare`
        // being declared on the next line.
        if (valueTokens.Count > 0 && Check(SyntaxKind.Identifier) && Current.Text == TempoValue.BareWord
            && Peek(1)?.Kind != SyntaxKind.Equals)
        {
            var span = new TextSpan(_textPosition, System.Math.Max(1, Current.FullWidth));
            if (!sawCount)
                _diagnostics.Warning(span, DiagnosticCodes.TempoBareHidesNothing,
                    "'bare' hides a tempo's count, and this tempo writes none - write the count it plays at "
                    + "(tempo \"Tempo I\" 4 = 92 bare), or drop 'bare' (words alone are printed and leave the speed).");
            else if (!sawWords && feelWord == null)
                _diagnostics.Warning(span, DiagnosticCodes.TempoBareHidesNothing,
                    "this tempo prints nothing: 'bare' hides the count and there are no words - write the words "
                    + "the page shows (tempo \"Tempo I\" 4 = 92 bare), or drop 'bare' to print the count.");
            valueTokens.Add(Advance());
        }

        if (bang != null)
            valueTokens.Insert(0, bang);
        return new TempoDeclarationGreen(tempoKeyword, null, [.. valueTokens]);
    }

    private static bool IsSwingWord(string text) => TempoValue.IsFeelWord(text);

    // partial <duration> — declares the following measure a pickup (anacrusis)
    // of the given length. The value reuses the note-duration grammar (number +
    // optional dots) so 'partial 4', 'partial 8' and 'partial 2.' all parse.
    private PartialDeclarationGreen ParsePartialDeclaration()
    {
        var partialKeyword = Expect(SyntaxKind.PartialKeyword);

        // A clear, specific error instead of the raw "Expected 'IntegerLiteral', found 'Dot'":
        // `partial` needs a note-value number. Recover with a zero-width token (round-trip
        // safe); DurationSyntax.Value tolerates the empty number (defaults to a quarter), so
        // nothing downstream throws on the broken input.
        SyntaxToken number;
        if (Check(SyntaxKind.IntegerLiteral))
        {
            number = Advance();
        }
        else
        {
            var span = new TextSpan(_textPosition, System.Math.Max(1, Current.FullWidth));
            _diagnostics.Error(span, DiagnosticCodes.ExpectedToken,
                "'partial' needs a duration — a note value such as 'partial 4' or 'partial 2.'.");
            number = new SyntaxToken(SyntaxKind.IntegerLiteral, "", null, null);
        }

        var dots = new List<GreenNode?>();
        while (Check(SyntaxKind.Dot))
            dots.Add(Advance());
        var duration = new DurationGreen(number, [.. dots]);
        // A length no one note value spells: `partial 8*5`, LilyPond's \partial 8*5. A count of
        // zero is no pickup, and is refused with the count's own error.
        SyntaxToken? asterisk = null, count = null;
        if (Check(SyntaxKind.Asterisk))
        {
            asterisk = Advance();
            count = Expect(SyntaxKind.IntegerLiteral);
            if (count.Text is { Length: > 0 } written && int.TryParse(written, out int times) && times == 0)
                _diagnostics.Error(new TextSpan(_textPosition - count.FullWidth, count.FullWidth), DiagnosticCodes.ExpectedToken,
                    "'partial' needs a count of at least 1, such as 'partial 8*5'.");
        }
        return new PartialDeclarationGreen(partialKeyword, duration, asterisk, count);
    }

    // ========== Variables ==========

    // Phrase references carry the SAME trailing octave marks as a pitch — Chorus'
    // lands the movable phrase an octave higher, Chorus, an octave lower — so we
    // reuse the note grammar's ' / , collection (ParsePitch, Parser.Music.cs).
    //
    // ⚠️ NO PER-REFERENCE INTERVAL (user decision 2026-08-28): a glued '(N)' as a diatonic
    // interval would make the mark mean "upwards" instead of "an octave" the moment `(N)`
    // is attached, and a single SPACE would turn it into a reference followed by a slur.
    // `3` is not a valid duration, so `Melody'(3)` stops at two hard errors on the number
    // ("Invalid duration '3'" and the bare-duration one) — measured, so it can never be
    // read as something else in silence.
    private GreenNode?[] ParsePhraseOctaveMarks()
    {
        var marks = new List<GreenNode?>();
        while (Check(SyntaxKind.Apostrophe) || Check(SyntaxKind.Comma))
            marks.Add(Advance());
        return [.. marks];
    }


    // A bare identifier in music is a PHRASE REFERENCE (`Chorus`, no sigil), and
    // SymbolReferenceValidator reports it if undefined.
    // A word that reads like an English-accidental slip (eb, bb, cB, fsharp) is no
    // pitch in this grammar (the flats are ees, bes), so it is a reference like any
    // other: a phrase declared under that name is called, and only an UNDEFINED one
    // gets the Dutch-spelling hint, from the validator (PitchSuggestion). Until
    // 2026-11-14 the hint was given here, before anyone knew what was declared, so
    // `phrase eb { … }` could be declared and never called (leftover of session 1227).
    private VariableReferenceGreen ParseBareVariableReference()
    {
        var name = Advance();
        var marks = ParsePhraseOctaveMarks();
        return marks.Length == 0
            ? new VariableReferenceGreen(name)
            : new VariableReferenceGreen(name, marks);
    }

    // English-style accidental spellings map to Lily#'s Dutch note names:
    // eb -> ees, bb -> bes, gflat -> ges, fsharp -> fis. Returns null when the
    // word is not a plausible pitch typo.
    internal static string? PitchSuggestion(string word)
    {
        if (word.Length is < 2 or > 6)
            return null;
        char letter = char.ToLowerInvariant(word[0]);
        if (letter is < 'a' or > 'g')
            return null;
        return word[1..].ToLowerInvariant() switch
        {
            "b" or "flat" => $"{letter}es",
            "sharp" => $"{letter}is",
            _ => null,
        };
    }
}
