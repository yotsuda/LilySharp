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

/** The VST3 plugins in the folders a DAW looks in (Common Files, the user's own), Suonatore's aside: their bundles' names,
 *  a vendor's folder looked into (owner's request 2026-12-01: Suonatore plays them with no DAW). Empty off Windows. */
export function installedVst3(platform: string = process.platform, env: NodeJS.ProcessEnv = process.env): string[] {
    if (platform !== 'win32') { return []; }
    const path = nodePath.win32;
    const roots = [path.join(env.CommonProgramFiles ?? 'C:\\Program Files\\Common Files', 'VST3'),
        ...(env.LOCALAPPDATA ? [path.join(env.LOCALAPPDATA, 'Programs', 'Common', 'VST3')] : [])];
    const found: string[] = [];
    const look = (dir: string, depth: number) => {
        let entries: fs.Dirent[] = [];
        try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
        for (const e of entries) {
            if (/\.vst3$/i.test(e.name)) {
                if (!/^suonatore\.vst3$/i.test(e.name)) { found.push(e.name.replace(/\.vst3$/i, '')); }
            } else if (e.isDirectory() && depth > 0) {
                look(path.join(dir, e.name), depth - 1);
            }
        }
    };
    for (const r of roots) { look(r, 2); }
    return found;
}
