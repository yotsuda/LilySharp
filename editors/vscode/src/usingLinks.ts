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

// A `using "…"`'s path is a link (owner's request 2026-12-01): Ctrl+click shows the file it reads in the system's
// file explorer — beside the book, or in the library (Documents\Lily#\Library and lilysharp.library.folders: the
// language server's lilysharp/usingTarget says which). Not found: where it was looked for.

import * as vscode from 'vscode';
import type { LanguageClient } from 'vscode-languageclient/node';
import { usingPaths } from './usingPaths';

export const REVEAL_USING = 'lilysharp.revealUsing';

export function registerUsingLinks(context: vscode.ExtensionContext, deps: { getClient: () => LanguageClient | undefined; isReady: () => boolean }): void {
    context.subscriptions.push(
        vscode.languages.registerDocumentLinkProvider({ language: 'lilysharp' }, {
            provideDocumentLinks: doc => usingPaths(doc.getText()).filter(u => u.path.length > 0).map(u => {
                const target = vscode.Uri.parse(`command:${REVEAL_USING}?${encodeURIComponent(JSON.stringify([doc.uri.toString(), u.path]))}`);
                const link = new vscode.DocumentLink(new vscode.Range(doc.positionAt(u.start), doc.positionAt(u.end)), target);
                link.tooltip = `Show "${u.path}" in the file explorer`;
                return link;
            }),
        }),
        vscode.commands.registerCommand(REVEAL_USING, async (uri: string, path: string) => {
            const client = deps.getClient();
            if (!client || !deps.isReady()) { void vscode.window.showWarningMessage('Lily#: the language server is not ready yet.'); return; }
            const answer = await client.sendRequest<{ Path: string | null; Looked: string[] }>('lilysharp/usingTarget', { TextDocument: { uri }, Path: path });
            if (answer.Path) {
                await vscode.commands.executeCommand('revealFileInOS', vscode.Uri.file(answer.Path));
                return;
            }
            void vscode.window.showWarningMessage(`Lily#: no file for using "${path}" — looked for ${answer.Looked.join(', ')}.`);
        }),
    );
}
