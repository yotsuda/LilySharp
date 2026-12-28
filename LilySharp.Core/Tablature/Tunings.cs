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

using System.Text.RegularExpressions;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Tablature;

/// <summary>
/// Provides predefined tunings and fret calculation for tablature.
/// MIDI note numbers for standard tunings (index 0 = lowest string).
/// String numbers in tablature: 1 = highest pitch, 6 = lowest pitch (for guitar).
/// </summary>
public static partial class Tunings
{
    /// <summary>One tuning: the symbol LilyPond knows it by, and its open strings as MIDI
    /// numbers ordered from the HIGHEST STRING NUMBER — which on a guitar is the lowest
    /// pitch, and on a ukulele or a banjo is not.</summary>
    private readonly record struct Spec(string LilyPondName, int[] Strings);

    // LILYPOND-REF: ly/string-tunings-init.ly — every \makeDefaultStringTuning in the file,
    // transcribed by reading it (tools: scratchpad/gen-tunings.ps1, 2026-09-13), not typed.
    // LilyPond writes each chord "from the highest string number (generally the lowest
    // pitch) first", which is exactly this array's order, so a tuning is copied across
    // WITHOUT reversing — and the re-entrant ones (ukulele, ukulele-d, every banjo) are
    // therefore NOT ascending and must never be "fixed" into ascending order.
    // c = 48, so e, = 40 and g' = 67.
    private static readonly Dictionary<TuningType, Spec> Table = new()
    {
        // guitars
        [TuningType.Guitar] = new("guitar-tuning", [40, 45, 50, 55, 59, 64]),
        [TuningType.Guitar7] = new("guitar-seven-string-tuning", [35, 40, 45, 50, 55, 59, 64]),
        [TuningType.GuitarDropD] = new("guitar-drop-d-tuning", [38, 45, 50, 55, 59, 64]),
        [TuningType.GuitarDropC] = new("guitar-drop-c-tuning", [36, 43, 48, 53, 57, 62]),
        [TuningType.GuitarOpenG] = new("guitar-open-g-tuning", [38, 43, 50, 55, 59, 62]),
        [TuningType.GuitarOpenD] = new("guitar-open-d-tuning", [38, 45, 50, 54, 57, 62]),
        [TuningType.GuitarDadgad] = new("guitar-dadgad-tuning", [38, 45, 50, 55, 57, 62]),
        [TuningType.GuitarLute] = new("guitar-lute-tuning", [40, 45, 50, 54, 59, 64]),
        [TuningType.GuitarAsus4] = new("guitar-asus4-tuning", [40, 45, 50, 52, 57, 64]),
        // basses. LilyPond spells this first one three times — bass-tuning,
        // bass-four-string-tuning and double-bass-tuning are the same four strings — and
        // writes back the four-string spelling, which is the one its own tab examples use.
        [TuningType.Bass] = new("bass-four-string-tuning", [28, 33, 38, 43]),
        [TuningType.BassDropD] = new("bass-drop-d-tuning", [26, 33, 38, 43]),
        [TuningType.Bass5] = new("bass-five-string-tuning", [23, 28, 33, 38, 43]),
        [TuningType.Bass6] = new("bass-six-string-tuning", [23, 28, 33, 38, 43, 48]),
        // orchestral strings. violin-tuning and mandolin-tuning are the same g d' a' e''.
        [TuningType.Violin] = new("violin-tuning", [55, 62, 69, 76]),
        [TuningType.Viola] = new("viola-tuning", [48, 55, 62, 69]),
        [TuningType.Cello] = new("cello-tuning", [36, 43, 50, 57]),
        // 5-string banjos — the 5th string is a high drone, so index 0 is the HIGHEST pitch.
        [TuningType.BanjoOpenG] = new("banjo-open-g-tuning", [67, 50, 55, 59, 62]),
        [TuningType.BanjoC] = new("banjo-c-tuning", [67, 48, 55, 59, 62]),
        [TuningType.BanjoModal] = new("banjo-modal-tuning", [67, 50, 55, 60, 62]),
        [TuningType.BanjoOpenD] = new("banjo-open-d-tuning", [69, 50, 54, 57, 62]),
        [TuningType.BanjoOpenDm] = new("banjo-open-dm-tuning", [69, 50, 53, 57, 62]),
        [TuningType.BanjoDoubleC] = new("banjo-double-c-tuning", [67, 48, 55, 60, 62]),
        [TuningType.BanjoDoubleD] = new("banjo-double-d-tuning", [69, 50, 55, 62, 64]),
        // ukuleles — the first two re-entrant, the last two not.
        [TuningType.Ukulele] = new("ukulele-tuning", [67, 60, 64, 69]),
        [TuningType.UkuleleD] = new("ukulele-d-tuning", [69, 62, 66, 71]),
        [TuningType.TenorUkulele] = new("tenor-ukulele-tuning", [55, 60, 64, 69]),
        [TuningType.BaritoneUkulele] = new("baritone-ukulele-tuning", [50, 55, 59, 64]),
    };

    /// <summary>
    /// The word a <c>.lys</c> writes → the tuning it names. THE one reading of these words:
    /// the part header (<c>PartHeaderDefaults</c>), the score row (<c>RenderSpecParser</c>)
    /// and the LilyPond twin (<c>LilyPondExporter</c>) all ask here.
    /// </summary>
    /// <remarks>
    /// ⚠️ Those three held a COPY EACH of a five-arm switch until 2026-09-13, which is three
    /// copies of any future defect in it — the same shape the tab STYLE word was pulled out
    /// of (<c>TabRenderVocabularyValidator.IsNumbersOnly</c>), and it would have been three
    /// places to add twenty-five tunings to, with nothing to notice if one was missed.
    /// <para>
    /// The spelling rule: LilyPond's symbol without its <c>-tuning</c> suffix, with
    /// <c>&lt;n&gt;-string</c> written as the digit and the words camelCased — so
    /// <c>bass-five-string-tuning</c> is <c>bass5</c> and <c>guitar-drop-d-tuning</c> is
    /// <c>guitarDropD</c> (owner decision 2026-10-24: camelCased like every other name of
    /// several words). Every word is LilyPond's — one spelling per tuning (owner decision
    /// 2026-09-15); the only doubles are LilyPond's own.
    /// </para>
    /// </remarks>
    private static readonly Dictionary<string, TuningType> ByName = new(StringComparer.Ordinal)
    {
        ["guitar"] = TuningType.Guitar,
        ["guitar7"] = TuningType.Guitar7,
        ["guitarDropD"] = TuningType.GuitarDropD,
        ["guitarDropC"] = TuningType.GuitarDropC,
        ["guitarOpenG"] = TuningType.GuitarOpenG,
        ["guitarOpenD"] = TuningType.GuitarOpenD,
        ["guitarDadgad"] = TuningType.GuitarDadgad,
        ["guitarLute"] = TuningType.GuitarLute,
        ["guitarAsus4"] = TuningType.GuitarAsus4,
        ["bass"] = TuningType.Bass,
        ["bass4"] = TuningType.Bass,                    // LP's bass-four-string-tuning
        ["doubleBass"] = TuningType.Bass,               // LP's double-bass-tuning
        ["bassDropD"] = TuningType.BassDropD,
        ["bass5"] = TuningType.Bass5,
        ["bass6"] = TuningType.Bass6,
        ["violin"] = TuningType.Violin,
        ["mandolin"] = TuningType.Violin,               // LP's mandolin-tuning, same strings
        ["viola"] = TuningType.Viola,
        ["cello"] = TuningType.Cello,
        ["banjoOpenG"] = TuningType.BanjoOpenG,
        ["banjoC"] = TuningType.BanjoC,
        ["banjoModal"] = TuningType.BanjoModal,
        ["banjoOpenD"] = TuningType.BanjoOpenD,
        ["banjoOpenDm"] = TuningType.BanjoOpenDm,
        ["banjoDoubleC"] = TuningType.BanjoDoubleC,
        ["banjoDoubleD"] = TuningType.BanjoDoubleD,
        ["ukulele"] = TuningType.Ukulele,
        ["ukuleleD"] = TuningType.UkuleleD,
        ["tenorUkulele"] = TuningType.TenorUkulele,
        ["baritoneUkulele"] = TuningType.BaritoneUkulele,
    };

    /// <summary>Every tuning word the language takes, sorted. The ONE home of the list —
    /// the part-header validator, the score-row validator, the editor's completion and the
    /// grammar's <c>TuningName</c> are all readers of it.</summary>
    public static IReadOnlyCollection<string> Names { get; } =
        [.. ByName.Keys.OrderBy(n => n, StringComparer.Ordinal)];

    /// <summary>A tuning word → its tuning; an unknown, differently-cased or absent word →
    /// the guitar, which is what a tab with nothing said falls back to. A QUOTED LIST of open
    /// strings (<c>"d, a, d g a d'"</c>, quotes included, as its token is written) → the custom
    /// tuning it spells (<see cref="Custom"/>), or the guitar when it spells none
    /// (<see cref="TryReadStrings"/> — CustomTuningValidator says why).</summary>
    public static TuningType Parse(string? name)
    {
        if (name is null)
            return TuningType.Guitar;
        if (ByName.TryGetValue(name, out var type))
            return type;
        return IsStringList(name) && TryReadStrings(name, out var strings, out _) ? Custom(strings) : TuningType.Guitar;
    }

    /// <summary>The LilyPond predefined-tuning symbol the twin writes for a NAMED tuning.
    /// A custom one has no symbol: ask <see cref="LilyPondValue"/> for the value to write.</summary>
    public static string LilyPondName(TuningType type) => Table[type].LilyPondName;

    /// <summary>
    /// What the twin writes after <c>stringTunings = </c>: a named tuning's predefined symbol
    /// (<c>#guitar-drop-d-tuning</c>), or — for a custom one — the strings themselves,
    /// <c>\stringTuning &lt;d, a, d g a d'&gt;</c>.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/string-tunings-init.ly stringTuning — "Convert chord to a string tuning.
    ///   chord must be in absolute pitches and should have the highest string number (generally
    ///   the lowest pitch) first", which is this table's order, and Lily#'s absolute octaves
    ///   are LilyPond's (c = 48 in both).
    /// </remarks>
    public static string LilyPondValue(TuningType type)
        => IsCustom(type)
            ? "\\stringTuning <" + string.Join(" ", GetTuning(type).Select(SpellString)) + ">"
            : "#" + LilyPondName(type);

    // ───────────── custom tunings (owner-approved 2026-11-13, grammar evaluation 3) ─────────────

    /// <summary>The fewest and the most strings a custom tuning may have.</summary>
    /// <remarks>
    /// LILYSHARP-OWN. The tab staff draws one line a string whatever the count and the planner
    /// frets any count (tried 2026-11-13 with three strings and with nine); the bounds are the
    /// chord shapes'. Four is the fewest strings a shape may have — a shape of three items is
    /// refused as no instrument's (<c>Music.ChordShapes.StringCounts</c>, pinned by
    /// ChordDiagramTests) — and eight is an eight-string guitar, one more than the named
    /// tunings reach. LilyPond's <c>\stringTuning</c> takes any chord.
    /// </remarks>
    public const int MinCustomStrings = 4, MaxCustomStrings = 8;

    /// <summary>The first handle a custom tuning is given. Every <see cref="TuningType"/> below
    /// it is a member of the enumeration — a named tuning.</summary>
    private const int FirstCustom = 1000;

    private static readonly object CustomGate = new();
    private static readonly Dictionary<string, TuningType> CustomByStrings = new(StringComparer.Ordinal);
    private static readonly List<int[]> CustomStrings = [];

    /// <summary>
    /// Whether <paramref name="type"/> is a CUSTOM tuning — a list of open strings the file
    /// wrote (<c>tuning "d, a, d g a d'"</c>) — rather than one of the named ones.
    /// </summary>
    /// <remarks>
    /// ⚠️ A CUSTOM TUNING IS A HANDLE, NOT A MEMBER. <see cref="TuningType"/> is the type every
    /// reader of a tuning already takes — the staff, the tab spec, the planner, the diagrams,
    /// the cache keys — so a custom tuning travels as a VALUE of it above the enumeration's
    /// members, standing for its strings (<see cref="Custom"/>): the same strings are the same
    /// handle for the life of the process, so equality, hashing and every cache keyed by a
    /// tuning stay exactly what they were, and no reader had to learn a second way to carry
    /// one. What a reader may NOT do with a handle is index a table of the named ones or print
    /// it as a word; <see cref="GetTuning"/>, <see cref="LilyPondValue"/> and
    /// <see cref="Spell"/> are the three that answer for both kinds.
    /// <c>Enum.GetValues&lt;TuningType&gt;()</c> lists the named ones only, which is what its
    /// callers (the editor's word lists, the table's tests) mean.
    /// </remarks>
    public static bool IsCustom(TuningType type) => (int)type >= FirstCustom;

    /// <summary>The custom tuning of these open strings (MIDI numbers, from the highest string
    /// number — <see cref="Spec"/>'s order): one handle per list, made on first sight.</summary>
    public static TuningType Custom(IReadOnlyList<int> strings)
    {
        string key = string.Join(",", strings);
        lock (CustomGate)
        {
            if (!CustomByStrings.TryGetValue(key, out var type))
            {
                type = (TuningType)(FirstCustom + CustomStrings.Count);
                CustomStrings.Add([.. strings]);
                CustomByStrings[key] = type;
            }
            return type;
        }
    }

    /// <summary>Whether <paramref name="text"/> is written as a list of strings rather than as
    /// a tuning word: a quoted token as written, or its value with the quotes taken off (a
    /// part property's value arrives so) — a list of three strings has a space in it, which no
    /// word has. It may still spell no tuning (<see cref="TryReadStrings"/>).</summary>
    public static bool IsStringList(string? text)
        => text is { Length: > 0 } && (text[0] == '"' || text.AsSpan().Trim().IndexOfAny(' ', '\t') >= 0);

    /// <summary>Whether <paramref name="text"/> names a tuning: one of <see cref="Names"/>, or
    /// a quoted list that spells one.</summary>
    public static bool IsTuning(string? text)
        => text != null && (ByName.ContainsKey(text) || IsStringList(text) && TryReadStrings(text, out _, out _));

    [GeneratedRegex(
        @"^([a-g])(isis|eses|ses|is|es|s)?('+|,+)?$")]
    private static partial Regex StringPitch();

    private static readonly int[] StepSemitones = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// Reads a custom tuning's list — <c>"d, a, d g a d'"</c>, with or without its quotes: the
    /// open strings from the HIGHEST STRING NUMBER (generally the lowest pitch) to string 1,
    /// spaced, each an absolute pitch name as a note is written under <c>octave absolute</c>
    /// (<c>c</c> is the C below middle C; <c>'</c> an octave up, <c>,</c> an octave down;
    /// <c>fis</c> / <c>bes</c>), at the pitch the string SOUNDS. A re-entrant list (a ukulele's
    /// <c>"g' c' e' a'"</c>) is one: the order is the strings', not the pitches'.
    /// </summary>
    /// <param name="text">The list, quoted or bare.</param>
    /// <param name="strings">The strings as MIDI numbers, in the order written.</param>
    /// <param name="problem">What is wrong when the answer is false, as the clause of a
    /// sentence ("'x' is not a pitch name"); null when it is true.</param>
    /// <remarks>
    /// Sounding pitch, as the named tunings' table is and as LilyPond's <c>\stringTuning</c>
    /// takes them: for a guitar that is what its part writes; a BASS part writes an octave
    /// above its sound, so its strings are an octave below its written notes
    /// (<c>"e,, a,, d, g,"</c>).
    /// </remarks>
    public static bool TryReadStrings(string text, out int[] strings, out string? problem)
    {
        strings = [];
        string body = text.Trim();
        if (body.Length > 0 && body[0] == '"')
        {
            if (body.Length < 2 || body[^1] != '"')
            {
                problem = "its closing quote is missing";
                return false;
            }
            body = body[1..^1];
        }
        var words = body.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            problem = "it names no string";
            return false;
        }
        var read = new int[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            var m = StringPitch().Match(words[i]);
            if (!m.Success)
            {
                problem = $"'{words[i]}' is not a pitch name";
                return false;
            }
            int step = m.Groups[1].Value[0] - 'c';
            if (step < 0)
                step += 7;   // a, b
            int alter = m.Groups[2].Value switch { "is" => 1, "isis" => 2, "es" or "s" => -1, "eses" or "ses" => -2, _ => 0 };
            string marks = m.Groups[3].Value;
            int octaves = marks.Length == 0 ? 0 : marks[0] == '\'' ? marks.Length : -marks.Length;
            read[i] = 48 + StepSemitones[step] + alter + 12 * octaves;
            if (read[i] is < 0 or > 127)
            {
                problem = $"'{words[i]}' is outside the pitches an instrument sounds";
                return false;
            }
        }
        if (words.Length is < MinCustomStrings or > MaxCustomStrings)
        {
            problem = $"it names {words.Length} string{(words.Length == 1 ? "" : "s")}; a tuning has {MinCustomStrings} to {MaxCustomStrings}";
            return false;
        }
        strings = read;
        problem = null;
        return true;
    }

    private static readonly string[] SharpSpellings = ["c", "cis", "d", "dis", "e", "f", "fis", "g", "gis", "a", "ais", "b"];

    /// <summary>One open string as an absolute pitch name (40 → <c>e,</c>), sharps for the
    /// black keys — what the twin's <c>\stringTuning</c> and a message spell.</summary>
    private static string SpellString(int midi)
    {
        int octaves = (int)Math.Floor((midi - 48) / 12.0);
        return SharpSpellings[((midi % 12) + 12) % 12] + (octaves >= 0 ? new string('\'', octaves) : new string(',', -octaves));
    }

    /// <summary>
    /// A tuning as a <c>.lys</c> writes it: a named one's first word (<c>guitarDropD</c>), a
    /// custom one's quoted list (<c>"d, a, d g a d'"</c>) — for a message, and for a reader
    /// that hands a tuning on as text.
    /// </summary>
    public static string Spell(TuningType type)
        => IsCustom(type)
            ? "\"" + string.Join(" ", GetTuning(type).Select(SpellString)) + "\""
            : Names.FirstOrDefault(n => ByName[n] == type) ?? "guitar";

    /// <summary>Standard 6-string guitar tuning (MIDI notes, index 0 = lowest string).</summary>
    public static int[] Guitar => Table[TuningType.Guitar].Strings;

    /// <summary>Standard 4-string bass tuning (MIDI notes, index 0 = lowest string).</summary>
    public static int[] Bass => Table[TuningType.Bass].Strings;

    /// <summary>Returns the tuning array (index 0 = lowest string) for the given tuning type.</summary>
    public static int[] GetTuning(TuningType type)
    {
        if (Table.TryGetValue(type, out var spec))
            return spec.Strings;
        if (IsCustom(type))
            lock (CustomGate)
                if ((int)type - FirstCustom < CustomStrings.Count)
                    return CustomStrings[(int)type - FirstCustom];
        return Guitar;
    }

    /// <summary>Returns the number of strings for the given tuning type.</summary>
    public static int GetStringCount(TuningType type) => GetTuning(type).Length;

    /// <summary>
    /// The family a tuning belongs to, in <see cref="TuningType"/>'s order: 0 the guitars, 1 the
    /// basses, 2 the orchestral strings (the mandolin's are the violin's), 3 the banjos, 4 the
    /// ukuleles. One home: the editor's step keys jump by it, and a tuning of another family than
    /// the part's <c>instrument</c> preset is warned (LYS1051).
    /// </summary>
    public static int Family(TuningType type) => type switch
    {
        // A custom tuning: a bass's (IsBass) or, for want of a word, a guitar's.
        _ when IsCustom(type) => IsBass(type) ? 1 : 0,
        < TuningType.Bass => 0,
        < TuningType.Violin => 1,
        < TuningType.BanjoOpenG => 2,
        < TuningType.Ukulele => 3,
        _ => 4,
    };

    /// <summary>
    /// True for bass tunings, which sound an octave BELOW where they are written
    /// in bass clef (the bass guitar is a transposing instrument). Tab frets are
    /// therefore computed from the written pitch shifted down one octave.
    /// ⚠️ <see cref="TuningType.Bass"/> is the double bass's tuning too, and the double bass
    /// reads bass clef 8va for the same reason — so the one answer serves both.
    /// </summary>
    /// <remarks>
    /// A CUSTOM tuning (<see cref="IsCustom"/>) is a bass's when none of its strings sounds
    /// above <c>c</c> (48) — the top string of the six-string bass, the highest any named bass
    /// tuning reaches, and below the top string of every named guitar, banjo and ukulele.
    /// LILYSHARP-OWN (2026-11-13): the list is all a custom tuning says of its instrument, and a
    /// bass re-tuned by hand must stay a bass — fingered 1-2-4, wearing no capo, written an
    /// octave above its sound when its part says nothing else.
    /// </remarks>
    public static bool IsBass(TuningType type) =>
        type is TuningType.Bass or TuningType.BassDropD
             or TuningType.Bass5 or TuningType.Bass6
        || IsCustom(type) && GetTuning(type).Max() <= CustomBassTop;

    /// <summary>The highest open string a custom tuning may have and be a bass's (<see cref="IsBass"/>).</summary>
    public const int CustomBassTop = 48;

    /// <summary>The DEFAULT sounding transposition (semitones) a tuning implies when a
    /// part gives no explicit <c>transposition</c> and no instrument preset: −12 for
    /// bass tunings (they sound 8vb from bass-clef notation), 0 otherwise. This is the
    /// fallback the resolved <see cref="Svg.Model.Staff.Transposition"/> uses so a bare
    /// <c>tuning bass</c> still frets the sounding pitch.</summary>
    public static int TuningTransposition(TuningType type) => IsBass(type) ? -12 : 0;

    /// <summary>The octave a CLEF already carries: a <c>treble_8</c> part (standard
    /// guitar/tenor notation) sounds an octave below what is written, <c>treble^8</c>
    /// an octave above, <c>bass_8</c> an octave below. LilyPond pitches are SOUNDING
    /// pitches; Lily# writes display pitches, so the tab and MIDI recover the sounding
    /// octave from this plus the part's <c>transposition</c>.</summary>
    /// <remarks>⚠️ 0 FOR EVERY CLEF since 2026-10-28 (owner's decision: Lily#'s octaves are
    /// LilyPond's): an octave clef's part is written at the pitch it SOUNDS, as in LilyPond, and
    /// the clef moves only where the notes are drawn (MeasureCollector.MiddleLinePitch). Kept
    /// for its callers, which read it as "what the clef adds between page and sound".</remarks>
    public static int ClefOctaveShift(Svg.Model.ClefType clef) => 0;

    /// <summary>
    /// The fret the file's capo (<c>capo N</c>, one for the whole file) is on for an instrument
    /// in this tuning: the file's, except on a bass, which wears none — a band score's capo is
    /// the guitar's, and its bass tab still counts from the nut. LILYSHARP-OWN (2026-11-13,
    /// with the capoed tab; a capo of a part's own is not a spelling yet, docs/ROADMAP.md).
    /// </summary>
    public static int CapoOn(TuningType type, int fileCapo) => IsBass(type) ? 0 : fileCapo;

    /// <summary>The total written→sounding shift for a tab staff: the clef octave plus
    /// the part's resolved <c>transposition</c> (which already folds in the bass/preset
    /// default). Both the fret calculation and MIDI playback read this one value, so a
    /// note frets, sounds, and prints consistently.</summary>
    public static int SoundingShift(Svg.Model.ClefType clef, int transposition) =>
        ClefOctaveShift(clef) + transposition;

    /// <summary>
    /// String/fret allocation for a CHORD, mimicking LilyPond: notes with an
    /// explicit string number claim it first; the rest, highest pitch first,
    /// take the HIGHEST free string whose fret is playable (≥ 0) and within
    /// the maximum stretch (4) of the frets already chosen. Results are in
    /// input-note order.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/translation-functions.scm determine-frets-and-strings;
    /// scm/translation-functions.scm:868 maximumFretStretch default 4.
    /// </remarks>
    public static (int stringNum, int fret)[] CalculateChordFrets(
        System.Collections.Generic.IReadOnlyList<(int Midi, int? StringNumber)> notes,
        int[] tuning)
    {
        const int maxStretch = 4;
        int stringCount = tuning.Length;
        var result = new (int stringNum, int fret)[notes.Count];
        var freeStrings = new System.Collections.Generic.List<int>();
        for (int s = 1; s <= stringCount; s++)
            freeStrings.Add(s);
        var chosenFrets = new System.Collections.Generic.List<int>();

        int FretOn(int midi, int stringNum) => midi - tuning[stringCount - stringNum];
        bool CloseEnough(int fret)
        {
            foreach (int f in chosenFrets)
                if (f != 0 && fret != 0 && System.Math.Abs(fret - f) > maxStretch)
                    return false;
            return true;
        }

        // Assigned strings first.
        for (int i = 0; i < notes.Count; i++)
        {
            result[i] = (0, -1);
            if (notes[i].StringNumber is int s && s >= 1 && s <= stringCount)
            {
                int fret = FretOn(notes[i].Midi, s);
                if (fret >= 0)
                {
                    result[i] = (s, fret);
                    freeStrings.Remove(s);
                    chosenFrets.Add(fret);
                }
            }
        }

        // Unassigned notes, highest pitch first.
        var order = new System.Collections.Generic.List<int>();
        for (int i = 0; i < notes.Count; i++)
            if (result[i].stringNum == 0)
                order.Add(i);
        SortHighestFirst(order, notes);

        foreach (int i in order)
        {
            int chosen = -1, chosenFret = 0;
            foreach (int s in freeStrings) // ascending = highest string first
            {
                int fret = FretOn(notes[i].Midi, s);
                if (fret >= 0 && fret <= 24 && CloseEnough(fret))
                {
                    chosen = s;
                    chosenFret = fret;
                    break;
                }
            }
            if (chosen < 0)
            {
                // LP warns "No string for pitch"; keep the note on the lowest
                // string rather than dropping it.
                chosen = stringCount;
                chosenFret = System.Math.Max(0, FretOn(notes[i].Midi, stringCount));
            }
            result[i] = (chosen, chosenFret);
            freeStrings.Remove(chosen);
            chosenFrets.Add(chosenFret);
        }
        return result;
    }

    // Its own method: a lambda capturing `notes` made the environment the local functions of
    // CalculateChordFrets share a class, built on every chord (session 470's allocation-tick price).
    // KEYED, NOT COMPARED (session 535): the comparison's delegate and environment were still
    // built on every chord. The keys are the NEGATED MIDI numbers, so the ascending keyed sort
    // makes exactly the decisions the descending comparison made — both are the runtime's
    // introspective sort, whose insertion sort below sixteen items compares the same pairs
    // in the same order, and a chord never has sixteen heads — so the order is unchanged.
    private static void SortHighestFirst(
        System.Collections.Generic.List<int> order,
        System.Collections.Generic.IReadOnlyList<(int Midi, int? StringNumber)> notes)
    {
        int n = order.Count;
        System.Span<int> keys = n <= 16 ? stackalloc int[16] : new int[n];
        keys = keys[..n];
        var items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(order);
        for (int i = 0; i < n; i++)
            keys[i] = -notes[items[i]].Midi;
        System.MemoryExtensions.Sort(keys, items);
    }

    /// <summary>
    /// How wide one comfortable position is on a BASS, in frets: index, middle and little
    /// finger on three neighbouring frets. One fret more is a stretch; more than that moves
    /// the hand.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, USER SPECIFIED (2026-09-14). A bass — electric or double — is fingered
    /// 1-2-4 in the low positions: index on fret p, middle on p+1, little finger on p+2, and
    /// the ring finger unused. Reaching p+3 is a stretch of the little finger: playable, a
    /// little awkward, and still cheaper than moving the hand two frets. One width for the
    /// whole neck, because one number is what a reader can predict.
    /// </remarks>
    public const int HandSpan = 3;

    /// <summary>
    /// How wide one comfortable position is on every other fretted instrument: one finger per
    /// fret, four fingers on four frets.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, USER SPECIFIED (2026-09-14): "on a guitar the four fingers play four
    /// frets — with the index finger at the 5th, the little finger plays the 8th with no
    /// stretch and no penalty".
    /// </remarks>
    public const int OneFingerPerFretSpan = 4;

    /// <summary>The comfortable position width for a tuning: <see cref="HandSpan"/> on a bass,
    /// <see cref="OneFingerPerFretSpan"/> otherwise.</summary>
    public static int HandSpanFor(TuningType type) => IsBass(type) ? HandSpan : OneFingerPerFretSpan;

    /// <summary>
    /// The highest fret the index finger may sit at for the hand to count as being in LOW
    /// position — the only place an open string is used.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, USER SPECIFIED (2026-09-14): "low position is the open string up to about
    /// the fifth fret", and "an open string is natural while playing in low position; one open
    /// note in the middle of a passage played higher up is not".
    /// </remarks>
    public const int LowPositionTop = 5;

    /// <summary>
    /// A leap of this many semitones or more from the previous note frees the hand: the
    /// fingering planner charges the shift after it as it charges one after a rest.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, USER APPROVED (2026-09-14). Without it nothing brought the hand down
    /// after a passage high on the neck as long as the notes still fitted there:
    /// <c>test/tab-technique-letters</c> played <c>e a b e'</c> at the 19th–21st frets right
    /// after a b' at the 19th. An octave is the leap a player shifts for anyway.
    /// </remarks>
    public const int LeapResetInterval = 12;

    /// <summary>
    /// Whether some string of <paramref name="tuning"/> frets <paramref name="midiPitch"/> at
    /// 0..24 — the test <see cref="CalculateFret"/> applies before it falls back. A pitch no
    /// string frets is off the tab: below the lowest string or above the 24th fret of the
    /// highest, and the tab draws nothing for it (NoteItem.TabOutOfRange, the grace digits, a
    /// chord's members in TabResolver).
    /// </summary>
    public static bool IsFrettable(int midiPitch, int[] tuning)
    {
        foreach (var open in tuning)
            if (midiPitch - open >= 0 && midiPitch - open <= TopFret) return true;
        return false;
    }

    /// <summary>The highest fret a string is fretted at: a pitch past it on every string is off
    /// the tab (<see cref="IsFrettable"/>), and a part's strings sound up to it on the highest
    /// (InstrumentRangeValidator, for a part tuned with no instrument). LILYSHARP-OWN: the
    /// guitar's and the bass's presets' ranges end there too (E6, G4).</summary>
    public const int TopFret = 24;

    /// <summary>
    /// Calculates the string and fret for a given MIDI pitch: the preferred string when it can
    /// play the pitch, otherwise the lowest fret any string offers.
    /// </summary>
    /// <param name="midiPitch">The MIDI note number to place.</param>
    /// <param name="tuning">The tuning array (index 0 = lowest string).</param>
    /// <param name="preferredString">Preferred string (1 = highest, 0 = auto).</param>
    /// <returns>A tuple of (stringNumber, fret) where stringNumber 1 = highest pitch string.</returns>
    /// <remarks>
    /// This is not how a tab note's string is chosen: that is <see cref="TabFingeringPlanner"/>,
    /// which plans the whole voice from where the hand is (LILYSHARP-OWN, and deliberately not
    /// LilyPond's first-string-from-the-top rule). This gives the fret of a known string, and
    /// places a pitch with nothing else to go on. Equal frets (a re-entrant tuning) go to the
    /// higher string, which is searched first.
    /// </remarks>
    public static (int stringNum, int fret) CalculateFret(int midiPitch, int[] tuning, int preferredString = 0)
    {
        int stringCount = tuning.Length;

        // Convert 1-based string number to array index
        // String 1 (highest) = index stringCount-1
        // String N (lowest) = index 0
        int ToIndex(int str) => stringCount - str;
        int ToStringNum(int idx) => stringCount - idx;

        // If preferred string is specified, use it
        if (preferredString >= 1 && preferredString <= stringCount)
        {
            int idx = ToIndex(preferredString);
            int openPitch = tuning[idx];
            int fret = midiPitch - openPitch;
            if (fret >= 0 && fret <= TopFret)
            {
                return (preferredString, fret);
            }
        }

        int bestString = stringCount; // lowest string as fallback
        int bestFret = 99;

        // Search from highest to lowest string
        for (int idx = stringCount - 1; idx >= 0; idx--)
        {
            int fret = midiPitch - tuning[idx];
            if (fret < 0 || fret > TopFret) continue;
            if (fret < bestFret)
            {
                bestString = ToStringNum(idx);
                bestFret = fret;
            }
        }

        // If no valid position found, return lowest string with calculated fret
        if (bestFret == 99)
        {
            bestFret = midiPitch - tuning[0];
            if (bestFret < 0) bestFret = 0;
        }

        return (bestString, bestFret);
    }
}
