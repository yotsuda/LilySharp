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

// "Arrange an Accompaniment…" (docs/accompaniment-design.md): accompanying parts written by Copilot's
// chat from a score's chords, into the score that is there, to play in place of the recording it was
// read from. The fourth step of the way from a song to a dance (Shosa's, 2026-11-26). What the chat
// is asked, the guide it reads, and what an accepted change did, are made here, apart from VS Code.

/** The parts a score declares (`part NAME`), in order; comments do not count. */
export function declaredParts(text: string): string[] {
    return [...text.replace(/\/\/[^\n]*/g, '').matchAll(/(?:^|\n)\s*part\s+([A-Za-z_][A-Za-z0-9_-]*)/g)].map(m => m[1]);
}

/** The parts `after` declares that `before` did not: what an accepted arrangement added. */
export function addedParts(before: string, after: string): string[] {
    const had = new Set(declaredParts(before));
    return declaredParts(after).filter(p => !had.has(p));
}

/** What the chat is handed: the score, the parts it has (they stay), whether a recording plays
 *  under it, where the guide is, and the musician's request — or, with none, the default band. */
export function accompanimentRequest(file: string, parts: readonly string[], request: string, chords: boolean, recording: boolean): string {
    const asked = request.trim();
    return `Arrange an accompaniment for the Lily# score ${file}: add accompanying parts to THIS file, written from its `
        + `${chords ? 'chords' : 'harmony'}, over the music that is there, which stays as it is.\n`
        + (parts.length > 0 ? `The parts it has stay as they are: ${parts.join(', ')}. Add only the instruments it does not have.\n` : '')
        + (recording ? 'The score was read from a recording: the accompaniment plays in its place, on its bars.\n' : '')
        + 'First read how: lilysharp_readGuide, topic "accompaniment".\n'
        + (asked.length > 0 ? `The request: ${asked}`
            : 'No request was given: a band (piano, bass and drums), in the style the score\'s tempo, chords and title suggest.');
}

/** What is said once an arrangement is accepted over a score whose recording is now silent. */
export function silencedMessage(fileName: string): string {
    return `Lily#: ${fileName} has its own accompaniment now, so its recording is silent — its bars still time the music. `
        + 'Turn it on again in the preview\'s mixer (Audio), or here.';
}

/** That message's button (the mixer's group is Audio: the button says the same word). */
export const PLAY_RECORDING_TOO = 'Play the Audio Too';
