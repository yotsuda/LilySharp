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

/** The line to register the server with Claude Code by hand, where its command is not found. */
export function claudeAddLine(lysc: string): string {
    return ['claude', ...claudeMcpArgs(lysc).add].map(shellArg).join(' ');
}

/** The line another AI app registers as a stdio MCP server. */
export function mcpServerLine(lysc: string): string {
    return `${shellArg(lysc)} mcp`;
}

/** Whether the server is to be registered again: set up before, with a lysc that is not this one
 *  (the extension's folder is named by its version). */
export function needsRegisteringAgain(registered: string | undefined, lysc: string | undefined): boolean {
    return registered !== undefined && lysc !== undefined && registered !== lysc;
}
