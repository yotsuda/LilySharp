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

// A held step key is one undo step (owner's request 2026-12-04: "a tempo spun with the key held put every value in the
// history — only the value where the key is let go"; and a note's pitch, a chord diagram, any value the keys step). The
// editor does not say when a key is let go; a held key repeats its command every 30 ms or so after a first wait of about half
// a second, so a step pressed within HELD_GAP_MS of the last one, on the text that one left, carries on its undo step, and
// the step is closed once the presses stop.

import * as vscode from 'vscode';
import { opensUndoStep, HELD_GAP_MS, type LastStep } from './stepUndoCore';

class StepUndo {
    private last: LastStep | undefined;
    private closer: NodeJS.Timeout | undefined;

    /** The undo stops for a step's edit pressed at `pressedAt`: a stop before it only when it begins a press, none after. */
    options(doc: vscode.TextDocument, pressedAt: number): { undoStopBefore: boolean; undoStopAfter: boolean } {
        return { undoStopBefore: opensUndoStep(this.last, doc.uri.toString(), doc.version, pressedAt), undoStopAfter: false };
    }

    /** The step's edit made: remembered, and its undo step closed once no press follows it. */
    edited(editor: vscode.TextEditor, pressedAt: number): void {
        const doc = editor.document;
        const last: LastStep = { uri: doc.uri.toString(), version: doc.version, pressedAt };
        this.last = last;
        if (this.closer) { clearTimeout(this.closer); }
        this.closer = setTimeout(() => {
            this.closer = undefined;
            // (an edit of nothing, for its stop after; not when the text was changed since — that change made its own)
            if (this.last === last && doc.version === last.version && !doc.isClosed) {
                void editor.edit(() => undefined, { undoStopBefore: false, undoStopAfter: true });
            }
        }, HELD_GAP_MS);
    }
}

/** The step keys' undo steps, one for every editor (one keyboard). */
export const stepUndo = new StepUndo();
