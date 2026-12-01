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

using System.Text;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.LilyPond;

// Attachments: articulations and post-events (SplitAttachments, MapArticulation), the @mark
// families (EmitMark: fingering, pedal, free text, diagrams, text spans, stroke fingers),
// navigation marks. Split out of LilyPondExporter.cs as a partial class (2026-10-02); same
// instance state, no behavior change.
public sealed partial class LilyPondExporter
{
    // A note's attachments split into those that must precede the note (a
    // rehearsal \mark, a \deadNote prefix, a forced stem direction) and those
    // that trail it (string numbers, ties, dynamics, articulation scripts).
    /// <summary>Fills <c>SharedState.CrossTargets</c> for a book that writes <c>@cross</c>.</summary>
    private void CollectCrossTargets(SyntaxTree tree, RenderDeclarationSyntax? render)
    {
        _shared.CrossTargets.Clear();
        if (render is null
            || !tree.GetRoot().DescendantNodes<ArticulationSyntax>().Any(a => a.Name == "cross"))
            return;
        var rows = render.DescendantNodes().OfType<StaffRenderSyntax>()
            .Where(s => RenderPartName(s) != null).ToList();
        if (rows.Count < 2)
            return;
        for (int i = 0; i < rows.Count; i++)
        {
            // A two-staff grand staff's hands cross to each other, as on the page.
            int? group = rows[i].Parent is GrandStaffRenderSyntax g ? g.Span.Start : null;
            var hands = group == null ? [] : rows.Where(r => r.Parent is GrandStaffRenderSyntax o && o.Span.Start == group).ToList();
            var target = hands.Count == 2 ? hands.First(h => h.Span.Start != rows[i].Span.Start)
                : rows[Svg.Layout.CrossStaffEngraver.TargetStaffOf(i, rows.Count)];
            _shared.CrossTargets[RenderPartName(rows[i])!] = RenderPartName(target)!;
        }
    }

    /// <summary>
    /// Reads off the page which <c>@arpeggio(cross)</c> it connected, and to what
    /// (<see cref="CrossArpeggios.Sources"/> — the pairing the page draws by), for a book that
    /// writes one: <see cref="SplitAttachments"/> writes the upper chord's, and
    /// <see cref="ArpeggioFromAbove"/> the lower staff's, which wrote nothing.
    /// </summary>
    private void CollectCrossArpeggios(SyntaxTree tree, RenderDeclarationSyntax? render)
    {
        _shared.CrossArpeggioUppers = new();
        _shared.CrossArpeggioReached = new();
        if (render is null
            || !tree.GetRoot().DescendantNodes<MusicMarkSyntax>().Any(Semantics.AnnotationValues.IsArpeggioCross)
            || PageModel(tree, render) is not { } score)
            return;
        (_shared.CrossArpeggioUppers, _shared.CrossArpeggioReached, _) = CrossArpeggios.Sources(score);
    }

    /// <summary>
    /// The arpeggio a note or chord of the LOWER staff takes because a cross-staff one runs
    /// down to it — <c>\arpeggio</c>, or <c>\nonArpeggiato</c> under a bracket — or nothing.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/span-arpeggio-engraver.cc:94-110 process_acknowledged — the span
    ///   is made of the arpeggios the staves HAVE at the moment ("items_.size () > 1"), so
    ///   every staff the line crosses must write its own.
    /// </remarks>
    private string ArpeggioFromAbove(SyntaxNode host)
        => _shared.CrossArpeggioReached.TryGetValue(host.SourceStart, out var part)
            ? part == SpanArpeggioPart.Bracket ? "\\nonArpeggiato" : "\\arpeggio"
            : "";

    private (string Prefix, string Suffix) SplitAttachments(IEnumerable<SyntaxNode> arts)
    {
        // The arrow head of @arpeggio(up) / (down), for one moment, in the context that makes
        // the grob ("" = the voice's own).
        // LILYSHARP-OWN: `\once \override` rather than LilyPond's \arpeggioArrowUp, which stays
        // set until \arpeggioNormal — Lily#'s arrow is one chord's.
        // LILYPOND-REF: ly/property-init.ly arpeggioArrowUp / arpeggioArrowDown —
        //   `\override Arpeggio.arpeggio-direction = #UP` (after reverting the stencil and
        //   X-extent a preceding \arpeggioBracket may have set, which the twin never writes).
        static string ArpeggioArrowOverride(int arrow, string context)
            => "\\once \\override " + context + "Arpeggio.arpeggio-direction = #" + (arrow > 0 ? "UP" : "DOWN") + " ";

        var prefix = new StringBuilder();
        var suffix = new StringBuilder();
        // The ends that INCLUDE their note (owner's decision 2026-10-28: an @! is written on the
        // last note its line covers) go out AFTER the note and everything on it — its siblings
        // `~` `)` `]` too, so they ride _trailingMusic as \breathe does — at the moment the note
        // ends, where LilyPond's own spelling puts them, before the next note.
        void Trail(string music)
        {
            if (_trailingSpanEnds.Length > 0) _trailingSpanEnds.Append(' ');
            _trailingSpanEnds.Append(music);
        }
        foreach (var a in arts)
        {
            switch (a)
            {
                // `@cross`: the note goes to the other staff and the voice comes straight back,
                // so the next note is the part's again. A part with no other staff stays where
                // it is (LYS4031 says so on the page's side).
                // LILYPOND-REF: lily/change-iterator.cc:74-99 Change_iterator::process.
                case ArticulationSyntax { Name: "cross" }:
                    if (_currentPartName is { } crossPart && _shared.CrossTargets.TryGetValue(crossPart, out var crossTarget))
                    {
                        prefix.Append("\\change Staff = \"").Append(crossTarget).Append("\" ");
                        Trail("\\change Staff = \"" + crossPart + "\"");
                    }
                    else if (_currentPartName is null)
                        _warnings.Add("@cross in a phrase is not written to the twin: the staff it leaves depends on the part playing it");
                    break;
                // @arpeggio(cross) / @arpeggio(cross bracket) (owner's decision 2026-11-12): the
                // chord's own arpeggio or bracket, and — where the page found something below
                // to run down to — the property that makes LilyPond span the two, for THIS
                // moment only (\once): two plain @arpeggio at one moment stay two lines on the
                // page, so the twin must not connect them. Unconnected, it is the plain one.
                // LILYPOND-REF: lily/span-arpeggio-engraver.cc:59-61 Chord_onset_info — connectArpeggios
                //   and connectChordBrackets, read (:106-109, in process_acknowledged) at the
                //   moment the arpeggios are acknowledged;
                //   ly/engraver-init.ly:479 — the engraver is StaffGroup's, which GrandStaff and
                //   PianoStaff are made from.
                case MusicMarkSyntax mk when Semantics.AnnotationValues.ArpeggioWords(mk) is { Cross: true } crossed:
                    bool connected = mk.Parent is { } crossHost && _shared.CrossArpeggioUppers.Contains(crossHost.SourceStart);
                    if (connected)
                        prefix.Append("\\once \\set GrandStaff.")
                            .Append(crossed.Bracket ? "connectChordBrackets" : "connectArpeggios").Append(" = ##t ");
                    // (cross up) / (cross down): the SPAN arpeggio is the GrandStaff's grob, so
                    // its arrow is set there; unconnected, the arrow is the chord's own.
                    // LILYPOND-REF: lily/span-arpeggio-engraver.cc:94-109 process_acknowledged —
                    //   `make_item (info->item_name_, SCM_EOL)` in the engraver's own context.
                    if (crossed.Arrow != 0)
                        prefix.Append(ArpeggioArrowOverride(crossed.Arrow, connected ? "GrandStaff." : ""));
                    suffix.Append(crossed.Bracket ? "\\nonArpeggiato" : "\\arpeggio");
                    break;
                // @arpeggio(up) / @arpeggio(down) (owner-approved 2026-11-13, grammar evaluation
                // 3): the arpeggio, and its arrow for this chord only.
                case MusicMarkSyntax mk when Semantics.AnnotationValues.ArpeggioArrow(mk) is not 0 and var arrow:
                    prefix.Append(ArpeggioArrowOverride(arrow, ""));
                    suffix.Append("\\arpeggio");
                    break;
                // @slur(dashed) / @tie(dotted) (owner-approved 2026-11-13, grammar evaluation 3):
                // LilyPond's own switch, for the one curve that begins at this moment — the Slur
                // and the Tie are made here and take the `\once` value, as the feathered beam's
                // grob does below. With no slur or tie beginning (LYS4075) it sets nothing drawn.
                // LILYPOND-REF: ly/property-init.ly slurDashed / slurDotted, tieDashed / tieDotted — `\override Slur.dash-definition = …`.
                case MusicMarkSyntax mk when Semantics.AnnotationValues.BowLineOf(mk, Semantics.AnnotationValues.SlurLineName) is { } slurLine:
                    if (slurLine != BowLine.Solid) prefix.Append(slurLine == BowLine.Dotted ? "\\once \\slurDotted " : "\\once \\slurDashed ");
                    break;
                case MusicMarkSyntax mk when Semantics.AnnotationValues.BowLineOf(mk, Semantics.AnnotationValues.TieLineName) is { } tieLine:
                    if (tieLine != BowLine.Solid) prefix.Append(tieLine == BowLine.Dotted ? "\\once \\tieDotted " : "\\once \\tieDashed ");
                    break;
                // @phrasingSlur(dashed) / (dotted) (owner-approved 2026-11-13): the phrasing
                // slur's START — `\(`, with the side a `.up` / `.down` after the argument forces,
                // as the bare mark's (PostEventFor) — and before the note LilyPond's switch for
                // the PhrasingSlur made at this moment. A word that is no line (LYS4074) is the
                // solid curve the page draws.
                // LILYPOND-REF: ly/property-init.ly phrasingSlurDashed / phrasingSlurDotted —
                //   `\override PhrasingSlur.dash-definition = #'((0 1 0.4 0.75))` / `… 0.1 0.75`,
                //   the Slur's two definitions.
                case MusicMarkSyntax mk when Semantics.AnnotationValues.OpensPhrasingSlurWithALine(mk):
                    if (Semantics.AnnotationValues.BowLineOf(mk, Semantics.AnnotationValues.PhrasingSlurName) is { } phrasingLine and not BowLine.Solid)
                        prefix.Append(phrasingLine == BowLine.Dotted ? "\\once \\phrasingSlurDotted " : "\\once \\phrasingSlurDashed ");
                    suffix.Append(mk.ForcedAbove switch { true => "^\\(", false => "_\\(", null => "\\(" });
                    break;
                // ⚠️ THE ONE MARK THAT TRAILS ITS NOTE. `\mark` is standalone music written
                // BEFORE the note it stands over, which is why marks default to the prefix;
                // `\nonArpeggiato` is a POST-EVENT (scm/define-music-types.scm:436-441 gives
                // its syntax as `note-\nonArpeggiato`), so written in the prefix it would be
                // an unattached post-event that LilyPond drops with a warning — a twin that
                // COMPILES but engraves different music, which is the one failure mode a twin
                // generator must not have.
                case MusicMarkSyntax mk when NonArpeggiato(mk) is { } na:
                    suffix.Append(na);
                    break;
                // …and the second one. `-2` is a post-event exactly like \nonArpeggiato, for
                // the same reason and with the same consequence if it were written first.
                case MusicMarkSyntax mk when Fingering(mk) is { } fg:
                    suffix.Append(fg);
                    break;
                // @trill(sharp) (owner's decision 2026-11-12): the ornament, and its accidental
                // as a small markup over it. LilyPond has no accidental on a Script, so the
                // twin is the idiom its own documentation uses for an inflected ornament.
                // LILYPOND-REF: scm/define-markup-commands.scm (sharp / flat / natural markups);
                //   ly/script-init.ly trill, turn, reverseturn, mordent, prall, prallprall.
                case MusicMarkSyntax mk when Semantics.AnnotationValues.OrnamentAccidental(mk) is { } orn:
                    suffix.Append(orn.Ornament switch
                    {
                        ArticulationType.Trill => "\\trill",
                        ArticulationType.Turn => "\\turn",
                        ArticulationType.InvertedTurn => "\\reverseturn",
                        ArticulationType.Mordent => "\\mordent",
                        ArticulationType.PrallTriller => "\\prallprall",
                        _ => "\\prall",
                    }).Append("^\\markup { \\teeny \\").Append(orn.Accidental).Append(" }");
                    break;
                // A FEATHERED BEAM is a property of the Beam grob, not a post-event, so it is
                // written before the note that opens the beam — the grob is created at that
                // moment and takes the `\once` value. The same shape as the stem-direction
                // override four cases down, and the same reason it is `\once`: it belongs to
                // THIS beam and must not leak into the next one.
                // LILYPOND-REF: beam.cc:1200-1201 calc_stem_positions — the Beam grob reads
                //   grow-direction off itself, which is why overriding it at the beam's first
                //   moment is what reaches it;
                // LILYPOND-REF: beam.cc:1134-1145 calc_stem_y — the fan the property produces,
                //   ported to the page in SharedRenderer.Beams.
                // ⚠️ `\featherDurations` is DELIBERATELY NOT written: it scales the printed
                // durations, which Lily# does not do — `@feather` fans the drawing and leaves
                // the rhythm alone, so writing it would make the twin play music the page
                // does not.
                // A NOTEHEAD STYLE is a property of the NoteHead grob, set before the note like
                // the feathered beam below — `\once`, so it reaches every head of a chord at
                // this moment and nothing after. The page's glyphs are LilyPond's own
                // (MusicGlyphs.Notehead: noteheads.s2cross, s2diamond, …). Until
                // 2026-10-02 every @notehead was "dropped (out of scope)".
                // LILYPOND-REF: lily/note-head.cc internal_print — glyph "noteheads.s" +
                //   min(duration-log, 2) + the style symbol.
                case MusicMarkSyntax nh when Semantics.AnnotationValues.Notehead(nh) is { } headStyle:
                    prefix.Append("\\once \\override NoteHead.style = #'")
                          .Append(headStyle == "x" ? "cross" : headStyle)
                          .Append(' ');
                    break;
                case MusicMarkSyntax fm when Semantics.AnnotationValues.Feather(fm) is not 0 and var dir:
                    prefix.Append("\\once \\override Beam.grow-direction = #")
                          .Append(dir > 0 ? "RIGHT" : "LEFT")
                          .Append(' ');
                    break;
                // '@!phrasingSlur' is a POST-event (`\)`), not a mark written before the note:
                // before it, it would end the phrasing slur on the PREVIOUS note.
                case MusicMarkSyntax { IsSpanEnd: true } pe
                    when Semantics.AnnotationValues.IsPhrasingSlurName(pe.Name):
                    suffix.Append("\\)");
                    break;
                // '@!trillSpan' — `\stopTrillSpan`, the TrillSpanEvent STOP, at the END of its
                // note: on an empty chord after it, `<>`, which takes no time — the moment
                // LilyPond's own spelling, the stop on the next note, names.
                case MusicMarkSyntax { IsSpanEnd: true, Name: Svg.Model.MusicMarkItem.TrillSpanName }:
                    Trail("<>\\stopTrillSpan");
                    break;
                // '@!cresc' / '@!decresc' / '@!dim' — `\!`, a POST-event too: written before the
                // note it would end the hairpin on the previous one.
                case MusicMarkSyntax { IsSpanEnd: true } he
                    when Svg.Model.MusicMarkItem.ParseSpanEndName(he.Name) == Svg.Model.MusicMarkType.HairpinStop:
                    // LILYSHARP-OWN: written after its own hairpin's start on one note, it spans that
                    // note's length. LilyPond reads `\<\!` as a stop then a start, so the stop goes
                    // where the note ends, and the wedge stops at the next column's left edge
                    // (lily/hairpin.cc:243-281, endpoint_alignments).
                    if (arts.TakeWhile(x => !ReferenceEquals(x, a)).OfType<DynamicSyntax>()
                            .Any(d => d.DynamicToken.Text is "cresc" or "decresc" or "dim"))
                    {
                        prefix.Append("\\once \\override Hairpin.endpoint-alignments = #'(-1 . -1) ");
                        Trail("<>\\!");
                    }
                    else
                        suffix.Append("\\!");
                    break;
                // A pedal is a SPAN EVENT on its note — a post-event, so it trails the note
                // as \sustainOn does. Until 2026-09-23 every pedal was "dropped (out of
                // scope)" and the twin of a piano book had no pedal line at all.
                case MusicMarkSyntax mk when PedalPostEvent(mk) is { } pedal:
                    suffix.Append(pedal);
                    break;
                // Free expressive text (`@text("dolce")`) is a TEXT SCRIPT on its note — a
                // post-event, so it trails the note, the written side as the event's direction
                // and the neutral `-` otherwise (TextScript's own default is DOWN, the page's
                // too). Until 2026-09-23 every one was "dropped (out of scope)"; see FreeText
                // for why it is not written as a dynamic.
                case MusicMarkSyntax mk when FreeText(mk) is { } freeText:
                    suffix.Append(freeText);
                    break;
                case MusicMarkSyntax mk when FretDiagram(mk) is { } fretDiagram:
                    suffix.Append(fretDiagram);
                    break;
                // A right-hand finger (`@pluck(p)`) is LilyPond's \rightHandFinger, an event
                // function that makes a post-event, so it trails the note; the side is the
                // staff's strokeFingerOrientations (StrokeFingerSet), not a sign on the event.
                case MusicMarkSyntax mk when StrokeFinger(mk) is { } strokeFinger:
                    suffix.Append(strokeFinger);
                    break;
                // The text spanner: the word it prints is a property of the grob, written
                // BEFORE the note that opens it, and the span events trail their notes.
                case MusicMarkSyntax mk when TextSpanEvents(mk) is { } ts:
                    if (ts.Prefix is { } tsPrefix) prefix.Append(tsPrefix).Append(' ');
                    suffix.Append(ts.Suffix);
                    break;
                // An ottava is standalone music BEFORE the note it starts (or stops) on — the
                // argument forms (`@ottava(bassa)`) and the terminator (`@!ottava`) here, the
                // bare word (`@ottava`) three cases down. Until 2026-09-23 all of them were
                // "dropped (out of scope)" and the twin drew every 8va at written pitch.
                case MusicMarkSyntax mk when OttavaCommand(mk.MarkName, mk.IsSpanEnd) is { } ott:
                    // The end (`@!ottava`) includes its note: `\ottava #0` after it.
                    if (mk.IsSpanEnd)
                        Trail(ott);
                    else
                        prefix.Append(ott).Append(' ');
                    break;
                // An @chord that chooses a diagram: the diagram is the note's markup, and the
                // name goes wherever EmitMark sends an @chord (the part's ChordNames stream).
                case MusicMarkSyntax mk when ChordDiagramMarkup(mk) is { } chordDiagram:
                    suffix.Append(chordDiagram);
                    string cm = EmitMark(mk);
                    if (cm.Length > 0) prefix.Append(cm).Append(' ');
                    break;
                // A guitar bend, `@bend(full)`, and its `@release` are NOT WRITTEN, and the report
                // says why in the reader's words (2026-11-13, grammar evaluation 3; until then
                // "@bend.full dropped (out of scope)" and "articulation @release not mapped").
                // LilyPond 2.26 has a bend spanner — `c'4\^ d'4`, with \bendHold and
                // \bendStartLevel beside it — but it runs FROM one written note TO another and
                // reads its amount off their pitches; Lily#'s bend is ONE note and an amount,
                // let back on the same note or the next. A twin of it would have to invent the
                // note bent to (and, for a release within the note, split the note in two),
                // which is music the source does not write. So the twin's note is plain.
                // LILYPOND-REF: ly/music-functions-init.ly bendHold, bendStartLevel;
                //   scm/define-music-types.scm BendSpanEvent (`\^`), a span event between notes.
                case MusicMarkSyntax bm when Semantics.AnnotationValues.Bend(bm) is not null:
                    // On a rest the bend is refused (LYS4079) and drawn nowhere, so there is
                    // nothing the twin drops: the error is the one thing said of it, as of a
                    // fall on a rest (EmitAttachment's GestureHosts arm). Until 2026-11-14 (session
                    // 1232) `r4@bend(full)` was reported "dropped" beside its error.
                    if (Semantics.GestureHosts.IsOnARest(bm))
                        break;
                    _warnings.Add($"@bend({string.Join(" ", bm.Arguments.Select(x => x.Text))}) dropped: LilyPond's bend spanner "
                        + "(\\^) runs from one written note to another, and @bend bends one note by an amount - the twin's note is plain");
                    break;
                // A natural harmonic's fret, `@harmonic(12)`: LilyPond's \harmonicByFret is a
                // function round the note, written by the note's own emitter (EmitNote's
                // NaturalHarmonic) — nothing here.
                case MusicMarkSyntax hm when Semantics.AnnotationValues.HarmonicFret(hm) is not null
                                             && hm.Parent is NoteSyntax harmonicNote
                                             && Music.Harmonics.FretOn(harmonicNote) > 0:
                    break;
                case MusicMarkSyntax mk:
                    string m = EmitMark(mk);
                    if (m.Length > 0) prefix.Append(m).Append(' ');
                    break;
                // The same spanner opened by a WORD (`@rit`, `@accel`, `@rall`, a bare
                // `@textSpan`), which the parser hands over as an articulation.
                // A fretted instrument's vibrato (2026-11-13): the wavy line over its one note —
                // a trill spanner with no "tr", stopped where the note ends (as '@!trillSpan' is).
                // LILYSHARP-OWN: LilyPond has no vibrato mark; this is how its users draw one.
                // LILYPOND-REF: scm/define-grobs.scm TrillSpanner — bound-details.left.text is the
                //   "tr" (\musicglyph "scripts.trill").
                case ArticulationSyntax { Type: ArticulationType.None } vib
                    when vib.NameToken.Text == "vibrato" && Semantics.FrettedParts.Holds(vib):
                    prefix.Append("\\once \\override TrillSpanner.bound-details.left.text = ##f ");
                    suffix.Append("\\startTrillSpan");
                    Trail("<>\\stopTrillSpan");
                    break;
                // A playing-technique word (@pizz → "pizz.": Semantics.PlayingTechniques) — the text the page prints,
                // above unless written .down, as @text("pizz.").up is written out.
                case ArticulationSyntax tech when Semantics.PlayingTechniques.Printed(tech.Name) is { } techText:
                    suffix.Append(tech.ForcedAbove == false ? "_" : "^").Append("\\markup { \\italic \"").Append(Escape(techText)).Append("\" }");
                    break;
                case ArticulationSyntax art when TextSpanEvents(art.NameToken.Text) is { } tsw:
                    if (tsw.Prefix is { } tswPrefix) prefix.Append(tswPrefix).Append(' ');
                    suffix.Append(tsw.Suffix);
                    break;
                case ArticulationSyntax art when OttavaCommand(art.NameToken.Text, spanEnd: false) is { } ottw:
                    prefix.Append(ottw).Append(' ');
                    break;
                // `@breath` / `@caesura`: NOT post-events. LilyPond's \breathe and \caesura
                // are music functions standing in the stream after the note (the syntax
                // scm/define-music-types.scm gives is `note \breathe`), so they trail
                // everything attached to the note — the suffix AND the post-events the parser
                // hands over as the note's siblings (`~`, `(`, `[`), which is why they are
                // held back for EmitMusicStream (_trailingMusic) rather than appended here.
                // LILYPOND-REF: ly/music-functions-init.ly:421-424 breathe = define-music-function
                //   → make-music 'BreathingEvent; :432-435 caesura, the same define-music-function
                //   shape → make-music 'CaesuraEvent.
                // LILYPOND-REF: scm/define-music-types.scm BreathingEvent (lines 145-150) — types
                //   (event breathing-event), no post-event: it cannot be written `c4-\breathe`.
                case ArticulationSyntax art when BreathingSign(art) is { } sign:
                    if (_trailingMusic.Length > 0) _trailingMusic.Append(' ');
                    _trailingMusic.Append(sign);
                    break;
                // `@courtesy` / `@editorial` are spelt ON THE PITCH (`cis?4`, `cis!4`) — see
                // AccidentalMarks, read by the note and chord-member emitters — so nothing is
                // written here for the courtesy, and the editorial's suggestion switch is set
                // before the note. `\once` is one timestep, which is the note's.
                // LILYPOND-REF: lily/accidental-engraver.cc:262-267 create_accidental — with
                //   suggestAccidentals true the accidental is make_suggested_accidental, an
                //   AccidentalSuggestion above the head instead of an Accidental at its left.
                case ArticulationSyntax art when AccidentalMark(art) is { } acc:
                    if (acc == '!') prefix.Append("\\once \\set suggestAccidentals = ##t ");
                    break;
                // A portato over a stem tremolo's strokes (`<fis b dis' fis'>2.:8@portato`, owner's
                // decision 2026-11-20, Calamo request 33): LilyPond has no such script, so the
                // twin draws the page's — one dot a stroke and the arc — as a markup over the note
                // (under it with '.down'), the geometry ArticulationEngraver's.
                case ArticulationSyntax { Type: ArticulationType.Portato } pa when PortatoStrokesMarkup(pa) is { } strokesMarkup:
                    suffix.Append(strokesMarkup);
                    break;
                case ArticulationSyntax art when IsDeadNote(art):
                    prefix.Append("\\deadNote ");
                    break;
                // `@release`: dropped with the bend it lets back (the @bend case above says why).
                case ArticulationSyntax { Type: ArticulationType.None } rel
                    when rel.NameToken.Text == Semantics.BendReleases.Name:
                    _warnings.Add("@release dropped with the @bend it lets back: LilyPond's bend spanner (\\^) runs "
                        + "between two written notes - the twin's note is plain");
                    break;
                // `@parenthesize` is LilyPond's own \parenthesize, a music function on the event
                // (a chord's: every head, as the page draws it).
                // LILYPOND-REF: ly/music-functions-init.ly:1575-1586 parenthesis-id — parenthesize, a define-music-function on the event.
                case ArticulationSyntax art when IsParenthesize(art):
                    prefix.Append("\\parenthesize ");
                    break;
                // `a4@rest` is LilyPond's own `a4\rest` — a post-event, so it goes in the
                // suffix right where the reader expects it. Without this the twin wrote
                // the NOTE, which is not the same music: LilyPond would engrave a head
                // where the book prints a rest.
                // LILYPOND-REF: ly/music-functions-init.ly — \rest as a post-event.
                case ArticulationSyntax art when IsPitchedRest(art):
                    suffix.Append("\\rest");
                    break;
                // One note's @shiftOff, as @stemUp is one note's: LilyPond's own \shiftOff is a
                // context setting, and \once is the annotation's scope.
                // LILYPOND-REF: ly/property-init.ly shiftOff — NoteColumn.horizontal-shift 0.
                case ArticulationSyntax art when art.NameToken.Text.Equals("shiftOff", StringComparison.Ordinal):
                    prefix.Append("\\once \\shiftOff ");
                    break;
                case ArticulationSyntax art when StemDirectionOverride(art) is { } up:
                    prefix.Append(up ? "\\once \\override Stem.direction = #UP "
                                     : "\\once \\override Stem.direction = #DOWN ");
                    break;
                default:
                    suffix.Append(EmitAttachment(a));
                    break;
            }
        }
        return (prefix.ToString(), suffix.ToString());
    }

    private static bool IsDeadNote(ArticulationSyntax a)
        => a.NameToken.Text.Equals("dead", StringComparison.Ordinal);

    private static bool IsParenthesize(ArticulationSyntax a)
        => a.NameToken.Text.Equals("parenthesize", StringComparison.Ordinal);

    /// <summary>
    /// An ottava annotation as LilyPond's <c>\ottava #n</c>, or null for any other name:
    /// <c>@ottava</c> → <c>#1</c>, <c>@ottava(bassa)</c> → <c>#-1</c>, <c>@quindicesima</c>
    /// → <c>#2</c>, its bassa → <c>#-2</c>, and any terminator of the family
    /// (<c>@!ottava</c>, <c>@!quindicesima</c>) → <c>#0</c>. The names are read by the same
    /// table the page reads (<see cref="Svg.Model.MusicMarkItem.ParseMarkName"/>).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/music-functions-init.ly:1342-1349 ottava = define-music-function
    ///   (octave) → make-music 'OttavaEvent 'ottava-number octave — positive n is n octaves
    ///   up, negative down, 0 no octavation; standalone music, written BEFORE the note.
    /// LILYPOND-REF: lily/ottava-engraver.cc:81-88 listen_ottava — middleCOffset = −7 × n,
    ///   the display transposition Lily# applies in OttavaTransposer; :123-136 process_music
    ///   — ANY ottava event finishes the open bracket, and a non-zero one starts the next,
    ///   which is the pairing OttavaBracketEngraver.PairOttavaBrackets ports.
    /// ⚠️ WHERE THE BRACKET ENDS is one column apart: Lily#'s bracket runs to the END OF THE
    /// MEASURE before the terminator's (OttavaBracketEngraver.BracketFrom, whole measures);
    /// LilyPond's ends at the last note column before <c>\ottava #0</c>. Same notes under
    /// the bracket in both; the twin's hook sits at that note where the page's sits at the
    /// bar line.
    /// </remarks>
    private static string? OttavaCommand(string name, bool spanEnd)
        => Svg.Model.MusicMarkItem.ParseMarkName(name) switch
        {
            Svg.Model.MusicMarkType.OttavaUp => spanEnd ? "\\ottava #0" : "\\ottava #1",
            Svg.Model.MusicMarkType.OttavaDown => spanEnd ? "\\ottava #0" : "\\ottava #-1",
            Svg.Model.MusicMarkType.QuindicesUp => spanEnd ? "\\ottava #0" : "\\ottava #2",
            Svg.Model.MusicMarkType.QuindicesDown => spanEnd ? "\\ottava #0" : "\\ottava #-2",
            _ => null,
        };

    /// <summary><c>@breath</c> → <c>\breathe</c>, <c>@caesura</c> → <c>\caesura</c>, else
    /// null. Standalone music after the note; see the SplitAttachments case.</summary>
    private static string? BreathingSign(ArticulationSyntax a)
        => a.Type switch
        {
            ArticulationType.Breath => "\\breathe",
            ArticulationType.Caesura => "\\caesura",
            _ => null,
        };

    /// <summary>
    /// The character LilyPond writes after the pitch for <c>@courtesy</c> (<c>?</c>) or
    /// <c>@editorial</c> (<c>!</c>), or null for any other articulation.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/parser.yy:3718 pitch_or_music — `pitch exclamations questions …`;
    ///   :3767-3770 set_property — `?` sets cautionary AND force-accidental, `!` only the latter.
    /// LILYPOND-REF: lily/accidental-engraver.cc:233-236 process_acknowledged — a forced
    ///   accidental is printed when the rules would not print one, which is Lily#'s own rule
    ///   for both annotations (MeasureCollector.ItemFactory: ForcedAccidentalName, the note's
    ///   own sign, when nothing would print);
    ///   :293-296 make_standard_accidental — cautionary makes an AccidentalCautionary, the
    ///   parenthesized one the page draws for @courtesy.
    /// The `!` alone prints nothing new: with suggestAccidentals set before the note (the
    /// SplitAttachments case) the forced accidental is the SUGGESTION above the head.
    /// </remarks>
    private static char? AccidentalMark(ArticulationSyntax a)
        => a.Type == ArticulationType.None
            ? a.NameToken.Text switch
            {
                "courtesy" => '?',
                "editorial" => '!',
                _ => null,
            }
            : null;

    /// <summary>Every accidental mark among <paramref name="arts"/>, in LilyPond's order
    /// (<c>!</c> before <c>?</c>), as the string that follows the pitch.</summary>
    private static string AccidentalMarks(IEnumerable<SyntaxNode> arts)
    {
        bool forced = false, cautionary = false;
        foreach (var a in arts)
            if (a is ArticulationSyntax art && AccidentalMark(art) is { } c)
            {
                if (c == '!') forced = true; else cautionary = true;
            }
        return (forced ? "!" : "") + (cautionary ? "?" : "");
    }

    // One house for the spelling (Semantics.PitchedRest), because there are four readers of
    // it and two of them did not have one: MusicXML exported a sounding note and MIDI played
    // it. This was the only output that got it right.
    // ⚠️ Moving here TIGHTENS this reader — it used to match any articulation spelled "rest"
    // and now requires ArticulationType.None, which is what the collector has always
    // required. That is a move toward agreement rather than a change of behaviour, and it is
    // measured: the twin of all 566 tracked books is byte-identical across it.
    private static bool IsPitchedRest(ArticulationSyntax a) => Semantics.PitchedRest.IsMarker(a);

    /// <summary>
    /// <c>@stemUp</c> / <c>@stemDown</c> as a nullable direction, or null for anything else.
    /// </summary>
    /// <remarks>
    /// Written as <c>\once \override Stem.direction</c> rather than <c>\stemUp</c>, because
    /// Lily#'s annotation belongs to ONE note while LilyPond's command is a context setting
    /// that runs until <c>\stemNeutral</c>. <c>\once</c> is the same scope — one timestep —
    /// and needs no closing command, so a run of annotated and un-annotated notes comes out
    /// note for note.
    /// <para>
    /// LILYPOND-REF: ly/property-init.ly <c>stemUp</c> — <c>\override Stem.direction = #UP</c>;
    /// lily/beam.cc:898-903 Beam::get_default_dir is what then reads it, which is why the
    /// twin needs it at all: without this the beamed books of
    /// audit/lp-geometry/probes/tie-direction.ly would engrave a DOWN beam in LilyPond and
    /// an UP one in Lily#.
    /// </para>
    /// </remarks>
    private static bool? StemDirectionOverride(ArticulationSyntax a)
        => a.NameToken.Text switch
        {
            "stemUp" => true,
            "stemDown" => false,
            _ => null,
        };

    /// <summary><c>@mark("Intro")</c> → LilyPond's boxed rehearsal mark.</summary>
    /// <remarks>
    /// <para>
    /// The label is read from the annotation's argument by
    /// <see cref="Semantics.AnnotationValues.Rehearsal"/>, not sliced out of the dotted
    /// name here — this was the FOURTH copy of that slice, and it stripped its quotes
    /// with <c>Trim('"')</c> where the collector strips one balanced pair
    /// (docs/VALUE_SITE_AUDIT.md §9.5.3 ⑵).
    /// </para>
    /// <para>
    /// ⚠️ <b>A behaviour change, declared</b> — the same shape as <c>@finger("3")</c>
    /// and <c>@diagram(zzz)</c> before it: the twin wrote the label UNQUOTED, and
    /// <c>\box</c> takes ONE markup argument, so a label with a space said different
    /// music than Lily# draws. Measured on LilyPond 2.26.0: <c>\box a b</c> boxes only
    /// <c>a</c> and prints <c>b</c> outside the box (box width 1.9331), while
    /// <c>\box "a b"</c> boxes the whole label (4.0159) — which is what Lily# draws.
    /// Quoting is a no-op for every label a book writes: <c>\box A</c> and
    /// <c>\box "A"</c> render byte-identical SVG, as do <c>\box D.S.</c> and
    /// <c>\box "D.S."</c> (both measured on 2.26.0), and the two <c>@mark(</c> sites in
    /// the corpus and fixtures are <c>@mark("A")</c> and <c>@mark("B")</c>.
    /// </para>
    /// LILYPOND-REF: ly/music-functions-init.ly:1159-1171 mark = define-music-function (label)
    ///   — the label of <c>\mark</c>, which becomes a RehearsalMarkEvent (or an
    ///   AdHocMarkEvent when it is a markup rather than a number).
    /// LILYPOND-REF: scm/define-markup-commands.scm:1049-1053 — define-markup-command
    ///   (box layout props arg) declares <c>(markup?)</c>: ONE markup, which is why an
    ///   unquoted two-word label boxes only its first word.
    /// </remarks>
    private string EmitMark(MusicMarkSyntax mk)
    {
        if (Semantics.AnnotationValues.Rehearsal(mk, out _) is { } label)
            return $"\\mark \\markup {{ \\box \"{Escape(label)}\" }}";
        string name = mk.MarkName;
        if (NonArpeggiato(mk) is { } na)
            return na;
        if (Fingering(mk) is { } fg)
            return fg;
        // An inline @chord rides its part's ChordNames stream (EmitInlineChordTracks), not
        // the music: the note is written bare here, the symbol stands in that context.
        // ⚠️ A phrase's music is written outside any part (_currentPartName is null), so its
        // marks are matched by their own position in that stream: until 2026-10-02 every
        // @chord in a phrase was reported "dropped" while the twin printed it.
        if (mk.Name == "chord" && ((_currentPartName != null && _inlineChordVars.ContainsKey(_currentPartName))
                                   || _shared.InlineChordMarks.Contains(mk.SourceStart)))
            return "";
        // …and so does @figuredBass, in its part's FiguredBass stream (EmitFiguredBassTracks).
        if (mk.Name == "figuredBass" && _shared.FigureMarks.Contains(mk.SourceStart))
            return "";
        // '@!phrasingSlur' — LilyPond's `\)`, the PhrasingSlurEvent STOP.
        if (mk.IsSpanEnd && Semantics.AnnotationValues.IsPhrasingSlurName(mk.Name))
            return "\\)";
        // The end of a run of marks or of a head style ('@!staccato', '@!notehead'): nothing is
        // lost — the run's mark is written on each of its notes (ArticulationRuns.WithCovering).
        // Until 2026-11-15 every such end was reported "dropped (out of scope)".
        if (mk.IsSpanEnd && Semantics.ArticulationRuns.IsRunEndName(mk.Name))
            return "";
        // Spelt as WRITTEN: MarkName steps over the '!' of a terminator, so a bare
        // "@rit dropped" for a '@!rit' would name a mark the reader did not write.
        _warnings.Add($"@{(mk.IsSpanEnd ? "!" : "")}{name} dropped (out of scope)");
        return "";
    }

    /// <summary>
    /// <c>@arpeggio(bracket)</c> as LilyPond's post-event for it, or null for any other mark.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS IS NOT <c>\arpeggioBracket</c>, and that is the whole reason it can be written
    /// at all. <c>\arpeggioBracket</c> (ly/property-init.ly:99-108) is a pair of OVERRIDES that
    /// change what an ordinary <c>\arpeggio</c> draws, so a twin would need a
    /// <c>\once \override</c> pair in the PREFIX and an <c>\arpeggio</c> in the SUFFIX — and
    /// every other mark here contributes to one side only, which is why this annotation was
    /// dropped as unwritable until 2026-08-03.
    /// <para>
    /// LilyPond's spelling for the THING rather than for the appearance needs no prefix at all:
    /// LILYPOND-REF: ly/property-init.ly:69 — <c>nonArpeggiato = #(make-music
    ///   'NonArpeggiatoEvent)</c>, whose syntax (scm/define-music-types.scm:436-441) is
    ///   <c>note-\nonArpeggiato</c>, a post-event like <c>\arpeggio</c> itself.
    /// LILYPOND-REF: lily/arpeggio-engraver.cc:91-98 <c>listen_non_arpeggiato</c> — that event
    ///   sets <c>Arpeggio_type::NON_ARPEGGIATED</c>, and
    /// LILYPOND-REF: lily/arpeggio-engraver.cc:132-148 <c>process_music</c> — which then makes
    ///   a <b>ChordBracket</b> item, the grob <c>ArpeggioItem.Bracket</c> means.
    ///   <c>\arpeggioBracket</c> instead keeps an <b>Arpeggio</b> grob and re-dresses it.
    /// </para>
    /// <para>
    /// LilyPond's own docstring (ly/property-init.ly:103-104) prefers this one for exactly this
    /// case: "For a bracket designating a non-arpeggiated chord, it is better to use
    /// <c>\nonArpeggiato</c> than to use <c>\arpeggio</c> and alter the appearance."
    /// </para>
    /// </remarks>
    private string? PortatoStrokesMarkup(ArticulationSyntax portato)
    {
        if (portato.Parent is not { } host || host is PitchSyntax)
            return null;
        var tremolo = Music.TremoloStrokes.TremoloOf(host);
        if (tremolo is null)
            return null;
        var duration = host switch
        {
            NoteSyntax n => n.Duration, ChordSyntax c => c.Duration, ChordRepetitionSyntax q => q.Duration,
            BareDurationSyntax b => b.Duration, DrumNoteSyntax d => d.Duration, _ => null,
        };
        if (duration is null)
        {
            _warnings.Add("@portato over a stem tremolo with no written value: the twin draws LilyPond's portato, not the dots a stroke");
            return null;
        }
        int strokes = Music.TremoloStrokes.Of(tremolo, duration.ToFraction());
        if (strokes < 2)
            return null;
        bool above = portato.ForcedAbove != false;
        static string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var dot = Svg.Layout.MusicFont.Current.FullSize.Box(Svg.MusicGlyph.AugmentationDot);
        double dotCx = (dot.Left + dot.Right) / 2.0;
        double pitch = Svg.Layout.ArticulationEngraver.StrokeDotPitch;
        double dir = above ? 1 : -1;
        double x0 = dotCx - Svg.Layout.ArticulationEngraver.StrokeArcOverhang;
        double x1 = dotCx + (strokes - 1) * pitch + Svg.Layout.ArticulationEngraver.StrokeArcOverhang;
        double y0 = dir * (Svg.Layout.ArticulationEngraver.StrokeDotRadius + Svg.Layout.ArticulationEngraver.StrokeArcGap);
        double cy = y0 + dir * (Svg.Layout.ArticulationEngraver.StrokeArcRise + Svg.Layout.ArticulationEngraver.StrokeArcThickness / 1.5);
        double quarter = (x1 - x0) / 4.0;
        var sb = new StringBuilder(above ? "^" : "_").Append("\\markup \\center-align \\overlay { ");
        for (int i = 0; i < strokes; i++)
            sb.Append("\\translate #'(").Append(N(i * pitch)).Append(" . 0) \\musicglyph \"dots.dot\" ");
        sb.Append("\\path #").Append(N(Svg.Layout.ArticulationEngraver.StrokeArcThickness)).Append(" #'((moveto ")
          .Append(N(x0)).Append(' ').Append(N(y0)).Append(") (curveto ")
          .Append(N(x0 + quarter)).Append(' ').Append(N(cy)).Append(' ')
          .Append(N(x1 - quarter)).Append(' ').Append(N(cy)).Append(' ')
          .Append(N(x1)).Append(' ').Append(N(y0)).Append(")) }");
        return sb.ToString();
    }

    private static string? NonArpeggiato(MusicMarkSyntax mk)
        => Semantics.AnnotationValues.IsArpeggioBracket(mk) ? "\\nonArpeggiato" : null;

    /// <summary>
    /// <c>@finger(2)</c> as LilyPond's fingering post-event <c>-2</c>, or null for any other
    /// mark.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/parser.yy:3461-3467 fingering — an UNSIGNED after a direction sign becomes a FingeringEvent carrying `digit`
    /// <para>
    /// ⚠️ THE GRAMMAR, NOT THE ENGRAVER, and the first version of this citation got it
    /// wrong: it named <c>fingering-engraver.cc</c>, which is what CONSUMES a FingeringEvent.
    /// What this line asserts is how LilyPond SPELLS one, so the address has to be where the
    /// spelling is defined. An exporter's citations point at LilyPond's syntax; an
    /// engraver's point at its arithmetic.
    /// </para>
    /// <para>
    /// ⚠️ WHY THIS EXISTS AT ALL, AND IT IS THE FAILURE MODE THE CLASS REMARK NAMES: until
    /// 2026-08-05 (session 96) this fell through to <c>EmitMark</c>'s "out of scope" branch,
    /// so a fixture carrying a fingering exported as a bare note and the twin had NO
    /// Fingering grob — a twin that COMPILES and is DIFFERENT MUSIC. It was caught while
    /// building audit/lp-geometry/probes/notehead-ink-frame.ly, whose FNG book needed the
    /// `-2` inserted by hand; the warning is what caught it, which is why every drop here
    /// raises one.
    /// </para>
    /// ⚠️ A POST-EVENT, so it belongs in the SUFFIX beside <c>\nonArpeggiato</c> — see the
    /// remark in <see cref="SplitAttachments"/> for what putting one in the prefix costs.
    /// ⚠️ The DIRECTION is deliberately left to LilyPond (`-2`, not `^2`/`_2`): Lily#'s own
    /// engraver takes the default orientation too (fingeringOrientations '(up down), so a
    /// lone fingering goes up regardless of stem), and forcing a side here would make the
    /// twin state something the fixture did not.
    /// </remarks>
    private static string? Fingering(MusicMarkSyntax mk)
        // The SAME set the collector reads, so anything Lily# engraves reaches the twin:
        // any non-negative integer.
        // ⚠️ THIS GATE SAID 1-5 FOR ONE COMMIT, and that was a narrowing with nothing behind
        // it — it would have dropped @finger(6) from the twin while Lily# drew it, which is
        // the very defect this method exists to close, just over a smaller range. MEASURED
        // rather than argued (scratch probe on 2.26.0, dumping the Fingering grob's `text`):
        // LilyPond engraves `-0`, `-5`, `-6` AND `-12` as fingerings reading 0/5/6/12, so
        // its grammar's UNSIGNED really does take them all and there is nothing to protect
        // against here.
        // ⚠️ "The SAME set" was an ASPIRATION until 2026-08-15: this read used to slice the
        // dotted MarkName and Trim('"') it, so it alone accepted `@finger("3")` and emitted
        // a `-3` for a fingering Lily# does not draw. Both now read the argument through
        // Semantics.AnnotationValues.Finger, which is where that set lives.
        => Semantics.AnnotationValues.Finger(mk) is { } finger
            ? "-" + finger.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;

    /// <summary>
    /// A pedal annotation as LilyPond's span event, or null for any other mark:
    /// <c>@sustain</c> / <c>@!sustain</c> → <c>\sustainOn</c> / <c>\sustainOff</c>, the
    /// sostenuto pair likewise, <c>@unaCorda</c> → <c>\unaCorda</c> and its release —
    /// <c>@!unaCorda</c> or the word <c>@treCorde</c> — <c>\treCorde</c>. The names are
    /// read by the same table the page reads (<see cref="Svg.Model.MusicMarkItem.ParseMarkName"/>),
    /// so a spelling the page accepts is one the twin writes.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/spanners-init.ly:94-101 make-span-event 'SustainEvent / 'UnaCordaEvent /
    ///   'SostenutoEvent START|STOP — sustainOn / sustainOff, unaCorda / treCorde,
    ///   sostenutoOn / sostenutoOff, each a post-event on the note.
    /// </remarks>
    // The pedal STARTS written while that pedal is already down (RePedalStarts), by source
    // offset: each is written as a release and a start.
    private HashSet<int> _rePedals = new();

    /// <summary>
    /// Every pedal start (<c>@sustain</c>, <c>@sostenuto</c>, <c>@unaCorda</c>) written while
    /// the same pedal is still down in the same music — the re-pedals the page engraves as
    /// pedal changes — by source offset. One walk in source order per music body (a part
    /// block, else its section or phrase), before any of it is written: the writers ask per
    /// node and some ask more than once, so the answer cannot be a running state.
    /// </summary>
    private static HashSet<int> RePedalStarts(SyntaxNode root)
    {
        var rePedals = new HashSet<int>();
        var down = new Dictionary<SyntaxNode, HashSet<string>>();
        foreach (var node in root.DescendantNodes())
        {
            string? start = null, release = null;
            if (node is ArticulationSyntax art)
            {
                switch (art.NameToken.Text)
                {
                    case "sustain": start = "sustain"; break;
                    case "sostenuto": start = "sostenuto"; break;
                    case "unaCorda": start = "unacorda"; break;
                    case "treCorde": release = "unacorda"; break;
                }
            }
            else if (node is MusicMarkSyntax mark)
            {
                string? pedal = Svg.Model.MusicMarkItem.ParseMarkName(mark.Name) switch
                {
                    Svg.Model.MusicMarkType.SustainOn => "sustain",
                    Svg.Model.MusicMarkType.SostenutoOn => "sostenuto",
                    Svg.Model.MusicMarkType.UnaCordaOn => "unacorda",
                    Svg.Model.MusicMarkType.UnaCordaOff => "unacorda",
                    _ => null,
                };
                if (pedal != null && (mark.IsSpanEnd
                        || Svg.Model.MusicMarkItem.ParseMarkName(mark.Name) == Svg.Model.MusicMarkType.UnaCordaOff))
                    release = pedal;
                else
                    start = pedal;
            }
            if (start == null && release == null)
                continue;
            SyntaxNode body = node;
            for (var p = node.Parent; p != null; p = p.Parent)
                if (p is PartBlockSyntax or SectionDeclarationSyntax or PhraseDeclarationSyntax)
                {
                    body = p;
                    break;
                }
            if (!down.TryGetValue(body, out var pedals))
                down[body] = pedals = new HashSet<string>(StringComparer.Ordinal);
            if (release != null)
                pedals.Remove(release);
            else if (!pedals.Add(start!))
                rePedals.Add(node.SourceStart);
        }
        return rePedals;
    }

    private static string? PedalPostEvent(MusicMarkSyntax mk)
    {
        var type = Svg.Model.MusicMarkItem.ParseMarkName(mk.Name);
        bool end = mk.IsSpanEnd;
        return type switch
        {
            Svg.Model.MusicMarkType.SustainOn => end ? "\\sustainOff" : "\\sustainOn",
            Svg.Model.MusicMarkType.SostenutoOn => end ? "\\sostenutoOff" : "\\sostenutoOn",
            Svg.Model.MusicMarkType.UnaCordaOn => end ? "\\treCorde" : "\\unaCorda",
            Svg.Model.MusicMarkType.UnaCordaOff => "\\treCorde",
            _ => null,
        };
    }

    /// <summary>
    /// <c>@text("dolce")</c> as LilyPond's text script on the note —
    /// <c>-\markup { \italic "dolce" }</c>, <c>^</c> for <c>.up</c>, <c>_</c> for
    /// <c>.down</c> — or null for any other mark, and for a <c>@text</c> that wrote no
    /// quoted string (the page draws nothing for those either, and they keep their warning).
    /// The string is the one the page reads (<see cref="Semantics.AnnotationValues.Text"/>).
    /// </summary>
    /// <remarks>
    /// ⚠️ A TEXT SCRIPT, NOT A DYNAMIC. The page hangs this on the DynamicText line but it is
    /// not a dynamic level: a hairpin runs THROUGH it to the real closing dynamic
    /// (HairpinEngraver skips <see cref="Svg.Model.DynamicItem.IsExpressiveText"/>). LilyPond's
    /// dynamic spelling for a word — <c>#(make-dynamic-script (markup …))</c>, an
    /// AbsoluteDynamicEvent — would END the hairpin on the word: a twin that compiles and is
    /// different music. The TextScriptEvent is what Dynamic_engraver does not listen to, so
    /// the hairpin reaches the same dynamic in both engines (measured on 2.26.0: the
    /// fixture's m2 hairpin runs from 1 to the 7/4 column, the <c>\f</c>, past "poco" at 5/4).
    /// The braces make the markup's end unambiguous whatever post-event follows.
    /// <para>
    /// Self-acknowledged difference that remains: LilyPond places a TextScript by
    /// side-position against the staff (padding 0.3, staff-padding 0.5, outside-staff-priority
    /// 450) where the page rides the dynamic line's placement; both print plain italic.
    /// </para>
    /// LILYPOND-REF: lily/parser.yy:3435-3440 gen_text_def — a full_markup becomes a
    ///   TextScriptEvent carrying <c>text</c>; :3269-3278 post_event_nofinger — script_dir
    ///   direction_reqd_event, the written <c>^</c>/<c>_</c> set as the event's direction.
    /// LILYPOND-REF: scm/define-grobs.scm:3800-3807 TextScript outside-staff-priority 450, direction
    ///   DOWN (the page's default side for @text).
    /// LILYPOND-REF: scm/define-markup-commands.scm:4237-4251 define-markup-command (italic …)
    ///   — font-shape italic, the face the page draws (DynamicEngraver.LabelStyle, expressive).
    /// </remarks>
    private static string? FreeText(MusicMarkSyntax mk)
        => Semantics.AnnotationValues.Text(mk) is { } text
            ? (mk.ForcedAbove switch { true => "^", false => "_", null => "-" })
              + "\\markup { \\italic \"" + Escape(text) + "\" }"
            : null;

    /// <summary>
    /// <c>@diagram(xx0232)</c> as LilyPond's fret-diagram markup, over the note as the page draws
    /// it (<c>_</c> for <c>@diagram(…).down</c>), or null for any other mark. The spec is written
    /// low string first, one character a string — LilyPond's terse string is the same order,
    /// one <c>;</c>-terminated entry a string, <c>o</c> for open. Until 2026-09-26 every one was
    /// "dropped (out of scope)" (Lab probes/complex-lys/06).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/fret-diagrams.scm:1232-1270 fret-diagram-terse — "x;x;o;2;3;2;" is the
    /// D chord; x mute, o open, a number a fret.
    /// <para>
    /// <c>fonts { diagram step ±n }</c> scales the page's whole diagram by 2^(n/6)
    /// (FretFrameGeometry.Scale), and the markup's <c>size</c> is that same factor — the
    /// FretBoard <c>font-size</c> the font block also writes does not reach a markup diagram
    /// (MEASURED, Lab sessions/p646 fr3: the LP page was fr2's to the pixel).
    /// LILYPOND-REF: scm/fret-diagrams.scm make-fret-diagram — size scales the grid.
    /// </para>
    /// </remarks>
    private string? FretDiagram(MusicMarkSyntax mk)
        // `chordDiagrams none` draws none, an @diagram's included — as the page (2026-10-31).
        => _layoutPlan.ChordDiagramTuningFor(null) is null ? null
            // Strum after strum, where the diagram changes and at a system's head, as an item's
            // (owner's decision 2026-10-31): the page's choice, asked of LilyPond's breaks.
            : _page?.Articulations.Any(a => a.Type == ArticulationType.FretFrame && a.SourcePosition == mk.SourceStart
                    && a.IsItemDiagram) == true
                ? ItemDiagramMarkup(mk.SourceStart, above: mk.ForcedAbove != false)
            : (Semantics.AnnotationValues.Frame(mk) ?? PageFrameAt(mk)) is { } spec
                ? FretDiagramMarkup(spec, above: mk.ForcedAbove != false)
                : null;

    /// <summary>The shape the page found for a bare <c>@diagram</c> on a chord — its own notes, as
    /// the part's strings fret them (<see cref="Semantics.AnnotationValues.IsNotesDiagram"/>) — read
    /// off the page's diagram at the mark, so the twin draws the page's fingering; null for any other
    /// mark, or a page not collected.</summary>
    private string? PageFrameAt(MusicMarkSyntax mk)
        => Semantics.AnnotationValues.IsNotesDiagram(mk)
            ? _page?.Articulations.FirstOrDefault(a => a.Type == ArticulationType.FretFrame && a.SourcePosition == mk.SourceStart)?.FrameSpec
            : null;

    /// <summary>
    /// The chord diagram an <c>@chord</c> draws (owner's decisions 2026-09-28) — the shape the
    /// page draws: the one WRITTEN for the tuning the score's layout names, else the part's
    /// fretted instrument's, else the guitar's (<see cref="Semantics.ChordAnnotation.Drawn"/>) —
    /// as the same fret-diagram markup <c>@diagram</c> writes, over the note; null for a name
    /// with no shape for that tuning, and under <c>chordDiagrams none</c> (the page draws none
    /// then either).
    /// </summary>
    /// <remarks>
    /// ★ THE NAME STAYS ABOVE IT for the reason the page's does: the name rides the part's
    /// ChordNames context (<see cref="EmitInlineChordTracks"/>), a line of its own standing over
    /// the staff, and the markup is a TextScript of the staff — so LilyPond stacks the diagram
    /// between the staff and the name, the owner's ChordNames-over-FretBoards picture.
    /// <para>
    /// In a <c>chordDiagrams all</c> score every chord name draws — its written shape, else the
    /// default of its chord — and the chord of a NAME-LESS form (a bare <c>@chord</c>, named from
    /// its notes; a symbol-less shape, from its frets) is the page's: read off the page model's
    /// inline symbol at the mark (<see cref="PageChordAt"/>), as the twin's inline ChordNames
    /// stream already is, so the two cannot name it differently.
    /// </para>
    /// </remarks>
    private string? ChordDiagramMarkup(MusicMarkSyntax mk)
    {
        // A name alone draws under `all`, and where the file's chordShapes table lists the chord
        // (per the section the mark is written in, ChordShapeTable; 2026-09-29).
        var table = _layoutPlan.ChordDiagramTable;
        bool namesAlone = _layoutPlan.ChordDiagramsAll || table != null;
        return _layoutPlan.ChordDiagramTuningFor(_currentPartName is { } part && _shared.Root is { } root
                ? Semantics.ChordDiagramScores.FrettedWordOfPart(root, part) is { } w ? Tablature.Tunings.Parse(w) : null
                : null) is { } tuning
           && Semantics.ChordAnnotation.Of(mk) is { } words
           && (!words.IsBare || namesAlone)
           && (Semantics.PitchTransposer.ChordMoveOf(Score?.Transpose is { } own ? Semantics.PartTranspose.ReadProperty(own) : null) is { } move
               && (words.Structure?.TransposedBy(move.Step, move.Alter) ?? PageChordAt(mk)) is { } moved
                   ? words.DrawnMoved(tuning, _layoutPlan.ChordDiagramsAll, moved,
                       table, table != null ? Semantics.ChordDiagramScores.SectionNameOf(mk) : null, _layoutPlan.Chords.Capo)
                   : words.Drawn(tuning, _layoutPlan.ChordDiagramsAll,
                       words.Symbol == null && namesAlone ? PageChordAt(mk) : null,
                       table, table != null ? Semantics.ChordDiagramScores.SectionNameOf(mk) : null,
                       _layoutPlan.Chords.Capo)) is { } chosen
            ? FretDiagramMarkup(chosen.FrameSpec, above: true)
            : null;
    }

    /// <summary>The chord the page named at an inline <c>@chord</c> (its model's symbol at the
    /// mark's source position), or null when the page was not collected or named none.</summary>
    private Music.ChordStructure? PageChordAt(MusicMarkSyntax mk)
        => _page?.ChordNames.FirstOrDefault(c => !c.UseTiming && c.SourcePosition == mk.SourceStart)?.Structure;

    /// <summary>
    /// The diagram a <c>chord(…)</c> or <c>diagram(…)</c> item at <paramref name="itemStart"/>
    /// draws — the page's, read off its diagram there, so the twin draws what the page draws and
    /// nothing where the page draws none — or null.
    /// </summary>
    /// <remarks>
    /// A diagram that repeats the item diagram before it in its voice stands only at a system's
    /// head (<see cref="Svg.Model.ArticulationItem.RepeatsDiagramBack"/>, owner's decision
    /// 2026-10-31). The page drops it on its own breaks (LayoutEngine.ItemDiagramsAtChanges);
    /// LilyPond breaks its lines itself, so the twin asks LilyPond's: each diagram a repeat
    /// points at is found by its grob, and the repeat empties its stencil when that grob is
    /// on its system (<see cref="ItemDiagramFunctions"/>).
    /// LILYPOND-REF: lily/system.cc pre_processing — every grob's before-line-breaking runs
    /// before the lines are broken, and after-line-breaking after.
    /// </remarks>
    private string? ItemDiagramMarkup(int itemStart, bool above = true)
    {
        if (_page?.Articulations.FirstOrDefault(a => a.Type == ArticulationType.FretFrame && a.SourcePosition == itemStart)
                is not { FrameSpec: { } spec } diagram)
            return null;
        _repeatedItemDiagrams ??= [.. _page.Articulations.Where(a => a.RepeatsDiagramAt >= 0).Select(a => a.RepeatsDiagramAt)];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string tweaks = (_repeatedItemDiagrams.Contains(itemStart)
                ? "-\\tweak before-line-breaking #(lysItemDiagram " + itemStart.ToString(inv) + ") "
                : "")
            + (diagram.RepeatsDiagramAt >= 0
                ? "-\\tweak after-line-breaking #(lysRepeatedDiagram " + diagram.RepeatsDiagramAt.ToString(inv) + ") "
                : "");
        return tweaks + FretDiagramMarkup(spec, above, textLength: diagram.RepeatsDiagramAt < 0);
    }

    /// <summary>The item diagrams some later one repeats, by source position (<see cref="ItemDiagramMarkup"/>).</summary>
    private HashSet<int>? _repeatedItemDiagrams;

    /// <summary>
    /// The overrides a chord item's NAME takes in the twin's ChordNames stream, or "": the name a
    /// later one repeats registers its grob, and a repeat empties its stencil when that grob is on
    /// its system — <see cref="ItemDiagramMarkup"/>'s question, keyed by <c>-(position + 1)</c>
    /// beside the diagram at the same position. A repeat takes no width either, as on the page
    /// (SpacingRules.ApplyChordRowSpacing).
    /// LILYPOND-REF: scm/define-grobs.scm ChordName extra-spacing-width (-0.5 . 0.5).
    /// </summary>
    private string ItemNameTweaks(Svg.Model.ChordNameItem c)
    {
        if (!c.IsItemName || _page is null)
            return "";
        _repeatedItemNames ??= [.. _page.ChordNames.Where(n => n.RepeatsNameAt >= 0).Select(n => n.RepeatsNameAt)];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return (_repeatedItemNames.Contains(c.SourcePosition)
                ? "\\once \\override ChordName.before-line-breaking = #(lysItemDiagram " + (-(c.SourcePosition + 1)).ToString(inv) + ") "
                : "")
            + (c.RepeatsNameAt >= 0
                ? "\\once \\override ChordName.after-line-breaking = #(lysRepeatedDiagram " + (-(c.RepeatsNameAt + 1)).ToString(inv) + ") "
                  + "\\once \\override ChordName.extra-spacing-width = #'(+inf.0 . -inf.0) "
                : "");
    }

    /// <summary>The item names some later one repeats, by source position (<see cref="ItemNameTweaks"/>).</summary>
    private HashSet<int>? _repeatedItemNames;

    /// <summary>The Scheme <see cref="ItemDiagramMarkup"/> calls, written once before the parts
    /// when the page has a repeated item diagram or name: the grobs repeats point at, by source
    /// position, and the repeat's emptying when that grob stands on its system. A ChordName's
    /// own after-line-breaking runs first, as the override replaces it.
    /// LILYPOND-REF: scm/define-grobs.scm ChordName after-line-breaking ly:chord-name::after-line-breaking;
    /// TextScript has none.</summary>
    private static readonly string ItemDiagramFunctions = """
        #(define lysItemDiagrams (make-hash-table))
        #(define (lysItemDiagram at)
           (lambda (grob) (hash-set! lysItemDiagrams at grob)))
        #(define (lysRepeatedDiagram from)
           (lambda (grob)
             (if (grob::has-interface grob 'chord-name-interface)
                 (ly:chord-name::after-line-breaking grob))
             (let ((before (hash-ref lysItemDiagrams from #f)))
               (if (and before (eq? (ly:grob-system before) (ly:grob-system grob)))
                   (ly:grob-set-property! grob 'stencil #f)))))


        """.ReplaceLineEndings("\n");

    /// <param name="textLength">Whether the diagram widens its column (<c>\textLengthOn</c>, as the
    /// page's SpacingRules.ApplyFretFrameSpacing) — all but an item's repeat, which the page does
    /// not price.</param>
    private string FretDiagramMarkup(string spec, bool above, bool textLength = true)
    {
        // One entry a string, low string first: x, o, or the fret — read by the page's own
        // reader, so a chosen voicing's frets 10–15 are written as numbers; a predefined
        // shape's barre as its parentheses. No fingers: a markup diagram's finger-code is none
        // and the page draws none on it either.
        string terse = TerseOf(spec);
        string size = _fontPlan.WrittenStep(Rendering.TextRole.FretFrame) is { } step && step != 0
            ? "\\override #'(size . "
              + Math.Pow(2, step / 6.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ") "
            : "";
        // The page stands diagrams side by side and widens the bar to fit them
        // (SpacingRules.ApplyFretFrameSpacing) — LilyPond's \textLengthOn, tweaked onto the
        // diagram alone so an ordinary ^"text" keeps overhanging as it does on the page.
        // LILYPOND-REF: ly/property-init.ly textLengthOn.
        return (textLength ? "-\\tweak extra-spacing-width #'(-0.0 . 0.4) -\\tweak extra-spacing-height #'(-inf.0 . +inf.0) " : "")
            + (above ? "^" : "_")
            + "\\markup " + size + "\\fret-diagram-terse \"" + terse + "\"";
    }

    /// <summary>
    /// <c>@pluck(p|i|m|a)</c> as LilyPond's right-hand fingering <c>\rightHandFinger #1..#4</c>,
    /// or null for any other mark. The letter is the one the page reads
    /// (<see cref="Semantics.AnnotationValues.Pluck"/>); the digit is LilyPond's index into the
    /// StrokeFinger grob's own <c>digit-names</c> ("p" "i" "m" "a" "x"), so the twin prints the
    /// letter the page prints. Until 2026-09-23 every one was "dropped (out of scope)".
    /// </summary>
    /// <remarks>
    /// The SIDE is not on the event: LilyPond positions stroke fingers by the staff's
    /// <c>strokeFingerOrientations</c>, which <see cref="StrokeFingerSet"/> sets to <c>'(down)</c>
    /// for a plucking part (the default <c>'(right)</c> is beside the head, which the page never
    /// draws; the page's stem-opposite side is written there). Self-acknowledged difference
    /// that remains: LilyPond's StrokeFinger is italic at font-size -4, the page's letter is
    /// its own TabTechnique face and em.
    /// LILYPOND-REF: ly/music-functions-init.ly:2154-2161 rightHandFinger = define-event-function
    ///   (finger) → make-music 'StrokeFingerEvent 'stroke-finger-digit, a post-event.
    /// LILYPOND-REF: scm/define-grobs.scm:3544-3568 StrokeFinger (stroke-finger-interface) —
    ///   digit-names #("p" "i" "m" "a" "x"), font-shape italic, font-size -4.
    /// LILYPOND-REF: scm/output-lib.scm:1440-1448 stroke-finger::calc-text — the event's stroke-finger-digit
    ///   indexes digit-names (a stroke-finger-text wins when given).
    /// </remarks>
    private static string? StrokeFinger(MusicMarkSyntax mk)
        => Semantics.AnnotationValues.Pluck(mk) switch
        {
            "p" => "\\rightHandFinger #1",
            "i" => "\\rightHandFinger #2",
            "m" => "\\rightHandFinger #3",
            "a" => "\\rightHandFinger #4",
            _ => null,
        };

    /// <summary>
    /// A text-spanner annotation as LilyPond writes one, or null for any other mark. The
    /// START (<c>@rit</c>, <c>@accel</c>, <c>@rall</c>, <c>@textSpan("…")</c>, bare
    /// <c>@textSpan</c>) is <c>\startTextSpan</c> on the note, preceded — when the spanner
    /// prints a word — by a <c>\once \override</c> of the grob's left bound text, which is
    /// what LilyPond's own <c>\startTextSpan</c> leaves for the writer to set; the
    /// terminator (<c>@!rit</c>, <c>@!textSpan</c>, …) is <c>\stopTextSpan</c>. The word is
    /// the page's own (<see cref="Semantics.AnnotationValues.TextSpan"/> for the argument,
    /// <see cref="Svg.Model.MusicMarkItem.TextSpanSugarText"/> for the three sugar words).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/spanners-init.ly:44-45 startTextSpan / stopTextSpan = make-span-event
    ///   'TextSpanEvent START / STOP;
    /// LILYPOND-REF: scm/define-grobs.scm TextSpanner — bound-details.left.text is the
    ///   printed word and font-shape is italic, which is the face the page draws, so the
    ///   word goes in as a plain string (no \upright).
    /// ⚠️ <c>\once</c> is sound for a spanner: a grob copies the context's property alist
    ///   when it is created, and Text_spanner_engraver creates the TextSpanner at the
    ///   start note's own timestep (lily/text-spanner-engraver.cc process_music), the one
    ///   timestep the \once covers.
    /// </remarks>
    private static (string? Prefix, string Suffix)? TextSpanEvents(MusicMarkSyntax mk)
    {
        if (Svg.Model.MusicMarkItem.ParseMarkName(mk.Name) != Svg.Model.MusicMarkType.TextSpanStart)
            return null;
        if (mk.IsSpanEnd)
            return (null, "\\stopTextSpan");
        // A barre (2026-11-13): its label is its fret's; one with no '@!barre' is the label on
        // its one note — a markup, as LilyPond's spanner with no end draws nothing — and one
        // that names no barre (LYS4065) is nothing.
        if (mk.Name == Svg.Model.MusicMarkItem.BarreName)
            return Semantics.AnnotationValues.Barre(mk) is not { } barre ? (null, "")
                : Semantics.SpanNames.EndOf(mk) is null
                    ? (null, "^\\markup { \\italic \"" + Escape(Svg.Model.MusicMarkItem.BarreText(barre.Fret, barre.Half)) + "\" }")
                    : TextSpanStart(Svg.Model.MusicMarkItem.BarreText(barre.Fret, barre.Half), hook: true);
        return TextSpanStart(Semantics.AnnotationValues.TextSpan(mk)
            ?? Svg.Model.MusicMarkItem.TextSpanSugarText(mk.Name));
    }

    /// <summary>The START by its bare word — an articulation's name — or null when the word
    /// opens no text spanner. <c>@palmMute</c> and <c>@letRing</c> are among them.</summary>
    private static (string? Prefix, string Suffix)? TextSpanEvents(string word)
        => Svg.Model.MusicMarkItem.ParseMarkName(word) != Svg.Model.MusicMarkType.TextSpanStart ? null
            // A bare '@barre' names no barre (LYS4065): nothing.
            : word == Svg.Model.MusicMarkItem.BarreName ? (null, "")
            : TextSpanStart(Svg.Model.MusicMarkItem.TextSpanSugarText(word),
                hook: Svg.Model.MusicMarkItem.TextSpanFamilyOf(word) != Svg.Model.TextSpanFamily.Text);

    /// <remarks>
    /// With <paramref name="hook"/> — a palm mute, a let ring, a barre (owner-approved 2026-11-13,
    /// grammar evaluation 3) — the right bound's text is the stroke that ends the line.
    /// LILYSHARP-OWN: LilyPond has no spanner for these; this is how its users write them, and
    /// what the page follows (<c>TextSpannerEngraver.HookDepth</c>).
    /// ⚠️ LilyPond holds ONE text spanner per voice (lily/text-spanner-engraver.cc
    /// Text_spanner_engraver::process_music — "already have a text spanner"), so of two of these
    /// lines open at once in one voice (a palm mute under a barre) its page keeps the first and
    /// warns; Lily#'s page draws both.
    /// </remarks>
    private static (string? Prefix, string Suffix) TextSpanStart(string? printed, bool hook = false)
        => (printed is null
                ? null
                : "\\once \\override TextSpanner.bound-details.left.text = \"" + Escape(printed) + "\""
                    + (hook ? " \\once \\override TextSpanner.bound-details.right.text = \\markup { \\draw-line #'(0 . -1) }" : ""),
            "\\startTextSpan");

    private string EmitAttachment(SyntaxNode a) => a switch
    {
        StringNumberAnnotationSyntax sn => sn.StringNumberToken.Text, // "\4" — LilyPond-valid
        TieSyntax => "~",
        SlurSyntax s => s.IsOpen ? "(" : ")",
        BeamMarkerSyntax bm => InSyllabicPart ? "" : bm.IsStart ? "[" : "]",
        DynamicSyntax d => EmitDynamic(d),
        // A fall or a doit on a rest is refused (LYS4079) and not written (2026-11-14).
        ArticulationSyntax art => Semantics.GestureHosts.IsOnARest(art) ? "" : MapArticulation(art),
        MusicMarkSyntax mk => EmitMark(mk),
        _ => "",
    };

    private string MapArticulation(ArticulationSyntax a)
    {
        // Name-based marks whose Type is None (resolved downstream in Lily#). Matched as
        // written: names are case-sensitive (owner's decision 2026-09-27).
        switch (a.NameToken.Text)
        {
            // A fall drops off the note, a doit is the same event with the interval rising;
            // the amount is the page's own (BendAfterGeometry.DeltaStep — the ONE home, so
            // the twin measures what the page draws).
            // LILYPOND-REF: ly/music-functions-init.ly:357-361 bendAfter = define-event-function
            //   (delta) → make-music 'BendAfterEvent 'delta-step delta, a post-event.
            case "fall": return "\\bendAfter #-" + LilySharp.Core.Svg.Layout.BendAfterGeometry.DeltaStep;
            case "doit": return "\\bendAfter #+" + LilySharp.Core.Svg.Layout.BendAfterGeometry.DeltaStep;
            case "dead": return "\\deadNote";      // normally intercepted as a prefix
            case "parenthesize": return "";        // intercepted as a prefix (note) or before the pitch (member)
            case Music.StruckNotes.Name: return ""; // a member's tweaks, written before its pitch; elsewhere LYS4084
            // ⚠️ NOT A SCRIPT, so it must answer here and never reach the `dir + glyph` tail
            // below: LilyPond's arpeggio is an EVENT on the chord (`<c e g>1\arpeggio`), and
            // `-\arpeggio` is not the same thing. Lily#'s ChordItem.HasArpeggio is a plain
            // bool with no direction, so there is nothing for a direction prefix to carry.
            // ⚠️ AND `<< … >>` IS A DIFFERENT CONSTRUCT — that is ArpeggioSyntax, a written-out
            // broken chord, and it has its own emitter. This is the stacked chord plus wavy
            // line. Confusing the two is what made the twins agree falsely.
            // LILYPOND-REF: lily/arpeggio-engraver.cc:73-80 Arpeggio_engraver::listen_arpeggio
            //   — an EVENT is listened for, not a script acknowledged, which is why the
            //   spelling is `<c e g>1\arpeggio`. ly/property-init.ly:67 is where the command
            //   itself is `#(make-music 'ArpeggioEvent)`.
            case "arpeggio": return "\\arpeggio";
            // Added 2026-08-05 (session 98). These five answer here and never reach
            // the `dir + glyph` tail below — for an UNFORCED spelling the tail would
            // prepend `-`, asserting a side the fixture never stated (the \arpeggio
            // remark above is the same mistake bought once already). MEASURED before
            // adding, on 2.26.0 (scratch probe, after-line-breaking dump per book):
            // each bare spelling engraves exactly ONE grob of its kind — \glissando a
            // Glissando, \startTrillSpan…\stopTrillSpan ONE TrillSpanner,
            // \laissezVibrer a LaissezVibrerTie, \repeatTie a RepeatTie.
            // LILYPOND-REF: ly/property-init.ly:378 glissando = #(make-music 'GlissandoEvent)
            // LILYPOND-REF: ly/spanners-init.ly:48-49 startTrillSpan / stopTrillSpan
            //   = #(make-span-event 'TrillSpanEvent START/STOP)
            // LILYPOND-REF: ly/declarations-init.ly:103-104 laissezVibrer / repeatTie
            //   = #(make-music 'LaissezVibrerEvent / 'RepeatTieEvent)
            case "glissando": return "\\glissando";
            // The page draws '@slide' as the same line (MeasureCollector), and the twin wrote
            // nothing for it (grammar evaluation 3, 2026-11-13).
            case "slide": return "\\glissando";
            // The pedals' STARTS. A start is one word with no argument, so it arrives here as
            // an articulation while its terminator (`@!sustain`) is a MusicMarkSyntax that
            // SplitAttachments answers through PedalPostEvent — the same table, both ends.
            // Not scripts: no direction sign, so they answer here and never reach the tail.
            // LILYPOND-REF: ly/spanners-init.ly:94-101 make-span-event — sustainOn, sostenutoOn,
            //   unaCorda, treCorde are span events, post-events on the note.
            // A start while that pedal is already DOWN is a pedal change — the page engraves
            // it as one (SYNTAX_REFERENCE §Pedal Markings, a second `@sustain` re-pedals) — and
            // LilyPond draws the change only for an explicit release first: a bare second
            // \sustainOn continues the bracket with no notch (MEASURED 2026-09-25 on 2.26.0,
            // samples/nocturne.lys: 52 bracket lines with the release, 28 without).
            case "sustain": return _rePedals.Contains(a.SourceStart) ? "\\sustainOff\\sustainOn" : "\\sustainOn";
            case "sostenuto": return _rePedals.Contains(a.SourceStart) ? "\\sostenutoOff\\sostenutoOn" : "\\sostenutoOn";
            case "unaCorda": return _rePedals.Contains(a.SourceStart) ? "\\treCorde\\unaCorda" : "\\unaCorda";
            case "treCorde": return "\\treCorde";
            // A text spanner's START written as a word (`@rit`, a bare `@textSpan`): the span
            // event; the word it prints is set before the note by SplitAttachments
            // (TextSpanEvents), which catches these before they reach here.
            case "rit" or "accel" or "rall" or "textSpan" or "palmMute" or "letRing": return "\\startTextSpan";
            // The phrasing slur's start; its end is a terminator (EmitMark). A forced side is
            // the event's direction, as for the half-ties below; unforced stays bare.
            // LILYPOND-REF: ly/declarations-init.ly:87-88 "\\(" / "\\)" = make-span-event
            //   'PhrasingSlurEvent START / STOP.
            case "phrasingSlur":
                return a.ForcedAbove switch { true => "^\\(", false => "_\\(", null => "\\(" };
            // '@trillSpan' opens LilyPond's trill spanner; its end '@!trillSpan' is a
            // terminator (SplitAttachments).
            case "trillSpan": return "\\startTrillSpan";
            // The half-tie events DO carry a meaningful written direction — ^/_ is
            // copied onto the tie (laissez-vibrer-engraver.cc:99-103, inherited by
            // Repeat_tie_engraver) and repeat-tie-chords.ly writes `d^\repeatTie` —
            // so a FORCED side must survive into the twin; unforced stays bare
            // (never `-`, same reason as above).
            case "laissezVibrer":
                return a.ForcedAbove switch
                {
                    true => "^\\laissezVibrer",
                    false => "_\\laissezVibrer",
                    null => "\\laissezVibrer",
                };
            case "repeatTie":
                return a.ForcedAbove switch
                {
                    true => "^\\repeatTie",
                    false => "_\\repeatTie",
                    null => "\\repeatTie",
                };
        }

        // The TAB technique letters — `@hammerOn` H, `@pullOff` P, `@tap` T. LilyPond has no
        // grob for them (ArticulationEngraver's remark: a player writes them as markup), so
        // the twin writes what a player writes: a TEXT SCRIPT on the note,
        // `-\markup { \italic "H" }` — the post-event FreeText writes for `@text`, with the
        // letter the page prints (ArticulationEngraver.TabTechniqueLetterOf, the one home).
        // Until 2026-09-23 all three were "not mapped, dropped" (8 warning lines over the
        // fixtures, all in test/tab-technique-letters.lys).
        // ⚠️ THE SIDE IS THE PAGE'S OWN AND CANNOT BE WRITTEN: the page sets a letter opposite
        // the stem (ArticulationEngraver: forceAbove || !stemUp), while a TextScript has ONE
        // default side, DOWN, and a written ^/_ is a forced side. So an unforced letter is
        // `-`, LilyPond's own default, and a stem-down note prints it BELOW where the page
        // prints it above — self-acknowledged, as @text's Y and @pluck's side are. The size
        // too: the page sets the letter at TabTechniqueFontSize (1.5 ss, italic), LilyPond's
        // \italic at the markup's default size. Both engines print it on the TabStaff as well:
        // TabVoice keeps Text_engraver (it removes the fingering, trill and accidental
        // engravers, not the text one) — MEASURED on 2.26.0 (LilySharp-Lab sessions/p546/lp):
        // the fixture's twin engraves 16 TextScripts, 8 on the 5-line Staff and 8 on the
        // 6-line TabStaff, every one direction −1, where the page draws the first bar's
        // three T and the H below (stems up) and the second bar's four above (stems down).
        // LILYPOND-REF: lily/parser.yy:3435-3440 gen_text_def — a full_markup becomes a
        //   TextScriptEvent carrying `text`; :3269-3278 post_event_nofinger — script_dir.
        // LILYPOND-REF: scm/define-grobs.scm:3800-3807 TextScript outside-staff-priority 450,
        //   direction DOWN.
        // LILYPOND-REF: ly/engraver-init.ly:408 Text_engraver — consisted in \Voice.
        // LILYPOND-REF: ly/engraver-init.ly:1172-1190 TabVoice \remove Fingering_engraver,
        //   New_fingering_engraver, Pitched_trill_engraver, Accidental_engraver — and no other.
        if (Svg.Layout.ArticulationEngraver.TabTechniqueLetterOf(a.Type) is { } letter)
            return (a.ForcedAbove switch { true => "^", false => "_", null => "-" })
                   + "\\markup { \\italic \"" + letter + "\" }";

        // Common LilyPond articulations. `@name.up/.down` → -^ / _^ direction.
        string glyph = a.Type switch
        {
            ArticulationType.Staccato => "\\staccato",
            ArticulationType.Staccatissimo => "\\staccatissimo",
            ArticulationType.Accent => "\\accent",
            ArticulationType.Marcato => "\\marcato",
            ArticulationType.Tenuto => "\\tenuto",
            ArticulationType.Fermata => "\\fermata",
            ArticulationType.Trill => "\\trill",
            ArticulationType.Mordent => "\\mordent",
            ArticulationType.Turn => "\\turn",
            ArticulationType.Prall => "\\prall",
            // Added 2026-08-05 (session 96). These four are TRUE SCRIPTS — they take a
            // direction, so they belong in this tail and not in the early switch that
            // \arpeggio needed. MEASURED before adding, on 2.26.0: `-\upbow`, `-\downbow`,
            // `-\flageolet`, `-\portato` and the forced `^`/`_` forms each engrave exactly
            // ONE Script grob, and portato's own default side is DOWN where the other three
            // are UP — which is why the neutral `-` is the right thing to write for an
            // unforced fixture: it lets LilyPond apply its own default instead of the twin
            // asserting a side the fixture never stated.
            // LILYPOND-REF: ly/script-init.ly:28,33,46,79 downbow/flageolet/portato/upbow — each is `name = #(make-articulation 'name)`, i.e. a post-event a direction sign may precede
            ArticulationType.UpBow => "\\upbow",
            ArticulationType.DownBow => "\\downbow",
            ArticulationType.Flageolet => "\\flageolet",
            ArticulationType.Portato => "\\portato",
            // Three more true scripts (added 2026-09-23): the page draws each from the SAME
            // Emmentaler glyph LilyPond's script table names, so the twin's word is the
            // table's — `@reverseTurn` is scripts.reverseturn, `@pralltriller` is
            // scripts.prallprall (ArticulationItem: OrnPrallPrall), `@snapPizz` is
            // scripts.snappizzicato. Until then all three were "not mapped, dropped".
            // LILYPOND-REF: ly/script-init.ly, lines 53, 55 and 60 — prallprall / reverseturn /
            //   snappizzicato, each `name = #(make-articulation 'name)`, a post-event a
            //   direction sign may precede.
            // LILYPOND-REF: scm/script.scm:300-302 default-script-alist (prallprall …
            //   script-stencil feta "prallprall"); :316-318 default-script-alist (reverseturn);
            //   :379-381 default-script-alist (snappizzicato) — the glyph each script draws.
            ArticulationType.InvertedTurn => "\\reverseturn",
            ArticulationType.PrallTriller => "\\prallprall",
            ArticulationType.SnapPizz => "\\snappizzicato",
            _ => "",
        };
        if (glyph.Length == 0)
        {
            _warnings.Add($"articulation @{a.NameToken.Text} not mapped, dropped");
            return "";
        }
        string dir = a.ForcedAbove switch { true => "^", false => "_", null => "-" };
        return dir + glyph;
    }

    // Navigation marks (segno/coda/fine/D.C./D.S. …), each as the grob the page models it on.
    // ⚠️ NOT `\mark`: that is ONE RehearsalMark per moment, and a section boundary is exactly
    // where a label and a navigation mark share one — LilyPond kept the first and discarded
    // the other ("conflict with event: ad-hoc-mark-event"), so `form { A fine B }` lost the
    // label B and `segno A` lost the segno (MEASURED, session 480: Lab sessions/p480/nav-form*).
    // LILYPOND-REF: scm/define-grobs.scm:3083-3114 SegnoMark, :1001-1032 CodaMark (priority
    //   1400, inside RehearsalMark — MusicMarkEngraver.GetOutsideStaffPriority),
    //   :1898-1927 JumpScript (1350, italic, direction DOWN, self-alignment-X RIGHT);
    //   ly/music-functions-init.ly:2178 \segnoMark, :442 \codaMark, :911 \jump.
    // Label 1, not \default: the page draws one sign however many there are, and \default
    // counts (the second \codaMark \default is the doubled 𝄌𝄌).
    // ⚠️ CodaMark is begin-of-line-invisible where SegnoMark is not, so a coda at a break
    // would move to the END of the previous line; the page keeps the sign on the new line
    // (MusicMarkEngraver.CalculateXPosition's LILYSHARP-OWN arm, the owner's choice), and the tweak
    // keeps the twin there. JumpScript's own begin-of-line-invisible is left alone: the page
    // too ends the previous line with a boundary "Fine" / "To Coda" / "D.S." (MEASURED,
    // Lab sessions/p480/nav-break.lys).
    private const string OnTheNewLine = "\\tweak break-visibility #end-of-line-invisible ";

    private string EmitNavMark(NavigationMarkSyntax nav)
    {
        // The glyph marks are music-font stencils on both sides and do not follow the
        // navigation role's plan (the page draws them at the music em).
        switch (nav.MarkType)
        {
            case NavigationMarkType.Segno: return "\\segnoMark 1";
            case NavigationMarkType.Coda: return OnTheNewLine + "\\codaMark 1";
        }
        string? word = nav.MarkType switch
        {
            NavigationMarkType.Fine => "Fine",
            NavigationMarkType.ToCoda => "To Coda",
            NavigationMarkType.DaCapo => "D.C.",
            NavigationMarkType.DaCapoAlFine => "D.C. al Fine",
            NavigationMarkType.DaCapoAlCoda => "D.C. al Coda",
            NavigationMarkType.DalSegno => "D.S.",
            NavigationMarkType.DalSegnoAlFine => "D.S. al Fine",
            NavigationMarkType.DalSegnoAlCoda => "D.S. al Coda",
            _ => null,
        };
        if (word == null)
            return "";
        // The word's own markup carries the plan's step and style for `navigation`
        // (default: italic, JumpScript's font-shape), so a `fonts { navigation bold }`
        // reaches the twin without touching RehearsalMark, whose grob the boxed labels share.
        string body = "\"" + word + "\"";
        string markup = MarkupForRole(Rendering.TextRole.Navigation, body, "\\italic")
                        ?? "\\markup { \\italic " + body + " }";
        // JumpScript hangs BELOW by default, which is where the page puts the jump-FROM
        // instructions (MusicMarkEngraver.IsJumpInstruction); "Fine" and "To Coda" it draws above.
        bool below = nav.MarkType is NavigationMarkType.DaCapo or NavigationMarkType.DaCapoAlFine
            or NavigationMarkType.DaCapoAlCoda or NavigationMarkType.DalSegno
            or NavigationMarkType.DalSegnoAlFine or NavigationMarkType.DalSegnoAlCoda;
        return (below ? "" : "\\tweak direction #UP ") + "\\jump " + markup;
    }
}
