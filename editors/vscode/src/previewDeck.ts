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

/**
 * The preview's header and its mixer panel dressed as a DAW's deck (owner's request 2026-11-30:
 * beside Cubase the preview looked poor — "the knobs, buttons and faders decorated with images").
 *
 * The deck is dark in both schemes, as a DAW's transport is: a brushed-metal panel, keys with a
 * face, a lit LCD for the bar and the time, and in the mixer faders with a metal cap in a slot and
 * the pans drawn as knobs. The pictures are SVG, inline as data: URLs (the CSP's img-src data:),
 * so the page needs no file of the extension's for them and they are sharp at any zoom.
 *
 * Nothing here moves a control's place or size: the header keeps its 28px keys, so how it wraps
 * when narrow (the separators' tidy) is as before. The rules hang on #deck and the panels' ids
 * (#practicePanel the mixer, #tempoPanel, #rangePanel), so they win over the page's own class rules
 * for the light and dark schemes.
 *
 * DECK_JS: makeKnob(input) wraps a pan's range input in its knob (the input stays inside it, on
 * top and transparent: the keys, the focus, the double-click reset and the input/change events are
 * still the input's), paintKnob(knob, value) turns it, dragKnob(input) lets a vertical (or
 * sideways) drag turn it, Shift for fine steps, as a DAW's knob is turned.
 */

/** An SVG as a CSS url(). */
function svgUrl(svg: string): string {
    return `url("data:image/svg+xml,${encodeURIComponent(svg.replace(/\s*\n\s*/g, ' ').trim())}")`;
}

// The panel: brushed metal, a fine noise stretched sideways, laid over the deck's gradient.
const BRUSHED = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='320' height='96'>
  <filter id='n' x='0' y='0' width='100%' height='100%'>
    <feTurbulence type='fractalNoise' baseFrequency='0.003 0.85' numOctaves='2' seed='11' stitchTiles='stitch'/>
    <feColorMatrix values='0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  0.16 0 0 0 -0.045'/>
  </filter>
  <rect width='100%' height='100%' filter='url(#n)'/>
</svg>`);

// A key's face: a soft rubber-on-metal gradient with a gloss over its upper half.
function keyFace(top: string, mid: string, bottom: string, gloss: number): string {
    return svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='64' height='32' viewBox='0 0 64 32' preserveAspectRatio='none'>
  <defs>
    <linearGradient id='f' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='${top}'/><stop offset='.5' stop-color='${mid}'/><stop offset='1' stop-color='${bottom}'/>
    </linearGradient>
    <linearGradient id='g' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='#fff' stop-opacity='${gloss}'/><stop offset='1' stop-color='#fff' stop-opacity='0'/>
    </linearGradient>
  </defs>
  <rect width='64' height='32' fill='url(#f)'/>
  <rect width='64' height='15' fill='url(#g)'/>
  <rect width='64' height='1' fill='#fff' fill-opacity='${gloss * 1.6}'/>
</svg>`);
}
const KEY = keyFace('#50555d', '#363a40', '#26282c', 0.10);
const KEY_HOVER = keyFace('#5d636c', '#40454c', '#2c2f34', 0.13);
const KEY_DOWN = keyFace('#141517', '#1d1f22', '#26292d', 0.0);
const KEY_AI = keyFace('#5b8cf0', '#3a6ad6', '#2a50a8', 0.18);
const KEY_AI_HOVER = keyFace('#6c9af5', '#4677de', '#305ab5', 0.2);

// The LCD: a dark teal glass, faint scan lines, and a reflection across its upper part.
const LCD = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='120' height='36' viewBox='0 0 120 36' preserveAspectRatio='none'>
  <defs>
    <linearGradient id='s' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='#0a1a1f'/><stop offset='1' stop-color='#06272e'/>
    </linearGradient>
    <pattern id='l' width='4' height='2' patternUnits='userSpaceOnUse'><rect width='4' height='1' fill='#000' fill-opacity='.22'/></pattern>
    <linearGradient id='r' x1='0' y1='0' x2='1' y2='1'>
      <stop offset='0' stop-color='#fff' stop-opacity='.10'/><stop offset='.45' stop-color='#fff' stop-opacity='.03'/><stop offset='.46' stop-color='#fff' stop-opacity='0'/>
    </linearGradient>
  </defs>
  <rect width='120' height='36' fill='url(#s)'/>
  <rect width='120' height='36' fill='url(#l)'/>
  <rect width='120' height='36' fill='url(#r)'/>
</svg>`);

/**
 * The level faders' law, as a desk's (owner's request 2026-11-30: "dB の目盛りが等間隔に並んでいる
 * のは違和感がある" — Cubase's fader gives the levels near 0dB the most travel and crams the quiet
 * end): [dB, the place along the fader, 0 to 1]. Silence is the left end, -40dB (the quietest a
 * line plays) a little right of it, 0dB at 82 % and +6dB at the right end; between two points the
 * place goes evenly in dB. The page's dbOfPlace and placeOfDb read the same table (FADER_LAW
 * there, a literal: previewLiveLevels.test.ts holds the two the same), and the scale drawn under
 * the faders is set from it.
 */
export const FADER_LAW: ReadonlyArray<readonly [number, number]> = [
    [-40, 0.04], [-30, 0.16], [-24, 0.26], [-18, 0.37], [-12, 0.5], [-6, 0.65], [0, 0.82], [6, 1],
];

// A fader's cap, for a sideways fader: a desk's black cap (owner's choice 2026-11-30, "A" of five
// drawn for it — the aluminium one with ridges looked like no fader cap seen): black rubber lit from
// above, its top dished, and the white index line ACROSS the travel, the line the level is read by.
const FADER_CAP = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='13' height='16' viewBox='0 0 13 16'>
  <defs>
    <linearGradient id='a' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='#55595f'/><stop offset='.5' stop-color='#2a2c30'/><stop offset='1' stop-color='#141517'/>
    </linearGradient>
    <linearGradient id='b' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='#101113'/><stop offset='1' stop-color='#3a3d42'/>
    </linearGradient>
  </defs>
  <rect x='.5' y='.5' width='12' height='15' rx='1.6' fill='url(#a)' stroke='#000'/>
  <rect x='2' y='2.4' width='9' height='11.2' rx='1' fill='url(#b)' opacity='.85'/>
  <rect x='6' y='.9' width='1.1' height='14.2' fill='#f4f4f4'/>
</svg>`);

// The fader's slot, the whole width of the track: its centre where the cap's centre runs (8px down).
const FADER_SLOT = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='100' height='26' viewBox='0 0 100 26' preserveAspectRatio='none'>
  <rect x='0' y='5.5' width='100' height='5' rx='1' fill='#050607'/>
  <rect x='0' y='5.5' width='100' height='1.1' fill='#000'/>
  <rect x='0' y='9.8' width='100' height='.7' fill='#fff' fill-opacity='.14'/>
</svg>`);

/**
 * A fader's scale: a tick under the slot at each mark and its label under the tick, drawn over the
 * cap's travel alone (the track lays it from half a cap in at either end) — its x in percent, so
 * the picture is never stretched, whatever the fader's width. Marks with `minor` lose their label
 * where the fader is narrow (the picture's own media query, on its own width).
 */
function faderScale(marks: ReadonlyArray<{ at: number; label: string; minor?: boolean; long?: boolean; dx?: number }>): string {
    const ticks = marks.map(m => `<line x1='${(m.at * 100).toFixed(2)}%' x2='${(m.at * 100).toFixed(2)}%' y1='12.5' y2='${m.long ? 17 : 15.5}'/>`).join('');
    const labels = marks.filter(m => m.label).map(m => {
        const anchor = m.at <= 0.001 ? 'start' : m.at >= 0.999 ? 'end' : 'middle';
        // (dx: a label nudged off its tick, where its neighbours crowd it)
        return `<text x='${(m.at * 100).toFixed(2)}%' y='24.5'${m.dx ? ` dx='${m.dx}'` : ''} text-anchor='${anchor}'${m.minor ? ` class='minor'` : ''}>${m.label}</text>`;
    }).join('');
    return svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='100%' height='26'>
  <style>text { font: 600 7px Consolas, Menlo, monospace; fill: #8b939d; } @media (max-width: 110px) { .minor { display: none; } }</style>
  <g stroke='#7a828c' stroke-width='1'>${ticks}</g>${labels}
</svg>`);
}

/** Where a level stands along a fader (FADER_LAW; silence, and below -40dB, at the left end). */
export function faderPlaceOfDb(db: number): number {
    const law = FADER_LAW;
    if (db < law[0][0]) return 0;
    for (let i = 1; i < law.length; i++) {
        const [d0, p0] = law[i - 1], [d1, p1] = law[i];
        if (db <= d1) return p0 + (p1 - p0) * (db - d0) / (d1 - d0);
    }
    return 1;
}

// The level faders: Cubase's marks, each where the law puts it; silence (∞) at the left end.
const DB_SCALE = faderScale([
    // (silence: its tick here, its "-inf" a picture of its own a little further left — DB_SILENCE)
    { at: 0, label: '', long: true },
    // (-30 has room again since "-inf" moved to the track's left end; +6's label is DB_TOP's, its tick here)
    { at: 1, label: '' },
    ...[-30, -24, -18, -12, -6, 0].map(db => ({
        at: faderPlaceOfDb(db), label: db > 0 ? '+' + db : String(db), long: db === 0,
        minor: db === -24 || db === -18,
        // (-30 a pixel left of its tick: -24 stands close on its right — owner's request 2026-11-30)
        dx: db === -30 ? -1 : undefined,
    })),
    // (-40 a tick alone: its label would stand on "-inf"'s)
    ...[-40, -3, 3].map(db => ({ at: faderPlaceOfDb(db), label: '' })),
]);
// Silence's label, "-inf" as the number beside the fader says it (the ∞ sign was too small to
// read): a picture of its own, laid 3px left of the track's end, on the input's own background (the
// scale's pictures start half a cap in, and a track's background cannot reach past the track) —
// owner's requests 2026-11-30: 3px in, then at the end, then a little further.
const DB_SILENCE = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='20' height='26'>
  <text x='0' y='24.5' style='font: 600 7px Consolas, Menlo, monospace; fill: #8b939d'>-inf</text>
</svg>`);
// …and the top's, "+6", as far right of the track's other end (owner's requests 2026-11-30: further right, then back left, 5px in from the end).
const DB_TOP = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='16' height='26'>
  <text x='16' y='24.5' text-anchor='end' style='font: 600 7px Consolas, Menlo, monospace; fill: #8b939d'>+6</text>
</svg>`);
// The tempo (50 to 200 % — owner's request 2026-11-30, it was 150) and the score's level (0 to
// 200 %): even, they are percent. The tempo's ticks every 25 %, labelled every 50, 100 % long.
const TEMPO_SCALE = faderScale([50, 75, 100, 125, 150, 175, 200].map(v => ({
    at: (v - 50) / 150, label: v % 50 === 0 ? String(v) : '', long: v === 100,
})));
const PERCENT_SCALE = faderScale([0, 0.25, 0.5, 0.75, 1].map((at, i) => ({ at, label: String(50 * i), long: at === 0.5, minor: i % 2 === 1 })));

// A knob, lit from above: its shadow, a knurled skirt, and a concave cap.
const KNOB = svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='48' height='48' viewBox='0 0 48 48'>
  <defs>
    <radialGradient id='b' cx='.5' cy='.3' r='.75'>
      <stop offset='0' stop-color='#6a7078'/><stop offset='.55' stop-color='#2e3136'/><stop offset='1' stop-color='#121417'/>
    </radialGradient>
    <linearGradient id='c' x1='0' y1='0' x2='0' y2='1'>
      <stop offset='0' stop-color='#2a2d32'/><stop offset='1' stop-color='#5a6068'/>
    </linearGradient>
  </defs>
  <circle cx='24' cy='26' r='19' fill='#000' fill-opacity='.55'/>
  <circle cx='24' cy='24' r='19' fill='url(#b)' stroke='#08090a' stroke-width='1.2'/>
  <circle cx='24' cy='24' r='17.2' fill='none' stroke='#a0a7b0' stroke-opacity='.33' stroke-width='2.6' stroke-dasharray='1.1 1.6'/>
  <circle cx='24' cy='24' r='12.5' fill='url(#c)' stroke='#0b0c0e'/>
  <ellipse cx='24' cy='17.5' rx='8.5' ry='4.2' fill='#fff' fill-opacity='.07'/>
</svg>`);

const LCD_TEXT = '#8fe9ff';
const LED_GREEN = '#57f28a';
const LED_AMBER = '#ffbf3c';
const LED_BLUE = '#4fb6ff';

/**
 * The deck's skin, the `lilysharp.preview.deck` setting (owner's decision 2026-11-30): `black`, the
 * brushed metal above; `walnut`, the panels all walnut, the keys and the displays black as they
 * are; `walnutCheeks`, the panels black between walnut cheeks at their two ends, as a synth's
 * case. A class on <html> (deck-walnut, deck-walnutCheeks) — set before the body parses, as the
 * colour scheme is — so the rules here win over the black ones by that class alone.
 */
export type DeckSkin = 'black' | 'walnut' | 'walnutCheeks';

/** The setting's value as a skin: anything else is `black`. */
export function deckSkinOf(value: unknown): DeckSkin {
    return value === 'walnut' || value === 'walnutCheeks' ? value : 'black';
}

// Walnut: a dark grain stretched along the board and a fine light figure over a brown gradient —
// drawn by the browser from a few lines of SVG (no picture file), each panel its own seed.
function grain(w: number, h: number, seed: number): string {
    return svgUrl(`<svg xmlns='http://www.w3.org/2000/svg' width='${w}' height='${h}'>
  <filter id='g' x='0' y='0' width='100%' height='100%'>
    <feTurbulence type='fractalNoise' baseFrequency='0.004 0.11' numOctaves='4' seed='${seed}' stitchTiles='stitch'/>
    <feColorMatrix values='0 0 0 0 0.10  0 0 0 0 0.05  0 0 0 0 0.02  0.9 0 0 0 -0.25'/>
  </filter>
  <filter id='f' x='0' y='0' width='100%' height='100%'>
    <feTurbulence type='fractalNoise' baseFrequency='0.002 0.6' numOctaves='2' seed='${seed + 3}' stitchTiles='stitch'/>
    <feColorMatrix values='0 0 0 0 1  0 0 0 0 0.85  0 0 0 0 0.6  0.25 0 0 0 -0.08'/>
  </filter>
  <rect width='100%' height='100%' filter='url(#g)'/><rect width='100%' height='100%' filter='url(#f)'/>
</svg>`);
}
const WALNUT = 'linear-gradient(#7a4a2a, #5e3720 45%, #4a2a17)';
const CHEEK_LEFT = 'linear-gradient(90deg, #6b3f23, #4a2a17)';
const CHEEK_RIGHT = 'linear-gradient(90deg, #4a2a17, #6b3f23)';
/** A cheek's width: the header's, the mixer's. */
const CHEEK = 18;
const PANEL_CHEEK = 16;

const WOOD_CSS = `
        /* ---- walnut: the panels all wood, the keys and the displays black. ---- */
        :root.deck-walnut #deck {
            background: ${grain(600, 120, 4)}, ${WALNUT};
            border-bottom-color: #1c0f07;
            box-shadow: inset 0 1px 0 rgba(255, 225, 190, 0.25), inset 0 -1px 0 rgba(0, 0, 0, 0.5), 0 2px 6px rgba(0, 0, 0, 0.55);
        }
        :root.deck-walnut #practicePanel, :root.deck-walnut #tempoPanel, :root.deck-walnut #rangePanel {
            background: ${grain(600, 600, 9)}, ${WALNUT};
            border-color: #1c0f07; color: #f1e4d2;
        }
        /* The Range table on a black plate set in the wood, as the displays are: its cyan and blue
           read as on the metal; the note under it burnt in light. */
        :root.deck-walnut #rangePanel table {
            background: #121315; border: 1px solid #000; border-radius: 3px;
            box-shadow: inset 0 1px 4px rgba(0, 0, 0, 0.9), 0 1px 0 rgba(255, 220, 180, 0.15);
        }
        :root.deck-walnut #rangePanel .note { color: #e2cfb3; text-shadow: 0 1px 1px rgba(0, 0, 0, 0.8); }
        /* The words burnt in light on the wood, a shadow under them so they read on its grain. */
        :root.deck-walnut #deck label, :root.deck-walnut #deck #pageCount,
        :root.deck-walnut #practicePanel .mlabel, :root.deck-walnut #practicePanel button.mfold, :root.deck-walnut #practicePanel .plbl,
        :root.deck-walnut #tempoPanel .mlabel {
            color: #f3e2c8; text-shadow: 0 1px 1px rgba(0, 0, 0, 0.8);
        }
        :root.deck-walnut #deck .sep { background: linear-gradient(90deg, #2a170b 50%, rgba(255, 220, 180, 0.18) 50%); }
        :root.deck-walnut #practicePanel .mgroup + .mgroup { border-top-color: #2a170b; box-shadow: inset 0 1px 0 rgba(255, 220, 180, 0.15); }
        /* (the faders' scales as on the metal: brightening the track alone left "-inf" and "+6",
           drawn on the input beside it, dimmer than the marks between them) */

        /* ---- walnutCheeks: the metal between two walnut cheeks; the padding grows by a cheek, so
           every control keeps its place inside. ---- */
        :root.deck-walnutCheeks #deck {
            padding-left: ${12 + CHEEK}px; padding-right: ${12 + CHEEK}px;
            background:
                ${grain(CHEEK, 120, 4)} left top / ${CHEEK}px 100% no-repeat, ${CHEEK_LEFT} left top / ${CHEEK}px 100% no-repeat,
                ${grain(CHEEK, 120, 5)} right top / ${CHEEK}px 100% no-repeat, ${CHEEK_RIGHT} right top / ${CHEEK}px 100% no-repeat,
                ${BRUSHED}, linear-gradient(#3b3f45, #2a2d32 48%, #1f2124 52%, #18191c);
        }
        :root.deck-walnutCheeks #practicePanel, :root.deck-walnutCheeks #tempoPanel, :root.deck-walnutCheeks #rangePanel {
            padding-left: ${8 + PANEL_CHEEK}px; padding-right: ${8 + PANEL_CHEEK}px;
            background:
                ${grain(PANEL_CHEEK, 600, 9)} left top / ${PANEL_CHEEK}px 100% no-repeat, ${CHEEK_LEFT} left top / ${PANEL_CHEEK}px 100% no-repeat,
                ${grain(PANEL_CHEEK, 600, 10)} right top / ${PANEL_CHEEK}px 100% no-repeat, ${CHEEK_RIGHT} right top / ${PANEL_CHEEK}px 100% no-repeat,
                ${BRUSHED}, linear-gradient(#2e3136, #1d1f22);
        }
`;

export const DECK_CSS = `
        /* ---- The deck (previewDeck.ts): the header as a DAW's transport, dark in both schemes. ---- */
        #deck {
            color-scheme: dark;
            background: ${BRUSHED}, linear-gradient(#3b3f45, #2a2d32 48%, #1f2124 52%, #18191c);
            border-bottom: 1px solid #000;
            box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.10), 0 2px 6px rgba(0, 0, 0, 0.55);
        }
        #deck label {
            color: #9aa3ad; font-size: 10px; font-weight: 600; letter-spacing: 0.12em; text-transform: uppercase;
            text-shadow: 0 1px 0 #000;
        }
        #deck .sep {
            width: 2px; height: 26px; background: linear-gradient(90deg, #0b0c0d 50%, rgba(255, 255, 255, 0.09) 50%);
        }
        #deck button {
            background: ${KEY} center / 100% 100%;
            border: 1px solid #0b0c0e;
            border-radius: 4px;
            color: #c9ced6;
            box-shadow: 0 1px 2px rgba(0, 0, 0, 0.6), inset 0 0 0 1px rgba(255, 255, 255, 0.04);
            transition: color 0.12s, filter 0.12s;
        }
        #deck button:hover { background-image: ${KEY_HOVER}; color: #fff; }
        #deck button:active:not(:disabled) {
            background-image: ${KEY_DOWN};
            box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.7);
            transform: translateY(1px);
        }
        /* A key that cannot be pressed — a part not heard, a fader not in use — stays solid, only
           darker, in every skin (owner's reports 2026-11-30: faded by opacity, the panel's metal or
           wood showed through it). */
        #deck button:disabled, #practicePanel button:disabled:not(.mfold), #tempoPanel button:disabled:not(.mfold), #deck input:disabled,
        #practicePanel .pline.unheard button.pname {
            opacity: 1; filter: brightness(0.7);
        }
        #deck button:disabled, #practicePanel button:disabled:not(.mfold), #tempoPanel button:disabled:not(.mfold) { color: #5d6268; }
        #deck input:disabled { color: #3f7f8f; }
        #practicePanel input[type="range"]:disabled, #tempoPanel input[type="range"]:disabled { opacity: 1; filter: brightness(0.55); }
        #deck button:focus-visible { outline: 1px solid ${LED_BLUE}; outline-offset: 1px; }
        /* Pressed in and lit: sunk, its icon an LED of its own colour. */
        #deck button.toggle[aria-pressed="true"],
        #deck #playBtn.playing,
        #deck button.practice[aria-expanded="true"] {
            background-image: ${KEY_DOWN};
            border-color: #000;
            box-shadow: inset 0 2px 5px rgba(0, 0, 0, 0.8), 0 1px 0 rgba(255, 255, 255, 0.07);
            color: ${LED_BLUE};
        }
        #deck button.toggle[aria-pressed="true"] svg,
        #deck #playBtn.playing svg,
        #deck button.practice[aria-expanded="true"] svg {
            filter: drop-shadow(0 0 3px currentColor) drop-shadow(0 0 1px currentColor);
        }
        #deck #playBtn.playing { color: ${LED_GREEN}; }
        #deck #playBtn.playing.stale { color: ${LED_AMBER}; box-shadow: inset 0 0 0 1px ${LED_AMBER}, inset 0 2px 5px rgba(0, 0, 0, 0.8); }
        #deck #pauseBtn[aria-pressed="true"] { color: ${LED_AMBER}; }
        #deck #playBtn:not(.playing) { color: #dfe7df; }
        #deck #playBtn:not(.playing):hover { color: ${LED_GREEN}; }
        /* The AI key: a blue cap, lit. */
        #deck button.ai { background-image: ${KEY_AI}; color: #fff; border-color: #0f234f; }
        #deck button.ai:hover { background-image: ${KEY_AI_HOVER}; }
        #deck button.ai:active, #deck button.ai.pressed { background-image: ${KEY_AI}; filter: brightness(0.8); }
        #deck select {
            background-color: #121315;
            color: #d8dde3;
            border: 1px solid #000;
            border-radius: 3px;
            box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.8), 0 1px 0 rgba(255, 255, 255, 0.07);
        }
        /* The score's name lit as the mixer's names are (owner's request 2026-11-30: white, it stood apart). */
        #deck #renderSelect { color: ${LED_BLUE}; text-shadow: 0 0 5px rgba(79, 182, 255, 0.7); }
        #deck #renderSelect option { color: #d8dde3; text-shadow: none; }
        /* The bar and the time: an LCD, its digits lit. */
        #deck .where {
            padding: 2px 9px 2px 8px; min-height: 28px; box-sizing: border-box;
            background: ${LCD} center / 100% 100%;
            border: 1px solid #000; border-radius: 3px;
            box-shadow: inset 0 1px 4px rgba(0, 0, 0, 0.9), 0 1px 0 rgba(255, 255, 255, 0.08);
        }
        /* (clicked, it shows its place in the score — owner's decision 2026-11-30: a pointer, and a
           blue edge under it) */
        #deck .where { cursor: pointer; }
        #deck .where:hover { border-color: rgba(79, 182, 255, 0.6); }
        #deck .where:focus-visible { outline: 1px solid ${LED_BLUE}; outline-offset: 1px; }
        #deck .where .length {
            font-family: Consolas, 'Cascadia Mono', Menlo, monospace; font-size: 11.5px; letter-spacing: 0.04em;
            color: ${LCD_TEXT}; text-shadow: 0 0 4px rgba(79, 216, 255, 0.55);
        }
        #deck .where #barNow, #deck .where #barSlash, #deck .where #barLast { color: #5fd0ef; opacity: 0.9; }
        #deck .length { color: ${LCD_TEXT}; }
        /* The practice tempo over the Tempo key's metronome: amber, as a level off its mark — the music is
           not at the score's tempo. */
        #deck #tempoBtn .tempo-tag { color: ${LED_AMBER}; text-shadow: 0 0 4px rgba(255, 191, 60, 0.55); }
        #deck #pageInput {
            background: #0b1a1f; color: ${LCD_TEXT}; border: 1px solid #000; border-radius: 3px;
            font-family: Consolas, 'Cascadia Mono', Menlo, monospace;
            box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.9), 0 1px 0 rgba(255, 255, 255, 0.07);
            text-shadow: 0 0 4px rgba(79, 216, 255, 0.5);
        }
        #deck #pageCount { color: #9aa3ad; }
        /* The voices' microphone as a lamp in the key (owner's request 2026-12-01: a disc hung over the
           corner of ▶ could be no part of a real key): inside the face at its lower right, no disc —
           dark while nothing is sung yet, amber blinking while the engine sings, blue lit when every
           voice is ready, red when one will not be sung. The same on a voice's line in the mixer. */
        #deck .voice-badge, #practicePanel .parts .voice-badge {
            right: 4px; bottom: 3px; width: 9px; height: 9px; padding: 0;
            background: none; border-radius: 0;
        }
        #deck .voice-badge svg, #practicePanel .parts .voice-badge svg { width: 9px; height: 9px; }
        #deck .voice-badge, #practicePanel .parts .voice-badge,
        #deck .voice-badge[data-state="waiting"], #practicePanel .parts .voice-badge[data-state="waiting"] {
            /* (unlit, it still reads: a grey lens a little brighter than the key's face, a hair of light
               on its lower edge — owner's report 2026-12-01: darker, it was lost) */
            color: #8a9099; filter: drop-shadow(0 1px 0 rgba(0, 0, 0, 0.85)) drop-shadow(0 0 1px rgba(255, 255, 255, 0.18));
        }
        #deck .voice-badge[data-state="preparing"], #practicePanel .parts .voice-badge[data-state="preparing"] {
            color: ${LED_AMBER}; filter: drop-shadow(0 0 2px rgba(255, 191, 60, 0.8));
        }
        #deck .voice-badge[data-state="ready"], #practicePanel .parts .voice-badge[data-state="ready"] {
            color: ${LED_BLUE}; filter: drop-shadow(0 0 2px rgba(79, 182, 255, 0.9));
        }
        #deck .voice-badge[data-state="failed"], #practicePanel .parts .voice-badge[data-state="failed"] {
            color: #ff5a4f; filter: drop-shadow(0 0 2px rgba(255, 90, 79, 0.9));
        }
        /* The VST3 instruments' lamp, the microphone's mirror (owner's request 2026-12-02: "as the microphone, a light on the
           key"): inside the face at its UPPER right — the top for the instruments, the bottom for the voices. Unlit while
           the player that plays them sleeps (Play wakes it), amber blinking while it loads the sounds, blue lit while it
           plays them, red when it could not start. */
        #deck .vst-badge {
            right: 3.5px; top: 3px; width: 10px; height: 10px; padding: 0;
            background: none; border-radius: 0;
        }
        /* (an eighth note, drawn in lines as the microphone is — a large head, a short stem, a touch bolder: the instruments as notes, the voices as the microphone; owner's choices 2026-12-02, after a ukulele too small to read) */
        #deck .vst-badge svg, #practicePanel .parts .vst-badge svg { width: 10px; height: 10px; }
        /* (the same lamp on a VST3 part's line in the mixer, where the microphone sits on a voice's — owner's request 2026-12-02) */
        #practicePanel .parts .vst-badge {
            right: 4px; top: auto; bottom: 3px; width: 10px; height: 10px; padding: 0;
            background: none; border-radius: 0;
        }
        #deck .vst-badge, #deck .vst-badge[data-state="asleep"],
        #practicePanel .parts .vst-badge, #practicePanel .parts .vst-badge[data-state="asleep"] {
            opacity: 1;
            color: #8a9099; filter: drop-shadow(0 1px 0 rgba(0, 0, 0, 0.85)) drop-shadow(0 0 1px rgba(255, 255, 255, 0.18));
        }
        #deck .vst-badge[data-state="loading"], #practicePanel .parts .vst-badge[data-state="loading"] { color: ${LED_AMBER}; filter: drop-shadow(0 0 2px rgba(255, 191, 60, 0.8)); }
        #deck .vst-badge[data-state="ready"], #practicePanel .parts .vst-badge[data-state="ready"] { color: ${LED_BLUE}; filter: drop-shadow(0 0 2px rgba(79, 182, 255, 0.9)); }
        #deck .vst-badge[data-state="failed"], #practicePanel .parts .vst-badge[data-state="failed"] { color: #ff5a4f; filter: drop-shadow(0 0 2px rgba(255, 90, 79, 0.9)); }
        /* (the lamp takes the key's hover with it: the pointer on it is on the key) */
        #deck .play-wrap:hover #playBtn:not(.playing) { background-image: ${KEY_HOVER}; }
        /* Icons drawn wider than tall (the mixer's sideways faders, Repeat's arrows — owner's request
           2026-11-30: a little longer side to side): their own width at the icons' 15px height. */
        #deck button.icon svg.wide { width: 19px; }

        /* ---- The mixer panel and the tempo panel (owner's decision 2026-12-01: the mixer's top row,
           a panel of its own): the same metal, faders with caps, pans as knobs. ---- */
        #practicePanel, #tempoPanel {
            color-scheme: dark;
            background: ${BRUSHED}, linear-gradient(#2e3136, #1d1f22);
            color: #d3d8de;
            border: 1px solid #000;
            box-shadow: 0 6px 18px rgba(0, 0, 0, 0.6), inset 0 1px 0 rgba(255, 255, 255, 0.08);
        }
        #practicePanel .mgroup + .mgroup { border-top: 1px solid #0b0c0d; box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.06); }
        /* (the Audio group's Octave too — owner's report 2026-11-30: bold and white, it stood apart) */
        #practicePanel .mlabel, #practicePanel button.mfold, #practicePanel .plbl, #tempoPanel .mlabel {
            color: #9aa3ad; font-size: 10.5px; letter-spacing: 0.1em; text-transform: uppercase; text-shadow: 0 1px 0 #000;
        }
        #practicePanel button:not(.mfold):not(.panel-close), #tempoPanel button:not(.mfold):not(.panel-close) {
            background: ${KEY} center / 100% 100%;
            border: 1px solid #0b0c0e; border-radius: 3px; color: #c9ced6;
            box-shadow: 0 1px 2px rgba(0, 0, 0, 0.6);
        }
        /* Hovered, the face lightens and the caption keeps its colour (owner's reports 2026-11-30: a
           caption gone white read as a button turned on — Play, the recording's name, Metronome,
           Count-in). */
        #practicePanel button:not(.mfold):not(.panel-close):hover, #tempoPanel button:not(.mfold):not(.panel-close):hover { background-image: ${KEY_HOVER}; }
        /* Pressed in, it keeps its lit colour under the pointer too (owner's report 2026-11-30: the
           Score's Play and the recording's name went white on hover): as specific as the hover rule
           above and after it, so the hover only brightens it. */
        #practicePanel button[aria-pressed="true"]:not(.mfold):not(.panel-close),
        #tempoPanel button[aria-pressed="true"]:not(.mfold):not(.panel-close) {
            background-image: ${KEY_DOWN}; color: ${LED_BLUE}; border-color: #000;
            box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.8);
            text-shadow: 0 0 5px rgba(79, 182, 255, 0.7);
        }
        #practicePanel button[aria-pressed="true"]:not(.mfold):not(.panel-close):hover,
        #tempoPanel button[aria-pressed="true"]:not(.mfold):not(.panel-close):hover { filter: brightness(1.25); }
        #practicePanel button.msolo[aria-pressed="true"]:not(.mfold):not(.panel-close) { color: ${LED_AMBER}; text-shadow: 0 0 5px rgba(255, 191, 60, 0.7); }
        /* (a part let out stays grey under the pointer, a little lighter) */
        #practicePanel .parts button[aria-pressed="false"]:not(.mfold):not(.panel-close) { color: #7d848d; }
        #practicePanel .parts button[aria-pressed="false"]:not(.mfold):not(.panel-close):hover { color: #a3aab3; }
        #practicePanel select {
            background-color: #121315; color: #d8dde3; border: 1px solid #000; border-radius: 3px;
            box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.8);
        }
        #practicePanel .audio-status .audio-file { color: ${LED_BLUE}; }
        #practicePanel .flevel, #practicePanel .plevel, #practicePanel .tval, #tempoPanel .flevel {
            font-family: Consolas, 'Cascadia Mono', Menlo, monospace; color: ${LCD_TEXT}; opacity: 1;
            text-shadow: 0 0 4px rgba(79, 216, 255, 0.45);
        }
        /* A panel's top as tight as its foot (owner's request 2026-11-30): the close key takes no
           height of its own (its margins sum to none) and its top is 8px down, as the first row's
           is; the first row keeps the room at its right for it, 16px between its last key and the
           close key (owner's request 2026-11-30: a little wider than the keys' own gap). MEASURED
           2026-12-01 (headless Edge): the gap is the row's right padding + 2 (the group's own
           padding) - the key's right margin - its 26px.
           The tempo panel (its own since 2026-12-01): Metronome's top on the close key's top, the
           key 18px in from the panel's right edge as in the mixer below it (where the scroll bar's
           kept room puts it). */
        #tempoPanel .panel-close { margin: 8px 9px -34px 8px; }
        #tempoPanel .mgroup { padding-top: 8px; }
        #tempoPanel .mhead.mtempo { padding-right: 49px; }
        /* (the metronome's row under the tempo's, its key under Count-in — owner's requests 2026-12-04) */
        #tempoPanel .mhead.mclick { margin-top: 6px; }
        /* (Timing as tall as the faders' rows: TEMPO, METRONOME and TIMING an even 32px apart — owner's request
           2026-12-04; its 19px buttons put it 28.5px under METRONOME) */
        #tempoPanel .mhead.mtiming { min-height: 26px; }
        /* The mixer, its top the MIX row since the tempo row left it (2026-12-01): the close key's top
           on the row's, Save 16px left of it; a DAW's note over the row keeps the room too. */
        #practicePanel .panel-close { margin: 8px -6px -34px 8px; }
        #practicePanel #mixGroup { padding-top: 8px; }
        #practicePanel #mixGroup > .mhead:first-child, #practicePanel #dawMixNote { padding-right: 34px; }
        /* The Score's and the Recording's heads, column for column (owner's request 2026-11-30): the
           group's on/off — Play, the recording's name — as wide as each other (the room the row
           leaves, shared alike: neither one's text widens it), All, the fader, its number, the knob.
           The recording's All without parts keeps its room, unseen; the Score's number is as wide
           as the dB ones. */
        #practicePanel .mgroup[data-fold] > .mhead > button.toggle:not(.mall) { flex: 1 1 0; min-width: 0; max-width: none; }
        #practicePanel #audioAllBtn[hidden] { display: inline-block; visibility: hidden; }
        /* The recording's parts are always the separation's six — vocal, guitar, piano, other, bass,
           drums (owner, 2026-11-30): their buttons as wide as the longest of them, not the row's room. */
        #practicePanel .audio-part-rows .pline button.pname { flex: 0 0 auto; width: 6em; min-width: 0; }
        /* …and the whole line at the row's right, its fader, number, knob and place under the heads'
           own (the same widths and gaps from the right edge), the name and S just before the fader
           (owner's request 2026-11-30: the names stood far from their faders): the room left over
           goes before the name. */
        #practicePanel .audio-part-rows .pline button.pname { margin-left: auto; }
        /* The level's number: as wide as "-12dB", close to its fader and closer to the knob (owner's
           requests 2026-11-30: the gap between a fader and its knob was wide) — the row's 8px gaps
           drawn in to 3px and 2px. */
        /* (34px: the number shows while a fader moves — the knob keeps that room; silence is -∞.
           Set by its fader, not by the knob: owner's report 2026-11-30, it read as the knob's.) */
        #practicePanel .flevel.fdb, #practicePanel #scoreLevelValue, #tempoPanel #tempoValue, #tempoPanel #clickValue {
            width: 34px; margin-left: -3px; margin-right: -4px; text-align: left;
        }
        #practicePanel .plevel { width: 29px; }
        /* Every fader the same part (owner's request 2026-11-30: "as if built of the same physical
           parts"): 148px, the tempo panel's too, each in the same column at the row's right — fader
           148, number 34, knob 28, place 29, with their gaps: 252px. */
        #practicePanel input.fader, #tempoPanel input.fader { width: 148px; flex: 0 0 148px; min-width: 0; }
        /* A level fader's "-inf" a little left of its track's end (owner's requests 2026-11-30): the
           input 4px wider on the left, that 4px pulled back by a margin (the track, the thumb and
           every column stay where they were), and the label drawn on the input's own background
           there — a track's background cannot reach past the track. */
        #practicePanel input[type="range"].fader.db, #tempoPanel input[type="range"].fader.db {
            box-sizing: border-box; width: 156px; flex: 0 0 156px; padding: 0 4px; margin: 0 -4px;
            background: ${DB_SILENCE} 1px 0 / 20px 26px no-repeat, ${DB_TOP} right 6px top 0 / 16px 26px no-repeat;
        }
        #practicePanel .mcol { display: flex; align-items: center; justify-content: flex-end; gap: 8px; }
        #practicePanel .mcol > button { flex: 0 0 auto; white-space: nowrap; }
        /* MASTER: its name in the left column as every group's, its fader right after it, where the
           buttons below start (owner's request 2026-11-30, after the names stood by the faders and
           looked odd). */
        #practicePanel #masterStrip { flex: 0 0 auto; justify-content: flex-start; }
        /* Count-in and Metronome drawn (owner's request 2026-11-30: the words stood apart from the deck):
           the metronome the header's mixer button once wore — the header's Tempo key wears it now —,
           beats leading into Play for the count-in; square keys, lit as the header's toggles are. */
        #tempoPanel button.picto {
            display: inline-flex; align-items: center; justify-content: center;
            width: 36px; height: 26px; padding: 0; line-height: 0;
        }
        #tempoPanel button.picto svg { width: 16px; height: 16px; display: block; }
        #tempoPanel button.picto[aria-pressed="true"] svg { filter: drop-shadow(0 0 3px currentColor) drop-shadow(0 0 1px currentColor); }
        /* The mix list fills the MIX row up to its buttons (Use in This Score, Save / Duplicate). */
        #practicePanel #mixSelect { flex: 1 1 auto; width: auto; min-width: 6em; }
        /* The mix's name lit as the lines' names are (owner's request 2026-11-30: white, it stood apart). */
        #practicePanel #mixSelect { color: ${LED_BLUE}; text-shadow: 0 0 5px rgba(79, 182, 255, 0.7); }
        #practicePanel #mixSelect option { color: #d8dde3; text-shadow: none; }
        /* Save's room as wide as Duplicate, the word it turns into, so the list does not jump with it;
           Save at its right, 16px from the close key. */
        #practicePanel #mixGroup .mcol { flex: 0 0 80px; width: 80px; }
        /* Reset Listening at the MASTER row's right end, its right edge on the window's — the close key's
           above it (owner's decisions 2026-12-01; MEASURED: the row ends 8px short of the close key's
           right, which the scroll bar's kept room and the key's own margin put there). */
        #practicePanel #mixGroup .mcol.mreset { flex: 0 0 auto; width: auto; margin-left: auto; margin-right: -8px; }
        /* (the groups' names in capitals: MASTER the longest since RECORDING became AUDIO, owner's
           decision 2026-11-30 — the column as wide as it, with the fold mark before SCORE and AUDIO) */
        #practicePanel .mtitle { width: 6.6em; white-space: nowrap; }
        /* (TEMPO and METRONOME, the panel's names: one column, as wide as the longer word, each fader 8px after it) */
        #tempoPanel .mtitle { width: 8.2em; white-space: nowrap; }
        #practicePanel .plbl { opacity: 1; padding-top: 0; font-weight: 600; }
        /* Octave's − and +: square keys, the sign in the middle of each (owner's requests 2026-11-30:
           as text, the font's own glyphs stood off the middle) — drawn, not typed. */
        #practicePanel #audioOctDown, #practicePanel #audioOctUp {
            display: inline-flex; align-items: center; justify-content: center;
            width: 24px; height: 22px; padding: 0; line-height: 0;
        }
        #practicePanel #audioOctDown svg, #practicePanel #audioOctUp svg { width: 12px; height: 12px; display: block; }
        /* A fader: the cap in its slot, its scale under it — laid over the cap's travel, half a cap
           (6.5px) in from either end, so a mark is where the cap's centre line stands at that level. */
        #practicePanel input[type="range"].fader, #tempoPanel input[type="range"].fader {
            -webkit-appearance: none; appearance: none; height: 26px; background: transparent; cursor: pointer;
        }
        #practicePanel input[type="range"].fader::-webkit-slider-runnable-track, #tempoPanel input[type="range"].fader::-webkit-slider-runnable-track {
            height: 26px; background: ${PERCENT_SCALE} 6.5px 0 / calc(100% - 13px) 100% no-repeat, ${FADER_SLOT} 0 0 / 100% 100% no-repeat;
        }
        #practicePanel input[type="range"].fader.db::-webkit-slider-runnable-track, #tempoPanel input[type="range"].fader.db::-webkit-slider-runnable-track {
            background: ${DB_SCALE} 6.5px 0 / calc(100% - 13px) 100% no-repeat, ${FADER_SLOT} 0 0 / 100% 100% no-repeat;
        }
        #tempoPanel input[type="range"]#tempoSlider::-webkit-slider-runnable-track {
            height: 26px; background: ${TEMPO_SCALE} 6.5px 0 / calc(100% - 13px) 100% no-repeat, ${FADER_SLOT} 0 0 / 100% 100% no-repeat;
        }
        #practicePanel input[type="range"].fader::-webkit-slider-thumb, #tempoPanel input[type="range"].fader::-webkit-slider-thumb {
            -webkit-appearance: none; appearance: none; width: 13px; height: 16px; border: none; border-radius: 2px;
            background: ${FADER_CAP} center / 100% 100% no-repeat;
            box-shadow: 0 2px 3px rgba(0, 0, 0, 0.65);
        }
        #practicePanel input[type="range"].fader:hover::-webkit-slider-thumb, #tempoPanel input[type="range"].fader:hover::-webkit-slider-thumb { filter: brightness(1.08); }
        #practicePanel input[type="range"].fader:focus-visible, #tempoPanel input[type="range"].fader:focus-visible { outline: none; }
        #practicePanel input[type="range"].fader:focus-visible::-webkit-slider-thumb,
        #tempoPanel input[type="range"].fader:focus-visible::-webkit-slider-thumb { box-shadow: 0 0 0 1px ${LED_BLUE}, 0 2px 3px rgba(0, 0, 0, 0.65); }
        #practicePanel input[type="range"].fader:disabled, #tempoPanel input[type="range"].fader:disabled { cursor: default; }
        /* A pan: a knob, its arc lit from the middle to where it points. */
        .knob {
            position: relative; flex: 0 0 auto; width: 28px; height: 28px; display: inline-block;
            --a: 0deg; --from: 0deg; --len: 0deg;
        }
        .knob .knob-ring {
            position: absolute; inset: 0; border-radius: 50%; pointer-events: none;
            background:
                conic-gradient(from var(--from), ${LED_BLUE} 0 var(--len), transparent 0),
                conic-gradient(from -135deg, rgba(255, 255, 255, 0.13) 0 270deg, transparent 0);
            -webkit-mask: radial-gradient(circle, transparent 11.4px, #000 11.9px, #000 13.4px, transparent 13.9px);
            mask: radial-gradient(circle, transparent 11.4px, #000 11.9px, #000 13.4px, transparent 13.9px);
            filter: drop-shadow(0 0 2px rgba(79, 182, 255, 0.6));
        }
        .knob .knob-face {
            position: absolute; left: 3px; top: 3px; width: 22px; height: 22px; pointer-events: none;
            background: ${KNOB} center / 100% 100% no-repeat;
        }
        .knob .knob-pointer {
            position: absolute; left: 13px; top: 6px; width: 2px; height: 7px; border-radius: 1px; pointer-events: none;
            background: #eaf6ff; box-shadow: 0 0 3px rgba(150, 215, 255, 0.9);
            transform-origin: 1px 8px; transform: rotate(var(--a));
        }
        .knob input.pan {
            position: absolute; inset: 0; width: 100%; height: 100%; margin: 0; opacity: 0; cursor: ns-resize;
        }
        .knob:focus-within .knob-face { filter: drop-shadow(0 0 2px ${LED_BLUE}); }
        /* The knob in the middle of the room right of its fader, up to the panel's edge (owner's
           request 2026-11-30: MEASURED, a part's row: fader's end 724, the panel's edge 858 — the
           middle 791, the knob's centre 781): drawn 10px right of its place in the row, the number
           and the pan's value left where they are, and the same in every row (MASTER's too: its
           knob as far from its fader as every knob is from its own). */
        #practicePanel .knob { left: 10px; }

        /* ---- The Range panel: the mixer's metal (owner's request 2026-11-30: "its style the
           same"); the parts' names lit blue as the mixer's, the pitches and the tessitura on the
           display's cyan, the chart's bars LEDs. ---- */
        #rangePanel {
            color-scheme: dark;
            background: ${BRUSHED}, linear-gradient(#2e3136, #1d1f22);
            color: #d3d8de;
            border: 1px solid #000;
            box-shadow: 0 6px 18px rgba(0, 0, 0, 0.6), inset 0 1px 0 rgba(255, 255, 255, 0.08);
        }
        #rangePanel th {
            color: #9aa3ad; opacity: 1; font-size: 10.5px; letter-spacing: 0.1em; text-transform: uppercase;
            text-shadow: 0 1px 0 #000; padding-bottom: 5px;
            border-bottom: 1px solid #0b0c0d; box-shadow: 0 1px 0 rgba(255, 255, 255, 0.06);
        }
        #rangePanel tr:nth-child(2) td { padding-top: 6px; }
        #rangePanel td:first-child { color: ${LED_BLUE}; text-shadow: 0 0 5px rgba(79, 182, 255, 0.6); }
        #rangePanel .pitch, #rangePanel td.tess > div {
            font-family: Consolas, 'Cascadia Mono', Menlo, monospace; color: ${LCD_TEXT};
            text-shadow: 0 0 4px rgba(79, 216, 255, 0.45);
        }
        #rangePanel .where { color: #9aa3ad; opacity: 1; }
        #rangePanel td.end:hover { background: rgba(255, 255, 255, 0.07); }
        #rangePanel td.end.cur { background: rgba(79, 182, 255, 0.16); box-shadow: inset 0 0 0 1px rgba(79, 182, 255, 0.55); }
        #rangePanel .tess-bar { fill: ${LED_BLUE}; opacity: 0.3; }
        #rangePanel .tess-bar.in { opacity: 1; }
        #rangePanel .tess-line { fill: ${LED_BLUE}; }
        #rangePanel .tess-chart { filter: drop-shadow(0 0 2px rgba(79, 182, 255, 0.5)); }
        #rangePanel .note { color: #7d848d; opacity: 1; }

        /* ---- A panel's close: a key of the deck, not a small × (owner's request 2026-11-30), drawn
           as the panel going back up into the header it came down from — a bar, a chevron rising
           to it. ---- */
        #practicePanel .panel-close, #tempoPanel .panel-close, #rangePanel .panel-close {
            display: inline-flex; align-items: center; justify-content: center;
            width: 26px; height: 26px; padding: 0; line-height: 0; opacity: 1;
            background: ${KEY} center / 100% 100%;
            border: 1px solid #0b0c0e; border-radius: 3px; color: #c9ced6;
            box-shadow: 0 1px 2px rgba(0, 0, 0, 0.6);
        }
        #practicePanel .panel-close:hover, #tempoPanel .panel-close:hover, #rangePanel .panel-close:hover { background: ${KEY_HOVER} center / 100% 100%; color: #fff; }
        #practicePanel .panel-close:active, #tempoPanel .panel-close:active, #rangePanel .panel-close:active {
            background: ${KEY_DOWN} center / 100% 100%; box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.8);
        }
        #practicePanel .panel-close svg, #tempoPanel .panel-close svg, #rangePanel .panel-close svg { width: 14px; height: 14px; display: block; }
        #practicePanel .panel-close:focus-visible, #tempoPanel .panel-close:focus-visible, #rangePanel .panel-close:focus-visible { outline: 1px solid ${LED_BLUE}; outline-offset: 1px; }
        /* (in the Range panel too it takes no height, its top on the table's: what the panel says —
           the table, or a line alone: "Reading the ranges…", none, an error — keeps 32px at its right
           for it, as the mixer's and the tempo panel's first rows do) */
        #rangePanel .panel-close { margin: 0 -2px -26px 8px; }
        #rangePanel #rangeBody { margin-right: 32px; }
${WOOD_CSS}`;

export const DECK_JS = `
        // ---- A level fader's keys (previewDeck.ts): a press a dB, as the step keys' one press; the
        // fader's places are finer than a dB now (FADER_LAW), so the input's own step would crawl. ----
        function stepFaderByDb(fader) {
            const STEPS = { ArrowUp: 1, ArrowRight: 1, ArrowDown: -1, ArrowLeft: -1, PageUp: 6, PageDown: -6 };
            fader.addEventListener('keydown', e => {
                const d = STEPS[e.key];
                if (!d || e.ctrlKey || e.metaKey || e.altKey || fader.disabled) return;
                e.preventDefault();
                const db = dbOfPlace(fader.value);
                // (below the quietest is silence, and up from silence the quietest: as the step keys go)
                const next = db <= MIX_MIN_DB ? (d > 0 ? MIX_QUIETEST_DB : MIX_MIN_DB)
                    : db + d < MIX_QUIETEST_DB ? MIX_MIN_DB : Math.min(MIX_MAX_DB, db + d);
                if (next === db) return;
                fader.value = String(placeOfDb(next));
                fader.dispatchEvent(new Event('input'));
                fader.dispatchEvent(new Event('change'));
            });
        }
        // ---- The pans as knobs (previewDeck.ts) ----
        /** The pan's input wrapped in its knob: the knob goes where the input went. */
        function makeKnob(input) {
            const knob = document.createElement('span');
            knob.className = 'knob';
            const ring = document.createElement('span'); ring.className = 'knob-ring';
            const face = document.createElement('span'); face.className = 'knob-face';
            const pointer = document.createElement('span'); pointer.className = 'knob-pointer';
            knob.append(ring, face, pointer, input);
            return knob;
        }
        /** Turned to the pan's value (-100 L .. 100 R): 135 degrees either way of the top. */
        function paintKnob(knob, value) {
            const v = Math.max(-100, Math.min(100, Number(value) || 0));
            const a = v / 100 * 135;
            knob.style.setProperty('--a', a + 'deg');
            knob.style.setProperty('--from', Math.min(0, a) + 'deg');
            knob.style.setProperty('--len', Math.abs(a) + 'deg');
        }
        /** Turned by a drag: up or right turns it right, a step a pixel and a half (Shift: fine).
         *  The input's own press would jump it to where the pointer is on its narrow box, so the
         *  press is the knob's; a second press soon after the first is the double-click reset's
         *  (resetOnDoubleClick, which stopped it first). */
        function dragKnob(input) {
            let start = null;
            input.addEventListener('pointerdown', e => {
                if (e.button !== 0 || e.defaultPrevented || input.disabled) return;
                e.preventDefault();
                input.focus();
                input.setPointerCapture(e.pointerId);
                start = { x: e.clientX, y: e.clientY, v: Number(input.value), moved: false };
            });
            // (the mouse press behind the pointer press: kept from the input too)
            input.addEventListener('mousedown', e => { if (start) e.preventDefault(); });
            input.addEventListener('pointermove', e => {
                if (!start) return;
                const rate = e.shiftKey ? 0.3 : 1.5;
                const v = Math.max(-100, Math.min(100, Math.round(start.v + ((e.clientX - start.x) - (e.clientY - start.y)) * rate)));
                if (String(v) === input.value) return;
                input.value = String(v);
                start.moved = true;
                input.dispatchEvent(new Event('input', { bubbles: true }));
            });
            const end = () => {
                if (!start) return;
                const moved = start.moved;
                start = null;
                if (moved) input.dispatchEvent(new Event('change', { bubbles: true }));
            };
            input.addEventListener('pointerup', end);
            input.addEventListener('pointercancel', end);
        }
`;
