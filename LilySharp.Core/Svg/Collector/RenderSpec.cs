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

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Specification for a single staff in a render block.
/// </summary>
public sealed record StaffSpec(
    ClefType Clef,
    string VoiceName,
    string? InstrumentName = null,
    // Hara-kiri: hide this staff in systems where it only rests
    // (score selector `staff m as removeEmpty true` — LP RemoveEmptyStaves).
    bool RemoveEmpty = false,
    // Hara-kiri including the FIRST system (`as removeEmpty all` —
    // LP RemoveAllEmptyStaves).
    bool RemoveFirst = false,
    // Staff line count (score selector `as lines N`; 5 default).
    // The range a written `lines N` may take is MinLines..MaxLines below —
    // RenderSpecParser reads against it and SymbolCaseValidator refuses against
    // it, so the bound is stated once and neither can drift from the other.
    int Lines = 5,
    // A named chord part whose symbols align above this staff
    // (staff NAME with chords CHORDPART); the same part can also feed
    // a lead-sheet row, so a progression is written once.
    string? WithChords = null,
    // staff ~flute: the writer opted OUT of the default
    // instrument-name label for this staff.
    bool NameSuppressed = false,
    // How the attached chords are shown (`... as roman | names`).
    ChordDisplayMode ChordDisplay = ChordDisplayMode.Names,
    // Named lyrics parts aligned note-by-note BELOW this staff
    // (staff NAME with lyrics L [with lyrics L2 ...]); multiple stack as verses.
    ImmutableArray<string> WithLyrics = default,
    // How piano pedal marks render (part property `pedal`: bracket | text | mixed).
    PedalStyle PedalStyle = PedalStyle.Bracket,
    // The clef word the score item itself wrote (`staff bass melody`), or null when the
    // item names only the part and Clef came from the part header. Kept apart from Clef
    // because the collector reads its clef off the part: without this it cannot tell an
    // override from the part's own answer, and the override was dropped on the page.
    ClefType? WrittenClef = null,
    // The folded verses whose row SINGS one of this part's named voices
    // (`staff m  lyrics en sings alt`): track → that voice. Sparse — a verse bound by
    // its NAME (`lyrics alt`), or singing the part itself, has no entry and keeps the
    // name rule (LyricsCollector.CollectNoteBound). Written with WithLyrics by the two
    // folds (RenderSpecParser.WithFoldedVerse), read through VerseVoiceMap.
    ImmutableArray<(string Track, string Voice)> VerseVoices = default,
    // The name the part's `instrument` preset prints ("Alto Saxophone",
    // InstrumentDefaults.PrintedName), whether or not this staff shows it: the label only
    // where the ensemble rule allows (RenderSpecParser.ApplyEnsembleDefault), and MusicXML's
    // unprinted <part-name> where the page shows none. Null for a part with no preset, or
    // whose `instrument` wrote its own label.
    string? PresetName = null,
    // `staff sop sounds voice|instrument|both`, or null for the default (docs/lyrics-singer-design.md §5).
    string? Sounds = null
)
{
    /// <summary>The part's short name (`part vn1 "Violin I" "Vn. I"`), printed from the second
    /// system on — LilyPond's shortInstrumentName. Null when the part has none or the label is
    /// suppressed (`~`).</summary>
    public string? ShortInstrumentName { get; init; }

    /// <summary>The automatic one-line staff standing in for staves that may all be hidden
    /// (<see cref="Model.Staff.StandIn"/>, RenderSpecParser.Parse).</summary>
    public bool StandIn { get; init; }

    /// <summary>The folded chord row's own <c>plays</c> (<c>chords prog plays rhythm</c> folded over
    /// the strokes staff it places, RenderSpecParser.FoldAdjacentRows): the strokes part the row's
    /// chords sound at (MidiExporter.StrokesOfPlacedRows), or null.</summary>
    public string? ChordPlays { get; init; }

    /// <summary>The folded chord row's own <c>for</c> (<c>chords prog for tp  staff tp</c>):
    /// the part whose player's reading it prints, or null when the row wrote none
    /// (<see cref="Semantics.ChordTrackPitch.ReaderOfRow"/>).</summary>
    public string? ChordFor { get; init; }

    /// <summary>The voice each folded verse sings by its <c>sings</c> (see
    /// <see cref="VerseVoices"/>), keyed by track, or null when no verse of this staff
    /// names one — the common case, which then allocates nothing.</summary>
    public IReadOnlyDictionary<string, string>? VerseVoiceMap()
    {
        if (VerseVoices.IsDefaultOrEmpty)
            return null;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (track, voice) in VerseVoices)
            map[track] = voice;
        return map;
    }

    /// <summary>Fewest staff lines a written <c>lines N</c> may ask for.</summary>
    public const int MinLines = 1;

    /// <summary>Most staff lines a written <c>lines N</c> may ask for.</summary>
    /// <remarks>
    /// The bound has ONE home because it has two readers that must agree:
    /// <c>RenderSpecParser</c> falls back to five for anything outside it, and
    /// <c>SymbolCaseValidator</c> refuses to compile a book that writes something
    /// outside it. Until 2026-08-19 only the first existed, so <c>lines 9</c>
    /// compiled and silently drew five lines.
    /// LILYSHARP-OWN: the DEFAULT five is LilyPond's (scm/define-grobs.scm:3396,
    /// StaffSymbol's line-count property), but the RANGE is not. LilyPond bounds
    /// line-count at neither end — Staff_symbol::calc_line_positions just walks
    /// line_count values (lily/staff-symbol.cc:111-114) — so a six-line staff is a
    /// grob property away there and a compile error here. It departs from LilyPond
    /// the moment a book needs one; nothing but a tab staff has ever asked, and a
    /// tab staff takes its count from its tuning rather than from this property.
    /// Observed by LinesTheValidatorAccepts_AreExactlyTheOnesTheRendererUses, which
    /// compares the two readers over 0..7 rather than against this number.
    /// </remarks>
    public const int MaxLines = 5;
}

/// <summary>
/// Specification for a bracketed/braced staff group. The group Type distinguishes
/// grandStaff (brace, spanning barlines), staffGroup (bracket, spanning barlines)
/// and choirStaff (bracket, disconnected barlines).
/// </summary>
/// <param name="Members">The group's members in stacking order: a <see cref="SingleStaffSpec"/>,
/// a <see cref="CondensedStaffSpec"/> or a <see cref="CombinedStaffSpec"/>, each of which
/// engraves ONE staff — or a nested <see cref="GrandStaffRenderSpec"/>, any group type at any
/// depth, as written.</param>
/// <remarks>
/// ⚠️ MEMBERS, NOT STAVES. Until session 376 a group held <c>StaffSpec</c>s only; a condensed
/// or combined staff inside a bracket is one staff with several parts, so the group lists
/// the ITEM and every reader walks it with the same case it uses at the top level
/// (<see cref="RenderSpec.GetVoiceBindings"/>, <c>BuildStaffGroups</c>). There is no
/// staff-only view: one would count a condensed member as nothing and shift every staff
/// index below it.
/// </remarks>
public sealed record GrandStaffSpec(
    ImmutableArray<RenderItemSpec> Members,
    StaffGroupType Type = StaffGroupType.GrandStaff
)
{
    /// <summary>Number of staves in this group — one per member, a nested group's own count;
    /// a lyrics row standing on its own band is no staff.</summary>
    public int StaffCount => Members.Sum(m => m switch
    {
        GrandStaffRenderSpec g => g.GrandStaff.StaffCount,
        LyricsRowSpec => 0,
        _ => 1,
    });
}

/// <summary>
/// A render item - either a single staff or a grand staff.
/// </summary>
public abstract record RenderItemSpec;

/// <summary>
/// Single staff render item.
/// </summary>
public sealed record SingleStaffSpec(StaffSpec Staff) : RenderItemSpec;

/// <summary>
/// Grand staff render item.
/// </summary>
public sealed record GrandStaffRenderSpec(GrandStaffSpec GrandStaff) : RenderItemSpec;

/// <summary>
/// Condensed-staff render item: <c>condensedStaff { partA partB … }</c> puts N parts onto
/// ONE staff, one voice each, in source order.
/// </summary>
/// <remarks>
/// This is the plain condensation — the parts keep their own notes and get the ordinary
/// polyphony treatment (voice 1 up, voice 2 down, collision resolution). It does NOT merge
/// unisons or print a2/Solo; that is the part combiner, which is a separate item.
/// </remarks>
/// <param name="Clef">The staff's clef: the one written before the brace, else the first part's.</param>
/// <param name="PartNames">The parts, in voice order.</param>
/// <param name="InstrumentName">The name the writer gave the staff
/// (<c>condensedStaff "Tpts 1-2" "Tpts" { tp1 tp2 }</c>), printed left of the first system, or
/// null: a staff of several parts takes no default name (owner's decision 2026-11-15).</param>
/// <param name="ShortInstrumentName">The second string, printed left of the later systems, or null.</param>
public sealed record CondensedStaffSpec(
    ClefType Clef,
    ImmutableArray<string> PartNames,
    string? InstrumentName = null,
    string? ShortInstrumentName = null) : RenderItemSpec;

/// <summary>
/// Combined-staff render item: <c>combinedStaff { partA partB }</c> puts TWO parts onto one
/// staff and merges them where they agree — one notehead for a unison, one voice for a solo
/// with the other part's rests gone, and "a2"/"Solo"/"Solo II" to say which is which.
/// </summary>
/// <remarks>
/// The counterpart of <see cref="CondensedStaffSpec"/>, which keeps both parts whole. See
/// <see cref="PartCombiner"/> for what "agree" means at each moment.
/// </remarks>
/// <param name="Clef">The staff's clef: the one written before the brace, else the first part's.</param>
/// <param name="PartNames">The two parts, the first the one "Solo" names.</param>
/// <param name="InstrumentName">The name the writer gave the staff, or null — as
/// <see cref="CondensedStaffSpec"/>'s.</param>
/// <param name="ShortInstrumentName">The second string, printed left of the later systems, or null.</param>
public sealed record CombinedStaffSpec(
    ClefType Clef,
    ImmutableArray<string> PartNames,
    string? InstrumentName = null,
    string? ShortInstrumentName = null) : RenderItemSpec;

/// <summary>
/// Where on its staff a binding's voices land — the numbering every item the collector
/// addresses by voice is written in (<c>ArticulationItem.VoiceIndex</c> and its island,
/// <see cref="Model.TupletBracketItem.VoiceIndex"/>), because every consumer of that number
/// reads it as an index into the STAFF's <c>Voices</c> array.
/// </summary>
/// <remarks>
/// ⚠️ THE THREE CASES ARE NOT A STYLE CHOICE — they are the three answers the question
/// "which slot of this staff does this part's voice 0 occupy?" actually has, and a
/// <c>bool</c> could only carry two of them. Before this existed the binding said only
/// whether it SHARED a staff, so every part on a shared staff was collected at slot 0 and
/// the second one's items addressed the FIRST one's notes (measured, session 284).
/// </remarks>
public enum VoiceSlotting
{
    /// <summary>This binding opens a staff of its own: its voices ARE that staff's voices,
    /// starting at slot 0.</summary>
    OwnStaff,

    /// <summary>This binding shares the previous binding's staff, and the staff's voices are
    /// its parts' voices CONCATENATED in binding order (<see cref="CondensedStaffSpec"/> —
    /// see <c>ToStaffGroups</c>, which builds it with <c>PartNames.SelectMany(getVoices)</c>).
    /// So this part's slots start after everything already placed on the staff.</summary>
    AppendedToStaff,

    /// <summary>This binding shares the previous binding's staff, but the staff's voices are
    /// NOT its parts' voices: the part combiner rewrites both streams into one or two of its
    /// own (<see cref="CombinedStaffSpec"/>, <see cref="PartCombiner.Combine"/>). It MOVES
    /// items between the streams, merges two parts' notes into one column, drops what it
    /// engraves with nobody and writes spacers into the gaps, so neither the voice number
    /// nor the item index a part was collected with survives it.
    /// ⚠️ SO THIS SLOT IS PROVISIONAL, and it is the SAME arithmetic as
    /// <see cref="AppendedToStaff"/> on purpose: the part is collected in concatenation
    /// space, which is the one space where two parts on one staff have different addresses
    /// at all, and <see cref="CombinedStaffAddressing"/> translates that into the staff's
    /// real slots once the combiner has said where everything went.</summary>
    CombinedIntoStaff,
}

/// <summary>
/// Tablature staff render item.
/// </summary>
public sealed record TabStaffSpec(StaffSpec Staff, TuningType Tuning, int Transposition = 0,
    // `tab part as numbers`: show fret digits only — no stems, beams, flags, dots,
    // rests or tuplet brackets (LilyPond's default TabStaff; `\tabFullNotation` is
    // the opposite, and stays this renderer's default). Ties/slurs still print.
    bool NumbersOnly = false,
    // A named chord part whose symbols align above this tab staff
    // (`tab part with chords CHORDPART [as roman|names]`) — exactly like the
    // notation-staff `staff … with chords …` attachment.
    string? WithChords = null,
    ChordDisplayMode ChordDisplay = ChordDisplayMode.Names) : RenderItemSpec
{
    /// <summary>The folded chord row's own <c>for</c>, as <see cref="StaffSpec.ChordFor"/>.</summary>
    public string? ChordFor { get; init; }

    /// <summary>The fret the capo is on for this tab — the item's own <c>capo N</c>
    /// (<c>tab gtr capo 2</c>), else the file's (<see cref="Tablature.Tunings.CapoOn"/>) — 0 for
    /// none. Already taken off <see cref="Transposition"/>, the shift the frets are read with.</summary>
    public int Capo { get; init; }
}

/// <summary>
/// Ossia staff render item (small alternative passage above/below main staff).
/// LILYPOND-REF: ly/engraver-init.ly — ossia staves use reduced fontSize and magnifyStaff
/// </summary>
public sealed record OssiaStaffSpec(StaffSpec Staff) : RenderItemSpec;

/// <summary>
/// Independent chord-row render item: <c>chords name</c> places a chord part
/// (<c>chords name { … }</c>) as its own row in the score's staff order.
/// </summary>
public sealed record ChordRowSpec(
    string PartName,
    ChordDisplayMode DisplayMode = ChordDisplayMode.Names) : RenderItemSpec
{
    /// <summary>The row's own <c>for</c> (<c>chords prog for tp</c>): the part whose player's
    /// reading it prints, or null when it wrote none (<see cref="Semantics.ChordTrackPitch.ReaderOfRow"/>).</summary>
    public string? For { get; init; }

    /// <summary>The strokes part the row strums to (<c>chords prog plays rhythm</c>, owner's design
    /// 2026-11-01), or null: the MIDI sounds the row's chords at that part's strokes
    /// (MidiExporter.PlayChordRow), and RenderSpecParser places the part's one-line staff
    /// right under this row.</summary>
    public string? Plays { get; init; }
}

/// <summary>
/// Independent lyrics-row render item: <c>lyrics name</c> places a lyrics part
/// (<c>lyrics name { … }</c>) as its own row in the score's staff order.
/// <paramref name="Sings"/> is the row's OWN melody binding (<c>lyrics name
/// sings part</c>), null when the row writes none and the track's default
/// applies — resolved by <see cref="Music.LyricBindings.TargetOfRow"/>.
/// </summary>
public sealed record LyricsRowSpec(string PartName, string? Sings = null) : RenderItemSpec
{
    /// <summary>The row's offset in the source, telling it from the track's other rows (the
    /// <c>.ly</c> stands each where it is written); -1 for a row no source wrote. Where the row
    /// stands in the file is not what the row says, so two rows differing only here are equal.</summary>
    public int SourceStart { get; init; } = -1;

    public bool Equals(LyricsRowSpec? other) => other is not null && PartName == other.PartName && Sings == other.Sings;

    public override int GetHashCode() => HashCode.Combine(PartName, Sings);
}

/// <summary>A part this score sounds and does not draw, with what its <c>sounds</c> says.</summary>
public sealed record HiddenStaffSpec(string Part, string? Sounds);

/// <summary>
/// Complete render specification parsed from a render block.
/// </summary>
public sealed record RenderSpec(
    // The score's one name (RenderSpecParser.NameOf): the output suffix, the --score word, the
    // picker's value. Empty for the unnamed score. (OutputFile, the same word under a second
    // name since 2026-10-09, went with it.)
    string Name,
    ImmutableArray<RenderItemSpec> Items,
    // A per-score `transpose <pitch>` (e.g. a Bb part-score): the c->target diatonic
    // interval, composed on top of each part's own transpose. Null = concert pitch.
    (int step, int alt, int oct)? ScoreTranspose = null,
    // The form this score renders, resolved from its `score <FormName>` header
    // against the file's `form <Name> { ... }` declarations. Null when the name is
    // missing or unknown (a validator error) — the score then renders nothing.
    FormDeclarationSyntax? Form = null,
    // `title` / `composer` written INSIDE this score block, which restate the file
    // header for this score alone (`score sub { title "Violin I" staff vln }`).
    // Empty when the score states none, and applied over the file's own values by
    // MeasureCollector.CollectDefinitions — so a score that restates nothing keeps
    // them and no score can leak its header to another.
    ImmutableArray<MetadataDeclarationSyntax> HeaderOverrides = default,
    // `fonts NAME [{ … }]` written inside this score block — a reference to a named
    // top-level fonts block, with an optional override block of its own. Null when
    // the score references none (it then keeps the file's unnamed default). Resolved
    // by MeasureCollector.CollectDefinitions, the same road as HeaderOverrides.
    FontDeclarationSyntax? FontsRef = null,
    // `paper NAME [{ … }]`, same contract as FontsRef.
    PaperDeclarationSyntax? PaperRef = null,
    // `score NAME pitch concert { … }`: print this score at CONCERT pitch — every
    // chromatically transposing part shown at what it sounds, the conductor's score;
    // `pitch written`: as each player reads it; null (none written): each part in the
    // convention its letters are written in, so nothing moves (Semantics.ConcertPitch).
    bool? ScoreConcert = null,
    // `layout NAME [{ … }]`, same contract as PaperRef: this score's display switches
    // (Semantics.LayoutPlanReader), null when the score references none and the file's
    // unnamed default applies.
    LayoutDeclarationSyntax? LayoutRef = null,
    // `mix NAME [{ … }]` / `mix { … }`: the mix this score sounds with (Semantics.MixPlanReader
    // .ResolveFor), null when the score writes none and the file's unnamed mix applies. The
    // page does not read it.
    MixDeclarationSyntax? MixRef = null,
    // The bare part names of the score body (GRAMMAR §7 `PartRef`): parts PLAYED and never
    // engraved — a click track, a cue part. Default (unset) reads as none.
    ImmutableArray<string> MidiOnlyParts = default,
    // `staff tp as pitch written|concert`: the parts whose staves print by their own `pitch`,
    // over ScoreConcert (Semantics.ConcertPitch.StaffModes); null when no staff writes one.
    ImmutableDictionary<string, bool>? StaffPitch = null,
    // `staff melody hidden`: parts that sound in this score and are not drawn.
    ImmutableArray<HiddenStaffSpec> HiddenStaves = default,
    // Where the score is written, which tells its own `singer` lines from another's (-1: no score block).
    int SourceStart = -1,
    // The fenced texts written INSIDE this score block (docs/markdown-text-design.md): each
    // replaces the file's text for the same place, in this score alone. The same road as
    // HeaderOverrides.
    ImmutableArray<MarkdownTextSyntax> TextOverrides = default
)
{
    /// <summary>
    /// The output file stem for this score, given the input file's stem: the
    /// unnamed score (empty Name) uses the input stem as-is; every other score appends its
    /// name to the input stem (<c>foo</c> + <c>score sub</c> → <c>foo-sub</c>).
    /// </summary>
    public string ResolveOutputStem(string inputStem) =>
        string.IsNullOrEmpty(Name) ? inputStem : $"{inputStem}-{Name}";

    /// <summary>The chord rows this score prints and does not sound — <c>chords harmony silent</c>
    /// (grammar evaluation 5's B8, 2026-11-23). Default (unset) reads as none.</summary>
    public ImmutableArray<string> SilentChordRows { get; init; } = [];

    /// <summary>
    /// The parts this score ENGRAVES, in score order, without repeats — the answer to
    /// "whose music is this score showing".
    /// </summary>
    /// <remarks>
    /// ⚠️ Staff-like items only. A chord row and a lyrics row name a part too, but they
    /// draw text beside the music rather than the music, so they are not one of the
    /// registers a piece of unattributed music could be read in.
    /// <para>
    /// ⚠️ DISTINCT, and that is the point of the property rather than an optimisation:
    /// <c>score { staff bl  tab bl }</c> shows ONE part on two staves, and a caller
    /// asking "does this score name a single part" has to get yes. The first caller is
    /// <c>MidiExporter</c>, which uses it to attribute a bare <c>section</c> — music no
    /// <c>part { }</c> block claims — to the part the score gives it to.
    /// </para>
    /// </remarks>
    public ImmutableArray<string> EngravedPartNames
    {
        get
        {
            var names = ImmutableArray.CreateBuilder<string>();
            void Add(string? n)
            {
                if (!string.IsNullOrEmpty(n) && !names.Contains(n!)) names.Add(n!);
            }
            void AddItem(RenderItemSpec item)
            {
                switch (item)
                {
                    case SingleStaffSpec s: Add(s.Staff.VoiceName); break;
                    case TabStaffSpec t: Add(t.Staff.VoiceName); break;
                    case OssiaStaffSpec o: Add(o.Staff.VoiceName); break;
                    case GrandStaffRenderSpec g:
                        foreach (var m in g.GrandStaff.Members) AddItem(m);
                        break;
                    case CondensedStaffSpec c:
                        foreach (var n in c.PartNames) Add(n);
                        break;
                    case CombinedStaffSpec cb:
                        foreach (var n in cb.PartNames) Add(n);
                        break;
                }
            }
            foreach (var item in Items)
                AddItem(item);
            return names.ToImmutable();
        }
    }

    /// <summary>
    /// The parts this score SOUNDS, without repeats: every part it engraves
    /// (<see cref="EngravedPartNames"/>) and every bare MIDI-only row (<see cref="MidiOnlyParts"/>)
    /// — the answer to "whose music does this score play". A part the score neither shows nor
    /// names is a sketch to it, as a chord row it does not place is (<c>MidiExporter</c> reads
    /// this; owner decision 2026-09-25 for the rows, extended to the parts 2026-09-29 when the
    /// preview's Play of <c>score p2 { staff p2 }</c> sounded p1 as well).
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: a part the score shows ONLY as an <c>ossia</c> is silent. An ossia is
    /// another reading of the bars under it, not a second player: until 2026-11-13 (grammar
    /// evaluation 3) it sounded together with the staff it is an alternative to. The bare
    /// MIDI-only row still plays it where that is wanted (<c>staff solo  ossia alt  alt</c>).
    /// (LilyPond's twin of an ossia is a Staff like any other and does sound in its \midi.)
    /// </remarks>
    public ImmutableArray<string> SoundingPartNames
    {
        get
        {
            var engraved = EngravedPartNames;
            if (Items.Any(i => i is OssiaStaffSpec))
            {
                var ossiaOnly = Items.OfType<OssiaStaffSpec>().Select(o => o.Staff.VoiceName).ToHashSet(StringComparer.Ordinal);
                ossiaOnly.ExceptWith((this with { Items = Items.RemoveAll(i => i is OssiaStaffSpec) }).EngravedPartNames);
                engraved = engraved.RemoveAll(ossiaOnly.Contains);
            }
            if (MidiOnlyParts.IsDefaultOrEmpty)
                return engraved;
            var names = ImmutableArray.CreateBuilder<string>(engraved.Length + MidiOnlyParts.Length);
            names.AddRange(engraved);
            foreach (var n in MidiOnlyParts)
                if (!names.Contains(n))
                    names.Add(n);
            return names.ToImmutable();
        }
    }

    /// <summary>The clef the first plain staff rendering <paramref name="voiceName"/> wrote
    /// for itself (<c>staff bass melody</c>), or null when none did. Grand-staff members count,
    /// and so do the parts of a condensed or combined staff (that staff's one clef); tab and
    /// ossia staves do not carry this clef.</summary>
    public ClefType? WrittenClefOf(string voiceName)
    {
        // Loops, not Select(… Find(…, name)).FirstOrDefault(…): each lambda captured the name,
        // an environment and a delegate on every call and every grand staff (Func<RenderItemSpec,
        // ClefType?> 174 B a keystroke over the reader's corpus plus the environments 92 —
        // session 470's allocation-tick price by type). The first non-null answer, as before.
        static ClefType? Find(RenderItemSpec item, string name)
        {
            switch (item)
            {
                case SingleStaffSpec s when s.Staff.VoiceName == name:
                    return s.Staff.WrittenClef;
                // A shared staff draws ONE clef (the first part's), and every part on it is
                // placed under that clef: the cello of `condensedStaff { vla vc }` was placed
                // by its own bass clef on the alto staff, its C3 drawn on the B3 space
                // (grammar feedback C2, 2026-10-13). MEASURED (LilyPond 2.26.0, Lab
                // sessions/p903/c2): the twin's << \vla \\ \vc >> under \clef "alto" puts
                // that C3 under the staff on its ledger line.
                case CondensedStaffSpec c when c.PartNames.Contains(name):
                    return c.Clef;
                case CombinedStaffSpec c when c.PartNames.Contains(name):
                    return c.Clef;
                case GrandStaffRenderSpec g:
                    foreach (var m in g.GrandStaff.Members)
                        if (Find(m, name) is { } clef)
                            return clef;
                    return null;
                default:
                    return null;
            }
        }
        foreach (var i in Items)
            if (Find(i, voiceName) is { } clef)
                return clef;
        return null;
    }

    /// <summary>
    /// The clef each binding of <see cref="GetVoiceBindings"/> (same order) places its part's
    /// notes under: a plain staff its own written clef, or — <c>Clef</c> null — the part's own;
    /// a condensed or combined staff its one clef. <c>Decides</c> false (tab, ossia, rows):
    /// <see cref="WrittenClefOf"/>, as every binding read before.
    /// </summary>
    /// <remarks>
    /// One part on two staves under two clefs (<c>staff melody</c>, <c>staff bass melody</c>)
    /// is collected once per staff, and each collection used to take the clef the FIRST staff
    /// that writes one names: the treble staff's notes were placed under the bass clef, its C5
    /// drawn two octaves up, and a `clef` change that is no change under the bass clef was
    /// dropped from the treble staff too (owner's reports 2026-10-25).
    /// </remarks>
    public List<(bool Decides, ClefType? Clef)> GetBindingClefs()
    {
        var clefs = new List<(bool, ClefType?)>();
        void Add(RenderItemSpec item)
        {
            switch (item)
            {
                case SingleStaffSpec single:
                    clefs.Add((true, single.Staff.WrittenClef));
                    break;
                case GrandStaffRenderSpec grand:
                    foreach (var member in grand.GrandStaff.Members)
                        Add(member);
                    break;
                case CondensedStaffSpec condensed:
                    foreach (var _ in condensed.PartNames)
                        clefs.Add((true, condensed.Clef));
                    break;
                case CombinedStaffSpec combined:
                    foreach (var _ in combined.PartNames)
                        clefs.Add((true, combined.Clef));
                    break;
                // An ossia that writes a clef word (`ossia bass alt`) is placed under it, as
                // a staff is; one that writes none answers as before (2026-11-13).
                case OssiaStaffSpec { Staff.WrittenClef: { } ossiaClef }:
                    clefs.Add((true, ossiaClef));
                    break;
                case TabStaffSpec or OssiaStaffSpec or ChordRowSpec or LyricsRowSpec:
                    clefs.Add((false, null));
                    break;
            }
        }
        foreach (var item in OrderedItems())
            Add(item);
        return clefs;
    }

    /// <summary>
    /// Whether each binding of <see cref="GetVoiceBindings"/> (same order) is a part of a
    /// condensed staff — its first part's too, which <see cref="VoiceSlotting"/> does not tell
    /// from a staff of its own. A part shown on a condensed staff AND on a staff of its own is
    /// two bindings of one name, and only the first kind takes the condensed staff's one key,
    /// meter and clef (<c>MeasureCollector.JunkCondensedStaffDuplicateChanges</c>).
    /// </summary>
    internal List<bool> GetBindingsOnCondensedStaves()
    {
        var on = new List<bool>();
        void Add(RenderItemSpec item)
        {
            switch (item)
            {
                case GrandStaffRenderSpec grand:
                    foreach (var member in grand.GrandStaff.Members)
                        Add(member);
                    break;
                case CondensedStaffSpec condensed:
                    foreach (var _ in condensed.PartNames)
                        on.Add(true);
                    break;
                case CombinedStaffSpec combined:
                    foreach (var _ in combined.PartNames)
                        on.Add(false);
                    break;
                case SingleStaffSpec or TabStaffSpec or OssiaStaffSpec or ChordRowSpec or LyricsRowSpec:
                    on.Add(false);
                    break;
            }
        }
        foreach (var item in OrderedItems())
            Add(item);
        return on;
    }

    /// <summary>
    /// Whether each binding of <see cref="GetVoiceBindings"/> (same order) is a part of a
    /// combined staff — what the collector hands the part combiner each such part's dynamics by
    /// (<see cref="ToStaffGroups"/>'s <c>combinedDynamics</c>).
    /// </summary>
    internal List<bool> GetBindingsOnCombinedStaves()
    {
        var on = new List<bool>();
        void Add(RenderItemSpec item)
        {
            switch (item)
            {
                case GrandStaffRenderSpec grand:
                    foreach (var member in grand.GrandStaff.Members)
                        Add(member);
                    break;
                case CondensedStaffSpec condensed:
                    foreach (var _ in condensed.PartNames)
                        on.Add(false);
                    break;
                case CombinedStaffSpec combined:
                    foreach (var _ in combined.PartNames)
                        on.Add(true);
                    break;
                case SingleStaffSpec or TabStaffSpec or OssiaStaffSpec or ChordRowSpec or LyricsRowSpec:
                    on.Add(false);
                    break;
            }
        }
        foreach (var item in OrderedItems())
            Add(item);
        return on;
    }

    /// <summary>Whether this render contains a grand staff.</summary>
    public bool HasGrandStaff => Items.Any(i => i is GrandStaffRenderSpec);

    /// <summary>Whether this render contains a tablature staff.</summary>
    public bool HasTab => Items.Any(i => i is TabStaffSpec);

    /// <summary>
    /// Whether this render needs the multi-staff pipeline. A lone <c>tab</c> still
    /// does: the single-staff path renders plain notation and has no tab support,
    /// so a tab-only score would otherwise fall back to a notation staff.
    /// </summary>
    public bool IsMultiStaff => Items.Length > 1 || HasGrandStaff || HasTab || HasChordRow
        || HasLyricsRow || HasCondensedStaff || HasCombinedStaff;

    /// <summary>Whether this render contains a condensed staff. A lone one still needs the
    /// multi-staff pipeline: the single-staff path takes ONE part's voices, which is exactly
    /// what a condensed staff is not.</summary>
    public bool HasCondensedStaff => Items.Any(i => i is CondensedStaffSpec);

    /// <summary>Whether this render contains a combined staff. A lone one needs the
    /// multi-staff pipeline for the same reason a condensed one does.</summary>
    public bool HasCombinedStaff => Items.Any(i => i is CombinedStaffSpec);

    /// <summary>Whether this render contains an independent chord row. A chord-only
    /// score (just <c>chords name</c>) still needs the multi-staff pipeline — the
    /// single-staff path renders a notation staff and has no chord-row support.</summary>
    public bool HasChordRow => Items.Any(i => i is ChordRowSpec);

    /// <summary>Whether this render contains an independent lyrics row (same
    /// multi-staff-pipeline requirement as <see cref="HasChordRow"/>).</summary>
    public bool HasLyricsRow => Items.Any(i => i is LyricsRowSpec);

    /// <summary>Whether this render places a track made from the notes (<see cref="Music.GeneratedLyrics"/>).</summary>
    public bool HasGeneratedLyrics => AllLyricsRows.Any(r => Music.GeneratedLyrics.IsGenerated(r.PartName))
        || GetVoiceBindings().Any(b => b.WithLyrics.Any(Music.GeneratedLyrics.IsGenerated));

    /// <summary>The score's independent lyrics rows in stacking order, those standing inside a
    /// staff group included (a row a group keeps on its own band: <c>on</c> another part).</summary>
    public IEnumerable<LyricsRowSpec> AllLyricsRows => LyricsRowsIn(Items);

    private static IEnumerable<LyricsRowSpec> LyricsRowsIn(IEnumerable<RenderItemSpec> items)
    {
        foreach (var item in items)
        {
            if (item is LyricsRowSpec row)
                yield return row;
            else if (item is GrandStaffRenderSpec group)
                foreach (var inner in LyricsRowsIn(group.GrandStaff.Members))
                    yield return inner;
        }
    }

    /// <summary>Gets all voice names referenced in this render.</summary>
    public IEnumerable<string> GetVoiceNames()
        => GetVoiceBindings().Select(b => b.VoiceName);

    /// <summary>
    /// The per-staff voice bindings in the SAME order <see cref="ToStaffGroups"/>
    /// builds staves (so the caller's counter equals the global staff index):
    /// the voice name plus the staff's attached chord part, if any
    /// (<c>staff NAME with chords CHORDPART</c>).
    /// </summary>
    /// <remarks>
    /// ⚠️ <see cref="VoiceSlotting"/> breaks the one-binding-one-staff assumption on purpose:
    /// a <c>condensedStaff</c> yields ONE binding per part but builds ONE staff, so a caller
    /// that increments blindly would shift every later staff index by N-1. Those parts
    /// genuinely are on the same staff, so they take the same index.
    /// <para>
    /// ⚠️ AND THE SAME ANSWER CARRIES THE VOICE SLOT, because a shared staff needs BOTH.
    /// The staff index alone was what this yielded until session 284, and with it every part
    /// of a shared staff was collected at voice slot 0 — so the second part's tuplet
    /// brackets, dynamics, articulations, trill spanners, fingerings, frames and bends all
    /// addressed the FIRST part's stream. See <see cref="VoiceSlotting"/> for why the three
    /// cases cannot be a bool.
    /// </para>
    /// <para>
    /// ONE list, filled by <see cref="AddBindingsOf"/> — not a chain of <c>yield</c>
    /// iterators (the outer one plus one per item, 120 B a build and 3.33 builds a keystroke
    /// over the reader's corpus, session 446's census). The order is the iterators' exactly:
    /// <see cref="OrderedItems"/>, each item's bindings in turn.
    /// </para>
    /// </remarks>
    public List<(string VoiceName, string? WithChords, ChordDisplayMode ChordDisplay, ImmutableArray<string> WithLyrics, VoiceSlotting Slotting)> GetVoiceBindings()
    {
        var bindings = new List<(string VoiceName, string? WithChords, ChordDisplayMode ChordDisplay, ImmutableArray<string> WithLyrics, VoiceSlotting Slotting)>();
        foreach (var item in OrderedItems())
            AddBindingsOf(item, bindings);
        return bindings;
    }

    /// <summary>The voices the folded verses of <paramref name="partName"/>'s staff sing by
    /// their <c>sings</c> (<see cref="StaffSpec.VerseVoices"/>), or null when none names
    /// one. Asked by the collector once per staff that HAS attached verses, beside the
    /// track names <see cref="GetVoiceBindings"/> hands it.</summary>
    public IReadOnlyDictionary<string, string>? VerseVoiceMapOf(string partName)
    {
        foreach (var item in Items)
            if (Find(item) is { } map)
                return map;
        return null;

        IReadOnlyDictionary<string, string>? Find(RenderItemSpec item)
        {
            switch (item)
            {
                case SingleStaffSpec s when s.Staff.VoiceName == partName:
                    return s.Staff.VerseVoiceMap();
                case GrandStaffRenderSpec g:
                    foreach (var member in g.GrandStaff.Members)
                        if (Find(member) is { } inner)
                            return inner;
                    return null;
                default:
                    return null;
            }
        }
    }

    /// <summary>The own <c>for</c> of the row placing chord track <paramref name="track"/> folded
    /// over <paramref name="staffVoice"/>'s staff, or null when the row wrote none. (A row of its
    /// own carries it on its <see cref="ChordRowSpec.For"/>: one track may be placed twice.)</summary>
    public string? ChordRowFor(string track, string? staffVoice)
    {
        foreach (var item in Items)
            if (Find(item) is { } found)
                return found;
        return null;

        string? Find(RenderItemSpec item)
        {
            switch (item)
            {
                case SingleStaffSpec s when s.Staff.VoiceName == staffVoice && s.Staff.WithChords == track:
                    return s.Staff.ChordFor;
                case TabStaffSpec t when t.Staff.VoiceName == staffVoice && t.WithChords == track:
                    return t.ChordFor;
                case GrandStaffRenderSpec g:
                    foreach (var member in g.GrandStaff.Members)
                        if (Find(member) is { } inner)
                            return inner;
                    return null;
                default:
                    return null;
            }
        }
    }

    /// <summary>Whether <paramref name="voiceName"/> is among <see cref="GetVoiceNames"/> — the
    /// membership question alone, answered without building the bindings.</summary>
    /// <remarks>
    /// ⚠️ THE SAME CASES AS <see cref="AddBindingsOf"/>, NAME FOR NAME — a voice this said was
    /// drawn and the bindings did not collect would silently lose its harvest (the one
    /// caller, <c>MeasureCollector.HarvestOmittedStructure</c>). Order does not matter to
    /// membership, so the ossia reordering is skipped. It exists because that caller asks
    /// 1.13 times a keystroke and the enumeration built a list and a chain of iterators each
    /// time (session 489). Pinned against GetVoiceNames by RenderSpecBindsVoiceTests.
    /// </remarks>
    public bool BindsVoice(string voiceName)
    {
        static bool In(ImmutableArray<string> names, string name)
        {
            foreach (var n in names)
                if (n == name)
                    return true;
            return false;
        }
        static bool Binds(RenderItemSpec item, string name)
        {
            switch (item)
            {
                case SingleStaffSpec single: return single.Staff.VoiceName == name;
                case GrandStaffRenderSpec grand:
                    foreach (var member in grand.GrandStaff.Members)
                        if (Binds(member, name))
                            return true;
                    return false;
                case CondensedStaffSpec condensed: return In(condensed.PartNames, name);
                case CombinedStaffSpec combined: return In(combined.PartNames, name);
                case TabStaffSpec tab: return tab.Staff.VoiceName == name;
                case OssiaStaffSpec ossia: return ossia.Staff.VoiceName == name;
                case ChordRowSpec chordRow: return chordRow.PartName == name;
                case LyricsRowSpec lyricsRow: return lyricsRow.PartName == name;
                default: return false;
            }
        }
        foreach (var item in Items)
            if (Binds(item, voiceName))
                return true;
        return false;
    }

    private static ImmutableArray<string> Ly(ImmutableArray<string> a) => a.IsDefault ? ImmutableArray<string>.Empty : a;

    /// <summary>Adds one item's bindings, in the order its staves are built. A group adds its
    /// members' bindings through this same switch, so a condensed staff inside a bracket is
    /// bound exactly as one at the top level (and <c>BuildStaffGroups</c> builds it with the
    /// same code).</summary>
    private static void AddBindingsOf(RenderItemSpec item,
        List<(string VoiceName, string? WithChords, ChordDisplayMode ChordDisplay, ImmutableArray<string> WithLyrics, VoiceSlotting Slotting)> into)
    {
            switch (item)
            {
                case SingleStaffSpec single:
                    into.Add((single.Staff.VoiceName, single.Staff.WithChords, single.Staff.ChordDisplay, Ly(single.Staff.WithLyrics), VoiceSlotting.OwnStaff));
                    break;
                case GrandStaffRenderSpec grand:
                    foreach (var member in grand.GrandStaff.Members)
                        AddBindingsOf(member, into);
                    break;
                // Every condensed part is COLLECTED even though they share one staff — the
                // binding list is what tells the collector whose music to gather — but only
                // the first opens a new staff index. The later ones are APPENDED: the staff's
                // voices are these parts' voices in this order (ToStaffGroups builds it with
                // SelectMany), so each part's slots start after the ones before it.
                case CondensedStaffSpec condensed:
                    for (int i = 0; i < condensed.PartNames.Length; i++)
                        into.Add((condensed.PartNames[i], null, ChordDisplayMode.Names,
                            ImmutableArray<string>.Empty,
                            i == 0 ? VoiceSlotting.OwnStaff : VoiceSlotting.AppendedToStaff));
                    break;
                // Same STAFF bookkeeping as a condensed staff: both parts are collected, one
                // staff index is opened. The VOICE bookkeeping is where the two part ways —
                // whether these end up as one voice or two is decided later, by the music,
                // and by the combiner rewriting both streams (see VoiceSlotting).
                case CombinedStaffSpec combined:
                    for (int i = 0; i < combined.PartNames.Length; i++)
                        into.Add((combined.PartNames[i], null, ChordDisplayMode.Names,
                            ImmutableArray<string>.Empty,
                            i == 0 ? VoiceSlotting.OwnStaff : VoiceSlotting.CombinedIntoStaff));
                    break;
                case TabStaffSpec tab:
                    into.Add((tab.Staff.VoiceName, tab.WithChords, tab.ChordDisplay, Ly(tab.Staff.WithLyrics), VoiceSlotting.OwnStaff));
                    break;
                case OssiaStaffSpec ossia:
                    into.Add((ossia.Staff.VoiceName, null, ChordDisplayMode.Names, ImmutableArray<string>.Empty, VoiceSlotting.OwnStaff));
                    break;
                case ChordRowSpec chordRow:
                    into.Add((chordRow.PartName, null, chordRow.DisplayMode, ImmutableArray<string>.Empty, VoiceSlotting.OwnStaff));
                    break;
                case LyricsRowSpec lyricsRow:
                    into.Add((lyricsRow.PartName, null, ChordDisplayMode.Names, ImmutableArray<string>.Empty, VoiceSlotting.OwnStaff));
                    break;
            }
    }

    /// <summary>
    /// Render items in STACKING (top-to-bottom) order: an ossia written AFTER a
    /// staff moves directly ABOVE the nearest preceding main item, LP-style —
    /// an ossia decorates the staff below it (LILYPOND-REF: Notation Reference
    /// "Ossia staves", alignAboveContext). An ossia written before any staff
    /// already stacks above and keeps its place; several ossias keep their
    /// source order (the first written ends up highest).
    /// <see cref="GetVoiceNames"/> and <see cref="ToStaffGroups"/> both iterate
    /// THIS order, so the collector's global staff indices stay in lockstep
    /// with the layout's.
    /// </summary>
    private List<RenderItemSpec> OrderedItems()
    {
        var ordered = new List<RenderItemSpec>(Items.Length);
        foreach (var item in Items)
        {
            if (item is OssiaStaffSpec)
            {
                int mainIdx = ordered.FindLastIndex(
                    i => i is SingleStaffSpec or GrandStaffRenderSpec or TabStaffSpec);
                if (mainIdx >= 0)
                {
                    ordered.Insert(mainIdx, item);
                    continue;
                }
            }
            ordered.Add(item);
        }
        return ordered;
    }

    /// <summary>Gets all staff groups for layout.</summary>
    /// <param name="getVoices">The collected voices of a part, by name.</param>
    /// <param name="addressings">Filled, when given, with one entry per
    /// <see cref="CombinedStaffSpec"/> — how that staff re-addresses what its parts were
    /// collected with (<see cref="CombinedStaffAddressing"/>). Pass null when the caller
    /// only wants the staves.</param>
    /// <remarks>
    /// The staff index each addressing carries is counted HERE rather than zipped on
    /// afterwards. A zip would pair the k-th combined staff with the k-th
    /// <see cref="VoiceSlotting.CombinedIntoStaff"/> binding, and a <c>combinedStaff</c>
    /// naming ONE part builds a staff without yielding such a binding — so the two lists
    /// would silently slip by one from that book onward.
    /// </remarks>
    /// <param name="combinedDynamics">A combined staff's part's dynamics, asked once for each of
    /// its parts in binding order (<see cref="GetBindingsOnCombinedStaves"/>): the combiner reads
    /// a hairpin as a spanner the parts must share (<see cref="PartDynamicEvents"/>). Null for none.</param>
    public IEnumerable<StaffGroup> ToStaffGroups(
        Func<string, ImmutableArray<Voice>> getVoices,
        ICollection<CombinedStaffAddressing>? addressings = null,
        Func<string, IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>?>? combinedDynamics = null)
    {
        var pending = addressings == null ? null : new List<CombinedStaffAddressing>();
        int staffIndex = 0;
        foreach (var group in BuildStaffGroups(getVoices, pending, combinedDynamics))
        {
            if (pending is { Count: > 0 })
            {
                // A pending addressing carries its staff's OFFSET inside the group it was
                // built in (0 for a top-level combined staff, the member's position for one
                // inside a bracket), so the global index is the group's first plus that.
                foreach (var a in pending)
                    addressings!.Add(a with { StaffIndex = staffIndex + a.StaffIndex });
                pending.Clear();
            }
            staffIndex += group.Staves.Length;
            yield return group;
        }
    }

    /// <summary>A condensed staff's voices: its parts' concatenated, each stamped with the
    /// part it is of (<see cref="Voice.SharedPartNumber"/>) — the voice props go by PART there,
    /// not by slot (<see cref="VoiceDefaults.DirectionNumber"/>; grammar evaluation 4,
    /// 2026-11-13).</summary>
    private static ImmutableArray<Voice> CondensedVoices(
        CondensedStaffSpec condensed, Func<string, ImmutableArray<Voice>> getVoices)
    {
        var all = ImmutableArray.CreateBuilder<Voice>();
        for (int p = 0; p < condensed.PartNames.Length; p++)
        {
            int first = all.Count;
            foreach (var voice in getVoices(condensed.PartNames[p]))
                all.Add(voice with { SharedPartNumber = p + 1, PartFirstVoice = first });
        }
        return all.ToImmutable();
    }

    private IEnumerable<StaffGroup> BuildStaffGroups(
        Func<string, ImmutableArray<Voice>> getVoices,
        ICollection<CombinedStaffAddressing>? addressings,
        Func<string, IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>?>? combinedDynamics)
    {
        // The single-voice rows (tab/ossia/chord/lyrics) take the part's primary
        // voice; a spec naming an undefined/empty part falls back to an empty voice
        // rather than throwing IndexOutOfRange.
        Voice FirstVoiceOrEmpty(string name)
        {
            var vs = getVoices(name);
            return vs.Length > 0 ? vs[0] : new Voice(name, ImmutableArray<Measure>.Empty);
        }

        // The ONE staff a single, condensed or combined item engraves — the same construction
        // at the top level and as a member of a group. `localIndex` is the staff's offset in
        // the group being built (0 at the top level), which is what a combined staff's
        // addressing records; ToStaffGroups adds the group's first index.
        Staff OneStaff(RenderItemSpec item, int localIndex)
        {
            switch (item)
            {
                case SingleStaffSpec single:
                    return Staff.Create(
                        single.Staff.Clef,
                        getVoices(single.Staff.VoiceName),
                        single.Staff.InstrumentName) with
                    {
                        ShortInstrumentName = single.Staff.ShortInstrumentName,
                        RemoveEmpty = single.Staff.RemoveEmpty,
                        RemoveFirst = single.Staff.RemoveFirst,
                        Lines = single.Staff.Lines,
                        PedalStyle = single.Staff.PedalStyle,
                        StandIn = single.Staff.StandIn,
                    };

                // N parts -> ONE staff. A Staff already holds N voices and the whole
                // polyphony path (stem directions by voice order, collision resolution,
                // rest displacement) reads staff.Voices, so condensing is a matter of
                // handing it the concatenated voice list. A part that is itself polyphonic
                // contributes all of its voices, in its own order.
                //
                // ⚠️ …with ONE step that is not free: the voice props. LilyPond's
                // \voiceOne/\voiceTwo belong to the STAFF's voices, and
                // MeasureCollector.ResolveVoiceStemDirections runs per PART, so nothing
                // applied them here — each part is monophonic on its own and returns at
                // `voices.Length <= 1`. The stems still came out right, because the renderer
                // re-derives those from the voice index, but a RESTS reads the stamp
                // (ElementCoordinator, ItemSkylineFactory): both parts' rests kept direction
                // 0 and were drawn on the centre line ON TOP OF EACH OTHER. Measured against
                // LilyPond's own \voiceOne/\voiceTwo control, which puts them at ±4:
                // audit/lpreg/pcsil-a-cond.lys vs pcsil-ctl.ly.
                // LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set — the
                // direction the voice number sets goes to every direction-polyphonic grob,
                // and Rest is one of them, which is why the rests and not the stems broke.
                // ⚠️ …and the SECOND step the staff owns: the accidental column. A column two
                // voices stand on has ONE AccidentalPlacement in LilyPond, packed against
                // EVERY voice's heads (StaffAccidentalColumns, CrossVoiceAccidentalColumnTests),
                // and MeasureCollector.ResolveStaffColumns runs that per PART too — so a
                // condensed staff's parts were each packed alone, and the pinned part's flat
                // was placed against its OWN head, inside the displaced part's notehead.
                // MEASURED 2026-10-10 (Lab sessions/p886/cs, the XVB shape across two parts):
                // the lower part's flat at x 34.58 with the upper head at 34.42; the same music
                // as a voice { } { } span puts it at 33.27, left of the whole column, where
                // LilyPond puts it. The scopes this packing reads (engraving style, music font)
                // are opened by the caller, MeasureCollector's phase 3.
                case CondensedStaffSpec condensed:
                    var condensedVoices = StaffAccidentalColumns.Resolve(
                        MeasureCollector.ResolveVoiceStemDirections(
                            CondensedVoices(condensed, getVoices)));
                    return Staff.Create(condensed.Clef, condensedVoices, condensed.InstrumentName)
                        with
                        { ShortInstrumentName = condensed.ShortInstrumentName };

                // TWO parts -> ONE staff, MERGED. Unlike the condensed staff above, the
                // voices that come out are not the voices that went in: the combiner
                // rewrites the music (PartCombiner.Combine), which is what LilyPond's
                // \partCombine does too.
                case CombinedStaffSpec combined:
                    var combineParts = combined.PartNames
                        // A part that rests with ITSELF — LilyPond's << R1 s1 s4 >>, a
                        // voice { } { } span here — settles which of those silences is the
                        // part's before the two parts are compared, because a skip is only a
                        // silence when there is no rest beside it.
                        .Select(name => PartCombiner.ChooseSilenceWithinPart(getVoices(name)))
                        .ToArray();
                    // A part with no music of its own still has to take part in the
                    // analysis — that is how the OTHER part's passage becomes a solo.
                    Voice PartVoice(int i) => i < combineParts.Length && combineParts[i].Length > 0
                        ? combineParts[i][0]
                        : new Voice(combined.PartNames.Length > i ? combined.PartNames[i] : "",
                            ImmutableArray<Measure>.Empty);
                    // Each part's dynamics, asked in the order its bindings were collected.
                    var partDynamics = combined.PartNames
                        .Select(name => combinedDynamics?.Invoke(name))
                        .ToArray();
                    IReadOnlyDictionary<(int Measure, int Item), PartDynamicEvents>? DynamicsOf(int i)
                        => i < partDynamics.Length ? partDynamics[i] : null;
                    var result = PartCombiner.Combine(PartVoice(0), PartVoice(1), DynamicsOf(0), DynamicsOf(1));
                    // ⚠️ A part that is itself polyphonic contributes its FIRST voice to the
                    // combination and its remaining voices to the staff untouched — the
                    // combiner compares two streams, and a voice { } { } span is already two.
                    var extraVoices = combineParts
                        .SelectMany(vs => vs.Skip(1))
                        .ToImmutableArray();
                    // …and what the collector stamped on those parts' items has to be
                    // translated, because none of the three coordinates survives the
                    // rewrite. The staff index recorded here is the OFFSET in the group being
                    // built; ToStaffGroups, the one that knows how many staves stand above
                    // this group, turns it into the global index.
                    addressings?.Add(new CombinedStaffAddressing(
                        StaffIndex: localIndex,
                        FirstPartVoiceCount: combineParts.Length > 0 ? combineParts[0].Length : 0,
                        CombinedVoiceCount: result.Voices.Length,
                        PartItems: result.ItemAddresses));
                    return Staff.Create(combined.Clef,
                            result.Voices.AddRange(extraVoices),
                            combined.InstrumentName)
                        with
                        { PartCombineMarks = result.Marks, ShortInstrumentName = combined.ShortInstrumentName };

                default:
                    throw new InvalidOperationException(
                        $"{item.GetType().Name} does not engrave one staff and cannot be a group member");
            }
        }

        // A group whose members each engrave one staff, as the delimited group of its type.
        StaffGroup LeafGroup(GrandStaffSpec spec)
        {
            var staves = spec.Members
                .Select((member, i) => OneStaff(member, i))
                .ToArray();
            return spec.Type switch
            {
                StaffGroupType.StaffGroup => StaffGroup.CreateBracketGroup(staves),
                StaffGroupType.ChoirStaff => StaffGroup.CreateChoirStaff(staves),
                _ => StaffGroup.CreateGrandStaff(staves),
            };
        }

        // ⚠️ A GROUP HOLDING A GROUP STAYS FLAT: its members become LEAF groups — each
        // plain/condensed/combined member its own single group, each nested group its own leaves
        // — and every leaf carries the innermost OuterStaffGroup around it, whose chain names
        // the rest. That keeps "the groups are a disjoint run of staves" true for every reader
        // that assumes it, and puts each group's own facts (where it is drawn, which gaps it
        // spans, which spacing spec a boundary takes) where they are read: StaffGroup.Outer.
        // A group with no nested group is one leaf, built exactly as before.
        IEnumerable<StaffGroup> Leaves(GrandStaffSpec spec, OuterStaffGroup? around)
        {
            // A row standing on its own band inside the group is a leaf too: the group's
            // staves are no longer one run, and the row's band is laid out as a loose row's is.
            if (!spec.Members.Any(m => m is GrandStaffRenderSpec or LyricsRowSpec))
            {
                yield return LeafGroup(spec) with { Outer = around };
                yield break;
            }
            var self = new OuterStaffGroup(spec.Type, around);
            foreach (var member in spec.Members)
            {
                if (member is GrandStaffRenderSpec inner)
                {
                    foreach (var leaf in Leaves(inner.GrandStaff, self))
                        yield return leaf;
                }
                else if (member is LyricsRowSpec row)
                {
                    yield return StaffGroup.CreateSingle(Staff.CreateTextRow(FirstVoiceOrEmpty(row.PartName))) with { Outer = self };
                }
                else
                {
                    yield return StaffGroup.CreateSingle(OneStaff(member, 0)) with { Outer = self };
                }
            }
        }

        foreach (var item in OrderedItems())
        {
            switch (item)
            {
                case SingleStaffSpec or CondensedStaffSpec or CombinedStaffSpec:
                    yield return StaffGroup.CreateSingle(OneStaff(item, 0));
                    break;

                case GrandStaffRenderSpec grand:
                    foreach (var leaf in Leaves(grand.GrandStaff, null))
                        yield return leaf;
                    break;

                // A tab staff carries EVERY voice of its part, like the notation staff:
                // LilyPond's TabStaff accepts TabVoices and \\ spans work in it. (Until
                // 2026-08-09 it took the primary voice only and a polyphonic part's tab
                // dropped voice two — automatic-polyphony-tabstaff.ly.) The tab draw
                // walk already iterates staff.Voices and places items by TIMING, so the
                // second voice's digits land on the shared columns.
                case TabStaffSpec tab:
                    var tabVoices = getVoices(tab.Staff.VoiceName);
                    if (tabVoices.Length == 0)
                        tabVoices = ImmutableArray.Create(
                            new Voice(tab.Staff.VoiceName, ImmutableArray<Measure>.Empty));
                    var tabStaff = Staff.CreateTab(tab.Tuning, tabVoices, tab.Staff.Clef, tab.Transposition, tab.NumbersOnly) with
                    {
                        TabCapo = tab.Capo,
                        // (`tab m as removeEmpty V`, 2026-11-20: hara-kiri as a staff's)
                        RemoveEmpty = tab.Staff.RemoveEmpty,
                        RemoveFirst = tab.Staff.RemoveFirst,
                    };
                    yield return StaffGroup.CreateSingle(tabStaff);
                    break;

                // Ossia staves don't support intra-staff polyphony; they take the
                // primary voice only.

                case OssiaStaffSpec ossia:
                    var ossiaStaff = Staff.CreateOssia(
                        ossia.Staff.Clef,
                        FirstVoiceOrEmpty(ossia.Staff.VoiceName),
                        ossia.Staff.InstrumentName) with
                    {
                        Lines = ossia.Staff.Lines,
                    };
                    yield return StaffGroup.CreateSingle(ossiaStaff);
                    break;

                case ChordRowSpec chordRow:
                    yield return StaffGroup.CreateSingle(Staff.CreateTextRow(FirstVoiceOrEmpty(chordRow.PartName)));
                    break;

                case LyricsRowSpec lyricsRow:
                    yield return StaffGroup.CreateSingle(Staff.CreateTextRow(FirstVoiceOrEmpty(lyricsRow.PartName)));
                    break;
            }
        }
    }
}