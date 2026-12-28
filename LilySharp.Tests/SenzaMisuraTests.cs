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

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LilySharp.Core.LilyPond;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>time none</c> — senza misura — is engraved (owner's decision 2026-09-08, HANDOFF §3).
/// LilyPond's <c>\cadenzaOn</c> is <c>\set Timing.timing = ##f</c> (ly/property-init.ly:283),
/// and <c>timing</c> is "keep administration of measure length, position, bar number, etc.?"
/// (scm/define-context-properties.scm:805-806). So from <c>time none</c> to the next metered
/// <c>time</c>: no automatic measure boundary, no meter drawn, no automatic beam, no
/// measure-length check, and the bar number stands still. Until session 353 the page read
/// the keyword and kept filling 4/4 bars under it (the fixture had 7 bars; the twin has 5).
/// <para>
/// The LilyPond numbers are 2.26.0's on the twin (scratch/p354/lp/pair.ps1 on the fixture,
/// 2026-09-08): bar lines at 20.357 / 48.501 / 73.533 on the first line and 14.645 / 22.795 on
/// the second (five drawn, the cadenza's two being the written <c>\bar "|"</c>), a second-line
/// BarNumber of 2, one TimeSignature grob per <c>\time</c> event (the returning 4/4 prints),
/// and no Beam grob under the cadenza where the same eighths in 4/4 make two
/// (senza-fixed.ly against senza-control.ly, the positive control).
/// </para>
/// </summary>
[Trait("Category", "Unit")]
public class SenzaMisuraTests
{
    /// <summary>test/senza-misura, headers aside.</summary>
    private const string Fixture = """
        time 4/4
        key c major
        part melody { clef treble }
        section Main {
          melody {
            c''4 d e f |
            time none g8 a b c d c b a g4 f e2 |
            d4 e f g a g f e | break
            time 4/4 c1 |
            d1 |
          }
        }
        form { Main }
        score senzaMisura { staff melody }
        """;

    [Fact]
    public void AnUnmeteredSpan_ClosesItsBarsOnlyAtWrittenBarlines()
    {
        var measures = Collect(Fixture).Voice.Measures;

        // 4/4 | cadenza | cadenza | 4/4 | 4/4 — the two cadenza bars are the written `|`;
        // the engine used to auto-fill 4/4 under the keyword and make seven.
        Assert.Equal(5, measures.Length);
        Assert.False(measures[0].Unmetered);
        Assert.True(measures[1].Unmetered);
        Assert.True(measures[2].Unmetered);
        Assert.False(measures[3].Unmetered);
        Assert.False(measures[4].Unmetered);

        // Eleven sounding items in the first cadenza bar — a 4/4 clock would have closed
        // it after the eighth eighth.
        Assert.Equal(11, measures[1].Items.Count(i => i is NoteItem));
        Assert.Equal(8, measures[2].Items.Count(i => i is NoteItem));
    }

    [Fact]
    public void TheChangeToNone_IsAGrobWithNoInkAndNoWidth_AndTheReturnPrints()
    {
        var measures = Collect(Fixture).Voice.Measures;

        // \cadenzaOn is a property set, not a TimeSignature grob: the change item carries
        // the flag and is BLANKED (no ink, no column width — TimeSignatureChangeItem.Blanked).
        var none = Assert.Single(measures[1].Items.OfType<TimeSignatureChangeItem>());
        Assert.True(none.NewTime.SenzaMisura);
        Assert.True(none.Blanked);

        // The returning `time 4/4` prints, as every \time event does in LilyPond 2.26.0
        // (senza-reprint.ly: `\time 4/4 … \time 4/4` makes two grobs).
        var back = Assert.Single(measures[3].Items.OfType<TimeSignatureChangeItem>());
        Assert.False(back.NewTime.SenzaMisura);
        Assert.False(back.Blanked);
        Assert.Equal(new TimeSignature(4, 4), back.NewTime);
    }

    [Fact]
    public void TheBarNumber_StandsStillAcrossTheUnmeteredBars()
    {
        var measures = Collect(Fixture).Voice.Measures;

        // LilyPond: currentBarNumber is frozen with timing, so the cadenza's bars and the
        // bar after them are all "2" and the one after that is 3.
        Assert.Equal(new[] { 1, 2, 2, 2, 3 }, BarNumberEngraver.NumberMeasures(measures, 0));

        // …and on the page: the second system opens with bar 4 (index 3) and is numbered 2,
        // where the index alone would have said 4. LilyPond's PROBEBN on the twin: (2).
        var svg = Render(Fixture);
        var numbers = Regex.Matches(svg, "<text[^>]*font-weight=\"bold\"[^>]*>(\\d+)</text>")
            .Select(m => m.Groups[1].Value).ToList();
        Assert.Contains("2", numbers);
        Assert.DoesNotContain("4", numbers);
    }

    [Fact]
    public void TheUnmeteredBars_MakeNoAutomaticBeam_AndKeepAWrittenOne()
    {
        // Eight eighths under time none: no Beam grob in LilyPond (measured), none here.
        var score = Collect(Fixture);
        var groups = new BeamDetector().DetectBeamGroups(score);
        Assert.DoesNotContain(groups, g => g.MeasureIndex == 1);

        // Positive control — the same eighths in 4/4 beam (LilyPond: two Beam grobs).
        const string metered = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c''4 d e f | g8 a b c d c b a | g4 f e2 | } }
            form { Main }
            score { staff melody }
            """;
        var control = new BeamDetector().DetectBeamGroups(Collect(metered));
        Assert.Equal(2, control.Count(g => g.MeasureIndex == 1));

        // A beam the author writes survives: only the AUTOMATIC ones stop.
        const string manual = """
            time none
            part melody { clef treble }
            section Main { melody { g'8[ a' b' c''] d''4 e''8 f'' | } }
            form { Main }
            score { staff melody }
            """;
        var written = new BeamDetector().DetectBeamGroups(Collect(manual));
        var one = Assert.Single(written);
        Assert.Equal(4, one.Members.Length);
    }

    [Fact]
    public void TimeNone_AtTheTop_IsUnmeteredFromTheFirstNote()
    {
        const string source = """
            time none
            part melody { clef treble }
            section Main { melody { c'4 d e f g a b c' | d'1 e' f' | } }
            form { Main }
            score { staff melody }
            """;
        var score = Collect(source);
        Assert.True(score.TimeSignature.SenzaMisura);
        Assert.Equal(2, score.Voice.Measures.Length);
        Assert.All(score.Voice.Measures, m => Assert.True(m.Unmetered));
        Assert.Equal(8, score.Voice.Measures[0].Items.Count(i => i is NoteItem));
        // The whole piece is one bar number: LayoutReport spells the meter `none`.
        Assert.Contains("time none  |  1 system, 2 bars", LayoutReport.Generate(TestPaper.ParseAtIndentZero(source)));
    }

    [Fact]
    public void ASectionHeader_TimeNone_IsTheSectionsMeter_AndTheNextSectionRevertsToTheScores()
    {
        const string source = """
            time 4/4
            part melody { clef treble }
            section A { time none  melody { c''4 d e f g | a b c' | } }
            section B { melody { c''4 d e f | g a b c' | } }
            form { A B }
            score { staff melody }
            """;
        var score = Collect(source);
        var measures = score.Voice.Measures;
        Assert.Equal(4, measures.Length);
        Assert.True(measures[0].Unmetered);
        Assert.True(measures[1].Unmetered);
        Assert.False(measures[2].Unmetered);
        Assert.False(measures[3].Unmetered);

        // A opens the piece, so its header time IS the opening meter — as a leading
        // `time none` in the music is (the test above) — not a change at its head
        // (2026-09-26: a change item there drew the opening meter twice for a metered
        // header). B states no time, so the boundary reverts to the score's 4/4 — and
        // DRAWS it, because `none` and 4/4 differ.
        Assert.True(score.TimeSignature.SenzaMisura);
        Assert.DoesNotContain(measures[0].Items, i => i is TimeSignatureChangeItem);
        var bHead = Assert.Single(measures[2].Items.OfType<TimeSignatureChangeItem>());
        Assert.False(bHead.NewTime.SenzaMisura);
        Assert.Equal(new[] { 1, 1, 1, 2 }, BarNumberEngraver.NumberMeasures(measures, 0));
    }

    [Fact]
    public void ThePage_DrawsTheWrittenBars_AndBreaksWhereTold()
    {
        // Five bar lines, as LilyPond draws on the twin (three on the first line, two on
        // the second); the line breaks after the cadenza's second written bar.
        var svg = Render(Fixture);
        var bars = Regex.Matches(svg, "<rect x=\"([0-9.-]+)\" y=\"([0-9.-]+)\" width=\"([0-9.-]+)\" height=\"([0-9.-]+)\"")
            .Select(m => (W: double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture),
                          H: double.Parse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture)))
            .Count(r => r.W < 0.5 && r.H > 3);
        Assert.Equal(5, bars);

        var report = LayoutReport.Generate(TestPaper.ParseAtIndentZero(Fixture));
        // The bars are named by the numbers the page prints (2026-11-14): a bar under 	ime none is
        // not counted, so the cadenza's two bars and the 4/4 bar after them are all bar 2 — the
        // number LilyPond prints at the second line's head.
        Assert.Contains("time 4/4 -> none (bar 2) -> 4/4 (bar 2)  |  2 systems, 5 bars", report);
        Assert.Contains("system 1: bars 1-2", report);
        Assert.Contains("system 2: bars 2-3", report);
    }

    /// <summary>
    /// Ragged-right on both sides, the bar lines land where LilyPond's do: 20.357 / 48.501 /
    /// 73.533 on the cadenza's line and 14.645 / 22.795 on the next (scratch/p354/lp/pair.ps1
    /// on senza-ragged.lys, 2026-09-08: Lily# 20.36 / 48.50 / 73.53 and 14.65 / 22.80). A
    /// cadenza bar is spaced by its notes alone, and the two engines agree on that.
    /// </summary>
    [Fact]
    public void TheCadenzaBars_AreAsWideAsLilyPonds()
    {
        var svg = Render("paper { raggedRight }\n" + Fixture);
        var rows = Regex.Matches(svg, "<rect x=\"([0-9.-]+)\" y=\"([0-9.-]+)\" width=\"([0-9.-]+)\" height=\"([0-9.-]+)\"")
            .Select(m => (X: double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                          Y: double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
                          W: double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture),
                          H: double.Parse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture)))
            .Where(r => r.W < 0.5 && r.H > 3)
            .GroupBy(r => System.Math.Round(r.Y, 1))
            .Select(g => g.Select(r => r.X).Distinct().OrderBy(x => x).ToList())
            .ToList();
        var first = Assert.Single(rows, r => r.Count == 3);
        var second = Assert.Single(rows, r => r.Count == 2);
        Assert.InRange(first[0], 20.357 - 0.05, 20.357 + 0.05);
        Assert.InRange(first[1], 48.501 - 0.05, 48.501 + 0.05);
        Assert.InRange(first[2], 73.533 - 0.05, 73.533 + 0.05);
        Assert.InRange(second[0], 14.645 - 0.05, 14.645 + 0.05);
        Assert.InRange(second[1], 22.795 - 0.05, 22.795 + 0.05);
    }

    [Fact]
    public void TheTwin_WritesCadenzaOnAndOff_AndAWrittenBarAsTheGlyph()
    {
        string ly = new LilyPondExporter().Export(TestPaper.ParseAtIndentZero(Fixture));
        Assert.Contains("\\cadenzaOn g8 a b c d c b a g4 f e2 \\bar \"|\"", ly);
        Assert.Contains("f e \\bar \"|\"", ly);
        Assert.Contains("\\cadenzaOff \\time 4/4 c1 |", ly);
        // The metered bars keep the bare bar check.
        // C5 from the twin's `\relative c` (owner's decision 2026-10-28) is c''.
        Assert.Contains("c''4 d e f |", ly);
    }

    /// <summary>A section whose HEADER writes <c>time none</c> is a cadenza in the twin too: no
    /// <c>\partial</c> before its bars. Until session 1364 each was taken for a bar its <c>|</c>
    /// closes short of the meter before it, and LilyPond 2.26.0 carried the displaced position on
    /// past <c>\cadenzaOff</c> — every bar after it a beat off (Lab sessions/p1362/eval5 piano r-09).</summary>
    [Fact]
    public void TheTwin_OfASectionHeadersTimeNone_WritesNoPartial()
    {
        string ly = new LilyPondExporter().Export(SyntaxTree.Parse(
            "octave absolute\npart rh { instrument piano-right }\n"
            + "section Cad {\n  time none\n  rh { c''4 d'' e'' | f''4 g'' a'' | }\n}\n"
            + "section B {\n  time 4/4\n  rh { c''1 | d''1 | }\n}\nform { ~Cad ~B }\nscore { staff rh }\n"));
        Assert.Contains("\\cadenzaOn c''4 d'' e'' \\bar \"|\"", ly);
        Assert.Contains("  f''4 g'' a'' \\bar \"|\"", ly);
        Assert.DoesNotContain("\\partial", ly);
    }

    [Fact]
    public void TheMeasureValidator_IsSilentUnderTimeNone()
    {
        var tree = TestPaper.ParseAtIndentZero(Fixture);
        Assert.False(tree.HasErrors);
        var validator = new MeasureValidator();
        validator.Validate(tree);
        Assert.DoesNotContain(validator.Diagnostics, d => d.Code is "LYS2001" or "LYS2002");
    }

    /// <summary>
    /// A document-level <c>time none</c> ends at the next document-level metered <c>time</c> —
    /// for the bar check too. Until 2026-10-02 the validator never cleared its senza flag on
    /// that arm, so one top-level <c>time none</c> left the whole document unchecked while the
    /// page and every exporter were metered again (p751, owner's decision).
    /// </summary>
    [Fact]
    public void TheMeasureValidator_ChecksAgain_AfterATopLevelMeteredTime()
    {
        const string source = """
            time none
            part free { clef treble }
            section Free { free { c''1 c'2 | } }
            time 4/4
            part strict { clef treble }
            section Strict { strict { c''4 d e f | c'4 d e | } }
            form { Free Strict }
            score { staff free  staff strict }
            """;
        var tree = TestPaper.ParseAtIndentZero(source);
        Assert.False(tree.HasErrors);
        var validator = new MeasureValidator();
        validator.Validate(tree);
        // The unmetered bar (a whole and a half) is not measured; the second bar of the
        // metered section, three quarters under 4/4, is.
        Assert.DoesNotContain(validator.Diagnostics, d => d.Code == DiagnosticCodes.MeasureOverflow);
        var incomplete = Assert.Single(validator.Diagnostics, d => d.Code == DiagnosticCodes.MeasureIncomplete);
        Assert.Contains("4/4", incomplete.Message);
    }

    /// <summary>
    /// The MIDI conductor track writes no time-signature event for <c>time none</c> and keeps
    /// the last meter: LilyPond's \cadenzaOn sets Timing.timing, not timeSignature, and the
    /// performer emits only on a \time event or a changed fraction
    /// (lily/time-signature-performer.cc, Time_signature_performer::process_music). Before
    /// session 353 the 4/4 the syntax falls back to was written, flipping a DAW's grid.
    /// </summary>
    [Fact]
    public void TheMidi_WritesNoMeterForTimeNone_AndKeepsTheLastOne()
    {
        const string source = """
            time 3/4
            part melody { clef treble }
            section A { melody { c'4 d e | time none f8 g a b c' d' e' f' g'4 | time 3/4 a2. | } }
            section B { time none  melody { c'4 d e f g | } }
            form { A B }
            score { staff melody }
            """;
        var midi = new LilySharp.Core.Midi.MidiExporter().Export(TestPaper.ParseAtIndentZero(source));
        var meters = midi.Tracks[0].TimeSignatures;
        Assert.DoesNotContain(meters, ts => ts.Numerator == 4 && ts.Denominator == 4);
        Assert.All(meters, ts => Assert.Equal((3, 4), (ts.Numerator, ts.Denominator)));
    }

    /// <summary>
    /// A top-level <c>time none</c> is the home the sections open in, for the MIDI as for the
    /// page: every note of a bar plays, however many beats it holds, and the next bar starts where
    /// it ends. Until session 1446 the MIDI read only the home's pair (4/4 for none), so a bar of
    /// six quarters lost its last two with no warning while the page drew them (Hatsuzuri's report
    /// 2026-12-28); a five-beat bar lost its fifth. A section header's or the music's own
    /// <c>time none</c> already played whole.
    /// </summary>
    [Theory]
    [InlineData("e'4 g' a' c'' e'' f'' |", new[] { 64, 67, 69, 72, 76, 77 }, new[] { 0, 1, 2, 3, 4, 5 })]
    [InlineData("e'4 g' | a' c'' e'' f'' g'' | c'2 |", new[] { 64, 67, 69, 72, 76, 77, 79, 60 }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 })]
    [InlineData("e'4 e' e' e' e' e' | c'4 | d'4 |", new[] { 64, 64, 64, 64, 64, 64, 60, 62 }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 })]
    public void ATopLevelTimeNone_PlaysEveryNoteOfABar_AndTheNextBarFollowsAtOnce(string music, int[] pitches, int[] quarters)
    {
        string source = $$"""
            time none
            octave absolute
            part m { clef treble }
            section A { m { {{music}} } }
            form { A }
            score { staff m }
            """;
        var midi = new LilySharp.Core.Midi.MidiExporter().Export(TestPaper.ParseAtIndentZero(source));
        var notes = midi.Tracks.SelectMany(t => t.Notes).OrderBy(n => n.StartTick).ToList();
        Assert.Equal(pitches, notes.Select(n => n.Pitch).ToArray());
        Assert.Equal(quarters, notes.Select(n => n.StartTick / midi.TicksPerQuarterNote).ToArray());
    }

    [Fact]
    public void APlaceholderGap_UnderTimeNone_HoldsItsSlot_AndRenders()
    {
        const string source = """
            time none
            part melody { clef treble }
            section Main { melody { c''4 d | | e'4 f' | } }
            form { Main }
            score { staff melody }
            """;
        var measures = Collect(source).Voice.Measures;
        Assert.Equal(3, measures.Length);
        Assert.True(measures[1].IsEmptyPlaceholder);
        Assert.True(measures[1].Unmetered);
        Assert.NotEmpty(Render(source));
    }

    // ---- the frozen clock (session 358) ----------------------------------------------
    // LilyPond's \cadenzaOn freezes measurePosition at the reading it had; the auto-beam
    // check asks that reading at every stem (auto-beam-engraver.cc consider_end reads
    // measure_position_at_start_of_timestep_). Measured on 2.26.0, scratch/p359/lp/pair.ps1.

    private const string MidBarEighths = """
        time 4/4
        part melody { clef treble }
        section Main { melody { c''8 d time none e8 f g a b c d e f4 g | time 4/4 c1 | } }
        form { Main }
        score { staff melody }
        """;

    private const string MidBarQuarters = """
        time 4/4
        part melody { clef treble }
        section Main { melody { c''4 d time none e8 f g a b c d e f4 g | time 4/4 c1 | } }
        form { Main }
        score { staff melody }
        """;

    /// <summary>
    /// midbar-8th.ly: ONE Beam grob from the c'8 at 8.585 to the e at 31.253 — the two
    /// eighths before <c>time none</c> and the eight after it. The clock froze at 1/4, and 1/4
    /// ends no eighth beam in 4/4, so the beam building at the c'8 never ends until the f4.
    /// midbar-4th (session 353's probe-midbar.ly): frozen at 1/2 — a beam end — no Beam grob.
    /// </summary>
    [Fact]
    public void ABeamAlreadyBuilding_WhenTimeNoneArrivesMidBar_RunsOn()
    {
        var groups = new BeamDetector().DetectBeamGroups(Collect(MidBarEighths));
        var one = Assert.Single(groups);
        Assert.Equal(0, one.MeasureIndex);
        Assert.Equal(10, one.Members.Length);

        Assert.Empty(new BeamDetector().DetectBeamGroups(Collect(MidBarQuarters)));
    }

    /// <summary>
    /// midbar-8th-2bars.ly: the frozen 1/4 carries across the cadenza's written <c>|</c>
    /// (LilyPond's <c>\bar "|"</c> starts no measure), so the next unmetered bar's eighths beam
    /// as one too — Beam grobs 8.585–16.228 (c'8 d e f) and 23.325–30.967 (a8 b c d).
    /// midbar-4th-2bars.ly, frozen at 1/2: neither bar has a Beam grob.
    /// </summary>
    [Fact]
    public void TheFrozenPosition_CarriesAcrossTheCadenzasWrittenBar()
    {
        const string source = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c''8 d time none e8 f g4 | a8 b c d e4 | time 4/4 c1 | } }
            form { Main }
            score { staff melody }
            """;
        var score = Collect(source);
        Assert.Equal(new Fraction(1, 4), score.Voice.Measures[0].UnmeteredPosition);
        Assert.Equal(new Fraction(1, 4), score.Voice.Measures[1].UnmeteredPosition);
        Assert.Equal(Fraction.Zero, score.Voice.Measures[2].UnmeteredPosition);

        var groups = new BeamDetector().DetectBeamGroups(score).OrderBy(g => g.MeasureIndex).ToList();
        Assert.Equal(2, groups.Count);
        Assert.Equal(0, groups[0].MeasureIndex);
        Assert.Equal(4, groups[0].Members.Length);
        Assert.Equal(1, groups[1].MeasureIndex);
        Assert.Equal(4, groups[1].Members.Length);

        const string control = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c''4 d time none e8 f g4 | a8 b c d e4 | time 4/4 c1 | } }
            form { Main }
            score { staff melody }
            """;
        Assert.Empty(new BeamDetector().DetectBeamGroups(Collect(control)));
    }

    /// <summary>
    /// midbar-8th.ly against midbar-8th-fix.ly: without the <c>\partial</c> LilyPond warns
    /// "mid-measure time signature without \partial" and "bar check failed at: 1/4" and draws
    /// an automatic bar line inside the <c>c1</c> (bars 40.893 / 50.795); with
    /// <c>\partial 1</c> after <c>\time 4/4</c>, no warning and bars 40.893 / 52.295. A 3/4
    /// return takes <c>\partial 2.</c> (midbar-8th-34-fixA.ly, no warning either). A cadenza
    /// opened at a bar line needs nothing (the fixture's <c>\cadenzaOff \time 4/4 c1 |</c>).
    /// </summary>
    [Fact]
    public void TheTwin_ReturnsFromAMidBarCadenza_WithAPartialOfTheWholeBar()
    {
        Assert.Contains("\\cadenzaOff \\time 4/4 \\partial 1 c1 |",
            new LilyPondExporter().Export(TestPaper.ParseAtIndentZero(MidBarEighths)));

        const string threeFour = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c''8 d time none e8 f g a b c d e f4 g | time 3/4 c2. | d2. | } }
            form { Main }
            score { staff melody }
            """;
        Assert.Contains("\\cadenzaOff \\time 3/4 \\partial 2. c2. |",
            new LilyPondExporter().Export(TestPaper.ParseAtIndentZero(threeFour)));

        string atBar = new LilyPondExporter().Export(TestPaper.ParseAtIndentZero(Fixture));
        Assert.Contains("\\cadenzaOff \\time 4/4 c1 |", atBar);
        Assert.DoesNotContain("\\partial", atBar);
    }

    /// <summary>
    /// partial-senza.ly: LilyPond's <c>\partial 4</c> under <c>\cadenzaOn</c> moves its frozen
    /// measurePosition to 3/4, so the bar after the cadenza fails its bar check at 3/4 and an
    /// automatic bar line lands inside the <c>a'1</c>. The page's clock stands still, so the
    /// pickup shortens nothing: it is reported (LYS2015) and the twin leaves it out.
    /// </summary>
    [Fact]
    public void APartialUnderTimeNone_IsReported_AndNotExported()
    {
        const string source = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c'4 d e f | time none g8 a b partial 4 c'4 | d'4 e' f' g' | time 4/4 a'1 | } }
            form { Main }
            score { staff melody }
            """;
        var tree = TestPaper.ParseAtIndentZero(source);
        Assert.False(tree.HasErrors);
        var validator = new MeasureValidator();
        validator.Validate(tree);
        var warning = Assert.Single(validator.Diagnostics, d => d.Code == DiagnosticCodes.PartialUnderTimeNone);
        Assert.Contains("time none", warning.Message);
        // …and no fill diagnostic rides on it: the unmetered bars are not measured.
        Assert.DoesNotContain(validator.Diagnostics, d => d.Code is "LYS2001" or "LYS2002");

        var exporter = new LilyPondExporter();
        string ly = exporter.Export(tree);
        Assert.DoesNotContain("\\partial", ly);
        Assert.Contains(exporter.Warnings, w => w.Contains("'partial' inside 'time none'"));

        // Metered again: the same pickup is read (positive control — no LYS2015).
        const string metered = """
            time 4/4
            part melody { clef treble }
            section Main { melody { c''4 d e f | partial 4 c'4 | d'4 e' f' g | } }
            form { Main }
            score { staff melody }
            """;
        var v2 = new MeasureValidator();
        v2.Validate(TestPaper.ParseAtIndentZero(metered));
        Assert.DoesNotContain(v2.Diagnostics, d => d.Code == DiagnosticCodes.PartialUnderTimeNone);
        Assert.Contains("\\partial 4", new LilyPondExporter().Export(TestPaper.ParseAtIndentZero(metered)));
    }

    private static Score Collect(string source)
    {
        var tree = TestPaper.ParseAtIndentZero(source);
        Assert.False(tree.HasErrors, string.Join(" | ", tree.Diagnostics.Select(d => d.Message)));
        var spec = RenderSpecParser.FindFirst(tree);
        string? voiceName = spec is { Items.Length: 1 } && spec.Items[0] is SingleStaffSpec single
            ? single.Staff.VoiceName
            : null;
        return new MeasureCollector { ScoreTranspose = spec?.ScoreTranspose }
            .Collect(tree, voiceName, spec?.Form);
    }

    private static string Render(string source)
    {
        var tree = TestPaper.ParseAtIndentZero(source);
        Assert.False(tree.HasErrors, string.Join(" | ", tree.Diagnostics.Select(d => d.Message)));
        return SvgGenerator.Generate(tree, new SvgRenderOptions { EmbedFont = false });
    }
}
