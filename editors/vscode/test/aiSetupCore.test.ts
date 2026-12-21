// Lily#'s tools for Claude Code and other LLMs, served by the bundled lysc (docs/ai-tools-design.md §1).
import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { claudeAddLine, claudeMcpArgs, claudeRemoveLine, cmdShimArg, findOnPath, mayAsk, mcpPlace, mcpServerLine, registeredCommand, registrationPlan, samePath, shellArg } from '../src/aiSetupCore';
import { left, placeServer, removePlace, runClaude } from '../src/mcpServerPlace';

describe('the MCP server for Claude Code', () => {
    const extensions = 'C:\\Users\\a b\\.vscode\\extensions';
    const lysc = `${extensions}\\yotsuda.lilysharp-0.18.0\\server\\lysc.exe`;
    const prefix = 'yotsuda.lilysharp-';

    it('registers lysc mcp with Claude Code at the user\'s level, the old registration taken away first', () => {
        assert.deepEqual(claudeMcpArgs(lysc), {
            remove: ['mcp', 'remove', '--scope', 'user', 'lilysharp'],
            add: ['mcp', 'add', '--scope', 'user', 'lilysharp', '--', lysc, 'mcp'],
        });
        // By hand, and for another AI app: the path quoted where it holds a space.
        assert.equal(claudeAddLine(lysc), `claude mcp add --scope user lilysharp -- "${lysc}" mcp`);
        assert.equal(claudeRemoveLine(), 'claude mcp remove --scope user lilysharp');
        assert.equal(mcpServerLine('C:\\x\\lysc.exe'), 'C:\\x\\lysc.exe mcp');
        assert.equal(shellArg('a"b'), '"a\\"b"');
    });

    // External review 2026-12-21, item 27: a .cmd shim ran through cmd.exe with only a space or a
    // quote quoted, so `&` ended the command and `%NAME%` was expanded. Run for real through cmd.exe.
    it('hands Claude Code\'s shim its arguments as written, whatever cmd.exe would make of them', { skip: process.platform !== 'win32' }, async () => {
        const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'lys-claude shim & %x%-'));
        const savedPath = process.env.PATH, savedExt = process.env.PATHEXT;
        try {
            const echo = path.join(dir, 'echo.js');
            fs.writeFileSync(echo, 'process.stdout.write(JSON.stringify(process.argv.slice(2)));');
            fs.writeFileSync(path.join(dir, 'claude.cmd'), `@"${process.execPath}" "%~dp0echo.js" %*\r\n`);
            process.env.PATH = `${dir};${savedPath}`;
            process.env.PATHEXT = '.COM;.EXE;.BAT;.CMD';
            const args = ['mcp', 'add', '--', 'C:\\a & b\\%PATH%\\x^y!z\\lysc.exe', 'say "hi" (now)', 'back\\slash\\', 'plain'];
            const said = await runClaude(args);
            assert.ok(said.ok, said.text);
            assert.deepEqual(JSON.parse(said.text), args);
        } finally {
            process.env.PATH = savedPath; process.env.PATHEXT = savedExt;
            fs.rmSync(dir, { recursive: true, force: true });
        }
    });

    it('finds the command as Windows does: the folders in order, each extension in order', () => {
        const there = new Set(['C:\\b\\claude.cmd', 'C:\\c\\claude.exe']);
        assert.equal(findOnPath('claude', 'C:\\a;C:\\b;C:\\c', '.EXE;.CMD', f => there.has(f)), 'C:\\b\\claude.cmd');
        assert.equal(findOnPath('claude', 'C:\\c;C:\\b', '.EXE;.CMD', f => there.has(f)), 'C:\\c\\claude.exe');
        assert.equal(findOnPath('claude', 'C:\\a', '.EXE', f => there.has(f)), undefined);
        assert.equal(cmdShimArg('a&b'), '^^^"a^^^&b^^^"');
    });

    it('runs from a place of its own, not from the extension\'s folder, which an open Claude Code would hold', () => {
        assert.equal(mcpPlace('C:\\Users\\u\\AppData\\Local', 'C:\\Users\\u', 'win32'), path.join('C:\\Users\\u\\AppData\\Local', 'LilySharp', 'mcp'));
        assert.equal(mcpPlace(undefined, '/home/u', 'linux'), path.join('/home/u', '.local/share', 'LilySharp', 'mcp'));
        assert.equal(mcpPlace(undefined, '/Users/u', 'darwin'), path.join('/Users/u', 'Library/Application Support', 'LilySharp', 'mcp'));
        assert.ok(samePath('C:\\A\\lysc.exe', 'c:/a/LYSC.EXE'));
        assert.ok(!samePath('C:\\A\\lysc.exe', 'C:\\B\\lysc.exe'));
    });

    it('keeps the place\'s registration, moves one of the extension\'s own folders to the place, and leaves any other', () => {
        const placed = 'C:\\Users\\a b\\AppData\\Local\\LilySharp\\mcp\\lysc.exe';
        assert.equal(registrationPlan(undefined, placed, extensions, prefix), 'leave', 'never added');
        assert.equal(registrationPlan(placed, placed, extensions, prefix), 'keep');
        assert.equal(registrationPlan(placed.toLowerCase().replace(/\\/g, '/'), placed, extensions, prefix), 'keep');
        // (as versions before the place registered: this version's folder, or another's)
        assert.equal(registrationPlan(lysc, placed, extensions, prefix), 'move');
        assert.equal(registrationPlan(lysc.replace('0.18.0', '0.17.0').toLowerCase().replace(/\\/g, '/'), placed, extensions + '\\', prefix), 'move');
        // A lysc of one's own (Deploy-Lsp's copy, a build) is left registered.
        assert.equal(registrationPlan('C:\\Users\\u\\AppData\\Local\\LilySharp\\mcp-dev\\20261205\\lysc.exe', placed, extensions, prefix), 'leave');
        assert.equal(registrationPlan(`${extensions}\\someone.other-1.0.0\\lysc.exe`, placed, extensions, prefix), 'leave');
    });

    it('copies the server folder to its place, again only when another server comes, and takes away what it does not hold', () => {
        const root = fs.mkdtempSync(path.join(os.tmpdir(), 'lys-mcp-place-'));
        try {
            const source = path.join(root, 'server'), target = path.join(root, 'place');
            fs.mkdirSync(path.join(source, 'Fonts'), { recursive: true });
            fs.writeFileSync(path.join(source, 'lysc.exe'), 'one');
            fs.writeFileSync(path.join(source, 'Fonts', 'a.otf'), 'font');
            const exe = placeServer(source, target, 'lysc.exe');
            assert.equal(exe, path.join(target, 'lysc.exe'));
            assert.equal(fs.readFileSync(exe, 'utf8'), 'one');
            assert.equal(fs.readFileSync(path.join(target, 'Fonts', 'a.otf'), 'utf8'), 'font');
            // (the same server again: nothing copied — a file changed in the place stays)
            fs.writeFileSync(path.join(target, 'Fonts', 'a.otf'), 'touched');
            placeServer(source, target, 'lysc.exe');
            assert.equal(fs.readFileSync(path.join(target, 'Fonts', 'a.otf'), 'utf8'), 'touched');
            // (another server: copied, and what the place held of an earlier one taken away)
            fs.writeFileSync(path.join(target, 'hostfxr.dll'), 'old');
            fs.writeFileSync(path.join(source, 'lysc.exe'), 'two!');
            placeServer(source, target, 'lysc.exe');
            assert.equal(fs.readFileSync(exe, 'utf8'), 'two!');
            assert.equal(fs.readFileSync(path.join(target, 'Fonts', 'a.otf'), 'utf8'), 'font');
            assert.ok(!fs.existsSync(path.join(target, 'hostfxr.dll')));
            assert.deepEqual(left(source, target), []);
            removePlace(target);
            assert.ok(!fs.existsSync(target));
        } finally {
            fs.rmSync(root, { recursive: true, force: true });
        }
    });

    it('takes the place away when the extension is uninstalled, and a registration of the place off Claude Code\'s list', () => {
        const root = path.join(__dirname, '..', '..');
        const manifest = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
        assert.equal(manifest.scripts['vscode:uninstall'], 'node ./out/uninstall.js');
        assert.match(fs.readFileSync(path.join(root, 'esbuild.js'), 'utf8'), /entryPoints: \['src\/uninstall\.ts'\][\s\S]*?outfile: 'out\/uninstall\.js'/);
        const src = fs.readFileSync(path.join(root, 'src', 'uninstall.ts'), 'utf8');
        assert.doesNotMatch(src, /from 'vscode'/);
        // (only a registration of the place: a build of one's own stays registered)
        assert.match(src, /if \(registered !== undefined && samePath\(registered, placed\)\) \{\s*await runClaude\(claudeMcpArgs\(''\)\.remove\);/);
        assert.match(src, /removePlace\(target\);/);
        // (a file at a time: one rmSync of the folder stopped at the first file a Claude Code held, and left the rest — 2026-12-13)
        const place = fs.readFileSync(path.join(root, 'src', 'mcpServerPlace.ts'), 'utf8');
        const removal = place.slice(place.indexOf('export function removePlace('), place.indexOf('export function runClaude('));
        assert.doesNotMatch(removal, /rmSync/);
        assert.match(removal, /try \{ fs\.unlinkSync\(p\); \} catch/);
        // (the Remove command deletes the place too)
        const setup = fs.readFileSync(path.join(root, 'src', 'aiSetup.ts'), 'utf8');
        assert.match(setup.slice(setup.indexOf('async function remove(')), /removePlace\(place\(\)\.target\);/);
    });

    it('reads which program a registration runs from `claude mcp get`', () => {
        const said = 'lilysharp:\n  Scope: User config (available in all your projects)\n  Type: stdio\n  Command: C:\\a b\\lysc.exe\n  Args: mcp\n';
        assert.equal(registeredCommand(said), 'C:\\a b\\lysc.exe');
        assert.equal(registeredCommand('nothing here'), undefined);
    });

    it('asks until answered: put off, again in the next version; never, not again', () => {
        assert.equal(mayAsk(undefined, '0.19.0'), true);
        assert.equal(mayAsk('0.19.0', '0.19.0'), false);
        assert.equal(mayAsk('0.18.0', '0.19.0'), true);
        assert.equal(mayAsk('never', '0.19.0'), false);
    });

    it('asks once, five seconds after a start, in an installed extension only, and never adds unasked', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'aiSetup.ts'), 'utf8');
        assert.match(src, /setTimeout\(\(\) => \{ void offer\(context, deps\); \}, 5000\)/);
        assert.match(src, /context\.extensionMode !== vscode\.ExtensionMode\.Production/);
        assert.match(src, /'Lily#: add its MCP server to Claude Code\? Claude Code can then write, read and check scores with Lily#\\'s tools\.', yes, later, never/);
        assert.match(src, /const yes = 'Add', later = 'Not Now', never = 'Don\\'t Ask Again';/);
        // (closing the notice puts it off, as Not Now does)
        assert.match(src, /picked === never \? 'never' : version/);
        assert.match(src, /run\(\['--version'\]\)/);
        assert.match(src, /run\(\['mcp', 'get', MCP_NAME\]\)/);
    });

    it('asks right after the install: the extension starts with VS Code, the language server only for a score', () => {
        const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
        assert.ok(manifest.activationEvents.includes('onStartupFinished'));
        const ext = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8');
        assert.match(ext, /if \(vscode\.workspace\.textDocuments\.some\(d => d\.languageId === 'lilysharp'\)\) \{\s*startClient\(\);/);
    });

    it('asks a user who installs Claude Code later: nothing is remembered while claude is not found', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'aiSetup.ts'), 'utf8');
        const offer = src.slice(src.indexOf('async function offer('), src.indexOf('async function keepCurrent('));
        assert.match(offer, /if \(!\(await run\(\['--version'\]\)\)\.ok\) \{ return; \}/);
        assert.ok(offer.indexOf("run(['--version'])") < offer.indexOf('globalState.update('));
    });

    it('forgets a server taken off Claude Code\'s list from outside, and asks again; concludes nothing without claude', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'aiSetup.ts'), 'utf8');
        const offer = src.slice(src.indexOf('async function offer('), src.indexOf('async function keepCurrent('));
        const version = offer.indexOf("run(['--version'])");
        const get = offer.indexOf("run(['mcp', 'get', MCP_NAME])");
        const forget = offer.indexOf('globalState.update(REGISTERED, false)');
        // (claude is asked before anything is remembered or forgotten, and the list before forgetting)
        assert.ok(version >= 0 && version < get && get < forget);
        assert.ok(offer.indexOf('globalState.update(') > version);
        // (the forgotten one is asked as one who never answered, unless they said never or not now)
        assert.ok(offer.indexOf('mayAsk(', forget) > forget && offer.indexOf('mayAsk(', forget) < offer.indexOf('showInformationMessage'));
        // (keepCurrent only for a server that is on the list)
        assert.ok(offer.indexOf('keepCurrent(') > get && offer.indexOf('keepCurrent(') < forget);
    });

    it('says, as Soro does, that a Claude Code already open is to be started again', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'aiSetup.ts'), 'utf8');
        assert.match(src, /A Claude Code started from now on uses it\. Start one that is already open again\.`/);
        assert.doesNotMatch(src, /then Reconnect/);
    });

    it('registers only a server that starts, as Soro does: lysc mcp is asked to initialize first', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'aiSetup.ts'), 'utf8');
        const add = src.slice(src.indexOf('async function add('), src.indexOf('async function remove('));
        // (the copy in its place is what is started, then registered)
        assert.ok(add.indexOf('placeServer(') >= 0 && add.indexOf('placeServer(') < add.indexOf('await starts(placed)'));
        assert.ok(add.indexOf('await starts(placed)') < add.indexOf('register(placed)'));
        assert.match(src, /spawn\(lysc, \['mcp'\]/);
        assert.match(src, /method: 'initialize'/);
    });

    it('has the two commands of the palette, named as Soro\'s and Kakiwari\'s, wired at activation', () => {
        const pkg = fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8');
        assert.match(pkg, /"command": "lilysharp\.addMcpServer",\s*"category": "Lily#",\s*"title": "Add the MCP Server to Claude Code"/);
        assert.match(pkg, /"command": "lilysharp\.removeMcpServer",\s*"category": "Lily#",\s*"title": "Remove the MCP Server from Claude Code"/);
        assert.doesNotMatch(pkg, /"command": "lilysharp\.removeMcpServer",\s*"when"/);
        const ext = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'extension.ts'), 'utf8');
        assert.match(ext, /registerAiSetup\(context, \{ output: outputChannel, lysc: bundledLysc \}\);/);
    });
});
