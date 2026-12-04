// Lily#'s tools for Claude Code and other LLMs, served by the bundled lysc (docs/ai-tools-design.md §1).
import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'fs';
import * as path from 'path';
import { claudeAddLine, claudeMcpArgs, mcpServerLine, needsRegisteringAgain, shellArg } from '../src/aiSetupCore';

describe('Install the MCP Server for Claude Code', () => {
    const lysc = 'C:\\Users\\a b\\.vscode\\extensions\\yotsuda.lilysharp-0.18.0\\server\\lysc.exe';

    it('registers lysc mcp with Claude Code at the user\'s level, the old registration taken away first', () => {
        assert.deepEqual(claudeMcpArgs(lysc), {
            remove: ['mcp', 'remove', '--scope', 'user', 'lilysharp'],
            add: ['mcp', 'add', '--scope', 'user', 'lilysharp', '--', lysc, 'mcp'],
        });
        // By hand, and for another AI app: the path quoted where it holds a space.
        assert.equal(claudeAddLine(lysc), `claude mcp add --scope user lilysharp -- "${lysc}" mcp`);
        assert.equal(mcpServerLine('C:\\x\\lysc.exe'), 'C:\\x\\lysc.exe mcp');
        assert.equal(shellArg('a"b'), '"a\\"b"');
    });

    it('registers it again when a new version of the extension brings another lysc, and only then', () => {
        assert.equal(needsRegisteringAgain(undefined, lysc), false, 'never set up');
        assert.equal(needsRegisteringAgain(lysc, lysc), false);
        assert.equal(needsRegisteringAgain(lysc.replace('0.18.0', '0.17.0'), lysc), true);
        assert.equal(needsRegisteringAgain(lysc, undefined), false, 'no lysc in this build');
    });

    it('is a command of the palette, wired at activation', () => {
        const pkg = fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8');
        assert.match(pkg, /"command": "lilysharp\.installMcpServer",\s*"category": "Lily#",\s*"title": "Install the MCP Server for Claude Code"/);
        const ext = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8');
        assert.match(ext, /registerAiSetup\(context, \{ output: outputChannel, lysc: bundledLysc \}\);/);
    });
});
