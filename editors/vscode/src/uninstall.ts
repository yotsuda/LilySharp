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

// What VS Code runs once when the extension is uninstalled (package.json's `vscode:uninstall`; it runs
// under Node, with no `vscode`, after VS Code has let the extension go). Owner's decision 2026-12-08:
// the MCP server's place is not left behind for the user to find — a registration of the place is
// taken off Claude Code's list, and the place is deleted. A registration of anything else (a build of
// one's own, tools/Deploy-Lsp.ps1's copy) is left as it is. What a Claude Code that is still open runs
// cannot be deleted on Windows and stays.

import * as os from 'os';
import * as path from 'path';
import { claudeMcpArgs, MCP_NAME, mcpPlace, registeredCommand, samePath } from './aiSetupCore';
import { removePlace, runClaude } from './mcpServerPlace';

async function main(): Promise<void> {
    const target = mcpPlace(process.env.LOCALAPPDATA, os.homedir(), process.platform);
    const placed = path.join(target, process.platform === 'win32' ? 'lysc.exe' : 'lysc');
    const got = await runClaude(['mcp', 'get', MCP_NAME]);
    const registered = got.ok ? registeredCommand(got.text) : undefined;
    if (registered !== undefined && samePath(registered, placed)) {
        await runClaude(claudeMcpArgs('').remove);
    }
    removePlace(target);
}

void main();
