// Lily# — a music notation language and engraver.
// Copyright (C) 2026 Yoshifumi Tsuda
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
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Semantics;

/// <summary>
/// What a <c>part { … }</c> header says about pitch: the clef it reads in, the octave its
/// bare letters anchor to, and how far what it sounds is from what it prints.
/// </summary>
/// <remarks>
/// ⚠️ ONE HOME, because every consumer needs the SAME answers and they had drifted apart:
/// the page (MeasureCollector), the LilyPond twin, the MIDI exporter and the MusicXML
/// exporter each resolved some of this and skipped the rest. What that cost, measured:
/// <list type="bullet">
/// <item>MIDI stopped at <c>octave N</c> &gt; preset and never asked the CLEF, so
///   <c>part m { clef bass }</c> printed C3 and played C4.</item>
/// <item>MusicXML asked for none of it: every part exported at C4 with a treble clef,
///   whatever its header said, and no <c>transpose</c> at all.</item>
/// </list>
/// The rules themselves still live where they belong — <see cref="InstrumentDefaults"/> for
/// the presets and the two anchors, <see cref="Tunings"/> for the tuning defaults. This type
/// is the part-header READING that feeds them, done once.
/// </remarks>
public sealed class PartHeaderDefaults
{
    /// <summary>The part's explicit <c>octave N</c>, or null.</summary>
    public int? ExplicitOctave { get; private init; }

    /// <summary>The part's <c>instrument</c> preset (lower-cased), or null.</summary>
    public string? Preset { get; private init; }

    /// <summary>The clef word the part reads in: its own, else its preset's, else null.</summary>
    public string? ClefWord { get; private init; }

    /// <summary>The clef the part reads in — treble when it names none.</summary>
    public ClefType Clef { get; private init; } = ClefType.Treble;

    /// <summary>
    /// The RELATIVE-frame anchor: <c>octave N</c> &gt; preset &gt; 4. The clef is not consulted.
    /// </summary>
    public int AnchorOctave { get; private init; } = Svg.Model.InstrumentDefaults.DefaultAnchorOctave;

    /// <summary>
    /// The ABSOLUTE-mode base, which is a different rule: only <c>octave N</c> moves it.
    /// </summary>
    /// <remarks>
    /// ⚠️ Do not fold this into <see cref="AnchorOctave"/>. OctaveContext: "the clef default
    /// is deliberately NOT used here". One field served both in the MIDI exporter, and
    /// giving the relative anchor its clef step promptly dragged <c>octave absolute</c>
    /// parts down with it.
    /// </remarks>
    public int AbsoluteBaseOctave { get; private init; } = Svg.Model.InstrumentDefaults.DefaultAnchorOctave;

    /// <summary>
    /// The octave the CLEF itself carries, in semitones (<c>treble_8</c> → −12).
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="TranspositionSemitones"/> because the two are separate
    /// things to a reader of the notation: MusicXML spells this one
    /// <c>clef-octave-change</c> and that one <c>transpose</c>. Emitting a single total in
    /// both places would have importers apply the octave twice.
    /// </remarks>
    public int ClefOctaveSemitones { get; private init; }

    /// <summary>
    /// The INSTRUMENT's written→sounding shift: explicit <c>transposition</c> &gt; preset
    /// &gt; the tuning's default.
    /// </summary>
    public int TranspositionSemitones { get; private init; }

    /// <summary>Everything between what the part prints and what it sounds.</summary>
    public int SoundingShiftSemitones => ClefOctaveSemitones + TranspositionSemitones;

    /// <summary>
    /// The part of <see cref="TranspositionSemitones"/> a concert-pitch score REWRITES: the
    /// whole of it for a chromatic transposer (a B♭ clarinet's −2, an E♭ alto saxophone's
    /// −9, a tenor saxophone's −14), and 0 for an octave-only one (a bass's −12, a
    /// piccolo's +12, a bass tuning's −12).
    /// </summary>
    /// <remarks>
    /// The convention of the printed page: a score at concert pitch shows the clarinets and
    /// saxophones at their sounding pitch, but keeps the piccolo, the contrabass and the
    /// guitar in their octave-transposed notation — the octave is a reading convenience of
    /// the instrument, not a key the conductor has to un-transpose. So the octave
    /// transposers print the same under <c>pitch concert</c> as under <c>pitch written</c>,
    /// and only the chromatic ones move. Decided with the first implementation
    /// (2026-09-03, HANDOFF §1) and CONFIRMED BY THE OWNER the same day (session 327,
    /// HANDOFF §3): the score one copies from — a C score, a lead sheet — already shows the
    /// bass at its octave, so a concert-pitch book copies it note for note; shifting would
    /// make every bass line an octave of ledger lines. <see cref="ConcertPitch"/> is the
    /// reader.
    /// <para>⚠️ The PAGE still follows it; the LETTERS no longer do (2026-10-28, owner's
    /// decision): under <c>pitch concert</c> a bass is typed as it sounds and printed at its
    /// octave (ConcertPitch.InputShift takes the whole transposition).</para>
    /// </remarks>
    public int ConcertShiftSemitones => TranspositionSemitones % 12 == 0 ? 0 : TranspositionSemitones;

    /// <summary>
    /// The General MIDI program the part plays (0-based): its <c>midiInstrument "…"</c>, else its
    /// preset's default (<see cref="InstrumentDefaults.GetMidiProgram"/>), else 0 — LilyPond's own
    /// default, "acoustic grand".
    /// </summary>
    public int MidiProgram { get; private init; }

    /// <summary>The part's written <c>midiInstrument</c> name (quotes removed), or null.</summary>
    public string? MidiInstrument { get; private init; }

    /// <summary>The name of the <c>sound</c> property (owner's decisions 2026-12-01): <c>sound "PLUGIN/SOUND"</c>,
    /// the VST3 instrument and its saved sound Suonatore plays the part with, written as a singer's voice is
    /// (<c>"engine/name"</c>); the plugin alone, its first state. Nothing else reads it: the preview, the .mid and
    /// the exports play the part's General MIDI sound (<see cref="SoundOf"/>).</summary>
    public const string SoundProperty = "sound";

    /// <summary>A part header's <c>sound</c> value (quotes removed), or null when it writes none.</summary>
    public static string? SoundOf(PartDeclarationSyntax part)
    {
        var p = part.Properties.FirstOrDefault(x => x.NameToken.Text == SoundProperty);
        var token = p?.Values.OfType<SyntaxTokenNode>().FirstOrDefault(v => v.Kind == SyntaxKind.StringLiteral);
        return token != null && StringLiteral.IsClosed(token.Text) ? StringLiteral.Value(token.Text) : null;
    }

    /// <summary>The name of the <c>midiChannel</c> property (owner's decision 2026-11-28: a part
    /// names its MIDI channel, so a DAW's track hears the part it was set up for).</summary>
    public const string MidiChannelProperty = "midiChannel";

    /// <summary>The channels <c>midiChannel</c> takes, as a DAW and General MIDI number them —
    /// 1 to 16, 10 the drum kit's.</summary>
    public const int FirstMidiChannel = 1, LastMidiChannel = 16;

    /// <summary>The part's written <c>midiChannel</c>, 0-based as a MIDI message carries it (the
    /// written 1–16 less one), or null: the channel is chosen for it
    /// (<c>Midi.MidiExporter.PlanChannels</c>).</summary>
    public int? MidiChannel { get; private init; }

    /// <summary>
    /// The tuning the part's strings are tuned to: its <c>tuning</c> word, else the one its
    /// <c>instrument</c> preset implies, else the guitar.
    /// </summary>
    /// <remarks>
    /// The same precedence the page's tab reads (<c>RenderSpecParser.ParseTab</c>, less the
    /// score row's own modifier, which belongs to one rendering and not to the part) and the
    /// twin's (<c>LilyPondExporter.TabTuningType</c>). Read here for the name a shape with no
    /// symbol (<c>@chord(x32010)</c>) is given when no diagram tuning of the score fits it
    /// (2026-09-28): the strings are the instrument's, so they are asked of the part.
    /// </remarks>
    public TuningType Tuning { get; private init; } = TuningType.Guitar;

    /// <summary>
    /// The tuning word of a FRETTED part — its <c>tuning</c> word, else its preset's (the tuning
    /// its tab staff would use) — or null for a part with no strings to fret: no tuning and no
    /// string preset (a piano, a voice), or a bowed one. A tuning written out
    /// (<c>tuning "d, a, d g a d'"</c>) is its quoted list, which is NOT one of
    /// <c>Tunings.Names</c>: ask <c>Tunings.IsTuning</c> / <c>Tunings.Parse</c> of it.
    /// </summary>
    /// <remarks>
    /// What a chord diagram of the part draws on, whatever the score's <c>chordDiagrams</c> tuning
    /// (owner's decisions 2026-09-28, 2026-10-31; <see cref="ChordDiagramsKey.Resolve"/>).
    /// ⚠️ Lily#'s choice: the bowed strings (<c>violin</c>, <c>viola</c>, <c>cello</c> and the
    /// <c>contrabass</c> preset) have tunings for their tabs but no frets, so their chord
    /// diagrams take the guitar like a piano's. The <c>mandolin</c> word shares the violin's
    /// strings (Tunings) and IS fretted — hence the test on the word, not on the tuning.
    /// </remarks>
    public string? FrettedTuningWord { get; private init; }

    /// <summary>The tuning <see cref="FrettedTuningWord"/> names, or null.</summary>
    public TuningType? FrettedTuning => FrettedTuningWord is { } w ? Tunings.Parse(w) : null;

    /// <summary>The words of a string instrument without frets (<see cref="FrettedTuningWord"/>).</summary>
    private static readonly HashSet<string> Unfretted = new(StringComparer.Ordinal)
        { "violin", "viola", "cello", "contrabass", "contrabass5" };

    /// <summary>The word of <c>beaming syllabic</c>.</summary>
    public const string SyllabicBeamingWord = "syllabic";

    /// <summary>
    /// <c>beaming syllabic</c> (owner-approved 2026-11-13, grammar evaluation 3): the part is a
    /// sung one, beamed the traditional vocal way — an automatic beam joins only the notes sung
    /// on ONE syllable, and every note that starts a syllable keeps its own flag. A manual
    /// <c>[ ]</c> still joins what it brackets.
    /// </summary>
    /// <remarks>
    /// A syllable is read off the NOTES, as LilyPond's Lyric_combine_music_iterator reads it:
    /// a note inside a slur (after its first) or tied into is held — a melisma — and every
    /// other note starts a syllable. The lyrics are not asked: beams are decided while the
    /// part is collected (their stems are baked there), before any lyric is set to it, and
    /// LilyPond's own rule is the same one. So a melisma written in the words alone
    /// (<c>_</c>, no slur) is given a slur or a manual beam.
    /// LILYPOND-REF: ly/engraver-init.ly melismaBusyProperties — slurMelismaBusy, tieMelismaBusy (and the manual beam's beamMelismaBusy).
    /// LILYPOND-REF: Documentation/notation "Automatic beams" — <c>\autoBeamOff</c> for vocal music, melismata beamed by hand: what the twin writes.
    /// </remarks>
    public bool BeamingSyllabic { get; private init; }

    /// <summary>The defaults of a part that declares nothing.</summary>
    public static readonly PartHeaderDefaults Empty = new();

    /// <summary>Reads a part declaration's pitch-bearing properties.</summary>
    public static PartHeaderDefaults Read(PartDeclarationSyntax? part)
    {
        if (part == null)
            return Empty;

        int? explicitOctave = null;
        string? preset = null, clefText = null, transText = null, tuningText = null, midiName = null;
        int? midiChannel = null;
        bool syllabic = false;
        (int Low, int High)? writtenRange = null;

        foreach (var prop in part.Properties)
        {
            string name = prop.NameToken.Text.ToLowerInvariant();
            string Joined()
            {
                var sb = new StringBuilder();
                for (int vi = 2; vi < prop.SlotCount; vi++)
                    if (prop.GetChild(vi) is SyntaxTokenNode vt)
                        sb.Append(vt.Text);
                return sb.ToString();
            }

            switch (name)
            {
                case "octave":
                    if (prop.GetChild(2) is SyntaxTokenNode ov && int.TryParse(ov.Text, out int oct))
                        explicitOctave = oct;
                    break;
                case "clef":
                    clefText = (prop.GetChild(2) as SyntaxTokenNode)?.Text.ToLowerInvariant();
                    break;
                case "transposition":
                    transText = Joined();   // the marks too: `bes,` is a pitch and its octave
                    break;
                case RangeProperty:
                    writtenRange = ReadRange(prop);
                    break;
                case "tuning":
                    tuningText = Joined();   // as written: the words are camelCase (`banjoOpenD`)
                    break;
                case "beaming":
                    syllabic = (prop.GetChild(2) as SyntaxTokenNode)?.Text == SyllabicBeamingWord;
                    break;
                case "instrument":
                    // Token by token, as SplitInstrument reads them: joined into one string,
                    // `instrument bass5 "bass"` became the unknown preset `bass5"bass"`, so the
                    // MIDI lost the preset's anchor and its octave-down sound while the page
                    // (which splits per token) kept both — a relative bass book played an
                    // octave off (found 2026-09-26 by the octave converter's MIDI sweep).
                    var texts = new List<string>();
                    for (int vi = 2; vi < prop.SlotCount; vi++)
                        if (prop.GetChild(vi) is SyntaxTokenNode vt)
                            texts.Add(vt.Text);
                    string p = InstrumentDefaults.SplitInstrument(texts).Preset;
                    preset = p.Length == 0 ? null : p.ToLowerInvariant();
                    break;
                case "midiinstrument":
                    string written = Joined();
                    midiName = StringLiteral.IsClosed(written)
                        ? StringLiteral.Value(written)
                        : written;
                    break;
                case "midichannel":
                    // (a number outside 1–16 is refused by SymbolCaseValidator, and chooses nothing)
                    if (int.TryParse(Joined(), out int ch) && ch is >= FirstMidiChannel and <= LastMidiChannel)
                        midiChannel = ch - 1;
                    break;
            }
        }

        // The sound: the written name when it is one of the 128 (SymbolCaseValidator refuses any
        // other), else the preset's, else LilyPond's default "acoustic grand".
        int midiProgram = (midiName != null ? Midi.GeneralMidi.ProgramOf(midiName) : null)
            ?? InstrumentDefaults.GetMidiProgram(preset)
            ?? 0;

        // The clef: the part's own word, else the one its preset implies.
        string? clefWord = clefText
            ?? (preset != null ? InstrumentDefaults.ClefWord(InstrumentDefaults.GetDefaults(preset).Clef) : null);
        ClefType clef = clefWord != null ? ParseClefWord(clefWord) : ClefType.Treble;

        // The transposition: explicit > preset > the tuning's own.
        int transposition;
        if (transText != null && InstrumentDefaults.ParseTranspositionSemitones(transText) is int ex)
            transposition = ex;
        else if (preset != null)
            transposition = InstrumentDefaults.GetTransposition(preset);
        else if (tuningText != null)
            transposition = Tunings.TuningTransposition(Tunings.Parse(tuningText));
        else
            transposition = 0;

        return new PartHeaderDefaults
        {
            ExplicitOctave = explicitOctave,
            Preset = preset,
            ClefWord = clefWord,
            Clef = clef,
            AnchorOctave = InstrumentDefaults.AnchorOctave(explicitOctave, preset),
            AbsoluteBaseOctave = InstrumentDefaults.AbsoluteBaseOctave(explicitOctave, preset),
            ClefOctaveSemitones = Tunings.ClefOctaveShift(clef),
            TranspositionSemitones = transposition,
            MidiProgram = midiProgram,
            MidiInstrument = midiName,
            MidiChannel = midiChannel,
            Tuning = Tunings.Parse(tuningText ?? InstrumentDefaults.GetTuning(preset)),
            FrettedTuningWord = FrettedWord(tuningText, preset),
            BeamingSyllabic = syllabic,
            WrittenRange = writtenRange,
        };
    }

    /// <summary>The name of the <c>range</c> property.</summary>
    public const string RangeProperty = "range";

    /// <summary>
    /// The part's own <c>range LOW HIGH</c> (owner's decision 2026-11-15, grammar evaluation 4)
    /// as SOUNDING MIDI pitches, or null when it writes none (or one that cannot be read:
    /// SymbolCaseValidator refuses that one).
    /// </summary>
    public (int Low, int High)? WrittenRange { get; private init; }

    /// <summary>
    /// The lowest and highest pitch the part can SOUND (MIDI, C4 = 60): its own <c>range</c>,
    /// else its preset's (<see cref="InstrumentDefaults.SoundingRange"/>), else null — a part
    /// that says neither is not judged. What LYS1052 measures a note against.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond has no instrument ranges. The two pitches are named absolutely
    /// and AS THEY SOUND, like the presets' table and the warning's own words ("as it sounds"):
    /// a bass clarinet's <c>range d, bes''</c> is D2–B♭5, whatever its part writes. A preset's
    /// range does not move with a written <c>transposition</c> — the part that changes one
    /// writes the other (<c>instrument clarinet transposition bes, range d, bes''</c>).
    /// </remarks>
    public (int Low, int High)? Range => WrittenRange ?? InstrumentDefaults.SoundingRange(Preset);

    /// <summary>
    /// Reads a <c>range</c> property's two pitches — each a word and its octave marks, the
    /// tokens the parser kept (<c>d</c> <c>,</c> <c>bes</c> <c>'</c> <c>'</c>) — or null when
    /// they are not exactly two pitches, the lower first.
    /// </summary>
    /// <remarks>
    /// Token by token and not off the joined text: joined, <c>a es</c> and <c>aes</c> are one
    /// spelling. An equal pair is a range of one note and is read.
    /// </remarks>
    public static (int Low, int High)? ReadRange(PropertyAssignmentSyntax prop)
    {
        var pitches = new List<int?>();   // null: a word that is no pitch
        var word = new StringBuilder();
        void Close()
        {
            if (word.Length == 0)
                return;
            pitches.Add(PitchTransposer.AbsoluteMidi(word.ToString()));
            word.Clear();
        }
        for (int i = 2; i < prop.SlotCount; i++)
        {
            if (prop.GetChild(i) is not SyntaxTokenNode token)
                continue;
            if (token.Kind is not (SyntaxKind.Apostrophe or SyntaxKind.Comma))
                Close();
            word.Append(token.Text);
        }
        Close();
        return pitches is [int low, int high] && low <= high ? (low, high) : null;
    }

    /// <summary>The part's fretted tuning word (<see cref="FrettedTuningWord"/>).</summary>
    private static string? FrettedWord(string? tuningText, string? preset)
    {
        // A tuning written out ("d, a, d g a d'", 2026-11-13) is a fretted instrument's: the
        // list as written is its word, and Tunings.Parse reads it back.
        if (tuningText != null && Tunings.IsStringList(tuningText))
            return Tunings.IsTuning(tuningText) ? tuningText : null;
        if (tuningText != null)
            return Tunings.Names.Contains(tuningText) && !Unfretted.Contains(tuningText) ? tuningText : null;
        if (preset == null || Unfretted.Contains(preset))
            return null;
        return InstrumentDefaults.GetTuning(preset) is { } word && !Unfretted.Contains(word) ? word : null;
    }

    /// <summary>A <c>.lys</c> clef word → the clef it names.</summary>
    public static ClefType ParseClefWord(string clef) => clef switch
    {
        "bass" => ClefType.Bass,
        "alto" => ClefType.Alto,
        "tenor" => ClefType.Tenor,
        "treble_8" => ClefType.Treble8Below,
        "treble^8" => ClefType.Treble8Above,
        "bass_8" => ClefType.Bass8Below,
        _ => ClefType.Treble,
    };
}
