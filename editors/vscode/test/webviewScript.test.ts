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

// The preview's page script lives inside a TypeScript TEMPLATE LITERAL in
// src/extension.ts (getWebviewContent), so it is a string to tsc and esbuild:
// a syntax error in it passes both and surfaces only when the preview opens,
// as a page that stays on "Loading preview". Two spellings that are fine in a
// .js file are not fine there — a backtick in a comment ends the template, and
// a regex backslash is the template's own escape (\s becomes s, \/ becomes /,
// which ended a regex early and took the whole script down on 2026-09-04).
// This evaluates the template as TypeScript will and parses every <script>
// with V8.

import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import * as vm from 'node:vm';
import { extensionSource } from './extensionSource';

describe('the preview page script', () => {
    it('parses once the template literal that carries it has been evaluated', () => {
        const source = extensionSource();
        const open = 'return `<!DOCTYPE html>';
        const start = source.indexOf(open) + 'return '.length;
        const end = source.indexOf('</html>`;', start) + '</html>`'.length;
        assert.ok(start > 'return '.length && end > start, 'the webview template was not found');
        // The template's own substitutions (the theme, the nonce…) are not what
        // is under test; any word stands in for them.
        const template = source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X');
        const html = new vm.Script(template).runInNewContext({}) as string;
        const scripts = [...html.matchAll(/<script[^>]*>([\s\S]*?)<\/script>/g)];
        assert.ok(scripts.length >= 2, 'expected the page to carry its scripts');
        for (const [, body] of scripts) {
            assert.doesNotThrow(() => new vm.Script(body), 'the page script does not parse');
        }
    });
});

// The page's offsets read back after a group reconcile (offsetsDisagree): the guard that
// replaces a page whose reused groups kept a stale data-pos (owner report 2026-10-11 —
// selecting a note lit another one until the preview was reopened). The DOM is not
// available here, so the function is taken out of the evaluated page script and handed
// pages made of plain objects: what it reads is each element's attributes, in order.
describe('the preview reads its offsets back after a reconcile', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const head = 'function offsetsDisagree(';
    const at = html.indexOf(head);
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    // The selector of the offset-carrying elements, as the page script spells it.
    const SOURCE_SELECTOR = /const SOURCE_SELECTOR = '([^']*)'/.exec(html)?.[1];
    const offsetsDisagree = new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({ SOURCE_SELECTOR }) as
        (page: unknown, markup: string) => string | null;

    type Attr = { name: string; value: string };
    const page = (...els: Attr[][]) => ({ querySelectorAll: () => els.map(attributes => ({ attributes })) });
    const pos = (v: string): Attr => ({ name: 'data-pos', value: v });
    const alt = (v: string): Attr => ({ name: 'data-alt', value: v });
    const markup = '<g><path d="M0" data-pos="12"/><rect data-pos="30" data-alt="31 40"/><text class="x">a</text></g>';

    it('finds the function in the page script', () => {
        assert.ok(at >= 0 && close > at, 'offsetsDisagree is not in the page script');
    });
    it('says nothing when every offset agrees, data-alt included, in attribute order', () => {
        assert.equal(offsetsDisagree(page([pos('12')], [pos('30'), alt('31 40')]), markup), null);
    });
    it('names the first offset a reused group kept stale', () => {
        const why = offsetsDisagree(page([pos('12')], [pos('38'), alt('31 40')]), markup);
        assert.match(why ?? '', /#1 drawn data-pos=38, markup data-pos=30/);
    });
    it('reads a bar\'s written place (data-start) as an offset too', () => {
        const start = (v: string): Attr => ({ name: 'data-start', value: v });
        const withBar = markup + '<rect class="bar-staff" data-start="50"/>';
        assert.equal(offsetsDisagree(page([pos('12')], [pos('30'), alt('31 40')], [start('50')]), withBar), null);
        assert.match(offsetsDisagree(page([pos('12')], [pos('30'), alt('31 40')], [start('47')]), withBar) ?? '',
            /data-start=47, markup data-start=50/);
    });
    it('notices an element too many or too few', () => {
        assert.notEqual(offsetsDisagree(page([pos('12')]), markup), null);
        assert.notEqual(offsetsDisagree(page([pos('12')], [pos('30'), alt('31 40')], [pos('99')]), markup), null);
    });
});

// Dragging the sheet scrolls it (installDragScroll, owner request 2026-10-12) without taking
// the click that jumps to the editor: the function is taken out of the page script and handed
// a scroller and a document made of plain objects that record their listeners.
describe('the preview scrolls when the sheet is dragged', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const head = 'function installDragScroll(';
    const at = html.indexOf(head);
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    const install = new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({ Math }) as
        (scroller: unknown, doc: unknown) => void;

    type Handler = (e: Record<string, unknown>) => void;
    function sheet() {
        const on: Record<string, Handler[]> = {}, onDoc: Record<string, Handler[]> = {};
        const classes = new Set<string>();
        const scroller = {
            scrollLeft: 100, scrollTop: 500, clientLeft: 0, clientTop: 0, clientWidth: 800, clientHeight: 600,
            getBoundingClientRect: () => ({ left: 0, top: 40 }),
            setPointerCapture: () => { },
            classList: { add: (c: string) => classes.add(c), remove: (c: string) => classes.delete(c) },
            addEventListener: (t: string, h: Handler) => (on[t] ??= []).push(h),
        };
        const doc = { addEventListener: (t: string, h: Handler) => (onDoc[t] ??= []).push(h) };
        install(scroller, doc);
        const note = { closest: () => null };
        const fire = (t: string, e: Record<string, unknown>) =>
            (on[t] ?? []).forEach(h => h({ pointerId: 1, pointerType: 'mouse', button: 0, target: note, ...e }));
        // What the page's own click handler would get: true when the click reaches it.
        const click = () => {
            let reached = true;
            const e = { stopImmediatePropagation: () => { reached = false; }, preventDefault: () => { } };
            (onDoc['click'] ?? []).forEach(h => h(e));
            return reached;
        };
        return { scroller, classes, fire, click };
    }

    it('finds the function in the page script', () => {
        assert.ok(at >= 0 && close > at, 'installDragScroll is not in the page script');
    });
    it('scrolls with the mouse, and the click that ends the drag does not jump', () => {
        const s = sheet();
        s.fire('pointerdown', { clientX: 300, clientY: 300 });
        s.fire('pointermove', { clientX: 260, clientY: 180 });
        assert.deepEqual([s.scroller.scrollLeft, s.scroller.scrollTop], [140, 620]);
        assert.ok(s.classes.has('dragging'));
        s.fire('pointerup', { clientX: 260, clientY: 180 });
        assert.ok(!s.classes.has('dragging'));
        assert.equal(s.click(), false);
        // …and the next plain click on a note jumps as before.
        s.fire('pointerdown', { clientX: 300, clientY: 300 });
        s.fire('pointerup', { clientX: 300, clientY: 300 });
        assert.equal(s.click(), true);
    });
    it('keeps a click that wobbles less than the slop a click', () => {
        const s = sheet();
        s.fire('pointerdown', { clientX: 300, clientY: 300 });
        s.fire('pointermove', { clientX: 302, clientY: 297 });
        s.fire('pointerup', { clientX: 302, clientY: 297 });
        assert.deepEqual([s.scroller.scrollLeft, s.scroller.scrollTop], [100, 500]);
        assert.equal(s.click(), true);
    });
    it('leaves shift-click, other buttons, touch, the scroll bar and controls alone', () => {
        for (const e of [{ shiftKey: true }, { button: 2 }, { pointerType: 'touch' },
            { clientX: 805 }, { target: { closest: () => ({}) } }]) {
            const s = sheet();
            s.fire('pointerdown', { clientX: 300, clientY: 300, ...e });
            s.fire('pointermove', { clientX: 200, clientY: 100 });
            s.fire('pointerup', {});
            assert.deepEqual([s.scroller.scrollLeft, s.scroller.scrollTop], [100, 500], JSON.stringify(e));
            assert.equal(s.click(), true, JSON.stringify(e));
        }
    });
});

// The scan view's slider hides the same marks in the preview (owner's request 2026-10-12):
// hiddenTodoCss turns the keys into one stylesheet. Lifted out of the page script like the
// functions above.
describe('the preview hides the marks the scan view hides', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const at = html.indexOf('function hiddenTodoCss(');
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    const css = new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({ String }) as (keys: string[]) => string;

    it('hides every piece of a hidden key but the music it rings', () => {
        const rule = css(['b2', 'b11-p1-n1']);
        for (const sel of ['path', 'ellipse', 'rect', 'line']) {
            assert.ok(rule.includes(`#svgContainer ${sel}[data-todo="b2"]`), sel);
        }
        assert.ok(rule.includes('#svgContainer text[data-todo="b11-p1-n1"]:not(.music)'));
        assert.ok(!/text\[data-todo="b2"\][,{ ]/.test(rule), 'the ringed glyph would vanish');
        assert.match(rule, /\{ display: none; \}$/);
    });
    it('writes nothing for no key, and cannot be broken out of by a quote', () => {
        assert.equal(css([]), '');
        assert.ok(!css(['a"] body {x']).includes('"]  body'));
        assert.equal(css(['a"b']).match(/"/g)!.length % 2, 0);
    });
});

// A click on a bar goes to where it is written (barStaffAt, owner request 2026-10-14): the
// server's rect.bar-staff boxes take no pointer events, so the page finds the one under the
// click by its geometry. Lifted out of the page script like the functions above and handed a
// container of plain boxes.
describe('the preview finds the bar a click lands on', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const at = html.indexOf('function barStaffAt(');
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    // Two bars of two staves, 40 px tall, 100 px apart; the next system 400 px down.
    const box = (name: string, left: number, top: number) =>
        ({ name, getBoundingClientRect: () => ({ left, right: left + 200, top, bottom: top + 40, height: 40 }) });
    const boxes = [box('1 upper', 0, 100), box('1 lower', 0, 200), box('2 upper', 200, 100), box('2 lower', 200, 200),
        box('3 upper', 0, 600)];
    const svgContainer = { querySelectorAll: (sel: string) => sel === 'rect.bar-staff' ? boxes : [] };
    const barStaffAt = new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({ svgContainer, Infinity }) as
        (x: number, y: number) => { name: string } | null;

    it('finds the function in the page script', () => {
        assert.ok(at >= 0 && close > at, 'barStaffAt is not in the page script');
    });
    it('takes the bar and the staff under the click', () => {
        assert.equal(barStaffAt(50, 120)?.name, '1 upper');
        assert.equal(barStaffAt(250, 230)?.name, '2 lower');
    });
    it('takes the nearest staff of the bar beside a staff (a lyric line, the gap between staves)', () => {
        assert.equal(barStaffAt(50, 150)?.name, '1 upper');
        assert.equal(barStaffAt(250, 180)?.name, '2 lower');
        assert.equal(barStaffAt(50, 300)?.name, '1 lower');
    });
    it('takes nothing more than two staff heights from every staff, or beside every bar', () => {
        assert.equal(barStaffAt(50, 400), null);
        assert.equal(barStaffAt(450, 120), null);
    });
});

// The bar the editor's caret is in stays lit (lightCaretBar, owner's request 2026-10-14): a bar
// whose written stretch (data-span) holds the caret, or just after its closing bar line, or the
// start of the token under the caret. Lifted out of the page script like the functions above.
describe('the preview lights the bar the caret is in', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const at = html.indexOf('function lightCaretBar(');
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    const bar = (span: string) => {
        const cls = new Set<string>();
        return { cls, getAttribute: () => span, classList: { add: (c: string) => cls.add(c), remove: (c: string) => cls.delete(c) } };
    };
    // bar 1 "c''1 |" at 10..15; then a line "voice { d''2 e'' } |" from 17 to 31, whose bar 2 —
    // its first note to its bar line — is 25..31.
    const bars = [bar('10 15'), bar('25 31')];
    const svgContainer = { querySelectorAll: (sel: string) => sel.includes('.caret') ? bars.filter(b => b.cls.has('caret')) : bars };
    // The bars' stretches as the page keeps them, page by page (livePageFacts: [rect, from, to, …]) — two pages here.
    const livePageFacts = () => bars.map(b => ({ spans: [b, ...b.getAttribute().split(' ').map(Number)] }));
    const light = new vm.Script('(() => { let caretAt = -1, caretToken = -1, caretLineEnd = -1; return ' + html.slice(at, close) + '; })()')
        .runInNewContext({ svgContainer, livePageFacts, Number, parseInt, Infinity }) as (caret?: number, token?: number, lineEnd?: number) => void;
    const lit = () => bars.map(b => b.cls.has('caret'));

    it('finds the function in the page script', () => {
        assert.ok(at >= 0 && close > at, 'lightCaretBar is not in the page script');
    });
    it('lights the bar holding the caret, one at a time', () => {
        light(12, 10); assert.deepEqual(lit(), [true, false]);
        light(27, 25); assert.deepEqual(lit(), [false, true]);
    });
    it('keeps the bar just closed lit after its bar line, and none in the gap or outside', () => {
        light(16, -1); assert.deepEqual(lit(), [true, false]);
        light(5, -1); assert.deepEqual(lit(), [false, false]);
    });
    it('lights the bar a caret before its first note is on, on the same line (on "voice {")', () => {
        // A caret on "voice" (18, its token at 17) lights bar 2, whose first note is later on the line.
        light(18, 17, 31); assert.deepEqual(lit(), [false, true]);
        // The same caret with the line ending before bar 2 starts: nothing.
        light(18, 17, 22); assert.deepEqual(lit(), [false, false]);
        // A caret inside bar 1 lights bar 1 alone, not the next one on the line.
        light(12, 10, 31); assert.deepEqual(lit(), [true, false]);
    });
    it('lights again what it lit when called with no caret (after a render)', () => {
        light(12, 10);
        for (const b of bars) b.cls.clear();
        light(); assert.deepEqual(lit(), [true, false]);
    });
});

// The frames the preview draws for an OMR reader's marks (applyBarFlags): what each mark covers
// on the scan, part for part (owner's request 2026-10-17) — the staff's bars whose first note is
// on one of the mark's lines, or, for a mark the scan does not know, the one whose written
// stretch holds where it is written.
describe('the preview frames what the scan boxes', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const at = html.indexOf('function applyBarFlags(');
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    // The frames are rects of their own (rect.flag-frame) beside the staff's bars; the fakes
    // record them as the page would hold them.
    type Frame = { attrs: Record<string, string>; remove: () => void };
    const frames: Frame[] = [];
    const parent = { insertBefore: (f: Frame) => frames.push(f) };
    const staff = (first: number, span: string | undefined, x: number) => ({
        x,
        getAttribute: (n: string) => n === 'data-start' ? String(first) : n === 'data-span' ? span ?? null
            : n === 'x' ? String(x) : n === 'y' ? '100' : n === 'width' ? '50' : '20',
        hasAttribute: (n: string) => n === 'data-span' && span !== undefined,
        parentNode: parent, nextSibling: null,
        getScreenCTM: (): unknown => null,   // not laid out: no memo is looked for
    });
    // Bar 4 of three parts, each written on its own line: rh at 100.., lh at 200.., vc at 300..;
    // and the rh bar printed again (a section played twice), from the same place.
    const staves = [staff(100, '100 120', 0), staff(200, '200 230', 1), staff(300, '300 320', 2), staff(100, '100 120', 3)];
    const svgContainer = { querySelectorAll: (sel: string) => sel.includes('flag-frame') ? [...frames] : staves };
    const document = {
        createElementNS: () => {
            const attrs: Record<string, string> = {};
            const f: Frame & { setAttribute: (k: string, v: unknown) => void } = {
                attrs,
                setAttribute: (k, v) => { attrs[k] = String(v); },
                remove: () => { const i = frames.indexOf(f); if (i >= 0) frames.splice(i, 1); },
            };
            return f;
        },
    };
    const applyWith = new vm.Script('(marks => { let flaggedMarks = marks; return ' + html.slice(at, close) + '; })')
        .runInNewContext({ svgContainer, document, Number, parseInt }) as (marks: unknown[]) => () => void;
    const framed = () => staves.map(s => frames.some(f => f.attrs.d.startsWith('M ' + s.x + ' ')));

    it('finds the function in the page script', () => {
        assert.ok(at >= 0 && close > at, 'applyBarFlags is not in the page script');
    });
    it('frames the staff\'s bars written on the mark\'s lines — one part, two, or every one', () => {
        applyWith([{ at: 205, lines: [[200, 230]] }])();
        assert.deepEqual(framed(), [false, true, false, false]);
        // The frame is the scan's box: the bar's width, two staff spaces (half a staff) above and below.
        assert.equal(frames[0].attrs.d, 'M 1 90 H 51 M 51 90 V 130 M 1 130 H 51 M 1 90 V 130');
        assert.equal(frames[0].attrs['pointer-events'], 'none');
        applyWith([{ at: 101, lines: [[100, 120], [200, 230]] }])();      // a length mark: rh and lh are off
        assert.deepEqual(framed(), [true, true, false, true]);             // …and the rh copy too
        applyWith([{ at: 101, lines: [[100, 120], [200, 230], [300, 320]] }])();
        assert.deepEqual(framed(), [true, true, true, true]);
    });
    it('frames the one bar holding a mark the scan does not know, and clears what it framed before', () => {
        applyWith([{ at: 305, lines: [] }])();
        assert.deepEqual(framed(), [false, false, true, false]);
        applyWith([{ at: 305 }])();
        assert.deepEqual(framed(), [false, false, true, false]);
        applyWith([])();
        assert.deepEqual(framed(), [false, false, false, false]);
    });
    // An @todo memo an edge of the frame would run through (owner's report and decision
    // 2026-10-27, tabi-13.lys: "枠線の y は狭めないでほしい"): the edge breaks a quarter space clear
    // of the memo's words, and the frame keeps its size.
    it('breaks its edges round the memos, and keeps its size', () => {
        const at2 = html.indexOf('function applyBarFlags(');
        const identity = { inverse: () => identity };
        const point = class { constructor(public x: number, public y: number) {} matrixTransform() { return this; } };
        const bar = { ...staff(200, '200 230', 0), getScreenCTM: () => identity };
        const box = (left: number, right: number, top: number, bottom: number) => ({ left, right, top, bottom });
        const run = (memos: unknown[]) => {
            frames.length = 0;
            new vm.Script('(marks => { let flaggedMarks = marks; return ' + html.slice(at2, close) + '; })')
                .runInNewContext({
                    svgContainer: { querySelectorAll: (sel: string) => sel.includes('flag-frame') ? [...frames] : [bar] },
                    document, Number, parseInt, Math, DOMPoint: point, memoBoxes: () => memos,
                })([{ at: 205, lines: [[200, 230]] }])();
            return frames[0].attrs.d;
        };
        const whole = 'M 0 90 H 50 M 50 90 V 130 M 0 130 H 50 M 0 90 V 130';
        assert.equal(run([]), whole);
        // Over the staff, out past the bar's right: the top edge and the right one break.
        assert.equal(run([box(10, 80, 84, 95)]), 'M 0 90 H 8.75 M 50 96.25 V 130 M 0 130 H 50 M 0 90 V 130');
        // Under it: the bottom edge and the right one.
        assert.equal(run([box(10, 80, 125, 136)]), 'M 0 90 H 50 M 50 90 V 123.75 M 0 130 H 8.75 M 0 90 V 130');
        // Within the bar's width: the top edge only, on both sides of the words.
        assert.equal(run([box(10, 40, 84, 95)]), 'M 0 90 H 8.75 M 41.25 90 H 50 M 50 90 V 130 M 0 130 H 50 M 0 90 V 130');
        assert.equal(run([box(60, 80, 84, 95)]), whole);     // beside the bar
        assert.equal(run([box(10, 80, 70, 80)]), whole);     // clear above the frame
    });
});

// Play from Here left the menu (owner's decision 2026-11-19; it was there from 2026-10-26): Play
// starts at the A flag, which a click on a bar moves.
describe('the preview no longer offers Play from Here', () => {
    const source = extensionSource();
    const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
    it('has neither the menu item, nor its key, nor its start point', () => {
        assert.ok(!manifest.contributes.menus['webview/context'].some((m: { command: string }) => m.command === 'lilysharp.previewPlayFromHere'));
        assert.doesNotMatch(source, /lysPlayFrom|ctxPlayPos|ctxPlayFromHere|pendingStartPos|pendingFromHere|lysNote/);
    });
});

// Join Sections on the preview's right-click (owner's decision 2026-11-30, the counterpart of Split
// Section Here): only on the bar line between two sections — the left half of a section's first bar,
// the right half of its last — and Split not offered there.
describe('the preview offers Join Sections on the bar line between two sections', () => {
    const joinAt = pageFunction('joinAt', {}) as (prev: string | null, sec: string | null, next: string | null, right: boolean) =>
        { first: string; second: string } | null;
    const plain = (j: unknown) => j === null ? null : JSON.parse(JSON.stringify(j));
    it('joins the section before the line and the one after it', () => {
        // The left half of B's first bar: A before it.
        assert.deepEqual(plain(joinAt('A', 'B', 'B', false)), { first: 'A', second: 'B' });
        // The right half of A's last bar: B after it.
        assert.deepEqual(plain(joinAt('A', 'A', 'B', true)), { first: 'A', second: 'B' });
        // A one-bar section: its left half joins it with the one before, its right half with the one after.
        assert.deepEqual(plain(joinAt('A', 'B', 'C', false)), { first: 'A', second: 'B' });
        assert.deepEqual(plain(joinAt('A', 'B', 'C', true)), { first: 'B', second: 'C' });
    });
    it('offers nothing inside a section, nor between two plays of the same one, nor at the piece\'s ends', () => {
        assert.equal(joinAt('A', 'A', 'A', false), null);
        assert.equal(joinAt('A', 'A', 'A', true), null);
        assert.equal(joinAt('A', 'A', 'B', false), null);     // the left half of A's last bar
        assert.equal(joinAt('A', 'B', 'B', true), null);      // the right half of B's first bar
        assert.equal(joinAt('A', 'A', 'A', false), null);     // form { A A }: the second A's first bar
        assert.equal(joinAt(null, 'A', 'A', false), null);    // the piece's first bar
        assert.equal(joinAt('B', 'B', null, true), null);     // its last
        assert.equal(joinAt(null, null, null, true), null);   // a score of one section: no data-sn
    });
    it('reads the sections off the bars\' data-sn by measure, and drops Split there', () => {
        const source = extensionSource();
        assert.match(source, /const m = measureOfStaffBox\(r\);\s*if \(m >= 0\) \{\s*const bars = abBars\(\);\s*const playedIn = k => \(bars\[k\] && bars\[k\]\.rect\.getAttribute\('data-sn'\)\) \|\| null;\s*ctxJoin = joinAt\(playedIn\(m - 1\), playedIn\(m\), playedIn\(m \+ 1\), rightHalf\);/);
        assert.match(source, /if \(ctxJoin\) ctxCutAt = -1;[\s\S]{0,2000}lysCanCut: ctxCutAt >= 0,/);
        assert.match(source, /lysCanJoin: ctxJoin !== null,\s*lysJoinFirst: ctxJoin \? ctxJoin\.first : '',\s*lysJoinSecond: ctxJoin \? ctxJoin\.second : '',/);
        // The command: the shown file, the two names, a refusal under "Join Sections A and B".
        assert.match(source, /registerCommand\('lilysharp\.previewJoinSections', \(m\?: \{ lysJoinFirst\?: string; lysJoinSecond\?: string \}\) => \{[\s\S]{0,300}return joinSections\(shown\[0\], \[m\.lysJoinFirst, m\.lysJoinSecond\], `Join Sections \$\{m\.lysJoinFirst\} and \$\{m\.lysJoinSecond\}`\);/);
        const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
        const item = manifest.contributes.menus['webview/context'].find((m: { command: string }) => m.command === 'lilysharp.previewJoinSections');
        assert.deepEqual(item, { command: 'lilysharp.previewJoinSections', when: "webviewId == 'lilysharpPreview' && lysCanJoin", group: '3_sections@2' });
        assert.equal(manifest.contributes.menus.commandPalette.find((m: { command: string }) => m.command === 'lilysharp.previewJoinSections')?.when, 'false');
        assert.equal(manifest.contributes.commands.find((c: { command: string }) => c.command === 'lilysharp.previewJoinSections')?.title, 'Join Sections Here');
    });
});

// The page script's own function, taken out of the evaluated template.
function pageFunction(name: string, context: Record<string, unknown>): unknown {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;
    const at = html.indexOf('function ' + name + '(');
    assert.ok(at >= 0, name + ' is not in the page script');
    let depth = 0, close = -1;
    for (let i = html.indexOf('{', at); i < html.length; i++) {
        if (html[i] === '{') depth++;
        else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
    }
    // (the view the notes are followed in: the whole pane, no window open over it — unless the test says another)
    const pane = context.mainContent as { getBoundingClientRect?: () => unknown } | undefined;
    const view = pane && pane.getBoundingClientRect ? { followView: () => pane.getBoundingClientRect!() } : {};
    // (the page's own state the follow-along reads, as the page declares it, unless the test says otherwise)
    return new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({ Math, Infinity, Array, Number, followTopTarget: null, ...view, ...context });
}

// Owner's reports 2026-10-29: in `form { A B A }` playing A lit both of its printed copies, and a
// song's playback shook the view between pages. getBBox is in each system's own frame, so copies
// on two systems at one x stood 0 apart; and a page draws a hi-hat's heads again in its overlay
// after its systems, so the DOM is not in time order. A copy is what stands in one bar's column,
// close across; the copies come in the order of the bars.
describe('the preview tells a note\'s printed copies apart by their bars', () => {
    const rect = (left: number, top: number, w: number, h: number) => ({ left, top, right: left + w, bottom: top + h, width: w, height: h });
    // Two systems, two bars each, a box over each bar's staff lines; the second system 20 below.
    const bars = [rect(0, 0, 50, 4), rect(50, 0, 50, 4), rect(0, 20, 50, 4), rect(50, 20, 50, 4)];
    // An element at (x, y) on the page; its own frame's y is the same on every system (local).
    // (system: the g.system it is drawn in — none for the page's overlay, and for these plain cases)
    const el = (x: number, y: number, local = y % 20, system: string | null = null) => ({
        id: x + ',' + y,
        closest: () => system,
        getBBox: () => ({ x, y: local }),
        getBoundingClientRect: () => rect(x, y, 1, 1),
    });
    const clusterByGaps = pageFunction('clusterByGaps', {});
    const cluster = (boxes: ReturnType<typeof rect>[]) => pageFunction('clusterInstances', {
        svgContainer: { querySelectorAll: () => boxes.map(b => ({ getBoundingClientRect: () => b, getBBox: () => ({ width: b.width }), closest: () => (b.top < 10 ? 'upper' : 'lower') })) },
        clusterByGaps,
    }) as (m: unknown[]) => { id: string }[][];
    // The copies by their elements, as arrays of this realm (the function's are the vm's).
    const ids = (copies: { id: string }[][]) => Array.from(copies, c => Array.from(c, e => e.id).join(' '));

    it('splits two copies at one x on two systems, a note under the staff with its bar', () => {
        // A chord at the start of each system, its lower head under the staff lines.
        assert.deepEqual(ids(cluster(bars)([el(5, 2), el(5, 6), el(5, 22), el(5, 26)])), ['5,2 5,6', '5,22 5,26']);
    });
    it('puts the copies in the order of the bars, whatever the order of the DOM', () => {
        // A page's systems, then its overlay drawing the same heads again: four bars, four copies.
        const page = [el(5, 2), el(55, 2), el(5, 22), el(55, 22), el(6, 2), el(56, 2), el(6, 22), el(56, 22)];
        assert.deepEqual(ids(cluster(bars)(page)), ['5,2 6,2', '55,2 56,2', '5,22 6,22', '55,22 56,22']);
    });
    it('splits a phrase written twice in one bar, and keeps a mark beyond the bars with its note', () => {
        assert.deepEqual(ids(cluster(bars)([el(5, 2), el(30, 2)])), ['5,2', '30,2']);
        assert.deepEqual(ids(cluster(bars)([el(5, 2), el(120, 2), el(55, 2)])), ['5,2 120,2', '55,2']);
    });
    // Owner's report 2026-11-19 (a string quartet, its first violin on ledger lines over the
    // staff): the bar lit jumped to the one over it on the system above, which was as near.
    it('keeps a note high over its staff with its own system, nearer though the one above is', () => {
        // Between the systems, nearer the upper (6.5 from it, 9.5 from its own).
        assert.deepEqual(ids(cluster(bars)([el(5, 2, 2, 'upper'), el(5, 10, 10, 'lower')])), ['5,2', '5,10']);
        assert.deepEqual(ids(cluster(bars)([el(5, 10, 10, 'lower'), el(5, 22, 2, 'lower')])), ['5,10 5,22']);
        const boxEls = bars.map((b, i) => ({ m: i, getBoundingClientRect: () => b }));
        const inSystem = (s: string) => ({ querySelectorAll: () => boxEls.filter(b => (b.getBoundingClientRect().top < 10 ? 'upper' : 'lower') === s) });
        const barBoxElOf = pageFunction('barBoxElOf', { svgContainer: { querySelectorAll: () => boxEls } }) as (e: unknown) => { m: number };
        const note = (system: unknown) => ({ getBoundingClientRect: () => rect(55, 10, 1, 1), closest: () => system });
        assert.equal(barBoxElOf(note(inSystem('lower'))).m, 3);
        assert.equal(barBoxElOf(note(null)).m, 1);   // (drawn in no system: the nearest of the page's)
    });
    it('falls back to the gaps where the page draws no bars', () => {
        assert.deepEqual(ids(cluster([])([el(5, 2), el(5, 12, 12)])), ['5,2 5,12']);
        assert.deepEqual(ids(cluster([])([el(5, 2), el(5, 30, 30)])), ['5,2', '5,30']);
    });
});

// Owner's request 2026-10-29: the Range and practice panels move where they are dragged, inside
// the preview, and never so far that they cannot be taken back.
describe('the preview\'s panels are dragged, and kept where they can be taken back', () => {
    type Panel = {
        hidden: boolean; dataset: Record<string, string>; style: Record<string, string>;
        width: number; height: number; getBoundingClientRect: () => { left: number; top: number; width: number; height: number };
    };
    const panel = (left: number, top: number): Panel => {
        const p: Panel = {
            hidden: false, dataset: { moved: '1' }, style: { left: left + 'px', top: top + 'px' }, width: 300, height: 200,
            getBoundingClientRect: () => ({ left: parseFloat(p.style.left), top: parseFloat(p.style.top), width: p.width, height: p.height }),
        };
        return p;
    };
    const clamp = pageFunction('clampPanel', {
        PANEL_KEEP: 48,
        window: { innerWidth: 800, innerHeight: 600 },
        document: { querySelector: () => ({ getBoundingClientRect: () => ({ bottom: 40 }) }) },
    }) as (p: Panel) => void;
    const at = (p: Panel) => [parseFloat(p.style.left), parseFloat(p.style.top)];

    it('leaves a panel where it was put inside the preview', () => {
        const p = panel(200, 100);
        clamp(p);
        assert.deepEqual(at(p), [200, 100]);
        assert.equal(p.style.right, 'auto');
    });
    it('lets it go past an edge, cut off there, but keeps 48 px of it in sight', () => {
        const left = panel(-500, 100); clamp(left);
        assert.deepEqual(at(left), [48 - 300, 100]);
        const right = panel(900, 100); clamp(right);
        assert.deepEqual(at(right), [800 - 48, 100]);
        const down = panel(200, 900); clamp(down);
        assert.deepEqual(at(down), [200, 600 - 48]);
    });
    it('goes up behind the toolbar, keeping as much in sight below it as on the other sides', () => {
        const behind = panel(200, 10); clamp(behind);
        assert.deepEqual(at(behind), [200, Math.max(10, 40 + 48 - behind.height)]);
        const up = panel(200, -3000); clamp(up);
        assert.deepEqual(at(up), [200, 40 + 48 - up.height]);
    });
    it('stands behind the toolbar, which stays whole', () => {
        const source = extensionSource();
        const z = (rule: string) => Number(new RegExp(`${rule} \\{[^}]*?z-index: (\\d+)`).exec(source)?.[1]);
        assert.ok(z('\\.range-panel') < z('\\.toolbar'), `${z('\\.range-panel')} / ${z('\\.toolbar')}`);
    });
    it('keeps its own width wherever it stands, so nothing inside moves at the window\'s edge', () => {
        const source = extensionSource();
        assert.match(source, /\.range-panel \{[^}]*?width: max-content;/);
    });
    it('does not touch a panel never moved, or one hidden', () => {
        const p = panel(-500, 100); p.dataset = {}; clamp(p);
        assert.deepEqual(at(p), [-500, 100]);
        const h = panel(-500, 100); h.hidden = true; clamp(h);
        assert.deepEqual(at(h), [-500, 100]);
    });
    it('stands the panel pressed or opened last in front of the others, all under the toolbar', () => {
        const range = { style: {} as { zIndex?: string } };
        const tempo = { style: {} as { zIndex?: string } };
        const practice = { style: {} as { zIndex?: string } };
        const raise = pageFunction('raisePanel', { rangePanel: range, tempoPanel: tempo, practicePanel: practice }) as (p: unknown) => void;
        raise(range);
        assert.ok(Number(range.style.zIndex) > Number(practice.style.zIndex));
        assert.ok(Number(range.style.zIndex) > Number(tempo.style.zIndex));
        raise(practice);
        assert.ok(Number(practice.style.zIndex) > Number(range.style.zIndex));
        assert.ok(Number(practice.style.zIndex) > Number(tempo.style.zIndex));
        raise(tempo);
        assert.ok(Number(tempo.style.zIndex) > Number(range.style.zIndex));
        assert.ok(Number(tempo.style.zIndex) > Number(practice.style.zIndex));
        assert.ok(Number(tempo.style.zIndex) < 10, 'the toolbar is 10');
        const source = extensionSource();
        assert.match(source, /addEventListener\('pointerdown', \(e\) => \{\s*raisePanel\(panel\);/);
        assert.match(source, /if \(rangePanel\.hidden\) return;\s*raisePanel\(rangePanel\);/);
        assert.match(source, /practicePanel\.hidden = false;\s*raisePanel\(practicePanel\);/);
        assert.match(source, /tempoPanel\.hidden = false;\s*raisePanel\(tempoPanel\);/);
    });
    it('is installed on the three panels, left alone by their inputs, and kept on a resize', () => {
        const source = extensionSource();
        assert.match(source, /installPanelDrag\(rangePanel\);\s*installPanelDrag\(tempoPanel\);\s*installPanelDrag\(practicePanel\);/);
        assert.match(source, /e\.target\.closest\('input, select, textarea'\)\) return;/);
        // …each as tall as the room under the header, again on a resize (owner's report 2026-11-30).
        assert.match(source, /window\.addEventListener\('resize', \(\) => \{\s*fitPanelHeight\(rangePanel\); fitPanelHeight\(tempoPanel\); fitPanelHeight\(practicePanel\);\s*clampPanel\(rangePanel\); clampPanel\(tempoPanel\); clampPanel\(practicePanel\);\s*\}\);/);
        assert.match(source, /fitPanelHeight\(practicePanel\);\s*if \(practicePanel\.dataset\.moved\)/);
        assert.match(source, /fitPanelHeight\(tempoPanel\);\s*if \(tempoPanel\.dataset\.moved\) clampPanel\(tempoPanel\);/);
        assert.match(source, /fitPanelHeight\(rangePanel\);\s*if \(rangePanel\.dataset\.moved\)/);
        assert.match(source, /panel\.style\.maxHeight = Math\.max\(160, window\.innerHeight - under - 12\) \+ 'px';/);
        assert.doesNotMatch(source, /audioPanel/);   // (one panel: the mixer is in the practice panel, §6)
        // Opened again, a moved panel stays where it was put.
        assert.match(source, /if \(rangePanel\.dataset\.moved\) clampPanel\(rangePanel\);/);
        assert.match(source, /if \(practicePanel\.dataset\.moved\) clampPanel\(practicePanel\);/);
    });
});

// Owner's request 2026-12-04: while it plays with the tempo panel or the mixer open, the notes lit are kept out from
// under them — the score followed in the part of the view they leave free.
describe('the preview follows the notes in the view the open windows leave free', () => {
    const r = (left: number, top: number, right: number, bottom: number) => ({ left, top, right, bottom });
    const freeViewOf = pageFunction('freeViewOf', {}) as (v: unknown, c: unknown[]) => { left: number; top: number; right: number; bottom: number; width: number; height: number };
    const view = r(0, 100, 1000, 900);
    const box = (b: { left: number; top: number; right: number; bottom: number }) => [b.left, b.top, b.right, b.bottom];

    it('is the whole view with no window over it', () => {
        assert.deepEqual(box(freeViewOf(view, [])), [0, 100, 1000, 900]);
        assert.deepEqual(box(freeViewOf(view, [r(0, 0, 1000, 90)])), [0, 100, 1000, 900], 'over the header only');
        const whole = freeViewOf(view, []);
        assert.deepEqual([whole.width, whole.height], [1000, 800]);
    });

    it('is below the windows open at the top — the tempo panel, then the mixer under it too', () => {
        // The tempo panel under the header (as it opens): the view below it.
        assert.deepEqual(box(freeViewOf(view, [r(20, 100, 420, 220)])), [0, 220, 1000, 900]);
        // …and the mixer beside it, taller: below both.
        assert.deepEqual(box(freeViewOf(view, [r(20, 100, 420, 220), r(440, 100, 860, 400)])), [0, 400, 1000, 900]);
    });

    it('is beside a window as tall as the view, and above one at the foot', () => {
        assert.deepEqual(box(freeViewOf(view, [r(0, 100, 400, 900)])), [400, 100, 1000, 900]);
        assert.deepEqual(box(freeViewOf(view, [r(600, 100, 1000, 900)])), [0, 100, 600, 900]);
        assert.deepEqual(box(freeViewOf(view, [r(100, 700, 900, 900)])), [0, 100, 1000, 700]);
    });

    it('is the whole view when what the windows leave is too small: the notes under a window rather than in a corner', () => {
        assert.deepEqual(box(freeViewOf(view, [r(0, 100, 1000, 820)])), [0, 100, 1000, 900], 'an 80 px strip');
        assert.deepEqual(box(freeViewOf(view, [r(0, 100, 700, 900)])), [0, 100, 1000, 900], 'under a third');
    });

    it('brings notes under a window at the top into the view below it', () => {
        const rect = (top: number, bottom: number, left = 100, right = 200) => ({ top, bottom, left, right, width: right - left, height: bottom - top });
        const scrolls: { top: number; left: number }[] = [];
        const mainContent = { getBoundingClientRect: () => rect(0, 600, 0, 800), scrollBy: (o: { top: number; left: number }) => scrolls.push(o) };
        // The tempo panel over the pane's top 200 px: the notes at 100–110, in the pane but under it.
        const keep = pageFunction('keepSoundingInView', { mainContent, followView: () => rect(200, 600, 0, 800),
            barBoxOf: () => null, systemElOf: () => null, extentOf: pageFunction('extentOf', {}), followStaff: -1 }) as (els: unknown[]) => void;
        keep([{ getBoundingClientRect: () => rect(100, 110) }]);
        assert.deepEqual(scrolls.map(s => s.top), [105 - 400], 'centred in 200–600');
        // In the free view already: left alone.
        scrolls.length = 0;
        keep([{ getBoundingClientRect: () => rect(380, 390) }]);
        assert.equal(scrolls.length, 0);
    });

    it('is what the playing follows, and a page turned puts its top under the windows', () => {
        const source = extensionSource();
        assert.match(source, /const pane = mainContent\.getBoundingClientRect\(\);\s*const m = followView\(\);/);
        assert.match(source, /for \(const id of \['tempoPanel', 'practicePanel', 'rangePanel'\]\) \{\s*const p = document\.getElementById\(id\);\s*if \(p && !p\.hidden\) covers\.push\(p\.getBoundingClientRect\(\)\);/);
        assert.match(source, /const turn = pageTopSystem !== page \? pageScrollTop\(page\) - mainContent\.scrollTop - \(m\.top - pane\.top\) : 0;/);
    });

    // Ripresa's report 2026-12-27 (the owner's: "the score scrolls up and down hard"): the mixer open, the view
    // left free beside it too low for the page's first line under the page's head. The page was turned (its top
    // to the view's top), the notes to come were then below the view and the next rule moved it down — and the
    // turn's place, left standing, was taken for a turn still under way: the next note sent the view back up to
    // it, note after note (MEASURED in a real VS Code, Lab sessions/p1437/scroll: 0 → 155 → 0 every 250 ms).
    // Now the line is not turned to; the rules place it once, and it holds while the line plays.
    it('places a page\'s first line once when it does not fit under the page\'s head, and holds it there', () => {
        const view = { scrollTop: 0, scrollLeft: 0 };
        // In the content's own coordinates: the page's head 0–200, its first line 200–620 (it fits the
        // 500 px view less its margins, 440, but not under the head), the notes to come at its foot.
        const doc = (top: number, bottom: number, left: number, right: number) => () => {
            const t = top - view.scrollTop, l = left - view.scrollLeft;
            return { top: t, bottom: t + bottom - top, left: l, right: l + right - left, width: right - left, height: bottom - top };
        };
        const tops: number[] = [];
        const mainContent = {
            getBoundingClientRect: () => ({ top: 0, bottom: 500, left: 0, right: 800, width: 800, height: 500 }),
            get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
            scrollTo: (o: { top: number; left: number }) => { view.scrollTop = o.top; view.scrollLeft = o.left; },
            scrollBy: (o: { top: number; left: number }) => { view.scrollTop += o.top; view.scrollLeft += o.left; },
        };
        const line = { getBoundingClientRect: doc(200, 620, 0, 2000) };
        const keep = pageFunction('keepSoundingInView', { mainContent,
            // (the free view, narrow beside the mixer: the notes go out of it sideways as they play)
            followView: () => ({ top: 0, bottom: 500, left: 0, right: 400, width: 400, height: 500 }),
            extentOf: pageFunction('extentOf', {}), followStaff: -1, systemElOf: () => line, pageFirstSystem: () => line,
            pageIndexOf: () => 0, pageScrollTop: () => 0, systemBoxOf: () => line.getBoundingClientRect(),
            barBoxOf: () => doc(230, 600, 0, 2000)(), pageTopSystem: null,
            followSystemDocTop: null, followSystemOffset: null, followTopTarget: null }) as (els: unknown[], ahead?: unknown[]) => void;
        for (let i = 0; i < 8; i++) {
            const x = 300 + 120 * i;
            keep([{ getBoundingClientRect: doc(250, 260, x, x + 10), closest: () => line }],
                [{ getBoundingClientRect: doc(590, 600, x + 60, x + 70), closest: () => line }]);
            tops.push(Math.round(view.scrollTop));
        }
        // Centred in the view once — (200 + 620) / 2 − 250 — and held there while the line plays.
        assert.deepEqual(tops, Array(8).fill(160));
    });

    // Ripresa's scroll log (2026-12-27, lily-band-probe): the move to the next line, a smooth scroll, was stopped short
    // — 163 → 570 of 640 — by the sideways move of the next note (an instant scrollTo at the place the smooth one had
    // reached); the rest came only when a part soloed played it again. A sideways move now carries a move down still
    // on its way on to where it goes.
    it('does not stop the move to the next line short with a sideways move while it runs', () => {
        // A smooth scroll goes four fifths of the way before the next note; an instant one stops it where it is.
        const view = { scrollTop: 160, scrollLeft: 0, going: null as null | { top: number; left: number } };
        const go = (o: { top: number; left: number; behavior?: string }) => {
            if (o.behavior === 'smooth') {
                view.going = { top: o.top, left: o.left };
                view.scrollTop += (o.top - view.scrollTop) * 0.8; view.scrollLeft = o.left;
            } else { view.going = null; view.scrollTop = o.top; view.scrollLeft = o.left; }
        };
        const mainContent = {
            getBoundingClientRect: () => ({ top: 0, bottom: 500, left: 0, right: 800, width: 800, height: 500 }),
            get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
            scrollHeight: 5000, clientHeight: 500,
            scrollTo: (o: { top: number; left: number; behavior?: string }) => go(o),
            scrollBy: (o: { top: number; left: number; behavior?: string }) => go({ top: view.scrollTop + o.top, left: view.scrollLeft + o.left, behavior: o.behavior }),
        };
        const doc = (top: number, bottom: number, left: number, right: number) => () => {
            const t = top - view.scrollTop, l = left - view.scrollLeft;
            return { top: t, bottom: t + bottom - top, left: l, right: l + right - left, width: right - left, height: bottom - top };
        };
        // The page's first line (200–620, placed already) and the next (700–1120), each 420 high in the 440 the view
        // has inside its margins.
        const first = { getBoundingClientRect: doc(200, 620, 0, 3000) }, second = { getBoundingClientRect: doc(700, 1120, 0, 3000) };
        const note = (line: typeof first, top: number, x: number) => ({ getBoundingClientRect: doc(top, top + 10, x, x + 10), closest: () => line, line });
        const keep = pageFunction('keepSoundingInView', { mainContent,
            followView: () => ({ top: 0, bottom: 500, left: 0, right: 400, width: 400, height: 500 }),   // (narrow, beside the mixer)
            extentOf: pageFunction('extentOf', {}), followStaff: -1,
            systemElOf: (els: { line: unknown }[]) => els && els[0] ? els[0].line : null,
            pageFirstSystem: () => first, pageIndexOf: () => 0, pageScrollTop: () => 0,
            systemBoxOf: (el: { line: typeof first }) => el.line.getBoundingClientRect(),
            barBoxOf: (el: { line: typeof first }) => el.line.getBoundingClientRect(), pageTopSystem: 0,
            followSystemDocTop: null, followSystemOffset: null, followTopTarget: null }) as (els: unknown[], ahead?: unknown[]) => void;
        // The first line's last notes sound (out of the narrow view to the right), the next line's to come.
        keep([note(first, 400, 900)], [note(second, 750, 120)]);
        assert.ok(view.going, 'the move to the next line is a smooth one');
        const to = view.going!.top;
        assert.equal(Math.round(to), 660);    // (700 + 1120) / 2 − 250
        keep([note(first, 400, 960)], [note(second, 750, 180)]);   // the next note, the move still on its way
        assert.equal(Math.round(view.going ? view.going.top : view.scrollTop), Math.round(to), 'still going to the next line');
    });

    // …and the next page's first line, to come, goes where the page is turned to: centred first, the turn moved
    // the view again a moment later, as the line began to sound (Ripresa's scroll log 2026-12-27: 2324 → 2334).
    it('brings the next page\'s first line where its page is turned to, once', () => {
        const view = { scrollTop: 160, scrollLeft: 0 };
        const tops: number[] = [];
        const mainContent = {
            getBoundingClientRect: () => ({ top: 0, bottom: 500, left: 0, right: 800, width: 800, height: 500 }),
            get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
            scrollHeight: 5000, clientHeight: 500,
            scrollTo: (o: { top: number; left: number }) => { view.scrollTop = o.top; view.scrollLeft = o.left; },
            scrollBy: (o: { top: number; left: number }) => { view.scrollTop += o.top; view.scrollLeft += o.left; },
        };
        const doc = (top: number, bottom: number, left: number, right: number) => () => {
            const t = top - view.scrollTop, l = left - view.scrollLeft;
            return { top: t, bottom: t + bottom - top, left: l, right: l + right - left, width: right - left, height: bottom - top };
        };
        // Page 1's first line 200–620; page 2 from 680, its first line 700–1120.
        const first = { getBoundingClientRect: doc(200, 620, 0, 800), page: 0 }, second = { getBoundingClientRect: doc(700, 1120, 0, 800), page: 1 };
        const note = (line: typeof first, top: number) => ({ getBoundingClientRect: doc(top, top + 10, 300, 310), closest: () => line, line });
        const keep = pageFunction('keepSoundingInView', { mainContent,
            extentOf: pageFunction('extentOf', {}), followStaff: -1,
            systemElOf: (els: { line: unknown }[]) => els && els[0] ? els[0].line : null,
            pageFirstSystem: (line: unknown) => line, pageIndexOf: (line: typeof first) => line.page,
            pageScrollTop: (page: number) => page === 0 ? 0 : 680,
            systemBoxOf: (el: { line: typeof first }) => el.line.getBoundingClientRect(),
            barBoxOf: (el: { line: typeof first }) => el.line.getBoundingClientRect(), pageTopSystem: 0,
            followSystemDocTop: null, followSystemOffset: null }) as (els: unknown[], ahead?: unknown[]) => void;
        keep([note(first, 600)], [note(second, 750)]);    // page 1's last notes, page 2's first to come
        tops.push(Math.round(view.scrollTop));
        keep([note(second, 750)], [note(second, 900)]);   // page 2's first line sounds: turned to already
        tops.push(Math.round(view.scrollTop));
        assert.deepEqual(tops, [680, 680]);
    });
});

// Owner's report 2026-10-29: a song's system was taller than half the view, and following one
// note at a time centred the voice, then the drums it pushed off, then the voice — the view shook.
describe('the preview keeps what sounds in view, every part together', () => {
    const rect = (top: number, bottom: number, left = 100, right = 200) => ({ top, bottom, left, right, width: right - left, height: bottom - top });
    // With no bar box (a page drawn without them), the notes' own extent decides, as before
    // 2026-11-16; the tall-system rule (below) needs the system's box.
    const follow = () => {
        const scrolls: { top: number; left: number }[] = [];
        const mainContent = {
            getBoundingClientRect: () => rect(0, 600, 0, 800),
            scrollBy: (o: { top: number; left: number }) => scrolls.push(o),
        };
        const keep = pageFunction('keepSoundingInView', { mainContent, barBoxOf: () => null, systemElOf: () => null, extentOf: pageFunction('extentOf', {}), followStaff: -1 }) as (els: unknown[], ahead?: unknown[]) => void;
        const notes = (...rs: ReturnType<typeof rect>[]) => rs.map(r => ({ getBoundingClientRect: () => r }));
        return { keep, notes, scrolls };
    };
    // Owner's report 2026-11-16: a big band zoomed in, the system 4427 px in a 673 px view — the
    // view jumped with whichever staff sounded topmost. Now it keeps its place in the system and
    // takes the same place in the next one.
    it('keeps its place in a system taller than the view, and the same place in the next', () => {
        const view = { scrollTop: 1000, scrollLeft: 0 };
        let systemTop = -200;     // the system's top, client y (the view''s top is 0)
        const moves: { top: number; left: number }[] = [];
        const mainContent = {
            getBoundingClientRect: () => rect(0, 600, 0, 800),
            get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
            scrollTo: (o: { top: number; left: number }) => { moves.push(o); systemTop -= o.top - view.scrollTop; view.scrollTop = o.top; },
        };
        const context: Record<string, unknown> = { mainContent, barBoxOf: () => rect(systemTop, systemTop + 3000, 0, 800),
            followSystemDocTop: null, followSystemOffset: null, followTopTarget: null, extentOf: pageFunction('extentOf', {}), followStaff: -1, systemElOf: () => null };
        const keep = pageFunction('keepSoundingInView', context) as (els: unknown[]) => void;
        const at = (top: number) => [{ getBoundingClientRect: () => rect(top, top + 10) }];
        keep(at(40));                       // the first: the view stands in it, 200 below its top — stays
        keep(at(500)); keep(at(-150)); keep(at(900));   // the top sounding staff changes: no move
        assert.equal(moves.length, 0);
        // The next system, 3500 further down: the view 200 below its top there too.
        systemTop += 3500;
        keep(at(systemTop + 100));
        assert.deepEqual(moves.map(m => m.top), [1000 + 3500]);
    });
    // The notes about to sound lead (owner's request 2026-11-16): a player sees the next line
    // before its first note sounds.
    it('brings the notes about to sound into view before they sound, with those sounding when both fit', () => {
        const { keep, notes, scrolls } = follow();
        keep(notes(rect(500, 510)), notes(rect(700, 710)));          // the next line below the view
        assert.equal(scrolls.length, 1);
        assert.equal(scrolls[0].top, (500 + 710) / 2 - 300);          // both in view, centred
        const far = follow();
        far.keep(far.notes(rect(500, 510)), far.notes(rect(1500, 1510)));   // too far apart: the notes to come
        assert.equal(far.scrolls[0].top, (1500 + 1510) / 2 - 300);
        const side = follow();
        side.keep(side.notes(rect(100, 110, 600, 700)), side.notes(rect(100, 110, 900, 950)));   // cut off at the side
        // In one move, not a little at a time (owner's request 2026-11-16): the note sounding goes
        // to the leftmost place the view shows (its margin, 30), at once.
        assert.deepEqual(JSON.parse(JSON.stringify(side.scrolls)), [{ top: 0, left: 600 - 30, behavior: 'auto' }]);
        // Still in the first third of the view, it does not move for the notes to come.
        const early = follow();
        early.keep(early.notes(rect(100, 110, 200, 260)), early.notes(rect(100, 110, 900, 950)));
        assert.equal(early.scrolls.length, 0);
        // The next line, to the left: the notes to come go to the left.
        const back = follow();
        back.keep(back.notes(rect(100, 110, 600, 700)), back.notes(rect(300, 310, -400, -350)));
        assert.equal(back.scrolls[0].left, -400 - 30);
    });
    // The part the editor's caret is in is followed (owner's request 2026-11-16): the view moves
    // for its notes alone, and keeps still while it rests.
    it('follows the part the caret is in, and keeps still while it rests', () => {
        const scrolls: { top: number; left: number }[] = [];
        const mainContent = { getBoundingClientRect: () => rect(0, 600, 0, 800), scrollBy: (o: { top: number; left: number }) => scrolls.push(o) };
        // Two staves: the followed one (the second) from 700 to 740 — below the view.
        const band = { top: 700, bottom: 740, lo: 650, hi: 800 };
        const keep = pageFunction('keepSoundingInView', {
            mainContent, barBoxOf: () => null, systemElOf: () => null, extentOf: pageFunction('extentOf', {}), followStaff: 1,
            onFollowedStaff: (els: { getBoundingClientRect: () => ReturnType<typeof rect> }[]) => (els || []).filter(e => { const b = e.getBoundingClientRect(); const cy = (b.top + b.bottom) / 2; return cy >= band.lo && cy <= band.hi; }),
        }) as (els: unknown[], ahead?: unknown[]) => void;
        const notes = (...rs: ReturnType<typeof rect>[]) => rs.map(r => ({ getBoundingClientRect: () => r }));
        keep(notes(rect(100, 110)), notes(rect(120, 130)));         // the other part sounding, in view: the followed one rests
        assert.equal(scrolls.length, 0);
        keep(notes(rect(100, 110), rect(710, 720)), []);            // the followed part sounds below the view
        assert.equal(scrolls.length, 1);
        assert.equal(scrolls[0].top, (710 + 720) / 2 - 300);       // its notes alone decide
    });
    // Owner's report 2026-11-26: an Orecchiante chart (voice, bass, drums) shook up and down while it
    // played — the voice leaps a tenth from note to note, so the notes' extent changed height with every
    // note, near the view's own. A system that fits goes by its box: the view moves once, for the line.
    it('does not shake for a voice that leaps, in a system that fits the view', () => {
        const run = (withBox: boolean) => {
            const view = { scrollTop: 0, scrollLeft: 0 };
            const moves: number[] = [];
            const mainContent = {
                getBoundingClientRect: () => rect(0, 600, 0, 800),
                get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
                scrollBy: (o: { top: number }) => { moves.push(o.top); view.scrollTop += o.top; },
            };
            // The page: the staves (bar box) from 300 to 820; drawn, with the voice's ledger notes over
            // them, the system from 240 to 830 (590 of a 600 view — more than it holds within its margins).
            const client = (top: number, bottom: number) => rect(top - view.scrollTop, bottom - view.scrollTop, 0, 800);
            const at = (top: number, bottom: number) => ({ getBoundingClientRect: () => rect(top - view.scrollTop, bottom - view.scrollTop) });
            const keep = pageFunction('keepSoundingInView', {
                mainContent, barBoxOf: () => withBox ? client(300, 820) : null,
                systemBoxOf: () => withBox ? client(240, 830) : null, systemElOf: () => null,
                followSystemDocTop: null, followSystemOffset: null, followTopTarget: null, extentOf: pageFunction('extentOf', {}), followStaff: -1,
            }) as (els: unknown[], ahead?: unknown[]) => void;
            // The voice high over the staff, then low in it, note after note; the drums at the bottom.
            // With the notes to come the parts are now too tall for the view (the top to the margin),
            // now not (centred): two places 67 px apart, in turn.
            for (let i = 0; i < 12; i++) {
                const voice = i % 2 === 0 ? at(250, 260) : at(360, 370);
                const next = i % 2 === 0 ? at(360, 370) : at(250, 260);
                keep([voice, at(800, 815)], [next, at(800, 815)]);
            }
            return moves;
        };
        const shook = run(false);
        assert.ok(shook.length >= 6 && shook.some(d => d > 0) && shook.some(d => d < 0), 'by the notes alone it went up and down: ' + shook.join(', '));
        // By the drawn system: its top to the margin, once.
        assert.deepEqual(run(true), [240 - 30]);
    });
    // Owner's request 2026-11-26: when the notes sounding come to a page's first line, that line goes
    // to the top of the view — once — and stays there while it plays.
    it('turns the page: the page\'s top to the top of the view when its first line\'s notes sound', () => {
        const view = { scrollTop: 700, scrollLeft: 0 };
        const moves: number[] = [];
        const mainContent = {
            getBoundingClientRect: () => rect(0, 600, 0, 800),
            get scrollTop() { return view.scrollTop; }, get scrollLeft() { return view.scrollLeft; },
            scrollTo: (o: { top: number }) => { moves.push(o.top); view.scrollTop = o.top; },
            scrollBy: (o: { top: number }) => { moves.push(view.scrollTop + o.top); view.scrollTop += o.top; },
        };
        // In the page: the last line of page 1 at 800..900, page 2's top at 970 (where the page buttons put
        // it), its first line at 1000..1200 under the page's head, its second 1220..1420.
        const client = (top: number, bottom: number) => rect(top - view.scrollTop, bottom - view.scrollTop);
        const lastOf1 = { name: 'p1-last', getBoundingClientRect: () => client(800, 900) };
        let firstOf2 = { name: 'p2-first', getBoundingClientRect: () => client(1000, 1200) };
        const note = (line: { name: string }, top: number) => ({ line, getBoundingClientRect: () => client(top, top + 10) });
        const context: Record<string, unknown> = {
            mainContent, barBoxOf: () => null, extentOf: pageFunction('extentOf', {}), followStaff: -1,
            followSystemDocTop: null, followSystemOffset: null, followTopTarget: null, pageTopSystem: null,
            systemElOf: (els: { line: unknown }[]) => (els && els[0] ? els[0].line : null),
            pageFirstSystem: () => firstOf2,
            pageIndexOf: (line: { name: string }) => (line.name.startsWith('p2') ? 1 : 0),
            pageScrollTop: (i: number) => (i === 1 ? 970 : 0),
        };
        const keep = pageFunction('keepSoundingInView', context) as (els: unknown[], ahead?: unknown[]) => void;
        keep([note(lastOf1, 850)], [note(firstOf2, 1100)]);          // page 1's last line, page 2's in view: no move
        assert.deepEqual(moves, []);
        keep([note(firstOf2, 1100)], [note(firstOf2, 1150)]);        // page 2's first line sounds: its page's top to the top
        assert.deepEqual(moves, [970]);
        keep([note(firstOf2, 1120)], [note(firstOf2, 1180)]);        // still it: held (the notes rule would centre it)
        keep([note(firstOf2, 1150)], [note(firstOf2, 1240)]);
        assert.deepEqual(moves, [970]);
        // An edit while it plays draws the picture again: the same line, a new element — the page is not turned again.
        firstOf2 = { name: 'p2-first-redrawn', getBoundingClientRect: () => client(1000, 1200) };
        view.scrollTop = 980;                                        // (the reader moved a little meanwhile)
        keep([note(firstOf2, 1160)], [note(firstOf2, 1190)]);
        assert.deepEqual(moves, [970]);
    });
    // Owner's request 2026-11-30: a page gone to shows the pane's dark band over it, as the first does.
    it('goes to a page with the band of the pane over it, and counts that page as the one shown', () => {
        const pages = [{ top: 0, height: 100 }, { top: 102.5, height: 100 }, { top: 205, height: 100 }];
        const at = (scale: number) => {
            const context: Record<string, unknown> = { pages, pxPerSpace: 1, scale };
            const pageScrollTop = pageFunction('pageScrollTop', context) as (i: number) => number;
            return [0, 1, 2].map(pageScrollTop);
        };
        // The gap 2.5 spaces: 20px at 8px a space — all of it shown, as the first page's 20px of padding…
        assert.deepEqual(at(8), [0, 820, 1640]);
        // …10px at 4px a space: the gap only, the page before it out of sight.
        assert.deepEqual(at(4), [0, 420, 830]);
        for (const [scale, tops] of [[8, at(8)], [4, at(4)]] as const) {
            tops.forEach((top, i) => {
                const context: Record<string, unknown> = { pages, pxPerSpace: 1, scale, mainContent: { scrollTop: top } };
                assert.equal((pageFunction('currentPageIndex', context) as () => number)(), i, `scale ${scale}, page ${i}`);
            });
        }
    });
    it('leaves alone what is all in view', () => {

        const { keep, notes, scrolls } = follow();
        keep(notes(rect(100, 110), rect(400, 410)));
        assert.equal(scrolls.length, 0);
    });
    it('centres the parts together when they fit, not one note', () => {
        const { keep, notes, scrolls } = follow();
        keep(notes(rect(500, 510), rect(800, 810)));
        assert.equal(scrolls.length, 1);
        assert.equal(scrolls[0].top, (500 + 810) / 2 - 300);
    });
    it('keeps the top of a system taller than the view, and does not move for its lower part', () => {
        const { keep, notes, scrolls } = follow();
        // The voice at 40, the drums at 900: the drums out of sight, the top in view — no move.
        keep(notes(rect(40, 50), rect(900, 910)));
        assert.equal(scrolls.length, 0);
        // The same system come up from below: its top goes to the view's top.
        keep(notes(rect(700, 710), rect(1500, 1510)));
        assert.deepEqual(scrolls.map(s => s.top), [700 - 30]);
    });
});

describe('the preview means by a click on a chord the nearest head', () => {
    it('goes by the boxes under the press, and a mark gives way to one it lies over', () => {
        const box = (top: number) => ({ classList: { contains: (c: string) => c === 'nh-hit' }, hasAttribute: () => true, getAttribute: () => '1', getBoundingClientRect: () => ({ left: 0, width: 4, top, height: 4 }) });
        const lower = box(10), upper = box(7), page = { classList: { contains: () => false }, hasAttribute: () => false };
        const mark = { classList: { contains: () => false }, hasAttribute: () => true, getAttribute: () => '42' };
        const clickOf = pageFunction('clickTargetOf', {
            giveWay: pageFunction('giveWay', { nearestTo: pageFunction('nearestTo', {}) }),
        }) as (p: unknown, s: () => unknown[], x: number, y: number) => unknown;
        const never = () => { throw new Error('nothing else looks at what lies under it'); };
        assert.equal(clickOf(upper, () => [upper, lower, page], 2, 12), lower);   // the upper half of the lower note
        assert.equal(clickOf(upper, () => [upper, lower, page], 2, 9), upper);
        assert.equal(clickOf(lower, () => [lower, page], 2, 12), lower);
        assert.equal(clickOf(mark, () => [mark, lower, page], 2, 12), lower);     // a mark's box over a head
        assert.equal(clickOf(mark, () => [mark, page], 2, 12), mark);
        assert.equal(clickOf(mark, () => [mark, lower, page], 2, 15), mark);      // in its margin
        assert.equal(clickOf(page, never, 2, 12), page);
        assert.equal(clickOf(null, never, 2, 12), null);
        const source = extensionSource();
        assert.match(source, /window\.addEventListener\('pointerdown', \(e\) => \{\s+pressedAt = \{ x: e\.clientX, y: e\.clientY \};/);
        assert.match(source, /addEventListener\('click', \(e\) => \{\s+const target = noteUnder\(e\);/);
        assert.match(source, /addEventListener\('contextmenu', \(e\) => \{\s+const t = noteUnder\(e\);/);
        assert.match(source, /!e\.shiftKey\) return;\s+const t = noteUnder\(e\);/);
    });
});

// The score group's on/off (owner's request 2026-11-18): off, nothing of the score sounds and the
// lines' own on/off are kept — a soloed line is heard all the same.
describe('the mixer\'s score group turned off', () => {
    const practice = { speed: 1, muted: ['bass'], voicesOff: [] as string[], extraOn: ['horn'], voicesOn: [] as string[], instrumentsOn: [] as string[] };
    const scope = (scoreOn: boolean, solo: string[], scoreAll = false) => ({ solo: new Set(solo), scoreOn, scoreAll, practice, rawParts: ['gtr', 'bass'],
        rawExtra: ['horn'], lastPartsMessage: null, menuVoiceKeys: ['lead'], Object });
    type Eff = () => typeof practice;

    it('is the menu itself while on', () => {
        assert.equal((pageFunction('eff', scope(true, [])) as Eff)(), practice);
    });
    it('silences every part and voice, and leaves the menu as it was', () => {
        const e = (pageFunction('eff', scope(false, [])) as Eff)();
        assert.deepEqual([...e.muted], ['gtr', 'bass']);
        assert.deepEqual([...e.voicesOff], ['lead']);
        assert.deepEqual([...e.extraOn], []);
        assert.deepEqual(practice.muted, ['bass']);
        assert.deepEqual(practice.extraOn, ['horn']);
    });
    it('still sounds a soloed line', () => {
        const e = (pageFunction('eff', scope(false, ['part:gtr'])) as Eff)();
        assert.deepEqual([...e.muted], ['bass']);
        assert.deepEqual([...e.voicesOff], ['lead']);
    });
    // Each group's own solo (owner's decision 2026-11-20): a recording part soloed leaves the score as it is.
    it('is not touched by a solo in the recording\'s group', () => {
        assert.equal((pageFunction('eff', scope(true, ['audio:Vocals'])) as Eff)(), practice);
        const e = (pageFunction('eff', scope(true, ['audio:Vocals', 'part:gtr'])) as Eff)();
        assert.deepEqual([...e.muted], ['bass']);
        assert.deepEqual([...e.voicesOff], ['lead']);
    });
});

// The score's All (owner's decision 2026-11-20): pressed in, every part and voice of the score is
// heard and the lines' own on/off — the parts one is after — is kept for when it is let go.
describe('the mixer\'s All pressed in', () => {
    const practice = { speed: 1, muted: ['bass'], voicesOff: ['lead'], extraOn: [] as string[], voicesOn: [] as string[], instrumentsOn: [] as string[] };
    const scope = (scoreOn: boolean, solo: string[], scoreAll: boolean) => ({ solo: new Set(solo), scoreOn, scoreAll, practice, rawParts: ['gtr', 'bass'],
        rawExtra: ['horn'], lastPartsMessage: null, menuVoiceKeys: ['lead'], Object });
    type Eff = () => typeof practice;

    it('sounds every part and voice of the score, the extras as they are, and rewrites nothing', () => {
        const e = (pageFunction('eff', scope(true, [], true)) as Eff)();
        assert.deepEqual([...e.muted], []);
        assert.deepEqual([...e.voicesOff], []);
        assert.deepEqual([...e.extraOn], []);
        assert.deepEqual(practice.muted, ['bass']);
        assert.deepEqual(practice.voicesOff, ['lead']);
    });
    it('is the choice again when let go', () => {
        assert.equal((pageFunction('eff', scope(true, [], false)) as Eff)(), practice);
    });
    it('sounds every part with the group off too, and gives way to a solo', () => {
        // (owner's request 2026-11-20: All sounds every part, whatever the other buttons say)
        const off = (pageFunction('eff', scope(false, [], true)) as Eff)();
        assert.deepEqual([...off.muted], []);
        assert.deepEqual([...off.voicesOff], []);
        const offOut = (pageFunction('eff', scope(false, [], false)) as Eff)();
        assert.deepEqual([...offOut.muted], ['gtr', 'bass']);
        const soloed = (pageFunction('eff', scope(true, ['part:bass'], true)) as Eff)();
        assert.deepEqual([...soloed.muted], ['gtr']);
        assert.deepEqual([...soloed.voicesOff], ['lead']);
    });
    it('is a toggle that rewrites no line, and a line pressed while it is in lets it go', () => {
        const html = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');
        assert.match(html, /document\.getElementById\('scoreAllBtn'\)\.addEventListener\('click', \(\) => \{\s*scoreAll = !scoreAll;\s*refreshMixer\(\);/);
        assert.match(html, /document\.getElementById\('audioAllBtn'\)\.addEventListener\('click', \(\) => \{\s*audioAllOn = !audioAllOn;\s*applyAudioParts\(\);/);
        assert.match(html, /if \(scoreAll\) \{ scoreAll = false; flip\(\); writeSwitches\(\); refreshMixer\(\);/);
        assert.match(html, /const mute = \(e\) => \{\s*audioAllOn = false;/);
        assert.match(html, /all\.setAttribute\('aria-pressed', String\(scoreAll\)\);/);
    });
    // Shift+click on a line keeps it alone (owner's decisions 2026-11-20: it was Alt+click, then
    // Shift, as the B flag's on the score): the choice made again from nothing in one click — every
    // line of this score off (another score's kept), this one on.
    it('keeps a line alone on Shift+click, the score\'s and the recording\'s, and says so on the button', () => {
        const html = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');
        assert.match(html, /if \(e && e\.shiftKey\) \{ scoreAll = false; noLineOn\(\); flip\(\); writeSwitches\(\); refreshMixer\(\);/);
        assert.doesNotMatch(html, /e && e\.altKey/);
        assert.match(html, /const ONLY_THIS_HINT = 'Shift\+click: only this one \(the others off\)';/);
        // (a Shift+press selects no text: both kinds of line)
        assert.equal((html.match(/b\.addEventListener\('click', mute\);\s*noShiftSelect\(b\);/g) || []).length, 2);
        assert.match(html, /practice\.muted = practice\.muted\.filter\(n => !mine\.has\(n\)\)\.concat\(parts\.filter\(n => !sungOnly\.has\(n\)\)\);/);
        assert.match(html, /practice\.voicesOff = practice\.voicesOff\.filter\(k => !myVoices\.has\(k\)\)\.concat\(voices\.filter\(k => inScore\.has\(k\)\)\);/);
        assert.match(html, /if \(e && e\.shiftKey\) audioPartsOff = \(\(sidecar && sidecar\.parts\) \|\| \[\]\)\.filter\(n => n !== name\);/);
        assert.match(html, /const hint = \(title \? title \+ '\\\\n' : ''\) \+ ONLY_THIS_HINT;/);
    });
});

// Following the DAW (docs/daw-link-design.md §6): the DAW's place in quarter notes is put in the score's
// seconds by the beats' places — between two beats in proportion, before the first and after the last by
// the nearest stretch's pace (a tempo change between beats is in their seconds).
describe('the preview puts the DAW\'s place in the score\'s seconds', () => {
    const secondsOfQ = pageFunction('secondsOfQ', {}) as (beats: { T: number; Q: number }[], q: number) => number;
    // 120 bpm for two quarters, then 60.
    const beats = [{ T: 0, Q: 0 }, { T: 0.5, Q: 1 }, { T: 1, Q: 2 }, { T: 2, Q: 3 }, { T: 3, Q: 4 }];
    it('reads between the beats', () => {
        assert.equal(secondsOfQ(beats, 0), 0);
        assert.equal(secondsOfQ(beats, 1.5), 0.75);
        assert.equal(secondsOfQ(beats, 2.5), 1.5);
        assert.equal(secondsOfQ(beats, 4), 3);
    });
    it('runs on past the last beat at its pace, and before the first', () => {
        assert.equal(secondsOfQ(beats, 5), 4);
        assert.equal(secondsOfQ(beats, -1), -0.5);
    });
});


// Following the DAW (owner's report 2026-11-29: notes skipped, unlit): the place the DAW tells leaps and
// stalls (it computes ahead in bursts); the clock meets it by its pace, never by a leap or a step back, and
// only a real jump moves it at once.
describe('the preview\'s clock meets the DAW\'s place without leaping', () => {
    const ctx = { DAW_JUMP_Q: 1, DAW_SLEW_S: 0.5, DAW_RATE_RANGE: 0.25 };
    const retime = pageFunction('dawRetime', ctx) as (c: { q: number; at: number; qps: number }, q: number, qps: number, now: number) => { q: number; at: number; qps: number; jumped: boolean };
    const clock = { q: 4, at: 1000, qps: 2 };   // at 1 s it was at 4, two quarters a second
    it('goes on from where it is, faster to catch up a place told ahead', () => {
        const r = retime(clock, 4.6, 2, 1100);   // it is at 4.2; the DAW says 4.6
        assert.equal(r.jumped, false);
        assert.ok(Math.abs(r.q - 4.2) < 1e-9);   // no leap
        assert.equal(r.qps, 2.5);                // at most a quarter faster
    });
    it('slower, never back, for a place told behind', () => {
        const r = retime(clock, 4.1, 2, 1100);   // at 4.2; the DAW says 4.1
        assert.ok(Math.abs(r.q - 4.2) < 1e-9);
        assert.ok(r.qps < 2 && r.qps >= 1.5);
    });
    it('the same pace when it agrees', () => {
        const r = retime(clock, 4.2, 2, 1100);
        assert.ok(Math.abs(r.qps - 2) < 1e-9);
    });
    it('moves at once for a seek or a loop', () => {
        const r = retime(clock, 0, 2, 1100);
        assert.deepEqual([r.q, r.at, r.qps, r.jumped], [0, 1100, 2, true]);
    });
});

