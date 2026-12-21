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
using LilySharp.Core.Svg.Model;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Records the manual beam brackets <see cref="BeamDetector"/> discards: a <c>[</c> that is
/// never closed, and a <c>]</c> read with none open. Neither is a parse error and neither
/// leaves the score bare — the notes simply fall back to AUTOMATIC beaming — so until this
/// existed the engraved grouping could differ from the written one without a word.
/// </summary>
/// <remarks>
/// <para>
/// THE PAIRING RULE IS THE DETECTOR'S, not a second opinion about it: both step through
/// <see cref="BeamPairing"/> — one beam open at a time, a <c>[</c> while one is open dropped
/// (reported here as nested), a <c>]</c> with none open dropped — so a bracket reported here
/// is exactly a bracket the detector built no group from.
/// </para>
/// <para>
/// The scan is PER VOICE for the same reason the slur scan is: the detector matches within one
/// voice's measures, so a <c>[</c> still open when a voice ends never pairs with anything.
/// </para>
/// <para>
/// MEASURED, on a bar where the manual grouping and the automatic one differ
/// (<c>c8[ d8 e8 f8 g8] a8 b8 c8</c> in 4/4 — five beamed, which automatic beaming never
/// produces): the closed form engraves its five-note beam; drop either bracket and the output
/// is byte-identical to the same notes with no bracket at all. So the loss is the grouping,
/// not the beam, and the message says that rather than borrowing the slur's "nothing is
/// drawn".
/// </para>
/// </remarks>
internal static class BeamPairingScanner
{
    public static void Scan(Voice voice, List<UnpairedBeamWarning> sink)
    {
        // Source position of the '[' still looking for a ']': one at a time (BeamPairing).
        int? open = null;
        var measures = voice.Measures;
        for (int mi = 0; mi < measures.Length; mi++)
        {
            var items = measures[mi].Items;
            for (int ii = 0; ii < items.Length; ii++)
            {
                if (!TryGetBeamFlags(items[ii], out bool hasStart, out bool hasEnd))
                    continue;
                int at = items[ii].SourcePosition;
                switch (BeamPairing.Step(open != null, hasStart, hasEnd))
                {
                    case BeamPairing.Action.Open:
                        open = at;
                        break;
                    // A note carrying BOTH (`c8[]`) opens before it closes, the order the
                    // detector reads its markers in — so its ']' closes its own '[': a group of
                    // one note, which beams nothing. It was accepted in silence (found 2026-11-13,
                    // grammar evaluation 3: a writer took `c8[]` for "this note alone, unbeamed"
                    // and the note was beamed to its neighbours all the same).
                    case BeamPairing.Action.OpenAndClose:
                        sink.Add(new UnpairedBeamWarning(at, IsOpen: true, IsEmpty: true));
                        break;
                    case BeamPairing.Action.Close:
                        open = null;
                        break;
                    case BeamPairing.Action.NestedOpen:
                        sink.Add(new UnpairedBeamWarning(at, IsOpen: true, IsNested: true));
                        break;
                    case BeamPairing.Action.NestedOpenAndClose:
                        sink.Add(new UnpairedBeamWarning(at, IsOpen: true, IsNested: true));
                        open = null;
                        break;
                    case BeamPairing.Action.UnpairedClose:
                        sink.Add(new UnpairedBeamWarning(at, IsOpen: false));
                        break;
                }
            }
        }

        // A '[' still open when the voice ends builds no group.
        if (open is int position)
            sink.Add(new UnpairedBeamWarning(position, IsOpen: true));
    }

    /// <summary>Notes, chords and RESTS carry beam brackets; everything else is transparent
    /// to the scan, exactly as it is to the detector's marker collection.</summary>
    /// <remarks>
    /// ⚠️ Rests were transparent here until 2026-09-07, so <c>r16[ c a ]</c> paired the
    /// writer's <c>]</c> against nothing and reported LYS4016 while discarding the group.
    /// LilyPond beams a rest's stem like any other (see <see cref="RestItem.HasBeamStart"/>);
    /// a SPACER is still transparent, since it occupies no column to hang a stem on.
    /// </remarks>
    private static bool TryGetBeamFlags(MusicItem item, out bool hasStart, out bool hasEnd)
    {
        switch (item)
        {
            case NoteItem n:
                hasStart = n.HasBeamStart;
                hasEnd = n.HasBeamEnd;
                return true;
            case ChordItem c:
                hasStart = c.HasBeamStart;
                hasEnd = c.HasBeamEnd;
                return true;
            case RestItem { IsSpacer: false } r:
                hasStart = r.HasBeamStart;
                hasEnd = r.HasBeamEnd;
                return true;
            default:
                hasStart = hasEnd = false;
                return false;
        }
    }
}
