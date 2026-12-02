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

using System.Text.Json;
using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Proposing a score and writing music by place (<see cref="AiTools"/>, docs/ai-tools-design.md §2, step 4):
/// the gate every proposal passes before the musician sees it, the same for Copilot's chat and <c>lysc mcp</c>.
/// </summary>
public class AiProposeTests
{
    /// <summary>An absolute path on any machine: under C:\ on Windows, under / elsewhere (the CI runs on ubuntu).</summary>
    private static string P(params string[] parts) => Path.Combine([OperatingSystem.IsWindows() ? @"C:\" : "/", .. parts]);

    private static readonly string File = P("music", "Tune.lys");
    private static readonly string New = P("music", "New.lys");
    private static readonly string Gone = P("music", "Gone.lys");

    /// <summary>A score of the musician's, in absolute octaves.</summary>
    private const string Tune = "octave absolute\ntitle \"Tune\"\ntime 4/4\npart melody { instrument flute }\n"
        + "section A {\n  melody { c''4 d'' e'' f'' | g''1 | }\n}\nform { A }\nscore { staff melody }\n";

    private static AiAnswer Call(string tool, object input, AiScore? score = null, bool hasEditor = true, AiSession? session = null,
        string? model = null, DateTimeOffset? spoken = null, string host = "Copilot's chat") =>
        AiTools.Invoke(new AiCall
        {
            Tool = tool, Input = JsonSerializer.Serialize(input), Score = score, HasEditor = hasEditor, Session = session ?? new(),
            Host = host, Model = model, SpokenAt = spoken,
        });

    [Fact]
    public void The_scores_here_compile()
    {
        Assert.DoesNotContain(AiTools.Check(Tune), d => d.Severity == "error");
        Assert.DoesNotContain(AiTools.Check(Piece()), d => d.Severity == "error");
    }

    [Fact]
    public void A_proposal_that_does_not_compile_goes_back_unseen_with_its_errors()
    {
        var said = Call("proposeScore", new { file = File, text = Tune.Replace("g''1 |", "g''1 | }}") }, new AiScore(File, Tune));
        Assert.Null(said.Show);
        Assert.StartsWith("Not shown to the musician: it does not compile.\n  - line ", said.Text);
        Assert.EndsWith("Fix these and call lilysharp_proposeScore again with the whole corrected text.", said.Text);
        Assert.Contains("AI proposal: turned down — ", said.Log[0]);
    }

    // Owner's report 2026-10-29: a revision's 7/8 bar was written in, the hands out of step after it.
    [Fact]
    public void A_bar_that_does_not_add_up_goes_back_and_edits_are_mended_as_edits()
    {
        var said = Call("proposeScore", new { file = File, edits = new[] { new { old = "g''1", @new = "g''2" } } }, new AiScore(File, Tune));
        Assert.Null(said.Show);
        Assert.StartsWith("Not written: its bars do not add up — the parts would not stay together.", said.Text);
        Assert.EndsWith("they apply to the score as it stands, which the refused proposal did not change.", said.Text);
        // Edits that leave nothing changed, or are not there, change nothing either.
        Assert.StartsWith("Nothing shown: edit 1's `old` is not in the score",
            Call("proposeScore", new { file = File, edits = new[] { new { old = "b''1", @new = "a''1" } } }, new AiScore(File, Tune)).Text);
        Assert.StartsWith($"Nothing shown: no score {Gone} is open in the editor or on the disk for `edits` to change.",
            Call("proposeScore", new { file = Gone, edits = new[] { new { old = "a", @new = "b" } } }).Text);
        // A bar the score had short already stops nothing: only one the change adds does.
        string shortBar = Tune.Replace("g''1 |", "g''2 |");
        Assert.NotNull(Call("proposeScore", new { file = File, edits = new[] { new { old = "c''4", @new = "b'4" } } }, new AiScore(File, shortBar)).Show);
    }

    // Owner's decision 2026-12-02 (docs/ai-tools-design.md §6): every change is written in and shown on the score; only what
    // would break it goes back. A note out of range is told, not refused.
    [Fact]
    public void A_change_is_written_in_at_once_with_what_it_changed_and_what_lily_sharp_warns_of()
    {
        var said = Call("proposeScore", new { file = File, edits = new[] { new { old = "g''1", @new = "a''1" } }, note = "Higher." }, new AiScore(File, Tune));
        var show = Assert.IsType<AiShow>(said.Show);
        Assert.Equal(File, show.File);
        Assert.Equal(Tune, show.Before);
        Assert.Equal(Tune.Replace("g''1", "a''1"), show.Text);
        Assert.Equal("Higher.", show.Note);
        var change = Assert.Single(show.Changes);
        Assert.Equal("A bar 2", change.Label);
        Assert.Equal([show.Text.IndexOf("a''1", StringComparison.Ordinal)], change.Notes);
        Assert.StartsWith("Written: the change is in the editor, not saved — Tune.lys. The preview shows what changed, notes added in green "
            + "and taken away in red; the musician undoes it with Ctrl+Z if they do not want it.", show.Written);
        Assert.Contains(" What changed: A bar 2.", show.Written);
        Assert.Contains("\nThe parts' ranges, as written", show.Written);
        var low = Assert.IsType<AiShow>(Call("proposeScore", new { file = File, text = Tune.Replace("g''1", "g1") }, new AiScore(File, Tune)).Show);
        Assert.Contains("Lily# warns of this in what you wrote, not in the score before it", low.Written);
        Assert.Contains("write it an octave higher", low.Written);
        var written = Assert.IsType<AiShow>(Call("proposeScore", new { file = File, edits = new[] { new { old = "g''1", @new = "a''1" } } },
            new AiScore(File, Tune), hasEditor: false).Show);
        Assert.StartsWith("Written: the change is in Tune.lys, saved. Read it with lilysharp_readScore", written.Written);
    }

    /// <summary>A song of the musician's whose melody goes below its instrument (as one read from a recording may).</summary>
    private const string Song = "octave absolute\ntime 4/4\npart voc {\n  instrument soprano\n}\nsinger female on voc\n"
        + "section A {\n  voc { bes4 c'4 d'4 ees'4 | f'1 | }\n}\nform { A }\nscore { staff voc }\n";

    // Owner's decision 2026-12-02: English words added to a song were sent back for the B-flats below the soprano the score
    // had always had, and twenty notes were moved for them.
    [Fact]
    public void Words_are_written_in_whatever_the_music_had_and_a_syllable_with_no_note_goes_back()
    {
        Assert.Contains(AiTools.Check(Song), d => d.Code == "LYS1052");
        string words = Song.Replace("part voc {\n  instrument soprano\n}", "part voc {\n  instrument soprano\n  lyrics en\n}")
            .Replace("form { A }", "lyrics en language english { section A { Here we go a- | gain | } }\nform { A }")
            .Replace("score { staff voc }", "score { staff voc }\nscore sung { staff voc  lyrics en  singer female on voc sings en }");
        var said = Call("proposeScore", new { file = File, text = words }, new AiScore(File, Song));
        Assert.True(said.Show is not null, said.Text);
        Assert.Equal(words, said.Show!.Text);
        Assert.Equal(["a new score `sung`"], said.Show.Changes.Select(c => c.Label));
        Assert.Equal("sung", said.Show.Changes[0].Score);
        Assert.Contains("Tell the musician of each new score by name", said.Show.Written);
        // A syllable with no note goes back, looked for in the score that sings it.
        var lost = Call("proposeScore", new { file = File, text = words.Replace("| gain |", "| gain and a- gain |") }, new AiScore(File, Song));
        Assert.Null(lost.Show);
        Assert.StartsWith("Not written: words would be lost — a syllable with no note to sing it on.", lost.Text);
        Assert.Contains("Change no note to fit the words.", lost.Text);
    }

    [Fact]
    public void What_a_change_changed_is_named_by_section_and_bar_and_words_are_told_apart()
    {
        const string two = "octave absolute\ntime 4/4\npart voc { instrument alto  lyrics w }\nsection A {\n  voc { c'1 | d'1 | e'1 | f'1 | }\n"
            + "  lyrics w { la | la | la | la | }\n}\nsection B {\n  voc { g'1 | a'1 | }\n}\nform { A B A }\nscore { staff voc  lyrics w }\n";
        // Two places in A (bars 1 and 4: more than a bar apart), and A played twice named once.
        Assert.Equal(["A bar 1", "A bar 4"], AiTools.ScoreChanges(two, two.Replace("c'1", "b1").Replace("f'1", "g'1")).Select(c => c.Label));
        // Bars a bar apart are one place; words alone are said so.
        Assert.Equal(["A bars 1–3"], AiTools.ScoreChanges(two, two.Replace("c'1", "b1").Replace("e'1", "f'1")).Select(c => c.Label));
        Assert.Equal(["words in A bar 2"], AiTools.ScoreChanges(two, two.Replace("la | la | la | la", "la | lo | la | la")).Select(c => c.Label));
        // A bar added: one place from it on, through the bars that now differ.
        Assert.Equal(["B bar 3"], AiTools.ScoreChanges(two, two.Replace("g'1 | a'1 |", "g'1 | a'1 | b'1 |")).Select(c => c.Label));
        Assert.Empty(AiTools.ScoreChanges(two, two.Replace("instrument alto", "instrument alto ")));
    }

    // Owner's request 2026-10-29: the chat edits in absolute octaves, and the musician gets the file's relative octaves.
    [Fact]
    public void A_proposal_in_absolute_octaves_is_brought_back_to_the_files_relative_octaves()
    {
        string relative = Core.Editing.OctaveModeConverter.Convert(Tune, Core.Editing.OctaveMode.Relative).NewText!;
        Assert.DoesNotContain("octave absolute", relative);
        var show = Assert.IsType<AiShow>(Call("proposeScore", new { file = File, edits = new[] { new { old = "g''1", @new = "a''1" } } },
            new AiScore(File, relative)).Show);
        Assert.DoesNotContain("octave absolute", show.Text);
        Assert.Equal(Core.Editing.OctaveModeConverter.Convert(Tune.Replace("g''1", "a''1"), Core.Editing.OctaveMode.Relative).NewText, show.Text);
    }

    /// <summary>A new piece as a model composes it: its header, absolute octaves.</summary>
    private static string Piece(string asked = "a tune for flute", string body = "c''4 d'' e'' f'' | g''1 |") =>
        $"// Composed in Copilot's chat, 2026-12-02\n// Asked: {asked}\n// The AI: a tune.\n\noctave absolute\npitch concert\n"
        + $"title \"Tune\"\ntime 4/4\npart melody {{ instrument flute }}\nsection A {{\n  melody {{ {body} }}\n}}\nform {{ A }}\nscore {{ staff melody }}\n";

    /// <summary>The piece proposed to an empty file until it is written in: the music check speaks once.</summary>
    private static AiShow Compose(AiSession session, string text, string? model = null)
    {
        for (int i = 0; i < 3; i++)
        {
            var said = Call("proposeScore", new { file = New, text }, session: session, model: model);
            if (said.Show is { } show)
                return show;
            Assert.StartsWith("Not shown to the musician yet. ", said.Text);
        }
        throw new Xunit.Sdk.XunitException("never written");
    }

    // Owner's requests 2026-10-29: a new piece goes straight into the file, checked as music once first,
    // as a musician writes it, the file called by its own name.
    [Fact]
    public void A_new_piece_is_checked_as_music_once_then_written_in_as_a_musician_writes_it()
    {
        var session = new AiSession();
        var first = Call("proposeScore", new { file = New, text = Piece() }, session: session);
        Assert.Null(first.Show);
        Assert.StartsWith("Not shown to the musician yet. Lily#'s check of a new piece found this. It counts notes", first.Text);
        Assert.Contains("\nThe parts' ranges, as written", first.Text);
        var show = Compose(session, Piece(), model: "GPT-6 Luna");
        Assert.Equal(New, show.File);
        Assert.DoesNotContain("octave absolute", show.Text);
        Assert.DoesNotContain("pitch concert", show.Text);
        Assert.Contains("// Composed in Copilot's chat (GPT-6 Luna), 2026-12-02", show.Text);
        Assert.StartsWith("Written: the new piece is New.lys — call the file by that name, not by the piece's title. "
            + "It is open in the editor, not saved: the musician saves it when they want to keep it. It is written in relative octaves", show.Written);
        Assert.Contains("do not propose it again unless the musician asks for a change in the chat.", show.Written);
        Assert.Contains("`pitch concert` is taken out", show.Written);
        Assert.False(show.GoesOn);
    }

    // Owner's request 2026-11-01: a composed piece opened, and a panel over it at once — the chat had proposed
    // its piece again, unasked. While nothing is said in the chat since, the piece is written in again.
    [Fact]
    public void A_new_piece_proposed_again_while_its_composing_goes_on_is_written_in_again_and_after_the_musician_spoke_changed()
    {
        var session = new AiSession();
        var show = Compose(session, Piece());
        var written = new AiScore(New, show.Text.Replace("\n", "\r\n"), AiScore.Untitled);
        string revised = Piece(body: "c''4 d'' e'' g'' | e''1 |");
        var again = Assert.IsType<AiShow>(Call("proposeScore", new { file = New, text = revised }, written, session: session).Show);
        Assert.True(again.GoesOn);
        Assert.StartsWith("Written again, in place of the piece written before: the new piece is New.lys", again.Written);
        var spokeSince = new AiScore(New, again.Text, AiScore.Untitled);
        var asked = Call("proposeScore", new { file = New, text = Piece(body: "e''4 d'' c'' d'' | c''1 |") }, spokeSince,
            session: session, spoken: DateTimeOffset.Now.AddMinutes(1));
        // A change asked for after the musician spoke is a change to their score: written, with what it changed.
        Assert.NotEmpty(Assert.IsType<AiShow>(asked.Show).Changes);
        Assert.False(asked.Show!.GoesOn);
    }

    // Owner's request 2026-11-07: asked to compose with a score open, the chat proposed the new piece over it.
    [Fact]
    public void A_new_piece_is_not_proposed_over_another_score()
    {
        var said = Call("proposeScore", new { file = File, text = Piece() }, new AiScore(File, Tune));
        Assert.StartsWith($"Not shown to the musician: this is a new piece, and {File} holds another score of theirs", said.Text);
        Assert.Equal("a swinging blues", AiTools.PieceRequest(Piece("a swinging blues")));
        Assert.Equal("a blues", AiTools.PieceRequest("// Composed in Claude Code, 2026-12-02\n// Asked: a blues\n"));
        Assert.Null(AiTools.PieceRequest(Tune));
        Assert.Null(AiTools.PieceRequest("// a note of my own\n// Asked: nothing\n" + Tune));
        Assert.True(AiTools.NewPieceOverScore(Tune, Piece("a blues")));
        Assert.True(AiTools.NewPieceOverScore(Piece("a waltz"), Piece("a blues")));
        Assert.False(AiTools.NewPieceOverScore(Piece("a blues"), Piece("a blues") + "\n"));
        Assert.False(AiTools.NewPieceOverScore("", Piece("a blues")));
        Assert.False(AiTools.NewPieceOverScore("octave absolute\n", Piece("a blues")));
        Assert.False(AiTools.NewPieceOverScore(Tune, Tune.Replace("d''", "e''")));
    }

    // Owner's report 2026-11-08: a piece goes into a draft a part at a time, proposed whole, mended in the draft.
    [Fact]
    public void A_draft_is_proposed_from_the_session_and_mended_in_the_draft()
    {
        var session = new AiSession();
        var none = Call("proposeScore", new { file = New, draft = true }, session: session);
        Assert.Equal("Nothing shown: New.lys has no draft. Write the piece into it with lilysharp_draftScore first, "
            + "a part at a time, then propose it with `draft: true`.", none.Text);
        session.SetDraft(New, Piece().Replace("g''1 |", "g''1 | }}"));
        var broken = Call("proposeScore", new { file = New, draft = true }, session: session);
        Assert.StartsWith("Not shown to the musician: it does not compile.", broken.Text);
        Assert.EndsWith("and call lilysharp_proposeScore with `draft: true`.", broken.Text);
        Assert.Contains("mend the draft instead with lilysharp_draftScore's `edits`", broken.Text);
    }

    // Owner's proposal 2026-11-11: music written by place, all of it or none, shown as a proposal is.
    [Fact]
    public void Music_written_by_place_is_placed_whole_or_turned_down_and_says_where_it_went()
    {
        var bad = Call("writePart", new { file = File, write = new[] { new { part = "oboe", section = "A", music = "c''1 | c''1 |" } } }, new AiScore(File, Tune));
        Assert.StartsWith("Nothing shown, and nothing changed:\n- ", bad.Text);
        Assert.EndsWith("Mend these and call lilysharp_writePart again with all of it.", bad.Text);
        var good = Call("writePart", new { file = File, write = new[] { new { part = "melody", section = "A", music = "e''4 d'' c'' d'' | c''1 |" } } },
            new AiScore(File, Tune));
        var show = Assert.IsType<AiShow>(good.Show);
        Assert.Contains("e''4 d'' c'' d''", show.Text);
        Assert.Contains("\nWhat was written, by place:\n- ", show.Written);
        Assert.StartsWith("AI write by place: ", good.Log[0]);
        // A new part, first, its music in `write` (Write a Song over These Chords: the voice above the band).
        var fresh = Assert.IsType<AiShow>(Call("writePart", new
        {
            file = File,
            write = new[] { new { part = "alto", section = "A", music = "e''2 f'' | e''1 |" } },
            newParts = new[] { new { part = "alto", title = "Alto Flute", first = true } },
        }, new AiScore(File, Tune)).Show);
        Assert.True(fresh.Text.IndexOf("part alto", StringComparison.Ordinal) < fresh.Text.IndexOf("part melody", StringComparison.Ordinal));
        Assert.Contains("- alto: a new part, first", fresh.Written);
        Assert.StartsWith($"Nothing shown: no score {Gone} is on the disk to write into.",
            Call("writePart", new { file = Gone, write = new[] { new { part = "melody", section = "A", music = "c''1 |" } } }, hasEditor: false).Text);
        Assert.StartsWith("Nothing shown: give `file`", Call("writePart", new { file = File }, new AiScore(File, Tune)).Text);
    }

    // Owner's report 2026-11-11: thirty chords of a guitar part changed by writing all 435 lines again — edits,
    // kept to one part where one is named.
    [Fact]
    public void Edits_change_a_text_found_once_or_everywhere_with_all_and_keep_to_one_part()
    {
        const string score = "phrase gBb { r8 <bes, f bes d' f'>8 r8 q | }\nsection A {\n  gtr { gBb gBb }\n  keys { <bes, f bes d' f'>1 | }\n}\n";
        AiTools.ScoreEdit E(string old, string neu, bool all = false) => new(old, neu, all);
        Assert.Equal((score.Replace("gtr { gBb gBb }", "gtr { gBb }"), 1, (string?)null), AiTools.ApplyScoreEdits(score, [E("gtr { gBb gBb }", "gtr { gBb }")]));
        var all = AiTools.ApplyScoreEdits(score, [E("<bes, f bes d' f'>", "<f d' f'>", true)]);
        Assert.Equal(2, all.Changed);
        Assert.DoesNotContain("bes,", all.Text);
        Assert.Matches("edit 2's `old` is not in the score", AiTools.ApplyScoreEdits(score, [E("gBb gBb", "gBb"), E("nothing", "y")]).Error);
        Assert.Matches("2 times.*all: true", AiTools.ApplyScoreEdits(score, [E("<bes, f bes d' f'>", "x")]).Error);
        Assert.Matches("leave the score as it is", AiTools.ApplyScoreEdits(score, [E("gBb gBb", "gBb gBb")]).Error);
        Assert.NotNull(AiTools.ApplyScoreEdits(score, [E("", "x")]).Error);
        // A later edit against what the one before left, a line break as the file writes it.
        string crlf = score.Replace("\n", "\r\n");
        var done = AiTools.ApplyScoreEdits(crlf, [E("section A {\n  gtr { gBb gBb }", "section A {\n  gtr { gBb }"), E("gtr { gBb }", "gtr { r1 | }")]);
        Assert.Contains("section A {\r\n  gtr { r1 | }\r\n", done.Text);
        Assert.DoesNotMatch("[^\r]\n", done.Text);
        // One part: its music and its phrases, nothing of another part's; once in the part is once.
        var scoped = AiTools.ApplyScoreEdits(score, [E("<bes, f bes d' f'>", "<d' f' bes'>", true)], "gtr");
        Assert.Equal(1, scoped.Changed);
        Assert.Contains("phrase gBb { r8 <d' f' bes'>8 r8 q | }", scoped.Text);
        Assert.Contains("keys { <bes, f bes d' f'>1 | }", scoped.Text);
        Assert.Equal(scoped.Text, AiTools.ApplyScoreEdits(score, [E("<bes, f bes d' f'>", "<d' f' bes'>")], "gtr").Text);
        var keys = AiTools.ApplyScoreEdits(score, [E("<bes, f bes d' f'>", "r")], "keys");
        Assert.Contains("phrase gBb { r8 <bes, f bes d' f'>8", keys.Text);
        Assert.Contains("keys { r1 | }", keys.Text);
        Assert.Matches("is not in part `gtr`", AiTools.ApplyScoreEdits(score, [E("keys {", "x {")], "gtr").Error);
        Assert.Matches("no part `drums`", AiTools.ApplyScoreEdits(score, [E("gBb", "x")], "drums").Error);
        var two = AiTools.ApplyScoreEdits(score, [E("gtr { gBb gBb }", "gtr { gBb <bes, f bes d' f'>1 | }"), E("<bes, f bes d' f'>", "r", true)], "gtr");
        Assert.Equal(3, two.Changed);
        Assert.Contains("gtr { gBb r1 | }", two.Text);
        Assert.Contains("keys { <bes, f bes d' f'>1", two.Text);
    }

    // Owner's request 2026-10-29: a piece proposed in Copilot's chat dropped the file's opening comments.
    [Fact]
    public void The_files_opening_comments_are_kept_where_the_proposal_left_them_out()
    {
        const string start = "// Composed in Copilot's chat, 2026-10-29\r\n// Asked: a quartet\r\n\r\noctave absolute\r\npitch concert\r\n";
        Assert.Equal("// Composed in Copilot's chat, 2026-10-29\n// Asked: a quartet\n\noctave absolute\npitch concert\ntitle \"A\"\n",
            AiTools.WithLeadingComments(start, "octave absolute\npitch concert\ntitle \"A\"\n"));
        const string kept = "// Composed in Copilot's chat, 2026-10-29\n// Asked: a quartet\noctave absolute\n";
        Assert.Equal(kept, AiTools.WithLeadingComments(start, kept));
        Assert.Equal("title \"B\"\n", AiTools.WithLeadingComments("title \"A\"\n", "title \"B\"\n"));
        Assert.True(AiTools.IsEmptyScore(start));
        Assert.True(AiTools.IsEmptyScore(""));
        Assert.False(AiTools.IsEmptyScore(start + "title \"A\"\n"));
    }

    // Owner's request 2026-10-30: the header names the model that composed the piece, where it is composed.
    [Fact]
    public void The_model_goes_into_the_composed_in_line_once()
    {
        const string text = "// Composed in Copilot's chat, 2026-10-30\n// Asked: rock\n";
        string named = AiTools.WithModelNamed(text, "GPT-6 Luna", "Copilot's chat");
        Assert.Equal("// Composed in Copilot's chat (GPT-6 Luna), 2026-10-30\n// Asked: rock\n", named);
        Assert.Equal("// Composed in Copilot's chat (Claude Opus 5.5), 2026-10-30\n// Asked: rock\n", AiTools.WithModelNamed(named, "Claude Opus 5.5", "Copilot's chat"));
        Assert.Equal("title \"x\"\n", AiTools.WithModelNamed("title \"x\"\n", "M", "Copilot's chat"));
        Assert.Equal("// Composed in Claude Code (M), 2026-12-02\n", AiTools.WithModelNamed("// Composed in Claude Code, 2026-12-02\n", "M", "Claude Code"));
    }

    // Owner's request 2026-10-29: asked in Japanese, the chat described its piece in English.
    [Fact]
    public void The_header_is_said_back_when_its_AI_line_is_not_in_the_requests_language()
    {
        static string Header(string asked, string said) => $"// Composed in Copilot's chat, 2026-10-29\n// Asked: {asked}\n// The AI: {said}\n\ntitle \"x\"\n";
        Assert.Contains("not in the language of the request", AiTools.HeaderLanguageNote(Header("結婚式で流す、優しいピアノ曲を書いて", "A gentle piano piece in F major.")));
        Assert.NotNull(AiTools.HeaderLanguageNote(Header("Write a gentle piano piece", "結婚式のための優しい曲です。")));
        Assert.Null(AiTools.HeaderLanguageNote(Header("結婚式で流す曲", "F majorの穏やかなピアノ曲です。")));
        Assert.Null(AiTools.HeaderLanguageNote(Header("Write a waltz", "A waltz in D — \"Valse à deux\".")));
        Assert.Null(AiTools.HeaderLanguageNote(Header("Write a waltz", "A waltz in D.").Replace("\n", "\r\n")));
        Assert.Null(AiTools.HeaderLanguageNote("title \"x\"\n"));
    }

    // Grammar evaluation 5's D5 (2026-11-23): asked for a short song, told to make it longer.
    [Fact]
    public void The_length_is_not_said_of_a_piece_asked_short()
    {
        static bool Length(string text) => AiTools.MusicReport(text).Findings.Any(f => f.Id == "form.length");
        Assert.True(Length(Piece("a tune for flute")));
        Assert.False(Length(Piece("短いJ-POPを書いて")));
        Assert.False(Length(Piece("a short nocturne for flute")));
        Assert.True(Length(Tune));
    }

    // Owner's decision 2026-10-30: the key held to the tonic drawn for the piece (the draw: AiGuidesTests).
    [Fact]
    public void A_new_piece_is_held_to_the_tonic_drawn_unless_the_request_names_a_key()
    {
        static string P(string key, string asked = "優しいピアノ曲を書いて") => $"// Asked: {asked}\noctave absolute\nkey {key}\n";
        Assert.Equal("The key: write the piece on A (A major or A minor, as the music asks), the starting point drawn for it — the request names no key.",
            AiTools.DrawnKeyNote(P("g major"), "A"));
        Assert.Null(AiTools.DrawnKeyNote(P("a minor"), "A"));
        Assert.Null(AiTools.DrawnKeyNote(P("fis major"), "F♯"));
        Assert.Null(AiTools.DrawnKeyNote(P("ges major"), "F♯"));
        Assert.Null(AiTools.DrawnKeyNote(P("bes major"), "B♭"));
        Assert.Null(AiTools.DrawnKeyNote(P("es major"), "E♭"));
        Assert.NotNull(AiTools.DrawnKeyNote(P("e minor"), "E♭"));
        Assert.Null(AiTools.DrawnKeyNote(P("g major", "ト長調でピアノ曲を"), "A"));
        Assert.Null(AiTools.DrawnKeyNote(P("g major", "a waltz in G major"), "A"));
        Assert.Null(AiTools.DrawnKeyNote(P("g major"), null));
        // D♭'s and A♭'s minors are written C♯ and G♯ (owner's review 2026-10-30: D♭ minor, every A a B𝄫).
        Assert.Equal("The key: write the piece on D♭ (D♭ major or C♯ minor, as the music asks), the starting point drawn for it — the request names no key.",
            AiTools.DrawnKeyNote(P("e minor"), "D♭"));
        Assert.Null(AiTools.DrawnKeyNote(P("cis minor"), "D♭"));
        Assert.Null(AiTools.DrawnKeyNote(P("gis minor"), "A♭"));
        Assert.Null(AiTools.DrawnKeyNote("// Asked: x\ntitle \"A\"\n", "A"));
    }

    [Fact]
    public void A_proposal_names_its_file()
    {
        Assert.Equal("Nothing shown: give `file` (the .lys file's absolute path) and `text` (its whole new text), or `draft: true`.",
            Call("proposeScore", new { text = Tune }).Text);
        Assert.StartsWith("Nothing shown: give `file` (the .lys file's absolute path) and `edits`", Call("proposeScore", new { file = File }).Text);
    }
}
