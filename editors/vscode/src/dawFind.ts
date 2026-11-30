// Where the DAWs Suonatore works with are installed (dawOffer.ts): the places their installers put them, as
// Suonatore's daws.ts looks. Free of vscode, for the unit tests.

import * as fs from 'node:fs';
import * as nodePath from 'node:path';

const fileThere = (p: string): Promise<boolean> => fs.promises.access(p).then(() => true, () => false);
const listDir = (dir: string): Promise<string[]> => fs.promises.readdir(dir).catch(() => []);

/** The DAWs Suonatore works with that are installed here, by name: Cubase, REAPER (each that is; every one, not the
 *  first alone — owner's report 2026-11-30: with both, the offer named REAPER alone). */
export async function installedDaws(platform: string = process.platform, env: NodeJS.ProcessEnv = process.env,
    exists: (p: string) => Promise<boolean> = fileThere, list: (dir: string) => Promise<string[]> = listDir,
    registered: Promise<Record<string, string[]>> = Promise.resolve({})): Promise<string[]> {
    const programFiles = env.ProgramFiles ?? 'C:\\Program Files';
    // (the platform asked about's separators, not this machine's: Windows' paths joined with / on a Linux CI matched nothing)
    const path = platform === 'win32' ? nodePath.win32 : nodePath.posix;
    const any = async (paths: readonly string[]) => (await Promise.all(paths.map(exists))).some(Boolean);
    const reaperAt = platform === 'win32'
        ? [path.join(programFiles, 'REAPER (x64)', 'reaper.exe'), path.join(programFiles, 'REAPER', 'reaper.exe')]
        : platform === 'darwin' ? ['/Applications/REAPER.app/Contents/MacOS/REAPER']
            : ['/usr/local/bin/reaper', `${env.HOME ?? ''}/opt/REAPER/reaper`];
    const cubaseIn = (names: string[]) => names.some(n => /^Cubase \d+/i.test(n));
    // …else where Windows says one was installed (dawRegistry.ts: a folder of the user's choosing).
    const programs = await registered;
    const reaper = await any(reaperAt) || await any(programs.reaper ?? []);
    const cubase = (platform === 'win32' && cubaseIn(await list(path.join(programFiles, 'Steinberg'))))
        || (platform === 'darwin' && cubaseIn(await list('/Applications')))
        || await any(programs.cubase ?? []);
    return [...(cubase ? ['Cubase'] : []), ...(reaper ? ['REAPER'] : [])];   // (in the alphabet's order: owner's request 2026-11-30)
}
