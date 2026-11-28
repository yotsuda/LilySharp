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

// The mixer's writes into the text, in order (docs/mix-engine-design.md §4.10): a fader or a pan
// writes its number while it is dragged (owner's request 2026-11-28 — "the numbers spin in the
// text"), and each write is a question to the server and an edit of the document. One write at a
// time; of the steps of a drag that wait, only the last is written — the text is never further
// behind the hand than one write — and a whole drag is one step of Undo. No vscode in here: the
// extension does the asking and the editing.

/** A write the page asked for (`mixEdit`). `live`: a step of a drag — the hand is still on it. */
export interface MixWrite {
    action?: string; kind?: string; track?: string;
    volume?: number | null; pan?: number | null; mixName?: string | null;
    strips?: unknown; live?: boolean;
}

/** Whether a write sets a line's value (the page's `set`; `use`, `save` and `switch` are the buttons'). */
function sets(w: MixWrite): boolean { return w.action !== 'use' && w.action !== 'save' && w.action !== 'switch'; }

/** Whether two writes set the same number: the same line of the same mix, its volume or its pan. */
export function sameMixNumber(a: MixWrite, b: MixWrite): boolean {
    return sets(a) && sets(b)
        && (a.kind ?? '') === (b.kind ?? '') && (a.track ?? '') === (b.track ?? '') && (a.mixName ?? null) === (b.mixName ?? null)
        && (typeof a.volume === 'number') === (typeof b.volume === 'number')
        && (typeof a.pan === 'number') === (typeof b.pan === 'number');
}

/**
 * `write` among the writes that wait: a drag's step still waiting gives way to a later write of
 * the same number (its next step, or the value it is let go at); everything else waits its turn.
 * A write that is not a drag's step — a fader let go, Use in This Score, Save — is never dropped.
 */
export function queueMixWrite(waiting: MixWrite[], write: MixWrite): void {
    const last = waiting[waiting.length - 1];
    if (last && last.live === true && sameMixNumber(last, write)) { waiting[waiting.length - 1] = write; }
    else { waiting.push(write); }
}

/**
 * The undo stops of a write's edit, so that a drag is ONE step of Undo: its first step opens the
 * step (a stop before, none after), the steps that follow join it, and the value it is let go at
 * closes it. A write with no drag before it is a step of its own.
 * `dragOpen`: a drag's steps were written and not yet closed. Returns the stops and the new state.
 */
export function mixUndoStops(dragOpen: boolean, live: boolean): { undoStopBefore: boolean; undoStopAfter: boolean; dragOpen: boolean } {
    return { undoStopBefore: !dragOpen, undoStopAfter: !live, dragOpen: live };
}
