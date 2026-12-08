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

// Lily#'s MCP server for Claude Code (docs/ai-tools-design.md §1): Lily#'s tools — the guides, reading a
// score and its chords, the voicings a player can hold, the review, a new piece's name and draft, writing
// a score, the singing voices — through the bundled lysc's MCP server. The same shape as Soro's, Shosa's
// and Kakiwari's: asked once, never added unasked (it would be in every Claude Code the user starts), run
// from a place of its own (mcpServerPlace.ts) kept current by itself once added, and taken off by a
// command or by uninstalling the extension (uninstall.ts).

import * as vscode from 'vscode';
import * as os from 'os';
import * as path from 'path';
import { spawn } from 'child_process';
import {
    ASKED, claudeAddLine, claudeMcpArgs, claudeRemoveLine, mayAsk, MCP_NAME, mcpPlace, mcpServerLine,
    REGISTERED, REGISTERED_LYSC, registeredCommand, registrationPlan,
} from './aiSetupCore';
import { placeServer, removePlace, runClaude as run } from './mcpServerPlace';

interface AiSetupDeps {
    lysc: () => string | undefined;
    output: vscode.OutputChannel;
}

export function registerAiSetup(context: vscode.ExtensionContext, deps: AiSetupDeps): void {
    context.subscriptions.push(
        vscode.commands.registerCommand('lilysharp.addMcpServer', () => add(context, deps)),
        vscode.commands.registerCommand('lilysharp.removeMcpServer', () => remove(context, deps)));
    // (five seconds on: the start is not kept waiting)
    const timer = setTimeout(() => { void offer(context, deps); }, 5000);
    context.subscriptions.push({ dispose: () => clearTimeout(timer) });
}

/** The server's own place, and the lysc in it. */
function place(): { target: string; exeName: string; placed: string } {
    const target = mcpPlace(process.env.LOCALAPPDATA, os.homedir(), process.platform);
    const exeName = process.platform === 'win32' ? 'lysc.exe' : 'lysc';
    return { target, exeName, placed: path.join(target, exeName) };
}

/** "Add the MCP Server to Claude Code": the server put in its place, and registered with Claude Code for the user. */
async function add(context: vscode.ExtensionContext, deps: AiSetupDeps): Promise<void> {
    const lysc = deps.lysc();
    if (!lysc) {
        void vscode.window.showErrorMessage('Lily#: this build has no lysc, which runs the MCP server.');
        return;
    }
    const { target, exeName } = place();
    let placed: string;
    try {
        placed = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Lily#: adding the MCP server…' },
            async () => placeServer(path.dirname(lysc), target, exeName));
    } catch (e) {
        deps.output.appendLine(`Add the MCP Server to Claude Code: could not copy it to ${target}: ${e}`);
        void vscode.window.showErrorMessage(`Lily#: could not add the MCP server: ${e}`);
        return;
    }
    // Started once before it is registered, as Soro's is: a server that does not start is registered for
    // nothing, and Claude Code says of it only that the connection was closed.
    const started = await starts(placed);
    if (started !== true) {
        deps.output.appendLine(`Add the MCP Server to Claude Code: the server does not start: ${started}`);
        void vscode.window.showErrorMessage(`Lily#: the MCP server is in ${target}, but it does not start, so it was not registered with Claude Code: ${started}`);
        return;
    }
    const failure = await register(placed);
    if (failure !== undefined) {
        deps.output.appendLine(`Add the MCP Server to Claude Code: ${failure}`);
        const line = claudeAddLine(placed);
        const copy = 'Copy the command';
        const picked = await vscode.window.showWarningMessage(
            `Lily#: the MCP server is in ${target}, but the claude command was not found. Register it by running this:\n${line}`, copy);
        if (picked === copy) { await vscode.env.clipboard.writeText(line); }
        return;
    }
    await remember(context, placed);
    // (for another AI app: the stdio server's command)
    deps.output.appendLine(`Lily#'s MCP server added to Claude Code: ${mcpServerLine(placed)}`);
    // (Soro's words. Not "/mcp and reconnect": a Claude Code already open does not list a server
    // added after it started — owner's trial 2026-12-08)
    void vscode.window.showInformationMessage(
        `Lily#: the MCP server is in ${target} and registered with Claude Code. A Claude Code started from now on uses it. Start one that is already open again.`);
}

/** "Remove the MCP Server from Claude Code": taken off Claude Code's list, and its place deleted; not asked about again. */
async function remove(context: vscode.ExtensionContext, deps: AiSetupDeps): Promise<void> {
    const said = await run(claudeMcpArgs('').remove);
    // (a file a running Claude Code still holds stays: the rest goes, and it goes with the next removal)
    removePlace(place().target);
    await context.globalState.update(REGISTERED, false);
    await context.globalState.update(REGISTERED_LYSC, undefined);
    await context.globalState.update(ASKED, 'never');
    if (said.ok) {
        void vscode.window.showInformationMessage('Lily#: the MCP server is removed from Claude Code. (A Claude Code that is open keeps it until it is started again.)');
        return;
    }
    deps.output.appendLine(`Remove the MCP Server from Claude Code: ${said.text}`);
    const line = claudeRemoveLine();
    const copy = 'Copy the command';
    const picked = await vscode.window.showWarningMessage(
        `Lily#: the MCP server's files are deleted, but Claude Code did not take it off its list (it was not on it, or the claude command was not found). To take it off, run this:\n${line}`, copy);
    if (picked === copy) { await vscode.env.clipboard.writeText(line); }
}

/**
 * When the extension starts: where the server is added already, its place brought up to this
 * version's server (without a word); else, for a user who has Claude Code and has not said, the
 * question whether to add it, once (put off, it is asked again after the next update; "Don't Ask
 * Again" is kept). What is remembered follows Claude Code's list: a server remembered as added that is
 * no longer on it is forgotten, and asked about as by one who never answered.
 */
async function offer(context: vscode.ExtensionContext, deps: AiSetupDeps): Promise<void> {
    // Not while the extension is being developed or tested: the question is for who installed it.
    if (context.extensionMode !== vscode.ExtensionMode.Production) { return; }
    const lysc = deps.lysc();
    if (!lysc) { return; }
    const registered = context.globalState.get<boolean>(REGISTERED) === true;
    const version = String(context.extension.packageJSON.version ?? '');
    if (!registered && !mayAsk(context.globalState.get<string>(ASKED), version)) { return; }

    // No Claude Code here (or not found now): nothing is asked, and nothing is concluded.
    if (!(await run(['--version'])).ok) { return; }
    const got = await run(['mcp', 'get', MCP_NAME]);
    if (got.ok) {
        // Registered before this was remembered (by hand, or by an earlier version): remembered now,
        // and kept current if it is the extension's own.
        const now = registeredCommand(got.text);
        if (!registered) {
            await context.globalState.update(REGISTERED, true);
            await context.globalState.update(REGISTERED_LYSC, now);
        }
        await keepCurrent(context, deps, lysc, now);
        return;
    }
    if (registered) {
        // Remembered as added, but taken off Claude Code's list from outside (`claude mcp remove` by
        // hand, Claude Code set up anew — owner's decision 2026-12-08): forgotten. Taken off by the
        // extension's own Remove command, it says "never" too, and is not asked about.
        await context.globalState.update(REGISTERED, false);
        await context.globalState.update(REGISTERED_LYSC, undefined);
        if (!mayAsk(context.globalState.get<string>(ASKED), version)) { return; }
    }

    const yes = 'Add', later = 'Not Now', never = 'Don\'t Ask Again';
    const picked = await vscode.window.showInformationMessage(
        'Lily#: add its MCP server to Claude Code? Claude Code can then write, read and check scores with Lily#\'s tools.', yes, later, never);
    if (picked === yes) { await add(context, deps); } else { await context.globalState.update(ASKED, picked === never ? 'never' : version); }
}

/**
 * The registration Claude Code has now, kept current: the place's is copied again when an update
 * brought another server; a lysc inside one of this extension's folders (as versions before the place
 * registered) is moved to the place and registered from there; any other is left as it is.
 */
async function keepCurrent(context: vscode.ExtensionContext, deps: AiSetupDeps, lysc: string, registeredNow: string | undefined): Promise<void> {
    const { target, exeName, placed } = place();
    const plan = registrationPlan(registeredNow, placed, path.dirname(context.extensionPath), `${context.extension.id}-`);
    if (plan === 'leave') { return; }
    try {
        placeServer(path.dirname(lysc), target, exeName);
    } catch (e) {
        deps.output.appendLine(`Lily#'s MCP server could not be brought up to this version in ${target}: ${e}`);
        return;
    }
    if (plan === 'keep') { return; }
    const started = await starts(placed);
    const failure = started === true ? await register(placed) : `it does not start: ${started}`;
    if (failure === undefined) {
        await remember(context, placed);
        deps.output.appendLine(`Lily#'s MCP server added again to Claude Code, from its own place: ${mcpServerLine(placed)}`);
    } else {
        deps.output.appendLine(`Lily#'s MCP server could not be added again to Claude Code from ${target}: ${failure}`);
    }
}

async function remember(context: vscode.ExtensionContext, lysc: string): Promise<void> {
    await context.globalState.update(REGISTERED, true);
    await context.globalState.update(REGISTERED_LYSC, lysc);
}

/** Registers the server with Claude Code; undefined when done, else what went wrong. */
async function register(lysc: string): Promise<string | undefined> {
    const args = claudeMcpArgs(lysc);
    await run(args.remove);   // none there yet is no failure
    const said = await run(args.add);
    return said.ok ? undefined : said.text;
}

/** Whether `lysc mcp` starts and answers an initialize: true, or what it said instead (its first lines). */
function starts(lysc: string): Promise<true | string> {
    return new Promise(resolve => {
        let said = '', over = false;
        const firstLines = () => said.split(/\r?\n/).filter(l => l.trim()).slice(0, 4).join(' ');
        const done = (result: true | string): void => {
            if (over) { return; }
            over = true; clearTimeout(timer);
            try { child.kill(); } catch { /* gone */ }
            resolve(result);
        };
        const child = spawn(lysc, ['mcp'], { windowsHide: true });
        const timer = setTimeout(() => done(firstLines() || 'no answer in 10 seconds'), 10000);
        child.stderr.on('data', (chunk: Buffer) => { said += chunk.toString(); });
        child.stdout.on('data', (chunk: Buffer) => { if (chunk.toString().includes('"result"')) { done(true); } });
        child.on('error', error => done(String(error)));
        child.on('exit', code => done(firstLines() || `it ended with ${code}`));
        child.stdin.on('error', () => { /* it ended before it was written to */ });
        child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'initialize',
            params: { protocolVersion: '2024-11-05', capabilities: {}, clientInfo: { name: 'lilysharp-vscode', version: '1' } } }) + '\n');
    });
}
