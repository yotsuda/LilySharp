// Where the DAWs Suonatore works with are installed (dawOffer.ts): the places their installers put them, as
// Suonatore's daws.ts looks. Free of vscode, for the unit tests.

import * as fs from 'node:fs';
import * as path from 'node:path';

const fileThere = (p: string): Promise<boolean> => fs.promises.access(p).then(() => true, () => false);
const listDir = (dir: string): Promise<string[]> => fs.promises.readdir(dir).catch(() => []);

/** The DAW Suonatore works with that is installed here, by name, or null: REAPER, Cubase. */
export async function installedDaw(platform: string = process.platform, env: NodeJS.ProcessEnv = process.env,
    exists: (p: string) => Promise<boolean> = fileThere, list: (dir: string) => Promise<string[]> = listDir,
    registered: Promise<Record<string, string[]>> = Promise.resolve({})): Promise<string | null> {
    const programFiles = env.ProgramFiles ?? 'C:\\Program Files';
    const reaper = platform === 'win32'
        ? [path.join(programFiles, 'REAPER (x64)', 'reaper.exe'), path.join(programFiles, 'REAPER', 'reaper.exe')]
        : platform === 'darwin' ? ['/Applications/REAPER.app/Contents/MacOS/REAPER']
            : ['/usr/local/bin/reaper', `${env.HOME ?? ''}/opt/REAPER/reaper`];
    for (const p of reaper) { if (await exists(p)) { return 'REAPER'; } }
    const cubase = (names: string[]) => names.some(n => /^Cubase \d+/i.test(n));
    if (platform === 'win32' && cubase(await list(path.join(programFiles, 'Steinberg')))) { return 'Cubase'; }
    if (platform === 'darwin' && cubase(await list('/Applications'))) { return 'Cubase'; }
    // …else where Windows says one was installed (dawRegistry.ts: a folder of the user's choosing).
    const programs = await registered;
    for (const p of programs.reaper ?? []) { if (await exists(p)) { return 'REAPER'; } }
    for (const p of programs.cubase ?? []) { if (await exists(p)) { return 'Cubase'; } }
    return null;
}
