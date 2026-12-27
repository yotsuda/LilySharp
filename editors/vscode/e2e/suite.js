// @ts-check
// The extension in a real VS Code (review 2026-12-21, item 32): what MANUAL-CHECKS §R asks of the
// owner's hands that a machine can see — a command's result, a file written, a message between
// the extension and its preview page. Ears, the look of a page and Copilot stay with the owner.
// e2e/run.js starts VS Code with this file as --extensionTestsPath: VS Code calls run() inside the
// extension host, and as this file sits in the extension's folder `require('vscode')` is the API
// object the extension itself holds, so the dialogs it opens can be answered from here.
const fs = require('fs');
const path = require('path');
const vscode = require('vscode');

const WORK = process.env.LYS_E2E_WORK || '';
const RESULT = process.env.LYS_E2E_RESULT || '';
const lines = [];
function say(x) {
    lines.push(String(x));
    console.log(String(x));
    if (RESULT) { fs.writeFileSync(RESULT, lines.join('\n') + '\n'); }
}
const sleep = ms => new Promise(r => setTimeout(r, ms));
/** @param {number} ms @param {() => any} done */
async function until(ms, done) {
    const end = Date.now() + ms;
    while (Date.now() < end) { if (await done()) { return true; } await sleep(50); }
    return false;
}
let pass = 0, fail = 0;
/** @param {string} name @param {boolean} ok @param {any} [detail] */
function check(name, ok, detail) {
    if (ok) { pass++; say('PASS ' + name); return; }
    fail++;
    say('FAIL ' + name + (detail !== undefined ? '\n     ' + String(detail).split('\n').join('\n     ') : ''));
}

// Every preview page the extension opens, wrapped before it opens one: what the page posts, what
// the extension posts to it, and the extension's own listener of the page (captured as it
// registers), so a page's message can be sent as the page sends it.
/** @type {{ panel: any, fromPage: any[], toPage: any[], listeners: Function[] }[]} */
const pages = [];
function wrapPreviews() {
    const create = vscode.window.createWebviewPanel;
    vscode.window.createWebviewPanel = function (...args) {
        const panel = create.apply(vscode.window, /** @type {any} */ (args));
        const page = { panel, fromPage: /** @type {any[]} */ ([]), toPage: /** @type {any[]} */ ([]), listeners: /** @type {Function[]} */ ([]) };
        pages.push(page);
        const on = panel.webview.onDidReceiveMessage;
        on.call(panel.webview, m => { page.fromPage.push(m); });
        Object.defineProperty(panel.webview, 'onDidReceiveMessage', {
            configurable: true,
            value: (fn, thisArg, disposables) => {
                page.listeners.push(thisArg ? fn.bind(thisArg) : fn);
                return on.call(panel.webview, fn, thisArg, disposables);
            },
        });
        const post = panel.webview.postMessage.bind(panel.webview);
        panel.webview.postMessage = m => { if (m && m.type) { page.toPage.push(m); } return post(m); };
        return panel;
    };
}
/** @param {any} page */
const drewOnce = page => page.fromPage.some(m => m && m.type === 'webviewPerf' && String(m.text).startsWith('update:'));
/** @param {any} page */
const pageErrors = page => page.fromPage.filter(m => m && m.type === 'webviewError').map(m => m.message + ' @' + m.line);
/** @param {any} page @param {any} m */
const send = (page, m) => { for (const l of page.listeners) { l(m); } };

/** @param {vscode.Uri} uri */
const lilyDiagnostics = uri => vscode.languages.getDiagnostics(uri).filter(d => d.severity === vscode.DiagnosticSeverity.Error);
/** @param {vscode.Uri} uri @param {RegExp} about */
const diagnosticsOf = (uri, about) => vscode.languages.getDiagnostics(uri).filter(d => about.test(d.message));

/** @param {vscode.TextEditor} editor @param {string} from @param {string} to */
async function replaceOnce(editor, from, to) {
    const text = editor.document.getText();
    const at = text.indexOf(from);
    if (at < 0 || text.indexOf(from, at + 1) >= 0) { throw new Error(`"${from}" is not in the text once`); }
    const range = new vscode.Range(editor.document.positionAt(at), editor.document.positionAt(at + from.length));
    await editor.edit(b => b.replace(range, to));
}

/** The dialogs the extension opens, answered here; each answer is counted, so an answer that
 *  never reached the extension shows as a count of 0 rather than as a dialog on someone's screen. */
const answered = { save: 0, pick: 0 };
/** @type {vscode.Uri | undefined} */
let saveAs;
/** What the extension told the user (an error, a warning, a note), for a failure's detail. */
/** @type {string[]} */
const told = [];
function answerDialogs() {
    for (const kind of ['showErrorMessage', 'showWarningMessage', 'showInformationMessage']) {
        const real = /** @type {any} */ (vscode.window)[kind];
        /** @type {any} */ (vscode.window)[kind] = (/** @type {any} */ m, /** @type {any[]} */ ...rest) => { told.push(kind.slice(4, -7) + ': ' + m); return real.call(vscode.window, m, ...rest); };
    }
    vscode.window.showSaveDialog = async () => { answered.save++; return saveAs; };
    // The MIDI export asks what the file holds: the first choice, the whole piece.
    vscode.window.showQuickPick = /** @type {any} */ (async items => { answered.pick++; const all = await items; return Array.isArray(all) ? all[0] : undefined; });
}

exports.run = async function () {
    try {
        say('VS Code ' + vscode.version + ' on ' + process.platform);
        if (!WORK) { throw new Error('LYS_E2E_WORK is not set (start this through e2e/run.js)'); }
        wrapPreviews();
        answerDialogs();
        const ext = vscode.extensions.getExtension('yotsuda.lilysharp');
        check('the extension is there', !!ext);
        if (!ext) { return; }
        await ext.activate();

        // R2: New Score writes a score from the template, and its preview opens beside and draws.
        await vscode.commands.executeCommand('lilysharp.newScore');
        const fresh = vscode.window.activeTextEditor;
        check('R2 New Score opens a Lily# score', !!fresh && fresh.document.languageId === 'lilysharp' && fresh.document.isUntitled && /score/.test(fresh.document.getText()),
            fresh && fresh.document.languageId + '\n' + fresh.document.getText().slice(0, 300));
        const opened = await until(60000, () => pages.some(drewOnce));
        if (!opened) { await vscode.commands.executeCommand('lilysharp.openPreviewToSide'); }
        const drawn = await until(60000, () => pages.some(drewOnce));
        check('R2 …and its preview opens beside and draws', opened && drawn, `opened by itself ${opened}, drawn ${drawn}, pages ${pages.length}`);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await sleep(500);

        // A saved book from here on (the preview follows the file it shows).
        const book = vscode.Uri.file(path.join(WORK, 'book.lys'));
        // Its preview opens by itself as the book is shown (lilysharp.preview.openOnOpen), or by the
        // command if not: either way it is the page that draws after this point.
        const before = pages.length;
        const doc = await vscode.workspace.openTextDocument(book);
        const editor = await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        const byItself = await until(20000, () => pages.length > before && drewOnce(pages[pages.length - 1]));
        if (!byItself) { await vscode.commands.executeCommand('lilysharp.openPreviewToSide'); }
        await until(60000, () => pages.length > before && drewOnce(pages[pages.length - 1]));
        const page = pages[pages.length - 1];
        check('the book\'s preview opens and draws', pages.length > before && drewOnce(page), `opened by itself ${byItself}, pages ${before} -> ${pages.length}; from the page: ${page.fromPage.map(m => m && (m.type === 'webviewPerf' ? 'webviewPerf(' + String(m.text).slice(0, 40) + ')' : m.type)).join(' ')}`);
        await sleep(1500);
        check('the page\'s script runs with no error', pageErrors(page).length === 0, pageErrors(page).join('\n'));
        check('the extension listens to the page', page.listeners.length > 0, page.listeners.length);
        check('the book opens with no error', lilyDiagnostics(book).length === 0, lilyDiagnostics(book).map(d => d.message).join('\n'));

        // R3: a note written over is drawn again; a mistake is in the problems, and gone when undone.
        let n = page.toPage.length;
        await replaceOnce(editor, "c'4 d e f |", "c'4 d e g |");
        const redrawn = await until(15000, () => page.toPage.slice(n).some(m => m.type === 'updateContent'));
        check('R3 a note written over is drawn again', redrawn, page.toPage.slice(n).map(m => m.type).join(' '));
        await replaceOnce(editor, "d e g |", "d e g-. |");
        const flagged = await until(15000, () => diagnosticsOf(book, /staccato shorthand/).length > 0);
        check('R3 a mistake is in the problems', flagged, '(no error came)');
        // R4: the light bulb on it mends it.
        const wrong = diagnosticsOf(book, /staccato shorthand/)[0];
        /** @type {any[]} */
        const actions = wrong ? (await vscode.commands.executeCommand('vscode.executeCodeActionProvider', book, wrong.range)) || [] : [];
        const fix = actions.find(a => a.edit && a.kind && vscode.CodeActionKind.QuickFix.contains(a.kind));
        check('R4 the light bulb offers the fix', !!fix, (wrong ? wrong.message + '\n' : '') + actions.map(a => a.title).join('\n'));
        if (fix) { await vscode.workspace.applyEdit(fix.edit); }
        const mended = await until(15000, () => diagnosticsOf(book, /staccato shorthand/).length === 0);
        check('R3/R4 …and once mended it is gone from the problems', mended && doc.getText().includes('g@staccato'), vscode.languages.getDiagnostics(book).map(d => d.message).join('\n') + '\n' + doc.getText());

        // R4: after `@` the completion offers the articulations.
        const at = doc.getText().indexOf('g@staccato') + 2;
        /** @type {vscode.CompletionList | undefined} */
        const list = await vscode.commands.executeCommand('vscode.executeCompletionItemProvider', book, doc.positionAt(at), '@');
        const labels = (list ? list.items : []).map(i => typeof i.label === 'string' ? i.label : i.label.label);
        check('R4 after @ the completion offers staccato and fermata', labels.includes('staccato') && labels.includes('fermata'), labels.slice(0, 40).join(' '));

        // R5: a click on the page puts the caret there; the caret moved lights the bar on the page.
        const g = doc.getText().indexOf('g@staccato');
        send(page, { type: 'jumpToPosition', position: g });
        const jumped = await until(5000, () => vscode.window.visibleTextEditors.some(e => e.document === doc && e.selection.active.isEqual(doc.positionAt(g))));
        check('R5 a click on the page puts the caret on the note', jumped, vscode.window.visibleTextEditors.map(e => doc.offsetAt(e.selection.active)).join(' ') + ' (wanted ' + g + ')');
        n = page.toPage.length;
        const shown = vscode.window.visibleTextEditors.find(e => e.document === doc) || editor;
        const c = doc.getText().indexOf("c1 |");
        shown.selection = new vscode.Selection(doc.positionAt(c), doc.positionAt(c));
        const lit = await until(5000, () => page.toPage.slice(n).some(m => m.type === 'highlightRange' || m.type === 'highlightPosition'));
        check('R5 the caret moved lights its place on the page', lit, page.toPage.slice(n).map(m => m.type).join(' '));

        // R12: Export writes each format from the page's Export (the dialog answered here).
        await doc.save();
        fs.mkdirSync(path.join(WORK, 'out'), { recursive: true });
        for (const ext of ['svg', 'pdf', 'png', 'mid', 'ly', 'xml', 'wav']) {
            const file = path.join(WORK, 'out', 'book.' + ext);
            saveAs = vscode.Uri.file(file);
            const asked = answered.save;
            send(page, { type: 'export' });
            const wrote = await until(30000, () => fs.existsSync(file) && fs.statSync(file).size > 0);
            check(`R12 Export writes .${ext}`, answered.save === asked + 1 && wrote, `save dialog answered ${answered.save - asked}, file ${fs.existsSync(file) ? fs.statSync(file).size + ' B' : 'not there'}; said: ${told.join(' | ')}`);
        }
        const svg = path.join(WORK, 'out', 'book.svg');
        check('R12 …the SVG is a score', fs.existsSync(svg) && /<svg[\s>]/.test(fs.readFileSync(svg, 'utf8')));
        const mid = path.join(WORK, 'out', 'book.mid');
        check('R12 …the MIDI file is one', fs.existsSync(mid) && fs.readFileSync(mid).subarray(0, 4).toString('latin1') === 'MThd');
        const wav = path.join(WORK, 'out', 'book.wav');
        const wavBytes = fs.existsSync(wav) ? fs.readFileSync(wav) : Buffer.alloc(0);
        const data = wavBytes.indexOf('data', 12, 'latin1');
        const sounding = data > 0 && wavBytes.subarray(data + 8).some(b => b !== 0);
        check('R12 …the WAV is one, and not silent', wavBytes.subarray(0, 4).toString('latin1') === 'RIFF' && wavBytes.subarray(8, 12).toString('latin1') === 'WAVE' && sounding,
            `${wavBytes.length} B, data at ${data}, sounding ${sounding}`);
        const pdf = path.join(WORK, 'out', 'book.pdf');
        check('R12 …the PDF is one', fs.existsSync(pdf) && fs.readFileSync(pdf).subarray(0, 5).toString('latin1') === '%PDF-');

        // R15: a ```lily# fence in Markdown is drawn as the score.
        const md = '# Song\n\n```lily#\npart p { }\nsection A { p { c\'4 d\' e\' f\' | } }\nform { A }\nscore { staff p }\n```\n';
        let html = '';
        const fenced = await until(30000, async () => {
            html = String(await vscode.commands.executeCommand('markdown.api.render', md));
            return /<svg[\s>]/.test(html);
        });
        check('R15 a lily# fence in Markdown is drawn', fenced, html.slice(0, 600));

        await sleep(1000);
        check('the page drew everything with no script error', pageErrors(page).length === 0, pageErrors(page).join('\n'));
    } catch (e) {
        fail++;
        say('THREW ' + (e && /** @type {any} */ (e).stack || e));
    } finally {
        say(`pass ${pass} / fail ${fail}`);
        say('DONE');
    }
    if (fail > 0) { throw new Error(`${fail} check(s) failed`); }
};
