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

// A voice sung for a .lys's preview, told to the exports' onDidChangeStems (stems.ts listens, singing.ts tells): apart from
// both, as stems.ts reads singing.ts.

import type * as vscode from 'vscode';

let voiceSung: ((lys: vscode.Uri) => void) | undefined;

/** Who hears that a voice of a .lys was sung (stemsApi): one listener, undefined to stop. */
export function onVoiceSung(listener: ((lys: vscode.Uri) => void) | undefined): void { voiceSung = listener; }

/** A voice of `lys` was sung for its preview — not taken from the engine's cache: its stems have it now (Suonatore's request,
 *  2026-12-02). A caller's renderStems then takes it from the cache — nothing is sung again for it, nothing told again. */
export function tellVoiceSung(lys: vscode.Uri): void { voiceSung?.(lys); }
