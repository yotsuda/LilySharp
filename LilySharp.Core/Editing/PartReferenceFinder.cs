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
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// Resolves every occurrence of a <c>part</c> name in a document: its declaration
/// (<c>part NAME { … }</c>) and each place that references it — section-body part
/// blocks (<c>NAME { … }</c>), score render targets (<c>staff [clef] NAME</c>,
/// <c>ossia NAME</c>, <c>tab NAME</c>, grand-staff staves, and the bare members of
/// <c>condensedStaff { … }</c> / <c>combinedStaff { … }</c>) and midi part renders.
/// Powers the editor's "rename a part" refactor, so a part can be renamed
/// everywhere from any single occurrence.
/// </summary>
/// <remarks>
/// The reference-token selection mirrors
/// <see cref="Svg.Collector.RenderSpecParser"/> (ParseStaff / ParseOssia /
/// ParseTab): the same rules pick the part token so a rename can never touch a
/// token the compiler reads as something else — a clef word or a bare per-score
/// display name.
/// </remarks>
public static class PartReferenceFinder
{
    /// <summary>
    /// Every part-name token in the tree — the declaration name plus each
    /// reference token — in document order. A reference to an undefined part is
    /// still returned (rename works purely by matching name text).
    /// </summary>
    public static IReadOnlyList<SyntaxTokenNode> AllPartNameTokens(SyntaxNode root)
    {
        var tokens = new List<SyntaxTokenNode>();
        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case PartDeclarationSyntax part:
                    tokens.Add(part.Name);
                    break;
                case PartBlockSyntax block:
                    tokens.Add(block.PartName);
                    break;
                case MidiPartRenderSyntax midi:
                    tokens.Add(midi.PartName);
                    break;
                case StaffRenderSyntax staff:
                    if (StaffPartToken(staff) is { } st)
                        tokens.Add(st);
                    if (Referenceable(staff.MidiOnlyPartToken) is { } sm)
                        tokens.Add(sm);
                    break;
                case OssiaRenderSyntax ossia:
                    if (Referenceable(ossia.PartToken) is { } ot)
                        tokens.Add(ot);
                    if (Referenceable(ossia.MidiOnlyPartToken) is { } om)
                        tokens.Add(om);
                    break;
                case TabRenderSyntax tab:
                    if (TabPartToken(tab) is { } tt)
                        tokens.Add(tt);
                    if (Referenceable(tab.MidiOnlyPartToken) is { } tm)
                        tokens.Add(tm);
                    break;
                // `condensedStaff { a b … }` / `combinedStaff { a b }` hold BARE part names
                // — no clef, no display name, no tail to cut off — so the node's own
                // accessor is the selection, and it is the same one RenderSpecParser reads.
                case CondensedStaffRenderSyntax condensed:
                    tokens.AddRange(condensed.PartNameTokens);
                    break;
                case CombinedStaffRenderSyntax combined:
                    tokens.AddRange(combined.PartNameTokens);
                    break;
                // `check voiceLeading s a t b` names its voices by part (Semantics.CheckPragma):
                // a renamed part must be renamed there too, or the line goes red (LYS3001).
                case PropertyAssignmentSyntax { NameToken.Text: Semantics.CheckPragma.Keyword, Parent: CompilationUnitSyntax } check
                    when Semantics.CheckPragma.Read(check).Rule?.Text == Semantics.CheckPragma.VoiceLeading:
                    tokens.AddRange(Semantics.CheckPragma.Read(check).Arguments);
                    break;
                // ⚠️ THE ROW FAMILY IS DELIBERATELY ABSENT. `chords NAME` / `lyrics NAME`
                // name their own tracks, and the language server ALREADY resolves those in
                // full — declaration and row reference alike
                // (LilySharpLanguageServer.Navigation, ChordNameTokens / LyricsNameTokens).
                // Collecting them here as part names took the caret away from that resolver
                // and answered with a SMALLER set (three LSP tests said so). What the
                // validator needs is a different question anyway — see Tracks.
            }
        }
        return tokens;
    }

    /// <summary>
    /// Only the tokens that REFERENCE a part (score render targets: <c>staff</c> /
    /// <c>ossia</c> / <c>tab</c> / midi part), NOT the declarations. A reference whose
    /// name matches no <c>part NAME { … }</c> header and no section-body part block is an
    /// undefined-part error — see <c>SymbolReferenceValidator</c>.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE TRACK FAMILY IS NOT IN HERE, AND THAT IS THE POINT — see
    /// <see cref="Tracks"/>. A <c>chords NAME</c> row names a chord track,
    /// which a <c>part NAME { … }</c> header does not declare and a staff cannot render;
    /// folding the two lists together would make <c>staff prog</c> legal on a chord track,
    /// which is exactly the empty staff LYS1007 exists to catch.
    /// </remarks>
    public static IReadOnlyList<SyntaxTokenNode> ReferenceTokens(SyntaxNode root)
    {
        var tokens = new List<SyntaxTokenNode>();
        foreach (var node in root.DescendantNodesOfKinds(ReferenceKinds))
            CollectReferenceTokens(node, tokens);
        return tokens;
    }

    /// <summary>The kinds <see cref="CollectReferenceTokens"/> answers on — the six render
    /// spellings of a part reference — so <see cref="ReferenceTokens"/> asks the tree's
    /// descendant index for those nodes instead of walking every node to ask the switch.</summary>
    /// <remarks>
    /// ⚠️ A SECOND SPELLING OF THE SWITCH BELOW, kept beside it on purpose (the same shape
    /// as <see cref="Editing.SectionSymbols.DeclaringKinds"/>): the switch stays the one
    /// answer for a caller already holding a node (the language server's semantic tokens
    /// fold it into their own walk), and this list is how a whole-tree caller reaches only
    /// the nodes the switch can answer on. A seventh render form must be added to BOTH, or
    /// the validator goes silent on it while the editor colours it. Pinned by
    /// <c>SymbolKindsTests</c> over every node of the net books.
    /// </remarks>
    public static readonly SyntaxKind[] ReferenceKinds =
    [
        SyntaxKind.MidiPartRender, SyntaxKind.StaffRender, SyntaxKind.OssiaRender,
        SyntaxKind.TabRender, SyntaxKind.CondensedStaffRender, SyntaxKind.CombinedStaffRender,
    ];

    /// <summary>The kinds <see cref="DeclaredName"/> answers on — the header and the
    /// section-body block. See <see cref="ReferenceKinds"/> for why the list exists.</summary>
    public static readonly SyntaxKind[] DeclaringKinds = [SyntaxKind.PartDeclaration, SyntaxKind.PartBlock];

    /// <summary>The kinds <see cref="SingsTargetToken"/> answers on — the score row
    /// (<c>lyrics ja on alt</c>) and the singer line (<c>singer sings ja on vocal</c>).
    /// See <see cref="ReferenceKinds"/> for why the list exists.</summary>
    public static readonly SyntaxKind[] SingsKinds = [SyntaxKind.LyricsRowRender, SyntaxKind.SingerDeclaration];

    /// <summary>The kinds <see cref="CollectVoiceNames"/> answers on — the parallel voice
    /// span is the only spelling that introduces a named voice, and
    /// <see cref="Syntax.ParallelExpressionSyntax"/> is the one node both
    /// <c>voice sop { … } alt { … }</c> and the recovered <c>&lt;&lt; … &gt;&gt;</c> shape parse
    /// to. See <see cref="ReferenceKinds"/> for why the list exists.</summary>
    public static readonly SyntaxKind[] VoiceIntroducingKinds = [SyntaxKind.ParallelExpression];

    /// <summary>The kinds <see cref="Tracks"/> reads — the two declaring blocks
    /// (<see cref="DeclaredTrackName"/>) and the two row references
    /// (<see cref="ReferencedTrackName"/>). See <see cref="ReferenceKinds"/> for why the
    /// list exists.</summary>
    public static readonly SyntaxKind[] TrackKinds =
    [
        SyntaxKind.ChordPartBlock, SyntaxKind.LyricsBlock,
        SyntaxKind.ChordRowRender, SyntaxKind.LyricsRowRender, SyntaxKind.SingerDeclaration,
        SyntaxKind.PartLyricsDeclaration,
    ];

    /// <summary>
    /// The part references ONE node spells, appended to <paramref name="into"/> — the same
    /// question <see cref="ReferenceTokens"/> asks, asked of a single node.
    /// </summary>
    /// <remarks>
    /// ⚠️ Split out so a caller already walking the tree pays nothing to ask. The language
    /// server's semantic tokens need this list to decide which part names in a
    /// <c>score { }</c> resolve and may be coloured, and they run on the keystroke path
    /// (RULES §7.9), where an extra <c>DescendantNodes()</c> pass is the whole cost. Both
    /// callers reach the same six spellings through this one switch, so a seventh render
    /// form has one place to be added rather than two — and a spelling that reached only
    /// one of them would colour a name the diagnostics call undefined, or leave plain a
    /// name they accept.
    /// </remarks>
    public static void CollectReferenceTokens(SyntaxNode node, List<SyntaxTokenNode> into)
    {
        switch (node)
        {
            case MidiPartRenderSyntax midi:
                into.Add(midi.PartName);
                break;
            case StaffRenderSyntax staff:
                if (StaffPartToken(staff) is { } st)
                    into.Add(st);
                // `staff bass click` with a part named bass: the trailing word is the MIDI-only
                // part (StaffTargets), a reference like the tab's.
                if (Referenceable(staff.MidiOnlyPartToken) is { } sm)
                    into.Add(sm);
                break;
            case OssiaRenderSyntax ossia:
                if (Referenceable(ossia.PartToken) is { } ot)
                    into.Add(ot);
                if (Referenceable(ossia.MidiOnlyPartToken) is { } om)
                    into.Add(om);
                break;
            case TabRenderSyntax tab:
                if (TabPartToken(tab) is { } tt)
                    into.Add(tt);
                // `tab bass click` with a part named bass: the trailing word is the MIDI-only
                // part, a reference like the bare MidiPartRender item (one node, two names).
                if (Referenceable(tab.MidiOnlyPartToken) is { } tm)
                    into.Add(tm);
                break;
            case CondensedStaffRenderSyntax condensed:
                into.AddRange(condensed.PartNameTokens);
                break;
            case CombinedStaffRenderSyntax combined:
                into.AddRange(combined.PartNameTokens);
                break;
        }
    }

    /// <summary>
    /// The name token by which this node DECLARES a part, or null. Two spellings declare
    /// one: the header <c>part NAME { … }</c> and the section-body block
    /// <c>NAME { … }</c>, which carries the part's music and so lets a staff render it
    /// with no header at all.
    /// </summary>
    /// <remarks>
    /// ⚠️ The set these build is what a reference has to be found in — it is what
    /// <c>SymbolReferenceValidator</c> checks LYS1007 against and what the language server
    /// checks before colouring a name in a <c>score { }</c>. One predicate for both, so the
    /// editor cannot paint a name blue in the same pass that underlines it as undefined.
    /// </remarks>
    public static SyntaxTokenNode? DeclaredName(SyntaxNode node) => node switch
    {
        PartDeclarationSyntax header => header.Name,
        PartBlockSyntax block => block.PartName,
        _ => null,
    };

    /// <summary>
    /// Every place a score names a chord or lyric TRACK, and the tracks those names can
    /// resolve to: the row targets <c>chords NAME</c> / <c>lyrics NAME</c> (top level and
    /// inside group bodies alike), each tagged with which of the two namespaces it names,
    /// plus the declared names of each namespace.
    /// </summary>
    /// <param name="References">The track references, in document order, tagged
    /// <c>IsChord</c>.</param>
    /// <param name="ChordTracks">Names declared by <c>chords NAME { … }</c>.</param>
    /// <param name="LyricTracks">Names declared by <c>lyrics NAME { … }</c>.</param>
    public readonly record struct TrackReferences(
        IReadOnlyList<(SyntaxTokenNode Token, bool IsChord)> References,
        HashSet<string> ChordTracks,
        HashSet<string> LyricTracks);

    /// <summary>
    /// The score's chord- and lyric-TRACK references — the rows <c>chords NAME</c> /
    /// <c>lyrics NAME</c> — each tagged with which track it names, because the two are
    /// separate namespaces and a reference must be checked against its own.
    /// </summary>
    /// <remarks>
    /// A chord track's name is declared by a NAMED <c>chords NAME { … }</c> block and a lyric
    /// track's by a named <c>lyrics NAME { … }</c> block; neither is a
    /// <c>part NAME { … }</c> header or a section-body part block, which is why they need
    /// their own list rather than a place in <see cref="ReferenceTokens"/>.
    /// <para>
    /// ⚠️ NOT A SECOND SPELLING OF THE LANGUAGE SERVER'S <c>ChordNameTokens</c>, which asks
    /// a different question: it wants EVERY occurrence of a chord-track name (block and
    /// row) so a rename can rewrite them all, while this wants only the ones
    /// a score has to be able to RESOLVE — the declaring block is not one of those.
    /// </para>
    /// <para>
    /// ⚠️ THE DECLARATIONS COME BACK IN THE SAME CALL, on purpose: they are found in the
    /// same walk. A named <c>chords NAME { … }</c> block declares a chord track and a
    /// named <c>lyrics NAME { … }</c> block a lyric one; a nameless block (an error
    /// since LYS0032, kept by recovery) declares no name — and slot 1 of one is the
    /// opening BRACE, which a flat reading collects as a track called "{". Asking for
    /// the two halves separately would walk the tree twice for one question that has
    /// one answer.
    /// </para>
    /// </remarks>
    public static TrackReferences Tracks(SyntaxNode root)
    {
        var refs = new List<(SyntaxTokenNode, bool)>();
        var chords = new HashSet<string>();
        var lyrics = new HashSet<string>();
        foreach (var node in root.DescendantNodesOfKinds(TrackKinds))
        {
            if (ReferencedTrackName(node) is { } reference)
                refs.Add((reference.Token, reference.IsChord));
            if (DeclaredTrackName(node) is { } declaration)
                (declaration.IsChord ? chords : lyrics).Add(declaration.Token.Text);
        }
        return new TrackReferences(refs, chords, lyrics);
    }

    /// <summary>A chord- or lyric-track name and which of the two namespaces it is in —
    /// they are separate, so a name must be checked against its own.</summary>
    public readonly record struct TrackName(SyntaxTokenNode Token, bool IsChord);

    /// <summary>The track name this node DECLARES, or null. A named
    /// <c>chords NAME { … }</c> block declares a chord track and a named
    /// <c>lyrics NAME { … }</c> block a lyric one; a nameless block (LYS0032, kept by
    /// recovery) declares nothing — its slot 1 is the opening BRACE, and a flat reading
    /// collects that as a track called "{".</summary>
    /// <remarks>An UNNAMED <c>chords { … }</c> (2026-10-09) declares the track named by its
    /// keyword — the token whose text is <see cref="SyntaxFacts.UnnamedChordsName"/>.</remarks>
    public static TrackName? DeclaredTrackName(SyntaxNode node) => node switch
    {
        ChordPartBlockSyntax c => new TrackName(c.NameToken ?? c.ChordsKeyword, true),
        // A lyrics block with no name declares nothing: a lyrics track always has one (LYS4089).
        LyricsBlockSyntax l => l.NameToken is { } name ? new TrackName(name, false) : null,
        _ => null,
    };

    /// <summary>The track name this node REFERS to, or null — the score rows
    /// <c>chords NAME</c> / <c>lyrics NAME</c>. A row inside a staff group is the same
    /// node as a top-level one, so both arrive here. (A row is the only track reference a
    /// score can spell: the <c>with</c> clauses this once scanned are retired, LYS0031.)
    /// </summary>
    public static TrackName? ReferencedTrackName(SyntaxNode node) => node switch
    {
        // A bare `chords` row names the unnamed track by its keyword (UnnamedChordsName).
        ChordRowRenderSyntax row => row.NameToken is { } n
            ? Referenceable(n) is { } t ? new TrackName(t, true) : null
            : new TrackName(row.ChordsKeyword, true),
        // A bare `lyrics` row names nothing (LYS4089: a lyrics track always has a name).
        LyricsRowRenderSyntax row => row.NameToken is { } n && Referenceable(n) is { } t ? new TrackName(t, false) : null,
        SingerDeclarationSyntax line => line.TrackToken is { } w && Referenceable(w) is { } sung ? new TrackName(sung, false) : null,
        PartLyricsDeclarationSyntax own => Referenceable(own.NameToken) is { } listed ? new TrackName(listed, false) : null,
        _ => null,
    };

    /// <summary>The token naming the part a score row or a singer line follows, or null:
    /// <c>lyrics verse on melody</c> and <c>singer sings verse on melody</c>.</summary>
    /// <remarks>
    /// ⚠️ This target resolves against a WIDER set than the score's part references do:
    /// parts AND the named voices of a <c>&lt;&lt; … &gt;&gt;</c>, which is what
    /// <c>LyricSingsValidator</c> checks (LYS6011). A caller colouring it must use
    /// <see cref="CollectVoiceNames"/> as well, or it will leave plain a name the
    /// diagnostics accept.
    /// </remarks>
    public static SyntaxTokenNode? SingsTargetToken(SyntaxNode node) => node switch
    {
        SingerDeclarationSyntax line => line.OnToken,
        LyricsRowRenderSyntax row => row.SingsTargetToken,
        _ => null,
    };

    /// <summary>The token naming the part after a chord track's <c>for</c>, or null — the
    /// definition <c>chords tpc for tp { … }</c> (whose letters it is typed in) and the score row
    /// <c>chords prog for tp</c> (whose reading that row prints). A part, never a voice
    /// (<c>ChordForValidator</c>, LYS7006).</summary>
    public static SyntaxTokenNode? ChordForTargetToken(SyntaxNode node) => node switch
    {
        ChordPartBlockSyntax block => block.ForTargetToken,
        ChordRowRenderSyntax row => row.ForTargetToken,
        _ => null,
    };

    /// <summary>The token naming the strokes part after a chord row's <c>plays</c>
    /// (<c>chords harmony plays rhythm</c>), or null. A strokes part is declared as a part
    /// (<c>strokes rhythm { … }</c>), so it resolves against the parts.</summary>
    public static SyntaxTokenNode? PlaysTargetToken(SyntaxNode node)
        => node is ChordRowRenderSyntax row ? row.PlaysTargetToken : null;

    /// <summary>The named voices this node introduces, appended to
    /// <paramref name="into"/> — the second half of what a <c>sings</c> target may name.
    /// </summary>
    public static void CollectVoiceNames(SyntaxNode node, HashSet<string> into)
    {
        if (node is not ParallelExpressionSyntax parallel)
            return;
        foreach (var (name, _) in parallel.NamedVoices)
            if (name is { Length: > 0 })
                into.Add(name);
    }

    /// <summary>
    /// The part-name token whose span contains <paramref name="offset"/> (end
    /// inclusive, so a caret just past the identifier still resolves), or null
    /// when the offset is not on a part declaration or reference.
    /// </summary>
    public static SyntaxTokenNode? PartNameTokenAt(SyntaxNode root, int offset)
    {
        foreach (var tok in AllPartNameTokens(root))
            if (offset >= tok.Span.Start && offset <= tok.Span.End)
                return tok;
        return null;
    }

    /// <summary>All part-name tokens whose text equals <paramref name="name"/>.</summary>
    public static IReadOnlyList<SyntaxTokenNode> Occurrences(SyntaxNode root, string name)
        => AllPartNameTokens(root).Where(t => t.Text == name).ToList();

    // ── reference-token selection (mirrors RenderSpecParser) ──

    /// <summary>
    /// The part token in a <c>staff</c> render item — the NODE's reading
    /// (<see cref="StaffRenderSyntax.PartToken"/>, <c>StaffTargets</c>): the <c>as</c>
    /// selectors, the <c>~</c> and the display string are not words, and a clef word that is
    /// ALL that is left IS the part name. RenderSpecParser reads the same answer. Since
    /// session 871 this keeps no token list of its own (it cut the selectors and stripped
    /// the label itself, a second boundary beside the node's).
    /// </summary>
    /// <remarks>
    /// ⚠️ THE TWO CUTS ARE THE MIRROR, AND BOTH WERE MISSING (2026-08-28). RenderSpecParser
    /// cuts <c>as lines N</c> before it reads a slot, and falls back to slot 0 when the clef
    /// word is the only token left — "<c>staff bass</c> references a part literally named
    /// bass (its clef then comes from the part definition), not a bass-clef staff with no
    /// part". This function did neither, and read the SAME node two ways in two places:
    /// <list type="bullet">
    /// <item><c>staff bass</c> selected slot 1 of a one-token list and returned null, so no
    /// reference was collected and LYS1007 never fired. A score naming a part that does not
    /// exist then engraved as a BLANK STAFF in silence — measured on a user's book
    /// (<c>staff bass</c> against a part named <c>bassline</c>): five systems of empty bars,
    /// treble clef, and <c>lysc check</c> answering "No errors found".</item>
    /// <item><c>staff bass as lines 1</c> selected the uncut selector's <c>as</c> and
    /// reported "Undefined part: 'as'" — the right error on the wrong word.</item>
    /// </list>
    /// The clef words that reach this are the ones a music block takes
    /// (<see cref="Syntax.SyntaxFacts.IsClefKeyword"/>); every bare word is a legal part name
    /// since 2026-10-03 (<see cref="Syntax.SyntaxFacts.IsPartNameToken"/>), so
    /// <c>staff percussion</c> names a part called percussion. Internal since the same day so
    /// the LilyPond twin (<c>LilyPondExporter.RenderPartName</c>) reads the staff's part
    /// here instead of taking the first identifier after the keyword for itself.
    /// </remarks>
    internal static SyntaxTokenNode? StaffPartToken(StaffRenderSyntax staff) =>
        Referenceable(staff.PartToken);

    /// <summary>
    /// The part token in a <c>tab</c> render item — the NODE's reading
    /// (<see cref="TabRenderSyntax.PartToken"/>): the selector cut off, and of two words the
    /// first when the file declares a part by that name, else the last.
    /// </summary>
    /// <remarks>
    /// Until 2026-10-03 this and RenderSpecParser.ParseTab each cut the <c>as</c> tail and
    /// took <c>toks[^1]</c> for themselves (taking the last token flat had read the selector
    /// word as the part: <c>tab m as numbers</c> reported LYS1007 "Undefined part:
    /// 'numbers'" on a good score, and a rename would have rewritten the selector). The
    /// declared-part rule made a third reader of the same question, so the three ask the
    /// node (HANDOFF §5.2.1②).
    /// </remarks>
    private static SyntaxTokenNode? TabPartToken(TabRenderSyntax tab) =>
        Referenceable(tab.PartToken);

    /// <summary>
    /// The part token of a ROW render item — <c>chords NAME [as …]</c> or
    /// <c>lyrics NAME</c>. Both spell the part in slot 1, which is exactly what
    /// RenderSpecParser reads (<c>ChordRowRenderSyntax.PartName</c> /
    /// <c>LyricsRowRenderSyntax.PartName</c>) and what the language server already treats as
    /// a reference (LilySharpLanguageServer.Navigation).
    /// </summary>
    /// <remarks>
    /// The row is a track of its own, and MeasureCollector matches it against the same
    /// <c>voiceName</c> a <c>staff</c> target does (`renderSpec.Items.OfType&lt;ChordRowSpec&gt;()
    /// .Any(c =&gt; c.PartName == voiceName)`).
    /// <para>
    /// ⚠️ A ZERO-WIDTH TOKEN IS NOT A REFERENCE. When the name fails to parse the slot holds
    /// a missing token whose text is empty; reporting it would put "Undefined part: ''"
    /// under a syntax error that already says what is wrong. Skipped, exactly as the
    /// language server skips it.
    /// </para>
    /// </remarks>
    private static SyntaxTokenNode? RowTargetToken(SyntaxNode node)
        => Referenceable(node.GetChild(1) as SyntaxTokenNode);

    /// <summary>
    /// The token, or null when it is the ZERO-WIDTH stand-in a failed
    /// <c>ExpectPartName</c> leaves in the slot. See <see cref="RowTargetToken"/>'s remark
    /// for why: the syntax error already says what is wrong, and reporting the empty name
    /// on top of it puts "Undefined part: ''" under it.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE ROW FAMILY HAD THIS GUARD AND THE OTHERS DID NOT — measured 2026-08-28 over
    /// every render spelling with a reserved word in the name slot: <c>staff</c>,
    /// <c>ossia</c> and <c>tab</c> each emitted THREE diagnostics where <c>chords</c> and
    /// <c>lyrics</c> emitted two, and the third was always the empty name.
    /// <c>condensedStaff</c> / <c>combinedStaff</c> were clean too. So this is one rule at
    /// one address rather than the same sentence written four times — the shape §5.2.1②
    /// asks for, and the reason the row family's copy was not simply duplicated.
    /// </remarks>
    private static SyntaxTokenNode? Referenceable(SyntaxTokenNode? token)
        => token is { } t && t.Text.Length > 0 ? t : null;

}
