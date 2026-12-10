// Bausteine der Oberfläche: sicheres HTML, Ereignisverteilung, Dialoge, Touch-Auswahl (Uhrzeit, Datum, Zahl, PIN, Liste).
import { call, stat, ApiError } from './bridge.js';

export const $ = (s, r = document) => r.querySelector(s);
export const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));

// ---------------------------------------------------------------- HTML (alles wird maskiert, außer ausdrücklich raw)
class Raw { constructor(s) { this.s = s; } toString() { return this.s; } }
export const raw = s => new Raw(s == null ? '' : String(s));
const ESC = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export const esc = s => s == null ? '' : String(s).replace(/[&<>"']/g, c => ESC[c]);
function wert(v) {
  if (v == null || v === false || v === true) return '';
  if (v instanceof Raw) return v.s;
  if (Array.isArray(v)) { let o = ''; for (const x of v) o += wert(x); return o; }
  return esc(v);
}
export function html(strings, ...vals) {
  let o = strings[0];
  for (let i = 0; i < vals.length; i++) o += wert(vals[i]) + strings[i + 1];
  return new Raw(o);
}

const ICONS = {
  plus: '<path d="M12 5v14M5 12h14"/>', minus: '<path d="M5 12h14"/>', check: '<path d="M5 12.5l4.5 4.5L19 7.5"/>',
  left: '<path d="M15 5l-7 7 7 7"/>', right: '<path d="M9 5l7 7-7 7"/>', down: '<path d="M6 9l6 6 6-6"/>',
  back: '<path d="M21 6H9l-6 6 6 6h12a1 1 0 0 0 1-1V7a1 1 0 0 0-1-1zM17 10l-4 4M13 10l4 4"/>',
  x: '<path d="M6 6l12 12M18 6L6 18"/>', cal: '<rect x="4" y="5" width="16" height="15" rx="2"/><path d="M4 10h16M8 3v4M16 3v4"/>',
  clock: '<circle cx="12" cy="12" r="8.5"/><path d="M12 7.5V12l3 2"/>', home: '<path d="M4 11l8-7 8 7v8a1 1 0 0 1-1 1h-4v-6h-6v6H5a1 1 0 0 1-1-1z"/>',
  list: '<path d="M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01"/>', tag: '<path d="M4 4h7l9 9-7 7-9-9z"/><circle cx="8.5" cy="8.5" r="1.2"/>',
  gear: '<circle cx="12" cy="12" r="3"/><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M5.6 18.4l2.1-2.1M16.3 7.7l2.1-2.1"/>',
  power: '<path d="M12 4v8M7 6.5a7 7 0 1 0 10 0"/>', info: '<circle cx="12" cy="12" r="8.5"/><path d="M12 11v5M12 7.6v.2"/>',
  print: '<path d="M7 9V4h10v5M7 17H5a1 1 0 0 1-1-1v-5a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v5a1 1 0 0 1-1 1h-2"/><rect x="7" y="14" width="10" height="6" rx="1"/>',
  mail: '<rect x="3.5" y="5.5" width="17" height="13" rx="2"/><path d="M4 7l8 6 8-6"/>', doc: '<path d="M7 3.5h7l4 4V20a.5.5 0 0 1-.5.5h-10A.5.5 0 0 1 7 20z"/><path d="M14 3.5V8h4M10 12h5M10 16h5"/>',
  pen: '<path d="M4 20l1-4L16 5l3 3L8 19z"/><path d="M14 7l3 3"/>', users: '<circle cx="9" cy="9" r="3.2"/><path d="M3.5 19a5.5 5.5 0 0 1 11 0M16 6.2a3 3 0 0 1 0 5.6M17.5 14.3a5 5 0 0 1 3 4.7"/>', lock: '<rect x="5" y="11" width="14" height="9" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/>',
};
export const icon = n => raw(`<svg class="ic" viewBox="0 0 24 24" aria-hidden="true">${ICONS[n] || ''}</svg>`);

// ---------------------------------------------------------------- Zahlen und Datum
const NF2 = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
export const fmtNum = (n, dez = 2) => dez === 2 ? NF2.format(n) : new Intl.NumberFormat('de-DE', { minimumFractionDigits: dez, maximumFractionDigits: dez }).format(n);
export const fmtEuro = n => NF2.format(n) + ' €';
export const round2 = x => Math.floor(x * 100 + 0.5 + 1e-7) / 100;
const WT = ['So', 'Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa'];
const MON = ['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'];
const z2 = n => (n < 10 ? '0' : '') + n;
export const iso = d => `${d.getFullYear()}-${z2(d.getMonth() + 1)}-${z2(d.getDate())}`;
export function parseIso(s) { const m = /^(\d{4})-(\d\d)-(\d\d)/.exec(s || ''); return m ? new Date(+m[1], +m[2] - 1, +m[3]) : null; }
export function fmtDate(s) { const d = parseIso(s); return d ? `${WT[d.getDay()]}, ${z2(d.getDate())}.${z2(d.getMonth() + 1)}.${d.getFullYear()}` : ''; }

// ---------------------------------------------------------------- Ereignisse (eine Verteilung für alles)
const actions = {}, inputs = {};
export const on = (name, fn) => { actions[name] = fn; };
export const onInput = (name, fn, ms = 220) => { inputs[name] = { fn, ms, t: 0 }; };
export const tap = { ts: 0 };          // Zeitpunkt des letzten Antippens (für die Messung »Antippen bis gezeichnet«)

export async function guard(fn) {
  try { await fn(); }
  catch (e) {
    if (e instanceof ApiError) {
      if (e.kind === 'auth') { await warn('Bitte melden Sie sich erneut an.'); location.reload(); return; }
      await warn(e.message);
    } else { console.error(e); await warn('Unerwarteter Fehler: ' + (e && e.message || e)); }
  }
}

document.addEventListener('click', ev => { tap.ts = ev.timeStamp; }, true);
document.addEventListener('click', ev => {
  const el = ev.target.closest('[data-a]');
  if (!el || el.disabled) return;
  if (stat.inflight > 0) return;                 // während der Kern rechnet, zählt kein zweites Antippen
  const fn = actions[el.dataset.a];
  if (!fn) return;
  guard(() => fn(el, ev));
});
document.addEventListener('input', ev => {
  const el = ev.target.closest('[data-i]');
  const h = el && inputs[el.dataset.i];
  if (!h) return;
  clearTimeout(h.t);
  h.t = setTimeout(() => guard(() => h.fn(el)), h.ms);
});
document.addEventListener('contextmenu', ev => { if (!ev.target.closest('.inp, .sel, .doc, .msg, .textdlg, .box')) ev.preventDefault(); });

// ---------------------------------------------------------------- Bewegung (abschaltbar; folgt auch der Systemeinstellung)
const mq = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : { matches: false };
export function ruhigGesetzt() { try { return localStorage.getItem('avtool-ruhig') === '1'; } catch { return false; } }
export function setRuhig(an) { try { localStorage.setItem('avtool-ruhig', an ? '1' : '0'); } catch { /* privater Modus */ } document.documentElement.classList.toggle('ruhig', an); }
document.documentElement.classList.toggle('ruhig', ruhigGesetzt());
export const ruhig = () => mq.matches || document.documentElement.classList.contains('ruhig');
// iOS/Safari: ohne Touch-Hörer greift :active nicht – Schaltflächen sollen beim Antippen sofort sichtbar reagieren.
document.addEventListener('touchstart', () => {}, { passive: true });

/** Zahl in einem Element weich hochzählen (≤ 240 ms), z. B. die laufende Summe. text = neuer Text im deutschen Format. */
export function zaehle(el, text) {
  if (!el) return;
  const alt = el.textContent;
  if (alt === text) return;
  const zahl = t => { const m = /-?[\d.]+,\d\d/.exec(t || ''); return m ? parseFloat(m[0].replace(/\./g, '').replace(',', '.')) : null; };
  const a = zahl(alt), b = zahl(text);
  if (a == null || b == null || ruhig()) { el.textContent = text; return; }
  const muster = /-?[\d.]+,\d\d/, t0 = performance.now();
  el._z = (el._z || 0) + 1; const lauf = el._z;
  const schritt = jetzt => {
    if (el._z !== lauf || !document.body.contains(el)) return;
    const p = Math.min(1, (jetzt - t0) / 240), e = 1 - (1 - p) * (1 - p);
    el.textContent = p >= 1 ? text : text.replace(muster, fmtNum(a + (b - a) * e));
    if (p < 1) requestAnimationFrame(schritt);
  };
  requestAnimationFrame(schritt);
}

const BILDER = {
  kalender: '<rect x="14" y="20" width="68" height="60" rx="10" fill="#fff" stroke="#CBD5E1" stroke-width="2.5"/><path d="M14 38h68" stroke="#CBD5E1" stroke-width="2.5"/><rect x="14" y="20" width="68" height="18" rx="9" fill="#E3F4F0"/><path d="M32 14v12M64 14v12" stroke="#0E7C6B" stroke-width="4" stroke-linecap="round"/><circle cx="34" cy="52" r="4" fill="#CBD5E1"/><circle cx="48" cy="52" r="4" fill="#CBD5E1"/><circle cx="62" cy="52" r="4" fill="#C9A227"/><circle cx="34" cy="66" r="4" fill="#CBD5E1"/><circle cx="48" cy="66" r="4" fill="#CBD5E1"/>',
  liste: '<rect x="20" y="12" width="56" height="72" rx="9" fill="#fff" stroke="#CBD5E1" stroke-width="2.5"/><path d="M32 32h32M32 46h32M32 60h20" stroke="#CBD5E1" stroke-width="4" stroke-linecap="round"/><circle cx="70" cy="70" r="15" fill="#0E7C6B"/><path d="M70 63v14M63 70h14" stroke="#fff" stroke-width="3.5" stroke-linecap="round"/>',
  teller: '<circle cx="48" cy="50" r="32" fill="#fff" stroke="#CBD5E1" stroke-width="2.5"/><circle cx="48" cy="50" r="19" fill="#E3F4F0"/><path d="M8 26v20M3 26v10a5 5 0 0 0 10 0V26M8 46v30" stroke="#C9A227" stroke-width="3" stroke-linecap="round" fill="none"/><path d="M90 26c-5 4-6 14-3 22l3 2v26" stroke="#C9A227" stroke-width="3" stroke-linecap="round" fill="none"/>',
  haken: '<circle cx="48" cy="48" r="34" fill="#E3F4F0"/><circle cx="48" cy="48" r="24" fill="#0E7C6B"/><path d="M37 49l8 8 15-17" stroke="#fff" stroke-width="5" stroke-linecap="round" stroke-linejoin="round" fill="none"/>',
};
/** Leerer Zustand: kleine Zeichnung, ein Satz, höchstens eine klare nächste Aktion. aktion = raw-HTML einer Schaltfläche. */
export const leer = (bild, text, aktion = '') => html`<div class="leerbild"><svg viewBox="0 0 96 96" aria-hidden="true">${raw(BILDER[bild] || BILDER.liste)}</svg><div>${text}</div>${aktion}</div>`;

let toastT = 0;
/** Kurze Rückmeldung unten: art = ok | info | fehler. */
export function toast(text, art = 'ok') {
  const t = $('#toast');
  t.className = 'on ' + art;
  t.innerHTML = html`${icon(art === 'ok' ? 'check' : art === 'fehler' ? 'x' : 'info')}<span>${text}</span>`;
  clearTimeout(toastT); toastT = setTimeout(() => t.classList.remove('on'), 2200);
}
export function toastAus() { $('#toast').classList.remove('on'); }

// ---------------------------------------------------------------- Dialoge
/** Öffnet einen Dialog. Schaltflächen mit data-close="wert" schließen ihn; setup(el, close) für eigene Logik. */
export function modal({ title, body, foot, width = 560, setup, cls = '' }) {
  return new Promise(resolve => {
    const back = document.createElement('div');
    back.className = 'modal-back';
    back.innerHTML = `<div class="modal ${cls}" style="width:${width}px" role="dialog" aria-modal="true"><div class="modal-title">${esc(title)}</div><div class="modal-body">${wert(body)}</div><div class="modal-foot">${wert(foot)}</div></div>`;
    let zu = false;
    const close = v => { if (zu) return; zu = true; back.remove(); resolve(v); };
    back.addEventListener('click', ev => {
      const b = ev.target.closest('[data-close]');
      if (b && !b.disabled && stat.inflight === 0) close(b.dataset.close);
    });
    toastAus();
    $('#modals').appendChild(back);
    if (setup) setup(back.firstElementChild, close);
    const f = back.querySelector('[autofocus]');
    if (f) f.focus();
  });
}
const B = (label, value, cls = '') => html`<button class="btn ${cls}" data-close="${value}">${label}</button>`;

export const info = text => text ? modal({ title: 'Hinweis', body: html`<div class="msg">${text}</div>`, foot: B('OK', 'ok', 'primary') }) : Promise.resolve();
export const warn = text => modal({ title: 'Bitte beachten', body: html`<div class="msg">${text}</div>`, foot: B('OK', 'ok', 'dark') });
export const ask = async text => (await modal({ title: 'Bestätigen', body: html`<div class="msg">${text}</div>`, foot: html`${B('Nein', '')}${B('Ja', 'ja', 'primary')}` })) === 'ja';
export const textDialog = (title, text) => modal({ title, width: 900, body: html`<div class="textdlg">${text}</div>`, foot: B('Schließen', 'ok', 'primary') });

/** Texteingabe (echtes Textfeld – nur für freien Text und Passwörter). Rückgabe: Text oder "" bei Abbruch. */
export function input(title, frage, { einzeilig = false, passwort = false } = {}) {
  return modal({
    title, width: 620,
    body: html`<div class="hint" style="margin-bottom:10px;font-size:15px">${frage}</div>${einzeilig || passwort
      ? html`<input class="inp" id="dlg-in" type="${passwort ? 'password' : 'text'}" autocomplete="off" autofocus>`
      : html`<textarea class="inp" id="dlg-in" style="min-height:130px" autofocus></textarea>`}`,
    foot: html`<button class="btn" data-close="">Abbrechen</button><button class="btn primary" id="dlg-ok">OK</button>`,
    setup(el, close) {
      const inp = $('#dlg-in', el);
      $('#dlg-ok', el).addEventListener('click', () => close(inp.value.trim()));
      if (einzeilig || passwort) inp.addEventListener('keydown', ev => { if (ev.key === 'Enter') close(inp.value.trim()); });
    },
  });
}

// ---------------------------------------------------------------- Auswahl ohne Tastatur
/** Uhrzeit: erst Stunde, dann Minuten. Rückgabe "HH:MM", "" (keine Uhrzeit) oder null (Abbruch). */
export function pickTime(start) {
  const m0 = /^(\d{1,2}):(\d\d)/.exec(start || '');
  let h = m0 ? +m0[1] % 24 : -1, m = m0 ? Math.floor(+m0[2] / 15) * 15 : 0;
  const stunden = [...Array(18).keys()].map(i => i + 6).concat([0, 1, 2, 3, 4, 5]);
  return modal({
    title: 'Uhrzeit wählen', width: 640,
    body: html`<div class="timedisp" id="t-disp"></div>
      <div class="flabel" style="margin-bottom:6px">Stunde</div>
      <div class="tgrid" id="t-h" style="grid-template-columns:repeat(8,1fr);margin-bottom:12px">${stunden.map(x => html`<button data-h="${x}">${z2(x)}</button>`)}</div>
      <div class="flabel" style="margin-bottom:6px">Minuten</div>
      <div class="tgrid" id="t-m" style="grid-template-columns:repeat(4,1fr)">${[0, 15, 30, 45].map(x => html`<button data-m="${x}">:${z2(x)}</button>`)}</div>`,
    foot: html`<button class="btn ghost left" data-close="leer">Keine Uhrzeit</button><button class="btn" data-close="">Abbrechen</button><button class="btn primary" id="t-ok">Übernehmen</button>`,
    setup(el, close) {
      const zeigen = () => {
        $('#t-disp', el).textContent = h < 0 ? '– : –' : `${z2(h)}:${z2(m)} Uhr`;
        for (const b of $$('#t-h button', el)) b.classList.toggle('on', +b.dataset.h === h);
        for (const b of $$('#t-m button', el)) b.classList.toggle('on', h >= 0 && +b.dataset.m === m);
      };
      $('#t-h', el).addEventListener('click', ev => { const b = ev.target.closest('button'); if (b) { h = +b.dataset.h; zeigen(); } });
      $('#t-m', el).addEventListener('click', ev => { const b = ev.target.closest('button'); if (b) { m = +b.dataset.m; if (h < 0) h = 18; zeigen(); } });
      $('#t-ok', el).addEventListener('click', () => close(h < 0 ? 'leer' : `${z2(h)}:${z2(m)}`));
      zeigen();
    },
  }).then(v => v === 'leer' ? '' : v ? v : null);
}

/** Datum über einen großen Kalender. Rückgabe ISO-Datum, "" (kein Datum) oder null (Abbruch). */
export function pickDate(start) {
  const sel = parseIso(start);
  const heute = new Date();
  let y = (sel || heute).getFullYear(), mo = (sel || heute).getMonth();
  return modal({
    title: 'Datum wählen', width: 500,
    body: html`<div class="calhead">
        <button class="btn sq" data-d="-12" aria-label="Jahr zurück">«</button><button class="btn sq" data-d="-1" aria-label="Monat zurück">${icon('left')}</button>
        <div class="mon" id="c-mon"></div>
        <button class="btn sq" data-d="1" aria-label="Monat vor">${icon('right')}</button><button class="btn sq" data-d="12" aria-label="Jahr vor">»</button>
      </div><div class="tgrid" id="c-grid" style="grid-template-columns:repeat(7,1fr)"></div>`,
    foot: html`<button class="btn ghost left" data-close="leer">Kein Datum</button><button class="btn" data-close="">Abbrechen</button>`,
    setup(el, close) {
      const zeigen = () => {
        $('#c-mon', el).textContent = `${MON[mo]} ${y}`;
        const erster = new Date(y, mo, 1);
        const d = new Date(y, mo, 1 - ((erster.getDay() + 6) % 7));
        let o = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'].map(w => `<div class="wt">${w}</div>`).join('');
        const sIso = sel ? iso(sel) : '', hIso = iso(heute);
        for (let i = 0; i < 42; i++) {
          const k = iso(d);
          o += `<button data-day="${k}" class="${d.getMonth() !== mo ? 'aus' : ''}${k === sIso ? ' on' : ''}${k === hIso ? ' heute' : ''}">${d.getDate()}</button>`;
          d.setDate(d.getDate() + 1);
        }
        $('#c-grid', el).innerHTML = o;
      };
      el.addEventListener('click', ev => {
        const nav = ev.target.closest('[data-d]');
        if (nav) { const n = mo + +nav.dataset.d; y += Math.floor(n / 12); mo = ((n % 12) + 12) % 12; zeigen(); return; }
        const day = ev.target.closest('[data-day]');
        if (day) close(day.dataset.day);
      });
      zeigen();
    },
  }).then(v => v === 'leer' ? '' : v ? v : null);
}

/** Ziffernblock für Zahlen und Preise. Rückgabe Zahl oder null (Abbruch). */
export function pickNum({ titel = 'Zahl eingeben', wert: start = 0, dezimal = true, einheit = '' } = {}) {
  let s = !start ? '' : dezimal ? fmtNum(start).replace(/\./g, '') : String(Math.round(start));
  let neu = true;      // die erste Ziffer ersetzt den vorhandenen Wert
  return modal({
    title: titel, width: 400,
    body: html`<div class="numdisp"><span id="n-disp"></span> <small>${einheit}</small></div>
      <div class="keys" id="n-keys">${'123456789'.split('').map(c => html`<button data-k="${c}">${c}</button>`)}
        <button data-k="${dezimal ? ',' : 'C'}">${dezimal ? ',' : 'C'}</button><button data-k="0">0</button><button data-k="B" aria-label="Löschen">${icon('back')}</button></div>`,
    foot: html`<button class="btn" data-close="">Abbrechen</button><button class="btn primary" id="n-ok" style="min-width:160px">Übernehmen</button>`,
    setup(el, close) {
      const zeigen = () => { $('#n-disp', el).textContent = s.length ? s : '0'; };
      $('#n-keys', el).addEventListener('click', ev => {
        const b = ev.target.closest('button'); if (!b) return;
        const k = b.dataset.k;
        if (k === 'B') { neu = false; s = s.slice(0, -1); }
        else if (k === 'C') { s = ''; neu = false; }
        else if (k === ',') { if (neu) { s = '0'; neu = false; } if (!s.includes(',')) s += s.length ? ',' : '0,'; }
        else {
          if (neu) { s = ''; neu = false; }
          const i = s.indexOf(',');
          if ((i < 0 || s.length - i <= 2) && s.replace(',', '').length < 9) s += k;
        }
        zeigen();
      });
      $('#n-ok', el).addEventListener('click', () => close(String(parseFloat((s || '0').replace(',', '.')) || 0)));
      zeigen();
    },
  }).then(v => v === '' || v == null ? null : parseFloat(v));
}

/** PIN über den Ziffernblock. Rückgabe PIN oder null (Abbruch). */
export function pickPin({ titel = 'PIN eingeben', text = '', abbrechen = 'Abbrechen' } = {}) {
  let pin = '';
  return modal({
    title: titel, width: 380,
    body: html`${text ? html`<div class="hint" style="margin-bottom:10px;font-size:15px">${text}</div>` : ''}<div class="pindots leer" id="p-dots"></div>${pinKeys()}`,
    foot: html`<button class="btn ghost" data-close="">${abbrechen}</button>`,
    setup(el, close) { pinLogik(el, () => pin, v => { pin = v; }, () => close('ok:' + pin)); },
  }).then(v => v && v.startsWith('ok:') ? v.slice(3) : null);
}
export const pinKeys = () => html`<div class="keys" data-pinkeys>${'123456789'.split('').map(c => html`<button data-k="${c}">${c}</button>`)}
  <button data-k="B" aria-label="Löschen">${icon('back')}</button><button data-k="0">0</button><button data-k="OK" class="ok">OK</button></div>`;
export function pinLogik(el, get, set, ok) {
  const dots = $('.pindots', el);
  const zeigen = () => { const p = get(); dots.classList.toggle('leer', !p.length); dots.innerHTML = '<i></i>'.repeat(p.length); };
  $('[data-pinkeys]', el).addEventListener('click', ev => {
    const b = ev.target.closest('button'); if (!b || stat.inflight > 0) return;
    const k = b.dataset.k;
    if (k === 'OK') { ok(); return; }
    if (k === 'B') set(get().slice(0, -1)); else if (get().length < 12) set(get() + k);
    zeigen();
  });
  zeigen();
  return zeigen;
}

/** Auswahl aus einer Liste großer Schaltflächen. Rückgabe Wert oder null (Abbruch). */
export function pickOption({ titel = 'Bitte wählen', opt, wert: akt = '' }) {
  return modal({
    title: titel, width: 520,
    body: html`<div class="optlist">${opt.map((o, i) => html`<button data-close="o${i}" class="${o.v === akt ? 'on' : ''}"><span>${o.t}</span>${o.v === akt ? icon('check') : ''}</button>`)}</div>`,
    foot: html`<button class="btn" data-close="">Abbrechen</button>`,
  }).then(v => v ? opt[+v.slice(1)].v : null);
}

export { call };
