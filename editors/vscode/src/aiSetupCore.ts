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

// Lily#'s tools for other LLMs (docs/ai-tools-design.md §1): the bundled lysc serves them as an MCP
// server (`lysc mcp`), registered with Claude Code at the user's level. What is run and said is made
// here, apart from VS Code.

import * as path from 'path';

/** The MCP server's name in an AI app's list. */
export const MCP_NAME = 'lilysharp';

/** Claude Code's commands: the old registration taken away (a path of another version), then this one. */
export function claudeMcpArgs(lysc: string): { remove: string[]; add: string[] } {
    return {
        remove: ['mcp', 'remove', '--scope', 'user', MCP_NAME],
        add: ['mcp', 'add', '--scope', 'user', MCP_NAME, '--', lysc, 'mcp'],
    };
}

/** An argument as a shell reads it: quoted where it holds a space or a quote. */
export function shellArg(arg: string): string {
    return /[\s"]/.test(arg) ? `"${arg.replace(/"/g, '\\"')}"` : arg;
}

/**
 * An argument for `cmd.exe /d /s /c "…"` running a batch shim (`claude.cmd`): quoted as a program
 * reads it, then every character cmd treats as its own escaped with `^` — twice, since cmd reads the
 * line once and the shim reads `%*` again. The rule cross-spawn uses (lib/util/escape.js). Until
 * the external review of 2026-12-21 (item 27) only a space or a quote was quoted, so `&` in a path
 * ended the command there and `%NAME%` was expanded.
 */
export function cmdShimArg(arg: string): string {
    let quoted = arg.replace(/(\\*)"/g, '$1$1\\"').replace(/(\\*)$/, '$1$1');
    quoted = `"${quoted}"`;
    const meta = /([()\][%!^"`<>&|;, *?])/g;
    return quoted.replace(meta, '^$1').replace(meta, '^$1');
}

/**
 * Where `name` is found on `pathVar` as Windows finds a command: each folder in order, each
 * extension of `pathExt` in order; undefined when nowhere. `exists` is asked of each candidate.
 */
export function findOnPath(name: string, pathVar: string, pathExt: string, exists: (file: string) => boolean): string | undefined {
    const exts = pathExt.split(';').filter(e => e.length > 0);
    for (const dir of pathVar.split(';').filter(d => d.length > 0)) {
        for (const ext of exts) {
            const file = path.win32.join(dir.replace(/^"(.*)"$/, '$1'), name + ext.toLowerCase());
            if (exists(file)) { return file; }
        }
    }
    return undefined;
}

/** The line to register the server with Claude Code by hand, where its command is not found. */
export function claudeAddLine(lysc: string): string {
    return ['claude', ...claudeMcpArgs(lysc).add].map(shellArg).join(' ');
}

/** The line another AI app registers as a stdio MCP server. */
export function mcpServerLine(lysc: string): string {
    return `${shellArg(lysc)} mcp`;
}

/** Claude Code's command to take the server off its list, by hand. */
export function claudeRemoveLine(): string {
    return ['claude', ...claudeMcpArgs('').remove].join(' ');
}

/** The program `claude mcp get` says the server runs (its `Command:` line), or undefined. */
export function registeredCommand(said: string): string | undefined {
    const m = /^\s*Command:\s*(.+?)\s*$/m.exec(said);
    return m ? m[1] : undefined;
}

/**
 * The server's own place, where the extension's server folder is copied and registered from
 * (mcpServerPlace.ts): %LOCALAPPDATA%\LilySharp\mcp, beside tools/Deploy-Lsp.ps1's mcp-dev.
 */
export function mcpPlace(localAppData: string | undefined, home: string, platform: string): string {
    const base = localAppData ?? path.join(home, platform === 'darwin' ? 'Library/Application Support' : '.local/share');
    return path.join(base, 'LilySharp', 'mcp');
}

/** Two paths of the same file, as Windows compares them. */
export function samePath(a: string, b: string): boolean {
    const norm = (p: string) => p.replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();
    return norm(a) === norm(b);
}

/**
 * What becomes of the registration found at a start: `keep` — it is the place's (copied again when an
 * update brought another server); `move` — it is a lysc inside one of this extension's folders, as
 * versions before the place registered (the folders are named by their version, side by side in VS
 * Code's extensions folder: `prefix` is this one's name up to its version, `yotsuda.lilysharp-`), so
 * the place is registered instead; `leave` — anything else (a build of one's own, Deploy-Lsp's copy).
 */
export function registrationPlan(registered: string | undefined, placed: string, extensionsDir: string, prefix: string): 'keep' | 'move' | 'leave' {
    if (registered === undefined) { return 'leave'; }
    if (samePath(registered, placed)) { return 'keep'; }
    const norm = (p: string) => p.replace(/\\/g, '/').toLowerCase();
    const dir = norm(extensionsDir).replace(/\/+$/, '') + '/';
    return norm(registered).startsWith(dir + prefix.toLowerCase()) ? 'move' : 'leave';
}

/** What is remembered of Claude Code, for this user on this machine (the same keys as Soro's and Kakiwari's). */
export const REGISTERED = 'mcp.claudeCode.registered';
export const ASKED = 'mcp.claudeCode.asked';
/** The lysc registered (the place's, or one of one's own). */
export const REGISTERED_LYSC = 'mcp.claudeCode.lysc';

/** Whether the question is to be asked: never answered, or put off in another version than this one. */
export function mayAsk(asked: string | undefined, version: string): boolean {
    return asked !== 'never' && asked !== version;
}
