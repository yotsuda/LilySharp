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

// Install the MCP Server for Claude Code (docs/ai-tools-design.md §1): Lily#'s tools — the guides, reading a
// score and its chords, the voicings a player can hold, the review, a new piece's name and draft, writing
// a score, the singing voices — for Claude Code, through the bundled lysc's MCP server. Registered again by itself when a new version of the extension brings another lysc.

import * as vscode from 'vscode';
import { execFile } from 'child_process';
import { claudeAddLine, claudeMcpArgs, mcpServerLine, needsRegisteringAgain, shellArg } from './aiSetupCore';

/** The lysc registered with Claude Code, kept to register it again when the extension's moves. */
const REGISTERED = 'lilysharp.claudeCodeLysc';

interface AiSetupDeps {
    lysc: () => string | undefined;
    output: vscode.OutputChannel;
}

export function registerAiSetup(context: vscode.ExtensionContext, deps: AiSetupDeps): void {
    context.subscriptions.push(vscode.commands.registerCommand('lilysharp.installMcpServer', () => install(context, deps)));
    const lysc = deps.lysc();
    if (needsRegisteringAgain(context.globalState.get<string>(REGISTERED), lysc)) {
        void register(lysc!).then(failure => {
            if (failure === undefined) {
                void context.globalState.update(REGISTERED, lysc);
                deps.output.appendLine(`Lily#'s MCP server installed again for Claude Code: ${mcpServerLine(lysc!)}`);
            } else {
                deps.output.appendLine(`Lily#'s MCP server could not be installed again for Claude Code: ${failure}`);
            }
        });
    }
}

async function install(context: vscode.ExtensionContext, deps: AiSetupDeps): Promise<void> {
    const lysc = deps.lysc();
    if (!lysc) {
        void vscode.window.showErrorMessage('Lily#: this build has no lysc, which runs the MCP server.');
        return;
    }
    const failure = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Lily#: installing the MCP server for Claude Code…' },
        () => register(lysc));
    if (failure !== undefined) {
        deps.output.appendLine(`Install the MCP Server for Claude Code: ${failure}`);
        const copy = 'Copy the Command';
        const picked = await vscode.window.showWarningMessage(
            `Lily#: Claude Code's command (claude) did not install the MCP server (${failure}). Run this in a terminal instead.`, copy);
        if (picked === copy) { await vscode.env.clipboard.writeText(claudeAddLine(lysc)); }
        return;
    }
    await context.globalState.update(REGISTERED, lysc);
    const copy = 'Copy the Server Command';
    const picked = await vscode.window.showInformationMessage(
        'Lily#: the MCP server is installed for Claude Code — a new Claude Code session has Lily#\'s tools. '
        + 'Another AI app takes it as a stdio MCP server run by this command.', copy);
    if (picked === copy) { await vscode.env.clipboard.writeText(mcpServerLine(lysc)); }
}

/** Registers the server with Claude Code; undefined when done, else what went wrong. */
async function register(lysc: string): Promise<string | undefined> {
    const args = claudeMcpArgs(lysc);
    await run(args.remove);   // none there yet is no failure
    return run(args.add);
}

/** Runs Claude Code's command; undefined when it succeeded, else what it said. */
function run(args: string[]): Promise<string | undefined> {
    // On Windows `claude` may be a .cmd shim, found through the shell.
    const shell = process.platform === 'win32';
    return new Promise(resolve => execFile('claude', shell ? args.map(shellArg) : args, { shell, timeout: 30000, windowsHide: true },
        (error, _stdout, stderr) => resolve(error ? (stderr.trim() || error.message).split(/\r?\n/)[0] : undefined)));
}
