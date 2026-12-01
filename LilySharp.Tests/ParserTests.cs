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
using Xunit;
using LilySharp.Core.Parser;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using LilySharp.Core.Syntax.InternalSyntax;

namespace LilySharp.Tests;

[Trait("Category", "Unit")]
public class ParserTests
{
    [Fact]
    public void ParseSingleNote()
    {
        var tree = SyntaxTree.Parse("c");
        Assert.NotNull(tree.Root);
        Assert.Equal(2, tree.Root.SlotCount); // note + EOF
    }

    [Fact]
    public void ParseNoteWithDuration()
    {
        var tree = SyntaxTree.Parse("c4");
        var note = tree.Root.GetSlot(0) as NoteGreen;

        Assert.NotNull(note);
        Assert.Equal(SyntaxKind.Note, note.Kind);
    }

    [Fact]
    public void ParseNoteWithOctave()
    {
        var tree = SyntaxTree.Parse("c''");
        var note = tree.Root.GetSlot(0) as NoteGreen;

        Assert.NotNull(note);
        var pitch = note.GetSlot(0) as PitchGreen;
        Assert.NotNull(pitch);
        // pitch token + 2 apostrophes
        Assert.Equal(3, pitch.SlotCount);
    }

    [Fact]
    public void ParseNoteSequence()
    {
        var tree = SyntaxTree.Parse("c4 d e f");

        // 4 notes + EOF
        Assert.Equal(5, tree.Root.SlotCount);

        for (int i = 0; i < 4; i++)
        {
            var note = tree.Root.GetSlot(i);
            Assert.Equal(SyntaxKind.Note, note?.Kind);
        }
    }

    [Fact]
    public void ParseRest()
    {
        var tree = SyntaxTree.Parse("r4");
        var rest = tree.Root.GetSlot(0) as RestGreen;

        Assert.NotNull(rest);
        Assert.Equal(SyntaxKind.Rest, rest.Kind);
    }

    [Fact]
    public void ParseChord()
    {
        var tree = SyntaxTree.Parse("<c e g>4");
        var chord = tree.Root.GetSlot(0) as ChordGreen;

        Assert.NotNull(chord);
        Assert.Equal(SyntaxKind.Chord, chord.Kind);
    }

    [Fact]
    public void NameStartingWithDigit_ReportsOneClearError_NotACascade()
    {
        // `phrase 2foo {}` lexes the leading digit off as an IntegerLiteral glued
        // to the name — the root cause is a digit-leading name, not the four
        // unrelated errors the stray tokens used to cascade into.
        var tree = SyntaxTree.Parse("phrase 2ほえほえ {}");
        var errors = tree.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.Single(errors);
        Assert.Equal(DiagnosticCodes.NameStartsWithDigit, errors[0].Code);
        Assert.Contains("2ほえほえ", errors[0].Message);
        // Recovery merged `2ほえほえ` into one name, so the body parsed and the
        // source round-trips verbatim.
        Assert.Equal("phrase 2ほえほえ {}", tree.Root.ToFullString());
    }

    [Theory]
    [InlineData("phrase foo2bar {}")]   // a digit in the middle is fine
    [InlineData("phrase melody2 {}")]   // a trailing digit is fine
    [InlineData("phrase ほえ2 {}")]      // …in any script
    public void NamesContainingOrEndingWithDigits_AreAccepted(string src)
    {
        // Only a LEADING digit is rejected; the name starts with a letter, so the
        // lexer keeps it as one identifier and it parses clean.
        var tree = SyntaxTree.Parse(src);
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NameStartingWithDigit_AppliesToSectionsToo()
    {
        // ExpectPartName is the shared name-parse, so the rule covers every
        // declaration position (part / section / phrase / form / …).
        var tree = SyntaxTree.Parse("section 3A { c1 }");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.NameStartsWithDigit);
    }

    [Fact]
    public void With_IsAnOrdinaryWordNow()
    {
        // `with` stopped being a keyword when its clause-removal error LYS0031
        // retired (2026-08-19, user decision — the clause era ended before the
        // first tag, every book already respelled; the retired-numbers ledger in
        // DiagnosticCodes records both). The letters read as any word does:
        // here a bare per-score display name (`staff m with` = a staff labelled
        // "with") and an English lyric syllable. Nothing fires.
        var src = "part m { section A { c'1 } }\n"
            + "lyrics w { section A { with | } }\n"
            + "form f { A }\nscore f { form f\n  staff m with\n  lyrics w on m\n}";
        var tree = SyntaxTree.Parse(src);
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void NamedLyricsRow_ParsesClean()
    {
        // The named form is the supported spelling; it must not trip the missing-name
        // diagnostic.
        var src = "part m { section A { c'1 } }\nlyrics verse { section A { la } }\n"
            + "form f { A }\nscore f { form f\n  staff m  lyrics verse\n}";
        var tree = SyntaxTree.Parse(src);
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void PartInlineDisplayName_ParsesAndKeepsTheBody()
    {
        // `part melody "Violin I" { … }` — the display-name string sits between the
        // name and the brace. It must not shift the body slots (clef still readable),
        // must round-trip, and must not error.
        var tree = SyntaxTree.Parse("part melody \"Violin I\" { clef treble }");
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var part = tree.GetRoot().DescendantNodes().OfType<PartDeclarationSyntax>().Single();
        Assert.Equal("melody", part.Name.Text);
        Assert.Equal("Violin I", part.DisplayName);
        Assert.Contains(part.Properties, p => p.NameToken.Text == "clef");
        Assert.Equal("part melody \"Violin I\" { clef treble }", tree.Root.ToFullString());
    }

    [Fact]
    public void PartWithoutDisplayName_HasNullDisplayName()
    {
        var part = SyntaxTree.Parse("part melody { clef treble }")
            .GetRoot().DescendantNodes().OfType<PartDeclarationSyntax>().Single();
        Assert.Null(part.DisplayName);
        Assert.Contains(part.Properties, p => p.NameToken.Text == "clef");
    }

    [Fact]
    public void PartInlineDisplayName_WithoutBody()
    {
        var part = SyntaxTree.Parse("part melody \"Vln.\"")
            .GetRoot().DescendantNodes().OfType<PartDeclarationSyntax>().Single();
        Assert.Equal("Vln.", part.DisplayName);
        Assert.Empty(part.Properties);
    }

    [Fact]
    public void RetiredNameProperty_IsFlaggedUnknown()
    {
        // The `name "…"` part property was retired in favor of `part X "…"`.
        var diags = SemanticValidation.Run(
            SyntaxTree.Parse("part melody { name \"X\" section A { c'1 } }"));
        Assert.Contains(diags, d => d.Message.Contains("Unknown part property 'name'"));
    }

    [Fact]
    public void ParseBarline()
    {
        var tree = SyntaxTree.Parse("c d | e f");

        // c, d, |, e, f, EOF
        Assert.Equal(6, tree.Root.SlotCount);

        var barline = tree.Root.GetSlot(2) as BarlineGreen;
        Assert.NotNull(barline);
        Assert.Equal(SyntaxKind.Barline, barline.Kind);
    }

    [Fact]
    public void ParseTie()
    {
        var tree = SyntaxTree.Parse("c4~ c4");

        // note, tie, note, EOF
        Assert.Equal(4, tree.Root.SlotCount);

        var tie = tree.Root.GetSlot(1) as TieGreen;
        Assert.NotNull(tie);
        Assert.Equal(SyntaxKind.Tie, tie.Kind);
    }

    [Fact]
    public void ParseSlur()
    {
        var tree = SyntaxTree.Parse("c( d e f)");

        // c, (, d, e, f, ), EOF = 7 items
        Assert.Equal(7, tree.Root.SlotCount);

        var slurOpen = tree.Root.GetSlot(1) as SlurGreen;
        Assert.NotNull(slurOpen);
        Assert.Equal(SyntaxKind.Slur, slurOpen.Kind);
    }

    [Fact]
    public void ParseMusicBlock()
    {
        var tree = SyntaxTree.Parse("{ c d e f }");
        var block = tree.Root.GetSlot(0) as MusicBlockGreen;

        Assert.NotNull(block);
        Assert.Equal(SyntaxKind.MusicBlock, block.Kind);
    }

    [Fact]
    public void ParseComplexPhrase()
    {
        var tree = SyntaxTree.Parse("{ c4 d e f | g2 g | }");
        var block = tree.Root.GetSlot(0) as MusicBlockGreen;

        Assert.NotNull(block);

        // Check it round-trips
        var reconstructed = tree.ToFullString();
        Assert.Equal("{ c4 d e f | g2 g | }", reconstructed);
    }

    [Fact]
    public void RoundTrip_PreservesText()
    {
        var original = "{ c4 d8. e16 f4 | <c e g>2. r4 | }";
        var tree = SyntaxTree.Parse(original);
        var reconstructed = tree.ToFullString();

        Assert.Equal(original, reconstructed);
    }

    // A failed Expect() inserts a ZERO-WIDTH missing token that must NOT absorb the
    // next token's leading trivia — the real token keeps it and contributes it when
    // consumed, so counting it on the synthetic token too would duplicate it and break
    // the red-green invariant root.FullWidth == text.Length (and round-tripping). Each
    // input trips one or more Expects where Current carries leading whitespace/newline
    // (e.g. "time 4" then a stray token: Expect(Slash) AND Expect(denominator) both fail
    // on the same following token).
    [Theory]
    [InlineData("time 4\n  x")]
    [InlineData("time 3\n\tq")]
    [InlineData("{ c4 } time 6\n   y")]
    // Recovery placeholders for a missing key mode / clef name / octave mode are
    // now zero-width (was "major" / "treble" / "relative"), so even these
    // truncated inputs round-trip exactly (the token to recover is at end-of-input).
    [InlineData("key c")]
    [InlineData("clef")]
    [InlineData("octave")]
    public void MalformedInput_RoundTripsExactly(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void LyricMeasureWithoutTrailingBar_RoundTripsWithoutPhantomBar()
    {
        // A VALID lyrics block whose final measure omits the trailing '|' before
        // '}' must round-trip exactly: the synthetic barline is zero-width, so it
        // emits no '|' and shifts no following node's position.
        var source = "section M { m { c'4 | } lyrics words { hello world } }";
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void ParseDottedDuration()
    {
        var tree = SyntaxTree.Parse("c4. d8..");

        var note1 = tree.Root.GetSlot(0) as NoteGreen;
        var note2 = tree.Root.GetSlot(1) as NoteGreen;

        Assert.NotNull(note1);
        Assert.NotNull(note2);

        var dur1 = note1.GetSlot(1) as DurationGreen;
        var dur2 = note2.GetSlot(1) as DurationGreen;

        Assert.NotNull(dur1);
        Assert.NotNull(dur2);
        Assert.Equal(2, dur1.SlotCount); // number + 1 dot
        Assert.Equal(3, dur2.SlotCount); // number + 2 dots
    }

    [Fact]
    public void ParseAccidentals()
    {
        var tree = SyntaxTree.Parse("cis des fisis geses");

        Assert.Equal(5, tree.Root.SlotCount); // 4 notes + EOF

        // All should be Note nodes
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(SyntaxKind.Note, tree.Root.GetSlot(i)?.Kind);
        }
    }

    [Fact]
    public void ParseWithWhitespaceAndComments()
    {
        var source = @"
// A simple melody
c4 d e f  /* first measure */
| g2 g |  // second measure
";
        var tree = SyntaxTree.Parse(source);

        // Should parse successfully and round-trip
        var reconstructed = tree.ToFullString();
        Assert.Equal(source, reconstructed);
    }

    // ========== Structure Tests ==========

    [Fact]
    public void ParsePartDeclaration()
    {
        var tree = SyntaxTree.Parse(@"part Violin ""First Violin"" {
    relative c' { c d e f }
}");
        var part = tree.Root.GetSlot(0) as PartDeclarationGreen;

        Assert.NotNull(part);
        Assert.Equal(SyntaxKind.PartDeclaration, part.Kind);
    }

    [Fact]
    public void ParseStaffDeclaration()
    {
        var tree = SyntaxTree.Parse(@"part Piano {
    staff RH {
        relative c'' { c d e f }
    }
    staff LH {
        relative c { c d e f }
    }
}");
        var part = tree.Root.GetSlot(0) as PartDeclarationGreen;
        Assert.NotNull(part);
    }

    [Fact]
    public void ParseMetadata()
    {
        var tree = SyntaxTree.Parse(@"title ""Happy Birthday""
composer ""Traditional""
tempo 120
time 3/4
key g major
");
        // Should have 5 metadata declarations + EOF
        Assert.Equal(6, tree.Root.SlotCount);

        var title = tree.Root.GetSlot(0) as MetadataDeclarationGreen;
        Assert.NotNull(title);
        Assert.Equal(SyntaxKind.MetadataDeclaration, title.Kind);
    }

    [Fact]
    public void ParsePropertyAssignment()
    {
        var tree = SyntaxTree.Parse(@"part {
    clef treble
    relative c' { c d e f }
}");
        var part = tree.Root.GetSlot(0) as PartDeclarationGreen;
        Assert.NotNull(part);
    }

    [Fact]
    public void BareEqualsDeclaration_BuildsRecoveryNode()
    {
        // 'name = { … }' is rejected in favor of 'phrase name { … }', but a
        // VariableDeclaration node is still built so $name can resolve.
        var tree = SyntaxTree.Parse("theme = { c d e f }");
        var varDecl = tree.Root.GetSlot(0) as VariableDeclarationGreen;
        Assert.NotNull(varDecl);
        Assert.Equal(SyntaxKind.VariableDeclaration, varDecl.Kind);
    }

    [Fact]
    public void BareEqualsDeclaration_IsRejected()
    {
        // Lily# has no '=' assignment; declarations are 'keyword name { … }'. The
        // error is neutral — it does not presume which keyword was meant.
        var tree = SyntaxTree.Parse("theme = { c d e f }");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.AssignmentDeclaration);
    }

    [Fact]
    public void PhraseDeclaration_IsTheBlessedForm()
    {
        var tree = SyntaxTree.Parse("phrase theme { c d e f }");
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
    }

    [Fact]
    public void WrongCaseKeyMode_GivesCleanUnknownMode_NotStrayReference()
    {
        // `Major` is a wrong-case (unknown) mode. It must give a clean "unknown mode"
        // error and be consumed — NOT leak into the music as a bare-reference error.
        var tree = SyntaxTree.Parse("key c Major\npart vln { clef treble }\n" +
            "section A { vln { c'4 d e f } }\nform { A }\nscore s { staff vln }");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.UnknownSymbolCase);
        Assert.DoesNotContain(tree.Diagnostics, d => d.Code == DiagnosticCodes.BareReferenceRequiresDollar);
    }

    [Fact]
    public void MetadataValue_MustBeQuoted()
    {
        // title/composer values are free-text strings (like a score name), so they
        // must be quoted; a bare value is rejected.
        var bare = SyntaxTree.Parse("title Song");
        Assert.True(bare.HasErrors);
        Assert.Contains(bare.Diagnostics, d => d.Code == DiagnosticCodes.MetadataValueMustBeQuoted);

        var quoted = SyntaxTree.Parse("title \"Song\"\ncomposer \"Bach\"");
        Assert.DoesNotContain(quoted.Diagnostics, d => d.Code == DiagnosticCodes.MetadataValueMustBeQuoted);
    }

    [Fact]
    public void UnterminatedString_IsReported()
    {
        var tree = SyntaxTree.Parse("title \"oops");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.UnterminatedString);
    }

    [Fact]
    public void UnterminatedBlockComment_IsReported()
    {
        var tree = SyntaxTree.Parse("/* never closed\nphrase a { c }");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.UnterminatedComment);
    }

    [Fact]
    public void TerminatedStringAndComment_AreClean()
    {
        var tree = SyntaxTree.Parse("/* ok */ title \"fine\"\nphrase a { c }");
        Assert.DoesNotContain(tree.Diagnostics, d =>
            d.Code == DiagnosticCodes.UnterminatedString || d.Code == DiagnosticCodes.UnterminatedComment);
    }

    [Fact]
    public void Sharp_IsLegalInsideChordAndFigArgs()
    {
        // '#' is illegal everywhere EXCEPT inside a @chord(...) / @figuredBass(...) argument.
        foreach (var src in new[] { "c4 @chord(C#m7) d", "c4 @figuredBass(#6) d" })
        {
            var tree = SyntaxTree.Parse(src);
            Assert.DoesNotContain(tree.Diagnostics,
                d => d.Code == DiagnosticCodes.UnexpectedCharacter);
        }
    }

    [Fact]
    public void Sharp_StaysIllegalOutsideChordAndFigArgs()
    {
        // A stray '#' outside a chord/fig argument is still flagged.
        var tree = SyntaxTree.Parse("c4 # d");
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.UnexpectedCharacter);
    }

    /// <summary>
    /// A lyric body is free text: punctuation against a syllable is part of the word, which
    /// the syllable keeps ("gent- ly;", "you?"). Until 2026-09-26 the character was also
    /// reported as a stray one — an ERROR, on a line the page printed correctly (found
    /// writing a hymn probe; LilyPond takes such a word as it stands).
    /// </summary>
    [Theory]
    [InlineData("gent- ly; so", "ly;")]
    [InlineData("are you? so", "you?")]
    [InlineData("sing, sing; so", "sing;")]
    public void PunctuationInALyricBody_IsText(string words, string syllable)
    {
        foreach (string head in new[] { "lyrics w", "lyrics w language english" })
        {
            var tree = SyntaxTree.Parse(
                "part bass { clef bass }\nsection A {\n  bass { c4 d e f | }\n  "
                + head + " { " + words + " | }\n}\n"
                + "form { ~A }\nscore { staff bass  lyrics w on bass }\n");
            Assert.DoesNotContain(tree.Diagnostics, d => d.Code == DiagnosticCodes.UnexpectedCharacter);
            var score = LilySharp.Core.Svg.SvgGenerator.CollectScore(
                tree, LilySharp.Core.Svg.Collector.RenderSpecParser.FindFirst(tree));
            Assert.Contains(score.Lyrics, l => l.Text == syllable);
        }
    }

    [Fact]
    public void PunctuationOutsideALyricBody_IsStillFlagged()
    {
        // A score ROW `lyrics w sings m` has no body: a ';' after it is a stray again.
        Assert.Contains(SyntaxTree.Parse("score { staff m  lyrics w on m ; staff n }").Diagnostics,
            d => d.Code == DiagnosticCodes.UnexpectedCharacter);
        Assert.Contains(SyntaxTree.Parse("c4 ; d4").Diagnostics,
            d => d.Code == DiagnosticCodes.UnexpectedCharacter);
    }

    [Fact]
    public void CautionaryAccidentalReflex_PointsToCourtesy()
    {
        // 'c'?' is LilyPond's cautionary accidental — flag it with a pointer to
        // the Lily# annotation form rather than a bare "unexpected character".
        var tree = SyntaxTree.Parse("c'? d'");
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.UnexpectedCharacter && d.Message.Contains("@courtesy"));
    }

    // ---- '!' glued to a note (LYS4009) ------------------------------------
    // '!' is the dashed barline (LilyPond \bar "!"), but a LilyPond author
    // writes `cis!` meaning a forced accidental. The measure then ends there
    // and the only complaint was about its length — the '!' was named nowhere.
    // These pin the diagnostic; the BEHAVIOR is deliberately untouched.

    private static IEnumerable<Diagnostic> BangWarnings(string src) =>
        SyntaxTree.Parse(src).Diagnostics
            .Where(d => d.Code == DiagnosticCodes.DashedBarGluedToNote);

    [Fact]
    public void BangGluedToNote_IsNamedAsTheDashedBarline()
    {
        // The reported case: `c4 cis! d e` silently became two measures and the
        // only diagnostic was "first measure is shorter than the meter".
        var warning = Assert.Single(BangWarnings("c4 cis! d e"));
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Contains("dashed barline", warning.Message);
        Assert.Contains("@courtesy", warning.Message);
        Assert.Contains("@editorial", warning.Message);
        Assert.Equal(new TextSpan("c4 cis".Length, 1), warning.Span);
    }

    [Theory]
    // Every tail a note can end with: the pitch itself (the accidental is part
    // of that token), an octave mark, a duration, a dot — and a member pitch
    // inside a chord, which is where LilyPond's `!` actually lives.
    [InlineData("c4 cis! d e")]
    [InlineData("c4 cis'! d e")]
    [InlineData("c4 cis,! d e")]
    [InlineData("c4 cis4! d e")]
    [InlineData("c4 cis4.! d e")]
    [InlineData("c4 <cis! e g>4 d")]
    public void BangGluedToAnyNoteTail_Warns(string src)
        => Assert.Single(BangWarnings(src));

    [Theory]
    // A dashed barline written the ordinary way — with a space in front of it —
    // is unambiguous and says nothing. Nor does one after a barline or at the
    // start of a line, where no note precedes it.
    [InlineData("c4 cis ! d e")]
    [InlineData("c4 d e f |! g4 a b c")]
    [InlineData("! c4 d e f")]
    public void BangNotGluedToANote_IsSilent(string src)
        => Assert.Empty(BangWarnings(src));

    [Fact]
    public void BangGluedToNote_StillMeansADashedBarline()
    {
        // The point of the whole change: the warning is ADDITIVE. `cis!` parses
        // to the SAME TREE as `cis !` — whitespace decides whether we say
        // something, never what the '!' means. If this ever fails, the rejected
        // "glued ! is a forced accidental" design has crept back in.
        static void Walk(GreenNode node, System.Text.StringBuilder sb)
        {
            sb.Append(node.Kind).Append(node.IsToken ? $"('{node.Text}') " : " ");
            for (int i = 0; i < node.SlotCount; i++)
                if (node.GetSlot(i) is { } child)
                    Walk(child, sb);
        }
        static string Shape(string src)
        {
            var sb = new System.Text.StringBuilder();
            Walk(SyntaxTree.Parse(src).Root, sb);
            return sb.ToString();
        }

        Assert.Equal(Shape("c4 cis ! d e"), Shape("c4 cis! d e"));
        Assert.Contains("DashedBar('!')", Shape("c4 cis! d e"));
    }

    [Fact]
    public void UnexpectedCharacter_SpanCoversTheCharacterItself()
    {
        // The span must be the offending character, whether or not a space
        // follows it. The token scan used FullWidth - Text.Length as the
        // leading-trivia width, but that is leading PLUS TRAILING trivia, so a
        // flagged character followed by a space was reported one column late.
        foreach (var src in new[] { "c4 ? d4", "c4 ?d4" })
        {
            var flagged = Assert.Single(SyntaxTree.Parse(src).Diagnostics,
                x => x.Code == DiagnosticCodes.UnexpectedCharacter);
            Assert.Equal(src.IndexOf('?'), flagged.Span.Start);
            Assert.Equal(1, flagged.Span.Length);
        }
    }

    [Fact]
    public void BackToBackRepeatBarline_Inline_ParsesCleanly()
    {
        // ':|:' is a single back-to-back repeat token, not ':|' + a stray ':'.
        var tree = MusicSource.Parse("c4 c c c :|: d4 d d d");
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.DoesNotContain(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.UnexpectedCharacter);
    }

    [Fact]
    public void DoublePlacementSuffix_GivesClearError()
    {
        // @staccato.up.down — a second placement is a mistake; the message must
        // name the real problem, not cascade into "'down' is not a note".
        var tree = SyntaxTree.Parse("c4@staccato.up.down");
        Assert.Contains(tree.Diagnostics, d => d.Message.Contains("only one of"));
        Assert.DoesNotContain(tree.Diagnostics, d => d.Message.Contains("not a note"));
    }

    [Fact]
    public void SinglePlacementSuffix_IsClean()
    {
        var tree = MusicSource.Parse("c4@staccato.up");
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
    }

    [Fact]
    public void ParseVariableReference()
    {
        var tree = SyntaxTree.Parse(@"phrase theme { c d e f }
theme");

        var varRef = tree.Root.GetSlot(1) as VariableReferenceGreen;
        Assert.NotNull(varRef);
        Assert.Equal(SyntaxKind.VariableReference, varRef.Kind);
    }

    [Fact]
    public void ParseNoteWithArticulation()
    {
        var tree = MusicSource.Parse("c4@staccato");
        Assert.False(tree.HasErrors);

        var root = tree.GetRoot();
        Assert.NotNull(root);
    }

    [Fact]
    public void ParseNoteWithDynamic()
    {
        var tree = MusicSource.Parse(@"c4@p");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNoteWithMultipleArticulations()
    {
        var tree = MusicSource.Parse(@"c4@staccato@accent@f");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseDynamicSequence()
    {
        var tree = MusicSource.Parse(@"c4@p d@cresc e@f");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNoteWithTrill()
    {
        var tree = MusicSource.Parse("c4@trill");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNoteWithMultipleOrnaments()
    {
        var tree = MusicSource.Parse("c4@trill d4@mordent e4@turn f4@prall");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNoteWithOrnamentAndDynamic()
    {
        var tree = MusicSource.Parse(@"c4@trill@p");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNoteWithDynamicAtPrefix()
    {
        // New @ prefix for dynamics
        var tree = MusicSource.Parse(@"c4@p d@f e@mf");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void BackslashDynamic_IsRejected_WithAtHint()
    {
        // Backslash annotations are no longer accepted: '@' is the one canonical
        // prefix, and backslash is reserved for tablature (\3 string numbers, \tuning).
        // A '\p' is flagged with a hint pointing at '@p'.
        var tree = MusicSource.Parse(@"c4\p");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics, d => d.Message.Contains("@p"));

        // The canonical '@' form is clean.
        Assert.False(MusicSource.Parse(@"c4@p").HasErrors);
    }

    [Fact]
    public void ParseNoteWithArticulationAndDynamicAtPrefix()
    {
        // Articulation and dynamic both with @ prefix
        var tree = MusicSource.Parse(@"c4@staccato@p d@accent@f");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ClefNameWords_AreUsableAsIdentifiers()
    {
        // bass/treble/alto/tenor are clef-name keywords but are also natural part /
        // section / phrase names. Declarations AND every reference accept them, so a
        // 'bass' part can be declared, referenced, sectioned and structured.
        var tree = SyntaxTree.Parse(
            "part bass { clef bass }\n" +
            "phrase bass { c2 c | }\n" +
            "section bass { bass { bass } }\n" +
            "form { bass }\n" +
            "score out { staff bass }\n");
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void OverrideValue_AcceptsString()
    {
        // Override values may be strings (e.g. a color), not just integers/identifiers.
        var tree = MusicSource.Parse("once override NoteHead.color = \"red\" c4 d e f");
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void OverrideProperty_AcceptsHyphenatedLilyPondName()
    {
        // LilyPond grob properties are kebab-case (force-hshift, X-offset). The lexer
        // splits on '-', so the override parser reassembles the name into ONE token.
        // Round-tripped against the WRAPPED document, since that is the source parsed.
        var src = MusicSource.Wrap("override NoteColumn.force-hshift = 2 c4 d e f");
        var tree = SyntaxTree.Parse(src);
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        var ov = tree.GetRoot().DescendantNodes<OverrideDeclarationSyntax>().Single();
        Assert.Equal("force-hshift", ov.PropertyName.Text);
        // The folded hyphen/trivia keeps the tree byte-exact (root.FullWidth == text.Length).
        Assert.Equal(src, tree.ToFullString());
    }

    [Fact]
    public void RevertProperty_AcceptsHyphenatedLilyPondName()
    {
        var src = MusicSource.Wrap("override NoteColumn.force-hshift = 1 c4 revert NoteColumn.force-hshift d");
        var tree = SyntaxTree.Parse(src);
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        var rv = tree.GetRoot().DescendantNodes<RevertDeclarationSyntax>().Single();
        Assert.Equal("force-hshift", rv.PropertyName.Text);
        Assert.Equal(src, tree.ToFullString());
    }

    [Fact]
    public void PartialWithoutDuration_GivesClearError_AndDoesNotCrashValidation()
    {
        // `partial .` (missing the note value): a clear message, not the raw
        // "Expected 'IntegerLiteral', found 'Dot'". The recovered empty-number duration
        // must not throw downstream — int.Parse("") once took the whole diagnostics pass
        // down, emptying the Problems panel.
        var tree = SyntaxTree.Parse(
            "section A { partial . }\npart melody { section A { c2 | a1 } }\nform { A }\nscore { staff melody }");
        Assert.Contains(tree.Diagnostics, d =>
            d.Code == DiagnosticCodes.ExpectedToken && d.Message.Contains("'partial' needs a duration"));
        // The full validator pass (what the LSP runs to fill the Problems panel) must not throw.
        var ex = Record.Exception(() => LilySharp.Core.Semantics.SemanticValidation.Run(tree).ToList());
        Assert.Null(ex);
    }

    // ========== Repeat Tests ==========

    [Fact]
    public void ParseRepeatTremolo()
    {
        var tree = MusicSource.Parse("repeat tremolo 4 { c16 e } r2 |");
        Assert.False(tree.HasErrors);

        // Wrapped, so the repeat is no longer a root slot — search the whole tree.
        var repeat = tree.GetNodes<RepeatExpressionSyntax>().Single();
        Assert.NotNull(repeat);
        Assert.Equal(SyntaxKind.RepeatExpression, repeat.Kind);
    }

    [Fact]
    public void RepeatVolta_IsRejected_WithSymbolicHint()
    {
        // 'repeat volta' is LilyPond's spelling; a Lily# repeat that changes the playing
        // order is written in the form (|: … :|), and the message points there.
        var tree = SyntaxTree.Parse("repeat volta 2 { c4 d e f }");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.LilyPondRepeatVolta);
    }

    [Fact]
    public void RepeatVoltaWithAlternative_IsRejected_AndAlternativeIsAnOrdinaryWord()
    {
        // LilyPond's `\alternative` is not a word of the language (user decision
        // 2026-09-17): it lexes as an identifier and gets whatever a stray word gets, with
        // no clause of its own in the tree. The repeat itself still parses its count and
        // body, so nothing cascades past the one message.
        var tree = SyntaxTree.Parse(@"repeat volta 2 { c4 d e f } alternative { { g2 } { a2 } }");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.LilyPondRepeatVolta);
        Assert.Equal(SyntaxKind.Identifier, new Lexer("alternative").ScanAllTokens().First().Kind);
        Assert.Equal(SyntaxKind.Identifier, new Lexer("volta").ScanAllTokens().First().Kind);

        // Keyword, kind, count, body — and nothing after the body.
        var repeat = tree.Root.GetSlot(0) as RepeatExpressionGreen;
        Assert.NotNull(repeat);
        Assert.Equal(4, repeat.SlotCount);
    }

    [Theory]
    [InlineData("twice")]
    [InlineData("percent")]
    [InlineData("unfold")]
    public void AnUnknownRepeatType_IsRefusedAtTheWord_AndTheRepeatStillParses(string word)
    {
        // A word that is not a repeat kind gets one error at the word, naming the kinds; the
        // count and the body are still parsed, so nothing cascades and the text round-trips.
        var source = MusicSource.Wrap($"repeat {word} 2 {{ c4 d e f }}");
        var tree = SyntaxTree.Parse(source);
        var refused = Assert.Single(tree.Diagnostics);
        Assert.Equal(DiagnosticCodes.ExpectedToken, refused.Code);
        Assert.Equal(word, source.Substring(refused.Span.Start, refused.Span.Length));
        Assert.Contains($"Unknown repeat type '{word}'", refused.Message);
        Assert.Contains("tremolo", refused.Message);
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void ParsePercentRepeatRoundTrip()
    {
        // The round-trip subject is the whole parsed document, so compare the wrapped source:
        // the grouping moves the source's own nodes into the group, every character kept.
        var source = MusicSource.Wrap("c4 d e f | g2 g | %2 | % | %0 |");
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors);
        Assert.Equal(source, tree.ToFullString());
        Assert.Single(tree.GetNodes<PercentRepeatSyntax>());
    }

    [Fact]
    public void RepeatVolta_RecoveryRoundTripsFaithfully()
    {
        // Even though 'repeat volta' is rejected, recovery consumes every token so
        // the source still round-trips (full-fidelity preserved through the error).
        var source = "repeat volta 2 { c4 d e f } alternative { { g2 } { a2 } }";
        var tree = SyntaxTree.Parse(source);
        Assert.True(tree.HasErrors);
        Assert.Equal(source, tree.ToFullString());
    }

    // ========== Parallel Tests ==========

    [Fact]
    public void ParseParallelExpression()
    {
        var tree = MusicSource.Parse(@"voice { c2 d } { e2 f }");
        Assert.False(tree.HasErrors);

        // Wrapped, so the span is no longer a root slot — search the whole tree.
        var parallel = tree.GetNodes<ParallelExpressionSyntax>().Single();
        Assert.NotNull(parallel);
        Assert.Equal(SyntaxKind.ParallelExpression, parallel.Kind);
    }

    [Fact]
    public void ParseParallelWithMusicBlocks()
    {
        var tree = MusicSource.Parse(@"voice { c2 d } { e2 f }");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseParallelRoundTrip()
    {
        // The round-trip subject is the whole parsed document, so compare the wrapped source.
        var source = MusicSource.Wrap(@"voice { c2 d } { e2 f }");
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors);
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void ParseParallelThreeVoices()
    {
        var tree = MusicSource.Parse(@"voice { c2 } { e2 } { g2 }");
        Assert.False(tree.HasErrors);
    }

    [Fact]
    public void ParseNamedVoices_CarryTheirNames()
    {
        var tree = MusicSource.Parse(@"voice sop { c2 } alt { e2 }");
        Assert.False(tree.HasErrors);
        var parallel = tree.GetRoot().DescendantNodes()
            .OfType<ParallelExpressionSyntax>().Single();
        var names = parallel.NamedVoices.Select(v => v.Name).ToArray();
        Assert.Equal(new[] { "sop", "alt" }, names);
    }

    /// <summary>
    /// A voice NAME is an ordinary identifier, and a bare identifier in a music stream is a
    /// PHRASE REFERENCE — so the span may only take one when a <c>{</c> follows it, or a
    /// reference written after the span would be swallowed as a nameless fourth voice.
    /// </summary>
    [Fact]
    public void AnIdentifierAfterTheSpan_IsAPhraseReference_NotAVoiceName()
    {
        // Inside a PART BLOCK, where a bare identifier is a phrase reference (directly in a
        // section it would be a part-block name, which is a different question).
        var tree = SyntaxTree.Parse(
            "phrase tail { g2 }\npart m { }\nsection A { m { voice { c'2 } { e'2 } tail } }");
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics.Select(d => d.Message)));
        var parallel = tree.GetRoot().DescendantNodes()
            .OfType<ParallelExpressionSyntax>().Single();
        Assert.Equal(2, parallel.Voices.Count());
        Assert.Contains(tree.GetRoot().DescendantNodes().OfType<VariableReferenceSyntax>(),
            r => r.Name.Text == "tail");
    }

    /// <summary>
    /// <c>voice { … } voice { … }</c> — the spelling before <c>voice</c> became a one-time
    /// opener. It has to be reported, because it still PARSES: the second keyword would
    /// open a SECOND span, and two one-voice spans sound in sequence, not together.
    /// </summary>
    [Fact]
    public void RepeatingTheVoiceKeyword_IsAnError_AndRecoversIntoOneSpan()
    {
        var tree = SyntaxTree.Parse(@"voice { c2 } voice { e2 }");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.RepeatedVoiceKeyword);
        // Recovery keeps the music that was meant: ONE span with both voices, not two spans.
        var parallel = Assert.Single(tree.GetRoot().DescendantNodes()
            .OfType<ParallelExpressionSyntax>());
        Assert.Equal(2, parallel.Voices.Count());
    }

    [Fact]
    public void ParseNamedLyrics_CarryTheirBindingName()
    {
        var tree = SyntaxTree.Parse(@"lyrics alt { la la la }");
        Assert.False(tree.HasErrors);
        var lyrics = tree.GetRoot().DescendantNodes().OfType<LyricsBlockSyntax>().Single();
        Assert.Equal("alt", lyrics.VoiceName);
    }

    [Fact]
    public void ParseUnnamedVoicesAndLyrics_HaveNoNames()
    {
        var tree = MusicSource.Parse(@"voice { c2 } { e2 }");
        Assert.False(tree.HasErrors);
        var parallel = tree.GetRoot().DescendantNodes()
            .OfType<ParallelExpressionSyntax>().Single();
        Assert.All(parallel.NamedVoices, v => Assert.Null(v.Name));
    }

    [Fact]
    public void OldAngleParallelSyntax_ReportsMigrationHint()
    {
        // The removed << … \\ … >> form is rejected with a hint pointing at voice { }.
        var tree = SyntaxTree.Parse(@"<< { c2 d } \\ { e2 f } >>");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.ParallelSyntaxRemoved);
    }

    [Theory]
    [InlineData(@"\tempo 120")]
    [InlineData(@"\clef bass")]
    [InlineData(@"\new Staff { c4 d }")]
    [InlineData(@"\relative c' { c4 d }")]
    [InlineData(@"\addlyrics { la la }")]
    public void LilypondBackslashCommand_ReportsMigrationHint(string source)
    {
        // A LilyPond reflex — a leading backslash on a command — gets a Lily# hint.
        var tree = SyntaxTree.Parse(source);
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.LilypondBackslashCommand);
    }

    [Fact]
    public void NoSpellingOfLilySharpTakesALeadingBackslash()
    {
        // ⚠️ This was `Backslash_OnTablature_IsNotFlaggedAsLilypondReflex`, and its comment
        // read "\tabStaff / \tuning are genuine Lily# backslash syntax, not LP reflexes."
        // MEASURED 2026-08-16 on the build BEFORE this changed: that source already failed
        // with "Undefined variable or phrase: 'tabStaff'" — there is no such spelling, and
        // NO book in the tree writes either word. The test was green because it asserted
        // only the ABSENCE of one code, never that the example was accepted; the language
        // has no backslash syntax at all, which is why the hint is now unconditional.
        var tree = SyntaxTree.Parse(@"\tabStaff \tuning guitar { e4 a d' }");

        Assert.Equal(2, tree.Diagnostics.Count(
            d => d.Code == DiagnosticCodes.LilypondBackslashCommand));
        // …and both backslashes stay in the tree, so the words after them keep their place.
        Assert.Equal(@"\tabStaff \tuning guitar { e4 a d' }", tree.GetRoot().ToFullString());
    }

    [Fact]
    public void ATabStringNumberIsNotALilypondReflex()
    {
        // The positive control the test above needed and never had: `\2` on a note is a
        // STRING NUMBER, lexed as its own token, so it must not reach the backslash arm.
        // Without this, making the hint unconditional would have flagged every tab in the
        // repository and nothing here would have said so.
        var tree = SyntaxTree.Parse(MusicSource.Wrap(@"c4 g'\2 a4 |"));
        Assert.DoesNotContain(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.LilypondBackslashCommand);
    }

    [Fact]
    public void ParseNestedRepeatInPart()
    {
        // 'repeat volta' inside a section is also rejected with the symbolic hint.
        var tree = SyntaxTree.Parse(@"section Main {
    melody {
        repeat volta 2 {
            c4 d e f |
        }
        alternative {
            { g2 g | }
            { a2 a | }
        }
    }
}");
        Assert.True(tree.HasErrors);
        Assert.Contains(tree.Diagnostics,
            d => d.Code == DiagnosticCodes.LilyPondRepeatVolta);
    }

    [Fact]
    public void ParseParallelInStaff()
    {
        var tree = SyntaxTree.Parse(@"section Main {
    melody {
        voice { c'2 d } { e'2 f }
    }
}");
        Assert.False(tree.HasErrors);
    }

    // ========== Key Signature ==========

    [Fact]
    public void ParseKeySignatureMajor()
    {
        var source = "key c major";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var keySig = tree.GetNodes<KeySignatureSyntax>().First();
        Assert.Equal("c", keySig.Pitch.PitchName);
        Assert.True(keySig.IsMajor);
    }

    [Fact]
    public void ParseKeySignatureMinor()
    {
        var source = "key a minor";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var keySig = tree.GetNodes<KeySignatureSyntax>().First();
        Assert.Equal("a", keySig.Pitch.PitchName);
        Assert.False(keySig.IsMajor);
    }

    [Fact]
    public void ParseKeySignatureWithAccidental()
    {
        var source = "key bes major";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var keySig = tree.GetNodes<KeySignatureSyntax>().First();
        Assert.Equal("bes", keySig.Pitch.PitchName);
    }

    // ========== Clef ==========

    [Fact]
    public void ParseClefTreble()
    {
        var source = "clef treble";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var clef = tree.GetNodes<ClefDeclarationSyntax>().First();
        Assert.Equal(SyntaxKind.TrebleKeyword, clef.ClefName.Kind);
    }

    [Fact]
    public void ParseClefBass()
    {
        var source = "clef bass";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var clef = tree.GetNodes<ClefDeclarationSyntax>().First();
        Assert.Equal(SyntaxKind.BassKeyword, clef.ClefName.Kind);
    }

    // ========== Tuplet ==========

    [Fact]
    public void ParseTupletTriplet()
    {
        var tree = MusicSource.Parse("tuplet 3/2 { c d e }");

        Assert.False(tree.HasErrors);
        var tuplet = tree.GetNodes<TupletExpressionSyntax>().First();
        Assert.Equal(3, tuplet.TupletRatio);
        Assert.Equal(2, tuplet.BaseDivision);
        Assert.Equal(3, tuplet.Body.Items.Count());
    }

    [Fact]
    public void ParseTupletQuintuplet()
    {
        var tree = MusicSource.Parse("tuplet 5/4 { c d e f g }");

        Assert.False(tree.HasErrors);
        var tuplet = tree.GetNodes<TupletExpressionSyntax>().First();
        Assert.Equal(5, tuplet.TupletRatio);
        Assert.Equal(4, tuplet.BaseDivision);
    }

    [Fact]
    public void ParseKeyClefTupletCombined()
    {
        // clef/key stay at FILE level — in the part header they would re-anchor the
        // relative octave.
        var tree = MusicSource.Parse("tuplet 3/2 { c d e } c4 d e f", "clef treble\nkey g major");

        Assert.False(tree.HasErrors);
        Assert.Single(tree.GetNodes<ClefDeclarationSyntax>());
        Assert.Single(tree.GetNodes<KeySignatureSyntax>());
        Assert.Single(tree.GetNodes<TupletExpressionSyntax>());
    }

    [Fact]
    public void RoundTripKeySignature()
    {
        var source = "key fis minor";
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void RoundTripTuplet()
    {
        var source = "tuplet 3/2 { c d e }";
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.ToFullString());
    }

    // ========== Grace Notes ==========

    [Fact]
    public void ParseGraceNotes()
    {
        var tree = MusicSource.Parse("grace { c16 d e } c4");

        Assert.False(tree.HasErrors);
        var grace = tree.GetNodes<GraceExpressionSyntax>().First();
        Assert.Equal(SyntaxKind.GraceKeyword, grace.GraceKeyword.Kind);
    }

    [Fact]
    public void ParseAcciaccatura()
    {
        var tree = MusicSource.Parse("acciaccatura { c16 } d4");

        Assert.False(tree.HasErrors);
        var grace = tree.GetNodes<GraceExpressionSyntax>().First();
        Assert.True(grace.IsAcciaccatura);
    }

    [Fact]
    public void ParseAppoggiatura()
    {
        var tree = MusicSource.Parse("appoggiatura { c8 } d4");

        Assert.False(tree.HasErrors);
        var grace = tree.GetNodes<GraceExpressionSyntax>().First();
        Assert.True(grace.IsAppoggiatura);
    }

    [Fact]
    public void RoundTripGrace()
    {
        var source = "grace { c16 d e }";
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.ToFullString());
    }

    // ========== Lyrics ==========

    [Fact]
    public void ParseLyricsBlock()
    {
        var source = "lyrics words { Hap -- py birth -- day }";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var lyrics = tree.GetNodes<LyricsBlockSyntax>().First();
        Assert.NotEmpty(lyrics.Syllables);
    }

    [Fact]
    public void ParseMusicWithLyrics()
    {
        // The notes move into the part; `lyrics words { … }` is still a top-level block.
        var tree = MusicSource.Parse("c d e f g", "lyrics words { do re mi fa sol }");

        Assert.False(tree.HasErrors);
        Assert.Single(tree.GetNodes<LyricsBlockSyntax>());
        Assert.Equal(5, tree.GetNodes<NoteSyntax>().Count());
    }

    // ========== Time Signature and Tempo ==========

    [Fact]
    public void ParseTimeSignature()
    {
        var source = "time 3/4";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var timeSig = tree.GetNodes<TimeSignatureSyntax>().First();
        Assert.Equal(3, timeSig.Beats);
        Assert.Equal(4, timeSig.BeatType);
    }

    [Fact]
    public void ParseTempoDeclaration_Simple()
    {
        var source = "tempo 120";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var tempo = tree.GetNodes<TempoDeclarationSyntax>().First();
        Assert.Equal(120, tempo.Bpm);
    }

    [Fact]
    public void ParseTempoDeclaration_WithBeatUnit()
    {
        var source = "tempo 4 = 120";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var tempo = tree.GetNodes<TempoDeclarationSyntax>().First();
        Assert.Equal(4, tempo.BeatUnit);
        Assert.Equal(120, tempo.Bpm);
    }

    [Fact]
    public void ParseTempoDeclaration_WithMarking()
    {
        var source = "tempo \"Allegro\" 4 = 132";
        var tree = SyntaxTree.Parse(source);

        Assert.False(tree.HasErrors);
        var tempo = tree.GetNodes<TempoDeclarationSyntax>().First();
        Assert.Equal("Allegro", tempo.Marking);
        Assert.Equal(4, tempo.BeatUnit);
        Assert.Equal(132, tempo.Bpm);
    }

    // ========== Pitch Properties ==========

    [Fact]
    public void PitchSyntax_BaseName()
    {
        var source = "cis";
        var tree = SyntaxTree.Parse(source);
        var pitch = tree.GetNodes<PitchSyntax>().First();

        Assert.Equal('c', pitch.BaseName);
        Assert.Equal("is", pitch.Accidental);
        Assert.Equal(1, pitch.AccidentalOffset);
    }

    [Fact]
    public void PitchSyntax_Flat()
    {
        var source = "bes";
        var tree = SyntaxTree.Parse(source);
        var pitch = tree.GetNodes<PitchSyntax>().First();

        Assert.Equal('b', pitch.BaseName);
        Assert.Equal("es", pitch.Accidental);
        Assert.Equal(-1, pitch.AccidentalOffset);
    }

    // LilyPond's Dutch contractions `es`/`as` (E/A flat) and `eses`/`ases` (double flat)
    // are accepted alongside `ees`/`aes`/`eeses`/`aeses` and normalize to the same pitch
    // (scm/lily/define-note-names.scm, nederlands — HANDOFF §2 R12⒟).
    [Theory]
    [InlineData("es", 'e', -1)]
    [InlineData("as", 'a', -1)]
    [InlineData("ees", 'e', -1)]
    [InlineData("aes", 'a', -1)]
    [InlineData("eses", 'e', -2)]
    [InlineData("ases", 'a', -2)]
    [InlineData("eeses", 'e', -2)]
    [InlineData("aeses", 'a', -2)]
    public void PitchSyntax_DutchFlatContractions(string source, char baseName, int offset)
    {
        var tree = MusicSource.Parse(source);
        var pitch = tree.GetNodes<PitchSyntax>().First();

        Assert.Equal(baseName, pitch.BaseName);
        Assert.Equal(offset, pitch.AccidentalOffset);
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    // A bare word where a note is expected reports clearly and, for the classic
    // English-accidental slip, suggests the Dutch spelling instead of assuming a
    // phrase reference.
    [Theory]
    [InlineData("{ c4 eb d4 }", "ees")]
    [InlineData("{ c4 bb d4 }", "bes")]
    [InlineData("{ c4 gflat d4 }", "ges")]
    public void BareWord_EnglishAccidental_SuggestsDutchPitch(string source, string suggested)
    {
        // Semantic validation says it (2026-11-14): only there is it known that no phrase
        // of that name was declared (Session1228LeftoversTests).
        var tree = SyntaxTree.Parse(source);
        var err = SemanticValidation.Run(tree).First(d => d.Code == DiagnosticCodes.BareReferenceRequiresDollar);
        Assert.Contains($"'{suggested}'", err.Message);
    }

    [Fact]
    public void BareWord_UnknownName_IsUndefinedPhrase()
    {
        // A bare identifier in music is a phrase reference (no `$` sigil); an
        // unknown one is reported as an undefined phrase by semantic validation.
        var tree = SyntaxTree.Parse("{ c4 xyz d4 }");
        var diags = tree.Diagnostics.Concat(SemanticValidation.Run(tree)).ToList();
        Assert.Contains(diags, d => d.Code == DiagnosticCodes.UndefinedVariable && d.Message.Contains("xyz"));
    }

    // ========== Metadata Properties ==========

    [Fact]
    public void MetadataDeclaration_StringValue()
    {
        var source = "title \"My Song\"";
        var tree = SyntaxTree.Parse(source);
        var meta = tree.GetNodes<MetadataDeclarationSyntax>().First();

        Assert.Equal("title", meta.Keyword);
        Assert.Equal("My Song", meta.StringValue);
    }

    [Fact]
    public void ParseFormRepeatBlock()
    {
        var source = @"
section A {
    melody { c'4 d e | }
}
form {
    |: A :|
}
";
        var tree = SyntaxTree.Parse(source);
        var root = tree.GetRoot();

        // Find FormDeclarationSyntax
        var structure = root.DescendantNodes().OfType<FormDeclarationSyntax>().FirstOrDefault();
        Assert.NotNull(structure);

        // Find FormRepeatBlockSyntax
        var repeat = root.DescendantNodes().OfType<FormRepeatBlockSyntax>().FirstOrDefault();
        Assert.NotNull(repeat);

        // Check slots - should have |:, A (reference), and :|
        Assert.True(repeat!.SlotCount >= 3, $"Expected at least 3 slots but got {repeat.SlotCount}");
    }

    [Fact]
    public void ParseVoltaWithRange()
    {
        var source = @"
section A { melody { c'4 | } }
section B { melody { d'4 | } }
form {
    |: A [1-3. B] :|*4
}
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void ParseVoltaWithList()
    {
        var source = @"
section A { melody { c'4 | } }
section B { melody { d'4 | } }
form {
    |: A [1,3. B] :|*4
}
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Equal(source, tree.ToFullString());
    }

    /// <summary>
    /// A form repeat's play count is not merely PARSED — it reaches what is built from the tree.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE TWO TESTS ABOVE PASSED FOR MONTHS WHILE THE COUNT WAS UNREACHABLE. They assert
    /// that nothing is a SYNTAX error and that the tree round-trips, and both stayed true when
    /// the count was spelled <c>x4</c>: the lexer glued <c>x4</c> into one identifier, the
    /// parser branch that reads a count never fired, and the token landed in the form's item
    /// list as a section reference nobody declared. Round-trip says "the characters came back",
    /// which is a property of PRESERVATION, not of interpretation — so a second point has to
    /// read the value out of something DOWNSTREAM. This is that point.
    /// </remarks>
    [Fact]
    public void FormRepeatPlayCount_ReachesTheOutput()
    {
        string Ly(string form) => new LilySharp.Core.LilyPond.LilyPondExporter()
            .Export(SyntaxTree.Parse($$"""
                octave absolute
                time 4/4
                part m { clef treble }
                section A { m { c'4 d' e' f' | } }
                form { {{form}} }
                score { staff m }
                """));

        Assert.Contains("\\repeat volta 4 {", Ly("|: A :|*4"));
        // …and the default when it is absent, so the assertion above is the COUNT and not just
        // "a repeat was emitted".
        Assert.Contains("\\repeat volta 2 {", Ly("|: A :|"));
    }

    [Fact]
    public void ParseTremolo()
    {
        var source = @"
section A {
    melody {
        c'4:8 d4:16 e4:32 |
    }
}
form { A }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Equal(source, tree.ToFullString());

        // Verify tremolo is parsed
        var noteNodes = tree.GetRoot().DescendantNodes().OfType<NoteSyntax>().ToList();
        Assert.Equal(3, noteNodes.Count);
        Assert.NotNull(noteNodes[0].Tremolo);
        Assert.Equal(":8", noteNodes[0].Tremolo!.Text);
        Assert.Equal(":16", noteNodes[1].Tremolo!.Text);
        Assert.Equal(":32", noteNodes[2].Tremolo!.Text);
    }

    [Fact]
    public void ParseTremolo_WidePowersOfTwo()
    {
        // LilyPond's tremolo_type accepts any power-of-two duration, not just
        // :8/:16/:32 — e.g. :64 (4 beams) and :128 (5 beams).
        var source = @"
section A {
    melody {
        c'4:64 d4:128 |
    }
}
form { A }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Equal(source, tree.ToFullString());

        var noteNodes = tree.GetRoot().DescendantNodes().OfType<NoteSyntax>().ToList();
        Assert.Equal(2, noteNodes.Count);
        Assert.Equal(":64", noteNodes[0].Tremolo!.Text);
        Assert.Equal(":128", noteNodes[1].Tremolo!.Text);
    }

    [Fact]
    public void ParseTremoloChord()
    {
        var source = @"
section A {
    melody {
        <c' e g>4:16 |
    }
}
form { A }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));

        var chordNodes = tree.GetRoot().DescendantNodes().OfType<ChordSyntax>().ToList();
        Assert.Single(chordNodes);
        Assert.NotNull(chordNodes[0].Tremolo);
        Assert.Equal(":16", chordNodes[0].Tremolo!.Text);
    }

    [Fact]
    public void ParseLyrics()
    {
        var source = @"
section Verse {
    melody { c'4 d4 e4 f4 | g2 g2 | }
    lyrics w { き ら き ら | ひ か | }
}
form { Verse }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Equal(source, tree.ToFullString());
    }

    [Fact]
    public void ParseLyricsWithHyphens()
    {
        var source = @"
section Verse {
    melody { c'4 d4 e4 f4 | g2 g2 | }
    lyrics w { twi- nkle twi- nkle | li- tle | }
}
form { Verse }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
    }

    [Fact]
    public void ParseLyricsWithMelisma()
    {
        var source = @"
section Verse {
    melody { c'4 d4 e4 f4 | g2 g2 | }
    lyrics w { Glo~ ~ ri- a | in ex- | }
}
form { Verse }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
    }

    [Fact]
    public void ParseMultipleVerses()
    {
        var source = @"
section Verse {
    melody { c'4 d4 e4 f4 | g2 g2 | }
    lyrics w { き ら き ら | ひ か | }
    lyrics w2 { ま ば た き | し て | }
}
form { Verse }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
    }

    [Fact]
    public void ParseDollarVariableReference()
    {
        var tree = MusicSource.Parse("theme", "phrase theme { c d e f }");
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        // Wrapped, so the reference is no longer a root slot — search the whole tree.
        var varRef = tree.GetNodes<VariableReferenceSyntax>().Single();
        Assert.NotNull(varRef);
        Assert.Equal(SyntaxKind.VariableReference, varRef.Kind);
        // $name is the blessed form — it must not trip the bare-reference error.
        Assert.Empty(tree.Diagnostics.Where(d => d.Code == DiagnosticCodes.BareReferenceRequiresDollar));
    }

    [Fact]
    public void ParseDollarPhraseReferenceInSection()
    {
        var source = @"time 4/4
part melody
phrase intro { c'4 d e f | }
section Main {
  melody { intro }
}
form { Main }
";
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.Empty(tree.Diagnostics.Where(d => d.Code == DiagnosticCodes.BareReferenceRequiresDollar));
    }

    [Fact]
    public void BareName_ReferencesPhrase_NoDollarNeeded()
    {
        // A phrase is referenced by BARE name now: 'melody { intro }' resolves the
        // `intro` phrase — no `$` sigil, no error.
        var source = @"time 4/4
part melody
phrase intro { c'4 d e f | }
section Main {
  melody { intro }
}
form { Main }
";
        var tree = SyntaxTree.Parse(source);
        var diags = tree.Diagnostics.Concat(SemanticValidation.Run(tree)).ToList();
        Assert.DoesNotContain(diags, d => d.Code == DiagnosticCodes.BareReferenceRequiresDollar);
        Assert.DoesNotContain(diags, d => d.Code == DiagnosticCodes.UndefinedVariable);
        Assert.Contains(tree.GetNodes<VariableReferenceSyntax>(), r => r.Name.Text == "intro");
    }

    [Theory]
    [InlineData("intro", 0)]
    [InlineData("intro'", 1)]
    [InlineData("intro''", 2)]
    [InlineData("intro,", -1)]
    [InlineData("intro,,", -2)]
    [InlineData("intro", 0)]
    [InlineData("intro'", 1)]
    [InlineData("intro,,", -2)]
    public void PhraseReference_OctaveMarks_CountAsOffset(string reference, int expected)
    {
        // A phrase reference carries the SAME trailing octave marks as a pitch —
        // intro' lands the movable phrase an octave up, intro,, two octaves down.
        // The name stays intact; the marks contribute only to OctaveOffset.
        var tree = MusicSource.Parse(reference, "phrase intro { c4 d e f | }");
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        var varRef = tree.GetNodes<VariableReferenceSyntax>().Single();
        Assert.Equal("intro", varRef.Name.Text);
        Assert.Equal(expected, varRef.OctaveOffset);
    }

    [Theory]
    [InlineData("intro'")]
    [InlineData("intro,,")]
    [InlineData("intro'")]
    public void PhraseReference_OctaveMarks_RoundTrip(string reference)
    {
        // Marks live on the green node's tokens, so ToFullString reproduces the
        // source byte-for-byte (the click-jump offsets stay exact).
        var source = $"phrase intro {{ c4 d e f | }}\n{{ {reference} }}";
        var tree = SyntaxTree.Parse(source);
        Assert.Equal(source, tree.Root.ToFullString());
    }

    // --- Naive grand-staff mistake: clef name used like a staff block ---

    [Fact]
    public void ClefNameAsStaff_NaiveGrandStaffAttempt_Warns()
    {
        // The dogfood mistake: `treble { … } bass { … }` treated as staves. The
        // clef keywords aren't top-level items and were silently skipped; warn.
        var tree = SyntaxTree.Parse("treble { c'1 }\nbass { c1 }");
        Assert.Contains(tree.Diagnostics, d => d.Code == DiagnosticCodes.ClefNameAsStaff);
    }

    [Fact]
    public void ClefNameAsStaff_CorrectGrandStaff_DoesNotWarn()
    {
        var tree = SyntaxTree.Parse(
            "part upper { clef treble }\npart lower { clef bass }\n" +
            "section Main { upper { c''1 } lower { c'1 } }\nform { Main }\n" +
            "score x { grandStaff { staff upper staff lower } }");
        Assert.DoesNotContain(tree.Diagnostics, d => d.Code == DiagnosticCodes.ClefNameAsStaff);
    }

    [Fact]
    public void ClefNameAsStaff_ClefDeclaration_DoesNotWarn()
    {
        // `clef treble` (with the clef keyword) is the real clef form — never flagged.
        var tree = SyntaxTree.Parse("part p { clef treble }\nsection M { p { c'1 } }\nform { M }");
        Assert.DoesNotContain(tree.Diagnostics, d => d.Code == DiagnosticCodes.ClefNameAsStaff);
    }

    [Fact]
    public void ClefNameAsStaff_SingleStaffMusic_DoesNotWarn()
    {
        var tree = SyntaxTree.Parse("{ c d e f }");
        Assert.DoesNotContain(tree.Diagnostics, d => d.Code == DiagnosticCodes.ClefNameAsStaff);
    }

    [Fact]
    public void ClefNameAsStaff_NoFixtureOrSampleTripsIt()
    {
        // No shipped .lys legitimately writes a bare clef name before a block, so
        // the warning must never fire on the fixtures or the samples playground.
        var offenders = new System.Collections.Generic.List<string>();
        foreach (var dir in EnumerateLysRoots())
            foreach (var file in System.IO.Directory.EnumerateFiles(dir, "*.lys", System.IO.SearchOption.AllDirectories))
            {
                var tree = SyntaxTree.Parse(System.IO.File.ReadAllText(file));
                if (tree.Diagnostics.Any(d => d.Code == DiagnosticCodes.ClefNameAsStaff))
                    offenders.Add(System.IO.Path.GetFileName(file));
            }
        Assert.True(offenders.Count == 0, "ClefNameAsStaff fired on: " + string.Join(", ", offenders));
    }

    private static System.Collections.Generic.IEnumerable<string> EnumerateLysRoots()
    {
        var dir = System.AppContext.BaseDirectory;
        while (dir != null)
        {
            var roots = new System.Collections.Generic.List<string>();
            var samples = System.IO.Path.Combine(dir, "samples");
            if (System.IO.Directory.Exists(samples)) roots.Add(samples);
            var fixtures = System.IO.Path.Combine(dir, "LilySharp.Tests", "Fixtures");
            if (System.IO.Directory.Exists(fixtures)) roots.Add(fixtures);
            if (roots.Count > 0) return roots;
            dir = System.IO.Path.GetDirectoryName(dir);
        }
        return System.Array.Empty<string>();
    }
}
