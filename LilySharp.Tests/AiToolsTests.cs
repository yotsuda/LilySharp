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

using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Lily#'s tools for a language model, one definition for every host (<see cref="AiTools"/>,
/// docs/ai-tools-design.md): Copilot's chat through the language server, other LLMs through <c>lysc mcp</c>.
/// </summary>
public class AiToolsTests
{
    private const string Song = """
        octave relative
        part gtr { instrument guitar }
        section A { gtr { c'4 e g c | f, a c f | g, b d g | c,1 | } }
        score { A }
        """;

    /// <summary>An absolute path on any machine: under C:\ on Windows, under / elsewhere (the CI runs on ubuntu).</summary>
    private static string P(params string[] parts) => Path.Combine([OperatingSystem.IsWindows() ? @"C:\" : "/", .. parts]);

    private static string J(object input) => System.Text.Json.JsonSerializer.Serialize(input);

    private static string Call(string tool, string input, AiScore? score = null, bool hasEditor = true, AiSession? session = null, string[]? open = null) =>
        AiTools.Invoke(new AiCall { Tool = tool, Input = input, Score = score, HasEditor = hasEditor, Session = session ?? new(), OpenScores = open ?? [] }).Text;

    [Fact]
    public void ReadChords_names_the_score_and_where_it_stands_and_reads_it_in_absolute_octaves()
    {
        string said = Call("readChords", """{"parts":["gtr",""]}""", new AiScore(P("music", "Song.lys"), Song));
        // The chords it lists as a part writes them are in the absolute octaves the score is read in.
        Assert.Equal("Song.lys, as it stands in the editor. "
            + Core.Harmony.ChordHarmonizer.DescribeProgression(AiTools.AbsoluteForAi(Song), null, ["gtr"]), said);
    }

    [Fact]
    public void A_score_is_read_in_absolute_octaves_unless_it_is_empty()
    {
        Assert.Contains("octave absolute", AiTools.AbsoluteForAi(Song));
        const string empty = "// Composed\noctave absolute\npitch concert\n";
        Assert.True(AiTools.IsEmptyScore(empty));
        Assert.Equal(empty, AiTools.AbsoluteForAi(empty));
        Assert.False(AiTools.IsEmptyScore(Song));
    }

    [Fact]
    public void A_tool_that_finds_no_score_says_what_to_give_as_its_host_can()
    {
        Assert.Equal($"No chords read: no score {P("x.lys")} is open in the editor or on the disk.",
            Call("readChords", J(new { file = P("x.lys") })));
        Assert.Equal($"No chords read: no score {P("x.lys")} is on the disk.",
            Call("readChords", J(new { file = P("x.lys") }), hasEditor: false));
        Assert.Equal("Nothing reviewed: no score is open in the editor. Give `file` (the .lys file's absolute path).",
            Call("reviewScore", "{}"));
        Assert.Equal("Nothing reviewed: give `file` (the .lys file's absolute path).",
            Call("reviewScore", "{}", hasEditor: false));
    }

    // Owner's proposal 2026-10-30 (docs/review-tool-design.md §3): the report, how to read it in front.
    [Fact]
    public void ReviewScore_puts_how_to_read_its_report_in_front()
    {
        string said = Call("reviewScore", """{"audience":"advanced"}""", new AiScore(P("music", "Song.lys"), Song), hasEditor: false);
        Assert.StartsWith(AiTools.ReviewReading + "\n\nThe report on Song.lys, as saved:\n", said);
        Assert.Contains("\"advanced\"", said);
        Assert.Contains("Start with what works (`strengths`)", AiTools.ReviewReading);
        // …spoken to the reader the report names, not to a beginner whatever it says (evaluation 5's D4).
        Assert.Contains("Speak to the reader the report names (`audience`)", AiTools.ReviewReading);
        Assert.DoesNotContain("may be a beginner", AiTools.ReviewReading);
        Assert.Contains("at most five points, mistakes first", AiTools.ReviewReading);
        Assert.Contains("Check `fine_when` against the piece", AiTools.ReviewReading);
        Assert.Contains("Do not change the score", AiTools.ReviewReading);
        Assert.Contains("If `compiles` is false", AiTools.ReviewReading);
    }

    [Fact]
    public void ChordVoicings_asks_for_a_chord_and_answers_one_or_a_progression()
    {
        Assert.Equal("Nothing found: give `chord`, a chord symbol (Cm7, G7/B …), or `chords`, the symbols of a progression.",
            Call("chordVoicings", """{"chord":"  "}"""));
        Assert.Equal(Core.Editing.ChordVoicingFinder.Describe("G7", "guitar", null, null, 3),
            Call("chordVoicings", """{"chord":"G7","count":3.7}"""));
        Assert.Equal(Core.Editing.ChordVoicingFinder.DescribeProgression(["C", "Am", "F", "G"], "guitar", null, null, onStrings: "1-4"),
            Call("chordVoicings", """{"chords":["C","Am","","F","G"],"strings":"1-4"}"""));
    }

    // Owner's request 2026-10-29: the chat's agent read the disk, where an unsaved score is not — the score is
    // read as the host holds it, in absolute octaves, and what Lily# says of it follows its text.
    [Fact]
    public void ReadScore_reads_the_score_as_it_stands_in_absolute_octaves_and_says_what_Lily_sharp_finds()
    {
        string said = Call("readScore", J(new { file = P("music", "Song.lys") }), new AiScore(P("music", "Song.lys"), Song, AiScore.Dirty));
        Assert.StartsWith("Song.lys (open in the editor, with changes not saved), 4 lines, as it stands — shown in absolute octaves "
            + "(the file itself is in relative octaves; every pitch here says its own octave). To change it, call lilysharp_proposeScore with `edits`", said);
        Assert.Contains("\n" + AiTools.AbsoluteForAi(Song), said);
        const string clean = "octave absolute\ntime 4/4\npart melody\nsection A {\n  melody { c'1 | }\n}\nform { ~A }\nscore { staff melody }\n";
        string mended = Call("readScore", J(new { file = P("music", "Short.lys") }), new AiScore(P("music", "Short.lys"), clean.Replace("c'1 |", "c'2 |")), hasEditor: false);
        Assert.StartsWith("Short.lys (saved), 9 lines, as it stands. To change it, call lilysharp_proposeScore with `edits`, each `old` copied from this text", mended);
        Assert.Contains("\n\nWhat Lily# says of it (the lines and columns are the file's):\n  - line 5", mended);
        Assert.EndsWith("\n\nLily# finds nothing to warn of in it.", Call("readScore", J(new { file = P("c.lys") }), new AiScore(P("c.lys"), clean)));
        Assert.Equal("Nothing read: give `file` (the .lys file's absolute path).", Call("readScore", "{}", new AiScore(P("c.lys"), clean)));
        Assert.Equal($"Nothing read: no score {P("x.lys")} is open in the editor or on the disk.", Call("readScore", J(new { file = P("x.lys") })));
    }

    // Owner's report 2026-11-11: to revoice a guitar part's chords the chat read a 12.8 KB score from a temp file
    // thirteen times — the reading by part, and in pages each read whole.
    private const string Band = """
        title "T"
        key bes major

        part gtr "Guitar" {
          instrument guitar
        }
        part bass "Bass" { instrument bass }
        phrase gBb { r8 <bes, f bes d' f'>8 | }
        phrase bBb { bes,,4 | }
        section A {
          bass { bBb }
          // gtr { } in a comment is not the part's
          gtr { gBb gBb }
          lyrics w { la | }
        }
        section B {
          bass { bBb }
        }
        score { staff gtr  staff bass }
        """;

    [Fact]
    public void One_part_is_read_alone_its_header_lines_its_block_its_music_in_each_section_and_its_phrases()
    {
        string band = Band.ReplaceLineEndings("\n");
        string view = AiTools.ScorePartView(band, "gtr")!;
        Assert.StartsWith("[lines 1-3]\ntitle \"T\"\nkey bes major\n[lines 4-6]\npart gtr \"Guitar\" {", view);
        Assert.Contains("[line 8]\nphrase gBb { r8 <bes, f bes d' f'>8 | }", view);
        Assert.Contains("[lines 10-15]\nsection A {\n  …\n  gtr { gBb gBb }\n  …\n}", view);
        Assert.DoesNotContain("bBb", view);
        Assert.DoesNotContain("section B", view);
        Assert.DoesNotContain("staff gtr", view);
        Assert.DoesNotContain("in a comment", view);
        Assert.Null(AiTools.ScorePartView(band, "drums"));
        Assert.Null(AiTools.ScorePartView(band, "gtr {"));
        // As the tool says it: the part's edits keep to it; a part the score has not is named among those it has.
        string said = Call("readScore", J(new { file = P("b.lys"), part = "gtr" }), new AiScore(P("b.lys"), band));
        Assert.Contains("This is part `gtr` alone: its own block, its music in each section and the phrases it calls. "
            + "With `part: \"gtr\"` beside `edits`, they change this part's text alone", said);
        Assert.Equal("Nothing read: b.lys has no part `drums`. Its parts: gtr, bass. Leave `part` out to read the whole score.",
            Call("readScore", J(new { file = P("b.lys"), part = "drums" }), new AiScore(P("b.lys"), band)));
    }

    // Owner's request 2026-12-02: Copilot's chat translated a song's words counting the Japanese syllables of each bar in
    // a script of its own, blind to which notes are long or on the beat — the notes that take a syllable, bar by bar.
    private const string Sung = """
        octave absolute
        time 4/4
        part voc { instrument alto  lyrics jp  lyrics en }
        part pno { instrument piano }
        section V {
          voc { c'4 d'4~ d'8 e'8( f'4) | g'2 r4 a8 b8 | }
          pno { c1 | c1 | }
          lyrics jp { か な し | い う た | }
        }
        section C {
          voc { r1 | r1 | c''1 | }
          pno { c1 | c1 | c1 | }
        }
        lyrics en { section V { sad- ness falls | down | } }
        form { V C V }
        score { staff voc  lyrics jp  staff pno }
        score en { staff voc  lyrics en }
        """;

    [Fact]
    public void Syllables_lists_the_notes_that_take_one_bar_by_bar_with_the_words_the_part_sings()
    {
        string slots = AiTools.SyllableSlots(Sung.ReplaceLineEndings("\n"), "voc")!;
        // The tie and the slur hold their first note's syllable: d'4~ d'8 is one note of 1.5, e'8( f'4) one of 1.5.
        Assert.Equal("""
            section V
              bar 1 — 3 notes: C4@1:1  D4@2:1.5  E4@3.5:1.5
                jp: か な し
                en: sad- ness falls
              bar 2 — 3 notes: G4@1:2  A3@4:0.5  B3@4.5:0.5
                jp: い う た
                en: down · ·

            section C
              bars 1-2: no note to sing
              bar 3 — 1 note: C5@1:4
            """.ReplaceLineEndings("\n"), slots);
        Assert.Null(AiTools.SyllableSlots(Sung, "drums"));
        // As the tool says it: how to read it in front, and `part` asked for.
        string said = Call("readScore", J(new { file = P("s.lys"), part = "voc", syllables = true }), new AiScore(P("s.lys"), Sung));
        Assert.StartsWith("s.lys (saved), part `voc`: the notes that take a syllable, bar by bar, in each section as written (its first time in the form). "
            + AiTools.SyllablesReading + "\n\nsection V\n", said);
        Assert.Equal("Nothing read: `syllables` reads one part's notes — give `part`, the sung part's name.",
            Call("readScore", J(new { file = P("s.lys"), syllables = true }), new AiScore(P("s.lys"), Sung)));
    }

    // Owner's report 2026-12-02: a score written by part (`part vn { section A { … } }`) was "not read note by note", and a
    // change to it was named without its section.
    [Fact]
    public void A_score_written_by_part_is_read_note_by_note_and_its_changes_named_by_section()
    {
        const string byPart = "octave relative\npart vn {\n  clef treble\n  lyrics words\n  section A {\n    c' d e f | e d c r\n  }\n}\n"
            + "lyrics words {\n  section A {\n    か え る の | う た が\n  }\n}\nform { A }\nscore {\n  staff vn\n  lyrics words\n}\n";
        Assert.Equal("""
            section A
              bar 1 — 4 notes: C4@1:1  D4@2:1  E4@3:1  F4@4:1
                words: か え る の
              bar 2 — 3 notes: E4@1:1  D4@2:1  C4@3:1
                words: う た が
            """.ReplaceLineEndings("\n"), AiTools.SyllableSlots(byPart, "vn"));
        Assert.Equal(["words in A bar 2"], AiTools.ScoreChanges(byPart, byPart.Replace("う た が", "う た を")).Select(c => c.Label));
    }

    [Fact]
    public void A_long_reading_comes_in_pages_cut_at_line_ends_measured_in_bytes()
    {
        Assert.Equal(["a\nb"], AiTools.ScorePages("a\nb", 100));
        static string Block(int n) => string.Join("\n", Enumerable.Range(0, 10).Select(i => $"line {n}.{i} of the score, some notes"));
        string text = string.Join("\n\n", Block(1), Block(2), Block(3));
        var pages = AiTools.ScorePages(text, 500);
        Assert.True(pages.Count >= 2);
        Assert.All(pages, p => Assert.True(System.Text.Encoding.UTF8.GetByteCount(p) <= 500));
        Assert.Equal(text, string.Join("\n", pages));
        Assert.Equal(2, AiTools.ScorePages(new string('あ', 300) + "\n" + new string('い', 300), 1000).Count);
        // As the tool says it: the next page named, and a page past the end said so.
        string score = "octave absolute\n" + string.Join("\n", Enumerable.Range(0, 400).Select(i => $"// line {i} of a long comment"));
        string first = Call("readScore", J(new { file = P("l.lys") }), new AiScore(P("l.lys"), score));
        Assert.Contains("[Page 1 of 2. Read the next with lilysharp_readScore, the same file, `page: 2` — or give `part` (a part's name) to read one part alone.]", first);
        Assert.Contains("[Page 2 of 2. The end.]", Call("readScore", J(new { file = P("l.lys"), page = "2" }), new AiScore(P("l.lys"), score)));
        Assert.Equal("Nothing read: this reading of l.lys has 2 page(s); there is no page 3.",
            Call("readScore", J(new { file = P("l.lys"), page = 3 }), new AiScore(P("l.lys"), score)));
    }

    // Owner's report 2026-10-30: "line 159" of a drum line of 70 phrases did not say at which one bar 57 starts.
    [Fact]
    public void Diagnostics_are_said_a_line_and_message_at_a_time_the_spot_on_a_long_line_quoted_and_a_note_out_of_range_moved()
    {
        AiDiagnostic At(int offset, string message, string? code = null) => new(offset, 1, 0, offset, "warning", message, code);
        string line = "c4 " + string.Join(" ", Enumerable.Repeat("d8 e8", 30)) + " c,8";
        var another = new AiDiagnostic(0, 1, 0, line.Length, "warning", "another", null);   // at the line's end: no spot to quote
        Assert.Equal($"  - line 1 (2 times): below the range [here is column {line.Length - 2}: `c,8`] — you wrote `c,8`: write it an octave higher, `c8`\n  - line 1: another",
            AiTools.DiagnosticLines([At(line.Length - 3, "below the range", "LYS1052"), At(line.Length - 3, "below the range", "LYS1052"), another], line));
        Assert.Contains($" [here is column 4: `{line[3..43]}…`]", AiTools.DiagnosticLines([At(3, "x")], line));
        var below = new AiDiagnostic(0, 1, 0, 0, "warning", "c,8 is below the range of the flute", "LYS1052");
        Assert.Equal(" — you wrote `fis,,4.`: write it an octave higher, `fis,4.`", AiTools.RangeFixOf(below, "fis,,4. d"));
        Assert.Equal(" — you wrote `e4`: write it an octave higher, `e'4`", AiTools.RangeFixOf(below, "e4~ e"));
        Assert.Equal(" — you wrote `c8`: write it an octave lower, `c,8`", AiTools.RangeFixOf(below with { Message = "above the range" }, "c8"));
        Assert.Equal("", AiTools.RangeFixOf(below with { Code = "LYS2001" }, "c4"));
        Assert.Equal("", AiTools.RangeFixOf(below, "<c e>4"));
    }

    // Owner's request 2026-10-29: the chat listed the folder in a terminal to see that a name was free.
    [Fact]
    public void CheckName_says_a_name_is_free_or_names_a_free_one_beside_it_a_file_or_an_open_score_taking_it()
    {
        string folder = Directory.CreateTempSubdirectory("lys-name-").FullName;
        try
        {
            string piece = Path.Combine(folder, "Kaze-no-Ribbon.lys");
            string free = Call("checkName", $$"""{"file":{{System.Text.Json.JsonSerializer.Serialize(piece)}}}""");
            Assert.StartsWith($"Free: Kaze-no-Ribbon.lys is not taken in {folder} — propose the new piece there. Next: the plan alone — ", free);
            File.WriteAllText(piece, "");
            string open = Path.Combine(folder, "Kaze-no-Ribbon-2.lys");   // open in the editor, not saved
            string taken = Call("checkName", $$"""{"file":{{System.Text.Json.JsonSerializer.Serialize(piece)}}}""", open: [open.ToUpperInvariant()]);
            Assert.StartsWith($"Taken: Kaze-no-Ribbon.lys is already a score in {folder}. Name the new piece {Path.Combine(folder, "Kaze-no-Ribbon-3.lys")} — it is free", taken);
            Assert.Equal("Nothing checked: give `file`, the new .lys file's absolute path.", Call("checkName", """{"file":"Piece.lys"}"""));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // Owner's report 2026-11-08: a choir piece written in one reply ran past ten minutes and was cut off three
    // times, nothing kept — the piece goes into a draft a part at a time, proposed whole at the end.
    [Fact]
    public void DraftScore_adds_each_part_on_a_line_of_its_own_mends_by_edits_found_once_and_begins_again_on_restart()
    {
        var session = new AiSession();
        string Draft(string input) => Call("draftScore", input, session: session);
        string File = System.Text.Json.JsonEncodedText.Encode(P("x", "Piece.lys")).ToString();
        Assert.StartsWith("Draft of Piece.lys: 1 lines, no section yet", Draft($$"""{"file":"{{File}}","text":"title \"A\""}"""));
        Draft($$"""{"file":"{{File}}","text":"c4 d4 e4"}""");
        Assert.Equal("title \"A\"\nc4 d4 e4\n", session.Draft(P("x", "piece.lys")));
        Draft($$"""{"file":"{{File}}","edits":[{"old":"d4","new":"f4"}],"text":"g4\n"}""");
        Assert.Equal("title \"A\"\nc4 f4 e4\ng4\n", session.Draft(P("x", "Piece.lys")));
        Assert.Equal("Nothing changed: edit 1's `old` is not in the draft — copy it exactly as the draft has it.",
            Draft($$"""{"file":"{{File}}","edits":[{"old":"b4","new":"a4"}]}"""));
        Assert.Equal("Nothing changed: edit 1's `old` is in the draft more than once — give `all: true` to change every one, or a longer one, found once.",
            Draft($$"""{"file":"{{File}}","edits":[{"old":"4","new":"8"}]}"""));
        Assert.Equal("Nothing changed: edit 1 needs `old` (text in the draft) and `new`.", Draft($$"""{"file":"{{File}}","edits":[{"old":""}]}"""));
        Assert.Equal("Nothing changed: give `text` to add to the draft, or `edits` to change it.", Draft($$"""{"file":"{{File}}"}"""));
        Draft($$"""{"file":"{{File}}","restart":true,"text":"new"}""");
        Assert.Equal("new\n", session.Draft(P("x", "Piece.lys")));
        Assert.Equal("Nothing drafted: give `file`, the new .lys file's absolute path.", Draft("""{"file":"Piece.lys","text":"a"}"""));
        // Edits alone to a whole draft mend a proposal sent back: propose it again. A draft not whole yet goes
        // on to its next section, whatever was mended (2026-12-02: told to propose a draft of four lines).
        Assert.DoesNotContain("propose it again", Draft($$"""{"file":"{{File}}","edits":[{"old":"new","new":"old"}]}"""));
        Draft($$"""{"file":"{{File}}","restart":true,"text":"section A {\n}\nform { A }\nscore {\n}"}""");
        Assert.Contains("Next: propose it again with lilysharp_proposeScore, this file and `draft: true`.",
            Draft($$"""{"file":"{{File}}","edits":[{"old":"form { A }","new":"form { A A }"}]}"""));
    }

    // Copilot's feedback 2026-12-02: a slip made in several sections was mended by a longer `old` for each, and a dotted
    // half counted as two and a half beats was found only when the whole piece was proposed, eight sections later.
    [Fact]
    public void A_draft_is_mended_everywhere_with_all_and_says_what_Lily_sharp_already_sees_in_it()
    {
        var session = new AiSession();
        string file = P("x", "Song.lys");
        string Draft(object input) => Call("draftScore", J(input), session: session);
        Assert.DoesNotContain("already sees", Draft(new { file, text = "octave absolute\ntime 4/4\npart melody { instrument flute }" }));
        string said = Draft(new { file, text = "section A {\n  melody { c''4 d'' e'' f'' | g''2. a''2 | }\n}\nsection B {\n  melody { g''2. a''2 | c''1 | }\n}" });
        Assert.Contains("\nLily# already sees this in the draft (the lines are the draft's) — mend it with `edits` now, before the next part:\n  - line 5", said);
        Assert.Contains("  - line 8", said);
        Assert.DoesNotContain("no score", said);   // what a draft lacks yet is not said
        string mended = Draft(new { file, edits = new[] { new { old = "g''2. a''2", @new = "g''2 a''2", all = true } } });
        Assert.DoesNotContain("already sees", mended);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(session.Draft(file)!, "g''2 a''2").Count);
        Assert.Contains("already sees", AiTools.DraftNotices("octave absolute\ntime 4/4\npart melody { instrument flute }\nsection A {\n  melody { c''4 d'' }} | }\n}\n"));
    }

    // Owner's trials 2026-11-08: told the whole way at the start, a model composed the whole piece in thought
    // before its plan — each answer says the next step alone, the five minutes where a section's thinking begins.
    [Fact]
    public void A_draft_says_what_it_holds_and_its_next_step_alone()
    {
        string said = AiTools.DraftSummary("Piece.lys", "title \"A\"\nsection Verse {\n}\nsection Chorus {\n}\n");
        Assert.StartsWith("Draft of Piece.lys: 5 lines, sections Verse, Chorus; form not yet, score not yet.", said);
        Assert.Contains("Next: the section your plan has after these, alone — its section notes in your reply", said);
        Assert.Contains("Next: the first section of your plan alone", AiTools.DraftSummary("P.lys", "title \"A\"\npart s { instrument soprano }\n"));
        Assert.Contains("Next: section B alone — its section notes in your reply", AiTools.DraftSummary("P.lys", "section A {\n}\nform { A ~B A C }\n"));
        string whole = AiTools.DraftSummary("P.lys", "section A {\n}\nform { A }\nscore {\n}\n");
        Assert.Contains("The piece looks whole. Next: propose it with lilysharp_proposeScore, giving this file and `draft: true`", whole);
        Assert.DoesNotContain("five minutes", whole);
        Assert.Contains("Answer within five minutes, thinking included", AiTools.DraftSummary("P.lys", "title \"A\"\n"));
        Assert.Contains("no section yet; form written, score written", AiTools.DraftSummary("P.lys", "form { A }\nscore {\n}\n"));
    }

    [Fact]
    public void An_unknown_tool_or_an_input_that_is_no_object_is_said_so()
    {
        Assert.Equal("No such tool: composeEverything.", Call("composeEverything", "{}"));
        Assert.Equal("Nothing done: the input is not a JSON object.", Call("readChords", "[1]"));
        Assert.Equal("Nothing done: the input is not a JSON object.", Call("readChords", "{"));
    }
}
