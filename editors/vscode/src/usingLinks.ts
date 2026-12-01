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

// A `using "…"`'s path is a link (owner's request 2026-12-01): Ctrl+click opens the file it reads in an editor — beside
// the book, or in the library (lilysharp.library.folders, then Documents\Lily#\Library: the language server's
// lilysharp/usingTarget says which). It showed it in the system's file explorer at first; the owner's decision the same
// day: what is wanted is its text, as a link to a file opens it everywhere in VS Code (the tab's own menu still reveals
// it). Not found: where it was looked for. As it is typed, the files it can name are offered (lilysharp/usingFiles):
// the path is written whole, its extension too.

import * as path from 'path';
import * as vscode from 'vscode';
import type { LanguageClient } from 'vscode-languageclient/node';
import { usingPaths } from './usingPaths';

export const OPEN_USING = 'lilysharp.openUsing';

export function registerUsingLinks(context: vscode.ExtensionContext, deps: { getClient: () => LanguageClient | undefined; isReady: () => boolean }): void {
    context.subscriptions.push(
        vscode.languages.registerDocumentLinkProvider({ language: 'lilysharp' }, {
            provideDocumentLinks: doc => usingPaths(doc.getText()).filter(u => u.path.length > 0).map(u => {
                const target = vscode.Uri.parse(`command:${OPEN_USING}?${encodeURIComponent(JSON.stringify([doc.uri.toString(), u.path]))}`);
                const link = new vscode.DocumentLink(new vscode.Range(doc.positionAt(u.start), doc.positionAt(u.end)), target);
                link.tooltip = `Open "${u.path}"`;
                return link;
            }),
        }),
        // The files a `using "…"` can name, offered as it is typed (owner's decision 2026-12-01: the path is written whole,
        // its extension too — the list types it): beside the book, then the library's.
        vscode.languages.registerCompletionItemProvider({ language: 'lilysharp' }, {
            provideCompletionItems: async (doc, position) => {
                const before = doc.lineAt(position.line).text.slice(0, position.character);
                const m = /^[ \t]*using[ \t]+"([^"]*)$/.exec(before);
                const client = deps.getClient();
                if (!m || !client || !deps.isReady()) { return undefined; }
                const answer = await client.sendRequest<{ Files: { Path: string; Folder: string }[] }>('lilysharp/usingFiles', { TextDocument: { uri: doc.uri.toString() } });
                const typed = new vscode.Range(position.line, position.character - m[1].length, position.line, position.character);
                const beside = path.dirname(doc.uri.fsPath).toLowerCase();
                return answer.Files.map((f, i) => {
                    const item = new vscode.CompletionItem(f.Path, vscode.CompletionItemKind.File);
                    item.range = typed;
                    item.detail = path.resolve(f.Folder).toLowerCase() === path.resolve(beside).toLowerCase() ? 'beside this book' : `library: ${f.Folder}`;
                    item.sortText = String(i).padStart(4, '0');
                    return item;
                });
            },
        }, '"', '/'),
        vscode.commands.registerCommand(OPEN_USING, async (uri: string, written: string) => {
            const client = deps.getClient();
            if (!client || !deps.isReady()) { void vscode.window.showWarningMessage('Lily#: the language server is not ready yet.'); return; }
            const answer = await client.sendRequest<{ Path: string | null; Looked: string[] }>('lilysharp/usingTarget', { TextDocument: { uri }, Path: written });
            if (answer.Path) {
                // (a tab of its own, not the preview tab the next click would replace)
                await vscode.window.showTextDocument(vscode.Uri.file(answer.Path), { preview: false });
                return;
            }
            void vscode.window.showWarningMessage(`Lily#: no file for using "${written}" — looked for ${answer.Looked.join(', ')}.`);
        }),
    );
}
