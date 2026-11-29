// The plug button for a user who has a DAW but not Suonatore (owner's request 2026-11-29): Suonatore DAW
// Bridge plays a score in REAPER or Cubase (docs/daw-link-design.md). With Suonatore installed, its own plug
// button is the one shown and this one is not — never two. The DAWs are looked for where their installers put
// them, the same places Suonatore looks (its daws.ts), off the extension's start (asynchronous, a few file
// checks), and again when an extension is installed or removed and when the window comes back into focus.

import * as vscode from 'vscode';
import { installedDaw } from './dawFind';

export const SUONATORE_ID = 'yotsuda.suonatore';
const CONTEXT_KEY = 'lilysharp.offerSuonatore';

/** The button's state kept: shown while a DAW is installed and Suonatore is not. */
export function registerSuonatoreOffer(context: vscode.ExtensionContext): void {
    let daw: string | null = null;
    let looking = false;
    const refresh = async () => {
        if (looking) { return; }
        looking = true;
        try {
            const has = vscode.extensions.getExtension(SUONATORE_ID) !== undefined;
            daw = has ? null : await installedDaw();
            await vscode.commands.executeCommand('setContext', CONTEXT_KEY, daw !== null);
        } finally {
            looking = false;
        }
    };
    void refresh();
    context.subscriptions.push(
        vscode.extensions.onDidChange(() => { void refresh(); }),
        vscode.window.onDidChangeWindowState(s => { if (s.focused) { void refresh(); } }),
        vscode.commands.registerCommand('lilysharp.offerSuonatore', async () => {
            const install = 'Install Suonatore';
            const page = 'Show Its Page';
            const choice = await vscode.window.showInformationMessage(
                `Play this score in ${daw ?? 'your DAW'}: Suonatore DAW Bridge puts each part on a track of its own, played by the preview's sound font, with the score's tempo map and the sung voices, and the preview follows the DAW as it plays.`,
                { modal: true }, install, page);
            if (choice === install) {
                try {
                    await vscode.commands.executeCommand('workbench.extensions.installExtension', SUONATORE_ID);
                } catch (e) {
                    void vscode.window.showErrorMessage(`Lily#: Suonatore could not be installed — ${e instanceof Error ? e.message : String(e)}`);
                }
            } else if (choice === page) {
                await vscode.commands.executeCommand('extension.open', SUONATORE_ID);
            }
        }),
    );
}
