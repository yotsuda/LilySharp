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

// "Write a Song over These Chords…" (docs/song-over-chords-design.md): a sung part — melody, words
// and the line that sings them — added by Copilot's chat to the score that is there. The second
// step of the way from a song to a dance (Shosa's, 2026-11-26): a score with chords and no voice,
// read from a recording or written, gets a song, the recording playing under it. What the chat is
// asked and the guide it reads are made here, apart from VS Code.

/** The name the new part takes: `vocal`, or `vocal2`… where the score has one. */
export function songPartName(text: string): string {
    return freeName(text, 'vocal', /\bpart\s+([A-Za-z_][A-Za-z0-9_]*)/g);
}

/** The name its words take: `words`, or `songWords`… where the score has a track of that name. */
export function songWordsName(text: string): string {
    return freeName(text, 'words', /\blyrics(?:@[A-Za-z]+)*\s+([A-Za-z_][A-Za-z0-9_]*)/g, 'songWords');
}

function freeName(text: string, first: string, declared: RegExp, second?: string): string {
    const taken = new Set([...stripComments(text).matchAll(declared)].map(m => m[1]));
    if (!taken.has(first)) { return first; }
    const base = second ?? first;
    if (second && !taken.has(second)) { return second; }
    for (let n = 2; ; n++) {
        if (!taken.has(`${base}${n}`)) { return `${base}${n}`; }
    }
}

function stripComments(text: string): string {
    return text.replace(/\/\/[^\n]*/g, '');
}

/** Whether the score names chords (a `chords NAME { … }` row in a section). A score without them
 *  is asked of all the same — the chat reads the harmony its parts play — and told so. */
export function namesChords(text: string): boolean {
    return /\bchords\s+[A-Za-z_][A-Za-z0-9_]*\s*\{/.test(stripComments(text));
}

/** What the chat is handed: the score, the names to use, where the guide is, and the musician's
 *  request — or, with none, that the AI chooses. */
export function songRequest(file: string, part: string, words: string, request: string, chords: boolean): string {
    const asked = request.trim();
    return `Write a song over the ${chords ? 'chords' : 'harmony'} of the Lily# score ${file}: add a sung part to THIS file — its melody, `
        + 'its words and the line that sings them — over the music that is there, which stays as it is.\n'
        + `Name the part \`${part}\` and its words \`${words}\`.\n`
        + 'First read how: lilysharp_readGuide, topic "song".\n'
        + (asked.length > 0 ? `The request: ${asked}` : 'No request was given: choose the song yourself, in the language of the score\'s title.');
}
