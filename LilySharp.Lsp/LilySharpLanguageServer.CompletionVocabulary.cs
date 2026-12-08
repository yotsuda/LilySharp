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
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core;
using LilySharp.Core.Editing;
using LilySharp.Lsp.Protocol;
using StreamJsonRpc;
using LilySharp.Core.Syntax;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Music;
using LilySharp.Core.Rendering;
using SkiaSharp;
using LspRange = LilySharp.Lsp.Protocol.Range;
using LspDiagnosticSeverity = LilySharp.Lsp.Protocol.DiagnosticSeverity;
using CoreDiagnosticSeverity = LilySharp.Core.Syntax.DiagnosticSeverity;
using CoreDiagnostic = LilySharp.Core.Syntax.Diagnostic;

namespace LilySharp.Lsp;

public sealed partial class LilySharpLanguageServer
{
    // ========== Completion vocabulary ==========

    // (A chord is written as it prints, so there is no ':' to complete after.)

    /// <summary>
    /// Completions for a <c>form { … }</c> block: everything a form body can hold, and
    /// nothing else — the document's section names (plain and silent <c>~Name</c>), the
    /// repeat block (<c>|:</c> <c>:|</c> <c>:|:</c> <c>:|*N</c>), the volta endings
    /// (<c>[1. …]</c>), the navigation marks (segno / coda / to coda / D.C. / D.S. …),
    /// the engraved barlines (<c>||</c> <c>|.</c> <c>!</c>), <c>break</c> / <c>noBreak</c> /
    /// <c>pageBreak</c> / <c>noPageBreak</c> and custom text (<c>_"…"</c>). Deliberately offers NO note names — the form is a
    /// playing order of sections, not music.
    /// </summary>
    /// <remarks>
    /// THE LIST IS THE PARSER'S (Parser.Form.cs ParseFormItem, GRAMMAR.md StructureItem),
    /// and FormCompletionTests compiles every plain item into a form to prove it. Until
    /// 2026-09-02 it was short of <c>:|:</c>, the count, the three engraved barlines and
    /// break/noBreak, and read alphabetically (VS Code sorts by label when no sortText is
    /// given), so the repeat bars sat under the section names. The groups now sort in the
    /// order a writer reaches for them: sections, silent sections, repeat, endings,
    /// navigation, barlines, breaks, text.
    /// <para>
    /// ⚠️ A repeat bar the writer has STARTED TYPING is replaced, not appended to. <c>|</c>
    /// and <c>:</c> are not word characters, so the editor's own replace range is empty
    /// there and accepting <c>|:</c> after a typed <c>|</c> wrote <c>||:</c>. When
    /// <paramref name="offset"/> and <paramref name="position"/> are given, every operator
    /// item carries a TextEdit over the run of <c>|</c> <c>:</c> <c>*</c> <c>.</c> <c>!</c>
    /// characters before the caret.
    /// </para>
    /// </remarks>
    internal static CompletionList GetFormCompletions(string text, int offset = -1, Position? position = null)
    {
        var items = new System.Collections.Generic.List<CompletionItem>();

        // The run of barline characters before the caret — the thing an operator item
        // replaces. Null when the caret follows a word or a space (nothing to replace) or
        // when the caller gave no position (the range cannot be expressed).
        var operatorRange = BarSignRunBefore(text, offset, position);

        CompletionItem Item(string label, string detail, CompletionItemKind kind, string sort,
            string? insert = null)
        {
            string newText = insert ?? label;
            return new CompletionItem
            {
                Label = label,
                InsertText = newText,
                Kind = kind,
                Detail = detail,
                SortText = sort,
                FilterText = label,
                TextEdit = kind == CompletionItemKind.Operator && operatorRange is not null
                    ? new TextEdit { Range = operatorRange, NewText = newText }
                    : null,
            };
        }
        CompletionItem Snippet(string label, string insert, string detail, string sort) => new()
        {
            Label = label,
            InsertText = insert,
            InsertTextFormat = InsertTextFormat.Snippet,
            Kind = CompletionItemKind.Snippet,
            Detail = detail,
            SortText = sort,
            FilterText = label,
        };

        // Section names declared anywhere in the document (in declaration order,
        // deduplicated) — these are what a form plays. Plain reference, then the silent
        // form (~Name = render, no rehearsal label) — one per section, so the ~ prefix is
        // never offered on its own. (A trailing ' or , shifts the octave of that play; it
        // is typed after the name and not offered as a second row per section.)
        var sections = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (Match m in SectionRefRegex().Matches(text))
        {
            var name = m.Groups[1].Value;
            if (seen.Add(name))
                sections.Add(name);
        }
        for (int i = 0; i < sections.Count; i++)
            items.Add(Item(sections[i], "Section", CompletionItemKind.Reference, $"0{i:D3}"));
        for (int i = 0; i < sections.Count; i++)
            items.Add(Item("~" + sections[i], "Silent section (renders, no rehearsal label)",
                CompletionItemKind.Reference, $"1{i:D3}"));

        // The bar signs, in the order the step keys walk them (NoteStepper.FormBarlineWalk, the
        // owner's order 2026-10-24): the double, the repeat block — |: … :| with its endings
        // between the bars and the count on the closing bar (:|*N, default 2) — then the final
        // and the dotted. (A section's music writes the same signs: RepeatSignItems.) (A plain `|` is an inert divider and is not
        // offered.)
        items.Add(Item("||", "Double barline", CompletionItemKind.Operator, "2a"));
        items.Add(Item("|:", "Repeat start — |: … :|", CompletionItemKind.Operator, "2b"));
        items.Add(Item(":|", "Repeat end (:|*3 to play three times)", CompletionItemKind.Operator, "2c"));
        // The counted close right after the plain one (owner's request 2026-10-24).
        items.Add(Snippet(":|*3", ":|*${1:3}", "Repeat end played N times", "2d"));
        items.Add(Item(":|:", "Repeat end and the next repeat's start, back to back", CompletionItemKind.Operator, "2e"));
        items.Add(Item("|.", "Final barline", CompletionItemKind.Operator, "2f"));
        items.Add(Item("!", "Dotted barline", CompletionItemKind.Operator, "2g"));
        items.Add(Snippet("[1. ]", "[1. $0]", "1st ending (volta bracket)", "3a"));
        items.Add(Snippet("[2. ]", "[2. $0]", "2nd ending (volta bracket)", "3b"));
        items.Add(Snippet("[3. ]", "[3. $0]", "3rd ending (volta bracket)", "3c"));
        items.Add(Snippet("[1-2. ]", "[${1:1-2}. $0]", "Multi-pass ending, e.g. [1-2. …] or [1,3. …]", "3d"));

        // Navigation marks placed between sections — BARE words, read from the compiler's
        // list (the music popup offers the same ten).
        items.AddRange(NavigationMarkItems("4"));

        // The system-break directives, then custom text.
        items.Add(Item("break", "Force a system break here", CompletionItemKind.Keyword, "6a"));
        items.Add(Item("noBreak", "Forbid a system break here", CompletionItemKind.Keyword, "6b"));
        items.Add(Item("pageBreak", "Force a page break here (and the system break with it)", CompletionItemKind.Keyword, "6c"));
        items.Add(Item("noPageBreak", "Forbid a page break here", CompletionItemKind.Keyword, "6d"));
        items.Add(Snippet("_\"\"", "_\"$0\"", "Custom text annotation (glued: _\"text\")", "7"));

        return new CompletionList { Items = items.ToArray() };
    }

    // Most-reached-for first, which is not alphabetical; SortText preserves it. A property the
    // compiler grows and this array has not heard of sorts to the end rather than vanishing.
    private static readonly string[] PartPropertyOrder =
    {
        "clef", "instrument", "tuning", "octave", "transpose",
        "transposition", "range", "pitch", "pedal", "midiInstrument", "midiChannel", "sound", "beaming",
    };

    // Prose per property, and whether the editor has a VALUE list to enumerate for it.
    // ⚠️ Values must be true only where a value context actually exists — AfterClef,
    // AfterInstrument, AfterPitch, AfterMidiInstrument, AfterTuning, AfterTransposePitch,
    // AfterTransposition. It is false for `octave` because the
    // part-header `octave` takes a NUMBER (the AfterOctave context is gated to the top-level directive),
    // and false for `pedal`, which has no value context at
    // all. Setting it re-opens suggestions onto whatever list is general to the position,
    // which is worse than not offering to help.
    // ⚠️ Where a description NAMES a vocabulary it is joined from the compiler's list, not
    // typed out. A description is the one place a wrong word costs nothing to write and is
    // never noticed — `octave` advertised `absolute | relative` here for as long as those words
    // did nothing, and went on advertising them for a day after they became an ERROR.
    // A count is a copy of a list too, so `clef` states its two sizes from the two lists.
    //
    // ★★★ THE RULE these strings obey, and which CompletionVocabularyTests enforces:
    // ANYTHING IN PARENTHESES OR BACKTICKS IS SOMETHING THE WRITER MAY TYPE, and is compiled
    // to prove it. Ordinary prose is free — which is why `octave` mentions absolute/relative in
    // running text and NOT in the parentheses where it used to offer them. The rule is worth
    // the small awkwardness because it is the exact shape the old description broke.
    private static readonly System.Collections.Generic.Dictionary<string, (string Detail, bool Values)>
        PartPropertyDetails = new()
        {
            ["clef"] = ($"Clef — {LanguageVocabulary.PartClefNames.Count} names in a part header, "
                        + $"{LanguageVocabulary.ClefNames.Count} inside music", true),
            ["instrument"] = ("Instrument preset — sets the clef, tuning and MIDI sound defaults", true),
            ["tuning"] = ($"Tab tuning ({string.Join("/", LanguageVocabulary.TuningNames)})", true),
            ["octave"] = ("Base octave for this part — a whole number, e.g. `octave 3`. "
                          + "The words absolute and relative belong to the TOP-LEVEL octave "
                          + "directive and a part header refuses them", false),
            ["transpose"] = ("Move this part: a number of semitones, e.g. `transpose -2`, `transpose +6 flat`, or a target pitch, e.g. `transpose d`, `transpose bes,`", true),
            ["transposition"] = ("What the part sounds against what it writes — the pitch a written middle C sounds, "
                                 + "e.g. `transposition bes`, `transposition bes,`, or an octave marker "
                                 + $"({string.Join("/", LanguageVocabulary.TranspositionMarkers)}); replaces the preset's", true),
            ["range"] = ("The lowest and highest pitch the part sounds, e.g. `range d, bes''` — a note outside it is warned; "
                         + "replaces the preset's range", false),
            ["pitch"] = ($"How this part's notes are typed for a transposing instrument ({string.Join("/", LanguageVocabulary.PitchModes)}) — overrides the top-level directive", true),
            ["pedal"] = ($"Piano pedal style ({string.Join("/", LanguageVocabulary.PedalStyles)})", false),
            ["midiInstrument"] = ("General MIDI sound for the .mid and the preview — one of LilyPond's 128 names in quotes, "
                                  + "e.g. `midiInstrument \"flute\"`; the default is the preset's", true),
            ["midiChannel"] = ($"The MIDI channel the part plays on in the .mid and the MIDI output, {PartHeaderDefaults.FirstMidiChannel} to "
                               + $"{PartHeaderDefaults.LastMidiChannel} as a DAW numbers them — 10 is the drum kit's — e.g. `midiChannel 3`; "
                               + "without it a channel is chosen", false),
            // Values: the quotes are written and the popup re-opened between them, where Suonatore lists the sounds it has
            // (owner's request 2026-12-01: the sounds at hand as soon as `sound` is chosen, without the CodeLens).
            [PartHeaderDefaults.SoundProperty] = ("The VST3 instrument and its sound Suonatore plays the part with, written as a singer's voice is, "
                                                  + "e.g. `sound \"HALion Sonic/Solo Violin\"`; Suonatore lists the sounds at hand, and the step keys walk "
                                                  + "its saved sounds. The preview, the .mid and the exports keep the General MIDI sound", true),
            ["beaming"] = ($"How a sung part is beamed ({string.Join("/", LanguageVocabulary.BeamingModes)}) — each syllable's notes under one beam, "
                           + "every other note its own flag; without it the meter beams", true),
            // (`removeEmpty` left this table 2026-09-08 with the property: hara-kiri is the
            // score's `staff m as removeEmpty V` — GetStaffAttachNameCompletions.)
        };

    /// <summary>The property names a part { } header accepts (bare `name value`
    /// pairs plus inner sections), matching docs/GRAMMAR.md PartProperty.</summary>
    internal static CompletionList GetPartPropertyCompletions()
    {
        // ⚠️ The NAMES come from the compiler (LanguageVocabulary), not from this table. Until
        // 2026-08-19 they came from the table and it had gone wrong in both directions at once:
        // it listed six of the nine properties — `transposition`, `lines` and `pedal` were
        // simply absent, so the editor denied that three properties of the language existed —
        // and it described `octave` as taking `absolute | relative`, two words a part header has
        // never read and has REFUSED since the day before (measured: `part p { octave relative }`
        // is now an error). The list below supplies PROSE for a name; it cannot add or withhold
        // one. A property the compiler grows and this table has not been told about is still
        // offered, without a description.
        //
        // Values = the property takes a value LIST the editor can enumerate — so it is true only
        // where a value context actually exists (AfterClef, AfterInstrument, AfterPitch).
        // ⚠️ Setting it for a property with no such context re-opens suggestions onto whatever
        // the general list is, which is worse than not offering to help.
        var props = new System.Collections.Generic.List<(string Label, string? Detail, bool Values)>();
        foreach (string name in LanguageVocabulary.PartPropertiesTakingAValuePair
                     .OrderBy(n => System.Array.IndexOf(PartPropertyOrder, n) is var i && i >= 0
                         ? i : int.MaxValue))
        {
            var d = PartPropertyDetails.TryGetValue(name, out var found) ? found : (null, false);
            props.Add((name, d.Item1, d.Item2));
        }

        // `time` / `tempo` are NOT part properties — they are score-level (every part shares
        // one meter and tempo). They belong at the top level or in a section header, so they
        // are offered there, not here (LYS1026 rejects them in a part header).
        // `section` is not a property at all: it is the OTHER thing a part body holds.
        props.Add(("lyrics", "The words this part sings, named here and defined outside the part", true));
        props.Add(("section", "Inner section (file grouped by part)", true));
        return new CompletionList
        {
            Items = props.Select((p, i) => new CompletionItem
            {
                Label = p.Label,
                Kind = CompletionItemKind.Property,
                Detail = p.Detail,
                InsertTextFormat = p.Values ? InsertTextFormat.Snippet : default,
                // `midiInstrument` takes a QUOTED value: the item writes the quotes and
                // puts the caret between them, where the re-opened popup lists the names
                // (AfterMidiInstrument) — as `fonts { music "…" }` does for its key.
                InsertText = !p.Values ? null
                    : p.Label is "midiInstrument" or PartHeaderDefaults.SoundProperty ? $"{p.Label} \"$0\""
                    : $"{p.Label} $0",
                Command = p.Values
                    ? new Command { Title = "Suggest value", CommandIdentifier = "editor.action.triggerSuggest" }
                    : null,
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }


    // Prose per value, in the order a reader wants them (the two hiding modes, then the
    // default). As with ClefDetails, membership of this table decides NOTHING — the words
    // come from the compiler.
    // The step keys walk the same order (NoteStepper.StaffSelectorEdit), so both read one list.
    private static readonly string[] RemoveEmptyOrder = [.. LilySharp.Core.Editing.NoteStepper.RemoveEmptyOrder];

    private static readonly System.Collections.Generic.Dictionary<string, string> RemoveEmptyDetails = new()
    {
        ["true"] = "Hide in rest-only systems; the FIRST system keeps the staff (LP RemoveEmptyStaves)",
        ["all"] = "Hide in rest-only systems including the first (LP RemoveAllEmptyStaves)",
        ["false"] = "Never hide (default)",
    };

    /// <summary>
    /// The values valid right after the <c>removeEmpty</c> staff selector
    /// (<c>staff m as removeEmpty |</c>), READ FROM THE
    /// COMPILER. LILYPOND-REF: ly/context-mods-init.ly — RemoveEmptyStaves (keeps the first
    /// system) / RemoveAllEmptyStaves.
    /// </summary>
    /// <remarks>
    /// ⚠️ This held its own copy of the three words until 2026-08-19, and the day before that
    /// the compiler began REFUSING anything outside them. A private list was harmless while a
    /// stray word merely fell back to <c>false</c>; the moment the value is enforced, the same
    /// list one word out of date makes the editor propose text the compiler rejects. Nothing
    /// had gone wrong yet — the fix is to the shape, not to a symptom.
    /// ⚠️ The test that guarded this held its own fourth copy of the same three words, so it
    /// would have gone green through the drift it existed to catch.
    /// </remarks>
    internal static CompletionList GetRemoveEmptyCompletions()
    {
        var ordered = LanguageVocabulary.RemoveEmptyValues.OrderBy(
            n => System.Array.IndexOf(RemoveEmptyOrder, n) is var i && i >= 0 ? i : int.MaxValue);

        return new CompletionList
        {
            Items = ordered.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = RemoveEmptyDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // Prose per pitch mode. The ORDER is the compiler's (ConcertPitch.Modes: the default
    // first). Membership decides nothing — the words come from the compiler.
    private static readonly System.Collections.Generic.Dictionary<string, string> PitchModeDetails = new()
    {
        ["written"] = "The notes are typed as the player of a transposing instrument reads them; playback moves to what sounds (default)",
        ["concert"] = "The notes are typed as they sound",
    };

    // Prose per PAGE mode (a score header, a staff's `as pitch`), in ConcertPitch.PageModes' order.
    private static readonly System.Collections.Generic.Dictionary<string, string> PagePitchModeDetails = new()
    {
        ["transposed"] = "Print each transposing part in its player's key - a part sheet",
        ["concert"] = "Print each transposing part as it sounds - a conductor's score",
    };

    /// <summary>The two words after a PAGE's <c>pitch</c> — a score header, a staff's
    /// <c>as pitch</c> — read from the compiler (<c>LanguageVocabulary.PagePitchModes</c>).</summary>
    internal static CompletionList GetPagePitchModeCompletions() => new()
    {
        Items = LanguageVocabulary.PagePitchModes.Select((name, i) => new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.EnumMember,
            Detail = PagePitchModeDetails.TryGetValue(name, out var d) ? d : null,
            SortText = i.ToString(),
        }).ToArray()
    };

    /// <summary>The row of <see cref="GetTuningCompletions"/> that writes a tuning out: the one
    /// row there that is not a word of <c>Tunings.Names</c>.</summary>
    internal const string CustomTuningLabel = "\"e, a, d g b e'\"";

    /// <summary>
    /// <c>tuning |</c> in a part header (owner's request 2026-10-24): every tuning word, the
    /// families together in <see cref="LilySharp.Core.Syntax.TuningType"/>'s order (guitars, basses, the orchestral
    /// strings, banjos, ukuleles) with LilyPond's second spellings after their tuning, each with
    /// its open strings.
    /// </summary>
    internal static CompletionList GetTuningCompletions()
    {
        var words = LanguageVocabulary.TuningNames
            .OrderBy(n => LilySharp.Core.Tablature.Tunings.Parse(n))
            .ThenBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)
            .ToList();
        return new CompletionList
        {
            Items = words.Select((name, i) =>
            {
                var type = LilySharp.Core.Tablature.Tunings.Parse(name);
                string strings = string.Join(" ", LilySharp.Core.Tablature.Tunings.GetTuning(type).Select(SpellOpenString));
                string first = words.First(w => LilySharp.Core.Tablature.Tunings.Parse(w) == type);
                return new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.EnumMember,
                    Detail = first == name ? strings : $"{strings} - the same strings as {first}",
                    SortText = i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
                };
            })
            // …and last, a tuning of the writer's own: the open strings written out
            // (owner-approved 2026-11-13, grammar evaluation 3; Tunings.TryReadStrings). The
            // guitar's are the placeholder, to be typed over.
            .Append(new CompletionItem
            {
                Label = CustomTuningLabel,
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "\"${1:e, a, d g b e'}\"",
                Detail = "A tuning of your own: the open strings written out, from the highest string number (usually the lowest string) to string 1, as they sound - 4 to 8 strings",
                SortText = "99",
            }).ToArray(),
        };

        static string SpellOpenString(int midi)
            => new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }[midi % 12] + (midi / 12 - 1);
    }

    /// <summary>
    /// The values valid right after <c>pitch</c> — at the top level, in a part header and on
    /// a score header, the same two words in all three — READ FROM THE COMPILER
    /// (<c>LanguageVocabulary.PitchModes</c> = <c>ConcertPitch.Modes</c>, which the parser
    /// enforces).
    /// </summary>
    /// <remarks>
    /// ⚠️ Until 2026-09-03 the top-level <c>pitch</c> item carried the two words as a snippet
    /// CHOICE (<c>${1|concert,written|}</c>) — a private copy of the list, and one the part
    /// header and the score header never got. Now every <c>pitch</c> item inserts the keyword
    /// and re-opens the popup on this list, the shape <c>removeEmpty</c> uses.
    /// </remarks>
    internal static CompletionList GetPitchModeCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.PitchModes.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = PitchModeDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // Prose per `marks` arrangement. Membership decides nothing — the words come from the
    // compiler (LanguageVocabulary.MarkArrangements); a word this table has not been told
    // about ships with no description, which CompletionVocabularyTests turns red.
    private static readonly System.Collections.Generic.Dictionary<string, string> MarkArrangementDetails = new()
    {
        ["stacked"] = "The section label stacked over the tempo mark, each on its own anchor (LilyPond's; the default)",
        ["beside"] = "The section label at the line start with the tempo mark to its right on one line (the chart's)",
    };

    /// <summary>After <c>layout { markTempo</c>: the two arrangements, from the compiler, in
    /// its order (the default first).</summary>
    internal static CompletionList GetMarkArrangementCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.MarkArrangements.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = MarkArrangementDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // Prose per `barNumbers` policy — the same contract as the arrangements above.
    private static readonly System.Collections.Generic.Dictionary<string, string> BarNumberPolicyDetails = new()
    {
        ["lines"] = "A number at the start of every line after the first (LilyPond's; the default)",
        ["none"] = "No bar numbers at all",
        ["every"] = "A number on every Nth bar, wherever it stands: barNumbers every 4",
    };

    /// <summary>After <c>layout { barNumbers</c>: the three policies, from the compiler, in
    /// its order (the default first). <c>every</c> inserts with a count slot.</summary>
    internal static CompletionList GetBarNumberPolicyCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.BarNumberPolicies.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = BarNumberPolicyDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
                InsertTextFormat = name == BarNumberPolicy.EveryWord ? InsertTextFormat.Snippet : null,
                InsertText = name == BarNumberPolicy.EveryWord ? name + " ${1:4}" : null,
            }).ToArray()
        };
    }

    // Prose per accidental style — the same contract as the tables above.
    private static readonly System.Collections.Generic.Dictionary<string, string> AccidentalStyleDetails = new()
    {
        ["default"] = "18th-century: an accidental holds to the bar line, in its own octave (LilyPond's; the default)",
        ["modern"] = "Kurt Stone's: also cancelled in other octaves and in the next measure",
        ["modernCautionary"] = "Modern, with the accidentals it ADDS to the old standard printed in parentheses",
        ["forget"] = "Nothing is remembered: every note is read against the key signature alone",
        ["noReset"] = "The bar line resets nothing: an accidental holds until it is overridden",
    };

    // Prose per sectionLabels word and per partCombineText word — the same contract again.
    private static readonly System.Collections.Generic.Dictionary<string, string> SectionLabelDetails = new()
    {
        ["boxed"] = "The section's name in a frame above the staff (the default)",
        ["plain"] = "The name alone, no frame — what LilyPond's own SectionLabel draws",
        ["none"] = "No section names at all — the part sheet's answer (the form still plays them)",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> SectionLabelAlignDetails = new()
    {
        ["center"] = "Centred on the bar line, over the end of the bar before — LilyPond's RehearsalMark (the default)",
        ["left"] = "The left edge on the bar line, clear of the bar before — LilyPond's own SectionLabel",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> PartCombineTextDetails = new()
    {
        ["true"] = "A combinedStaff prints a2 / Solo / Solo II (LilyPond's; the default)",
        ["false"] = "A combinedStaff prints no a2 / Solo words",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> ChordQualityStyleDetails = new()
    {
        ["symbols"] = "C°, C+, Cø, C°7 and the maj7 triangle — LilyPond's own (the default)",
        ["words"] = "Cdim, Caug, Cm7♭5, Cdim7, Cmaj7 — the quality spelled out",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> MinorChordDetails = new()
    {
        ["upper"] = "Am, Am7 — an uppercase root with its m (LilyPond's; the default)",
        ["lower"] = "a, a7 — a lowercase root and no m (LilyPond's chordNameLowercaseMinor)",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> OttavaLineDetails = new()
    {
        ["dashed"] = "Dashes and a hook at the end — LilyPond's (the default)",
        ["wave"] = "A wavy line with no hook, as in old prints",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> RestStyleDetails = new()
    {
        ["default"] = "The modern quarter rest (the default)",
        ["classical"] = "A mirrored eighth rest, as in old prints — LilyPond's classical",
        ["z"] = "A z with a knob at each end, as in old French prints — LilyPond's z",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> HeadStyleDetails = new()
    {
        ["default"] = "The modern half-note head (the default)",
        ["old"] = "A 19th-century engraver's half-note head: a thick, steeply tilted oval with a thin slit",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> ClefStyleDetails = new()
    {
        ["default"] = "The modern G and F clefs (the default)",
        ["old"] = "A 19th-century engraver's G and F clefs: a smaller lower curl, the F clef's dots close together",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> TremoloBeamsDetails = new()
    {
        ["gapped"] = "The beams stop short of the stems — LilyPond's (the default)",
        ["joined"] = "The beams reach both stems, as in old prints",
    };

    /// <summary>After <c>layout { sectionLabels</c>.</summary>
    internal static CompletionList GetSectionLabelCompletions()
        => WordList(LanguageVocabulary.SectionLabelStyles, SectionLabelDetails);

    /// <summary>After <c>layout { sectionLabelAlign</c>.</summary>
    internal static CompletionList GetSectionLabelAlignCompletions()
        => WordList(LanguageVocabulary.SectionLabelAlignWords, SectionLabelAlignDetails);

    /// <summary>After <c>layout { chordQualities</c>.</summary>
    internal static CompletionList GetChordQualityStyleCompletions()
        => WordList(LanguageVocabulary.ChordQualityStyleWords, ChordQualityStyleDetails);

    /// <summary>After <c>layout { minorChords</c>.</summary>
    internal static CompletionList GetMinorChordCompletions()
        => WordList(LanguageVocabulary.MinorChordWords, MinorChordDetails);

    /// <summary>After <c>layout { ottavaLine</c>.</summary>
    internal static CompletionList GetOttavaLineCompletions()
        => WordList(Core.Semantics.OttavaLineKey.Words, OttavaLineDetails);

    /// <summary>After <c>layout { restStyle</c>.</summary>
    internal static CompletionList GetRestStyleCompletions()
        => WordList(Core.Semantics.RestStyleKey.Words, RestStyleDetails);

    /// <summary>After <c>layout { headStyle</c>.</summary>
    internal static CompletionList GetHeadStyleCompletions()
        => WordList(Core.Semantics.HeadStyleKey.Words, HeadStyleDetails);

    /// <summary>After <c>layout { clefStyle</c>.</summary>
    internal static CompletionList GetClefStyleCompletions()
        => WordList(Core.Semantics.ClefStyleKey.Words, ClefStyleDetails);

    /// <summary>After <c>layout { tremoloBeams</c>.</summary>
    internal static CompletionList GetTremoloBeamsCompletions()
        => WordList(Core.Semantics.TremoloBeamsKey.Words, TremoloBeamsDetails);

    /// <summary>After <c>layout { chordDiagrams</c>: written, none, all (the compiler's
    /// <see cref="Core.Semantics.ChordDiagramsKey.Words"/>; owner's grammar 2026-10-31).</summary>
    internal static CompletionList GetChordDiagramCompletions()
        => WordList(Core.Semantics.ChordDiagramsKey.Words, ChordDiagramDetails);

    /// <summary>After <c>layout { chordTuning</c>: the tuning words, <c>guitar</c> first (the
    /// compiler's <see cref="Core.Semantics.ChordTuningKey.Words"/>).</summary>
    internal static CompletionList GetChordTuningCompletions()
        => WordList(Core.Semantics.ChordTuningKey.Words, ChordTuningDetails);

    /// <summary>
    /// After the top-level <c>capo</c> word (<see cref="Core.Semantics.CapoDirective"/>): the capo
    /// frets 0 to <see cref="Core.Semantics.CapoAdvisor.MaxSuggested"/>, ranked by how many of the
    /// file's chords take a barre there (fewest first) — the owner's capo suggestion (HANDOFF §2
    /// K2): the writer reads the ranking and writes a fret. On the tuning the file's chords with no
    /// fretted part draw on (<see cref="CapoRankingTuning"/>).
    /// </summary>
    internal static CompletionList GetChordDiagramCapoCompletions(string text)
    {
        var root = Document.TreeOf(text).GetRoot();
        var tuning = CapoRankingTuning(root);
        var ranking = Core.Semantics.CapoAdvisor.Rank(root, tuning);
        if (ranking.Count == 0)
            return new CompletionList
            {
                Items = Enumerable.Range(1, Core.Semantics.CapoAdvisor.MaxSuggested).Select(n => new CompletionItem
                {
                    Label = n.ToString(),
                    Kind = CompletionItemKind.Value,
                    Detail = "The fret the capo is on (no chord in the file to rank the frets by yet)",
                    SortText = n.ToString(),
                }).ToArray()
            };
        return new CompletionList
        {
            Items = ranking.Select((c, i) => new CompletionItem
            {
                Label = c.Capo.ToString(),
                Kind = CompletionItemKind.Value,
                Detail = (c.Capo == 0 ? "no capo — " : "") + Core.Semantics.CapoAdvisor.Describe(c),
                SortText = i.ToString("00"),
                Preselect = i == 0,
            }).ToArray()
        };
    }

    /// <summary>The tuning the capo suggestion ranks on: the file's chords with no fretted part draw
    /// on the first <c>layout { chordTuning … }</c> word a block of the file writes, else the guitar
    /// (<see cref="Core.Semantics.ChordDiagramsKey.Resolve"/>'s middle rule).</summary>
    internal static Core.Syntax.TuningType CapoRankingTuning(Core.Syntax.SyntaxNode root)
    {
        foreach (var layout in root.DescendantNodes().OfType<Core.Syntax.LayoutDeclarationSyntax>())
            foreach (var entry in layout.Entries)
                if (entry.Key == Core.Semantics.ChordTuningKey.Key && entry.Values.Count > 0
                    && Core.Semantics.ChordTuningKey.IsTuningWord(entry.Values[0].Text))
                    return Core.Tablature.Tunings.Parse(entry.Values[0].Text);
        return Core.Syntax.TuningType.Guitar;
    }

    /// <summary>
    /// Inside the shape table (<c>chordShapes { | }</c>, or a <c>section</c> of it): the chords the
    /// file names (<see cref="Core.Semantics.CapoAdvisor.ChordsOf"/>, in the order they first
    /// appear) that this scope does not list yet, then the key's diatonic chords, then — at the
    /// table's own level — <c>section</c>. The shape after a name is typed.
    /// </summary>
    internal static CompletionList GetChordDiagramTableCompletions(string text, int offset)
    {
        var (listed, _) = ShapeTableScope(text, offset);
        bool IsListed(string symbol)
            => Core.Music.ChordStructure.TryParseChordEntry(symbol, out var chord)
               && listed.Any(l => Core.Music.ChordShapeTable.SameChord(l, chord));

        var items = new List<CompletionItem>();
        var root = Document.TreeOf(text).GetRoot();
        foreach (var (symbol, _) in Core.Semantics.CapoAdvisor.ChordsOf(root))
            if (!IsListed(symbol))
                items.Add(new CompletionItem
                {
                    Label = symbol,
                    Kind = CompletionItemKind.Value,
                    Detail = "A chord this file names",
                    SortText = "0" + items.Count.ToString("D3"),
                });
        foreach (var d in GetDiatonicChordCompletions(text, offset).Items)
            if (!items.Any(i => i.Label == d.Label) && !IsListed(d.Label))
                items.Add(new CompletionItem
                {
                    Label = d.Label, Kind = d.Kind, Detail = d.Detail, SortText = "1" + d.SortText,
                });
        if (ChordDiagramTableLevel(text, offset) == 1)
            items.Add(new CompletionItem
            {
                Label = "section",
                Kind = CompletionItemKind.Keyword,
                Detail = "The shapes one section draws: section Chorus { C x35553 }",
                InsertText = "section ",
                SortText = "2",
                Command = new Command { Title = "Suggest section", CommandIdentifier = "editor.action.triggerSuggest" },
            });
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>After <c>section</c> in a shape table: the file's section names that the table
    /// has no block for yet, each with its block (unless a <c>{</c> already follows).</summary>
    internal static CompletionList GetChordDiagramTableSectionCompletions(string text, int offset)
    {
        var (_, sections) = ShapeTableScope(text, offset);
        var root = Document.TreeOf(text).GetRoot();
        bool hasBrace = SectionNameIsFollowedByBrace(text, offset);
        var names = SectionReferenceFinder.AllSectionNameTokens(root).Select(t => t.Text)
            .Distinct(StringComparer.Ordinal).Where(n => !sections.Contains(n)).ToList();
        return new CompletionList
        {
            Items = names.Select((n, i) => new CompletionItem
            {
                Label = n,
                Kind = CompletionItemKind.Reference,
                Detail = "Section — the shapes it draws",
                InsertTextFormat = hasBrace ? default : InsertTextFormat.Snippet,
                InsertText = hasBrace ? n : n + " {\n\t$0\n}",
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }

    /// <summary>What the caret's scope of a shape table already holds: the chords its entries
    /// name (a section's own entries stay in the section's scope) and, at the table's level, the
    /// sections it has blocks for. The word under the caret is being typed and is not counted.</summary>
    private static (List<Core.Music.ChordStructure> Listed, HashSet<string> Sections) ShapeTableScope(
        string text, int offset)
    {
        var listed = new List<Core.Music.ChordStructure>();
        var sections = new HashSet<string>(StringComparer.Ordinal);
        var opens = ScanOpenBlocks(text, offset, (_, i) => i);
        if (opens.Count == 0)
            return (listed, sections);
        int end = offset;
        while (end > opens[^1] + 1 && !char.IsWhiteSpace(text[end - 1]) && text[end - 1] is not ('{' or '}'))
            end--;
        var words = VocabularyBraceOrWordRegex().Matches(text[(opens[^1] + 1)..end])
            .Select(m => m.Value).ToList();
        int depth = 0;
        for (int w = 0; w < words.Count; w++)
        {
            string word = words[w];
            if (word == "{") { depth++; continue; }
            if (word == "}") { depth--; continue; }
            if (depth > 0)
                continue;                               // a section's entries: its own scope
            if (word == "section")
            {
                if (w + 1 < words.Count && words[w + 1] is not ("{" or "}"))
                    sections.Add(words[++w]);
                continue;
            }
            if (Core.Music.ChordStructure.TryParseChordEntry(word, out var chord))
                listed.Add(chord);
        }
        return (listed, sections);
    }

    [GeneratedRegex(@"[{}]|[^\s{}]+")]
    private static partial Regex VocabularyBraceOrWordRegex();

    /// <summary>After <c>layout { chordNames</c>: what a name shows under a capo.</summary>
    internal static CompletionList GetChordNameCompletions()
        => WordList(LanguageVocabulary.ChordNameWords, ChordNameDetails);

    /// <summary>After <c>layout { chordList</c>: the chord list at the score's head.</summary>
    internal static CompletionList GetChordListCompletions()
        => WordList(LanguageVocabulary.ChordListWords, ChordListDetails);

    private static readonly System.Collections.Generic.Dictionary<string, string> ChordListDetails = new()
    {
        ["false"] = "No chord list (default)",
        ["true"] = "The chords the score uses, each with its diagram, under the title — centred rows of even counts",
    };

    internal static CompletionList GetCompressRestsCompletions()
        => WordList(LanguageVocabulary.CompressRestsWords, CompressRestsDetails);

    private static readonly System.Collections.Generic.Dictionary<string, string> CompressRestsDetails = new()
    {
        ["false"] = "Each written whole-bar rest is its own (default)",
        ["true"] = "Whole-bar rests written one after another engrave as one rest with its count, as R1*N would",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> ChordDiagramDetails = new()
    {
        ["written"] = "A chord with a shape — written at it, or listed in chordShapes { } — draws its diagram; a name alone draws none (the default)",
        ["none"] = "No chord diagrams, even for written shapes (a piano score from the same source)",
        ["all"] = "Every chord name draws a diagram — its written or listed shape, else the default (on the part's instrument, else chordTuning's)",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> ChordTuningDetails = new()
    {
        ["guitar"] = "A chord with no fretted part (a chords row, a piano, a singer) draws a guitar diagram (the default)",
        ["ukulele"] = "A chord with no fretted part draws a ukulele diagram",
        ["mandolin"] = "A chord with no fretted part draws a mandolin diagram",
    };

    private static readonly System.Collections.Generic.Dictionary<string, string> ChordNameDetails = new()
    {
        ["shape"] = "Under a capo a name is the pressed shape's — C for a sounding E♭ at capo 3 (default)",
        ["sounding"] = "A name is the sounding chord's — E♭",
        ["both"] = "Both, the sounding name first — E♭ (C)",
    };

    /// <summary>After <c>layout { voltaBracket</c> and inside an ending's
    /// <c>@voltaBracket(…)</c>: all, line (the compiler's
    /// <see cref="Core.Semantics.VoltaBracketLength.Words"/>), then a number of bars.</summary>
    internal static CompletionList GetVoltaBracketCompletions()
    {
        var list = WordList(Core.Semantics.VoltaBracketLength.Words, VoltaBracketDetails);
        return new CompletionList
        {
            Items =
            [
                .. list.Items,
                new CompletionItem
                {
                    Label = "N",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "${1:2}",
                    FilterText = "0123456789",
                    Detail = "A number of bars: the bracket covers the ending's first N bars (all of it when shorter)",
                    SortText = list.Items.Length.ToString(),
                },
            ],
        };
    }

    private static readonly System.Collections.Generic.Dictionary<string, string> VoltaBracketDetails = new()
    {
        ["all"] = "The bracket covers every bar of the ending (the default)",
        ["line"] = "The bracket stops at the end of the system it starts in",
    };

    /// <summary>After an ending's <c>]@</c>: the one annotation an ending takes.</summary>
    internal static CompletionList GetEndingAnnotationCompletions()
        => new()
        {
            Items =
            [
                new CompletionItem
                {
                    Label = Core.Semantics.VoltaBracketLength.Key,
                    Kind = CompletionItemKind.Function,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = Core.Semantics.VoltaBracketLength.Key + "(${1:line})",
                    Detail = "How far THIS ending's bracket reaches: all | line | N bars (overrides layout { voltaBracket })",
                },
            ],
        };

    /// <summary>After <c>layout { partCombineText</c>.</summary>
    internal static CompletionList GetPartCombineTextCompletions()
        => WordList(LanguageVocabulary.PartCombineTextWords, PartCombineTextDetails);

    /// <summary>A closed word list from the compiler, in its order, each row's prose from
    /// the table beside it — the shape every <c>layout { }</c> value list takes.</summary>
    private static CompletionList WordList(
        System.Collections.Generic.IReadOnlyCollection<string> words,
        System.Collections.Generic.Dictionary<string, string> details)
        => new()
        {
            Items = words.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = details.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };

    /// <summary>After <c>layout { accidentals</c>: the styles, from the compiler, in its
    /// order (the default first).</summary>
    internal static CompletionList GetAccidentalStyleCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.AccidentalStyleWords.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = AccidentalStyleDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    /// <summary>
    /// At <c>layout |</c> (the keyword typed, nothing after it): the block forms, the same
    /// motion as <c>paper</c>. ★ THE PRE-FILLED VALUES ARE THE DEFAULTS (stacked, lines),
    /// so accepting the completion and changing nothing does not move the page.
    /// </summary>
    internal static CompletionList GetLayoutDeclarationCompletions()
        => new()
        {
            Items =
            [
                new CompletionItem
                {
                    Label = "{ … }",
                    FilterText = "layout",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "{" + LayoutSnippetLines("  ") + "$0\n}",
                    Preselect = true,
                    SortText = "0",
                    Detail = "Set the score's display switches (pre-filled with LilyPond's defaults)",
                },
                new CompletionItem
                {
                    Label = "{ }",
                    FilterText = "layout",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "{\n  $0\n}",
                    SortText = "1",
                    Detail = "Set display switches key by key",
                    Command = new Command { Title = "Suggest layout key", CommandIdentifier = "editor.action.triggerSuggest" },
                },
            ]
        };

    /// <summary>The value each WORD key of the pre-filled <c>layout</c> snippet is written at —
    /// LilyPond's picture, so accepting it changes nothing. A word key not named here is left out
    /// of the snippet, which LayoutBlockTests (every key in the snippet) then says.</summary>
    private static readonly System.Collections.Generic.Dictionary<string, string> LayoutSnippetDefaults = new()
    {
        ["markTempo"] = "stacked",
        ["barNumbers"] = "lines",
        ["accidentals"] = "default",
        ["sectionLabels"] = "boxed",
        ["sectionLabelAlign"] = "center",
        ["partCombineText"] = "true",
        ["chordQualities"] = "symbols",
        ["minorChords"] = "upper",
        ["chordDiagrams"] = "written",
        // `guitar`: the same page as the absent key — a fretted part takes its own instrument
        // either way, the rest the guitar (owner's rules 2026-09-28, 2026-10-31,
        // ChordDiagramsKey.Resolve).
        ["chordTuning"] = "guitar",
        ["chordNames"] = "shape",
        ["chordList"] = "false",
        ["voltaBracket"] = "all",
        ["compressRests"] = "false",
        ["ottavaLine"] = "dashed",
        ["restStyle"] = "default",
        ["headStyle"] = "default",
        ["clefStyle"] = "default",
        ["tremoloBeams"] = "gapped",
    };

    /// <summary>Every key's line of the pre-filled <c>layout</c> snippet, at its default — the
    /// word keys' (<see cref="LayoutSnippetDefaults"/>) and the number keys'
    /// (<see cref="LanguageVocabulary.LayoutNumberKeyDefault"/>) — in alphabetical order, case
    /// aside (owner's request 2026-10-30), each its own tab stop.</summary>
    private static string LayoutSnippetLines(string indent)
    {
        var sb = new System.Text.StringBuilder();
        int stop = 1;
        foreach (string key in LanguageVocabulary.LayoutKeys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            string? value = LanguageVocabulary.LayoutNumberKeyDefault(key)
                ?? (LayoutSnippetDefaults.TryGetValue(key, out var word) ? word : null);
            if (value != null)
                sb.Append('\n').Append(indent).Append(key).Append(" ${").Append(stop++).Append(':').Append(value).Append('}');
        }
        return sb.ToString();
    }

    /// <summary>The keys a <c>layout { }</c> body takes, READ FROM THE COMPILER
    /// (<see cref="LanguageVocabulary.LayoutKeys"/>); each re-opens the popup on its own
    /// words. This file supplies only the prose.</summary>
    private static CompletionList? _layoutBlockCompletions;

    internal static CompletionList GetLayoutBlockCompletions()
        => _layoutBlockCompletions ??= new CompletionList
        {
            Items = LanguageVocabulary.LayoutKeys.Select((key, i) => new CompletionItem
            {
                Label = key,
                Kind = CompletionItemKind.Property,
                InsertTextFormat = InsertTextFormat.Snippet,
                // A number key inserts its default as the placeholder (there are no words to
                // suggest); a word key re-opens the popup on its words.
                InsertText = LayoutKeyDefault(key) is { } number ? key + " ${1:" + number + "}" : key + " $0",
                Detail = LayoutKeyDetail(key),
                SortText = i.ToString(),
                Command = LayoutKeyDefault(key) != null ? null
                    : new Command { Title = "Suggest layout value", CommandIdentifier = "editor.action.triggerSuggest" },
            }).ToArray()
        };

    /// <summary>The default a NUMBER layout key inserts, read from the compiler
    /// (<see cref="LanguageVocabulary.LayoutNumberKeyDefault"/>), or null for a key that takes words.</summary>
    private static string? LayoutKeyDefault(string key) => LanguageVocabulary.LayoutNumberKeyDefault(key);

    /// <summary>One line of help per layout key — what the key switches, and its default.</summary>
    private static string LayoutKeyDetail(string key) => key switch
    {
        "markTempo" => "How a section label and the tempo at the same bar are arranged: stacked (default) | beside",
        "barNumbers" => "Which bars carry a number: lines (default) | none | every N",
        "accidentals" => "Which notes carry a printed accidental: default | modern | modernCautionary | forget | noReset",
        "sectionLabels" => "How a form section's name is drawn: boxed (default) | plain | none",
        "sectionLabelAlign" => "Where a section's name stands on its bar line: center (default) | left",
        "partCombineText" => "Whether a combinedStaff prints a2 / Solo: true (default) | false",
        "chordQualities" => "How a chord's quality is spelled: symbols (default) | words",
        "minorChords" => "How a minor chord's root is spelled: upper (default) | lower",
        "ottavaLine" => "How an ottava's line is drawn: dashed (default, with a hook) | wave (no hook, as in old prints)",
        "restStyle" => "Which quarter rest is drawn: default | classical (a mirrored eighth rest) | z (an old French print's)",
        "headStyle" => "Which half-note head is drawn: default | old (a 19th-century engraver's thick, tilted head with a thin slit)",
        "clefStyle" => "Which G and F clefs are drawn: default | old (a 19th-century engraver's: a smaller lower curl, the F clef's dots close together)",
        "tremoloBeams" => "How a two-note tremolo's beams meet its stems: gapped (default) | joined (reaching both stems, as in old prints)",
        "chordDiagrams" => "The tuning written chord shapes draw on: guitar | ukulele | mandolin | … | none (default: the part's instrument, else guitar); add `capo N` for a capo, `all` to draw every chord, `{ … }` to list the chords that draw",
        "chordNames" => "What a chord name shows under a capo: shape (default, the pressed chord's) | sounding | both",
        "chordList" => "The chords the score uses, each with its diagram, under the title: true | false (default)",
        "compressRests" => "Whole-bar rests written one after another engrave as one, with its count: true | false (default)",
        "voltaBracket" => "How far an ending's bracket reaches: all (default) | line | N bars; an ending's own @voltaBracket(…) overrides it",
        "lineThickness" => "The line every other line is a multiple of, in staff spaces (default 0.1)",
        "StaffLine.thickness" => "Staff lines, in line thicknesses (default 1.0); stems, ledger lines, ties and slurs follow, bar lines do not",
        "LedgerLine.thickness" => "Ledger lines: staff line thicknesses, then staff spaces added (default 1.0 0.1)",
        "LedgerLine.lengthFraction" => "How far a ledger line reaches past its head on each side, in head widths (default 0.25); spacing does not change",
        "Stem.thickness" => "Stems, in staff line thicknesses (default 1.3)",
        "Stem.lengthFraction" => "Every stem's length times this, beamed or not (default 1.0)",
        "Beam.thickness" => "Beams, in staff spaces (default 0.48); the beams are placed for it",
        "Beam.damping" => "How much beams' slopes are flattened (default 1; 0 none, 10000 flat): a beam's slope stays under 0.6 / this",
        "Dots.padding" => "The gap between a note or rest and its first dot, in staff spaces (default one dot's width, 0.45; a grace note's smaller)",
        "Accidental.rightPadding" => "The gap an accidental keeps from its note head beyond 0.2, in staff spaces (default 0.15: 0.35 in all)",
        "NoteHead.scale" => "The note heads' size, a factor (default 1.0); stems, ledger lines, dots and accidentals follow the heads, a grace note keeps its own",
        "BarLine.thinThickness" => "Thin bar lines, in line thicknesses (default 1.9)",
        "BarLine.thickThickness" => "Thick bar lines, in line thicknesses (default 6.0)",
        "cueSize" => "A cue { }'s size, LilyPond's font-size step, -8 to 0 (default -4: 0.63 of the staff's; -2 is 0.79): its heads, stems, flags, beams, rests, dots and accidentals follow",
        _ => "Layout key",
    };

    // Prose and the default count per repeat kind. A tremolo's count is the number of
    // strokes the body is played in (repeat tremolo 4 { c16 e } = one beat), so its default
    // is a beat's worth. Membership decides nothing — the words come from the compiler.
    private static readonly System.Collections.Generic.Dictionary<string, (string Detail, int Count)> RepeatKindDetails = new()
    {
        ["tremolo"] = ("Tremolo: alternate the body's notes N times under beams (LP \\repeat tremolo)", 4),
    };

    /// <summary>The slot between a tuplet's ratio and its body. A space follows the word unless
    /// one is already there: <c>tuplet 3/2 |{ … }</c> is reached by going back into a finished tuplet.</summary>
    internal static CompletionList GetTupletAppearanceCompletions(string text, int offset)
    {
        string word = TupletExpressionSyntax.BareWord;
        bool spaced = offset < text.Length && text[offset] is ' ' or '\t';
        return new CompletionList
        {
            Items =
            [
                new CompletionItem
                {
                    Label = word,
                    Kind = CompletionItemKind.Keyword,
                    InsertText = spaced ? word : word + " ",
                    Detail = "Tuplet with no number or bracket",
                    Documentation = "tuplet 3/2 bare { c8 d e } — the same timing, nothing drawn over the notes",
                },
            ],
        };
    }


    /// <summary>
    /// The kinds valid right after <c>repeat</c> in music, READ FROM THE COMPILER
    /// (<c>LanguageVocabulary.RepeatKinds</c>). Each is a snippet that finishes the
    /// construct — the count and the braced body — so picking a kind leaves the caret inside
    /// the block.
    /// </summary>
    /// <remarks>
    /// Owner request 2026-09-03: the keyword inserts itself and re-opens the popup on this
    /// list, the motion <c>time</c> / <c>key</c> / <c>pitch</c> use, so the kind is the
    /// writer's choice.
    /// </remarks>
    internal static CompletionList GetRepeatKindCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.RepeatKinds.Select((name, i) =>
            {
                var d = RepeatKindDetails.TryGetValue(name, out var found) ? found : (null, 2);
                return new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.EnumMember,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = $"{name} ${{1:{d.Item2}}} {{\n\t$0\n}}",
                    Detail = d.Item1,
                    SortText = i.ToString(),
                };
            }).ToArray()
        };
    }

    /// <summary>After <c>title</c> / <c>subtitle</c> / <c>composer</c> / <c>poet</c> / <c>arranger</c> / <c>copyright</c>: one
    /// snippet that drops a quote pair and parks the caret inside — the text itself is typed.</summary>
    internal static CompletionList GetTitleTextCompletions(string keyword)
    {
        return new CompletionList
        {
            Items =
            [
                new CompletionItem
                {
                    Label = "\"\"",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "\"$0\"",
                    Detail = keyword switch
                    {
                        "composer" => "Quoted composer name",
                        "poet" => "Quoted poet name",
                        "arranger" => "Quoted arranger name",
                        "copyright" => "Quoted copyright line",
                        "subtitle" => "Quoted subtitle text",
                        _ => "Quoted title text",
                    },
                },
            ]
        };
    }

    /// <summary>
    /// The completion list offered inside a <c>font "…"</c> string: the installed,
    /// embeddable font families. Computed once and cached — enumerating every installed
    /// family, reading each OS/2 table and probing CJK glyph coverage is not free, and
    /// the set does not change within a process.
    /// </summary>
    private static CompletionList? _fontNameCompletions;

    /// <summary>
    /// The faces a binding may name: the two this engine BUNDLES, then the installed
    /// families that may be embedded into an exported PDF, annotated by license class and
    /// CJK coverage. Offered inside a <c>fonts { … "…" }</c> string.
    /// </summary>
    /// <param name="ownerKey">
    /// The key the string belongs to. <c>serif</c> and <c>sans</c> ask for a SHAPE, so the
    /// list is narrowed to it; every other key (a role or a group) may legitimately name any
    /// face, and gets the whole list.
    /// </param>
    internal static CompletionList GetFontNameCompletions(string ownerKey = "")
        => ownerKey switch
        {
            "serif" => _serifFaceCompletions ??= FacesOfShape(FontEmbedInfo.FaceShape.Serif),
            "sans" => _sansFaceCompletions ??= FacesOfShape(FontEmbedInfo.FaceShape.Sans),
            // The music key names a MUSIC font: Emmentaler and the bundled SMuFL fonts, read
            // from the bundle (MusicFonts.BundledNames) rather than listed here.
            "music" => _musicFontCompletions ??= new CompletionList
            {
                Items = [.. LilySharp.Core.Svg.Layout.MusicFonts.BundledNames().Select((name, i) => new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.Value,
                    SortText = i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
                    Detail = i == 0 ? "The default music font (LilyPond's)" : "Bundled SMuFL music font",
                })],
            },
            _ => _fontNameCompletions ??= new CompletionList
            {
                Items = [.. BundledFaceCompletions(),
                         .. BuildFontNameCompletions(EnumerateInstalledEmbeddableFonts()).Items],
            },
        };

    private static CompletionList? _serifFaceCompletions;
    private static CompletionList? _sansFaceCompletions;
    private static CompletionList? _musicFontCompletions;

    /// <summary>
    /// The faces that draw letters of one shape: the bundled face for that family, then the
    /// installed families the font itself classifies that way, then — in a marked tail — the
    /// ones that classify as nothing at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ⚠️ THE UNCLASSIFIED ARE KEPT, DELIBERATELY. <see cref="FontEmbedInfo.ShapeOf"/> reads
    /// the font's own OS/2 classification, and a font is free to fill in neither field:
    /// measured 2026-08-18 over 232 installed families, 16 answered nothing — among them
    /// SimSun, a CJK SERIF, and the whole Sitka family. Hiding them would make a real and
    /// wanted face unreachable from the binding that wants it, which is worse than a longer
    /// list; they sort last and say why.
    /// </para>
    /// <para>
    /// Ornamental, script and symbolic families ARE dropped here. They are neither shape,
    /// and a <c>serif</c>/<c>sans</c> binding is a statement about the document's prose. A
    /// score that wants a script face for one role still names it under that role's key,
    /// where the whole list is offered.
    /// </para>
    /// </remarks>
    private static CompletionList FacesOfShape(FontEmbedInfo.FaceShape want)
    {
        var items = new List<CompletionItem>
        {
            want == FontEmbedInfo.FaceShape.Sans
                ? BundledFace(TextFontMetrics.SansFamily, "sans")
                : BundledFace(TextFontMetrics.SerifFamily, "serif"),
        };

        foreach (var item in BuildFontNameCompletions(EnumerateInstalledEmbeddableFonts()).Items)
        {
            var shape = FontEmbedInfo.ShapeOf(item.Label!);
            if (shape == want)
                items.Add(Retiered(item, "0", item.Detail));
            else if (shape == FontEmbedInfo.FaceShape.Unknown)
                items.Add(Retiered(item, "9", item.Detail + " - unclassified, may not be "
                                                          + (want == FontEmbedInfo.FaceShape.Sans ? "sans" : "serif")));
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>The same item, moved into a tier. Sorting is by the WHOLE key, so the tier
    /// goes in front of the sort text the licence/CJK ranking already built.</summary>
    private static CompletionItem Retiered(CompletionItem item, string tier, string? detail) => new()
    {
        Label = item.Label,
        Kind = item.Kind,
        Detail = detail,
        SortText = tier + item.SortText,
    };

    /// <summary>The two faces this engine ships, which no enumeration of INSTALLED families
    /// can contain.</summary>
    /// <remarks>
    /// <para>
    /// ⚠️ They were the only faces missing from this list, and they are the only two present
    /// on every machine by construction. Skia enumerates installed families, a bundled face
    /// is shipped rather than installed, and <see cref="BuildFontNameCompletions"/> drops
    /// anything that classifies as <c>NotFound</c> — so the popup offered every face except
    /// the two the completion itself pre-fills a block with.
    /// </para>
    /// <para>
    /// ⚠️ This is the THIRD consumer of one question — "is this face available?". The
    /// metrics path answers it correctly (bundle before machine), the missing-face warning
    /// answered it wrongly until f7e18024, and this list answered it wrongly until now. One
    /// question, three readers, fixed one at a time because nothing looked at the set.
    /// </para>
    /// <para>
    /// They sort ahead of the installed families ("!" precedes every digit ordinally): a
    /// bundled face is the one choice that cannot make the page depend on the machine.
    /// </para>
    /// </remarks>
    private static CompletionItem[] BundledFaceCompletions() =>
    [
        BundledFace(TextFontMetrics.SerifFamily, "serif"),
        BundledFace(TextFontMetrics.SansFamily, "sans"),
    ];

    private static CompletionItem BundledFace(string family, string role) => new()
    {
        Label = family,
        Kind = CompletionItemKind.Value,
        Detail = $"bundled with Lily# - the default {role} face, present on every machine",
        SortText = "!" + role,
    };

    /// <summary>
    /// The body a <c>font</c> declaration is completed with, as an LSP snippet: the two
    /// generic families, each pre-filled with the face that role already uses.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ THE DEFAULTS ARE THE FACES THE DOCUMENT IS ALREADY IN, so accepting the completion
    /// and changing nothing does not move the page. Measured 2026-08-18: a book with
    /// <c>fonts { serif "TeX Gyre Schola"  sans "TeX Gyre Heros" }</c> and the same book with
    /// no <c>font</c> at all have IDENTICAL geometry — every coordinate, every extent — and
    /// differ only in carrying the <c>font-family</c> attribute explicitly, which the
    /// default omits because the document root already names it. Controls: swapping the two
    /// families, or binding <c>serif</c> alone, does move the page, so the comparison sees a
    /// real binding.
    /// </para>
    /// <para>
    /// ⚠️ The names come from <see cref="TextFontMetrics.SerifFamily"/> and
    /// <see cref="TextFontMetrics.SansFamily"/> rather than being typed here. They are one
    /// quantity, and the editor spelling it a second time is how a popup starts offering a
    /// face the engine stopped bundling.
    /// </para>
    /// <para>
    /// ⚠️ TWO placeholders, not one mirrored placeholder. An earlier draft wrote
    /// <c>${1:face}</c> into both so a single face could be typed once — but the two
    /// families have DIFFERENT defaults, and a mirror cannot carry two. A writer who wants
    /// one face everywhere types it in the first field and tabs to the second; a writer who
    /// wants to change only the prose face edits the first and leaves the second alone,
    /// which the mirror made impossible.
    /// </para>
    /// </remarks>
    private static string FontBlockSnippet(string tail)
        => "{\n  serif \"${1:" + TextFontMetrics.SerifFamily + "}\""
         + "\n  sans  \"${2:" + TextFontMetrics.SansFamily + "}\"" + tail + "\n}";

    /// <summary>
    /// At <c>font |</c> (the keyword typed, nothing after it): the block forms. There is no
    /// quoted item — the one-line <c>font "NAME"</c> was removed 2026-08-18, and an editor
    /// must not complete toward a spelling the parser refuses.
    /// </summary>
    internal static CompletionList GetFontDeclarationCompletions()
        => new()
        {
            Items =
            [
                new CompletionItem
                {
                    Label = "{ … }",
                    FilterText = "fonts",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = FontBlockSnippet("$0"),
                    Preselect = true,
                    SortText = "0",
                    Detail = "Bind the whole document's text (pre-filled with the faces in use)",
                },
                // An empty block, for a writer who wants to bind roles rather than the
                // document — the caret lands where a key goes and the key list opens.
                new CompletionItem
                {
                    Label = "{ }",
                    FilterText = "fonts",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "{\n  $0\n}",
                    SortText = "1",
                    Detail = "Bind faces per text role",
                    Command = new Command { Title = "Suggest role key", CommandIdentifier = "editor.action.triggerSuggest" },
                },
            ]
        };

    /// <summary>
    /// The keys a <c>fonts { }</c> body binds: the two generic families, the six role
    /// groups, and every individual role.
    /// </summary>
    /// <remarks>
    /// ⚠️ The vocabulary is read from <see cref="TextRoles.AllKeySpellings"/> — the ONE home
    /// the reader validates against — and never listed here. A hand-copied key list is the
    /// shape of rot this repo has met repeatedly, most recently in the score-item lists.
    /// <para>
    /// Each key inserts itself and re-triggers suggestions, so the next list appears without
    /// a second keystroke. A ROLE or GROUP inserts <c>key </c> and lands on its value list —
    /// <c>step</c> / <c>size</c> / the styles / <c>as</c> / a quoted face
    /// (<see cref="GetFontRoleValueCompletions"/>). A GENERIC FAMILY takes faces alone, so it
    /// inserts <c>key "…"</c> with the caret inside the quotes, straight into the face list.
    /// </para>
    /// <para>
    /// ★ Owner decision 2026-09-26: every key used to open the face list, which skipped the
    /// size and style words the value list puts first (the 2026-09-12 decision that "being
    /// able to pick size or step first is more useful").
    /// </para>
    /// </remarks>
    private static CompletionList? _fontBlockCompletions;

    internal static CompletionList GetFontBlockCompletions()
        => _fontBlockCompletions ??= new CompletionList
        {
            Items =
            [
                .. TextRoles.AllKeySpellings().Select(key =>
                {
                    // A generic family and the music key take quoted names alone, so they
                    // insert the quotes and land in the name list straight away.
                    bool family = TextRoles.TryParseFamily(key, out _) || TextRoles.IsMusicKey(key);
                    return new CompletionItem
                    {
                        Label = key,
                        Kind = CompletionItemKind.Property,
                        InsertTextFormat = InsertTextFormat.Snippet,
                        InsertText = family ? key + " \"$0\"" : key + " $0",
                        Detail = FontKeyDetail(key),
                        Command = new Command
                        {
                            Title = family ? "Suggest font name" : "Suggest size, style or face",
                            CommandIdentifier = "editor.action.triggerSuggest",
                        },
                    };
                }),
                // `embedded` is an entry of the block too, not a key — it subsets every
                // named face into an exported PDF.
                new CompletionItem
                {
                    Label = "embedded",
                    Kind = CompletionItemKind.Keyword,
                    Detail = "Subset every named face into the exported PDF",
                },
            ],
        };

    /// <summary>
    /// At <c>paper |</c> (the keyword typed, nothing after it): the block forms, the
    /// same motion as <c>fonts</c>.
    /// </summary>
    /// <remarks>
    /// ★ THE PRE-FILLED VALUES ARE THE DEFAULTS (a4, 210mm x 297mm), so accepting the
    /// completion and changing nothing does not move the page — the reader's conversion
    /// rounds exactly the way the defaults were computed, and PaperBlockTests pins the
    /// equality.
    /// </remarks>
    internal static CompletionList GetPaperDeclarationCompletions()
        => new()
        {
            Items =
            [
                new CompletionItem
                {
                    Label = "{ … }",
                    FilterText = "paper",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "{\n  paperWidth ${1:210mm}\n  paperHeight ${2:297mm}$0\n}",
                    Preselect = true,
                    SortText = "0",
                    Detail = "Set the page's dimensions (pre-filled with the a4 defaults)",
                },
                new CompletionItem
                {
                    Label = "{ }",
                    FilterText = "paper",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "{\n  $0\n}",
                    SortText = "1",
                    Detail = "Set page dimensions key by key",
                    Command = new Command { Title = "Suggest paper key", CommandIdentifier = "editor.action.triggerSuggest" },
                },
            ]
        };

    /// <summary>
    /// The keys a <c>paper { }</c> body takes: the scalar lengths, the bare flags
    /// (raggedRight, raggedBottom), and the nested spacing blocks.
    /// </summary>
    /// <remarks>
    /// ⚠️ The vocabulary is read from <see cref="LanguageVocabulary.PaperScalarKeys"/> /
    /// <see cref="LanguageVocabulary.PaperFlagKeys"/> /
    /// <see cref="LanguageVocabulary.PaperSpacingKeys"/> — the reader's own table,
    /// published — and never listed here, for the reason the font key list is not.
    /// </remarks>
    private static CompletionList? _paperBlockCompletions;

    internal static CompletionList GetPaperBlockCompletions()
        => _paperBlockCompletions ??= new CompletionList
        {
            Items =
            [
                // `size` first: the one-word way to a whole page. Re-triggers so the
                // size-name list opens at the value position. The spelling is the reader's
                // (LanguageVocabulary.PaperSizeKey) — it was the last hand-written paper key
                // here until 2026-09-10.
                new CompletionItem
                {
                    Label = LanguageVocabulary.PaperSizeKey,
                    Kind = CompletionItemKind.Property,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = LanguageVocabulary.PaperSizeKey + " $0",
                    Detail = PaperKeyDetail(LanguageVocabulary.PaperSizeKey),
                    Command = new Command
                    {
                        Title = "Suggest paper size",
                        CommandIdentifier = "editor.action.triggerSuggest",
                    },
                },
                .. LanguageVocabulary.PaperScalarKeys.Select(key => new CompletionItem
                {
                    Label = key,
                    Kind = CompletionItemKind.Property,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = key + " $0",
                    Detail = PaperKeyDetail(key),
                }),
                // The bare flags, read from the reader's table like the keys above — a
                // hand-listed `raggedRight` here was the one paper spelling the completion
                // did not read from the vocabulary, and `raggedBottom` arrived without it
                // (2026-09-10).
                .. LanguageVocabulary.PaperFlagKeys.Select(key => new CompletionItem
                {
                    Label = key,
                    Kind = CompletionItemKind.Keyword,
                    Detail = PaperKeyDetail(key),
                }),
                .. LanguageVocabulary.PaperSpacingKeys.Select(key => new CompletionItem
                {
                    Label = key,
                    Kind = CompletionItemKind.Property,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = key + " { $0 }",
                    Detail = PaperKeyDetail(key),
                    Command = new Command
                    {
                        Title = "Suggest spacing sub-key",
                        CommandIdentifier = "editor.action.triggerSuggest",
                    },
                }),
            ],
        };

    /// <summary>The four lines of a nested spacing block.</summary>
    private static CompletionList? _paperSpecBlockCompletions;

    internal static CompletionList GetPaperSpecBlockCompletions()
        => _paperSpecBlockCompletions ??= new CompletionList
        {
            Items =
            [
                .. LanguageVocabulary.PaperSpacingSubKeys.Select(key => new CompletionItem
                {
                    Label = key,
                    Kind = CompletionItemKind.Property,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = key + " $0",
                    Detail = key switch
                    {
                        "basicDistance" => "Ideal distance between the pair (staff spaces)",
                        "minimumDistance" => "Absolute floor, whatever the skylines say",
                        "padding" => "Safety margin beyond the skyline distance",
                        "stretchability" => "Spring flexibility (unitless); larger stretches more",
                        _ => "Spacing sub-key",
                    },
                }),
            ],
        };

    /// <summary>
    /// The paper-size names, offered after <c>size</c>. In the BARE position a name
    /// that carries a space inserts itself QUOTED (the only spelling that can carry
    /// it); inside <c>size "…"</c> every name inserts bare — the quotes are already
    /// around the caret.
    /// </summary>
    internal static CompletionList GetPaperSizeNameCompletions(bool insideString)
        => new()
        {
            Items =
            [
                .. LanguageVocabulary.PaperSizeNames.Select((name, i) => new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.Value,
                    InsertText = !insideString && name.Contains(' ') ? "\"" + name + "\"" : name,
                    // Table order, so a4/a5 and b5/jisb5 sit where a reader expects
                    // them rather than alphabetized apart.
                    SortText = i.ToString("D3"),
                    Detail = name == "jisb5"
                        ? "JIS B5, 182 x 257 mm (Lily#-own; ISO b5 is 176 x 250)"
                        : "Paper size (LilyPond's table)",
                }),
            ],
        };

    /// <summary>One line of help per paper key — what the key reaches, and its default.</summary>
    private static string PaperKeyDetail(string key) => key switch
    {
        "size" => "Whole page by name: width, height and scaled margins (size jisb5)",
        "paperWidth" => "Page width (default 210mm, a4). Bare numbers are staff spaces",
        "paperHeight" => "Page height (default 297mm, a4); 0 for one content-driven page",
        "leftMargin" => "Left margin (default 15mm)",
        "rightMargin" => "Right margin (default 15mm)",
        "topMargin" => "Top margin (default 10mm)",
        "bottomMargin" => "Bottom margin (default 10mm)",
        "indent" => "First system's indent (default 0 = from instrument names)",
        "shortIndent" => "Later systems' indent (default 0)",
        "spacingIncrement" => "Horizontal note-spacing unit (default 1.2 staff spaces)",
        "shortestDurationSpace" => "Space the score's shortest note gets, in spacing increments (default 2)",
        "staffSpace" => "The staff's size: distance between two staff lines on the paper (default 1.757299mm, LilyPond's 20pt staff); the page keeps its millimetres",
        "systemsPerPage" => "Exactly N systems on every page; the lines are re-broken to fill them",
        "minSystemsPerPage" => "At least N systems on a page",
        "maxSystemsPerPage" => "At most N systems on a page",
        "measuresPerSystem" => "Exactly N bars on every system (written break / pageBreak give way)",
        "raggedRight" => "Do not justify lines; measures sit at their ideal width",
        "raggedBottom" => "Do not justify pages; systems keep their natural spacing on every page, not only the last",
        "breaksOnly" => "Break lines and pages only at the written break / pageBreak (a score copied from a page)",
        "systemSystemSpacing" => "Between two consecutive systems",
        "scoreSystemSpacing" => "After a score boundary, before the next system",
        "markupSystemSpacing" => "After a title or markup, before the next system",
        "scoreMarkupSpacing" => "After a system, before the next title or markup",
        "markupMarkupSpacing" => "Between consecutive titles or markups",
        "topSystemSpacing" => "From the page top to the first system",
        "lastBottomSpacing" => "From the last element to the page bottom",
        "staffStaffSpacing" => "Between two staves of a group",
        "staffGroupStaffSpacing" => "Between a group's staff and the next group's",
        "defaultStaffStaffSpacing" => "Between ungrouped staves",
        "nonStaffRelatedStaffSpacing" => "A lyrics/chord row and the staff it belongs to",
        "nonStaffUnrelatedStaffSpacing" => "A lyrics/chord row and an unrelated staff",
        "nonStaffNonStaffSpacing" => "Between two lyrics/chord rows",
        _ => "Paper key",
    };

    /// <summary>One line of help per key, so the popup says what the key REACHES rather
    /// than only repeating its spelling.</summary>
    private static string FontKeyDetail(string key) => key switch
    {
        "serif" => "Generic family: everything except chord symbols falls back here",
        "sans" => "Generic family: chord symbols fall back here",
        "music" => "The music font (the glyphs, not text): Emmentaler by default, or a bundled "
                   + "SMuFL font — Bravura, Petaluma, Leland; several names are a per-glyph fallback chain",
        "header" => "Group: title, subtitle, composer, poet, instrument names",
        "lyrics" => "Group: lyric syllables and stanza numbers",
        "chords" => "Group: chord symbols, diagrams, figured bass",
        "marks" => "Group: tempo, rehearsal marks, pedal, navigation, free text, dynamics",
        "numbers" => "Group: bar numbers, fingerings, tuplet / volta / ottava labels",
        "notation" => "Group: text that is really notation — the treble_8 digit, a "
                      + "compound meter's +, tab fret numbers. Reached ONLY when named",
        _ => "Text role",
    };

    /// <summary>
    /// After a key (<c>fonts { chord |</c>): the values THAT KEY takes.
    /// </summary>
    /// <param name="key">The key the caret sits after. A generic family narrows the list.</param>
    /// <remarks>
    /// <para>
    /// A role or a group takes a quoted face and any of the attributes — <c>as FAMILY</c>
    /// to follow a generic family, <c>step ±N</c> / <c>size N</c>, <c>bold</c> /
    /// <c>italic</c> / <c>regular</c> (2026-09-08; the spellings are
    /// <see cref="TextRoles.AttributeWords"/>, read from Core). A GENERIC FAMILY takes only
    /// quoted names: pointing <c>serif</c> at <c>sans</c> is a re-classification and no role
    /// reads it, and it has no size or style of its own — <c>FontPlanReader</c> refuses
    /// both (LYS8006 / LYS8015).
    /// </para>
    /// <para>
    /// ⚠️ The list was flat until 2026-08-18 and offered the redirect after EVERY key, so
    /// at <c>fonts { serif |</c> the popup proposed exactly the two words the reader was
    /// about to refuse. The reader's own message even says the offer must not be made
    /// there — it "must not offer the family form the other keys accept" — and the editor
    /// made it anyway, because the value list did not know which key it was answering for.
    /// ⚠️ And it never offers a bare family word after a key (<c>chord serif</c>): that line
    /// is refused, and the family is written <c>chord as serif</c>.
    /// </para>
    /// <para>
    /// ★ THE ATTRIBUTES COME FIRST AND THE FACE LAST (owner decision, 2026-09-12: "font
    /// faces are listed right away, but being able to pick size or step first is more
    /// useful"). It read the other way until then — quoted face first AND preselected,
    /// on the reasoning that naming a face is the common motion. Reversed: a face is
    /// TYPED (the 78-name list is a second popup behind the quotes, and the writer usually
    /// knows the name), while <c>step</c> / <c>size</c> are chosen from a vocabulary and
    /// are the reason a role gets an entry of its own at all. Nothing is preselected now,
    /// so the editor lands on the first row — <c>step</c>.
    /// </para>
    /// </remarks>
    private static CompletionList? _fontValuesForRole;
    private static CompletionList? _fontValuesForFamily;
    private static CompletionList? _fontValuesForMusic;

    internal static CompletionList GetFontRoleValueCompletions(string key = "")
    {
        var quoted = new CompletionItem
        {
            Label = "\"…\"",
            Kind = CompletionItemKind.Snippet,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = "\"$0\"",
            // Last, and NOT preselected: the attributes are the list worth opening
            // (see the remarks — owner decision 2026-09-12).
            SortText = "5",
            Detail = "Pick a bundled or installed, embeddable font",
            Command = new Command
            {
                Title = "Suggest font name",
                CommandIdentifier = "editor.action.triggerSuggest",
            },
        };

        // Is the key a generic family? Asked of TextRoles, the one home that decides it, so
        // a family added there needs no second edit here.
        bool isFamily = TextRoles.TryParseKey(key, out _, out _, out var family) && family != null;
        if (isFamily)
            return _fontValuesForFamily ??= new CompletionList { Items = [quoted] };
        // The music key takes quoted names alone too — of music fonts, which is what the
        // string's own list offers (GetFontNameCompletions).
        if (TextRoles.IsMusicKey(key))
            return _fontValuesForMusic ??= new CompletionList
            {
                Items =
                [
                    new CompletionItem
                    {
                        Label = "\"…\"",
                        Kind = CompletionItemKind.Snippet,
                        InsertTextFormat = InsertTextFormat.Snippet,
                        InsertText = "\"$0\"",
                        Detail = "Pick a music font: Emmentaler, or a bundled SMuFL font",
                        Command = new Command
                        {
                            Title = "Suggest font name",
                            CommandIdentifier = "editor.action.triggerSuggest",
                        },
                    },
                ],
            };

        return _fontValuesForRole ??= new CompletionList
        {
            Items = [.. FontAttributeItems(), quoted],
        };
    }

    /// <summary>
    /// The attribute items an open entry may still take — one per word of
    /// <see cref="TextRoles.AttributeWords"/>, spelled with its operand where it has one.
    /// </summary>
    /// <remarks>
    /// ★ THE ORDER IS THE SIZE WORDS, THE STYLE WORDS, THEN THE REDIRECT (owner decision,
    /// 2026-09-12) — and it is the same wherever attributes are offered, so the entry reads
    /// the same on the key (<c>mark ▮</c>) and after a value (<c>mark "X" ▮</c>).
    /// <c>step</c> leads <c>size</c> because it is the one the LilyPond twin reproduces
    /// (<c>size</c> is an absolute em with no twin — its own Detail says so).
    /// ⚠️ THE EMIT ORDER MATCHES THE SORT KEY, the same rule the diatonic chord list keeps:
    /// a client that honours <c>sortText</c> (VS Code) and one that falls back to list order
    /// must see the SAME list. The words arrive in <see cref="TextRoles.AttributeWords"/>
    /// order — the vocabulary's, not this list's — so they are sorted here; the sort is
    /// stable, so the three style words keep that one home's order among themselves.
    /// </remarks>
    private static IEnumerable<CompletionItem> FontAttributeItems()
        => AttributeItemsInVocabularyOrder().OrderBy(i => i.SortText, StringComparer.Ordinal);

    private static IEnumerable<CompletionItem> AttributeItemsInVocabularyOrder()
    {
        foreach (string word in TextRoles.AttributeWords)
        {
            yield return word switch
            {
                "as" => new CompletionItem
                {
                    Label = "as",
                    Kind = CompletionItemKind.Keyword,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "as ${1|serif,sans|}",
                    SortText = "4",
                    Detail = "Follow a generic family instead of naming a face (as serif / as sans)",
                },
                "step" => new CompletionItem
                {
                    Label = "step",
                    Kind = CompletionItemKind.Keyword,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "step ${1:+1}",
                    SortText = "1",
                    Detail = "Size relative to the role's default, in LilyPond font-size steps (six to a doubling); the twin writes it as font-size",
                },
                "size" => new CompletionItem
                {
                    Label = "size",
                    Kind = CompletionItemKind.Keyword,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "size ${1:2.2}",
                    SortText = "2",
                    Detail = "Absolute em in staff spaces (0.5..20); not reproduced by the LilyPond twin - prefer step",
                },
                "bold" => new CompletionItem
                {
                    Label = "bold",
                    Kind = CompletionItemKind.Keyword,
                    SortText = "3",
                    Detail = "Bold; replaces the engraving's weight and slant (bold italic combine)",
                },
                "italic" => new CompletionItem
                {
                    Label = "italic",
                    Kind = CompletionItemKind.Keyword,
                    SortText = "3",
                    Detail = "Italic; replaces the engraving's weight and slant (bold italic combine)",
                },
                _ => new CompletionItem
                {
                    Label = word,
                    Kind = CompletionItemKind.Keyword,
                    SortText = "3",
                    Detail = "Upright, normal weight - turns the engraving's default style off",
                },
            };
        }
    }

    /// <summary>At <c>fonts { chord as |</c>: the two generic families.</summary>
    private static CompletionList? _fontAsCompletions;

    internal static CompletionList GetFontAsCompletions()
        => _fontAsCompletions ??= new CompletionList
        {
            Items =
            [
                new CompletionItem
                {
                    Label = "serif",
                    Kind = CompletionItemKind.Value,
                    Detail = "Follow whatever the serif family is bound to",
                },
                new CompletionItem
                {
                    Label = "sans",
                    Kind = CompletionItemKind.Value,
                    Detail = "Follow whatever the sans family is bound to",
                },
            ],
        };

    /// <summary>At <c>fonts { mark step |</c> / <c>size |</c>: a number belongs there, which
    /// no list can offer — an empty list, so the popup does not propose pitches.</summary>
    private static readonly CompletionList _fontNumberCompletions = new() { Items = [] };

    internal static CompletionList GetFontNumberCompletions() => _fontNumberCompletions;

    /// <summary>
    /// Inside an entry that already has its key and at least one value (<c>fonts { mark
    /// "X" |</c>): the attributes the entry may still take, then every key that would open
    /// the next entry — the union, because the grammar has no separator and either may
    /// come next.
    /// </summary>
    private static CompletionList? _fontEntryContinuationCompletions;

    internal static CompletionList GetFontEntryContinuationCompletions()
        => _fontEntryContinuationCompletions ??= new CompletionList
        {
            Items =
            [
                .. FontAttributeItems(),
                // ⚠️ ANOTHER face may follow: `FontAttribute = String` repeats, and several
                // faces in one entry ARE the fallback chain (GRAMMAR §2.4: "several = a
                // fallback chain"). The list offered no way to write the second one until
                // 2026-09-12 — the attributes and the next entry's keys were the whole
                // continuation, so the chain was reachable only by knowing it exists.
                new CompletionItem
                {
                    Label = "\"…\"",
                    Kind = CompletionItemKind.Snippet,
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = "\"$0\"",
                    SortText = "5",
                    Detail = "Another face — the next link of this entry's fallback chain, used where the one before it has no glyph",
                    Command = new Command
                    {
                        Title = "Suggest font name",
                        CommandIdentifier = "editor.action.triggerSuggest",
                    },
                },
                .. GetFontBlockCompletions().Items.Select(k => new CompletionItem
                {
                    Label = k.Label,
                    Kind = k.Kind,
                    InsertTextFormat = k.InsertTextFormat,
                    InsertText = k.InsertText,
                    Detail = k.Detail,
                    Command = k.Command,
                    SortText = "6" + k.Label,
                }),
            ],
        };

    /// <summary>
    /// Enumerates the installed font families and, for the embeddable ones (class
    /// <see cref="FontEmbedInfo.FontEmbedClass.Free"/> or
    /// <see cref="FontEmbedInfo.FontEmbedClass.Gray"/>), yields the family, its class,
    /// and whether it covers Japanese. Every SkiaSharp call is guarded so a font that
    /// fails to load or classify is simply skipped, never thrown out of completion.
    /// </summary>
    private static IEnumerable<(string Family, FontEmbedInfo.FontEmbedClass Cls, bool Cjk)>
        EnumerateInstalledEmbeddableFonts()
    {
        var result = new List<(string, FontEmbedInfo.FontEmbedClass, bool)>();
        string[] families;
        try
        {
            families = SKFontManager.Default.FontFamilies.ToArray();
        }
        catch
        {
            return result; // no font manager — offer nothing rather than throw
        }
        foreach (var family in families)
        {
            if (string.IsNullOrWhiteSpace(family))
                continue;
            try
            {
                var cls = FontEmbedInfo.Classify(family);
                if (cls is not (FontEmbedInfo.FontEmbedClass.Free or FontEmbedInfo.FontEmbedClass.Gray))
                    continue; // not installed-and-embeddable (Forbidden / NotFound)
                // Does the family cover Japanese? Probe 'か' (Hiragana KA, U+304B) —
                // a zero glyph id means the codepoint is not covered.
                bool cjk = false;
                var tf = SKTypeface.FromFamilyName(family);
                if (tf != null)
                    cjk = tf.GetGlyph(0x304B) != 0;
                result.Add((family, cls, cjk));
            }
            catch
            {
                // A font that fails to load / probe is skipped.
            }
        }
        return result;
    }

    /// <summary>
    /// Builds the <c>font "…"</c> completion items from a classified family list.
    /// Split from the system enumeration so it is unit-testable with a synthetic list.
    /// Keeps only the embeddable classes (<see cref="FontEmbedInfo.FontEmbedClass.Free"/>
    /// / <see cref="FontEmbedInfo.FontEmbedClass.Gray"/>); each item's detail states the
    /// license class and notes CJK coverage; the sort key floats Free before Gray and,
    /// within a class, CJK-capable families first.
    /// </summary>
    internal static CompletionList BuildFontNameCompletions(
        IEnumerable<(string Family, FontEmbedInfo.FontEmbedClass Cls, bool Cjk)> fonts)
    {
        var items = new List<CompletionItem>();
        foreach (var (family, cls, cjk) in fonts)
        {
            if (cls is not (FontEmbedInfo.FontEmbedClass.Free or FontEmbedInfo.FontEmbedClass.Gray))
                continue; // Forbidden (fsType blocks embedding) / NotFound — never offered
            // A family the bundle shadows is never offered off the machine: the engine
            // measures and draws these names from the bundled files no matter what is
            // installed (TextFontMetrics consults the bundle before the machine), so the
            // installed row would advertise a face the engine will silently not use — and
            // on a machine that installs TeX Gyre the same name appeared twice, with the
            // system row carrying the classification and the sort.
            if (TextFontMetrics.IsBundledFamilyName(family))
                continue;
            string detail = cls == FontEmbedInfo.FontEmbedClass.Free
                ? "embeddable (OFL/libre)"
                : "embeddable - license unverified";
            if (cjk)
                detail += " - CJK";
            items.Add(new CompletionItem
            {
                Label = family,
                Kind = CompletionItemKind.Value,
                Detail = detail,
                // Free before Gray; within a class, CJK-capable first; then by name.
                SortText = (cls == FontEmbedInfo.FontEmbedClass.Free ? "0" : "1")
                    + (cjk ? "0" : "1") + family,
            });
        }
        return new CompletionList { Items = items.ToArray() };
    }

    // The written tempo forms — a bare BPM, a marking text, a beat-unit equation, then one
    // row per FEEL WORD the compiler reads (TempoValue.FeelWords: swing, shuffle; the list
    // had a hand-written `swing` row and no `shuffle` row until 2026-09-10). Completing the
    // `tempo` keyword re-opens suggestions (Command) so these forms enumerate right after
    // it; the Insert holds each form's placeholder snippet.
    private static IEnumerable<(string Label, string Insert, string Detail)> TempoForms()
    {
        yield return ("120", "${1:120}", "Metronome mark: ♩ = 120");
        yield return ("\"Allegro\" 132", "\"${1:Allegro}\" ${2:132}", "Marking text + BPM: Allegro (♩ = 132)");
        yield return ("\"Grave\" 4 = 54", "\"${1:Grave}\" ${2:4} = ${3:54}", "Marking + beat unit = BPM (4. = dotted unit)");
        foreach (string feel in LanguageVocabulary.TempoFeelWords)
            yield return ($"120 {feel}", "${1:120} " + feel,
                $"{char.ToUpperInvariant(feel[0])}{feel[1..]} feel (eighths; '{feel} 16' for sixteenths)");
        // The feel word alone: the swing equation with no metronome mark (`tempo swing`).
        foreach (string feel in LanguageVocabulary.TempoFeelWords)
            yield return (feel, feel,
                $"{char.ToUpperInvariant(feel[0])}{feel[1..]} equation alone, no metronome mark");
    }

    /// <summary>The written tempo forms, as fill-in snippets — after <c>tempo</c>
    /// nothing else fits (a bare BPM, a marking text, a beat-unit equation, or
    /// a swing / shuffle feel).</summary>
    internal static CompletionList GetTempoCompletions()
    {
        return new CompletionList
        {
            Items = TempoForms().Select((t, i) => new CompletionItem
            {
                Label = t.Label,
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = t.Insert,
                Detail = t.Detail,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    /// <summary>
    /// The feel words after a tempo's bpm (<c>tempo 100 |</c>) — one row per word the
    /// compiler reads (<see cref="LanguageVocabulary.TempoFeelWords"/>), plus the sixteenth
    /// form of each.
    /// </summary>
    /// <param name="bpm">The bpm before the caret, as written.</param>
    /// <param name="touching">Whether the caret still touches the bpm (no space typed): the
    /// editor then filters by the NUMBER, so each row filters as <c>100 swing</c> and replaces
    /// the number with it.</param>
    internal static CompletionList GetTempoFeelCompletions(string bpm, bool touching)
    {
        var items = new List<CompletionItem>();
        int i = 0;
        foreach (string feel in LanguageVocabulary.TempoFeelWords)
        {
            string name = $"{char.ToUpperInvariant(feel[0])}{feel[1..]}";
            foreach (var (label, detail) in new[]
            {
                (feel, $"{name} feel on the eighths"),
                ($"{feel} 16", $"{name} feel on the sixteenths"),
            })
            {
                items.Add(new CompletionItem
                {
                    Label = label,
                    Kind = CompletionItemKind.Keyword,
                    Detail = detail,
                    InsertText = touching ? $"{bpm} {label}" : label,
                    FilterText = touching ? $"{bpm} {label}" : label,
                    SortText = (i++).ToString("D2"),
                });
            }
        }
        // `tempo "Tempo I" 4 = 92 bare` (2026-11-12): the count is played and not printed.
        items.Add(TempoBareItem(touching ? bpm : null, i));
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>The <c>bare</c> row a tempo's count may be followed by:
    /// <see cref="TempoValue.BareWord"/>, which ends the run. Offered after a feel word too when
    /// the run has a count (<c>tempo "Swing" 4 = 120 swing bare</c>; until 2026-11-12 that list
    /// was the swung values' alone) — <c>tempo swing</c> has no count to hide.</summary>
    /// <param name="touched">The item the caret still touches, which the row then replaces
    /// and filters by, or null when a space has been typed.</param>
    /// <param name="order">The row's place in the list.</param>
    private static CompletionItem TempoBareItem(string? touched, int order) => new()
    {
        Label = TempoValue.BareWord,
        Kind = CompletionItemKind.Keyword,
        Detail = "Play the count, print only the words: tempo \"Tempo I\" 4 = 92 bare",
        InsertText = touched != null ? $"{touched} {TempoValue.BareWord}" : TempoValue.BareWord,
        FilterText = touched != null ? $"{touched} {TempoValue.BareWord}" : TempoValue.BareWord,
        SortText = order.ToString("D2"),
    };

    /// <summary>
    /// The swung note value after a tempo's feel word (<c>tempo 120 swing |</c>,
    /// <c>tempo swing |</c>): <c>8</c> and <c>16</c> — the two values the equation draws
    /// (user requests, 2026-09-26).
    /// </summary>
    /// <param name="feel">The feel word before the caret, as written.</param>
    /// <param name="touching">Whether the caret still touches the word: the editor then
    /// filters by the WORD, so a row filters as <c>swing 16</c> and replaces it.</param>
    /// <param name="bare">Whether the run has a count: <c>bare</c> is then offered after the
    /// values (<see cref="TempoBareItem"/>).</param>
    internal static CompletionList GetTempoSubdivisionCompletions(string feel, bool touching, bool bare = false)
    {
        string name = $"{char.ToUpperInvariant(feel[0])}{feel[1..]}";
        var values = new[] { ("8", "eighths"), ("16", "sixteenths") };
        return new CompletionList
        {
            Items = values.Select((v, i) => new CompletionItem
            {
                Label = v.Item1,
                Kind = CompletionItemKind.Value,
                Detail = $"{name} feel on the {v.Item2}",
                InsertText = touching ? $"{feel} {v.Item1}" : v.Item1,
                FilterText = touching ? $"{feel} {v.Item1}" : v.Item1,
                SortText = i.ToString("D2"),
            }).Concat(bare ? [TempoBareItem(touching ? feel : null, values.Length)] : []).ToArray(),
        };
    }

    /// <summary>Common meters offered after <c>time</c>.</summary>
    internal static CompletionList GetTimeCompletions()
    {
        var meters = new (string Label, string Detail)[]
        {
            ("4/4", "Common time (engraved as C)"),
            ("3/4", "Waltz / minuet"),
            ("2/4", "March / polka"),
            ("2/2", "Cut time (engraved as ¢)"),
            ("6/8", "Compound duple (jig)"),
            ("9/8", "Compound triple (slip jig)"),
            ("12/8", "Compound quadruple (shuffle)"),
            ("3/8", "Fast triple"),
            ("5/4", "Quintuple"),
            ("7/8", "Septuple"),
            // Senza misura (GRAMMAR TimeDecl: `time none`) — unmetered until the next
            // `time N/M`; a measure ends only at a written `|`. Absent until 2026-09-10.
            ("none", "Senza misura: unmetered until the next time N/M (a bar ends only at a written |; LilyPond \\cadenzaOn)"),
        };
        return new CompletionList
        {
            Items = meters.Select((t, i) => new CompletionItem
            {
                Label = t.Label,
                Kind = CompletionItemKind.EnumMember,
                Detail = t.Detail,
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }

    /// <summary>Common pickup lengths offered after <c>partial</c> (the note-
    /// duration grammar: number + optional dots).</summary>
    internal static CompletionList GetPartialCompletions()
    {
        var durations = new (string Label, string Detail)[]
        {
            ("4", "Quarter-note pickup"),
            ("8", "Eighth-note pickup"),
            ("2", "Half-note pickup"),
            ("4.", "Dotted-quarter pickup"),
            ("2.", "Dotted-half pickup (three quarters)"),
            ("8.", "Dotted-eighth pickup"),
        };
        return new CompletionList
        {
            Items = durations.Select((t, i) => new CompletionItem
            {
                Label = t.Label,
                Kind = CompletionItemKind.EnumMember,
                Detail = t.Detail,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // Insert, prose and retrigger per score-item keyword. Membership decides NOTHING — the
    // keywords and their order come from the compiler (LanguageVocabulary.ScoreItemKeywords =
    // SyntaxFacts.ScoreItemKeywordVocabulary, held to ParseRenderItem by DocKeywordListTests).
    // A keyword the compiler grows and this table has not heard of is still offered, inserting
    // itself with a value slot and a generic description. Until 2026-09-10 this table WAS the
    // list — the shape that drifted for the clefs and the part properties, and that had
    // already dropped the four staff groups once.
    //
    // Retrigger = the item takes a part-name reference next, so re-open the completion popup
    // after inserting the keyword and list the declared parts. A keyword that opens a BRACE
    // body does not retrigger — the caret lands inside the block, where the next completion
    // request answers on its own.
    private static readonly Dictionary<string, (string Insert, string Detail, bool Retrigger)>
        ScoreItemDetails = new(StringComparer.Ordinal)
        {
            ["staff"] = ("staff $0", "A staff rendering the named part", true),
            ["grandStaff"] = ("grandStaff {\n\t$0\n}", "Braced staff group (piano)", false),
            ["staffGroup"] = ("staffGroup {\n\t$0\n}", "Bracketed staff group (orchestral family)", false),
            ["choirStaff"] = ("choirStaff {\n\t$0\n}", "Choir staff group (vocal ensemble)", false),
            // These two take an optional clef before their brace: the item writes the keyword and
            // re-opens the popup on the clefs and the brace (GetOneStaffHeadCompletions, owner's
            // request 2026-10-24) instead of writing the brace itself.
            ["condensedStaff"] = ("condensedStaff $0",
                "One staff carrying several parts as voices — bare part names inside", true),
            ["combinedStaff"] = ("combinedStaff $0",
                "Two parts merged onto one staff, a2 where they agree — bare part names inside", true),
            ["tab"] = ("tab $0", "A tablature staff for the named part", true),
            ["ossia"] = ("ossia $0", "An ossia staff (small alternative reading) for the named part", true),
            ["chords"] = ("chords $0", "Chord row (no staff) for the named chord part", true),
            ["lyrics"] = ("lyrics $0", "Lyrics row (no staff) for the named lyrics part", true),
            ["strokes"] = ("strokes $0", "The named strokes part's one-line staff (slash heads) — or `chords NAME plays STROKES`", true),
            ["title"] = ("title \"$0\"", "This score's own title, overriding the file's", false),
            ["subtitle"] = ("subtitle \"$0\"", "This score's own subtitle, overriding the file's", false),
            ["composer"] = ("composer \"$0\"", "This score's own composer, overriding the file's", false),
            ["poet"] = ("poet \"$0\"", "This score's own poet, overriding the file's", false),
            ["arranger"] = ("arranger \"$0\"", "This score's own arranger, overriding the file's", false),
            ["copyright"] = ("copyright \"$0\"", "This score's own copyright line, overriding the file's", false),
            ["fonts"] = ("fonts $0", "This score's faces: reference a named top-level fonts block", true),
            ["paper"] = ("paper $0", "This score's page: reference a named top-level paper block", true),
            ["layout"] = ("layout $0", "This score's display switches (marks, barNumbers): reference a named top-level layout block", true),
        };

    /// <summary>
    /// <c>condensedStaff ▮</c> / <c>combinedStaff ▮</c> before the brace (owner's request
    /// 2026-10-24: the clefs open right after the keyword): the brace with no clef — the staff
    /// takes its first part's — then the clefs the staff may take
    /// (<see cref="LanguageVocabulary.ClefNames"/>, the five a music <c>clef</c> takes, in
    /// <see cref="ClefOrder"/>). Each item writes its braces too — the body on its own indented
    /// line, as the groups' snippets do — and re-opens the popup inside on the part names.
    /// <para>When the body is already written after the caret (<c>condensedStaff ▮ { melody p2 }</c>
    /// — a clef added later), a clef item writes its word alone and the brace item is not
    /// offered (owner's report 2026-10-24: the item wrote a second, empty body before it).</para>
    /// </summary>
    internal static CompletionList GetOneStaffHeadCompletions(string text = "", int offset = 0)
    {
        int next = offset;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
            next++;
        bool bodyWritten = next < text.Length && text[next] == '{';
        var suggestParts = new Command { Title = "Suggest part name", CommandIdentifier = "editor.action.triggerSuggest" };
        var items = new List<CompletionItem>();
        if (!bodyWritten)
            items.Add(new CompletionItem
            {
                Label = "{ }",
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "{\n\t$0\n}",
                Detail = "No clef: the staff takes its first part's",
                SortText = "00",
                Command = suggestParts,
            });
        var clefs = LanguageVocabulary.ClefNames
            .OrderBy(n => ClefOrder.ToList().IndexOf(n) is var i && i >= 0 ? i : int.MaxValue).ToList();
        for (int i = 0; i < clefs.Count; i++)
            items.Add(new CompletionItem
            {
                Label = clefs[i],
                Kind = CompletionItemKind.EnumMember,
                InsertTextFormat = InsertTextFormat.Snippet,
                // The body on its own lines, as the groups' snippets write it (owner's request
                // 2026-10-24: `condensedStaff treble {` / the caret indented / `}`).
                InsertText = bodyWritten ? clefs[i] : clefs[i] + " {\n\t$0\n}",
                Detail = ClefDetails.TryGetValue(clefs[i], out var d) ? d : null,
                SortText = (i + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
                Command = bodyWritten ? null : suggestParts,
            });
        // The staff's own name (owner's decision 2026-11-15): a string before the brace, after
        // the clefs in the list as it is after the clef in the row.
        items.Add(new CompletionItem
        {
            Label = "\"name\"",
            Kind = CompletionItemKind.Snippet,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = bodyWritten ? "\"$0\"" : "\"${1:name}\" {\n\t$0\n}",
            Detail = "The staff's name, left of the first system — a second string is the short name of the later systems",
            SortText = (clefs.Count + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
            Command = bodyWritten ? null : suggestParts,
        });
        return new CompletionList { Items = [.. items] };
    }

    /// <summary>The render-spec keywords valid inside a score / grandStaff body — READ FROM
    /// THE COMPILER (<see cref="LanguageVocabulary.ScoreItemKeywords"/>, in its order); this
    /// file supplies only each keyword's insert, prose and retrigger.</summary>
    internal static CompletionList GetScoreBlockCompletions()
    {
        return new CompletionList
        {
            Items =
            [
                .. LanguageVocabulary.ScoreItemKeywords.Select((keyword, i) =>
                {
                    (string Insert, string Detail, bool Retrigger) d = ScoreItemDetails.TryGetValue(keyword, out var found)
                        ? found : (keyword + " $0", "Render item", false);
                    return new CompletionItem
                    {
                        Label = keyword,
                        Kind = CompletionItemKind.Keyword,
                        InsertTextFormat = InsertTextFormat.Snippet,
                        InsertText = d.Insert,
                        Detail = d.Detail,
                        SortText = i.ToString("D2"),
                        Command = d.Retrigger
                            ? new Command { Title = "Suggest part name", CommandIdentifier = "editor.action.triggerSuggest" }
                            : null,
                    };
                }),
                // …and the one item whose word is not reserved (the compiler's list is its
                // keywords): `mix`, last, beside the other references.
                ScoreMixItem(LanguageVocabulary.ScoreItemKeywords.Count.ToString("D2")),
            ]
        };
    }

    /// <summary>
    /// When a <c>{</c> already follows the word being completed (<c>▮ { staff melody … }</c> — a
    /// keyword written in front of a body), the items that would write a body of their own write
    /// their keyword alone, and do not re-open the popup (owner's report 2026-10-24: completing
    /// <c>grandStaff</c> there wrote an empty <c>{ }</c> before the written one); and
    /// <c>condensedStaff</c> / <c>combinedStaff</c> rewrite a written group body of <c>staff</c>
    /// rows into their bare names (<c>▮ { staff treble melody … }</c> →
    /// <c>condensedStaff treble { melody … }</c>).
    /// </summary>
    internal static CompletionList KeywordOnlyBeforeAWrittenBody(CompletionList list, string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
        int wordStart = offset;
        while (wordStart > 0 && IsWordChar(text[wordStart - 1]))
            wordStart--;
        int wordEnd = offset;
        while (wordEnd < text.Length && IsWordChar(text[wordEnd]))
            wordEnd++;   // the rest of the word the item replaces
        int next = wordEnd;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
            next++;
        if (next >= text.Length || text[next] != '{')
            return list;
        foreach (var item in list.Items)
        {
            if (item.Label is not { } label)
                continue;
            // condensedStaff / combinedStaff: the written group body goes onto one staff — its
            // `staff [clef]` words go and the common clef follows the keyword (owner's request
            // 2026-10-24, NoteStepper.OneStaffHeadBeforeABody). A body that does not go onto one
            // staff keeps the item as it is (the keyword, then the clefs, which write words only).
            if (IsBarePartNameGroup(label)
                && LilySharp.Core.Editing.NoteStepper.OneStaffHeadBeforeABody(text, wordStart, wordEnd, label)
                    is { } oneStaff)
            {
                item.InsertText = oneStaff.Head;
                item.InsertTextFormat = InsertTextFormat.Plaintext;
                item.Command = null;
                item.AdditionalTextEdits = [.. oneStaff.BodyEdits.Select(e =>
                {
                    var (sl, sc) = GetLineAndCharacter(text, e.Start);
                    var (el, ec) = GetLineAndCharacter(text, e.End);
                    return new TextEdit
                    {
                        Range = new LilySharp.Lsp.Protocol.Range { Start = new Position(sl, sc), End = new Position(el, ec) },
                        NewText = e.NewText,
                    };
                })];
                continue;
            }
            if (item.InsertText is { } insert && insert.Contains('{')
                && insert.StartsWith(label, StringComparison.Ordinal))
            {
                item.InsertText = label;
                item.InsertTextFormat = InsertTextFormat.Plaintext;
                item.Command = null;
            }
        }
        return list;
    }

    /// <summary>
    /// Inside <c>grandStaff</c> / <c>staffGroup</c> / <c>choirStaff</c>: the body is a
    /// run of one-staff items — <c>staff</c>, <c>condensedStaff { … }</c>,
    /// <c>combinedStaff { … }</c> — and nested groups of any of the three types, with
    /// <c>lyrics NAME [on PART]</c> rows between them (a row with no <c>on</c> is the plain
    /// staff above's verse, LYS6012 without one), so that is the whole list. Anything else is LYS6011.
    /// </summary>
    internal static CompletionList GetStaffGroupBlockCompletions() => new()
    {
        Items =
        [
            new CompletionItem
            {
                Label = "staff",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "staff $0",
                Detail = "A staff of this group, rendering the named part",
                SortText = "0",
                Command = new Command
                {
                    Title = "Suggest part name",
                    CommandIdentifier = "editor.action.triggerSuggest",
                },
            },
            new CompletionItem
            {
                Label = "condensedStaff",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "condensedStaff $0",
                Detail = "One staff of this group carrying several parts as voices",
                SortText = "1",
                // The clefs and the brace next (GetOneStaffHeadCompletions).
                Command = new Command
                {
                    Title = "Suggest clef",
                    CommandIdentifier = "editor.action.triggerSuggest",
                },
            },
            new CompletionItem
            {
                Label = "combinedStaff",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "combinedStaff $0",
                Detail = "One staff of this group merging two parts (a2 / Solo)",
                SortText = "2",
                Command = new Command
                {
                    Title = "Suggest clef",
                    CommandIdentifier = "editor.action.triggerSuggest",
                },
            },
            new CompletionItem
            {
                Label = "grandStaff",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "grandStaff { $0 }",
                Detail = "A braced group inside this group (the piano in the orchestra)",
                SortText = "3",
            },
            new CompletionItem
            {
                Label = "staffGroup",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "staffGroup { $0 }",
                Detail = "A bracketed group inside this group, bar lines drawn through (a sub-bracket)",
                SortText = "4",
            },
            new CompletionItem
            {
                Label = "choirStaff",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "choirStaff { $0 }",
                Detail = "A bracketed group inside this group, bar lines kept per staff",
                SortText = "5",
            },
            new CompletionItem
            {
                Label = "lyrics",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "lyrics $0",
                Detail = "A verse row under the staff above (the track must sing that staff's part)",
                SortText = "6",
                Command = new Command
                {
                    Title = "Suggest lyrics name",
                    CommandIdentifier = "editor.action.triggerSuggest",
                },
            },
        ]
    };

    /// <summary>The two staff selectors as <c>as …</c> items — the line count and hara-kiri.
    /// Each inserts its keyword and re-opens the popup on its value list. Both moved OFF
    /// the part header (lines 2026-08-19, removeEmpty 2026-09-08, user decisions): they are
    /// properties of THIS rendering, so the same part can print five-lined in the full score
    /// and one-lined in a lead sheet, and hide its empty systems in one score only.</summary>
    private static CompletionItem[] StaffSelectorItems(string prefix) =>
    [
        new CompletionItem
        {
            Label = prefix + "lines",
            Kind = CompletionItemKind.Keyword,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = prefix + "lines $0",
            Detail = "Staff-line count for this staff - 1 is a one-line rhythm staff",
            SortText = "0",
            Command = new Command
            {
                Title = "Suggest line count",
                CommandIdentifier = "editor.action.triggerSuggest",
            },
        },
        new CompletionItem
        {
            Label = prefix + "removeEmpty",
            Kind = CompletionItemKind.Keyword,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = prefix + "removeEmpty $0",
            Detail = "Hara-kiri: hide this staff in rest-only systems "
                     + $"({string.Join(" | ", LanguageVocabulary.RemoveEmptyValues)})",
            SortText = "1",
            Command = new Command
            {
                Title = "Suggest value",
                CommandIdentifier = "editor.action.triggerSuggest",
            },
        },
        // How THIS staff prints its part (2026-10-11): `written` in its player's key, `concert`
        // as it sounds — over the score's own `pitch` (Semantics.ConcertPitch.PageMode).
        new CompletionItem
        {
            Label = prefix + "pitch",
            Kind = CompletionItemKind.Keyword,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = prefix + "pitch $0",
            Detail = "How this staff prints a transposing part: transposed (the player's key) | concert (as it sounds)",
            SortText = "2",
            Command = new Command
            {
                Title = "Suggest value",
                CommandIdentifier = "editor.action.triggerSuggest",
            },
        },
    ];

    /// <summary>A selector list without <c>pitch</c> when the caret is in an <c>ossia</c>
    /// row, which does not take it (an ossia prints as its part's staff does).</summary>
    internal static CompletionList WithoutOssiaPitch(CompletionList list, string text, int offset)
        => InAnOssiaRow(text, offset)
            ? new CompletionList
            {
                IsIncomplete = list.IsIncomplete,
                Items = list.Items.Where(i => i.Label is not ("pitch" or "as pitch")).ToArray(),
            }
            : list;

    /// <summary>After <c>staff NAME</c> / <c>ossia NAME</c>: the <c>as lines N</c> /
    /// <c>as removeEmpty V</c> selectors, then the ordinary render-item continuations so a
    /// following staff/chords/lyrics is not blocked — the same shape as
    /// <see cref="GetChordAttachNameCompletions"/>.
    /// </summary>
    internal static CompletionList GetStaffAttachNameCompletions()
    {
        var items = new System.Collections.Generic.List<CompletionItem>(StaffSelectorItems("as "));
        // The next render item can also start here; keep those, sorted after.
        foreach (var it in GetScoreBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// After a COMPLETE selector in a staff row (<c>staff m as lines 1 ▮</c>): the chain may
    /// go on — <c>{ StaffSelector }</c> shares the one <c>as</c>, so the next selector is
    /// written BARE — or the row may end, so the ordinary continuations follow.
    /// </summary>
    /// <remarks>
    /// The selectors already written are dropped: writing one twice is consumed by
    /// ConsumeStaffSelectors and means nothing, and a popup that offers it is proposing a
    /// spelling with no effect. ⚠️ This position fell to the plain score list until
    /// 2026-09-12 — the row's readers counted words and the chain is the one clause whose
    /// length has no bound.
    /// </remarks>
    internal static CompletionList GetStaffSelectorChainCompletions(string text, int offset)
        => SelectorChainList(text, offset, GetScoreBlockCompletions().Items);

    /// <summary>The same position inside a staff group: the group's narrow continuations
    /// (a chords row in there is LYS6011), never the score-wide list.</summary>
    internal static CompletionList GetGroupStaffSelectorChainCompletions(string text, int offset)
        => SelectorChainList(text, offset, GetStaffGroupBlockCompletions().Items);

    private static CompletionList SelectorChainList(string text, int offset, CompletionItem[] continuations)
    {
        var written = StaffSelectorsWritten(text, offset);
        var items = StaffSelectorItems("")
            .Where(s => !written.Contains(s.Label!, StringComparer.Ordinal))
            .ToList();
        foreach (var it in continuations)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>After <c>staff NAME</c> INSIDE a staff group: the
    /// <c>as …</c> selectors, then the group's own narrow continuations
    /// (<c>staff</c> / <c>lyrics</c> — a group refuses the wider score list,
    /// LYS6011), the group-body sibling of
    /// <see cref="GetStaffAttachNameCompletions"/>.</summary>
    internal static CompletionList GetGroupStaffAttachNameCompletions()
    {
        var items = new System.Collections.Generic.List<CompletionItem>(StaffSelectorItems("as "));
        foreach (var it in GetStaffGroupBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>The lyrics tracks a score's <c>lyrics ▮</c> row offers. The row follows the staff
    /// above it, so the name alone is what it takes.</summary>
    internal static CompletionList GetLyricsRowNameCompletions(string text, int offset, string? syllableLanguage = null)
        => new() { Items = [.. GetDeclaredNameCompletions(text, "lyrics", "Lyrics part").Items, .. GeneratedLyricsItems(forSinger: false, syllableLanguage)] };

    /// <summary>The language a file's words are in where a track says none: the one a syllable
    /// written in a track's place is offered in (<see cref="SyllableItems"/>).</summary>
    internal static string FileLyricLanguage(SyntaxTree tree) => LilySharp.Core.Music.LyricLanguage.ReaderOf(tree.GetRoot())(null);

    /// <summary>
    /// A few syllables to sing or print every note on (owner's decision 2026-11-18:
    /// <c>sings "la"</c>, <c>lyrics "la" on PART</c>), in the script of <paramref name="language"/>.
    /// Any string is taken there: these are the usual ones, to show the form.
    /// </summary>
    private static CompletionItem[] SyllableItems(string language)
    {
        string[] syllables = language switch
        {
            "ja" => ["ラ", "ル", "ア", "ウ"],
            "zh" => ["啦", "噜", "啊", "呜"],
            "ko" => ["라", "루", "아", "우"],
            _ => ["la", "lu", "ah", "oo"],
        };
        return [.. syllables.Select((s, i) => new CompletionItem
        {
            Label = $"\"{s}\"",
            Kind = CompletionItemKind.Value,
            Detail = $"Every note on {s} (any syllable can be written)",
            SortText = "8c" + i,
        })];
    }

    /// <summary>The words a file need not write (docs/lyrics-singer-design.md §6): a singer can
    /// hum or sing the note names, and a row can print the note names (humming has nothing to print).
    /// With <paramref name="syllableLanguage"/>, the syllables of that language too.</summary>
    private static CompletionItem[] GeneratedLyricsItems(bool forSinger, string? syllableLanguage = null)
    {
        if (syllableLanguage != null)
            return [.. GeneratedLyricsItems(forSinger), .. SyllableItems(syllableLanguage)];
        var solfege = new CompletionItem
        {
            Label = LilySharp.Core.Music.GeneratedLyrics.Solfege,
            Kind = CompletionItemKind.Keyword,
            Detail = "The note names, made from the notes",
            SortText = "8b",
        };
        return forSinger
            ?
            [
                new CompletionItem
                {
                    Label = LilySharp.Core.Music.GeneratedLyrics.Hum,
                    Kind = CompletionItemKind.Keyword,
                    Detail = "Hums the notes",
                    SortText = "8a",
                },
                solfege,
            ]
            : [solfege];
    }


    /// <summary>The <c>on</c> keyword item a lyrics ROW offers after its track
    /// name — THIS ROW's melody (<c>lyrics verse on melody</c>), so one verse can
    /// follow another part or
    /// be placed under several staves. Shared by the score-body and group-body
    /// row contexts.</summary>
    private static CompletionItem RowSingsItem() => new()
    {
        Label = "on",
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = "on $0",
        Detail = "The part whose notes these words follow",
        SortText = "0",
        Command = new Command
        {
            Title = "Suggest part name",
            CommandIdentifier = "editor.action.triggerSuggest",
        },
    };

    /// <summary>A score's list of parts (after <c>staff</c>) or of lyrics tracks (after
    /// <c>lyrics</c>) with the singers the file's lines name (docs/lyrics-singer-design.md §13):
    /// <c>staff carol</c> is the staff of what carol sings, <c>lyrics carol</c> her words. A name
    /// a part (or a track) has is that part's, and is in the list already.</summary>
    private static CompletionList WithSingers(CompletionList list, Document doc, bool staves)
    {
        var root = doc.Tree.GetRoot();
        var names = staves ? LilySharp.Core.Music.LyricSinger.SingerNames(root) : LilySharp.Core.Music.LyricSinger.SingerWordNames(root);
        if (names.Count == 0)
            return list;
        var singers = LilySharp.Core.Music.LyricSinger.LinesOf(root).Where(l => l.Person != null && names.Contains(l.Person))
            .GroupBy(l => l.Person!, StringComparer.Ordinal)
            .Select((g, i) => new CompletionItem
            {
                Label = g.Key,
                Kind = CompletionItemKind.Reference,
                Detail = (staves ? "The staff of what " + g.Key + " sings" : "The words " + g.Key + " sings")
                    + (g.First().Part is { } part ? " (on " + part + ")" : ""),
                SortText = "4" + i.ToString("D3"),
            });
        return new CompletionList { Items = [.. list.Items, .. singers] };
    }

    /// <summary>The part a singer line names BEFORE its <c>sings</c> (<c>singer alice on lead sings ▮</c>),
    /// or null: the words-first order, whose part (if any) comes after the words.</summary>
    private static string? SingerPartBefore(string text, int offset)
    {
        int end = Math.Clamp(offset, 0, text.Length);
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        var m = VocabularySingerPartBeforeSingsRegex().Match(text[lineStart..end]);
        return m.Success ? m.Groups["part"].Value : null;
    }

    [GeneratedRegex(@"[ \t]on[ \t]+(?<part>[^\s{}""]+)[ \t]+sings[ \t]+[^\s{}""]*$")]
    private static partial Regex VocabularySingerPartBeforeSingsRegex();

    /// <summary>The words a line that sings <paramref name="part"/> may name: the tracks the part
    /// names, in its order; with none, every lyrics track of the file; then the words made from
    /// the notes.</summary>
    private static CompletionItem[] SingerWordsOfPart(Document doc, string part)
    {
        var root = doc.Tree.GetRoot();
        var own = LilySharp.Core.Music.LyricBindings.TracksOfPart(root, part);
        var languageOf = LilySharp.Core.Music.LyricLanguage.ReaderOf(root);
        var names = own.Count > 0 ? own
            : root.DescendantNodes<LyricsBlockSyntax>().Select(b => b.VoiceName).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        string LanguageName(string track)
            => LilySharp.Core.Music.LyricLanguage.Names.FirstOrDefault(n => LilySharp.Core.Music.LyricLanguage.CodeOf(n) == languageOf(track)) ?? languageOf(track);
        return
        [
            .. names.Where(n => !LilySharp.Core.Music.GeneratedLyrics.IsGenerated(n) && n.Length > 0).Select((n, i) => new CompletionItem
            {
                Label = n,
                Kind = CompletionItemKind.Reference,
                Detail = (own.Count > 0 ? "The words " + part + " names" : "Lyrics") + " (" + LanguageName(n) + ")",
                SortText = "0" + i.ToString("D3"),
            }),
            .. GeneratedLyricsItems(forSinger: true, languageOf(null)),
        ];
    }

    /// <summary>After a singer line's voice (<c>singer alice female ▮</c>): <c>sings</c>, and —
    /// until the line says one — <c>language</c>, the language the singer sings: which of a
    /// part's several lyrics a line that names none sings (owner's decision 2026-11-12).</summary>
    private static CompletionItem[] SingerVoiceItems(string text, int offset)
    {
        int end = Math.Clamp(offset, 0, text.Length);
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        string line = text[lineStart..end];
        var names = LilySharp.Core.Music.LyricLanguage.Names;
        if (names.Any(n => CompiledRegex.Get(@"[ \t]" + n + @"[ \t]").IsMatch(line)))
            return [SingerOnItem(), SingsKeywordItem()];
        return
        [
            SingerOnItem(),
            SingsKeywordItem(),
            .. names.Select((n, i) => new CompletionItem
            {
                Label = n,
                Kind = CompletionItemKind.EnumMember,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = n + " $0",
                Detail = "The language this singer sings: narrows the voices, and of a part's several lyrics sings the ones in it",
                SortText = "1" + i,
                Command = new Command { Title = "Suggest voice", CommandIdentifier = "editor.action.triggerSuggest" },
            }),
        ];
    }

    /// <summary>The <c>on</c> of a <c>singer</c> line, first in its list (the part before the words,
    /// owner's decision 2026-11-12), the list of the parts opening after it.</summary>
    private static CompletionItem SingerOnItem() => new()
    {
        Label = "on",
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = "on $0",
        Detail = "Whose notes this voice sings: the part",
        SortText = " 0",
        Command = new Command { Title = "Suggest part", CommandIdentifier = "editor.action.triggerSuggest" },
    };

    /// <summary>The <c>sings</c> of a <c>singer</c> line, the list of the words opening after it.</summary>
    private static CompletionItem SingsKeywordItem() => new()
    {
        Label = "sings",
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = "sings $0",
        Detail = "Which words this voice sings",
        SortText = "0",
        Command = new Command { Title = "Suggest lyrics", CommandIdentifier = "editor.action.triggerSuggest" },
    };

    /// <summary>
    /// The words a <c>singer … sings ▮</c> line may name, each going on to <c>on</c> and the list
    /// of parts (owner's request 2026-11-11: the line is written from lists — the voice, the words,
    /// the part — with no word typed between): the item writes the name and <c> on </c>, and asks
    /// the list again, where <see cref="CompletionContext.AfterSingsTarget"/> names the parts. A
    /// line that already says something after the caret (its <c>on PART</c>, when the words alone
    /// are changed) keeps the plain name.
    /// </summary>
    internal static CompletionItem[] SingerWordsGoOnToOn(CompletionItem[] words, string text, int offset)
    {
        int at = Math.Clamp(offset, 0, text.Length);
        int end = text.IndexOf('\n', at);
        string rest = text[at..(end < 0 ? text.Length : end)];
        int comment = rest.IndexOf("//", StringComparison.Ordinal);
        if (comment >= 0)
            rest = rest[..comment];
        if (rest.Trim().Length > 0)
            return words;
        foreach (var item in words)
        {
            item.InsertText = item.Label + " on ";
            item.Command = new Command { Title = "Suggest the part", CommandIdentifier = "editor.action.triggerSuggest" };
        }
        return words;
    }

    private static CompletionItem RowOnItem(string sort)
    {
        var item = RowSingsItem();
        item.SortText = sort;
        return item;
    }

    /// <summary>The top-level <c>singer</c>: the word and a space, where the editor then lists
    /// <c>female</c>, <c>male</c> and the voices (owner's report 2026-11-09, session 1203: with the
    /// quotes written, a gender could no longer be chosen).</summary>
    private static CompletionItem SingerItem(string sort) => new()
    {
        Label = LilySharp.Core.Music.LyricSinger.Keyword,
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = "singer $0",
        Detail = "Who sings these words: a voice, or a gender",
        SortText = sort,
        Command = new Command { Title = "Suggest singer", CommandIdentifier = "editor.action.triggerSuggest" },
    };

    /// <summary>A score's list with <c>singer</c> where a line of its own can start: the word is not
    /// reserved and is no render item, so it is offered only at the head of a line.
    /// <para>…and after it this score's own text, the fence, where the line holds nothing
    /// else (owner's request 2026-11-13, <see cref="WithFencedText"/>).</para></summary>
    private static CompletionList WithSingerOnAFreshLine(CompletionList list, string text, int offset)
    {
        int end = Math.Clamp(offset, 0, text.Length);
        while (end > 0 && (char.IsLetterOrDigit(text[end - 1]) || text[end - 1] is '_' or '-')) end--;
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        return text[lineStart..end].Trim().Length > 0 ? list
            : WithFencedText(new CompletionList { Items = [.. list.Items, SingerItem("~singer")] }, text, offset);
    }

    /// <summary>Not yet written in the head, an item's first word being its clause (<c>singer male</c> is a <c>singer</c>).</summary>
    private static bool IsUnwritten(CompletionItem item, System.Collections.Generic.IReadOnlySet<string>? written)
        => written?.Contains(item.Label.Split(' ')[0]) != true;

    /// <summary>After <c>lyrics NAME</c> on a SCORE row: the <c>sings</c>
    /// binding, then the score's normal continuations — the lyrics-row sibling
    /// of <see cref="GetStaffAttachNameCompletions"/>.</summary>
    internal static CompletionList GetLyricsRowAttachNameCompletions(System.Collections.Generic.IReadOnlySet<string>? written = null)
    {
        var items = new[] { RowSingsItem() }.Where(i => IsUnwritten(i, written)).ToList();
        foreach (var it in GetScoreBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>After <c>lyrics NAME</c> INSIDE a staff group: the <c>sings</c>
    /// binding, then the group's own narrow continuations (never the score-wide
    /// list — LYS6011), the group-body sibling of
    /// <see cref="GetLyricsRowAttachNameCompletions"/>.</summary>
    internal static CompletionList GetGroupLyricsRowAttachNameCompletions(System.Collections.Generic.IReadOnlySet<string>? written = null)
    {
        var items = new[] { RowSingsItem() }.Where(i => IsUnwritten(i, written)).ToList();
        foreach (var it in GetStaffGroupBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>After <c>staff NAME as</c> / <c>ossia NAME as</c>: the selectors a staff
    /// takes — <c>lines</c> and <c>removeEmpty</c>. Each value is enumerated by the
    /// retrigger (<see cref="GetStaffLinesValueCompletions"/> /
    /// <see cref="GetRemoveEmptyCompletions"/>).</summary>
    internal static CompletionList GetStaffLinesSelectorCompletions() => new()
    {
        Items = StaffSelectorItems(""),
    };

    /// <summary>The staff-line counts, offered in the value slot of
    /// <c>as lines</c>. The range is the compiler's
    /// (<see cref="LanguageVocabulary.MinStaffLines"/>), never restated.</summary>
    internal static CompletionList GetStaffLinesValueCompletions() => new()
    {
        Items = System.Linq.Enumerable.Range(
                LanguageVocabulary.MinStaffLines,
                LanguageVocabulary.MaxStaffLines - LanguageVocabulary.MinStaffLines + 1)
            .Select(n => new CompletionItem
            {
                Label = n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Kind = CompletionItemKind.Value,
                InsertText = n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Detail = n == 1 ? "A one-line rhythm or percussion staff"
                    : n == LanguageVocabulary.MaxStaffLines ? $"{n} lines - the default"
                    : $"{n} lines",
                SortText = n.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }).ToArray()
    };

    /// <summary>After <c>chords NAME</c>: the chord DISPLAY
    /// selector (<c>as roman | as names</c>), then the ordinary render-item
    /// continuations so a following <c>staff</c>/<c>chords</c>/… is not blocked.</summary>
    /// <remarks>
    /// ⚠️ There are two displays and no third: to show a track both ways the writer places
    /// it twice, and the render-item continuations kept below are
    /// what makes that reachable from here: the next <c>chords</c> is one of them.
    /// </remarks>
    internal static CompletionList GetChordAttachNameCompletions()
    {
        var items = new System.Collections.Generic.List<CompletionItem>
        {
            AsItem("as roman", "Show chord symbols as Roman-numeral degrees (I, IIm7, V7)", "0"),
            AsItem("as names", "Show absolute chord names (C, Am7) — the default", "1"),
            ChordForItem("Print the chords as this part's player reads them on this page", "2"),
            // `plays STROKES`: the strum the row's chords are struck in (owner's request 2026-11-01).
            new CompletionItem
            {
                Label = "plays",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "plays $0",
                Detail = "Strike the chords in a strokes part's rhythm (`plays rhythm`; the MIDI only — `strokes NAME` draws it)",
                SortText = "3",
                Command = new Command { Title = "Suggest strokes part", CommandIdentifier = "editor.action.triggerSuggest" },
            },
            // `silent`: printed, not sounded (grammar evaluation 5's B8, 2026-11-23).
            new CompletionItem
            {
                Label = "silent",
                Kind = CompletionItemKind.Keyword,
                InsertText = "silent",
                Detail = "Print the chords and sound nothing (a band score whose keyboard plays them already)",
                SortText = "4",
            },
        };
        // The next render item can also start here; keep those, sorted after `as …`.
        foreach (var it in GetScoreBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };

        static CompletionItem AsItem(string label, string detail, string sort) => new()
        {
            Label = label,
            Kind = CompletionItemKind.Keyword,
            InsertText = label,
            Detail = detail,
            SortText = sort,
        };
    }

    /// <summary>The <c>for</c> item of a chord track (owner's decision 2026-10-28,
    /// Semantics.ChordTrackPitch): it writes the word and re-opens the list onto the parts.</summary>
    private static CompletionItem ChordForItem(string detail, string sort) => new()
    {
        Label = LilySharp.Core.Semantics.ChordTrackPitch.ForWord,
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = LilySharp.Core.Semantics.ChordTrackPitch.ForWord + " $0",
        Detail = detail,
        SortText = sort,
        Command = new Command { Title = "Suggest part name", CommandIdentifier = "editor.action.triggerSuggest" },
    };

    /// <summary>After <c>chords NAME</c> at a definition site: the <c>for</c> pair — the part
    /// whose letters the track is typed in. Without it the track is sounding pitch, and no
    /// <c>pitch</c> moves it.</summary>
    internal static CompletionList GetChordsTrackNameCompletions() => new()
    {
        Items = [ChordForItem("Type these chords in this part's letters - as its notes are typed under its `pitch`", "0")],
    };

    /// <summary>After <c>… as</c>: the two chord display modes.</summary>
    internal static CompletionList GetChordDisplayModeCompletions()
    {
        var modes = new (string Label, string Detail)[]
        {
            ("roman", "Roman-numeral degrees for the key (I, IIm7, V7)"),
            ("names", "Absolute chord names (C, Am7)"),
        };
        return new CompletionList
        {
            Items = modes.Select((t, i) => new CompletionItem
            {
                Label = t.Label,
                Kind = CompletionItemKind.Keyword,
                Detail = t.Detail,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // Prose per tab style. Membership decides nothing — the words come from the compiler
    // (LanguageVocabulary.TabStyles); read by the value list after `as` and by the `as …`
    // selector rows after a tab row's part name.
    private static readonly Dictionary<string, string> TabStyleDetails = new(StringComparer.Ordinal)
    {
        ["numbers"] = "Fret digits only — no stems, dots or rests",
        ["full"] = "Full tablature staff with stems, dots and rests (the default)",
        ["8vb"] = "Played an octave below the written notes — a guitar line on a bass",
        ["15mb"] = "Played two octaves below the written notes",
        ["8va"] = "Played an octave above the written notes — a bass line on a ukulele",
        ["15ma"] = "Played two octaves above the written notes",
    };

    // The tab's selector words in the order offered: the styles, then the octaves.
    private static IEnumerable<string> TabSelectorWords
        => LanguageVocabulary.TabStyles.Concat(LanguageVocabulary.TabOctaves);

    /// <summary>After <c>tab … as</c>: the two tab display styles.</summary>
    /// <remarks>
    /// ⚠️ THE LABELS COME FROM THE COMPILER (<c>LanguageVocabulary.TabStyles</c>) and only the
    /// prose is written here. Until 2026-08-24 this list was the ONLY enumeration of the two
    /// words in the tree — the compiler tested <c>== "numbers"</c> and accepted anything else
    /// — so it could not drift, because there was nothing to drift from. Now that the
    /// compiler refuses an unknown style, an editor holding its own copy would be the
    /// "suggests a word the compiler rejects" defect that shipped twice in session 240.
    /// </remarks>
    internal static CompletionList GetTabDisplayModeCompletions()
    {
        return new CompletionList
        {
            Items = TabSelectorWords
                .Select((label, i) => new CompletionItem
                {
                    Label = label,
                    Kind = CompletionItemKind.Keyword,
                    Detail = TabStyleDetails.TryGetValue(label, out var d) ? d : null,
                    SortText = i.ToString(),
                }).Append(TabRemoveEmptyItem("")).ToArray()
        };
    }

    /// <summary>After a tab's selector (<c>tab bass5 m as 8vb ▮</c>): the words of the kind not
    /// yet written — a style after an octave, an octave after a style — bare, as the one <c>as</c>
    /// takes them, then the score's continuations, the row being complete.</summary>
    internal static CompletionList GetTabSelectorChainCompletions(IReadOnlyCollection<string> written)
    {
        bool hasStyle = written.Any(w => LanguageVocabulary.TabStyles.Contains(w));
        bool hasOctave = written.Any(w => LanguageVocabulary.TabOctaves.Contains(w));
        var items = TabSelectorWords
            .Where(w => LanguageVocabulary.TabStyles.Contains(w) ? !hasStyle : !hasOctave)
            .Select((label, i) => new CompletionItem
            {
                Label = label,
                Kind = CompletionItemKind.Keyword,
                Detail = TabStyleDetails.TryGetValue(label, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToList();
        if (!written.Contains("removeEmpty"))
            items.Add(TabRemoveEmptyItem(""));
        foreach (var it in GetScoreBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>The tab style selector as <c>as …</c> items, one per word of
    /// <see cref="LanguageVocabulary.TabStyles"/> — the tab sibling of
    /// <see cref="StaffSelectorItems"/>.</summary>
    private static IEnumerable<CompletionItem> TabStyleSelectorItems(string prefix)
        => TabSelectorWords.Select((style, i) => new CompletionItem
        {
            Label = prefix + style,
            Kind = CompletionItemKind.Keyword,
            InsertText = prefix + style,
            Detail = TabStyleDetails.TryGetValue(style, out var d) ? d : "Tab style",
            SortText = i.ToString(),
        }).Append(TabRemoveEmptyItem(prefix));

    /// <summary>A tab's hara-kiri (<c>tab m as removeEmpty V</c>, owner's request 2026-11-20), as
    /// a staff's: inserts the word and re-opens the popup on its values. After the styles and
    /// octaves.</summary>
    private static CompletionItem TabRemoveEmptyItem(string prefix) => new()
    {
        Label = prefix + "removeEmpty",
        Kind = CompletionItemKind.Keyword,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = prefix + "removeEmpty $0",
        Detail = "Hara-kiri: hide this tab in rest-only systems "
                 + $"({string.Join(" | ", LanguageVocabulary.RemoveEmptyValues)})",
        SortText = "8",
        Command = new Command { Title = "Suggest value", CommandIdentifier = "editor.action.triggerSuggest" },
    };

    /// <summary>After <c>tab NAME</c> / <c>tab TUNING NAME</c>: the <c>as numbers|full</c>
    /// style selector, then the ordinary render-item continuations — the tab sibling of
    /// <see cref="GetStaffAttachNameCompletions"/> and
    /// <see cref="GetChordAttachNameCompletions"/>. Until 2026-09-10 the staff and chords rows
    /// had their <c>as</c> continuation and the tab row fell to the plain score list.</summary>
    internal static CompletionList GetTabAttachNameCompletions()
    {
        var items = new System.Collections.Generic.List<CompletionItem>(TabStyleSelectorItems("as "));
        // The tab's own capo (owner-approved 2026-11-13, grammar evaluation 3;
        // Semantics.ItemCapoValidator): after the style words, before the next item.
        items.Add(new CompletionItem
        {
            Label = "capo",
            Kind = CompletionItemKind.Keyword,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = "capo ${1:2}",
            Detail = "This tab's own capo: its frets are counted from that fret (0 = none) instead of from the file's capo",
            SortText = "5",
        });
        foreach (var it in GetScoreBlockCompletions().Items)
        {
            it.SortText = "9" + (it.SortText ?? "");
            items.Add(it);
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>After <c>tab TUNING</c>: the parts (the tuning was the override), plus the
    /// style selector ONLY when this document declares a part named <paramref name="word"/>
    /// — <c>bass</c> is both a tuning and a plausible part name, so <c>tab bass</c> may
    /// already be complete, but only in a book that HAS one. The tab sibling of
    /// <see cref="GetStaffClefRefCompletions"/>, fixed with it: the two read the same
    /// question off the same list.</summary>
    internal static CompletionList GetTabTuningRefCompletions(string text, string word = "")
    {
        var parts = GetDeclaredNameCompletions(text, "part", "Part").Items;
        var items = new System.Collections.Generic.List<CompletionItem>(parts);
        if (parts.Any(p => string.Equals(p.Label, word, StringComparison.Ordinal)))
            foreach (var it in TabStyleSelectorItems("as "))
            {
                it.SortText = "9" + (it.SortText ?? "");
                items.Add(it);
            }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>Names declared as <c>KEYWORD name {</c> anywhere in the document
    /// (parts, chord parts, lyrics parts), offered where a score references them.</summary>
    internal static CompletionList GetDeclaredNameCompletions(string text, string keyword, string detail)
    {
        var names = keyword == "lyrics" ? LyricsTrackNamesOf(text) : DeclaredNamesOf(text, keyword);
        return new CompletionList
        {
            Items = names.Select((n, i) => new CompletionItem
            {
                Label = n,
                Kind = CompletionItemKind.Reference,
                Detail = detail,
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }

    /// <summary>After <c>lyrics NAME</c> at a definition site: what the head may still say.</summary>
    internal static CompletionList GetLanguageNameCompletions() => new()
    {
        Items = LilySharp.Core.Music.LyricLanguage.Names
            .Select((name, i) => new CompletionItem { Label = name, Kind = CompletionItemKind.EnumMember, SortText = i.ToString("00"), Detail = "The language of the lyrics" })
            .ToArray(),
    };

    /// <summary>What a definition's head may say next: the clauses <paramref name="written"/> does not hold.</summary>
    internal static CompletionList GetLyricsTrackNameCompletions(System.Collections.Generic.IReadOnlySet<string>? written = null)
        => new() { Items = LyricsTrackClauses().Items.Where(i => IsUnwritten(i, written)).ToArray() };

    private static CompletionList LyricsTrackClauses() => new()
    {
        Items =
        [
            new CompletionItem
            {
                Label = LilySharp.Core.Music.LyricLanguage.Keyword,
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "language $0",
                Detail = "The language this track's words are written in",
                SortText = "1",
                Command = new Command { Title = "Suggest language", CommandIdentifier = "editor.action.triggerSuggest" },
            },
        ]
    };

    /// <summary>
    /// The names a <c>lyrics</c> track's optional voice-binding name can align to — the
    /// declared parts (<c>part NAME { … }</c>, the usual target) and any explicitly named
    /// voices (<c>voice NAME { … }</c>) — deduplicated, parts first.
    /// </summary>
    internal static CompletionList GetVoiceBindingNameCompletions(string text,
        string detail = "Voice / part to align the lyrics to")
    {
        var items = new System.Collections.Generic.List<CompletionItem>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        var names = DeclaredPartNamesOf(text).Concat(DeclaredNamesOf(text, "voice"));
        foreach (var name in names)
            if (seen.Add(name))
                items.Add(new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.Reference,
                    Detail = detail,
                    SortText = seen.Count.ToString("D2"),
                });
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>The top-level <c>score</c> scaffold: the unnamed score while the document has
    /// none (it plays the default form and writes the input's own name), else a named one —
    /// its name is the output's suffix, a suggestion left selected.</summary>
    private static CompletionItem ScoreScaffoldItem(string? text)
    {
        bool hasUnnamed = text != null && UnnamedScoreHeader().IsMatch(text);
        return new CompletionItem
        {
            Label = "score",
            Kind = CompletionItemKind.Keyword,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = hasUnnamed ? "score ${1:another} {\n\t$0\n}" : "score {\n\t$0\n}",
            Detail = "Printable score (visual layout)",
        };
    }

    [GeneratedRegex(@"(?m)^[ \t]*score[ \t]*(""[^""\r\n]*""[ \t]*)?\{")]
    private static partial Regex UnnamedScoreHeader();
    [GeneratedRegex(@"(?m)^[ \t]*form[ \t]*\{")]
    private static partial Regex UnnamedFormHeader();

    /// <summary>
    /// The top-level <c>lyrics</c> track scaffold: a named track with a <c>section</c> cell
    /// inside (a flat top-level track is LYS4002 in by-part grouping, and right in neither
    /// layout — see the note at the call site).
    /// </summary>
    private static CompletionItem LyricsTrackItem() => new()
    {
        Label = "lyrics",
        Kind = CompletionItemKind.Snippet,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = "lyrics ${1:words} {\n\tsection ${2:A} {\n\t\t$0\n\t}\n}",
        Detail = "Named lyrics track (a score prints it with a `lyrics NAME` row, a `singer` line sings it)",
    };

    /// <summary>
    /// The header a top-level <c>form</c> scaffold writes: <c>form</c> alone while the
    /// document has no unnamed form (that one is the default every score plays), else a name
    /// that is not taken (LYS1017 "Duplicate form name") — the first free <c>excerpt</c>,
    /// <c>excerpt2</c>, …, left as a selected placeholder because a derived name is a
    /// suggestion, not a decision.
    /// </summary>
    private static string FormScaffoldHeader(string? text)
    {
        if (text is null || !UnnamedFormHeader().IsMatch(text))
            return "form";
        var taken = new System.Collections.Generic.HashSet<string>(
            GetDeclaredNameCompletions(text, "form", "").Items.Select(i => i.Label!), StringComparer.Ordinal);
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? "excerpt" : "excerpt" + n;
            if (!taken.Contains(name))
                return "form ${1:" + name + "}";
        }
    }

    /// <summary>Re-opens the completion popup after the item is inserted. With the caret in
    /// a snippet's first stop right after <c>sings</c>, the context there is
    /// <see cref="CompletionContext.AfterSingsTarget"/> — the declared parts and voices.</summary>
    private static Command PartPickerCommand() => new()
    {
        Title = "Suggest part name",
        CommandIdentifier = "editor.action.triggerSuggest",
    };

    /// <summary>
    /// After <c>section </c>, the section names known to the piece but not yet declared
    /// in this scope — so a section can be filled in with what is still missing. In a
    /// <c>part { }</c> / <c>lyrics { }</c> container the missing set is measured against
    /// the sections already in that container (by-part: <c>bass</c> already has
    /// <c>A</c>, so only <c>B</c> / <c>C</c> are offered); at the top level (by-section)
    /// it is measured against every declared section, so what remains is the sections the
    /// <c>form { }</c> references but that have not been written yet. The universe is every
    /// section NAME the document mentions — declarations AND form references (incl.
    /// <c>~silent</c> and volta alternatives). Picking one drops in the <c>{ }</c> body
    /// with the caret inside, unless a <c>{</c> already follows (then just the name is
    /// inserted). A brand-new name is typed freely; the list never blocks it.
    /// </summary>
    internal static CompletionList GetMissingSectionNameCompletions(string text, int offset)
    {
        // Every section NAME the document mentions — declaration names PLUS form
        // references (a section the piece plays but you may not have written yet) — in
        // document order, deduplicated. The parser resolves references robustly (bare,
        // ~silent, and [1. NAME] volta alternatives), which a text scan cannot.
        var known = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        var root = Document.TreeOf(text).GetRoot();
        foreach (var tok in SectionReferenceFinder.AllSectionNameTokens(root))
            if (seen.Add(tok.Text))
                known.Add(tok.Text);

        // What already fills this scope: inside a container, that container's sections;
        // at the top level, every declared section (so only form-only names remain).
        var here = IsInsideSectionContainer(text, offset)
            ? SectionsDeclaredInCurrentBlock(text, offset)
            : AllDeclaredSections(text, offset);

        // Completing the name opens the `{ }` body with the caret inside — UNLESS a `{`
        // already follows (the user is naming an existing braced section), in which case
        // just the name is inserted so no second body appears.
        bool hasBrace = SectionNameIsFollowedByBrace(text, offset);
        return new CompletionList
        {
            Items = known.Where(n => !here.Contains(n)).Select((n, i) => new CompletionItem
            {
                Label = n,
                Kind = CompletionItemKind.Reference,
                Detail = "Section not yet declared here",
                InsertTextFormat = hasBrace ? default : InsertTextFormat.Snippet,
                InsertText = hasBrace ? n : n + " {\n\t$0\n}",
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }

    /// <summary>
    /// Completions offered DIRECTLY inside a top-level <c>lyrics [name] { }</c> track: the
    /// document's section names not yet present in this track, each scaffolding a full
    /// <c>section NAME { … }</c> entry (a by-section lyrics track holds
    /// <c>section NAME { syllables }</c>). Unlike <see cref="GetMissingSectionNameCompletions"/>
    /// — offered AFTER the user types <c>section</c> — this fires before it, so the insert
    /// carries the <c>section</c> keyword. The grammar still allows a bare syllable stream
    /// here; this list is opt-in (Ctrl+Space) and never blocks typing lyrics.
    /// </summary>
    internal static CompletionList GetLyricsSectionCompletions(string text, int offset)
        => new() { Items = SectionScaffoldItems(text, offset, "Lyrics for this section").ToArray() };

    /// <summary>
    /// Completions offered DIRECTLY inside a top-level <c>chords NAME { }</c> track. The
    /// track has TWO forms and they take different vocabularies, so the form decides:
    /// a SECTIONED track (or any track in a by-part file, where a flat one is LYS2011)
    /// holds <c>section NAME { … }</c> cells — the chords dual of
    /// <see cref="GetLyricsSectionCompletions"/> — and a flat lead-sheet track
    /// (<c>chords prog { C G7 | }</c>) holds the chord entries themselves.
    /// </summary>
    /// <remarks>
    /// ⚠️ The chord entries were offered at BOTH levels until 2026-09-12 (user report:
    /// <c>chords prog { section A { Fm } ▮ }</c> listed chord names and never named
    /// <c>section</c>). Beside cells they are not merely noise — <c>ChordNameCollector</c>
    /// reads the sections once <c>HasSections</c>, so a symbol written there is dropped on
    /// the floor. The judgement is the SAME PAIR <c>TrackNeedsSectionsValidator</c> makes
    /// (<c>HasSections</c> ∥ by-part); only the answer differs — the popup falls back to
    /// the chord list where the validator says nothing.
    /// </remarks>
    internal static CompletionList GetChordsTrackCompletions(string text, int offset)
    {
        // Written as cells already? (The sections of the block the caret is in — the same
        // reading the scaffolds subtract, so the two cannot disagree.)
        bool sectioned = SectionsDeclaredInCurrentBlock(text, offset).Count > 0
            || LilySharp.Core.Editing.PartSectionRegrouper.Detect(Document.TreeOf(text).GetRoot())
                == LilySharp.Core.Editing.Grouping.ByPart;

        return sectioned
            ? new CompletionList { Items = SectionScaffoldItems(text, offset, "Chords for this section").ToArray() }
            : GetChordEntryCompletions(text, offset);
    }

    /// <summary>The row's sound words a <c>chords</c> block's head takes (owner's decision 2026-12-03,
    /// <see cref="LilySharp.Core.Semantics.ChordRowSettings"/>): <c>midiInstrument "…"</c> and <c>sound "…"</c>, each
    /// with its quotes and the caret between them — the popup of names opens there.</summary>
    internal static CompletionItem[] ChordRowSettingCompletions() =>
    [
        new CompletionItem
        {
            Label = LilySharp.Core.Semantics.ChordRowSettings.MidiInstrumentProperty, Kind = CompletionItemKind.Property,
            Detail = "The row's General MIDI sound (the preview, the .mid, the exports)",
            InsertText = "midiInstrument \"$0\"", InsertTextFormat = InsertTextFormat.Snippet, SortText = "0a",
            Command = new Command { Title = "Suggest the names", CommandIdentifier = "editor.action.triggerSuggest" },
        },
        new CompletionItem
        {
            Label = LilySharp.Core.Semantics.PartHeaderDefaults.SoundProperty, Kind = CompletionItemKind.Property,
            Detail = "The row's VST3 sound, \"PLUGIN/SOUND\", that Suonatore plays it with",
            InsertText = "sound \"$0\"", InsertTextFormat = InsertTextFormat.Snippet, SortText = "0b",
            Command = new Command { Title = "Suggest the names", CommandIdentifier = "editor.action.triggerSuggest" },
        },
    ];

    /// <summary>Whether the caret stands at the head of a <c>chords</c> block — after its brace with nothing before it
    /// but the row's sound words and their values (the word being typed aside), where those words may be written.</summary>
    internal static bool AtChordsBlockHead(string text, int offset)
    {
        int brace = text.LastIndexOf('{', Math.Max(0, offset - 1));
        if (brace < 0)
            return false;
        int head = brace - 1;
        while (head >= 0 && text[head] != '\n' && text[head] != '}' && text[head] != '{')
            head--;
        string intro = text[(head + 1)..brace].Trim();
        if (!(intro == "chords" || intro.StartsWith("chords ", StringComparison.Ordinal)))
            return false;
        string between = VocabularyQuotedStringRegex().Replace(text[(brace + 1)..offset], " ");
        var words = between.Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList();
        // (the word being typed, touching the caret, is no word before it)
        if (offset > 0 && !char.IsWhiteSpace(text[offset - 1]) && words.Count > 0)
            words.RemoveAt(words.Count - 1);
        return words.All(LilySharp.Core.Semantics.ChordRowSettings.IsSetting);
    }

    [GeneratedRegex("\"[^\"\\n]*\"?")]
    private static partial Regex VocabularyQuotedStringRegex();

    /// <summary>
    /// What a chords track's bars take at the caret: the key's chords, by name and by degree
    /// (<see cref="GetDiatonicChordCompletions"/>), and — at a bar line — the four break words
    /// (owner's decision 2026-11-13: <c>break</c> / <c>noBreak</c> / <c>pageBreak</c> /
    /// <c>noPageBreak</c> in a chords track mean what they mean in a part's music).
    /// </summary>
    /// <remarks>
    /// "At a bar line" is the parser's rule (<c>Parser.ReportChordBreaksInsideABar</c>, LYS1069):
    /// the words are left out only where the bar already holds something on BOTH sides of the
    /// caret, so a list never offers the spelling the compiler refuses. They sort after the
    /// chords — a chart is mostly chords.
    /// </remarks>
    internal static CompletionList GetChordEntryCompletions(string text, int offset)
    {
        var chords = GetDiatonicChordCompletions(text, offset, degreesToo: true);
        if (!ChordsBarTakesABreakAt(text, offset))
            return chords;
        return new CompletionList
        {
            Items =
            [
                .. chords.Items,
                new CompletionItem { Label = "break", Kind = CompletionItemKind.Keyword, InsertText = "break", Detail = "Force a line/system break at this bar line", SortText = "8a" },
                new CompletionItem { Label = "noBreak", Kind = CompletionItemKind.Keyword, InsertText = "noBreak", Detail = "Forbid a line break at this bar line", Documentation = "LilyPond \\noBreak", SortText = "8b" },
                new CompletionItem { Label = "pageBreak", Kind = CompletionItemKind.Keyword, InsertText = "pageBreak", Detail = "Force a page break at this bar line", Documentation = "LilyPond \\pageBreak; breaks the line too", SortText = "8c" },
                new CompletionItem { Label = "noPageBreak", Kind = CompletionItemKind.Keyword, InsertText = "noPageBreak", Detail = "Forbid a page break at this bar line", Documentation = "LilyPond \\noPageBreak", SortText = "8d" },
            ],
        };
    }

    /// <summary>Whether a break word typed at <paramref name="offset"/> in a chords bar would
    /// stand at a bar line: the bar — from the <c>|</c> or brace before the word being typed to
    /// the <c>|</c> or brace after the caret — holds nothing on one side of it at least (other
    /// break words aside).</summary>
    internal static bool ChordsBarTakesABreakAt(string text, int offset)
    {
        int wordStart = offset;
        while (wordStart > 0 && char.IsLetterOrDigit(text[wordStart - 1]))
            wordStart--;
        int from = wordStart;
        while (from > 0 && text[from - 1] is not ('|' or '{' or '}'))
            from--;
        int to = offset;
        while (to < text.Length && text[to] is not ('|' or '{' or '}'))
            to++;
        return !Holds(text[from..wordStart]) || !Holds(text[offset..to]);

        static bool Holds(string run)
        {
            foreach (var word in run.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                if (word is not ("break" or "noBreak" or "pageBreak" or "noPageBreak" or ":"))
                    return true;
            return false;
        }
    }

    /// <summary>
    /// Section-name scaffold items — label <c>section NAME</c>, insert <c>section NAME { }</c>
    /// with the caret in the body — for the document's sections not yet present in the block
    /// at <paramref name="offset"/>. Shared by a top-level <c>lyrics { }</c> track and a
    /// <c>part { }</c> body, which both hold <c>section NAME { … }</c> entries. The
    /// <c>section</c> keyword is part of the LABEL (so the picker reads as <c>section A</c>,
    /// matching what is inserted), and sorts after a part's property list.
    /// </summary>
    private static System.Collections.Generic.IEnumerable<CompletionItem> SectionScaffoldItems(
        string text, int offset, string detail, string nest = "\t", bool includeNewSection = true)
    {
        var known = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        var root = Document.TreeOf(text).GetRoot();
        foreach (var tok in SectionReferenceFinder.AllSectionNameTokens(root))
            if (seen.Add(tok.Text))
                known.Add(tok.Text);

        // Sections already written in THIS block are dropped, so the list is what is still
        // missing (the same measure as the after-`section` completion).
        var here = SectionsDeclaredInCurrentBlock(text, offset);
        bool hasBrace = SectionNameIsFollowedByBrace(text, offset);

        // Indent so the section never lands inline: on a fresh (whitespace-only) line the
        // plain snippet inherits that line's indent; when the caret sits after content (e.g.
        // right after `part melody {`), force the section onto its OWN new line one level
        // deeper (VS Code prepends the current line's indent to every following snippet line).
        bool freshLine = LineIsBlankBefore(text, WordStartBefore(text, offset));
        // head = the `section NAME` (or `section $1` for a new name); the tail is the body.
        // `nest` is one indent level for the enclosing block ("\t" inside part/lyrics; "" at
        // the top level, where a section sits at column 0).
        string Body(string head) => hasBrace ? head
            : freshLine ? head + " {\n\t$0\n}"
            : "\n" + nest + head + " {\n" + nest + "\t$0\n" + nest + "}";

        var items = known.Where(n => !here.Contains(n)).Select((n, i) => new CompletionItem
        {
            Label = "section " + n,
            Kind = CompletionItemKind.Reference,
            Detail = detail,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = Body("section " + n),
            SortText = "z" + i.ToString("D2"), // after a part { } body's properties (00..09)
        }).ToList();

        // A brand-NEW section: `section {}` with the caret first BETWEEN `section` and `{`
        // (the $1 name stop), then Tab drops into the body ($0). Offered even when every
        // known section is already present, so a fresh name is always one pick away. Excluded
        // where another `section` entry already exists (the top-level keyword list has one).
        if (includeNewSection)
            items.Add(new CompletionItem
            {
                Label = "section",
                Kind = CompletionItemKind.Keyword,
                Detail = "New section",
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = Body("section $1"),
                SortText = "zzz", // after the named scaffolds
            });
        return items;
    }

    /// <summary>The index where the identifier word at <paramref name="offset"/> begins
    /// (letters/digits), so indentation is judged from the line content BEFORE the partial
    /// word the completion will replace.</summary>
    private static int WordStartBefore(string text, int offset)
    {
        int i = offset;
        while (i > 0 && char.IsLetterOrDigit(text[i - 1])) i--;
        return i;
    }

    /// <summary>True when everything from the start of the line to <paramref name="pos"/> is
    /// whitespace — i.e. the caret is on its own (already-indented) line.</summary>
    private static bool LineIsBlankBefore(string text, int pos)
    {
        for (int i = pos - 1; i >= 0 && text[i] != '\n'; i--)
            if (!char.IsWhiteSpace(text[i])) return false;
        return true;
    }

    /// <summary>A <c>part { }</c> body's completions: its property names PLUS the document's
    /// section names as <c>section NAME { }</c> scaffolds — a by-part part holds properties
    /// AND inner sections. The bare <c>section</c> property is dropped: the scaffolds (and the
    /// "New section" item) are the one-step way in, so it would be a redundant second entry.</summary>
    internal static CompletionList GetPartBlockCompletions(string text, int offset)
    {
        var items = GetPartPropertyCompletions().Items
            .Where(p => p.Label != "section")
            .ToList();
        items.AddRange(SectionScaffoldItems(text, offset, "Section"));
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>Completions offered DIRECTLY inside a top-level <c>section { }</c> in a doc
    /// WITH parts: the declared part names as <c>NAME { }</c> cell scaffolds. A by-section
    /// section's body holds part blocks (<c>melody { … }</c>), not notes — so this replaces
    /// the pitch-letter list there. A section sits at column 0, so a cell nests one level in.</summary>
    internal static CompletionList GetSectionBlockCompletions(string text, int offset)
    {
        // In a BY-PART file the music lives in `part X { section A { … } }`, so a top-level
        // `section A { }` is a standalone HEADER: it carries section-wide directives (a pickup,
        // key, time, tempo, a section-scoped grob override) that apply to every part of the
        // section — never part cells. Offer those directives, not part names.
        if (LilySharp.Core.Editing.PartSectionRegrouper.Detect(Document.TreeOf(text).GetRoot())
            == LilySharp.Core.Editing.Grouping.ByPart)
            return new CompletionList { Items = SectionHeaderDirectiveItems() };

        // By-section (or a parts file not yet committed to a layout): the section body holds
        // one music cell per part. Offer the declared part names as `NAME { }` cell scaffolds —
        // and, after them, the same section-wide directives the by-part header takes: a
        // by-section section is a header AND a body (GRAMMAR SectionSetting stands beside
        // the part cells — `section A { partial 4  key g major  m { … } }`), and until
        // 2026-09-02 this list offered only the cells, so the one place a pickup CAN be
        // written had no `partial` row while the music list, where it cannot, did.
        var parts = DeclaredPartNamesOf(text);

        bool freshLine = LineIsBlankBefore(text, WordStartBefore(text, offset));
        string Body(string head) => freshLine ? head + " {\n\t$0\n}" : "\n\t" + head + " {\n\t\t$0\n\t}";
        var cells = parts.Select((n, i) => new CompletionItem
        {
            Label = n,
            Kind = CompletionItemKind.Reference,
            Detail = "Part cell — this section's music for " + n,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = Body(n),
            SortText = i.ToString("D2"),
        });
        // The two TRACK cells a by-section section also holds (GRAMMAR SectionItem:
        // LyricsBlock / ChordsBlock) — a named lyrics track, a named chord
        // track. Both scaffolds are the sectioned body's dual of the top-level track items;
        // the track NAMES are placeholders (a track's name is required: LYS0032). Absent
        // from this list until 2026-09-10, so a by-section writer had to know the
        // spelling.
        var tracks = new[]
        {
            new CompletionItem
            {
                Label = "lyrics",
                Kind = CompletionItemKind.Snippet,
                Detail = "Lyrics cell — a named track's words for this section (a score prints them with a `lyrics NAME` row)",
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = Body("lyrics ${1:words}"),
                SortText = "8a",
            },
            new CompletionItem
            {
                Label = "chords",
                Kind = CompletionItemKind.Snippet,
                Detail = "Chord cell — a named chord track for this section (a score places it as a `chords NAME` row)",
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = Body("chords ${1:prog}"),
                SortText = "8b",
            },
        };
        // …and before those two, the tracks the file already writes, by name (`chords harmony`):
        // a chord chart's next section takes the same track again (owner's report 2026-11-16).
        var named = DeclaredTrackCellsOf(text).Select((t, i) => new CompletionItem
        {
            Label = t.Kind + " " + t.Name,
            Kind = CompletionItemKind.Reference,
            Detail = (t.Kind == "chords" ? "Chord cell" : "Lyrics cell") + " — this section's part of the " + t.Name + " track",
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = Body(t.Kind + " " + t.Name),
            FilterText = t.Kind + " " + t.Name,
            SortText = "5" + i.ToString("D2"),
        });
        return new CompletionList
        {
            Items = cells.Concat(named).Concat(tracks).Concat(SectionHeaderDirectiveItems("9")).ToArray()
        };
    }

    /// <summary>The chord and lyrics tracks the file writes (<c>chords NAME {</c>,
    /// <c>lyrics NAME {</c>, at the top level or as a section's cell), in first-written order.</summary>
    private static List<(string Kind, string Name)> DeclaredTrackCellsOf(string text)
    {
        var found = new List<(string Kind, string Name)>();
        foreach (System.Text.RegularExpressions.Match m in TrackCellRegex().Matches(text))
        {
            var t = (m.Groups[1].Value, m.Groups[2].Value);
            if (!found.Contains(t)) found.Add(t);
        }
        return found;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![\w-])(chords|lyrics)[ \t]+([A-Za-z_][\w-]*)\s*\{")]
    private static partial System.Text.RegularExpressions.Regex TrackCellRegex();

    // Prose and the value popup per section directive. Membership decides NOTHING — the words
    // and their order come from the compiler (LanguageVocabulary.SectionSettings =
    // SyntaxFacts.SectionSettingVocabulary, the list the parser's stray-item message names).
    // A directive the compiler grows and this table has not heard of is still offered, with a
    // generic description and no value popup. Until 2026-09-10 this table WAS the list.
    private static readonly Dictionary<string, (string Detail, string? Suggest)>
        SectionSettingDetails = new(StringComparer.Ordinal)
        {
            ["partial"] = ("Pickup — shorten this section's first bar (applies to every part)", null),
            ["key"] = ("This section's key signature", "Suggest key tonic"),
            ["time"] = ("This section's time signature", "Suggest time signature"),
            ["tempo"] = ("This section's tempo (BPM)", null),
            ["override"] = ("Grob override — a default for this section on every staff", "Suggest grob property"),
        };

    /// <summary>The directives a top-level section may carry beside (or instead of) its part
    /// cells — the by-part HEADER's whole body, and the by-section section's opening:
    /// a pickup and the section-wide key / time / tempo, plus a section-scoped grob override.
    /// They apply to every part of the section; clef is deliberately absent (it is per-part).
    /// READ FROM THE COMPILER (<see cref="LanguageVocabulary.SectionSettings"/>).</summary>
    /// <param name="sortPrefix">Where the block sorts in the caller's list — after the part
    /// cells in a by-section section, first (empty) in a by-part header.</param>
    private static CompletionItem[] SectionHeaderDirectiveItems(string sortPrefix = "")
        => LanguageVocabulary.SectionSettings.Select((keyword, i) =>
        {
            (string Detail, string? Suggest) d = SectionSettingDetails.TryGetValue(keyword, out var found)
                ? found : ("Section directive — applies to every part of the section", null);
            return new CompletionItem
            {
                Label = keyword,
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = keyword + " $0",
                Detail = d.Detail,
                SortText = sortPrefix + i + keyword,
                Command = d.Suggest is null
                    ? null
                    : new Command { Title = d.Suggest, CommandIdentifier = "editor.action.triggerSuggest" },
            };
        }).ToArray();

    /// <summary>
    /// The section names already declared in the <c>part { }</c> / <c>lyrics { }</c>
    /// block that encloses <paramref name="offset"/> — EXCLUDING the (possibly
    /// incomplete) <c>section</c> declaration at the cursor itself, so the name being
    /// typed is never filtered out of <see cref="GetMissingSectionNameCompletions"/>.
    /// </summary>
    private static System.Collections.Generic.HashSet<string> SectionsDeclaredInCurrentBlock(string text, int offset)
    {
        var declared = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        var mask = CodeMask(text, text.Length);

        // The innermost still-open '{' at the cursor is the enclosing container body.
        var stack = new System.Collections.Generic.List<int>();
        int limit = Math.Min(offset, text.Length);
        for (int i = 0; i < limit; i++)
        {
            if (!mask[i]) continue;
            if (text[i] == '{') stack.Add(i);
            else if (text[i] == '}' && stack.Count > 0) stack.RemoveAt(stack.Count - 1);
        }
        if (stack.Count == 0)
        {
            // Top level: the enclosing "block" is the whole file, so its own sections are
            // those declared at brace depth 0. A `section` nested in a part / lyrics track is
            // that container's cell, NOT a top-level section, so it must not count — else a
            // by-part `section B` would be treated as already present and never offered for
            // pulling up to the top level.
            int curTop = SectionKeywordStartBeforeCursor(text, offset);
            int d = 0;
            for (int i = 0; i < text.Length;)
            {
                if (!mask[i]) { i++; continue; }
                char c = text[i];
                if (c == '{') { d++; i++; continue; }
                if (c == '}') { if (d > 0) d--; i++; continue; }
                if (char.IsLetter(c) || c == '_')
                {
                    int s = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    if (d == 0 && s != curTop && text[s..i] == "section")
                    {
                        int j = i;
                        while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
                        int ns = j;
                        while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j++;
                        if (j > ns) declared.Add(text[ns..j]);
                    }
                    continue;
                }
                i++;
            }
            return declared;
        }
        int open = stack[^1];

        // Its matching '}' (or end of document if the container is still unclosed).
        int depth = 0, close = text.Length;
        for (int i = open; i < text.Length; i++)
        {
            if (!mask[i]) continue;
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) { close = i; break; }
        }

        // The cursor's own `section` keyword start (skip the partial name + whitespace,
        // then the preceding word), excluded so an in-place edit of `section B {` still
        // offers B.
        int curKw = SectionKeywordStartBeforeCursor(text, offset);

        foreach (Match m in SectionDeclRegex().Matches(text[open..close]))
        {
            if (open + m.Index == curKw) continue;
            declared.Add(m.Groups[1].Value);
        }
        return declared;
    }

    /// <summary>
    /// True when the section declaration at the cursor ALREADY has an open body — the
    /// next non-whitespace character after the (possibly partial) name is <c>{</c>. Then
    /// completing the name must not add a second <c>{ }</c>; it inserts just the name.
    /// </summary>
    private static bool SectionNameIsFollowedByBrace(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = Math.Clamp(offset, 0, text.Length);
        while (i < text.Length && IsWordChar(text[i])) i++;        // rest of the partial name
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++; // whitespace to the brace
        return i < text.Length && text[i] == '{';
    }

    /// <summary>
    /// Every section declared anywhere in the document (by-section top-level or
    /// by-part inner), EXCLUDING the declaration at the cursor itself. At the top
    /// level this is the scope a new <c>section</c> joins, so subtracting it from the
    /// known universe leaves the form-referenced sections not yet written.
    /// </summary>
    private static System.Collections.Generic.HashSet<string> AllDeclaredSections(string text, int offset)
    {
        var declared = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        int curKw = SectionKeywordStartBeforeCursor(text, offset);
        foreach (Match m in SectionDeclRegex().Matches(text))
        {
            if (m.Index == curKw) continue;
            declared.Add(m.Groups[1].Value);
        }
        return declared;
    }

    /// <summary>Start index of the bare word two tokens before <paramref name="offset"/>
    /// (skip the partial word being typed, the whitespace, then the preceding word) —
    /// the <c>section</c> keyword in the after-<c>section</c> completion context.</summary>
    private static int SectionKeywordStartBeforeCursor(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = Math.Min(offset, text.Length);
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the partial name
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--; // whitespace
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the `section` keyword
        return i;
    }

    /// <summary>The octave-mode words valid right after <c>octave</c>. A bare
    /// integer (<c>octave 3</c>, the part-header base re-anchor) is also legal
    /// there but is typed, not completed.</summary>
    internal static CompletionList GetOctaveCompletions()
    {
        var modes = new (string Label, string Detail)[]
        {
            ("absolute", "Absolute octaves, LilyPond's: bare c = C3, c' = middle C; ' / , are absolute offsets per note"),
            ("relative", "Relative octaves (default): each note nearest the previous"),
        };
        return new CompletionList
        {
            Items = modes.Select((m, i) => new CompletionItem
            {
                Label = m.Label,
                Kind = CompletionItemKind.EnumMember,
                Detail = m.Detail,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    /// <summary>
    /// The grob-property targets the renderer actually CONSUMES: colouring and hiding
    /// note heads / stems — READ FROM <c>SupportedGrobOverrides</c> (via
    /// <see cref="LanguageVocabulary.GrobOverrideSpellings"/>), the list LYS1029 enforces.
    /// Anything else parses and stores but is refused, so it is not offered — that would
    /// mislead (NoteColumn.force-hshift left the vocabulary 2026-08-23: its reader is
    /// disabled, see ElementCoordinator.ForceHshiftEnabled). Shared by
    /// <see cref="GetOverrideCompletions"/> (which appends <c>= value</c>) and
    /// <see cref="GetRevertCompletions"/> (which does not).
    /// </summary>
    /// <remarks>
    /// ⚠️ Until 2026-09-10 this was a four-row COPY of the vocabulary — the shape that
    /// drifted for the clefs and the part properties. The rows now come from the compiler;
    /// this file keeps only the PROSE and the value KIND per property (colour / bool, which
    /// decides whether picking the row re-opens the popup on a value list). A pair the
    /// compiler grows and this table has not heard of is still offered, with a generic
    /// description and no retrigger. The order is by property, then grob — colours first,
    /// as the list has always read.
    /// </remarks>
    private static readonly (string Property, string Kind, string Detail)[] GrobPropertyDetails =
    {
        ("color", "color", "Colour the {0}"),
        ("transparent", "bool", "Show or hide the {0}"),
    };

    private static string GrobNoun(string grob) => grob switch
    {
        "NoteHead" => "note heads",
        "Stem" => "stems",
        _ => grob,
    };

    private static IEnumerable<(string Grob, string Property, string Kind, string Detail)> RenderedGrobProperties()
    {
        static int Rank(string property)
            => System.Array.FindIndex(GrobPropertyDetails, x => x.Property == property) is var i && i >= 0
                ? i : int.MaxValue;

        foreach (string spelling in LanguageVocabulary.GrobOverrideSpellings
                     .Where(s => s.IndexOf('.') > 0)
                     .OrderBy(s => Rank(s[(s.IndexOf('.') + 1)..]))
                     .ThenBy(s => s, StringComparer.Ordinal))
        {
            int dot = spelling.IndexOf('.');
            string grob = spelling[..dot], property = spelling[(dot + 1)..];
            var known = System.Array.Find(GrobPropertyDetails, x => x.Property == property);
            yield return (grob, property, known.Kind ?? "",
                known.Detail is null ? $"Override {spelling}" : string.Format(known.Detail, GrobNoun(grob)));
        }
    }

    /// <summary>
    /// The grob-property overrides offered right after <c>override</c> (and
    /// <c>once override</c>). Each inserts <c>Grob.property = </c> and — for a property
    /// with an enumerable value (a colour, or true/false) — re-opens the suggest popup so
    /// the value list appears next, exactly like <c>key</c>/<c>clef</c>. No value is
    /// pre-filled. See <see cref="RenderedGrobProperties"/> for why the set is limited.
    /// </summary>
    internal static CompletionList GetOverrideCompletions()
    {
        return new CompletionList
        {
            Items = RenderedGrobProperties().Select((o, i) => new CompletionItem
            {
                Label = $"{o.Grob}.{o.Property}",
                Kind = CompletionItemKind.Property,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = $"{o.Grob}.{o.Property} = ",
                Detail = o.Detail,
                SortText = i.ToString(),
                // Colour / true-false enumerate, so they retrigger; a numeric kind (none
                // today — force-hshift was the one) would not.
                Command = o.Kind is "color" or "bool"
                    ? new Command { Title = "Suggest value", CommandIdentifier = "editor.action.triggerSuggest" }
                    : null,
            }).ToArray()
        };
    }

    /// <summary>
    /// The value forms offered after <c>override Grob.property = </c>, keyed by the
    /// property at the cursor: named colours for <c>color</c>, <c>true</c>/<c>false</c>
    /// for <c>transparent</c>. A numeric property (<c>force-hshift</c>) has no enumerable
    /// value, so nothing is offered (the user types the number).
    /// </summary>
    internal static CompletionList GetOverrideValueCompletions(string text, int offset)
        => OverrideValueProperty(text, offset) switch
        {
            "color" => GetColorCompletions(),
            "transparent" => GetBooleanCompletions(),
            _ => new CompletionList { Items = System.Array.Empty<CompletionItem>() },
        };

    /// <summary>The named colours <see cref="LilySharp.Core.Rendering.ColorParser"/>
    /// understands (a hex <c>#RRGGBB</c> is also valid, but typed, not listed).</summary>
    internal static CompletionList GetColorCompletions()
    {
        var colors = new[] { "red", "green", "blue", "orange", "purple", "brown",
            "yellow", "cyan", "magenta", "gray", "black", "white" };
        return new CompletionList
        {
            Items = colors.Select((c, i) => new CompletionItem
            {
                Label = c,
                Kind = CompletionItemKind.Color,
                InsertText = c,
                Detail = "Named colour",
                SortText = i.ToString("D2"),
            }).ToArray()
        };
    }

    /// <summary>The two boolean values, for <c>transparent</c> (hide / show).</summary>
    internal static CompletionList GetBooleanCompletions()
    {
        var vals = new (string Label, string Detail)[]
        {
            ("true", "Hide the grob"),
            ("false", "Show the grob (default)"),
        };
        return new CompletionList
        {
            Items = vals.Select((v, i) => new CompletionItem
            {
                Label = v.Label,
                Kind = CompletionItemKind.EnumMember,
                Detail = v.Detail,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    /// <summary>
    /// The grob properties offered right after <c>revert</c> — the SAME targets as
    /// <see cref="GetOverrideCompletions"/> but WITHOUT a value, since <c>revert</c> takes
    /// just <c>Grob.property</c> (it undoes a prior override, restoring the default).
    /// </summary>
    internal static CompletionList GetRevertCompletions()
    {
        return new CompletionList
        {
            Items = RenderedGrobProperties().Select((o, i) => new CompletionItem
            {
                Label = $"{o.Grob}.{o.Property}",
                Kind = CompletionItemKind.Property,
                InsertText = $"{o.Grob}.{o.Property}",
                Detail = $"Restore {o.Grob}.{o.Property} to its default",
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    /// <summary>Tonic pitches offered right after <c>key</c>, in circle-of-fifths
    /// order (sharps up, then flats down) so related keys sit together.</summary>
    /// <remarks>
    /// The fifteen are a deliberate SELECTION — the circle's signatures from seven flats to
    /// seven sharps — not the grammar's vocabulary: <c>key</c> takes any pitch base
    /// (<c>key gis major</c> compiles and prints double sharps), and a list of every spelling
    /// would bury the fifteen a book is actually in. What is NOT written here is the
    /// signature each row describes: it is asked of the compiler
    /// (<see cref="LilySharp.Core.Music.KeySpelling.SharpsFor"/>, the count the key engraver
    /// prints), where until 2026-09-10 it was a hand-typed column beside the names.
    /// </remarks>
    internal static CompletionList GetKeyTonicCompletions()
    {
        var tonics = new[]
        {
            "c", "g", "d", "a", "e", "b", "fis", "cis",
            "f", "bes", "ees", "aes", "des", "ges", "ces",
        };
        return new CompletionList
        {
            Items = tonics.Select((tonic, i) =>
            {
                int sharps = LilySharp.Core.Music.KeySpelling.SharpsFor(tonic, "major") ?? 0;
                string signature = sharps == 0 ? "0 ♯/♭ (major)"
                    : $"{Math.Abs(sharps)} {(sharps > 0 ? "♯" : "♭")}";
                return new CompletionItem
                {
                    Label = tonic,
                    Kind = CompletionItemKind.EnumMember,
                    Detail = $"Tonic — {signature} signature",
                    // Insert the tonic + a space and re-open suggestions, so picking a tonic
                    // lands on `key TONIC ` with the scale list ENUMERATED (nothing pre-filled).
                    InsertTextFormat = InsertTextFormat.Snippet,
                    InsertText = $"{tonic} $0",
                    Command = new Command { Title = "Suggest scale", CommandIdentifier = "editor.action.triggerSuggest" },
                    SortText = i.ToString("D2"),
                };
            // …and, after the fifteen, the word for no signature at all (2026-11-15). It takes
            // no mode, so it does not re-open the list.
            }).Append(new CompletionItem
            {
                Label = LilySharp.Core.Syntax.KeySignatureSyntax.NoneWord,
                Kind = CompletionItemKind.EnumMember,
                Detail = "No key signature — on a transposed page too; every accidental at its note",
                SortText = tonics.Length.ToString("D2"),
            }).ToArray()
        };
    }

    // Prose per key mode. Membership decides NOTHING — the words and their order come from
    // the compiler (LanguageVocabulary.KeyModes = SyntaxFacts.KeyModeVocabulary, the list
    // the parser tests and its "Unknown mode" message spells). Until 2026-09-10 this table
    // WAS the list, the third copy of the nine after the parser's kind checks and its
    // message. Picking a tonic re-opens suggestions (Command) so the modes enumerate right
    // after `key TONIC ` — nothing is pre-filled.
    private static readonly System.Collections.Generic.Dictionary<string, string> KeyModeDetails = new()
    {
        ["major"] = "Major (ionian)",
        ["minor"] = "Natural minor (aeolian): major − 3 sharps",
        ["ionian"] = "Ionian (= major)",
        ["dorian"] = "Dorian: major − 2 sharps",
        ["phrygian"] = "Phrygian: major − 4 sharps",
        ["lydian"] = "Lydian: major + 1 sharp",
        ["mixolydian"] = "Mixolydian: major − 1 sharp",
        ["aeolian"] = "Aeolian (= minor)",
        ["locrian"] = "Locrian: major − 5 sharps",
    };

    /// <summary>The modes valid after <c>key TONIC</c> — nothing else fits there — read
    /// from the compiler, in its order.</summary>
    internal static CompletionList GetKeyModeCompletions()
    {
        return new CompletionList
        {
            Items = LanguageVocabulary.KeyModes.Select((m, i) => new CompletionItem
            {
                Label = m,
                Kind = CompletionItemKind.EnumMember,
                Detail = KeyModeDetails.TryGetValue(m, out var d) ? d : null,
                SortText = i.ToString(),
            }).ToArray()
        };
    }

    // What each clef IS. Prose only — WHICH of these may be offered is decided by the
    // compiler's own vocabularies (LanguageVocabulary), never by this table's membership,
    // because that is precisely what drifted: the table held the five a music block takes
    // and was offered in the part header too, where eleven are legal.
    // The order is high → low sounding pitch, which is the order a reader expects and is
    // not alphabetical; SortText below preserves it against the client's own sorting. It is
    // the step keys' order too (owner's decision 2026-10-24: Ctrl+Shift+Up / Down switch in the
    // order Ctrl+Space lists), so both read the one list, NoteStepper.ClefOrder.
    private static System.Collections.Generic.IReadOnlyList<string> ClefOrder
        => LilySharp.Core.Editing.NoteStepper.ClefOrder;

    private static readonly System.Collections.Generic.Dictionary<string, string> ClefDetails = new()
    {
        ["treble"] = "Treble (G) clef",
        ["treble^8"] = "Treble clef sounding an octave higher",
        ["treble_8"] = "Treble clef sounding an octave lower (guitar/tenor)",
        ["soprano"] = "Soprano (C) clef",
        ["mezzosoprano"] = "Mezzo-soprano (C) clef",
        ["alto"] = "Alto (C) clef",
        ["tenor"] = "Tenor (C) clef",
        ["baritone"] = "Baritone (C) clef",
        ["bass"] = "Bass (F) clef",
        ["bass_8"] = "Bass clef sounding an octave lower",
        ["percussion"] = "Percussion clef (unpitched staff)",
    };

    /// <summary>
    /// The clef names legal at the caret. ONE production standing in two positions: a part
    /// header takes eleven, a <c>clef</c> directive inside music (and <c>staff</c>/<c>ossia</c>
    /// in a score) takes five.
    /// </summary>
    /// <param name="inPartHeader">
    /// True for the wider position. ⚠️ This argument is the whole fix: until 2026-08-19 there
    /// was no argument, and the five-name list was offered in BOTH positions — so an editor
    /// that never once suggested an illegal clef still hid six legal ones from every part
    /// header in the language. Measured the same day: all eleven compile in a header, and the
    /// six outside <c>ClefNames</c> are refused in music with "Expected clef name".
    /// </param>
    internal static CompletionList GetClefCompletions(bool inPartHeader = false)
    {
        var legal = inPartHeader
            ? LanguageVocabulary.PartClefNames
            : LanguageVocabulary.ClefNames;

        // Ordered by ClefOrder, then anything the compiler grew that this file has not been
        // told how to describe — such a word is still OFFERED (the compiler accepts it), just
        // without prose. Dropping it is what turned a missing description into a missing clef.
        var ordered = legal.OrderBy(
            n => ClefOrder.ToList().IndexOf(n) is var i && i >= 0 ? i : int.MaxValue);

        return new CompletionList
        {
            // SortText keeps the high→low order (VS Code otherwise sorts by label).
            Items = ordered.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = ClefDetails.TryGetValue(name, out var d) ? d : null,
                SortText = i.ToString("D2"),
                Preselect = name == "treble" ? true : null,     // the usual one, though treble^8 stands above it
            }).ToArray()
        };
    }

    /// <summary>The instrument-preset names valid right after the <c>instrument</c>
    /// part property (they set clef/tuning defaults). Sourced from
    /// <see cref="InstrumentDefaults.KnownInstruments"/> so the list never drifts from
    /// what the compiler recognizes. When the request context is supplied, each item
    /// carries a TextEdit replacing the whole hyphenated token being typed: the
    /// client's default word range stops at '-', so accepting "piano-right" after
    /// typing "piano-" would otherwise leave the prefix in place
    /// ("piano-piano-right"); the explicit range also makes the client filter
    /// against the full hyphenated prefix.</summary>
    internal static CompletionList GetInstrumentCompletions(
        string? text = null, int offset = 0, Position? position = null)
    {
        LspRange? replaceRange = null;
        if (text != null && position != null)
        {
            int start = offset;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1])
                                 || text[start - 1] == '_' || text[start - 1] == '-'))
                start--;
            replaceRange = new LspRange
            {
                Start = new Position(position.Line, position.Character - (offset - start)),
                End = position,
            };
        }

        return new CompletionList
        {
            // SortText (zero-padded) preserves the family grouping — VS Code otherwise
            // sorts by label, which would scatter e.g. "contrabass" among the woodwinds.
            Items = InstrumentDefaults.KnownInstruments.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                // The instrument's name as the page prints it ("Alto Saxophone"), and what the preset
                // sets one line each in the details pane (owner's requests 2026-10-24: tell the
                // presets apart before picking one). ⚠️ The detail is the NAME alone (owner's
                // decision, same day): a summary of the defaults there was repeated by the pane above
                // the lines; as labelDetails it stood right after the label, where the row cut it off.
                Detail = InstrumentDefaults.PrintedName(name),
                Documentation = LilySharp.Core.Editing.NoteStepper.PresetDefaultLines(name) is { } lines
                    ? new MarkupContent
                    {
                        Kind = MarkupKind.Markdown,
                        Value = string.Join("\n", lines.Select(l => "- " + l)),
                    }
                    : null,
                SortText = i.ToString("D2"),
                TextEdit = replaceRange == null
                    ? null
                    : new TextEdit { Range = replaceRange, NewText = name },
            }).ToArray()
        };
    }

    /// <summary>
    /// LilyPond's 128 General MIDI names — the value of <c>midiInstrument "…"</c> — in GM
    /// order, sourced from <see cref="LilySharp.Core.Midi.GeneralMidi.InstrumentNames"/> so the
    /// list never drifts from what the compiler accepts (LYS: "Unknown midiInstrument").
    /// Inside the string each item replaces what is typed between the opening quote and the
    /// caret: the names hold spaces and parentheses, which the client's default word range
    /// stops at (<c>"electric gui|</c> would otherwise become <c>"electric electric guitar
    /// (clean)</c>), and a closing quote already after the caret is kept. Before the quote
    /// (<c>midiInstrument |</c>) each item brings its own quotes.
    /// </summary>
    internal static CompletionList GetMidiInstrumentCompletions(
        string? text = null, int offset = 0, Position? position = null)
    {
        LspRange? replaceRange = null;
        bool bare = false;   // `midiInstrument |`: no quotes yet
        if (text != null && position != null)
        {
            if (IsInsideStringLiteral(text, offset))
            {
                int start = offset;
                while (start > 0 && text[start - 1] != '"' && text[start - 1] != '\n')
                    start--;
                replaceRange = new LspRange
                {
                    Start = new Position(position.Line, position.Character - (offset - start)),
                    End = position,
                };
            }
            else
                bare = true;
        }

        return new CompletionList
        {
            Items = LilySharp.Core.Midi.GeneralMidi.InstrumentNames.Select((name, i) => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
                Detail = $"General MIDI {i + 1}: {LilySharp.Core.Midi.GeneralMidi.FamilyNames[i / 8]}",
                // GM order, as the standard numbers them — VS Code would otherwise sort by
                // label and scatter the families.
                SortText = i.ToString("D3"),
                FilterText = name,
                InsertText = bare ? $"\"{name}\"" : null,
                TextEdit = replaceRange == null
                    ? null
                    : new TextEdit { Range = replaceRange, NewText = name },
            }).ToArray()
        };
    }

    // ========== Score templates ==========
    // A template is a WHOLE FILE, not a fragment: it declares title/composer, the parts,
    // the form and the score. Landing one at the caret — what these items did until
    // 2026-08-23 — drops a complete second piece into whatever the writer already had,
    // and every one of those files is then a pile of duplicate globals (LYS8xxx). So the
    // item accepts as a NO-OP edit and hands `lilysharp.applyScoreTemplate` the text; the
    // editor asks before it clears the file. See ScoreTemplateItem.
    //
    // ⚠️ These strings are the ONE home for the template text — it travels to the editor
    // as a command argument, so adding a template here needs no change in the extension.
    // (`editors/vscode/src/newScore.ts` has its OWN Twinkle in NEW_SCORE_TEMPLATE: that
    // one seeds an untitled document for "Lily#: New Score" and carries the teaching
    // comments this one does not. Two texts, two jobs — but they are two spellings of one
    // song, and the pair will drift.)
    //
    // ⚠️ No `$0` and no other snippet markers: the client applies these as plain text.
    //
    // ⚠️⚠️ …and for the same reason, NO TABS. Every OTHER item in this file is a snippet,
    // and VS Code re-indents snippet text to the editor's own insertSpaces/tabSize — so a
    // `\t` in a snippet is the PORTABLE spelling and those items keep theirs. These two are
    // the only completion items that are not snippets, so their whitespace is written into
    // the document verbatim. The corpus settles what to write instead: of the 548 tracked
    // `.lys` files that indent at all, 545 use TWO SPACES and NOT ONE uses a tab (measured
    // 2026-08-23). ⚠️ The formatter has no opinion to inherit — `Format` takes the indent
    // from the client's DocumentFormattingParams, so it would rewrite whatever went in.
    //
    // ⚠️ Written as joined lines rather than a raw string literal ("""…"""), whose newlines
    // are the ones in THIS file — CRLF on Windows, LF elsewhere. `.gitattributes` pins
    // `*.lys` to LF on every platform because snapshot data-pos offsets are byte offsets
    // into the source, so a template must not carry the .cs file's line endings. It also
    // makes the indentation VISIBLE: as one escaped line, `\t` read as "indent" for as long
    // as these were snippets and it was.

    private static readonly string TwinkleTemplate = string.Join("\n", [
        "// Twinkle, Twinkle, Little Star (public domain).",
        "title \"Twinkle, Twinkle, Little Star\"",
        "composer \"Jane Taylor\"",
        "",
        "tempo 100",
        "time 4/4",
        "key c major",
        "",
        "part melody {",
        "  clef treble",
        "  section A { c4 c g' g | a a g2 | f4 f e e | d d c2 | }",
        "  section B { g'4 g f f | e e d2 | }",
        "}",
        "",
        "// The words; the score prints them under the staff.",
        "lyrics words {",
        "  section A { Twin- kle twin- kle | lit- tle star | How I won- der | what you are | }",
        "  section B {",
        "    verse ~1 { Up a- bove the | world so high | }",
        "    verse ~2 { Like a dia- mond | in the sky | }",
        "  }",
        "}",
        "",
        "form { A |: B :| A \"A2\" }",
        "",
        "score {",
        "  staff melody",
        "  lyrics words",
        "}",
        "",
    ]);

    private static readonly string TwinklePianoTemplate = string.Join("\n", [
        "// Twinkle, Twinkle, Little Star (public domain) — piano.",
        "title \"Twinkle, Twinkle, Little Star\"",
        "composer \"Jane Taylor\"",
        "",
        "tempo 100",
        "time 4/4",
        "key c major",
        "",
        "part rh { clef treble }",
        "part lh { clef bass octave 3 }",
        "",
        "section A {",
        "  rh { c4 c g' g | a a g2 | f4 f e e | d d c2 | }",
        "  lh { c2 g | c2 c | f2 c | g2 c | }",
        "}",
        "",
        "form { A }",
        "",
        "score {",
        "  grandStaff {",
        "    staff rh",
        "    staff lh",
        "  }",
        "}",
        "",
    ]);

    /// <summary>The command identifier the two <c>template-…</c> items name. The VS Code
    /// extension registers it (see the note on <see cref="Command"/>); it takes the label,
    /// the template text, and — when the caret position was supplied — the four numbers of
    /// the range the identity edit below rewrote, so the editor can tell "the file is
    /// empty" from "the file holds the word the writer just typed".</summary>
    internal const string ApplyScoreTemplateCommand = "lilysharp.applyScoreTemplate";

    /// <summary>One <c>template-…</c> item: a no-op text edit plus the command that does
    /// the real work.
    /// <para>The edit re-types the word being completed <b>as it already stands</b>, so
    /// ACCEPTING THE ITEM CHANGES NOTHING. That is the point: the editor asks before it
    /// clears the file, and declining has to leave the document exactly as the writer left
    /// it — including the "temp" they typed to find this item. (Inserting <c>""</c> instead
    /// would delete that word before the question is asked, and a "No" would then have
    /// silently eaten it.)</para>
    /// <para>An explicit range is also what makes the client filter against the full
    /// hyphenated prefix, the same reason <see cref="GetInstrumentCompletions"/> carries
    /// one.</para>
    /// <para>With no <paramref name="position"/> (the unit tests call it that way) there is
    /// no range to build: the item then inserts the empty string rather than falling back
    /// to the label — a completion must never be able to type "template-twinkle" into a
    /// score.</para></summary>
    private static CompletionItem ScoreTemplateItem(
        string label, string filterText, string detail, string template,
        string? text, int offset, Position? position)
    {
        LspRange? wordRange = null;
        string typed = "";
        if (text != null && position != null)
        {
            int start = offset;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1])
                                 || text[start - 1] == '_' || text[start - 1] == '-'))
                start--;
            typed = text.Substring(start, offset - start);
            wordRange = new LspRange
            {
                Start = new Position(position.Line, position.Character - (offset - start)),
                End = position,
            };
        }

        return new CompletionItem
        {
            Label = label,
            FilterText = filterText,
            Kind = CompletionItemKind.Snippet,
            InsertTextFormat = InsertTextFormat.Plaintext,
            InsertText = "",
            TextEdit = wordRange == null
                ? null
                : new TextEdit { Range = wordRange, NewText = typed },
            Command = new Command
            {
                Title = "Apply score template",
                CommandIdentifier = ApplyScoreTemplateCommand,
                Arguments = wordRange == null
                    ? [label, template]
                    : [label, template,
                       wordRange.Start.Line, wordRange.Start.Character,
                       wordRange.End.Line, wordRange.End.Character],
            },
            Detail = detail,
        };
    }

    internal static CompletionList GetTopLevelCompletions(
        string? text = null, int offset = 0, Position? position = null, string? locale = null)
    {
        var items = new System.Collections.Generic.List<CompletionItem>
        {
                new CompletionItem { Label = "part", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "part $1 {\n\t$0\n}", Detail = "Part declaration" },
                new CompletionItem { Label = "section", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "section $1 {\n\t$0\n}", Detail = "Section declaration" },
                new CompletionItem { Label = "phrase", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "phrase $1 {\n\t$0\n}", Detail = "Reusable phrase" },
                // Both write the unnamed block first — the file's default form, the score that
                // writes the input's own name — and a free name only beside it (2026-10-09).
                new CompletionItem { Label = "form", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = FormScaffoldHeader(text) + " { $0 }", Detail = "Piece form (section play order)" },
                ScoreScaffoldItem(text),
                new CompletionItem { Label = "title", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "title \"$0\"", Detail = "Title metadata" },
                new CompletionItem { Label = "subtitle", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "subtitle \"$0\"", Detail = "Subtitle metadata (the line under the title)" },
                new CompletionItem { Label = "composer", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "composer \"$0\"", Detail = "Composer metadata" },
                new CompletionItem { Label = "poet", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "poet \"$0\"", Detail = "Poet metadata (left of the composer)" },
                new CompletionItem { Label = "arranger", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "arranger \"$0\"", Detail = "Arranger metadata (under the composer)" },
                new CompletionItem { Label = "copyright", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "copyright \"$0\"", Detail = "Copyright line (at the foot of the first page)" },
                // ⚠️ The body comes from FontBlockSnippet, the ONE home: written out here as
                // well, the two spellings drift and the keyword path is the one nobody looks
                // at — which is exactly how it came to be wrong in the first place.
                new CompletionItem { Label = "fonts", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "fonts " + FontBlockSnippet("$0"), Detail = "Text faces per role, pre-filled with the faces in use; add `embedded` to subset-embed them in the exported PDF" },
                // ⚠️ Pre-filled with the DEFAULTS (a4), the fonts snippet's rule: accepting
                // the completion and changing nothing does not move the page.
                new CompletionItem { Label = "paper", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "paper {\n\tpaperWidth ${1:210mm}\n\tpaperHeight ${2:297mm}$0\n}", Detail = "Page dimensions (paper size, margins, spacing), pre-filled with the a4 defaults" },
                new CompletionItem { Label = "tempo", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tempo $0", Detail = "Tempo (BPM)", Command = new Command { Title = "Suggest tempo", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "time", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "time $0", Detail = "Time signature", Command = new Command { Title = "Suggest time signature", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "key", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "key $0", Detail = "Key signature", Command = new Command { Title = "Suggest key tonic", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "octave", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "octave $0", Detail = "Octave mode: absolute | relative (default)", Command = new Command { Title = "Suggest octave mode", CommandIdentifier = "editor.action.triggerSuggest" } },
                // Inserts the keyword and re-opens the popup on GetPitchModeCompletions — NOT a
                // snippet choice, which was a second copy of the two words and one the
                // part-header item never had (fixed 2026-09-03).
                new CompletionItem { Label = "pitch", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "pitch $0", Detail = "Pitch convention for transposing instruments: written (default) | concert", Command = new Command { Title = "Suggest pitch mode", CommandIdentifier = "editor.action.triggerSuggest" } },
                // ⚠️ Pre-filled with the DEFAULTS (stacked, lines), the paper snippet's rule:
                // accepting the completion and changing nothing does not move the page.
                new CompletionItem { Label = "layout", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "layout {" + LayoutSnippetLines("\t") + "$0\n}", Detail = "Display switches (marks, barNumbers, accidentals, sectionLabels, partCombineText, chordQualities, minorChords, chordDiagrams, chordTuning, chordNames, chordList, voltaBracket) and the line thicknesses and stem length, pre-filled with LilyPond's defaults" },
                // The file's mix (docs/mix-engine-design.md §4): the word, then its forms.
                TopLevelMixItem(),
                // The piece's chord data (owner's grammar 2026-10-31): the capo every pressed shape
                // is relative to (the frets open after the space, ranked), and the shape table.
                new CompletionItem { Label = LilySharp.Core.Semantics.CapoDirective.Keyword, Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "capo $0", Detail = "A capo on fret N (1-11): every shape is the pressed shape, the names the pressed chords' (chordNames), \"Capo N\" at the head — the list ranks the frets by barre chords", Command = new Command { Title = "Suggest capo fret", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = LilySharp.Core.Music.LyricLanguage.Keyword, Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "language $0", Detail = "The language the file's lyrics are written in (default: japanese)", Command = new Command { Title = "Suggest language", CommandIdentifier = "editor.action.triggerSuggest" } },
                SingerItem("~singer"),
                new CompletionItem { Label = LilySharp.Core.Semantics.ChordShapesDirective.Keyword, Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "chordShapes {\n\t$0\n}", Detail = "The shape each chord draws wherever it is named — `chordShapes { Cm7 x35343  G  section Chorus { C x35553 } }` (a name alone: its usual shape)" },
                // `override` is a valid global default; `revert` / `once` are NOT offered at
                // the top level — they only work in a music stream (LYS1023 otherwise).
                // `partial` is likewise NOT offered here — a pickup belongs to a section, not
                // the piece (LYS1024); it appears in the section-level list instead.
                new CompletionItem { Label = "override", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "override $0", Detail = "Override grob property (global default)", Command = new Command { Title = "Suggest grob property", CommandIdentifier = "editor.action.triggerSuggest" } },
                // Three top-level items the list had no row for until 2026-09-10 (the
                // completion audit): the file-default transpose (GRAMMAR TransposeDecl,
                // ParseTopLevelTranspose), the multi-file include (ParseUsingDirective /
                // UsingExpander) and the drum-table overrides (ParseDrummapDeclaration).
                // `transpose` is a singleton like `octave`; the other two may recur.
                new CompletionItem { Label = "transpose", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "transpose $0", Detail = "Move the whole piece, e.g. `transpose +2`, `transpose -1`, `transpose +6 flat` or `transpose d` — every part (its own transpose included), the key signatures and the chord rows; Ctrl+Shift+Up/Down step a number", Command = new Command { Title = "Suggest transpose target", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "using", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "using \"$0\"", Detail = "Include another .lys file: its parts, sections and tracks join this file's (top level only) — the files beside this book and in the library are listed", Command = new Command { Title = "Suggest file", CommandIdentifier = "editor.action.triggerSuggest" } },
                // An expression map (Semantics.ExpressionMaps, owner's decisions 2026-12-01): what a VST3 sound does with the marks.
                new CompletionItem { Label = LilySharp.Core.Semantics.ExpressionMaps.Keyword, Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "expression \"${1:HALion Sonic/Solo Violin}\" {\n\tdynamics cc ${2:11}\n\tnatural key ${3:24}\n\tlegato key ${4:25}\n\tstaccato key ${5:26}\n}", Detail = "An expression map for a VST3 sound (a part's sound \"PLUGIN/SOUND\"): the dynamics on a controller, and each technique's keyswitch (a MIDI note number) — Suonatore plays it" },
                new CompletionItem { Label = "drummap", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "drummap {\n\t${1:hh}: position ${2:6} notehead ${3:x}\n}", Detail = "Override the drum table for a kit name: position (staff line), notehead, midi, mark" },
                // A pragma (Semantics.CheckPragma, 2026-10-28): the checks open after the space.
                new CompletionItem { Label = LilySharp.Core.Semantics.CheckPragma.Keyword, Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "check $0", Detail = "Turn on a check — e.g. `check voiceLeading s a t b`: parallel fifths and octaves, crossings and spacing between the voices named, highest first", Command = new Command { Title = "Suggest check", CommandIdentifier = "editor.action.triggerSuggest" } },
                ScoreTemplateItem(
                    "template-twinkle",
                    "template scoretemplate score twinkle new",
                    "Score template — REPLACES the whole file (it asks first): single-staff + lyrics (Twinkle, Twinkle, Little Star)",
                    TwinkleTemplate, text, offset, position),
                ScoreTemplateItem(
                    "template-twinkle-piano",
                    "template scoretemplate score twinkle piano",
                    "Score template — REPLACES the whole file (it asks first): piano / grand staff (Twinkle, Twinkle, Little Star)",
                    TwinklePianoTemplate, text, offset, position),
                // ⚠️ BOTH track items scaffold a `section` (reported 2026-08-23, session 240).
                // A top-level TRACK written flat has no section to anchor to, so its cells run
                // from bar 0 across whatever the form plays — an error in by-part grouping
                // (LYS4002 for lyrics, LYS2011 for chords). The sectioned body is also right in
                // a BY-SECTION file, measured rather than assumed: a track declaring its own
                // sections there places each cell on that section's bars. One body fits both
                // layouts, so neither item can teach the spelling the compiler rejects.
                // ⚠️ Only the CHORDS half had a net (TheChordTrackSnippet_IsWhatTheCompilerAccepts).
                // The lyrics item had been offering the flat body since LYS4002 shipped, and the
                // twin test was written in the same commit as this fix.
                LyricsTrackItem(),
                // ⚠️ The two track kinds are a pair and only one of them was here (reported
                // 2026-08-23): `chords` was offered in a SCORE body — the `chords NAME` row —
                // so it read as a known word, and the declaration that gives that row
                // something to name was the one nobody could reach from the top level.
                // ⚠️ The name is not optional. `chords { … }` is refused (LYS0032: "a
                // 'chords' block needs a name"), so the placeholder is ${1:prog} and not an
                // empty slot the writer might tab past — measured, like the body below,
                // rather than copied from the lyrics item beside it: a chord track takes NO
                // `sings` clause, and offering one would have taught a spelling that errors.
                new CompletionItem { Label = "chords", Kind = CompletionItemKind.Snippet, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "chords ${1:prog} {\n\tsection ${2:A} {\n\t\t$0\n\t}\n}", Detail = "Named chord track (a score places it with a `chords NAME` row)" },
                // A strokes part (2026-11-01): slash heads alone, the rhythm a chord row strums in
                // (`chords prog plays rhythm`).
                new CompletionItem { Label = "strokes", Kind = CompletionItemKind.Snippet, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "strokes ${1:rhythm} {\n\tsection ${2:A} {\n\t\t4 8 8 4 4 |$0\n\t}\n}", Detail = "Strokes part: values alone (slash heads, no pitches) — a chord row plays it (`chords NAME plays rhythm`)" },
        };

        // Drop the singleton globals (metadata + piece-wide defaults) already written at the
        // top level, so `title` / `composer` / `time` / `key` / … are not re-offered once the
        // file has them. `override` (many grobs), `part`, `section`, `score`, … stay.
        if (text != null)
            items.RemoveAll(it => GlobalSingletonKeywords.Contains(it.Label!)
                               && ExistsAtGlobalScope(text, it.Label!));

        // Offer the document's known section names — from the part cells and the form — as
        // by-section fill-ins, so a section can be pulled up to the top level. Sections
        // ALREADY declared at the top level are dropped by SectionScaffoldItems (its
        // `SectionsDeclaredInCurrentBlock` returns the depth-0 sections here), so writing
        // `section A {}` still leaves `section B` on offer. Top-level sections sit at column 0
        // (nest = ""); the new-section item is skipped (the top-level `section` keyword covers
        // a fresh name).
        if (text != null)
            items.AddRange(SectionScaffoldItems(text, offset, "Section", nest: "", includeNewSection: false));

        var lessons = LessonItems(text, offset, position, locale, out bool lessonsHeldBack);
        items.AddRange(lessons);

        // On an empty word only lesson 1 is offered (LessonItems), so the list is INCOMPLETE:
        // without the flag the client filters this list as the word grows and never asks
        // again, and `lesson` typed after Ctrl+Space found lesson 1 alone (owner report
        // 2026-10-11, opening lesson 2 from lesson 1's NEXT line).
        return new CompletionList { Items = items.ToArray(), IsIncomplete = lessonsHeldBack };
    }

    /// <summary>One lesson of the learning set: its label (the file name, the same in every
    /// language — it is the lesson's identity, and the lessons name each other by it), the
    /// language of its text, the title its first line gives it, and the whole file it puts
    /// into the editor.</summary>
    internal sealed record Lesson(string Label, string Language, string Title, string Text);

    /// <summary>The learning set, <c>Lessons/LANG/lesson-NN-*.lys</c> embedded in this
    /// assembly, by language, each in file-name order. Each lesson is a complete score that
    /// teaches one step; the first is a tour of this completion list itself, so a writer can
    /// find the rest of the language from it.</summary>
    /// <remarks>
    /// The texts are FILES rather than strings in this class (unlike the two Twinkle
    /// templates): complete scores of comments and music are read, edited and translated as
    /// scores, and <c>LessonTests</c> compiles each one, so a language change that breaks a
    /// lesson is a red test rather than a tutorial that teaches an error.
    /// <c>.gitattributes</c> pins <c>*.lys</c> to LF, and the loader drops any CR anyway: the
    /// text is written into the document verbatim, as the templates are.
    /// <para>English (<c>en</c>) is the complete set and the fallback; a translation may
    /// cover only some lessons (<see cref="LessonsFor"/>).</para>
    /// </remarks>
    internal static readonly System.Collections.Generic.IReadOnlyDictionary<string, Lesson[]> LessonsByLanguage = LoadLessons();

    /// <summary>The English lessons — the complete set, in order.</summary>
    internal static System.Collections.Generic.IReadOnlyList<Lesson> Lessons => LessonsByLanguage["en"];

    private static System.Collections.Generic.Dictionary<string, Lesson[]> LoadLessons()
    {
        const string prefix = "Lessons/", suffix = ".lys";
        var assembly = typeof(LilySharpLanguageServer).Assembly;
        var byLanguage = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(suffix, StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n =>
            {
                // Lessons/<language>/<label>.lys — the csproj builds the name from MSBuild's
                // %(RecursiveDir), which keeps the platform's separator.
                string[] path = n[prefix.Length..^suffix.Length].Split('/', '\\');
                using var stream = assembly.GetManifestResourceStream(n)!;
                using var reader = new System.IO.StreamReader(stream);
                string text = reader.ReadToEnd().Replace("\r", "");
                // The first line is `// Lesson N of M — Title` (in the lesson's language).
                string title = text[..Math.Max(0, text.IndexOf('\n'))].TrimStart('/', ' ');
                return new Lesson(path[^1], path[0].ToLowerInvariant(), title, text);
            })
            .GroupBy(l => l.Language)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        if (!byLanguage.ContainsKey("en"))
            byLanguage["en"] = [];
        return byLanguage;
    }

    /// <summary>The lessons for a client <paramref name="locale"/>: the English set, with
    /// each lesson replaced by its translation where the locale's language has one — the
    /// full tag first (<c>pt-br</c>), then its language (<c>pt</c>). A lesson nobody has
    /// translated yet is offered in English rather than missing from the set.</summary>
    internal static Lesson[] LessonsFor(string? locale)
    {
        var english = LessonsByLanguage["en"];
        string tag = (locale ?? "en").ToLowerInvariant().Replace('_', '-');
        Lesson[]? Of(string language) =>
            language != "en" && LessonsByLanguage.TryGetValue(language, out var set) ? set : null;
        var translated = Of(tag) ?? (tag.IndexOf('-') is > 0 and var dash ? Of(tag[..dash]) : null);
        if (translated is null)
            return [.. english];
        return [.. english.Select(e => translated.FirstOrDefault(t => t.Label == e.Label) ?? e)];
    }

    /// <summary>The lesson items for the word being completed: only the first lesson on an
    /// empty word (the list is already long, and lesson 1 is the way in), all of them once the
    /// word is on its way to <c>lesson</c> or <c>learn</c>, none for any other word.</summary>
    /// <remarks>
    /// The client asks once, when the word starts, and filters what it got as the word grows
    /// — so the decision has to be made on the first letter: <c>l</c> already brings all ten,
    /// and <c>ly</c> (lyrics) or <c>la</c> (layout) leave them behind in the client's own
    /// filtering, since no lesson's filter text holds those letters in that order.
    /// ⚠️ An empty word holds lessons back, so the list it answers is marked incomplete
    /// (<paramref name="heldBack"/>): the client otherwise keeps filtering that short list as
    /// `lesson` is typed and never asks for the other nine.
    /// Each item is a <see cref="ScoreTemplateItem"/>: it replaces the whole file, asking
    /// first, exactly as the templates do.
    /// </remarks>
    /// <param name="heldBack">True when some lessons were left out for the word as it stands
    /// (an empty word) — the list must then say it is incomplete, so the client asks again
    /// once the word starts.</param>
    private static System.Collections.Generic.IEnumerable<CompletionItem> LessonItems(
        string? text, int offset, Position? position, string? locale, out bool heldBack)
    {
        string typed = "";
        if (text != null)
        {
            int start = Math.Min(offset, text.Length);
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1])
                                 || text[start - 1] == '_' || text[start - 1] == '-'))
                start--;
            typed = text[start..Math.Min(offset, text.Length)].ToLowerInvariant();
        }

        static bool Toward(string word, string typed) =>
            word.StartsWith(typed, StringComparison.Ordinal) || typed.StartsWith(word, StringComparison.Ordinal);

        var lessons = LessonsFor(locale);
        heldBack = typed.Length == 0 && lessons.Length > 1;
        var offered = typed.Length == 0 ? lessons.Take(1)
            : Toward("lesson", typed) || Toward("learn", typed) ? lessons
            : [];
        return offered.Select(l => ScoreTemplateItem(
            l.Label,
            l.Label + " lesson learn tutorial",
            $"{l.Title} — REPLACES the whole file (it asks first)",
            l.Text, text, offset, position));
    }

    /// <summary>Top-level keywords that may appear only ONCE at the global scope — metadata
    /// (title/subtitle/composer/poet/arranger/copyright/font/paper/layout) and the piece-wide
    /// defaults (time/key/tempo/octave). Completion drops them once present; duplicable
    /// keywords are NOT listed here.</summary>
    private static readonly System.Collections.Generic.HashSet<string> GlobalSingletonKeywords =
        new(StringComparer.Ordinal) { "title", "subtitle", "composer", "poet", "arranger", "copyright", "fonts", "paper", "layout", "tempo", "time", "key", "octave", "pitch", "transpose" };

    /// <summary>True when <paramref name="keyword"/> appears as a whole word at the GLOBAL
    /// scope (brace depth 0) in live code — not inside a block, a string, or a comment.</summary>
    private static bool ExistsAtGlobalScope(string text, string keyword)
    {
        var mask = CodeMask(text, text.Length);
        int depth = 0;
        for (int i = 0; i < text.Length;)
        {
            if (!mask[i]) { i++; continue; }            // inside a string / comment
            char c = text[i];
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { if (depth > 0) depth--; i++; continue; }
            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                if (depth == 0 && text[start..i] == keyword)
                    return true;
                continue;                                // i already past the word
            }
            i++;
        }
        return false;
    }

    /// <summary>The seven diatonic chords of the key in force at
    /// <paramref name="offset"/> (C major when none), each a chord-name symbol like
    /// C, Dm, Em, F, G, Am, Bdim — computed from the key's tonic + signature.</summary>
    /// <param name="degreesToo">Offer each degree's ROMAN entry (<c>I</c>, <c>IIm7</c>,
    /// <c>V7</c>) beside the absolute symbol. ⚠️ Only true inside a <c>chords { }</c>
    /// block: MEASURED that <c>@chord(V7)</c> is refused ("Unknown annotation '@chord(V7)'
    /// — it is ignored"), because the annotation reads
    /// <c>ChordStructure.TryParseChordEntry</c> alone. Offering degrees there would teach
    /// a spelling the compiler rejects — the failure two of this session's other islands
    /// already shipped once each.</param>
    internal static CompletionList GetDiatonicChordCompletions(
        string text, int offset, bool degreesToo = false)
    {
        // The key the chords are built on — the one spelling every completion reads.
        var (tonic, sharps) = CurrentKey(text, offset);

        // Each diatonic degree offers its triad, seventh, and suspended chords — the NAMES
        // first, all seven degrees of them, and then the DEGREES, all seven of those: within
        // each of the two blocks the order is scale order (degree), then
        // triad < 7th < sus4 < sus2 per root. The SYMBOL is both the label and the insert
        // (GRAMMAR_AUDIT 8.1: the entry is the printed form — "Dm7" — for @chord and
        // chords{} alike).
        // ⚠️ IT WAS GROUPED BY DEGREE UNTIL 2026-08-28, with each degree's four name forms
        // and its two degree forms sitting together under it — the reasoning being that the
        // writer chooses a harmonic function first and a spelling second. The owner asked
        // for the two spellings to be separated instead: the list read "C, Cmaj7, Csus4,
        // Csus2, I, Imaj7, Dm, …", so the two vocabularies interleaved all the way down and
        // neither could be scanned on its own. It now reads C D E F G A B … then I II III …
        // ⚠️ THE GROUP IS THE SORT KEY'S FIRST DIGIT AND THE EMIT ORDER MATCHES IT. A client
        // that honours sortText (VS Code does) needs only the key; one that falls back to
        // list order gets the same answer, which is why the two passes below are not one.
        const int NameGroup = 0;
        const int DegreeGroup = 1;
        static CompletionItem Item(string symbol, string detail, int group, int degree, int rank) => new()
        {
            Label = symbol,
            InsertText = symbol,
            Kind = CompletionItemKind.Value,
            Detail = detail,
            SortText = $"{group}{degree:D2}{rank}",
        };

        var chords = DiatonicChords.ForKey(tonic, sharps).ToArray();
        var items = new List<CompletionItem>();
        foreach (var c in chords)
        {
            items.Add(Item(c.Symbol, $"Diatonic triad ({c.Roman})", NameGroup, c.Degree, 0));
            items.Add(Item(c.SeventhSymbol, "Diatonic 7th", NameGroup, c.Degree, 1));
            items.Add(Item(c.SusFourthSymbol, "Suspended 4th", NameGroup, c.Degree, 2));
            items.Add(Item(c.SusSecondSymbol, "Suspended 2nd", NameGroup, c.Degree, 3));
        }
        if (degreesToo)
        {
            foreach (var c in chords)
            {
                // Only the SCALE's chords are offered as degrees, so no entry here ever
                // needs an accidental prefix and every one of them resolves to the absolute
                // symbol printed beside it. A chromatic degree (bVII, #IVm7-5) is writable
                // but is not a completion: it is not in this key.
                items.Add(Item(c.RomanSymbol,
                    $"Degree of the key — {c.Symbol}", DegreeGroup, c.Degree, 0));
                items.Add(Item(c.RomanSeventhSymbol,
                    $"Degree 7th — {c.SeventhSymbol}", DegreeGroup, c.Degree, 1));
            }
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// Drum-kit completions for a percussion part's music: the DrumNameRegistry
    /// vocabulary (aliases first — the idiomatic form), plus rests and the
    /// structural snippets that remain valid in drum music. No pitch letters.
    /// </summary>
    // Internal with a default so the tests reach it — CompletionInsertsValidSyntaxTests nets
    // every parameterless list, and until 2026-09-03 this one was private and outside it.
    /// <summary>
    /// The document's phrases as reference items, each telling what it holds — its kit pieces
    /// or "melody" and its length as the Detail, the hover's account (with a drum phrase's grid)
    /// as the Documentation. In a drum part (<paramref name="drums"/>) they are added and sorted
    /// FIRST, by kit piece (hi-hat, ride, …, bass drum) then name; elsewhere the reference items
    /// the music list already carries are filled in where they stand.
    /// </summary>
    internal static CompletionList WithPhraseSummaries(CompletionList list, LilySharp.Core.Syntax.SyntaxTree tree, bool drums)
    {
        var names = tree.GetRoot().ChildNodes().OfType<LilySharp.Core.Syntax.PhraseDeclarationSyntax>()
            .Select(p => p.Name.Text).Distinct(System.StringComparer.Ordinal).ToList();
        if (names.Count == 0 && !drums)
            return list;
        var items = list.Items.ToList();
        foreach (var name in names)
        {
            var item = items.FirstOrDefault(i => i.Label == name && i.Kind == CompletionItemKind.Reference);
            var summary = LilySharp.Core.Music.PhraseSummary.Of(tree, name);
            if (item == null)
            {
                if (!drums)
                    continue;
                item = new CompletionItem { Label = name, Kind = CompletionItemKind.Reference };
                items.Add(item);
            }
            if (drums)
            {
                int rank = summary?.Families.Count > 0
                    ? System.Array.IndexOf(LilySharp.Core.Music.PhraseSummary.FamilyOrder, summary.Families[0])
                    : 9;
                item.SortText = "00" + rank + name;
            }
            if (summary == null)
                continue;
            item.Detail = summary.Tag;
            item.Documentation = new MarkupContent { Kind = MarkupKind.Markdown, Value = summary.ToMarkdown() };
        }
        if (drums)
            items.AddRange(StockDrumPatternItems(tree, names));
        return new CompletionList { IsIncomplete = list.IsIncomplete, Items = items.ToArray() };
    }

    /// <summary>
    /// The stock drum patterns (<see cref="LilySharp.Core.Music.DrumPatterns"/>, owner's
    /// request 2026-10-11) the document does not declare yet, after its own phrases and in the
    /// same kit-piece order. Accepting one writes its name here and its <c>phrase NAME { … }</c>
    /// declaration above the file's first part (or section), so the pattern is the writer's to
    /// read and change from then on — a library that hid its notes would be one more thing to learn.
    /// </summary>
    private static IEnumerable<CompletionItem> StockDrumPatternItems(
        LilySharp.Core.Syntax.SyntaxTree tree, IReadOnlyCollection<string> declared)
    {
        string text = tree.Text;
        string nl = text.Contains("\r\n", System.StringComparison.Ordinal) ? "\r\n" : "\n";
        var root = tree.GetRoot();
        var anchor = root.ChildNodes().FirstOrDefault(n => n is LilySharp.Core.Syntax.PartDeclarationSyntax)
                     ?? root.ChildNodes().FirstOrDefault(n => n is LilySharp.Core.Syntax.SectionDeclarationSyntax);
        int at = anchor?.SourceStart ?? text.Length;
        at = anchor != null ? text.LastIndexOf('\n', System.Math.Max(0, at - 1)) + 1 : at;
        var (line, character) = GetLineAndCharacter(text, at);
        string prefix = anchor == null && text.Length > 0 && !text.EndsWith('\n') ? nl : "";
        foreach (var pattern in LilySharp.Core.Music.DrumPatterns.All)
        {
            if (declared.Contains(pattern.Name))
                continue;
            int rank = System.Array.IndexOf(LilySharp.Core.Music.PhraseSummary.FamilyOrder, pattern.Family);
            var summary = StockSummary(pattern);
            yield return new CompletionItem
            {
                Label = pattern.Name,
                Kind = CompletionItemKind.Snippet,
                Detail = pattern.Description,
                SortText = "01" + rank + pattern.Name,
                Documentation = new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = "Stock pattern — accepting it adds `" + pattern.Declaration + "` to the file.\n\n"
                            + (summary?.ToMarkdown() ?? ""),
                },
                InsertText = pattern.Name,
                AdditionalTextEdits =
                [
                    new TextEdit
                    {
                        Range = new LspRange { Start = new Position(line, character), End = new Position(line, character) },
                        NewText = prefix + pattern.Declaration + nl,
                    },
                ],
            };
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LilySharp.Core.Music.PhraseSummary?> s_stockSummaries = new();

    /// <summary>What a stock pattern holds, measured once — the same account a declared
    /// phrase's item carries.</summary>
    private static LilySharp.Core.Music.PhraseSummary? StockSummary(LilySharp.Core.Music.DrumPattern pattern)
        => s_stockSummaries.GetOrAdd(pattern.Name, _ =>
            LilySharp.Core.Music.PhraseSummary.Of(LilySharp.Core.Syntax.SyntaxTree.Parse(pattern.Declaration), pattern.Name));

    internal static CompletionList GetDrumCompletions(bool insideVoice = false)
    {
        var items = new System.Collections.Generic.List<CompletionItem>();
        foreach (var kv in LilySharp.Core.Syntax.DrumNameRegistry.AliasEntries)
        {
            LilySharp.Core.Syntax.DrumNameRegistry.TryGet(kv.Key, out var info);
            items.Add(new CompletionItem
            {
                Label = kv.Key,
                Kind = CompletionItemKind.Value,
                Detail = $"{kv.Value} (GM {info.GmKey})",
                SortText = "0" + kv.Key,
            });
        }
        foreach (var kv in LilySharp.Core.Syntax.DrumNameRegistry.CanonicalEntries)
        {
            items.Add(new CompletionItem
            {
                Label = kv.Key,
                Kind = CompletionItemKind.Value,
                Detail = $"GM {kv.Value.GmKey}",
                SortText = "1" + kv.Key,
            });
        }
        items.AddRange(new[]
        {
            new CompletionItem { Label = "r", Kind = CompletionItemKind.Value, Detail = "Rest", SortText = "2r" },
            new CompletionItem { Label = "s", Kind = CompletionItemKind.Value, Detail = "Spacer rest (invisible)", SortText = "2s" },
            new CompletionItem { Label = "R", Kind = CompletionItemKind.Value, Detail = "Full-measure rest", SortText = "2R" },
            // The kind is chosen from the popup this re-opens (GetRepeatKindCompletions), not
            // committed to here.
            new CompletionItem { Label = "repeat", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "repeat $0", Detail = "Repeat block", Documentation = string.Join(" | ", LanguageVocabulary.RepeatKinds), SortText = "3repeat", Command = new Command { Title = "Suggest repeat kind", CommandIdentifier = "editor.action.triggerSuggest" } },
            new CompletionItem { Label = "tuplet", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tuplet 3/2 { $0 }", Detail = "Tuplet (e.g., triplet)", SortText = "3tuplet" },
            new CompletionItem { Label = "tuplet bare", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tuplet 3/2 bare { $0 }", Detail = "Tuplet with no number or bracket", SortText = "3tupletbare" },
            new CompletionItem { Label = "pass", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "pass 2 { $0 }", Detail = "Music of some passes only", Documentation = "pass 2 { … } sounds on the second time through the repeat and rests on the others; prints \"2nd time only\".", SortText = "3pass" },
            new CompletionItem { Label = "time", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "time $0", Detail = "Change time signature", SortText = "4time", Command = new Command { Title = "Suggest time signature", CommandIdentifier = "editor.action.triggerSuggest" } },
            new CompletionItem { Label = "break", Kind = CompletionItemKind.Keyword, InsertText = "break", Detail = "Force a line/system break here", SortText = "4break" },
            new CompletionItem { Label = "noBreak", Kind = CompletionItemKind.Keyword, InsertText = "noBreak", Detail = "Forbid a line break", Documentation = "LilyPond \\noBreak", SortText = "4nobreak" },
            new CompletionItem { Label = "pageBreak", Kind = CompletionItemKind.Keyword, InsertText = "pageBreak", Detail = "Force a page break", Documentation = "LilyPond \\pageBreak; breaks the line too", SortText = "4pagebreak" },
            new CompletionItem { Label = "noPageBreak", Kind = CompletionItemKind.Keyword, InsertText = "noPageBreak", Detail = "Forbid a page break", Documentation = "LilyPond \\noPageBreak", SortText = "4nopagebreak" },
        });
        // (The repeat bars, endings and navigation marks: WithRepeatSigns, as for pitched music.)
        // voice { } is only meaningful directly in the part's music —
        // NESTED voice blocks silently become parallel siblings (verified),
        // so the snippet is withheld inside a voice wrapper.
        if (!insideVoice)
        {
            items.Add(new CompletionItem { Label = "voice", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "voice { $0 }", Detail = "Voice", Documentation = "Hats up / kick+snare down", SortText = "3voice" });
            // A drum chart: lines (phrases or { … }) played together, the hands' merged on
            // stems up and the feet's on stems down (Parser.Drums, owner's design 2026-10-11).
            items.Add(new CompletionItem { Label = "drums", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "drums { $0 }", Detail = "Drum chart", Documentation = "drums { hats  back  kick } - each line a phrase or { … }; hands drawn stems up, feet (bd, bda, hhp) stems down; up/down before a line moves it", SortText = "3drums" });
            // The same chart written as steps (Parser.Steps, docs/drum-steps-design.md).
            items.Add(new CompletionItem { Label = "steps", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "steps {\n\thh \"${1:x.x. x.x. x.x. x.x.}\"\n\tsn \"${2:.... x... .... x...}\"\n\tbd \"${3:x... ..x. x... ....}\"\n}", Detail = "Drum chart as steps", Documentation = "steps { hh \"x.x. x.x.\" … } - a row a drum, a step a character (. x X g o f), a beat a run of steps between spaces (4 = sixteenths, 3 = triplet), | between bars; steps 4. { } for a dotted beat (6/8)", SortText = "3steps" });
        }
        return new CompletionList { IsIncomplete = false, Items = [.. items] };
    }

    /// <param name="keyTonic">The tonic LETTER of the key in force (with
    /// <paramref name="keySharps"/>, the key the diatonic chord rows are built on —
    /// <see cref="CurrentKey"/>). Defaults to C so a caller that only knows the
    /// signature still gets the rows of that signature's C-rooted scale.</param>
    /// <param name="phraseNames">The document's declared <c>phrase NAME</c>s, offered as
    /// references (GRAMMAR PhraseRef); none when the caller has no document.</param>
    /// <param name="bowed">The music of a bowed string's part: each chord row inserts a double stop,
    /// the first two of its notes (the root and the third, or the suspension) — a bow sounds two
    /// strings at once (owner's rule 2026-10-30; LYS1055 warns a chord of more).</param>
    internal static CompletionList GetMusicCompletions(string word, int keySharps, bool contracted = false, bool insideVoice = false, char keyTonic = 'c',
        IEnumerable<string>? phraseNames = null, bool bowed = false)
    {
        var items = new System.Collections.Generic.List<CompletionItem>();

        // lilysharp.editing.flatSpelling = "contracted": the Dutch contractions es/as
        // for E-flat and A-flat, wherever a note chord is inserted (the pitch rows below
        // apply the same mapping to their own single note).
        static string Contract(string noteChord, bool contracted)
        {
            if (!contracted) return noteChord;
            var tones = noteChord.Trim('<', '>').Split(' ');
            for (int i = 0; i < tones.Length; i++)
                tones[i] = tones[i] switch
                {
                    "ees" => "es", "aes" => "as", "ees," => "es,", "aes," => "as,", _ => tones[i],
                };
            return "<" + string.Join(" ", tones) + ">";
        }

        // Pitches, spelled for the key in force at the cursor: in G major (one
        // sharp) the F row is offered as "fis", so accepting it writes the
        // sounding note. Filtering on the spelled form keeps the row visible
        // whether the user typed just "f" or the full "fis".
        // IN SCALE ORDER FROM THE TONIC (owner, 2026-09-02): D major lists d e fis g a b
        // cis, the way the chord rows below already run — the list reads as the key, not
        // as the alphabet. The sort key is the scale degree, and the emit order matches it
        // (a client that ignores sortText gets the same list).
        int tonicStep = Math.Max(0, KeySpelling.StepOf(keyTonic));
        for (int scaleDegree = 0; scaleDegree < 7; scaleDegree++)
        {
            char letter = "cdefgab"[(tonicStep + scaleDegree) % 7];
            int alt = LilySharp.Core.Music.KeySpelling.Alteration(
                LilySharp.Core.Music.KeySpelling.StepOf(letter), keySharps);
            string spelled = LilySharp.Core.Music.KeySpelling.SpellLetter(letter, keySharps);
            // lilysharp.editing.flatSpelling = "contracted": suggest the Dutch
            // contractions es/as instead of ees/aes. Only E-flat and A-flat have a
            // contraction; bes/des/ges/ces/fes have none and are left as-is.
            if (contracted)
                spelled = spelled switch { "ees" => "es", "aes" => "as", _ => spelled };
            string upper = char.ToUpperInvariant(letter).ToString();
            items.Add(new CompletionItem
            {
                Label = spelled,
                Kind = CompletionItemKind.Value,
                Detail = alt == 0
                    ? $"{upper} pitch"
                    : $"{upper}{(alt > 0 ? "♯" : "♭")} pitch (from key signature)",
                FilterText = spelled,
                InsertText = spelled,
                SortText = "0" + scaleDegree,
            });
        }

        // THE KEY'S DIATONIC CHORDS AS NOTE CHORDS — the same seven-degree list the
        // `@chord(…)` and `chords { }` completions offer (GetDiatonicChordCompletions), each
        // inserted here as the notes that voice it: `C` → `<c e g>`, `Dm7` → `<d f a c>`,
        // `F#m` → `<fis a cis>`, and the DEGREE spelling beside each (`IIm7` → `<d f a c>`),
        // so a progression can be put down in a section without spelling every tone. The
        // tones are ChordStructure.ToNoteChord's — the one spelling the typed-word expansion
        // below and the harmonizer read — bare, so relative mode voices them ascending from
        // the root (the root is the first member and the rest stack above it, the chord
        // anchor model). Names first, then degrees (the 2026-08-28 owner's ordering), each
        // block in scale order with triad < 7th < sus4 < sus2 per root — the degree block
        // carrying the same four forms as the name block (owner, 2026-09-02: I Imaj7 Isus4
        // Isus2 IIm IIm7 …) — and the whole thing right after the pitch rows.
        // ⚠️ The degree labels are FILTER words only. `IIm7` is not a music spelling — the
        // compiler reads `<d f a c>`, which is what the item inserts — so no Roman numeral
        // ever reaches the source (unlike the chords{} block, whose entries ARE degrees,
        // which is why THAT list offers no `Isus4`: its parser has no such entry).
        // ⚠️ THIS ROW EXISTED ONCE AND WENT MISSING (owner, 2026-09-02: "実装したのに回帰して
        // なくなってしまった"); MusicChordCompletionTests is the net that was not there.
        static CompletionItem ChordItem(
            string label, string notes, string detail, string documentation, string group, int degree, int rank) => new()
        {
            Label = label,
            Kind = CompletionItemKind.Value,
            FilterText = label,
            InsertText = notes,
            Detail = detail,
            Documentation = documentation,
            SortText = $"{group}{degree:D2}{rank}",
        };
        // Two passes, not one: the emit order has to BE the sort order (all names, then all
        // degrees), and a single loop over the degrees interleaves the two blocks.
        var degreeRows = new System.Collections.Generic.List<CompletionItem>();
        foreach (var c in DiatonicChords.ForKey(keyTonic, keySharps))
        {
            foreach (var (symbol, roman, detail, rank) in new (string, string, string, int)[]
            {
                (c.Symbol, c.RomanSymbol, "Diatonic triad", 0),
                (c.SeventhSymbol, c.RomanSeventhSymbol, "Diatonic 7th", 1),
                (c.SusFourthSymbol, c.Numeral + "sus4", "Suspended 4th", 2),
                (c.SusSecondSymbol, c.Numeral + "sus2", "Suspended 2nd", 3),
            })
            {
                // The symbol is the chords{} entry spelling, so the entry parser is the
                // one reader of it — a symbol it refuses is not offered.
                if (!ChordStructure.TryParseChordEntry(symbol, out var structure))
                    continue;
                string chordNotes = Contract(structure.ToNoteChord(), contracted);
                if (bowed)
                    chordNotes = "<" + string.Join(" ", chordNotes.Trim('<', '>').Split(' ').Take(2)) + ">";
                // The detail is what the row inserts, and no more (MusicCompletionWidthTests: the
                // popup is as wide as its widest detail); what the row IS goes to the
                // documentation, which only the details panel shows.
                items.Add(ChordItem(symbol, chordNotes, chordNotes, $"{detail} ({c.Roman})", "0zc", c.Degree, rank));
                degreeRows.Add(ChordItem(roman, chordNotes, $"{symbol}  {chordNotes}", $"Degree of the key — {detail}", "0zd", c.Degree, rank));
            }
        }
        items.AddRange(degreeRows);

        // The document's phrases, as references — a phrase reference is a music item
        // (GRAMMAR PhraseRef: the bare name, `'` / `,` shifting whole octaves). Right after
        // the chord rows, in declaration order. Absent until 2026-09-10.
        if (phraseNames is not null)
        {
            int p = 0;
            foreach (string name in phraseNames)
                items.Add(new CompletionItem
                {
                    Label = name,
                    Kind = CompletionItemKind.Reference,
                    Detail = "Phrase reference",
                    Documentation = "Plays the phrase here (' / , shift it an octave)",
                    SortText = "0zp" + (p++).ToString("D2"),
                });
        }

        items.AddRange(new[]
        {
                // Rests
                new CompletionItem { Label = "r", Kind = CompletionItemKind.Value, Detail = "Rest", SortText = "1r" },
                new CompletionItem { Label = "s", Kind = CompletionItemKind.Value, Detail = "Spacer rest (invisible)", SortText = "1s" },
                new CompletionItem { Label = "R", Kind = CompletionItemKind.Value, Detail = "Full-measure rest", SortText = "1R" },
                // `q` repeats the previous chord (Parser.Music ParseChordRepetition; LilyPond's
                // q). Offered beside the rests as the other pitchless item a bar is built of.
                new CompletionItem { Label = "q", Kind = CompletionItemKind.Value, Detail = "Repeat the previous chord", Documentation = "q4; q' an octave up", SortText = "1q" },

                // Structures. `|: :|` and `[1. …]` are not here but in RepeatSignItems, which
                // the caller adds outside a phrase (WithRepeatSigns). These are what every
                // music takes: `repeat tremolo` abbreviates notes rather than changing the
                // playing order.
                // The kind is chosen from the popup this re-opens (GetRepeatKindCompletions),
                // not committed to here.
                new CompletionItem { Label = "repeat", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "repeat $0", Detail = "Repeat block", Documentation = string.Join(" | ", LanguageVocabulary.RepeatKinds), SortText = "2repeatkw", Command = new Command { Title = "Suggest repeat kind", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "tuplet", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tuplet 3/2 { $0 }", Detail = "Tuplet (e.g., triplet)", SortText = "2tuplet" },
                new CompletionItem { Label = "tuplet bare", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tuplet 3/2 bare { $0 }", Detail = "Tuplet with no number or bracket", SortText = "2tupletbare" },
                // Music of some passes only (docs/eval4-features-design.md §3).
                new CompletionItem { Label = "pass", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "pass 2 { $0 }", Detail = "Music of some passes only", Documentation = "pass 2 { … } sounds on the second time through the repeat and rests on the others; prints \"2nd time only\". pass 1 3 { … } for two passes, pass 2 bare { … } for no text.", SortText = "2pass" },
                // An instrument change (docs/eval4-features-design.md §1): the presets follow.
                new CompletionItem { Label = "instrument", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "instrument $0", Detail = "Change instrument here", Documentation = "instrument piccolo — the part plays the piccolo from here (its sound, transposition and range) and the page prints \"Piccolo\" over the change. The notes, the clef and the key stay as written.", SortText = "4instrument", Command = new Command { Title = "Suggest instrument", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "<< >>", Kind = CompletionItemKind.Snippet, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "<< $0 >>", Detail = "Arpeggio", Documentation = "Sequential notes, octaves stacked above the first (like a chord). Add a duration after >> for an auto-tuplet.", SortText = "2arpeggio" },
                // The shape-chord ITEMS (owner's request 2026-10-31: the music popup had no row for
                // them): `chord(F 133211)4` plays the shape's notes under its name and diagram,
                // `diagram(F 133211)4` the same with the diagram alone. Inside the parentheses the
                // chord symbols open (IsInsideChordAnnotation reads the item's words as an @chord's).
                new CompletionItem { Label = "chord", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "chord($0)", Detail = "Chord by its name and shape", Documentation = "chord(F 133211)4 — plays the shape's notes (string numbers in the tab), prints the name and the diagram; chord(F)4 the name alone, voiced close; chord(x32010)4 names it from the shape", SortText = "2chorditem", Command = new Command { Title = "Suggest chords", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "diagram", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "diagram($0)", Detail = "Chord diagram, no name", Documentation = "diagram(F 133211)4 — plays the shape's notes and draws the diagram with no name over it; diagram(F)4 the usual shape; diagram(x32010)4 a shape alone", SortText = "2diagramitem", Command = new Command { Title = "Suggest chords", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "grace", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "grace { $0 }", Detail = "Grace notes", SortText = "2grace" },
                new CompletionItem { Label = "acciaccatura", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "acciaccatura { $0 }", Detail = "Slashed grace note", SortText = "2acciaccatura" },
                new CompletionItem { Label = "appoggiatura", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "appoggiatura { $0 }", Detail = "Unslashed grace note", SortText = "2appoggiatura" },
                new CompletionItem { Label = "afterGrace", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "afterGrace { $0 }", Detail = "Grace notes after a note", Documentation = "Written after its main note: `c2 afterGrace { d16 e }` — the run sounds in the note's last quarter (LilyPond \\afterGrace)", SortText = "2afterGrace" },
                // A cue is a REGION (GRAMMAR Cue: `cue [CLEF] { … }`), not a note
                // annotation — the popup had no row for it until 2026-09-10.
                new CompletionItem { Label = "cue", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "cue { $0 }", Detail = "Cue notes", Documentation = "Small notes (LilyPond CueVoice) — `cue bass { … }` writes them in the quoted instrument's clef", SortText = "2cue" },
                new CompletionItem { Label = "break", Kind = CompletionItemKind.Keyword, InsertText = "break", Detail = "Force a line/system break here", SortText = "2break" },
                new CompletionItem { Label = "noBreak", Kind = CompletionItemKind.Keyword, InsertText = "noBreak", Detail = "Forbid a line break", Documentation = "LilyPond \\noBreak", SortText = "2nobreak" },
                new CompletionItem { Label = "pageBreak", Kind = CompletionItemKind.Keyword, InsertText = "pageBreak", Detail = "Force a page break", Documentation = "LilyPond \\pageBreak; breaks the line too", SortText = "2pagebreak" },
                new CompletionItem { Label = "noPageBreak", Kind = CompletionItemKind.Keyword, InsertText = "noPageBreak", Detail = "Forbid a page break", Documentation = "LilyPond \\noPageBreak", SortText = "2nopagebreak" },

                // Mid-measure declarations
                new CompletionItem { Label = "clef", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "clef $0", Detail = "Change clef", SortText = "3clef", Command = new Command { Title = "Suggest clef", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "key", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "key $0", Detail = "Change key signature", SortText = "3key", Command = new Command { Title = "Suggest key tonic", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "time", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "time $0", Detail = "Change time signature", SortText = "3time", Command = new Command { Title = "Suggest time signature", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "tempo", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tempo $0", Detail = "Change tempo (BPM)", SortText = "3tempo", Command = new Command { Title = "Suggest tempo", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "octave", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "octave $0", Detail = "Octave mode", Documentation = "absolute / relative", SortText = "3octave", Command = new Command { Title = "Suggest octave mode", CommandIdentifier = "editor.action.triggerSuggest" } },
                // `partial` in the music: refused (LYS1024) from 2026-09-02, when this row taught a
                // spelling the validator rejected (owner report), and offered again since
                // 2026-09-08, when the owner decided a mid-piece pickup is written in the music
                // at the bar's start, per part (PartialScopeValidator). The section-header list
                // (SectionHeaderDirectiveItems) still offers the opening pickup.
                new CompletionItem { Label = "partial", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "partial $0", Detail = "Pickup", Documentation = "The bar this stands in is this long (write it at the bar's start, in every part sharing the bar)", SortText = "3partial" },

                // Grob overrides
                new CompletionItem { Label = "override", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "override $0", Detail = "Override grob property", SortText = "4override", Command = new Command { Title = "Suggest grob property", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "revert", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "revert $0", Detail = "Revert grob property", SortText = "4revert", Command = new Command { Title = "Suggest grob property", CommandIdentifier = "editor.action.triggerSuggest" } },
                new CompletionItem { Label = "once override", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "once override $0", Detail = "One-time override", SortText = "4once", Command = new Command { Title = "Suggest grob property", CommandIdentifier = "editor.action.triggerSuggest" } }
        });

        // The repeat bars, the endings and the navigation marks are not in THIS list: the
        // caller adds them (WithRepeatSigns), since a phrase's music takes none (LYS1034) and
        // this list does not know where the caret stands.

        // Parallel voices (voice { } { }): only meaningful directly in the
        // part's music — nested voice blocks silently become siblings — so the
        // snippet is withheld once the cursor is already inside a voice wrapper.
        if (!insideVoice)
            items.Add(new CompletionItem { Label = "voice", Kind = CompletionItemKind.Keyword, InsertTextFormat = InsertTextFormat.Snippet, InsertText = "voice { $0 }", Detail = "Parallel voice on this staff", SortText = "2voice" });

        // Chord note-expansion: a chord symbol the user is typing (cmaj7, am, g7)
        // offers to replace itself with the spelled note chord <c e g b> — the same
        // tone set that names and (later) voices the chord. The notes are bare so
        // relative mode voices them ascending. LILYPOND-REF: scm/chord-entry.scm.
        // A word that names one of the key's own chords (`dm7`) is already offered by the
        // diatonic row above with the same insert, so the expansion stays for the chords
        // OUTSIDE the key (`besm7` in C major) and does not double a row.
        if (word.Length >= 2 && ChordStructure.TryParseSymbol(word, out var chord)
            && Contract(chord.ToNoteChord(), contracted) is var notes
            && !items.Any(i => i.InsertText == notes))
        {
            items.Insert(0, new CompletionItem
            {
                Label = $"{word}  →  {notes}",
                Kind = CompletionItemKind.Snippet,
                FilterText = word,
                InsertText = notes,
                // The canonical spelling: the popup describes the notes it is about to
                // insert, and those do not change with `layout { chordQualities }`.
                Detail = $"{chord.DisplayName(ChordSpelling.Canonical)} chord notes",
                SortText = "00chord",
            });
        }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// What to offer when the typed text happens to BE a complete annotation
    /// name: the placement qualifiers AND every name the text still matches.
    /// </summary>
    /// <remarks>
    /// Typing '@trill' used to replace the whole list with '.up'/'.down', so a
    /// search that read "tril → 4 names" turned into "trill → 2 placements" and
    /// then back into "trills → 2 names". A name being complete does not mean the
    /// user has finished typing it: 'trill' is also a prefix of nothing, but a
    /// substring of pralltriller and trillSpan.
    ///
    /// The two kinds coexist because they edit different ranges: a placement item
    /// carries an explicit empty TextEdit range at the caret (it appends '.up'),
    /// while a name item has none and so replaces the typed word. That also keeps
    /// both visible in the editor's own filtering — an empty range matches any
    /// query.
    /// </remarks>
    internal static CompletionList PlacementAndStillMatchingNames(
        string text, int offset, Position? position, bool afterChord)
    {
        var placement = GetArticulationPlacementCompletions(text, offset, position);
        if (AfterPlacementDot(text, offset))
            return placement;

        var names = MatchAnywhere(
            GetArticulationCompletions(afterChord), PartialAnnotationName(text, offset));

        return new CompletionList
        {
            IsIncomplete = true,
            Items = [.. placement.Items, .. names.Items],
        };
    }

    /// <param name="valueAnnotation">The value annotation the placement follows
    /// (<c>todo</c> in <c>@todo("memo").down</c>), or null for an articulation. It decides
    /// the words in the Detail and which side comes first: the one that moves the mark
    /// off its default side.</param>
    internal static CompletionList GetArticulationPlacementCompletions(
        string text, int offset, Position? position = null, string? valueAnnotation = null)
    {
        int j = offset - 1;
        while (j >= 0 && char.IsLetter(text[j])) j--;
        bool afterDot = j >= 0 && text[j] == '.';
        string p = afterDot ? "" : ".";
        // Replace from the placement word (after the dot), or INSERT at the cursor
        // when there is no dot yet. Crucially the range must NOT reach back over the
        // 'fermata' NAME: VS Code filters the items against the text in this range —
        // 'fermata' matches neither '.up' nor '.down', so without an explicit range
        // the items are hidden and nothing appears (the '@fermata|' case).
        int replaceStart = afterDot ? j + 1 : offset;
        LspRange? range = position == null ? null : new LspRange
        {
            Start = new Position(position.Line, position.Character - (offset - replaceStart)),
            End = position,
        };

        // The bare name the qualifier follows (`mp` in `@mp|` / `@mp.u|`): a dynamic level has
        // a default side of its own (below the staff), an articulation follows its stem.
        int nameEnd = afterDot ? j - 1 : offset - 1, nameStart = nameEnd;
        while (nameStart >= 0 && (char.IsLetterOrDigit(text[nameStart]) || text[nameStart] == '-')) nameStart--;
        string bareName = valueAnnotation == null && nameStart >= 0 && text[nameStart] == '@'
            ? text[(nameStart + 1)..(nameEnd + 1)] : "";
        bool dynamic = LanguageVocabulary.IsDynamicLevel(bareName);
        // A hairpin takes the side as a level does, and no `.subito`.
        bool hairpin = LanguageVocabulary.IsHairpinName(bareName);

        // The value annotations' own sides (Parser.Music: @text below by default, @diagram
        // and @todo above): the qualifier that moves the mark is listed first.
        (string Up, string Down, bool DownFirst) words = valueAnnotation switch
        {
            "todo" => ("The memo above the system (the default)", "Put the memo BELOW the system", true),
            "text" => ("Put the text ABOVE the note", "The text below the note (the default)", false),
            "diagram" => ("The fret diagram above the staff (the default)", "Put the fret diagram BELOW the staff", true),
            _ when dynamic => ("Put the dynamic ABOVE the staff", "The dynamic below the staff (the default)", false),
            _ when hairpin => ("Put the hairpin ABOVE the staff", "Put the hairpin BELOW the staff", false),
            _ => ("Force this articulation ABOVE the note", "Force this articulation BELOW the note", false),
        };

        CompletionItem Item(string word, string sort) => new()
        {
            Label = p + word,
            Kind = CompletionItemKind.EnumMember,
            Detail = word == "up" ? words.Up : word == "down" ? words.Down
                // `@p.subito` (2026-10-13, grammar feedback B9).
                : "Subito: an italic \"sub.\" before the dynamic",
            SortText = sort,
            FilterText = p + word,
            TextEdit = range == null ? null : new TextEdit { Range = range, NewText = p + word },
        };

        return new CompletionList
        {
            IsIncomplete = false,
            // '!' sorts before every digit, so when these are merged with the
            // annotation names (groups "0".."8") the placement stays on top —
            // it is the more specific continuation of what was just typed.
            Items = words.DownFirst
                ? new[] { Item("down", "!0down"), Item("up", "!1up") }
                : dynamic
                    ? new[] { Item("up", "!0up"), Item("down", "!1down"), Item("subito", "!2subito") }
                    : new[] { Item("up", "!0up"), Item("down", "!1down") },
        };
    }

    /// <summary>
    /// Words a user is likely to TYPE that do not appear in the annotation's own
    /// name. Everything else is derived from the name itself (see
    /// <see cref="WithSearchTerms"/>) — this table is only for the cases where no
    /// slicing of the name can produce the word.
    /// </summary>
    private static readonly Dictionary<string, string> ExtraSearchTerms = new(StringComparer.Ordinal)
    {
        // The pedals are named after the EVENT (LilyPond's names); a user reaches
        // for the printed marking or the instrument's word for it.
        ["sustain"] = "pedal ped",
        ["sostenuto"] = "pedal sost",
        ["unaCorda"] = "pedal soft",
        ["treCorde"] = "pedal soft release",
        ["phrasingSlur"] = "phrase curve",
        // All-lowercase names cannot be split into words, so the part a user is
        // most likely to type has to be listed.
        ["shortFermata"] = "fermata short",
        ["longFermata"] = "fermata long",
        ["reverseTurn"] = "turn inverted",
        ["pralltriller"] = "trill prall",
        ["staccatissimo"] = "staccato wedge",
        ["upBow"] = "bow up",
        ["downBow"] = "bow down",
        ["flageolet"] = "harmonic circle",
        ["harmonic"] = "flageolet circle",
        ["notehead"] = "head shape",
        ["figuredBass"] = "figured bass continuo",
        ["snapPizz"] = "bartok pizzicato",
        // The words a user reaches for that the name does not hold.
        ["hammerOn"] = "legato",
        ["pullOff"] = "legato",
        ["dead"] = "muted",
        ["laissezVibrer"] = "tie",
        ["repeatTie"] = "tie",
        ["glissando"] = "slide",
        ["mark"] = "rehearsal",
        ["text"] = "dolce expressive",
        ["todo"] = "check fixme review",
        // The ottava lines by their labels; the Italian words find them.
        ["8va"] = "ottava octave",
        ["8vb"] = "ottava bassa octave",
        ["15ma"] = "quindicesima octave",
        ["15mb"] = "quindicesima bassa octave",
    };

    /// <summary>
    /// Incremental search over the annotation list: an item survives if the typed
    /// text appears ANYWHERE in its name or search terms, so "ill" finds
    /// trillSpan and "corda" finds unaCorda.
    /// </summary>
    /// <remarks>
    /// The editor cannot do this. Its suggest widget matches at word starts, and
    /// there is no "match anywhere" switch, so a mid-word query would drop the
    /// item however the server labelled it. Hence the server filters, and each
    /// surviving item carries FilterText = the query itself so the client's own
    /// matcher keeps everything returned; the list is marked incomplete so the
    /// editor asks again on the next keystroke instead of re-filtering a cached
    /// list. SortText still decides the order.
    ///
    /// The cost is the widget's matched-character highlight: with FilterText set
    /// to the query it underlines the label's first characters rather than the
    /// part that actually matched.
    /// </remarks>
    internal static CompletionList MatchAnywhere(CompletionList list, string query)
    {
        // Incomplete even with nothing typed yet: otherwise the editor caches this
        // list and filters it ITSELF as the next characters arrive, which is
        // exactly the word-start matching being replaced here — '@' then "ill"
        // would silently drop everything.
        if (string.IsNullOrEmpty(query))
            return new CompletionList { IsIncomplete = true, Items = list.Items };

        var kept = new List<CompletionItem>();
        foreach (var item in list.Items)
        {
            var haystack = string.IsNullOrEmpty(item.FilterText) ? item.Label : item.FilterText;
            if (haystack.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                item.FilterText = query;
                kept.Add(item);
            }
        }

        return new CompletionList { IsIncomplete = true, Items = [.. kept] };
    }

    /// <summary>
    /// Widens what <see cref="MatchAnywhere"/> searches: the label plus the words
    /// from <see cref="ExtraSearchTerms"/>. Nothing is derived from the label
    /// itself — a substring search already reaches every part of it ("ill" finds
    /// trillSpan), so only words that are NOT in the name need listing.
    /// Applied to the whole list rather than to chosen items: no annotation is a
    /// special case.
    /// </summary>
    private static CompletionList WithSearchTerms(CompletionList list)
    {
        foreach (var item in list.Items)
        {
            if (ExtraSearchTerms.TryGetValue(item.Label, out var extra))
                item.FilterText = item.Label + " " + extra;
        }
        return list;
    }

    /// <summary>
    /// Right after <c>@</c>, before a name is typed: a <c>!</c> row that writes the span end's
    /// <c>!</c> and opens its names (owner's request 2026-10-28: the <c>!</c> was not in the list).
    /// Kept out of <see cref="GetArticulationCompletions"/>, whose every row is a whole annotation.
    /// </summary>
    /// <remarks>With <paramref name="open"/> — the spans open before the caret, innermost first
    /// (<see cref="OpenSpansBefore"/>) — each one's end is a row of its own BEFORE everything
    /// else, the innermost first and selected: inside <c>@palmMute …</c> an <c>@</c> offers
    /// <c>!palmMute</c> at the top (owner's request 2026-11-13, grammar evaluation 3).</remarks>
    internal static CompletionList WithSpanEndOpener(CompletionList list, string partial, IReadOnlyList<string>? open = null)
        => partial.Length > 0 ? list : new CompletionList
        {
            IsIncomplete = list.IsIncomplete,
            Items =
            [
                .. (open ?? []).Select((name, rank) => new CompletionItem
                {
                    // A space sorts before the '!' row and every name.
                    Label = "!" + name, Kind = CompletionItemKind.Value, InsertText = "!" + name,
                    SortText = $" {rank:00}", FilterText = "!" + name,
                    Detail = $"Ends the @{name} open here",
                    Preselect = rank == 0 ? true : null,
                }),
                .. list.Items,
                new CompletionItem
                {
                    Label = "!", Kind = CompletionItemKind.Operator, InsertText = "!", SortText = "!",
                    Detail = "End a span: @!rit, @!ottava, @!sustain, @!phrasingSlur, @!cresc … (the open one first)",
                    Command = new Command { Title = "Suggest span ends", CommandIdentifier = "editor.action.triggerSuggest" },
                },
            ],
        };

    /// <summary>
    /// Right after the <c>@</c> of a note that carries a <c>@bend(…)</c>, or of the note after a
    /// bent one, <c>release</c> is the first row and selected (owner's request 2026-11-13,
    /// grammar evaluation 3): there it is what the writer most likely types next. Read off the
    /// text — the note's own run of characters, else the one before it (a bar line between them
    /// stepped over).
    /// </summary>
    internal static CompletionList WithReleaseFirst(string text, int offset, CompletionList list)
    {
        if (!BendBefore(text, offset) || list.Items.FirstOrDefault(i => i.Label == LilySharp.Core.Semantics.BendReleases.Name) is not { } release)
            return list;
        release.SortText = " ";          // before the open spans' ends (" 00") and the '!' row
        release.Preselect = true;
        foreach (var item in list.Items)
            if (!ReferenceEquals(item, release) && item.Preselect == true)
                item.Preselect = null;
        return list;
    }

    /// <summary>Whether the caret stands right after the <c>@</c> of a bent note with no
    /// <c>@release</c> yet, or of the note after a bent one.</summary>
    internal static bool BendBefore(string text, int offset)
    {
        int at = Math.Min(offset, text.Length) - 1;
        if (at < 0 || text[at] != '@')
            return false;
        int start = at;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
            start--;
        string own = text[start..at];
        if (own.Contains("@bend(", StringComparison.Ordinal))
            return !own.Contains("@release", StringComparison.Ordinal);
        int end = start;
        while (end > 0 && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] == '|'))
            end--;
        int previous = end;
        while (previous > 0 && !char.IsWhiteSpace(text[previous - 1]))
            previous--;
        return text[previous..end].Contains("@bend(", StringComparison.Ordinal);
    }

    /// <summary>After <c>check</c>: the checks there are (Semantics.CheckPragma.Rules).</summary>
    internal static CompletionList GetCheckRuleCompletions() => new()
    {
        Items = [.. LilySharp.Core.Semantics.CheckPragma.Rules.Select(r => new CompletionItem
        {
            Label = r.Key, Kind = CompletionItemKind.Value, Detail = r.Value,
            InsertText = r.Key + " ", Command = new Command { Title = "Suggest parts", CommandIdentifier = "editor.action.triggerSuggest" },
        })],
    };

    /// <summary>After <c>check voiceLeading</c> and any parts: the declared parts not named on the
    /// line yet, in the file's order — the voices go highest first.</summary>
    internal static CompletionList GetCheckPartCompletions(string text, int offset)
    {
        int end = Math.Min(offset, text.Length);
        int lineStart = text.LastIndexOf('\n', Math.Max(0, end - 1)) + 1;
        string line = text[lineStart..end];
        var words = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Skip(2).ToList();
        if (line.Length > 0 && !char.IsWhiteSpace(line[^1]) && words.Count > 0)
            words.RemoveAt(words.Count - 1);   // the name being typed stays offered
        var named = words.ToHashSet(StringComparer.Ordinal);
        var parts = GetDeclaredNameCompletions(text, "part", "Part");
        return new CompletionList { Items = [.. parts.Items.Where(i => !named.Contains(i.Label))] };
    }

    /// <summary>
    /// After <c>@!</c>: the names a span end takes — every annotation name
    /// <see cref="LilySharp.Core.Svg.Model.MusicMarkItem.ParseSpanEndName"/> reads, so the list
    /// cannot offer what the compiler refuses (owner's report 2026-10-28: nothing completed
    /// there). The span still open before the caret in its block comes first, selected.
    /// </summary>
    internal static CompletionList GetSpanEndCompletions(string text, int offset)
    {
        // Every span open here comes first, the innermost before the ones around it
        // (owner's request 2026-11-13: a palm mute inside a barre is closed first).
        var open = OpenSpansBefore(text, offset);
        var items = new List<CompletionItem>();
        foreach (var item in GetArticulationCompletions().Items)
        {
            if (!LilySharp.Core.Svg.Model.MusicMarkItem.IsSpanEndName(item.Label))
                continue;
            int depth = open.IndexOf(item.Label);
            items.Add(new CompletionItem
            {
                Label = item.Label,
                Kind = item.Kind,
                Detail = depth >= 0 ? $"Ends the @{item.Label} open here" : $"Ends @{item.Label}",
                FilterText = item.FilterText,
                SortText = (depth >= 0 ? $"0{depth:00}" : "1") + item.Label.ToLowerInvariant(),
                Preselect = depth == 0 ? true : null,
            });
        }
        return new CompletionList { Items = [.. items] };
    }

    /// <summary>The name of the span start nearest before <paramref name="offset"/> in its block
    /// (back to the unmatched '{') that no later <c>@!</c> of its family closed, or null. A
    /// hairpin is left out: the next dynamic ends it as well as an <c>@!</c>.</summary>
    internal static string? OpenSpanBefore(string text, int offset)
        => OpenSpansBefore(text, offset).FirstOrDefault();

    /// <summary>Every span open before <paramref name="offset"/> in its block, by the name it was
    /// opened with, the one opened last first (<see cref="OpenSpanBefore"/>'s reading). The palm
    /// mute, the let ring and the barre are each a line of their own beside the text spanner.</summary>
    internal static List<string> OpenSpansBefore(string text, int offset)
    {
        int start = Math.Min(offset, text.Length);
        for (int depth = 0; start > 0; start--)
        {
            char c = text[start - 1];
            if (c == '}') depth++;
            else if (c == '{' && depth-- == 0) break;
        }
        // Keyed by the family's stop; the trill spanner, not a mark, by its own name.
        var open = new Dictionary<string, (string Name, int At)>(StringComparer.Ordinal);
        foreach (System.Text.RegularExpressions.Match m in
                 VocabularyMarkNameRegex().Matches(text[start..Math.Min(offset, text.Length)]))
        {
            if (start + m.Index + m.Length >= offset)
                continue;                                  // the name being typed at the caret
            string name = m.Groups[2].Value;
            string? end = name == LilySharp.Core.Svg.Model.MusicMarkItem.TrillSpanName ? name
                : LilySharp.Core.Svg.Model.MusicMarkItem.ParseSpanEndName(name)?.ToString();
            if (end is null || end == nameof(LilySharp.Core.Svg.Model.MusicMarkType.HairpinStop))
                continue;
            if (end == nameof(LilySharp.Core.Svg.Model.MusicMarkType.TextSpanStop))
                end += LilySharp.Core.Svg.Model.MusicMarkItem.TextSpanFamilyOf(name);
            if (m.Groups[1].Value == "!") open.Remove(end);
            else open[end] = (name, m.Index);
        }
        return [.. open.Values.OrderByDescending(v => v.At).Select(v => v.Name)];
    }

    [GeneratedRegex(@"@(!?)([A-Za-z0-9]+)")]
    private static partial Regex VocabularyMarkNameRegex();

    internal static CompletionList GetArticulationCompletions(bool afterChord = false)
    {
        // Bare '@chord' on a chord auto-derives the symbol from its notes — no '(…)'.
        var chordItem = afterChord
            ? new CompletionItem
            {
                Label = "chord", Kind = CompletionItemKind.Value,
                Detail = "Auto chord name — derived from the chord's notes",
                InsertText = "chord", SortText = "8chord",
            }
            : new CompletionItem
            {
                Label = "chord", Kind = CompletionItemKind.Value,
                Detail = "Chord name — offers the current key's diatonic chords",
                InsertText = "chord($0)", InsertTextFormat = InsertTextFormat.Snippet,
                SortText = "8chord",
                Command = new Command
                {
                    Title = "Suggest chords",
                    CommandIdentifier = "editor.action.triggerSuggest",
                },
            };

        return InAlphabeticalOrder(WithSearchTerms(new CompletionList
        {
            Items =
            [
                // Articulations
                new CompletionItem { Label = "staccato", Kind = CompletionItemKind.Value, Detail = "Staccato articulation", SortText = "0staccato" },
                new CompletionItem { Label = "accent", Kind = CompletionItemKind.Value, Detail = "Accent", SortText = "0accent" },
                new CompletionItem { Label = "tenuto", Kind = CompletionItemKind.Value, Detail = "Tenuto", SortText = "0tenuto" },
                new CompletionItem { Label = "marcato", Kind = CompletionItemKind.Value, Detail = "Marcato", SortText = "0marcato" },
                new CompletionItem { Label = "fermata", Kind = CompletionItemKind.Value, Detail = "Fermata", SortText = "0fermata" },
                new CompletionItem { Label = "portato", Kind = CompletionItemKind.Value, Detail = "Portato (tenuto + staccato)", SortText = "0portato" },
                new CompletionItem { Label = "staccatissimo", Kind = CompletionItemKind.Value, Detail = "Staccatissimo (wedge)", SortText = "0staccatissimo" },
                new CompletionItem { Label = "upBow", Kind = CompletionItemKind.Value, Detail = "Up-bow (V, above)", SortText = "0upBow" },
                new CompletionItem { Label = "downBow", Kind = CompletionItemKind.Value, Detail = "Down-bow (frog, above)", SortText = "0downBow" },
                new CompletionItem { Label = "harmonic", Kind = CompletionItemKind.Value, Detail = "Harmonic circle ○ (a.k.a. @flageolet); on a chord member the open diamond ◇ of an artificial harmonic — <c' f'@harmonic>; @harmonic(12) a natural harmonic at a fret, on the open string's note", SortText = "0harmonic" },
                new CompletionItem { Label = "flageolet", Kind = CompletionItemKind.Value, Detail = "Harmonic circle ○ (a.k.a. @harmonic)", SortText = "0flageolet" },
                new CompletionItem { Label = "shortFermata", Kind = CompletionItemKind.Value, Detail = "Short fermata (angular)", SortText = "0shortFermata" },
                new CompletionItem { Label = "longFermata", Kind = CompletionItemKind.Value, Detail = "Long fermata (square)", SortText = "0longFermata" },
                new CompletionItem { Label = "breath", Kind = CompletionItemKind.Value, Detail = "Breath mark after the note", SortText = "0breath" },
            new CompletionItem { Label = "sing", Kind = CompletionItemKind.Value, Detail = "How the voice sings from this note on, by its engine's own settings — @sing(breathiness 6), @sing(breathiness default), @sing(breathiness to 9)", SortText = "0sing", InsertTextFormat = InsertTextFormat.Snippet, InsertText = "sing($0)", Command = new Command { Title = "List the settings", CommandIdentifier = "editor.action.triggerSuggest" } },
            new CompletionItem { Label = "vibrato", Kind = CompletionItemKind.Value, Detail = "On a guitar, bass or ukulele: the wavy line over the note. On a sung part: the voice's vibrato (a trial: a DiffSinger voice sings it; not drawn) — @vibrato(cents, swings a second)", SortText = "0vibrato" },
                new CompletionItem { Label = "caesura", Kind = CompletionItemKind.Value, Detail = "Caesura (railroad tracks) after the note", SortText = "0caesura" },
                new CompletionItem { Label = "stopped", Kind = CompletionItemKind.Value, Detail = "Stopped note + (brass hand-stop / left-hand pizz.)", SortText = "0stopped" },
                new CompletionItem { Label = "thumb", Kind = CompletionItemKind.Value, Detail = "Thumb position (cello)", SortText = "0thumb" },
                new CompletionItem { Label = "heel", Kind = CompletionItemKind.Value, Detail = "Organ pedal: heel", SortText = "0heel" },
                new CompletionItem { Label = "toe", Kind = CompletionItemKind.Value, Detail = "Organ pedal: toe", SortText = "0toe" },
                new CompletionItem { Label = "scoop", Kind = CompletionItemKind.Value, Detail = "Scoop (jazz articulation into the note)", SortText = "0scoop" },
                new CompletionItem { Label = "plop", Kind = CompletionItemKind.Value, Detail = "Plop (jazz articulation into the note)", SortText = "0plop" },
                new CompletionItem { Label = "fall", Kind = CompletionItemKind.Value, Detail = "Fall (jazz articulation off the note)", SortText = "0fall" },
                new CompletionItem { Label = "doit", Kind = CompletionItemKind.Value, Detail = "Doit (jazz articulation off the note)", SortText = "0doit" },

                // The playing-technique words (Semantics.PlayingTechniques, owner's decision 2026-12-01): each prints its word
                // above and holds until another of its line or the word that ends it; an expression map plays them.
                new CompletionItem { Label = "pizz", Kind = CompletionItemKind.Value, Detail = "pizz. — plucked from here, until @arco", SortText = "0pizz" },
                new CompletionItem { Label = "arco", Kind = CompletionItemKind.Value, Detail = "arco — bowed again (ends pizz., col legno, sul pont., sul tasto, flautando)", SortText = "0arco" },
                new CompletionItem { Label = "colLegno", Kind = CompletionItemKind.Value, Detail = "col legno — with the wood of the bow, until @arco", SortText = "0colLegno" },
                new CompletionItem { Label = "sulPont", Kind = CompletionItemKind.Value, Detail = "sul pont. — near the bridge, until @ordinario or @arco", SortText = "0sulPont" },
                new CompletionItem { Label = "sulTasto", Kind = CompletionItemKind.Value, Detail = "sul tasto — over the fingerboard, until @ordinario or @arco", SortText = "0sulTasto" },
                new CompletionItem { Label = "flautando", Kind = CompletionItemKind.Value, Detail = "flautando — light and airy, until @ordinario or @arco", SortText = "0flautando" },
                new CompletionItem { Label = "conSord", Kind = CompletionItemKind.Value, Detail = "con sord. — muted from here, until @senzaSord", SortText = "0conSord" },
                new CompletionItem { Label = "senzaSord", Kind = CompletionItemKind.Value, Detail = "senza sord. — the mute off", SortText = "0senzaSord" },
                new CompletionItem { Label = "flz", Kind = CompletionItemKind.Value, Detail = "flz. — flutter-tongued, until @ordinario", SortText = "0flz" },
                new CompletionItem { Label = "ordinario", Kind = CompletionItemKind.Value, Detail = "ord. — back to the ordinary playing (ends sul pont., sul tasto, flautando, col legno, pizz., flz.)", SortText = "0ordinario" },
                new CompletionItem { Label = "tech", Kind = CompletionItemKind.Value, Detail = "A technique your library names and Lily# does not — @tech(\"Leg Agile\"), held until another @tech or @!tech; an expression map plays it, nothing is printed", SortText = "0tech", InsertTextFormat = InsertTextFormat.Snippet, InsertText = "tech(\"$1\")" },

                // Fretted-instrument techniques.
                new CompletionItem { Label = "hammerOn", Kind = CompletionItemKind.Value, Detail = "Hammer-on (H)", SortText = "0hammerOn" },
                new CompletionItem { Label = "pullOff", Kind = CompletionItemKind.Value, Detail = "Pull-off (P)", SortText = "0pullOff" },
                new CompletionItem { Label = "tap", Kind = CompletionItemKind.Value, Detail = "Tapped note", SortText = "0tap" },
                new CompletionItem { Label = "snapPizz", Kind = CompletionItemKind.Value, Detail = "Snap (Bartók) pizzicato", SortText = "0snapPizz" },
                new CompletionItem { Label = "slide", Kind = CompletionItemKind.Value, Detail = "Slide to the next note", SortText = "0slide" },
                new CompletionItem { Label = "dead", Kind = CompletionItemKind.Value, Detail = "Dead (muted) note — × notehead", SortText = "0dead" },

                // Free expressive text
                new CompletionItem
                {
                    Label = "text", Kind = CompletionItemKind.Value,
                    Detail = "Free expressive text below the note (\"dolce\", \"pizz.\", …); .up for above",
                    InsertText = "text(\"$0\")", InsertTextFormat = InsertTextFormat.Snippet,
                    SortText = "0text",
                },

                // A mark left to check: no ink, no sound, a warning and a red head in the preview.
                // Completes into its quotes like @text — the memo is what one writes next
                // (owner's request 2026-10-10: the bare `todo` left the caret after the word, and
                // the memo's parens and quotes had to be typed by hand). An empty memo compiles
                // (`@todo("")` is a mark with nothing to say), so a Tab straight out is harmless.
                new CompletionItem
                {
                    Label = "todo", Kind = CompletionItemKind.Value,
                    Detail = "Left to check — a warning and a red head in the preview; the memo in the quotes says why",
                    InsertText = "todo(\"$0\")", InsertTextFormat = InsertTextFormat.Snippet,
                    SortText = "0todo",
                },

                // A chord still undecided (OrAnnotation): on a chords-row symbol, the chords it may
                // be instead — Ctrl+Shift+Up / Down tries them (Orecchiante request 17, 2026-11-17).
                new CompletionItem
                {
                    Label = "or", Kind = CompletionItemKind.Value,
                    Detail = "On a chord symbol: the chords it may be instead, F@or(Bm Dm) — Ctrl+Shift+Up / Down tries them; nothing prints",
                    InsertText = "or($0)", InsertTextFormat = InsertTextFormat.Snippet,
                    SortText = "1or",
                },

                // Ornaments
                new CompletionItem { Label = "trill", Kind = CompletionItemKind.Value, Detail = "Trill ornament; @trill(sharp) / (flat) / (natural) draws the accidental over it", SortText = "1trill" },
                new CompletionItem { Label = "mordent", Kind = CompletionItemKind.Value, Detail = "Mordent ornament", SortText = "1mordent" },
                new CompletionItem { Label = "prall", Kind = CompletionItemKind.Value, Detail = "Inverted mordent (pralltriller)", SortText = "1prall" },
                new CompletionItem { Label = "turn", Kind = CompletionItemKind.Value, Detail = "Turn ornament", SortText = "1turn" },
                new CompletionItem { Label = "reverseTurn", Kind = CompletionItemKind.Value, Detail = "Reverse (inverted) turn", SortText = "1reverseTurn" },
                new CompletionItem { Label = "pralltriller", Kind = CompletionItemKind.Value, Detail = "Prall-triller (trill with prall)", SortText = "1pralltriller" },

                // Dynamics (@ prefix style)
                new CompletionItem { Label = "p", Kind = CompletionItemKind.Value, Detail = "Piano (soft)", SortText = "2p" },
                new CompletionItem { Label = "f", Kind = CompletionItemKind.Value, Detail = "Forte (loud)", SortText = "2f" },
                new CompletionItem { Label = "pp", Kind = CompletionItemKind.Value, Detail = "Pianissimo", SortText = "2pp" },
                new CompletionItem { Label = "ff", Kind = CompletionItemKind.Value, Detail = "Fortissimo", SortText = "2ff" },
                new CompletionItem { Label = "mp", Kind = CompletionItemKind.Value, Detail = "Mezzo-piano", SortText = "2mp" },
                new CompletionItem { Label = "mf", Kind = CompletionItemKind.Value, Detail = "Mezzo-forte", SortText = "2mf" },
                new CompletionItem { Label = "ppp", Kind = CompletionItemKind.Value, Detail = "Pianississimo", SortText = "2ppp" },
                new CompletionItem { Label = "pppp", Kind = CompletionItemKind.Value, Detail = "Pianissississimo", SortText = "2pppp" },
                new CompletionItem { Label = "ppppp", Kind = CompletionItemKind.Value, Detail = "Five-p pianissimo", SortText = "2ppppp" },
                new CompletionItem { Label = "fff", Kind = CompletionItemKind.Value, Detail = "Fortississimo", SortText = "2fff" },
                new CompletionItem { Label = "ffff", Kind = CompletionItemKind.Value, Detail = "Fortissississimo", SortText = "2ffff" },
                new CompletionItem { Label = "fffff", Kind = CompletionItemKind.Value, Detail = "Five-f fortissimo", SortText = "2fffff" },
                new CompletionItem { Label = "sfz", Kind = CompletionItemKind.Value, Detail = "Sforzato accent dynamic", SortText = "2sfz" },
                new CompletionItem { Label = "sf", Kind = CompletionItemKind.Value, Detail = "Sforzando accent dynamic", SortText = "2sf" },
                new CompletionItem { Label = "sffz", Kind = CompletionItemKind.Value, Detail = "Heaviest sforzato accent dynamic", SortText = "2sffz" },
                new CompletionItem { Label = "fz", Kind = CompletionItemKind.Value, Detail = "Forzando accent dynamic", SortText = "2fz" },
                new CompletionItem { Label = "rf", Kind = CompletionItemKind.Value, Detail = "Rinforzando accent dynamic", SortText = "2rf" },
                new CompletionItem { Label = "rfz", Kind = CompletionItemKind.Value, Detail = "Rinforzando accent dynamic (rfz)", SortText = "2rfz" },
                new CompletionItem { Label = "fp", Kind = CompletionItemKind.Value, Detail = "Forte-piano accent dynamic", SortText = "2fp" },
                new CompletionItem { Label = "sfp", Kind = CompletionItemKind.Value, Detail = "Sforzando-piano accent dynamic", SortText = "2sfp" },
                new CompletionItem { Label = "niente", Kind = CompletionItemKind.Value, Detail = "Niente (nothing) - a hairpin's thin end touching it is drawn as a circle", SortText = "2niente" },
                new CompletionItem { Label = "cresc", Kind = CompletionItemKind.Value, Detail = "Crescendo hairpin", SortText = "2cresc" },
                new CompletionItem { Label = "decresc", Kind = CompletionItemKind.Value, Detail = "Decrescendo hairpin", SortText = "2decresc" },
                new CompletionItem { Label = "dim", Kind = CompletionItemKind.Value, Detail = "Diminuendo", SortText = "2dim" },

                // Navigation signs (segno / coda / fine / D.S. / D.C. / to coda) are
                // NOT offered here: they are standalone BARE landmarks, not note
                // modifiers ('@'), so they come from RepeatSignItems and the form completions.
                // Rehearsal mark: @mark("A") drops a boxed label. Shown as a bare
                // "mark" (like @text), but completes straight into the quotes so the
                // caret lands where the label is typed.
                new CompletionItem { Label = "mark", Kind = CompletionItemKind.Value, InsertText = "mark(\"$0\")", InsertTextFormat = InsertTextFormat.Snippet, Detail = "Rehearsal mark (boxed label)", SortText = "3mark" },

                // Spanners and brackets
                // The text spanner: three sugar words plus the general spelling. A spanner
                // nobody ends draws NOTHING (LYS4018, LilyPond's own answer), so the
                // terminator is named in every Detail rather than left to be discovered.
                new CompletionItem { Label = "rit", Kind = CompletionItemKind.Value, Detail = "Ritardando text spanner (ends at @!rit)", SortText = "4rit" },
                new CompletionItem { Label = "accel", Kind = CompletionItemKind.Value, Detail = "Accelerando text spanner (ends at @!accel)", SortText = "4accel" },
                new CompletionItem { Label = "rall", Kind = CompletionItemKind.Value, Detail = "Rallentando text spanner (ends at @!rall)", SortText = "4rall" },
                new CompletionItem { Label = "textSpan", Kind = CompletionItemKind.Value, InsertText = "textSpan(\"$0\")", InsertTextFormat = InsertTextFormat.Snippet, Detail = "Text spanner with your own word (ends at @!textSpan)", SortText = "4textSpan" },
                // The guitar lines (owner-approved 2026-11-13, grammar evaluation 3): each a
                // line of its own, closed by its own name; the barre takes its fret.
                new CompletionItem { Label = "palmMute", Kind = CompletionItemKind.Value, Detail = "Palm mute: P.M. and a dashed line with a hook, to the note carrying @!palmMute", SortText = "4palmMute" },
                new CompletionItem { Label = "letRing", Kind = CompletionItemKind.Value, Detail = "Let ring: the notes sound on, to the note carrying @!letRing", SortText = "4letRing" },
                ArgumentStub("barre", "Barre at a fret — @barre(7) prints CVII, @barre(7 half) a half barre; a line to @!barre, or the label alone", "4barre"),
                // The ottava lines, by the label they print — the one spelling since 2026-10-28
                // (`8va` lexes as ONE identifier, Lexer.GluedOttavaSuffixLength).
                new CompletionItem { Label = "8va", Kind = CompletionItemKind.Value, Detail = "Ottava: an octave higher - ends at @!8va", SortText = "4ottava.8va" },
                new CompletionItem { Label = "8vb", Kind = CompletionItemKind.Value, Detail = "Ottava bassa: an octave lower - ends at @!8vb", SortText = "4ottava.8vb" },
                new CompletionItem { Label = "15ma", Kind = CompletionItemKind.Value, Detail = "Quindicesima: two octaves higher - ends at @!15ma", SortText = "4ottava.15ma" },
                new CompletionItem { Label = "15mb", Kind = CompletionItemKind.Value, Detail = "Quindicesima bassa: two octaves lower - ends at @!15mb", SortText = "4ottava.15mb" },
                // Opened and closed by one name, like every other span (owner's decision
                // 2026-10-28; until then LilyPond's '@startTrillSpan' / '@stopTrillSpan').
                new CompletionItem { Label = "trillSpan", Kind = CompletionItemKind.Value, Detail = "Trill spanner (tr + wavy line) - ends at @!trillSpan", SortText = "4trillSpan" },
                ArgumentStub("feather", "Feathered beam — offers right (accel.), left (rit.)", "4feather"),

                // Pedal markings
                // LilyPond's own names (ly/spanners-init.ly). One word each: the
                // pedal event carries only START/STOP, so there is no argument.
                // Each pedal is ONE span, closed by '@!' — the Detail names the end so a
                // reader meets it here rather than in LYS4018.
                new CompletionItem { Label = "sustain", Kind = CompletionItemKind.Value, Detail = "Sustain pedal down (Ped.) - ends at @!sustain", SortText = "5sustain" },
                new CompletionItem { Label = "sostenuto", Kind = CompletionItemKind.Value, Detail = "Sostenuto pedal down (Sost. Ped.) - ends at @!sostenuto", SortText = "5sostenuto" },
                new CompletionItem { Label = "unaCorda", Kind = CompletionItemKind.Value, Detail = "Una corda (soft pedal down) - ends at @!unaCorda", SortText = "5unaCorda" },
                new CompletionItem { Label = "treCorde", Kind = CompletionItemKind.Value, Detail = "Tre corde - the una corda release, same mark as @!unaCorda", SortText = "5treCorde" },

                // The phrasing slur: LilyPond's \( … \), closed by '@!' like every span here.
                new CompletionItem { Label = "phrasingSlur", Kind = CompletionItemKind.Value, Detail = "Phrasing slur - the long curve over a musical sentence, drawn over its slurs; ends at @!phrasingSlur. Dashed or dotted: @phrasingSlur(dashed)", SortText = "6phrasingSlur" },

                // Notation marks
                new CompletionItem { Label = "glissando", Kind = CompletionItemKind.Value, Detail = "Glissando to next note", SortText = "6glissando" },
                new CompletionItem { Label = "arpeggio", Kind = CompletionItemKind.Value, Detail = "Arpeggiate chord", SortText = "6arpeggio" },
                // The non-arpeggiated bracket (AnnotationValues.IsArpeggioBracket; the twin's
                // \nonArpeggiato). The one argument the family takes, so a row rather than
                // a stub — the `ottava(bassa)` shape.
                new CompletionItem { Label = "arpeggio(bracket)", Kind = CompletionItemKind.Value, Detail = "Chord bracket — play the notes together, not arpeggiated (LilyPond \\nonArpeggiato)", SortText = "6arpeggio.bracket" },
                // …the arrowed ones (AnnotationValues.ArpeggioArrow; owner-approved 2026-11-13, grammar evaluation 3)…
                new CompletionItem { Label = "arpeggio(up)", Kind = CompletionItemKind.Value, Detail = "Arpeggio with an arrow head at its top — roll the chord upward (LilyPond \\arpeggioArrowUp)", SortText = "6arpeggio.up" },
                new CompletionItem { Label = "arpeggio(down)", Kind = CompletionItemKind.Value, Detail = "Arpeggio with an arrow head at its bottom — roll the chord downward (LilyPond \\arpeggioArrowDown)", SortText = "6arpeggio.down" },
                // …and the cross-staff one (AnnotationValues.IsArpeggioCross; owner's decision 2026-11-12).
                new CompletionItem { Label = "arpeggio(cross)", Kind = CompletionItemKind.Value, Detail = "Arpeggio across both staves of a grand staff — written on the upper chord, one line down through the chord below", SortText = "6arpeggio.cross" },
                new CompletionItem { Label = "courtesy", Kind = CompletionItemKind.Value, Detail = "Force courtesy accidental", SortText = "6courtesy" },
            new CompletionItem { Label = "parenthesize", Kind = CompletionItemKind.Value, Detail = "Head in parentheses (ghost note)", SortText = "6parenthesize" },
                // A chord member struck and let go (Music.StruckNotes; owner's decision 2026-11-19).
                new CompletionItem { Label = "struck", Kind = CompletionItemKind.Value, Detail = "Chord member struck and let go — the small black head on the chord's stem (<c e g@struck>2); it sounds a quarter at most, in a tremolo at the first stroke only", SortText = "6struck" },
                new CompletionItem { Label = "editorial", Kind = CompletionItemKind.Value, Detail = "Editorial (suggestion) accidental above the note", SortText = "6editorial" },
                new CompletionItem { Label = "cross", Kind = CompletionItemKind.Value, Detail = "Cross-staff note (moves to the other staff of the pair)", SortText = "6cross" },
                new CompletionItem { Label = "laissezVibrer", Kind = CompletionItemKind.Value, Detail = "Laissez vibrer tie (hanging, no destination)", SortText = "6laissezVibrer" },
                new CompletionItem { Label = "repeatTie", Kind = CompletionItemKind.Value, Detail = "Repeat tie (hanging tie into a repeat)", SortText = "6repeatTie" },
                new CompletionItem { Label = "rest", Kind = CompletionItemKind.Value, Detail = "Print this note as a rest at its own pitch (a4@rest)", SortText = "6rest" },
                new CompletionItem { Label = "stemUp", Kind = CompletionItemKind.Value, Detail = "Force the stem up", SortText = "6stemUp" },
                new CompletionItem { Label = "stemDown", Kind = CompletionItemKind.Value, Detail = "Force the stem down", SortText = "6stemDown" },
                new CompletionItem { Label = "shiftOff", Kind = CompletionItemKind.Value, Detail = "Keep this note in its voice group's first column (no horizontal shift)", SortText = "6shiftOff" },

                ArgumentStub("notehead", "Notehead shape — offers x, cross, diamond, triangle, slash, xcircle", "6notehead"),

                ArgumentStub("finger", "Left-hand fingering — offers 0-5", "6finger"),
                ArgumentStub("pluck", "Right-hand (plucking) finger — offers p, i, m, a", "6pluck"),
                ArgumentStub("bend", "String bend — offers half, full", "6bend"),
                // The bend let back (owner-approved 2026-11-13, grammar evaluation 3).
                new CompletionItem { Label = "release", Kind = CompletionItemKind.Value, Detail = "Bend release — on the bent note (a4@bend(full)@release) up and back within it; on the note after a bent one, the arrow down to it", SortText = "6release" },

                // Guitar chord diagram. Bare, it draws the chord's (or the note's) own fingering;
                // with a shape — one character per string, low to high, x = muted, o = open,
                // digit = fret — that shape. The completion writes the bare word (owner's request
                // 2026-10-31: it used to glue "(x32010)" on), and Ctrl+Shift+Down writes the shape out.
                new CompletionItem { Label = "diagram", Kind = CompletionItemKind.Value, Detail = "Chord diagram: the chord's own fingering; or a shape, @diagram(x32010) (x = muted, o = open, digit = fret)", SortText = "6diagram" },

                // A dashed or dotted slur / tie (owner-approved 2026-11-13, grammar evaluation 3):
                // on the note the curve begins on, c4@slur(dashed)( d e) and c2@tie(dashed)~ c2.
                ArgumentStub(AnnotationValues.SlurLineName, "Dashed or dotted slur — on the note the slur begins on: c4@slur(dashed)( d e)", "6slur"),
                ArgumentStub(AnnotationValues.TieLineName, "Dashed or dotted tie — on the note the tie begins on: c2@tie(dashed)~ c2", "6tie"),

                // Figured bass — parenthesised, figures space-separated: @figuredBass(6 4).
                ArgumentStub("figuredBass", "Figured bass — offers 6, 6 4, 7, 6 5, 4 3, … (space-separated)", "7fig"),

                // Chord name — on a note the '(…)' form (offers the key's diatonic
                // chords); on a chord the bare auto-derive form. Built above.
                chordItem
            ]
        }));
    }

    /// <summary>The annotation names in plain alphabetical order, whatever the families the rows
    /// above are grouped in (owner's decision 2026-10-28: a writer looks for the name, not for
    /// which family it belongs to — "ペダルが何番めだとか、どれが装飾音だとかあまり理解せずに
    /// ほしいものを探す"). VS Code compares the sort texts lower-cased, so `unaCorda` sits by
    /// `turn` and `upBow`.</summary>
    private static CompletionList InAlphabeticalOrder(CompletionList list)
    {
        foreach (var item in list.Items)
            item.SortText = item.Label.ToLowerInvariant();
        return list;
    }

    /// <summary>
    /// An '@' entry whose argument comes from a second list: it inserts
    /// <c>name()</c> with the caret between the parens and asks the editor to
    /// suggest again, so a family's members (six notehead shapes, six
    /// fingerings, …) never crowd the annotation list itself.
    /// </summary>
    private static CompletionItem ArgumentStub(string name, string detail, string sortText) => new()
    {
        Label = name,
        Kind = CompletionItemKind.Value,
        Detail = detail,
        InsertText = $"{name}($0)",
        InsertTextFormat = InsertTextFormat.Snippet,
        SortText = sortText,
        Command = new Command
        {
            Title = $"Suggest {name} arguments",
            CommandIdentifier = "editor.action.triggerSuggest",
        },
    };

    /// <summary>
    /// The argument vocabulary of an <c>@name(…)</c> annotation, or null when the
    /// annotation takes free-form text (<c>@text</c>, <c>@mark</c>, <c>@diagram</c>)
    /// or has its own key-dependent list (<c>@chord</c>, handled separately).
    /// This is the second half of the two-step completion: the '@' list offers the
    /// bare name, and the argument is picked from here.
    /// </summary>
    internal static CompletionList? GetAnnotationArgumentCompletions(string annotation) =>
        // Matched as written: annotation names are case-sensitive (owner's decision 2026-09-27).
        annotation switch
        {
            "notehead" => GetNoteheadCompletions(),
            "finger" => GetFingerCompletions(),
            "pluck" => GetPluckCompletions(),
            "bend" => GetBendCompletions(),
            "feather" => GetFeatherCompletions(),
            "figuredBass" => GetFiguredBassCompletions(),
            "arpeggio" => GetArpeggioCompletions(),
            "barre" => GetBarreCompletions(),
            AnnotationValues.SlurLineName => GetBowLineCompletions("slur"),
            AnnotationValues.TieLineName => GetBowLineCompletions("tie"),
            AnnotationValues.PhrasingSlurName => GetBowLineCompletions("phrasing slur"),
            LilySharp.Core.Music.Harmonics.Name => GetHarmonicCompletions(),
            _ when AnnotationValues.IsOrnamentName(annotation) => GetOrnamentAccidentalCompletions(),
            // @p(editorial) (owner-approved 2026-11-13, grammar evaluation 3): a level's one word.
            _ when LanguageVocabulary.IsDynamicLevel(annotation) && annotation != "niente" => new CompletionList
            {
                Items = [Argument(LilySharp.Core.Syntax.DynamicSyntax.EditorialWord,
                    $"An editor's dynamic: the level in parentheses, ({annotation}) - it sounds as the plain one", 0)],
            },
            _ => null
        };

    /// <summary>Inside <c>@barre(…)</c>: the frets, 1 to 12 in order (a barre above the twelfth
    /// is typed), and <c>half</c>, which follows the fret — <c>@barre(7 half)</c>.</summary>
    internal static CompletionList GetBarreCompletions() => new()
    {
        Items =
        [
            .. Enumerable.Range(1, 12).Select(fret => new CompletionItem
            {
                Label = fret.ToString(System.Globalization.CultureInfo.InvariantCulture), Kind = CompletionItemKind.Value,
                Detail = "Barre at fret " + fret + " — prints " + LilySharp.Core.Svg.Model.MusicMarkItem.BarreText(fret, false),
                SortText = $"{fret:00}",
            }),
            new CompletionItem { Label = "half", Kind = CompletionItemKind.Value, Detail = "Half barre, after the fret — @barre(7 half) prints ½CVII", SortText = "99half" },
        ],
    };

    /// <summary>Inside <c>@slur(…)</c>, <c>@tie(…)</c> and <c>@phrasingSlur(…)</c>: <c>dashed</c>
    /// and <c>dotted</c>
    /// (<c>AnnotationValues.BowLineWords</c>; owner-approved 2026-11-13, grammar evaluation 3).</summary>
    internal static CompletionList GetBowLineCompletions(string what) => new()
    {
        Items = [.. AnnotationValues.BowLineWords.Select((word, rank) => Argument(word,
            word == "solid" ? $"The plain {what}, as with no word — here so the keys that step this word (Ctrl+Shift+Up/Down) can show all three"
            : word == "dashed" ? $"A dashed {what} — an editor's suggestion, or one that holds for some verses only"
                             : $"A dotted {what}", rank))],
    };

    /// <summary>Inside <c>@harmonic(…)</c>: the frets a natural harmonic is most often written
    /// at — 12, 7, 5, 4, 9, 3, in that order (owner-approved 2026-11-13, grammar evaluation 3).
    /// 19, 24 and 16, the same partials further up the string, are typed.</summary>
    internal static CompletionList GetHarmonicCompletions() => new()
    {
        Items =
        [
            .. new[] { 12, 7, 5, 4, 9, 3 }.Select((fret, rank) => new CompletionItem
            {
                Label = fret.ToString(System.Globalization.CultureInfo.InvariantCulture), Kind = CompletionItemKind.Value,
                Detail = "Natural harmonic at fret " + fret + " — sounds " + (LilySharp.Core.Music.Harmonics.NaturalSemitones(fret) switch
                {
                    12 => "an octave",
                    19 => "an octave and a fifth",
                    24 => "two octaves",
                    28 => "two octaves and a major third",
                    _ => "two octaves and a fifth",
                }) + " above the open string written",
                SortText = $"{rank:00}",
            }),
        ],
    };

    /// <summary>One argument item; the list order is the order given.</summary>
    private static CompletionItem Argument(string label, string detail, int rank) => new()
    {
        Label = label,
        Kind = CompletionItemKind.Value,
        Detail = detail,
        SortText = $"{rank}{label}",
    };

    /// <summary>
    /// The notehead shapes, offered inside <c>@notehead(…)</c>. Sorted with the
    /// two percussion/rhythm shapes first, since those are what a user reaches
    /// for most; the rest follow in the order the collector documents them.
    /// </summary>
    internal static CompletionList GetNoteheadCompletions() => new()
    {
        Items =
        [
            Argument("x", "× notehead (dead/muted, percussion)", 0),
            Argument("cross", "Cross notehead", 1),
            Argument("diamond", "Diamond notehead ◇ (harmonic)", 2),
            Argument("triangle", "Triangle notehead", 3),
            Argument("slash", "Slash notehead (rhythm notation)", 4),
            Argument("xcircle", "Circled-× notehead", 5),
        ]
    };

    /// <summary>
    /// Left-hand fingering, inside <c>@finger(…)</c>. Any non-negative number
    /// parses; 0-5 (open string / thumb through little finger) is the range a
    /// score actually uses, so it is what the list offers.
    /// </summary>
    internal static CompletionList GetFingerCompletions() => new()
    {
        Items =
        [
            Argument("0", "Open string (or no finger)", 0),
            Argument("1", "Index finger (piano: thumb)", 1),
            Argument("2", "Middle finger", 2),
            Argument("3", "Ring finger", 3),
            Argument("4", "Little finger", 4),
            Argument("5", "Fifth finger (piano)", 5),
        ]
    };

    /// <summary>
    /// Right-hand (plucking) fingering, inside <c>@pluck(…)</c> — the Spanish
    /// guitar names.
    /// </summary>
    internal static CompletionList GetPluckCompletions() => new()
    {
        Items =
        [
            Argument("p", "Thumb (pulgar)", 0),
            Argument("i", "Index (índice)", 1),
            Argument("m", "Middle (medio)", 2),
            Argument("a", "Ring (anular)", 3),
        ]
    };

    /// <summary>String bend amounts, inside <c>@bend(…)</c>: the two words, then the
    /// semitone count the reader also takes (<c>AnnotationValues.Bend</c>: 1..12) for the
    /// wider bends the words cannot spell.</summary>
    internal static CompletionList GetBendCompletions() => new()
    {
        Items =
        [
            Argument("half", "Bend up a semitone", 0),
            Argument("full", "Bend up a whole tone", 1),
            Argument("3", "Bend up three semitones (any count 1..12 is taken)", 2),
            Argument("4", "Bend up two whole tones", 3),
        ]
    };

    /// <summary>
    /// Figured bass, inside <c>@figuredBass(…)</c>. The figures are space-separated and
    /// stack top to bottom, so the vocabulary is not a fixed set — what is
    /// offered is the continuo shorthand a score actually uses, most frequent
    /// first, plus the two non-numeric atoms (bare accidental, held line).
    /// Alterations are written after their figure: 6 s = 6♯, 4 f = 4♭, 7 n = 7♮.
    /// The last row is the comma form, <c>4, 3</c>: a change of figure over one held note.
    /// </summary>
    internal static CompletionList GetFiguredBassCompletions() => new()
    {
        Items =
        [
            Argument("6", "First inversion (6/3)", 0),
            Argument("6 4", "Second inversion", 1),
            Argument("7", "Seventh chord", 2),
            Argument("6 5", "Seventh, first inversion", 3),
            Argument("4 3", "Seventh, second inversion", 4),
            Argument("4 2", "Seventh, third inversion", 5),
            Argument("5 3", "Root position, written out", 6),
            Argument("9", "Ninth (9-8 suspension)", 7),
            Argument("4", "Fourth (4-3 suspension)", 8),
            Argument("2", "Second", 9),
            Argument("6 s", "6♯ — an alteration follows its figure (s/f/n)", 10),
            Argument("#", "Bare sharp — raises the third above the bass", 11),
            Argument("_", "Held figure — continuation line from the previous bass note", 12),
            // A change of figure over one held note (owner-approved 2026-11-13, grammar
            // evaluation 3): the comma form, shown by the suspension it is most written for.
            Argument("4, 3", "4 then 3 over one held note — a comma divides the note's length into equal parts, one group each", 13),
        ]
    };

    /// <summary>
    /// The words of an arpeggio, inside <c>@arpeggio(…)</c>: the arrows <c>up</c> and
    /// <c>down</c> (owner-approved 2026-11-13, grammar evaluation 3), <c>bracket</c>, and
    /// <c>cross</c> (owner's decision 2026-11-12) — <c>AnnotationValues.ArpeggioArgumentWords</c>,
    /// in its order. <c>cross</c> combines with one of the others, spaced:
    /// <c>@arpeggio(cross bracket)</c>, <c>@arpeggio(cross up)</c>.
    /// </summary>
    internal static CompletionList GetArpeggioCompletions() => new()
    {
        Items = [.. AnnotationValues.ArpeggioArgumentWords.Select((word, rank) => Argument(word, word switch
        {
            "up" => "The wavy line with an arrow head at its top: roll the chord upward",
            "down" => "The wavy line with an arrow head at its bottom: roll the chord downward, from its top note",
            "cross" => "One line on through the chord of the staff below in a grand staff (the lower staff writes nothing)",
            _ => "A bracket instead of the wavy line: the notes are played together, not rolled",
        }, rank))]
    };

    /// <summary>
    /// The accidental of an ornament, inside <c>@trill(…)</c>, <c>@turn(…)</c>,
    /// <c>@mordent(…)</c>, <c>@prall(…)</c> (owner's decision 2026-11-12): the words
    /// <c>AnnotationValues.OrnamentAccidentalWords</c> holds, in its order.
    /// </summary>
    internal static CompletionList GetOrnamentAccidentalCompletions() => new()
    {
        Items = [.. AnnotationValues.OrnamentAccidentalWords.Select((word, rank) =>
            Argument(word, $"A small {word} over the ornament: its auxiliary note is {word}", rank))]
    };

    /// <summary>
    /// Feathered-beam directions, inside <c>@feather(…)</c>. The beam opens
    /// toward the side named, so right = getting faster. One word per direction, no tempo
    /// words (<c>AnnotationValues.Feather</c>).
    /// </summary>
    internal static CompletionList GetFeatherCompletions() => new()
    {
        Items =
        [
            Argument("right", "Opening right — accelerando", 0),
            Argument("left", "Opening left — ritardando", 1),
        ]
    };

    /// <summary>The most strings any tuning has (<c>Tunings.GetStringCount</c>: seven, the
    /// seven-string guitar, since LilyPond's whole tuning table landed 2026-09-13 — it was
    /// six), so the list after <c>\</c> reaches every string a book can name.</summary>
    private static readonly int MaxTabStrings =
        Enum.GetValues<TuningType>().Max(t => LilySharp.Core.Tablature.Tunings.GetStringCount(t));

    /// <summary>
    /// The values valid right after <c>\</c> on a note: the tab string numbers
    /// <c>1</c>…<c>6</c> (<c>c4\3</c>), 1 being the highest string. Nothing else follows a
    /// backslash in Lily# — the lexer reads <c>\</c> + digit as a string number and any
    /// other <c>\name</c> is refused as a LilyPond habit (<c>@p</c>, not <c>\p</c>).
    /// </summary>
    /// <remarks>
    /// ⚠️ Until 2026-09-03 this context offered the LilyPond dynamic names
    /// (<c>ppp</c> … <c>cresc</c>, <c>dim</c>): every one of them typed a diagnostic
    /// (LYS…LilypondBackslashCommand). Owner report: "after <c>\</c> only a digit is valid".
    /// </remarks>
    internal static CompletionList GetStringNumberCompletions() => new()
    {
        Items = Enumerable.Range(1, MaxTabStrings).Select(n => new CompletionItem
        {
            Label = n.ToString(),
            Kind = CompletionItemKind.Value,
            Detail = n == 1 ? "Tab string 1 — the highest (thinnest) string"
                : $"Tab string {n}" + (n == 4 ? " — a 4-string bass's lowest" : n == 6 ? " — a guitar's lowest" : ""),
            SortText = n.ToString(),
        }).ToArray()
    };

    // ========== The rows the 2026-09-10 completion audit added ==========
    // (session 363 audited the popup against GRAMMAR.md, the lexer and the reader tables;
    // session 364 filled the gaps it named. Each list below is compiled in its position by
    // CompletionAuditTests.)

    // Prose per navigation mark. Membership decides nothing — the spellings come from the
    // compiler (LanguageVocabulary.NavigationMarks); one this table has not heard of ships
    // with a generic description.
    private static readonly System.Collections.Generic.Dictionary<string, string> NavigationMarkDetails = new(StringComparer.Ordinal)
    {
        ["segno"] = "Segno (jump target)",
        ["coda"] = "Coda (jump target)",
        ["to coda"] = "Jump to the coda",
        ["fine"] = "End here",
        ["dc"] = "Da Capo — repeat from the top",
        ["ds"] = "Dal Segno — from the segno",
        ["dc al fine"] = "Da Capo al Fine",
        ["dc al coda"] = "Da Capo al Coda",
        ["ds al fine"] = "Dal Segno al Fine",
        ["ds al coda"] = "Dal Segno al Coda",
    };

    /// <summary>The run of barline characters before the caret — what a bar-sign item
    /// replaces (<c>|</c> and <c>:</c> are not word characters, so the editor's own replace
    /// range is empty there and accepting <c>|:</c> after a typed <c>|</c> wrote <c>||:</c>).
    /// Null when the caret follows a word or a space, or when the caller gave no position.</summary>
    private static LilySharp.Lsp.Protocol.Range? BarSignRunBefore(string text, int offset, Position? position)
    {
        if (offset < 0 || position is null)
            return null;
        int start = Math.Min(offset, text.Length);
        while (start > 0 && text[start - 1] is '|' or ':' or '*' or '.' or '!')
            start--;
        if (start >= offset)
            return null;
        var (line, character) = GetLineAndCharacter(text, start);
        return new LilySharp.Lsp.Protocol.Range { Start = new Position(line, character), End = position };
    }

    /// <summary>
    /// The signs a section's music writes at a bar line: the repeat bars, the endings and the
    /// navigation marks — the form popup's rows, after everything else in the music list.
    /// </summary>
    /// <remarks>
    /// From 2026-08-31 (the bars and endings) and 2026-10-04 (the marks) to 2026-11-15 these
    /// were form-only and the music popups offered none. A sign in a section's music is the
    /// score's — every part follows it (docs/inline-repeat-design.md §3.2). A PHRASE still
    /// takes none (LYS1034), which is <see cref="WithRepeatSigns"/>'s test, not this list's.
    /// </remarks>
    internal static IReadOnlyList<CompletionItem> RepeatSignItems(string text = "", int offset = -1, Position? position = null)
    {
        var run = BarSignRunBefore(text, offset, position);
        CompletionItem Bar(string label, string detail, string sort) => new()
        {
            Label = label,
            InsertText = label,
            FilterText = label,
            Kind = CompletionItemKind.Operator,
            Detail = detail,
            SortText = sort,
            TextEdit = run is not null ? new TextEdit { Range = run, NewText = label } : null,
        };
        CompletionItem Ending(string label, string insert, string detail, string sort) => new()
        {
            Label = label,
            InsertText = insert,
            InsertTextFormat = InsertTextFormat.Snippet,
            FilterText = label,
            Kind = CompletionItemKind.Snippet,
            Detail = detail,
            SortText = sort,
        };
        var items = new List<CompletionItem>
        {
            Bar("|:", "Repeat start — every part repeats", "7a"),
            Bar(":|", "Repeat end (:|*3 to play three times)", "7b"),
            Bar(":|*3", "Repeat end played three times", "7c"),
            Bar(":|:", "Repeat end and the next repeat's start, back to back", "7d"),
            Ending("[1. :|", "[1. $0 :|", "1st ending — closed by its :|", "7e"),
            Ending("[2. ]", "[2. $0 ]", "2nd ending (the last ending closes with ])", "7f"),
            Ending("[3. ]", "[3. $0 ]", "3rd ending", "7g"),
        };
        items.AddRange(NavigationMarkItems("8"));
        return items;
    }

    /// <summary>A music list with <see cref="RepeatSignItems"/> after it — unless the caret
    /// stands in a <c>phrase</c>, which holds no sign (LYS1034).</summary>
    internal static CompletionList WithRepeatSigns(CompletionList list, LilySharp.Core.Syntax.SyntaxTree tree,
        string text, int offset, Position? position = null)
    {
        foreach (var phrase in tree.GetRoot().ChildNodes().OfType<LilySharp.Core.Syntax.PhraseDeclarationSyntax>())
            if (phrase.Span.Start < offset && offset <= phrase.Span.Start + phrase.Span.Length)
                return list;
        return new CompletionList
        {
            IsIncomplete = list.IsIncomplete,
            Items = [.. list.Items, .. RepeatSignItems(text, offset, position)],
        };
    }

    /// <summary>The navigation marks as keyword items, in the compiler's order, sorted
    /// under <paramref name="sortPrefix"/> — one list for the form popup and the music
    /// popups (the same bare token in both).</summary>
    private static IEnumerable<CompletionItem> NavigationMarkItems(string sortPrefix)
        => LanguageVocabulary.NavigationMarks.Select((mark, i) => new CompletionItem
        {
            Label = mark,
            InsertText = mark,
            FilterText = mark,
            Kind = CompletionItemKind.Keyword,
            Detail = NavigationMarkDetails.TryGetValue(mark, out var d) ? d : "Navigation mark",
            SortText = $"{sortPrefix}{i:D2}",
        });

    /// <summary>The names declared as <c>KEYWORD name {</c> in the document, in order,
    /// deduplicated — the same scan <see cref="GetDeclaredNameCompletions"/> makes, as
    /// names.</summary>
    internal static IReadOnlyList<string> DeclaredNamesOf(string text, string keyword)
    {
        if (keyword == "part")
            return DeclaredPartNamesOf(text);
        var names = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in DeclaredNameRegex().Matches(text))
            if (m.Groups[1].Value == keyword && seen.Add(m.Groups[2].Value))
                names.Add(m.Groups[2].Value);
        return names;
    }

    /// <summary>The parts the document declares, in order, deduplicated — <c>part NAME { … }</c>,
    /// <c>part NAME "Display" { … }</c> and the bare <c>part NAME</c> alike. The
    /// <c>KEYWORD name {</c> scan saw only the first: a bare <c>part comp</c> was missing from
    /// the <c>sings</c> list and every other part list (the owner's report, 2026-10-25). Read at
    /// the top level only, so a lyric line that starts with the word "part" is not one.</summary>
    internal static IReadOnlyList<string> DeclaredPartNamesOf(string text)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
        var names = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        var code = CodeMask(text, text.Length);
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!code[i]) continue;
            char c = text[i];
            if (c == '{') { depth++; continue; }
            if (c == '}') { if (depth > 0) depth--; continue; }
            if (depth != 0 || c != 'p' || (i > 0 && IsWordChar(text[i - 1]))
                || string.CompareOrdinal(text, i, "part", 0, 4) != 0
                || i + 4 >= text.Length || !char.IsWhiteSpace(text[i + 4]))
                continue;
            int j = i + 4;
            while (j < text.Length && char.IsWhiteSpace(text[j])) j++;
            int start = j;
            while (j < text.Length && IsWordChar(text[j])) j++;
            if (j > start && seen.Add(text[start..j]))
                names.Add(text[start..j]);
            i = j - 1;
        }
        return names;
    }

    /// <summary>The lyrics tracks the document declares, in order, deduplicated — a
    /// <c>lyrics NAME {</c> and a <c>lyrics NAME language L {</c> alike.</summary>
    internal static IReadOnlyList<string> LyricsTrackNamesOf(string text)
    {
        var names = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in LyricsTrackDeclarationRegex().Matches(text))
            if (seen.Add(m.Groups[1].Value))
                names.Add(m.Groups[1].Value);
        return names;
    }

    /// <summary>
    /// The render items, then the document's parts as BARE items — "a bare part name renders
    /// that part to MIDI only: played and not engraved" (GRAMMAR §7; ParseMidiPartRender).
    /// The one score item that starts with no keyword, so no keyword row could reach it.
    /// </summary>
    internal static CompletionList WithMidiOnlyParts(CompletionList renderItems, string text)
    {
        var items = new System.Collections.Generic.List<CompletionItem>(renderItems.Items);
        int i = 0;
        foreach (string part in DeclaredNamesOf(text, "part"))
            items.Add(new CompletionItem
            {
                Label = part,
                Kind = CompletionItemKind.Reference,
                Detail = "MIDI only — this part is played, never engraved (a click or cue track beside the staves)",
                SortText = "9z" + (i++).ToString("D2"),
            });
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// After <c>staff</c> / <c>ossia</c>: the declared parts, then the five clefs that may
    /// stand before one (<c>staff bass melody</c> — ParseStaffRender: "a clef keyword
    /// followed by a part name is an override"). A clef row inserts the word and re-opens
    /// the popup on the parts.
    /// </summary>
    internal static CompletionList GetStaffRefCompletions(string text)
    {
        var items = new System.Collections.Generic.List<CompletionItem>(
            GetDeclaredNameCompletions(text, "part", "Part").Items);
        items.AddRange(ClefBeforePartItems());
        return new CompletionList { Items = items.ToArray() };
    }

    private static IEnumerable<CompletionItem> ClefBeforePartItems()
        => GetClefCompletions(inPartHeader: false).Items.Select(c => new CompletionItem
        {
            Label = c.Label,
            Kind = CompletionItemKind.EnumMember,
            InsertTextFormat = InsertTextFormat.Snippet,
            InsertText = c.Label + " $0",
            Detail = "Clef for this staff, before the part name — " + c.Detail,
            SortText = "5" + c.SortText,
            Command = new Command { Title = "Suggest part name", CommandIdentifier = "editor.action.triggerSuggest" },
        });

    /// <summary>
    /// After <c>staff CLEF</c> / <c>ossia CLEF</c>: the parts — the clef was the override,
    /// so a part NAME is what belongs next — plus the selectors ONLY when
    /// <paramref name="word"/> could have been the part name itself, i.e. this document
    /// declares a part by that name (<c>staff bass</c> beside <c>part bass { … }</c> may
    /// already be complete).
    /// </summary>
    /// <remarks>
    /// ⚠️ The selectors were offered after EVERY clef word until 2026-09-12 (user report:
    /// "only part names belong at `staff treble ▮`"). The reasoning in this comment —
    /// "four of the five clef words are legal part names" — was true of the LANGUAGE and
    /// asked of nothing: whether the word names a part of THIS book is a question the book
    /// answers. With no <c>part treble</c> in it, <c>staff treble as lines 1</c> is not an
    /// ambiguous row, it is a row with no part, and the popup was proposing to finish it.
    /// </remarks>
    internal static CompletionList GetStaffClefRefCompletions(string text, string word = "")
    {
        var parts = GetDeclaredNameCompletions(text, "part", "Part").Items;
        var items = new System.Collections.Generic.List<CompletionItem>(parts);
        if (parts.Any(p => string.Equals(p.Label, word, StringComparison.Ordinal)))
            foreach (var it in StaffSelectorItems("as "))
            {
                it.SortText = "9" + (it.SortText ?? "");
                items.Add(it);
            }
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// After <c>tab</c>: the declared parts, then the tunings that may stand before one
    /// (<c>tab drop-d melody</c> — ParseTabRender; the names are
    /// <see cref="LanguageVocabulary.TuningNames"/>, the part header's <c>tuning</c>
    /// vocabulary). A tuning row inserts the word and re-opens the popup on the parts.
    /// </summary>
    internal static CompletionList GetTabRefCompletions(string text)
    {
        var items = new System.Collections.Generic.List<CompletionItem>(
            GetDeclaredNameCompletions(text, "part", "Part").Items);
        int i = 0;
        foreach (string tuning in LanguageVocabulary.TuningNames)
            items.Add(new CompletionItem
            {
                Label = tuning,
                Kind = CompletionItemKind.EnumMember,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = tuning + " $0",
                Detail = "Tuning for this tab, before the part name (overrides the part's own)",
                SortText = "5" + (i++).ToString("D2"),
                Command = new Command { Title = "Suggest part name", CommandIdentifier = "editor.action.triggerSuggest" },
            });
        return new CompletionList { Items = items.ToArray() };
    }

    /// <summary>
    /// At <c>score NAME |</c>, before the brace: the header's options
    /// (ParseRenderDeclaration — <c>transpose PITCH</c>, <c>pitch MODE</c>) and the body's
    /// braces. Until 2026-09-10 the caret there fell to the
    /// top-level list.
    /// </summary>
    internal static CompletionList GetScoreHeaderCompletions() => new()
    {
        Items =
        [
            new CompletionItem
            {
                Label = "{ }",
                FilterText = "{",
                Kind = CompletionItemKind.Snippet,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "{\n\t$0\n}",
                Detail = "The score body — staff / chords / lyrics rows and staff groups",
                SortText = "0",
                Preselect = true,
                Command = new Command { Title = "Suggest render item", CommandIdentifier = "editor.action.triggerSuggest" },
            },
            new CompletionItem
            {
                Label = "transpose",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "transpose $0",
                Detail = "Move this score, outside the file's and each part's own: a number (`transpose +2`, `transpose -3 flat`) or a target pitch (`transpose bes`)",
                SortText = "2",
                Command = new Command { Title = "Suggest transpose target", CommandIdentifier = "editor.action.triggerSuggest" },
            },
            new CompletionItem
            {
                Label = "pitch",
                Kind = CompletionItemKind.Keyword,
                InsertTextFormat = InsertTextFormat.Snippet,
                InsertText = "pitch $0",
                Detail = $"How THIS score prints transposing parts ({string.Join(" | ", LanguageVocabulary.PagePitchModes)}) — a part sheet or a conductor's score",
                SortText = "3",
                Command = new Command { Title = "Suggest pitch mode", CommandIdentifier = "editor.action.triggerSuggest" },
            },
        ]
    };

    // The targets `transpose` is offered, nearest first and up before down: the interval from c
    // (PitchTransposer — a bare letter is up within the octave, `,` takes it down), one spelling
    // per distance, the one a key change is usually written in. Any other pitch may still be typed.
    private static readonly (string Target, string Interval)[] TransposeTargets =
    [
        ("des", "up a minor second"), ("b,", "down a minor second"),
        ("d", "up a major second"), ("bes,", "down a major second"),
        ("ees", "up a minor third"), ("a,", "down a minor third"),
        ("e", "up a major third"), ("aes,", "down a major third"),
        ("f", "up a perfect fourth"), ("g,", "down a perfect fourth"),
        ("fis", "up an augmented fourth"), ("ges,", "down an augmented fourth"),
        ("g", "up a perfect fifth"), ("f,", "down a perfect fifth"),
        ("aes", "up a minor sixth"), ("e,", "down a minor sixth"),
        ("a", "up a major sixth"), ("ees,", "down a major sixth"),
        ("bes", "up a minor seventh"), ("d,", "down a minor seventh"),
        ("b", "up a major seventh"), ("des,", "down a major seventh"),
        ("c'", "up an octave"), ("c,", "down an octave"),
    ];

    /// <summary>At <c>transpose |</c> — the top level, a part header, a score header: the
    /// numbers first (owner's decision 2026-11-16: +1, −1, +2 … ±11, spelled in the key they land
    /// in), then the targets from c, each with its interval (owner's request 2026-10-26; an empty
    /// list until then, which only kept the position's keywords away).</summary>
    private static readonly CompletionList _transposePitchCompletions = new()
    {
        Items = Enumerable.Range(1, LilySharp.Core.Semantics.FileTranspose.Max)
            .SelectMany(n => new[] { n, -n })
            .Select((n, i) => new CompletionItem
            {
                Label = n > 0 ? "+" + n : n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Kind = CompletionItemKind.Value,
                Detail = $"{(n > 0 ? "up" : "down")} {Math.Abs(n)} semitone{(Math.Abs(n) == 1 ? "" : "s")}, spelled in the key it lands in"
                    + " - write sharp or flat after it to choose between twin keys (F♯ / G♭ …)",
                SortText = "a" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
            })
            .Concat(TransposeTargets.Select((t, i) => new CompletionItem
            {
                Label = t.Target,
                Kind = CompletionItemKind.EnumMember,
                Detail = $"{t.Interval} - c becomes {t.Target}",
                SortText = "b" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture),
            })).ToArray(),
    };

    internal static CompletionList GetTransposePitchCompletions() => _transposePitchCompletions;

    // Prose per marker; the markers themselves come from the compiler.
    private static readonly System.Collections.Generic.Dictionary<string, string> TranspositionDetails = new()
    {
        ["8va"] = "Sounds an octave higher than written - piccolo, glockenspiel",
        ["8vb"] = "Sounds an octave lower than written - guitar, double bass",
        ["15ma"] = "Sounds two octaves higher than written",
        ["15mb"] = "Sounds two octaves lower than written",
    };

    /// <summary><c>beaming |</c> in a part header (owner-approved 2026-11-13, grammar evaluation
    /// 3): its words, read from the compiler (<c>LanguageVocabulary.BeamingModes</c>).</summary>
    internal static CompletionList GetBeamingCompletions() => new()
    {
        Items = LanguageVocabulary.BeamingModes.Select((name, i) => new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.EnumMember,
            Detail = "Vocal beaming: a beam joins only the notes of one syllable (a slur or a tie holds it); every note that starts a syllable keeps its own flag",
            SortText = i.ToString(),
        }).ToArray()
    };

    /// <summary><c>transposition |</c> in a part header (owner's request 2026-10-26): the octave
    /// markers, read from the compiler (<c>LanguageVocabulary.TranspositionMarkers</c>).</summary>
    internal static CompletionList GetTranspositionCompletions() => new()
    {
        Items = LanguageVocabulary.TranspositionMarkers.Select((name, i) => new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.EnumMember,
            Detail = TranspositionDetails.TryGetValue(name, out var d) ? d : null,
            SortText = i.ToString(),
        }).ToArray()
    };

    /// <summary>
    /// Inside a lyrics BODY: the verses (ParseLyricVerse — <c>verse N { … }</c>,
    /// <c>verse N-M { … }</c>, <c>verse N,M { … }</c>, and <c>verse ~N { … }</c> hiding the
    /// stanza number; owner's design 2026-11-01). Syllables are typed, not completed, so this
    /// is the whole list.
    /// </summary>
    internal static CompletionList GetLyricVerseCompletions() => new()
    {
        Items =
        [
            Verse("verse 1 { }", "verse 1 { $0 }", "The words for the 1st time the section is sung (the number prints)", "0"),
            Verse("verse 2 { }", "verse 2 { $0 }", "The words for the 2nd time the section is sung", "1"),
            Verse("verse 1-2 { }", "verse ${1:1-2} { $0 }", "The words for several times through, e.g. verse 1-2 { … } or verse 1,3 { … }", "2"),
            Verse("verse ~1 { }", "verse ~${1:1} { $0 }", "The words for the Nth time with the stanza number hidden", "3"),
        ]
    };

    /// <summary>True when the cursor stands in a word right after an <c>@</c> glued to what is
    /// before it — <c>ゆ@br▮</c>, <c>き@whisper@▮</c>, <c>verse 2@▮</c>: an expression's place.</summary>
    internal static bool IsAfterLyricAt(string text, int offset)
    {
        int i = Math.Min(offset, text.Length);
        while (i > 0 && char.IsAsciiLetter(text[i - 1]))
            i--;
        return i >= 2 && text[i - 1] == '@' && !char.IsWhiteSpace(text[i - 2]);
    }

    /// <summary>
    /// After an <c>@</c> on a syllable or a verse: the expressions of the voice
    /// (<see cref="LilySharp.Core.Music.LyricExpressions"/>; Cantoria's request 4) — the page draws
    /// nothing for them, the singing engine is sent them.
    /// </summary>
    internal static CompletionList GetLyricExpressionCompletions() => new()
    {
        Items = LilySharp.Core.Music.LyricExpressions.Vocabulary.Select((word, i) => new CompletionItem
        {
            Label = word,
            Kind = CompletionItemKind.EnumMember,
            Detail = LilySharp.Core.Music.LyricExpressions.Meaning(word),
            SortText = i.ToString("D2"),
        }).ToArray()
    };

    private static CompletionItem Verse(string label, string insert, string detail, string sort) => new()
    {
        Label = label,
        Kind = CompletionItemKind.Snippet,
        InsertTextFormat = InsertTextFormat.Snippet,
        InsertText = insert,
        Detail = detail,
        SortText = sort,
        FilterText = label,
    };

}
