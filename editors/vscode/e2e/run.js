// @ts-check
// Starts a real VS Code on the extension of this folder and runs e2e/suite.js inside it
// (review 2026-12-21, item 32; what it checks is MANUAL-CHECKS §R's machine half).
//
//   node e2e/run.js                 VS Code from LYS_E2E_CODE, else the `code` on PATH (Windows)
//   LYS_E2E_SERVER=<dll or exe>     the language server; else the repository's Debug build
//   npm run e2e                     the same after type-checking these files and compiling the extension
//
// Nothing of the user's is touched: VS Code runs with its own user data and extensions folders
// under the system's temp folder, and the extension is this folder's (`npm run compile` first).
// Afterwards the extension's output channel, which VS Code writes to its logs, is read for the
// server's version (R1) and for an exception (R18).
const cp = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const here = __dirname;
const extension = path.resolve(here, '..');
const repo = path.resolve(extension, '..', '..');

function findCode() {
    if (process.env.LYS_E2E_CODE) { return process.env.LYS_E2E_CODE; }
    if (process.platform === 'win32') {
        // The `code` on PATH is bin\code.cmd; Code.exe is one folder up.
        const where = cp.spawnSync('where', ['code.cmd'], { encoding: 'utf8' });
        const cmd = (where.stdout || '').split(/\r?\n/).find(l => l.trim());
        if (cmd) { return path.join(path.dirname(path.dirname(cmd.trim())), 'Code.exe'); }
    }
    throw new Error('No VS Code: set LYS_E2E_CODE to its executable (Code.exe, or code on Linux).');
}

function main() {
    const code = findCode();
    if (!fs.existsSync(code)) { throw new Error('No VS Code at ' + code); }
    const server = process.env.LYS_E2E_SERVER
        || path.join(repo, 'LilySharp.Lsp', 'bin', 'Debug', 'net10.0', 'lilysharp-lsp.dll');
    if (!fs.existsSync(server)) { throw new Error('No language server at ' + server + ' (dotnet build LilySharp.Lsp, or set LYS_E2E_SERVER)'); }
    if (!fs.existsSync(path.join(extension, 'out', 'extension.js'))) { throw new Error('No out/extension.js: npm run compile first'); }

    // LYS_E2E_TEMP names the folder (CI keeps it to upload when a check fails); it is emptied first.
    const tmp = process.env.LYS_E2E_TEMP || fs.mkdtempSync(path.join(os.tmpdir(), 'lys-e2e-'));
    if (process.env.LYS_E2E_TEMP) { fs.rmSync(tmp, { recursive: true, force: true }); fs.mkdirSync(tmp, { recursive: true }); }
    const userData = path.join(tmp, 'user-data');
    const work = path.join(tmp, 'work');
    fs.mkdirSync(path.join(userData, 'User'), { recursive: true });
    fs.mkdirSync(path.join(tmp, 'extensions'));
    fs.mkdirSync(work);
    for (const f of fs.readdirSync(path.join(here, 'fixtures'))) {
        fs.copyFileSync(path.join(here, 'fixtures', f), path.join(work, f));
    }
    fs.writeFileSync(path.join(userData, 'User', 'settings.json'), JSON.stringify({
        'lilysharp.developer.languageServer': server,
        'files.eol': '\n',
        'workbench.startupEditor': 'none',
        'update.mode': 'none',
        'telemetry.telemetryLevel': 'off',
        'extensions.autoUpdate': false,
    }, null, 2));
    const result = path.join(tmp, 'result.txt');
    const args = [
        '--extensionDevelopmentPath=' + extension,
        '--extensionTestsPath=' + path.join(here, 'suite.js'),
        '--user-data-dir=' + userData,
        '--extensions-dir=' + path.join(tmp, 'extensions'),
        '--disable-workspace-trust',
        '--skip-welcome',
        '--skip-release-notes',
        '--new-window',
        work,
    ];
    if (process.platform === 'linux') { args.push('--disable-gpu', '--no-sandbox'); }
    console.log('VS Code: ' + code);
    console.log('server:  ' + server);
    console.log('temp:    ' + tmp);
    /** @type {NodeJS.ProcessEnv} */
    const env = { ...process.env, LYS_E2E_WORK: work, LYS_E2E_RESULT: result };
    // VS Code started from a terminal of another VS Code would join it as a window of that one.
    delete env.ELECTRON_RUN_AS_NODE;
    delete env.VSCODE_IPC_HOOK_CLI;
    const run = cp.spawnSync(code, args, { env, stdio: 'inherit', timeout: 10 * 60 * 1000 });
    if (run.error) { console.log('VS Code did not run to the end: ' + run.error.message); }

    const said = fs.existsSync(result) ? fs.readFileSync(result, 'utf8') : '';
    let failed = !/^DONE$/m.test(said) || /^(FAIL|THREW) /m.test(said) || run.status !== 0;
    if (!said) { console.log('NO RESULT (the suite did not start)'); }

    // R1 and R18 from the extension's output channel, as VS Code logged it.
    const logs = [];
    const walk = dir => {
        if (!fs.existsSync(dir)) { return; }
        for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
            const p = path.join(dir, e.name);
            if (e.isDirectory()) { walk(p); } else if (/-Lily# (Extension|Language Server)\.log$/.test(e.name)) { logs.push(p); }
        }
    };
    walk(path.join(userData, 'logs'));
    const channel = logs.map(p => fs.readFileSync(p, 'utf8')).join('\n');
    const version = JSON.parse(fs.readFileSync(path.join(extension, 'package.json'), 'utf8')).version;
    const said1 = (channel.match(/Language server version: (.*)/) || [])[1];
    const r1 = !!said1 && said1.startsWith(version) && !/Failed to get server version/.test(channel);
    console.log((r1 ? 'PASS' : 'FAIL') + ' R1 the server says its version, the extension\'s ' + version + (said1 ? ' (it said ' + said1 + ')' : ' (no version in the channel: ' + logs.length + ' log(s))'));
    // A request the server let go for a newer one ("Svg request cancelled by a newer one: Error:
    // The task was cancelled", in the machine's language) is the preview's own work, not a fault.
    const thrown = channel.split(/\r?\n/).filter(l => /\bError\b|^\s+at \S+ \(/.test(l) && !/cancelled by a newer one/.test(l));
    const r18 = logs.length > 0 && thrown.length === 0;
    console.log((r18 ? 'PASS' : 'FAIL') + ' R18 no exception in the channel' + (thrown.length ? '\n     ' + thrown.slice(0, 20).join('\n     ') : ''));
    failed = failed || !r1 || !r18;

    console.log(failed ? 'E2E FAILED' : 'E2E PASSED');
    if (!failed) { fs.rmSync(tmp, { recursive: true, force: true }); }
    process.exitCode = failed ? 1 : 0;
}

main();
