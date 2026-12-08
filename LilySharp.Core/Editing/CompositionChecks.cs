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

using System.Collections.Generic;
using System.Linq;
using LilySharp.Core.Midi;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// What a new piece's notation leaves flat, said for the AI that wrote it to revise (owner's
/// report 2026-10-26: a "dramatic string quartet" came back as four piano staves of whole notes
/// and scales, every part in the same rhythm). Not errors — a piece may mean any of it — but
/// the commonest ways a composed piece falls short of sounding like music for its players:
/// parts that play a piano for want of an <c>instrument</c>, an ensemble braced as one piano,
/// a part of one note value, and parts that all move together.
/// </summary>
public static partial class CompositionChecks
{
    /// <summary>The findings for <paramref name="source"/>, each one sentence; empty when none.</summary>
    public static IReadOnlyList<string> Of(string source) => [.. Findings(source).Select(f => f.Message)];

    /// <summary>The findings for <paramref name="source"/>, each saying which check made it and where it reads;
    /// <see cref="ReviewNotes"/> holds what is said of each check. Empty when none.</summary>
    public static IReadOnlyList<CompositionFinding> Findings(string source)
    {
        var tree = SyntaxTree.Parse(source);
        if (tree.HasErrors)
            return [];
        var root = tree.GetRoot();
        var findings = new List<CompositionFinding>();
        // Pitches named as the key spells them (owner's request 2026-10-30: B♭ minor told in C♯).
        int fifths = PartRanges.KeyFifths(root);
        var declared = RenderSpecParser.ChooseDeclared(tree, null);

        // A piece has a title of its own (owner's request 2026-10-27).
        if (TitleOf(source) is not { } title)
            findings.Add(new("score.title", "The piece has no title: give it a title of its own that fits its music, a `title \"…\"` line at the top."));
        else if (IsPlaceholderTitle(title))
            findings.Add(new("score.title", $"\"{title}\" is a placeholder, not a title: give the piece a title of its own that fits its music."));

        // An ensemble braced as one piano.
        var braced = new HashSet<string>(System.StringComparer.Ordinal);
        if (declared is { } d)
            foreach (var grand in d.Declaration.DescendantNodes<GrandStaffRenderSyntax>())
            {
                // One node for the three groups; the keyword says which (staffGroup and
                // choirStaff are an ensemble's brackets).
                if (grand.GrandStaffKeyword.Text != "grandStaff")
                    continue;
                var staves = grand.DescendantNodes<StaffRenderSyntax>().Select(s => s.PartToken?.Text).OfType<string>().ToList();
                // A piano's two hands need no instrument; four players braced as one still do.
                if (staves.Count <= 2)
                    braced.UnionWith(staves);
                if (staves.Count > 2)
                    findings.Add(new("score.ensemble-braced", $"The score puts {staves.Count} staves ({string.Join(", ", staves)}) in one grandStaff, the brace of ONE "
                        + "instrument on two staves (a piano): an ensemble is a staffGroup { … }.") { Parts = staves });
            }

        // A part with no instrument plays a piano — fine for a piano's two hands, not for a player of something else.
        // A strokes part (slash heads under a chord row) names no instrument and plays no line: not a part these readings judge.
        var parts = root.DescendantNodes<PartDeclarationSyntax>().Where(p => !p.IsStrokes).GroupBy(p => p.Name.Text).Select(g => g.First()).ToList();
        var asides = AsideParts(source, root);
        if (parts.Count >= 2)
        {
            // A drum part is written with `clef percussion` and plays the kit: it needs no instrument.
            var bare = parts.Where(p => !braced.Contains(p.Name.Text) && !RoleOf(p).Drums && !asides.Contains(p.Name.Text) && !p.Properties.Any(prop =>
                prop.NameToken.Text is "instrument" or "midiInstrument")).Select(p => p.Name.Text).ToList();
            if (bare.Count > 0)
                findings.Add(new("part.no-instrument", $"No instrument for {string.Join(", ", bare)}: a part without `instrument` sounds as a piano "
                    + "(write `instrument violin`, `viola`, `cello`, … in its part declaration).") { Parts = bare });
        }

        // Every player reads only their own staff, so a level written in one part says nothing to the
        // others (owner's trial 2026-10-29: a string quartet's dynamics were all in the first violin,
        // the three below it with an @sf at most). A drum part, and a piano hand whose other hand
        // carries them (a piano's dynamics stand between its staves), need none of their own.
        if (parts.Count >= 2 && DynamicLevelsByPart(root) is var levelled && levelled.Count > 0)
        {
            // …nor does an aside (an ossia, a cue staff), nor a harpsichord, which has no levels to write.
            var silent = parts.Where(p => !levelled.Contains(p.Name.Text) && !RoleOf(p).Drums
                    && !asides.Contains(p.Name.Text) && !PropOf(p, "midiInstrument").Contains("harpsichord")
                    && !(InstrumentOf(p) is "piano-left" or "piano-right" && parts.Any(o => o != p
                        && InstrumentOf(o) is "piano-left" or "piano-right" && levelled.Contains(o.Name.Text))))
                .Select(p => p.Name.Text).ToList();
            if (silent.Count > 0)
                findings.Add(new("dynamics.part-silent", $"No dynamics in {string.Join(", ", silent)}: each player reads only their own staff — write the levels "
                    + "(`@p`, `@mf`, `@f`, …) and the hairpins in every part, where its own music asks for them, not in one part alone.") { Parts = silent });
        }
        // …and no level anywhere: every note at the default, whatever the piece says of itself (owner's
        // review 2026-11-02: a hymn with "a quiet, prayerful cadence" played louder than another piece's @mf).
        if (parts.Count >= 2 && DynamicLevelsByPart(root).Count == 0)
            findings.Add(new("dynamics.none", "No part has a dynamic level: every note plays at one level, between @mf and @f, whatever the music means — write the level each "
                + "part opens at (`@p`, `@mf`, `@f`, …) and shape it with hairpins where the music rises and falls."));
        findings.AddRange(DynamicDrops(root));
        findings.AddRange(PhraseDrops(root));
        findings.AddRange(LevelsSetNotShaped(root));
        var pianoHands = parts.Where(p => InstrumentOf(p) is "piano-left" or "piano-right").Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        findings.AddRange(LateLevels(root, parts.Where(p => (RoleOf(p).Drums || InstrumentOf(p) is "" || InstrumentOf(p).StartsWith("piano", System.StringComparison.Ordinal))
                && !pianoHands.Contains(p.Name.Text))
            .Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal), pianoHands));
        findings.AddRange(CopiedSections(root));
        findings.AddRange(ReplayedSections(root));
        findings.AddRange(CrashesOffThePhrases(root, parts.Where(p => RoleOf(p).Drums).Select(p => p.Name.Text)
            .ToHashSet(System.StringComparer.Ordinal)));
        findings.AddRange(SpelledAgainstTheKey(root, parts, ConcertPitchRegex().IsMatch(source)));

        MidiFile midi;
        try
        {
            midi = new MidiExporter().Export(tree);
        }
        catch
        {
            return findings;
        }

        // A band — a rhythm section's instrument in it — has the whole rhythm section, at one tempo
        // (owner's rules 2026-10-27: "a song with electric guitar and drums" came back with no bass;
        // guitar and bass ask for drums as well; a band does not change tempo in the middle).
        var roles = parts.Select(p => RoleOf(p)).ToList();
        // Drums alone do not make one: strings with drums are an orchestra's (owner's trial
        // 2026-10-29: a boss-battle piece for strings and drums was asked for a bass and a guitar).
        // Nor do a piano and percussion among an ensemble's winds and strings: with no bass and nothing
        // electric, drums and a chord instrument are a band's while the others are a singer or a horn or
        // two (grammar evaluation 4, 2026-11-13: a chamber piece for eight players with piano and
        // percussion was told to keep one tempo and to add an electric bass).
        int others = roles.Count(r => !r.Drums && !r.Bass && !r.Chords);
        bool band = roles.Any(r => r.Electric) || (roles.Any(r => r.Bass) && roles.Any(r => r.Chords))
            || (roles.Any(r => r.Drums) && (roles.Any(r => r.Bass) || (roles.Any(r => r.Chords) && others <= BandOthersWithNoBass)));
        if (band && parts.Count >= 2)
        {
            if (!roles.Any(r => r.Drums))
                findings.Add(new("band.no-drums", "A band piece has drums: add a drum part (`clef percussion`) that plays a groove under the whole song, with fills at the section ends."));
            if (!roles.Any(r => r.Bass))
                findings.Add(new("band.no-bass", "A band piece has an electric bass: add a part with `instrument bass` and `midiInstrument \"electric bass (finger)\"` that locks with the kick drum."));
            if (!roles.Any(r => r.Chords))
                findings.Add(new("band.no-chord-part", "A band piece has a guitar or keyboards for the chords: add one (`instrument guitar` with an electric `midiInstrument`, or keyboards)."));
            // A drummer's levels too, when the band's move (owner's trial 2026-10-30: guitar and bass went
            // from @p to @ff, the drums had no level, the same loudness through a quiet bridge).
            var kits = parts.Where(p => RoleOf(p).Drums).Select(p => p.Name.Text).ToList();
            var levelledParts = DynamicLevelsByPart(root);
            string[] order = ["pppp", "ppp", "pp", "p", "mp", "mf", "f", "ff", "fff", "ffff"];
            var levels = root.DescendantNodes<PartBlockSyntax>().Where(b => !kits.Contains(b.PartName.Text))
                .SelectMany(b => b.DescendantNodes<DynamicSyntax>()).Select(d => System.Array.IndexOf(order, d.DynamicToken.Text))
                .Where(i => i >= 0).ToList();
            var unlevelled = kits.Where(k => !levelledParts.Contains(k)).ToList();
            if (unlevelled.Count > 0 && levels.Count > 0 && levels.Max() - levels.Min() >= 2)
                findings.Add(new("dynamics.drums-silent", $"{string.Join(", ", unlevelled)}: no level, while the others go from @{order[levels.Min()]} to "
                    + $"@{order[levels.Max()]} — write the drummer's levels too (`@p` on the first note of a quiet section, "
                    + "`@f` where the band comes in full), with the hairpins the others play.") { Parts = unlevelled });
            // The rhythm section at one level while the band moves (owner's trial 2026-10-30: the bass
            // and drums held their opening @mf through every chorus the guitar played @f). A part with
            // no level at all is said above; the levels in its phrases count.
            var phraseBodies = root.DescendantNodes<PhraseDeclarationSyntax>().Where(p => p.Parent is CompilationUnitSyntax)
                .GroupBy(p => p.Name.Text).ToDictionary(g => g.Key, g => g.First());
            List<string> LevelsOf(string part) => root.DescendantNodes<PartBlockSyntax>().Where(b => b.PartName.Text == part)
                .SelectMany(b => DynamicsPlayed(b, phraseBodies)).Select(d => d.DynamicToken.Text)
                .Where(order.Contains).Distinct().ToList();
            var rhythmSection = parts.Where(p => RoleOf(p) is { Drums: true } or { Bass: true }).Select(p => p.Name.Text).ToList();
            var moving = parts.Where(p => !rhythmSection.Contains(p.Name.Text)).Select(p => (Name: p.Name.Text, Levels: LevelsOf(p.Name.Text)))
                .Where(p => p.Levels.Count >= 2).ToList();
            var held = rhythmSection.Select(p => (Name: p, Levels: LevelsOf(p))).Where(p => p.Levels.Count == 1).ToList();
            if (held.Count > 0 && moving.Count > 0)
            {
                var span = moving.SelectMany(p => p.Levels).Select(l => System.Array.IndexOf(order, l)).ToList();
                findings.Add(new("dynamics.rhythm-section-flat", $"{string.Join(", ", held.Select(p => p.Name))}: one level, @{held[0].Levels[0]}, from start to end, while "
                    + $"{string.Join(", ", moving.Select(p => p.Name))} {(moving.Count == 1 ? "goes" : "go")} from @{order[span.Min()]} "
                    + $"to @{order[span.Max()]} — a band rises "
                    + "and falls together: write the rhythm section's levels where the lead's change (the drums @f where the chorus "
                    + "comes in, the bass with them, both down for a quiet bridge), with the hairpins between.") { Parts = [.. held.Select(p => p.Name)] });
            }
            // An ending that broadens is the arrangement's own: a slower tempo in the last bars is not a change
            // "in the middle" (grammar evaluation 4, 2026-11-13: a big band chart's "Broadly" over its last two
            // bars).
            var changes = midi.Tracks.SelectMany(t => t.TempoChanges).OrderBy(t => t.Tick).ToList();
            var barStarts = midi.BarTicks.Where(b => b > 0).ToList();
            int ending = barStarts.Count >= BroadEndingBars * 4 ? barStarts[^BroadEndingBars] : int.MaxValue;
            int tempos = changes.Where((c, i) => !(c.Tick >= ending && i > 0 && c.MicrosecondsPerBeat > changes[i - 1].MicrosecondsPerBeat))
                .Select(t => t.MicrosecondsPerBeat).Distinct().Count();
            if (tempos > 1)
                findings.Add(new("band.tempo-changes", "A band piece keeps one tempo from start to end: write one `tempo` at the top and none in the sections."));
        }
        int tpq = midi.TicksPerQuarterNote;
        // Each part's onsets (a chord one onset) with its duration — of its line voice (LineVoices).
        var lineNotes = LineNotes(midi);
        var byPart = lineNotes
            .Where(n => !n.Part.EndsWith(" (chords)", System.StringComparison.Ordinal))
            .GroupBy(n => n.Part)
            .ToDictionary(g => g.Key, g => g.GroupBy(n => n.StartTick).Select(c => (Start: c.Key, Length: c.Max(n => n.DurationTicks))).OrderBy(o => o.Start).ToList());

        // A piano's hand far from where a pianist's hand plays (owner's report 2026-10-27: "かっこいいピアノの
        // 曲" came back with its left hand between E1 and G2 — the AI wrote `e,,` as if a bare `c`
        // were C4, and in `instrument piano-left` it is C3). The middle of the hand's sounding time
        // is weighed against the hand's usual register; the range check (LYS1052) passes all of it.
        var hands = new Dictionary<string, bool>(System.StringComparer.Ordinal);   // part → left hand
        foreach (var p in parts)
            if (InstrumentOf(p) is "piano-left" or "piano-right")
                hands[p.Name.Text] = InstrumentOf(p) == "piano-left";
        if (declared is { } piano)
            foreach (var grand in piano.Declaration.DescendantNodes<GrandStaffRenderSyntax>())
            {
                var staves = grand.DescendantNodes<StaffRenderSyntax>().Select(s => s.PartToken?.Text).OfType<string>().ToList();
                if (grand.GrandStaffKeyword.Text == "grandStaff" && staves.Count == 2
                    && staves.All(s => parts.Any(p => p.Name.Text == s && InstrumentOf(p).Length == 0)))
                {
                    hands.TryAdd(staves[0], false);
                    hands.TryAdd(staves[1], true);
                }
            }

        findings.AddRange(LevelAfterTheFirstNotes(midi, hands.Keys.ToHashSet(System.StringComparer.Ordinal), findings));

        // A part of one note value — not a band's bass, whose driving eighths are the idiom, nor a
        // piano's left hand, whose figure (broken chords, a root-and-fifth beat, an ostinato) keeps one
        // value by nature (owner's decision 2026-10-27: told so, the AI broke two good left hands into
        // dotted notes and rests that meant nothing).
        var bandBasses = band
            ? parts.Where(p => RoleOf(p).Bass).Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal)
            : [];
        var melodies = MelodiesOf(source, parts, hands, band, midi, out var harmonyParts);
        var barList = midi.BarTicks.Where(b => b > 0).Distinct().OrderBy(b => b).Prepend(0).ToList();
        // A band's instrumental: the bars where each part over the bass plays a line (said below when
        // there are few), and the part playing them its melody, held to a melody's rhythm (owner's
        // report 2026-10-29: told it had no tune, a rock trio's guitar ran six eighths after a chord
        // in every bar of every section — single notes, no tune to remember).
        var instrumentalLines = band && SungPartsOf(root).Count == 0
            ? LineBars(midi, parts, barList) : ((Dictionary<string, HashSet<int>>, int)?)null;
        if (instrumentalLines is { } il && melodies.Count == 0)
            melodies.UnionWith(il.Item1.Where(l => l.Value.Count >= System.Math.Max(4, il.Item2 / 4)).Select(l => l.Key));
        // A band's part reads as the melody in the bars it plays a line; where it strums the riff
        // (the verse under no tune) it accompanies, and those bars say nothing of its tune (owner's
        // review 2026-11-01: a guitar's riff bars — a chord and a rest, eighth by eighth — read as
        // "65% quarter notes" and "the same rhythm in all 8 bars of the Intro" of the melody).
        if (instrumentalLines is { } tuned)
            foreach (var (part, lineBars) in tuned.Item1)
                if (lineBars.Count > 0 && byPart.TryGetValue(part, out var every))
                    byPart[part] = every.Where(o => lineBars.Contains(barList.Count(b => b <= o.Start) - 1)).ToList();
        // A variation that hands the theme to another part (the left hand sings it under the right
        // hand's figure): there the melody part accompanies, and those bars say nothing of its tune
        // (Shudai-to-Hensou, 2026-11-11: Var1's sixteenths over the theme in the left hand were told
        // "20% steps" and "one rhythm in all 16 bars").
        var handedOff = TuneHandedOff(midi, lineNotes, melodies, parts);
        bool HandedOff(string part, int tick) => handedOff.TryGetValue(part, out var spans) && spans.Any(s => tick >= s.Start && tick < s.End);
        foreach (var part in handedOff.Keys)
            if (byPart.TryGetValue(part, out var all))
                byPart[part] = all.Where(o => !HandedOff(part, o.Start)).ToList();
        // Every part in the same rhythm, bar after bar (said at the end). Moving as one, the parts
        // share one rhythm, said of the top one alone — the melody, else the first part (owner's
        // trials 2026-10-29: a hymn sung in every voice heard the same two findings four times over,
        // and came back stumbling in every voice, its "keep it" drowned; sung by the soprano alone,
        // its lower voices were told one value each, and were pulled apart).
        var bars = midi.BarTicks.ToList();
        int together = 0, counted = 0, inChoir = 0;
        if (byPart.Count >= 3 && bars.Count >= 4)
            for (int b = 0; b + 1 < bars.Count; b++)
            {
                var rhythms = byPart.Values
                    .Select(o => string.Join(",", o.Where(x => x.Start >= bars[b] && x.Start < bars[b + 1]).Select(x => x.Start - bars[b])))
                    .Where(r => r.Length > 0).ToList();
                if (rhythms.Count < 3)
                    continue;
                counted++;
                if (rhythms.Distinct().Count() == 1)
                    together++;
                if (rhythms.Count >= 4 && rhythms.GroupBy(r => r).Max(g => g.Count()) >= rhythms.Count - 1)
                    inChoir++;
            }
        bool asOne = counted >= 4 && together >= counted * 0.6;
        // A choir whose upper voices move as one over a bass with its own values: the guide's own hymn. Told of
        // one value, its alto and tenor were told to find "a rhythm of their own" (owner's review 2026-11-02).
        bool choirAsOne = parts.All(IsVoicePreset) && counted >= 4 && inChoir >= counted * 0.6;
        string? top = parts.Select(p => p.Name.Text).FirstOrDefault(n => melodies.Contains(n) && byPart.ContainsKey(n))
            ?? parts.Select(p => p.Name.Text).FirstOrDefault(byPart.ContainsKey);
        var oneValueShare = new Dictionary<string, (int Share, string Value)>(System.StringComparer.Ordinal);
        foreach (var (part, onsets) in byPart)
        {
            if (onsets.Count < 16 || bandBasses.Contains(part) || hands.GetValueOrDefault(part))
                continue;
            // A note's value as it reads: the distance to the next onset (a staccato quarter sounds
            // shorter than it is written), the last note its own length.
            var values = onsets.Select((o, i) => Value(i + 1 < onsets.Count ? onsets[i + 1].Start - o.Start : o.Length, tpq));
            var common = values.GroupBy(v => v).OrderByDescending(g => g.Count()).First();
            // The melody is held to more (owner's trials 2026-10-29: a pop song's tune two thirds
            // quarters, a piano piece's right hand two thirds eighths in one figure bar after bar,
            // a violin's quarters and halves — each under the 80% an accompaniment is allowed).
            bool melody = melodies.Contains(part);
            if ((asOne || choirAsOne) && part != top)
                continue;
            // A part that breaks its chords, as a piano's left hand does, keeps one value by nature
            // (owner's trials 2026-11-07: two wind quintets' clarinets rocked in eighths under the tune,
            // a pastorale's cradle, and were told "91% eighth notes" twice).
            if (!melody && BrokenChords(lineNotes, part))
                continue;
            if (melody && common.Count() >= onsets.Count * MelodyOneValue)
                oneValueShare[part] = (common.Count() * 100 / onsets.Count, common.Key);
            if (common.Count() >= onsets.Count * (melody ? MelodyOneValue : PartOneValue))
                findings.Add(new("rhythm.one-value", melody
                    ? $"{part}, the melody: {common.Count() * 100 / onsets.Count}% of its notes are {common.Key}s — a tune lives on its "
                        + "rhythm: long notes at its peaks, shorter ones leading to them, dotted rhythms, a note tied over the beat, a "
                        + "rest to breathe; give its theme a rhythm of its own and vary it from phrase to phrase" + (band ? BandTuneSings : EvenPaceKept)
                    : $"{part}: {common.Count() * 100 / onsets.Count}% of its notes are {common.Key}s — mix long and short notes, "
                        + "rests, dotted rhythms; give the line a rhythm of its own.") { Parts = [part] });
            // One bar's rhythm on most of the melody's bars (owner's trial 2026-10-29: a pop song sang
            // `r8 x8 x8 x8~ x4 x4` in every bar, four syllables poured into each and a breath at every
            // bar line, in the middle of words) — a mix of values the count above passes.
            if (melody && SameRhythmBars(FirstPlays(midi, OutsideTheFrame(midi, onsets)), midi.BarTicks) is var (alike, inBars) && inBars >= SameRhythmFewestBars
                && alike >= inBars * SameRhythmShare)
                findings.Add(new("rhythm.same-bars", $"{part}, the melody: {alike} of its {inBars} bars have the same rhythm — a pattern poured full, not a line: "
                    + "let the rhythm follow the words and the phrase — a longer note at a phrase's end and a breath only there, "
                    + "a phrase that runs on over the bar line, the rhythm changing from section to section" + (band ? BandTuneSings : EvenPaceKept)) { Parts = [part] });
            // …or on most of a SECTION's bars, where the whole piece's count passes because other
            // sections vary (owner's review 2026-11-01: a rock instrumental's verse played one rhythm
            // in all 8 of its bars, its chorus two rhythms in turn, its solo free — 40% over the
            // piece, nothing said). Read section by section, the sections named together.
            else if (melody && SameRhythmSections(onsets, midi) is { Count: > 0 } poured)
                findings.Add(new("rhythm.same-bars-in-section", $"{part}, the melody: {string.Join(", ", poured.Select(s => $"in {s.Name} {s.Same} of its {s.Bars} bars"))} "
                    + "have the same rhythm — one pattern poured into the section, not a line: let the rhythm vary within it — "
                    + "a longer note at a phrase's end, a rest, a note tied over the beat — and change from section to section"
                    + (band ? BandTuneSings : EvenPaceKept)) { Parts = [part] });
        }

        // A melody of leaps alone (owner's trial 2026-10-30: told it had no tune, a rock guitar broke
        // each bar's chord up and down after it, `<a, e>4 a8 c'8 e'4 c'8 a8` — counted a line, heard
        // an accompaniment). Its single notes are read, a repeated note no move; parts moving as one
        // are told of it in the top one alone, as of their rhythm.
        foreach (var part in melodies)
        {
            if (asOne && part != top)
                continue;
            var line = lineNotes.Where(n => n.Part == part && !HandedOff(part, n.StartTick))
                .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Where(g => g.Count() == 1).Select(g => g.First().Pitch).ToList();
            var moves = line.Zip(line.Skip(1), (a, b) => System.Math.Abs(a - b)).Where(d => d > 0).ToList();
            int steps = moves.Count(d => d <= 2);
            if (moves.Count >= LeapsFewestMoves && steps < moves.Count * MelodyStepShare)
                findings.Add(new("melody.leaps", $"{part}, the melody: only {steps * 100 / moves.Count}% of its moves are steps — it goes up and down "
                    + "its chords, a broken chord, the accompaniment's figure: a tune moves mostly by step (a second up or down), "
                    + "a leap now and then to reach a peak, turning back by step after it — unless its theme is a fanfare, a call "
                    + "on its chord's notes: then keep it.") { Parts = [part] });
            // Both at once: no tune at all, the accompaniment's figure in another part (owner's review
            // 2026-11-02: 雨の窓辺, told of each, kept both "for the rain", steps down from 22% to 17%; 3 of 1364
            // books have both). The proposing tool sends it back once more (AiTools.NewPiece); a bass's line is its own.
            if (moves.Count >= LeapsFewestMoves && steps < moves.Count * MelodyStepShare && oneValueShare.TryGetValue(part, out var even)
                && !parts.Any(p => p.Name.Text == part && RoleOf(p).Bass))
                findings.Add(new("melody.no-tune", $"{part}, the melody: no tune — {even.Share}% of its notes are {even.Value}s and only {steps * 100 / moves.Count}% of its moves are steps: "
                    + "it is the accompaniment's figure in another part. Write a line someone could hum after one hearing: mostly steps, a long note at its peak with "
                    + "shorter ones leading to it, a rest to breathe, and leave the chords to what accompanies it — unless broken chords in one value are what was asked for: then keep them.") { Parts = [part] });
        }

        // One bar's figure moved along the chords (owner's trial 2026-10-30: a rock guitar's verse was
        // "up two steps and back" in bar after bar, `g a bes a g` over Gm, `ees f g f ees` over E♭ —
        // a varied rhythm, so no rhythm check saw it).
        foreach (var part in melodies)
        {
            if (asOne && part != top)
                continue;
            var (alike, inBars, shape) = BarContours(midi, part, barList);
            if (inBars >= ContourFewestBars && alike >= inBars * ContourShare)
                findings.Add(new("melody.sequence", $"{part}, the melody: {alike} of its {inBars} bars move in the shape of the bar before ({shape}) — "
                    + "one bar's figure moved along the chords, not a line: let a phrase run two or four bars as one line, rising "
                    + "to a peak and falling to its close, its hook a shape of its own, answered by a different one"
                    + (band ? "." : " — unless a sequence is the music's own design, as in a baroque episode: then keep it.")) { Parts = [part] });
        }

        // A compound meter's tune that does not keep its beats: a note starting within a beat and running
        // across the next — `8 4. 8 8`, `8 8 4 4` in 6/8 — heard as another meter against an
        // accompaniment in threes (owner's trial 2026-10-29). Syncopation is a 4/4 song's own, so
        // only 6/8, 9/8 and 12/8 are read.
        var meters = midi.Tracks.SelectMany(t => t.TimeSignatures).OrderBy(t => t.Tick).ToList();
        foreach (var part in melodies.Where(byPart.ContainsKey))
        {
            var across = new List<int>();
            int compoundBars = 0;
            for (int b = 0; b < barList.Count; b++)
            {
                int start = barList[b], end = b + 1 < barList.Count ? barList[b + 1] : int.MaxValue;
                var meter = meters.LastOrDefault(m => m.Tick <= start);
                if (meter.Denominator != 8 || meter.Numerator is not (6 or 9 or 12))
                    continue;
                var inBar = byPart[part].Where(o => o.Start >= start && o.Start < end).ToList();
                if (inBar.Count == 0)
                    continue;
                compoundBars++;
                int beat = tpq * 3 / 2;
                if (inBar.Any(o => (o.Start - start) % beat != 0 && o.Start + o.Length > start + ((o.Start - start) / beat + 1) * beat))
                    across.Add(b + 1);
            }
            if (across.Count >= AcrossBeatFewestBars && across.Count >= compoundBars * AcrossBeatShare)
                findings.Add(new("meter.across-beats", $"{part}, the melody: in {across.Count} of its {compoundBars} bars a note starts within a beat and runs "
                    + $"across the next (bars {string.Join(", ", across.Take(6))}{(across.Count > 6 ? ", …" : "")}, as the form plays them) — "
                    + "in a compound meter a beat is three eighths: group the tune by its beats (`4.`, `4 8`, `8 8 8`), and cross "
                    + "a beat only where a syncopation is meant.") { Parts = [part], Bars = across });
        }

        // A band's instrumental with no tune (owner's report 2026-10-29: a rock piece for guitar, bass
        // and drums had power chords and arpeggios through its verse and chorus, a tune only in a
        // four-bar solo). A bar has a tune where a part other than the drums and the bass plays a line:
        // three onsets or more, most of them single notes. Words sung are a tune of their own.
        // One part over the bass and drums plays both the chords and the tune (owner's review
        // 2026-10-30: a rock trio's guitar, told it had no tune, played one in every bar; told then that
        // nobody played the chords, it struck chords in every bar again — each finding pushing it to
        // the other end). Both findings say how the two are shared.
        var overBass = parts.Where(p => RoleOf(p) is { Drums: false, Bass: false }).Select(p => p.Name.Text).ToList();
        string shared = overBass.Count == 1
            ? $" {overBass[0]} is the band's only part over the bass, its chords and its tune both: share them out — the chords or a "
              + "riff under the verse, the tune in the chorus (its hook, a chord struck where the tune rests) — not all one or all "
              + "the other."
            : "";
        if (instrumentalLines is { } instrumental)
        {
            var (lineBars, playedBars) = instrumental;
            int withTune = lineBars.Values.SelectMany(b => b).Distinct().Count();
            if (playedBars >= 8 && withTune < playedBars * TunedBarsShare)
                findings.Add(new("band.no-tune", $"A tune is played in only {withTune} of the {playedBars} bars: the parts over the bass play chords and figures, and "
                    + "no words are sung. An instrumental's tune is its lead — let the guitar (or a lead instrument added for it) play "
                    + (shared.Length > 0 ? "a melody" : "the melody of the verse and the chorus")
                    + ", single notes with a hook to remember, moving mostly by step; a riff, "
                    + "chords and their notes broken up and down are the groove under a tune, not the tune." + shared));
            // The same sections played three times over (owner's trial 2026-10-30: told it was short, a
            // rock instrumental played Verse Chorus three times, the same each time). A song's verses
            // change their words; an instrumental's return the same music.
            var thrice = PlayedSections(root).GroupBy(s => s).Where(g => g.Count() >= 3).Select(g => (Name: g.Key, Times: g.Count())).ToList();
            if (thrice.Count > 0)
                findings.Add(new("form.played-three-times", $"{string.Join(", ", thrice.Select(t => $"{t.Name} ({t.Times} times)"))}: played the same each time, and no "
                    + "words are sung to change them — vary a return as a section of its own (a lead tune over the verse, the chorus "
                    + "an octave up or a key higher, a breakdown), or play it twice."));
        }

        // A band's bass leaping about (owner's trial 2026-10-30: a rock trio's bass at ♩=176 jumped
        // E1–E2–E1–B2–E2–D3 eighth by eighth, two octaves in a bar). A bass drives the root with the
        // kick; an octave is its own, more than one from note to note is not.
        foreach (var bass in bandBasses)
        {
            var lows = midi.Tracks.SelectMany(t => t.Notes.Where(n => (n.Part ?? t.Name) == bass && n.Channel != 9))
                .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Select(g => g.Min(n => n.Pitch)).ToList();
            if (lows.Count < 16)
                continue;
            int wide = lows.Zip(lows.Skip(1), (a, b) => System.Math.Abs(a - b)).Count(d => d > 12);
            if (wide >= (lows.Count - 1) * BassLeapShare)
                findings.Add(new("bass.leaps", $"{bass}: {wide * 100 / (lows.Count - 1)}% of its steps leap more than an octave — a band's bass drives "
                    + "the chord's root in eighths with the kick drum (an octave or a fifth now and then, a run at a fill) and "
                    + "doubles the riff; it does not jump octaves from note to note.") { Parts = [bass] });
        }

        // One note out of its line and straight back, an octave mark slipped (owner's trial 2026-10-30: a
        // rock bass ended its A and B bars `… e cis'' | b …`, a C♯4 between E2 and B2, a passing note
        // two octaves up). Not a piano's hand, whose stride leaps so by nature, nor a pedal riff,
        // whose notes leap so one after another: a slip stands alone. Each voice of a part is a
        // line of its own (owner's review 2026-11-01: a chorus tune over the same guitar's chords,
        // `voice { … } { <ees bes>4 r … }`, was told of five slips — the chord's E♭3 and the tune's
        // G4 read as one line).
        var spikeBars = midi.BarTicks.Where(b => b > 0).Distinct().OrderBy(b => b).ToList();
        foreach (var line in midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.Pitch)))
            .Where(n => !n.Part.EndsWith(" (chords)", System.StringComparison.Ordinal) && !hands.ContainsKey(n.Part))
            .GroupBy(n => (n.Part, n.Voice)))
        {
            var lows = line.GroupBy(n => n.StartTick).OrderBy(g => g.Key)
                .Select(g => (Tick: g.Key, Pitch: g.Min(n => n.Pitch), Top: g.Max(n => n.Pitch), Chord: g.Count() > 1)).ToList();
            bool Spike(int i)
            {
                if (i <= 0 || i + 1 >= lows.Count)
                    return false;
                // A note beside a chord in its own voice is measured from the chord's nearer end: a
                // tune's note between a guitar's chords is no leap from their low strings (owner's
                // review 2026-11-01: B♭4 over a chord topped by F4, told it leapt from E♭3).
                int From((int Tick, int Pitch, int Top, bool Chord) n) => n.Chord && lows[i].Pitch > n.Pitch ? n.Top : n.Pitch;
                var (before, after) = (lows[i].Pitch - From(lows[i - 1]), lows[i].Pitch - From(lows[i + 1]));
                return (before > 12 && after > 12) || (before < -12 && after < -12);
            }
            // A chord is not one: a guitar's chord struck under its own tune (owner's trial 2026-10-30:
            // `<d, a>2 fis'8 e8 d8 fis8` in every bar of a chorus was told of fifteen slips).
            var slips = Enumerable.Range(0, lows.Count).Where(i => Spike(i) && !lows[i].Chord && !Spike(i - 1) && !Spike(i + 1)).ToList();
            if (slips.Count < SlipFewest)
                continue;
            var at = slips.Select(i => 1 + spikeBars.Count(b => b <= lows[i].Tick)).Distinct().ToList();
            int first = slips[0];
            findings.Add(new("octave.slip", $"{line.Key.Part}: {slips.Count} times one note leaps more than an octave away and straight back (bars "
                + $"{string.Join(", ", at.Take(6))}{(at.Count > 6 ? ", …" : "")}, as the form plays them; "
                + $"{PartRanges.SpelledFromPitch(lows[first].Pitch, fifths)} between {PartRanges.SpelledFromPitch(lows[first - 1].Pitch, fifths)} and "
                + $"{PartRanges.SpelledFromPitch(lows[first + 1].Pitch, fifths)} first) — an octave mark slipped? Write it in its line's octave.") { Parts = [line.Key.Part], Bars = at });
        }

        // A staff labelled by the hand that plays it (owner's report 2026-10-27: a piano piece printed
        // 右手 and 左手 beside its staves) — a score names the instrument, and a solo piano none.
        var handNamed = parts.Where(p => new[] { p.DisplayName, p.ShortName }.Any(n => n != null && HandLabelRegex().IsMatch(n)))
            .Select(p => p.Name.Text).ToList();
        if (handNamed.Count > 0)
            findings.Add(new("staff.hand-label", $"{string.Join(", ", handNamed)}: a staff is not labelled by the hand that plays it. A piece for piano alone "
                + "names no part (`part rh { instrument piano-right }`); a piano in an ensemble is named once, on its upper part "
                + "(`\"Piano\" \"Pno.\"`).") { Parts = handNamed });
        var sounding = midi.Tracks.SelectMany(t => t.Notes.Select(n => (Part: n.Part ?? t.Name, n.Pitch, n.DurationTicks, n.Channel)))
            .Where(n => n.Channel != 9)
            .GroupBy(n => n.Part)
            .ToDictionary(g => g.Key, g => g.ToList());
        // The pitch under which a share of the hand's sounding time lies.
        static int PercentileOf(List<(string Part, int Pitch, int DurationTicks, int Channel)> notes, double p)
        {
            var ordered = notes.OrderBy(n => n.Pitch).ToList();
            double total = ordered.Sum(n => (double)System.Math.Max(1, n.DurationTicks)), sum = 0;
            foreach (var n in ordered)
                if ((sum += System.Math.Max(1, n.DurationTicks)) >= p * total - 1e-9)
                    return n.Pitch;
            return ordered[^1].Pitch;
        }
        foreach (var (part, left) in hands)
        {
            if (!sounding.TryGetValue(part, out var notes) || notes.Count < 8)
                continue;
            int Percentile(double p) => PercentileOf(notes, p);
            int middle = Percentile(0.5);
            string Name(int m) => PartRanges.SpelledFromPitch(m, fifths);
            string mostly = $"most of its time is between {Name(Percentile(0.1))} and {Name(Percentile(0.9))}, its middle {Name(middle)}";
            if (left && middle < LeftHandLowestMiddle)
                findings.Add(new("piano.hand-register", $"{part}: {mostly} — far below a pianist's left hand, which lies mostly between C2 and C4, round C3: "
                    + "move it up an octave or two."
                    + " (Absolute octaves are LilyPond's: C3 is `c`, C2 `c,`, middle C `c'`.)") { Parts = [part] });
            else if (!left && middle > RightHandHighestMiddle)
                findings.Add(new("piano.hand-register", $"{part}: {mostly} — high above a pianist's right hand, which lies mostly between C4 and C6, round C5: "
                    + "move it down an octave."
                    + " (Absolute octaves are LilyPond's: middle C is `c'`, C5 `c''`, C6 `c'''`.)") { Parts = [part] });
        }
        // The two hands far apart, the middle of the keyboard left empty (owner's report 2026-10-27:
        // a left hand mostly up to D4 under a right hand mostly from D5 — a thin, hollow sound).
        var lefts = hands.Where(h => h.Value && sounding.TryGetValue(h.Key, out var n) && n.Count >= 8).Select(h => h.Key).ToList();
        var rights = hands.Where(h => !h.Value && sounding.TryGetValue(h.Key, out var n) && n.Count >= 8).Select(h => h.Key).ToList();
        if (lefts.Count == 1 && rights.Count == 1)
        {
            int lhTop = PercentileOf(sounding[lefts[0]], 0.9), rhFloor = PercentileOf(sounding[rights[0]], 0.1);
            if (rhFloor - lhTop > WidestGapBetweenHands)
                findings.Add(new("piano.hands-apart", $"{rights[0]}, {lefts[0]}: the hands stand far apart — the left hand mostly up to {PartRanges.SpelledFromPitch(lhTop, fifths)}, "
                    + $"the right hand mostly from {PartRanges.SpelledFromPitch(rhFloor, fifths)} — and the middle of the keyboard is empty: let the left "
                    + "hand's figure reach up toward middle C, and give the right hand's melody its harmony under it (thirds, sixths, "
                    + "chords on the strong beats).") { Parts = [rights[0], lefts[0]] });
        }
        // The left hand's figure into the melody, and spread wider than a hand's figure (owner's review
        // 2026-10-29: a wedding piece's broken chords ran D2 to A4 every bar — on the melody's own note,
        // and over it where the tune dipped; the guide said so, and was not heeded).
        if (lefts.Count == 1 && rights.Count == 1)
        {
            var notesOf = (string part) => midi.Tracks.SelectMany(t => t.Notes.Where(n => (n.Part ?? t.Name) == part && n.Channel != 9)).ToList();
            var (lh, rh) = (notesOf(lefts[0]), notesOf(rights[0]));
            var barTicks = midi.BarTicks.Where(b => b > 0).Distinct().OrderBy(b => b).ToList();
            int BarOf(int tick) => 1 + barTicks.Count(b => b <= tick);   // as the form plays
            // A left-hand note at or above the lowest right-hand note sounding with it.
            var into = lh.Where(n =>
                {
                    var with = rh.Where(r => r.StartTick < n.StartTick + n.DurationTicks && n.StartTick < r.StartTick + r.DurationTicks).ToList();
                    return with.Count > 0 && n.Pitch >= with.Min(r => r.Pitch);
                })
                .Select(n => BarOf(n.StartTick)).Distinct().OrderBy(b => b).ToList();
            int played = lh.Concat(rh).Select(n => BarOf(n.StartTick)).Distinct().Count();
            // Only where the right hand has the tune (owner's decision 2026-11-02: beside a flute's tune, the
            // right hand's chords are the accompaniment, and were called the melody).
            if (melodies.Contains(rights[0]) && into.Count >= HandsMeetFewestBars && into.Count >= played * HandsMeetShare)
                findings.Add(new("piano.left-reaches-melody", $"{lefts[0]}, {rights[0]}: in {into.Count} of {played} bars the left hand reaches the melody — the right hand's own note "
                    + $"or above it (bars {string.Join(", ", into.Take(6))}{(into.Count > 6 ? ", …" : "")}, as the form plays them): the melody is "
                    + "lost in its accompaniment. Keep the left hand's figure below the tune, round C3 up toward middle C.") { Parts = [lefts[0], rights[0]], Bars = into });
            // A bar of the left hand's broken chords (single notes, four or more) wider than a twelfth.
            var wide = lh.GroupBy(n => BarOf(n.StartTick))
                .Where(g => g.GroupBy(n => n.StartTick).Count() >= 4 && g.GroupBy(n => n.StartTick).All(c => c.Count() == 1))
                .Select(g => (Bar: g.Key, Low: g.Min(n => n.Pitch), High: g.Max(n => n.Pitch))).ToList();
            var over = wide.Where(w => w.High - w.Low > Twelfth).ToList();
            if (over.Count >= HandsMeetFewestBars && over.Count >= wide.Count * HandsMeetShare)
                findings.Add(new("piano.figure-wide", $"{lefts[0]}: in {over.Count} of its {wide.Count} bars of broken chords the figure spans more than a twelfth "
                    + $"({PartRanges.SpelledFromPitch(over[0].Low, fifths)} to {PartRanges.SpelledFromPitch(over[0].High, fifths)} in bar {over[0].Bar}): a hand's "
                    + "figure stays within an octave and a half, climbing from its bass by the chord's tones and turning back.") { Parts = [lefts[0]], Bars = [.. over.Select(o => o.Bar)] });
        }
        findings.AddRange(WideChords(source, root, midi, hands.Keys, barList, fifths));

        findings.AddRange(Clashes(midi, melodies, barList, fifths, SwungBlueNotes(root), UnpitchedHeads(root), [.. hands.Keys], harmonyParts));
        findings.AddRange(LowChords(midi, barList, fifths, parts));
        findings.AddRange(ThickChordsOnADistortedSound(midi, parts, barList, fifths));
        findings.AddRange(BandChordsOnLowStrings(midi, parts, barList, fifths));
        // A band's part crowding its bass (owner's trial 2026-10-30: a rock guitar mostly D2–D3 over a
        // bass mostly E1–E2 — two low lines in one register, a muddy sound).
        foreach (var bass in bandBasses.Where(sounding.ContainsKey))
        {
            int under = PercentileOf(sounding[bass], 0.5);
            foreach (var (part, notes) in sounding)
            {
                if (part == bass || bandBasses.Contains(part) || hands.ContainsKey(part) || notes.Count < 16
                    || part.EndsWith(" (chords)", System.StringComparison.Ordinal))
                    continue;
                int middle = PercentileOf(notes, 0.5);
                if (middle - under < 12)
                    findings.Add(new("band.register-with-bass", $"{part}: most of its time round {PartRanges.SpelledFromPitch(middle, fifths)}, within an octave of the bass's "
                        + $"{PartRanges.SpelledFromPitch(under, fifths)} — two low lines in one register muddy each other: lift it an octave "
                        + "(a guitar's chords round C3 to C5, its tune above them), and leave the low register to the bass.") { Parts = [part, bass] });
            }
        }
        if (band)
        {
            findings.AddRange(OneGroove(midi, barList));
            // Nobody playing the chords (owner's trial 2026-10-30: told it had no tune, a rock trio's
            // guitar played single notes from start to end, the harmony the bass's root alone).
            var strummers = parts.Where(p => RoleOf(p).Chords).Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
            // A riff on the root is single notes low down (owner's trial, the same day: `a,8 r a, c e r g e`
            // under the tune is the harmony too): a bar with a chord, or whose notes lie mostly under C4.
            var onsets = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Pitch)))
                .Where(n => strummers.Contains(n.Part)).GroupBy(n => (n.Part, n.StartTick))
                .Select(g => (Bar: barList.Count(b => b <= g.Key.StartTick), Chord: g.Count() > 1, Low: g.Min(n => n.Pitch) < 60)).ToList();
            int strumBars = onsets.Select(o => o.Bar).Distinct().Count();
            int chordBars = onsets.GroupBy(o => o.Bar).Count(b => b.Any(o => o.Chord) || b.Count(o => o.Low) * 2 > b.Count());
            bool chordRow = midi.Tracks.Any(t => t.Notes.Any(n => (n.Part ?? t.Name).EndsWith(" (chords)", System.StringComparison.Ordinal)));
            if (!chordRow && strumBars >= 8 && chordBars < strumBars * NoChordsShare)
                findings.Add(new("band.nobody-plays-chords", $"Nobody plays the chords: {string.Join(", ", strummers)} plays a tune of single notes in {strumBars - chordBars} of its "
                    + $"{strumBars} bars, and the harmony is the bass's root alone — a band's guitar (or keyboards) strikes the chords: "
                    + $"power chords or a riff on the root {(shared.Length > 0 ? "under the verse" : "through the verse and the chorus")}, "
                    + "open chords ringing in a quiet part; its "
                    + "tune goes over them in a solo, a fill, or a lead part of its own." + shared) { Parts = [.. strummers] });
            if (instrumentalLines is { } withLines)
                findings.AddRange(ChordsUnderTheTune(midi, parts, barList, withLines.Item1));
        }
        // The accompaniments' figures, section by section (the melody is read above, the drums in
        // OneGroove): every pitched part that is not a melody, with enough notes to have a figure.
        findings.AddRange(OneFigure(midi, barList, byPart.Where(p => !melodies.Contains(p.Key) && p.Value.Count >= 16)
            .Select(p => p.Key).ToHashSet(System.StringComparer.Ordinal)));
        findings.AddRange(OneProgression(midi, barList, fifths));
        findings.AddRange(StaffRestatesTheChordsRow(midi, parts, barList, band));
        var sung = SungPartsOf(root);
        findings.AddRange(NoBreath(midi, parts, barList, sung));
        findings.AddRange(SingersLines(midi, parts, declared is { } placed
            ? placed.Declaration.DescendantNodes<StaffRenderSyntax>().Select(s => s.PartToken?.Text).OfType<string>().ToList()
            : [], fifths, MarkedUnison(root)));
        findings.AddRange(ChoirParallels(tree, midi, parts, declared?.Declaration, barList, MarkedUnison(root)));
        findings.AddRange(BarsWithoutWords(midi, root, parts, barList, sung));
        findings.AddRange(PianoHolds(midi, parts, barList, sung));
        findings.AddRange(TuneUnderItsChords(midi, barList));
        if (parts.Select(p => p.Name.Text).FirstOrDefault(n => melodies.Contains(n) && byPart.ContainsKey(n)) is { } tune)
        {
            findings.AddRange(OpenEndings(midi, tune, fifths));
            var formula = PhraseFormula(midi, tune, byPart[tune], barList, band).ToList();
            findings.AddRange(formula);
            // The phrases' endings, where the phrases themselves are not one formula (said above).
            if (formula.Count == 0)
            {
                findings.AddRange(PhrasePositions(midi, tune, OutsideTheFrame(midi, byPart[tune]), barList, band));
                findings.AddRange(PhraseEndings(midi, tune, byPart[tune], barList, band));
            }
            // A song's tune climbs to its chorus, and closes each section its own way; an
            // instrumental's theme is read for its line alone.
            if (sung.Contains(tune))
            {
                var tuneNotes = lineNotes.Where(n => n.Part == tune).Select(n => (n.StartTick, n.DurationTicks, n.Pitch)).OrderBy(n => n.StartTick).ToList();
                findings.AddRange(ChorusOpensLikeAnother(midi, tune, tuneNotes, barList));
                findings.AddRange(PeakSpentEarly(midi, tune, tuneNotes, barList, fifths));
                findings.AddRange(OneClosingFigure(midi, tune, tuneNotes, barList, fifths));
                findings.AddRange(LastChorusUnchanged(midi, tune));
                findings.AddRange(PhraseCounts(midi, tune, byPart[tune], barList));
            }
        }
        findings.AddRange(EndsApart(midi, barList));

        // The length and the ending (owner's report 2026-10-27: the composed piano piece was 8 bars, two
        // sections of four, and its end "unnatural" — it began in E minor and stopped in G major).
        // A chords row's voicings are the player's, not the piece's bass: left out, as above.
        var pitched = PitchedNotes(midi);
        var (barCount, seconds) = LengthOf(midi);
        // …and as long as it plays (owner's trials 2026-10-29: two 6/8 wedding pieces of 26 and 28 bars
        // lasted under a minute — the guide's minutes, said once, went unheeded). A lead sheet or a
        // melody alone, one staff, is a head played round: its length is its form's — unless it is
        // SUNG: a song's words run out, so it is held to the minutes too (owner's review 2026-11-01:
        // a song to sing and play yourself of 24 bars, 69 seconds, verse and chorus one phrase each).
        if (pitched.Count > 0 && (barCount < ShortestPiece || (seconds < ShortestSeconds && (byPart.Count >= 2 || sung.Count > 0))))
            // More music, not a slower tempo (owner's report 2026-10-29: told 70 seconds, the chat took
            // its Andante from ♩ = 72 to 48 and added no bar).
            // The bars it takes, at the piece's own tempo and meter (owner's trial 2026-10-30: told "about
            // 24 to 32 bars of 4/4", a rock piece at ♩ = 168 grew from 32 bars to 44 and stopped, at 63 seconds).
            findings.Add(new("form.length", $"The piece is {barCount} bars long, about {seconds} seconds played: unless a short piece was asked for, give it "
                + $"the length its form needs — a minute and a half to three minutes ({BarsFor(seconds, barCount)}), its phrases long "
                + "enough to say something, each closing on a cadence. Lengthen it "
                + "with music — a section more, a varied return, an introduction — never by slowing its tempo (keep the tempo its "
                + "character asks for). A section that returns as it was is named again in the form, and that counts toward the "
                + "length; what is added is new music, or a return that changes in a way the listener hears — not a copy of an "
                + "earlier section under a new name with a few bars altered."));
        if (instrumentalLines == null && !root.DescendantNodes<LyricsBlockSyntax>().Any() && PlayedRound(midi) is { } round)
            findings.Add(round);
        // A piece that begins or ends in a section of no key has no tonic there to begin or close on
        // (leftovers of session 1272: a section's `key none` was read as the file's key, and its last
        // bar told "ends over E, not its tonic D").
        if (PlayedKeys(root, midi) is { } inKeys && pitched.Count > 0 && !BeginsOrEndsKeyless(root, midi))
        {
            var (home, end) = inKeys;
            int homeTonic = PitchClass(home.Tonic), endTonic = PitchClass(end.Tonic);
            string KeyName((string Tonic, string Mode) k) => $"{TonicName(k.Tonic)} {k.Mode}";
            // Two closes are no other key (grammar evaluation 5's D4, 2026-11-23: both were said as a
            // mistake): a minor piece ending in its own major (the Picardy third), and a last section a
            // half or whole step up in the same mode (the last chorus lifted).
            int lift = ((endTonic - homeTonic) % 12 + 12) % 12;
            bool picardy = homeTonic == endTonic && home.Mode == "minor" && end.Mode == "major";
            bool lifted = home.Mode == end.Mode && lift is 1 or 2;
            if ((homeTonic != endTonic || home.Mode != end.Mode) && !picardy && !lifted)
                findings.Add(new("form.ends-in-another-key", $"The piece begins in {KeyName(home)} and ends in {KeyName(end)}: come back to the home key for the last "
                    + "section, and close there."));
            // The lowest note sounding at the last onset: the final chord's bass.
            int lastOnset = pitched.Max(n => n.StartTick);
            int bass = pitched.Where(n => n.StartTick <= lastOnset && n.StartTick + n.DurationTicks > lastOnset).Min(n => n.Pitch);
            if ((bass % 12 + 12) % 12 != endTonic)
            {
                if (RelativeKeyHeard(midi, end, endTonic, (bass % 12 + 12) % 12) is { } heard)
                    findings.Add(new("key.relative", $"The key says {KeyName(end)}, and the piece is heard in {heard.Name} and ends on {PitchClassName(bass, fifths)}: "
                        + $"if {heard.Name} is meant, write `key {KeyWord(heard)}`."));
                else
                    findings.Add(new("form.final-bass", $"The piece ends over {PitchClassName(bass, fifths)}, not its tonic {PitchClassName(endTonic, fifths)}: close with a cadence "
                        + $"(V–I) on the tonic chord, held through the last bar, the bass on {PitchClassName(endTonic, fifths)}."));
            }
        }

        // Every part in the same rhythm, bar after bar (counted above).
        {
            if (asOne)
                findings.Add(new("texture.one-rhythm", $"In {together} of {counted} bars every part moves in the same rhythm: let one voice carry the melody "
                    + "while the others accompany (broken chords, repeated notes, a moving bass), and pass the roles between them"
                    // A hymn's four voices move as one (owner's trial 2026-10-29: told this, the chat
                    // turned a hymn into a tune over held notes — the alto on whole notes for 16 bars).
                    + " — unless the voices moving together is the music's own character, as in a hymn or a chorale: then keep it."));
        }
        findings.AddRange(ShortVariations(midi));
        findings.AddRange(KeyChecks.OutsideOf(source, root, midi));
        return findings;
    }

    private static List<MidiNote> PitchedNotes(MidiFile midi) => midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9
        && !(n.Part ?? t.Name).EndsWith(" (chords)", System.StringComparison.Ordinal))).ToList();

    /// <summary>
    /// A form going round, beyond a band: a section played three times or more, and over half of the bars
    /// played being repeats (owner's decision 2026-11-02: told it was short, a carol for flute and piano
    /// played its 24 bars four times, 72 of 100 bars copies). A rondo's refrain is under the half. The
    /// notes cannot tell a piece filling its time from a song written down that goes round as the song
    /// does (three of the owner's bass books, `|: A B :|*4`, and the same song in more parts): the
    /// count is said of both, and <see cref="ReviewNotes"/> says when it does not apply.
    /// </summary>
    private static CompositionFinding? PlayedRound(MidiFile midi)
    {
        var starts = midi.SectionStarts.ToList();
        int end = BarsEnd(midi, midi.Tracks.SelectMany(t => t.Notes).Select(n => n.StartTick).DefaultIfEmpty(0).Max(),
            midi.Tracks.SelectMany(t => t.Notes).Select(n => n.StartTick + n.DurationTicks).DefaultIfEmpty(0).Max());
        var plays = starts.Select((s, i) => (Name: s.Value, Bars: 1 + midi.BarTicks.Count(b => b > s.Key && b < (i + 1 < starts.Count ? starts[i + 1].Key : end)))).ToList();
        var thrice = plays.GroupBy(p => p.Name).Where(g => g.Count() >= 3).Select(g => $"{g.Key} ({g.Count()} times)").ToList();
        int total = plays.Sum(p => p.Bars), repeats = total - plays.GroupBy(p => p.Name).Sum(g => g.First().Bars);
        // Sections played twice at most are never over the half: some section has been played three times.
        if (repeats * 2 <= total)
            return null;
        return new("form.played-three-times", $"{string.Join(", ", thrice)}: played the same each time, {repeats} of the {total} bars played repeats, and no words are sung "
            + "to change them — going round does not make a piece longer: write what is added as new music, a contrasting section, or a return as a section of its own "
            + "(a new figure under the tune, the tune an octave up or a key higher), and play a section twice at most.");
    }

    /// <summary>How long the music plays: the first bar and every bar that starts before it ends, and its seconds.</summary>
    internal static (int Bars, int Seconds) LengthOf(MidiFile midi)
    {
        var pitched = PitchedNotes(midi);
        int lastTick = pitched.Count == 0 ? 0 : pitched.Max(n => n.StartTick + n.DurationTicks);
        int barsEnd = BarsEnd(midi, pitched.Count == 0 ? 0 : pitched.Max(n => n.StartTick), lastTick);
        return (1 + midi.BarTicks.Count(b => b > 0 && b < barsEnd), (int)System.Math.Round(SecondsAt(midi, lastTick)));
    }

    /// <summary>Where the bars are counted to: the closing bar line, when the last note starts before
    /// it and a fermata holds it past (owner's review 2026-11-02: a piece of 52 bars called 53, its
    /// hold counted as a bar). The hold stays in the seconds.</summary>
    private static int BarsEnd(MidiFile midi, int lastOnset, int lastTick) =>
        midi.BarTicks.Count > 0 && midi.BarTicks.Max > lastOnset ? System.Math.Min(midi.BarTicks.Max, lastTick) : lastTick;

    // The middle of a piano hand's sounding time (MIDI) past which the hand is out of its usual
    // register: a left hand whose middle is under F2, a right hand whose middle is over G5 (owner's
    // reports 2026-10-27: a right hand between D5 and G6, written by LilyPond's octaves, was "too
    // high"; one planned for D5–E6 still sat high).
    private const int LeftHandLowestMiddle = 41, RightHandHighestMiddle = 79;

    // Semitones between the top of the left hand's tessitura and the bottom of the right hand's
    // past which the middle of the keyboard is empty: an octave.
    private const int WidestGapBetweenHands = 12;

    // The left hand meeting the melody, or a figure spread past a twelfth, in this many bars and this
    // share of them: a touch in passing is a pianist's, a habit is the figure's.
    private const int HandsMeetFewestBars = 3;
    private const double HandsMeetShare = 0.15;
    private const int Twelfth = 19;

    // A label that names a hand, not an instrument.
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^\s*((right|left)\s*hand|[RL]\.\s*H\.?|[RL]H|右手|左手|みぎて|ひだりて)\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex HandLabelRegex();

    // Under this many bars a piece is a sketch, not a piece (16: two 8-bar phrases). Kept a floor, not
    // the length asked for (owner's wish 2026-10-29: rules held too tight make every piece the same):
    // the guide suggests about 24 to 32 bars, and the AI may choose otherwise.
    private const int ShortestPiece = 16;

    // …nor under this many seconds played, a floor under the guide's minute and a half (owner's trials
    // 2026-10-29: 6/8 pieces of 26 and 28 bars played in under a minute).
    private const int ShortestSeconds = 75;

    // A note on the beat a semitone from the harmony, this many times and in this share of the
    // melody's long notes on the beat: a wrong note, not a passing one (owner's request 2026-10-30).
    private const int ClashFewest = 3;

    // With no bass and nothing electric, drums and a chord instrument are a band's with this many other
    // parts at most (a singer, a horn or two); more are an ensemble's winds and strings.
    private const int BandOthersWithNoBass = 2;

    // A slower tempo within this many bars of the end — of a piece four times as long at least, where
    // they are an ending and not half of it — is the ending broadening, not a change of tempo.
    private const int BroadEndingBars = 4;

    // This many lines each holding such notes, and no one part under all of them: the piece's language
    // (Clashes).
    private const int DissonantLinesFewest = 3;
    private const double ClashShare = 0.05;

    /// <summary>
    /// The blue notes of a piece written to swing (a <c>tempo … swing</c>): the blues scale's own notes
    /// over its home key's tonic — the minor third, the fourth, the diminished fifth and the minor
    /// seventh — as pitch classes; null for a piece that does not swing, or that writes no key.
    /// </summary>
    /// <remarks>
    /// Jazz's and the blues's own language (owner's trial 2026-11-07, a jazz piano trio's swinging blues in E
    /// written as the composing guide asks): its tune's D and G over E7 and A7, and its walking bass's
    /// chromatic approach notes, were told wrong notes and slips. The swing marking says which language a
    /// piece speaks; a piece that does not swing is read as before.
    /// THE FOURTH since session 1375 (grammar evaluation 4, a swing big band in F: its saxes' riff
    /// F A♭ F B♭ over F7, the B♭ an accented quarter on the beat, was the one "[mistake]" left — the
    /// fourth a semitone over the chord's third, the riff the blues scale itself). In the key's own
    /// scale already, it moves nothing the out-of-key check reads.
    /// </remarks>
    internal static int[]? SwungBlueNotes(SyntaxNode root)
    {
        if (!root.DescendantNodes<TempoDeclarationSyntax>().Any(t => t.SwingSubdivision > 0) || PlayedKeys(root) is not { } keys)
            return null;
        int tonic = PitchClass(keys.Home.Tonic);
        return [(tonic + 3) % 12, (tonic + 5) % 12, (tonic + 6) % 12, (tonic + 10) % 12];
    }

    /// <summary>A melody's notes held on the beat (a quarter or longer) a semitone or a minor ninth over
    /// a note another part sounds with them at their start, or a semitone under one. A suspension is
    /// struck before the harmony moves under it, so it is not one. In a piece that swings
    /// (<paramref name="blueNotes"/>), a blue note in the tune is the language's own, and so is a walking
    /// line's chromatic approach — a note of a quarter or less moving straight on by a semitone — which is
    /// not the harmony the tune is heard against. The parts <paramref name="under"/> a lead (a section's
    /// second alto, the trombones under it) are read too — a voicing's wrong note is one — and are not
    /// called the melody.</summary>
    private static IEnumerable<CompositionFinding> Clashes(MidiFile midi, HashSet<string> melodies, List<int> barList, int fifths,
        int[]? blueNotes = null, HashSet<int>? unpitched = null, HashSet<string>? hands = null, HashSet<string>? under = null)
    {
        int tpq = midi.TicksPerQuarterNote;
        // A head that names no pitch — a spoken word's ×, a key click — is no note of the harmony, and
        // none is heard against it (UnpitchedHeads).
        var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9
                && !(unpitched != null && (unpitched.Contains(n.SourcePos) || unpitched.Contains(n.MemberPos))))
            .Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.DurationTicks, n.Pitch))).ToList();
        // The chord a row names where a note starts, as the pitch classes the row sounds: a note that is
        // one of them is the chord's own tone, whatever it stands a semitone from — the major seventh of
        // Fmaj7 over its root, the ♯9 of D7(♯9) over its third, the ♭9 over the root (grammar evaluation
        // 4, 2026-11-13: a big band's thirteen horns, voiced through the changes its row writes, were each
        // told "a wrong note? Take the chord's own tone there").
        var row = notes.Where(n => n.Part.EndsWith(" (chords)", System.StringComparison.Ordinal)).ToList();
        bool ChordTone(int tick, int pitch) => row.Any(c => c.StartTick <= tick && tick < c.StartTick + c.DurationTicks
            && (c.Pitch - pitch) % 12 == 0);
        var voices = LineVoices(midi);
        // Who a note stands against: a part, or the harmony itself — a piano's two hands and the chord rows, one voice.
        string Player(string part) => hands?.Contains(part) == true || part.EndsWith(" (chords)", System.StringComparison.Ordinal) ? "" : part;
        var found = new List<(string Part, List<(int Bar, int Note, int Against, List<string> With)> Clashes)>();
        foreach (var part in melodies.Concat(under ?? []).Distinct())
        {
            // The melody is the part's line voice; its own chords in another voice are harmony it sounds against.
            int voice = voices.GetValueOrDefault(part);
            var line = notes.Where(n => n.Part == part && n.Voice == voice).GroupBy(n => n.StartTick).Where(g => g.Count() == 1).Select(g => g.First()).ToList();
            var others = notes.Where(n => n.Part != part || n.Voice != voice).ToList();
            // A walking line's chromatic approach: a quarter or less, its line's next note starting as it ends,
            // a semitone away (a swinging piece's alone; see SwungBlueNotes).
            bool Approach((string Part, int Voice, int StartTick, int DurationTicks, int Pitch) n)
                => blueNotes != null && n.DurationTicks <= tpq && notes.Any(o => o.Part == n.Part && o.Voice == n.Voice
                    && o.StartTick == n.StartTick + n.DurationTicks && System.Math.Abs(o.Pitch - n.Pitch) == 1);
            // A passing or a neighbour note: a beat at most, come to by step from the note before it and
            // left by step for the next — what the finding's own words allow ("a passing one, short and
            // moving on by step") — where both of those sit in the harmony: a note a semitone, in any
            // octave, from what sounds with it is nothing to pass from or to (F G A over an F♯ bass is a
            // tune against its bass, each note of it). A choir's soprano, B C♯ D in quarters over a held
            // D, was told of its C♯ (grammar evaluation 4, 2026-11-13).
            bool Sits((string Part, int Voice, int StartTick, int DurationTicks, int Pitch) n)
                => !others.Any(o => o.StartTick <= n.StartTick && n.StartTick < o.StartTick + o.DurationTicks
                    && ((n.Pitch - o.Pitch) % 12 + 12) % 12 is 1 or 11);
            bool Passing((string Part, int Voice, int StartTick, int DurationTicks, int Pitch) n)
                => n.DurationTicks <= tpq
                    && line.Any(o => o.StartTick + o.DurationTicks == n.StartTick && System.Math.Abs(o.Pitch - n.Pitch) is 1 or 2 && Sits(o))
                    && line.Any(o => o.StartTick == n.StartTick + n.DurationTicks && System.Math.Abs(o.Pitch - n.Pitch) is 1 or 2 && Sits(o));
            var held = line.Where(m => m.DurationTicks >= tpq && (m.StartTick - barList.LastOrDefault(b => b <= m.StartTick)) % tpq == 0
                && !(blueNotes != null && blueNotes.Contains((m.Pitch % 12 + 12) % 12))).ToList();
            var clashes = new List<(int Bar, int Note, int Against, List<string> With)>();
            foreach (var m in held)
            {
                if (ChordTone(m.StartTick, m.Pitch) || Passing(m))
                    continue;
                // A semitone or a minor ninth over a note, or a semitone under one close by — not a major
                // seventh over the bass, a chord's colour (owner's trial 2026-10-30: B♭ over a C♭ bass,
                // ♭VImaj7, was told a wrong note).
                var against = others.Where(n => n.StartTick <= m.StartTick && m.StartTick < n.StartTick + n.DurationTicks
                    && (m.Pitch - n.Pitch) is var gap && (gap > 0 ? gap % 12 == 1 || gap == 11 : -gap % 12 is 1 or 11)
                    && !Approach(n)).ToList();
                if (against.Count > 0)
                    clashes.Add((barList.Count(b => b <= m.StartTick), m.Pitch, against[0].Pitch, [.. against.Select(n => Player(n.Part)).Distinct()]));
            }
            if (clashes.Count < ClashFewest || clashes.Count < held.Count * ClashShare)
                continue;
            found.Add((part, clashes));
        }

        // One line several parts play together — a riff in unison or octaves — is said once, of them all.
        var lines = found.GroupBy(f => string.Join(' ', f.Clashes.Select(c => $"{c.Bar}:{(c.Note % 12 + 12) % 12}")))
            .Select(g => (Parts: g.Select(f => f.Part).ToList(), g.First().Clashes)).ToList();
        static string BarsOf(List<int> bars) => string.Join(", ", bars.Take(6)) + (bars.Count > 6 ? ", …" : "");

        // Dissonance in most of what sounds is a language, not a slip (grammar evaluation 4, 2026-11-13: a
        // chamber piece of seconds, sevenths and clusters had eight parts each told "a wrong note?"; "noise
        // for this repertoire"). Said once, as a choice to weigh — unless one part stands under all of it:
        // then that part, or the others against it, is what to look at, and each is told as before.
        if (lines.Count >= DissonantLinesFewest
            && !found.SelectMany(f => f.Clashes).SelectMany(c => c.With).Distinct().Any(one =>
                found.All(f => Player(f.Part) == one || f.Clashes.Count(c => c.With.Any(w => w != one)) < ClashFewest)))
        {
            var all = lines.SelectMany(l => l.Clashes).Select(c => c.Bar).Distinct().Order().ToList();
            yield return new("harmony.dissonant", $"{string.Join(", ", lines.SelectMany(l => l.Parts))}: each holds notes on the beat a semitone from what sounds "
                + $"with them ({lines.Sum(l => l.Clashes.Count)} times in all; bars {BarsOf(all)}, as the form plays them) — where the piece's language is "
                + "dissonant (atonal writing, clusters, a band's voicings with no chord row to name them) this is its sound: keep it. In a tonal piece, look at "
                + "the bars named: a note against the chord is a passing one, short and moving on by step.")
            { Parts = [.. lines.SelectMany(l => l.Parts)], Bars = all };
            yield break;
        }
        foreach (var (who, clashes) in lines)
        {
            var bars = clashes.Select(c => c.Bar).Distinct().ToList();
            // A part under a lead plays the harmony, and is not called the melody (eval 4: a big band's horns).
            string role = who.Any(melodies.Contains) ? ", the melody" : "";
            yield return new("harmony.clash", $"{string.Join(", ", who)}{role}: {clashes.Count} times a note held on the beat stands a semitone from the harmony sounding "
                + $"with it (bars {BarsOf(bars)}, as the form plays them; "
                + $"{PartRanges.SpelledFromPitch(clashes[0].Note, fifths)} against {PartRanges.SpelledFromPitch(clashes[0].Against, fifths)} first) — "
                + "a wrong note? Take the chord's own tone there, or change the chord under it; a note against the chord is a "
                + "passing one, short and moving on by step — unless it is a blue note meant, a minor third over a major chord.")
                { Parts = who, Bars = [.. bars], Count = clashes.Count, Melody = role.Length > 0 };
        }
    }

    /// <summary>
    /// Where the notes written with a cross head start (<c>@notehead(cross)</c>, <c>@notehead(x)</c>, <c>@dead</c>):
    /// a spoken word in a singer's part, a key click, a muted string. The letter under the head says where
    /// it is drawn, not a pitch anyone hears a harmony in (grammar evaluation 4, 2026-11-13: a choir's
    /// spoken bars, written × on one line, were read as notes against the piano's chords).
    /// </summary>
    private static HashSet<int> UnpitchedHeads(SyntaxNode root)
    {
        var at = new HashSet<int>();
        foreach (var mark in root.DescendantNodes())
            if ((mark is MusicMarkSyntax m && Semantics.AnnotationValues.Notehead(m) is "x" or "cross")
                || mark is ArticulationSyntax { Name: "dead" })
                if (mark.Parent is { } note)
                    at.Add(note.Span.Start);
        // …and the notes a run of that head covers (`c8@notehead(cross) d e f@!notehead`).
        foreach (var run in Semantics.ArticulationRuns.Of(root).Runs)
            if (run.Opener is MusicMarkSyntax head && Semantics.AnnotationValues.Notehead(head) is "x" or "cross")
                foreach (var covered in run.Covered)
                    at.Add(covered.Span.Start);
        return at;
    }

    // A third or a second stacked under C3 (MIDI 48) muddies — the low interval limit — in this many
    // of a part's chords (owner's trial 2026-10-30: a rock guitar's E chord `<e, gis b>`, E2 G♯2 B2).
    private const int LowThirdCeiling = 48, LowChordsFewest = 4;

    // A band's chord instruments striking a chord in fewer of their bars than this: nobody plays them.
    private const double NoChordsShare = 0.1;

    /// <summary>A part's chords with a third or a second under C3.</summary>
    private static IEnumerable<CompositionFinding> LowChords(MidiFile midi, List<int> barList, int fifths, IReadOnlyList<PartDeclarationSyntax> parts)
    {
        // Not an acoustic guitar's (or a ukulele's, a banjo's, a mandolin's): its open-position
        // shapes — G 320003, a B minor barre — put a third on the low strings and are how the
        // instrument plays its chords; on a clean plucked sound they ring. The rule is a
        // DISTORTED guitar's and a keyboard's (grammar evaluation 3, 2026-11-13: a fingerstyle
        // piece's second guitar was told "62 chords … mud", a [mistake]).
        var plucked = parts.Where(p => InstrumentOf(p) is var i && (i.StartsWith("guitar", System.StringComparison.Ordinal) || i is "ukulele" or "banjo" or "mandolin")
                && !RoleOf(p).Electric)
            .Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        foreach (var part in midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Pitch)))
            .GroupBy(n => n.Part))
        {
            if (plucked.Contains(part.Key))
                continue;
            var muddy = part.GroupBy(n => n.StartTick).Select(g => (Tick: g.Key, Pitches: g.Select(n => n.Pitch).Distinct().OrderBy(p => p).ToList()))
                .Where(c => c.Pitches.Count >= 2 && c.Pitches.Zip(c.Pitches.Skip(1)).Any(p => p.Second - p.First <= 4 && p.First < LowThirdCeiling))
                .ToList();
            if (muddy.Count < LowChordsFewest)
                continue;
            var first = muddy[0];
            yield return new("voicing.low-chords", $"{part.Key}: {muddy.Count} chords stack a third or a second below C3 ("
                + $"{string.Join(" ", first.Pitches.Select(p => PartRanges.SpelledFromPitch(p, fifths)))} in bar {barList.Count(b => b <= first.Tick)} first, "
                + "as the form plays them) — so low, close notes are mud: voice it open, the root and fifth below (a power chord) "
                + "and the third an octave or more higher.") { Parts = [part.Key], Bars = [barList.Count(b => b <= first.Tick)] };
        }
    }

    // A chord of this many notes or more on a distorted sound, in half of a part's chords, of this many
    // (owner's report 2026-11-01: `Downloads/Redline.lys`, an overdriven guitar in `<e, e b e' b'>` —
    // the voicing tool's first E5 shape, 07x457 — from start to end).
    private const int ThickChordNotes = 4, ThickChordsFewest = 8;
    private const double ThickChordsShare = 0.5;

    /// <summary>A part on a distorted sound (<see cref="ChordVoicingFinder.IsDistorted"/>) striking
    /// full chords: distortion blurs them; two or three notes — a power chord — ring clear.</summary>
    private static IEnumerable<CompositionFinding> ThickChordsOnADistortedSound(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts,
        List<int> barList, int fifths)
    {
        foreach (var part in parts)
        {
            string sound = PropOf(part, "midiInstrument");
            if (!ChordVoicingFinder.IsDistorted(sound))
                continue;
            var chords = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name) == part.Name.Text))
                .GroupBy(n => n.StartTick).Select(g => (Tick: g.Key, Pitches: g.Select(n => n.Pitch).Distinct().OrderBy(p => p).ToList()))
                .Where(c => c.Pitches.Count >= 2).OrderBy(c => c.Tick).ToList();
            var thick = chords.Where(c => c.Pitches.Count >= ThickChordNotes).ToList();
            if (chords.Count < ThickChordsFewest || thick.Count < chords.Count * ThickChordsShare)
                continue;
            var first = thick[0];
            yield return new("voicing.thick-distorted", $"{part.Name.Text}, on a distorted sound ({sound}): {thick.Count} of its {chords.Count} chords are {ThickChordNotes} notes or more "
                + $"({string.Join(" ", first.Pitches.Select(p => PartRanges.SpelledFromPitch(p, fifths)))} in bar {barList.Count(b => b <= first.Tick)} first, "
                + "as the form plays them) — distortion blurs a full chord into a roar: strike two or three notes, the root and its fifth "
                + "with the octave above (a power chord; the voicing tool, given the sound, answers them first), and leave the full chord "
                + "to a clean sound or to one ringing chord at a close.") { Parts = [part.Name.Text], Bars = [barList.Count(b => b <= first.Tick)] };
        }
    }

    // A band's electric guitar: a chord of three notes or more whose lowest is under this (D3, the fourth
    // string open), not a power chord, this many times and in this share of its chords.
    private const int BandLowStringsTop = 50, BandLowChordsFewest = 8;
    private const double BandLowChordsShare = 1.0 / 3;

    /// <summary>An electric guitar in a band striking its chords on the low strings, where the bass is: a chord
    /// belongs on the upper strings, and a power chord may stay low (owner's report 2026-11-10:
    /// Zunda-to-Metan's clean guitar, `Bb2 F3 Bb3 D4 F4` and all six strings of G, fine for a song sung to one
    /// guitar and not in a band).</summary>
    private static IEnumerable<CompositionFinding> BandChordsOnLowStrings(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts,
        List<int> barList, int fifths)
    {
        if (!parts.Any(p => RoleOf(p).Drums) || !parts.Any(p => RoleOf(p).Bass))
            yield break;
        foreach (var part in parts.Where(p => !RoleOf(p).Bass
            && ElectricGuitarSoundRegex().IsMatch(PropOf(p, "midiInstrument"))))
        {
            var chords = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name) == part.Name.Text))
                .GroupBy(n => n.StartTick).Select(g => (Tick: g.Key, Pitches: g.Select(n => n.Pitch).Distinct().OrderBy(p => p).ToList()))
                .Where(c => c.Pitches.Count >= 3 && !c.Pitches.All(p => (p - c.Pitches[0]) % 12 is 0 or 7))
                .OrderBy(c => c.Tick).ToList();
            var low = chords.Where(c => c.Pitches[0] < BandLowStringsTop).ToList();
            if (low.Count < BandLowChordsFewest || low.Count < chords.Count * BandLowChordsShare)
                continue;
            int bar = barList.Count(b => b <= low[0].Tick);
            yield return new("voicing.band-low-chords", $"{part.Name.Text}: {low.Count} of its {chords.Count} chords reach below D3 ("
                + $"{string.Join(" ", low[0].Pitches.Select(p => PartRanges.SpelledFromPitch(p, fifths)))} in bar {bar} first, as the form plays them) — "
                + "in a band the low strings are the bass's, and a chord on them crowds it: play the chord on the upper strings, three or four notes from the "
                + "fourth string up (the voicing tool, given strings \"1-4\", answers them), and leave the low strings to a power chord, the root and its "
                + "fifth, on a distorted sound.") { Parts = [part.Name.Text], Bars = [bar] };
        }
    }

    private static bool IsVoicePreset(PartDeclarationSyntax part)
        => InstrumentOf(part) is "soprano" or "alto" or "tenor" or "baritone" or "voice-bass";

    /// <summary>A voice preset's place in a choir, the higher voice the larger number.</summary>
    private static int VoiceHeight(string preset) => preset switch
    {
        "soprano" => 4, "alto" => 3, "tenor" => 2, "baritone" => 1, _ => 0,
    };

    // Two singers in octaves for this many moves, and this share of the moves they make together
    // (owner's review 2026-11-01: 風のひかり, alto and men, 17 times — three parts that sounded two).
    private const int ParallelOctavesFewest = 8;
    private const double ParallelOctavesShare = 0.1;

    // A lower singer over the part above it this often: a crossing here and there is a voice's own
    // right; this many says the two are in one register.
    private const int CrossingsFewest = 8;
    private const double CrossingsShare = 0.1;

    // An inner singer with fewer steps than this among its moves, over this many moves: a chord's
    // tones in turn, not a line to sing (風のひかり's alto: 17 of 133).
    private const double InnerLineStepShare = 0.25;
    private const int InnerLineFewestMoves = 16;

    // How much of a choir's parallels a finding names: the pairs, and each pair's bars.
    private const int ParallelsPairsNamed = 6, ParallelsBarsNamed = 8;

    /// <summary>Where the notes marked <c>unis.</c> start (<c>@text("unis.")</c>, "unison", "a 2"): the page's own word
    /// that the voices sing one line from there.</summary>
    private static HashSet<int> MarkedUnison(SyntaxNode root)
        => root.DescendantNodes<MusicMarkSyntax>()
            .Where(m => Semantics.AnnotationValues.Text(m) is { } word
                && UnisonWordRegex().IsMatch(word))
            .Select(m => m.Parent?.Span.Start ?? -1).ToHashSet();

    /// <summary>
    /// The stretches two singers sing as one because the page says so: from a note marked <c>unis.</c> in
    /// either part, where the two are in unison or octaves, until they part. Doubling there is the
    /// arrangement's texture, not two lines that fell together (grammar evaluation 4, 2026-11-13: a
    /// choral arrangement's verse, soprano and alto marked "unis.", was told of parallel unisons in each
    /// of its bars and of "two parts singing one line").
    /// </summary>
    private static List<(int From, int To)> UnisonPassages(MidiFile midi, HashSet<int> marked, string a, string b)
    {
        var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && !n.IsGrace && (n.Part ?? t.Name) is var p && (p == a || p == b))
            .Select(n => (Part: n.Part ?? t.Name, Note: n))).ToList();
        var starts = notes.Where(n => marked.Contains(n.Note.SourcePos)).Select(n => n.Note.StartTick).ToHashSet();
        var spans = new List<(int From, int To)>();
        if (starts.Count == 0)
            return spans;
        int? At(string part, int t) => notes.Where(n => n.Part == part && n.Note.StartTick <= t && t < n.Note.StartTick + n.Note.DurationTicks)
            .Select(n => (int?)n.Note.Pitch).Max();
        int from = -1;
        foreach (int t in notes.Select(n => n.Note.StartTick).Distinct().Order())
        {
            bool apart = At(a, t) is { } x && At(b, t) is { } y && (x - y) % 12 != 0;
            if (from >= 0 && apart)
            {
                spans.Add((from, t));
                from = -1;
            }
            if (from < 0 && !apart && starts.Contains(t))
                from = t;
        }
        if (from >= 0)
            spans.Add((from, int.MaxValue));
        return spans;
    }

    /// <summary>
    /// A choir's parallel fifths and octaves, with no <c>check voiceLeading</c> line to ask for them
    /// (owner's review 2026-11-02: an eight-bar hymn had six; so did every one of 12 choirs, 4 to 80
    /// of them, and two singers' doubling is read only from eight up). Read with
    /// <see cref="Semantics.VoiceLeadingValidator"/>, from three voices in a <c>choirStaff</c>.
    /// </summary>
    private static IEnumerable<CompositionFinding> ChoirParallels(SyntaxTree tree, MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts,
        SyntaxNode? score, List<int> barList, HashSet<int> unison)
    {
        if (score == null)
            yield break;
        var singers = parts.Where(IsVoicePreset).Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        foreach (var choir in score.DescendantNodes<GrandStaffRenderSyntax>().Where(g => g.GrandStaffKeyword.Text == "choirStaff"))
        {
            var voices = choir.DescendantNodes<StaffRenderSyntax>().Select(s => s.PartToken?.Text).OfType<string>().Where(singers.Contains).Distinct().ToList();
            if (voices.Count < 3)
                continue;
            var parallels = Semantics.VoiceLeadingValidator.ParallelsIn(tree, midi, voices);
            // Not the octaves and unisons of a passage marked unis. (UnisonPassages).
            var meant = new Dictionary<(string, string), List<(int From, int To)>>();
            parallels.RemoveAll(x => x.Kind != "fifths"
                && (meant.TryGetValue((x.Upper, x.Lower), out var spans) ? spans : meant[(x.Upper, x.Lower)] = UnisonPassages(midi, unison, x.Upper, x.Lower))
                    .Any(s => s.From <= x.Tick && x.Tick < s.To));
            if (parallels.Count == 0)
                continue;
            int BarOf(int tick) => barList.Count(b => b <= tick);
            var pairs = parallels.GroupBy(x => (x.Upper, x.Lower, x.Kind)).OrderBy(g => g.Min(x => x.Tick)).ToList();
            string where = string.Join("; ", pairs.Take(ParallelsPairsNamed).Select(g =>
            {
                var at = g.Select(x => BarOf(x.Tick)).Distinct().Order().ToList();
                string list = string.Join(", ", at.Take(ParallelsBarsNamed)) + (at.Count > ParallelsBarsNamed ? ", …" : "");
                return $"{g.Key.Upper} and {g.Key.Lower} in {g.Key.Kind}, {(at.Count == 1 ? "bar" : "bars")} {list}";
            })) + (pairs.Count > ParallelsPairsNamed ? "; …" : "");
            yield return new("singers.parallels", $"Parallel fifths, octaves or unisons between the voices ({where}, as the form plays them): where two voices stand a perfect fifth "
                + "or octave apart and both move to the same again, the ear hears one line and not two. Move one of them the other way, note for note: a voice held long to get out of them is no line, and has no notes for the words "
                // Owner's review 2026-11-02: told "or hold a common tone", a hymn's bass went to one whole note a bar.
                + "— unless a style that moves in parallel is meant, as in folk or pop harmony: then keep it.")
            { Parts = voices, Bars = [.. parallels.Select(x => BarOf(x.Tick)).Distinct().Order()] };
        }
    }

    /// <summary>The singers' parts read against each other: a pair doubling at the octave, and an
    /// inner part that leaps from chord tone to chord tone. A choir's lines; a band's or an
    /// orchestra's parts double and leap by right, so only the voice presets are read.</summary>
    private static IEnumerable<CompositionFinding> SingersLines(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts, IReadOnlyList<string> scoreOrder, int fifths, HashSet<int> unison)
    {
        var voices = parts.Where(IsVoicePreset).Select(p => p.Name.Text).ToList();
        // Top to bottom as the score stacks them, the order a choir's parts are meant in; a part
        // the score does not place comes after, in declared order.
        var singers = scoreOrder.Where(voices.Contains).Distinct().Concat(voices.Where(v => !scoreOrder.Contains(v))).ToList();
        if (singers.Count < 2)
            yield break;
        var lines = singers.ToDictionary(s => s, s => midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && !n.IsGrace && (n.Part ?? t.Name) == s))
            .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Select(g => (Start: g.Key, End: g.Max(n => n.StartTick + n.DurationTicks), Pitch: g.Max(n => n.Pitch))).ToList());
        // The note a line sings at t: the LAST one begun by then that still sounds. The first
        // was read until 2026-11-13, and a note held past the next one's start — a fermata's
        // hold — stood in for it: a closing chord was reported by the chord before it ("D5 over
        // D4" where the voices end on B♭4 and E♭4; grammar evaluation 3).
        static int? At(List<(int Start, int End, int Pitch)> line, int t)
        {
            int? sounding = null;
            foreach (var n in line)
            {
                if (n.Start > t)
                    break;
                if (n.End > t)
                    sounding = n.Pitch;
            }
            return sounding;
        }
        // Two parts the score stacks against their voices — a baritone soloist over the women's
        // chorus — are no pair to cross: the lower staff's voice is the higher one by nature
        // (the same finding: "women stands above bar at 28 of the 28 moments", a [mistake]).
        var presetOf = parts.Where(IsVoicePreset).GroupBy(p => p.Name.Text).ToDictionary(g => g.Key, g => VoiceHeight(InstrumentOf(g.First())));
        bool StackedByVoice(int upper, int lower) => presetOf[singers[upper]] >= presetOf[singers[lower]];
        for (int i = 0; i < singers.Count; i++)
            for (int j = i + 1; j < singers.Count; j++)
            {
                var (a, b) = (lines[singers[i]], lines[singers[j]]);
                var times = a.Select(n => n.Start).Concat(b.Select(n => n.Start)).Distinct().Order().ToList();
                var meant = UnisonPassages(midi, unison, singers[i], singers[j]);
                int moves = 0, octaves = 0;
                for (int k = 1; k < times.Count; k++)
                {
                    // A passage marked unis. is one line by the page's own word: not a move the two make together.
                    if (meant.Any(s => s.From <= times[k - 1] && times[k] < s.To))
                        continue;
                    if (At(a, times[k - 1]) is not { } a0 || At(b, times[k - 1]) is not { } b0
                        || At(a, times[k]) is not { } a1 || At(b, times[k]) is not { } b1 || a0 == a1 || b0 == b1)
                        continue;
                    moves++;
                    if ((a0 - b0) % 12 == 0 && (a1 - b1) % 12 == 0 && a1 - a0 == b1 - b0)
                        octaves++;
                }
                if (octaves >= ParallelOctavesFewest && octaves >= moves * ParallelOctavesShare)
                    yield return new("singers.octaves", $"{singers[i]} and {singers[j]} move in octaves or unison {octaves} times of the {moves} they move together — two parts singing one line: "
                        + "give each its own, one holding or moving by step while the other moves — unless a passage in octaves is meant, "
                        + "a line the voices sing as one for its strength: then keep it.") { Parts = [singers[i], singers[j]], Count = octaves, Of = moves };
            }
        // A lower part standing over the one above it (owner's review 2026-11-01: 夢の先へ, the men in
        // a tenor's range above the alto, 33 crossings).
        for (int i = 0; i + 1 < singers.Count; i++)
        {
            var (upper, lower) = (lines[singers[i]], lines[singers[i + 1]]);
            var times = upper.Select(n => n.Start).Concat(lower.Select(n => n.Start)).Distinct().Order().ToList();
            int together = 0, crossed = 0;
            foreach (int t in times)
                if (At(upper, t) is { } u && At(lower, t) is { } l)
                {
                    together++;
                    if (l > u)
                        crossed++;
                }
            if (crossed >= CrossingsFewest && crossed >= together * CrossingsShare && StackedByVoice(i, i + 1))
                yield return new("singers.crossed", $"{singers[i + 1]} stands above {singers[i]} at {crossed} of the {together} moments they sing together — the parts cross, and neither "
                    + "is heard as its own line: keep each voice in its own register, the lower part below, with an instrument whose range lies there.") { Parts = [singers[i + 1], singers[i]] };
        }
        // …and on the last chord, where one crossing is one too many (owner's review 2026-11-01:
        // ひかりをつないで closed with the soprano's E4 under the alto's G♯4).
        if (lines.Values.Any(l => l.Count > 0))
        {
            int lastOnset = lines.Values.Where(l => l.Count > 0).Max(l => l[^1].Start);
            for (int i = 0; i + 1 < singers.Count; i++)
                if (At(lines[singers[i]], lastOnset) is { } u && At(lines[singers[i + 1]], lastOnset) is { } l && l > u && StackedByVoice(i, i + 1))
                    yield return new("singers.crossed-at-end", $"{singers[i + 1]} ends above {singers[i]} on the last chord ({PartRanges.SpelledFromPitch(l, fifths)} over "
                        + $"{PartRanges.SpelledFromPitch(u, fifths)}) — the closing chord is where the voices are heard most plainly: an octave mark "
                        + "slipped? Check the section's first note, which is read afresh, and give each part its place in the chord.") { Parts = [singers[i + 1], singers[i]] };
        }
        // The inner singers: neither the top nor the bottom of the stack.
        foreach (var s in singers.Skip(1).Take(singers.Count - 2))
        {
            var pitches = lines[s].Select(n => n.Pitch).ToList();
            var moved = pitches.Zip(pitches.Skip(1), (x, y) => System.Math.Abs(x - y)).Where(d => d > 0).ToList();
            int steps = moved.Count(d => d <= 2);
            if (moved.Count >= InnerLineFewestMoves && steps < moved.Count * InnerLineStepShare)
                yield return new("singers.inner-leaps", $"{s}: only {steps} of its {moved.Count} moves are steps — it goes from chord tone to chord tone, which a singer cannot hold in the ear: "
                    + "an inner voice is a line of its own, by step where it can, keeping a common tone from chord to chord.") { Parts = [s] };
        }
    }

    // A piano under voices holding this share of its bars, of this many at least.
    private const double TuneUnderChordsShare = 0.5;
    private const int TuneUnderChordsFewestBars = 8;

    /// <summary>A part written in voices whose tune stands under its own chords: the highest voice
    /// of single notes, and in half its bars or more another voice's chord reaching over it. What
    /// the ear takes for the tune is the top. Owner's review 2026-11-01 (喫茶店の夕暮れ, a solo guitar's
    /// G♯4 under its own Emaj7 topped by D♯5).</summary>
    private static IEnumerable<CompositionFinding> TuneUnderItsChords(MidiFile midi, List<int> barList)
    {
        var byPart = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && !n.IsGrace).Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.Pitch)))
            .GroupBy(n => n.Part);
        foreach (var part in byPart)
        {
            var voices = part.GroupBy(n => n.Voice).ToList();
            if (voices.Count < 2)
                continue;
            // A voice of single notes, three onsets in four, the highest of them on average.
            var lines = voices.Where(v =>
            {
                var onsets = v.GroupBy(n => n.StartTick).ToList();
                return onsets.Count(g => g.Count() == 1) * 4 >= onsets.Count * 3;
            }).ToList();
            if (lines.Count == 0)
                continue;
            var tune = lines.OrderByDescending(v => v.Average(n => n.Pitch)).First();
            // A line under the chords is their bass (LineVoices), and the chords cannot bury it.
            if (VoiceIsUnderChords(tune.Select(n => (n.StartTick, n.Pitch)),
                    voices.Where(v => v.Key != tune.Key).Select(v => v.Select(n => (n.StartTick, n.Pitch)))))
                continue;
            // The other voices' chords.
            var chords = voices.Where(v => v.Key != tune.Key).SelectMany(v => v.GroupBy(n => n.StartTick))
                .Where(g => g.Count() >= 2).Select(g => (Start: g.Key, Top: g.Max(n => n.Pitch))).ToList();
            int bars = 0, under = 0;
            for (int b = 0; b + 1 < barList.Count; b++)
            {
                int from = barList[b], to = barList[b + 1];
                var mine = tune.Where(n => n.StartTick >= from && n.StartTick < to).ToList();
                var theirs = chords.Where(c => c.Start >= from && c.Start < to).ToList();
                if (mine.Count == 0 || theirs.Count == 0)
                    continue;
                bars++;
                if (theirs.Max(c => c.Top) > mine.Max(n => n.Pitch))
                    under++;
            }
            if (bars >= TuneUnderChordsFewestBars && under >= bars * TuneUnderChordsShare)
                yield return new("tune.under-chords", $"{part.Key}: in {under} of its {bars} bars with a tune and chords, a chord reaches over the tune — the ear takes the top for the tune, and the "
                    + "one written is buried: keep the chords' top note under it, or give the tune the top of the chord — unless an inner melody is meant: then keep it.") { Parts = [part.Key] };
        }
    }

    private const double PianoHoldsShare = 0.75;
    private const int PianoHoldsFewestBars = 8;

    /// <summary>A piano under singers doing nothing but hold: its right hand striking chords alone,
    /// its left a bass note or two a bar. Owner's review 2026-11-01 (ひかりの道): the right hand's
    /// chords on G3–F4 from the first bar to the last, the left hand's roots beneath.</summary>
    private static IEnumerable<CompositionFinding> PianoHolds(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts, List<int> barList, IReadOnlySet<string> sung)
    {
        if (sung.Count == 0
            || parts.FirstOrDefault(p => InstrumentOf(p) == "piano-right") is not { } right
            || parts.FirstOrDefault(p => InstrumentOf(p) == "piano-left") is not { } left)
            yield break;
        List<(int StartTick, int Pitch)> Notes(PartDeclarationSyntax p) => midi.Tracks.SelectMany(t => t.Notes
            .Where(n => n.Channel != 9 && (n.Part ?? t.Name) == p.Name.Text)).Select(n => (n.StartTick, n.Pitch)).ToList();
        var (rh, lh) = (Notes(right), Notes(left));
        int played = 0, held = 0;
        for (int b = 0; b + 1 < barList.Count; b++)
        {
            int from = barList[b], to = barList[b + 1];
            var r = rh.Where(n => n.StartTick >= from && n.StartTick < to).GroupBy(n => n.StartTick).ToList();
            int leftOnsets = lh.Where(n => n.StartTick >= from && n.StartTick < to).Select(n => n.StartTick).Distinct().Count();
            if (r.Count == 0 && leftOnsets == 0)
                continue;
            played++;
            if (r.All(g => g.Select(n => n.Pitch).Distinct().Count() >= 2) && leftOnsets <= 2)
                held++;
        }
        if (played >= PianoHoldsFewestBars && held >= played * PianoHoldsShare)
            yield return new("piano.holds", $"{right.Name.Text}, {left.Name.Text}: in {held} of its {played} bars the piano only holds — chords in the right hand, a bass note or two in the left: "
                + "an accompaniment moves the song on: broken chords or a flowing figure under the verse, more of it in the chorus, a line of its own "
                + "where the voices rest — unless a chorale's plain chords are meant: then keep it.") { Parts = [right.Name.Text, left.Name.Text] };
    }

    // Bars in a row a voice sings with no word under them before it is said.
    private const int WordlessFewestBars = 2;

    /// <summary>A sung piece's voices singing with no word in the bar: an introduction written for
    /// the voices, which belongs to an instrument. Owner's review 2026-11-01 (風のひかり: the men
    /// alone for two bars, then all three, four bars with no words). Bars where the song has words in any part are
    /// words the voices share, as a hymn's one verse does.</summary>
    /// <remarks>Read from the sections, not from the MIDI's lyric events: those carry no
    /// <c>verse N { }</c>, and a song's second verse read as bars with no words.</remarks>
    private static IEnumerable<CompositionFinding> BarsWithoutWords(MidiFile midi, SyntaxNode root, IReadOnlyList<PartDeclarationSyntax> parts, List<int> barList, IReadOnlySet<string> sung)
    {
        if (sung.Count == 0)
            yield break;
        // The sections some lyrics track writes words in: a `lyrics` block in the section, or a
        // `section` in the lyrics block. A track written with no sections sings them all.
        var worded = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var block in root.DescendantNodes<LyricsBlockSyntax>())
        {
            var inner = block.DescendantNodes<SectionDeclarationSyntax>().ToList();
            SyntaxNode? up = block.Parent;
            while (up is not null and not SectionDeclarationSyntax)
                up = up.Parent;
            if (up is SectionDeclarationSyntax outer)
                worded.Add(outer.Name.Text);
            else if (inner.Count == 0)
                yield break;
            foreach (var s in inner)
                worded.Add(s.Name.Text);
        }
        var singers = parts.Where(IsVoicePreset).Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        var onsets = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && singers.Contains(n.Part ?? t.Name))).Select(n => n.StartTick).Distinct().ToList();
        var starts = midi.SectionStarts.ToList();
        var wordless = new List<int>();
        var names = new List<string>();
        for (int i = 0; i < starts.Count; i++)
        {
            if (worded.Contains(starts[i].Value))
                continue;
            int end = i + 1 < starts.Count ? starts[i + 1].Key : midi.EndTick;
            bool any = false;
            for (int b = 0; b + 1 < barList.Count; b++)
                if (barList[b] >= starts[i].Key && barList[b] < end && onsets.Any(t => t >= barList[b] && t < barList[b + 1]))
                {
                    wordless.Add(b);
                    any = true;
                }
            if (any && !names.Contains(starts[i].Value))
                names.Add(starts[i].Value);
        }
        if (wordless.Count < WordlessFewestBars)
            yield break;
        yield return new("singers.no-words", $"The voices sing {wordless.Count} bars with no words ({string.Join(", ", names)}) — a voice sings words: give an introduction or an "
            + "ending to an instrument, or write the words — unless a vocalise, a hum or an ah is meant: then keep it.");
    }

    // A singer with no rest in this many bars in a row (owner's review 2026-11-01: 帰り道の灯り sang
    // its 48 bars from the first note to the last without one, nearly every phrase's end a quarter
    // note). A bar is sung through when the part's notes cover it from its start to its end with no
    // gap; the run is counted as the form plays the bars.
    private const int NoBreathFewestBars = 16;

    /// <summary>A voice part — a voice preset, or a part a lyrics track sings — singing
    /// <see cref="NoBreathFewestBars"/> bars or more in a row without a rest.</summary>
    private static IEnumerable<CompositionFinding> NoBreath(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts, List<int> bars, IReadOnlySet<string> sung)
    {
        // `bars`: the bar starts from tick 0, the piece's end the last of them.
        if (bars.Count < 2)
            yield break;
        var winds = new List<(string Name, int Bars, int Start)>();
        foreach (var part in parts)
        {
            string name = part.Name.Text;
            bool singer = sung.Contains(name) || InstrumentOf(part) is "soprano" or "alto" or "tenor" or "baritone" or "voice-bass";
            // A wind or brass player breathes as a singer does (owner's trials 2026-11-07: two wind
            // quintets' clarinets rocked in eighths from the first bar to the last, their horns and
            // bassoons 23 bars with no rest; the guide's "no part plays every bar").
            if (!singer && !Breathing.Contains(InstrumentOf(part)))
                continue;
            var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name) == name))
                .Select(n => (Start: n.StartTick, End: n.StartTick + n.DurationTicks, Breath: n.BreathAfter)).OrderBy(n => n.Start).ToList();
            if (notes.Count == 0)
                continue;
            // The longest run of bars sung through. A written breath (`@breath`, `@caesura`) is a
            // place to breathe as a rest is: the bar its note ends in is not sung through. Until
            // 2026-11-12 only a rest counted, and a choir anthem with a breath mark at each phrase's
            // end was told its sopranos sang 54 bars without one (grammar evaluation 2, anthem.lys).
            int run = 0, runStart = -1, best = 0, bestStart = -1;
            for (int b = 0; b + 1 < bars.Count; b++)
            {
                int cursor = bars[b];
                bool breath = false;
                foreach (var n in notes)
                {
                    breath |= n.Breath && n.End > bars[b] && n.End <= bars[b + 1];
                    if (n.End <= cursor || n.Start >= bars[b + 1])
                        continue;
                    if (n.Start > cursor)
                        break;
                    cursor = System.Math.Max(cursor, n.End);
                }
                if (cursor >= bars[b + 1] && !breath)
                {
                    if (run == 0)
                        runStart = b;
                    run++;
                    if (run > best)
                        (best, bestStart) = (run, runStart);
                }
                else
                    run = 0;
            }
            if (best >= NoBreathFewestBars && singer)
                yield return new("singers.no-breath", $"{name}: sings {best} bars in a row without a rest (bars {bestStart + 1}–{bestStart + best}, as the form plays them) — "
                    + "a singer breathes: a line of words is a phrase, and each phrase ends on a longer note with a rest after it; "
                    + "a comma in the words is a breath in the line.") { Parts = [name], Bars = [.. Enumerable.Range(bestStart + 1, best)] };
            else if (best >= NoBreathFewestBars)
                winds.Add((name, best, bestStart));
        }
        // The winds told together: a quintet's five players are one finding, not five.
        if (winds.Count > 0)
            yield return new("winds.no-breath", $"{string.Join(", ", winds.Select(w => $"{w.Name} plays {w.Bars} bars (bars {w.Start + 1}–{w.Start + w.Bars})"))} "
                + "in a row without a rest, as the form plays them — a wind player breathes: a rest between the phrases, a beat or more "
                + "every four or eight bars, or another part taking the figure or the held note while this one rests.")
            { Parts = [.. winds.Select(w => w.Name)], Bars = [.. winds.SelectMany(w => Enumerable.Range(w.Start + 1, w.Bars)).Distinct().Order()] };
    }

    // ---- The tune's shape across the song (owner's review 2026-11-01: 夜明けのうた — every one of its 13
    // two-bar phrases in the rhythm `8 8 4 2 | 4 2 r4`, the chorus opening with the verse's first
    // phrase note for note, the song's highest note spent in bar 3 and the chorus climbing no higher).
    // The bar-by-bar readings above are blind to all three: a two-bar formula splits into two bar
    // rhythms, each in half the bars.

    // A phrase of this many bars (two, then four) in one rhythm through this share of the phrases, of
    // this many at least.
    private static readonly int[] PhraseLengths = [2, 4];
    private const int PhraseFormulaFewestPhrases = 6;
    private const double PhraseFormulaShare = 0.75;

    /// <summary>The melody's phrases — two bars, else four, counted from each section's first bar as
    /// the form first plays it — mostly in one rhythm, read as the onsets' places over the whole
    /// phrase. Said once, for the shorter phrase that shows it.</summary>
    private static IEnumerable<CompositionFinding> PhraseFormula(MidiFile midi, string tune, IReadOnlyList<(int Start, int Length)> onsets, List<int> barList, bool band)
    {
        foreach (int length in PhraseLengths)
        {
            var phrases = new List<string>();
            foreach (var (start, end) in PhraseWindows(midi, barList, length))
            {
                var mine = onsets.Where(o => o.Start >= start && o.Start < end).Select(o => o.Start - start).ToList();
                if (mine.Count > 0)   // a phrase of rests (an intro's) is no phrase
                    phrases.Add(string.Join(",", mine));
            }
            if (phrases.Count < PhraseFormulaFewestPhrases)
                continue;
            var common = phrases.GroupBy(p => p).OrderByDescending(g => g.Count()).First();
            if (common.Count() >= phrases.Count * PhraseFormulaShare)
            {
                yield return new("phrase.formula", $"{tune}, the melody: {common.Count()} of its {phrases.Count} {length}-bar phrases have the same rhythm — one formula "
                    + "poured into every phrase, verse and chorus alike: give the chorus's hook a rhythm of its own and the verse another, "
                    + "and let a phrase end otherwise than the one before (a note held over the bar line, an upbeat into the next, "
                    + "the breath in another place)" + (band ? BandTuneSings : EvenPaceKept)) { Parts = [tune] };
                yield break;
            }
        }
    }

    /// <summary>The phrase windows of <paramref name="length"/> bars — counted from each section's
    /// first bar as the form first plays it — as (start tick, end tick).</summary>
    private static List<(int Start, int End)> PhraseWindows(MidiFile midi, List<int> barList, int length)
    {
        var windows = new List<(int, int)>();
        foreach (var (_, start, end) in PlayedSpans(midi))
        {
            int first = barList.IndexOf(start);
            if (first < 0)
                continue;
            for (int i = first; i + length < barList.Count && barList[i + length] <= end; i += length)
                windows.Add((barList[i], barList[i + length]));
        }
        return windows;
    }

    /// <summary>The melody's four-bar phrases with each bar mostly in one rhythm for its place in
    /// the phrase: the phrase's second bars alike, its third bars alike… Owner's review 2026-11-01
    /// (風の道): 21 of 24 bars, while the whole phrases agreed in 4 of 6 and the two-bar ones split
    /// into two rhythms of half each, so <see cref="PhraseFormula"/> said nothing.</summary>
    private static IEnumerable<CompositionFinding> PhrasePositions(MidiFile midi, string tune, IReadOnlyList<(int Start, int Length)> onsets, List<int> barList, bool band)
    {
        const int length = 4;
        var phrases = new List<string[]>();
        foreach (var (start, _) in PhraseWindows(midi, barList, length))
        {
            int first = barList.IndexOf(start);
            var bars = Enumerable.Range(0, length).Select(k => string.Join(",", onsets
                .Where(o => o.Start >= barList[first + k] && o.Start < barList[first + k + 1])
                .Select(o => o.Start - barList[first + k]))).ToArray();
            if (bars.Any(b => b.Length > 0))
                phrases.Add(bars);
        }
        if (phrases.Count < PhraseFormulaFewestPhrases)
            yield break;
        int same = Enumerable.Range(0, length).Sum(k => phrases.GroupBy(p => p[k]).Max(g => g.Count()));
        int total = length * phrases.Count;
        if (same >= total * PhraseFormulaShare)
            yield return new("phrase.positions", $"{tune}, the melody: its {phrases.Count} four-bar phrases keep one rhythm for each bar's place in the phrase ({same} of "
                + $"{total} bars) — every section sings the same four bars of rhythm: let the chorus and the bridge move differently from the "
                + "verse, the long notes and the breaths falling in other places" + (band ? BandTuneSings : EvenPaceKept)) { Parts = [tune] };
    }

    /// <summary>A song's chorus sung three times or more, the last as the first. Named again in the
    /// form is how a chorus returns, and the second time is that; a song's last chorus is where it
    /// arrives. Owner's review 2026-11-01 (風の道).</summary>
    private static IEnumerable<CompositionFinding> LastChorusUnchanged(MidiFile midi, string tune)
    {
        if (ChorusOf(midi) is not { } chorus)
            yield break;
        int plays = midi.SectionStarts.Count(s => s.Value == chorus.Name);
        if (plays >= 3)
            yield return new("chorus.last-unchanged", $"{tune}, the melody: the chorus ({chorus.Name}) is sung {plays} times, the last as the first — the last chorus is where the "
                + "song arrives: make it a section of its own with something the listener hears, its hook higher, a held note, a new "
                + "ending — unless the song means to close as it began: then keep it.") { Parts = [tune] };
    }

    /// <summary>The melody's two-bar phrases mostly ending the same way — the last two notes at
    /// the same places from the phrase's end, the last the same length (a rest after it shows in
    /// the places). Owner's review 2026-11-01: a song whose every phrase closed `… 4 r8`, its
    /// phrases otherwise varied.</summary>
    private static IEnumerable<CompositionFinding> PhraseEndings(MidiFile midi, string tune, IReadOnlyList<(int Start, int Length)> onsets, List<int> barList, bool band)
    {
        var endings = new List<string>();
        foreach (var (start, end) in PhraseWindows(midi, barList, 2))
        {
            var mine = onsets.Where(o => o.Start >= start && o.Start < end).OrderBy(o => o.Start).ToList();
            if (mine.Count < 2)
                continue;
            endings.Add($"{end - mine[^2].Start},{end - mine[^1].Start},{mine[^1].Length}");
        }
        if (endings.Count < PhraseFormulaFewestPhrases)
            yield break;
        var common = endings.GroupBy(e => e).OrderByDescending(g => g.Count()).First();
        if (common.Count() >= endings.Count * PhraseFormulaShare)
            yield return new("phrase.endings", $"{tune}, the melody: {common.Count()} of its {endings.Count} phrases end the same way (the last two notes at the same "
                + "places, the same rest after them) — one closing gesture for every line: end some lines on a note held into the next "
                + "bar, some on an upbeat into the next line, some with no breath at all, and let the chorus's last line close otherwise "
                + "than the verse's" + (band ? BandTuneSings : EvenPaceKept)) { Parts = [tune] };
    }

    // A section's closing figure: the first this many single notes of its last bar, as intervals from
    // the first; the same in more than half of this many sections or more.
    private const int ClosingFigureNotes = 4, ClosingFigureFewestSections = 4;

    /// <summary>A song's sections closing on one figure — the same intervals opening the last bar of
    /// most of them (owner's review 2026-11-01: a verse, a chorus and a second verse all closing
    /// `cis8 b'4 ais8 gis8 …`, the tune built of two licks).</summary>
    private static IEnumerable<CompositionFinding> OneClosingFigure(MidiFile midi, string tune, IReadOnlyList<(int StartTick, int DurationTicks, int Pitch)> notes,
        List<int> barList, int fifths)
    {
        var closes = new List<(string Name, string Figure, int Bar, List<int> Pitches)>();
        foreach (var (name, _, end) in PlayedSpans(midi))
        {
            int after = barList.IndexOf(end);
            if (after <= 0)
                continue;
            var mine = notes.Where(n => n.StartTick >= barList[after - 1] && n.StartTick < barList[after])
                .GroupBy(n => n.StartTick).Where(g => g.Count() == 1).OrderBy(g => g.Key).Select(g => g.First().Pitch).ToList();
            if (mine.Count < ClosingFigureNotes)
                continue;
            var head = mine.Take(ClosingFigureNotes).ToList();
            closes.Add((name, string.Join(",", head.Select(p => p - head[0])), after - 1, head));
        }
        if (closes.Count < ClosingFigureFewestSections)
            yield break;
        var common = closes.GroupBy(c => c.Figure).OrderByDescending(g => g.Count()).First();
        if (common.Count() * 2 <= closes.Count)
            yield break;
        var first = common.First();
        yield return new("phrase.closing-figure", $"{tune}, the melody: {common.Count()} of its {closes.Count} sections close on the same figure "
            + $"({string.Join(" ", first.Pitches.Select(p => PartRanges.SpelledFromPitch(p, fifths)))} in bar {first.Bar + 1} first, as the form plays "
            + $"them; {string.Join(", ", common.Select(c => c.Name))}) — one cadence lick for every section: let each close in its own way — "
            + "the verse's leads on, the chorus's lands, the bridge's opens the way back — unless the figure is the song's tag, meant to "
            + "return: then keep it.") { Parts = [tune], Bars = [first.Bar + 1] };
    }

    /// <summary>The chorus, by its name and the span of its first playing: a section named for it
    /// (chorus, sabi, refrain, hook), else the section the form plays most, of the ties the one that
    /// comes last. None when nothing is so named and nothing is played twice.</summary>
    private static (string Name, int Start, int End)? ChorusOf(MidiFile midi)
    {
        var spans = PlayedSpans(midi);
        if (spans.Count < 2)
            return null;
        var plays = midi.SectionStarts.GroupBy(s => s.Value).ToDictionary(g => g.Key, g => g.Count(), System.StringComparer.Ordinal);
        // A section NAMED the chorus is the chorus, however often it is sung: 風の… ひかりの道 sang
        // Chorus once and FinalChorus once and its Verse twice, and was told of its Verse's top
        // (owner's review 2026-11-01). Of several, the one sung most, then the first.
        var named = spans.Where(s => ChorusNameRegex().IsMatch(s.Name))
            .OrderByDescending(s => plays[s.Name]).ToList();
        if (named.Count > 0)
            return named[0];
        int most = plays.Values.Max();
        if (most < 2)
            return null;
        return spans.Last(s => plays[s.Name] == most);
    }

    /// <summary>The chorus opening with another section's first phrase — its first two bars the same
    /// notes at the same places. A chorus is the hook a song is remembered by.</summary>
    private static IEnumerable<CompositionFinding> ChorusOpensLikeAnother(MidiFile midi, string tune, IReadOnlyList<(int StartTick, int DurationTicks, int Pitch)> notes, List<int> barList)
    {
        if (ChorusOf(midi) is not { } chorus)
            yield break;
        string? Opening(int start, out int bar)
        {
            int b = bar = barList.IndexOf(start);
            if (b < 0 || b + 2 >= barList.Count)
                return null;
            var mine = notes.Where(n => n.StartTick >= barList[b] && n.StartTick < barList[b + 2]).Select(n => $"{n.StartTick - barList[b]}:{n.Pitch}").ToList();
            return mine.Count >= 3 ? string.Join(",", mine) : null;
        }
        if (Opening(chorus.Start, out int chorusBar) is not { } hook)
            yield break;
        // Another chorus (a FinalChorus) opens as the chorus does by right.
        // …and so does the chorus named again with a number, B and B2 (owner's trial 2026-11-08: a choir's
        // last chorus, B2, louder over a fuller piano, was told the chorus opened with its phrase).
        static string Stem(string name) => SectionNumberSuffixRegex().Replace(name, "").ToLowerInvariant();
        bool IsChorusName(string name) => Stem(name) == Stem(chorus.Name)
            || ChorusNameRegex().IsMatch(name);
        foreach (var (name, start, _) in PlayedSpans(midi))
        {
            if (name == chorus.Name || IsChorusName(name) || Opening(start, out int bar) != hook)
                continue;
            yield return new("chorus.opens-like-another", $"{tune}, the melody: the chorus ({chorus.Name}) opens with {name}'s first phrase, note for note (bars {bar + 1}–{bar + 2} "
                + $"and {chorusBar + 1}–{chorusBar + 2}, as the form plays them) — a chorus is the hook the song is remembered by: give it an "
                + "opening of its own, in another rhythm, from a higher note, with a leap the verse does not make.") { Parts = [tune], Bars = [bar + 1, bar + 2, chorusBar + 1, chorusBar + 2] };
            yield break;
        }
        // …or its first bar the same line at another octave (owner's review 2026-11-01, あしたの窓:
        // `r8 b'~ b' cis'' dis''` over the verse's `r8 b~ b cis' dis'`, the second bars apart).
        string? FirstBar(int start, out int bar)
        {
            int b = bar = barList.IndexOf(start);
            if (b < 0 || b + 1 >= barList.Count)
                return null;
            var mine = notes.Where(n => n.StartTick >= barList[b] && n.StartTick < barList[b + 1]).ToList();
            return mine.Count < 3 ? null
                : (mine[0].Pitch % 12) + ":" + string.Join(",", mine.Select(n => $"{n.StartTick - barList[b]}:{n.Pitch - mine[0].Pitch}"));
        }
        if (FirstBar(chorus.Start, out int chorusFirst) is not { } line)
            yield break;
        foreach (var (name, start, _) in PlayedSpans(midi))
        {
            if (name == chorus.Name || IsChorusName(name) || FirstBar(start, out int bar) != line)
                continue;
            yield return new("chorus.opens-like-another", $"{tune}, the melody: the chorus ({chorus.Name}) opens with the first bar of {name}, an octave apart or none (bars {bar + 1} "
                + $"and {chorusFirst + 1}, as the form plays them) — the same line sung higher is not a hook of its own: give the chorus "
                + "another rhythm and another shape from its first notes.") { Parts = [tune], Bars = [bar + 1, chorusFirst + 1] };
            yield break;
        }
    }

    // Three bars of four… a sung line's notes a bar the same for its place in the phrase: more of
    // them than a rhythm's three quarters, a count being a coarser likeness than a rhythm.
    private const double PhraseCountShare = 0.875;

    /// <summary>A sung tune's four-bar phrases with as many notes in each bar for its place in the
    /// phrase, line after line: the words cut to a mould rather than the notes set to the words.
    /// Owner's review 2026-11-01 (あしたの窓): 3, 3, 5, 2 notes in 31 of 32 bars, every word broken at
    /// the bar lines, the rhythms changed enough to pass <see cref="PhrasePositions"/>.</summary>
    private static IEnumerable<CompositionFinding> PhraseCounts(MidiFile midi, string tune, IReadOnlyList<(int Start, int Length)> onsets, List<int> barList)
    {
        const int length = 4;
        var phrases = new List<int[]>();
        foreach (var (start, _) in PhraseWindows(midi, barList, length))
        {
            int first = barList.IndexOf(start);
            var bars = Enumerable.Range(0, length)
                .Select(k => onsets.Count(o => o.Start >= barList[first + k] && o.Start < barList[first + k + 1])).ToArray();
            if (bars.Any(b => b > 0))
                phrases.Add(bars);
        }
        if (phrases.Count < PhraseFormulaFewestPhrases)
            yield break;
        var common = Enumerable.Range(0, length).Select(k => phrases.GroupBy(p => p[k]).OrderByDescending(g => g.Count()).First()).ToList();
        int same = common.Sum(g => g.Count());
        int total = length * phrases.Count;
        // One count in every bar is an even pace, which the note-value readings speak to.
        if (same >= total * PhraseCountShare && common.Select(g => g.Key).Distinct().Count() > 1)
            yield return new("phrase.note-counts", $"{tune}, the melody: its {phrases.Count} four-bar phrases keep the same number of notes in each bar's place "
                + $"({string.Join(", ", common.Select(g => g.Key))} notes, in {same} of {total} bars) — the words are being cut to one mould, whole "
                + "words broken at the bar lines: write each line as the sentence it is, and give it the notes its words need, some "
                + "lines long and some short.") { Parts = [tune] };
    }

    // A tune this long is read for where its peak comes.
    private const int PeakFewestNotes = 16;

    /// <summary>The melody's highest note spent in its first phrase (its first two bars sung) and never
    /// passed; else the chorus staying below the sections before it. A song climbs to its
    /// chorus.</summary>
    private static IEnumerable<CompositionFinding> PeakSpentEarly(MidiFile midi, string tune, IReadOnlyList<(int StartTick, int DurationTicks, int Pitch)> notes,
        List<int> barList, int fifths)
    {
        if (notes.Count < PeakFewestNotes)
            yield break;
        int top = notes.Max(n => n.Pitch);
        int topAt = notes.Where(n => n.Pitch == top).Min(n => n.StartTick);
        int firstBar = barList.Count(b => b <= notes[0].StartTick) - 1;
        int phraseEnd = barList[System.Math.Min(firstBar + 2, barList.Count - 1)];
        if (topAt < phraseEnd)
        {
            yield return new("melody.peak-early", $"{tune}, the melody: its highest note, {PartRanges.SpelledFromPitch(top, fifths)}, comes in its first phrase (bar "
                + $"{barList.Count(b => b <= topAt)}, as the form plays them) and is never passed — a song climbs: start the verse lower "
                + "and keep the top for the chorus's hook, or for the last chorus.") { Parts = [tune], Bars = [barList.Count(b => b <= topAt)] };
            yield break;
        }
        if (ChorusOf(midi) is not { } chorus)
            yield break;
        var before = notes.Where(n => n.StartTick < chorus.Start).ToList();
        var inChorus = notes.Where(n => n.StartTick >= chorus.Start && n.StartTick < chorus.End).ToList();
        if (before.Count == 0 || inChorus.Count == 0)
            yield break;
        int chorusTop = inChorus.Max(n => n.Pitch), beforeTop = before.Max(n => n.Pitch);
        // Below them, not level with them: a chorus reaching the verse's own peak is common in the
        // songs people write (owner's decision 2026-11-01, five of the samples told at the level).
        if (chorusTop < beforeTop)
            yield return new("chorus.below", $"{tune}, the melody: the chorus ({chorus.Name}) stays below the sections before it (its top "
                + $"{PartRanges.SpelledFromPitch(chorusTop, fifths)}, theirs {PartRanges.SpelledFromPitch(beforeTop, fifths)}) — the chorus is the "
                + "song's high ground: lift its hook to the verse's peak or above it.") { Parts = [tune] };
    }

    // One chord progression under the whole piece (owner's review 2026-11-01: a rock instrumental
    // ran Cm A♭ E♭ B♭ from its intro to its outro — the chorus began on the A♭, the bridge played
    // the loop at @p — and the sections were told apart by nothing but their drums). Read as the
    // lowest note sounding at each bar's start, a pitch class a bar: the loop is the longest
    // section's shortest period (two chords or more), and a section is on it when its bars walk
    // the loop from somewhere. Every section, or all but one of six or more (OneBeatFewestSections).
    private const int OneProgressionFewestSections = 3;

    /// <summary>The same chord progression in every section, its loop turned at most.</summary>
    private static IEnumerable<CompositionFinding> OneProgression(MidiFile midi, List<int> barList, int fifths)
    {
        var pitched = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9
            && !(n.Part ?? t.Name).EndsWith(" (chords)", System.StringComparison.Ordinal))).ToList();
        if (pitched.Count == 0)
            yield break;
        // The lowest note sounding at a bar's start: struck on it, or held across it; null where none.
        int? RootAt(int bar)
        {
            var sounding = pitched.Where(n => n.StartTick <= bar && n.StartTick + n.DurationTicks > bar).ToList();
            return sounding.Count == 0 ? null : ((sounding.Min(n => n.Pitch) % 12) + 12) % 12;
        }
        var sections = PlayedSpans(midi)
            .Select(s => (s.Name, Roots: barList.Where(b => b >= s.Start && b < s.End).Select(RootAt).ToList()))
            .Where(s => s.Roots.Count(r => r != null) >= 2).ToList();
        if (sections.Count < OneProgressionFewestSections)
            yield break;
        static bool Same(int? a, int? b) => a == null || b == null || a == b;
        var longest = sections.OrderByDescending(s => s.Roots.Count).First();
        int n = longest.Roots.Count;
        int period = Enumerable.Range(1, n).First(p => Enumerable.Range(0, n - p).All(i => Same(longest.Roots[i], longest.Roots[i + p])));
        var loop = longest.Roots.Take(period).ToList();
        if (loop.Any(r => r == null) || loop.Distinct().Count() < 2)
            yield break;
        bool OnTheLoop(List<int?> roots) => Enumerable.Range(0, period)
            .Any(turn => roots.Select((r, i) => Same(r, loop[(turn + i) % period])).All(ok => ok));
        var off = sections.Where(s => !OnTheLoop(s.Roots)).Select(s => s.Name).ToList();
        if (off.Count > (sections.Count >= OneBeatFewestSections ? 1 : 0))
            yield break;
        var on = sections.Where(s => OnTheLoop(s.Roots)).Select(s => s.Name).ToList();
        string roots = string.Join(" ", loop.Select(r => PitchClassName(r!.Value, fifths)));
        yield return new("harmony.one-progression", $"One chord progression from start to end: the bass's roots walk {roots} in {(off.Count > 0 ? $"every section but {off[0]}" : "every section")} "
            + $"({string.Join(", ", on)}) — a song's sections are told apart by their harmony as much as by their tune: give the "
            + "chorus or the bridge a progression of its own (a new bass note under the hook, a chord from outside the loop; the loop "
            + "begun from another of its chords is not a new one) — unless the music is built on one progression, a blues or a vamp: "
            + "then keep it.");
    }

    // A fretted part striking its chords in one voice under its own tune in another, in this share
    // of its tune's bars (and this many): one player cannot (owner's reviews 2026-11-01: three rock
    // trios in a row wrote the chorus hook in the guitar's first voice over the riff, eighth by
    // eighth, in its second — the "share them out" advice answered by stacking both).
    private const double ChordsUnderTuneShare = 0.5;
    private const int ChordsUnderTuneFewest = 4;

    /// <summary>A band's fretted part whose chord voice strikes under its tune voice in most of
    /// its tune's bars: one player's hands cannot. A chord struck once where the tune rests is
    /// not that; two strikes or more in the bar are.</summary>
    private static IEnumerable<CompositionFinding> ChordsUnderTheTune(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts,
        List<int> barList, Dictionary<string, HashSet<int>> lineBars)
    {
        foreach (var part in parts)
        {
            string name = part.Name.Text, instrument = InstrumentOf(part);
            if (!(instrument.StartsWith("guitar", System.StringComparison.Ordinal) || instrument.StartsWith("ukulele", System.StringComparison.Ordinal)
                    || instrument.StartsWith("banjo", System.StringComparison.Ordinal) || instrument.StartsWith("mandolin", System.StringComparison.Ordinal))
                || !lineBars.TryGetValue(name, out var tuneBars) || tuneBars.Count < ChordsUnderTuneFewest)
                continue;
            var onsets = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name) == name))
                .GroupBy(n => (n.Voice, n.StartTick)).Select(g => (g.Key.Voice, g.Key.StartTick, Notes: g.Select(n => n.Pitch).Distinct().Count())).ToList();
            int under = 0;
            foreach (int b in tuneBars)
            {
                int start = barList[b], end = b + 1 < barList.Count ? barList[b + 1] : int.MaxValue;
                var inBar = onsets.Where(o => o.StartTick >= start && o.StartTick < end).GroupBy(o => o.Voice).ToList();
                bool line = inBar.Any(v => v.Count(o => o.Notes == 1) >= 3);
                bool strikes = inBar.Any(v => v.Count(o => o.Notes >= 2) >= 2 && v.Count(o => o.Notes >= 2) > v.Count(o => o.Notes == 1));
                if (line && strikes)
                    under++;
            }
            if (under >= ChordsUnderTuneFewest && under >= tuneBars.Count * ChordsUnderTuneShare)
                yield return new("band.one-player-two-voices", $"{name}: in {under} of its {tuneBars.Count} bars with a tune, one voice strikes the chords while another plays the "
                    + "tune — one player's hands cannot: let the chords rest while the hook plays (the bass holds the harmony; a chord struck "
                    + "where the tune rests is fine), or give the tune to a second guitar part of its own.") { Parts = [name] };
        }
    }

    // A chord instrument's staff that says what the chords row says, in this share of its bars
    // (a bridge of arpeggios under a song of strums leaves the rest), eight bars or more.
    private const int RestatedRowFewestBars = 8;
    private const double RestatedRowShare = 0.8;

    /// <summary>
    /// A chord instrument's staff whose every bar is block chords of the row's chord — the row
    /// struck again as notes (owner's review 2026-11-01: a song to sing and play yourself had a
    /// guitar staff of five-note strums under its chords row, the same harmony twice, which no
    /// guitarist reads). Said when every bar the part plays in, eight or more, holds chords only,
    /// their pitch classes inside the row's chord sounding in that bar.
    /// </summary>
    /// A band's guitar is not that: its staff is the part its player reads, voicings and strum written
    /// out, beside the bass and the drums (grammar evaluation 5's D5, 2026-11-23: a J-pop band's clean
    /// guitar was told to drop its staff, "the chords row is what a guitarist reads").
    private static IEnumerable<CompositionFinding> StaffRestatesTheChordsRow(MidiFile midi, IReadOnlyList<PartDeclarationSyntax> parts, List<int> barList, bool band)
    {
        var row = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name).EndsWith(" (chords)", System.StringComparison.Ordinal))).ToList();
        if (row.Count == 0)
            yield break;
        foreach (var part in parts.Where(p => RoleOf(p).Chords))
        {
            string name = part.Name.Text;
            // Said to the player it is: a pianist was told what "a guitarist reads" and to write
            // "a picking pattern" (grammar evaluation 3, 2026-11-13).
            bool keys = InstrumentOf(part).StartsWith("piano", System.StringComparison.Ordinal)
                || KeyboardSoundRegex().IsMatch(PropOf(part, "midiInstrument"));
            if (band && !keys)
                continue;
            var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && (n.Part ?? t.Name) == name)).ToList();
            int played = 0, restated = 0;
            for (int b = 0; b < barList.Count; b++)
            {
                int start = barList[b], end = b + 1 < barList.Count ? barList[b + 1] : int.MaxValue;
                var onsets = notes.Where(n => n.StartTick >= start && n.StartTick < end).GroupBy(n => n.StartTick).ToList();
                if (onsets.Count == 0)
                    continue;
                played++;
                var rowTones = row.Where(n => n.StartTick < end && n.StartTick + n.DurationTicks > start)
                    .Select(n => ((n.Pitch % 12) + 12) % 12).ToHashSet();
                if (rowTones.Count > 0 && onsets.All(o => o.Select(n => n.Pitch).Distinct().Count() >= 2
                        && o.All(n => rowTones.Contains(((n.Pitch % 12) + 12) % 12))))
                    restated++;
            }
            if (played >= RestatedRowFewestBars && restated >= played * RestatedRowShare)
                yield return new("staff.restates-chords", $"{name}: its staff says what the chords row says — the row's chords struck as block chords in {restated} of its "
                    + $"{played} bars: " + (keys
                        ? "write what the hand plays — the tune or a line over the chord, a broken figure, a rhythm of its own — and keep the row "
                            + "for the names; where the chords alone are meant, the row says them."
                        : "drop the staff (the chords row, with its diagrams, is what a guitarist reads), or write what the player "
                            + "plays — a picking pattern, a bass note and then the chord, a riff — and keep the row for the names. A strum's rhythm "
                            + "alone is a strokes part: `strokes rhythm { section A { 4 8 8 4 4 | % | % | % | } }`, placed by `chords NAME plays rhythm`.")) { Parts = [name] };
        }
    }

    /// <summary>The sections as played, by name, each once: its first play's start and end.</summary>
    private static List<(string Name, int Start, int End)> PlayedSpans(MidiFile midi)
    {
        var starts = midi.SectionStarts.ToList();
        return starts.Select((s, i) => (Name: s.Value, Start: s.Key, End: i + 1 < starts.Count ? starts[i + 1].Key : midi.EndTick))
            .Where(s => s.End > s.Start).GroupBy(s => s.Name).Select(g => g.First()).ToList();
    }

    /// <summary>The key heard, when it is the relative of the key written and the piece ends on its tonic: the
    /// `key` line, not the ending, is what to look at (owner's decision 2026-11-10: a scan of Chopin's Prelude in
    /// E minor, read as `key g major` from its signature, was told to end on G).</summary>
    private static KeyChecks.HeardKey? RelativeKeyHeard(MidiFile midi, (string Tonic, string Mode) key, int tonic, int bass)
    {
        if (key.Mode is not ("major" or "minor") || KeyChecks.Heard(midi) is not { Count: > 0 } heard)
            return null;
        var best = heard[0];
        bool minor = key.Mode == "minor";
        return best.Minor != minor && best.Tonic == (tonic + (minor ? 3 : 9)) % 12 && bass == best.Tonic ? best : null;
    }

    /// <summary>A heard key as a `key` line writes it: `e minor`, `cis minor`, `ees major`.</summary>
    private static string KeyWord(KeyChecks.HeardKey key)
    {
        string[] name = key.Name.Split(' ');
        return $"{char.ToLowerInvariant(name[0][0])}{(name[0].Contains('♯') ? "is" : name[0].Contains('♭') ? "es" : "")} {name[1]}";
    }

    // A theme and its variations, by their sections' names.
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(theme|thema|主題|テーマ)[\W_]*\d*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ThemeSectionRegex();
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(variation|var|変奏)[\W_]*(\d+|[ivxlc]+|[一二三四五六七八九十]+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex VariationSectionRegex();

    // The theme's head, as pitch classes: this many single notes, and this many of them alike in place.
    private const int ThemeHeadNotes = 8, ThemeHeadAlike = 6;

    /// <summary>For each melody part, the variations (every playing) in which another part plays the theme's
    /// head — its first single notes, as pitch classes in place, in any octave — and the melody part does not:
    /// there the tune is handed to that part. Empty without a section named as the theme.</summary>
    private static Dictionary<string, List<(int Start, int End)>> TuneHandedOff(MidiFile midi,
        List<(string Part, int StartTick, int DurationTicks, int Pitch)> lineNotes, HashSet<string> melodies, IReadOnlyList<PartDeclarationSyntax> parts)
    {
        var result = new Dictionary<string, List<(int Start, int End)>>(System.StringComparer.Ordinal);
        var starts = midi.SectionStarts.ToList();
        var spans = starts.Select((s, i) => (Name: s.Value, Start: s.Key, End: i + 1 < starts.Count ? starts[i + 1].Key : midi.EndTick))
            .Where(s => s.End > s.Start).ToList();
        var theme = spans.FirstOrDefault(s => ThemeSectionRegex().IsMatch(s.Name));
        if (theme.Name == null)
            return result;
        List<int> Head(string part, int start, int end) => lineNotes.Where(n => n.Part == part && n.StartTick >= start && n.StartTick < end)
            .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Where(g => g.Count() == 1)
            .Select(g => (g.First().Pitch % 12 + 12) % 12).Take(ThemeHeadNotes).ToList();
        static int Alike(List<int> a, List<int> b) => a.Zip(b, (x, y) => x == y ? 1 : 0).Sum();
        var others = parts.Where(p => !RoleOf(p).Drums).Select(p => p.Name.Text).ToList();
        foreach (var melody in melodies)
        {
            var tune = Head(melody, theme.Start, theme.End);
            if (tune.Count < ThemeHeadNotes)
                continue;
            foreach (var v in spans.Where(s => VariationSectionRegex().IsMatch(s.Name)))
                if (Alike(Head(melody, v.Start, v.End), tune) < ThemeHeadAlike
                    && others.Any(p => p != melody && Alike(Head(p, v.Start, v.End), tune) >= ThemeHeadAlike))
                    (result.TryGetValue(melody, out var list) ? list : result[melody] = []).Add((v.Start, v.End));
        }
        return result;
    }

    /// <summary>Variations shorter than their theme: fragments of its course (owner's decision 2026-11-10:
    /// Kawaru-Iro-no-Shudai's theme of 8 bars, its variations of 6, 6, 6 and 4, one of them four seconds long;
    /// told the piece was short, it added an introduction and left them as they were).</summary>
    private static IEnumerable<CompositionFinding> ShortVariations(MidiFile midi)
    {
        var spans = PlayedSpans(midi);
        var theme = spans.FirstOrDefault(s => ThemeSectionRegex().IsMatch(s.Name));
        if (theme.Name == null)
            yield break;
        // In whole bars of the section's own meter: a pickup is no bar, and a pickup with the short
        // bar that ends on it makes one (Shudai-to-Hensou, 2026-11-11: a theme of 16 bars after an
        // eighth's pickup was counted 17, and the chat cut the pickup to match its variations).
        int BarsOf(int start, int end)
        {
            var lines = midi.BarTicks.Where(b => b > start && b < end).OrderBy(b => b).Prepend(start).Append(end).ToList();
            var lengths = lines.Zip(lines.Skip(1), (a, b) => b - a).Where(l => l > 0).ToList();
            if (lengths.Count == 0)
                return 0;
            int bar = lengths.GroupBy(l => l).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;
            return (end - start + bar / 16) / bar;
        }
        int bars = BarsOf(theme.Start, theme.End);
        var cut = spans.Where(s => VariationSectionRegex().IsMatch(s.Name)).Select(s => (s.Name, Bars: BarsOf(s.Start, s.End)))
            .Where(v => v.Bars < bars).ToList();
        if (cut.Count > 0)
            yield return new("form.variation-short", $"{string.Join(", ", cut.Select(v => $"{v.Name} ({v.Bars} bars)"))}: shorter than the theme's {bars} bars. "
                + "A variation runs the theme's whole course, its phrases and cadences in order: lengthen the variations themselves to the theme's length, rather than adding other sections.");
    }

    /// <summary>How many sections a song has before "one beat in all but one of them" is said
    /// (<see cref="OneGroove"/>) and "one figure in all but one" (<see cref="OneFigure"/>).</summary>
    private const int OneBeatFewestSections = 6;

    /// <summary>
    /// An accompanying part — a bass, a piano's hand, a strummed part, anything that is not the melody
    /// and not the drums — playing one figure in every section (or in all but one of a long piece):
    /// the commonest bar of each section the same, read as the onsets' places and each note's interval
    /// from the bar's first (so the figure moved along the chords is one figure), where that bar owns
    /// at least half the section. The drums' twin is <see cref="OneGroove"/>; the guide's rule is
    /// general ("a contrasting section takes a figure of its own"), and so is this.
    /// </summary>
    private static IEnumerable<CompositionFinding> OneFigure(MidiFile midi, List<int> barList, IReadOnlySet<string> accompaniments)
    {
        var spans = PlayedSpans(midi);
        if (spans.Count < 3)
            yield break;
        foreach (var part in midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9)
                     .Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Pitch))).GroupBy(n => n.Part))
        {
            if (!accompaniments.Contains(part.Key))
                continue;
            string? Commonest(int start, int end)
            {
                var bars = barList.Where(b => b >= start && b < end).ToList();
                var patterns = bars.Select((b, i) =>
                {
                    int next = i + 1 < bars.Count ? bars[i + 1] : end;
                    var inBar = part.Where(n => n.StartTick >= b && n.StartTick < next).GroupBy(n => n.StartTick).OrderBy(g => g.Key)
                        .Select(g => (Offset: g.Key - b, Pitch: g.Min(n => n.Pitch))).ToList();
                    if (inBar.Count == 0)
                        return "";
                    int first = inBar[0].Pitch;
                    return string.Join(";", inBar.Select(o => $"{o.Offset}:{o.Pitch - first}"));
                }).Where(p => p.Length > 0).ToList();
                if (patterns.Count < 2)
                    return null;
                var top = patterns.GroupBy(p => p).OrderByDescending(g => g.Count()).First();
                // No bar owning half the section is a figure of its own — the part sings a tune there,
                // the contrast the finding asks for (owner's trial 2026-11-07: a wind quintet's horn held
                // notes in four sections and sang the theme in the fifth, and was told "every section").
                return top.Count() * 2 >= patterns.Count ? top.Key : $"free:{start}";
            }
            var figures = spans.Select(s => (s.Name, Figure: Commonest(s.Start, s.End))).Where(f => f.Figure != null).ToList();
            if (figures.Count < 3)
                continue;
            var shared = figures.GroupBy(f => f.Figure).OrderByDescending(g => g.Count()).First();
            bool every = shared.Count() == figures.Count;
            if (!every && (figures.Count < OneBeatFewestSections || shared.Count() < figures.Count - 1))
                continue;
            string where = every
                ? $"every section ({string.Join(", ", figures.Select(f => f.Name))})"
                : $"{shared.Count()} of the {figures.Count} sections (all but {string.Join(", ", figures.Where(f => f.Figure != shared.Key).Select(f => f.Name))})";
            yield return new("part.one-figure", $"{part.Key}: the same figure in {where} — a contrasting section takes a figure of its own: another rhythm, "
                + "the chord's notes in another order, longer notes under a quiet part, a run or a fill in the figure's last bar "
                + "leading into the next section."
                // Owner's review 2026-11-02: 雨音の午後, drawn an intro on its figure and told of it, took the figure and the
                // pedal out of its intro and coda, and the pedal was lost from the coda's harmony.
                + (figures.Any(f => FrameSectionRegex().IsMatch(f.Name)) ? " An intro or a coda may keep the figure: the change belongs in the sections between them." : "")) { Parts = [part.Key] };
        }
    }

    /// <summary>The widest chord one hand strikes: a major tenth, which a large hand just reaches.</summary>
    private const int WidestHandChord = 16;

    /// <summary>
    /// A chord one piano hand strikes wider than <see cref="WidestHandChord"/> — no hand reaches it
    /// (owner's question 2026-11-07: a theme and variations' left hand struck F♯1 F♯2 A♯3 and B1 B2 F♯3,
    /// its top note an octave above what it meant: written absolute, <c>&lt;fis,, fis, ais&gt;</c> for <c>ais,</c>).
    /// A rolled chord (`@arpeggio`) is played from the bottom up and may be wider; a written-out
    /// broken chord is not struck at once.
    /// </summary>
    private static IEnumerable<CompositionFinding> WideChords(string source, SyntaxNode root, MidiFile midi, IEnumerable<string> hands, List<int> barList, int fifths)
    {
        var rolled = root.DescendantNodes<ChordSyntax>()
            .Where(c => UnbracketedArpeggioRegex().IsMatch(c.ToFullString()))
            .Select(c => c.Span.Start).ToHashSet();
        foreach (var hand in hands)
        {
            var wide = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && !n.IsGrace && (n.Part ?? t.Name) == hand))
                // One voice's chord: a staff's two voices struck together may be two hands — Chopin's E minor
                // prelude ends with the right hand's chord over the left hand's octave on the bass staff.
                .GroupBy(n => (n.StartTick, n.Voice))
                .Where(g => g.Count() >= 2 && !g.Any(n => rolled.Contains(n.SourcePos)))
                .Select(g => (Tick: g.Key.StartTick, Low: g.MinBy(n => n.Pitch), High: g.MaxBy(n => n.Pitch)))
                .Where(c => c.High.Pitch - c.Low.Pitch > WidestHandChord)
                .OrderBy(c => c.Tick).ToList();
            if (wide.Count == 0)
                continue;
            string Name(MidiNote n) => PartRanges.WrittenName(source, n.SourcePos, n.Pitch) ?? PartRanges.SpelledFromPitch(n.Pitch, fifths);
            var bars = wide.Select(c => barList.Count(b => b <= c.Tick)).Distinct().ToList();
            var first = wide[0];
            int chords = wide.Select(c => c.Tick).Distinct().Count();
            yield return new("piano.chord-wide", $"{hand}: {chords} {(chords == 1 ? "chord" : "chords")} wider than a hand reaches ({Name(first.Low)} to {Name(first.High)} in bar {bars[0]}"
                + (bars.Count > 1 ? $" first; bars {string.Join(", ", bars.Take(6))}{(bars.Count > 6 ? ", …" : "")}" : "")
                + ", as the form plays them) — one hand strikes a chord within an octave, a ninth at most; a wider sound is shared "
                + "between the hands, or its bass is struck first and the chord after it. Is its top note an octave too high? In "
                + "absolute octaves each note of a chord says its own octave: F♯1 F♯2 A♯2 is `<fis,, fis, ais,>`, not `<fis,, fis, ais>`.")
                { Parts = [hand], Bars = bars };
        }
    }

    /// <summary>A part's single notes moving mostly by leap: a broken chord, the accompaniment's figure.</summary>
    private static bool BrokenChords(IEnumerable<(string Part, int StartTick, int DurationTicks, int Pitch)> lineNotes, string part)
    {
        var line = lineNotes.Where(n => n.Part == part)
            .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Where(g => g.Count() == 1).Select(g => g.First().Pitch).ToList();
        var moves = line.Zip(line.Skip(1), (a, b) => System.Math.Abs(a - b)).Where(d => d > 0).ToList();
        return moves.Count >= LeapsFewestMoves && moves.Count(d => d <= 2) < moves.Count * MelodyStepShare;
    }

    /// <summary>The wind and brass instruments: a player who breathes.</summary>
    private static readonly HashSet<string> Breathing = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "flute", "piccolo", "oboe", "clarinet", "clarinet-a", "bassoon",
        "soprano-sax", "alto-sax", "tenor-sax", "baritone-sax",
        "trumpet", "trumpet-c", "horn", "trombone", "tuba",
    };

    /// <summary>A band's drums playing one groove in every section: the commonest bar of each the same
    /// (owner's trial 2026-10-30: a rock trio's kick and snare `bd4 sn4 bd8 bd8 sn4` in all 52 bars),
    /// or its kick and snare the same while only the cymbals change.</summary>
    private static IEnumerable<CompositionFinding> OneGroove(MidiFile midi, List<int> barList)
    {
        var spans = PlayedSpans(midi);
        foreach (var kit in midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel == 9).Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Pitch)))
            .GroupBy(n => n.Part))
        {
            string? Commonest(int start, int end, bool feet)
            {
                var bars = barList.Where(b => b >= start && b < end).ToList();
                var patterns = bars.Select((b, i) =>
                {
                    int next = i + 1 < bars.Count ? bars[i + 1] : end;
                    return string.Join(";", kit.Where(n => n.StartTick >= b && n.StartTick < next && (!feet || n.Pitch is >= 35 and <= 40))
                        .OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).Select(n => $"{n.StartTick - b}:{n.Pitch}"));
                }).Where(p => p.Length > 0).ToList();
                return patterns.Count < 2 ? null : patterns.GroupBy(p => p).OrderByDescending(g => g.Count()).First().Key;
            }
            var grooves = spans.Select(s => (s.Name, All: Commonest(s.Start, s.End, false), Feet: Commonest(s.Start, s.End, true)))
                .Where(g => g.All != null).ToList();
            string names = string.Join(", ", grooves.Select(g => g.Name));
            if (grooves.Count >= 3 && grooves.Select(g => g.All).Distinct().Count() == 1)
                yield return new("drums.one-groove", $"{kit.Key}: the same groove in every section ({names}) — the drums change with the song: the closed hi-hat "
                    + "in the verse, the ride or crashes and the open hi-hat in the chorus, half-time or the toms in a quiet bridge, and a "
                    + "fill into each new section.") { Parts = [kit.Key] };
            else if (grooves.Count >= 4 && grooves.Select(g => g.Feet).Distinct().Count() == 1)
                yield return new("drums.one-beat", $"{kit.Key}: the kick and the snare play one beat in every section ({names}), only the cymbals change — let "
                    + "a section change the beat itself: half-time in a bridge or a breakdown (the snare on 3), the kick driving harder "
                    + "in the last chorus.") { Parts = [kit.Key] };
            // …or in every section but one of a long song (owner's review 2026-11-01: a 72-bar
            // instrumental's kick and snare were one beat in eight of its nine sections, the bridge
            // alone in half-time — the four-section rule above let it by). One section of
            // difference is a contrast; one in six or more is the exception that shows the rule.
            else if (grooves.Count >= OneBeatFewestSections
                && grooves.GroupBy(g => g.Feet).OrderByDescending(g => g.Count()).First() is { } oneBeat
                && oneBeat.Count() >= grooves.Count - 1)
                yield return new("drums.one-beat", $"{kit.Key}: the kick and the snare play one beat in {oneBeat.Count()} of the {grooves.Count} sections "
                    + $"(all but {string.Join(", ", grooves.Where(g => g.Feet != oneBeat.Key).Select(g => g.Name))}), only the cymbals "
                    + "change — let more than one section change the beat itself: half-time in a bridge or a breakdown (the snare on 3), "
                    + "the kick driving harder in the last chorus, a lighter beat under a quiet verse.") { Parts = [kit.Key] };
            // The same bar over and over, no fill and no crash between (owner's review 2026-10-30: a rock
            // trio's drums played one bar sixteen times running through its verse, and again in its last
            // chorus) — the groove is right, the phrases go unmarked.
            int run = 0, longest = 0, longestEnd = 0;
            string? last = null;
            for (int i = 0; i < barList.Count; i++)
            {
                int next = i + 1 < barList.Count ? barList[i + 1] : midi.EndTick;
                string bar = string.Join(";", kit.Where(n => n.StartTick >= barList[i] && n.StartTick < next)
                    .OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).Select(n => $"{n.StartTick - barList[i]}:{n.Pitch}"));
                run = bar.Length > 0 && bar == last ? run + 1 : bar.Length > 0 ? 1 : 0;
                last = bar;
                if (run > longest)
                    (longest, longestEnd) = (run, i);
            }
            // Bars as the page numbers them: a pickup is bar 0.
            int shift = barList.Count >= 3 && barList[1] - barList[0] < barList[2] - barList[1] ? 0 : 1;
            if (longest >= SameDrumBarsFewest)
                yield return new("drums.same-bar", $"{kit.Key}: the same bar {longest} times running (bars {longestEnd - longest + 1 + shift}-{longestEnd + shift}, as the form "
                    + "plays them) — a drummer marks the phrases: a fill in the last bar of each four or eight leading into the next, a crash "
                    + "on its first beat, the groove kept between.") { Parts = [kit.Key], Bars = [.. Enumerable.Range(longestEnd - longest + 1 + shift, longest)] };
        }
    }

    /// <summary>The melody's last note in each section open against the bass under it — a second, a
    /// tritone or a seventh: its phrase not closed. Not a fourth: a band's bass passes through the
    /// chord's fifth under the root it ends on (owner's request 2026-10-30; the length
    /// finding asks for phrases "each closing on a cadence", and nothing saw whether they did).</summary>
    private static IEnumerable<CompositionFinding> OpenEndings(MidiFile midi, string tune, int fifths)
    {
        var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9)
            .Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.DurationTicks, n.Pitch))).ToList();
        int tuneVoice = LineVoices(midi).GetValueOrDefault(tune);
        var spans = PlayedSpans(midi);
        var open = new List<string>();
        int read = 0;
        foreach (var (name, start, end) in spans)
        {
            var mine = notes.Where(n => n.Part == tune && n.Voice == tuneVoice && n.StartTick >= start && n.StartTick < end).ToList();
            if (mine.Count == 0)
                continue;
            int last = mine.Max(n => n.StartTick);
            int top = mine.Where(n => n.StartTick == last).Max(n => n.Pitch);
            var under = notes.Where(n => n.Part != tune && n.StartTick <= last && last < n.StartTick + n.DurationTicks).ToList();
            if (under.Count == 0)
                continue;
            read++;
            int bass = under.Min(n => n.Pitch);
            if (((top - bass) % 12 + 12) % 12 is 1 or 2 or 6 or 10 or 11)
                open.Add($"{name}: {PartRanges.SpelledFromPitch(top, fifths)} over {PartRanges.SpelledFromPitch(bass, fifths)}");
        }
        if (read >= 3 && open.Count >= 2 && open.Count * 3 >= read)
            yield return new("phrase.open-endings", $"{tune}: {open.Count} of {read} sections end their tune on a note open against the bass ({string.Join(", ", open.Take(4))}"
                + $"{(open.Count > 4 ? ", …" : "")}) — a section closes its phrase: end it on the chord's own tone (the root, the third "
                + "or the fifth over the bass), held, a cadence the next section starts from.") { Parts = [tune] };
    }

    /// <summary>
    /// The last bar with some parts holding their final note or chord from its first beat and another
    /// still running on through it (owner's review 2026-10-30: a rock trio's guitar held its last chord
    /// and the drums struck a crash and a kick for the whole bar while the bass went on in eighths — the
    /// band did not end together). A part holds when everything it plays there starts on the downbeat;
    /// it runs on with four onsets or more.
    /// </summary>
    private static IEnumerable<CompositionFinding> EndsApart(MidiFile midi, List<int> barList)
    {
        int end = midi.EndTick;
        var starts = barList.Where(b => b < end).ToList();
        if (starts.Count < 2)
            yield break;
        int last = starts[^1];
        var inLast = midi.Tracks.SelectMany(t => t.Notes.Select(n => (Part: n.Part ?? t.Name, n.StartTick)))
            .Where(n => n.StartTick >= last && n.StartTick < end && !n.Part.EndsWith(" (chords)", System.StringComparison.Ordinal))
            .GroupBy(n => n.Part).ToDictionary(g => g.Key, g => g.Select(n => n.StartTick).Distinct().Count());
        var heldOn = midi.Tracks.SelectMany(t => t.Notes.Select(n => (Part: n.Part ?? t.Name, n.StartTick)))
            .Where(n => n.StartTick >= last && n.StartTick < end).GroupBy(n => n.Part)
            .Where(g => g.All(n => n.StartTick == last)).Select(g => g.Key).ToList();
        var running = inLast.Where(p => p.Value >= 4).Select(p => p.Key).ToList();
        if (heldOn.Count == 0 || running.Count == 0)
            yield break;
        yield return new("form.ends-apart", $"{string.Join(", ", running)} {(running.Count == 1 ? "runs" : "run")} on through the last bar "
            + $"({inLast[running[0]]} notes) while {string.Join(" and ", heldOn)} {(heldOn.Count == 1 ? "holds its" : "hold their")} "
            + "last note from its first beat — the parts end together: let every part land on the final chord on the same beat "
            + "and hold it (the bass on the root), or all stop together on a hit.") { Parts = [.. running, .. heldOn] };
    }

    /// <summary>The bars a minute and a half to three minutes take at the piece's own pace — its
    /// seconds over its bars; the guide's 4/4 count where it played no time.</summary>
    private static string BarsFor(int seconds, int bars)
    {
        if (seconds <= 0 || bars <= 0)
            return "about 24 to 32 bars of a moderate 4/4";
        double perBar = (double)seconds / bars;
        return $"at this tempo and meter, about {(int)System.Math.Ceiling(90 / perBar)} to {(int)System.Math.Round(180 / perBar)} bars";
    }

    // A compound meter's melody notes that start within a beat and run across the next, in this many
    // bars and this share of them (owner's trial 2026-10-29: `b'8 d''4. b'8 a'8` in 8 of a 6/8 tune's bars).
    private const int AcrossBeatFewestBars = 3;

    // A band's line in a bar: most of its onsets single notes; and the share of the bars a tune is
    // heard in, under which an instrumental has none to speak of (owner's report 2026-10-29) — a
    // third: the finding itself asks for the riff under the verse and the tune in the chorus, and a
    // piece built so (verses of riff, choruses and a solo of tune) had 32 of its 68 bars with a tune
    // (owner's review 2026-11-01; half was asked until then).
    private const double TuneSingleShare = 0.7, TunedBarsShare = 1.0 / 3, BassLeapShare = 0.2;
    private const int SlipFewest = 3;
    private const double MelodyStepShare = 0.25;

    // A melody whose bars take the shape of the bar before in this share of them, over this many bars.
    // MEASURED (2026-10-30, the owner's 60 composed pieces and two folk tunes): the sequenced rock
    // guitars 0.53–0.61, everything else 0.42 or less, Ode to Joy 0.11.
    private const double ContourShare = 0.5;
    private const int ContourFewestBars = 8;

    /// <summary>
    /// How many of a melody's bars move in the SHAPE of the bar just before — the directions from
    /// single note to single note within the bar, a repeated note level ("↗↗↘↘") — counted over the
    /// bars with three moves or more; the commonest such shape. A theme returning bars apart is not
    /// counted: only a figure moved on bar after bar is.
    /// </summary>
    internal static (int Alike, int Bars, string Shape) BarContours(MidiFile midi, string part, List<int> barList)
    {
        var line = LineNotes(midi).Where(n => n.Part == part)
            .GroupBy(n => n.StartTick).OrderBy(g => g.Key).Where(g => g.Count() == 1)
            .Select(g => (Tick: g.Key, g.First().Pitch)).ToList();
        var shapes = line.GroupBy(n => barList.Count(b => b <= n.Tick))
            .Select(bar => (Bar: bar.Key, Pitches: bar.Select(n => n.Pitch).ToList()))
            .Where(p => p.Pitches.Count >= 4)
            .Select(p => (p.Bar, Shape: string.Concat(p.Pitches.Zip(p.Pitches.Skip(1), (a, b) => b > a ? '↗' : b < a ? '↘' : '→'))))
            .ToList();
        if (shapes.Count == 0)
            return (0, 0, "");
        // A bar in the shape of the bar just before it: a figure moved on, not a phrase returning
        // (a theme played again stands bars apart, as Ode to Joy's do).
        var repeated = shapes.Skip(1).Where((s, i) => s.Bar == shapes[i].Bar + 1 && s.Shape == shapes[i].Shape).ToList();
        string commonest = repeated.Count > 0 ? repeated.GroupBy(s => s.Shape).OrderByDescending(g => g.Count()).First().Key : "";
        return (repeated.Count, shapes.Count, commonest);
    }
    private const int LeapsFewestMoves = 16;
    private const double AcrossBeatShare = 0.2;

    /// <summary>The seconds from the start to <paramref name="tick"/>, by the tempo changes of every
    /// track (MIDI's 120 to the quarter before the first).</summary>
    private static double SecondsAt(MidiFile midi, int tick)
    {
        var changes = midi.Tracks.SelectMany(t => t.TempoChanges).OrderBy(c => c.Tick).ToList();
        double seconds = 0;
        int at = 0, perBeat = 500_000;
        foreach (var c in changes.Where(c => c.Tick < tick))
        {
            seconds += (c.Tick - at) * (double)perBeat / midi.TicksPerQuarterNote / 1e6;
            (at, perBeat) = (c.Tick, c.MicrosecondsPerBeat);
        }
        return seconds + (tick - at) * (double)perBeat / midi.TicksPerQuarterNote / 1e6;
    }

    // The dynamic levels — not an accent like `@sf`, which says nothing of how loud the bars after it are.
    private static readonly HashSet<string> Levels = ["pppp", "ppp", "pp", "p", "mp", "mf", "f", "ff", "fff", "ffff", "fp", "sfp"];

    /// <summary>
    /// Sections written twice, note for note — their bodies alike but for spacing (owner's report
    /// 2026-10-29: a rock trio's Chorus2 was its Chorus again, every part). The guide says a section
    /// that returns is named again in the form, not copied.
    /// </summary>
    private static IEnumerable<CompositionFinding> CopiedSections(SyntaxNode root)
    {
        static string Body(SectionDeclarationSyntax s)
        {
            string text = s.ToFullString();
            int open = text.IndexOf('{');
            return open < 0 ? "" : WhitespaceRunRegex().Replace(text[open..], " ").Trim();
        }
        return root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .GroupBy(Body).Where(g => g.Key.Length > 0 && g.Count() > 1)
            .Select(g => g.Select(s => s.SectionName).ToList())
            .Select(names => new CompositionFinding("form.copied", $"{string.Join(" and ", names.Skip(1))} {(names.Count > 2 ? "are" : "is")} {names[0]} again, note for note: "
                + $"write {names[0]} once and name it again in the form where it returns, not a second section with the same notes."));
    }

    /// <summary>
    /// A section that plays an earlier one again, note for note in every part, only its marks — levels,
    /// accents — changed (owner's review 2026-10-30: a rock trio's last chorus was its chorus again at
    /// @ff, written out in phrases of new names, an octave below the solo before it — no lift).
    /// <see cref="CopiedSections"/> reads the written text and misses it: here each part's phrases are
    /// read in place and the marks left out. A section copied as written is said there, not here.
    /// </summary>
    private static IEnumerable<CompositionFinding> ReplayedSections(SyntaxNode root)
    {
        var phrases = SectionBarCounts.PhraseBodies(root);
        string source = root.ToFullString();
        // The node's text, each phrase reference in it replaced by the phrase it plays.
        string Played(SyntaxNode node, int depth)
        {
            var text = new System.Text.StringBuilder();
            int at = node.Span.Start;
            foreach (var r in node.DescendantNodes<VariableReferenceSyntax>().OrderBy(r => r.Span.Start))
            {
                if (r.Span.Start < at || depth >= 8 || !phrases.TryGetValue(r.Name.Text, out var body))
                    continue;
                text.Append(source, at, r.Span.Start - at).Append(' ').Append(Played(body, depth + 1)).Append(' ');
                at = r.Span.Start + r.Span.Length;
            }
            return text.Append(source, at, node.Span.Start + node.Span.Length - at).ToString();
        }
        static string Unmarked(string text) => WhitespaceRunRegex().Replace(
            MarkRegex().Replace(text, ""), " ").Trim();
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is CompilationUnitSyntax)
            .GroupBy(s => s.SectionName).Select(g => g.First()).ToList();
        // The written body, as CopiedSections compares it.
        static string Written(SectionDeclarationSyntax s)
        {
            string text = s.ToFullString();
            return WhitespaceRunRegex().Replace(text[System.Math.Max(0, text.IndexOf('{'))..], " ").Trim();
        }
        // Each part's bars, as written between its bar lines, its phrases in place and its marks left out.
        static string[] Bars(string played) => [.. played.Split('|').Select(b => b.Trim().Trim('{', '}').Trim())];
        var notes = sections.Select(s => (Section: s, Written: Written(s),
            Parts: s.ChildNodes().OfType<PartBlockSyntax>().ToDictionary(b => b.PartName.Text, b => Bars(Unmarked(Played(b, 0)))))).ToList();
        var said = new HashSet<string>();
        for (int later = 1; later < notes.Count; later++)
            for (int earlier = 0; earlier < later; earlier++)
            {
                var (a, b) = (notes[earlier], notes[later]);
                if (said.Contains(b.Section.SectionName) || b.Parts.Count == 0 || a.Parts.Count != b.Parts.Count
                    || a.Written == b.Written
                    || b.Parts.Any(p => !a.Parts.TryGetValue(p.Key, out var bars) || bars.Length != p.Value.Length))
                    continue;
                // Bar by bar, every part: the same but for its marks, or all but a bar or two
                // (owner's review 2026-10-30: a last chorus was its chorus again but for its final bar).
                int total = b.Parts.Sum(p => p.Value.Length);
                int differ = b.Parts.Sum(p => p.Value.Where((bar, i) => bar != a.Parts[p.Key][i]).Count());
                if (differ > 0 && (total < 8 || differ > total * (1 - NearlyReplayedShare)))
                    continue;
                said.Add(b.Section.SectionName);
                // ⚠️ NOT LOWERED TO "MOST OF ITS BARS" (tried 2026-11-01, on a rock instrumental that
                // grew from 33 bars to 72 by writing its verse, pre-chorus and chorus again under new
                // names): three quarters of the bars alike, every part's counted, named a second verse
                // whose tune was new over the same bass and drums — the ordinary shape of a song — and
                // the owner's 2026-10-30 rule stands: a tune changed in three bars of eight is music of
                // its own. The length finding says instead that a copy under a new name is not length.
                string how = differ == 0 ? "note for note in every part — only its levels and marks differ"
                    : $"note for note in every part but {differ} {(differ == 1 ? "bar" : "bars")} — elsewhere only its levels and marks differ";
                yield return new("form.returns-unchanged", $"{b.Section.SectionName} plays {a.Section.SectionName} again, {how}: a section that returns to end the piece "
                    + $"lifts — the tune an octave up or in harmony, a held note at its top, its bars changed toward its close, the drums "
                    + $"opened up — or, if it is the same music, name {a.Section.SectionName} again in the form instead of a copy.");
            }
    }

    /// <summary>The share of a returning section's bars, every part's together, at or above which it
    /// is the earlier one played again (<see cref="ReplayedSections"/>).</summary>
    private const double NearlyReplayedShare = 0.9;

    /// <summary>
    /// A section that ends loud and the one played after it opening soft, two levels down or more, with
    /// no <c>@decresc</c> (<c>@dim</c>) after the last level to lead there and no <c>@p.subito</c> to
    /// say it is meant (owner's trials 2026-10-29: three wedding pieces in a row went from B's @f
    /// straight to the returning A's @p). Read part by part, each part's marks in the order written.
    /// </summary>
    private static IEnumerable<CompositionFinding> DynamicDrops(SyntaxNode root)
    {
        string[] order = ["pppp", "ppp", "pp", "p", "mp", "mf", "f", "ff", "fff", "ffff"];
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .GroupBy(s => s.SectionName).ToDictionary(g => g.Key, g => g.First());
        var form = root.DescendantNodes<FormDeclarationSyntax>().Where(f => !f.InScore).OrderBy(f => f.Name != null).FirstOrDefault();
        var played = form == null ? [] : PlaysOf(form).Where(sections.ContainsKey).ToList();
        var phrases = root.DescendantNodes<PhraseDeclarationSyntax>().Where(p => p.Parent is CompilationUnitSyntax)
            .GroupBy(p => p.Name.Text).ToDictionary(g => g.Key, g => g.First());
        List<DynamicSyntax> MarksOf(string section, string part) => sections[section].DescendantNodes<PartBlockSyntax>()
            .Where(b => b.PartName.Text == part).SelectMany(b => DynamicsPlayed(b, phrases)).ToList();
        var said = new HashSet<(string, string)>();
        for (int i = 0; i + 1 < played.Count; i++)
        {
            var (from, to) = (played[i], played[i + 1]);
            if (from == to || said.Contains((from, to)))
                continue;
            foreach (var part in sections[from].DescendantNodes<PartBlockSyntax>().Select(b => b.PartName.Text).Distinct())
            {
                var before = MarksOf(from, part);
                var after = MarksOf(to, part);
                if (before.Count == 0 || after.Count == 0)
                    continue;
                // The last mark is a level: no hairpin after it leads anywhere.
                int loud = System.Array.IndexOf(order, before[^1].DynamicToken.Text);
                var first = after.FirstOrDefault(d => System.Array.IndexOf(order, d.DynamicToken.Text) >= 0);
                if (loud < 0 || first is null || first.IsSubito || first != after[0])
                    continue;
                int soft = System.Array.IndexOf(order, first.DynamicToken.Text);
                if (loud - soft < 2)
                    continue;
                said.Add((from, to));
                yield return new("dynamics.drop", $"{part}: {from} ends at @{order[loud]} and {to}, played after it, opens at @{order[soft]} — a drop of "
                    + $"{loud - soft} levels with nothing leading to it: bring the level down over {from}'s last bars (a @decresc to "
                    + $"@{order[soft]}), or, if the sudden quiet is meant, write @{order[soft]}.subito.") { Parts = [part] };
                break;
            }
        }
    }

    // Levels switched at the section line and never shaped (owner's review 2026-11-01: a rock
    // instrumental had no crescendo or decrescendo anywhere, and six of its eight sections opened
    // .subito — the drop finding's own escape, written into every section to quiet it).
    private const int SubitoSectionsFewest = 3;

    /// <summary>No hairpin in the piece and this many sections opening on a <c>.subito</c> level.</summary>
    private static IEnumerable<CompositionFinding> LevelsSetNotShaped(SyntaxNode root)
    {
        var phrases = root.DescendantNodes<PhraseDeclarationSyntax>().Where(p => p.Parent is CompilationUnitSyntax)
            .GroupBy(p => p.Name.Text).ToDictionary(g => g.Key, g => g.First());
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is CompilationUnitSyntax).ToList();
        if (sections.SelectMany(s => DynamicsPlayed(s, phrases)).Any(d => SyntaxFacts.IsDynamicSpannerName(d.DynamicToken.Text)))
            yield break;
        // A section opens .subito when a part's first level in it is one.
        var subito = sections.Where(s => s.DescendantNodes<PartBlockSyntax>()
            .Select(b => DynamicsPlayed(b, phrases).FirstOrDefault()).Any(d => d is { IsSubito: true }))
            .Select(s => s.SectionName).Distinct().ToList();
        if (subito.Count < SubitoSectionsFewest)
            yield break;
        yield return new("dynamics.set-not-shaped", $"The levels are set, not shaped: no crescendo or decrescendo anywhere, and {subito.Count} sections open on a .subito "
            + $"({string.Join(", ", subito)}) — a level switched at the section line is a cut; shape the way there: a @cresc over the "
            + "bars before a louder section, a @decresc out of it into a quieter one, and keep .subito for the surprise the music means.");
    }

    /// <summary>
    /// The same drop between two phrases a part plays one after the other inside a section (owner's
    /// review 2026-10-30: a rock trio's bass reused its intro phrases under the chorus, so it went
    /// from the intro's last @ff straight back to its first @p, one section all through — the section
    /// check never met it). A part's own drops only, at most three told per part.
    /// </summary>
    private static IEnumerable<CompositionFinding> PhraseDrops(SyntaxNode root)
    {
        string[] order = ["pppp", "ppp", "pp", "p", "mp", "mf", "f", "ff", "fff", "ffff"];
        var phrases = root.DescendantNodes<PhraseDeclarationSyntax>().Where(p => p.Parent is CompilationUnitSyntax)
            .GroupBy(p => p.Name.Text).ToDictionary(g => g.Key, g => g.First());
        foreach (var part in root.DescendantNodes<PartBlockSyntax>().Where(b => b.Parent is SectionDeclarationSyntax { Parent: CompilationUnitSyntax })
            .GroupBy(b => b.PartName.Text))
        {
            var drops = new List<string>();
            foreach (var block in part)
            {
                // The references a line plays in turn: those of one music block (a voice's own line).
                var lines = block.DescendantNodes<VariableReferenceSyntax>().Where(r => phrases.ContainsKey(r.Name.Text))
                    .GroupBy(r => r.Parent);
                foreach (var line in lines)
                {
                    var refs = line.ToList();
                    for (int i = 0; i + 1 < refs.Count && drops.Count < 3; i++)
                    {
                        var before = DynamicsPlayed(phrases[refs[i].Name.Text], phrases);
                        var after = DynamicsPlayed(phrases[refs[i + 1].Name.Text], phrases);
                        if (before.Count == 0 || after.Count == 0)
                            continue;
                        int loud = System.Array.IndexOf(order, before[^1].DynamicToken.Text);
                        var first = after[0];
                        int soft = System.Array.IndexOf(order, first.DynamicToken.Text);
                        if (loud < 0 || soft < 0 || first.IsSubito || loud - soft < 2)
                            continue;
                        string said = $"{refs[i].Name.Text} ends at @{order[loud]} and {refs[i + 1].Name.Text} opens at @{order[soft]}";
                        if (!drops.Contains(said))
                            drops.Add(said);
                    }
                }
            }
            if (drops.Count > 0)
                yield return new("dynamics.drop", $"{part.Key}: {string.Join("; ", drops)} — played one after the other, a drop of two levels or more "
                    + "with nothing leading to it: bring the level down over the first one's last bars (a @decresc), or, if the "
                    + "sudden quiet is meant, write the second's level .subito. A phrase played again keeps the levels written in "
                    + "it: where it returns in a louder place, give it that place's levels (a phrase of its own).") { Parts = [part.Key] };
        }
    }

    /// <summary>
    /// A drum part whose crashes mostly come in off the bars the other parts' phrases begin on
    /// (owner's review 2026-10-30: a rock trio's drum line, re-cut to end with the song, had its
    /// hands a bar early from then on — crashes on the last bar of each phrase, under the fill).
    /// A crash marks where a phrase begins; held crashes are one, counted from their first bar.
    /// Read section by section, in the section's own bars: the phrase starts are where the other
    /// parts' phrase references begin, so a section written in notes alone says nothing.
    /// </summary>
    private static IEnumerable<CompositionFinding> CrashesOffThePhrases(SyntaxNode root, HashSet<string> drums)
    {
        if (drums.Count == 0)
            return [];
        var bodies = SectionBarCounts.PhraseBodies(root);
        var crashes = root.DescendantNodes<DrumNoteSyntax>()
            .Where(n => DrumNameRegistry.TryGet(n.DrumName, out var info) && info.GmKey is 49 or 57)
            .Select(n => n.Span.Start).ToHashSet();
        if (crashes.Count == 0)
            return [];
        var findings = new List<CompositionFinding>();
        foreach (var section in root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is CompilationUnitSyntax))
        {
            var blocks = section.ChildNodes().OfType<PartBlockSyntax>().ToList();
            // The bars the other parts' phrases begin on.
            var starts = new HashSet<int>();
            foreach (var block in blocks.Where(b => !drums.Contains(b.PartName.Text)))
            {
                var index = new Dictionary<(string Chain, int Position), int>();
                Semantics.MeasureModel.Split(block, bodies, index: index);
                foreach (var g in index.Where(e => e.Key.Chain != "").GroupBy(e => e.Key.Chain.Split('/')[0]))
                    starts.Add(g.Min(e => e.Value));
            }
            if (starts.Count < 2)
                continue;
            foreach (var kit in blocks.Where(b => drums.Contains(b.PartName.Text)))
            {
                var bars = new HashSet<int>();
                var index = new Dictionary<(string Chain, int Position), int>();
                var split = Semantics.MeasureModel.Split(kit, bodies, index: index);
                AddCrashBars(index, 0);
                // A span's later voices are split apart, from the bar the span begins in.
                foreach (var span in kit.DescendantNodes<ParallelExpressionSyntax>())
                {
                    var voices = span.Voices.ToList();
                    if (voices.Count < 2)
                        continue;
                    var lead = voices[0].Span;
                    int from = index.Where(e => (e.Key.Chain == "" ? e.Key.Position : int.Parse(e.Key.Chain.Split('/')[0])) is var w
                            && w >= lead.Start && w < lead.Start + lead.Length)
                        .Select(e => e.Value).DefaultIfEmpty(0).Min();
                    foreach (var voice in voices.Skip(1))
                    {
                        var own = new Dictionary<(string Chain, int Position), int>();
                        Semantics.MeasureModel.Split(voice, bodies, index: own);
                        AddCrashBars(own, from);
                    }
                }
                void AddCrashBars(Dictionary<(string Chain, int Position), int> found, int offset)
                {
                    foreach (var e in found)
                        if (crashes.Contains(e.Key.Position))
                            bars.Add(e.Value + offset);
                }
                var entries = bars.Where(b => !bars.Contains(b - 1)).OrderBy(b => b).ToList();
                var off = entries.Where(b => !starts.Contains(b)).ToList();
                if (off.Count < 2 || off.Count * 2 <= entries.Count)
                    continue;
                // Bars as the page numbers them: a pickup is bar 0.
                int shift = split.Count >= 2 && split[0].Duration < split[1].Duration ? 0 : 1;
                string Bars(IEnumerable<int> list, int most)
                {
                    var shown = list.OrderBy(b => b).Select(b => (b + shift).ToString()).ToList();
                    return string.Join(", ", shown.Take(most)) + (shown.Count > most ? ", ..." : "");
                }
                findings.Add(new("drums.crashes-off-phrases", $"{kit.PartName.Text}: {off.Count} of its {entries.Count} crashes in {section.SectionName} come in off the bars "
                    + $"the phrases begin on (bars {Bars(off, 6)}; the other parts' phrases begin at bars {Bars(starts, 8)}) — a crash "
                    + "marks where a phrase begins, with the fill in the bar before it: move each crash to the first bar of the phrase "
                    + "it announces, and keep the time (hi-hat or ride) going through the bars between.") { Parts = [kit.PartName.Text] });
            }
        }
        return findings;
    }

    /// <summary>The dynamics <paramref name="node"/> plays, in order, a phrase's marks in place of its
    /// reference (owner's trial 2026-10-30: a piece written all in phrases went from @ff to @p
    /// unsaid, its levels inside them).</summary>
    private static List<DynamicSyntax> DynamicsPlayed(SyntaxNode node, IReadOnlyDictionary<string, PhraseDeclarationSyntax> phrases,
        int depth = 0)
    {
        var marks = new List<DynamicSyntax>();
        foreach (var n in node.DescendantNodes<SyntaxNode>())
            if (n is DynamicSyntax d)
                marks.Add(d);
            else if (n is VariableReferenceSyntax r && depth < 8 && phrases.TryGetValue(r.Name.Text, out var phrase))
                marks.AddRange(DynamicsPlayed(phrase, phrases, depth + 1));
        return marks;
    }

    /// <summary>
    /// The parts that are no player's own: one the scores place only as an <c>ossia</c>, and one
    /// whose every block is a <c>cue { … }</c> — another part's notes, quoted small. Neither is
    /// asked for an instrument or for dynamics of its own (grammar evaluation 3, 2026-11-13: a
    /// cantata's ornamented ossia and a piano-conductor score's cue staff were each a [mistake]
    /// twice over).
    /// </summary>
    private static HashSet<string> AsideParts(string source, SyntaxNode root)
    {
        var asides = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var cells in root.DescendantNodes<PartBlockSyntax>().GroupBy(b => b.PartName.Text))
        {
            string name = System.Text.RegularExpressions.Regex.Escape(cells.Key);
            bool ossiaOnly = CompiledRegex.Get($@"\bossia\s+{name}\b").IsMatch(source)
                && !CompiledRegex.Get($@"\bstaff\s+{name}\b").IsMatch(source);
            bool cuesOnly = cells.All(c => CuesOnlyCellRegex().IsMatch(c.ToFullString()));
            if (ossiaOnly || cuesOnly)
                asides.Add(cells.Key);
        }
        return asides;
    }

    /// <summary>The sections as the form plays them; with no form, as written.</summary>
    internal static List<string> PlayedSections(SyntaxNode root, MidiFile? midi = null)
    {
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .Select(s => s.SectionName).ToList();
        var form = root.DescendantNodes<FormDeclarationSyntax>().Where(f => !f.InScore).OrderBy(f => f.Name != null).FirstOrDefault();
        return form == null ? sections : (JumpedPlays(form, midi) ?? PlaysOf(form)).Where(sections.Contains).ToList();
    }

    /// <summary>
    /// The sections in the order a form with a jump plays them — <c>dc</c>, <c>ds</c>, to a
    /// <c>fine</c> or a <c>coda</c> — as the exporter's own walk played them
    /// (<see cref="MidiFile.SectionStarts"/>); null for a form with no jump, or with no walk to ask.
    /// The names as written leave the jump out: a da capo aria, <c>form { Recit A fine B dc al fine }</c>,
    /// was "Form: Recit A B" and told, as a mistake, that it "begins in D major and ends in B minor" —
    /// it ends at the Fine, in D (grammar evaluation 3, 2026-11-13).
    /// </summary>
    private static List<string>? JumpedPlays(FormDeclarationSyntax form, MidiFile? midi)
        => midi != null && midi.SectionStarts.Count > 0
            && DaCapoRegex().IsMatch(form.ToFullString())
            ? [.. midi.SectionStarts.Values]
            : null;

    /// <summary>The sections a form plays, in order, a `~A` as well as an `A` (owner's review
    /// 2026-11-02: 雨音の午後's `~Intro`, its label hidden, was left out of what the form plays).</summary>
    private static List<string> PlaysOf(FormDeclarationSyntax form)
        => form.DescendantNodes().Select(SectionSymbols.ReferencedName).OfType<SyntaxTokenNode>().Select(n => n.Text).ToList();

    /// <summary>
    /// A part whose levels begin after its music does: the first section it plays in, as the form
    /// plays them, writes none (owner's trial 2026-10-30: a rock trio's guitar and bass wrote their
    /// first level in the last bar of the chorus, twenty bars in, and the drums none). Drums need
    /// none, as for a part with no level at all — said apart. A piano's two hands are read as one
    /// player, its levels written between the staves, in either hand's part (owner's decision
    /// 2026-11-02: a carol's piano had one `@p`, in its last bar). A section where a part only rests
    /// is not where it begins.
    /// </summary>
    private static IEnumerable<CompositionFinding> LateLevels(SyntaxNode root, HashSet<string> drums, HashSet<string> hands)
    {
        // A cell of rests is not where a part begins — whatever stands on the rests: a `time`,
        // a `clef`, a `tempo`, a mark (`r1@text("JON (spoken): …").up`, `R@fermata`). Until
        // 2026-11-13 only bare rests and bar lines were rests, so a singer whose tacet bars
        // carried a stage direction, or changed meter, "began" there and was told "no level
        // until A" with `@mp` on her first note (grammar evaluation 3).
        static bool Plays(PartBlockSyntax cell)
        {
            string music = StringLiteralRegex().Replace(cell.ToFullString(), "");
            music = AttributeRegex().Replace(music, "");
            music = SettingWordRegex().Replace(music, "");
            return !RestsOnlyCellRegex().IsMatch(music);
        }
        var phrases = root.DescendantNodes<PhraseDeclarationSyntax>()
            .Where(p => p.DescendantNodes<DynamicSyntax>().Any(d => Levels.Contains(d.DynamicToken.Text)))
            .Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        bool HasLevel(PartBlockSyntax cell) => cell.DescendantNodes<DynamicSyntax>().Any(d => Levels.Contains(d.DynamicToken.Text))
            || (phrases.Count > 0 && cell.DescendantNodes<SyntaxTokenNode>().Any(t => phrases.Contains(t.Text)));
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .GroupBy(s => s.SectionName).ToDictionary(g => g.Key, g => g.First());
        var played = PlayedSections(root);
        var late = new List<(string Part, string? From)>();
        foreach (var part in root.DescendantNodes<PartBlockSyntax>().Select(b => b.PartName.Text).Distinct().Where(p => !drums.Contains(p)))
        {
            var cells = played.Select(s => sections[s].DescendantNodes<PartBlockSyntax>().Where(b => b.PartName.Text == part || (hands.Contains(part) && hands.Contains(b.PartName.Text))).ToList())
                .Select((c, i) => (Section: played[i], Cells: c)).Where(c => c.Cells.Any(Plays)).ToList();
            if (cells.Count == 0 || cells[0].Cells.Any(HasLevel))
                continue;
            var from = cells.FirstOrDefault(c => c.Cells.Any(HasLevel));
            if (from.Section != null)
                late.Add((part, from.Section));
        }
        return late.GroupBy(l => l.From).Select(g => new CompositionFinding("dynamics.late", $"{string.Join(", ", g.Select(l => l.Part))}: no level until {g.Key} — the "
            + "section a part begins in says none: write one at each part's first note (`@p`, `@mf`, `@f`, …), the level the piece opens at.") { Parts = [.. g.Select(l => l.Part)] });
    }

    /// <summary>
    /// Notes sounding before a player's first level, where the section it begins in does write one
    /// (owner's review 2026-11-02: 雨音の午後's left hand alone in bar 1, the first level the right
    /// hand's @pp in bar 2: its opening was the piece's loudest bar). Read from what plays, so a level in
    /// a phrase counts, and a piano's two hands are one player. A player told by <see cref="LateLevels"/>
    /// is not told again, and one with no level at all is told apart.
    /// </summary>
    private static IEnumerable<CompositionFinding> LevelAfterTheFirstNotes(MidiFile midi, HashSet<string> hands, IReadOnlyList<CompositionFinding> said)
    {
        var told = said.Where(f => f.Id == "dynamics.late").SelectMany(f => f.Parts).ToHashSet(System.StringComparer.Ordinal);
        var bars = midi.BarTicks.Where(b => b > 0).Distinct().OrderBy(b => b).Prepend(0).ToList();
        int BarOf(int tick) => bars.FindLastIndex(b => b <= tick) + 1;
        var notes = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Velocity)))
            .Where(n => !n.Part.EndsWith(" (chords)", System.StringComparison.Ordinal));
        foreach (var player in notes.GroupBy(n => hands.Contains(n.Part) ? "" : n.Part))
        {
            if (player.Any(n => told.Contains(n.Part)) || !player.Any(n => n.Velocity != MidiExporter.DefaultVelocity))
                continue;
            int from = player.Where(n => n.Velocity != MidiExporter.DefaultVelocity).Min(n => n.StartTick);
            var before = player.Where(n => n.StartTick < from).ToList();
            if (before.Count == 0)
                continue;
            var parts = before.Select(n => n.Part).Distinct().ToList();
            yield return new("dynamics.late", $"{string.Join(", ", parts)}: the notes before the first level (bar {BarOf(from)}) have none, and play between @mf and @f: "
                + "write one at the part's first note (`@p`, `@mf`, `@f`, …), the level the piece opens at.")
            { Parts = parts, Bars = [.. before.Select(n => BarOf(n.StartTick)).Distinct().OrderBy(b => b)] };
        }
    }

    /// <summary>The parts whose music writes a dynamic level, in a section's cell or in a phrase the
    /// cell names.</summary>
    internal static HashSet<string> DynamicLevelsByPart(SyntaxNode root)
    {
        static bool HasLevel(SyntaxNode n) => n.DescendantNodes<DynamicSyntax>().Any(d => Levels.Contains(d.DynamicToken.Text));
        var phrases = root.DescendantNodes<PhraseDeclarationSyntax>().Where(HasLevel).Select(p => p.Name.Text)
            .ToHashSet(System.StringComparer.Ordinal);
        var parts = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var cell in root.DescendantNodes<PartBlockSyntax>())
            if (HasLevel(cell) || (phrases.Count > 0 && cell.DescendantNodes<SyntaxTokenNode>().Any(t => phrases.Contains(t.Text))))
                parts.Add(cell.PartName.Text);
        return parts;
    }

    // The share of one note value past which a part reads as one value: an accompaniment's figure
    // may keep one, a melody may not (owner's trials 2026-10-29).
    private const double PartOneValue = 0.8, MelodyOneValue = 0.6;

    // Where an even pace is the music's own (owner's trial 2026-10-29: a hymn's soprano in quarters
    // was sent back, and came again stumbling over eighths and dotted quarters in every voice): the
    // melody's findings say so, and leave the choice to the composer.
    private const string EvenPaceKept = " — unless an even pace is the music's own character, as in a hymn, a chorale "
        + "or a march: then keep it.";

    // A band's tune is not let off so (owner's trial 2026-10-30: told of its eighths, a rock guitar
    // kept 95% of them "for the drive", sixty bars without a rest or a long note).
    private const string BandTuneSings = " — a band's drive is its drums' and bass's eighths under the tune: the tune over "
        + "them sings in longer notes, held over the beat and breathing between phrases, a hook in a rhythm of its own; "
        + "only a solo may run on in eighths.";

    // A melody whose bars mostly share one rhythm: half of them or more, over 8 bars at least (a
    // theme's rhythm comes back often, but not in every other bar).
    private const double SameRhythmShare = 0.5;
    private const int SameRhythmFewestBars = 8;

    // A section whose bars mostly share one rhythm: three quarters of them or more, over 4 bars at
    // least — a higher bar than the piece's half, since a section is a theme's own ground and
    // repeats its rhythm by design; what it should not do is repeat it in every bar.
    private const double SectionRhythmShare = 0.75;
    private const int SectionRhythmFewestBars = 4;

    // A section that frames the piece, by its name: its rhythm is not the tune's.
    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(intro|outro|coda|ending|tag|prelude|postlude|前奏|後奏|イントロ|アウトロ|エンディング|コーダ)\W*\d*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex FrameSectionRegex();

    /// <summary>The onsets outside the sections that frame the piece (owner's review 2026-11-02: 雨粒の午後's
    /// four bars of coda took both readings of its `4. 8 8 8` under their shares, 23 of 50 and 38 of 52).</summary>
    private static List<(int Start, int Length)> OutsideTheFrame(MidiFile midi, IReadOnlyList<(int Start, int Length)> onsets)
    {
        var starts = midi.SectionStarts.ToList();
        var framed = starts.Select((s, i) => (Name: s.Value, From: s.Key, To: i + 1 < starts.Count ? starts[i + 1].Key : int.MaxValue))
            .Where(s => FrameSectionRegex().IsMatch(s.Name)).ToList();
        return onsets.Where(o => !framed.Any(f => o.Start >= f.From && o.Start < f.To)).ToList();
    }

    /// <summary>The onsets in each section's first playing: a section the form plays again is written once,
    /// and its rhythm is counted once, as <see cref="SameRhythmSections"/> reads it (owner's trial 2026-11-07:
    /// a song whose chorus came back after each verse, as the composing guide asks, was told 25 of its 48 bars
    /// had one rhythm — its chorus and its verse counted at every playing). All of them when no section is played.</summary>
    private static List<(int Start, int Length)> FirstPlays(MidiFile midi, IReadOnlyList<(int Start, int Length)> onsets)
    {
        var spans = PlayedSpans(midi);
        return spans.Count == 0 ? [.. onsets] : onsets.Where(o => spans.Any(s => o.Start >= s.Start && o.Start < s.End)).ToList();
    }

    /// <summary>The sections (as the form first plays them) in which <paramref name="onsets"/>'s bars
    /// mostly share one rhythm: each section's name, the bars alike and the bars it sounds in.</summary>
    private static List<(string Name, int Same, int Bars)> SameRhythmSections(
        IReadOnlyList<(int Start, int Length)> onsets, MidiFile midi)
    {
        var poured = new List<(string, int, int)>();
        foreach (var (name, start, end) in PlayedSpans(midi).Where(s => !FrameSectionRegex().IsMatch(s.Name)))
        {
            var mine = onsets.Where(o => o.Start >= start && o.Start < end).ToList();
            var (same, bars) = SameRhythmBars(mine, midi.BarTicks.Where(b => b >= start && b < end));
            if (bars >= SectionRhythmFewestBars && same >= bars * SectionRhythmShare)
                poured.Add((name, same, bars));
        }
        return poured;
    }

    /// <summary>How many of the bars a part sounds in share its commonest rhythm (the onsets' places
    /// in the bar), and how many bars it sounds in.</summary>
    private static (int Same, int Bars) SameRhythmBars(IReadOnlyList<(int Start, int Length)> onsets, IEnumerable<int> barTicks)
    {
        var starts = barTicks.Distinct().OrderBy(t => t).ToList();
        if (starts.Count == 0 || starts[0] > 0)
            starts.Insert(0, 0);
        var byBar = new Dictionary<int, List<int>>();
        foreach (var (start, _) in onsets)
        {
            int i = starts.BinarySearch(start);
            if (i < 0)
                i = ~i - 1;
            (byBar.TryGetValue(i, out var list) ? list : byBar[i] = []).Add(start - starts[i]);
        }
        if (byBar.Count == 0)
            return (0, 0);
        int same = byBar.Values.GroupBy(l => string.Join(",", l)).Max(g => g.Count());
        return (same, byBar.Count);
    }

    /// <summary>
    /// For each part over the bass (not the drums, not a bass), the bars (indices into
    /// <paramref name="barList"/>) where it plays a line — three onsets or more, most of them single
    /// notes — and how many bars anything is played in.
    /// </summary>
    private static (Dictionary<string, HashSet<int>> Lines, int Played) LineBars(MidiFile midi,
        IReadOnlyList<PartDeclarationSyntax> parts, List<int> barList)
    {
        var lineParts = parts.Where(p => RoleOf(p) is { Drums: false, Bass: false }).Select(p => p.Name.Text)
            .ToHashSet(System.StringComparer.Ordinal);
        // Each voice of a part is read on its own: a tune in the first voice over the part's own
        // chords in the second is a line (owner's reviews 2026-11-01: two rock instrumentals wrote
        // the chorus so, and were told "a tune in 0 of the 76 bars").
        var onsets = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick)))
            .Where(n => lineParts.Contains(n.Part))
            .GroupBy(n => (n.Part, n.Voice, n.StartTick)).Select(g => (g.Key.Part, g.Key.Voice, g.Key.StartTick, Single: g.Count() == 1)).ToList();
        var lines = lineParts.ToDictionary(p => p, _ => new HashSet<int>(), System.StringComparer.Ordinal);
        // Bars of single notes alone, one or two of them: a tune in long notes when they run on.
        var held = lineParts.ToDictionary(p => p, _ => new HashSet<int>(), System.StringComparer.Ordinal);
        int played = 0;
        for (int b = 0; b < barList.Count; b++)
        {
            int start = barList[b], end = b + 1 < barList.Count ? barList[b + 1] : int.MaxValue;
            var inBar = onsets.Where(o => o.StartTick >= start && o.StartTick < end).ToList();
            if (inBar.Count == 0)
                continue;
            played++;
            foreach (var g in inBar.GroupBy(o => o.Part))
            {
                bool line = false, singles = false;
                foreach (var v in g.GroupBy(o => o.Voice))
                {
                    int count = v.Count(), single = v.Count(o => o.Single);
                    // Most of the onsets single notes — or a chord struck where the tune rests, the
                    // chords no more than half the single notes (`<g, d>4 b'4 d''2`: what the "no
                    // tune" finding itself asks for; owner's review 2026-11-01).
                    if (count >= 3 && (single >= count * TuneSingleShare || (single >= 2 && (count - single) * 2 <= single)))
                        line = true;
                    else if (single == count)
                        singles = true;
                }
                if (line)
                    lines[g.Key].Add(b);
                else if (singles)
                    held[g.Key].Add(b);
            }
        }
        // A tune that sings in half and whole notes — as the rhythm finding asks of one over a band's
        // eighths — has bars of one or two notes (owner's review 2026-10-30: a rock trio's tune in
        // halves and quarters was counted in 23 of its 32 bars). Such a bar is the tune's when it
        // runs on from, or into, another bar of the tune or of single notes.
        foreach (var (part, bars) in held)
            foreach (int b in bars)
                if (bars.Contains(b - 1) || bars.Contains(b + 1) || lines[part].Contains(b - 1) || lines[part].Contains(b + 1))
                    lines[part].Add(b);
        return (lines, played);
    }

    /// <summary>The parts words are set to or a singer sings: a row's melody, or a <c>singer</c> line's.</summary>
    private static HashSet<string> SungPartsOf(SyntaxNode root)
        => root.DescendantNodes<LyricsRowRenderSyntax>().Select(Svg.Collector.RenderSpecParser.RowTarget).OfType<string>()
            .Concat(Music.LyricSinger.LinesOf(root).Select(l => l.Part).OfType<string>())
            .ToHashSet(System.StringComparer.Ordinal);

    /// <summary>
    /// The parts that carry the melody: those a lyrics track sings; else, beside a piano, the
    /// parts that are neither the piano nor a band's drums, bass or chords (a violin's, a flute's);
    /// else a piano's right hand. <paramref name="under"/> is the parts beside a piano that play the
    /// harmony under one of them (<see cref="Leads"/>): not the tune, but lines whose clashes still say
    /// what the piece's language is (<see cref="Clashes"/>).
    /// </summary>
    private static HashSet<string> MelodiesOf(string source, IReadOnlyList<PartDeclarationSyntax> parts,
        IReadOnlyDictionary<string, bool> hands, bool band, MidiFile? midi, out HashSet<string> under)
    {
        under = new HashSet<string>(System.StringComparer.Ordinal);
        var sung = SungPartsOf(SyntaxTree.Parse(source).GetRoot());
        // A choir — three voices or more singing words — has its tune in the top voice; the voices under
        // it sing the harmony, a bass leaping by its roots (owner's trial 2026-11-08: a mixed choir's
        // tenor and bass, humming whole notes under a verse, were told their rhythm and their leaps as
        // the melody's). A duet's two singers are both its tune.
        if (sung.Count >= 3 && midi != null)
        {
            var middles = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.Pitch)))
                .Where(n => sung.Contains(n.Part)).GroupBy(n => n.Part)
                .Select(g => (Part: g.Key, Middle: g.Select(n => n.Pitch).Order().ElementAt(g.Count() / 2))).ToList();
            if (middles.Count > 0)
                return [middles.MaxBy(m => m.Middle).Part];
        }
        if (sung.Count > 0)
            return sung;
        // Beside a piano only (owner's trial 2026-10-29: in strings with drums, every string — the
        // viola's figure, the cello's bass — was held to a melody's rhythm).
        var solos = parts.Where(p => !hands.ContainsKey(p.Name.Text)
                && !(RoleOf(p) is var r && (r.Drums || r.Bass || (band && r.Chords))))
            .Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        if (hands.Count > 0 && solos.Count > 0 && solos.Count < parts.Count)
        {
            var leads = midi != null ? Leads(solos, midi) : solos;
            under.UnionWith(solos.Except(leads));
            return leads;
        }
        return hands.Where(h => !h.Value).Select(h => h.Key).ToHashSet(System.StringComparer.Ordinal);
    }

    /// <summary>The share of a part's onsets a higher part strikes with it, from which the part is
    /// the harmony under that one and not a melody (<see cref="Leads"/>).</summary>
    private const double UnderShare = 2.0 / 3;

    /// <summary>
    /// Of the parts that may carry the tune, those that LEAD: a part whose onsets are mostly
    /// (<see cref="UnderShare"/>) struck with another such part sounding higher plays the harmony
    /// under that one (a unison doubling is the line itself, and leads with it), as a section's second
    /// alto, its trombones under the lead, a horn doubling the line (eval 4, a big band: all 13
    /// horns were told their rhythm and their clashes as "the melody"; the choir's rule, the top
    /// voice sings the tune, read by onsets). With fewer than three, or where none would be left,
    /// all of them. LILYSHARP-OWN, a reading.
    /// </summary>
    private static HashSet<string> Leads(HashSet<string> candidates, MidiFile midi)
    {
        if (candidates.Count < 3)
            return candidates;
        // Each part's onsets: the tick and the top pitch struck there.
        var onsets = midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9 && !n.IsGrace).Select(n => (Part: n.Part ?? t.Name, n.StartTick, n.Pitch)))
            .Where(n => candidates.Contains(n.Part))
            .GroupBy(n => n.Part)
            .ToDictionary(g => g.Key, g => g.GroupBy(n => n.StartTick).ToDictionary(t => t.Key, t => t.Max(n => n.Pitch)), System.StringComparer.Ordinal);
        var leads = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var p in candidates)
        {
            if (!onsets.TryGetValue(p, out var own) || own.Count == 0)
                continue;
            int under = own.Count(o => onsets.Any(q => q.Key != p && q.Value.TryGetValue(o.Key, out int top) && top > o.Value));
            if (under < UnderShare * own.Count)
                leads.Add(p);
        }
        return leads.Count > 0 ? leads : candidates;
    }

    /// <summary>A pitch class named as the key spells it (<see cref="PartRanges.SpelledFromPitch(int, int)"/>).</summary>
    private static string PitchClassName(int pitch, int fifths) => PartRanges.SpelledFromPitch((pitch % 12 + 12) % 12 + 60, fifths)[..^1];

    /// <summary>A key's tonic as written (<c>ees</c>, <c>fis</c>, <c>as</c>) named as a musician names it: E♭, F♯, A♭.</summary>
    internal static string TonicName(string tonic)
        => tonic.Length == 0 ? tonic : char.ToUpperInvariant(tonic[0]) + tonic[1..] switch
        {
            "is" => "♯", "isis" => "𝄪", "es" or "s" => "♭", "eses" or "ses" => "𝄫", _ => "",
        };

    /// <summary>
    /// The key the piece begins in and the one it ends in, as the form plays them: the first and the
    /// last section played, each in its own <c>key</c>, else in the file's — a section that writes
    /// none is in the file's key whatever was played before it (owner's trial 2026-10-29: B in D
    /// major, the A after it and the coda back in G with no line of their own, was told it "ends in
    /// D major", and the chat wrote a `key g major` the coda did not need). Null with no key written.
    /// </summary>
    internal static ((string Tonic, string Mode) Home, (string Tonic, string Mode) End)? PlayedKeys(SyntaxNode root, MidiFile? midi = null)
    {
        static (string, string)? Of(KeySignatureSyntax? k)
            => k is null || k.IsCustom ? null
                : (k.Pitch.ToFullString().Trim().ToLowerInvariant(), k.Mode.Text.ToLowerInvariant());
        var keys = root.DescendantNodes<KeySignatureSyntax>().ToList();
        static bool InSection(SyntaxNode n)
        {
            for (var p = n.Parent; p != null; p = p.Parent)
                if (p is SectionDeclarationSyntax)
                    return true;
            return false;
        }
        var fileKey = Of(keys.FirstOrDefault(k => !InSection(k)));
        var sections = root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .GroupBy(s => s.SectionName).ToDictionary(g => g.Key, g => g.First());
        (string, string)? KeyOf(string section)
            => sections.TryGetValue(section, out var s) ? Of(s.DescendantNodes<KeySignatureSyntax>().LastOrDefault()) ?? fileKey : fileKey;
        var form = root.DescendantNodes<FormDeclarationSyntax>().Where(f => !f.InScore).OrderBy(f => f.Name != null).FirstOrDefault();
        // (through the form's jumps, where the caller has the played walk: JumpedPlays)
        var played = form == null ? [] : JumpedPlays(form, midi) ?? PlaysOf(form);
        if (played.Count > 0)
            return KeyOf(played[0]) is { } first && KeyOf(played[^1]) is { } last ? (first, last) : null;
        // No form: the keys as written.
        var written = keys.Select(Of).OfType<(string, string)>().ToList();
        return written.Count > 0 ? (written[0], written[^1]) : null;
    }

    /// <summary>The top-level sections that write <c>key none</c> as their last key: music in no key, whose
    /// notes no tonic is heard against (owner's decision 2026-11-15 for a file's own <c>key none</c>; the
    /// same for a section's, session 1375).</summary>
    internal static HashSet<string> KeylessSections(SyntaxNode root)
        => root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null })
            .Where(s => s.DescendantNodes<KeySignatureSyntax>().LastOrDefault() is { IsNone: true })
            .Select(s => s.SectionName).ToHashSet(System.StringComparer.Ordinal);

    /// <summary>Whether the first and the last section the form plays are in no key (<see cref="KeylessSections"/>):
    /// there the piece has no tonic to begin on, or to close on.</summary>
    internal static (bool Begins, bool Ends) PlayedKeyless(SyntaxNode root, MidiFile? midi)
    {
        var keyless = KeylessSections(root);
        if (keyless.Count == 0)
            return (false, false);
        var form = root.DescendantNodes<FormDeclarationSyntax>().Where(f => !f.InScore).OrderBy(f => f.Name != null).FirstOrDefault();
        var played = form == null ? [] : JumpedPlays(form, midi) ?? PlaysOf(form);
        return played.Count > 0 ? (keyless.Contains(played[0]), keyless.Contains(played[^1])) : (false, false);
    }

    /// <summary>Whether the piece begins or ends in no key (<see cref="PlayedKeyless"/>): then it has no home
    /// key to come back to, or no last one to close in.</summary>
    internal static bool BeginsOrEndsKeyless(SyntaxNode root, MidiFile? midi)
        => PlayedKeyless(root, midi) is var (begins, ends) && (begins || ends);

    /// <summary>The music whose spelling can be read, each with its key: a section's part blocks, and a top-level
    /// phrase played by one part alone. Not the drums, nor a transposing part unless the file is in concert pitch.</summary>
    internal static List<(string Part, SyntaxNode Music, (string, string)? Key)> MusicBlocks(SyntaxNode root, IReadOnlyList<PartDeclarationSyntax> parts, bool concert)
    {
        static (string Tonic, string Mode)? Of(KeySignatureSyntax? k)
            => k is null || k.IsCustom ? null : (k.Pitch.ToFullString().Trim().ToLowerInvariant(), k.Mode.Text.ToLowerInvariant());
        static bool InSection(SyntaxNode n)
        {
            for (var p = n.Parent; p != null; p = p.Parent)
                if (p is SectionDeclarationSyntax)
                    return true;
            return false;
        }
        var fileKey = Of(root.DescendantNodes<KeySignatureSyntax>().FirstOrDefault(k => !InSection(k)));
        var read = parts.Where(p => !RoleOf(p).Drums && (concert || Svg.Model.InstrumentDefaults.GetTransposition(InstrumentOf(p)) % 12 == 0))
            .Select(p => p.Name.Text).ToHashSet(System.StringComparer.Ordinal);
        var blocks = new List<(string Part, SyntaxNode Music, (string, string)? Key)>();
        foreach (var section in root.DescendantNodes<SectionDeclarationSyntax>().Where(s => s.Parent is { Parent: null }))
        {
            var key = Of(section.DescendantNodes<KeySignatureSyntax>().LastOrDefault()) ?? fileKey;
            foreach (var block in section.DescendantNodes<PartBlockSyntax>().Where(b => read.Contains(b.PartName.Text)))
                blocks.Add((block.PartName.Text, block, key));
        }
        var cells = root.DescendantNodes<PartBlockSyntax>().ToList();
        foreach (var phrase in root.DescendantNodes<PhraseDeclarationSyntax>().Where(p => p.Parent is CompilationUnitSyntax))
        {
            var players = cells.Where(c => c.DescendantNodes<VariableReferenceSyntax>().Any(r => r.Name.Text == phrase.Name.Text))
                .Select(c => c.PartName.Text).Distinct().ToList();
            if (players.Count == 1 && read.Contains(players[0]))
                blocks.Add((players[0], phrase, fileKey));
        }
        return blocks;
    }

    /// <summary>
    /// Notes of the key written under another name (owner's trial 2026-10-30: a bass in E♭ minor
    /// wrote <c>b</c> and <c>fis</c> for the key's C♭ and G♭, its staff full of naturals and sharps).
    /// A note the key does not hold — a raised leading tone, a chromatic passing note — is not one.
    /// Each section's notes are read in its own key, a top-level phrase's in the file's; a part that
    /// reads a transposed staff only when the file writes <c>pitch concert</c>.
    /// </summary>
    private static IEnumerable<CompositionFinding> SpelledAgainstTheKey(SyntaxNode root, IReadOnlyList<PartDeclarationSyntax> parts, bool concert)
    {
        var blocks = MusicBlocks(root, parts, concert);
        int[] major = [0, 2, 4, 5, 7, 9, 11], minor = [0, 2, 3, 5, 7, 8, 10];
        const string letters = "cdefgab";
        int[] natural = [0, 2, 4, 5, 7, 9, 11];
        var wrong = new Dictionary<string, Dictionary<(string Written, string Key), int>>(System.StringComparer.Ordinal);
        var outside = new Dictionary<string, Dictionary<(string Written, string Natural), int>>(System.StringComparer.Ordinal);
        string keyName = "";
        foreach (var (part, music, key) in blocks)
        {
            if (key is not var (tonic, mode) || mode is not ("major" or "minor") || tonic.Length == 0 || !letters.Contains(tonic[0]))
                continue;
            int tonicPc = PitchClass(tonic), tonicLetter = letters.IndexOf(tonic[0]);
            var steps = mode == "major" ? major : minor;
            // The key's own name for each of its pitch classes.
            var spelled = new Dictionary<int, string>();
            for (int i = 0; i < 7; i++)
            {
                int letter = (tonicLetter + i) % 7, pc = (tonicPc + steps[i]) % 12;
                int alter = ((pc - natural[letter]) % 12 + 18) % 12 - 6;
                spelled[pc] = letters[letter] + alter switch { -2 => "eses", -1 => "es", 1 => "is", 2 => "isis", _ => "" };
            }
            foreach (var pitch in music.DescendantNodes<PitchSyntax>().Where(p => p.Parent is NoteSyntax or ChordSyntax or ArpeggioSyntax))
            {
                if (pitch.GetChild(0) is not SyntaxTokenNode token || token.Text.Length == 0)
                    continue;
                string written = token.Text.ToLowerInvariant();
                int pc = PitchClass(written);
                if (!spelled.TryGetValue(pc, out var own))
                {
                    // A note out of the key that is a plain natural, written with an accidental the
                    // key does not use — the leading tone B as `ces` in C minor (owner's review
                    // 2026-10-30: the chat's AI thought the key turned `b` into B-flat, and wrote every
                    // B natural as C-flat). A sharp in a key of sharps is left alone: E-sharp in
                    // F-sharp minor's dominant is the right name.
                    bool flat = written.EndsWith("es", System.StringComparison.Ordinal) || written is "as";
                    bool keyFlats = spelled.Values.Any(v => v.EndsWith("es", System.StringComparison.Ordinal) && v[0] == written[0]);
                    bool keySharps = spelled.Values.Any(v => v.EndsWith("is", System.StringComparison.Ordinal));
                    int at = System.Array.IndexOf(natural, pc);
                    if (written.Length == 1 || at < 0 || (flat ? keyFlats : keySharps))
                        continue;
                    if (!outside.TryGetValue(part, out var odd))
                        outside[part] = odd = [];
                    odd[(written, letters[at].ToString())] = odd.GetValueOrDefault((written, letters[at].ToString())) + 1;
                    keyName = $"{TonicName(tonic)} {mode}";
                    continue;
                }
                if (own[0] == written[0])
                    continue;
                if (!wrong.TryGetValue(part, out var counts))
                    wrong[part] = counts = [];
                counts[(written, own)] = counts.GetValueOrDefault((written, own)) + 1;
                keyName = $"{TonicName(tonic)} {mode}";
            }
        }
        foreach (var (part, counts) in wrong)
        {
            if (counts.Values.Sum() < MisspelledFewest)
                continue;
            var most = counts.OrderByDescending(c => c.Value).Take(3).Select(c => $"`{c.Key.Written}` for its `{c.Key.Key}` ({c.Value} times)");
            yield return new("spelling.key", $"{part}: notes of the key written under another name, in {keyName} — {string.Join(", ", most)}: write a note of "
                + "the key by the key's own name; a sharp or a natural in a flat key (a flat in a sharp one) reads as a note out of the key.") { Parts = [part] };
        }
        foreach (var (part, counts) in outside)
        {
            if (counts.Values.Sum() < OddlySpelledFewest)
                continue;
            var ordered = counts.OrderByDescending(c => c.Value).ToList();
            var most = ordered.Take(3).Select(c => $"`{c.Key.Written}` for `{c.Key.Natural}` ({c.Value} times)");
            var (w, n) = ordered[0].Key;
            yield return new("spelling.natural", $"{part}: naturals out of the key written with an accidental it does not use, in {keyName} — {string.Join(", ", most)}: "
                + $"a note's name is its pitch and the key never changes it — {char.ToUpperInvariant(n[0])} natural is `{n}` in any key, drawn "
                + $"with its natural sign where the key alters it; `{w}` prints a {TonicName(w)}. Write each by its natural name.") { Parts = [part] };
        }
    }

    // Notes of the key misspelled in a part this many times: a habit, not a slip.
    private const int MisspelledFewest = 4;

    // A drum part's same bar played this many times running, no fill between: its phrases unmarked.
    private const int SameDrumBarsFewest = 16;

    // Naturals out of the key written with a foreign accidental this many times (a leading tone comes
    // seldom, and one `ces` for B in C minor is already a misreading).
    private const int OddlySpelledFewest = 2;

    /// <summary>The pitch class of a note name (<c>fis</c>, <c>bes</c>, <c>es</c>), 0 = C.</summary>
    internal static int PitchClass(string name)
    {
        int step = name[0] switch { 'c' => 0, 'd' => 2, 'e' => 4, 'f' => 5, 'g' => 7, 'a' => 9, _ => 11 };
        string suffix = name[1..];
        int alter = suffix switch { "is" => 1, "isis" => 2, "es" or "s" => -1, "eses" => -2, _ => 0 };
        return ((step + alter) % 12 + 12) % 12;
    }

    /// <summary>The part's <c>instrument</c>, lower case; empty when it names none. A hyphenated
    /// preset is three tokens (word, minus, word), joined back into one word.</summary>
    internal static string InstrumentOf(PartDeclarationSyntax part)
        => HyphenSpacingRegex().Replace(PropOf(part, "instrument"), "-");

    private static string PropOf(PartDeclarationSyntax part, string name) => string.Join(" ", part.Properties
        .Where(p => p.NameToken.Text.Equals(name, System.StringComparison.OrdinalIgnoreCase))
        .SelectMany(p => Enumerable.Range(2, System.Math.Max(0, p.SlotCount - 2)).Select(p.GetChild))
        .OfType<SyntaxTokenNode>().Select(t => t.Text.Trim('"'))).ToLowerInvariant();

    /// <summary>
    /// Each part's line voice: of a part written in voices (<c>voice { } { }</c>), the voice with the
    /// most single-note onsets — the tune over the part's own chords; 0 for a part in one voice.
    /// The melody readings (its values, rhythm, steps, contour, clashes, endings) read that voice
    /// alone (owner's reviews 2026-11-01: two rock instrumentals wrote the chorus tune in the first
    /// voice over power chords in the second, and read as one line it was "no tune", "19% steps",
    /// "67% eighths", with octave slips between the two).
    /// </summary>
    /// <remarks>A voice under another voice's chords is their bass, however many single notes it
    /// has, not the tune (owner's review 2026-11-01, Ameagari-no-Cafe: a guitar's thumb, read as
    /// the line, was told "98% half notes" and made busy, on the figure the guide gives).</remarks>
    internal static Dictionary<string, int> LineVoices(MidiFile midi)
        => midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.Pitch)))
            .GroupBy(n => n.Part)
            .ToDictionary(p => p.Key, p =>
            {
                var voices = p.GroupBy(n => n.Voice)
                    .Select(v => (Voice: v.Key, Singles: v.GroupBy(n => n.StartTick).Count(g => g.Count() == 1),
                        Under: VoiceIsUnderChords(v.Select(n => (n.StartTick, n.Pitch)),
                            p.Where(o => o.Voice != v.Key).GroupBy(o => o.Voice).Select(o => o.Select(n => (n.StartTick, n.Pitch))))))
                    .ToList();
                var lines = voices.Where(v => !v.Under).ToList();
                return (lines.Count > 0 ? lines : voices).OrderByDescending(v => v.Singles).ThenBy(v => v.Voice).First().Voice;
            }, System.StringComparer.Ordinal);

    /// <summary>A voice whose notes lie, on average, below the lowest notes of another voice's
    /// chords, that voice striking chords at half its onsets or more: their bass.</summary>
    private static bool VoiceIsUnderChords(IEnumerable<(int StartTick, int Pitch)> voice, IEnumerable<IEnumerable<(int StartTick, int Pitch)>> others)
    {
        double average = voice.Average(n => n.Pitch);
        foreach (var other in others)
        {
            var onsets = other.GroupBy(n => n.StartTick).ToList();
            var chords = onsets.Where(g => g.Count() >= 2).ToList();
            if (chords.Count * 2 >= onsets.Count && chords.Count > 0 && average < chords.Average(g => g.Min(n => n.Pitch)))
                return true;
        }
        return false;
    }

    /// <summary>The pitched notes of each part's line voice (<see cref="LineVoices"/>), the drums left out.</summary>
    internal static List<(string Part, int StartTick, int DurationTicks, int Pitch)> LineNotes(MidiFile midi)
    {
        var voices = LineVoices(midi);
        return midi.Tracks.SelectMany(t => t.Notes.Where(n => n.Channel != 9).Select(n => (Part: n.Part ?? t.Name, n.Voice, n.StartTick, n.DurationTicks, n.Pitch)))
            .Where(n => voices.GetValueOrDefault(n.Part) == n.Voice)
            .Select(n => (n.Part, n.StartTick, n.DurationTicks, n.Pitch)).ToList();
    }

    internal static bool IsDrums(PartDeclarationSyntax part) => RoleOf(part).Drums;

    /// <summary>What a part is in a band: drums, a bass, a chord instrument (guitar, keyboards), and
    /// whether its sound is electric (an electric guitar or bass, an organ, a synth).</summary>
    private readonly record struct Role(bool Drums, bool Bass, bool Chords, bool Electric);

    private static Role RoleOf(PartDeclarationSyntax part)
    {
        string Prop(string name) => PropOf(part, name);
        string instrument = Prop("instrument"), sound = Prop("midiInstrument"), clef = Prop("clef");
        bool drums = clef.Contains("percussion") || sound.Contains("drum");
        bool bass = instrument is "bass" or "bass5" or "bass6" || (sound.Contains("bass") && !sound.Contains("contrabass"));
        bool chords = instrument.StartsWith("guitar") || instrument.StartsWith("piano")
            || ChordInstrumentSoundRegex().IsMatch(sound);
        // A band's organ is the drawbar, percussive or rock one. A church or reed organ is a
        // choir's and a chapel's: a choir anthem with "church organ" was read as a band piece and
        // told to keep one tempo and to add drums and an electric bass (grammar evaluation 2,
        // 2026-11-12, anthem.lys). It stays a chord instrument.
        bool electric = ElectricSoundRegex().IsMatch(sound)
            && !ChurchOrganSoundRegex().IsMatch(sound);
        return new Role(drums, bass && !drums, chords && !drums, electric);
    }

    /// <summary>The file's top-level <c>title "…"</c>, or null when it writes none (or an empty one).</summary>
    public static string? TitleOf(string source)
    {
        var m = TitleLineRegex().Match(source);
        return m.Success && m.Groups[1].Value.Trim().Length > 0 ? m.Groups[1].Value.Trim() : null;
    }

    /// <summary>A title that names no piece: a template's or a tool's placeholder.</summary>
    public static bool IsPlaceholderTitle(string title)
        => PlaceholderTitleRegex().IsMatch(title.Trim());

    // A duration's name, for the sentence ("whole", "quarter", …), else its quarters.
    private static string Value(int ticks, int tpq)
    {
        double q = ticks / (double)tpq;
        return q switch
        {
            >= 3.9 and <= 4.1 => "whole note",
            >= 2.9 and <= 3.1 => "dotted half note",
            >= 1.9 and <= 2.1 => "half note",
            >= 1.4 and <= 1.6 => "dotted quarter note",
            >= 0.9 and <= 1.1 => "quarter note",
            >= 0.45 and <= 0.55 => "eighth note",
            >= 0.2 and <= 0.3 => "sixteenth note",
            _ => $"{q:0.##}-quarter note",
        };
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?m)^\s*pitch\s+concert\b")]
    private static partial System.Text.RegularExpressions.Regex ConcertPitchRegex();

    [System.Text.RegularExpressions.GeneratedRegex("electric guitar|overdriven guitar|distortion guitar")]
    private static partial System.Text.RegularExpressions.Regex ElectricGuitarSoundRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(unis(on|\.)?|a\s*2)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex UnisonWordRegex();

    [System.Text.RegularExpressions.GeneratedRegex("chorus|sabi|refrain|hook", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ChorusNameRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"[\d'_-]+$")]
    private static partial System.Text.RegularExpressions.Regex SectionNumberSuffixRegex();

    [System.Text.RegularExpressions.GeneratedRegex("piano|organ|clavi|harpsichord")]
    private static partial System.Text.RegularExpressions.Regex KeyboardSoundRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"@arpeggio(?!\s*\(\s*bracket)")]
    private static partial System.Text.RegularExpressions.Regex UnbracketedArpeggioRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"\s+")]
    private static partial System.Text.RegularExpressions.Regex WhitespaceRunRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"@\s*[\w.()<>!]+")]
    private static partial System.Text.RegularExpressions.Regex MarkRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*\w+\s*\{\s*cue\b[^{}]*\{[^{}]*\}\s*\}\s*$")]
    private static partial System.Text.RegularExpressions.Regex CuesOnlyCellRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(dc|ds)\b")]
    private static partial System.Text.RegularExpressions.Regex DaCapoRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"""(?:[^""\\]|\\.)*""")]
    private static partial System.Text.RegularExpressions.Regex StringLiteralRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"@!?\w+(\([^()]*\))?(\.\w+)*")]
    private static partial System.Text.RegularExpressions.Regex AttributeRegex();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"\b(time!?\s+(none|[\d+]+/\d+(\s*\([\d+]+\))?)|clef!?\s+\w+|partial\s+\d+\.*|tempo!?(\s+""[^""]*"")?(\s+\d+\.*\s*=\s*\d+|\s+\d+)?(\s+bare)?)")]
    private static partial System.Text.RegularExpressions.Regex SettingWordRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*\w+\s*\{[\s|Rrs\d.*]*\}\s*$")]
    private static partial System.Text.RegularExpressions.Regex RestsOnlyCellRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"\s*-\s*")]
    private static partial System.Text.RegularExpressions.Regex HyphenSpacingRegex();

    [System.Text.RegularExpressions.GeneratedRegex("guitar|piano|organ|clavi|synth|pad")]
    private static partial System.Text.RegularExpressions.Regex ChordInstrumentSoundRegex();

    [System.Text.RegularExpressions.GeneratedRegex("electric|overdriven|distortion|organ|synth")]
    private static partial System.Text.RegularExpressions.Regex ElectricSoundRegex();

    [System.Text.RegularExpressions.GeneratedRegex("church organ|reed organ")]
    private static partial System.Text.RegularExpressions.Regex ChurchOrganSoundRegex();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[ \t]*title[ \t]+""((?:[^""\\]|\\.)*)""", System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex TitleLineRegex();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^(new piece|new score|untitled|title|piece|my piece|song|composition|無題|新しい曲|タイトル)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex PlaceholderTitleRegex();
}
