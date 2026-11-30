// Formulare aus der Beschreibung des Kerns: zeichnen, Werte einsammeln, Touch-Auswahl statt Tastatur für Zahl/Datum/Uhrzeit.
import { html, raw, icon, on, $, $$, fmtNum, fmtDate, pickTime, pickDate, pickNum, pickOption } from './ui.js';

const optText = (f, v) => { const o = (f.opt || []).find(x => x.v === v); return o ? o.t : v; };

function numText(v, f) { return v ? fmtNum(v, f.dez == null ? 2 : f.dez) + (f.einheit ? ' ' + f.einheit : '') : ''; }

/** Ein Bedienelement. Der Wert steht immer in data-v (bzw. im Textfeld); data-t = Typ, data-f = Feldname. */
export function control(f) {
  const id = f.id, flags = `${f.live ? ' data-live="1"' : ''}${f.regeln ? ' data-regeln="1"' : ''}`;
  switch (f.typ) {
    case 'text': return html`<input class="inp" type="text" data-f="${id}" data-t="text" value="${f.wert ?? ''}" autocomplete="off" spellcheck="false">`;
    case 'area': return html`<textarea class="inp" data-f="${id}" data-t="area" rows="3">${f.wert ?? ''}</textarea>`;
    case 'check': return html`<button type="button" class="check ${f.wert ? 'on' : ''}" data-a="f-check" data-f="${id}" data-t="check" data-v="${f.wert ? '1' : ''}"${raw(flags)}><span class="box">${icon('check')}</span><span>${f.label}</span></button>`;
    case 'choice': return html`<div class="choice" data-f="${id}" data-t="choice" data-v="${f.wert ?? ''}"${raw(flags)}>${(f.opt || []).map(o => html`<button type="button" data-a="f-choice" data-o="${o.v}" class="${o.v === (f.wert ?? '') ? 'on' : ''}">${o.t}</button>`)}</div>`;
    case 'select': return html`<button type="button" class="pick" data-a="f-select" data-f="${id}" data-t="select" data-v="${f.wert ?? ''}" data-titel="${f.label}" data-opt="${JSON.stringify(f.opt || [])}"${raw(flags)}><span>${optText(f, f.wert ?? '')}</span>${icon('down')}</button>`;
    case 'stepper': return html`<div class="stepper" data-f="${id}" data-t="stepper" data-v="${f.wert || 0}" data-step="${f.step || 1}" data-max="${f.max || 100000}" data-titel="${f.titel || f.label}"${raw(flags)}>
        <button type="button" class="btn sq" data-a="f-step" data-d="-1" aria-label="weniger">${icon('minus')}</button>
        <button type="button" class="pick" data-a="f-stepnum"><span>${f.wert || 0}</span></button>
        <button type="button" class="btn sq" data-a="f-step" data-d="1" aria-label="mehr">${icon('plus')}</button></div>`;
    case 'date': return html`<button type="button" class="pick ${f.wert ? '' : 'unset'}" data-a="f-date" data-f="${id}" data-t="date" data-v="${f.wert ?? ''}"${raw(flags)}><span>${f.wert ? fmtDate(f.wert) : 'Datum wählen'}</span>${icon('cal')}</button>`;
    case 'time': return html`<button type="button" class="pick ${f.wert ? '' : 'unset'}" data-a="f-time" data-f="${id}" data-t="time" data-v="${f.wert ?? ''}"${raw(flags)}><span>${f.wert ? f.wert + ' Uhr' : 'wählen'}</span></button>`;
    case 'num': return html`<button type="button" class="pick ${f.wert ? '' : 'unset'}" data-a="f-num" data-f="${id}" data-t="num" data-v="${f.wert || 0}" data-titel="${f.titel || f.label}" data-einheit="${f.einheit || ''}" data-dez="${f.dez == null ? 2 : f.dez}"${raw(flags)}><span>${numText(f.wert, f) || 'antippen'}</span></button>`;
  }
  return '';
}

export function field(f) {
  const lab = f.typ === 'check' || !f.label ? '' : html`<label>${f.label}</label>`;
  return html`<div class="field s${f.span || 12}">${lab}${control(f)}</div>`;
}

/** Abschnitte (Karten) eines Formulars. */
export function sections(abschnitte) {
  return abschnitte.map(s => html`<section class="card sec">
      <h2>${s.titel}</h2>${s.hinweis ? html`<div class="hint">${s.hinweis}</div>` : ''}
      ${s.zu ? html`<button type="button" class="linkbtn" data-a="f-auf">${s.zu}</button>` : ''}
      <div class="fgrid"${s.zu ? raw(' hidden') : ''}>${s.felder.map(field)}</div>
    </section>`);
}

/** Sammelt alle Werte innerhalb von root: { feldname: wert }. */
export function collect(root) {
  const o = {};
  for (const el of $$('[data-f]', root)) {
    const t = el.dataset.t, v = el.dataset.v;
    o[el.dataset.f] = t === 'text' || t === 'area' ? el.value : t === 'check' ? v === '1' : t === 'stepper' || t === 'num' ? +v || 0 : v;
  }
  return o;
}

function changed(el) { el.dispatchEvent(new CustomEvent('fchange', { bubbles: true, detail: { id: el.dataset.f, live: !!el.dataset.live, regeln: !!el.dataset.regeln } })); }

on('f-auf', el => { el.hidden = true; el.nextElementSibling.hidden = false; });
on('f-check', el => { const an = el.dataset.v !== '1'; el.dataset.v = an ? '1' : ''; el.classList.toggle('on', an); changed(el); });
on('f-choice', el => {
  const g = el.parentElement;
  if (g.dataset.v === el.dataset.o) return;
  g.dataset.v = el.dataset.o;
  for (const b of g.children) b.classList.toggle('on', b === el);
  changed(g);
});
on('f-select', async el => {
  const opt = JSON.parse(el.dataset.opt);
  const v = await pickOption({ titel: el.dataset.titel, opt, wert: el.dataset.v });
  if (v == null || v === el.dataset.v) return;
  el.dataset.v = v; el.firstElementChild.textContent = (opt.find(o => o.v === v) || { t: v }).t;
  changed(el);
});
function setStep(g, v) {
  v = Math.max(0, Math.min(+g.dataset.max, Math.round(v)));
  g.dataset.v = v; g.children[1].firstElementChild.textContent = v;
  changed(g);
}
on('f-step', el => { const g = el.parentElement; setStep(g, +g.dataset.v + +el.dataset.d * +g.dataset.step); });
on('f-stepnum', async el => {
  const g = el.parentElement;
  const v = await pickNum({ titel: g.dataset.titel, wert: +g.dataset.v, dezimal: false });
  if (v != null) setStep(g, v);
});
on('f-date', async el => {
  const v = await pickDate(el.dataset.v);
  if (v == null) return;
  el.dataset.v = v; el.classList.toggle('unset', !v); el.firstElementChild.textContent = v ? fmtDate(v) : 'Datum wählen';
  changed(el);
});
on('f-time', async el => {
  const v = await pickTime(el.dataset.v);
  if (v == null) return;
  el.dataset.v = v; el.classList.toggle('unset', !v); el.firstElementChild.textContent = v ? v + ' Uhr' : 'wählen';
  changed(el);
});
on('f-num', async el => {
  const dez = +el.dataset.dez;
  const v = await pickNum({ titel: el.dataset.titel, wert: +el.dataset.v, dezimal: dez > 0, einheit: el.dataset.einheit });
  if (v == null) return;
  setNum(el, v);
  changed(el);
});
/** Setzt den Wert eines Zahlenfelds (Ziffernblock-Feld) von außen. */
export function setNum(el, v) {
  el.dataset.v = v; el.classList.toggle('unset', !v);
  el.firstElementChild.textContent = numText(v, { dez: +el.dataset.dez, einheit: el.dataset.einheit }) || 'antippen';
}
export const val = (root, id) => collect(root)[id];
export { $ };
