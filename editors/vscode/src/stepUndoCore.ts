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

// When a step's edit begins an undo step of its own (stepUndo.ts): no vscode here.

/** The longest gap between two presses of a held key (ms): Windows' keyboard waits about 500 ms before it repeats (its
 *  default "repeat delay"), then repeats every 30 ms or so. Two presses closer than this are one press held. */
export const HELD_GAP_MS = 600;

/** The last step's edit: the document, its version after the edit, and when its key was pressed. */
export interface LastStep { uri: string; version: number; pressedAt: number }

/** Whether a step's edit opens an undo step: unless it follows the last step's at once (its key held), on the text that
 *  step left (nothing typed or undone between). */
export function opensUndoStep(last: LastStep | undefined, uri: string, version: number, pressedAt: number): boolean {
    return !last || last.uri !== uri || last.version !== version || pressedAt - last.pressedAt > HELD_GAP_MS;
}
