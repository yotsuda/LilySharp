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

using System;
using System.Linq;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// What the value-carrying annotations MEAN, read once from their arguments.
/// </summary>
/// <remarks>
/// <para>
/// The families whose argument IS a value moved first — <c>@finger(N)</c>,
/// <c>@pluck(p|i|m|a)</c>, <c>@bend(half|full|N)</c>, <c>@notehead(style)</c>,
/// <c>@text("…")</c>, <c>@feather(…)</c>, <c>@arpeggio(bracket)</c> — because nothing
/// is lost by reading them as one (<c>docs/VALUE_SITE_AUDIT.md</c> §9.5). Then the two
/// whose SPELLING is their meaning: <c>@diagram</c>'s fret position string, read from the
/// text because its value has dropped a leading zero, and <c>@chord</c>'s sub-language,
/// read from the text because it denotes no single value at all. Last, <c>@mark</c>'s
/// rehearsal label, which is free text like <c>@text</c>'s but was sliced out of the
/// dotted name in four separate places. Last of all the figured bass, which is neither
/// a value nor a run: its runs and its dotted parts do not divide at the same places
/// (§9.5.1), so it reads the argument TOKENS — see <see cref="Figures"/>. With it the
/// dotted name stopped carrying arguments altogether.
/// </para>
/// <para>
/// Each is read HERE and only here. Before this type, every one of them was spelled
/// twice: once by the consumer that acts on it, and once again by
/// <see cref="AnnotationNameValidator.IsKnownCompoundName"/> deciding whether anything
/// consumes it — the second copy being the tenth restatement §9.3 counted. Two copies
/// of one predicate is the shape HANDOFF §5.2.1② names, and these two DID disagree; see
/// <see cref="Finger"/>.
/// </para>
/// <para>
/// ⚠️ Each reads the ARGUMENT, not the dotted <see cref="MusicMarkSyntax.MarkName"/>.
/// The gates below are the ones the string-slicing versions applied, transcribed rather
/// than tidied, with the one exception recorded on <see cref="Finger"/>.
/// </para>
/// </remarks>
public static class AnnotationValues
{
    /// <summary>
    /// The finger number of <c>@finger(N)</c>, or null when this is not one.
    /// </summary>
    /// <remarks>
    /// Any non-negative integer, which is the set LilyPond's own grammar takes (measured
    /// on 2.26.0: <c>-0</c>, <c>-5</c>, <c>-6</c> and <c>-12</c> all engrave a Fingering).
    /// <para>
    /// ⚠️ <b>A behaviour change, declared:</b> the two former copies disagreed about
    /// <c>@finger("3")</c>. The collector's read (<c>int.TryParse</c> on the dotted tail)
    /// rejected the quotes, so Lily# drew nothing; the LilyPond exporter's read trimmed
    /// them first and emitted <c>-3</c> anyway — a twin that states music the source does
    /// not. Its own comment claimed the two read "the SAME set". They now do, on the
    /// collector's rule, which makes that claim true. No book writes the quoted form
    /// (measured over the 80-book corpus and 219 fixtures: every written finger argument
    /// is a bare digit), so this converges an unexercised divergence rather than changing
    /// any book.
    /// </para>
    /// </remarks>
    public static int? Finger(MusicMarkSyntax mark)
        => Named(mark, "finger") && Sole(mark) is { Value: LysValue.Int { V: >= 0 and <= int.MaxValue } n }
            ? (int)n.V
            : null;

    /// <summary>
    /// The right-hand finger letter of <c>@pluck(p|i|m|a)</c>, or null.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: the p-i-m-a fingering, printed below the note.
    /// <para>
    /// ★ The VALUE WORDS of every annotation here are case-sensitive, like its name
    /// (owner's decision 2026-09-27): <c>@pluck(P)</c>, <c>@notehead(TRIANGLE)</c>,
    /// <c>@bend(Full)</c>, <c>@diagram(X32010)</c> are unknown, and the validator names the
    /// spelling (<see cref="AnnotationNameValidator"/>). Free text (<c>@text</c>,
    /// <c>@mark</c>) keeps its case, and a chord symbol's case is its meaning.
    /// </para>
    /// </remarks>
    public static string? Pluck(MusicMarkSyntax mark)
        => Named(mark, "pluck") && Sole(mark) is { Text: "p" or "i" or "m" or "a" } argument
            ? argument.Text
            : null;

    /// <summary>One setting of an <c>@sing(…)</c>: its name (dotted words joined), its value - a
    /// number, or a word or a string - and whether the value is ARRIVED at with the note
    /// (<c>NAME to VALUE</c>), gliding from where the value before was written.</summary>
    public readonly record struct SingSetting(string Name, double? Number, string? Word, bool Arrives);

    /// <summary>The word that gives a setting back to the singer line's value: <c>@sing(breathiness default)</c>.</summary>
    public const string SingDefaultWord = "default";

    /// <summary>
    /// The settings of an <c>@sing(NAME VALUE NAME VALUE …)</c> on a sung note, or null when the
    /// annotation is not one or is not written as names and values: how the voice sings from
    /// this note on, by the names its engine takes (owner's decisions 2026-11-12,
    /// docs/lyrics-singer-design.md §11). A value holds until the next one written for its name,
    /// as a dynamic does; <see cref="SingDefaultWord"/> gives the name back to the singer line's
    /// value; <c>NAME to VALUE</c> arrives at the value with this note. No commas: name and
    /// value alternate, as on the singer line's <c>with</c>.
    /// </summary>
    /// <remarks>LILYSHARP-OWN: LilyPond writes no sound; what is written here is heard from a
    /// singing engine and draws nothing.</remarks>
    public static IReadOnlyList<SingSetting>? Sing(MusicMarkSyntax mark)
        => SingWritten(mark)?.Select(w => w.Setting).ToList();

    /// <summary>The same with where each is written: the name's first token and the value's token
    /// (the number without its sign), for an editor that marks one.</summary>
    public static IReadOnlyList<(SingSetting Setting, SyntaxTokenNode Name, SyntaxTokenNode Value)>? SingWritten(MusicMarkSyntax mark)
    {
        if (!Named(mark, "sing"))
            return null;
        var tokens = mark.ArgumentTokens.ToList();
        var settings = new List<(SingSetting Setting, SyntaxTokenNode Name, SyntaxTokenNode Value)>();
        int i = 0;
        while (i < tokens.Count)
        {
            if (tokens[i].Kind != SyntaxKind.Identifier)
                return null;
            var first = tokens[i];
            string name = tokens[i++].Text;
            while (i + 1 < tokens.Count && tokens[i].Kind == SyntaxKind.Dot && tokens[i + 1].Kind == SyntaxKind.Identifier)
            {
                name += "." + tokens[i + 1].Text;
                i += 2;
            }
            // `to` before a value: the value is arrived at. A setting whose own value is the word
            // "to" has nothing after it.
            bool arrives = i + 1 < tokens.Count && tokens[i].Text == "to"
                && tokens[i + 1].Kind is SyntaxKind.IntegerLiteral or SyntaxKind.DecimalLiteral or SyntaxKind.Minus;
            if (arrives)
                i++;
            if (i >= tokens.Count)
                return null;
            bool minus = tokens[i].Kind == SyntaxKind.Minus;
            if (minus && ++i >= tokens.Count)
                return null;
            var value = tokens[i++];
            if (value.Kind is SyntaxKind.IntegerLiteral or SyntaxKind.DecimalLiteral
                && double.TryParse(value.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number))
                settings.Add((new SingSetting(name, minus ? -number : number, null, arrives), first, value));
            else if (!minus && value.Kind == SyntaxKind.Identifier)
                settings.Add((new SingSetting(name, null, value.Text, false), first, value));
            else if (!minus && value.Kind == SyntaxKind.StringLiteral)
                settings.Add((new SingSetting(name, null, Music.LyricSinger.ValueOf(value.Text), false), first, value));
            else
                return null;
        }
        return settings.Count > 0 ? settings : null;
    }

    /// <summary>Settings as one text for a note to carry: a line a setting, <c>name=value</c> held
    /// from the note or <c>name&gt;value</c> arrived at, a word between quotes; a name written
    /// twice keeps its last. Read back by <see cref="SingOf"/>.</summary>
    public static string SingText(IEnumerable<SingSetting> settings)
    {
        var last = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in settings)
            last[s.Name] = (s.Arrives ? ">" : "=") + (s.Number is { } n
                ? n.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "\"" + s.Word + "\"");
        return string.Join('\n', last.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + p.Value));
    }

    /// <summary>The settings of a <see cref="SingText"/>.</summary>
    public static IReadOnlyList<SingSetting> SingOf(string? text)
    {
        var settings = new List<SingSetting>();
        foreach (string line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = line.IndexOfAny(['=', '>']);
            if (at <= 0)
                continue;
            string value = line[(at + 1)..];
            settings.Add(value.StartsWith('"')
                ? new SingSetting(line[..at], null, value.Trim('"'), false)
                : new SingSetting(line[..at], double.Parse(value, System.Globalization.CultureInfo.InvariantCulture), null, line[at] == '>'));
        }
        return settings;
    }

    /// <summary>How far a bare <c>@vibrato</c> swings the pitch each way, in cents. (40 at first:
    /// the owner heard it as put on, 2026-11-12; Cantoria's own default is the same 25.)</summary>
    public const double VibratoDefaultDepth = 25;

    /// <summary>
    /// The vibrato a sung note writes — <c>@vibrato</c>, <c>@vibrato(depth)</c>,
    /// <c>@vibrato(depth, rate)</c> — or null when the annotation is not one: how far the pitch
    /// swings each way in cents (1 to 200; <see cref="VibratoDefaultDepth"/>, 25, when not written) and
    /// how many swings a second (1 to 12; null leaves it to the voice's engine).
    /// </summary>
    /// <remarks>
    /// A TRIAL (owner's request 2026-11-12, "try @vibrato on DiffSinger only"): it is for the
    /// singer and draws nothing yet, and only a DiffSinger voice sings it — Cantoria lays it on
    /// the pitch curve; a NEUTRINO or VOICEVOX voice, an instrument and the MIDI ignore it.
    /// LILYSHARP-OWN: LilyPond has no vibrato script; what is written here is heard, not engraved.
    /// </remarks>
    public static (double Depth, double? Rate)? Vibrato(MusicMarkSyntax mark)
    {
        if (!Named(mark, "vibrato"))
            return null;
        var arguments = mark.Arguments;
        if (arguments.Length == 0)
            return (VibratoDefaultDepth, null);
        if (arguments.Length > 2 || arguments[0].Value?.AsDouble is not { } depth || depth < 1 || depth > 200)
            return null;
        if (arguments.Length == 1)
            return (depth, null);
        return arguments[1].Value?.AsDouble is { } rate && rate >= 1 && rate <= 12 ? (depth, rate) : null;
    }

    /// <summary>
    /// The semitones of a guitar bend-up, <c>@bend(half|full|N)</c>, or null.
    /// </summary>
    /// <remarks>LILYPOND-REF: MusicXML &lt;bend&gt;&lt;bend-alter&gt; semantics.</remarks>
    public static int? Bend(MusicMarkSyntax mark)
    {
        if (!Named(mark, "bend") || Sole(mark) is not { } argument)
            return null;
        return argument.Text switch
        {
            "half" => 1,
            "full" => 2,
            _ => argument.Value?.AsInt is { } n && n is > 0 and <= 12 ? n : null,
        };
    }

    /// <summary>
    /// The notehead style word of <c>@notehead(style)</c>, or null when the annotation is
    /// not one or names no style Lily# draws.
    /// </summary>
    /// <remarks>
    /// The WORD, not a style enum: its two consumers map it to different things (Lily#'s
    /// own <c>NoteheadStyle</c> and MusicXML's <c>&lt;notehead&gt;</c> vocabulary), and
    /// those mappings are genuinely two. What was three copies of the ACCEPTED SET is one.
    /// </remarks>
    public static string? Notehead(MusicMarkSyntax mark)
        => Named(mark, "notehead") && Sole(mark)?.Text is
           ("x" or "cross" or "diamond" or "triangle" or "slash" or "xcircle") and var style
            ? style
            : null;

    /// <summary>
    /// The free text of <c>@text("…")</c> — the string's CONTENT, without its quotes —
    /// or null when the annotation is not one or carries no string.
    /// </summary>
    /// <remarks>
    /// The FIRST string argument, which is what the hand-walk this replaces took (it
    /// scanned the node's slots for the first StringLiteral). An unquoted argument is
    /// not free text and yields null, so <c>@text(dolce)</c> draws nothing — unchanged.
    /// The side is not read here: a trailing <c>.up</c> / <c>.down</c> is a qualifier on
    /// the annotation, and <see cref="MusicMarkSyntax.ForcedAbove"/> answers it.
    /// LILYPOND-REF: TextScript (LP's <c>c^"text"</c> / <c>c_"text"</c>).
    /// </remarks>
    public static string? Text(MusicMarkSyntax mark)
        => Named(mark, "text")
            ? mark.Arguments.Select(a => a.Value).OfType<LysValue.Str>().FirstOrDefault()?.V
            : null;

    /// <summary>
    /// Whether this is a <c>@text(…)</c> annotation that WROTE an argument, whatever it
    /// says. This is what "is it consumed?" means for the family — the string form asked
    /// it as <c>StartsWith("text.")</c>, which an empty <c>@text()</c> fails.
    /// </summary>
    public static bool IsTextAnnotation(MusicMarkSyntax mark)
        => Named(mark, "text") && mark.Arguments.Length > 0;

    /// <summary>The technique of <c>@tech("Leg Agile")</c> — a library's, played by an expression map, printed nowhere
    /// (<see cref="PlayingTechniques.TechName"/>) — or null when the annotation is none or names nothing.</summary>
    public static string? Tech(MusicMarkSyntax mark)
        => Named(mark, PlayingTechniques.TechName) && !mark.IsSpanEnd
            ? mark.Arguments.Select(a => a.Value).OfType<LysValue.Str>().FirstOrDefault()?.V is { Length: > 0 } t ? t : null
            : null;

    /// <summary>Whether this is <c>@!tech</c>: the library's technique held until here ends (back to the natural playing).</summary>
    public static bool IsTechEnd(MusicMarkSyntax mark)
        => Named(mark, PlayingTechniques.TechName) && mark.IsSpanEnd;

    /// <summary>
    /// The printed word of <c>@textSpan("poco rit.")</c> — the string's CONTENT, without
    /// its quotes — or null when the annotation is not one, is the TERMINATOR
    /// (<c>@!textSpan</c>, which prints nothing), or carries no quoted string.
    /// </summary>
    /// <remarks>
    /// The sugar spellings are NOT read here: <c>@rit</c> is one word with no argument, so
    /// it arrives as an ordinary articulation and its text comes from
    /// <see cref="Svg.Model.MusicMarkItem.TextSpanSugarText"/>. Both tables answer the same
    /// question — what does this spanner PRINT — and both reach
    /// <see cref="Svg.Model.MusicMarkItem"/>'s TEXT constructor, so the word on the page is
    /// always one the reader wrote.
    /// LILYPOND-REF: ly/spanners-init.ly — <c>\startTextSpan</c> carries no name either: what
    /// it prints is <c>TextSpanner.bound-details.left.text</c>, set by the writer.
    /// </remarks>
    public static string? TextSpan(MusicMarkSyntax mark)
        => IsTextSpanAnnotation(mark) && !mark.IsSpanEnd
            ? mark.Arguments.Select(a => a.Value).OfType<LysValue.Str>().FirstOrDefault()?.V
            : null;

    /// <summary>
    /// Whether this is a <c>@textSpan…</c> annotation at all — the START with a word, the
    /// START with none, or the terminator. This is what "is it consumed?" means for the
    /// family, and unlike <see cref="IsTextAnnotation"/> it does NOT require an argument:
    /// a wordless <c>@textSpan</c> opens a bare dashed rule, which is what LilyPond's own
    /// <c>\startTextSpan</c> draws until the writer sets the bound text.
    /// </summary>
    public static bool IsTextSpanAnnotation(MusicMarkSyntax mark) => Named(mark, "textSpan");

    /// <summary>
    /// The fret of a barre and whether it is a half barre — <c>@barre(7)</c>,
    /// <c>@barre(7 half)</c> (owner-approved 2026-11-13, grammar evaluation 3) — or null: another
    /// annotation, the end <c>@!barre</c>, no fret, a fret outside 1 to
    /// <see cref="Svg.Model.MusicMarkItem.BarreMaxFret"/>, or a second word that is not
    /// <c>half</c>. The one reader, so the page, the exports and the validator take the same.
    /// </summary>
    public static (int Fret, bool Half)? Barre(MusicMarkSyntax mark)
    {
        if (!Named(mark, Svg.Model.MusicMarkItem.BarreName) || mark.IsSpanEnd || mark.Arguments.Length is 0 or > 2
            || mark.Arguments[0].Value?.AsInt is not { } fret || fret < 1 || fret > Svg.Model.MusicMarkItem.BarreMaxFret
            || mark.Arguments[0].Text != fret.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return null;
        if (mark.Arguments.Length == 1)
            return (fret, false);
        return mark.Arguments[1].Text == "half" ? (fret, true) : null;
    }

    /// <summary>
    /// The fret of a natural harmonic — <c>@harmonic(12)</c> (owner-approved 2026-11-13, grammar
    /// evaluation 3) — or null: another annotation, or an argument that is not one of
    /// <see cref="Music.Harmonics.Frets"/> written as a plain integer. The one reader, so the
    /// page, the sound, the exports and the validator take the same.
    /// </summary>
    public static int? HarmonicFret(MusicMarkSyntax mark)
        => IsFretHarmonic(mark) && mark.Arguments.Length == 1
           && mark.Arguments[0].Value?.AsInt is { } fret && Music.Harmonics.Frets.Contains(fret)
           && mark.Arguments[0].Text == fret.ToString(System.Globalization.CultureInfo.InvariantCulture)
            ? fret
            : null;

    /// <summary>Whether this is <c>@harmonic(…)</c> at all — a harmonic written with an argument,
    /// read or not (<see cref="HarmonicFret"/>; <c>GuitarMarkValidator</c> says what a miswritten
    /// one lacks). The bare <c>@harmonic</c> is an articulation, not this.</summary>
    public static bool IsFretHarmonic(MusicMarkSyntax mark)
        => Named(mark, Music.Harmonics.Name) && !mark.IsSpanEnd && mark.HasArgumentList;

    /// <summary>
    /// Whether an annotation NAME is the phrasing slur's — <c>@phrasingSlur</c> or, with the
    /// terminator's <c>!</c> already stepped over, <c>@!phrasingSlur</c>. Matched as
    /// <see cref="Svg.Model.MusicMarkItem.ParseMarkName"/> matches, which is what makes the
    /// validator accept it.
    /// </summary>
    public static bool IsPhrasingSlurName(string name)
        => Svg.Model.MusicMarkItem.ParseMarkName(name) == Svg.Model.MusicMarkType.PhrasingSlurStart;

    /// <summary>
    /// The printed label of a rehearsal mark — <c>@mark("A")</c> → <c>A</c> — or null
    /// when the annotation is not one. <paramref name="quoted"/> reports whether the
    /// label was written as a quoted string, which is the only spelling the language
    /// accepts without a diagnostic (LYS1009).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A LABEL, not a name — free text like <see cref="Text"/>, printed in a box. It was
    /// nevertheless read out of the dotted <see cref="MusicMarkSyntax.MarkName"/> by
    /// FOUR separate slices: the gate and the label in <c>MusicMarkItem</c>, the
    /// quoted-ness test in <see cref="AnnotationNameValidator"/>, and a fourth slice in
    /// the LilyPond exporter with its own quote-stripping. That is the tenth-restatement
    /// shape of VALUE_SITE_AUDIT §9.3, and here it had reached four copies of one
    /// question, so the answer is given once, here.
    /// </para>
    /// <para>
    /// ⚠️ <b>A behaviour change, declared and chosen</b> (§9.5.3 ⑵, the same shape as
    /// <see cref="Chord(MusicMarkSyntax, ChordSpelling, out Music.ChordStructure?, int)"/>'s swallowed dot): <c>MarkName</c> joins the tokens of the
    /// argument with '.', so a label written with more than one token came out spelled
    /// with dots that were never typed — <c>@mark(-1)</c> printed <c>-.1</c>,
    /// <c>@mark(A B)</c> printed <c>A.B</c>, and <c>@mark("A" "B")</c> printed
    /// <c>A"."B</c>. Reading the runs prints what was WRITTEN. Every book writes a
    /// single quoted label (measured: the 80-book corpus and 219 fixtures contain two
    /// <c>@mark(</c> sites, both <c>@mark("X")</c>), so this converges an artefact of
    /// the round trip rather than changing any book. Runs are rejoined with a single
    /// space, which is what separated them — a ',' separator would also come back as a
    /// space, and no book writes one.
    /// </para>
    /// <para>
    /// The name gate is case-sensitive, like every annotation name's (owner's decision
    /// 2026-09-27; <c>@Mark("A")</c> and <c>@MARK("A")</c> were rehearsal marks until
    /// then, and are now unknown annotations whose diagnostic names <c>@mark</c>).
    /// The string form's second condition, <c>Length > 5</c>, is what rejects a mark
    /// with no argument at all: <c>@mark()</c> spells <c>MarkName</c> as just
    /// <c>"mark"</c>, and is an unknown annotation rather than an empty label. That is
    /// <c>Arguments.Length > 0</c> here, the same gate <see cref="IsTextAnnotation"/> uses.
    /// </para>
    /// LILYPOND-REF: lily/mark-engraver.cc:168-188 get_property (ctx, "currentRehearsalMarkEvent")
    ///   — the label travels on that event and is engraved into a "RehearsalMark" grob.
    /// </remarks>
    public static string? Rehearsal(MusicMarkSyntax mark, out bool quoted)
    {
        quoted = false;
        if (!Named(mark, "mark") || mark.Arguments.Length == 0)
            return null;

        var written = mark.Arguments.Length == 1
            ? mark.Arguments[0].Text
            : string.Join(" ", mark.Arguments.Select(a => a.Text));

        // Quoted iff it is one closed literal, which is the test the validator applied
        // to the dotted tail; the quotes are the label's delimiters and are not printed.
        quoted = StringLiteral.IsClosed(written);
        return quoted ? StringLiteral.Value(written) : written;
    }

    /// <summary>
    /// The beam's grow direction from <c>@feather(right)</c> (+1, accelerando) or
    /// <c>@feather(left)</c> (−1, ritardando); 0 for anything else.
    /// </summary>
    /// <remarks>
    /// One word per direction, LilyPond's own (<c>Beam.grow-direction = #RIGHT</c> /
    /// <c>#LEFT</c>). No tempo words (owner decision 2026-09-15): <c>accel</c> / <c>rit</c>
    /// would be two spellings of one instruction, and they name the <c>@accel</c> /
    /// <c>@rit</c> text spanners.
    /// </remarks>
    /// <remarks>
    /// The LilyPond addresses for the grow-direction property — where it is declared and
    /// where it reaches stem length — are on <c>MeasureCollector.GetFeatherDirection</c>,
    /// which calls this. They are NOT repeated here: a citation copied to a second place
    /// is one more thing to keep true, and this one was already wrong once in the copying
    /// (a draft of this remark put <c>set_stem_lengths</c> at beam.cc:1597, which is the
    /// property list in <c>ADD_INTERFACE (Beam, …)</c>, not a function).
    /// </remarks>
    public static int Feather(MusicMarkSyntax mark)
        => Named(mark, "feather")
            ? Sole(mark)?.Text switch
            {
                "right" => 1,
                "left" => -1,
                _ => 0,
            }
            : 0;

    /// <summary>The words an ornament's accidental is written with: <c>@trill(sharp)</c>,
    /// <c>@turn(flat)</c>, <c>@mordent(natural)</c> (owner's decision 2026-11-12, grammar
    /// evaluation 2) — the three a small accidental over an ornament sign is in practice.</summary>
    public static IReadOnlyList<string> OrnamentAccidentalWords { get; } = ["sharp", "flat", "natural"];

    /// <summary>Whether <paramref name="name"/> is an ornament that takes an accidental in
    /// parentheses: the trill, the turns, the mordent and the pralls
    /// (<see cref="Svg.Model.ArticulationItem.IsOrnament"/>'s family, by name).</summary>
    public static bool IsOrnamentName(string name)
        => name is "trill" or "turn" or "reverseTurn" or "mordent" or "prall" or "pralltriller";

    /// <summary>
    /// The ornament and the accidental of <c>@trill(sharp)</c> — the sign, and the small
    /// accidental drawn above it, which says how the ornament's auxiliary note is inflected —
    /// or null when this is not an ornament with one of the three words
    /// (<see cref="OrnamentAccidentalWords"/>).
    /// </summary>
    public static (ArticulationType Ornament, string Accidental)? OrnamentAccidental(MusicMarkSyntax mark)
        => IsOrnamentName(mark.Name) && !mark.IsSpanEnd && Sole(mark)?.Text is "sharp" or "flat" or "natural"
            ? (ArticulationRegistry.Resolve(mark.Name), Sole(mark)!.Text)
            : null;

    /// <summary>
    /// Whether this is <c>@arpeggio(bracket)</c> — the non-arpeggiated chord bracket.
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT LilyPond's <c>\arpeggioBracket</c>, which is a pair of overrides; the twin
    /// writes <c>\nonArpeggiato</c>, whose engraver makes the ChordBracket grob this
    /// means. The full argument, with its addresses, is on
    /// <c>LilyPondExporter.NonArpeggiato</c>; they are not repeated here.
    /// </remarks>
    public static bool IsArpeggioBracket(MusicMarkSyntax mark)
        => ArpeggioWords(mark) is { Bracket: true };

    /// <summary>
    /// Whether this is <c>@arpeggio(cross)</c> or <c>@arpeggio(cross bracket)</c> — one line
    /// from this chord down through what begins at the same moment on the staff below it in
    /// its grand staff (owner's decision 2026-11-12, grammar evaluation 2).
    /// </summary>
    public static bool IsArpeggioCross(MusicMarkSyntax mark)
        => ArpeggioWords(mark) is { Cross: true };

    /// <summary>
    /// The arrow head <c>@arpeggio(up)</c> / <c>@arpeggio(down)</c> ends the wavy line with —
    /// +1 at its top (roll upward), −1 at its bottom (roll downward) — or 0: no arrow, or
    /// another annotation (owner-approved 2026-11-13, grammar evaluation 3). Also
    /// <c>(cross up)</c> / <c>(cross down)</c>: the arrow of the one line through both staves.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/property-init.ly arpeggioArrowUp / arpeggioArrowDown — the
    ///   <c>arpeggio-direction</c> of the Arpeggio grob, UP or DOWN.
    /// </remarks>
    public static int ArpeggioArrow(MusicMarkSyntax mark)
        => ArpeggioWords(mark)?.Arrow ?? 0;

    /// <summary>The words <c>@arpeggio(…)</c> takes, in the order the editor offers them.</summary>
    public static IReadOnlyList<string> ArpeggioArgumentWords { get; } = ["up", "down", "bracket", "cross"];

    /// <summary>
    /// What the words of <c>@arpeggio(…)</c> say — <c>bracket</c> (the chord is NOT rolled),
    /// <c>cross</c> (the line runs on to the staff below), or both in either order, spaced as
    /// every several-word argument is; <c>up</c> / <c>down</c> (the wavy line ends in an arrow
    /// head: <c>Arrow</c> +1 / −1), alone or beside <c>cross</c> — or null: another annotation,
    /// no words, a word that is none of them, one written twice, both directions, or a
    /// direction on a <c>bracket</c> (a chord that is not rolled rolls neither way). The ONE
    /// reader of the family, so the page, the exports and the validator cannot take different
    /// words.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: the two words combine because the two things do — LilyPond connects
    /// chord brackets across staves exactly as it connects arpeggios
    /// (LILYPOND-REF: lily/span-arpeggio-engraver.cc:59-61 Chord_onset_info — "Arpeggio" /
    /// connectArpeggios, "ChordBracket" / connectChordBrackets).
    /// </remarks>
    public static (bool Cross, bool Bracket, int Arrow)? ArpeggioWords(MusicMarkSyntax mark)
    {
        if (!Named(mark, "arpeggio") || mark.IsSpanEnd || mark.Arguments.Length is 0 or > 2)
            return null;
        bool cross = false, bracket = false;
        int arrow = 0;
        foreach (var word in mark.Arguments)
        {
            if (word.Text == "cross" && !cross)
                cross = true;
            else if (word.Text == "bracket" && !bracket)
                bracket = true;
            // The arrow head (owner-approved 2026-11-13, grammar evaluation 3).
            else if (word.Text is "up" or "down" && arrow == 0)
                arrow = word.Text == "up" ? 1 : -1;
            else
                return null;
        }
        return bracket && arrow != 0 ? null : (cross, bracket, arrow);
    }

    /// <summary>
    /// The fret-diagram position string of <c>@diagram(032010)</c>, or null. <c>x</c> and
    /// <c>o</c> are lower case only (as in LilyPond's terse diagrams).
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ This is the family the argument node was SHAPED for (VALUE_SITE_AUDIT §9.2).
    /// The spec is a POSITION STRING — one character per string, low to high, a digit for
    /// the fret, <c>o</c> for open, <c>x</c> for muted — so <c>032010</c> is six strings
    /// beginning with an open sixth. It is read from <see cref="MarkArgument.Text"/> and
    /// never from its <see cref="MarkArgument.Value"/>, which is <c>Int(32010)</c> and has
    /// dropped the leading zero, i.e. turned a six-string shape into a five-string one.
    /// The net that states this is <c>MarkArgumentTests.AFretPositionArgument_…</c>.
    /// </para>
    /// <para>
    /// ⚠️ <b>A behaviour change, declared</b> — the same shape as <see cref="Finger"/>'s.
    /// The MusicXML exporter had NO gate: it took whatever followed "frame." and wrote it
    /// into the chord diagram, so <c>@frame(zzz)</c> reached the XML while Lily# drew
    /// nothing and the validator called it unknown. Three copies, one of them accepting a
    /// strictly larger set than the thing it was exporting. One reader, so one answer.
    /// No book wrote <c>@frame(</c> at all (measured over the 80-book corpus and 219
    /// fixtures), so the nets here are the only guard this family has ever had.
    /// </para>
    /// <para>
    /// Named <c>@diagram</c>, not after MusicXML's <c>&lt;frame&gt;</c> (owner's decision
    /// 2026-09-27: players call it a chord diagram, and the <c>fonts { diagram … }</c> role
    /// is spelled the same).
    /// </para>
    /// <para>
    /// ★ The shape may hold '-' (owner's decision 2026-09-28) — a '-' on each side of
    /// each two-digit fret, <c>@diagram(xx-10-12-13-11)</c>, or between every item,
    /// <c>@diagram(x-x-10-12-13-11)</c> — the only way to write frets 10–15
    /// (<see cref="Music.ChordShapes.TryRead"/>, the one reader of a written shape). What this
    /// returns is then the page's SPEC, not the text: one character per string, frets 10–15 as
    /// <c>a</c>–<c>f</c> (<see cref="Music.ChordVoicings.ToFrameSpec"/>), which every consumer
    /// reads through <c>FretFrameGeometry.FretAt</c>. A one-character shape is its own spec.
    /// </para>
    /// LILYPOND-REF: MusicXML &lt;frame&gt;; LilyPond's <c>\fret-diagram</c>.
    /// </remarks>
    public static string? Frame(MusicMarkSyntax mark)
        => Named(mark, "diagram") && Sole(mark)?.Text is { } written
           && Music.ChordShapes.TryRead(written, out var frets, out _)
           && frets.Length is >= 4 and <= 8
            ? (Music.ChordShapes.IsDashed(written) ? Music.ChordVoicings.ToFrameSpec(frets) : written)
            : null;

    /// <summary>The frets an <c>@diagram(SHAPE)</c> writes, lowest string first (-1 muted), or null
    /// (no shape, or one <see cref="Frame"/> does not draw).</summary>
    public static int[]? DiagramFrets(MusicMarkSyntax mark)
        => Frame(mark) != null && Music.ChordShapes.TryRead(Sole(mark)!.Text, out var frets, out _) ? [.. frets] : null;

    /// <summary>
    /// A bare <c>@diagram</c> on a <c>&lt;…&gt;</c> chord, on a single note (2026-10-31) or on a <c>&lt;&lt; &gt;&gt;</c>
    /// group (review 2026-10-31, D2): the diagram of its own notes, as a
    /// player frets them on the part's strings (owner's request 2026-10-30;
    /// <see cref="Music.ChordFingering"/>). The shape is the page's to find — it has the notes'
    /// pitches (MeasureCollector.CollectArticulations) — and the twin and the MusicXML read it off
    /// the page at the mark (its FretFrame articulation's FrameSpec).
    /// </summary>
    public static bool IsNotesDiagram(MusicMarkSyntax mark)
        => Named(mark, "diagram") && mark.Arguments.IsEmpty
           && mark.Parent is ChordSyntax { IsShapeChord: false } or NoteSyntax or ArpeggioSyntax;

    /// <summary>
    /// The symbol an <c>@chord</c> mark prints, spelled the way <paramref name="spelling"/>
    /// asks, and the structure behind it; null when the mark is not an <c>@chord</c> or
    /// names nothing Lily# can print from its words alone.
    /// </summary>
    /// <remarks>
    /// ⚠️ The spelling is a REQUIRED argument (<see cref="ChordSpelling"/>). A caller that
    /// only asks "is this a chord at all?" — the annotation-name validator — passes
    /// <see cref="ChordSpelling.Default"/> because the answer is the same under every
    /// spelling, and MusicXML passes it because a <c>&lt;harmony&gt;</c> is data.
    /// <para>
    /// ★ A SUB-LANGUAGE, not a value (VALUE_SITE_AUDIT §9.2): the argument borrows the
    /// music grammar, so <c>c:m7</c> arrives as the tokens <c>c</c> <c>:</c> <c>m7</c>
    /// and denotes no single <see cref="LysValue"/>. It is therefore read from
    /// <see cref="MarkArgument.Text"/> — which, arguments being RUNS of adjacent tokens,
    /// is already the written <c>"c:m7"</c>. That is the whole point of this reader:
    /// the dotted <see cref="MusicMarkSyntax.MarkName"/> spelled the same value
    /// <c>chord.c.:.m7</c> and the chord parser split it on '.' and rejoined it with ""
    /// to get the written text back — the second and third of the three round trips
    /// §9.3 counted, now gone.
    /// </para>
    /// <para>
    /// ⚠️ THE FIRST WORD ONLY (owner's decision 2026-09-27): the words after the
    /// symbol are its chord diagram's shapes (<see cref="ChordAnnotation"/>), so
    /// <c>@chord(C 7)</c> is C with a one-character shape, not C7.
    /// A written-out diagram alone — <c>@chord(x32010)</c> — names its chord from the
    /// diagram's notes, which needs the part's tuning, so this answers null for it and the
    /// page asks <see cref="ChordAnnotation.NameFromFrets"/>.
    /// </para>
    /// <para>
    /// ⚠️ <b>A behaviour change, declared and chosen</b>: a '.' WRITTEN inside the
    /// parentheses used to disappear, because MarkName joined the tokens with dots and
    /// the parser then removed every dot — so <c>@chord(b.es:7)</c> printed B♭7 and
    /// <c>@chord(.c:m7)</c> printed Cm7. Reading the run keeps what was written, so
    /// those now name no chord and are reported as unknown annotations. No book writes
    /// a dot inside <c>@chord(</c> (measured by spelling all 299 books back out of their
    /// trees), and nothing ever documented the swallowing; it was an artefact of the
    /// round trip this reader removes.
    /// </para>
    /// <para>
    /// The name gate is case-sensitive, as every annotation name's is: <c>@Chord(c)</c>
    /// names no chord.
    /// </para>
    /// LILYPOND-REF: scm/chord-ignatzek-names.scm — root + quality → printed name.
    /// </remarks>
    /// <param name="keySharps">The key signature in force at the mark, which a capo score's
    /// pressed name is spelled in (<see cref="Music.ChordStructure.PrintedSymbol"/>).</param>
    public static Music.ChordSymbolText? Chord(MusicMarkSyntax mark, ChordSpelling spelling,
        out Music.ChordStructure? structure, int keySharps = 0)
    {
        structure = null;
        return ChordAnnotation.Of(mark) is { } chord ? Chord(chord, spelling, out structure, keySharps) : null;
    }

    /// <summary>The symbol <paramref name="chord"/>'s words print — the reading of
    /// <see cref="Chord(MusicMarkSyntax, ChordSpelling, out Music.ChordStructure?, int)"/>, for
    /// words that come from no mark: a <c>chord(…)</c> item's (owner's decision 2026-10-31).</summary>
    public static Music.ChordSymbolText? Chord(ChordAnnotation chord, ChordSpelling spelling,
        out Music.ChordStructure? structure, int keySharps = 0)
    {
        structure = null;

        // No argument at all: a bare '@chord' derives its symbol from the notes it sits
        // on, and '@chord()' is the state the completion leaves behind. Both are known
        // annotations that name nothing here, which is what the empty string says.
        if (chord.IsBare)
            return Music.ChordSymbolText.Flat("");

        // Quoted free text — @chord("N.C.") — prints verbatim, dots and all. Read from
        // the TEXT (which keeps the quotes) rather than the value, so that an unbalanced
        // quote is refused here exactly as it was before.
        if (chord.QuotedText is { } quoted)
            return Music.ChordSymbolText.Flat(quoted);

        // A real chord entry (the chords{} form) prints as its canonical symbol;
        // anything else is refused (→ unknown-annotation warning), which steers @chord
        // to chords that can also be played. Free display text goes in quotes, above.
        if (chord.Structure is { } parsed)
        {
            structure = parsed;
            return parsed.PrintedSymbol(spelling, keySharps);
        }
        return null;
    }

    /// <summary>
    /// The stacked figures of <c>@figuredBass(6 4)</c>, or null when the annotation is not one
    /// or spells no figure group Lily# can draw.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ The last argument to leave <see cref="MusicMarkSyntax.MarkName"/>, and the only
    /// one that could not be read as a value or as a run: figured bass is a SUB-LANGUAGE
    /// written in tokens, so it is handed the tokens
    /// (<see cref="MusicMarkSyntax.ArgumentTokens"/>) and parses them itself. The grammar
    /// and the one spelling that changed are on
    /// <see cref="Svg.Model.FiguredBassItem.ParseFigures"/>.
    /// </para>
    /// <para>
    /// The name gate is case-sensitive, like every annotation name's (owner's decision
    /// 2026-09-27): <c>@FiguredBass(6)</c> is an
    /// unknown annotation whose diagnostic names <c>@figuredBass</c>. Its second
    /// condition — that something followed the name — is the emptiness check inside the
    /// parser, so a bare <c>@figuredBass</c> and an empty <c>@figuredBass()</c> name no
    /// figures.
    /// </para>
    /// </remarks>
    public static System.Collections.Immutable.ImmutableArray<Svg.Model.FiguredBassFigure>?
        Figures(MusicMarkSyntax mark)
        => Named(mark, "figuredBass")
            ? Svg.Model.FiguredBassItem.ParseFigures(mark.ArgumentTokens)
            : null;

    /// <summary>
    /// The figure groups of <c>@figuredBass(4, 3)</c> in time order — one per comma-separated
    /// part, each on an equal share of its note (<see cref="Svg.Model.FiguredBassItem.ParseGroups"/>;
    /// owner-approved 2026-11-13, grammar evaluation 3) — or null as <see cref="Figures"/> answers
    /// it. An annotation with no comma has one group, <see cref="Figures"/>' own.
    /// </summary>
    public static System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<Svg.Model.FiguredBassFigure>>?
        FigureGroups(MusicMarkSyntax mark)
        => Named(mark, "figuredBass")
            ? Svg.Model.FiguredBassItem.ParseGroups(mark.ArgumentTokens)
            : null;

    /// <summary>The annotation that says how a SLUR beginning on its note is drawn:
    /// <c>c4@slur(dashed)( d e)</c>.</summary>
    public const string SlurLineName = "slur";

    /// <summary>The annotation that says how a TIE beginning on its note is drawn:
    /// <c>c2@tie(dashed)~ c2</c>.</summary>
    public const string TieLineName = "tie";

    /// <summary>The PHRASING slur's name. Its opening mark takes a slur's line word too:
    /// <c>c4@phrasingSlur(dashed) d e f@!phrasingSlur</c> (owner-approved 2026-11-13). Unlike
    /// <see cref="SlurLineName"/> the mark with the word IS the curve's start, not a remark on
    /// one written beside it (<see cref="OpensPhrasingSlurWithALine"/>).</summary>
    public const string PhrasingSlurName = "phrasingSlur";

    /// <summary>The words <c>@slur(…)</c>, <c>@tie(…)</c> and <c>@phrasingSlur(…)</c> take, in
    /// the order the editor offers them.</summary>
    public static readonly string[] BowLineWords = ["solid", "dashed", "dotted"];

    /// <summary>
    /// Whether <paramref name="mark"/> is a phrasing slur's START written with an argument list,
    /// <c>@phrasingSlur(dashed)</c> (owner-approved 2026-11-13) — whatever stands between the
    /// parentheses: a word that is no line (<c>@phrasingSlur(wavy)</c>) still opens the curve,
    /// drawn solid, and <c>BowLineValidator</c> names the two words (LYS4074). The bare
    /// <c>@phrasingSlur</c> is an <see cref="ArticulationSyntax"/> and never arrives here.
    /// </summary>
    public static bool OpensPhrasingSlurWithALine(MusicMarkSyntax mark)
        => mark is { IsSpanEnd: false, HasArgumentList: true } && Named(mark, PhrasingSlurName);

    /// <summary>
    /// The line <c>@slur(dashed)</c> / <c>@slur(dotted)</c> (<paramref name="name"/>
    /// <see cref="SlurLineName"/>), <c>@tie(dashed)</c> / <c>@tie(dotted)</c>
    /// (<see cref="TieLineName"/>) or <c>@phrasingSlur(dashed)</c> / <c>@phrasingSlur(dotted)</c>
    /// (<see cref="PhrasingSlurName"/>) asks for, or null: another annotation, an end, no argument,
    /// several, or a word that is neither (owner-approved 2026-11-13, grammar evaluation 3).
    /// The one reader, so the page, the exports and the validator take the same.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/property-init.ly slurDashed / slurDotted, tieDashed / tieDotted,
    ///   phrasingSlurDashed / phrasingSlurDotted.
    /// </remarks>
    public static Svg.Model.BowLine? BowLineOf(MusicMarkSyntax mark, string name)
    {
        if (!Named(mark, name) || mark.IsSpanEnd || mark.Arguments.Length != 1)
            return null;
        return mark.Arguments[0].Text switch
        {
            "solid" => Svg.Model.BowLine.Solid,
            "dashed" => Svg.Model.BowLine.Dashed,
            "dotted" => Svg.Model.BowLine.Dotted,
            _ => null,
        };
    }

    // Case-sensitive, as every annotation name is (owner's decision 2026-09-27): a
    // wrong-case name is unknown, and the validator names the right spelling.
    private static bool Named(MusicMarkSyntax mark, string name)
        => string.Equals(mark.Name, name, StringComparison.Ordinal);

    /// <summary>
    /// The single argument, or null when the annotation has none or several. All four
    /// families take exactly one — a second argument was never accepted by the string
    /// forms either, because the extra dotted part broke every one of their parses.
    /// </summary>
    private static MarkArgument? Sole(MusicMarkSyntax mark)
        => mark.Arguments is [var only] ? only : null;
}
