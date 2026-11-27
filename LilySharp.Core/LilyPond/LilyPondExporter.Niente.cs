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

using LilySharp.Core.Syntax;

namespace LilySharp.Core.LilyPond;

// Niente: LilyPond has no dynamic that ends a hairpin in silence — it draws a circle at a
// hairpin's tip when the grob's circled-tip is set, and the hairpin ends with \! — so the twin
// asks the page which hairpins it paired with a niente.
public sealed partial class LilyPondExporter
{
    /// <summary>
    /// Reads off the page which hairpins touch a <c>@niente</c> (HairpinEngraver.DetectHairpins
    /// — the pairing the page draws by): the marks whose tip is circled, the nientes that END a
    /// hairpin, and the nientes a circle stands for. <see cref="EmitDynamic"/> writes them.
    /// </summary>
    /// <remarks>
    /// By written source position: a mark played twice is one written mark, and pairs the same
    /// way in every play unless a section boundary cuts it — then the union is written.
    /// </remarks>
    private void CollectNiente(SyntaxTree tree, RenderDeclarationSyntax? render)
    {
        if (render == null)
            return;
        if (!tree.GetRoot().DescendantNodes<DynamicSyntax>().Any(d => d.Level == DynamicLevel.Niente))
            return;
        if (PageModel(tree, render) is not { } score)
            return;
        foreach (var h in Svg.Layout.HairpinEngraver.DetectHairpins(score.MusicMarks, score.Dynamics,
                     Svg.Collector.SectionPlays.For(score)))
        {
            if (h.CircledTip)
            {
                _shared.CircledHairpinMarks.Add(h.SourcePosition);
                _shared.CircledNientes.Add(h.CircledNiente!.SourcePosition);
            }
            if (h.NienteAtEnd is { } end)
                _shared.NienteEnds.Add(end.SourcePosition);
        }
    }

    /// <summary>
    /// A <c>@niente</c> as the twin writes it: <c>\!</c> where it ends a hairpin; nothing more
    /// where a circled tip stands for it; else the word, in italic, as the page prints it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/declarations-init.ly:86 — "\\!" = make-span-event 'CrescendoEvent STOP,
    ///   which ends the hairpin on its note's column (lily/dynamic-engraver.cc:246-249).
    /// LILYPOND-REF: scm/define-markup-commands.scm:4237-4251 define-markup-command (italic …).
    ///   The word is a TextScript, not a DynamicText, as the page's is (DynamicEngraver: a
    ///   niente is placed and drawn as free expressive text).
    /// </remarks>
    private string EmitNiente(DynamicSyntax d)
    {
        int at = d.SourceStart;
        string end = _shared.NienteEnds.Contains(at) ? "\\!" : "";
        if (_shared.CircledNientes.Contains(at))
            return end;
        string word = (d.ForcedAbove switch { true => "^", false => "_", null => "-" })
            + "\\markup { \\italic \"niente\" }";
        return end.Length > 0 ? end + " " + word : word;
    }

    /// <summary>The circled tip of a hairpin the page pairs with a niente at its thin end,
    /// as a tweak on the hairpin's own start event: <c>-\tweak circled-tip ##t \&gt;</c>.</summary>
    /// <remarks>
    /// LILYPOND-REF: lily/hairpin.cc:153 Hairpin::print reads circled_tip (the circled-tip of scm/define-grob-properties.scm);
    ///   Documentation/snippets/printing-hairpins-using-al-niente-notation.ly.
    /// </remarks>
    private string CircledTipTweak(DynamicSyntax d)
        => _shared.CircledHairpinMarks.Contains(d.SourceStart) ? "-\\tweak circled-tip ##t " : "";

    /// <summary>
    /// Reads off the page which hairpins it ended in ANOTHER voice of their staff
    /// (<see cref="Svg.Model.HairpinItem.EndVoiceIndex"/> — at that voice's level, or where its
    /// hairpin begins), and where the hairpin's own voice stands at that moment: the item that
    /// begins there takes the stop (<see cref="HairpinStopOn"/>), the item sounding through it
    /// takes it that far in (<see cref="HairpinStopInside"/>).
    /// </summary>
    /// <remarks>
    /// LilyPond pairs a hairpin in its own Voice, so the twin of such a book had a hairpin
    /// nothing ended: "unterminated crescendo", and none drawn, where the page draws one
    /// (Lab sessions/p1403/hp t1, t4, t7). The stop is what the page's picture is measured
    /// against (HairpinItem.MetInAnotherVoice's remarks: the twin with <c>\!</c> by hand).
    /// By written source position, as <see cref="CollectNiente"/>'s.
    /// LILYPOND-REF: lily/dynamic-engraver.cc:197-211 Dynamic_engraver::finalize — the warning, in one Voice's engraver.
    /// </remarks>
    private void CollectHairpinsEndedInAnotherVoice(SyntaxTree tree, RenderDeclarationSyntax? render)
    {
        if (render == null)
            return;
        if (!tree.GetRoot().DescendantNodes<DynamicSyntax>().Any(d => d.DynamicToken.Text is "cresc" or "decresc" or "dim"))
            return;
        if (PageModel(tree, render) is not { } score)
            return;
        var staves = score.StaffGroups.SelectMany(g => g.Staves).ToList();
        foreach (var h in Svg.Layout.HairpinEngraver.DetectHairpins(score.MusicMarks, score.Dynamics,
                     Svg.Collector.SectionPlays.For(score)))
        {
            if (h.EndVoiceIndex == h.VoiceIndex || h.StaffIndex < 0 || h.StaffIndex >= staves.Count)
                continue;
            var voices = staves[h.StaffIndex].Voices;
            if (h.VoiceIndex >= voices.Length || h.EndVoiceIndex >= voices.Length)
                continue;
            var own = voices[h.VoiceIndex].Measures;
            var ending = voices[h.EndVoiceIndex].Measures;
            int m = h.EndMeasureIndex;
            if (m < 0 || m >= own.Length || m >= ending.Length)
                continue;
            var endOnset = Svg.Layout.LayoutUtilities.ItemOnset(ending[m], h.EndItemIndex);
            var onset = Semantics.Fraction.Zero;
            foreach (var item in own[m].Items)
            {
                if (item.GraceTime)
                    continue;
                var next = onset + item.Duration;
                if (onset == endOnset)
                {
                    _shared.HairpinStopsOn.Add(item.SourcePosition);
                    break;
                }
                if (onset < endOnset && endOnset < next)
                {
                    _shared.HairpinStopsInside[item.SourcePosition] = endOnset - onset;
                    break;
                }
                onset = next;
            }
        }
    }

    /// <summary><c>\!</c> on the note the page ends another voice's-ended hairpin at
    /// (<see cref="CollectHairpinsEndedInAnotherVoice"/>), or nothing.</summary>
    /// <remarks>LILYPOND-REF: ly/declarations-init.ly:86 — "\\!" = make-span-event 'CrescendoEvent STOP.</remarks>
    private string HairpinStopOn(SyntaxNode host)
        => _shared.HairpinStopsOn.Contains(host.SourceStart) ? "\\!" : "";

    /// <summary>The same stop for a note that sounds THROUGH the moment: <c>\after</c> the time
    /// from the note's start, written before it.</summary>
    /// <remarks>LILYPOND-REF: ly/music-functions-init.ly after = #(define-music-function (delta ev mus) (ly:duration? ly:music? ly:music?) — the event that far into the music.</remarks>
    private string HairpinStopInside(SyntaxNode host)
    {
        if (!_shared.HairpinStopsInside.TryGetValue(host.SourceStart, out var delta))
            return "";
        // Inside a tuplet LilyPond scales the delta with the music, so it is written unscaled.
        for (var up = host.Parent; up != null; up = up.Parent)
            if (up is TupletExpressionSyntax t
                && int.TryParse(t.Numerator.Text, out int n) && int.TryParse(t.Denominator.Text, out int d) && d > 0)
                delta = delta * new Semantics.Fraction(n, d);
        return "\\after 1*" + delta.Numerator + "/" + delta.Denominator + " \\! ";
    }
}
