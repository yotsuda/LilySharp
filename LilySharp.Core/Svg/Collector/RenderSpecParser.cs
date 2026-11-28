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

using System.Collections.Immutable;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Parses render declarations into RenderSpec.
/// </summary>
public static class RenderSpecParser
{
    /// <summary>
    /// A score's NAME — the one word that is the suffix its files take (<c>&lt;input&gt;-NAME</c>),
    /// what <c>--score</c> selects and the value the preview's score picker carries — or empty for
    /// the unnamed score, which writes to the input .lys stem.
    /// </summary>
    /// <remarks>
    /// ⚠️ ONE HOME, and it has to be: the rule was once written out three times — here, in the
    /// language server's picker (<c>ExtractRenderInfo</c>) and in
    /// <c>DuplicateScoreNameValidator</c> — and the copies drifted (2026-09-06, owner report:
    /// a picker entry the renderer could not match, so choosing it drew the FIRST score).
    /// Until 2026-10-09 a quoted string beside the name overrode it; a score has one name now
    /// (LYS0038, docs/anonymous-blocks-design.md §7), so the output name and the selector — two
    /// functions and two <c>RenderSpec</c> fields until then — are this one word.
    /// </remarks>
    public static string NameOf(RenderDeclarationSyntax render) => render.ScoreNameText;

    /// <summary>
    /// What the preview's picker shows for the unnamed score. Parentheses cannot be part of a
    /// name, so no named score can be mistaken for it. It is a LABEL only: the picker sends
    /// back the empty output name, and a caller that names no score gets the unnamed one
    /// (<see cref="Choose"/>).
    /// </summary>
    public const string UnnamedScoreLabel = "(Default)";

    /// <summary>The part of the one-line staff a score of rows alone draws (<see cref="Parse"/>,
    /// docs/row-staff-design.md): no part can be named so — a name takes no parentheses — and
    /// none is declared.</summary>
    public const string AutoStaffPart = "(staff)";

    /// <summary>Whether <paramref name="part"/> is the automatic one-line staff's.</summary>
    public static bool IsAutoStaff(string? part) => part == AutoStaffPart;

    /// <summary>A score's picker label: its name, or <see cref="UnnamedScoreLabel"/>.</summary>
    public static string LabelOf(string scoreName)
        => scoreName.Length > 0 ? scoreName : UnnamedScoreLabel;

    /// <summary>
    /// The score picker's list and its answer, from ONE walk of the render declarations
    /// and the SAME rule the renderer resolves with: every score's display label and
    /// name in document order, plus the index <paramref name="renderName"/>
    /// selects (<see cref="Choose"/>'s policy — a match, else the unnamed score, else the
    /// first; −1 when the file declares none).
    /// </summary>
    /// <remarks>
    /// The client shows the labels, sends back a name, and the renderer resolves
    /// that name with <see cref="MatchesName(string, string)"/> — so the list and
    /// the resolution must come from one rule or a picker entry can name a score the
    /// renderer will not draw. Deliberately does NOT <see cref="Parse"/> the blocks: only
    /// the name decides either answer, and the preview asks this on every keystroke.
    /// </remarks>
    public static (System.Collections.Generic.List<(string Label, string Name)> Scores, int Chosen)
        ScoreIndex(SyntaxTree tree, string? renderName)
    {
        var scores = new System.Collections.Generic.List<(string Label, string Name)>();
        // Render declarations only parse at the top level (Parser.ParseTopLevelItem's
        // ScoreKeyword arm), so the root's children are the whole search space.
        foreach (var node in tree.GetRoot().ChildNodes())
        {
            if (node is not RenderDeclarationSyntax render)
                continue;
            string name = NameOf(render);
            scores.Add((LabelOf(name), name));
        }

        int chosen = ChooseIndex(scores.Count, i => scores[i].Name, renderName);
        return (scores, chosen);
    }

    /// <summary>
    /// The selection policy, ONE HOME for <see cref="ScoreIndex"/>, <see cref="Choose"/> and
    /// <see cref="ChooseDeclared"/>: the first score <paramref name="renderName"/> matches;
    /// else — no name, or a stale one — the unnamed score; else the first. −1 for none.
    /// </summary>
    /// <remarks>
    /// "Else the unnamed score" is what makes the empty name mean the default: the picker
    /// sends <c>""</c> for <c>(Default)</c>, and a file may declare its unnamed score after a
    /// named one (until 2026-10-09 the empty name took the FIRST score, so a book that wrote
    /// <c>score tab</c> above <c>score</c> could not show its default).
    /// </remarks>
    private static int ChooseIndex(int count, Func<int, string> nameAt, string? renderName)
    {
        if (count == 0)
            return -1;
        if (!string.IsNullOrEmpty(renderName))
            for (int i = 0; i < count; i++)
                if (MatchesName(nameAt(i), renderName!))
                    return i;
        for (int i = 0; i < count; i++)
            if (nameAt(i).Length == 0)
                return i;
        return 0;
    }

    /// <summary>
    /// Parses a RenderDeclarationSyntax into a RenderSpec.
    /// </summary>
    public static RenderSpec? Parse(RenderDeclarationSyntax render)
    {
        var items = new List<RenderItemSpec>();
        var headerOverrides = new List<MetadataDeclarationSyntax>();
        var textOverrides = new List<MarkdownTextSyntax>();
        var midiOnlyParts = new List<string>();
        FontDeclarationSyntax? fontsRef = null;
        PaperDeclarationSyntax? paperRef = null;
        LayoutDeclarationSyntax? layoutRef = null;
        MixDeclarationSyntax? mixRef = null;

        // Header: `score [Name] [transpose …]`. The name is the score's own — also the output
        // suffix and the `--score <name>` selector (NameOf); the form it plays is a `form` item
        // in its body (RenderDeclarationSyntax.PlayedForm).
        var name = NameOf(render);

        // The parts this score ALSO puts on a notation staff — the tab default reads it.
        // ⚠️ IT IS BUILT BEFORE THE LOOP ON PURPOSE: the rule is about the SCORE, and a
        // `tab` written above the `staff` it pairs with has to answer the same as one
        // written below it. Walking the items twice is how a per-item parse asks a
        // whole-score question without depending on order.
        var staffParts = StaffRenderedParts(render);

        // Parse render items
        // ⚠️ DESCENDANTS, SO EVERY ITEM A GROUP HOLDS IS REACHED TWICE: once here and once by
        // ParseGrandStaff, which builds the group from its members. Every case that can be a
        // group member therefore carries the IsInsideGrandStaff guard. Without it a
        // `staffGroup { condensedStaff { fl1 fl2 } staff ob }` engraves the condensed staff
        // twice — inside the bracket and again as a loose staff — with no error. Pinned by
        // NestedGroupMemberTests: stripping the condensed and combined guards reddens five of
        // its tests (session 376, poisoned and restored).
        foreach (var child in render.DescendantNodes())
        {
            switch (child)
            {
                case GrandStaffRenderSyntax grandStaff when !IsInsideGrandStaff(grandStaff):
                    items.AddRange(GroupItems(grandStaff));
                    break;

                case CondensedStaffRenderSyntax condensed when !IsInsideGrandStaff(condensed):
                    items.Add(ParseCondensedStaff(condensed));
                    break;

                case CombinedStaffRenderSyntax combined when !IsInsideGrandStaff(combined):
                    items.Add(ParseCombinedStaff(combined));
                    break;

                case StaffRenderSyntax staff when !IsInsideGrandStaff(staff) && !staff.Hidden:
                    var staffSpec = ParseStaff(staff);
                    if (staffSpec != null)
                        items.Add(new SingleStaffSpec(staffSpec));
                    break;

                case TabRenderSyntax tab when !tab.Hidden:
                    var tabSpec = ParseTab(tab, staffParts);
                    if (tabSpec != null)
                        items.Add(tabSpec);
                    // `tab bass click` with a part named bass: the word after the part is a
                    // MIDI-only part, exactly as the bare MidiPartRender item below.
                    if (tab.MidiOnlyPartToken is { } midiOnly)
                        midiOnlyParts.Add(midiOnly.Text);
                    break;

                case OssiaRenderSyntax ossia:
                    var ossiaSpec = ParseOssia(ossia);
                    if (ossiaSpec != null)
                        items.Add(ossiaSpec);
                    break;

                case ChordRowRenderSyntax chordRow:
                    // `chords prog plays rhythm` (owner's decision 2026-11-01) says how the row
                    // SOUNDS — the MIDI strikes its chords at the strokes — and draws nothing of
                    // the strokes: the one-line staff is the score's own `strokes rhythm` item.
                    items.Add(new ChordRowSpec(chordRow.PartName, ParseChordMode(chordRow.DisplayModeText))
                        { For = chordRow.ForTarget, Plays = chordRow.PlaysTarget });
                    break;

                // A row inside a group body belongs to the group (ParseGrandStaff
                // folds it into the staff above), same guard as the staff case.
                case LyricsRowRenderSyntax lyricsRow when !IsInsideGrandStaff(lyricsRow):
                    items.Add(new LyricsRowSpec(lyricsRow.PartName, RowTarget(lyricsRow)) { SourceStart = lyricsRow.Span.Start });
                    break;

                // A bare part name: the MIDI-only row (GRAMMAR §7 PartRef). It draws nothing,
                // so it is not an item; it is kept beside them for the one reader that asks
                // which parts the score SOUNDS (RenderSpec.SoundingPartNames).
                case MidiPartRenderSyntax midiPart:
                    midiOnlyParts.Add(midiPart.PartName.Text);
                    break;

                // `title` / `composer` inside the score block: this score's own
                // header, applied over the file's when it is collected.
                case MetadataDeclarationSyntax meta:
                    headerOverrides.Add(meta);
                    break;

                // A fenced text inside the score block: this score's own, over the file's
                // for the same place.
                case MarkdownTextSyntax text:
                    textOverrides.Add(text);
                    break;

                // `fonts NAME [{ … }]` / `paper NAME [{ … }]` / a bare `fonts { … }`: this
                // score's reference to a named top-level block, or its override of the default.
                // The LAST wins, like every repeated single-value setting (the validator names the
                // earlier ones).
                case FontDeclarationSyntax fonts:
                    fontsRef = fonts;
                    break;

                case PaperDeclarationSyntax paper:
                    paperRef = paper;
                    break;

                case LayoutDeclarationSyntax layout:
                    layoutRef = layout;
                    break;

                case MixDeclarationSyntax mix:
                    mixRef = mix;   // the LAST one wins (MixValidator warns about the others)
                    break;
            }
        }

        // SCORE = A VERTICAL STACK OF BANDS (user decision, 2026-08-19, closed
        // before the first tag): a row standing NEXT TO the staff it belongs to IS
        // that staff's attachment. The association is written at the definition
        // (`sings`); the score only orders the
        // bands; adjacency + affinity decide the gluing — a bound `lyrics` row
        // directly BELOW its staff folds under it (LilyPond's Lyrics,
        // staff-affinity UP), and several in a run stack as verses. A row whose
        // binding is NOT the adjacent staff's part keeps its place as an
        // independent band (a part sheet carrying another part's words), and an
        // unbound lyrics row stays the even-spread lead-sheet row. A CHORDS row
        // needs no folding: the row already is the LilyPond-ported adhesion
        // (see FoldAdjacentRows' remarks).
        // LILYPOND-REF: ly/engraver-init.ly:648-658 Lyrics nonstaff-relatedstaff-spacing,
        // staff-affinity UP — a LilyPond score is exactly this vertical list, and
        // the gluing is the affinity, not a clause.
        // `staff bass click` / `ossia bass click` beside a part named bass: the word after the
        // part is a MIDI-only part (StaffTargets), exactly as the bare item and the tab's — read
        // here for every such item, a group's members included.
        foreach (var node in render.DescendantNodes())
            if (((node as StaffRenderSyntax)?.MidiOnlyPartToken ?? (node as OssiaRenderSyntax)?.MidiOnlyPartToken)
                is { } staffMidiOnly)
                midiOnlyParts.Add(staffMidiOnly.Text);

        // LILYSHARP-OWN: a score of rows alone draws a one-line staff they stand on (owner's
        // decision 2026-11-15, docs/row-staff-design.md; LilyPond sets ChordNames and Lyrics alone): placed as `staff (staff) as lines 1` would be,
        // above the first lyrics row, else last. It is no declaration and no text — the page,
        // MusicXML and MIDI read it here; the LilyPond twin writes it from IsAutoStaff.
        if (items.Count > 0 && items.All(i => i is ChordRowSpec or LyricsRowSpec))
        {
            int at = items.FindIndex(i => i is LyricsRowSpec);
            items.Insert(at < 0 ? items.Count : at, new SingleStaffSpec(new StaffSpec(
                ClefType.Treble, AutoStaffPart, Lines: 1, NameSuppressed: true, WithLyrics: [])));
        }

        FoldAdjacentRows(render, items);

        // …and where every staff may be hidden (each `as removeEmpty`) beside rows, the same
        // one-line staff stands in for them: shown in a system only where they all are hidden
        // (Staff.StandIn, HaraKiri), so such a system looks as a score of rows alone does
        // (owner's request 2026-11-20: a chord chart with `tab bass as removeEmpty true` — the
        // systems the tab left had no line under the chords). Last, and after the fold: a row
        // folds into the staff below it, and the stand-in is no staff a row may fold into.
        if (StandsInFor(items))
            items.Add(new SingleStaffSpec(new StaffSpec(
                ClefType.Treble, AutoStaffPart, Lines: 1, NameSuppressed: true, WithLyrics: [],
                RemoveEmpty: true, RemoveFirst: true) { StandIn = true }));

        ApplyEnsembleDefault(items);

        var scoreTranspose = render.Transpose is { } t
            ? LilySharp.Core.Semantics.PartTranspose.ReadProperty(t)
            : null;

        // The form this score plays — its own, the one it names, else the file's default.
        var form = render.PlayedForm;

        return new RenderSpec(name, [.. items], scoreTranspose, form,
            [.. headerOverrides], fontsRef, paperRef,
            ScoreConcert: LilySharp.Core.Semantics.ConcertPitch.ScoreMode(render),
            LayoutRef: layoutRef,
            MixRef: mixRef,
            MidiOnlyParts: [.. midiOnlyParts],
            StaffPitch: LilySharp.Core.Semantics.ConcertPitch.StaffModes(render),
            HiddenStaves: HiddenStavesOf(render),
            SourceStart: render.Span.Start,
            TextOverrides: [.. textOverrides])
        {
            SilentChordRows = [.. render.DescendantNodes<ChordRowRenderSyntax>().Where(r => r.IsSilent).Select(r => r.PartName).Distinct()],
        };
    }

    /// <summary>Whether the score's staves may all be hidden beside its rows: it has a chords or
    /// lyrics row, and every staff-like item is a single staff or a tab written
    /// <c>as removeEmpty</c> (a group, an ossia or a staff that never hides keeps a line on every
    /// system already).</summary>
    private static bool StandsInFor(List<RenderItemSpec> items)
    {
        bool rows = false, staves = false;
        foreach (var item in items)
        {
            switch (item)
            {
                case ChordRowSpec or LyricsRowSpec: rows = true; break;
                case SingleStaffSpec { Staff.RemoveEmpty: true } s when !IsAutoStaff(s.Staff.VoiceName): staves = true; break;
                case TabStaffSpec { Staff.RemoveEmpty: true }: staves = true; break;
                case SingleStaffSpec or TabStaffSpec or GrandStaffRenderSpec or CondensedStaffSpec
                    or CombinedStaffSpec or OssiaStaffSpec:
                    return false;
            }
        }
        return rows && staves;
    }

    /// <summary>
    /// The part a score's lyrics row is printed on: its <c>on</c>, else the nearest staff above it,
    /// passing over lyrics and chords rows, a <c>hidden</c> staff counted; null when none stands
    /// above or a staff of several parts does (docs/lyrics-singer-design.md §4). With no staff above,
    /// a named row follows the one part that names its track (§10).
    /// </summary>
    internal static string? RowTarget(LyricsRowRenderSyntax row)
    {
        if (row.SingsTarget is { } written)
            return written;
        // A singer's words (`lyrics carol`) follow the singer's own notes: the part made of her lines.
        if (row.IsSingerWords)
            return Music.LyricSinger.PartOfSinger(row, row.NameToken!.Text);
        SyntaxNode root = row;
        while (root.Parent != null)
            root = root.Parent;
        if (SungStaffAbove(row, out bool severalParts) is { } above)
            return above;
        if (row.NameToken == null)
            return Music.LyricBindings.TargetOf(root, row.PartName);
        return severalParts ? null : Music.LyricBindings.OnlyPartNaming(root, row.PartName);
    }

    /// <summary>
    /// The staff above a row that writes no <c>on</c> sings: <see cref="NearestStaffAbove"/>, unless
    /// that part writes no music at all (<c>part l { }</c> + <c>staff l as lines 1</c> beside a
    /// chord row, owner's book "My Life (chord).lys"). Such a staff takes the rows' bars
    /// (MeasureCollector.GiveBlankStavesTheRowsBars) and has no note for a word to stand on — the
    /// row folded under it and every syllable vanished, silently (HANDOFF §1.1 session 1281,
    /// Lab p1281/row/tempo2.png). It stays the even-spread row instead, as under the automatic
    /// one-line staff. A written <c>on l</c> still binds.
    /// </summary>
    internal static string? SungStaffAbove(LyricsRowRenderSyntax row, out bool severalParts)
    {
        var above = NearestStaffAbove(row, out severalParts);
        if (above == null)
            return null;
        SyntaxNode root = row;
        while (root.Parent != null)
            root = root.Parent;
        return PartWritesNoMusic(root, above) ? null : above;
    }

    /// <summary>True when no declaration of <paramref name="part"/> holds a section or a music
    /// block — its header properties at most. Deliberately coarse: an empty
    /// <c>section A { }</c> counts as music, so a part that writes anything keeps its words.</summary>
    private static bool PartWritesNoMusic(SyntaxNode root, string part)
    {
        bool declared = false;
        foreach (var n in root.SitesOfKinds(Editing.PartReferenceFinder.DeclaringKinds))
        {
            if (Editing.PartReferenceFinder.DeclaredName(n)?.Text != part)
                continue;
            if (n is PartBlockSyntax)
                return false;
            declared = true;
            foreach (var d in n.DescendantNodes())
                if (d is SectionDeclarationSyntax or MusicBlockSyntax)
                    return false;
        }
        return declared;
    }

    /// <summary>The nearest staff above <paramref name="row"/> among its siblings, and whether what
    /// stands there is a staff of several parts (no answer, and an error without an <c>on</c>).</summary>
    internal static string? NearestStaffAbove(LyricsRowRenderSyntax row, out bool severalParts)
    {
        string? found = null;
        severalParts = false;
        if (row.Parent is not { } parent)
            return null;
        foreach (var member in parent.ChildNodes())
        {
            if (ReferenceEquals(member, row))
                break;
            switch (member)
            {
                case StaffRenderSyntax staff:
                    found = staff.PartName;
                    severalParts = false;
                    break;
                case TabRenderSyntax tab:
                    found = tab.PartToken?.Text ?? SyntaxFacts.UnnamedPartName;
                    severalParts = false;
                    break;
                case GrandStaffRenderSyntax group:
                    found = group.ChildNodes().OfType<StaffRenderSyntax>().LastOrDefault() is { } last
                        ? last.PartName
                        : null;
                    severalParts = found == null;
                    break;
                case CondensedStaffRenderSyntax or CombinedStaffRenderSyntax:
                    found = null;
                    severalParts = true;
                    break;
            }
        }
        return found;
    }

    /// <summary>The score's <c>staff PART hidden</c> items, a group's members included.</summary>
    private static ImmutableArray<HiddenStaffSpec> HiddenStavesOf(RenderDeclarationSyntax render)
    {
        var hidden = ImmutableArray.CreateBuilder<HiddenStaffSpec>();
        foreach (var node in render.DescendantNodes())
            if (node is StaffRenderSyntax { Hidden: true } staff)
                hidden.Add(new HiddenStaffSpec(staff.PartName, staff.SoundsToken?.Text));
            else if (node is TabRenderSyntax { Hidden: true } tab)
                hidden.Add(new HiddenStaffSpec(tab.PartToken?.Text ?? SyntaxFacts.UnnamedPartName, tab.SoundsToken?.Text));
        return hidden.ToImmutable();
    }

    /// <summary>
    /// Folds bound lyrics rows into their staff's attachment, in place — the
    /// reading that makes a score a VERTICAL STACK OF BANDS (see the caller's
    /// remark): a <c>lyrics NAME</c> row immediately BELOW the staff whose part
    /// it sings becomes an attached verse (of a group, the LAST staff — the one
    /// the row stands directly below), and a RUN of such rows stacks as verses
    /// in written order. MEASURED (2026-08-19, scratch/p216/pins): the folded
    /// row renders BYTE-IDENTICAL (modulo data-pos) to the old attachment
    /// clause on all three priority-stack pins, so the fold is the whole port —
    /// the two spellings were already one mechanism.
    /// </summary>
    /// <remarks>
    /// A CHORDS row glues DOWN, and WHICH machinery carries it follows the regime,
    /// because each was ported and measured separately:
    /// <list type="bullet">
    /// <item>A LEADING chords row (no staff-like item above it) stays a ROW — the
    /// loose-chain port: <c>lyrics.chord-row.between-systems.*</c> measured
    /// LilyPond putting the system-opening row INTO the lyric chain
    /// (page-layout-problem.cc:948-990, ported 2026-07-27, residuals are font
    /// terms only), and folding it into the attached-chords engraver MOVES that
    /// geometry away from LilyPond (measured: residual −0.002157 → +0.030400).</item>
    /// <item>An INTERIOR chords row (a staff-like item above it, a staff or tab
    /// below) folds into the staff below as its attached symbols — the engraver
    /// port: the between-staves band placement reads no up-skyline, so an
    /// unfolded interior row sat ON the rest another voice pushed out of the
    /// staff below (ChordRowOnALowerStaff_ClearsARest…, measured 2026-08-19),
    /// while the attached engraver's reservation clears it.</item>
    /// </list>
    /// Deliberately NOT folded, so each keeps its current reading:
    /// <list type="bullet">
    /// <item>A lyrics row after a staff it does not sing — an independent band at
    /// its written place (the part sheet carrying another part's words).</item>
    /// <item>An unbound lyrics row — the even-spread lead-sheet row.</item>
    /// <item>A lyrics row after a tab staff: the attachment plumbing has never
    /// engraved syllables under a tab (the old clause grammar could not spell it),
    /// so the row stays a band rather than exercising an untrodden path.</item>
    /// <item>An interior chords row whose next item already carries chords, or is
    /// a group/condensed/combined item — it keeps its band.</item>
    /// <item>An intervening non-row item (an ossia, a condensed/combined staff)
    /// closes the lyrics fold window — the band between breaks adjacency.</item>
    /// </list>
    /// The binding walks are CWT-cached per tree (<see cref="Music.LyricBindings"/>),
    /// and a score with no rows never reaches them — the per-keystroke spec parse
    /// (IncrementalCompiler) pays two O(items) scans and nothing else.
    /// </remarks>
    private static void FoldAdjacentRows(RenderDeclarationSyntax render, List<RenderItemSpec> items)
    {
        SyntaxNode root = render;
        while (root.Parent != null)
            root = root.Parent;

        // Interior chords rows glue DOWN into the staff below (see remarks).
        bool seenStaffLike = false;
        for (int i = 0; i < items.Count; i++)
        {
            bool staffLike = items[i] is SingleStaffSpec or TabStaffSpec
                or GrandStaffRenderSpec or CondensedStaffSpec or CombinedStaffSpec;
            if (items[i] is ChordRowSpec row && seenStaffLike && i + 1 < items.Count)
            {
                switch (items[i + 1])
                {
                    case SingleStaffSpec { Staff.WithChords: null } s:
                        items[i + 1] = new SingleStaffSpec(s.Staff with
                        { WithChords = row.PartName, ChordDisplay = row.DisplayMode, ChordFor = row.For, ChordPlays = row.Plays });
                        items.RemoveAt(i);
                        i--;
                        continue;
                    case TabStaffSpec { WithChords: null } tab:
                        items[i + 1] = tab with
                        { WithChords = row.PartName, ChordDisplay = row.DisplayMode, ChordFor = row.For };
                        items.RemoveAt(i);
                        i--;
                        continue;
                }
            }
            seenStaffLike |= staffLike;
        }

        // Lyrics glue UP. `open` is the staff-like item still accepting verses;
        // a fold keeps it open (the next row is the next verse), anything that
        // is not a folding row moves or closes it.
        int open = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is LyricsRowSpec row && open >= 0
                && PartOfFoldTarget(items[open]) is { Length: > 0 } part
                && RowBindsToPart(root, row.PartName, row.Sings, part))
            {
                items[open] = AddFoldedVerse(root, items[open], row.PartName, row.Sings);
                items.RemoveAt(i);
                i--;
                continue;
            }
            open = items[i] is SingleStaffSpec or GrandStaffRenderSpec ? i : -1;
        }
    }

    /// <summary>The part a lyrics row below <paramref name="item"/> would sing:
    /// a single staff's part, or a group's LAST staff's (the one the row stands
    /// directly below). Null = not a fold target.</summary>
    private static string? PartOfFoldTarget(RenderItemSpec item) => item switch
    {
        SingleStaffSpec s => s.Staff.VoiceName,
        // A group whose last member is a condensed or combined staff is NOT a target, for
        // the reason a loose condensed staff is not one: that staff carries several parts.
        GrandStaffRenderSpec g when g.GrandStaff.Members is { Length: > 0 } ms
            && ms[^1] is SingleStaffSpec last => last.Staff.VoiceName,
        _ => null,
    };

    /// <summary>
    /// Whether ONE placed row of the named lyrics track belongs to the named
    /// part — the SAME rule the group validator applies (LyricSingsValidator):
    /// the row's resolved <c>sings</c> target (its own, else the definition's
    /// default — <see cref="Music.LyricBindings.TargetOfRow"/>) naming the part
    /// or one of its voices binds. A track's name binds nothing (owner's decision 2026-11-10).
    /// </summary>
    /// <param name="rowSings">The row's own <c>sings</c> target, null when the
    /// row writes none.</param>
    internal static bool RowBindsToPart(SyntaxNode root, string track, string? rowSings, string part)
    {
        var voices = Music.LyricBindings.VoicesOfPart(root, part);
        return Music.LyricBindings.TargetOfRow(root, track, rowSings) is { } sings
            && (string.Equals(sings, part, StringComparison.Ordinal) || voices.Contains(sings));
    }

    private static RenderItemSpec AddFoldedVerse(SyntaxNode root, RenderItemSpec item, string track, string? rowSings)
        => item switch
        {
            SingleStaffSpec s => new SingleStaffSpec(WithFoldedVerse(root, s.Staff, track, rowSings)),
            GrandStaffRenderSpec g when g.GrandStaff.Members is { Length: > 0 } ms
                && ms[^1] is SingleStaffSpec last => new GrandStaffRenderSpec(g.GrandStaff with
            {
                Members = ms.SetItem(ms.Length - 1,
                    new SingleStaffSpec(WithFoldedVerse(root, last.Staff, track, rowSings))),
            }),
            _ => item,
        };

    /// <summary>
    /// The staff with one more folded verse — the ONE writer of
    /// <see cref="StaffSpec.WithLyrics"/> for both folds (top level and inside a group),
    /// so the verse and the voice it sings are recorded together. A row whose resolved
    /// <c>sings</c> (<see cref="Music.LyricBindings.TargetOfRow"/>) names one of the
    /// part's VOICES is that voice's verse (<see cref="StaffSpec.VerseVoices"/>): the same
    /// answer <see cref="RowBindsToPart"/> folded it by. Until session 803 only the fold
    /// read the target and the collector bound the verse by track name alone, so
    /// <c>lyrics en sings alt</c> stood under the staff at the FIRST voice's rhythm.
    /// </summary>
    internal static StaffSpec WithFoldedVerse(SyntaxNode root, StaffSpec staff, string track, string? rowSings)
    {
        var verses = (staff.WithLyrics.IsDefault ? ImmutableArray<string>.Empty : staff.WithLyrics).Add(track);
        return Music.LyricBindings.TargetOfRow(root, track, rowSings) is { } sings
            && Music.LyricBindings.VoicesOfPart(root, staff.VoiceName).Contains(sings)
            ? staff with
            {
                WithLyrics = verses,
                VerseVoices = (staff.VerseVoices.IsDefault
                    ? ImmutableArray<(string Track, string Voice)>.Empty
                    : staff.VerseVoices).Add((track, sings)),
            }
            : staff with { WithLyrics = verses };
    }

    /// <summary>
    /// Finds the first render declaration in a syntax tree.
    /// </summary>
    public static RenderSpec? FindFirst(SyntaxTree tree)
    {
        foreach (var node in tree.GetRoot().ChildNodes())
        {
            if (node is RenderDeclarationSyntax render)
            {
                var spec = Parse(render);
                if (spec != null)
                    return spec;
            }
        }
        return null;
    }

    /// <summary>
    /// Finds all score-type render declarations in a syntax tree.
    /// </summary>
    public static IReadOnlyList<RenderSpec> FindAll(SyntaxTree tree) => FindAll(tree.GetRoot());

    /// <summary>Finds all score-type render declarations under a tree's root.</summary>
    public static IReadOnlyList<RenderSpec> FindAll(SyntaxNode root)
    {
        var specs = new List<RenderSpec>();
        foreach (var node in root.ChildNodes())
        {
            if (node is RenderDeclarationSyntax render)
            {
                var spec = Parse(render);
                if (spec != null)
                    specs.Add(spec);
            }
        }
        return specs;
    }

    /// <summary>
    /// <see cref="FindAll(SyntaxTree)"/> with each spec's declaration beside it — for a caller that
    /// hands the score itself on (the LilyPond twin reads its staves and plans from the
    /// declaration), where the spec's <c>Form</c> cannot tell apart two scores of one form.
    /// </summary>
    public static IReadOnlyList<(RenderDeclarationSyntax Declaration, RenderSpec Spec)> FindAllDeclared(SyntaxTree tree)
    {
        var scores = new List<(RenderDeclarationSyntax, RenderSpec)>();
        foreach (var node in tree.GetRoot().ChildNodes())
        {
            if (node is RenderDeclarationSyntax render && Parse(render) is { } spec)
                scores.Add((render, spec));
        }
        return scores;
    }

    /// <summary><see cref="FindByName"/> with the spec's declaration beside it
    /// (<see cref="FindAllDeclared"/> says why).</summary>
    public static (RenderDeclarationSyntax Declaration, RenderSpec Spec)? FindDeclaredByName(SyntaxTree tree, string name)
    {
        foreach (var node in tree.GetRoot().ChildNodes())
        {
            if (node is RenderDeclarationSyntax render && Parse(render) is { } spec && MatchesName(spec, name))
                return (render, spec);
        }
        return null;
    }

    /// <summary>The single part the score being played engraves, or null when it names
    /// none or several (two parts means the page draws the same music in two registers,
    /// and a single stream cannot be both).</summary>
    /// <remarks>
    /// The spec is <paramref name="score"/> when the caller named one; otherwise the one
    /// whose form is <paramref name="form"/> — the form being played, so
    /// <c>lysc midi --score movement2</c> attributes by movement 2's staves — else the
    /// first. ⚠️ Not <c>?? default</c> on the parts: a DEFAULT ImmutableArray throws on
    /// Length, and a file with no <c>score</c> block at all is the ordinary case that
    /// reaches here (4 books of the 566 crashed on it before the null return below).
    /// ONE HOME on purpose (2026-08-26): this lived as two private near-copies in
    /// MidiExporter and MusicXmlExporter, already one comment-drift apart.
    /// </remarks>
    public static string? SingleEngravedPart(
        SyntaxTree tree, RenderSpec? score, FormDeclarationSyntax? form)
    {
        var spec = PlayedSpec(tree, score, form);
        if (spec == null) return null;
        var parts = spec.EngravedPartNames;
        // The automatic one-line staff owns no music: bare section music stays nobody's.
        return parts.Length == 1 && !IsAutoStaff(parts[0]) ? parts[0] : null;
    }

    /// <summary>
    /// The score being PLAYED: <paramref name="score"/> when the caller named one; else the one
    /// whose form is <paramref name="form"/> (the form being played); else the file's first;
    /// null when the file has none. ONE HOME for <see cref="SingleEngravedPart"/>, the MIDI's
    /// sounding chord rows and the MusicXML's harmonies (<see cref="PlacedChordRows"/>).
    /// </summary>
    public static RenderSpec? PlayedSpec(SyntaxTree tree, RenderSpec? score, FormDeclarationSyntax? form)
    {
        if (score != null)
            return score;
        var played = form ?? Semantics.ScoreForms.Primary(tree.GetRoot());
        RenderSpec? first = null;
        foreach (var s in FindAll(tree))
        {
            first ??= s;
            if (played != null && ReferenceEquals(s.Form, played))
                return s;
        }
        return first;
    }

    /// <summary>
    /// The chord tracks <paramref name="spec"/> PLACES — its <c>chords NAME</c> rows and its
    /// staves' attached chord parts. Only these sound in the MIDI (owner decision 2026-09-25)
    /// and write MusicXML <c>&lt;harmony&gt;</c> (owner decision 2026-09-29): a chord track no
    /// score shows is a sketch, not part of the piece. Empty for no score.
    /// </summary>
    public static HashSet<string> PlacedChordRows(RenderSpec? spec)
    {
        var rows = new HashSet<string>(StringComparer.Ordinal);
        if (spec == null)
            return rows;
        foreach (var item in spec.Items)
            if (item is ChordRowSpec chordRow)
                rows.Add(chordRow.PartName);
        foreach (var binding in spec.GetVoiceBindings())
            if (binding.WithChords is { } attached)
                rows.Add(attached);
        return rows;
    }

    /// <summary>
    /// Finds a render declaration by name, output filename, or filename without extension.
    /// </summary>
    public static RenderSpec? FindByName(SyntaxTree tree, string name)
    {
        foreach (var node in tree.GetRoot().ChildNodes())
        {
            if (node is RenderDeclarationSyntax render)
            {
                var spec = Parse(render);
                if (spec != null && MatchesName(spec, name))
                    return spec;
            }
        }
        return null;
    }

    /// <summary>Whether <paramref name="name"/> selects <paramref name="spec"/>. The name-match
    /// policy has ONE home: <see cref="FindByName"/>, <see cref="Choose"/> and
    /// <see cref="ScoreIndex"/> read it, so the CLI's <c>--score</c>, the preview's picker and
    /// its render session cannot drift apart.</summary>
    private static bool MatchesName(RenderSpec spec, string name)
        => MatchesName(spec.Name, name);

    /// <summary>The same policy over a score's name alone — for <see cref="ScoreIndex"/>, which
    /// answers the picker without parsing the blocks. ⚠️ The name IS the output name now (one name
    /// since 2026-10-09), so the old arms that matched a separate output file, with or without
    /// its extension, are gone with the second name.</summary>
    public static bool MatchesName(string scoreName, string name)
        => string.Equals(scoreName, name, StringComparison.Ordinal);

    /// <summary>
    /// The render-selection policy of <see cref="SvgGenerator.Generate(SyntaxTree, Renderer.SvgRenderOptions, string)"/>,
    /// over an already-parsed spec list (<see cref="ChooseIndex"/>): a name takes the first spec
    /// it matches; no name, or one nothing matches, takes the unnamed score, else the first — a
    /// stale preview selection still shows the default score rather than nothing. Shared by that
    /// full path and by
    /// <see cref="IncrementalCompiler"/> so a named session resolves the SAME spec
    /// the full compile it must byte-match would — and by the language server's playback
    /// and export, so what the preview PLAYS is the score it DRAWS.
    /// </summary>
    public static RenderSpec? Choose(IReadOnlyList<RenderSpec> specs, string? renderName)
    {
        int i = ChooseIndex(specs.Count, k => specs[k].Name, renderName);
        return i >= 0 ? specs[i] : null;
    }

    /// <summary>
    /// <see cref="Choose"/>'s policy with the chosen score's DECLARATION beside its spec —
    /// for a caller that writes one arrangement from one score (the language server's
    /// single export): the midi takes the spec's form and parts, the twin takes the
    /// declaration's staves. Null for a file that declares no score.
    /// </summary>
    public static (RenderDeclarationSyntax Declaration, RenderSpec Spec)? ChooseDeclared(
        SyntaxTree tree, string? renderName)
    {
        var scores = FindAllDeclared(tree);
        int i = ChooseIndex(scores.Count, k => scores[k].Spec.Name, renderName);
        return i >= 0 ? scores[i] : null;
    }

    /// <summary>
    /// <c>condensedStaff { partA partB … }</c> → one staff carrying every named part's
    /// voices. The clef is the one written before the brace (<c>condensedStaff bass { … }</c>),
    /// else the FIRST part's, since a condensed staff has only one and the leading part is the
    /// one whose register the writer put on top. The name and the short name are the strings
    /// written before the brace (<c>condensedStaff "Tpts 1-2" "Tpts" { … }</c>), and there is no
    /// default: unwritten, the staff prints none (owner's decision 2026-11-15).
    /// </summary>
    /// <remarks>
    /// ⚠️ Unlike <see cref="ParseGrandStaff"/> this NEVER returns null. A group of fewer
    /// than two staves is dropped there, and the score then reports "its body declares no
    /// staff" (LYS6002) about a body that plainly declares one — a message that cannot lead
    /// anyone to the real mistake. The arity here is a diagnostic of its own
    /// (CondensedStaffNeedsTwoParts), and the item survives so the rest of the score still
    /// renders.
    /// </remarks>
    private static CondensedStaffSpec ParseCondensedStaff(CondensedStaffRenderSyntax condensed)
    {
        var names = condensed.PartNames.Where(n => n.Length > 0).ToImmutableArray();
        var clef = ClefOfKeyword(condensed.ClefToken)
            ?? (names.Length > 0 ? GetPartClef(condensed, names[0]) : null) ?? ClefType.Treble;
        // An empty string goes through as written: every reader of a staff's name takes it for none.
        return new CondensedStaffSpec(clef, names, condensed.DisplayName, condensed.ShortName);
    }

    /// <summary>
    /// <c>combinedStaff { partA partB }</c> → one staff whose two parts are merged where
    /// they agree. The clef is the FIRST part's, as for a condensed staff.
    /// </summary>
    /// <remarks>
    /// Never returns null, and for the same reason <see cref="ParseCondensedStaff"/> does
    /// not: an item that disappears makes the score report a missing staff about a body
    /// that declares one. The arity is its own diagnostic (CombinedStaffNeedsTwoParts).
    /// </remarks>
    private static CombinedStaffSpec ParseCombinedStaff(CombinedStaffRenderSyntax combined)
    {
        var names = combined.PartNames.Where(n => n.Length > 0).ToImmutableArray();
        var clef = ClefOfKeyword(combined.ClefToken)
            ?? (names.Length > 0 ? GetPartClef(combined, names[0]) : null) ?? ClefType.Treble;
        return new CombinedStaffSpec(clef, names, combined.DisplayName, combined.ShortName);
    }

    /// <summary>
    /// What a group block places: the group, or — of a group with fewer than two staves — what
    /// it holds, ungrouped.
    /// </summary>
    /// <remarks>
    /// ⚠️ UNTIL 2026-11-12 A GROUP OF ONE STAFF PLACED NOTHING: `score { staffGroup { staff fl }
    /// staffGroup { staff vn  staff vc } }` neither drew nor played the flute, and said nothing
    /// (found writing an orchestral score to try the grammar: the winds of a small band are one
    /// player). A bracket needs two staves to be drawn — LilyPond draws none on one
    /// (SystemStartBracket's collapse-height) — but the staff is still the score's.
    /// </remarks>
    private static IEnumerable<RenderItemSpec> GroupItems(GrandStaffRenderSyntax grandStaff)
    {
        var spec = ParseGrandStaff(grandStaff, out var members);
        return spec != null ? [new GrandStaffRenderSpec(spec)] : members;
    }

    private static GrandStaffSpec? ParseGrandStaff(GrandStaffRenderSyntax grandStaff, out List<RenderItemSpec> members)
    {
        members = new List<RenderItemSpec>();

        // Members in written order: `staff`, `condensedStaff` and `combinedStaff` items
        // each open one staff (the same specs the top level builds), and a bound
        // `lyrics NAME` row directly below the PLAIN staff it sings folds into that
        // staff's verses — the same fold FoldAdjacentRows applies outside the
        // braces, which is how a chorale writes words between the staves.
        // A row that sings no adjacent plain staff is dropped here and reported by the
        // validator (LYS6012): a group has no independent band to give it.
        foreach (var member in grandStaff.ChildNodes())
        {
            switch (member)
            {
                case StaffRenderSyntax staff when !staff.Hidden:
                    var staffSpec = ParseStaff(staff);
                    if (staffSpec != null)
                        members.Add(new SingleStaffSpec(staffSpec));
                    break;
                case CondensedStaffRenderSyntax condensed:
                    members.Add(ParseCondensedStaff(condensed));
                    break;
                case CombinedStaffRenderSyntax combined:
                    members.Add(ParseCombinedStaff(combined));
                    break;
                // A grandStaff one level inside a bracket (the parser admits it only there).
                // A nested group of fewer than two staves is its staff, as a top-level one is.
                case GrandStaffRenderSyntax inner:
                    members.AddRange(GroupItems(inner));
                    break;
                case LyricsRowRenderSyntax row when members.Count > 0
                    && members[^1] is SingleStaffSpec above
                    && RowBindsToPart(grandStaff, row.PartName, RowTarget(row), above.Staff.VoiceName):
                    members[^1] = new SingleStaffSpec(
                        WithFoldedVerse(grandStaff, above.Staff, row.PartName, RowTarget(row)));
                    break;
                // Any other row with an `on` stands where it is written, on its own band, at
                // that part's rhythm (docs/lyrics-singer-design.md §9.3) — and so does a row
                // under such a row, which no longer stands directly below its staff.
                case LyricsRowRenderSyntax row
                    when RowTarget(row) is { } target
                      && (row.SingsTarget != null || members is [.., LyricsRowSpec]):
                    members.Add(new LyricsRowSpec(row.PartName, target) { SourceStart = row.Span.Start });
                    break;
            }
        }

        // A staff group requires at least 2 STAVES — counted through its nested groups, so
        // `staffGroup { grandStaff { staff a  staff b } }` is two groups over the same two
        // staves, drawn as written (LilyPond draws both), not an empty bracket. A row is no staff.
        if (new GrandStaffSpec([.. members], StaffGroupType.GrandStaff).StaffCount < 2)
            return null;

        var type = grandStaff.GrandStaffKeyword.Kind switch
        {
            SyntaxKind.StaffGroupKeyword => StaffGroupType.StaffGroup,
            SyntaxKind.ChoirStaffKeyword => StaffGroupType.ChoirStaff,
            _ => StaffGroupType.GrandStaff,
        };
        return new GrandStaffSpec([.. members], type);
    }

    /// <summary>The presentation selectors a staff or ossia item wrote after its one
    /// <c>as</c>: the staff-line count (null when absent or unreadable — the parser already
    /// reported that; the render falls back to five) and hara-kiri (<c>removeEmpty true</c>
    /// hides the staff in rest-only systems but keeps the FIRST, LP <c>\RemoveEmptyStaves</c>;
    /// <c>all</c> hides the first too, <c>\RemoveAllEmptyStaves</c>; <c>false</c> or absent
    /// keeps the staff). LILYPOND-REF: ly/context-mods-init.ly — RemoveEmptyStaves /
    /// RemoveAllEmptyStaves set VerticalAxisGroup.remove-empty (+ remove-first).</summary>
    internal readonly record struct StaffSelectors(int? Lines, bool RemoveEmpty, bool RemoveFirst);

    /// <summary>
    /// What a staff or ossia item's <c>as …</c> selectors (<c>lines N</c>, <c>removeEmpty V</c>,
    /// any order after one <c>as</c>) say — read from the node's one reading
    /// (<see cref="StaffTargets"/>, which also answers the part, so the boundary between the
    /// two is drawn once). The <c>removeEmpty</c> value is read Ordinal: the parser refused any
    /// other spelling (<c>TRUE</c> included) before this reader sees the book.
    /// </summary>
    internal static StaffSelectors SelectorsOf(SyntaxNode item) => SelectorsOf(StaffTargets.Of(item));

    private static StaffSelectors SelectorsOf(StaffTargets.Reading reading)
    {
        int? lines = reading.Lines is { } l
            && int.TryParse(l.Text, out int n)
            && n >= StaffSpec.MinLines && n <= StaffSpec.MaxLines
            ? n : null;
        string? removeEmpty = reading.RemoveEmpty?.Text;
        return new StaffSelectors(lines,
            RemoveEmpty: removeEmpty is "true" or "all",
            RemoveFirst: removeEmpty is "all");
    }

    /// <summary>The clef a <c>staff</c> / <c>ossia</c> item's clef word writes, or null for none.</summary>
    private static ClefType? ClefOfKeyword(SyntaxTokenNode? clef) => clef?.Kind switch
    {
        SyntaxKind.TrebleKeyword => ClefType.Treble,
        SyntaxKind.BassKeyword => ClefType.Bass,
        SyntaxKind.AltoKeyword => ClefType.Alto,
        SyntaxKind.TenorKeyword => ClefType.Tenor,
        SyntaxKind.Treble8Keyword => ClefType.Treble8Below,
        SyntaxKind.Treble8UpKeyword => ClefType.Treble8Above,
        SyntaxKind.SopranoKeyword => ClefType.Soprano,
        SyntaxKind.MezzoSopranoKeyword => ClefType.MezzoSoprano,
        SyntaxKind.BaritoneKeyword => ClefType.Baritone,
        SyntaxKind.Bass8Keyword => ClefType.Bass8Below,
        SyntaxKind.PercussionKeyword => ClefType.Percussion,
        _ => null,
    };

    /// <summary>One home for the staff-item token scan: the sings validator reads
    /// the same (part, with-lyrics) answer the renderer does, never a re-spelling.</summary>
    internal static StaffSpec? ParseStaffSpec(StaffRenderSyntax staff) => ParseStaff(staff);

    private static StaffSpec? ParseStaff(StaffRenderSyntax staff)
    {
        // [~][clef?] part ["display"] [with chords chordPart]; braces skipped.
        // The node's one reading (StaffTargets) of every word: `as lines N removeEmpty V` —
        // the staff-line count and hara-kiri are properties of THIS rendering (the part
        // header carries neither) — and the label.
        var reading = StaffTargets.Of(staff);
        var selectors = SelectorsOf(reading);

        // `staff ~flute` = no instrument-name label for this staff. A strokes staff names nothing
        // unless the item gives it a name: the rhythm is the chord row's, not an instrument's.
        bool nameSuppressed = reading.Tilde != null || (staff.IsStrokes && reading.DisplayName == null);

        // `staff flute "津田さん"` = per-score display-name override.
        string? nameOverride = reading.DisplayName is { } display ? StringLiteral.Value(display.Text) : null;

        // [clef?] part — the node's one reading (StaffTargets): a lone clef word is the part,
        // and a clef word that names a declared part is that part, the word after it a part
        // played to MIDI only (collected in Parse). No word at all is a bare `staff`: the
        // file's unnamed part (SyntaxFacts.UnnamedPartName, 2026-10-09).
        ClefType? explicitClef = ClefOfKeyword(staff.ClefToken);
        // …and a `staff NAME` item's part is the one made of that singer's lines AS THIS SCORE
        // READS THEM (Music.LyricSinger.PartOfItem): the singer's name, or one of the score's own
        // where its own singer lines say what she sings there.
        string voiceName = staff.PartName;

        // No explicit clef in the render block → take it from the part definition.
        ClefType clef = explicitClef ?? GetPartClef(staff, voiceName) ?? ClefType.Treble;
        // Priority: per-score override ("…") > part inline display name > the instrument's
        // own label. A PRESET's printed name ("Alto Saxophone") and the capitalized part
        // name are the ensemble defaults, applied in Parse() once the score's instruments
        // are counted; ~ suppresses the label entirely. An `instrument` that writes its own
        // label (`instrument trumpet "Tpt."`, `instrument "1st Violin"`) or a word that is no
        // preset is the writer's text, printed as written wherever it stands.
        var instrument = GetInstrument(staff, voiceName);
        bool presetOnly = instrument is { } ins && ins.DisplayName == ins.Preset
            && InstrumentDefaults.IsKnownInstrument(ins.Preset);
        string? presetName = presetOnly ? InstrumentDefaults.PrintedName(instrument!.Value.Preset) : null;
        string? instrumentName = nameSuppressed
            ? null
            : nameOverride
              ?? GetPartDisplayName(staff, voiceName)
              ?? (presetOnly ? null : instrument?.DisplayName);

        // Hara-kiri is the score item's `as removeEmpty V` (2026-09-08, user decision;
        // it was a part property until then) — read above with the line count. The
        // part header is not consulted: a `removeEmpty` written there is an unknown
        // property (SymbolCaseValidator), the way `lines` has been since 2026-08-19.
        // A `strokes NAME` item is the one-line staff (2026-11-01) — slash heads on one line, no
        // clef and no key, as `as lines 1` draws — unless the item writes its own count.
        int lines = selectors.Lines ?? (staff.IsStrokes ? 1 : StaffSpec.MaxLines);
        // Piano pedal style (part property `pedal bracket|text|mixed`; default Bracket).
        // It STAYS on the part by the same decision: LilyPond's pedalSustainStyle is a
        // context property a `\set` may write anywhere, a house style rather than a
        // per-score presentation choice.
        var pedalStyle = Staff.ParsePedalStyle(
            GetPartProperty(staff, voiceName, "pedal")?.ToLowerInvariant());
        return new StaffSpec(clef, voiceName, instrumentName,
            RemoveEmpty: selectors.RemoveEmpty,
            RemoveFirst: selectors.RemoveFirst,
            Lines: lines,
            NameSuppressed: nameSuppressed,
            // Empty, not default: readers Assert/iterate without an IsDefault
            // guard. The row fold (FoldAdjacentRows / ParseGrandStaff) is the
            // only writer.
            WithLyrics: ImmutableArray<string>.Empty,
            PedalStyle: pedalStyle,
            WrittenClef: explicitClef,
            PresetName: presetName,
            Sounds: staff.SoundsToken?.Text)
        {
            // The part's short name, for the systems after the first (grammar feedback B6,
            // 2026-10-13) — on the part only; ~ silences it with the long one.
            ShortInstrumentName = nameSuppressed ? null : GetPartShortName(staff, voiceName),
        };
    }

    /// <summary>Maps the `as roman | names` selector text to its mode.</summary>
    /// <remarks>
    /// The <c>_</c> arm is names, and it is NOT the place an unknown word is caught: an
    /// unrecognised selector is an error (LYS2012, <c>ChordDisplayModeValidator</c>), so by
    /// the time a book renders, the only words that reach here are the two above and null.
    /// This arm exists so a book with that error still previews something rather than
    /// throwing — the same "a typo still draws" rule the unresolved-form fallback follows.
    /// ⚠️ It was the only reader of the retired <c>both</c>, and while the validator did not
    /// exist it was also what made the retirement unsafe: `as both` would have kept parsing
    /// and silently become `as names`.
    /// </remarks>
    private static ChordDisplayMode ParseChordMode(string? text) => text?.ToLowerInvariant() switch
    {
        "roman" => ChordDisplayMode.Roman,
        _ => ChordDisplayMode.Names,
    };

    /// <summary>
    /// Whether a tab item is drawn as fret digits only — the PAGE's answer to the style
    /// question, for the LilyPond twin to ask (<c>LilyPondExporter.TabIsNumbersOnly</c>):
    /// an explicit <c>as</c> wins, else a tab beside a notation staff of the same part is
    /// numbers and a lone tab is full (<see cref="ParseTab"/>).
    /// </summary>
    /// <remarks>
    /// ⚠️ ONE HOME. The twin used to read only the explicit word for itself, so a paired
    /// tab with no clause — numbers on the page since the 2026-08-29 decision — was
    /// exported with <c>\tabFullNotation</c>: stems, beams and rests on a tab the page
    /// draws bare, wider columns and taller systems, and a twin that broke its lines
    /// differently from the page for no reason the page could show (session 335, the
    /// A1 of "Le Freak": 6 + 10 against the page's and the hand-written book's 4 + 12).
    /// </remarks>
    internal static bool TabIsNumbersOnly(TabRenderSyntax tab, RenderDeclarationSyntax render)
        => ParseTab(tab, StaffRenderedParts(render))?.NumbersOnly ?? false;

    /// <summary>The page's reading of a tab item — its tuning (the item's own word, else the
    /// part's), and the written→sounding shift it frets against with the item's octave
    /// (<c>as 8vb</c>) folded in — for the twin to ask instead of reading the part alone
    /// (until 2026-10-28 it fretted <c>tab bass5 melody</c> on the part's own tuning).</summary>
    internal static TabStaffSpec? TabSpecOf(TabRenderSyntax tab, RenderDeclarationSyntax render)
        => ParseTab(tab, StaffRenderedParts(render));

    private static TabStaffSpec? ParseTab(TabRenderSyntax tab, HashSet<string> staffParts)
    {
        // [tuning?] part [as numbers|full]. Which word is the part and which the tuning is
        // the NODE's reading (TabRenderSyntax.PartToken / TuningToken): of two words the
        // first is the part when the file declares a part by that name, else the tuning
        // (owner's decision 2026-10-03) — one answer for the page, the twin, the rename and
        // the validator.
        // A bare `tab` (only the keyword, perhaps an `as` selector) renders the file's unnamed
        // part (SyntaxFacts.UnnamedPartName, 2026-10-09).
        // (…or the keyword and a custom tuning: `tab "d, a, d g a d'"`.)
        bool bare = tab.SlotCount == 1 || tab.GetChild(1) is SyntaxTokenNode { Text: "as" }
            || tab.PartToken is null && tab.CustomTuningToken is not null;
        if (tab.PartToken is not { } partToken && !bare) return null;

        // Trailing `as numbers | full` — the tab STYLE selector (parallel to the
        // chord `as roman|names`). `numbers` = fret digits only.
        // ⚠️ ORDINAL. It was OrdinalIgnoreCase, so `as NUMBERS` engraved a numbers-only tab
        // while every other symbol in the language is case-sensitive — the split `removeEmpty`
        // had until 2026-08-19. TabRenderVocabularyValidator refuses the wrong case now, and
        // a reader that still lowercased it would accept what the compiler had just rejected.
        bool? explicitStyle = tab.DisplayModeToken is { } style
            ? string.Equals(style.Text, "numbers", System.StringComparison.Ordinal)
            : null;

        var tuningToken = bare ? tab.CustomTuningToken : tab.TuningToken;
        string voiceName = bare ? SyntaxFacts.UnnamedPartName : tab.PartToken!.Text;

        // Explicit tuning override → the part's `tuning` property → the tuning
        // implied by the part's `instrument` preset → else guitar.
        // The words as written: they are camelCase (`banjoOpenD`), and a differently-cased one
        // is SymbolCaseValidator's error, not a tuning to fold onto one.
        string? tuningName = tuningToken?.Text
            ?? GetPartProperty(tab, voiceName, "tuning")
            ?? InstrumentDefaults.GetTuning(GetInstrument(tab, voiceName)?.Preset);
        // "guitar"/unknown/none all come back as the guitar — Tablature.Tunings
        // is the one reader of these words.
        TuningType tuning = Tablature.Tunings.Parse(tuningName);

        // Carry the part's NOTATION clef: treble_8 marks written-8va
        // (guitar) parts, which the fret calculation shifts down an octave.
        var sourceClef = GetPartClef(tab, voiceName) ?? ClefType.Treble;
        // …and the octave the TAB is played in (`as 8vb`, owner's decision 2026-10-28): where
        // its notes are fretted, never what the part sounds or its staff prints.
        var transposition = ResolvePartTransposition(tab, voiceName, tuning)
            + Semantics.TabRenderVocabularyValidator.OctaveSemitones(tab);
        // …and the file's capo (`capo 2`), which the tab counts its frets FROM: 0 is the capo,
        // as on the diagram over it (found 2026-11-13, grammar evaluation 3: under `capo 2` a
        // `diagram(D x32010)` drew x32010 and the tab under it x54232, and an open low E printed
        // 0 — behind the capo — with "Capo 2" at the head). The notes are written at the pitch
        // they sound, as the chords are, so the capo comes off the shift the frets are read with
        // (as it does for a shape's notes, MidiExporter's and the twin's `shift - Capo`), and
        // every reader of the tab's frets follows: the page, the spacing, MusicXML (whose
        // <capo> says the same), the twin.
        // LILYSHARP-OWN: LilyPond's TabStaff has no capo; standard tablature counts from it.
        var root = (SyntaxNode)tab;
        while (root.Parent != null)
            root = root.Parent;
        // …unless the ITEM says its own (`tab gtr capo 2`, owner-approved 2026-11-13, grammar
        // evaluation 3): this tab is read with that capo — 0 for none — whatever the file's is,
        // and whatever the instrument (a bass too: its writer said so). The notes, the sound
        // and the chord diagrams do not move with it: an item is one edition's, and what a
        // part SOUNDS must not change with the edition (CapoDirective's remarks).
        int capo = Semantics.ItemCapoValidator.CapoOf(tab)
            ?? Tablature.Tunings.CapoOn(tuning, Semantics.CapoDirective.CapoOf(root));
        transposition -= capo;
        // Hara-kiri, as a staff's `as removeEmpty V` (owner's request 2026-11-20: a bass tab
        // under a chord chart, written by ear, hides where it has nothing yet).
        string? removeEmpty = tab.RemoveEmptyToken?.Text;
        var staffSpec = new StaffSpec(sourceClef, voiceName, Sounds: tab.SoundsToken?.Text,
            RemoveEmpty: removeEmpty is "true" or "all", RemoveFirst: removeEmpty is "all");
        // The STYLE: an explicit `as` wins; otherwise the score answers. A tab beside a
        // notation staff of the same part is fret digits only, because that staff already
        // carries the meter, the rests, the dots, the stems and the ties; a tab standing
        // alone has to carry them itself (user decision, 2026-08-29 — see
        // StaffRenderedParts for what counts as "on a notation staff").
        bool numbersOnly = explicitStyle ?? staffParts.Contains(voiceName);
        return new TabStaffSpec(staffSpec, tuning, transposition, numbersOnly) { Capo = capo };
    }

    /// <summary>
    /// Resolves a part's SOUNDING transposition (semitones, excluding the clef octave):
    /// an explicit <c>transposition</c> property (<c>8vb</c> etc.) &gt; the instrument
    /// preset's default (bass = −12, piccolo = +12) &gt; the tuning's default (bass
    /// tunings = −12). This is the single value the tab fret shift and MIDI both read.
    /// </summary>
    private static int ResolvePartTransposition(SyntaxNode node, string partName, TuningType tuning)
    {
        var text = GetPartProperty(node, partName, "transposition");
        if (text != null && InstrumentDefaults.ParseTranspositionSemitones(text) is int ex)
            return ex;
        var instrument = GetInstrument(node, partName)?.Preset;
        return instrument != null
            ? InstrumentDefaults.GetTransposition(instrument)
            : Tablature.Tunings.TuningTransposition(tuning);
    }

    /// <summary>
    /// Ensemble default: with two or more plain staves, each unlabeled staff shows its
    /// part name (capitalized) on the first line — writers opt out per staff with
    /// <c>staff ~flute</c> or rename with <c>staff flute "…"</c>. Solo scores, grand
    /// staves and tabs stay clean. ONE HOME, cut out of <see cref="Parse"/> on 2026-09-09
    /// for the score a Markdown fence used to imply; that implied score is gone (a fence
    /// writes its score since 2026-09-10) and this stays the one place the default is spelt.
    /// </summary>
    /// <remarks>
    /// An <c>instrument</c> PRESET's printed name (<see cref="StaffSpec.PresetName"/>) follows
    /// the same rule, counted by INSTRUMENTS rather than plain staves (owner's decision
    /// 2026-10-11 — until then the preset word printed on every staff, a score of one staff
    /// included): with two or more instruments each unlabelled staff of a preset shows its
    /// name, a member of a staffGroup or choirStaff too; a grandStaff is ONE instrument and
    /// shows a name its members share once (the piano's two hands, "Piano"), which the page
    /// centres across the brace (SharedRenderer.DrawInstrumentNames).
    /// </remarks>
    private static void ApplyEnsembleDefault(List<RenderItemSpec> items)
    {
        int plainStaffCount = items.Count(it => it is SingleStaffSpec);
        bool ensemble = InstrumentCount(items) >= 2;
        for (int ii = 0; ii < items.Count; ii++)
        {
            // VoiceName is empty only when the part name failed to parse (a
            // pitch-like token such as `staff a` / `staff b5` yields a zero-width
            // missing token, reported as a syntax error). Skip auto-labeling it
            // rather than indexing [0] into an empty string and crashing — the
            // diagnostics already surface the real problem.
            if (items[ii] is SingleStaffSpec { Staff: { InstrumentName: null, NameSuppressed: false } st } sss)
            {
                if (ensemble && st.PresetName is { } preset)
                    items[ii] = sss with { Staff = st with { InstrumentName = preset } };
                else if (plainStaffCount >= 2 && st.VoiceName.Length > 0)
                {
                    string defaultName = char.ToUpperInvariant(st.VoiceName[0]) + st.VoiceName[1..];
                    items[ii] = sss with { Staff = st with { InstrumentName = defaultName } };
                }
            }
            else if (ensemble && items[ii] is GrandStaffRenderSpec group)
                items[ii] = new GrandStaffRenderSpec(WithPresetNames(group.GrandStaff));
        }
    }

    /// <summary>How many instruments a score's items engrave: a staff (plain, condensed or
    /// combined) is one, a grandStaff is one, a staffGroup or choirStaff is its members; a
    /// tab, an ossia and a row are none.</summary>
    private static int InstrumentCount(IEnumerable<RenderItemSpec> items) => items.Sum(it => it switch
    {
        SingleStaffSpec or CondensedStaffSpec or CombinedStaffSpec => 1,
        GrandStaffRenderSpec { GrandStaff: { Type: StaffGroupType.GrandStaff } } => 1,
        GrandStaffRenderSpec g => InstrumentCount(g.GrandStaff.Members),
        _ => 0,
    });

    /// <summary>A group's members with their presets' printed names, where a member has no
    /// label of its own; inside a grandStaff a name an earlier member already shows is not
    /// repeated, so the brace carries it once — and a grandStaff one of whose members is named
    /// by the writer takes no preset name at all: the instrument is named, its other hand
    /// is not a second name (owner's report 2026-10-29: `part rh "ピアノ" "Pno."` over an unnamed
    /// `instrument piano-left` printed "ピアノ" and "Piano" one above the other, and "Pno." alone
    /// on the later lines).</summary>
    private static GrandStaffSpec WithPresetNames(GrandStaffSpec group)
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        bool named = group.Type == StaffGroupType.GrandStaff
            && group.Members.Any(m => m is SingleStaffSpec { Staff.InstrumentName: not null });
        var members = group.Members.ToBuilder();
        for (int i = 0; i < members.Count; i++)
        {
            switch (members[i])
            {
                case SingleStaffSpec { Staff: { InstrumentName: { } own } }:
                    shown.Add(own);
                    break;
                case SingleStaffSpec { Staff: { InstrumentName: null, NameSuppressed: false, PresetName: { } preset } st } sss:
                    if (named || group.Type == StaffGroupType.GrandStaff && !shown.Add(preset))
                        break;
                    members[i] = sss with { Staff = st with { InstrumentName = preset } };
                    break;
                case GrandStaffRenderSpec inner:
                    members[i] = new GrandStaffRenderSpec(WithPresetNames(inner.GrandStaff));
                    break;
            }
        }
        return group with { Members = members.ToImmutable() };
    }

    /// <summary>
    /// Looks up the clef from a part definition by name.
    /// </summary>
    private static ClefType? GetPartClef(SyntaxNode node, string partName)
    {
        // Navigate to root
        var root = node;
        while (root.Parent != null)
            root = root.Parent;

        // Search for part declaration with matching name. Part declarations are
        // top-level only (Parser.ParseTopLevelItem), as for every lookup below.
        // ⚠️ The type test is written out rather than asked of OfType<T>() — ChildNodes()
        // is a STRUCT walk since session 445, and handing it to LINQ boxes it and builds a
        // filter iterator on top (RULES §5.3; 4.96 calls a keystroke here).
        foreach (var child in root.ChildNodes())
        {
            if (child is not PartDeclarationSyntax partDecl)
                continue;
            if (partDecl.Name.Text != partName)
                continue;

            // Check properties for clef
            foreach (var prop in partDecl.Properties)
            {
                if (prop.NameToken.Text.ToLowerInvariant() == "clef")
                {
                    // Value is at index 2 (after name and colon)
                    var valueToken = prop.GetChild(2) as SyntaxTokenNode;
                    if (valueToken == null) continue;

                    return ClefFromWord(valueToken.Text);
                }
            }

            // No explicit clef - check for instrument property to infer clef
            foreach (var prop in partDecl.Properties)
            {
                if (prop.NameToken.Text.ToLowerInvariant() == "instrument")
                {
                    // Join ALL value tokens — a hyphenated preset ("piano-left")
                    // is word+minus+word in the green tree, so child(2) alone is just
                    // "piano" and would fall through to the default treble clef.
                    var texts = new List<string>();
                    for (int vi = 2; vi < prop.SlotCount; vi++)
                        if (prop.GetChild(vi) is SyntaxTokenNode vt)
                            texts.Add(vt.Text);
                    if (texts.Count == 0) continue;

                    var (clef, _) = InstrumentDefaults.GetDefaults(
                        InstrumentDefaults.SplitInstrument(texts).Preset);
                    return clef;
                }
            }
        }

        // Neither: the file's top-level `clef`, which is ALWAYS the file default
        // (docs/GRAMMAR.md §2.1). Returning null here drew a part without a clef of its own
        // in treble on every multi-staff score while the single-staff path read the file's
        // (Lab sessions/p648 clef: `clef bass` + two parts → two treble staves).
        // The last one, as MeasureCollector.CollectDefinitions reads them.
        ClefType? fileDefault = null;
        foreach (var child in root.ChildNodes())
            if (child is ClefDeclarationSyntax fileClef)
                fileDefault = ClefFromWord(fileClef.ClefName.Text);
        return fileDefault;
    }

    private static ClefType ClefFromWord(string word) => word.ToLowerInvariant() switch
    {
        "bass" => ClefType.Bass,
        "alto" => ClefType.Alto,
        "tenor" => ClefType.Tenor,
        "treble_8" => ClefType.Treble8Below,
        "treble^8" => ClefType.Treble8Above,
        "soprano" => ClefType.Soprano,
        "mezzosoprano" => ClefType.MezzoSoprano,
        "baritone" => ClefType.Baritone,
        "bass_8" => ClefType.Bass8Below,
        "percussion" => ClefType.Percussion,
        _ => ClefType.Treble
    };

    /// <summary>The part's short name (`part vn1 "Violin I" "Vn. I"`), or null.</summary>
    private static string? GetPartShortName(SyntaxNode node, string partName)
    {
        var root = node;
        while (root.Parent != null)
            root = root.Parent;
        foreach (var child in root.ChildNodes())
            if (child is PartDeclarationSyntax partDecl && partDecl.Name.Text == partName)
                return partDecl.ShortName;
        return null;
    }

    /// <summary>
    /// The inline display name of the part named <paramref name="partName"/>
    /// (<c>part melody "Violin I"</c>), or null. This is the part's default printed
    /// label — a score's <c>staff X "…"</c> overrides it per-score.
    /// </summary>
    private static string? GetPartDisplayName(SyntaxNode node, string partName)
    {
        var root = node;
        while (root.Parent != null)
            root = root.Parent;

        foreach (var child in root.ChildNodes())
            if (child is PartDeclarationSyntax partDecl
                && partDecl.Name.Text == partName && partDecl.DisplayName is { } dn)
                return dn;
        return null;
    }

    /// <summary>
    /// Looks up a part property as the word it was written as.
    /// </summary>
    private static string? GetPartProperty(SyntaxNode node, string partName, string propertyName)
        => GetPartPropertyValue(node, partName, propertyName)?.AsText;

    /// <summary>
    /// Looks up a part property as a VALUE. The one lookup; the string form above is a
    /// reading of it, so a numeric property is never recovered by reparsing text
    /// (docs/VALUE_SITE_AUDIT.md §2).
    /// </summary>
    private static LysValue? GetPartPropertyValue(SyntaxNode node, string partName, string propertyName)
    {
        var root = node;
        while (root.Parent != null)
            root = root.Parent;

        foreach (var child in root.ChildNodes())
        {
            if (child is not PartDeclarationSyntax partDecl)
                continue;
            if (partDecl.Name.Text != partName)
                continue;

            foreach (var prop in partDecl.Properties)
            {
                if (prop.NameToken.Text.ToLowerInvariant() == propertyName)
                {
                    // The join (a hyphenated bare value like "piano-left" is
                    // word+minus+word in the green tree) and the quote stripping are
                    // written once, on the node — this method used to hold the only
                    // live copy while the node's own accessor held a different,
                    // unused one. docs/VALUE_SITE_AUDIT.md §7 ①.
                    if (prop.Value is { } value)
                        return value;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a part's <c>instrument</c> property split into its preset (drives
    /// clef/octave/tuning) and display name (a trailing <c>"…"</c> label, else the
    /// preset). Null when the part has no <c>instrument</c> property.
    /// </summary>
    private static (string Preset, string DisplayName)? GetInstrument(SyntaxNode node, string partName)
    {
        var root = node;
        while (root.Parent != null)
            root = root.Parent;

        foreach (var child in root.ChildNodes())
        {
            if (child is not PartDeclarationSyntax partDecl)
                continue;
            if (partDecl.Name.Text != partName)
                continue;
            foreach (var prop in partDecl.Properties)
            {
                if (prop.NameToken.Text.ToLowerInvariant() != "instrument")
                    continue;
                var texts = new List<string>();
                for (int vi = 2; vi < prop.SlotCount; vi++)
                    if (prop.GetChild(vi) is SyntaxTokenNode vt)
                        texts.Add(vt.Text);
                return texts.Count == 0 ? null : InstrumentDefaults.SplitInstrument(texts);
            }
        }
        return null;
    }

    /// <summary>
    /// Parses an ossia render item: ossia [clef] { partName }
    /// LILYPOND-REF: ly/engraver-init.ly — ossia staves use reduced fontSize
    /// </summary>
    private static OssiaStaffSpec? ParseOssia(OssiaRenderSyntax ossia)
    {
        // ossia [clef] partName [as lines N …] — the node's one reading (StaffTargets); a
        // clef word alone is a name. An ossia is hara-kiri on every system by construction
        // (Staff.CreateOssia), so its `removeEmpty` selector, if written, changes nothing.
        int? ossiaLines = SelectorsOf(ossia).Lines;
        if (ossia.PartToken is not { } nameToken)
            return null;
        string voiceName = nameToken.Text;
        ClefType? explicitClef = ClefOfKeyword(ossia.ClefToken);

        ClefType clef = explicitClef ?? GetPartClef(ossia, voiceName) ?? ClefType.Treble;
        // The clef word places the notes, as a staff's does (found 2026-11-13, grammar
        // evaluation 3: `ossia bass alt` was read, kept on the spec and never asked — the page
        // was `ossia alt`'s). RenderSpec.GetBindingClefs hands it to the collector.
        return new OssiaStaffSpec(new StaffSpec(clef, voiceName,
            Lines: ossiaLines ?? StaffSpec.MaxLines, WrittenClef: explicitClef));
    }

    /// <summary>
    /// The part names this score renders on a NOTATION staff — what <c>tab NAME</c> with no
    /// <c>as</c> clause consults to choose its style (user decision, 2026-08-29).
    /// </summary>
    /// <remarks>
    /// The rule is about what the READER already has in front of them: a tab paired with a
    /// notation staff needs fret digits only, because the staff above carries the meter, the
    /// rests, the dots, the stems and the ties; a tab standing alone has to carry all of it
    /// itself. So <c>tab m</c> beside <c>staff m</c> is <c>as numbers</c> and <c>tab m</c> on
    /// its own is <c>as full</c>, and an explicit clause always wins over both.
    /// <para>
    /// ⚠️ A CONDENSED OR COMBINED STAFF COUNTS, and a grand staff's members count: each of
    /// them puts the part on a notation staff, which is the whole reason the rule exists. An
    /// OSSIA does not — it is an alternative reading of a passage, not the part's own staff,
    /// so a score whose only notation of a part is an ossia leaves the tab full.
    /// </para>
    /// </remarks>
    private static HashSet<string> StaffRenderedParts(RenderDeclarationSyntax render)
    {
        var parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in render.DescendantNodes())
        {
            switch (child)
            {
                case StaffRenderSyntax staff when ParseStaff(staff) is { } spec:
                    parts.Add(spec.VoiceName);
                    break;
                case CondensedStaffRenderSyntax condensed:
                    foreach (var p in condensed.PartNames)
                        parts.Add(p);
                    break;
                case CombinedStaffRenderSyntax combined:
                    foreach (var p in combined.PartNames)
                        parts.Add(p);
                    break;
            }
        }
        return parts;
    }


    private static bool IsInsideGrandStaff(SyntaxNode staff)
    {
        var parent = staff.Parent;
        while (parent != null)
        {
            if (parent is GrandStaffRenderSyntax)
                return true;
            parent = parent.Parent;
        }
        return false;
    }
}