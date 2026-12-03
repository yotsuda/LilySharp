// Suonatore offered to a user who has not got it: Suonatore Instrument Player plays a score through the VST3
// instruments on the PC, with no DAW, and in Cubase or REAPER (docs/daw-link-design.md). The plug button, while a DAW
// or a VST3 plugin is installed (owner's requests 2026-11-29 and 2026-12-01; a VST3 plugin, as many instruments say no
// category of their own — HALion Sonic's bundle has no moduleinfo.json); and once, when a part's `sound "…"` is
// written (offered to be asked no more). With Suonatore installed, its own plug button is the one shown and this one
// is not — never two. The DAWs are looked for where their installers put them and where Windows says they were
// installed (dawRegistry.ts), as Suonatore looks (its daws.ts), off the extension's start (asynchronous), and again
// when an extension is installed or removed and when the window comes back into focus.

import * as vscode from 'vscode';
import { installedDaws, installedVst3 } from './dawFind';
import { registeredPrograms } from './dawRegistry';

export const SUONATORE_ID = 'yotsuda.suonatore';
const CONTEXT_KEY = 'lilysharp.offerSuonatore';
/** Lily#'s page of Suonatore and free instruments (site/instruments-body.html). */
export const INSTRUMENTS_PAGE = 'https://yotsuda.github.io/LilySharp/instruments.html';
const NO_MORE_KEY = 'lilysharp.suonatoreOfferedForSound';

/** The button's state kept: shown while a DAW or a VST3 plugin is installed and Suonatore is not. */
export function registerSuonatoreOffer(context: vscode.ExtensionContext): void {
    let daws: string[] = [];
    let plugins: string[] = [];
    let looking = false;
    // Where Windows says the DAWs were installed (about 0.2 s through reg.exe): read at the start and when an
    // extension is installed or removed; on the window's focus again only when it is a few minutes old.
    let registry: Promise<Record<string, string[]>> | undefined, registryAt = 0;
    const registered = (fresh: boolean) => {
        if (!registry || fresh || Date.now() - registryAt > 5 * 60 * 1000) { registry = registeredPrograms(); registryAt = Date.now(); }
        return registry;
    };
    const refresh = async (fresh = false) => {
        if (looking) { return; }
        looking = true;
        try {
            const has = vscode.extensions.getExtension(SUONATORE_ID) !== undefined;
            daws = has ? [] : await installedDaws(undefined, undefined, undefined, undefined, registered(fresh));
            plugins = has ? [] : installedVst3();
            await vscode.commands.executeCommand('setContext', CONTEXT_KEY, daws.length > 0 || plugins.length > 0);
        } finally {
            looking = false;
        }
    };
    const install = async () => {
        try {
            await vscode.commands.executeCommand('workbench.extensions.installExtension', SUONATORE_ID);
        } catch (e) {
            void vscode.window.showErrorMessage(`Lily#: Suonatore could not be installed — ${e instanceof Error ? e.message : String(e)}`);
        }
    };
    const offer = () => {
        const where = daws.length > 0 ? ` — and in ${daws.join(' or ')}` : ' — and in a DAW';
        return `Play this score through your VST3 instruments: Suonatore Instrument Player sounds each part through the instrument its sound "…" names, with no DAW, and hears each sound as you choose it${where}. A free extension for Windows; free instruments are listed on its page.`;
    };
    // A part's `sound "…"` written with no Suonatore to play it: said once (or asked no more).
    let saidForSound = false;
    const soundWritten = (doc: vscode.TextDocument) => {
        if (saidForSound || doc.languageId !== 'lilysharp' || context.globalState.get<boolean>(NO_MORE_KEY)) { return; }
        if (vscode.extensions.getExtension(SUONATORE_ID) !== undefined || process.platform !== 'win32') { return; }
        if (!/(^|[\s{;])sound[ \t]+"[^"\n]+"/m.test(doc.getText())) { return; }
        saidForSound = true;
        const installIt = 'Install Suonatore', page = 'Learn More', never = 'Don\'t Ask Again';
        void vscode.window.showInformationMessage(`Lily#: ${offer()}`, installIt, page, never).then(choice => {
            if (choice === installIt) { void install(); }
            else if (choice === page) { void vscode.env.openExternal(vscode.Uri.parse(INSTRUMENTS_PAGE)); }
            else if (choice === never) { void context.globalState.update(NO_MORE_KEY, true); }
        });
    };
    void refresh();
    context.subscriptions.push(
        vscode.extensions.onDidChange(() => { void refresh(true); }),
        vscode.window.onDidChangeWindowState(s => { if (s.focused) { void refresh(); } }),
        vscode.workspace.onDidOpenTextDocument(soundWritten),
        vscode.workspace.onDidSaveTextDocument(soundWritten),
        vscode.commands.registerCommand('lilysharp.offerSuonatore', async () => {
            const page = 'Learn More';
            // Installed already (owner's report 2026-12-03: the walkthrough's button offered to install it again):
            // how to use it, not an offer.
            if (vscode.extensions.getExtension(SUONATORE_ID) !== undefined) {
                const choice = await vscode.window.showInformationMessage(
                    'Suonatore is installed. In a part\'s header write sound "…" — typing sound " lists the sounds of your VST3 instruments — and the preview\'s ▶ plays that part through the instrument. With the instruments that come with Cubase (HALion Sonic, Groove Agent SE), run Suonatore: Keep Every Sound of an Instrument… once first, so that their own sounds are listed. Then Ctrl+Shift+Up / Down on a sound "…" steps through them, each heard.',
                    { modal: true }, page);
                if (choice === page) { await vscode.env.openExternal(vscode.Uri.parse(INSTRUMENTS_PAGE)); }
                return;
            }
            const installIt = 'Install Suonatore';
            const choice = await vscode.window.showInformationMessage(offer(), { modal: true }, installIt, page);
            if (choice === installIt) {
                await install();
            } else if (choice === page) {
                await vscode.env.openExternal(vscode.Uri.parse(INSTRUMENTS_PAGE));
            }
        }),
    );
    for (const doc of vscode.workspace.textDocuments) { soundWritten(doc); }
}
