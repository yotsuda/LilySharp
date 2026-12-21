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
/// Property assignment: name: value
/// </summary>
public sealed class PropertyAssignmentSyntax : SyntaxNode
{
    internal PropertyAssignmentSyntax(PropertyAssignmentGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The property name token.</summary>
    public SyntaxTokenNode NameToken => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The <c>:</c> separator token.</summary>
    public SyntaxTokenNode Colon => (SyntaxTokenNode)GetChild(1)!;
    /// <summary>
    /// Gets the value tokens (everything after the colon).
    /// </summary>
    public IEnumerable<SyntaxNode> Values
    {
        get
        {
            // Skip name (0) and colon (1), return rest
            for (int i = 2; i < SlotCount; i++)
            {
                var child = GetChild(i);
                if (child != null)
                    yield return child;
            }
        }
    }
    
    /// <summary>
    /// Gets the written value — ALL value tokens joined, with the surrounding quotes of
    /// a quoted value removed — or null when the assignment has no value.
    /// </summary>
    /// <remarks>
    /// ⚠️ This used to return only the FIRST token, which disagreed with the reader that
    /// was actually used: <c>RenderSpecParser.GetPartProperty</c> joins every token,
    /// because a hyphenated bare value (<c>instrument bass-guitar</c>) is word+minus+word
    /// in the green tree. So the same node had two "values" — <c>bass</c> here and
    /// <c>bass-guitar</c> there — and this one had NO consumers in the whole repository
    /// (measured 2026-08-15, docs/VALUE_SITE_AUDIT.md §7 ①). The join is now written
    /// once, here, and GetPartProperty reads it.
    /// </remarks>
    public string? ValueText
    {
        get
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 2; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode t)
                    sb.Append(t.Text);
            if (sb.Length == 0)
                return null;
            var text = sb.ToString();
            return StringLiteral.IsClosed(text)
                ? StringLiteral.Value(text)
                : text;
        }
    }

    /// <summary>
    /// The assignment's value as a TYPE rather than as text, or null when it has none.
    /// </summary>
    /// <remarks>
    /// The consumers of a part property each used to reinterpret the tokens their own
    /// way — <c>octave</c> parsed the first token, <c>lines</c> parsed the join, and
    /// <c>instrument</c> split the token list (docs/VALUE_SITE_AUDIT.md §1.1 A3). The
    /// numeric ones now read this. <c>instrument</c> still works off the token list
    /// because it splits a preset from a quoted label, which is two values, not one.
    /// </remarks>
    public LysValue? Value
    {
        get
        {
            if (ValueText is not { } text)
                return null;
            // ONE token: the lexer already decided what it is, so ask its KIND rather
            // than re-deriving the type from the joined text. (A quoted value has lost
            // its quotes to ValueText above; FromToken's Trim is then a no-op.)
            var values = Values.ToList();
            if (values.Count == 1 && values[0] is SyntaxTokenNode single)
                return LysValue.FromToken(single.Kind, text);
            // MORE than one token is a run the lexer did not join for us —
            // `instrument piano-left` (word+minus+word), `transpose d'` (pitch+mark).
            // Those are words, not numbers.
            return LysValue.FromToken(SyntaxKind.Identifier, text);
        }
    }
}

/// <summary>
/// Time signature: time 4/4
/// </summary>
public sealed class TimeSignatureSyntax : SyntaxNode
{
    internal TimeSignatureSyntax(InternalSyntax.TimeSignatureGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>time</c> keyword token.</summary>
    public SyntaxTokenNode TimeKeyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The <c>!</c> after the keyword (<c>time! …</c>): drawn even if it changes
    /// nothing. Null when not written.</summary>
    public SyntaxTokenNode? ForceMark => GetChild(1) as SyntaxTokenNode;
    /// <summary>True when <see cref="ForceMark"/> is written.</summary>
    public bool IsForced => ForceMark is not null;
    /// <summary>The <c>:</c> in a part-header <c>time: 4/4</c>; null for the bare music command.</summary>
    public SyntaxTokenNode? Colon => GetChild(2) as SyntaxTokenNode;
    /// <summary>The first numerator token.</summary>
    public SyntaxTokenNode Numerator => (SyntaxTokenNode)GetChild(3)!;

    // Additive meters (time 3+2/8) put extra (+, int) tokens between the
    // first numerator and the slash, so these scan instead of using fixed
    // slot indices.
    private int SlashIndex
    {
        get
        {
            for (int i = 4; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode t && t.Kind == SyntaxKind.Slash)
                    return i;
            return 4;
        }
    }

    /// <summary>True for <c>time none</c> — unmeasured (senza misura).</summary>
    public bool IsSenzaMisura =>
        Numerator.Kind == SyntaxKind.Identifier
        && Numerator.Text.Equals("none", StringComparison.OrdinalIgnoreCase);

    /// <summary>The <c>/</c> separator token, or null when absent (e.g. <c>time none</c>).</summary>
    public SyntaxTokenNode? Slash => GetChild(SlashIndex) as SyntaxTokenNode;
    /// <summary>The denominator token, or null when absent.</summary>
    public SyntaxTokenNode? Denominator => GetChild(SlashIndex + 1) as SyntaxTokenNode;

    /// <summary>
    /// Gets the numerator value — the SUM for additive meters (3+2/8 → 5).
    /// </summary>
    public int Beats
    {
        get
        {
            if (SecondDenominator is { } whole)
                return whole.Units.Sum();
            int sum = 0;
            bool any = false;
            for (int i = 3; i < SlashIndex; i++)
            {
                if (GetChild(i) is SyntaxTokenNode t && int.TryParse(t.Text, out var v))
                {
                    sum += v;
                    any = true;
                }
            }
            // A 0 is refused where it is written (Parser.ExpectCount); read as the missing number is,
            // so nothing after the error divides by it (review 2026-12-21: `time 4/0` threw).
            return any && sum > 0 ? sum : 4;
        }
    }

    /// <summary>The numerator AS WRITTEN ("3+2") for additive meters; null for
    /// a plain single-number meter.</summary>
    public string? BeatsText
    {
        get
        {
            if (SlashIndex == 4)
                return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 3; i < SlashIndex; i++)
                if (GetChild(i) is SyntaxTokenNode t)
                    sb.Append(t.Text);
            return sb.ToString();
        }
    }

    /// <summary>The beat grouping as written after the meter ("2+2+3" for
    /// <c>time 7/8 (2+2+3)</c>), or null when none is written.</summary>
    public string? Grouping
    {
        get
        {
            if (GetChild(SlashIndex + 2) is not SyntaxTokenNode { Kind: SyntaxKind.OpenParen })
                return null;
            var sb = new System.Text.StringBuilder();
            for (int i = SlashIndex + 3; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode t && t.Kind is SyntaxKind.IntegerLiteral or SyntaxKind.Plus)
                    sb.Append(t.Text);
            return sb.Length > 0 ? sb.ToString() : null;
        }
    }

    /// <summary>The sum of <see cref="Grouping"/>'s terms, or null with no grouping.</summary>
    public int? GroupingSum => Grouping?.Split('+').Sum(t => int.TryParse(t, out int v) ? v : 0);

    /// <summary>
    /// Gets the denominator value (e.g., 4 for 4/4).
    /// </summary>
    public int BeatType => SecondDenominator?.Denominator ?? (int.TryParse(Denominator?.Text, out var n) && n > 0 ? n : 4);

    /// <summary>
    /// The bar of a meter written with two denominators — <c>time 2/4+3/8</c>, an ERROR
    /// (LYS0046, <c>Parser.ParseSecondDenominator</c>) whose <c>+ N/D</c> terms the node keeps
    /// after its denominator: the groups in units of the smallest note value (4+3) and that
    /// value (8). <see cref="Beats"/> and <see cref="BeatType"/> read it, so the bars under the
    /// refused meter are measured as the 7/8 that was meant and the one error is all that is
    /// said. Null for every meter the language has.
    /// </summary>
    private (int[] Units, int Denominator)? SecondDenominator
    {
        get
        {
            if (GetChild(SlashIndex + 2) is not SyntaxTokenNode { Kind: SyntaxKind.Plus })
                return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 3; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode t)
                    sb.Append(t.Text);
            return OneDenominator(sb.ToString());
        }
    }

    /// <summary>What to write for a meter of several denominators (<c>2/4+3/8</c> →
    /// <c>time 7/8 (4+3)</c>; <c>2/4+3/4</c> → <c>time 2+3/4</c>), or null when its terms are
    /// not ones a bar can be counted in.</summary>
    internal static string? OneDenominatorSpelling(string written)
    {
        if (OneDenominator(written) is not (var units, var denominator))
            return null;
        bool oneValue = written.Split('+').Where(t => t.Contains('/')).Select(t => t[(t.IndexOf('/') + 1)..]).Distinct().Count() == 1;
        return oneValue
            ? $"time {string.Join('+', units)}/{denominator}"
            : $"time {units.Sum()}/{denominator} ({string.Join('+', units)})";
    }

    // "2/4+3/8" → ([4, 3], 8); "3+2/8+1/4" → ([3, 2, 2], 8). Null unless every term is
    // whole numbers over a power of two.
    private static (int[] Units, int Denominator)? OneDenominator(string written)
    {
        var terms = new List<(int Beats, int Denominator)>();
        var pending = new List<int>();
        foreach (string piece in written.Split('+'))
        {
            string[] parts = piece.Split('/');
            if (parts.Length > 2 || !int.TryParse(parts[0], out int beats) || beats <= 0 || beats > 999)
                return null;
            pending.Add(beats);
            if (parts.Length == 1)
                continue;
            if (!int.TryParse(parts[1], out int value) || value <= 0 || value > 128 || (value & (value - 1)) != 0)
                return null;
            terms.AddRange(pending.Select(b => (b, value)));
            pending.Clear();
        }
        if (terms.Count == 0 || pending.Count > 0)
            return null;
        int denominator = terms.Max(t => t.Denominator);
        return ([.. terms.Select(t => t.Beats * (denominator / t.Denominator))], denominator);
    }
}

/// <summary>
/// Tempo declaration: tempo "Allegro" 4 = 120 or tempo 120
/// </summary>
public sealed class TempoDeclarationSyntax : SyntaxNode
{
    internal TempoDeclarationSyntax(InternalSyntax.TempoDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>tempo</c> keyword token.</summary>
    public SyntaxTokenNode TempoKeyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The <c>:</c> in a part-header <c>tempo: 120</c>; null for the bare music command.</summary>
    public SyntaxTokenNode? Colon => GetChild(1) as SyntaxTokenNode;

    /// <summary>The <c>!</c> right after the keyword (<c>tempo! "Più mosso" 4 = 108</c>), or
    /// null: it leads the value run (slot 2), and <see cref="Values"/> leaves it out.</summary>
    public SyntaxTokenNode? ForceMark
        => GetChild(2) is SyntaxTokenNode { Kind: SyntaxKind.DashedBar } bang ? bang : null;

    /// <summary>True for <c>tempo! …</c> — print it even where it restates the tempo standing
    /// (<see cref="Semantics.SectionHeaders.RestatesTempo(TempoDeclarationSyntax, TempoValue?)"/>).</summary>
    public bool IsForced => ForceMark is not null;

    /// <summary>
    /// Gets all value tokens after the keyword (and the optional header colon).
    /// </summary>
    public IEnumerable<SyntaxNode> Values
    {
        get
        {
            // Slot 0 is the keyword, slot 1 is the optional colon; values follow — after the
            // `!` of `tempo!`, which is no value.
            for (int i = IsForced ? 3 : 2; i < SlotCount; i++)
            {
                var child = GetChild(i);
                if (child != null)
                    yield return child;
            }
        }
    }

    /// <summary>
    /// What the value run MEANS, read in one pass — the marking, the beat unit and its
    /// dots, the bpm and the swing subdivision together.
    /// </summary>
    /// <remarks>
    /// A consumer that wants more than one of them should read THIS once rather than
    /// several of the properties below, each of which re-reads the run.
    /// </remarks>
    public TempoValue Value => TempoValue.FromTokens(Values.OfType<SyntaxTokenNode>());

    /// <summary>
    /// Where the pieces <see cref="Value"/> reads stand in the source — each a token's
    /// <c>Span.Start</c>, 0 when the run does not write it: the beat unit (<c>tempo |4 = 120</c>),
    /// the bpm (<c>tempo |120</c>), the feel word (<c>tempo 120 |swing</c>) and the swung
    /// value after it (<c>swing |16</c>). The drawn mark stamps each piece with its own so the
    /// preview jumps to and highlights the part clicked (user request 2026-09-26).
    /// </summary>
    /// <remarks>Picked by <see cref="TempoValue.FromTokens"/>'s own rules: the bpm is the
    /// LAST integer before a feel word, the unit the last integer before the <c>=</c>, the
    /// feel word the first one, the swung value the first integer after it.</remarks>
    public (int Unit, int Count, int Feel, int SwingValue) ValuePositions
    {
        get
        {
            int unit = 0, count = 0, feel = 0, swingValue = 0, candidate = 0;
            bool sawEquals = false;
            foreach (var token in Values.OfType<SyntaxTokenNode>())
            {
                switch (token.Kind)
                {
                    case SyntaxKind.Identifier when TempoValue.IsFeelWord(token.Text):
                        if (feel == 0) feel = token.Span.Start;
                        break;
                    case SyntaxKind.IntegerLiteral when feel != 0:
                        if (swingValue == 0 && int.TryParse(token.Text, out _))
                            swingValue = token.Span.Start;
                        break;
                    case SyntaxKind.IntegerLiteral:
                        if (!int.TryParse(token.Text, out _)) break;
                        count = token.Span.Start;
                        if (!sawEquals) candidate = token.Span.Start;
                        break;
                    case SyntaxKind.DecimalLiteral when feel == 0:
                        count = token.Span.Start;      // a count with a fraction (TempoValue.BpmExact)
                        break;
                    case SyntaxKind.Equals when !sawEquals:
                        sawEquals = true;
                        unit = candidate;
                        break;
                }
            }
            return (unit, count, feel, swingValue);
        }
    }

    /// <summary>
    /// The tempo marking (e.g., "Allegro"), if present — a bare word in the FIRST
    /// value position (<c>tempo Comodo 4 = 84</c>) or a quoted string.
    /// </summary>
    public string? Marking => Value.Marking;

    /// <summary>
    /// The note value made to swing by a trailing 'swing'/'shuffle' word, or 0 for no
    /// swing: <c>tempo 120 swing</c> = 8 (eighths), <c>tempo 120 swing 16</c> = 16
    /// (sixteenths). Drives the swing-feel equation drawn beside the metronome mark.
    /// </summary>
    public int SwingSubdivision => Value.SwingSubdivision;

    /// <summary>The BPM, if present.</summary>
    public int? Bpm => Value.Bpm;

    /// <summary>The count the page prints: <see cref="Bpm"/>, or null when the run ends in
    /// <c>bare</c> (<see cref="TempoValue.PrintedBpm"/>).</summary>
    public int? PrintedBpm => Value.PrintedBpm;

    /// <summary>
    /// The beat unit (e.g., 4 for quarter note), or null when the run has no <c>=</c> —
    /// <c>tempo 140</c> is a bpm, and reading its 140 as a beat unit printed a
    /// 140th-note metronome glyph once already.
    /// </summary>
    public int? BeatUnit => Value.BeatUnit;

    /// <summary>Augmentation dots on the beat unit (<c>4. = 116</c> → 1).</summary>
    public int BeatDots => Value.BeatDots;
}

/// <summary>
/// Partial (anacrusis) declaration: partial 4 — declares the following measure a
/// pickup of the given duration. LILYPOND-REF: ly/music-functions-init.ly:1697-1705 partial = context-spec-music 'Timing
/// (the 'partial' music function: a PartialSet on the Timing context).
/// </summary>
public sealed class PartialDeclarationSyntax : SyntaxNode
{
    internal PartialDeclarationSyntax(InternalSyntax.PartialDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>partial</c> keyword token.</summary>
    public SyntaxTokenNode PartialKeyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The pickup length as a duration node (number + optional dots).</summary>
    public DurationSyntax Duration => (DurationSyntax)GetChild(1)!;

    /// <summary>The count of a <c>partial 8*5</c>: how many of <see cref="Duration"/>; 1 when none
    /// is written.</summary>
    public int Count => GetChild(3) is SyntaxTokenNode { Text: var text } && int.TryParse(text, out int count) && count > 0 ? count : 1;

    /// <summary>The pickup length as a metric fraction (e.g. 1/4 for 'partial 4', 5/8 for
    /// 'partial 8*5').</summary>
    public Fraction ToFraction() => Duration.ToFraction() * new Fraction(Count, 1);
}

/// <summary>
/// Metadata declaration: title "value" or tempo 120
/// </summary>
public sealed class MetadataDeclarationSyntax : SyntaxNode
{
    internal MetadataDeclarationSyntax(MetadataDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The metadata keyword token (e.g. title, composer, tempo).</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>
    /// Gets the keyword text (e.g., "title", "tempo", "time").
    /// </summary>
    public string Keyword => KeywordToken.Text;

    /// <summary>
    /// Gets all value tokens after the keyword.
    /// </summary>
    public IEnumerable<SyntaxNode> Values
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
            {
                var child = GetChild(i);
                if (child != null)
                    yield return child;
            }
        }
    }

    /// <summary>
    /// Gets the first string literal value, if any.
    /// </summary>
    public string? StringValue
    {
        get
        {
            foreach (var value in Values)
            {
                if (value is SyntaxTokenNode token && token.Kind == SyntaxKind.StringLiteral)
                    return StringLiteral.Value(token.Text);
            }
            return null;
        }
    }

    /// <summary>
    /// Gets the first integer value, if any.
    /// </summary>
    public int? IntegerValue
    {
        get
        {
            foreach (var value in Values)
            {
                if (value is SyntaxTokenNode token &&
                    (token.Kind == SyntaxKind.IntegerLiteral))
                {
                    if (int.TryParse(token.Text, out var result))
                        return result;
                }
            }
            return null;
        }
    }
}

/// <summary>
/// Font directive — <c>fonts { KEY VALUE… }</c>, binding a face per text role.
/// With a name it is a DECLARATION at the top level (<c>fonts house { … }</c>) and a
/// REFERENCE inside a score (<c>fonts house</c>, optionally with an override block) —
/// which of the two is decided by position, the way a <c>title</c> is the file's or the
/// score's.
/// ⚠️ A node whose <c>IsBlock</c> is false and whose <c>NameToken</c> is null is the
/// REMOVED one-line form, kept in the tree (with its diagnostic) so no source position
/// slides — it binds nothing.
/// </summary>
/// <remarks>
/// The green node holds the block's tokens FLAT (the parser only found the extent), so
/// the entries are read back here. That keeps a growing role vocabulary out of the
/// syntax tree: adding a role adds a word to <c>TextRoles</c> and nothing else.
/// </remarks>
public sealed class FontDeclarationSyntax : SyntaxNode
{
    internal FontDeclarationSyntax(FontDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>font</c> keyword token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>
    /// The block's name — <c>house</c> in <c>fonts house { … }</c> — or null for the
    /// unnamed file default (and for the refused bare-value form, whose first stray
    /// token is a quoted string or a number, never a word).
    /// </summary>
    public SyntaxTokenNode? NameToken
    {
        get
        {
            if (SlotCount > 1 && GetChild(1) is SyntaxTokenNode t
                && t.Kind != SyntaxKind.OpenBrace
                && t.Kind != SyntaxKind.StringLiteral
                && t.Text.Length > 0 && char.IsLetter(t.Text[0]))
                return t;
            return null;
        }
    }

    /// <summary>True when this directive carries a <c>{ … }</c> block (after its name,
    /// when it has one).</summary>
    public bool IsBlock
    {
        get
        {
            int i = NameToken != null ? 2 : 1;
            return SlotCount > i && GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };
        }
    }

    /// <summary>
    /// The font name — the first quoted string literal's unquoted value, or null if
    /// absent.
    /// </summary>
    /// <remarks>
    /// ⚠️ In the BLOCK form this is the first name of the first entry and means very
    /// little; a reader that wants every face the directive asks for wants
    /// <see cref="NamedFaces"/>, which is what the embed check uses.
    /// </remarks>
    public string? FontName
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
            {
                if (GetChild(i) is SyntaxTokenNode token && token.Kind == SyntaxKind.StringLiteral)
                    return StringLiteral.Value(token.Text);
            }
            return null;
        }
    }

    /// <summary>
    /// True iff the <c>embedded</c> keyword is present — trailing on the one-liner, or as
    /// a bare entry in the block.
    /// </summary>
    public bool Embedded
    {
        get
        {
            for (int i = 1; i < SlotCount; i++)
            {
                if (GetChild(i) is SyntaxTokenNode token && token.Kind == SyntaxKind.EmbeddedKeyword)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Every TEXT face name this directive asks for, in source order, deduplicated.
    /// The music font's names (<c>music "Bravura"</c>) are not faces — they are neither
    /// installed nor embedded as text — and are left out; a refused blockless directive
    /// still yields its strings, so the warning on them can be made.</summary>
    public IReadOnlyList<string> NamedFaces()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        if (IsBlock)
        {
            foreach (var entry in Entries)
            {
                if (Rendering.TextRoles.IsMusicKey(entry.Key))
                    continue;
                foreach (var name in entry.Names)
                    if (name.Length > 0 && seen.Add(name))
                        result.Add(name);
            }
            return result;
        }
        for (int i = 1; i < SlotCount; i++)
        {
            if (GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.StringLiteral } token)
            {
                string name = StringLiteral.Value(token.Text);
                if (name.Length > 0 && seen.Add(name))
                    result.Add(name);
            }
        }
        return result;
    }

    /// <summary>
    /// One <c>KEY ATTRIBUTE…</c> entry of the block form.
    /// </summary>
    /// <param name="Key">The key as written — a role, a group, or a generic family.</param>
    /// <param name="KeyToken">The key's token, for a diagnostic's span.</param>
    /// <param name="Names">Quoted face names, in preference order; empty when the entry
    /// names no face.</param>
    /// <param name="Attributes">Every other token after the key, in source order: the
    /// attribute words (<c>as</c> / <c>step</c> / <c>size</c> / <c>bold</c> / <c>italic</c>
    /// / <c>regular</c>, see <c>TextRoles.AttributeWords</c>) and the sign and number
    /// tokens that follow <c>step</c> and <c>size</c>. What they MEAN is
    /// <c>FontPlanReader</c>'s to say; this node only knows where the entry ends.</param>
    public readonly record struct Entry(
        string Key,
        SyntaxTokenNode KeyToken,
        IReadOnlyList<string> Names,
        IReadOnlyList<SyntaxTokenNode> Attributes);

    /// <summary>
    /// The block's entries. Empty for the one-liner form.
    /// </summary>
    /// <remarks>
    /// An entry runs from its key to the next KEY — there is no separator in this
    /// language — so a bare word CONTINUES the open entry only when it is one of the
    /// closed attribute vocabulary (<c>as step size bold italic regular</c>) and opens the
    /// next entry otherwise. Numbers and signs continue the entry they stand in (they are
    /// <c>step</c>'s and <c>size</c>'s operands). That closed vocabulary is why the
    /// grammar has no separator: any other bare word would be indistinguishable from the
    /// next entry's key, and a grammar where <c>lyrics Georgia</c> silently binds nothing
    /// is worse than one that refuses the unquoted name.
    /// <para>
    /// ⚠️ A bare family word after a key (<c>chord serif</c>) does NOT continue the
    /// entry (2026-09-08): the redirect is spelled <c>chord as serif</c>, so a role and a
    /// family may never both be bare words in one entry. <c>chord serif</c> opens a
    /// <c>serif</c> entry with no face, which the reader refuses and answers with the
    /// <c>as</c> form.
    /// </para>
    /// </remarks>
    public IReadOnlyList<Entry> Entries
    {
        get
        {
            if (!IsBlock)
                return [];
            var entries = new List<Entry>();
            SyntaxTokenNode? keyToken = null;
            var names = new List<string>();
            var attributes = new List<SyntaxTokenNode>();

            void Flush()
            {
                if (keyToken != null)
                    entries.Add(new Entry(keyToken.Text, keyToken, [.. names], [.. attributes]));
                keyToken = null;
                names.Clear();
                attributes.Clear();
            }

            for (int i = NameToken != null ? 3 : 2; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token)
                    continue;
                switch (token.Kind)
                {
                    case SyntaxKind.CloseBrace:
                        continue;
                    case SyntaxKind.StringLiteral:
                        names.Add(StringLiteral.Value(token.Text));
                        continue;
                    case SyntaxKind.EmbeddedKeyword:
                        // Read by Embedded; it ends the entry it trails.
                        Flush();
                        continue;
                    case SyntaxKind.Plus or SyntaxKind.Minus
                        or SyntaxKind.IntegerLiteral or SyntaxKind.DecimalLiteral:
                        // An operand of step/size. Before any key it belongs to nothing
                        // and is dropped here; the reader cannot name it, but the parser
                        // already refused a block that opens with one (LYS8006).
                        if (keyToken != null)
                            attributes.Add(token);
                        continue;
                }
                // A bare word: an attribute word CONTINUES the open entry — and so does the
                // family word right after `as`, which is that attribute's operand — anything
                // else opens a new one, including an attribute word before any key, which the
                // reader then names as misplaced (LYS8015).
                if (keyToken != null
                    && (Rendering.TextRoles.IsAttributeWord(token.Text)
                        || (attributes.Count > 0
                            && attributes[^1].Text.Equals("as", StringComparison.Ordinal)
                            && Rendering.TextRoles.TryParseFamily(token.Text, out _))))
                {
                    attributes.Add(token);
                    continue;
                }
                Flush();
                keyToken = token;
            }
            Flush();
            return entries;
        }
    }
}

/// <summary>
/// Paper directive — <c>paper { KEY VALUE… }</c>, setting the page's dimensions.
/// ⚠️ A node whose <c>IsBlock</c> is false is the refused blockless form, kept in the
/// tree (with its diagnostic) so no source position slides — it sets nothing.
/// </summary>
/// <remarks>
/// The green node holds the block's tokens FLAT, like the font block's: the entries are
/// read back here, so a growing paper vocabulary grows <c>PaperPlanReader</c>'s table
/// and nothing in the syntax tree. The one shape the font walker does not have is the
/// NESTED spacing block (<c>systemSystemSpacing { basicDistance 12 }</c>), which this
/// walker tracks with a brace depth of at most one — the parser refuses a deeper one.
/// </remarks>
public sealed class PaperDeclarationSyntax : SyntaxNode
{
    internal PaperDeclarationSyntax(PaperDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>paper</c> keyword token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>
    /// The block's name — <c>partbook</c> in <c>paper partbook { … }</c> — or null for
    /// the unnamed file default (and for the refused bare-value form, whose stray
    /// tokens are numbers or strings, never a word). A named node is a DECLARATION at
    /// the top level and a REFERENCE inside a score, like the fonts one.
    /// </summary>
    public SyntaxTokenNode? NameToken
    {
        get
        {
            if (SlotCount > 1 && GetChild(1) is SyntaxTokenNode t
                && t.Kind != SyntaxKind.OpenBrace
                && t.Kind != SyntaxKind.StringLiteral
                && t.Text.Length > 0 && char.IsLetter(t.Text[0]))
                return t;
            return null;
        }
    }

    /// <summary>True when this directive carries a <c>{ … }</c> block (after its name,
    /// when it has one).</summary>
    public bool IsBlock
    {
        get
        {
            int i = NameToken != null ? 2 : 1;
            return SlotCount > i && GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };
        }
    }

    /// <summary>
    /// One <c>KEY value</c> line of a nested spacing block.
    /// </summary>
    /// <param name="Key">The sub-key as written (<c>basicDistance</c>, …).</param>
    /// <param name="KeyToken">The sub-key's token, for a diagnostic's span.</param>
    /// <param name="MinusToken">The sign, when the value is negative.</param>
    /// <param name="NumberToken">The value's number token, or null when none followed.</param>
    /// <param name="UnitToken">The glued unit suffix (<c>mm</c>/<c>cm</c>/<c>in</c>), if any.</param>
    /// <param name="StringToken">A stray quoted value — no sub-key takes one, and the
    /// reader refuses it where it stands.</param>
    public readonly record struct SubEntry(
        string Key,
        SyntaxTokenNode KeyToken,
        SyntaxTokenNode? MinusToken,
        SyntaxTokenNode? NumberToken,
        SyntaxTokenNode? UnitToken,
        SyntaxTokenNode? StringToken);

    /// <summary>
    /// One entry of the block form: a scalar (<c>paperWidth 210mm</c>), a bare flag
    /// (<c>raggedRight</c>), or a nested spacing block
    /// (<c>systemSystemSpacing { … }</c>).
    /// </summary>
    /// <param name="Key">The key as written.</param>
    /// <param name="KeyToken">The key's token, for a diagnostic's span.</param>
    /// <param name="MinusToken">The sign, when the scalar value is negative.</param>
    /// <param name="NumberToken">The scalar value's number token, or null.</param>
    /// <param name="UnitToken">The glued unit suffix, if any.</param>
    /// <param name="StringToken">The quoted value, when the entry has one — a paper
    /// name that carries a space: <c>size "ansi a"</c>.</param>
    /// <param name="BareValue">The bare word value of a <c>size</c> entry —
    /// <c>size jisb5</c> — assembled from the glued token run after the key
    /// (<c>b5</c> lexes as a pitch and a duration, <c>17x11</c> as a number and a
    /// word; adjacency joins them back into the one name they spell).</param>
    /// <param name="BareValueSpan">Where that run stands, for a diagnostic.</param>
    /// <param name="HasBlock">True when the key is followed by a nested block.</param>
    /// <param name="SubEntries">The nested block's lines; empty otherwise.</param>
    public readonly record struct Entry(
        string Key,
        SyntaxTokenNode KeyToken,
        SyntaxTokenNode? MinusToken,
        SyntaxTokenNode? NumberToken,
        SyntaxTokenNode? UnitToken,
        SyntaxTokenNode? StringToken,
        string? BareValue,
        TextSpan BareValueSpan,
        bool HasBlock,
        IReadOnlyList<SubEntry> SubEntries);

    /// <summary>
    /// The block's entries. Empty for the blockless form.
    /// </summary>
    /// <remarks>
    /// An entry runs from its key to the next KEY, the same convention as the font
    /// block — there is no separator in this language. A unit suffix is a word GLUED to
    /// its number (<c>210mm</c>, one quantity, like LilyPond's <c>210\mm</c>): a spaced
    /// <c>210 mm</c> reads as a new key named <c>mm</c>, which the reader refuses with
    /// the glued spelling in the message rather than binding a second spelling silently.
    /// </remarks>
    public IReadOnlyList<Entry> Entries
    {
        get
        {
            if (!IsBlock)
                return [];
            var entries = new List<Entry>();
            SyntaxTokenNode? keyToken = null, minus = null, number = null, unit = null, str = null;
            bool hasBlock = false;
            string? bare = null;
            int bareStart = 0, bareEnd = 0;
            List<SubEntry> subEntries = [];
            SyntaxTokenNode? subKeyToken = null, subMinus = null, subNumber = null, subUnit = null, subStr = null;
            int depth = 0;

            void FlushSub()
            {
                if (subKeyToken != null)
                    subEntries.Add(new SubEntry(subKeyToken.Text, subKeyToken, subMinus, subNumber, subUnit, subStr));
                subKeyToken = null; subMinus = null; subNumber = null; subUnit = null; subStr = null;
            }

            void Flush()
            {
                FlushSub();
                if (keyToken != null)
                    entries.Add(new Entry(keyToken.Text, keyToken, minus, number, unit, str,
                        bare, new TextSpan(bareStart, Math.Max(0, bareEnd - bareStart)),
                        hasBlock, [.. subEntries]));
                keyToken = null; minus = null; number = null; unit = null; str = null;
                bare = null; bareStart = 0; bareEnd = 0;
                hasBlock = false;
                subEntries = [];
            }

            for (int i = NameToken != null ? 3 : 2; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token)
                    continue;

                // The bare word value of a `size` entry: `size b5` — its FIRST token is
                // whatever stands after the key (b5 lexes as a pitch and a duration,
                // 17x11 as a number and a word), and the run extends while each token is
                // GLUED to the last, so the one name comes back as the one word it
                // spells. `size` is matched by TEXT, the way the fonts walker asks
                // TextRoles about a family word: only the key knows a word is a value.
                if (depth == 0 && keyToken != null
                    && string.Equals(keyToken.Text, "size", StringComparison.Ordinal)
                    && number == null && str == null && !hasBlock
                    && token.Kind != SyntaxKind.OpenBrace
                    && token.Kind != SyntaxKind.CloseBrace
                    && token.Kind != SyntaxKind.StringLiteral
                    && (bare == null || token.Span.Start == bareEnd))
                {
                    if (bare == null)
                        bareStart = token.Span.Start;
                    bare = (bare ?? "") + token.Text;
                    bareEnd = token.Span.End;
                    continue;
                }

                switch (token.Kind)
                {
                    case SyntaxKind.OpenBrace:
                        // The parser refused any deeper brace, so this opens the one
                        // nested spacing block of the OPEN entry.
                        depth = 1;
                        hasBlock = true;
                        continue;
                    case SyntaxKind.CloseBrace:
                        if (depth == 1) { depth = 0; continue; }
                        continue; // the block's own closer
                    case SyntaxKind.Minus:
                        if (depth == 1) subMinus = token; else minus = token;
                        continue;
                    case SyntaxKind.IntegerLiteral:
                    case SyntaxKind.DecimalLiteral:
                        if (depth == 1) subNumber ??= token; else number ??= token;
                        continue;
                    case SyntaxKind.StringLiteral:
                        if (depth == 1) subStr ??= token; else str ??= token;
                        continue;
                }
                // A word. Glued to the entry's number it is that number's UNIT;
                // anything else starts the next entry (or sub-entry).
                if (depth == 1)
                {
                    if (subNumber != null && subUnit == null && token.Span.Start == subNumber.Span.End)
                    {
                        subUnit = token;
                        continue;
                    }
                    FlushSub();
                    subKeyToken = token;
                }
                else
                {
                    if (number != null && unit == null && token.Span.Start == number.Span.End)
                    {
                        unit = token;
                        continue;
                    }
                    Flush();
                    keyToken = token;
                }
            }
            Flush();
            return entries;
        }
    }
}

/// <summary>
/// Layout directive — <c>layout { KEY VALUE… }</c>, the score-wide display switches
/// (<c>markTempo stacked|beside</c>, <c>barNumbers lines|none|every N</c>). ⚠️ A node whose
/// <c>IsBlock</c> is false is the refused blockless form, kept in the tree (with its
/// diagnostic) so no source position slides — it sets nothing.
/// </summary>
/// <remarks>
/// The green node holds the block's tokens FLAT, like the paper block's: the entries are
/// read back here, so a growing layout vocabulary grows <c>LayoutPlanReader</c>'s table
/// and nothing in the syntax tree. A brace inside the block — which the parser refuses, as no
/// key opens a block — belongs to its entry whole with what it holds, braces included, and no
/// word inside it is a key. An entry runs from its key to the next
/// KEY, and a word is a key when it opens the block or is one of the known keys
/// (<see cref="SyntaxFacts.LayoutKeyVocabulary"/>): the value words are a closed vocabulary
/// disjoint from the keys, so <c>marks sideways</c> keeps <c>sideways</c> as the value the
/// reader refuses, and <c>mark beside</c> refuses <c>mark</c> as the key it is.
/// </remarks>
public sealed class LayoutDeclarationSyntax : SyntaxNode
{
    internal LayoutDeclarationSyntax(LayoutDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>layout</c> keyword token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>
    /// The block's name — <c>chart</c> in <c>layout chart { … }</c> — or null for the
    /// unnamed file default (and for the refused bare-value form, whose stray tokens are
    /// numbers or strings, never a word). A named node is a DECLARATION at the top level
    /// and a REFERENCE inside a score, like the paper one.
    /// </summary>
    public SyntaxTokenNode? NameToken
    {
        get
        {
            if (SlotCount > 1 && GetChild(1) is SyntaxTokenNode t
                && t.Kind != SyntaxKind.OpenBrace
                && t.Kind != SyntaxKind.StringLiteral
                && t.Text.Length > 0 && char.IsLetter(t.Text[0]))
                return t;
            return null;
        }
    }

    /// <summary>True when this directive carries a <c>{ … }</c> block (after its name,
    /// when it has one).</summary>
    public bool IsBlock
    {
        get
        {
            int i = NameToken != null ? 2 : 1;
            return SlotCount > i && GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };
        }
    }

    /// <summary>
    /// One entry of the block: a key and the value tokens that follow it up to the next
    /// key (<c>markTempo beside</c> — one word; <c>barNumbers every 4</c> — a word and a number).
    /// </summary>
    /// <param name="Key">The key as written.</param>
    /// <param name="KeyToken">The key's token, for a diagnostic's span.</param>
    /// <param name="Values">The value tokens, in source order — a nested block's tokens, its
    /// braces included, among them; empty when none followed.</param>
    public readonly record struct Entry(
        string Key,
        SyntaxTokenNode KeyToken,
        IReadOnlyList<SyntaxTokenNode> Values);

    /// <summary>The block's entries. Empty for the blockless form.</summary>
    public IReadOnlyList<Entry> Entries
    {
        get
        {
            if (!IsBlock)
                return [];
            var entries = new List<Entry>();
            SyntaxTokenNode? keyToken = null;
            string? dottedKey = null;   // `Stem.thickness`: the key's whole name, when dotted
            var values = new List<SyntaxTokenNode>();

            void Flush()
            {
                if (keyToken != null)
                    entries.Add(new Entry(dottedKey ?? keyToken.Text, keyToken, [.. values]));
                keyToken = null;
                dottedKey = null;
                values.Clear();
            }

            int depth = 0;
            for (int i = NameToken != null ? 3 : 2; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token)
                    continue;
                // A block the parser refused is its entry's, braces and all, and nothing
                // inside it is a key; with no key before it, it is skipped with its contents.
                // The layout block's own closer ends it.
                if (token.Kind == SyntaxKind.OpenBrace)
                {
                    depth++;
                    if (keyToken != null)
                        values.Add(token);
                    continue;
                }
                if (token.Kind == SyntaxKind.CloseBrace)
                {
                    if (depth == 0)
                        break;
                    depth--;
                    if (keyToken != null)
                        values.Add(token);
                    continue;
                }
                if (depth > 0)
                {
                    if (keyToken != null)
                        values.Add(token);
                    continue;
                }

                bool isWord = token.Text.Length > 0 && char.IsLetter(token.Text[0]);
                // `Stem.thickness` — a word, a glued dot and a word (the parser lets the dot in
                // only so): ONE key, a grob's property, cut whether or not it is known so the
                // reader refuses an unknown one by its whole name. The key token is the grob's.
                if (isWord && i + 2 < SlotCount
                    && GetChild(i + 1) is SyntaxTokenNode { Kind: SyntaxKind.Dot }
                    && GetChild(i + 2) is SyntaxTokenNode property
                    && property.Text.Length > 0 && char.IsLetter(property.Text[0]))
                {
                    Flush();
                    keyToken = token;
                    dottedKey = token.Text + "." + property.Text;
                    i += 2;
                    continue;
                }
                // A key written in the wrong case cuts too, so it is refused as a key (with
                // its right spelling) rather than read as the previous entry's value.
                if (isWord && (keyToken == null || SyntaxFacts.IsLayoutKey(token.Text)
                               || SyntaxFacts.LayoutKeyCaseOnlyMatch(token.Text) != null))
                {
                    Flush();
                    keyToken = token;
                    continue;
                }
                if (keyToken != null)
                    values.Add(token);
                else
                {
                    // A number or a string before any key: an entry with no key to hang
                    // on, refused by the reader as a key that is not one.
                    keyToken = token;
                }
            }
            Flush();
            return entries;
        }
    }
}

/// <summary>
/// The file's chord-shape table — <c>chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }</c>,
/// a top-level block written once: the shape each chord draws wherever it is named, the piece's
/// DATA rather than one edition's display (owner's decision 2026-10-31, docs/ROADMAP.md
/// "Chord diagrams: one key doing four jobs" §4). A node whose <see cref="IsBlock"/> is
/// false is the refused blockless form, kept in the tree so no source position slides.
/// </summary>
/// <remarks>
/// The green node holds the block's tokens FLAT, braces included, like the layout block's:
/// the entries are read back by <c>Semantics.ChordShapesDirective</c>, which re-joins a chord
/// symbol's glued run (<c>C#m7-5/G</c>) by adjacency. A <c>section NAME { … }</c> nests one level.
/// </remarks>
public sealed class ChordShapesDeclarationSyntax : SyntaxNode
{
    internal ChordShapesDeclarationSyntax(ChordShapesDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>chordShapes</c> keyword token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>True when the directive carries its <c>{ … }</c> block.</summary>
    public bool IsBlock => SlotCount > 1 && GetChild(1) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };

    /// <summary>The block's tokens, the opening brace first and the closer last (when written),
    /// in source order; empty for the blockless form.</summary>
    public IReadOnlyList<SyntaxTokenNode> Tokens
    {
        get
        {
            if (!IsBlock)
                return [];
            var tokens = new List<SyntaxTokenNode>();
            for (int i = 1; i < SlotCount; i++)
                if (GetChild(i) is SyntaxTokenNode token)
                    tokens.Add(token);
            return tokens;
        }
    }
}

/// <summary>
/// A mix — <c>mix [NAME] { melody volume -3dB pan 20L  bass volume +2dB }</c>: how loud each
/// line sounds and where it stands between the speakers (docs/mix-engine-design.md §4). At the
/// top level the unnamed block is the file's default and a named one a declaration; inside a
/// score the node is a REFERENCE (<c>mix stage</c>), with an optional block of rows laid over
/// what it names (<c>mix stage { bass volume +6dB }</c>, or <c>mix { … }</c> over the file's
/// default) — the shape of <c>layout</c>. A node whose <see cref="IsBlock"/> is false and that
/// has no name is the refused blockless form, kept so no source position slides.
/// </summary>
/// <remarks>
/// The green node holds the block's tokens FLAT, like the layout block's. What a reader wants
/// is <see cref="Words"/>: the block's text cut where whitespace cuts it, so <c>-3dB</c> (a
/// minus, a number and a word to the lexer) and <c>20L</c> come back as the one word each a
/// writer typed, and a part name is its text whatever it lexes as (<c>bass</c> is a clef word).
/// </remarks>
public sealed class MixDeclarationSyntax : SyntaxNode
{
    internal MixDeclarationSyntax(MixDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>mix</c> word's token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The block's name — <c>stage</c> in <c>mix stage { … }</c> — or null: a
    /// declaration's name at the top level, a reference inside a score.</summary>
    public SyntaxTokenNode? NameToken
    {
        get
        {
            if (SlotCount > 1 && GetChild(1) is SyntaxTokenNode t
                && t.Kind != SyntaxKind.OpenBrace
                && t.Kind != SyntaxKind.StringLiteral
                && t.Text.Length > 0 && char.IsLetter(t.Text[0]))
                return t;
            return null;
        }
    }

    /// <summary>True when the node carries a <c>{ … }</c> block (after its name, when it has one).</summary>
    public bool IsBlock
    {
        get
        {
            int i = NameToken != null ? 2 : 1;
            return SlotCount > i && GetChild(i) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };
        }
    }

    /// <summary>The block's <c>{</c>, or null for the blockless form.</summary>
    public SyntaxTokenNode? OpenBraceToken =>
        IsBlock ? (SyntaxTokenNode)GetChild(NameToken != null ? 2 : 1)! : null;

    /// <summary>The <c>}</c> that closes the block, or null: the blockless form, or a block the
    /// writer has not closed yet.</summary>
    public SyntaxTokenNode? CloseBraceToken
    {
        get
        {
            if (!IsBlock)
                return null;
            int depth = 0;
            for (int i = (NameToken != null ? 2 : 1) + 1; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token)
                    continue;
                if (token.Kind == SyntaxKind.OpenBrace)
                    depth++;
                else if (token.Kind == SyntaxKind.CloseBrace && depth-- == 0)
                    return token.Text.Length > 0 ? token : null;    // (a missing one the parser put in has no text)
            }
            return null;
        }
    }

    /// <summary>One word of the block as written: a run of tokens with nothing between them.</summary>
    /// <param name="Text">The run's text (<c>melody</c>, <c>-3dB</c>, <c>20L</c>).</param>
    /// <param name="Span">Where it stands.</param>
    public readonly record struct Word(string Text, TextSpan Span);

    /// <summary>The block's words between its braces, in source order; empty for the blockless
    /// form. A brace the parser refused inside the block is not among them, nor what it held.</summary>
    public IReadOnlyList<Word> Words
    {
        get
        {
            if (!IsBlock)
                return [];
            var words = new List<Word>();
            string? text = null;
            int start = 0, end = 0, depth = 0;

            void Flush()
            {
                if (text != null)
                    words.Add(new Word(text, new TextSpan(start, end - start)));
                text = null;
            }

            for (int i = (NameToken != null ? 2 : 1) + 1; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token)
                    continue;
                if (token.Kind == SyntaxKind.OpenBrace) { Flush(); depth++; continue; }
                if (token.Kind == SyntaxKind.CloseBrace)
                {
                    Flush();
                    if (depth == 0)
                        break;
                    depth--;
                    continue;
                }
                if (depth > 0 || token.Text.Length == 0)
                    continue;
                if (text != null && token.Span.Start == end)
                    text += token.Text;
                else
                {
                    Flush();
                    text = token.Text;
                    start = token.Span.Start;
                }
                end = token.Span.End;
            }
            Flush();
            return words;
        }
    }
}

/// <summary>
/// An expression map — <c>expression "HALion Sonic/Solo Violin" { dynamics cc 11  staccato key 26 }</c>: what a VST3
/// sound (the part header's <c>sound "PLUGIN/SOUND"</c>, or <c>"PLUGIN"</c> for all of an instrument's) does with the
/// score's marks and its dynamics — read by Suonatore alone (owner's decisions 2026-12-01; Suonatore
/// docs/expression-design.md). Written in a book or in a file a <c>using</c> brings from the library.
/// </summary>
/// <remarks>The block's tokens are kept FLAT, as a mix's (<see cref="MixDeclarationSyntax"/>), and read back as words by
/// <c>Semantics.ExpressionMaps</c>.</remarks>
public sealed class ExpressionDeclarationSyntax : SyntaxNode
{
    internal ExpressionDeclarationSyntax(ExpressionDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>expression</c> word's token.</summary>
    public SyntaxTokenNode KeywordToken => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>The quoted target — <c>"HALion Sonic/Solo Violin"</c> — or null when none is written.</summary>
    public SyntaxTokenNode? TargetToken =>
        SlotCount > 1 && GetChild(1) is SyntaxTokenNode { Kind: SyntaxKind.StringLiteral } t ? t : null;

    /// <summary>The target as written, its quotes taken off; null when none is written or its quote is not closed.</summary>
    public string? Target => TargetToken is { } t && StringLiteral.IsClosed(t.Text) ? StringLiteral.Value(t.Text) : null;

    /// <summary>The quoted file of <c>from "Strings.expressionmap"</c> — a Cubase expression map the sounds are read from — or null.</summary>
    public SyntaxTokenNode? FromToken =>
        TargetToken != null && SlotCount > 3 && GetChild(2) is SyntaxTokenNode { Text: "from" }
        && GetChild(3) is SyntaxTokenNode { Kind: SyntaxKind.StringLiteral } f ? f : null;

    /// <summary>The <c>from</c> file as written, its quotes taken off; null when none is written.</summary>
    public string? From => FromToken is { } t && StringLiteral.IsClosed(t.Text) ? StringLiteral.Value(t.Text) : null;

    private int OpenIndex => TargetToken == null ? 1 : FromToken != null ? 4 : 2;

    /// <summary>True when the node carries its <c>{ … }</c> block.</summary>
    public bool IsBlock => SlotCount > OpenIndex && GetChild(OpenIndex) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };

    /// <summary>The block's words between its braces, in source order, as a mix's are cut
    /// (<see cref="MixDeclarationSyntax.Words"/>): a run of tokens with nothing between them.</summary>
    public IReadOnlyList<MixDeclarationSyntax.Word> Words
    {
        get
        {
            if (!IsBlock)
                return [];
            var words = new List<MixDeclarationSyntax.Word>();
            string? text = null;
            int start = 0, end = 0, depth = 0;
            void Flush()
            {
                if (text != null)
                    words.Add(new MixDeclarationSyntax.Word(text, new TextSpan(start, end - start)));
                text = null;
            }
            for (int i = OpenIndex + 1; i < SlotCount; i++)
            {
                if (GetChild(i) is not SyntaxTokenNode token || token.Text.Length == 0)
                    continue;
                if (token.Kind == SyntaxKind.OpenBrace) { Flush(); depth++; continue; }
                if (token.Kind == SyntaxKind.CloseBrace)
                {
                    Flush();
                    if (depth == 0)
                        break;
                    depth--;
                    continue;
                }
                if (depth > 0)
                    continue;
                if (text != null && token.Span.Start == end)
                    text += token.Text;
                else
                {
                    Flush();
                    text = token.Text;
                    start = token.Span.Start;
                }
                end = token.Span.End;
            }
            Flush();
            return words;
        }
    }
}

/// <summary>
/// Variable declaration: name = expr
/// </summary>
public sealed class VariableDeclarationSyntax : SyntaxNode
{
    internal VariableDeclarationSyntax(VariableDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The declared variable name token.</summary>
    public SyntaxTokenNode Name => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The <c>=</c> token.</summary>
    public SyntaxTokenNode EqualsToken => (SyntaxTokenNode)GetChild(1)!;
    /// <summary>The assigned expression.</summary>
    public SyntaxNode Expression => GetChild(2)!;
}

/// <summary>
/// Phrase declaration: phrase name { ... }
/// </summary>
public sealed class PhraseDeclarationSyntax : SyntaxNode
{
    internal PhraseDeclarationSyntax(PhraseDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>phrase</c> keyword token.</summary>
    public SyntaxTokenNode Keyword => (SyntaxTokenNode)GetChild(0)!;
    /// <summary>The declared phrase name token.</summary>
    public SyntaxTokenNode Name => (SyntaxTokenNode)GetChild(1)!;
    /// <summary>The phrase's music block.</summary>
    public MusicBlockSyntax Body => (MusicBlockSyntax)GetChild(2)!;
}

/// <summary>
/// Part declaration: part name { props }
/// </summary>
public sealed class PartDeclarationSyntax : SyntaxNode
{
    internal PartDeclarationSyntax(PartDeclarationGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    /// <summary>The <c>part</c> keyword token — or <c>strokes</c> (<see cref="IsStrokes"/>).</summary>
    public SyntaxTokenNode Keyword => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>A strokes part (<c>strokes rhythm { section A { /4 8 8 4 4 | } }</c>, owner's
    /// design 2026-11-01): a part whose music is strokes alone — slash heads, no pitches
    /// (Semantics.StrokesContentValidator) — drawn on a one-line staff and, under a chord row's
    /// <c>plays</c>, the rhythm that row's chords sound in.</summary>
    public bool IsStrokes => Keyword.Kind == SyntaxKind.StrokesKeyword;
    /// <summary>The declared part name token — for the unnamed <c>part { … }</c>, the
    /// <c>part</c> keyword itself, whose text is <see cref="SyntaxFacts.UnnamedPartName"/>
    /// (2026-10-09). Every reader that keys a part by <c>Name.Text</c> reads the unnamed
    /// part's name without a second spelling.</summary>
    public SyntaxTokenNode Name => GetChild(1) as SyntaxTokenNode ?? Keyword;

    /// <summary>True for the unnamed <c>part { … }</c>.</summary>
    public bool IsUnnamed => GetChild(1) is null;

    /// <summary>The optional inline display-name token (<c>part melody "Violin I"</c>) —
    /// a string literal sitting right after the name, before any body brace. Null when
    /// absent. Detected by kind, so it never collides with the opening <c>{</c>.</summary>
    private SyntaxTokenNode? DisplayNameToken =>
        GetChild(2) is SyntaxTokenNode { Kind: SyntaxKind.StringLiteral } t ? t : null;

    /// <summary>The part's default display name (surrounding quotes stripped), or null.
    /// A score's <c>staff X "…"</c> overrides it for that score; otherwise this is the
    /// label printed at the staff's left. Not a symbol — free text, may contain spaces.</summary>
    public string? DisplayName => DisplayNameToken is { } t ? StringLiteral.Value(t.Text) : null;

    /// <summary>The optional SHORT name (`part vn1 "Violin I" "Vn. I"`, 2026-10-13, grammar
    /// feedback B6): a second string right after the display name, printed at the staff's left
    /// from the second system on (LilyPond's shortInstrumentName). On the part only (owner's
    /// decision 2026-10-13). Null when absent.</summary>
    public string? ShortName => DisplayNameToken != null
        && GetChild(3) is SyntaxTokenNode { Kind: SyntaxKind.StringLiteral } t
            ? StringLiteral.Value(t.Text) : null;

    // Layout: keyword name [displayName [shortName]] [openBrace props… closeBrace]. The body,
    // when present, begins at the first token after the optional names.
    private int OpenBraceIndex => DisplayNameToken == null ? 2 : ShortName != null ? 4 : 3;
    private bool HasBody =>
        SlotCount > OpenBraceIndex
        && GetChild(OpenBraceIndex) is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace };

    /// <summary>The part's property assignments (empty when the part has no body block).</summary>
    /// <remarks>
    /// ⚠️ This was a <c>yield return</c> accessor, which builds its state machine on the
    /// CALL — 48 bytes for every part lookup, including the ones that find no property and
    /// the ones on a part with no body at all. MEASURED (2026-09-20, session 446; the
    /// reader's corpus, 231 books x 8 forward keystrokes, Release): the readers of this one
    /// accessor asked 4.96 + 3.77 + 3.73 + 1.84 + … times a keystroke.
    /// <para>
    /// The walk now filters the WHOLE child list by kind rather than the body's slot range,
    /// which is the same set: the parser puts a <c>PropertyAssignmentSyntax</c> only between
    /// the braces, and a part with no body has none at all.
    /// </para>
    /// </remarks>
    public TypedChildNodeList<PropertyAssignmentSyntax> Properties
        => ChildNodesOfKind<PropertyAssignmentSyntax>();
}

/// <summary>
/// Variable reference: a bare phrase name (<c>Chorus</c>).
/// </summary>
public sealed class VariableReferenceSyntax : SyntaxNode
{
    internal VariableReferenceSyntax(VariableReferenceGreen green, SyntaxNode? parent, int position)
        : base(green, parent, position)
    {
    }

    // The name is child 0. Trailing octave marks (' / ,) follow it, so slot count
    // alone cannot locate it — the index can, since nothing precedes the name.
    /// <summary>The referenced variable name token.</summary>
    public SyntaxTokenNode Name => (SyntaxTokenNode)GetChild(0)!;

    /// <summary>
    /// Net octave shift from the trailing marks (<c>'</c> = +1, <c>,</c> = -1),
    /// applied when the movable phrase is placed at the reference site. Same
    /// spelling and meaning as a pitch's octave marks.
    /// </summary>
    /// <remarks>
    /// A mark is a whole octave, always — there is no per-reference interval (user
    /// decision 2026-08-28, Parser.ParsePhraseOctaveMarks) — so counting them is the whole
    /// of it.
    /// </remarks>
    public int OctaveOffset => SyntaxFacts.NetOctaveMarks(this);
}
