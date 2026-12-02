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

using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The guides a model reads before it writes Lily# (<see cref="AiGuides"/>, the tool <c>readGuide</c>;
/// docs/ai-tools-design.md): in parts read whole, how a new piece begins, and a starting point drawn at random.
/// </summary>
public class AiGuidesTests
{
    private static string Docs(string name) =>
        File.ReadAllText(Path.Combine(CollectResumeTests.FindRepoRoot(), "docs", name)).Replace("\r\n", "\n");

    private static int Bytes(string s) => Encoding.UTF8.GetByteCount(s);

    private static string Squash(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    // Owner's report 2026-10-29: the composing guide, 19 KB in one answer, went to a temp file that
    // Copilot's agent read back with PowerShell — "Run in terminal?" in the middle of composing.
    [Theory]
    [InlineData("COMPOSE_FOR_LLM.md")]
    [InlineData("GRAMMAR_FOR_LLM.md")]
    public void A_guide_is_cut_into_parts_read_whole_losing_nothing(string name)
    {
        string text = Docs(name);
        var pages = AiGuides.Pages(text, 7000, 4500);
        Assert.True(pages.Count > 1);
        Assert.True(Bytes(pages[0]) <= 4500);
        Assert.All(pages, p => Assert.True(Bytes(p) <= 7000, $"a part of {Bytes(p)} bytes"));
        Assert.Equal(Squash(text), Squash(string.Join("\n\n", pages)));
    }

    [Fact]
    public void A_paragraph_stays_whole_where_it_fits_and_one_that_does_not_goes_line_by_line()
    {
        Assert.Equal(["aaaa\n\nbbbb", "cccc"], AiGuides.Pages("aaaa\n\nbbbb\n\ncccc", 10));
        Assert.Equal(["x", "123456", "789012", "345"], AiGuides.Pages("x\n\n123456\n789012\n345", 8));
    }

    [Fact]
    public void A_page_never_falls_inside_a_code_block_that_holds_a_blank_line()
    {
        string example = "```lys\nc4 d e f |\n\ng a b c |\n```";
        string text = $"{new string('x', 30)}\n\n{example}\n\nafter";
        var pages = AiGuides.Pages(text, 45);
        Assert.All(pages, p => Assert.Equal(0, Regex.Matches(p, "```").Count % 2));
        Assert.Contains(pages, p => p.Contains(example));
        Assert.Equal(Regex.Replace(text, "\n+", "\n"), Regex.Replace(string.Join("\n\n", pages), "\n+", "\n"));
        // The teaching path's pages too (owner's request 2026-11-02): each read whole, no example cut.
        var learn = AiGuides.Pages(Docs("LEARN_FOR_LLM.md"), 7000);
        Assert.True(learn.Count >= 2);
        Assert.All(learn, p => Assert.True(Bytes(p) <= 7000));
        Assert.All(learn, p => Assert.Equal(0, Regex.Matches(p, "```").Count % 2));
    }

    // Owner's run 2026-11-11: to add a strings pad the chat read all fourteen parts of the grammar,
    // each having said "read the next". The first part says what each holds, and that a change needs few.
    [Fact]
    public void The_grammar_says_what_each_part_holds_and_that_a_change_needs_few()
    {
        Assert.Equal("- part 1: Title; Sub\n- part 2: (goes on)", AiGuides.Contents(["# `Title` (one)\ntext\n## Sub", "plain"]));
        string first = Read("grammar", 1);
        Assert.StartsWith("The Lily# grammar, in parts (lilysharp_readGuide, topic \"grammar\", part N). To write a NEW piece, read every part not marked \"only for\", and of those the ones for what the piece has.", first);
        Assert.Contains("\n- part 1: ", first);
        Assert.Contains("[Part 1 of ", first);
        Assert.Contains("For a new piece, read part 2 next: lilysharp_readGuide, topic \"grammar\", part 2. To change a score that is there, the parts its contents (part 1) name for what you write.]", first);
        // Copilot's feedback 2026-12-02: 27 parts before a note. A part a new piece needs only for what it may not have
        // (a tab, fonts, the paper) is marked so, and the part before it says which comes next for every piece.
        Assert.Contains(" — only for fonts\n", first);
        Assert.Contains("— only for drums\n", first);
        Assert.Matches(@"For a new piece, read part \d+ next: lilysharp_readGuide, topic ""grammar"", part \d+ \(parts? [\d–]+: only for [^\]]*fonts[^\]]* — read the ones the piece has\)\.",
            string.Concat(Enumerable.Range(1, 30).Select(p => Read("grammar", p))));
        Assert.Equal([null, "drums", null, "drums", "drums, a mix"], AiGuides.OnlyFor(["# A", "## Drums", "## Tuplets\n## Drums", "goes on", "## Drums\n## Mix"]));
        // How the tools are used comes first, as Copilot's instructions file has it.
        Assert.StartsWith("\n**Changing or writing a .lys file**: do it through the `lilysharp_proposeScore` tool (#proposeScore)", AiGuides.Grammar());
        Assert.Contains("\n\n" + Docs("GRAMMAR_FOR_LLM.md"), AiGuides.Grammar());
        int count = AiGuides.Pages(AiGuides.Grammar(), AiGuides.PageBytes, AiGuides.PageBytes - AiGuides.ContentsBytes).Count;
        Assert.EndsWith("The end.]", Read("grammar", count));
        Assert.Equal($"The Lily# grammar has {count} part(s); there is no part {count + 1}.", Read("grammar", count + 1));
        // No topic is the grammar; a part written as text is read as its number.
        Assert.Equal(first, Read(null, 1));
        Assert.Equal(Read("grammar", 2), AiTools.Invoke(new AiCall { Tool = "readGuide", Input = """{"topic":"grammar","part":"2"}""" }).Text);
    }

    // Owner's request 2026-11-07: asked to compose with a score open, the chat took that score for
    // "the .lys file you were given" and proposed the new piece over it. A new piece is a new file.
    [Fact]
    public void How_a_new_piece_begins_goes_before_the_composing_guide()
    {
        var session = new AiSession { Random = () => 0 };
        string start = AiGuides.Read("start", 1, session, "Copilot's chat", null);
        Assert.StartsWith("Compose the new piece in Lily# as a NEW .lys file. Never write it into a score that is open, attached or in front", start);
        Assert.Contains("Only an empty .lys, or a file the musician asks in so many words to write the piece into, takes it.", start);
        Assert.DoesNotContain("for the .lys file you were given", start);
        // Named after its title, never a placeholder, and a name not taken (owner's requests 2026-10-29).
        Assert.Contains("Name a new file after the piece's title, in letters, digits and hyphens (a title in another script ", start);
        Assert.Contains("never a placeholder (Composed, Untitled), and a name no file in that folder has yet — check it with the lilysharp_checkName tool (#checkName).", start);
        Assert.DoesNotContain("e.g. Composed.lys", start);
        // …its header, the request and what the AI made of it (owner's requests 2026-10-29).
        Assert.Contains($"\n// Composed in Copilot's chat, {DateTime.UtcNow:yyyy-MM-dd}\n// Asked: <the request>\n// The AI: <the piece you composed, in a sentence or two>\n\noctave absolute\npitch concert\n"
            + "Read the Lily# grammar and the composing guide first (lilysharp_readGuide) unless you have them.\n" + AiGuides.NewPieceSteps(null), start);
        Assert.EndsWith(AiGuides.CompositionHint(() => 0) + "\n", start);
        // "composing" is that and the guide's first part; its next parts the guide alone.
        var guide = AiGuides.Pages(AiGuides.Compose(), AiGuides.PageBytes, AiGuides.PageBytes - AiGuides.StartBytes);
        string composing = AiGuides.Read("composing", 1, session, "Copilot's chat", null);
        Assert.StartsWith(start + "\n" + guide[0] + $"\n\n[Part 1 of {guide.Count} of the composing guide. Read part 2 next: lilysharp_readGuide, topic \"composing\", part 2 — every part before you write.]", composing);
        Assert.StartsWith(guide[1], AiGuides.Read("composing", 2, session, "Copilot's chat", null));
        // Where a piece is composed, as the host says it.
        Assert.Contains("// Composed in Claude Code, ", AiGuides.Read("start", 1, session, "Claude Code", null));
    }

    // Lily#'s tool to propose a piece through, which compiles it: no compiler run by the chat (owner's
    // request 2026-10-29) — the bundled lysc named only for a file written without the tool.
    [Fact]
    public void The_steps_ask_for_the_plan_short_replies_and_the_proposing_tool()
    {
        string steps = AiGuides.NewPieceSteps(null);
        Assert.StartsWith("Before any note, write in your reply the plan the composing guide asks for — its \"Plan before the first note\", ", steps);
        // Owner's report and request 2026-11-08: plan and score in one reply ran past ten minutes and were cut off.
        Assert.Contains("Answer each reply within five minutes, thinking included (roughly 30,000 tokens of thinking): a long think "
            + "can be cut off by the connection, and the whole reply is lost. So think out the plan, not the notes, "
            + "and think each section's notes as you draft that section. Write in short steps, each its own reply — the answer "
            + "to each tool call says the step after it: first the piece's title and the lilysharp_checkName call for its file, ", steps);
        Assert.Contains("then the plan, and the draft begun with the lilysharp_draftScore ", steps);
        Assert.Contains("Propose it, whole, with the lilysharp_proposeScore tool (#proposeScore), giving that path and `draft: true`: it compiles the ", steps);
        Assert.Contains("do not run a compiler yourself, nor anything else in a terminal: Lily#'s tools and your file tools do all a new piece needs. If that tool is not available, write the piece into the file instead.\n", steps);
        Assert.DoesNotContain("on a copy of your text", steps);
        // Owner's report 2026-11-01: the score was handed to invoke_canvas_action.
        Assert.Contains("Call that tool directly, by its own name, never through a canvas action or another tool.\n", steps);
        Assert.Contains("write the piece into the file instead, and check it with `& \"C:\\x\\lysc.exe\" check <file>`.\n", AiGuides.NewPieceSteps(@"C:\x\lysc.exe"));
    }

    // Write a Song over These Chords… (2026-11-26): the steps and the composing guide's word on a song
    // with words — never how a new piece begins.
    [Fact]
    public void The_song_guide_is_its_steps_and_the_composing_guides_song_with_words()
    {
        string compose = Docs("COMPOSE_FOR_LLM.md");
        string? words = AiGuides.GuideItem(compose, "A song with words");
        Assert.NotNull(words);
        Assert.StartsWith("- **A song with words**", words);
        Assert.Contains("**Who sings**", words);
        Assert.DoesNotContain("A song to sing and play yourself", words);   // (to the next item)
        string guide = AiGuides.SongGuide(compose);
        Assert.StartsWith(AiGuides.SongSteps, guide);
        Assert.EndsWith(words, guide);
        Assert.DoesNotContain("as a NEW .lys file", guide);
        Assert.Contains("lilysharp_writePart", AiGuides.SongSteps);
        Assert.Contains("\"first\": true, \"singer\": \"female\"", AiGuides.SongSteps);
        Assert.Contains("\"body\": \"instrument alto\\nlyrics WORDS\"", AiGuides.SongSteps);
        Assert.EndsWith("The composing guide's word on a song with words follows.\n\n", AiGuides.SongSteps);
        Assert.Equal(AiGuides.SongSteps, AiGuides.SongGuide("# nothing here\n"));
        Assert.StartsWith("# Writing a song over a score's chords\n\n", Read("song", 1));
        Assert.StartsWith("# Arranging an accompaniment over a score's chords\n\n", Read("accompaniment", 1));
    }

    // Arrange an Accompaniment… (docs/accompaniment-design.md): the steps and the composing guide's band and style.
    [Fact]
    public void The_accompaniment_guide_is_its_steps_and_the_composing_guides_band_and_style()
    {
        string compose = Docs("COMPOSE_FOR_LLM.md");
        string? band = AiGuides.GuideItem(compose, "A band");
        string? style = AiGuides.GuideItem(compose, "A style named is its rhythm first");
        Assert.NotNull(band);
        Assert.NotNull(style);
        Assert.StartsWith("- **A band**", band);
        Assert.DoesNotContain("One staff only when it is asked for", band);   // (to the next item)
        string guide = AiGuides.AccompanimentGuide(compose);
        Assert.StartsWith(AiGuides.AccompanimentSteps, guide);
        Assert.EndsWith(band + style, guide);
        Assert.DoesNotContain("as a NEW .lys file", guide);
        Assert.Contains("lilysharp_writePart", AiGuides.AccompanimentSteps);
        Assert.Contains("\"part\": \"drums\", \"title\": \"Drums\", \"body\": \"clef percussion\"", AiGuides.AccompanimentSteps);
        Assert.Contains("\"body\": \"instrument bass\\nmidiInstrument \\\"electric bass (finger)\\\"\"", AiGuides.AccompanimentSteps);
        // The grammar section it names is there.
        Assert.Matches(new Regex(@"^## Drums \(`clef percussion`\)", RegexOptions.Multiline), Docs("GRAMMAR_FOR_LLM.md"));
        Assert.Equal(AiGuides.AccompanimentSteps, AiGuides.AccompanimentGuide("# nothing\n"));
    }

    // Owner's request 2026-10-29: six "dramatic string quartets" were all D minor, 4/4, A–B–A, with the
    // same opening — a starting point drawn at random, the request's own word first.
    [Fact]
    public void A_starting_point_names_a_key_a_meter_a_form_and_an_opening_each_drawn_from_its_list()
    {
        Assert.Equal("A starting point for this piece, drawn at random so that not every piece begins alike — write the piece "
            + "so wherever the request itself says nothing of it: whatever the request says (a key, a meter, a form, a length, "
            + "a style) comes first, and a band's music — rock, pop — keeps its 4/4 whatever meter is drawn; it is yours "
            + "alone, unseen by the musician — do not speak of it: "
            + "the key on C, major or minor as the music asks; 4/4; A–B–A; opening with the bass alone for a bar or two.", AiGuides.CompositionHint(() => 0));
        Assert.EndsWith(": the key on F, major or minor as the music asks; 3/4; one section that grows from start to end; opening with a short introduction on the accompaniment's figure.",
            AiGuides.CompositionHint(() => 0.9999));
        Assert.Equal("C", AiGuides.HintTonic(AiGuides.CompositionHint(() => 0)));
        Assert.Equal("F", AiGuides.HintTonic(AiGuides.CompositionHint(() => 0.9999)));
        Assert.Null(AiGuides.HintTonic("no draw here"));
    }

    // Owner's reports 2026-10-29: two "bright waltzes" drew minor keys and fell back on G major — the tonic
    // alone is drawn, all twelve come; rock and pop are nearly always in 4/4, a three only now and then.
    [Fact]
    public void A_starting_point_draws_every_tonic_alone_4_4_most_of_the_time_and_spells_the_flat_minors()
    {
        var random = new Random(1202);
        var hints = Enumerable.Range(0, 2000).Select(_ => AiGuides.CompositionHint(random.NextDouble)).ToList();
        var tonics = hints.Select(h => Regex.Match(h, @"the key on ([A-G][♯♭]?), major or minor as the music asks( \(its minor written as [A-G]♯ minor\))?;").Groups[1].Value).ToHashSet();
        Assert.Equal(12, tonics.Count);
        Assert.DoesNotContain(hints, h => Regex.IsMatch(h.Replace("major or minor as the music asks;", ""), "major;|minor;"));
        var meters = hints.Select(h => Regex.Match(h, @"; (\d+/\d+); ").Groups[1].Value).ToList();
        Assert.True(meters.Count(m => m == "4/4") > 1000);
        Assert.True(meters.Count(m => m == "3/4") < 400);
        // D♭'s and A♭'s minors are written C♯ and G♯ (owner's review 2026-10-30: D♭ minor, every A a B𝄫).
        Assert.Contains(hints, h => h.Contains("the key on D♭, major or minor as the music asks (its minor written as C♯ minor);"));
        Assert.True(hints.Distinct().Count() > 1);
    }

    // Owner's trial 2026-10-30: read twice, the guide drew F and then E♭, and the piece came in E minor.
    [Fact]
    public void One_draw_a_piece_however_often_the_guide_is_read_and_the_next_piece_draws_its_own()
    {
        double next = 0;
        var session = new AiSession { Random = () => next };
        string first = AiGuides.Read("start", 1, session, "Copilot's chat", null);
        next = 0.9999;
        Assert.Equal(first, AiGuides.Read("start", 1, session, "Copilot's chat", null));
        Assert.Equal("C", session.TakeDrawnTonic());
        Assert.Null(session.TakeDrawnTonic());
        Assert.EndsWith(AiGuides.CompositionHint(() => 0.9999) + "\n", AiGuides.Read("start", 1, session, "Copilot's chat", null));
    }

    private static string Read(string? topic, int part) => AiGuides.Read(topic, part, new AiSession(), "Copilot's chat", null);
}
