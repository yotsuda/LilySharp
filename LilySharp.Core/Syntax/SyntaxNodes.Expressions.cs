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
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax.InternalSyntax;

namespace LilySharp.Core.Syntax;

/// <summary>
/// Repeat expression: <c>repeat tremolo 8 { ... }</c> — an abbreviation for notes (any other
/// word after <c>repeat</c> is refused by the parser as an unknown repeat type). A repeat that changes the playing order is written in the form
/// (<c>|: A [1. B] :| [2. C]</c>); LilyPond's <c>\repeat volta</c> is refused where it is
/// written (<see cref="DiagnosticCodes.LilyPondRepeatVolta"/>) and its <c>\alternative</c>
/// is an ordinary word.
/// </summary>
public sealed class RepeatExpressionSyntax : SyntaxNode
{
    internal RepeatExpressionSyntax(InternalSyntax.RepeatExpressionGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>repeat</c> keyword token.</summary>
    public SyntaxTokenNode RepeatKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The repeat-kind token (<c>tremolo</c>, or the unknown word written).</summary>
    public SyntaxTokenNode RepeatType => (SyntaxTokenNode)GetChild(1)!;
    /// <summary>The repeat-count token.</summary>
    public SyntaxTokenNode Count => (SyntaxTokenNode)GetChild(2)!;
    /// <summary>The repeated music block.</summary>
    public MusicBlockSyntax Body => (MusicBlockSyntax)GetChild(3)!;
}

/// <summary>
/// A percent mark, <c>%</c> or <c>%N</c>: one repetition of the N bars written before it
/// (docs/percent-repeat-design.md). Inside a <see cref="PercentRepeatSyntax"/> it is one
/// repetition; a mark left outside one (too few bars before it, …) is reported and read as
/// a bar of nothing.
/// </summary>
public sealed class PercentMarkSyntax : SyntaxNode
{
    internal PercentMarkSyntax(InternalSyntax.PercentMarkGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>%</c> / <c>%N</c> token.</summary>
    public SyntaxTokenNode Mark => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The number of bars the mark repeats: <c>%</c> is 1, <c>%N</c> is N; 0 for a
    /// count that is not a number of bars (<c>%0</c>, a count too large to read).</summary>
    public int Bars => LengthOf(Green.GetSlot(0)!.Text);

    internal static int LengthOf(string text) =>
        text.Length == 1 ? 1
        : int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int n) && n is > 0 and <= MaxBars ? n
        : 0;

    /// <summary>The longest body a mark may repeat — a bound so a typo cannot ask for a
    /// million bars; the owner's books repeat at most eight.</summary>
    public const int MaxBars = 64;
}

/// <summary>
/// A percent repeat, grouped by the parser around a run of marks: the bars repeated (their
/// items, bar lines between them included), the bar line closing them, and each mark with
/// the bar lines between the marks (and any line break beside a mark) — the source's own nodes
/// in its order. The bar line after the last mark is outside, and so are the directives at the
/// head of the first bar (Parser.GroupPercentRepeats). <c>a2 b | c d | %2 | %2 |</c> is the
/// pattern three times.
/// </summary>
public sealed class PercentRepeatSyntax : SyntaxNode
{
    internal PercentRepeatSyntax(InternalSyntax.PercentRepeatGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The slot of the bar line that closes the body: the last one before the first
    /// mark (line breaks may stand between the two).</summary>
    private int BodyEndSlot
    {
        get
        {
            int first = 0;
            while (first < SlotCount && Green.GetSlot(first)?.Kind != SyntaxKind.PercentMarkItem)
                first++;
            int bar = first - 1;
            while (bar > 0 && Green.GetSlot(bar)?.Kind != SyntaxKind.Barline)
                bar--;
            return bar;
        }
    }

    /// <summary>The slot of the first mark.</summary>
    private int FirstMarkSlot
    {
        get
        {
            int first = 0;
            while (first < SlotCount && Green.GetSlot(first)?.Kind != SyntaxKind.PercentMarkItem)
                first++;
            return first;
        }
    }

    /// <summary>The items of the bars repeated, in order, the bar lines between them
    /// included and the one closing them not.</summary>
    public IEnumerable<SyntaxNode> BodyItems
    {
        get
        {
            int end = BodyEndSlot;
            for (int i = 0; i < end; i++)
                if (GetChild(i) is { } child)
                    yield return child;
        }
    }

    /// <summary>The bar line that closes the body, before the first mark.</summary>
    public BarlineSyntax BodyEndBar => (BarlineSyntax)GetChild(BodyEndSlot)!;

    /// <summary>The marks, one per repetition.</summary>
    public IEnumerable<PercentMarkSyntax> Marks
    {
        get
        {
            for (int i = BodyEndSlot + 1; i < SlotCount; i++)
                if (Green.GetSlot(i)?.Kind == SyntaxKind.PercentMarkItem)
                    yield return (PercentMarkSyntax)GetChild(i)!;
        }
    }

    /// <summary>The number of bars repeated — every mark's length (the grouping keeps only
    /// marks of one length together).</summary>
    public int Bars => PercentMarkSyntax.LengthOf(Green.GetSlot(FirstMarkSlot)!.GetSlot(0)!.Text);

    /// <summary>How many times the bars are heard: once written, once per mark.</summary>
    public int Count => 1 + Marks.Count();
}

/// <summary>
/// A beat repeat (owner's decision 2026-11-19, Calamo's request 27; docs/percent-repeat-design.md
/// §5): a figure shorter than a bar written in braces, then one <c>%</c> a repetition, all inside
/// the bar — <c>c16 { d32 e d e } % % %</c> is the figure four times. Each mark is as long as the
/// figure and is drawn as LilyPond's beat slash; it sounds the figure again. The parser groups the
/// block with the marks that follow it (Parser.GroupBeatRepeats); a block no mark follows stays a
/// bare <see cref="MusicBlockSyntax"/>, reported (LYS1074).
/// </summary>
public sealed class BeatRepeatSyntax : SyntaxNode
{
    internal BeatRepeatSyntax(InternalSyntax.BeatRepeatGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The figure: the block before the marks.</summary>
    public MusicBlockSyntax Figure => (MusicBlockSyntax)GetChild(0)!;

    /// <summary>The marks, one per repetition.</summary>
    public IEnumerable<PercentMarkSyntax> Marks
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
                if (GetChild(i) is PercentMarkSyntax mark)
                    yield return mark;
        }
    }

    /// <summary>How many times the figure is heard: once written, once per mark.</summary>
    public int Count => SlotCount;
}

/// <summary>
/// Parallel expression: <c>&lt;&lt; expr \\ expr &gt;&gt;</c>
/// </summary>
public sealed class ParallelExpressionSyntax : SyntaxNode
{
    internal ParallelExpressionSyntax(InternalSyntax.ParallelExpressionGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The opening <c>&lt;&lt;</c> token.</summary>
    public SyntaxTokenNode OpenAngle => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The closing <c>&gt;&gt;</c> token.</summary>
    public SyntaxTokenNode CloseAngle => (SyntaxTokenNode)GetChild(SlotCount - 1)!;

    /// <summary>
    /// Gets the voice expressions (music blocks or relative expressions between \\).
    /// </summary>
    public IEnumerable<SyntaxNode> Voices
    {
        get
        {
            for (int i = 1; i < SlotCount - 1; i++)
            {
                var child = GetChild(i);
                if (child is MusicBlockSyntax)
                    yield return child;
            }
        }
    }

    /// <summary>
    /// Each voice block with its optional name (<c>voice sop { … } alt { … }</c> → "sop",
    /// "alt"; <c>voice { … } { … }</c> → null, null). A name token, when present, sits
    /// immediately before its block. A <c>voice</c> keyword clears the pending name — it
    /// appears here only in a file that repeated it (LYS0019) or in the recovered
    /// <c>&lt;&lt; … &gt;&gt;</c> shape.
    /// </summary>
    public IEnumerable<(string? Name, MusicBlockSyntax Block)> NamedVoices
    {
        get
        {
            string? pending = null;
            for (int i = 1; i < SlotCount - 1; i++)
            {
                var child = GetChild(i);
                if (child is MusicBlockSyntax mb)
                {
                    yield return (pending, mb);
                    pending = null;
                }
                else if (child is SyntaxTokenNode t && t.Kind == SyntaxKind.Identifier)
                    pending = t.Text;
                else
                    pending = null; // a separating `voice` keyword
            }
        }
    }

    /// <summary>True for a <c>drums { … }</c> chart (Parser.Drums): its voices are LINES the
    /// page merges by limb, not voices of their own.</summary>
    public bool IsDrums => Green.GetSlot(0)?.Kind == SyntaxKind.DrumsOpener;

    /// <summary>True for a drum chart written as steps, <c>steps { hh "x.x." … }</c>
    /// (Parser.Steps) — a <see cref="IsDrums"/> chart opened by the word <c>steps</c>.</summary>
    public bool IsSteps => IsDrums && Green.GetSlot(0)?.Text == "steps";

    /// <summary>A steps chart's beat as written after <c>steps</c> (<c>steps 4.</c> → 4,
    /// dotted), or null when none is written and a beat is a quarter.</summary>
    public (int Denominator, bool Dotted)? StepsBeat
    {
        get
        {
            if (!IsSteps)
                return null;
            int? denominator = null;
            bool dotted = false;
            for (int i = 1; i < SlotCount - 1; i++)
            {
                var slot = Green.GetSlot(i);
                if (slot?.Kind != SyntaxKind.StepsBeat)
                    break;
                if (slot.Text == ".")
                    dotted = true;
                else if (int.TryParse(slot.Text, out int d))
                    denominator = d;
            }
            return denominator is int n && n is 1 or 2 or 4 or 8 or 16 ? (n, dotted) : null;
        }
    }

    /// <summary>
    /// A chart's lines, each with the side its <c>up</c>/<c>down</c> word puts it on (true =
    /// down), or null where none is written and each kit piece takes its own (hands up, feet
    /// down — <see cref="DrumNameRegistry.IsFootDrum"/>).
    /// </summary>
    public IEnumerable<(MusicBlockSyntax Line, bool? Down)> DrumLines
    {
        get
        {
            bool? pending = null;
            for (int i = 1; i < SlotCount - 1; i++)
            {
                var child = GetChild(i);
                if (child is MusicBlockSyntax line)
                {
                    yield return (line, pending);
                    pending = null;
                }
                else if (child is SyntaxTokenNode { Kind: SyntaxKind.DrumsLineDirection } dir)
                    pending = dir.Text == "down";
            }
        }
    }
}

/// <summary>
/// Key signature: key c major
/// </summary>
public sealed class KeySignatureSyntax : SyntaxNode
{
    internal KeySignatureSyntax(InternalSyntax.KeySignatureGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>key</c> keyword token.</summary>
    public SyntaxTokenNode KeyKeyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The <c>!</c> after the keyword (<c>key! …</c>): drawn even if it changes
    /// nothing. Null when not written.</summary>
    public SyntaxTokenNode? ForceMark => GetChild(1) as SyntaxTokenNode;
    /// <summary>True when <see cref="ForceMark"/> is written.</summary>
    public bool IsForced => ForceMark is not null;

    /// <summary>The word of <c>key none</c>.</summary>
    public const string NoneWord = "none";

    /// <summary>
    /// True for <c>key none</c> (owner's decision 2026-11-15, grammar evaluation 4): no key
    /// signature — on a transposed page too, where a file that writes no key prints the
    /// transposition of C major — and accidentals note by note.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond has no word for it (an atonal part there writes no \key, and a
    /// \transpose of it moves no signature because there is none). It IS the custom signature
    /// of no pitches — <see cref="IsCustom"/> answers true — so every reader that asks "has
    /// this key a tonic?" already reads it: not respelled by a transposition, no tonic for a
    /// phrase or a degree chord to stand on. The word exists so that a writer need not know a
    /// custom signature to say "none".
    /// </remarks>
    public bool IsNone => GetChild(2) is SyntaxTokenNode t && t.Text == NoneWord;

    /// <summary>True for a signature with no tonic: <c>key custom …</c> (slot 2 is the word,
    /// pitches follow) and <c>key none</c> (<see cref="IsNone"/>, no pitch).</summary>
    public bool IsCustom => GetChild(2) is SyntaxTokenNode t
        && (t.Text.Equals("custom", StringComparison.OrdinalIgnoreCase) || t.Text == NoneWord);

    /// <summary>The tonic pitch of a traditional key.</summary>
    public PitchSyntax Pitch => (PitchSyntax)GetChild(2)!;

    /// <summary>How the editor names this key — <c>f major</c>, <c>d minor</c>, <c>d dorian</c>,
    /// or <c>custom</c> for a custom signature, which has no tonic.</summary>
    /// <remarks>The outline and the hover read <see cref="Pitch"/> as if it could be null;
    /// it is a cast, and on <c>key custom …</c> it threw — every book with a custom key lost
    /// its outline (found by the language-server sweep, session 717). The mode is the word
    /// written: until 2026-11-16 it was "major" or else "minor", so <c>key d ionian</c> read
    /// "d minor" (owner's report, the same misreading as the page's key words).</remarks>
    public string DisplayName => IsNone ? NoneWord : IsCustom ? "custom"
        : $"{(GetChild(2) as PitchSyntax)?.PitchName} {(GetChild(3) as SyntaxTokenNode)?.Text ?? (IsMajor ? "major" : "minor")}";
    /// <summary>The mode token (e.g. <c>major</c>, <c>minor</c>).</summary>
    public SyntaxTokenNode Mode => (SyntaxTokenNode)GetChild(3)!;

    /// <summary>True for a major key (a non-custom key whose mode is <c>major</c>).</summary>
    public bool IsMajor => !IsCustom && Mode.Kind == SyntaxKind.MajorKeyword;

    /// <summary>The custom signature's (step 0=C..6=B, alteration) pairs in
    /// print order; empty for a traditional key.</summary>
    public IEnumerable<(int Step, int Alter)> CustomAlterations
    {
        get
        {
            if (!IsCustom) yield break;
            for (int i = 3; i < SlotCount; i++)
                if (GetChild(i) is PitchSyntax p)
                    yield return (
                        "cdefgab".IndexOf(p.BaseName),
                        p.AccidentalOffset);
        }
    }
}

/// <summary>
/// Clef declaration: clef treble
/// </summary>
public sealed class ClefDeclarationSyntax : SyntaxNode
{
    internal ClefDeclarationSyntax(InternalSyntax.ClefDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>clef</c> keyword token.</summary>
    public SyntaxTokenNode ClefKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The <c>!</c> after the keyword (<c>clef! …</c>): drawn even if it changes
    /// nothing. Null when not written.</summary>
    public SyntaxTokenNode? ForceMark => GetChild(1) as SyntaxTokenNode;
    /// <summary>True when <see cref="ForceMark"/> is written.</summary>
    public bool IsForced => ForceMark is not null;
    /// <summary>The clef name token (e.g. <c>treble</c>, <c>bass</c>).</summary>
    public SyntaxTokenNode ClefName => (SyntaxTokenNode)GetChild(2)!;
}

/// <summary>
/// Octave mode directive: <c>octave absolute</c> / <c>octave relative</c>.
/// </summary>
public sealed class OctaveDirectiveSyntax : SyntaxNode
{
    internal OctaveDirectiveSyntax(InternalSyntax.OctaveDirectiveGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>octave</c> keyword token.</summary>
    public SyntaxTokenNode OctaveKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The mode token (<c>absolute</c> or <c>relative</c>).</summary>
    public SyntaxTokenNode Mode => (SyntaxTokenNode)GetChild(1)!;

    /// <summary>True for <c>octave absolute</c>, false for <c>octave relative</c>.</summary>
    public bool IsAbsolute => Mode.Text.Equals("absolute", System.StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Tuplet expression: tuplet 3/2 { ... }
/// </summary>
public sealed class TupletExpressionSyntax : SyntaxNode
{
    internal TupletExpressionSyntax(InternalSyntax.TupletExpressionGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>tuplet</c> keyword token.</summary>
    public SyntaxTokenNode TupletKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The ratio numerator token.</summary>
    public SyntaxTokenNode Numerator => (SyntaxTokenNode)GetChild(1)!;
    /// <summary>The <c>/</c> token.</summary>
    public SyntaxTokenNode Slash => (SyntaxTokenNode)GetChild(2)!;
    /// <summary>The ratio denominator token.</summary>
    public SyntaxTokenNode Denominator => (SyntaxTokenNode)GetChild(3)!;
    /// <summary>The word after the ratio, how the tuplet looks, or null.</summary>
    public SyntaxTokenNode? Appearance => GetChild(4) as SyntaxTokenNode;
    /// <summary>The tuplet's music block.</summary>
    public MusicBlockSyntax Body => (MusicBlockSyntax)GetChild(5)!;

    /// <summary>The word of a tuplet drawn with no number and no bracket.</summary>
    public const string BareWord = "bare";

    /// <summary><c>tuplet 3/2 bare { … }</c>: no number and no bracket on the page, the same
    /// durations and the same beams (owner's decision 2026-11-03).</summary>
    public bool IsBare => Appearance?.Text == BareWord;

    /// <summary>
    /// Gets the tuplet ratio (e.g., 3 for triplets)
    /// </summary>
    /// <remarks>A 0 is refused where it is written (Parser.ExpectCount) and read as a missing
    /// number is, so nothing after the error divides by it (review 2026-12-21).</remarks>
    public int TupletRatio => int.TryParse(Numerator.Text, out int n) && n > 0 ? n : 3;

    /// <summary>
    /// Gets the base division (e.g., 2 for triplets in place of 2)
    /// </summary>
    public int BaseDivision => int.TryParse(Denominator.Text, out int d) && d > 0 ? d : 2;
}

/// <summary>
/// Grace expression: grace { notes } or acciaccatura { notes }
/// </summary>
public sealed class GraceExpressionSyntax : SyntaxNode
{
    internal GraceExpressionSyntax(InternalSyntax.GraceExpressionGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The grace keyword token (<c>grace</c>, <c>acciaccatura</c>, or <c>appoggiatura</c>).</summary>
    public SyntaxTokenNode GraceKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The grace-note music block.</summary>
    public MusicBlockSyntax Body => (MusicBlockSyntax)GetChild(1)!;

    /// <summary>
    /// True if this is an acciaccatura (slashed grace note)
    /// </summary>
    public bool IsAcciaccatura => GraceKeyword.Kind == SyntaxKind.AcciaccaturaKeyword;

    /// <summary>
    /// True if this is an appoggiatura (unslashed grace note)
    /// </summary>
    public bool IsAppoggiatura => GraceKeyword.Kind == SyntaxKind.AppoggiaturaKeyword;

    /// <summary>
    /// True for <c>afterGrace { … }</c>: grace notes AFTER the note written before it, played
    /// at the end of that note and drawn before what follows it (LilyPond's <c>\afterGrace</c>,
    /// which places them at 3/4 of the main note — just before the next column).
    /// </summary>
    public bool IsAfterGrace => GraceKeyword.Kind == SyntaxKind.AfterGraceKeyword;
}

/// <summary>
/// Cue expression: <c>cue { notes }</c> or <c>cue &lt;clef&gt; { notes }</c> — a REGION of
/// cue-sized music, which is the shape LilyPond actually has.
/// </summary>
/// <remarks>
/// LilyPond has no "this note is a cue": its cue is the <c>CueVoice</c> CONTEXT and the size
/// comes from <c>fontSize = #-4</c>, a context property (ly/engraver-init.ly). A per-note
/// mark cannot say where the region starts and ends, and the boundary is observable —
/// MEASURED in audit/lp-geometry/probes/cue-span.ly, a beam, a tie and a slur all fail to
/// cross it (only the accidental state does), so all three would have to be guessed.
/// <para>
/// The optional clef is LilyPond's <c>\cueClef</c>, which is a property of the REGION: it
/// draws a SMALL clef (font-size −4) before the region, positions the cue's notes in that
/// clef, and needs <c>\cueClefUnset</c> after it or the change leaks into the rest of the
/// staff (measured, same probe, books D-WITH / D-NOUNSET).
/// </para>
/// See docs/cue-context-design.md.
/// </remarks>
public sealed class CueExpressionSyntax : SyntaxNode
{
    internal CueExpressionSyntax(InternalSyntax.CueExpressionGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>cue</c> keyword token.</summary>
    public SyntaxTokenNode CueKeyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The cue clef keyword, or null when the region keeps the staff's clef.</summary>
    public SyntaxTokenNode? ClefKeyword => GetChild(1) as SyntaxTokenNode;

    /// <summary>The cue region's music block.</summary>
    public MusicBlockSyntax Body => (MusicBlockSyntax)GetChild(2)!;
}

/// <summary>
/// <c>pass 2 {</c> — the music from here to the matching <see cref="PassEndSyntax"/> sounds on
/// the passes named only and is a rest of its length on the others; the page prints it once,
/// under "2nd time only" (docs/eval4-features-design.md §3).
/// </summary>
/// <remarks>
/// ⚠️ TWO MARKS AMONG THE MUSIC'S ITEMS, not a node around them (as a chords row's ending is,
/// <see cref="VoltaEndSyntax"/>): the notes between them stay the items of the music they are
/// written in, so a beam, a tie, a slur and a bar line run across either mark as if it were not
/// there, and every reader that does not ask about passes reads the music as it always did.
/// The parser pairs them (<c>ParsePass</c>); the page finds the region's first onset through <see cref="Semantics.OnsetMarks"/>.
/// </remarks>
public sealed class PassStartSyntax : SyntaxNode
{
    internal PassStartSyntax(InternalSyntax.PassStartGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The word that opens the region, in a music stream only and only before a number.</summary>
    public const string PassWord = "pass";

    /// <summary>The word before the brace that prints no text over the region.</summary>
    public const string BareWord = "bare";

    /// <summary>The <c>pass</c> word's token.</summary>
    public SyntaxTokenNode Keyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The number tokens, as written.</summary>
    public IEnumerable<SyntaxTokenNode> NumberTokens
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.IntegerLiteral } number)
                    yield return number;
        }
    }

    /// <summary>The passes named, as written (a number that is no pass — 0 — included).</summary>
    public IEnumerable<int> Numbers => NumberTokens.Select(t => int.TryParse(t.Text, out int n) ? n : 0);

    /// <summary>The passes the region sounds on.</summary>
    public Semantics.PassSet Passes => Semantics.PassSet.Of(Numbers);

    /// <summary><c>pass 2 bare {</c>: no text is printed over the region.</summary>
    public bool IsBare => GetChild(SlotCount - 2) is SyntaxTokenNode { Kind: SyntaxKind.Identifier, Text: BareWord };

    /// <summary>What the page prints over the region's first note, or null for a bare one:
    /// "2nd time only", "1st &amp; 3rd time", "1st, 2nd &amp; 4th time" (English, the owner's
    /// decision 2026-11-15).</summary>
    public string? PrintedText => IsBare ? null : TextOf(Passes);

    /// <summary>The text of the passes given, null when there are none.</summary>
    public static string? TextOf(Semantics.PassSet passes)
    {
        var names = Enumerable.Range(1, passes.Max).Where(passes.Contains).Select(Ordinal).ToList();
        return names.Count switch
        {
            0 => null,
            1 => names[0] + " time only",
            _ => string.Join(", ", names.Take(names.Count - 1)) + " & " + names[^1] + " time",
        };
    }

    private static string Ordinal(int n) => n + ((n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch
    {
        1 => "st",
        2 => "nd",
        3 => "rd",
        _ => "th",
    });
}

/// <summary>
/// <c>instrument piccolo</c> in the music — the part changes instrument here: from this point
/// its sound (the MIDI program, the transposition it sounds at), its range and the name the
/// page prints over the change are the preset's; its clef, its key and its notes are as written
/// (docs/eval4-features-design.md §1).
/// </summary>
public sealed class InstrumentSwitchSyntax : SyntaxNode
{
    internal InstrumentSwitchSyntax(InternalSyntax.InstrumentSwitchGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>instrument</c> keyword's token.</summary>
    public SyntaxTokenNode Keyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The value tokens, as a part header's <c>instrument</c> reads them.</summary>
    public IEnumerable<SyntaxTokenNode> ValueTokens
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode token)
                    yield return token;
        }
    }

    /// <summary>The preset, lower-cased (<c>piccolo</c>, <c>electric-bass</c>): the bare words;
    /// empty when none was written.</summary>
    public string Preset => string.Concat(ValueTokens.Where(t => !StringLiteral.IsClosed(t.Text)).Select(t => t.Text)).ToLowerInvariant();

    /// <summary>The quoted names, as a part's are written: the long one first, then the short
    /// one (<c>instrument piccolo "Piccolo" "Picc."</c>).</summary>
    private List<string> Names => ValueTokens.Where(t => StringLiteral.IsClosed(t.Text)).Select(t => StringLiteral.Value(t.Text)).ToList();

    /// <summary>The long name written, or null.</summary>
    public string? LongName => Names is { Count: > 0 } names ? names[0] : null;

    /// <summary>The short name written — what the staff's later systems are headed by from the
    /// change on — or null.</summary>
    public string? ShortName => Names is { Count: > 1 } names ? names[1] : null;

    /// <summary>The name the page prints over the change: the long name written, else the
    /// preset's printed name, else the preset as written.</summary>
    public string PrintedName => LongName ?? Svg.Model.InstrumentDefaults.PrintedName(Preset) ?? Preset;
}

/// <summary>The <c>}</c> that ends the region a <see cref="PassStartSyntax"/> opened.</summary>
public sealed class PassEndSyntax : SyntaxNode
{
    internal PassEndSyntax(InternalSyntax.PassEndGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }
}
