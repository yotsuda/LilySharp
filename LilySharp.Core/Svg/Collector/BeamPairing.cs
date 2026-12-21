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

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// How a voice's manual beam brackets pair, one item at a time: ONE beam is open at a time.
/// The detector's two passes (<see cref="BeamDetector"/>) and the warning scan
/// (<see cref="BeamPairingScanner"/>) all step through this, so what is drawn and what is
/// said cannot disagree.
/// </summary>
/// <remarks>
/// <para>
/// LILYPOND-REF: lily/beam-engraver.cc:120-143 process_music — a <c>[</c> while a beam is
/// running warns "already have a beam" and is dropped; :178-191 stop_translation_timestep —
/// a <c>]</c> ends the running beam at its note, even on the note whose <c>[</c> was dropped;
/// a <c>]</c> with no beam running ends nothing. So <c>c8[ d[ e] f]</c> beams c to e.
/// </para>
/// <para>
/// Until the external review of 2026-12-21 (item 19) the per-measure pass kept one open
/// bracket and let the second overwrite it (d to e beamed, c left out), the cross-measure pass
/// paired brackets with a stack (inner with inner, outer with outer — two groups over the same
/// notes), and the warning scan, also a stack, said nothing.
/// </para>
/// </remarks>
internal static class BeamPairing
{
    /// <summary>What one item's brackets do.</summary>
    public enum Action
    {
        /// <summary>No bracket, or only what changes nothing.</summary>
        None,
        /// <summary>A <c>[</c> with none open: a beam starts here.</summary>
        Open,
        /// <summary><c>[]</c> on one note with none open: a beam of that note alone.</summary>
        OpenAndClose,
        /// <summary>A <c>]</c> with a beam open: it ends here.</summary>
        Close,
        /// <summary>A <c>[</c> with a beam open: dropped.</summary>
        NestedOpen,
        /// <summary><c>[]</c> with a beam open: the <c>[</c> is dropped, the <c>]</c> ends the
        /// open beam here.</summary>
        NestedOpenAndClose,
        /// <summary>A <c>]</c> with none open: it ends nothing.</summary>
        UnpairedClose,
    }

    /// <summary>The action of an item carrying <paramref name="hasStart"/> /
    /// <paramref name="hasEnd"/>, with a beam <paramref name="open"/> or not.</summary>
    public static Action Step(bool open, bool hasStart, bool hasEnd) => (open, hasStart, hasEnd) switch
    {
        (false, true, false) => Action.Open,
        (false, true, true) => Action.OpenAndClose,
        (false, false, true) => Action.UnpairedClose,
        (true, true, false) => Action.NestedOpen,
        (true, true, true) => Action.NestedOpenAndClose,
        (true, false, true) => Action.Close,
        _ => Action.None,
    };
}
