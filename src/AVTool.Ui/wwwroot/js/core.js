// Gemeinsamer Zustand, Seitenwechsel mit Zeitmessung, Rahmen (Seitenleiste oder volle Breite).
import { call } from './bridge.js';
import { $, $$, html, icon, tap, info, toastAus } from './ui.js';

export const S = { session: null, seite: '' };
export const perf = [];
window.avtoolPerf = perf;

const routes = {};
export const route = (name, fn) => { routes[name] = fn; };

/** Misst »Antippen bis fertig gezeichnet« für einen Bildwechsel (ms = bis das Bild steht, inkl. Aufruf des Kerns). */
export async function measure(name, fn) {
  const jetzt = performance.now();
  const t0 = tap.ts && jetzt - tap.ts < 1500 ? tap.ts : jetzt;
  tap.ts = 0;
  const r = await fn();
  const dom = performance.now() - t0;
  requestAnimationFrame(() => setTimeout(() => {
    const ms = performance.now() - t0;
    perf.push({ name, dom: Math.round(dom * 10) / 10, ms: Math.round(ms * 10) / 10 });
    if (perf.length > 400) perf.shift();
    if (ms >= 120 && S.session && S.session.loggedIn && !S.session.kundenmodus) call('diagnose.langsam', { name, ms: Math.round(ms) }).catch(() => {});
  }, 0));
  return r;
}

export function go(name, args) {
  S.seite = name;
  toastAus();
  if (name === 'reset') return routes[name](args || {});     // Dialog: keine Bildwechsel-Messung
  return measure(name + (args && args.view ? ':' + args.view : ''), () => routes[name](args || {}));
}

const NAV = [['dashboard', 'Übersicht', 'home'], ['vorgaenge', 'Vorgänge', 'list'], ['vertraege', 'Verträge', 'doc'], ['emails', 'E-Mails', 'mail'], ['artikel', 'Artikel & Preise', 'tag'], ['einstellungen', 'Einstellungen', 'gear']];

/** Bereich rechts neben der Seitenleiste (legt den Rahmen bei Bedarf an). */
export function mainEl() {
  let m = $('#main');
  if (!m) {
    $('#app').innerHTML = html`<div class="shell"><aside class="side">
        <div class="side-logo"><img src="img/logo.png" alt=""><div><b>Smart Contract</b><span>&amp; Agreement Management</span></div></div>
        ${NAV.map(([p, t, i]) => html`<button class="nav" data-a="nav" data-p="${p}">${icon(i)}${t}</button>`)}
        <button class="btn gold big" data-a="neu">${icon('plus')} Neue Absprache</button>
        <div class="side-fuss"><div class="side-user" id="side-user"></div><button class="btn exit" data-a="quit">${icon('power')} Beenden</button></div>
      </aside><main class="main" id="main"></main></div>`;
    m = $('#main');
  }
  $('#side-user').textContent = `${S.session.user}  ·  ${S.session.role}`;
  return m;
}
export function setNav(p) { mainEl(); for (const b of $$('.nav')) b.classList.toggle('on', b.dataset.p === p); }
/** Merkt, ob die Seite gerade gewechselt hat – nur dann wird sie weich eingeblendet (nicht bei jedem Auffrischen). */
let zuletzt = '';
export function neuHier(name) { const n = zuletzt !== name; zuletzt = name; return n ? ' ein' : ''; }

/** Volle Breite ohne Seitenleiste (Vorgang im Kundengespräch, Einrichtung). */
export function fullEl() { return $('#app'); }

export async function runMeldungen(liste) { for (const m of liste || []) await info(m); }
