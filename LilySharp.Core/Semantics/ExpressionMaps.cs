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
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>One MIDI message an expression map sends to call up a technique: a keyswitch (a note: status 0x90, the key, its
/// velocity), a controller (0xB0, the number, the value) or a program change (0xC0, the program, 0).</summary>
public readonly record struct MapAction(int Status, int Data1, int Data2)
{
    public static MapAction Key(int key, int velocity = 100) => new(0x90, key, velocity);
    public static MapAction Cc(int controller, int value) => new(0xB0, controller, value);
    public static MapAction Program(int program) => new(0xC0, program, 0);
}

/// <summary>A sound of an expression map: the techniques that call it up together (Lily#'s names — <c>staccato</c>, <c>pizz</c>,
/// <c>natural</c> — or a library's, as <c>@tech("…")</c> names them), what it sends, and the channel it moves the notes to (0–15;
/// null: the part's own).</summary>
/// <param name="Name">Its name, for the reader: the techniques written, or the library's own.</param>
/// <param name="Techniques">Lily#'s technique names it answers to (<see cref="ExpressionMaps.Techniques"/>), all of them at once.</param>
/// <param name="LibraryNames">The library's names it answers to, by <c>@tech("…")</c> (matched with case and spacing ignored).</param>
public sealed record MapSlot(string Name, IReadOnlyList<string> Techniques, IReadOnlyList<string> LibraryNames, IReadOnlyList<MapAction> Actions, int? Channel);

/// <summary>An expression map read: the sound it is for, how the dynamics are played, and its sounds.</summary>
/// <param name="Target">What it is for, as written: <c>"HALion Sonic/Solo Violin"</c> (one sound) or <c>"HALion Sonic"</c> (all
/// of an instrument's).</param>
/// <param name="Dynamics"><c>velocity</c> (the default: the notes' velocities alone) or <c>cc N</c> — the dynamics as a curve on
/// that controller too.</param>
/// <param name="From">The Cubase <c>.expressionmap</c> it is read from, as written; null for one written whole in the book.</param>
public sealed record ExpressionMap(string Target, string Dynamics, IReadOnlyList<MapSlot> Slots, string? From = null);

/// <summary>
/// The <c>expression "TARGET" [from "FILE.expressionmap"] { … }</c> blocks (owner's decisions 2026-12-01; Suonatore
/// docs/expression-design.md): what a VST3 sound does with the score's techniques. Rows:
/// <list type="bullet">
/// <item><c>dynamics velocity</c> | <c>dynamics cc N</c>;</item>
/// <item><c>TECHNIQUE [+ TECHNIQUE…] ACTION…</c> — the techniques that call a sound up together (a Lily# name, or a library's in
/// quotes, <c>"Leg Agile"</c>), and what it sends: <c>key N|NOTE [vel V]</c> (a keyswitch; a note name read with C3 = 60, as
/// Steinberg's instruments show it), <c>cc N V</c>, <c>program P</c>, <c>channel C</c> (1–16: the notes move there).</item>
/// </list>
/// With <c>from</c>, the sounds of a Cubase expression map (<see cref="ExpressionMapFile"/>) come first and the block's rows replace
/// those of the same techniques or add to them. Lily# hands each part the map for its <c>sound</c> (<see cref="For"/>) and each note
/// the sound its techniques call up (Playback.LinkSong); Suonatore plays it.
/// </summary>
public static class ExpressionMaps
{
    /// <summary>The word that opens an expression map.</summary>
    public const string Keyword = "expression";
    /// <summary>The word before the Cubase file a map is read from.</summary>
    public const string FromWord = "from";

    /// <summary>The technique of a note no other technique is on: always on, so a sound for it alone is the one a note with
    /// nothing else takes.</summary>
    public const string Natural = "natural";
    /// <summary>The technique of a note under a slur.</summary>
    public const string Legato = "legato";
    /// <summary>The technique of a tremolo note (<c>c2:32</c>).</summary>
    public const string Tremolo = "tremolo";

    /// <summary>The techniques Lily# names: <c>natural</c>, <c>legato</c>, <c>tremolo</c>, each articulation's canonical name
    /// (<see cref="ArticulationRegistry"/>) and each playing-technique word but those that end a line
    /// (<see cref="PlayingTechniques"/>: <c>pizz</c>, <c>conSord</c>, …).</summary>
    public static IReadOnlyList<string> Techniques { get; } =
    [
        Natural, Legato, Tremolo,
        .. ArticulationRegistry.Names.GroupBy(ArticulationRegistry.Resolve).Select(g => g.First()),
        .. PlayingTechniques.Names.Where(n => PlayingTechniques.Of(n) is { Ends: false }),
    ];

    /// <summary>An articulation's name as a technique: the canonical one of its kind (<c>@harmonic</c> is <c>flageolet</c>).</summary>
    public static string? TechniqueOf(ArticulationType type) => type == ArticulationType.None ? null : CanonicalByType.GetValueOrDefault(type);

    private static readonly Dictionary<ArticulationType, string> CanonicalByType =
        ArticulationRegistry.Names.GroupBy(ArticulationRegistry.Resolve).ToDictionary(g => g.Key, g => g.First());

    /// <summary>A technique written by any of its names (<c>harmonic</c> is <c>flageolet</c>), or null when it is none.</summary>
    public static string? TechniqueNamed(string name) =>
        Techniques.Contains(name) ? name : TechniqueOf(ArticulationRegistry.Resolve(name));

    /// <summary>The names libraries give Lily#'s techniques (Cubase 15's and Dorico's <c>pt.</c> ids, and the words their maps
    /// use) — how a Cubase map's sounds are matched to the score. A name is compared with its case, its punctuation and a
    /// parenthesised tail left out (<c>Legato (Vel E R)</c> is <c>legato</c>).</summary>
    public static IReadOnlyDictionary<string, string[]> LibraryNamesOf { get; } = new Dictionary<string, string[]>(LibraryNamePairs(), StringComparer.Ordinal);

    private static KeyValuePair<string, string[]>[] LibraryNamePairs() =>
    [
        new(Natural, ["pt.natural", "pt.ordinario", "natural", "normal", "ordinary", "sustain", "sus", "long", "arco", "ord"]),
        new(Legato, ["pt.legato", "legato", "leg", "slur", "slurred"]),
        new(Tremolo, ["pt.tremolo", "tremolo", "trem"]),
        new("staccato", ["pt.staccato", "staccato", "stacc", "stac"]),
        new("staccatissimo", ["pt.staccatissimo", "staccatissimo"]),
        new("tenuto", ["pt.tenuto", "tenuto", "ten"]),
        new("accent", ["pt.accent", "accent", "acc"]),
        new("marcato", ["pt.marcato", "marcato", "marc"]),
        new("portato", ["pt.portato", "portato"]),
        new("trill", ["pt.trill", "trill", "tr"]),
        new("flageolet", ["pt.harmonic", "pt.naturalHarmonic", "harmonic", "harmonics", "flageolet"]),
        new("snapPizz", ["pt.snapPizzicato", "pt.bartokPizzicato", "snap pizz", "bartok pizz", "bartok"]),
        .. PlayingTechniques.Names.Select(n => PlayingTechniques.Of(n)!).Where(t => !t.Ends)
            .Select(t => new KeyValuePair<string, string[]>(t.Name, [.. t.MapNames.Select(a => a.StartsWith("pt.", StringComparison.Ordinal) ? a : Plain(a))])),
    ];

    /// <summary>The Lily# technique a library's name is, or null (<see cref="LibraryNamesOf"/>).</summary>
    public static string? TechniqueOfLibraryName(string name)
    {
        if (name.StartsWith("pt.", StringComparison.Ordinal) && !name.StartsWith("pt.user.", StringComparison.Ordinal))
            return LibraryNamesOf.FirstOrDefault(kv => kv.Value.Contains(name, StringComparer.Ordinal)).Key;
        var plain = Plain(name);
        if (plain.Length == 0)
            return null;
        return LibraryNamesOf.FirstOrDefault(kv => kv.Value.Any(a => !a.StartsWith("pt.", StringComparison.Ordinal) && a == plain)).Key;
    }

    /// <summary>A name as names are compared: lower case, a parenthesised tail and the punctuation left out, the spaces one.</summary>
    public static string Plain(string name)
    {
        int paren = name.IndexOf('(');
        var s = (paren > 0 ? name[..paren] : name).ToLowerInvariant();
        var chars = s.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>One thing wrong in a block, where it stands.</summary>
    public readonly record struct Problem(TextSpan Span, string Code, string Message);

    /// <summary>The map a block writes (null with no target), and what is wrong in it. A <c>from</c> file is not read here
    /// (<see cref="WithFile"/>): the block's own rows alone.</summary>
    public static ExpressionMap? Read(ExpressionDeclarationSyntax decl, out List<Problem> problems)
    {
        problems = [];
        var words = decl.Words;
        string dynamics = "velocity";
        var slots = new List<MapSlot>();
        bool dynamicsSeen = false;
        int i = 0;
        while (i < words.Count)
        {
            var w = words[i];
            if (w.Text == "dynamics")
            {
                if (i + 1 < words.Count && words[i + 1].Text == "velocity")
                {
                    dynamics = "velocity";
                    i += 2;
                }
                else if (i + 2 < words.Count && words[i + 1].Text == "cc" && Number(words[i + 2].Text) is int cc && cc is >= 0 and <= 127)
                {
                    dynamics = "cc " + cc.ToString(CultureInfo.InvariantCulture);
                    i += 3;
                }
                else
                {
                    problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowBadWord,
                        "'dynamics' is followed by how they are played: dynamics cc 11 (a controller, 0-127) or dynamics velocity."));
                    i++;
                }
                if (dynamicsSeen)
                    problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowTwice, "The dynamics are written twice in this map; the last one is read."));
                dynamicsSeen = true;
                continue;
            }
            // The techniques: NAME [+ NAME …], a name glued to its '+' or not.
            var techniques = new List<string>();
            var library = new List<string>();
            int rowStart = i;
            bool bad = false;
            while (i < words.Count)
            {
                foreach (var part in SplitPlus(words[i].Text))
                {
                    if (part.Length == 0)
                        continue;
                    if (part.Length >= 2 && part[0] == '"' && part[^1] == '"')
                        library.Add(part[1..^1]);
                    else if (TechniqueNamed(part) is { } t)
                        techniques.Add(t);
                    else
                    {
                        problems.Add(new(words[i].Span, DiagnosticCodes.ExpressionRowBadWord,
                            $"'{part}' is no technique: a row is the techniques and what they send - natural key 24, staccato key C0, "
                            + "pizz + conSord key E0, \"Leg Agile\" key C#0 (Lily#'s techniques: natural, legato, tremolo, the articulations "
                            + "and the playing-technique words; a library's own in quotes, as @tech(\"…\") names it)."));
                        bad = true;
                    }
                }
                bool joins = words[i].Text.EndsWith('+') || (i + 1 < words.Count && words[i + 1].Text.StartsWith('+'));
                i++;
                if (!joins)
                    break;
            }
            // What they send.
            var actions = new List<MapAction>();
            int? channel = null;
            while (i < words.Count && IsActionWord(words[i].Text))
            {
                var a = words[i];
                string? Next(int k) => i + k < words.Count ? words[i + k].Text : null;
                switch (a.Text)
                {
                    case "key" when Next(1) is { } k && KeyNumber(k) is int key:
                        if (Next(2) != "vel")
                        {
                            actions.Add(MapAction.Key(key));
                            i += 2;
                        }
                        else if (Next(3) is { } v && Number(v) is int vel && vel is >= 1 and <= 127)
                        {
                            actions.Add(MapAction.Key(key, vel));
                            i += 4;
                        }
                        else
                        {
                            problems.Add(new(words[i + 2].Span, DiagnosticCodes.ExpressionRowBadWord,
                                "'vel' gives a keyswitch its velocity, 1-127: key C0 vel 100."));
                            actions.Add(MapAction.Key(key));
                            i += Next(3) != null && !IsActionWord(Next(3)!) ? 4 : 3;
                        }
                        break;
                    case "cc" when Next(1) is { } n && Number(n) is int c && c is >= 0 and <= 127 && Next(2) is { } vv && Number(vv) is int value && value is >= 0 and <= 127:
                        actions.Add(MapAction.Cc(c, value));
                        i += 3;
                        break;
                    case "program" when Next(1) is { } p && Number(p) is int program && program is >= 0 and <= 127:
                        actions.Add(MapAction.Program(program));
                        i += 2;
                        break;
                    case "channel" when Next(1) is { } ch && Number(ch) is int chn && chn is >= 1 and <= 16:
                        channel = chn - 1;
                        i += 2;
                        break;
                    default:
                        problems.Add(new(a.Span, DiagnosticCodes.ExpressionRowBadWord, a.Text switch
                        {
                            "key" => "'key' is followed by a keyswitch: a MIDI note number 0-127 or a note name, C3 = 60 (key 24, key C0, key C#-1), and its velocity if it needs one (key C0 vel 100).",
                            "cc" => "'cc' is followed by the controller and its value, each 0-127: cc 32 40.",
                            "program" => "'program' is followed by the program, 0-127: program 5.",
                            "vel" => "'vel' gives a keyswitch its velocity, after it: key C0 vel 100 (1-127).",
                            _ => "'channel' is followed by the channel the notes move to, 1-16: channel 2.",
                        }));
                        i += 1;
                        break;
                }
            }
            if (bad && techniques.Count + library.Count == 0)
                continue;
            if (actions.Count == 0 && channel == null)
            {
                problems.Add(new(words[rowStart].Span, DiagnosticCodes.ExpressionRowBadWord,
                    $"'{words[rowStart].Text}' sends nothing: a technique is followed by what calls it up - key 24, key C0, cc 32 40, program 5, channel 2."));
                continue;
            }
            var name = string.Join(" + ", techniques.Concat(library.Select(l => $"\"{l}\"")));
            int same = slots.FindIndex(s => SameTechniques(s, techniques, library));
            var slot = new MapSlot(name, techniques.Distinct().ToList(), library, actions, channel);
            if (same >= 0)
            {
                problems.Add(new(words[rowStart].Span, DiagnosticCodes.ExpressionRowTwice, $"'{name}' is written twice in this map; the last one is read."));
                slots[same] = slot;
            }
            else
                slots.Add(slot);
        }
        return decl.Target is { } target ? new ExpressionMap(target, dynamics, slots, decl.From) : null;
    }

    private static bool SameTechniques(MapSlot s, List<string> techniques, List<string> library) =>
        s.Techniques.ToHashSet(StringComparer.Ordinal).SetEquals(techniques)
        && s.LibraryNames.Select(Plain).ToHashSet(StringComparer.Ordinal).SetEquals(library.Select(Plain));

    private static IEnumerable<string> SplitPlus(string word)
    {
        if (word.Length >= 2 && word[0] == '"' && word[^1] == '"')
            return [word];
        return word.Split('+');
    }

    private static bool IsActionWord(string w) => w is "key" or "cc" or "program" or "channel" or "vel";

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>A keyswitch as written: a MIDI note number (0–127) or a note name read with C3 = 60, Steinberg's (<c>C0</c> 24,
    /// <c>C#-1</c> 13, <c>Bb2</c> 58); null when it is neither.</summary>
    public static int? KeyNumber(string text)
    {
        if (Number(text) is int n)
            return n is >= 0 and <= 127 ? n : null;
        if (text.Length < 2)
            return null;
        int step = char.ToUpperInvariant(text[0]) switch { 'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11, _ => -1 };
        if (step < 0)
            return null;
        int at = 1, alter = 0;
        while (at < text.Length && text[at] is '#' or 'b')
            alter += text[at++] == '#' ? 1 : -1;
        if (!int.TryParse(text[at..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var octave))
            return null;
        int key = (octave + 2) * 12 + step + alter;
        return key is >= 0 and <= 127 ? key : null;
    }

    /// <summary>The map with its <c>from</c> file's sounds: the file's first, then the block's rows — a row for the same techniques
    /// as a sound of the file replaces it. <paramref name="read"/> gives the file's text by the path written (null: not found);
    /// the problem says what went wrong (null when nothing did).</summary>
    public static ExpressionMap WithFile(ExpressionMap map, Func<string, string?> read, out string? problem)
    {
        problem = null;
        if (map.From is not { } from)
            return map;
        var text = read(from);
        if (text == null)
        {
            problem = $"The expression map file \"{from}\" is not found (beside the book, or in the library).";
            return map;
        }
        var file = ExpressionMapFile.Read(text, out problem);
        if (file == null)
            return map;
        var slots = file.ToList();
        foreach (var own in map.Slots)
        {
            int same = slots.FindIndex(s => SameTechniques(s, [.. own.Techniques], [.. own.LibraryNames]));
            if (same >= 0)
                slots[same] = own;
            else
                slots.Add(own);
        }
        return map with { Slots = slots };
    }

    /// <summary>A key as a map writes it: the note name read with C3 = 60 (<see cref="KeyNumber"/>'s), sharps for the black keys
    /// (24 is <c>C0</c>, 13 <c>C#-1</c>).</summary>
    public static string KeyName(int key)
    {
        string[] names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
        return names[key % 12] + (key / 12 - 2).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The map written as a block of Lily#'s own, <c>from</c> left out — what the quick fix writes over an
    /// <c>expression … from "….expressionmap"</c> (owner's decision 2026-12-01: a Cubase map brought into the book as text one can
    /// read and change, not embedded as its XML). One row a sound, in the map's order; a library's sound named in a comment when its
    /// name says more than its techniques. A sound that sends nothing (a file's plain <c>Normal</c> slot) is a comment: a row must
    /// send something, and a note it would take sends nothing either way. Of two sounds for the same techniques, the first (the
    /// one a note takes, <see cref="SlotFor"/>).
    /// </summary>
    public static string Write(ExpressionMap map, string indent = "  ")
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(Keyword).Append(" \"").Append(map.Target).Append("\" {\n");
        if (map.Dynamics != "velocity")
            sb.Append(indent).Append("dynamics ").Append(map.Dynamics).Append('\n');
        var written = new List<MapSlot>();
        foreach (var slot in map.Slots)
        {
            if (written.Any(w => SameTechniques(w, [.. slot.Techniques], [.. slot.LibraryNames])))
                continue;
            written.Add(slot);
            var techniques = string.Join(" + ", slot.Techniques.Concat(slot.LibraryNames.Select(l => $"\"{l.Replace('"', '\'')}\"")));
            if (techniques.Length == 0)
                continue;
            var actions = new List<string>();
            foreach (var a in slot.Actions)
                actions.Add((a.Status & 0xF0) switch
                {
                    0x90 => $"key {KeyName(a.Data1)}" + (a.Data2 != 100 ? $" vel {a.Data2.ToString(CultureInfo.InvariantCulture)}" : ""),
                    0xB0 => $"cc {a.Data1.ToString(CultureInfo.InvariantCulture)} {a.Data2.ToString(CultureInfo.InvariantCulture)}",
                    _ => $"program {a.Data1.ToString(CultureInfo.InvariantCulture)}",
                });
            if (slot.Channel is int ch)
                actions.Add($"channel {(ch + 1).ToString(CultureInfo.InvariantCulture)}");
            bool named = slot.Name.Length > 0 && Plain(slot.Name) != Plain(techniques);
            sb.Append(indent);
            if (actions.Count == 0)
                sb.Append("// ").Append(techniques).Append(": sends nothing").Append(named ? $" ({slot.Name})" : "");
            else
                sb.Append(techniques).Append(' ').Append(string.Join(' ', actions)).Append(named ? $"   // {slot.Name}" : "");
            sb.Append('\n');
        }
        return sb.Append('}').ToString();
    }

    /// <summary>The file's maps, in the order they stand (a book's own before those its <c>using</c>s bring: they are appended).</summary>
    public static IReadOnlyList<ExpressionMap> Of(SyntaxNode root)
    {
        var maps = new List<ExpressionMap>();
        foreach (var decl in root.ChildNodes().OfType<ExpressionDeclarationSyntax>())
            if (Read(decl, out _) is { } map)
                maps.Add(map);
        return maps;
    }

    /// <summary>The map for a part whose <c>sound</c> is <paramref name="sound"/> (<c>"PLUGIN/SOUND"</c>): one written for that
    /// sound before one for its instrument alone (<c>"PLUGIN"</c>); of two for the same, the first (the book's own wins over a
    /// <c>using</c>'s). Null with no sound or no map for it. Names are matched as written, case and all.</summary>
    public static ExpressionMap? For(IReadOnlyList<ExpressionMap> maps, string? sound)
    {
        if (string.IsNullOrEmpty(sound))
            return null;
        int slash = sound.IndexOf('/');
        string plugin = slash < 0 ? sound : sound[..slash];
        return maps.FirstOrDefault(m => m.Target == sound) ?? maps.FirstOrDefault(m => m.Target == plugin);
    }

    /// <summary>The sound of <paramref name="map"/> a note plays: of those whose techniques are all on — <paramref name="on"/>
    /// (Lily#'s; <c>natural</c> always) and <paramref name="tech"/> (the <c>@tech("…")</c> held, matched to a sound's library
    /// names) — the one with the most; of two alike, the first. -1 when none is.</summary>
    public static int SlotFor(ExpressionMap map, IReadOnlySet<string> on, string? tech)
    {
        int best = -1, bestScore = -1;
        string? plainTech = tech != null ? Plain(tech) : null;
        for (int s = 0; s < map.Slots.Count; s++)
        {
            var slot = map.Slots[s];
            int score = 0;
            bool fits = true;
            foreach (var t in slot.Techniques)
            {
                if (t == Natural)
                    continue;
                if (!on.Contains(t)) { fits = false; break; }
                score++;
            }
            if (fits)
                foreach (var l in slot.LibraryNames)
                {
                    if (plainTech == null || Plain(l) != plainTech) { fits = false; break; }
                    score++;
                }
            if (fits && score > bestScore)
            {
                best = s;
                bestScore = score;
            }
        }
        return best;
    }
}
