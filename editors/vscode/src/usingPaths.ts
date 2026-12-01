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

/** The `using` paths of a text (usingLinks.ts): each path's place inside its quotes, and the path. Top level only, as
 *  the parser allows one: at a line's start, spaces before it at most. */
export function usingPaths(text: string): { start: number; end: number; path: string }[] {
    const out: { start: number; end: number; path: string }[] = [];
    const re = /^[ \t]*using[ \t]+"([^"\r\n]*)"/gm;
    for (let m = re.exec(text); m; m = re.exec(text)) {
        const start = m.index + m[0].length - m[1].length - 1;
        out.push({ start, end: start + m[1].length, path: m[1] });
    }
    return out;
}
