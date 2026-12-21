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

// The MCP server's own place (docs/ai-tools-design.md §1, owner's decision 2026-12-08): the extension's
// server folder copied to %LOCALAPPDATA%\LilySharp\mcp and registered from there, as Soro's, Shosa's
// and Kakiwari's are. A Claude Code that is open runs the server it started with and holds its files;
// were they the extension's, VS Code could not move the extension's folder to update it ("Please
// restart VS Code before reinstalling" — Shosa's report the same day). No `vscode` here: the program
// VS Code runs when the extension is uninstalled (uninstall.ts) uses it too.

import { execFile } from 'child_process';
import * as fs from 'fs';
import * as path from 'path';
import { cmdShimArg, findOnPath } from './aiSetupCore';

/** The file in the place that says which server it was copied from: copied again when that changes. */
const COPIED_FROM = '.copied-from';
const isAside = (name: string) => /\.old-\d+$/.test(name);
export const stamp = (): string => new Date().toISOString().replace(/\D/g, '').slice(0, 14);

/** What says a server folder apart from another: its folder and its program's size and time. */
function sourceMark(source: string, exeName: string): string {
    const s = fs.statSync(path.join(source, exeName));
    return `${source}|${s.size}|${Math.round(s.mtimeMs)}`;
}

/**
 * Makes `to` hold what `from` holds: its files copied over; a file in use there is renamed
 * `*.old-<stamp>` first (Windows will not write over it, but lets it be renamed), and old ones nothing
 * holds now are deleted. What `from` does not hold is taken away: the place is the server's alone.
 */
export function copyAside(from: string, to: string, when: string): void {
    fs.mkdirSync(to, { recursive: true });
    for (const entry of fs.readdirSync(to, { withFileTypes: true })) {
        if (entry.isFile() && isAside(entry.name)) {
            try { fs.unlinkSync(path.join(to, entry.name)); } catch { /* still held: next time */ }
        }
    }
    for (const entry of fs.readdirSync(from, { withFileTypes: true })) {
        const source = path.join(from, entry.name);
        const target = path.join(to, entry.name);
        if (entry.isDirectory()) { copyAside(source, target, when); continue; }
        try {
            fs.copyFileSync(source, target);
        } catch {
            fs.renameSync(target, `${target}.old-${when}`);
            fs.copyFileSync(source, target);
        }
    }
    for (const name of left(from, to)) {
        const gone = path.join(to, name);
        try {
            fs.rmSync(gone, { recursive: true, force: true });
        } catch {
            try { fs.renameSync(gone, `${gone}.old-${when}`); } catch { /* held, and not to be renamed: next time */ }
        }
    }
}

/** What `to` holds that `from` does not (but what was renamed aside, and the mark): to be taken away. */
export function left(from: string, to: string): string[] {
    if (!fs.existsSync(to)) { return []; }
    const kept = new Set(fs.readdirSync(from));
    return fs.readdirSync(to).filter(name => !kept.has(name) && !isAside(name) && name !== COPIED_FROM);
}

/**
 * The server put in its place, copied there when it is not there or was copied from another server
 * (another version of the extension). Returns the program in the place.
 */
export function placeServer(source: string, target: string, exeName: string): string {
    const exe = path.join(target, exeName);
    const mark = sourceMark(source, exeName);
    const markFile = path.join(target, COPIED_FROM);
    const copied = fs.existsSync(markFile) ? fs.readFileSync(markFile, 'utf8') : undefined;
    if (!fs.existsSync(exe) || copied !== mark || left(source, target).length > 0) {
        copyAside(source, target, stamp());
        fs.writeFileSync(markFile, mark);
    }
    return exe;
}

/** The place deleted a file at a time: what a Claude Code still runs stays (Windows), and goes with the next removal.
 *  (Not one rmSync of the folder: it stopped at the first file held and left every file after it — seen 2026-12-13.) */
export function removePlace(target: string): void {
    let entries: fs.Dirent[];
    try { entries = fs.readdirSync(target, { withFileTypes: true }); } catch { return; }
    for (const entry of entries) {
        const p = path.join(target, entry.name);
        if (entry.isDirectory()) { removePlace(p); continue; }
        try { fs.unlinkSync(p); } catch { /* held by a Claude Code that runs it */ }
    }
    try { fs.rmdirSync(target); } catch { /* not empty: something in it is held */ }
}

/** Runs Claude Code's command: whether it succeeded, and what it said (its error's first line when it failed). */
export function runClaude(args: string[]): Promise<{ ok: boolean; text: string }> {
    const answer = (resolve: (r: { ok: boolean; text: string }) => void) =>
        (error: Error | null, stdout: string, stderr: string) => resolve(error
            ? { ok: false, text: (stderr.trim() || error.message).split(/\r?\n/)[0] }
            : { ok: true, text: stdout });
    if (process.platform !== 'win32') {
        return new Promise(resolve => execFile('claude', args, { timeout: 30000 }, answer(resolve)));
    }
    // Windows: no shell for a program (the native installer's claude.exe); a batch shim (npm's
    // claude.cmd) needs cmd.exe, and gets its arguments escaped for it (cmdShimArg) — a path with
    // `&` or `%NAME%` in it went to cmd as written (external review 2026-12-21, item 27).
    const found = findOnPath('claude', process.env.PATH ?? '', process.env.PATHEXT ?? '.COM;.EXE;.BAT;.CMD', f => fs.existsSync(f));
    if (!found) { return Promise.resolve({ ok: false, text: 'the claude command was not found' }); }
    if (!/\.(cmd|bat)$/i.test(found)) {
        return new Promise(resolve => execFile(found, args, { timeout: 30000, windowsHide: true }, answer(resolve)));
    }
    const line = [found.replace(/([()\][%!^"`<>&|;, *?])/g, '^$1'), ...args.map(cmdShimArg)].join(' ');
    return new Promise(resolve => execFile(process.env.ComSpec ?? 'cmd.exe', ['/d', '/s', '/c', `"${line}"`],
        { timeout: 30000, windowsHide: true, windowsVerbatimArguments: true }, answer(resolve)));
}
