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

using System.Globalization;
using System.Text.RegularExpressions;
using LilySharp.Core.Editing;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>What a row of a <c>mix { }</c> block sets the level of.</summary>
public enum MixLineKind
{
    /// <summary>A part's instrument (<c>melody volume -3dB</c>).</summary>
    Part,
    /// <summary>A chord track's sound (<c>chords harmony volume -6dB</c>).</summary>
    Chords,
    /// <summary>The voice that sings a part (<c>voice melody volume +2dB</c>).</summary>
    Voice,
    /// <summary>The recording beside the file (<c>audio volume -4dB</c>).</summary>
    Recording,
    /// <summary>The score's sound as a whole — its instruments and its singing voices, everything
    /// but the recording — on top of each line's own row (<c>score volume -2dB</c>).</summary>
    Score,
}

/// <summary>One line of a mix: its kind and, for a part's, a chord track's or a voice's, the name.</summary>
/// <param name="Kind">What sounds on the line.</param>
/// <param name="Name">The part or chord track (the unnamed one's is its keyword,
/// <see cref="SyntaxFacts.UnnamedPartName"/> / <see cref="SyntaxFacts.UnnamedChordsName"/>);
/// empty for the recording and the score.</param>
public readonly record struct MixLine(MixLineKind Kind, string Name)
{
    /// <summary>The recording's line.</summary>
    public static readonly MixLine Recording = new(MixLineKind.Recording, "");

    /// <summary>The score's line: everything but the recording.</summary>
    public static readonly MixLine Score = new(MixLineKind.Score, "");

    /// <summary>The line as a row spells it: <c>melody</c>, <c>chords harmony</c>,
    /// <c>voice melody</c>, <c>audio</c>, <c>score</c>.</summary>
    public override string ToString() => Kind switch
    {
        MixLineKind.Part => Name,
        MixLineKind.Chords => Name == SyntaxFacts.UnnamedChordsName ? MixPlanReader.ChordsWord : MixPlanReader.ChordsWord + " " + Name,
        MixLineKind.Voice => Name == SyntaxFacts.UnnamedPartName ? MixPlanReader.VoiceWord : MixPlanReader.VoiceWord + " " + Name,
        MixLineKind.Recording => MixPlanReader.RecordingWord,
        _ => MixPlanReader.ScoreWord,
    };
}

/// <summary>What a mix says of one line. A setting not written is null: the line sounds as it
/// is written there (0 dB, the middle).</summary>
/// <param name="VolumeDb">The fader, in dB (<see cref="MixPlan.MinDb"/> to <see cref="MixPlan.MaxDb"/>).</param>
/// <param name="Pan">Where the line stands: -1 the left speaker, 0 the middle, 1 the right.</param>
/// <param name="On">Whether the line sounds (owner's decision 2026-11-28): <c>off</c> — it does
/// not, its fader and its place kept; <c>on</c> — it does, a part the score does not sound too.
/// Null, neither written: as the score has it (its parts sound, the file's others do not).</param>
public readonly record struct MixStrip(double? VolumeDb = null, double? Pan = null, bool? On = null)
{
    /// <summary>The line's gain: 1 as written, 0 silent (<see cref="MixPlan.GainOf"/>).</summary>
    public double Gain => MixPlan.GainOf(VolumeDb ?? 0);

    /// <summary>This strip with <paramref name="over"/>'s written settings laid on it.</summary>
    public MixStrip With(MixStrip over) => new(over.VolumeDb ?? VolumeDb, over.Pan ?? Pan, over.On ?? On);

    /// <summary>True when nothing is set.</summary>
    public bool IsEmpty => VolumeDb == null && Pan == null && On == null;
}

/// <summary>What a word of a <c>mix { }</c> block is (<see cref="MixPlanReader.WordsOf"/>).</summary>
public enum MixWordRole
{
    /// <summary>A line's own word of the language: <c>voice</c>, <c>chords</c>,
    /// <c>audio</c>, <c>score</c>, and <c>part</c> for the unnamed part.</summary>
    LineWord,
    /// <summary>The name a line is known by: a part's (<c>melody</c>, and after <c>voice</c>),
    /// a chord track's (after <c>chords</c>).</summary>
    LineName,
    /// <summary>A setting's key: <c>volume</c>, <c>pan</c>.</summary>
    Setting,
    /// <summary>A setting's value, read or not (<see cref="MixWord.Value"/>).</summary>
    Value,
    /// <summary>A line's switch, <c>on</c> or <c>off</c> — a word with no value after it
    /// (<see cref="MixWord.Key"/> is <see cref="MixPlanReader.SwitchKey"/>, <see cref="MixWord.Value"/>
    /// 1 for on and 0 for off; null on a line that has none, the recording's and the score's).</summary>
    Switch,
    /// <summary>A word the block has no place for.</summary>
    Other,
}

/// <summary>One word of a <c>mix { }</c> block as the reader took it.</summary>
/// <param name="Text">The word as written (<c>melody</c>, <c>-3dB</c>).</param>
/// <param name="Span">Where it stands.</param>
/// <param name="Role">What it is.</param>
/// <param name="Line">The line of the row it belongs to; null for a word outside any row.</param>
/// <param name="Key">The setting a key or a value is of (<see cref="MixPlanReader.VolumeKey"/>,
/// <see cref="MixPlanReader.PanKey"/>); null for a line's words.</param>
/// <param name="Value">A value as read — dB for a volume, -1 to 1 for a pan — or null: not a
/// value, or one the reader refused.</param>
public readonly record struct MixWord(string Text, TextSpan Span, MixWordRole Role,
    MixLine? Line = null, string? Key = null, double? Value = null);

/// <summary>
/// The mix a score sounds with (docs/mix-engine-design.md §4): each line's strip, in the order
/// the rows were first written. A line with no row sounds as written.
/// </summary>
public sealed class MixPlan
{
    /// <summary>The bottom of the fader, in dB — and silence: a line at it does not sound.</summary>
    public const double MinDb = -60;

    /// <summary>The top of the fader, in dB (twice the written level; the mixer's fader's top notch).</summary>
    public const double MaxDb = 6;

    /// <summary>No mix: every line as written.</summary>
    public static readonly MixPlan Empty = new(null, []);

    private readonly List<KeyValuePair<MixLine, MixStrip>> _rows;

    internal MixPlan(string? name, List<KeyValuePair<MixLine, MixStrip>> rows)
    {
        Name = name;
        _rows = rows;
    }

    /// <summary>The named mix the plan was read from (<c>mix stage</c>), or null: none.</summary>
    public string? Name { get; }

    /// <summary>The lines the mix sets, each once, in the order first written.</summary>
    public IReadOnlyList<KeyValuePair<MixLine, MixStrip>> Rows => _rows;

    /// <summary>What the mix says of <paramref name="line"/>; an empty strip when it says nothing.</summary>
    public MixStrip Of(MixLine line)
    {
        foreach (var row in _rows)
            if (row.Key == line)
                return row.Value;
        return default;
    }

    /// <summary>The gain a level in dB is: 10^(dB/20), and 0 at the bottom of the fader.</summary>
    public static double GainOf(double db) => db <= MinDb ? 0 : Math.Pow(10, db / 20);

    /// <summary>This plan with a row laid over it: the row's written settings replace the
    /// line's, its others stay.</summary>
    internal MixPlan With(MixLine line, MixStrip strip, string? name)
    {
        var rows = new List<KeyValuePair<MixLine, MixStrip>>(_rows);
        int at = rows.FindIndex(r => r.Key == line);
        if (at >= 0)
            rows[at] = new(line, rows[at].Value.With(strip));
        else
            rows.Add(new(line, strip));
        return new MixPlan(name, rows);
    }
}

/// <summary>
/// Reads a <c>mix</c> block into the <see cref="MixPlan"/> it asks for, and says what was wrong
/// with it — ONE HOME FOR THE READING, the contract <see cref="LayoutPlanReader"/> keeps: the
/// playback wants the plan, the validator the problems, the editor both.
/// </summary>
/// <remarks>
/// <para>A block is rows; a row is a LINE and its SETTINGS:</para>
/// <code>
/// mix stage {
///   melody          volume -3dB  pan 20L
///   chords harmony  volume -6dB
///   voice melody    volume +2dB
///   audio           volume -4dB
///   score           volume -1dB
/// }
/// </code>
/// <para>A line is a part's name; <c>chords NAME</c> a chord track; <c>voice PART</c> the voice
/// that sings the part; <c>audio</c> (the recording beside the file); <c>score</c> (the score's
/// sound as a whole: everything but the recording). The unnamed part and chord track are their keywords (<c>part</c>, <c>chords</c> alone), <c>voice</c> alone the unnamed part's
/// voice. A setting is <c>volume</c> with a level in dB glued to its unit (<c>-3dB</c>,
/// <c>+2.5dB</c>, <c>0dB</c>; <see cref="MixPlan.MinDb"/> to <see cref="MixPlan.MaxDb"/>, the
/// bottom silent) or <c>pan</c> with a place (<c>20L</c>, <c>20R</c>: 1-100 toward a speaker;
/// <c>C</c> the middle). Rows are cut by the words, not by lines: a word that is no setting
/// opens the next row — so a part named <c>volume</c> or <c>pan</c> cannot be a row.</para>
/// <para>Whether a line EXISTS is not the block's own question (it needs the file):
/// <see cref="MixValidator"/> asks it of each row.</para>
/// </remarks>
public static class MixPlanReader
{
    /// <summary>The word that opens a mix. Not reserved: read by its text at the head of a
    /// top-level item and of a score's item.</summary>
    public const string Keyword = "mix";

    /// <summary>The setting that is a line's fader.</summary>
    public const string VolumeKey = "volume";

    /// <summary>The setting that is a line's place between the speakers.</summary>
    public const string PanKey = "pan";

    /// <summary>The line words that are not part names. The recording's is <c>audio</c>, as the
    /// mixer calls its group (a DAW's name for a track that plays a sound file); the score's is
    /// <c>score</c>, the mixer's SCORE group (a keyword: no part is named so).</summary>
    public const string VoiceWord = "voice", ChordsWord = "chords", RecordingWord = "audio", ScoreWord = "score";

    /// <summary>The name of the unnamed part's line (its keyword, <c>part</c>), and of the
    /// unnamed chord track's (<c>chords</c>).</summary>
    public const string UnnamedPart = SyntaxFacts.UnnamedPartName, UnnamedChords = SyntaxFacts.UnnamedChordsName;

    /// <summary>A pan's middle.</summary>
    public const string PanCenter = "C";

    /// <summary>A line's switch (owner's decision 2026-11-28): <c>off</c> — the line does not
    /// sound; <c>on</c> — it does, also a part the score shown does not sound. Words with no value.</summary>
    public const string OnWord = "on", OffWord = "off";

    /// <summary>What a switch's <see cref="MixWord.Key"/> says, and a row's set of settings: never
    /// a word of the text (the words are <see cref="OnWord"/> and <see cref="OffWord"/>).</summary>
    public const string SwitchKey = "on/off";

    /// <summary>The switch as a row spells it.</summary>
    public static string SpellSwitch(bool on) => on ? OnWord : OffWord;

    /// <summary>Whether <paramref name="line"/> takes <c>on</c> / <c>off</c>: a part's, a chord
    /// track's, a voice's. Not the recording's (its own button, and its file's "silent", say) nor
    /// the score's (its lines are each turned on or off).</summary>
    public static bool TakesSwitch(MixLine line) => line.Kind is MixLineKind.Part or MixLineKind.Chords or MixLineKind.Voice;

    /// <summary>The settings a row takes.</summary>
    internal static readonly IReadOnlyList<string> Settings = [VolumeKey, PanKey, OnWord, OffWord];

    /// <summary>Something the block got wrong, with the span to point at.</summary>
    internal readonly record struct Problem(TextSpan Span, string Code, string Message, bool IsError);

    /// <summary>One row as read: the line, where its name stands, and what the row sets.</summary>
    internal readonly record struct Row(MixLine Line, TextSpan Span, MixStrip Strip)
    {
        /// <summary>Where the row's <c>volume</c> VALUE stands (the last, when it writes two) — a
        /// value that could not be read too; an empty span after the key when the key has none.
        /// Null when the row writes no volume. What an editor rewrites (<c>Editing.MixEditor</c>).</summary>
        public TextSpan? VolumeValue { get; init; }

        /// <summary>Where the row's <c>pan</c> value stands, as <see cref="VolumeValue"/>.</summary>
        public TextSpan? PanValue { get; init; }

        /// <summary>Where the row's (last) <c>pan</c> word starts: a volume added to a row that
        /// writes only a pan goes before it, so a row reads <c>volume … pan …</c> whichever was set
        /// first (owner's request 2026-12-01). Null when the row writes no pan.</summary>
        public int? PanKey { get; init; }

        /// <summary>Where the row's <c>on</c> or <c>off</c> stands (the last, when it writes two);
        /// null when it writes neither.</summary>
        public TextSpan? SwitchWord { get; init; }

        /// <summary>Where the row's first word starts (<c>voice</c> of <c>voice melody</c>).</summary>
        public int Start { get; init; }

        /// <summary>Where the row's last word ends: a setting added to the row goes here.</summary>
        public int End { get; init; }
    }

    private static readonly Regex VolumeValue = new(@"^([+-]?)(\d+(?:\.\d+)?)dB$", RegexOptions.CultureInvariant);
    private static readonly Regex PanValue = new(@"^(\d+)([LR])$", RegexOptions.CultureInvariant);

    /// <summary>A level as a row spells it: <c>-3dB</c>, <c>+2.5dB</c>, <c>0dB</c> — tenths at most.</summary>
    public static string SpellVolume(double db)
    {
        double v = Math.Round(Math.Clamp(db, MixPlan.MinDb, MixPlan.MaxDb), 1);
        if (v == 0)
            return "0dB";
        return (v > 0 ? "+" : "") + v.ToString("0.#", CultureInfo.InvariantCulture) + "dB";
    }

    /// <summary>A place as a row spells it: <c>20L</c>, <c>20R</c>, <c>C</c>.</summary>
    public static string SpellPan(double pan)
    {
        int n = (int)Math.Round(Math.Clamp(pan, -1, 1) * 100);
        return n == 0 ? PanCenter : Math.Abs(n).ToString(CultureInfo.InvariantCulture) + (n < 0 ? "L" : "R");
    }

    /// <summary>The block's rows, in source order, and everything wrong with them. A setting
    /// that produced an error is left out of its row; a line named twice is two rows here
    /// (<see cref="Read"/> lays the later over the earlier).</summary>
    internal static IReadOnlyList<Row> Rows(MixDeclarationSyntax mix, out IReadOnlyList<Problem> problems)
    {
        var found = new List<Problem>();
        problems = found;
        return Rows(mix, found, null);
    }

    /// <summary>What each word of the block is — the reading <c>Rows</c> makes, word by word,
    /// for an editor to colour and explain (the same walk: the two cannot part).</summary>
    public static IReadOnlyList<MixWord> WordsOf(MixDeclarationSyntax mix)
    {
        var read = new List<MixWord>();
        Rows(mix, [], read);
        return read;
    }

    /// <summary>The parts the file declares, by header or by a section's block, each once in
    /// the order first written — the names a row may start with, and <c>voice</c> take.</summary>
    public static IReadOnlyList<string> DeclaredParts(SyntaxNode root)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in root.DescendantNodesOfKinds(PartReferenceFinder.DeclaringKinds))
            if (PartReferenceFinder.DeclaredName(node) is { Text.Length: > 0 } name && seen.Add(name.Text))
                names.Add(name.Text);
        return names;
    }

    /// <summary>The file's chord tracks, each once in the order first written — the names
    /// <c>chords</c> takes; the unnamed track is <see cref="SyntaxFacts.UnnamedChordsName"/>.</summary>
    public static IReadOnlyList<string> DeclaredChordTracks(SyntaxNode root)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in root.DescendantNodes<ChordPartBlockSyntax>())
            if (c.Parent is not ChordPartBlockSyntax && seen.Add(c.NameToken?.Text ?? SyntaxFacts.UnnamedChordsName))
                names.Add(c.NameToken?.Text ?? SyntaxFacts.UnnamedChordsName);
        return names;
    }

    private static IReadOnlyList<Row> Rows(MixDeclarationSyntax mix, List<Problem> found, List<MixWord>? read)
    {
        var rows = new List<Row>();
        var words = mix.Words;
        var set = new HashSet<(MixLine, string)>();

        static bool IsSetting(string w) => w is VolumeKey or PanKey;
        static bool IsSwitch(string w) => w is OnWord or OffWord;
        // (the words a row is made of after its line: none of them can name a line)
        static bool IsRowWord(string w) => IsSetting(w) || IsSwitch(w);
        static bool IsName(string w) => w.Length > 0 && (char.IsLetter(w[0]) || w[0] == '_');

        int i = 0;
        while (i < words.Count)
        {
            var head = words[i];
            MixLine line;
            TextSpan span = head.Span;
            if (IsSwitch(head.Text))
            {
                found.Add(new Problem(head.Span, DiagnosticCodes.MixRowBadWord,
                    $"'{head.Text}' has no line before it. A row names its line first: melody {head.Text}.", IsError: true));
                read?.Add(new MixWord(head.Text, head.Span, MixWordRole.Switch, Key: SwitchKey));
                i++;
                continue;
            }
            if (IsSetting(head.Text))
            {
                found.Add(new Problem(head.Span, DiagnosticCodes.MixRowBadWord,
                    $"'{head.Text}' is a setting with no line before it. A row names its line first: "
                    + $"melody {head.Text} {(head.Text == VolumeKey ? "-3dB" : "20L")}.", IsError: true));
                read?.Add(new MixWord(head.Text, head.Span, MixWordRole.Setting, Key: head.Text));
                i++;
                if (i < words.Count && !IsRowWord(words[i].Text) && !IsName(words[i].Text))
                {
                    read?.Add(new MixWord(words[i].Text, words[i].Span, MixWordRole.Value, Key: head.Text));
                    i++;    // its value goes with it
                }
                continue;
            }
            if (!IsName(head.Text))
            {
                found.Add(new Problem(head.Span, DiagnosticCodes.MixRowBadWord,
                    $"'{head.Text}' is neither a line nor a setting here. A row is a line and its settings: "
                    + "melody volume -3dB pan 20L.", IsError: true));
                read?.Add(new MixWord(head.Text, head.Span, MixWordRole.Other));
                i++;
                continue;
            }
            i++;
            switch (head.Text)
            {
                case ScoreWord:
                    line = MixLine.Score;
                    read?.Add(new MixWord(head.Text, head.Span, MixWordRole.LineWord, line));
                    break;
                case RecordingWord:
                    line = MixLine.Recording;
                    read?.Add(new MixWord(head.Text, head.Span, MixWordRole.LineWord, line));
                    break;
                case VoiceWord or ChordsWord:
                    bool voice = head.Text == VoiceWord;
                    string name = voice ? SyntaxFacts.UnnamedPartName : SyntaxFacts.UnnamedChordsName;
                    bool named = i < words.Count && IsName(words[i].Text) && !IsRowWord(words[i].Text);
                    if (named)
                        name = words[i].Text;
                    line = new MixLine(voice ? MixLineKind.Voice : MixLineKind.Chords, name);
                    read?.Add(new MixWord(head.Text, head.Span, MixWordRole.LineWord, line));
                    if (named)
                    {
                        read?.Add(new MixWord(name, words[i].Span, MixWordRole.LineName, line));
                        span = words[i].Span;
                        i++;
                    }
                    break;
                default:
                    line = new MixLine(MixLineKind.Part, head.Text);
                    // The unnamed part's row is its keyword, a word of the language.
                    read?.Add(new MixWord(head.Text, head.Span,
                        head.Text == SyntaxFacts.UnnamedPartName ? MixWordRole.LineWord : MixWordRole.LineName, line));
                    break;
            }

            var strip = new MixStrip();
            bool any = false;
            TextSpan? volumeAt = null, panAt = null;
            int? panKeyAt = null;
            int rowEnd = words[i - 1].Span.End;
            TextSpan? switchAt = null;
            while (i < words.Count && IsRowWord(words[i].Text))
            {
                var key = words[i];
                i++;
                any = true;
                rowEnd = key.Span.End;
                if (IsSwitch(key.Text))
                {
                    // A word with no value: the line sounds, or does not.
                    if (!TakesSwitch(line))
                    {
                        found.Add(new Problem(key.Span, DiagnosticCodes.MixRowBadWord,
                            $"'{line}' takes no '{key.Text}': on and off are a part's, a chord track's or a voice's. "
                            + (line.Kind == MixLineKind.Recording
                                ? "The recording is turned on in the preview's mixer."
                                : "The score's lines are each turned on or off; score volume -60dB silences them all."), IsError: true));
                        read?.Add(new MixWord(key.Text, key.Span, MixWordRole.Switch, line, SwitchKey));
                        continue;
                    }
                    switchAt = key.Span;
                    bool on = key.Text == OnWord;
                    read?.Add(new MixWord(key.Text, key.Span, MixWordRole.Switch, line, SwitchKey, on ? 1 : 0));
                    if (!set.Add((line, SwitchKey)))
                        found.Add(new Problem(key.Span, DiagnosticCodes.DuplicateMixSetting,
                            $"'{line}' is turned on or off earlier in this block too; only the last one takes effect.",
                            IsError: false));
                    strip = strip with { On = on };
                    continue;
                }
                read?.Add(new MixWord(key.Text, key.Span, MixWordRole.Setting, line, key.Text));
                if (key.Text == PanKey)
                    panKeyAt = key.Span.Start;
                if (i >= words.Count || IsRowWord(words[i].Text))
                {
                    // (no value: where one would stand)
                    if (key.Text == VolumeKey) volumeAt = new TextSpan(key.Span.End, 0); else panAt = new TextSpan(key.Span.End, 0);
                    found.Add(new Problem(key.Span, DiagnosticCodes.MixSettingBadValue,
                        key.Text == VolumeKey
                            ? "'volume' takes a level in dB, glued to its unit: volume -3dB, volume +2dB, volume 0dB."
                            : "'pan' takes a place: pan 20L, pan 20R (1-100 toward a speaker), or pan C for the middle.",
                        IsError: true));
                    continue;
                }
                var value = words[i];
                i++;
                rowEnd = value.Span.End;
                if (key.Text == VolumeKey) volumeAt = value.Span; else panAt = value.Span;
                double? level = key.Text == VolumeKey ? ReadVolume(value, found) : ReadPan(value, found);
                read?.Add(new MixWord(value.Text, value.Span, MixWordRole.Value, line, key.Text, level));
                if (level is not { } v)
                    continue;
                if (!set.Add((line, key.Text)))
                    found.Add(new Problem(key.Span, DiagnosticCodes.DuplicateMixSetting,
                        $"'{line}' has its {key.Text} set earlier in this block too; only the last one takes effect.",
                        IsError: false));
                strip = key.Text == VolumeKey ? strip with { VolumeDb = v } : strip with { Pan = v };
            }
            if (!any)
                found.Add(new Problem(span, DiagnosticCodes.MixRowBadWord,
                    $"The row '{line}' sets nothing. A row is a line and its settings: {line} volume -3dB pan 20L.",
                    IsError: false));
            rows.Add(new Row(line, span, strip) { VolumeValue = volumeAt, PanValue = panAt, PanKey = panKeyAt, SwitchWord = switchAt, Start = head.Span.Start, End = rowEnd });
        }
        return rows;
    }

    private static double? ReadVolume(MixDeclarationSyntax.Word value, List<Problem> found)
    {
        var m = VolumeValue.Match(value.Text);
        if (!m.Success)
        {
            found.Add(new Problem(value.Span, DiagnosticCodes.MixSettingBadValue,
                $"'{value.Text}' is not a level. 'volume' takes a number of dB glued to its unit, "
                + "spelled dB: volume -3dB, volume +2.5dB, volume 0dB.", IsError: true));
            return null;
        }
        double db = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * (m.Groups[1].Value == "-" ? -1 : 1);
        if (db < MixPlan.MinDb || db > MixPlan.MaxDb)
        {
            found.Add(new Problem(value.Span, DiagnosticCodes.MixSettingBadValue,
                $"'{value.Text}' is off the fader: a level runs from {SpellVolume(MixPlan.MinDb)} (silent) to "
                + $"{SpellVolume(MixPlan.MaxDb)}.", IsError: true));
            return null;
        }
        return db;
    }

    private static double? ReadPan(MixDeclarationSyntax.Word value, List<Problem> found)
    {
        if (value.Text == PanCenter)
            return 0;
        var m = PanValue.Match(value.Text);
        if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            && n is >= 1 and <= 100)
            return (m.Groups[2].Value == "L" ? -1 : 1) * n / 100.0;
        found.Add(new Problem(value.Span, DiagnosticCodes.MixSettingBadValue,
            $"'{value.Text}' is not a place. 'pan' takes 1-100 toward a speaker, glued to L or R - pan 20L, "
            + "pan 100R - or pan C for the middle.", IsError: true));
        return null;
    }

    /// <summary><paramref name="mix"/>'s rows laid over <paramref name="base"/>.</summary>
    internal static MixPlan Read(MixDeclarationSyntax mix, MixPlan @base, string? name)
    {
        var plan = new MixPlan(name, [.. @base.Rows]);
        foreach (var row in Rows(mix, out _))
            if (!row.Strip.IsEmpty)
                plan = plan.With(row.Line, row.Strip, name);
        return plan;
    }

    /// <summary>Every named top-level mix, in document order.</summary>
    internal static IReadOnlyList<MixDeclarationSyntax> NamedDeclarations(SyntaxNode root) =>
        [.. TopLevelNodes.OfRoot<MixDeclarationSyntax>(root).Where(m => m.NameToken != null && m.IsBlock)];

    /// <summary>The names a score can reference and the preview can choose, each once, in document order.</summary>
    public static IReadOnlyList<string> Names(SyntaxNode root) =>
        [.. NamedDeclarations(root).Select(m => m.NameToken!.Text).Distinct(StringComparer.Ordinal)];

    /// <summary>A name no mix of the file has, for one the mixer writes: <paramref name="like"/>
    /// with its trailing digits counted on — <c>mix</c> gives <c>mix1</c>, then <c>mix2</c>;
    /// <c>stage</c> (a mix copied) <c>stage2</c>, <c>stage2</c> <c>stage3</c>.</summary>
    public static string FreeName(SyntaxNode root, string like = Keyword)
    {
        var taken = new HashSet<string>(Names(root), StringComparer.Ordinal);
        string stem = like.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (stem.Length == 0)
            stem = Keyword;
        // (a copy counts on from the number it was copied from; a first copy is the second of its name)
        int from = stem.Length < like.Length && int.TryParse(like[stem.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            ? n + 1
            : stem == Keyword ? 1 : 2;
        for (int i = from; ; i++)
            if (!taken.Contains(stem + i.ToString(CultureInfo.InvariantCulture)))
                return stem + i.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Resolves a score reference's name to its declaration, or says there is none.</summary>
    internal static bool TryResolve(SyntaxNode root, MixDeclarationSyntax reference,
        out MixDeclarationSyntax? declaration, out Problem? problem)
    {
        declaration = null;
        problem = null;
        if (reference.NameToken is not { } nameToken)
            return false;
        string name = nameToken.Text;
        var declarations = NamedDeclarations(root);
        declaration = declarations.FirstOrDefault(d => d.NameToken!.Text == name);
        if (declaration != null)
            return true;
        var declared = Names(root);
        problem = new Problem(nameToken.Span, DiagnosticCodes.UnknownMixName,
            $"No mix is named '{name}'." + (declared.Count > 0
                ? " Declared: " + string.Join(", ", declared) + "."
                : $" Declare one at the top level: mix {name} {{ melody volume -3dB }}."),
            IsError: true);
        return false;
    }

    /// <summary>The named mix alone, as <c>lysc --mix NAME</c> and the preview's choice ask for
    /// it; null when no mix has the name.</summary>
    public static MixPlan? Named(SyntaxNode root, string name)
    {
        var declaration = NamedDeclarations(root).FirstOrDefault(d => d.NameToken!.Text == name);
        return declaration != null ? Read(declaration, MixPlan.Empty, name) : null;
    }

    /// <summary>
    /// The plan a score's mix item asks for: <c>mix NAME</c> the named mix; <c>mix NAME { … }</c>
    /// that with the item's rows laid over it. A name that resolves to nothing, and an item with
    /// no name (refused: every mix has a name), is no mix — <see cref="MixPlan.Empty"/>.
    /// </summary>
    internal static MixPlan ReadReference(SyntaxNode root, MixDeclarationSyntax reference)
    {
        if (reference.NameToken is not { } nameToken || !TryResolve(root, reference, out var declaration, out _))
            return MixPlan.Empty;
        var plan = Read(declaration!, MixPlan.Empty, nameToken.Text);
        return reference.IsBlock ? Read(reference, plan, plan.Name) : plan;
    }

    /// <summary>The mix a score sounds with: the one its item names (the LAST, like every
    /// repeated single-value setting); with no item, none — every line as written. There is no
    /// mix of the file's own (owner's decision 2026-11-28: every mix has a name, and a score that
    /// names none sounds as written).</summary>
    public static MixPlan ResolveFor(SyntaxNode root, RenderSpec? spec)
        => spec?.MixRef is { } reference ? ReadReference(root, reference) : MixPlan.Empty;

    /// <summary>The mix a score is HEARD with when <paramref name="mixName"/> is chosen over its
    /// own (the preview's choice, <c>lysc --mix</c>): that named mix alone; no mix at all for
    /// <see cref="DefaultChoice"/>; the score's own (<see cref="ResolveFor"/>) when no name is
    /// given or no mix has it.</summary>
    public static MixPlan Heard(SyntaxNode root, RenderSpec? spec, string? mixName)
        => mixName == DefaultChoice ? MixPlan.Empty
            : (string.IsNullOrEmpty(mixName) ? null : Named(root, mixName)) ?? ResolveFor(root, spec);

    /// <summary>The choice that is no mix: every line as written, heard in place of the score's
    /// own — the first entry of the preview's list, as the unnamed score's is. No mix can be
    /// named so (a name is an identifier).</summary>
    public const string DefaultChoice = "(Default)";

    /// <summary>The name among a playback's tracks of the line a row names: a part's own, a
    /// chord track's with <c> (chords)</c> after it (the MIDI's track names), a voice's part;
    /// null for the recording and the score.</summary>
    public static string? TrackOf(MixLine line) => line.Kind switch
    {
        MixLineKind.Part or MixLineKind.Voice => line.Name,
        MixLineKind.Chords => line.Name + ChordsTrackTail,
        _ => null,
    };

    private const string ChordsTrackTail = " (chords)";

    /// <summary><see cref="TrackOf"/> read backwards — the line a mixer's strip is: a
    /// <paramref name="kind"/> (<c>part</c>, <c>chords</c>, <c>voice</c>, <c>recording</c>,
    /// <c>score</c>, as a playback's answer spells them — the line's kind, not the row's word:
    /// the recording's row is written <c>audio</c>) and, for the first three, the track's
    /// name (a part's strip whose track ends in <c> (chords)</c> is that chord track's; none is
    /// the unnamed one's). Null for a kind no mix has.</summary>
    public static MixLine? LineOf(string? kind, string? track)
    {
        bool none = string.IsNullOrEmpty(track);
        return kind switch
        {
            "score" => MixLine.Score,
            "recording" => MixLine.Recording,
            "voice" => new MixLine(MixLineKind.Voice, none ? SyntaxFacts.UnnamedPartName : track!),
            "chords" when none => new MixLine(MixLineKind.Chords, SyntaxFacts.UnnamedChordsName),
            "chords" => new MixLine(MixLineKind.Chords,
                track!.EndsWith(ChordsTrackTail, StringComparison.Ordinal) ? track[..^ChordsTrackTail.Length] : track),
            "part" when none => new MixLine(MixLineKind.Part, SyntaxFacts.UnnamedPartName),
            "part" when track!.EndsWith(ChordsTrackTail, StringComparison.Ordinal)
                => new MixLine(MixLineKind.Chords, track[..^ChordsTrackTail.Length]),
            "part" => new MixLine(MixLineKind.Part, track!),
            _ => null,
        };
    }
}
