// Einrichtung Schritt für Schritt (Betrieb, Angebot, Räume, Zahlung, Absage, Fertig) und »Neu einrichten / Zurücksetzen«.
import { call } from './bridge.js';
import { $, $$, html, icon, on, modal, info, ask } from './ui.js';
import { S, go, route, fullEl, measure } from './core.js';
import { sections, collect, control } from './form.js';

const E = { schritt: 0, step: null, zurueck: 'artikel' };

route('einrichtung', async a => {
  E.zurueck = a.zurueck || 'artikel';
  E.step = (await call('setup.open', { schritt: a.schritt || 0 })).step;
  E.schritt = E.step.schritt;
  render();
});

const raumZeile = r => html`<div class="zeile" data-id="${r.id}">
    <input class="inp" data-f="name" data-t="text" value="${r.name}" placeholder="Name des Raums" style="width:340px;flex:none" autocomplete="off" spellcheck="false">
    ${control({ id: 'kap', typ: 'stepper', label: 'Höchstens wie viele Personen?', wert: r.kap, step: 5 })}<span class="hint">Personen</span>
    ${control({ id: 'weg', typ: 'check', label: 'entfernen', wert: false })}</div>`;

function inhalt(st) {
  const d = st.data;
  const frage = (titel, hinweis, body) => html`<section class="card sec"><h2>${titel}</h2>${hinweis ? html`<div class="hint">${hinweis}</div>` : ''}${body}</section>`;
  switch (st.schritt) {
    case 0: case 3: return html`<div id="e-form">${sections(d.abschnitte)}</div>`;
    case 1: return frage(d.titel, d.hinweis, html`<div class="angebote">${d.angebote.map(a => html`<button class="angebot${a.an ? ' on' : ''}" data-a="e-angebot" data-key="${a.key}"><span class="box2">${icon('check')}</span><span><b>${a.titel}</b><span>${a.text}</span></span></button>`)}</div>`);
    case 2: return frage(d.titel, d.hinweis, html`<div id="e-raeume">${(d.raeume.length ? d.raeume : [{ id: 0, name: '', kap: 0 }]).map(raumZeile)}</div><button class="linkbtn" data-a="e-raum">${icon('plus')} Weiterer Raum</button>`);
    case 4: return html`${frage(d.titel, d.hinweis, html`<div class="choice" id="e-ja" data-v="${d.ja ? '1' : '0'}" style="max-width:560px"><button data-a="e-ja" data-o="0" class="${d.ja ? '' : 'on'}">Nein, keine Pauschalen</button><button data-a="e-ja" data-o="1" class="${d.ja ? 'on' : ''}">Ja, gestaffelt nach Tagen</button></div>
        <div id="e-staffel" style="margin-top:14px"${d.ja ? '' : html` hidden`}>${d.zeilen.map(z => html`<div class="zeile"><span style="width:90px">Absage bis</span>
          ${control({ id: 'tage', typ: 'stepper', label: 'Tage vor der Veranstaltung', wert: z.tage, max: 365 })}<span>Tage vorher&nbsp; →</span>
          ${control({ id: 'pct', typ: 'stepper', label: 'Prozent des Auftragswerts', wert: z.pct, step: 5, max: 100 })}<span>%</span></div>`)}
          <div class="hint">${d.erklaerung}</div></div>`)}<div class="hint" style="padding:0 4px">${d.rechtshinweis}</div>`;
    default: return frage(d.titel, '', html`<dl class="kv" style="font-size:16px;gap:8px 18px">${d.zeilen.map(z => html`<dt>${z.k}</dt><dd>${z.v}</dd>`)}</dl>
        ${d.offen ? html`<div style="color:var(--warn);font-weight:600;margin-top:14px">${d.offen}</div>` : ''}<div class="hint" style="margin-top:14px">${d.hinweis}</div>`);
  }
}

function render() {
  const st = E.step, i = st.schritt;
  fullEl().innerHTML = html`<div class="vg">
    <header class="hero"><div class="titel" style="font-size:19px">Einrichtung – Schritt für Schritt</div><button class="btn km" data-a="e-spaeter">Später fortsetzen</button></header>
    <nav class="flow">${st.titel.map((t, n) => html`<button class="pill${n === i ? ' on' : ''}${n < i ? ' done' : ''}" data-a="e-go" data-n="${n}"><span class="nr">${n + 1}</span>${t}</button>`)}</nav>
    <div class="vbody"><div class="scroll grow" id="e-body" style="padding:2px 6px 2px 2px"><div style="max-width:1120px;margin:0 auto">${inhalt(st)}</div></div></div>
    <footer class="vfoot"><span class="warn"></span>
      ${i > 0 ? html`<button class="btn" data-a="e-go" data-n="${i - 1}" style="min-width:130px">${icon('left')} Zurück</button>` : ''}
      <button class="btn primary big" data-a="e-weiter">${st.weiter} ${icon('right')}</button></footer></div>`;
}

function daten() {
  switch (E.schritt) {
    case 0: case 3: return collect($('#e-form'));
    case 1: { const o = {}; for (const b of $$('.angebot')) o[b.dataset.key] = b.classList.contains('on'); return o; }
    case 2: return { zeilen: $$('#e-raeume .zeile').map(z => ({ id: +z.dataset.id, ...collect(z) })) };
    case 4: return { ja: $('#e-ja').dataset.v === '1', zeilen: $$('#e-staffel .zeile').map(z => collect(z)) };
  }
  return {};
}

async function wechsel(n) {
  const r = await call('setup.open', { save: { schritt: E.schritt, daten: daten() }, schritt: n });
  E.step = r.step; E.schritt = r.step.schritt;
  render();
}
async function ende(abschliessen) {
  const a = { save: { schritt: E.schritt, daten: daten() } };
  a[abschliessen ? 'abschliessen' : 'schliessen'] = true;
  const r = await call('setup.open', a);
  S.session = r.session;
  await go(E.zurueck);
}
on('e-go', el => measure('einrichtung:' + el.dataset.n, () => wechsel(+el.dataset.n)));
on('e-weiter', () => E.schritt === 5 ? ende(true) : measure('einrichtung:' + (E.schritt + 1), () => wechsel(E.schritt + 1)));
on('e-spaeter', () => ende(false));
on('e-angebot', el => el.classList.toggle('on'));
on('e-raum', () => $('#e-raeume').insertAdjacentHTML('beforeend', raumZeile({ id: 0, name: '', kap: 0 })));
on('e-ja', el => {
  const g = el.parentElement; g.dataset.v = el.dataset.o;
  for (const b of g.children) b.classList.toggle('on', b === el);
  $('#e-staffel').hidden = el.dataset.o !== '1';
});

/** Neu einrichten / zurücksetzen: drei klare Möglichkeiten. */
route('reset', async () => {
  const opt = (code, titel, text, cls) => html`<button class="angebot" data-close="${code}" style="width:100%;margin-bottom:10px;${cls === 'danger' ? 'background:var(--danger-soft);border-color:#F3C9C3' : ''}"><span><b style="${cls === 'danger' ? 'color:var(--danger)' : ''}">${titel}</b><span style="font-size:14px">${text}</span></span></button>`;
  const wahl = await modal({
    title: 'Neu einrichten', width: 780,
    body: html`${opt('EINRICHTEN', 'Einrichtung öffnen', 'Betrieb, Angebot, Räume, Zahlung und Absage Schritt für Schritt durchgehen. Es wird nichts gelöscht.', '')}
      ${opt('BEISPIELE', 'Beispielwerte entfernen', 'Löscht alle mitgelieferten Beispielartikel, -räume, -regeln und voreingestellten Zahlen (Stornostaffel, Löhne, Zuschläge …). Ihre Vorgänge und Verträge bleiben erhalten. Danach startet die Einrichtung.', '')}
      ${opt('NEU', 'Komplett neu beginnen', 'Startet mit einer leeren Datenbank – auch Vorgänge, Kunden und Benutzer-PINs sind dann weg (PIN wieder 0000). Die bisherige Datenbank wird nicht gelöscht, sondern im Datenordner aufbewahrt.', 'danger')}`,
    foot: html`<button class="btn ghost" data-close="">Abbrechen</button>`,
  });
  S.seite = 'einstellungen';
  if (!wahl) return;
  if (wahl === 'BEISPIELE') {
    if (!await ask('Alle Beispielartikel, Beispielräume, Beispielregeln und voreingestellten Zahlen werden entfernt. Vorher wird automatisch eine Datensicherung erstellt.\n\nJetzt entfernen?')) return;
    const r = await call('setup.reset', { wahl });
    S.session = r.session;
    await info(r.meldung);
  } else if (wahl === 'NEU') {
    if (!await ask('Wirklich komplett neu beginnen?\n\nVorgänge, Kunden und PINs sind danach nicht mehr im Programm. Die bisherige Datenbank bleibt als Datei im Datenordner erhalten.')) return;
    const r = await call('setup.reset', { wahl });
    S.session = r.session;
    await info(r.meldung);
  }
  await go('einrichtung', { schritt: 0, zurueck: 'artikel' });
});
on('s-einrichtung', el => go('einrichtung', { schritt: +el.dataset.schritt || 0, zurueck: 'dashboard' }));
