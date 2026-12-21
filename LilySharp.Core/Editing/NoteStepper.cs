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
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// The editor's "step" keys and the audition that sounds what the caret is on: which written
/// thing a caret or a selection is on, the text edit one step up or down makes of it, and the
/// pitches it sounds. Two pairs of keys (owner's decision 2026-10-15): Ctrl+Shift+Up / Down
/// step a note to the next tone of the KEY (<see cref="SemitoneEdits"/>; a semitone from
/// 2026-10-15 to 2026-10-16, hence the names), Ctrl+Shift+PageUp / PageDown by an
/// OCTAVE mark — the octave pair was Ctrl+Shift+Up / Down from 2026-09-28 to 2026-10-15, and
/// Ctrl+Alt before that. On a <c>tempo</c> the same pairs step the metronome number by 1 and
/// by 10 (owner's decision 2026-10-16, NoteStepper.Tempo.cs); on a <c>key</c> the semitone
/// pair moves it a fifth round the circle (same day, NoteStepper.Key.cs); on a <c>clef</c> it
/// steps to the next clef, and the octave pair jumps a group of clefs (2026-10-24,
/// NoteStepper.Clef.cs); on an
/// articulation the semitone pair steps it along its group — <c>@downBow</c> ⇄ <c>@upBow</c>
/// (same day, NoteStepper.Articulation.cs) — and the octave pair places any mark that takes
/// <c>.up</c> / <c>.down</c> (owner's request 2026-10-28, <c>PlacementEdit</c>); on an <c>octave relative</c> / <c>octave absolute</c>
/// Up writes <c>absolute</c> and Down <c>relative</c> (owner's request 2026-10-17,
/// NoteStepper.Values.cs); on a <c>fonts { }</c> entry either pair writes the next font of its
/// key — <c>music "…"</c> a music font the machine has, <c>bend "…"</c> a text face — and on a
/// part's <c>midiInstrument "…"</c> the next General MIDI name, on its <c>tuning</c> the next
/// tuning, each sounding the new one (owner's requests 2026-10-24,
/// NoteStepper.Font.cs and NoteStepper.Values.cs).
/// </summary>
/// <remarks>
/// <para>
/// Owner's decisions, 2026-09-28. What an OCTAVE step does depends on what the caret is on
/// (a key step does the same to a voicing, and moves a note's or a member's letter
/// instead of its marks):
/// </para>
/// <list type="bullet">
/// <item>an <c>@chord(Cm7)</c> / <c>@chord(Cm7 x35343)</c>, or a <c>chords</c> row entry
/// <c>Cm7</c> / <c>Cm7(x35343)</c> (HANDOFF §2 K): the shape is REWRITTEN to the next /
/// previous shape of the editor's order (<see cref="ShapeOrder"/>: the default first —
/// LilyPond's predefined shape, else Lily#'s first — then Lily#'s maximal shapes) on
/// <see cref="StepTuning"/>. A diagram draws only where a shape is written, so on a name alone
/// Up WRITES the default and the diagram appears; Down at the default removes the shape and
/// the diagram goes; Down on a name alone does nothing. A shape with muted strings steps from
/// the shape it mutes and loses its <c>x</c>. The status bar says
/// <c>Cm7: shape 4 of 19 (x3x546)</c>. The semitone pair walks the normal order; the octave pair
/// with the caret on a shape word of an <c>@chord</c> walks the stretch-inclusive one, a stretch
/// shape saying <c>(…, stretch)</c>, and elsewhere on a named chord walks the key's seventh chords
/// (owner's decisions 2026-11-03 and 2026-11-30; until then a setting chose the order).</item>
/// <item>a NOTE — a pitch with its accidental, octave marks, duration and dots; a chord
/// member inside <c>&lt; &gt;</c> / <c>&lt;&lt; &gt;&gt;</c>; a scale-degree member: Up
/// removes one <c>,</c> if the pitch has any, else adds one <c>'</c>; Down mirrors it. A
/// PLAIN TEXTUAL MARK EDIT, deliberately not pitch-preserving for the notes after it (the
/// owner: "単に ' を挿入するだけの方が使いやすい") — inside a chord only the member moves.</item>
/// <item>a chord or an arpeggio as a whole (the caret on its <c>&lt;</c>, its <c>&gt;</c>
/// or its duration, not on a member): the same edit on the marks after the closing
/// bracket, which move the whole chord (<c>&lt;c e g&gt;'</c>). Lily#'s choice: the one
/// mark that already means "this chord, an octave over".</item>
/// </list>
/// <para>
/// Anything else — a rest, a barline, a written-out diagram <c>@chord(x32010)</c>, a
/// bare <c>@chord</c>, the space between notes — is not steppable: <see cref="StepResult.Fallback"/>,
/// and the editor runs Add Cursor Above / Below on Linux (where Ctrl+Shift+Up/Down is that
/// command's second binding) and nothing on Windows and macOS.
/// </para>
/// <para>
/// ⚠️ THE PITCHES ARE THE COMPILER'S. A note sounds what the MIDI export plays at its
/// source position — the same numbers the preview's Play button schedules — and a chord
/// member, which the export files under its chord's position, is the collector's resolved
/// pitch moved by whatever the export moved the chord by (a transposing part). An
/// <c>@chord</c> sounds its shape (<see cref="SoundedShape"/>) on <see cref="StepTuning"/>:
/// the open string plus the fret, muted strings silent. Nothing here re-derives a pitch from
/// the letters.
/// </para>
/// </remarks>
public static partial class NoteStepper
{
    /// <summary>One replacement of <c>[Start, End)</c> in the text the request was made against.</summary>
    public readonly record struct Edit(int Start, int End, string NewText);

    /// <summary>What a caret is on.</summary>
    public enum TargetKind
    {
        /// <summary>A note (its pitch, marks, duration and dots).</summary>
        Note,
        /// <summary>A member of a chord or an arpeggio.</summary>
        Member,
        /// <summary>A chord or an arpeggio as a whole.</summary>
        Chord,
        /// <summary>An <c>@chord(…)</c> annotation, or a <c>chords</c> row entry
        /// (<see cref="ChordEntrySyntax"/>) — a chord whose shape the step rewrites.</summary>
        Voicing,
        /// <summary>A <c>tempo</c> — its metronome number steps (NoteStepper.Tempo.cs).</summary>
        Tempo,
        /// <summary>A <c>key</c> — the semitone pair walks the circle of fifths (NoteStepper.Key.cs).</summary>
        Key,
        /// <summary>A <c>clef</c> — the clefs one at a time, a group on the octave pair (NoteStepper.Clef.cs).</summary>
        Clef,
        /// <summary>A dynamic — <c>@p</c> steps to <c>@mp</c>, <c>@decresc</c> to <c>@cresc</c> (NoteStepper.Values.cs).</summary>
        Dynamic,
        /// <summary>An articulation — <c>@downBow</c> steps to <c>@upBow</c> within its group (NoteStepper.Articulation.cs).</summary>
        Articulation,
        /// <summary>The <c>.up</c> / <c>.down</c> of a mark that takes one, on the octave pair
        /// (NoteStepper.Articulation.cs, <see cref="PlacementAt"/>).</summary>
        Placement,
        /// <summary>A <c>time</c> — its beats or its beat unit (NoteStepper.Values.cs).</summary>
        Time,
        /// <summary>A header's <c>octave N</c> or <c>transpose X</c> (NoteStepper.Values.cs).</summary>
        HeaderValue,
        /// <summary>An <c>octave absolute</c> / <c>octave relative</c> directive — the file's or one
        /// inside music (a part header's <c>octave</c> takes a number, <see cref="HeaderValue"/>). Its
        /// step is no edit: the editor converts the whole file, every note keeping its pitch
        /// (<see cref="StepResult.ConvertOctaves"/>; NoteStepper.Values.cs).</summary>
        OctaveMode,
        /// <summary>A part's <c>midiInstrument "…"</c> — the General MIDI names; it sounds its
        /// program (NoteStepper.Values.cs).</summary>
        Instrument,
        /// <summary>A part's <c>sound "PLUGIN/SOUND"</c> — a VST3 instrument's saved sounds, which only
        /// Suonatore knows: no edit here, the editor asks it (<see cref="StepResult.Sound"/>).</summary>
        Sound,
        /// <summary>A part's <c>tuning</c> — the tunings; it sounds its open strings
        /// (NoteStepper.Values.cs).</summary>
        Tuning,
        /// <summary>A percent mark, <c>%</c> / <c>%N</c> — the number of bars it repeats
        /// (NoteStepper.Values.cs).</summary>
        Percent,
        /// <summary>A score's <c>grandStaff</c> / <c>staffGroup</c> / <c>choirStaff</c> /
        /// <c>condensedStaff</c> keyword (NoteStepper.Values.cs).</summary>
        StaffGroup,
        /// <summary>A score's <c>staff</c> / <c>tab</c> row keyword (NoteStepper.Values.cs).</summary>
        StaffOrTab,
        /// <summary>A staff row's <c>as lines N</c> — its count (NoteStepper.Values.cs).</summary>
        StaffLines,
        /// <summary>A staff row's <c>as</c> selector — its word, or a <c>removeEmpty</c> /
        /// <c>pitch</c> value (NoteStepper.Values.cs).</summary>
        StaffSelector,
        /// <summary>The part a score row names — <c>staff melody</c>'s <c>melody</c>
        /// (NoteStepper.Values.cs).</summary>
        ScorePart,
        /// <summary>A <c>size N</c> / <c>step ±N</c> in a <c>fonts { }</c> block — its number
        /// (NoteStepper.Font.cs).</summary>
        FontSize,
        /// <summary>An entry of a <c>fonts { }</c> block — either pair walks the fonts of its key
        /// (NoteStepper.Font.cs).</summary>
        Font,
        /// <summary>A value word right after its keyword — <c>pedal text</c>, <c>accidentals modern</c>,
        /// <c>tab gt as numbers</c> … (NoteStepper.Words.cs).</summary>
        KeywordValue,
        /// <summary>The number of a layout's <c>barNumbers every N</c> (NoteStepper.Words.cs).</summary>
        BarNumberEvery,
        /// <summary>A number in a <c>layout { }</c> block — a line thickness, <c>voltaBracket N</c>
        /// (NoteStepper.Words.cs).</summary>
        LayoutNumber,
        /// <summary>A <c>paper { size … }</c> page name (NoteStepper.Words.cs).</summary>
        PaperSize,
        /// <summary>A part's <c>instrument</c> preset — it sounds the new one (NoteStepper.Words.cs).</summary>
        InstrumentPreset,
        /// <summary>A <c>tuplet N/M</c>'s ratio (NoteStepper.Words.cs).</summary>
        TupletRatio,
        /// <summary>A count in the music: a <c>repeat tremolo N</c>'s, a rest's <c>*N</c>, a
        /// <c>:|*N</c>'s — and the file's <c>capo N</c> fret (NoteStepper.Words.cs).</summary>
        MusicCount,
        /// <summary>A <c>partial</c>'s length (NoteStepper.Words.cs).</summary>
        PartialLength,
        /// <summary>A section a <c>form</c> names (NoteStepper.Words.cs).</summary>
        FormSection,
        /// <summary>The part or voice a lyrics track <c>sings</c> (NoteStepper.Words.cs).</summary>
        SingsTarget,
        /// <summary>The number of a singer line's <c>up N</c> / <c>down N</c> / <c>octave N</c>
        /// (NoteStepper.Words.cs).</summary>
        SingerPlace,
        /// <summary>The <c>male</c> / <c>female</c> of a <c>singer</c> line: the other one
        /// (NoteStepper.Words.cs).</summary>
        SingerGender,
        /// <summary>The words a <c>singer … sings NAME</c> line sings, the caret on its
        /// <c>sings</c> or on the name: the file's lyrics, one at a time (NoteStepper.Words.cs).</summary>
        SingerWords,
        /// <summary>A number of how a voice sings: a singer line's <c>with breathiness 3</c>, a note's
        /// <c>@sing(breathiness 3)</c> - a step of its last written place (NoteStepper.Words.cs).</summary>
        SingValue,
        /// <summary>A note's, a rest's or a chord's length, SELECTED (NoteStepper.Words.cs).</summary>
        Duration,
        /// <summary>A chord symbol's quality, the symbol SELECTED (NoteStepper.Words.cs).</summary>
        ChordQuality,
        /// <summary>How a tuplet looks, on its word <c>tuplet</c> or <c>bare</c> (NoteStepper.Words.cs).</summary>
        TupletAppearance,
        /// <summary>A bar line's look — <c>|</c>, <c>||</c>, <c>|.</c>, <c>!</c> (NoteStepper.Words.cs).</summary>
        Barline,
        /// <summary>A music keyword among its kin — <c>grace</c> / <c>acciaccatura</c> /
        /// <c>appoggiatura</c>, <c>break</c> / <c>pageBreak</c> (NoteStepper.Words.cs).</summary>
        MusicKeyword,
        /// <summary>A navigation mark — <c>segno</c>, <c>dc al fine</c> … — in a form or in music
        /// (NoteStepper.Words.cs).</summary>
        NavigationMark,
        /// <summary>A drum note (<c>hh8</c>, <c>bd4</c>) — heard, not stepped: only the audition
        /// finds it (<see cref="AuditionAt"/>).</summary>
        Drum,
    }

    /// <summary>The kinds whose step changes a setting, not a sound — the audition skips them.</summary>
    private static bool IsSilent(TargetKind kind)
        => kind is TargetKind.Tempo or TargetKind.Key or TargetKind.Clef or TargetKind.Dynamic
            or TargetKind.Articulation or TargetKind.Time or TargetKind.HeaderValue or TargetKind.OctaveMode or TargetKind.Sound
            or TargetKind.Font or TargetKind.FontSize or TargetKind.Percent or TargetKind.StaffGroup
            or TargetKind.StaffOrTab or TargetKind.ScorePart or TargetKind.StaffLines
            or TargetKind.StaffSelector or TargetKind.KeywordValue or TargetKind.BarNumberEvery
            or TargetKind.LayoutNumber or TargetKind.PaperSize or TargetKind.TupletRatio or TargetKind.TupletAppearance or TargetKind.MusicCount or TargetKind.PartialLength
            or TargetKind.FormSection or TargetKind.SingsTarget or TargetKind.SingerWords or TargetKind.SingerGender or TargetKind.SingerPlace or TargetKind.SingValue or TargetKind.Duration or TargetKind.ChordQuality
            or TargetKind.Barline or TargetKind.MusicKeyword or TargetKind.NavigationMark;

    /// <summary>A written thing the caret is on: its kind and its node (a
    /// <see cref="NoteSyntax"/>, a <see cref="PitchSyntax"/> or <see cref="ScaleDegreeSyntax"/>
    /// member, a <see cref="ChordSyntax"/> or <see cref="ArpeggioSyntax"/>, a
    /// <see cref="MusicMarkSyntax"/> or a <see cref="ChordEntrySyntax"/>).</summary>
    public readonly record struct Target(TargetKind Kind, SyntaxNode Node)
    {
        /// <summary>Where it starts — what tells one target from another.</summary>
        public int Key => Node.SourceStart;
    }

    /// <summary>
    /// What a step comes to: the edits (against the text asked about; empty when the step
    /// changed nothing), a status-bar message, the pitches to sound afterwards (MIDI, lowest
    /// first) with the timbre and the General MIDI program to sound them in (the program is
    /// the part's, as the .mid plays it — <see cref="Midi.MidiTrack.Program"/>; -1 when the
    /// sound comes from no part, and the preview then picks one for the timbre), and
    /// <see cref="Fallback"/> when no selection was on anything steppable — the editor then
    /// runs the key's own command. <see cref="ConvertOctaves"/>: the step was on an
    /// <c>octave absolute</c> / <c>octave relative</c>, and instead of an edit the editor runs its
    /// whole-file conversion into that mode (Convert Octaves to Absolute / Relative,
    /// <see cref="OctaveModeConverter"/>), which re-marks every note to keep its pitch.
    /// </summary>
    /// <remarks><see cref="Strum"/>: sound the pitches one after another in the order given, rather
    /// than together — a tuning's open strings, string after string (owner's request 2026-10-24).
    /// <see cref="Apart"/>, with it: each string stops as the next one sounds, so they never ring as
    /// a chord — a bass's (owner's request, same day: a low chord is muddy and hard to hear).
    /// <see cref="Mix"/>: the edit is a mix row's value (<c>volume</c>, <c>pan</c>, <c>on</c>/<c>off</c>) —
    /// the editor tells the preview's mixer at once, which reads the mix heard again
    /// (<c>lilysharp/mixHeard</c>) rather than wait for the text to rest (owner's request 2026-11-28:
    /// a held key's numbers spin, and the fader must follow them).</remarks>
    public sealed record StepResult(
        bool Fallback, ImmutableArray<Edit> Edits, string? Message,
        ImmutableArray<int> Pitches, int Timbre, int Program = -1, OctaveMode? ConvertOctaves = null,
        bool Strum = false, bool Apart = false, int Velocity = -1, string? Part = null, bool PlayBar = false,
        bool Mix = false, SoundStep? Sound = null);

    /// <summary>A step on a part's <c>sound "…"</c> (owner's request 2026-12-01): the text that names it
    /// (<c>[Start, End)</c>, the quoted string — or, with none written, the empty place after the word),
    /// its value, the part, and which way. The editor asks Suonatore for the sound before or after it and
    /// writes that there: the sounds are a VST3 instrument's, saved where Suonatore keeps them.</summary>
    public sealed record SoundStep(int Start, int End, string Value, string Part, int Direction, bool Semitone);

    /// <summary>What the caret is on and what it sounds (MIDI, lowest first), with the timbre,
    /// the program and the strum as <see cref="StepResult"/> carries them; the part whose note it is,
    /// and that part's <c>sound "PLUGIN/SOUND"</c> — a VST3 sound Suonatore can audition it in
    /// (owner's decision 2026-12-02) — null where there is none.</summary>
    public sealed record Audition(Target Target, ImmutableArray<int> Pitches, int Timbre, int Program = -1,
        bool Strum = false, bool Apart = false, string? Part = null, string? Sound = null);

    /// <summary>The most pitches one audition sounds (a selection of a whole passage would
    /// otherwise strike every note of it at once).</summary>
    public const int MaxAuditionPitches = 12;

    /// <summary>The timbre a voicing sounds in when its host note plays nothing to copy one
    /// from: the guitar family (MidiNote.Timbre 4).</summary>
    private const int GuitarTimbre = 4;

    /// <summary>A sound no part claims: the preview chooses the program from the timbre.
    /// LILYSHARP-OWN: the editor's audition has no LilyPond counterpart (the performer
    /// always has a staff, hence a program); observed by StepRequestTests.</summary>
    private const int NoProgram = -1;

    /// <summary>The program of that voicing: the guitar preset's
    /// (<see cref="Svg.Model.InstrumentDefaults.GetMidiProgram"/>, the nylon guitar).</summary>
    private static readonly int GuitarProgram = Svg.Model.InstrumentDefaults.GetMidiProgram("guitar") ?? NoProgram;

    /// <summary>What a target sounds: pitches (MIDI, lowest first), timbre family and program, and
    /// whether they are struck one after another (<see cref="StepResult.Strum"/>), each stopping as
    /// the next sounds (<see cref="StepResult.Apart"/>).</summary>
    private readonly record struct Voice(ImmutableArray<int> Pitches, int Timbre, int Program, bool Strum = false,
        bool Apart = false)
    {
        public static readonly Voice Silent = new([], 0, NoProgram);
    }

    // ------------------------------------------------------------------ the step

    /// <summary>
    /// One step of every selection: <paramref name="direction"/> &gt; 0 is Up. A caret
    /// (<c>Start == End</c>) steps what it is on; a selection steps every note and member
    /// whose pitch starts inside it. <paramref name="expand"/> turns the stepped text into the
    /// tree that SOUNDS (the server's <c>using</c> expansion); null parses it as it stands.
    /// <paramref name="semitone"/> steps notes and members to the next tone of the key instead
    /// of by an octave mark (<see cref="SemitoneEdits"/>). On a voicing the semitone pair steps
    /// its shape through the normal order (<see cref="ShapeOrder"/>); the octave pair walks the
    /// key's seventh chords (<see cref="DiatonicChordEdit(ChordEntrySyntax, int)"/>) — save with
    /// the caret on a shape word of an <c>@chord</c> or an item, where it steps that shape through
    /// the stretch-inclusive order (owner's decision 2026-11-30). A chords-row entry's octave pair
    /// always walks the sevenths.
    /// <paramref name="textFaces"/> gives the faces a <c>fonts</c> entry's text key walks, by key,
    /// in the editor's order (the server's font completion); null walks the two bundled faces.
    /// </summary>
    public static StepResult Step(
        string text, SyntaxTree tree, IReadOnlyList<(int Start, int End)> selections, int direction,
        Func<string, SyntaxTree>? expand = null, bool semitone = false,
        Func<string, IReadOnlyList<string>>? textFaces = null)
    {
        int dir = direction >= 0 ? 1 : -1;
        // On a chords-row symbol with an @or: its candidates rotate into its place (NoteStepper.Or).
        // The semitone pair sounds the chord that came forward alone; the octave pair plays its bar,
        // with the recording when one is beside the chart (PlayBar: the editor's Play Current Measure
        // on the new text) — owner's decision 2026-11-17: compare chords quickly, then check one in
        // the music. On such a symbol the octave pair no longer walks the key's sevenths.
        if (selections is [var (orAt, orTo)] && orAt == orTo
            && OrRotateStep(text, tree, orAt, dir, expand) is { } rotated)
            return semitone ? rotated : rotated with { Pitches = [], PlayBar = true };
        // On the shape of an @diagram(SHAPE) over a <…> chord: the other fingerings of its notes.
        if (semitone && selections is [var (caretAt, caretTo)] && caretAt == caretTo
            && DiagramFingeringStep(text, tree, caretAt, -dir) is { } fingering)
            return fingering;
        // On a length of a fenced text's `xMargin` or `yMargin`, or on the word: that length
        // (owner's request 2026-11-13). The fence is one token with no nodes inside, so no
        // target names it.
        if (selections is [var (marginFrom, marginTo)]
            && FenceMarginStep(tree, Math.Min(marginFrom, marginTo), Math.Max(marginFrom, marginTo), dir, semitone) is { } margin)
            return margin;
        // On a length of a paper { } block, or on its key: that length, the same way (owner's
        // request 2026-11-13). Nothing stepped there before but `size`, which is no length.
        if (selections is [var (paperFrom, paperTo)]
            && PaperLengthStep(text, tree, Math.Min(paperFrom, paperTo), Math.Max(paperFrom, paperTo), dir, semitone) is { } paperLength)
            return paperLength;
        // On a mix row's `volume` or `pan`, the value or its key: that level, that place (owner's
        // request 2026-11-28). A mix's words are tokens of one node, so no target names them.
        if (selections is [var (mixFrom, mixTo)]
            && MixStep(tree, Math.Min(mixFrom, mixTo), Math.Max(mixFrom, mixTo), dir, semitone) is { } mixed)
            return mixed;
        var targets = new List<Target>();
        // A selected chord symbol's span, by its node (TargetKind.ChordQuality).
        var selectedSymbols = new Dictionary<int, (int Start, int End)>();
        var seen = new HashSet<(TargetKind, int)>();
        void Add(Target t)
        {
            if (seen.Add((t.Kind, t.Key)))
                targets.Add(t);
        }

        foreach (var (rawStart, rawEnd) in selections)
        {
            int start = Math.Min(rawStart, rawEnd), end = Math.Max(rawStart, rawEnd);
            if (start == end)
            {
                // The octave pair on a mark that takes `.up` / `.down` places it (owner's request
                // 2026-10-28); the semitone pair keeps stepping its name or level.
                if (!semitone && PlacementAt(tree, start) is { } placed)
                    Add(new Target(TargetKind.Placement, placed));
                else if (TargetAt(text, tree, start) is { } t)
                    Add(t);
                continue;
            }
            // A selection on a length alone, or on a chord symbol, steps that (owner's request
            // 2026-10-24) — a caret there keeps stepping the pitch and the shape.
            if (SelectedDuration(tree, start, end) is { } duration)
            {
                Add(new Target(TargetKind.Duration, duration));
                continue;
            }
            if (SelectedChordSymbol(text, tree, start, end) is { } chordSymbol)
            {
                selectedSymbols[chordSymbol.Node.SourceStart] = (chordSymbol.Start, chordSymbol.End);
                Add(new Target(TargetKind.ChordQuality, chordSymbol.Node));
                continue;
            }
            int before = targets.Count;
            foreach (var pitch in PitchLikeNodes(tree))
                if (pitch.SourceStart >= start && pitch.SourceStart < end)
                    Add(pitch.Parent is NoteSyntax note
                        ? new Target(TargetKind.Note, note)
                        : new Target(TargetKind.Member, pitch));
            // A selection with no note in it that lies within ONE steppable thing — the `+1` a
            // completed `transpose` leaves selected, a double-clicked tempo number, a dynamic's
            // letters — steps that thing (owner's report 2026-10-17: the completion's selection
            // made the key do nothing). Both ends must name the same target.
            if (targets.Count == before
                && TargetAt(text, tree, start) is { } first && TargetAt(text, tree, end) is { } last
                && first.Kind == last.Kind && first.Key == last.Key)
                Add(first);
        }

        if (targets.Count == 0)
            return new StepResult(true, [], null, [], 0);

        var edits = new List<Edit>();
        string? message = null;
        OctaveMode? convert = null;
        SoundStep? sound = null;
        var stepped = new List<Target>();
        var bySemitone = new List<PitchSyntax>();
        var inverted = new List<SyntaxNode>();
        foreach (var t in targets)
        {
            if (t.Kind == TargetKind.Tempo)
            {
                // The semitone pair steps by 1, the octave pair by 10; a tempo sounds nothing.
                var (tempoEdit, tempoSaid) = TempoEdit((TempoDeclarationSyntax)t.Node, dir, small: semitone);
                message ??= tempoSaid;
                if (tempoEdit is { } te)
                    edits.Add(te);
                stepped.Add(t);
                continue;
            }
            if (t.Kind == TargetKind.Key)
            {
                // The semitone pair walks the circle; the octave pair switches the mode.
                var (keyEdits, keySaid) = KeyStep((KeySignatureSyntax)t.Node, dir, semitone, WritesLongFlats(tree));
                message ??= keySaid;
                edits.AddRange(keyEdits);
                stepped.Add(t);
                continue;
            }
            if (t.Kind == TargetKind.Clef)
            {
                // The semitone pair walks the clefs one at a time; the octave pair jumps a group.
                var (clefEdit, clefSaid) = ClefEdit(t.Node, dir, semitone);
                message ??= clefSaid;
                if (clefEdit is { } ce)
                    edits.Add(ce);
                stepped.Add(t);
                continue;
            }
            if (t.Kind == TargetKind.Sound)
            {
                // A VST3 instrument's sounds are Suonatore's, not the compiler's: the editor asks it for
                // the next and writes it (owner's request 2026-12-01). Only the first such caret.
                sound ??= SoundStepOf((PropertyAssignmentSyntax)t.Node, dir, semitone);
                stepped.Add(t);
                continue;
            }
            if (t.Kind == TargetKind.OctaveMode)
            {
                // Up converts the file to absolute octaves, Down to relative — the editor's own
                // Convert Octaves command, every note keeping its pitch (owner's decision
                // 2026-10-17: the pitches go with the word; a word alone is typed by hand).
                convert = dir > 0 ? OctaveMode.Absolute : OctaveMode.Relative;
                stepped.Add(t);
                continue;
            }
            if (t.Kind == TargetKind.KeywordValue && TypedPitchAt(tree, t.Node.Span.Start) is { } typed)
            {
                // `pitch written` ⇄ `pitch concert` (the file's or a part's): the notes it governs are
                // rewritten so the piece sounds as before (owner's request 2026-10-28), as the octave
                // mode's step converts the file.
                var (pitchEdits, pitchSaid) = TypedPitchEdits(text, typed.Property, typed.Value, dir);
                message ??= pitchSaid;
                edits.AddRange(pitchEdits);
                stepped.Add(t);
                continue;
            }
            if (t.Kind is TargetKind.Dynamic or TargetKind.Articulation or TargetKind.Placement or TargetKind.Time or TargetKind.HeaderValue
                or TargetKind.Font or TargetKind.Instrument or TargetKind.Tuning or TargetKind.Percent
                or TargetKind.StaffGroup or TargetKind.StaffOrTab or TargetKind.FontSize or TargetKind.ScorePart
                or TargetKind.StaffLines or TargetKind.StaffSelector or TargetKind.KeywordValue
                or TargetKind.BarNumberEvery or TargetKind.LayoutNumber or TargetKind.PaperSize or TargetKind.InstrumentPreset
                or TargetKind.TupletRatio or TargetKind.TupletAppearance or TargetKind.MusicCount or TargetKind.PartialLength
                or TargetKind.FormSection or TargetKind.SingsTarget or TargetKind.SingerWords or TargetKind.SingerGender or TargetKind.SingerPlace or TargetKind.SingValue or TargetKind.Duration or TargetKind.ChordQuality
                or TargetKind.Barline or TargetKind.MusicKeyword or TargetKind.NavigationMark)
            {
                var (valueEdit, valueSaid) = t.Kind switch
                {
                    TargetKind.Dynamic => DynamicEdit((DynamicSyntax)t.Node, dir),
                    TargetKind.Font => FontEdit((SyntaxTokenNode)t.Node, dir, textFaces),
                    TargetKind.Instrument => MidiInstrumentEdit((PropertyAssignmentSyntax)t.Node, dir, semitone),
                    TargetKind.Tuning => TuningEdit((PropertyAssignmentSyntax)t.Node, dir, semitone),
                    TargetKind.Percent => PercentEdit((PercentMarkSyntax)t.Node, dir),
                    TargetKind.StaffGroup => StaffGroupEdit(text, t.Node, dir, semitone),
                    TargetKind.StaffOrTab => StaffOrTabEdit(t.Node),
                    TargetKind.ScorePart => ScorePartNameEdit(tree, (SyntaxTokenNode)t.Node, dir),
                    TargetKind.StaffLines => StaffLinesEdit((SyntaxTokenNode)t.Node, dir),
                    TargetKind.StaffSelector => StaffSelectorAt(tree, t.Node.Span.Start) is { } sel
                        ? StaffSelectorEdit(sel.Row, sel.Word, sel.Value, sel.OnValue, dir)
                        : (null, "as: write a selector (as lines 1)"),
                    TargetKind.MusicKeyword => MusicKeywordEdit((SyntaxTokenNode)t.Node, dir),
                    TargetKind.NavigationMark => NavigationMarkEdit(text, (NavigationMarkSyntax)t.Node, dir),
                    TargetKind.KeywordValue => KeywordValueAt(tree, t.Node.Span.Start) is { } kv
                        ? KeywordValueEdit(tree, kv.Keyword, kv.Value, dir)
                        : (null, "write a value"),
                    // A bar a step, four (a phrase) on the octave pair.
                    TargetKind.BarNumberEvery => CountEdit((SyntaxTokenNode)t.Node, semitone ? dir : 4 * dir, "barNumbers every"),
                    TargetKind.LayoutNumber => LayoutNumberAt(tree, t.Node.Span.Start) is { } ln
                        ? LayoutNumberEdit(ln.Key, ln.Number, ln.Index, dir, semitone, ln.Sign)
                        : (null, "write a number"),
                    TargetKind.TupletRatio => TupletRatioEdit((TupletExpressionSyntax)t.Node, dir),
                    TargetKind.TupletAppearance => TupletAppearanceEdit((TupletExpressionSyntax)t.Node, dir),
                    TargetKind.MusicCount => t.Node.Parent is BarlineSyntax or FormRepeatBlockSyntax
                        ? RepeatPlaysEdit((SyntaxTokenNode)t.Node, dir)
                        // The file's `capo N` (Semantics.CapoDirective): a fret a step, 1 to 11.
                        : t.Node.Parent is PropertyAssignmentSyntax
                        ? CountEdit((SyntaxTokenNode)t.Node, dir, CapoDirective.Keyword, max: CapoDirective.MaxFret)
                        : CountEdit((SyntaxTokenNode)t.Node, dir,
                            t.Node.Parent is RestSyntax ? "bars of rest" : "tremolo strokes"),
                    TargetKind.PartialLength => PartialLengthEdit(t.Node, dir),
                    TargetKind.FormSection or TargetKind.SingsTarget =>
                        NameReferenceEdit(tree, t.Kind, (SyntaxTokenNode)t.Node, dir),
                    TargetKind.SingerWords => SingerWordsEdit(tree, (SyntaxTokenNode)t.Node, dir),
                    TargetKind.SingerGender => SingerGenderEdit((SyntaxTokenNode)t.Node, dir),
                    TargetKind.SingerPlace => SingerPlaceEdit(text, (SyntaxTokenNode)t.Node, dir),
                    TargetKind.SingValue => SingValueEdit(text, (SyntaxTokenNode)t.Node, dir, semitone),
                    TargetKind.Duration => DurationEdit(t.Node, dir),
                    TargetKind.Barline => BarlineEdit((SyntaxTokenNode)t.Node, dir),
                    TargetKind.ChordQuality => selectedSymbols.TryGetValue(t.Node.SourceStart, out var symbol)
                        ? ChordQualityEdit(text, symbol.Start, symbol.End, dir)
                        : (null, "select a chord name (Cm7)"),
                    TargetKind.PaperSize => PaperSizeAt(tree, t.Node.Span.Start) is { } page
                        ? PaperSizeEdit(page.First, page.Last, page.Name, dir)
                        : (null, "size: write a page (size a4)"),
                    TargetKind.InstrumentPreset => InstrumentPresetAt(tree, t.Node.Span.Start) is { } preset
                        ? InstrumentPresetEdit(preset.First, preset.Last, preset.Preset, dir)
                        : (null, "instrument: write a preset (instrument flute)"),
                    TargetKind.FontSize => FontSizeAt(tree, t.Node.Span.Start) is { } size
                        ? FontSizeEdit(size.Word, size.Operand, dir, semitone)
                        : (null, "size: write its number first (lyrics size 2.2)"),
                    TargetKind.Articulation => ArticulationEdit(text, t.Node, dir),
                    TargetKind.Placement => PlacementEdit(text, t.Node, dir),
                    TargetKind.Time => TimeEdit((TimeSignatureSyntax)t.Node, dir, semitone),
                    _ => ValuePropertyEdit(text, tree, (PropertyAssignmentSyntax)t.Node, dir, semitone),
                };
                message ??= valueSaid;
                if (valueEdit is { } ve)
                {
                    edits.Add(ve);
                    // A span start's end is renamed with it (owner's request 2026-10-28: @8va's
                    // @!8va), so the pair keeps the one name SpanEndNameValidator asks for.
                    if (t.Kind == TargetKind.Articulation && RenamedEnd(text, t.Node, ve) is { } renamed)
                        edits.Add(new Edit(renamed.End.Span.Start, renamed.End.Span.End, renamed.Name));
                    // …and so is the end of a run of marks its opening steps (RunEndOf).
                    if (t.Kind == TargetKind.Articulation && RunEndOf(t.Node) is { } run && SpanNames.NameTokenOf(run) is { } runEnd)
                        edits.Add(new Edit(runEnd.Span.Start, runEnd.Span.End, ve.NewText));
                    // A span start nothing closes gets its end at the bar's last note; out of a
                    // trill span, its @!trillSpan goes (SpanEndEdit).
                    if (t.Kind == TargetKind.Articulation && SpanEndEdit(text, t.Node, ve) is { } spanEnd)
                        edits.Add(spanEnd);
                    // A hairpin's @!cresc turns with it (owner's request 2026-10-28).
                    if (t.Kind == TargetKind.Dynamic && t.Node is DynamicSyntax hairpin
                        && SyntaxFacts.IsDynamicSpannerName(hairpin.DynamicToken.Text)
                        && SpanNames.HairpinEndOf(hairpin) is { } hairpinEnd && hairpinEnd.Text == hairpin.DynamicToken.Text)
                        edits.Add(new Edit(hairpinEnd.Span.Start, hairpinEnd.Span.End, ve.NewText));
                }
                stepped.Add(t);
                continue;
            }
            if (semitone && t.Kind == TargetKind.Chord)
            {
                // A chord as a whole inverts (owner's decision 2026-10-16): its lowest member an
                // octave up, or its highest down — made with the letters below.
                inverted.Add(t.Node);
                stepped.Add(t);
                continue;
            }
            if (semitone && t.Kind != TargetKind.Voicing)
            {
                // The letters move; their edits are made together below, since in relative
                // octaves each one's octave depends on the ones before it.
                var moved = SemitonePitches(t);
                if (moved.Count == 0)
                    message ??= SemitoneRefusal;
                stepped.Add(t);
                foreach (var p in moved)
                    if (!bySemitone.Any(q => q.SourceStart == p.SourceStart))
                        bySemitone.Add(p);
                continue;
            }
            // A voicing hears where the caret is: on one of several shapes, that one steps.
            int? caret = selections.Where(s => s.Start == s.End && t.Node.SourceStart <= s.Start
                    && s.Start <= t.Node.SourceStart + t.Node.Width)
                .Select(s => (int?)s.Start).FirstOrDefault();
            // The octave pair with the caret ON a shape word of an @chord or a diagram(…) / chord(…)
            // item steps that shape, through the stretch-inclusive order; anywhere else on the chord
            // it walks the key's seventh chords (owner's decision 2026-11-30).
            bool onShape = !semitone && t.Kind == TargetKind.Voicing && t.Node is not ChordEntrySyntax
                && CaretOnShape(t.Node, caret);
            if (!semitone && t.Kind == TargetKind.Voicing && t.Node is ChordEntrySyntax rowEntry)
            {
                // The octave pair on a chords-row entry walks the key's seventh chords (owner's
                // request 2026-10-31: Cmaj7 → Dm7 → Em7 … in C major); the semitone pair keeps
                // stepping the entry's shape (NoteStepper.ChordRow.cs).
                var (chordEdit, chordSaid) = DiatonicChordEdit(rowEntry, dir);
                message ??= chordSaid;
                if (chordEdit is { } rowEdit)
                    edits.Add(rowEdit);
                stepped.Add(t);
                continue;
            }
            if (!semitone && !onShape && t.Kind == TargetKind.Voicing && t.Node is MusicMarkSyntax { Name: "chord" } chordMark
                && ChordAnnotation.Of(chordMark) is { Symbol: { } markSymbol, FromShapeItem: false })
            {
                // The same on a named @chord in a part (owner's request 2026-11-03).
                var (markEdit, markSaid) = DiatonicChordEdit(chordMark, markSymbol, dir);
                message ??= markSaid;
                if (markEdit is { } written)
                    edits.Add(written);
                stepped.Add(t);
                continue;
            }
            if (!semitone && !onShape && t.Kind == TargetKind.Voicing
                && (t.Node is ChordSyntax { IsShapeChord: true } nameless && Music.ShapeChords.Words(nameless).Symbol == null
                    || t.Node is MusicMarkSyntax { Name: "chord" } shapeOnly && ChordAnnotation.Of(shapeOnly) is { NamesFromDiagram: true }))
            {
                // A shape with no name has no chord to walk from, and the octave pair off its shape
                // would be the walk: it moves nothing (owner's decisions 2026-11-03). On the shape
                // either pair steps it (2026-11-30).
                message ??= "this shape has no chord name to walk the key's seventh chords from - Ctrl+Shift+Up / Down step its shape, and PageUp / PageDown with the caret on the shape.";
                stepped.Add(t);
                continue;
            }
            if (!semitone && !onShape && t.Kind == TargetKind.Voicing && t.Node is ChordSyntax { IsShapeChord: true } shapeItem
                && Music.ShapeChords.Words(shapeItem) is { Symbol: { } itemSymbol })
            {
                // And on a named diagram(…) or chord(…) item (owner's request 2026-11-03).
                var (itemEdit, itemSaid) = DiatonicChordEdit(shapeItem, itemSymbol, dir);
                message ??= itemSaid;
                if (itemEdit is { } itemWritten)
                    edits.Add(itemWritten);
                stepped.Add(t);
                continue;
            }
            var (edit, said, handled) = t.Kind == TargetKind.Voicing
                // A chord's shapes are a LIST, the usual low shape at its top: Down walks down it, up the
                // neck; Up comes back, and off its top takes the shape away (owner's decision 2026-11-11 —
                // until then Up went on and Down came back). The two shape steps take the key reversed.
                // The semitone pair walks the normal shapes, the octave pair the stretch shapes too
                // (owner's decision 2026-11-30, over 2026-09-28's setting).
                ? VoicingEdit(t.Node, -dir, includeStretch: !semitone, caret)
                : (MarkEdit(text, MarksStart(t), dir), null, true);
            if (!handled)
                continue;
            stepped.Add(t);
            message ??= said;
            if (edit is { } e)
                edits.Add(e);
        }
        if (stepped.Count == 0)
            return new StepResult(true, [], null, [], 0);
        if (bySemitone.Count > 0 || inverted.Count > 0)
        {
            edits.Sort((a, b) => a.Start.CompareTo(b.Start));
            (edits, string? letterSaid) = SemitoneEdits(text, tree, edits, bySemitone, inverted, dir, expand);
            message ??= letterSaid;
        }

        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        string newText = Apply(text, edits);

        // The audition: each stepped thing, found again in the stepped text (an edit moves
        // only what stands after it), sounded as the compiler now reads it.
        var pitches = new SortedSet<int>();
        int timbre = -1;
        int program = NoProgram;
        bool strum = false, apart = false;
        // A strum keeps its voice's own order — string after string — not the pitches sorted:
        // a re-entrant ukulele strikes its high 4th string first (owner's report 2026-10-24).
        ImmutableArray<int> strummed = [];
        try
        {
            var newTree = SyntaxTree.Parse(newText);
            var sounding = expand?.Invoke(newText) ?? newTree;
            foreach (var t in stepped)
            {
                if (IsSilent(t.Kind))
                    continue;
                int at = MapThrough(edits, t.Key);
                if (FindTarget(newTree, t.Kind, at) is not { } moved)
                    continue;
                var voice = Sound(moved, sounding);
                foreach (int pitch in voice.Pitches)
                    pitches.Add(pitch);
                if (timbre < 0 && voice.Pitches.Length > 0)
                {
                    (timbre, program, strum, apart) = (voice.Timbre, voice.Program, voice.Strum, voice.Apart);
                    if (strum)
                        strummed = voice.Pitches;
                }
            }
        }
        catch (Exception)
        {
            // A text the stepped mark breaks still steps; it only stays silent.
        }

        return new StepResult(false, [.. edits], message,
            strum ? [.. strummed.Take(MaxAuditionPitches)] : [.. pitches.Take(MaxAuditionPitches)],
            Math.Max(timbre, 0), program, convert, strum, strum && apart, Sound: sound);
    }

    // ------------------------------------------------------------------ the audition

    /// <summary>
    /// What the caret at <paramref name="offset"/> is on and the pitches it sounds, or null
    /// when it is on nothing that sounds (a rest, a barline, an <c>@chord</c> with no
    /// diagram). <paramref name="sounding"/> is the tree the piece plays from (the
    /// <c>using</c>-expanded one); null means <paramref name="tree"/>. An <c>@chord</c> with no
    /// shape written sounds the drawn default (the compiler's pick, which prefers a shape without
    /// a stretch).
    /// </summary>
    public static Audition? AuditionAt(string text, SyntaxTree tree, int offset, SyntaxTree? sounding = null)
    {
        var found = TargetAt(text, tree, offset);
        // A drum note sounds its drum on the kit's channel (owner's request 2026-10-30: a note
        // selected on a percussion staff was silent — the caret found only pitched notes). Its
        // marks stay theirs, as a pitched note's do.
        if (found is null or { Kind: TargetKind.Barline or TargetKind.Chord or TargetKind.Member or TargetKind.Note }
            && DrumNoteAt(tree, offset) is { } drum)
        {
            var hit = DrumVoice(drum, sounding ?? tree);
            if (hit.Pitches.IsEmpty)
                return null;
            var (drumPart, drumSound) = PartSound(drum, drum.SourceStart, sounding ?? tree);
            return new Audition(new Target(TargetKind.Drum, drum), hit.Pitches, hit.Timbre, hit.Program, Part: drumPart, Sound: drumSound);
        }
        // A part's `sound "PLUGIN/SOUND"` sounds that sound where Suonatore can (owner's request 2026-12-02: the caret on it
        // sounds what it is set to) — Part and Sound say which, and no pitches: where Suonatore cannot, nothing sounds (the
        // owner, the same day: the part's midiInstrument in its place was unnatural).
        if (found is { Kind: TargetKind.Sound } onSound)
            return SoundAudition(onSound);
        if (found is not { } target || IsSilent(target.Kind))
            return null;
        // A chords-row entry sounds when STEPPED, not when the caret lands on it: the caret
        // audition stays what it was before row entries became steppable (Lily#'s choice,
        // 2026-09-28 — a caret crossing a chord row would otherwise strike every chord).
        if (target.Node is ChordEntrySyntax)
            return null;
        if (target.Kind == TargetKind.Voicing
            && SoundedShape(target.Node) is null)
            return null;
        // A member of `<…>` sounds its whole chord (owner's decision 2026-10-10), and the
        // audition's KEY is the chord's, so the caret crossing the members strikes it once.
        if (ChordOfMember(target) is { } chord)
            target = new Target(TargetKind.Chord, chord);
        var voice = Sound(target, sounding ?? tree);
        if (voice.Pitches.IsEmpty)
            return null;
        var (part, sound) = target.Kind is TargetKind.Note or TargetKind.Member or TargetKind.Chord or TargetKind.Voicing
            ? PartSound(target.Node, target.Key, sounding ?? tree) : (null, null);
        return new Audition(target, voice.Pitches, voice.Timbre, voice.Program, voice.Strum, voice.Apart, part, sound);
    }

    /// <summary>A part header's <c>sound</c>: its part and value — no pitches, the sound being Suonatore's to sound.</summary>
    private static Audition? SoundAudition(Target target)
    {
        PartDeclarationSyntax? decl = null;
        for (var n = target.Node.Parent; n != null && decl == null; n = n.Parent)
            decl = n as PartDeclarationSyntax;
        if (decl is null || Semantics.PartHeaderDefaults.SoundOf(decl) is not { } sound)
            return null;
        return new Audition(target, [], 0, NoProgram, Part: decl.Name.Text, Sound: sound);
    }

    /// <summary>The part whose note is at <paramref name="key"/> — the export's, so a phrase a part calls is that
    /// part's; else the part whose music holds <paramref name="node"/> — and that part's <c>sound</c>.</summary>
    private static (string? Part, string? Sound) PartSound(SyntaxNode node, int key, SyntaxTree sounding)
    {
        string? part = SoundIndex.Of(sounding).PartOfNote(key) ?? PartOf(node);
        if (part is null)
            return (null, null);
        var decl = sounding.GetNodes<PartDeclarationSyntax>().FirstOrDefault(d => d.Name.Text == part);
        return (part, decl is null ? null : Semantics.PartHeaderDefaults.SoundOf(decl));
    }

    /// <summary>The drum note the caret is on — from its name's first character to the end of its
    /// length — or null.</summary>
    private static DrumNoteSyntax? DrumNoteAt(SyntaxTree tree, int offset)
    {
        foreach (var drum in tree.GetNodes<DrumNoteSyntax>())
        {
            int end = drum.NameToken.SourceStart + drum.NameToken.Text.Length;
            if (drum.Duration is { } length)
                end = Math.Max(end, length.Span.Start + length.Span.Length);
            if (drum.SourceStart <= offset && offset <= end)
                return drum;
        }
        return null;
    }

    /// <summary>The General MIDI timbre the preview strikes the drum channel for.</summary>
    private const int DrumTimbre = 9;

    /// <summary>What a drum note sounds — the kit's key the export plays it on (a drummap's
    /// included), else the drum's own; with the other drums of its <c>&lt;…&gt;</c>, struck
    /// together.</summary>
    private static Voice DrumVoice(DrumNoteSyntax drum, SyntaxTree sounding)
    {
        var index = SoundIndex.Of(sounding);
        var drums = drum.Parent is ChordSyntax chord ? chord.ChildNodes().OfType<DrumNoteSyntax>().ToList() : [drum];
        var keys = new SortedSet<int>();
        foreach (var d in drums)
            if (index.Drums.TryGetValue(d.SourceStart, out var played))
                keys.UnionWith(played);
            else if (DrumNameRegistry.TryGet(d.DrumName, out var info))
                keys.Add(info.GmKey);
        return new Voice([.. keys.Take(MaxAuditionPitches)], DrumTimbre, NoProgram);
    }

    /// <summary>The <c>&lt;…&gt;</c> a member target belongs to — what it SOUNDS as (owner's
    /// decision 2026-10-10: the chord is one sound; a member of an arpeggio keeps its own
    /// position, as it plays). Null for every other target.</summary>
    private static ChordSyntax? ChordOfMember(Target target)
        => target.Kind == TargetKind.Member && target.Node.Parent is ChordSyntax chord ? chord : null;

    // ------------------------------------------------------------------ what the caret is on

    /// <summary>
    /// The written thing the caret at <paramref name="offset"/> is on, or null. A caret
    /// touching a thing's first or last character counts (<c>c'4|</c> is on the note), and
    /// the more specific thing wins: an <c>@chord</c> over the note it is written on, a
    /// member over its chord.
    /// </summary>
    public static Target? TargetAt(string text, SyntaxTree tree, int offset)
    {
        if (TempoAt(tree, offset) is { } tempo)
            return new Target(TargetKind.Tempo, tempo);
        if (KeyAt(tree, offset) is { } key)
            return new Target(TargetKind.Key, key);
        if (ClefAt(tree, offset) is { } clef)
            return new Target(TargetKind.Clef, clef);
        if (TimeAt(tree, offset) is { } time)
            return new Target(TargetKind.Time, time);
        if (InstrumentAt(tree, offset) is { } instrument)
            return new Target(TargetKind.Instrument, instrument);
        if (SoundAt(tree, offset) is { } sound)
            return new Target(TargetKind.Sound, sound);
        if (TuningAt(tree, offset) is { } tuning)
            return new Target(TargetKind.Tuning, tuning);
        if (ValuePropertyAt(tree, offset) is { } property)
            return new Target(TargetKind.HeaderValue, property);
        if (OctaveModeAt(tree, offset) is { } octaveMode)
            return new Target(TargetKind.OctaveMode, octaveMode);
        if (FontSizeAt(tree, offset) is { } fontSize)
            return new Target(TargetKind.FontSize, fontSize.Word);
        if (FontEntryAt(tree, offset) is { } fontEntry)
            return new Target(TargetKind.Font, fontEntry);
        if (PercentAt(tree, offset) is { } percent)
            return new Target(TargetKind.Percent, percent);
        if (StaffGroupAt(tree, offset) is { } staffGroup)
            return new Target(TargetKind.StaffGroup, staffGroup);
        if (StaffOrTabAt(tree, offset) is { } staffOrTab)
            return new Target(TargetKind.StaffOrTab, staffOrTab);
        if (StaffLinesAt(tree, offset) is { } staffLines)
            return new Target(TargetKind.StaffLines, staffLines);
        if (StaffSelectorAt(tree, offset) is { } selector)
            return new Target(TargetKind.StaffSelector, selector.OnValue && selector.Value != null ? selector.Value : selector.Word);
        if (MusicNumberAt(tree, offset) is { } musicNumber)
            return new Target(musicNumber.Kind, musicNumber.Node);
        if (SingValueAt(tree, offset) is { } singValue)
            return new Target(TargetKind.SingValue, singValue);
        if (NameReferenceAt(tree, offset) is { } nameReference)
            return new Target(nameReference.Kind, nameReference.Name);
        if (BarNumberEveryAt(tree, offset) is { } every)
            return new Target(TargetKind.BarNumberEvery, every);
        if (LayoutNumberAt(tree, offset) is { } layoutNumber)
            return new Target(TargetKind.LayoutNumber, layoutNumber.Number);
        if (PaperSizeAt(tree, offset) is { } pageSize)
            return new Target(TargetKind.PaperSize, pageSize.First);
        if (InstrumentPresetAt(tree, offset) is { } preset)
            return new Target(TargetKind.InstrumentPreset, preset.Property);
        if (KeywordValueAt(tree, offset) is { } keywordValue)
            return new Target(TargetKind.KeywordValue, keywordValue.Value);
        if (MusicKeywordAt(tree, offset) is { } musicKeyword)
            return new Target(TargetKind.MusicKeyword, musicKeyword);
        if (NavigationMarkAt(text, tree, offset) is { } navigationMark)
            return new Target(TargetKind.NavigationMark, navigationMark);
        if (ScorePartNameAt(tree, offset) is { } scorePart)
            return new Target(TargetKind.ScorePart, scorePart);
        // A mark with nothing of its own to step — a dynamic on no ladder (@sfz), an articulation
        // in no group (@tap), a bare @chord on a <…> chord — steps the note, member or chord it is
        // written on instead (owner's request 2026-10-17: on the word of "<c e g>@chord" the keys
        // invert the chord, as from its '>'). A mark that steps keeps the keys even where it
        // stays (@cresc Up, @upBow Up).
        if (DynamicAt(tree, offset) is { } dynamic)
            return DynamicSteps(dynamic.DynamicToken.Text)
                ? new Target(TargetKind.Dynamic, dynamic)
                : CarrierOf(dynamic) ?? new Target(TargetKind.Dynamic, dynamic);
        if (ArticulationAt(tree, offset) is { } articulation)
            return GroupOf(articulation.NameToken.Text) != null || IsBareBow(articulation)
                ? new Target(TargetKind.Articulation, articulation)
                : CarrierOf(articulation) ?? new Target(TargetKind.Articulation, articulation);
        // A mark with an argument whose spelling or argument steps (`@ottava(bassa)`,
        // `@notehead(x)`): its own step, as an articulation's.
        if (SteppingMarkAt(text, tree, offset) is { } steppingMark)
            return new Target(TargetKind.Articulation, steppingMark);
        // An @! end steps the start it closes, and is renamed with it (owner's request
        // 2026-10-28: "@!accel も ctrl+shift+down で動くように").
        // ⚠️ Not a phrasing slur's end (owner's request 2026-11-13: "@!phrasingSlur の上で
        // ctrl+shift+up を押した場合には、直前の音符の音高が変わるように"): its start steps a LINE
        // word (@phrasingSlur(dashed)) that the end does not carry, so from the end the keys
        // would change something written bars away and nothing here. It steps the note it is
        // written on, as a mark with nothing of its own does.
        foreach (var end in tree.GetNodes<MusicMarkSyntax>())
            if (end.IsSpanEnd && end.Name == Semantics.AnnotationValues.PhrasingSlurName
                && end.Span.Start < offset && offset <= end.Span.End)
                return CarrierOf(end);
        foreach (var end in tree.GetNodes<MusicMarkSyntax>())
            if (end.IsSpanEnd && end.Span.Start < offset && offset <= end.Span.End
                && SpanNames.OpenerOf(end) is { } opener)
                return opener is DynamicSyntax hairpin
                    ? (DynamicSteps(hairpin.DynamicToken.Text) ? new Target(TargetKind.Dynamic, hairpin) : null)
                    : MarkSteps(text, opener) ? new Target(TargetKind.Articulation, opener) : null;
        // An @chord: strictly after its '@' — a caret just before the '@' is also just after
        // the note's duration, and belongs to the note.
        // A bare one on a diagram(…) item names the item's words (ChordAnnotation.Of), so it
        // steps the item's shape; one with no shape site (a bare @chord on <…>) is its chord's.
        foreach (var mark in tree.GetNodes<MusicMarkSyntax>())
            if (mark.Name == "chord" && mark.Span.Start < offset && offset <= mark.Span.End)
                return ChordAnnotation.Of(mark) is { FromShapeItem: true }
                    ? new Target(TargetKind.Voicing, mark.Parent!)
                    : ShapeSiteOf(mark) is not (null, null)
                        ? new Target(TargetKind.Voicing, mark)
                        : CarrierOf(mark) ?? new Target(TargetKind.Voicing, mark);
        // An @diagram(SHAPE) on a single note or a rest: its shape steps through the shapes of
        // the chord it spells, as a symbol-less @chord(x32010) does (owner's decision 2026-10-31).
        // On a <…> chord it walks that chord's fingerings instead (DiagramFingeringStep).
        foreach (var mark in tree.GetNodes<MusicMarkSyntax>())
            if (mark.Name == "diagram" && !mark.Arguments.IsEmpty
                && mark.Parent is not ChordSyntax { IsShapeChord: false }
                && mark.Span.Start < offset && offset <= mark.Span.End
                && ShapeSiteOf(mark) is not (null, null))
                return new Target(TargetKind.Voicing, mark);
        // A diagram(…) item (owner's decision 2026-09-28): from its word 'chord' to its ')' —
        // the step rewrites its shape as an @chord's, on the part's tuning (StepTuning).
        foreach (var item in tree.GetNodes<ChordSyntax>())
            if (item.IsShapeChord && item.SourceStart <= offset && offset <= ShapeItemHeadEnd(item))
                return new Target(TargetKind.Voicing, item);
        // A chords-row entry: from its symbol's first character to its ')' (or its symbol's end).
        foreach (var entry in tree.GetNodes<ChordEntrySyntax>())
            if (entry.SourceStart <= offset && offset <= EntryEnd(entry))
                return new Target(TargetKind.Voicing, entry);

        Target? note = null;
        foreach (var pitch in PitchLikeNodes(tree))
        {
            int start = pitch.SourceStart;
            if (offset < start)
                continue;
            if (pitch.Parent is NoteSyntax n)
            {
                if (offset <= NoteHeadEnd(text, n))
                    note ??= new Target(TargetKind.Note, n);
            }
            else if (offset <= MarksEnd(text, NameEnd(pitch)))
            {
                return new Target(TargetKind.Member, pitch);
            }
        }
        if (note != null)
            return note;

        foreach (var node in tree.GetNodes<SyntaxNode>())
        {
            if (node is not (ChordSyntax or ArpeggioSyntax) || offset < node.SourceStart)
                continue;
            if (CloseBracket(node) is { } close && offset <= ChordHeadEnd(text, node, close))
                return new Target(TargetKind.Chord, node);
        }
        // A bar line, last: a caret touching a note and a bar line (`c4|d4`) is the note's.
        if (BarlineAt(tree, offset) is { } bar)
            return new Target(TargetKind.Barline, bar);
        return null;
    }

    /// <summary>The note, chord member or chord an annotation is written on — what the keys step
    /// when the annotation itself has nothing to step — or null (a rest's, a slash note's, a
    /// <c>diagram(…)</c> item's).</summary>
    private static Target? CarrierOf(SyntaxNode annotation) => annotation.Parent switch
    {
        NoteSyntax note => new Target(TargetKind.Note, note),
        PitchSyntax { Parent: ChordSyntax or ArpeggioSyntax } member => new Target(TargetKind.Member, member),
        ChordSyntax { IsShapeChord: false } chord => new Target(TargetKind.Chord, chord),
        ArpeggioSyntax arpeggio => new Target(TargetKind.Chord, arpeggio),
        _ => null,
    };

    /// <summary>Just past a <c>diagram(…)</c> item's <c>)</c> (or its last word, unclosed).</summary>
    private static int ShapeItemHeadEnd(ChordSyntax item)
    {
        int end = item.SourceStart + item.ShapeWordLength;
        for (int i = 0; i < item.SlotCount; i++)
            if (item.GetChild(i) is SyntaxTokenNode t && t.Text.Length > 0)
            {
                end = Math.Max(end, t.SourceStart + t.Text.Length);
                if (t.Kind == SyntaxKind.CloseParen)
                    break;
            }
            else if (item.GetChild(i) is not null and not SyntaxTokenNode)
                break;
        return end;
    }

    /// <summary>Just past a row entry's last token (its <c>)</c>, or its symbol).</summary>
    private static int EntryEnd(ChordEntrySyntax entry)
    {
        int end = entry.SourceStart;
        for (int i = 0; i < entry.SlotCount; i++)
            if (entry.GetChild(i) is SyntaxTokenNode t && t.Text.Length > 0)
                end = Math.Max(end, t.SourceStart + t.Text.Length);
        return end;
    }

    /// <summary>The written pitches a step moves: a note's pitch, a chord's or an arpeggio's
    /// pitch and degree members — never a pitch written as an argument (<c>transpose c d</c>)
    /// or in a <c>chords { }</c> block.</summary>
    private static IEnumerable<SyntaxNode> PitchLikeNodes(SyntaxTree tree)
    {
        foreach (var node in tree.GetNodes<SyntaxNode>())
            if (node is PitchSyntax or ScaleDegreeSyntax
                && node.Parent is NoteSyntax or ChordSyntax or ArpeggioSyntax)
                yield return node;
    }

    /// <summary>The end of a pitch's or a degree's name token (the letter and its
    /// accidental, or the degree number and its accidental).</summary>
    private static int NameEnd(SyntaxNode pitchLike) => pitchLike.GetChild(0)!.Span.End;

    /// <summary>Just past the <c>'</c>/<c>,</c> marks written at <paramref name="at"/>.</summary>
    private static int MarksEnd(string text, int at)
    {
        int e = at;
        while (e < text.Length && text[e] is '\'' or ',')
            e++;
        return e;
    }

    /// <summary>The end of a note's head: its pitch and marks, its duration and dots, its
    /// tremolo — not the articulations and annotations after them.</summary>
    private static int NoteHeadEnd(string text, NoteSyntax note)
    {
        int end = MarksEnd(text, NameEnd(note.Pitch));
        if (note.Duration is { } d)
            end = Math.Max(end, d.Span.End);
        if (note.Tremolo is { } t)
            end = Math.Max(end, t.Span.End);
        return end;
    }

    /// <summary>A chord's <c>&gt;</c> or an arpeggio's <c>&gt;&gt;</c>, or null when it
    /// never closed.</summary>
    private static SyntaxNode? CloseBracket(SyntaxNode chord)
    {
        var kind = chord is ArpeggioSyntax ? SyntaxKind.DoubleCloseAngle : SyntaxKind.CloseAngle;
        for (int i = 0; i < chord.SlotCount; i++)
            if (chord.GetChild(i) is SyntaxTokenNode token && token.Kind == kind)
                return token;
        return null;
    }

    /// <summary>The end of a chord's head: its closing bracket, the marks after it, its
    /// duration and its tremolo.</summary>
    private static int ChordHeadEnd(string text, SyntaxNode chord, SyntaxNode close)
    {
        int end = MarksEnd(text, close.Span.End);
        SyntaxNode? duration = chord is ChordSyntax c ? c.Duration : (chord as ArpeggioSyntax)?.TotalDuration;
        SyntaxNode? tremolo = (chord as ChordSyntax)?.Tremolo;
        if (duration != null)
            end = Math.Max(end, duration.Span.End);
        if (tremolo != null)
            end = Math.Max(end, tremolo.Span.End);
        return end;
    }

    /// <summary>Where a target's octave marks are (or would be) written.</summary>
    private static int MarksStart(Target t) => t.Kind switch
    {
        TargetKind.Note => NameEnd(((NoteSyntax)t.Node).Pitch),
        TargetKind.Member => NameEnd(t.Node),
        _ => CloseBracket(t.Node)!.Span.End,
    };

    /// <summary>Finds a target of <paramref name="kind"/> starting at <paramref name="at"/>
    /// in a re-parsed text.</summary>
    private static Target? FindTarget(SyntaxTree tree, TargetKind kind, int at)
    {
        foreach (var node in tree.GetNodes<SyntaxNode>())
        {
            if (node.SourceStart != at)
                continue;
            bool fits = kind switch
            {
                TargetKind.Note => node is NoteSyntax,
                TargetKind.Member => node is PitchSyntax or ScaleDegreeSyntax
                    && node.Parent is ChordSyntax or ArpeggioSyntax,
                TargetKind.Chord => node is ChordSyntax or ArpeggioSyntax,
                TargetKind.Instrument => node is PropertyAssignmentSyntax { NameToken.Text: "midiInstrument" },
                TargetKind.Sound => node is PropertyAssignmentSyntax { NameToken.Text: SoundProperty },
                TargetKind.Tuning => node is PropertyAssignmentSyntax { NameToken.Text: "tuning" },
                TargetKind.InstrumentPreset => node is PropertyAssignmentSyntax { NameToken.Text: "instrument" },
                _ => node is MusicMarkSyntax { Name: "chord" or "diagram" } or ChordEntrySyntax
                    or ChordSyntax { IsShapeChord: true },
            };
            if (fits)
                return new Target(kind, node);
        }
        return null;
    }

    // ------------------------------------------------------------------ the edits

    /// <summary>
    /// The octave-mark edit at <paramref name="at"/> (the first character after the name or
    /// the closing bracket): Up removes one <c>,</c> when there is one, else adds a
    /// <c>'</c> after the marks; Down mirrors it.
    /// </summary>
    internal static Edit MarkEdit(string text, int at, int dir)
    {
        int end = MarksEnd(text, at);
        char remove = dir > 0 ? ',' : '\'';
        for (int i = end - 1; i >= at; i--)
            if (text[i] == remove)
                return new Edit(i, i + 1, "");
        return new Edit(end, end, dir > 0 ? "'" : ",");
    }

    /// <summary>
    /// The shape edit of an <c>@chord</c> or a <c>chords</c> row entry (HANDOFF §2 K, owner's
    /// decisions 2026-09-28), a status-bar message, and whether it is steppable at all (a chord
    /// symbol — not a symbol-less shape, quoted text or the bare <c>@chord</c>). The step walks
    /// <see cref="ShapeOrder"/> on <see cref="StepTuning"/>, stepping the shape written for that
    /// tuning (the others in the group stay): with none written, Down writes the order's first —
    /// the default, so the diagram APPEARS (<c>G</c> → <c>G(320003)</c>) — and Up does
    /// nothing; from a written shape Down / Up write its neighbour — a shape with muted strings
    /// steps from the order's shape it mutes, and loses its <c>x</c> (the owner: mutes are put
    /// back once the shape is chosen); Up AT the default REMOVES the shape, and the diagram
    /// goes (a row's group left empty goes whole). A steppable one that cannot move answers no
    /// edit.
    /// <para>
    /// ★ IN A <c>chordDiagrams all</c> SCORE (the first rendering the chord,
    /// <see cref="DrawsEveryChord"/>) a name alone already draws the default, so the step
    /// counts from there (owner's decision 2026-09-28): Down from the name writes the shape AFTER
    /// the default; Up on the name alone does nothing, and Up at a WRITTEN default removes it
    /// like in any score (the page keeps showing it); the status bar says why.
    /// </para>
    /// </summary>
    /// <remarks>
    /// A written shape the order does not hold — a STRETCH shape while
    /// <paramref name="includeStretch"/> is off (the semitone pair; owner's decisions 2026-09-28
    /// and 2026-11-30), or a shape no rule
    /// allows — steps by where it would SORT (<see cref="Music.ChordVoicings.CompareInOrder"/>;
    /// a muted copy sorts as the stretch shape it mutes): Down to the first shape of the order
    /// after it, Up to the last before it, or back to the default.
    /// </remarks>
    private static (Edit? Edit, string? Message, bool Handled) VoicingEdit(SyntaxNode node, int dir,
        bool includeStretch, int? caret = null)
    {
        var (site, refusal) = ShapeSiteOf(node);
        if (site == null)
            return (null, refusal, refusal != null);
        if (site.Problems.Count > 0)
            return (null, site.Problems[0], true);

        var (word, note) = StepTuning(node);
        // The caret ON a shape steps that shape, on its own tuning (owner's request 2026-10-31):
        // in @chord(C x32010 0003) the caret on 0003 walks the ukulele's shapes, whichever
        // tuning the first score draws. Its tuning is the word before it, else the first of the
        // scores', the part's and the guitar with its string count; none — the old rule.
        int caretAt = caret is int c
            ? site.Words.FindIndex(w => w.Start <= c && c <= w.End && Music.ChordShapes.StartsShape(w.Text)) : -1;
        string? caretWord = caretAt < 0 ? null
            : caretAt > 0 && Tablature.Tunings.Names.Contains(site.Words[caretAt - 1].Text) ? site.Words[caretAt - 1].Text
            : TuningWordWithStrings(node, Music.ChordShapes.StringCount(site.Words[caretAt].Text));
        // A shape no tuning here has the strings of: the old rule (the first score's shape steps,
        // or is written), and the message says how to step that one (StepRequestTests).
        if (caretAt >= 0 && caretWord == null)
        {
            note += $" ('{site.Words[caretAt].Text}' is drawn by no score here - its tuning written "
                + "before it, as in ukulele 0003, steps it)";
            caretAt = -1;
        }
        bool otherTuning = caretWord != null && caretWord != word;
        if (otherTuning)
            (word, note) = (caretWord!, null);
        var tuningType = Tablature.Tunings.Parse(word);
        var tuning = Tablature.Tunings.GetTuning(tuningType);
        bool unnamed = site.Unnamed;
        if (unnamed)
        {
            // A diagram(…) item with no symbol (owner's request 2026-10-31): the chord is the one
            // the written shape sounds on this tuning, above the capo — the name a bare @chord
            // would print — and the step walks that chord's order, writing shapes only.
            var (sounded, shape) = SoundedChord(site, tuning, CapoOf(node));
            if (shape == null)
                return (null, $"no {word} shape written to step{note}.", true);
            if (sounded == null)
                return (null, $"'{shape}' names no chord on {word} - write its symbol to step it{note}.", true);
            site = site with { Symbol = sounded.DisplayName(ChordSpelling.Canonical), Chord = sounded };
        }
        var chord = site.Chord!;
        var (_, order) = ShapeOrder(node, chord, includeStretch, word);
        // Under a capo the shapes are the PRESSED chord's (ChordStructure.Pressed), as the order is.
        var pressedChord = chord.Pressed(CapoOf(node), 0);
        // With shapes for more than one tuning written, the message names the one stepped.
        string symbol = site.Words.Count(w => Music.ChordShapes.StartsShape(w.Text)) > 1
            ? $"{site.Symbol} ({word})" : site.Symbol;
        if (order.Count == 0)
            return (null, $"{symbol}: no shape to step through on {word}{note}.", true);

        // The shape written for the step's tuning, if any: its word, and its tuning word's — the
        // one under the caret first.
        int shapeAt = -1, namedAt = -1;
        if (caretAt >= 0)
            (namedAt, shapeAt) = (caretAt > 0 && Tablature.Tunings.Names.Contains(site.Words[caretAt - 1].Text)
                ? caretAt - 1 : -1, caretAt);
        for (int i = 0; i + 1 < site.Words.Count && shapeAt < 0; i++)
            if (site.Words[i].Text is var t && Tablature.Tunings.Names.Contains(t)
                && Tablature.Tunings.Parse(t) == tuningType
                && Music.ChordShapes.StringCount(site.Words[i + 1].Text) == tuning.Length)
                (namedAt, shapeAt) = (i, i + 1);
        // Counted in strings, not characters: a dash-separated shape (8-x-x-8-8-11) is six.
        for (int i = 0; i < site.Words.Count && shapeAt < 0; i++)
            if (Music.ChordShapes.StartsShape(site.Words[i].Text)
                && (i == 0 || !Tablature.Tunings.Names.Contains(site.Words[i - 1].Text))
                && Music.ChordShapes.StringCount(site.Words[i].Text) == tuning.Length)
                shapeAt = i;

        // In a `chordDiagrams all` score (the first rendering this chord) a name alone already
        // DRAWS the default (Music.ChordShapes.Drawn), so the default is where an unwritten name
        // stands — Lily#'s reading of the owner's decision 2026-09-28: Down from the name writes the
        // shape AFTER the default (writing the default itself would change nothing on the page);
        // Up at a written default removes it (below), the name alone drawing it all the same.
        // The same where the score's layout TABLE lists the chord (2026-09-29): the name alone
        // draws the table's shape, and the step counts from it.
        // A symbol-less shape has no name to stand alone: its shape is all there is.
        // Neither has a shape stepped on another tuning than the first score's: what a name draws
        // alone is that score's.
        var nameAlone = unnamed || otherTuning ? null : ShapeOfNameAlone(node, chord);
        bool drawsAll = nameAlone != null && DrawsEveryChord(node);
        string shows = drawsAll ? "this score draws every chord, so it shows the default"
            : "the file's chordShapes table lists it, so it shows";
        int defaultAt = nameAlone != null ? PlaceInOrder(nameAlone.Frets, order) : -1;

        if (shapeAt < 0)
        {
            if (defaultAt >= 0)
            {
                string shown = Music.ChordVoicings.Spell(order[defaultAt]);
                if (dir < 0)
                    return (null, $"{symbol}: no shape written - {shows} "
                        + $"({word}: {shown}); Up does nothing, Down writes the next shape{note}", true);
                if (defaultAt + 1 >= order.Count)
                    return (null, $"{symbol}: the shape shown ({word}: {shown}) is the last - this score "
                        + $"already draws it{note}", true);
                return (Insert(site, Music.ChordVoicings.Spell(order[defaultAt + 1])),
                    ShapeMessage(symbol, defaultAt + 1, order) + note, true);
            }
            // No shape for this tuning: Down writes the drawn default, so the diagram appears;
            // Up has nothing to take away.
            if (dir < 0)
                return (null, $"{symbol}: no shape written, no diagram - Down adds one ({word}: "
                    + $"{Music.ChordVoicings.Spell(order[0])}){note}", true);
            return (Insert(site, Music.ChordVoicings.Spell(order[0])), ShapeMessage(symbol, 0, order) + note, true);
        }

        var written = site.Words[shapeAt];
        var frets = Music.ChordShapes.Frets(written.Text);
        int at = PlaceInOrder(frets, order), next;
        if (at < 0)
        {
            next = NextBySortKey(SortKeyOf(frets, tuning, pressedChord), order, dir);
            if (next < 0)
                return (null, $"{symbol}: '{written.Text}' sorts after the last of the {order.Count} shapes{note}.", true);
        }
        else if (dir < 0 && at == defaultAt)
        {
            // Up at the default of an `all` score REMOVES the written shape, as in any score
            // (owner, 2026-09-28: "@chord(Cm7 x35343) + Up should give @chord(Cm7)"). The page
            // does not change — the name alone draws the same default — but the source loses a
            // shape that says nothing, which is what Up at the default means everywhere else.
            return (Remove(site, namedAt >= 0 ? namedAt : shapeAt, shapeAt),
                $"{symbol}: shape removed - {(drawsAll
                    ? "this score draws every chord, so the name alone still shows the default"
                    : "the file's chordShapes table lists it, so the name alone still shows it")} "
                + $"({Music.ChordVoicings.Spell(order[at])}){note}", true);
        }
        else if (dir < 0 && at == 0 && unnamed)
        {
            // A shape with no symbol is all its words say, so it stays.
            return (null, ShapeMessage(symbol, 0, order) + " - the first; a shape with no symbol keeps its shape" + note, true);
        }
        else if (dir < 0 && at == 0)
        {
            // Up at the default: the shape goes. An @chord's or a chord(…) item's diagram goes
            // with it (chord(F 133211) → chord(F), the name alone — F A C close; owner's request
            // 2026-10-31); a diagram(…) item's name alone still draws and plays the usual shape
            // (diagram(Cmaj7 x32000) → diagram(Cmaj7); owner's request the same day — it used to
            // stop at the default, the shape being what the item showed).
            string first = Music.ChordVoicings.Spell(order[0]);
            return (Remove(site, namedAt >= 0 ? namedAt : shapeAt, shapeAt), site.IsItem && !site.ShowsName
                ? $"{symbol}: shape removed - diagram({symbol}) still draws and plays the usual shape ({first}){note}"
                : $"{symbol}: shape removed, no diagram (Down adds {first}){note}", true);
        }
        else
        {
            next = at + dir;
            if (next >= order.Count)
                return (null, ShapeMessage(symbol, at, order) + note, true);
        }
        return (new Edit(written.Start, written.End, Music.ChordVoicings.Spell(order[next])),
            ShapeMessage(symbol, next, order) + note, true);
    }

    /// <summary>
    /// Where a step rewrites a chord's shapes: an <c>@chord(…)</c> with a symbol, or a
    /// <c>chords</c> row entry (<c>G</c>, <c>G(320003)</c>, <c>F(133211 2010)</c>) — the symbol,
    /// its chord, the words after it with their spans, the first problem of those words, where
    /// the symbol ends and, for a row entry, its parenthesised group.
    /// </summary>
    /// <remarks>A <c>diagram(…)</c> item with NO symbol — <c>diagram(x32010)</c> (owner's
    /// request 2026-10-31) — has a null <see cref="Chord"/> and every word in
    /// <see cref="Words"/>: <see cref="VoicingEdit"/> names it from the notes the shape sounds
    /// on the step's tuning, and steps through that chord's order with no symbol written.</remarks>
    private sealed record ShapeSite(string Symbol, Music.ChordStructure? Chord,
        List<(string Text, int Start, int End)> Words, List<string> Problems, int SymbolEnd,
        (int Open, int OpenEnd, int Close)? Group, bool IsRow, bool IsItem = false, bool ShowsName = false)
    {
        public bool Unnamed => Chord is null;
    }

    /// <summary>The chord a <c>diagram(…)</c> item with no symbol sounds — <c>diagram(x32010)</c> is
    /// C — on the tuning its step uses, above the capo: what the step walks, the hover names and
    /// the "write its name" quick fix writes (owner's request 2026-10-31). Null for an item with a
    /// symbol, or a shape whose notes name no chord.</summary>
    public static Music.ChordStructure? UnnamedShapeChord(ChordSyntax item)
    {
        if (ShapeSiteOf(item).Site is not { Unnamed: true } site)
            return null;
        var tuning = Tablature.Tunings.GetTuning(Tablature.Tunings.Parse(StepTuning(item).Item1));
        return SoundedChord(site, tuning, CapoOf(item)).Chord;
    }

    /// <summary>The chord the shape a symbol-less site writes for <paramref name="tuning"/> sounds
    /// above <paramref name="capo"/> (the name a bare <c>@chord</c> prints), and that shape; both
    /// null when no shape is written for the tuning.</summary>
    private static (Music.ChordStructure? Chord, string? Shape) SoundedChord(ShapeSite site,
        IReadOnlyList<int> tuning, int capo)
    {
        var shape = site.Words.FirstOrDefault(w => Music.ChordShapes.StartsShape(w.Text)
            && Music.ChordShapes.StringCount(w.Text) == tuning.Count).Text;
        return shape == null ? (null, null)
            : (ChordAnnotation.NameFromFrets(Music.ChordShapes.Frets(shape), [.. tuning.Select(p => p + capo)], 0), shape);
    }

    /// <summary>Whether <paramref name="caret"/> is on a shape word of the chord at
    /// <paramref name="node"/> — the word <see cref="VoicingEdit"/> would step.</summary>
    private static bool CaretOnShape(SyntaxNode node, int? caret)
        => caret is int c && ShapeSiteOf(node).Site is { } site
            && site.Words.Any(w => w.Start <= c && c <= w.End && Music.ChordShapes.StartsShape(w.Text));

    /// <summary>The site a step at <paramref name="node"/> rewrites, or null with the refusal
    /// to show (null refusal: not steppable at all — the key's own command runs).</summary>
    private static (ShapeSite? Site, string? Refusal) ShapeSiteOf(SyntaxNode node)
    {
        // A diagram(…) item: its words are an @chord's (Music.ShapeChords.Words).
        if (node is ChordSyntax { IsShapeChord: true } item)
        {
            var itemWords = Music.ShapeChords.Words(item);
            var itemSpans = item.ShapeWordSpans;
            var itemArgs = item.ShapeArguments;
            if (itemSpans.Count != itemArgs.Length || itemSpans.Count == 0)
                return (null, null);
            bool itemNamed = itemWords is { Symbol: not null, Structure: not null };
            if (!itemNamed && itemWords.Symbol != null)
                return (null, null);
            var itemList = new List<(string, int, int)>();
            for (int i = itemNamed ? 1 : 0; i < itemSpans.Count; i++)
                itemList.Add((itemArgs[i].Text, itemSpans[i].Start, itemSpans[i].End));
            return (new ShapeSite(itemWords.Symbol ?? "", itemWords.Structure, itemList,
                [.. itemWords.Problems.Select(p => p.Message)],
                itemNamed ? itemSpans[0].End : itemSpans[0].Start, null, IsRow: false, IsItem: true, ShowsName: item.ShowsName), null);
        }
        if (node is MusicMarkSyntax mark)
        {
            var spans = ChordAnnotation.WordSpans(mark);
            if (spans.Count != mark.Arguments.Length || spans.Count == 0)
                return (null, null);
            // A symbol-less @chord(x32010) steps its shape through the shapes of the chord it
            // spells, the shape alone rewritten — as a symbol-less diagram(…) item does (owner's
            // request 2026-10-31, over 2026-10-17's "step the note it is on").
            if (ChordAnnotation.Of(mark) is { Symbol: null, QuotedText: null, Shapes.IsEmpty: false } shapeOnly)
            {
                var shapeList = new List<(string, int, int)>();
                for (int i = 0; i < spans.Count; i++)
                    shapeList.Add((mark.Arguments[i].Text, spans[i].Start, spans[i].End));
                return (new ShapeSite("", null, shapeList, [.. shapeOnly.Problems.Select(p => p.Message)],
                    spans[0].Start, null, IsRow: false), null);
            }
            // An @diagram(SHAPE): a shape with no symbol, as above.
            if (mark.Name == "diagram")
            {
                var diagramShapes = new List<(string, int, int)>();
                for (int i = 0; i < spans.Count; i++)
                    if (Music.ChordShapes.StartsShape(mark.Arguments[i].Text))
                        diagramShapes.Add((mark.Arguments[i].Text, spans[i].Start, spans[i].End));
                return diagramShapes.Count == 0 ? (null, null)
                    : (new ShapeSite("", null, diagramShapes, [], spans[0].Start, null, IsRow: false), null);
            }
            if (ChordAnnotation.Of(mark) is not { Symbol: { } symbol, Structure: { } chord } words)
                return (null, null);
            var list = new List<(string, int, int)>();
            for (int i = 1; i < spans.Count; i++)
                list.Add((mark.Arguments[i].Text, spans[i].Start, spans[i].End));
            return (new ShapeSite(symbol, chord, list, [.. words.Problems.Select(p => p.Message)],
                spans[0].End, null, IsRow: false), null);
        }
        if (node is not ChordEntrySyntax entry)
            return (null, null);
        string sym = entry.SymbolText;
        if (!Music.ChordStructure.TryParseChordEntry(sym, out var parsed))
            return (null, $"{sym}: the step writes shapes for a chord name, not a degree - its chord "
                + "depends on the key.");
        // The shapes' group — the second when the first is the symbol's alteration list
        // (C7(b9)(x32310)); the symbol ends where that list ends.
        int symbolEnd = entry.SourceStart;
        SyntaxTokenNode? open = entry.ShapesOpenParen, close = entry.ShapesCloseParen;
        for (int i = 0; i < entry.SlotCount; i++)
        {
            if (entry.GetChild(i) is not SyntaxTokenNode tk)
                continue;
            if (open != null && tk.SourceStart >= open.SourceStart)
                break;
            if (tk.Text.Length > 0)
                symbolEnd = tk.SourceStart + tk.Text.Length;
        }
        if (open != null && close == null)
            return (null, $"{sym}: close the shape's ')' first.");
        var shapeWords = entry.ShapeWords;
        var problems = ChordDiagramScores.ShapesOf(entry).Problems;
        return (new ShapeSite(sym, parsed,
            [.. shapeWords.Select(w => (w.Text, w.Span.Start, w.Span.End))],
            [.. problems.Select(p => p.Message)], symbolEnd,
            open != null ? (open.SourceStart, open.SourceStart + 1, close!.SourceStart + 1) : null,
            IsRow: true), null);
    }

    /// <summary>The edit that adds <paramref name="spelled"/> to a site: after its last word
    /// (a row entry with no group gains one: <c>G</c> → <c>G(320003)</c>).</summary>
    private static Edit Insert(ShapeSite site, string spelled)
    {
        if (site.Words.Count > 0)
            return new Edit(site.Words[^1].End, site.Words[^1].End, " " + spelled);
        if (site.Group is { } g)
            return new Edit(g.OpenEnd, g.OpenEnd, spelled);
        return new Edit(site.SymbolEnd, site.SymbolEnd, site.IsRow ? "(" + spelled + ")" : " " + spelled);
    }

    /// <summary>The edit that takes words <paramref name="from"/>..<paramref name="to"/> (a
    /// shape and its tuning word) out of a site, with the space before them — or, first in a
    /// row's group, after them; a row's group left empty goes whole (<c>G(320003)</c> → <c>G</c>).</summary>
    private static Edit Remove(ShapeSite site, int from, int to)
    {
        if (site.Group is { } g && site.Words.Count == to - from + 1)
            return new Edit(site.SymbolEnd, g.Close, "");
        if (from > 0)
            return new Edit(site.Words[from - 1].End, site.Words[to].End, "");
        if (site.Group != null)
            return new Edit(site.Words[from].Start,
                to + 1 < site.Words.Count ? site.Words[to + 1].Start : site.Words[to].End, "");
        return new Edit(site.SymbolEnd, site.Words[to].End, "");
    }

    /// <summary>"Cm7: shape 3 of 21 (x35343)" — the position counted from 1, the first being
    /// the default the step writes first; a stretch shape says so, "(x3x543, stretch)".</summary>
    private static string ShapeMessage(string symbol, int at, IReadOnlyList<ImmutableArray<int>> order)
        => $"{symbol}: shape {at + 1} of {order.Count} ({Music.ChordVoicings.Spell(order[at])}"
            + (Music.ChordVoicings.IsStretch(order[at]) ? ", stretch)" : ")");

    /// <summary>What a written shape the order lacks sorts as: the stretch-inclusive base it
    /// is (or is a muted copy of), else itself.</summary>
    private static IReadOnlyList<int> SortKeyOf(ImmutableArray<int> written, IReadOnlyList<int> tuning,
        Music.ChordStructure chord)
    {
        var bases = Music.ChordVoicings.For(tuning, chord, includeStretch: true).Bases;
        int i = PlaceInOrder(written, bases);
        return i >= 0 ? bases[i] : written;
    }

    /// <summary>Up: the first shape of the order (past the default) sorting after
    /// <paramref name="key"/>, −1 when none does; Down: the last sorting before it, else the
    /// default (0).</summary>
    private static int NextBySortKey(IReadOnlyList<int> key, IReadOnlyList<ImmutableArray<int>> order, int dir)
    {
        if (dir > 0)
        {
            for (int i = 1; i < order.Count; i++)
                if (Music.ChordVoicings.CompareInOrder(order[i], key) > 0)
                    return i;
            return -1;
        }
        for (int i = order.Count - 1; i >= 1; i--)
            if (Music.ChordVoicings.CompareInOrder(order[i], key) < 0)
                return i;
        return 0;
    }

    /// <summary>
    /// The order the step walks (K3 — the editor's own, NOT frozen in the language): the
    /// default first (<see cref="Music.ChordShapes.Default"/>: LilyPond's predefined shape, else
    /// the compiler's fallback), then Lily#'s maximal shapes in their order
    /// (<see cref="Music.ChordVoicings"/>) — the normal rule's; with
    /// <paramref name="includeStretch"/> (the octave pair's on a shape, owner's decision
    /// 2026-11-30) that same line with the stretch-inclusive rule's stretch shapes stepped in,
    /// so the normal line is it less its stretch shapes — each once, on
    /// <see cref="StepTuning"/>. <paramref name="site"/> is an <c>@chord</c> or a row entry.
    /// </summary>
    /// <remarks>
    /// Shapes at frets 10–15 are IN the order since 2026-09-28 (owner's decision): the shape
    /// grammar writes them dash-separated (<see cref="Music.ChordShapes.TryRead"/>), and the
    /// step spells each with <see cref="Music.ChordVoicings.Spell"/> — one character per string
    /// when every fret is 9 or less, else the compact form, a '-' on each side of each two-digit
    /// fret (owner's decision, same day) — so Cm walks on past <c>8xx888</c> to
    /// <c>8xx88-11</c>. (Until then they were left out: one character per string could not
    /// write them back.)
    /// </remarks>
    /// <param name="tuningWord">The tuning to order the shapes on; null for
    /// <see cref="StepTuning"/>'s.</param>
    public static (IReadOnlyList<int> Tuning, List<ImmutableArray<int>> Order) ShapeOrder(
        SyntaxNode site, Music.ChordStructure chord, bool includeStretch, string? tuningWord = null)
    {
        var tuningType = Tablature.Tunings.Parse(tuningWord ?? StepTuning(site).Word);
        IReadOnlyList<int> tuning = Tablature.Tunings.GetTuning(tuningType);
        // Under a capo (the first score's, like the tuning) the shapes are the PRESSED chord's:
        // the sounding chord that many semitones down (ChordStructure.Pressed; 2026-09-29).
        var pressed = chord.Pressed(CapoOf(site), 0);
        // The octave pair's line is the semitone pair's with the stretch shapes stepped in among
        // them, each where the order puts it (owner's decision 2026-11-30): ONE line, the semitone
        // pair skipping its stretch shapes, so a walk can change pairs anywhere and go on from
        // where it is. (The stretch-inclusive rule's own bases would leave out a normal shape that
        // is a muted copy of a stretch one — G7's 35340x beside 353407.)
        if (includeStretch)
        {
            var (normalTuning, line) = ShapeOrder(site, chord, includeStretch: false, tuningWord);
            void StepIn(ImmutableArray<int> shape)
            {
                if (!Music.ChordVoicings.IsStretch(shape) || line.Any(o => o.SequenceEqual(shape)))
                    return;
                int at = line.FindIndex(System.Math.Min(1, line.Count), o => Music.ChordVoicings.CompareInOrder(o, shape) > 0);
                line.Insert(at < 0 ? line.Count : at, shape);
            }
            foreach (var b in Music.ChordVoicings.For(normalTuning, pressed, includeStretch: true).Bases)
                StepIn(b);
            // (an inversion's other shapes, as the normal line offers them)
            if (pressed.BassStep != null)
            {
                var plainChord = pressed with { BassStep = null, BassAlter = null };
                if (Music.ChordVoicings.TryTones(plainChord, out int plainTones, out _, out _)
                    && Music.ChordVoicings.TryTones(pressed, out _, out _, out int bassTone)
                    && (plainTones & (1 << bassTone)) != 0)
                    foreach (var b in Music.ChordVoicings.For(normalTuning, plainChord, includeStretch: true).Bases)
                        StepIn(b);
            }
            return (normalTuning, line);
        }
        var order = new List<ImmutableArray<int>>();
        void Add(ImmutableArray<int> shape)
        {
            if (!order.Any(o => o.SequenceEqual(shape)))
                order.Add(shape);
        }
        if (Music.ChordShapes.Default(tuningType, pressed) is { } first)
            Add(first.Frets);
        // On every tuning since 2026-09-29 (the ukulele's too: the rules less V4, K5 ⑥).
        foreach (var b in Music.ChordVoicings.For(tuning, pressed, includeStretch: false).Bases)
            Add(b);
        // A guitar's shapes on its four highest strings, the root not always lowest, as a band's
        // guitar plays while the bass has the root (owner's decision 2026-11-11): those no shape
        // already offered holds — a muted copy is the player's to make — each after the shapes of
        // its position, so the root lowest comes first there. The default stays the first.
        // …each after the shapes of its position, unless a shape already offered holds it.
        void Offer(IReadOnlyList<int> shape)
        {
            if (order.Any(o => o.Length == shape.Count && shape.Select((f, s) => f < 0 || f == o[s]).All(held => held)))
                return;
            int position = Music.ChordVoicings.Position(shape);
            int at = order.FindIndex(System.Math.Min(1, order.Count), o => Music.ChordVoicings.Position(o) > position);
            order.Insert(at < 0 ? order.Count : at, [.. shape]);
        }
        var upper = Enumerable.Range(0, tuning.Count).Select(s => s >= tuning.Count - 4).ToArray();
        if (tuning.Count >= 6 && Music.ChordVoicings.TryTones(pressed, out int allowed, out int required, out int bassPc))
            foreach (var shape in ChordVoicingFinder.OnStrings([.. tuning], upper, pressed, allowed, required, bassPc))
                Offer(shape);
        // An INVERSION — a slash chord whose bass is one of the chord's own tones (Dm/A) — walks
        // the chord's other shapes too, the root or any tone lowest (owner's decision 2026-11-11:
        // a band's bass plays the bass note, so what matters on the guitar is the chord's tones,
        // and the step should reach every way to hold them). The shapes with the written bass
        // lowest keep their places, the first of them the default; the rest stand after the
        // shapes of their position. A bass OUTSIDE the chord (C/D) is the reason for the slash
        // and a shape without it is warned (LYS1039), so there the bass stays in every shape.
        if (pressed.BassStep != null)
        {
            var plain = pressed with { BassStep = null, BassAlter = null };
            if (Music.ChordVoicings.TryTones(plain, out int plainAllowed, out int plainRequired, out int rootPc)
                && Music.ChordVoicings.TryTones(pressed, out _, out _, out int writtenBass)
                && (plainAllowed & (1 << writtenBass)) != 0)
            {
                foreach (var b in Music.ChordVoicings.For(tuning, plain, includeStretch: false).Bases)
                    Offer(b);
                if (tuning.Count >= 6)
                    foreach (var shape in ChordVoicingFinder.OnStrings([.. tuning], upper, plain, plainAllowed, plainRequired, rootPc))
                        Offer(shape);
            }
        }
        return (tuning, order);
    }

    /// <summary>The fret the capo is on in the first score rendering the chord at
    /// <paramref name="site"/> (<see cref="StepTuning"/>'s score), 0 for none.</summary>
    public static int CapoOf(SyntaxNode site)
        => ScoresOf(site, out _) is { Count: > 0 } scores ? scores[0].Score.Capo
            // A diagram(…) item, or a mark no score places: the first score drawing its part.
            : ChordDiagramScores.CapoOfNode(site);

    /// <summary>
    /// Where <paramref name="frets"/> stands among a chord's shapes, for the hover:
    /// <c>shape 3 of 21 (34 with stretch)</c> — the normal order's count, and the
    /// stretch-inclusive one's when it differs (a hover carries no setting); a stretch shape
    /// says <c>stretch shape 25 of 34</c>. Null when neither order holds it.
    /// </summary>
    public static string? ShapePlace(SyntaxNode site, Music.ChordStructure chord, ImmutableArray<int> frets)
    {
        var (_, normal) = ShapeOrder(site, chord, includeStretch: false);
        var (_, stretch) = ShapeOrder(site, chord, includeStretch: true);
        string withStretch = stretch.Count != normal.Count ? $" ({stretch.Count} with stretch)" : "";
        int at = PlaceInOrder(frets, normal);
        if (at >= 0)
            return $"shape {at + 1} of {normal.Count}{withStretch}";
        int s = PlaceInOrder(frets, stretch);
        return s >= 0 ? $"stretch shape {s + 1} of {stretch.Count}" : null;
    }

    /// <summary>
    /// The tuning word the editor steps, sounds and offers a chord's shapes on, and a note for
    /// the status bar (or null): the owner's rule for which tuning a diagram draws on
    /// (<see cref="ChordDiagramsKey.Resolve"/>: the part's fretted instrument, else the layout's
    /// <c>chordDiagrams</c>, else the guitar), read in the FIRST score that renders the
    /// chord — for an <c>@chord</c>, the first score drawing its part
    /// (<see cref="ChordDiagramScores.TuningsOfMark"/>); for a row entry, the first score placing
    /// its row, on the staff it is first placed over (<see cref="ChordDiagramScores.TuningsOfRow"/>).
    /// </summary>
    /// <remarks>
    /// Lily#'s choices: when later scores draw it on another tuning the note says so
    /// (" - on guitar, the first score's; another draws ukulele"); when the first score writes
    /// <c>chordDiagrams none</c> the step still works, on the part's instrument or the guitar,
    /// and the note says that score draws no diagram.
    /// </remarks>
    public static (string Word, string? Note) StepTuning(SyntaxNode site)
    {
        var scores = ScoresOf(site, out string? partWord);
        if (scores.Count == 0)
            return (partWord ?? "guitar", null);
        if (scores[0].Word is not { } word)
            return (partWord ?? "guitar", " (the first score writes chordDiagrams none: no diagram there)");
        var other = scores.Select(s => s.Word).OfType<string>().FirstOrDefault(w => w != word);
        return (word, other == null ? null : $" - on {word}, the first score's; another draws {other}");
    }

    /// <summary>The tuning a shape of <paramref name="strings"/> strings written at
    /// <paramref name="site"/> belongs to: the first of the scores' diagram tunings, the part's
    /// fretted instrument and the guitar with that many strings; null when none has them.</summary>
    private static string? TuningWordWithStrings(SyntaxNode site, int strings)
    {
        var scores = ScoresOf(site, out string? partWord);
        return scores.Select(s => s.Word).Append(partWord).Append("guitar").OfType<string>()
            .FirstOrDefault(w => Tablature.Tunings.GetStringCount(Tablature.Tunings.Parse(w)) == strings);
    }

    /// <summary>
    /// Whether the FIRST score rendering the chord (<see cref="StepTuning"/>'s) writes
    /// <c>chordDiagrams all</c> — so a name with no shape already SHOWS the default there
    /// (owner's decision 2026-09-28), and the step treats the default as what the name draws.
    /// </summary>
    public static bool DrawsEveryChord(SyntaxNode site)
        => ScoresOf(site, out _) is { Count: > 0 } scores && scores[0].Score.All && scores[0].Word != null;

    /// <summary>
    /// The shape a NAME ALONE draws for <paramref name="chord"/> at <paramref name="site"/> in the
    /// first score rendering it (<see cref="StepTuning"/>'s): the default under
    /// <c>chordDiagrams all</c>, the table's shape — or the default, for a name listed alone —
    /// where the file's chordShapes table lists the chord (<see cref="Music.ChordShapeTable"/>,
    /// 2026-09-29); null where a name alone draws nothing.
    /// </summary>
    public static Music.ChosenShape? ShapeOfNameAlone(SyntaxNode site, Music.ChordStructure chord)
    {
        var scores = ScoresOf(site, out _);
        if (scores.Count == 0 || scores[0].Word is not { } word || !scores[0].Score.DrawsNamesAlone)
            return null;
        var score = scores[0].Score;
        return Music.ChordShapes.Drawn(Tablature.Tunings.Parse(word), [], score.All, chord, score.Table,
            score.Table != null ? ChordDiagramScores.SectionNameOf(site) : null, score.Capo);
    }

    /// <summary>The scores rendering the chord at <paramref name="site"/>, in document order, with
    /// the tuning word each draws it on; <paramref name="partWord"/> is an <c>@chord</c>'s part's
    /// fretted tuning (null for a row entry).</summary>
    private static IReadOnlyList<(ChordDiagramScores.Score Score, string? Word)> ScoresOf(SyntaxNode site,
        out string? partWord)
    {
        partWord = null;
        if (site is ChordEntrySyntax entry)
            return ChordDiagramScores.BlockOf(entry)?.PartName is { } row
                ? ChordDiagramScores.TuningsOfRow(RootOf(site), row) : [];
        partWord = ChordDiagramScores.FrettedWordOfNode(site);
        return site is MusicMarkSyntax mark ? ChordDiagramScores.TuningsOfMark(mark) : [];
    }

    private static SyntaxNode RootOf(SyntaxNode node)
    {
        while (node.Parent != null)
            node = node.Parent;
        return node;
    }

    /// <summary>Where a written shape stands in the order: its own place, else the first shape
    /// it is a muted copy of (equal on every string it sounds), else −1.</summary>
    private static int PlaceInOrder(ImmutableArray<int> written, IReadOnlyList<ImmutableArray<int>> order)
    {
        for (int i = 0; i < order.Count; i++)
            if (order[i].SequenceEqual(written))
                return i;
        for (int i = 0; i < order.Count; i++)
        {
            bool fits = order[i].Length == written.Length;
            for (int s = 0; s < written.Length && fits; s++)
                fits = written[s] < 0 || written[s] == order[i][s];
            if (fits)
                return i;
        }
        return -1;
    }

    /// <summary>The text with <paramref name="sorted"/> (by start, not overlapping) applied.</summary>
    internal static string Apply(string text, IReadOnlyList<Edit> sorted)
    {
        var sb = new System.Text.StringBuilder(text.Length + sorted.Count);
        int at = 0;
        foreach (var e in sorted)
        {
            sb.Append(text, at, e.Start - at).Append(e.NewText);
            at = e.End;
        }
        return sb.Append(text, at, text.Length - at).ToString();
    }

    /// <summary>Where <paramref name="position"/> stands once <paramref name="sorted"/> is
    /// applied (every edit before it moves it by its growth).</summary>
    private static int MapThrough(IReadOnlyList<Edit> sorted, int position)
    {
        int shift = 0;
        foreach (var e in sorted)
            if (e.End <= position && e.Start < position)
                shift += e.NewText.Length - (e.End - e.Start);
        return position + shift;
    }

    // ------------------------------------------------------------------ the sound

    /// <summary>The pitches a target sounds (MIDI, lowest first) and the timbre and program
    /// to sound them in, read off <paramref name="sounding"/>.</summary>
    private static Voice Sound(Target target, SyntaxTree sounding)
    {
        // An instrument sounds its program, not a written note: the same in every tree.
        if (target.Kind == TargetKind.Instrument)
            return InstrumentVoice((PropertyAssignmentSyntax)target.Node);
        if (target.Kind == TargetKind.Tuning)
            return TuningVoice((PropertyAssignmentSyntax)target.Node);
        if (target.Kind == TargetKind.InstrumentPreset)
            return PresetVoice((PropertyAssignmentSyntax)target.Node);
        var index = SoundIndex.Of(sounding);
        switch (target.Kind)
        {
            case TargetKind.Note:
            {
                int at = target.Key;
                if (index.Midi.TryGetValue(at, out var played))
                    return new Voice([played[0]], index.Timbre[at], index.Program[at]);
                return index.Trace.TryGetValue(((NoteSyntax)target.Node).Pitch.SourceStart, out int written)
                    ? Written(index, target.Node, [written]) : Voice.Silent;
            }
            case TargetKind.Member:
            {
                // A member of `<…>` sounds the whole chord it was stepped inside — the one
                // sound the player hears (owner's decision 2026-10-10; until then the moved
                // member alone). An arpeggio's members play at their own positions.
                if (ChordOfMember(target) is { } chord)
                    return Sound(new Target(TargetKind.Chord, chord), sounding);
                int at = target.Key;
                if (index.Midi.TryGetValue(at, out var played))
                    return new Voice([played[0]], index.Timbre[at], index.Program[at]);
                return index.Trace.TryGetValue(at, out int written) ? Written(index, target.Node, [written]) : Voice.Silent;
            }
            case TargetKind.Chord:
            {
                var set = new SortedSet<int>();
                int timbre = 0;
                int program = NoProgram;
                IEnumerable<int> positions = target.Node is ArpeggioSyntax arpeggio
                    ? arpeggio.Members.Select(m => m.SourceStart)
                    : [target.Key];
                foreach (int at in positions)
                    if (index.Midi.TryGetValue(at, out var played))
                    {
                        set.UnionWith(played);
                        timbre = index.Timbre[at];
                        program = index.Program[at];
                    }
                if (set.Count == 0)
                {
                    foreach (var m in MembersOf(target.Node))
                        if (index.Trace.TryGetValue(m.SourceStart, out int p))
                            set.Add(p);
                    return Written(index, target.Node, [.. set.Take(MaxAuditionPitches)]);
                }
                return new Voice([.. set.Take(MaxAuditionPitches)], timbre, program);
            }
            default:
            {
                var mark = target.Node;
                if (SoundedShape(mark) is not { } sounded)
                    return Voice.Silent;
                var (tuning, frets) = sounded;
                var pitches = new SortedSet<int>();
                for (int s = 0; s < frets.Length && s < tuning.Count; s++)
                    if (frets[s] >= 0)
                        pitches.Add(tuning[s] + frets[s]);
                int host = mark is MusicMarkSyntax ? mark.Parent?.SourceStart ?? -1
                    : mark is ChordSyntax ? mark.SourceStart : -1;
                return index.Timbre.TryGetValue(host, out int t)
                    ? new Voice([.. pitches], t, index.Program[host])
                    : new Voice([.. pitches], GuitarTimbre, GuitarProgram);
            }
        }
    }

    /// <summary>
    /// The shape an <c>@chord</c> or a row entry sounds in the editor, on
    /// <see cref="StepTuning"/>: the shape written for that tuning, else the first of
    /// <see cref="ShapeOrder"/> (the default the step would write — it sounds though no diagram
    /// draws, so a name can be tried by ear — the normal order's, whose first is a stretch shape
    /// only when the chord has no other); null for one with no symbol it can read and no shape,
    /// or none on the tuning.
    /// </summary>
    private static (IReadOnlyList<int> Tuning, ImmutableArray<int> Frets)? SoundedShape(SyntaxNode site)
    {
        ImmutableArray<Music.WrittenShape> shapes;
        Music.ChordStructure? structure;
        if (site is ChordEntrySyntax entry)
        {
            shapes = ChordDiagramScores.ShapesOf(entry).Shapes;
            structure = Music.ChordStructure.TryParseChordEntry(entry.SymbolText, out var parsed) ? parsed : null;
        }
        else if (site is MusicMarkSyntax mark
                 && ChordAnnotation.Of(mark) is { IsBare: false, QuotedText: null } words)
            (shapes, structure) = (words.Shapes, words.Structure);
        else if (site is ChordSyntax { IsShapeChord: true } item
                 && Music.ShapeChords.Words(item) is { IsBare: false, QuotedText: null } itemWords)
            (shapes, structure) = (itemWords.Shapes, itemWords.Structure);
        else
            return null;
        var tuningType = Tablature.Tunings.Parse(StepTuning(site).Word);
        if (Music.ChordShapes.WrittenFor(tuningType, shapes) is { } written)
            return (Tablature.Tunings.GetTuning(tuningType), Music.ChordShapes.Frets(written));
        if (structure is not { } chord)
            return null;
        var (t, order) = ShapeOrder(site, chord, includeStretch: false);
        return order.Count > 0 ? (t, order[0]) : null;
    }

    /// <summary>A chord's pitch and degree members (an arpeggio's, nested chords' included).</summary>
    private static IEnumerable<SyntaxNode> MembersOf(SyntaxNode chord)
    {
        foreach (var node in chord.DescendantNodes<SyntaxNode>())
            if (node is PitchSyntax or ScaleDegreeSyntax
                && node.Parent is ChordSyntax or ArpeggioSyntax)
                yield return node;
    }

    /// <summary>
    /// A note the export filed no onset under — the target of a tie, a note in music no form
    /// plays — sounds its WRITTEN pitch in the voice of the part whose music holds it, so the
    /// caret on <c>a~ | a</c> strikes the flute's a and not a piano's (owner's report
    /// 2026-10-11). Music no part claims keeps the default voice.
    /// </summary>
    private static Voice Written(SoundIndex index, SyntaxNode node, ImmutableArray<int> pitches)
    {
        if (PartOf(node) is not { } part || !index.PartVoice.TryGetValue(part, out var voice))
            return new Voice(pitches, 0, NoProgram);
        // The written pitch, shifted as the part's struck notes are (a guitar's octave, a
        // clarinet's two semitones — owner's report 2026-10-11: the tie's target rang an
        // octave high, and wrong on a transposing instrument).
        int shift = index.PartShift.TryGetValue(part, out int s) ? s : 0;
        return new Voice([.. pitches.Select(p => p + shift)], voice.Timbre, voice.Program);
    }

    /// <summary>The part whose music holds <paramref name="node"/>: the nearest enclosing
    /// part cell in a section (<see cref="PartBlockSyntax"/>) or part declaration holding its
    /// own sections (<see cref="PartDeclarationSyntax"/>); null for music no part claims.</summary>
    private static string? PartOf(SyntaxNode node)
    {
        for (var n = node.Parent; n != null; n = n.Parent)
        {
            if (n is PartBlockSyntax cell)
                return cell.Name;
            if (n is PartDeclarationSyntax part)
                return part.Name.Text;
        }
        return null;
    }

    /// <summary>
    /// What a tree sounds, by source position: the MIDI export's pitches (with the timbre and
    /// the track's program) filed under each note's position, the voice of each part that
    /// sounds at all, and the collector's resolved pitch of each written pitch
    /// (<see cref="ResolvedPitches.ForFile(SyntaxTree)"/>, as MIDI numbers). Built once per tree — the
    /// caret moving over an unchanged document asks the same tree again and again.
    /// </summary>
    private sealed class SoundIndex
    {
        public Dictionary<int, List<int>> Midi { get; } = [];
        /// <summary>The drum channel's keys, by the drum note's position (<see cref="DrumVoice"/>).</summary>
        public Dictionary<int, List<int>> Drums { get; } = [];
        public Dictionary<int, int> Timbre { get; } = [];
        /// <summary>Filed beside <see cref="Timbre"/>, for the same positions.</summary>
        public Dictionary<int, int> Program { get; } = [];
        /// <summary>By part name: the timbre and program of its pitched notes (the export's
        /// track), for the positions the export filed nothing under (<see cref="Written"/>).</summary>
        public Dictionary<string, (int Timbre, int Program)> PartVoice { get; } = [];
        /// <summary>By part name: what the export ADDS to a written pitch — the preset's
        /// transposition, the part's <c>transpose</c>, the concert-pitch input, the clef's
        /// octave, composed in <c>MidiExporter</c> and not re-derived here. Read off the
        /// positions both the export and the collector filed: the most common
        /// exported − written. Absent for a part with no such position.</summary>
        public Dictionary<string, int> PartShift { get; } = [];
        /// <summary>The part of each position in <see cref="Midi"/>, for <see cref="PartShift"/>.</summary>
        private Dictionary<int, string> PartAt { get; } = [];

        /// <summary>The part the export played the note at a position in, or null.</summary>
        public string? PartOfNote(int position) => PartAt.GetValueOrDefault(position);
        public Dictionary<int, int> Trace { get; } = [];

        private static readonly ConditionalWeakTable<SyntaxTree, SoundIndex> Cache = new();

        public static SoundIndex Of(SyntaxTree tree) => Cache.GetValue(tree, Build);

        private static SoundIndex Build(SyntaxTree tree)
        {
            var index = new SoundIndex();
            try
            {
                var midi = new Midi.MidiExporter().Export(tree);
                var placed = midi.Tracks.SelectMany(t => t.Notes.Select(n => (Track: t, Note: n)))
                    .OrderBy(x => x.Note.StartTick);
                foreach (var (track, note) in placed)
                {
                    if (note.SourcePos < 0)
                        continue;
                    if (note.Channel == 9)
                    {
                        if (!index.Drums.TryGetValue(note.SourcePos, out var keys))
                            index.Drums[note.SourcePos] = keys = [];
                        if (!keys.Contains(note.Pitch))
                            keys.Add(note.Pitch);
                        continue;
                    }
                    if (note.Part is { } part)
                    {
                        index.PartVoice.TryAdd(part, (note.Timbre, track.Program ?? NoProgram));
                        // One part's sound a position: a phrase played by two parts — a flute
                        // and a B-flat clarinet, or a part under its own `transpose` — files the
                        // same position twice, and its pitches were merged into one chord of
                        // both (external review 2026-12-21, item 26). The part that plays it
                        // first is the one heard, with its timbre and program, filed with it.
                        if (!index.PartAt.TryAdd(note.SourcePos, part) && index.PartAt[note.SourcePos] != part)
                            continue;
                    }
                    if (!index.Midi.TryGetValue(note.SourcePos, out var list))
                    {
                        index.Midi[note.SourcePos] = list = [];
                        index.Timbre[note.SourcePos] = note.Timbre;
                        index.Program[note.SourcePos] = track.ProgramOf(note) ?? NoProgram;
                    }
                    if (!list.Contains(note.Pitch))
                        list.Add(note.Pitch);
                }
            }
            catch (Exception)
            {
                // A tree the export cannot walk sounds from the trace alone.
            }
            try
            {
                string text = tree.Text;
                // (the tree's one collect of each score, which the note's place reads too)
                foreach (var e in FileReadings.Of(tree).Trace ?? [])
                {
                    int p = e.Position;
                    while (p < text.Length && char.IsWhiteSpace(text[p]))
                        p++;
                    if (MidiOf(e.Pitch) is int midi)
                        index.Trace.TryAdd(p, midi);
                }
            }
            catch (Exception)
            {
                // Nor can it always be collected; what the export gave stands.
            }
            // Each part's shift: over the positions the export filed ONE pitch under and the
            // collector spelled, the most common exported − written.
            var votes = new Dictionary<string, Dictionary<int, int>>();
            foreach (var (pos, part) in index.PartAt)
            {
                if (!index.Trace.TryGetValue(pos, out int written) || index.Midi[pos].Count != 1)
                    continue;
                if (!votes.TryGetValue(part, out var tally))
                    votes[part] = tally = [];
                int diff = index.Midi[pos][0] - written;
                tally[diff] = tally.TryGetValue(diff, out int n) ? n + 1 : 1;
            }
            foreach (var (part, tally) in votes)
                index.PartShift[part] = tally.MaxBy(kv => kv.Value).Key;
            return index;
        }

        /// <summary>A resolved spelling (<c>C#4</c>, <c>Bb3</c>, <c>Fx5</c>) as a MIDI number
        /// (C4 = 60).</summary>
        internal static int? MidiOf(string spelled)
        {
            if (spelled.Length < 2)
                return null;
            int step = "CDEFGAB".IndexOf(spelled[0]);
            if (step < 0)
                return null;
            int i = 1, alter = 0;
            while (i < spelled.Length && spelled[i] is '#' or 'x' or 'b')
            {
                alter += spelled[i] switch { '#' => 1, 'x' => 2, _ => -1 };
                i++;
            }
            if (!int.TryParse(spelled.AsSpan(i), System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture, out int octave))
                return null;
            int[] semis = [0, 2, 4, 5, 7, 9, 11];
            return (octave + 1) * 12 + semis[step] + alter;
        }
    }
}
