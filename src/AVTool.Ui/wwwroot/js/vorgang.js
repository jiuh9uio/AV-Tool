// Vorgang als Konfigurator: Kunde → Veranstaltung → Gäste → Leistungen → Konditionen → Vertrag → Unterschrift.
// Intern zusätzlich Kalkulation und Akte. Was sichtbar ist (Kundenmodus, »Was rechne ich ab?«), entscheidet der Kern.
import { call } from './bridge.js';
import { $, $$, html, raw, icon, on, onInput, guard, modal, info, warn, ask, input, textDialog, toast, pickPin, pickOption, zaehle, leer, ruhig } from './ui.js';
import { mailEinrichten } from './mail.js';
import { S, go, route, fullEl, measure } from './core.js';
import { sections, collect, field, setNum } from './form.js';
import { artikelDialog } from './app.js';

const FORM = ['kunde', 'veranstaltung', 'gaeste', 'konditionen'];
const V = { vid: '', view: 'kunde', cid: -1, tag: 'S:', suche: '', sel: 0, head: null, data: null, timer: 0, letzter: 'kunde', modell: -1, steht: false, hinweis: '', dirty: false };

route('vorgang', async a => {
  Object.assign(V, { vid: a.vid, view: a.view || 'kunde', cid: -1, tag: 'S:', suche: '', sel: 0, modell: -1, steht: false, letzter: 'kunde', hinweis: '', dirty: false });
  await laden(V.view, { save: false });
});

const istForm = v => FORM.includes(v);
const werte = () => collect($('#v-form'));

/** Ein Aufruf je Schrittwechsel: aktuellen Formularschritt speichern und die neue Ansicht holen. */
async function laden(view, { save = true, scroll = false } = {}) {
  clearTimeout(V.timer);
  await sichereTexte();
  const a = { vid: V.vid, view, tag: V.tag, suche: V.suche };
  if (view === 'vertrag') a.cid = V.cid;
  if (save && V.steht && istForm(V.view) && $('#v-form')) a.save = { view: V.view, werte: werte() };
  const sc = () => $('#v-form') || $('#l-scroll');
  const top = scroll && sc() ? sc().scrollTop : 0;
  const r = await call('vorgang.open', a);
  V.view = r.view; V.head = r.head; V.data = r.data; V.steht = true;
  if (r.view === 'vertrag') V.cid = r.data.cid;
  if (V.head.ablauf.some(x => x.key === r.view)) V.letzter = r.view;
  render();
  if (top && sc()) sc().scrollTop = top;
  if (r.meldung) await info(r.meldung);
}
const zeige = (view, opt) => measure('vorgang:' + view, () => laden(view, opt));

// ================================================================ Rahmen
function heroHtml() {
  const h = V.head;
  // Im Kundenmodus sieht der Gast den Namen des Hauses statt Vorgangsnummer und internem Status.
  const titel = h.kundenmodus
    ? html`<b>${h.firma || 'Ihre Veranstaltung'}</b><i>·</i>${h.art} ${h.datum}${h.kunde ? html`<i>·</i>${h.kunde}` : ''}`
    : html`<b>${h.vid}</b><i>·</i>${h.art} ${h.datum}${h.kunde ? html`<i>·</i>${h.kunde}` : ''}<i>·</i>${h.status}`;
  return html`<div class="titel">${titel}</div>
    <div class="summe" id="v-summe">${h.summe}</div>
    <button class="btn km${h.kundenmodus ? ' on' : ''}" data-a="v-km">${h.kundenmodus ? icon('lock') : ''}Kundenmodus: ${h.kundenmodus ? 'EIN' : 'AUS'}</button>
    <button class="btn gold" data-a="v-close">Speichern und schließen</button>`;
}
/** Kopf auffrischen; die laufende Summe zählt weich auf den neuen Wert. */
function setHead(h) {
  if (!h) return;
  const alt = $('#v-summe') ? $('#v-summe').textContent : '';
  V.head = h; $('#v-hero').innerHTML = heroHtml();
  if (alt && alt !== h.summe) { $('#v-summe').textContent = alt; zaehle($('#v-summe'), h.summe); }
}

let gezeigt = { view: '', i: 0 };
function render() {
  const h = V.head, ab = h.ablauf, i = ab.findIndex(x => x.key === V.view), seite = i < 0;
  // Nur beim Wechsel des Schritts gleitet der Inhalt herein (vorwärts von rechts, zurück von links) – nicht beim Auffrischen.
  const wechsel = gezeigt.view !== V.vid + V.view;
  const ein = !wechsel ? '' : seite || gezeigt.i < 0 ? ' ein' : i >= gezeigt.i ? ' ein-r' : ' ein-l';
  const altSumme = $('#v-summe') ? $('#v-summe').textContent : '';
  gezeigt = { view: V.vid + V.view, i };
  fullEl().innerHTML = html`<div class="vg${h.kundenmodus ? ' gast' : ''}">
    <header class="hero" id="v-hero">${heroHtml()}</header>
    <nav class="flow">${ab.map((x, n) => html`<button class="pill${n === i ? ' on' + (wechsel ? ' pop' : '') : ''}${!seite && n < i ? ' done' : ''}" data-a="v-go" data-view="${x.key}"><span class="nr">${!seite && n < i ? icon('check') : n + 1}</span>${x.titel}</button>`)}
      <span class="sp"></span>
      ${h.tabs.kalkulation ? html`<button class="pill neben${V.view === 'kalkulation' ? ' on' : ''}" data-a="v-go" data-view="kalkulation">Kalkulation</button>` : ''}
      ${h.tabs.akte ? html`<button class="pill neben${V.view === 'akte' ? ' on' : ''}" data-a="v-go" data-view="akte">Akte</button>` : ''}</nav>
    <div class="vbody${ein}" id="vbody">${VIEWS[V.view](V.data)}</div>
    <footer class="vfoot"><span class="warn">${h.hinweis}</span>
      ${i > 0 || seite ? html`<button class="btn" data-a="v-go" data-view="${seite ? V.letzter : ab[i - 1].key}" style="min-width:130px">${icon('left')} Zurück</button>` : ''}
      ${!seite && i < ab.length - 1 ? html`<button class="btn primary big" data-a="v-go" data-view="${ab[i + 1].key}">Weiter:  ${ab[i + 1].titel} ${icon('right')}</button>` : ''}
    </footer></div>`;
  if (!wechsel && altSumme && altSumme !== h.summe) { $('#v-summe').textContent = altSumme; zaehle($('#v-summe'), h.summe); }
}

on('v-go', el => zeige(el.dataset.view));

on('v-km', async () => {
  await sichereTexte();
  if (!V.head.kundenmodus) {
    if (istForm(V.view)) await call('vorgang.save', { vid: V.vid, view: V.view, werte: werte() });
    S.session = await call('auth.kundenmodus', { an: true, vid: V.vid });
  } else {
    const pin = await pickPin({ titel: 'Kundenmodus verlassen', text: `PIN von »${S.session.user}« eingeben` });
    if (pin == null) return;
    S.session = await call('auth.kundenmodus', { an: false, pin });
  }
  await laden(V.view, { save: false });
});

on('v-close', async () => {
  clearTimeout(V.timer);
  await sichereTexte();
  if (istForm(V.view)) { const r = await call('vorgang.save', { vid: V.vid, view: V.view, werte: werte() }); if (r.meldung) await info(r.meldung); }
  if (V.head.kundenmodus) {
    const pin = await pickPin({ titel: 'Kundenmodus verlassen', text: `PIN von »${S.session.user}« eingeben` });
    if (pin == null) return;
    S.session = await call('auth.kundenmodus', { an: false, pin });
  }
  V.steht = false;
  await go('dashboard');
});

// ================================================================ Formularschritte
const regelnHtml = l => l.length ? l.map(r => html`<div class="regel"><span class="chip ${r.art === 'SPERRE' ? 'red' : r.art === 'PFLICHT' ? 'gold' : 'pri'}">${r.label}</span><b>${r.titel}</b><div class="hint">${r.text}</div></div>`)
  : html`<div class="hint">Aktuell greifen keine besonderen Regeln.</div>`;
const formView = d => html`<div class="split split-form">
    <div class="scroll" id="v-form" style="padding:2px 6px 2px 2px">${sections(d.abschnitte)}</div>
    <aside class="card panel"><h2>Regeln &amp; Hinweise</h2><div class="scroll grow" id="v-regeln">${regelnHtml(d.regeln)}</div></aside></div>`;

document.addEventListener('fchange', ev => {
  if (S.seite !== 'vorgang' || !ev.target.closest('#v-form')) return;
  if (ev.detail.live) { guard(() => laden(V.view, { scroll: true })); return; }
  if (!ev.detail.regeln) return;
  // Speichern und Regeln neu auswerten – verzögert, damit schnelles Tippen auf +/− nicht jedes Mal rechnet.
  clearTimeout(V.timer);
  const view = V.view;
  V.timer = setTimeout(() => guard(async () => {
    if (V.view !== view || !$('#v-form')) return;
    const r = await call('vorgang.save', { vid: V.vid, view, werte: werte(), regeln: true });
    if (V.view !== view || !$('#v-regeln')) return;
    $('#v-regeln').innerHTML = regelnHtml(r.regeln);
    setHead(r.head);
  }), 450);
});

// ================================================================ Speisen & Getränke, weitere Leistungen
const tilesHtml = k => html`${k.tiles.map(t => html`<div class="tile">
      <div class="kopf"><span class="chip">${t.chip}</span>${t.kost ? html`<span class="chip pri">${t.kost}</span>` : ''}${k.pflegen ? html`<button class="edit" data-a="l-edit" data-id="${t.id}">Ändern</button>` : ''}</div>
      <div class="name">${t.name}</div><div class="beschr">${t.beschr}</div>
      <div class="preis"><b>${t.preis}</b> <span>${t.einheit}</span><div class="uvp">unverbindliche Preisempfehlung</div></div>
      <button class="btn primary block" data-a="l-add" data-id="${t.id}">${icon('plus')} Hinzufügen</button></div>`)}
    ${k.neu ? html`<button class="tile neu" data-a="l-neu"><span class="plus">+</span><b>Neuer Artikel</b><span class="hint">${k.neu.text}</span></button>` : ''}
    ${k.leer ? html`<div class="leer">${k.leer}</div>` : ''}`;

/** Karte A: Begrüßungsgetränk – Nein | je Artikel eine Schaltfläche | Eigene Absprache. */
const begrHtml = b => !b ? '' : html`<section class="card sec" id="l-begr"><h2>Begrüßungsgetränk</h2><div class="hint">Gibt es zur Begrüßung ein Getränk – und welches?</div>
    <div class="choice gross">
      <button data-a="b-art" data-art="NEIN" class="${b.art === 'NEIN' ? 'on' : ''}">Nein</button>
      ${b.artikel.map(x => html`<button data-a="b-art" data-art="ARTIKEL" data-id="${x.id}" class="zwei${b.art === 'ARTIKEL' && b.leistungId === x.id ? ' on' : ''}"><b>${x.name}</b><small>${x.preis}</small></button>`)}
      <button data-a="b-art" data-art="EIGEN" class="${b.art === 'EIGEN' ? 'on' : ''}">Eigene Absprache</button>
    </div>
    ${b.art === 'EIGEN' ? html`<div class="fgrid" style="margin-top:12px"><div class="field s8"><label>Was wurde vereinbart? (z. B. Sekt, Aperitif, eigene Bestellung)</label><input class="inp" id="b-text" data-i="l-text" value="${b.text}" autocomplete="off"></div>
      ${field({ id: 'b.preis', typ: 'num', label: b.preisLabel, wert: b.preis, span: 4, titel: 'Preis je Person in Euro', einheit: '€' })}</div>` : ''}
    ${b.anlegen ? html`<button class="linkbtn klein" data-a="b-neu">${icon('plus')} Begrüßungsgetränk anlegen</button>` : ''}
  </section>`;

const pauschale = (t, pflegen, chip) => html`<div class="tile wahl${t.an ? ' on' : ''}">
    <div class="kopf">${chip ? html`<span class="chip gold">${chip}</span>` : ''}${pflegen ? html`<button class="edit" data-a="s-edit" data-id="${t.id}">Ändern</button>` : ''}</div>
    <div class="name">${t.name}</div><div class="beschr voll">${t.beschr}</div>
    <div class="preis"><b>${t.preis}</b> <span>je Person</span><div class="uvp">unverbindliche Preisempfehlung</div></div>
    <button class="btn ${t.an ? '' : 'primary'} block" data-a="s-wahl" data-id="${t.id}">${t.an ? html`${icon('check')} Gewählt` : 'Auswählen'}</button></div>`;

function speisenInhalt(s) {
  switch (s.modus) {
    case 'À-la-carte': return html`<div class="note">${s.alacarte}</div>
      <div class="field" style="margin-top:10px"><label>Anmerkung (optional)</label><textarea class="inp" id="s-text" data-i="l-text" rows="2" style="min-height:64px">${s.hinweisText}</textarea></div>`;
    case 'Kleines Menü': return html`<div class="fgrid"><div class="field s8"><label>Speisen (je Zeile ein Gang/Gericht)</label><textarea class="inp" id="s-text" data-i="l-text" rows="4" style="min-height:118px">${s.menueText}</textarea></div>
      ${field({ id: 's.preis', typ: 'num', label: s.preisLabel, wert: s.preis, span: 4, titel: 'Preis je Person in Euro', einheit: '€' })}</div>`;
    case 'Menü': return html`<div class="tiles wahl">${s.menues.map(t => pauschale(t, s.pflegen, ''))}
      ${s.pflegen ? html`<button class="tile neu" data-a="s-neu" data-kat="G:Menü"><span class="plus">+</span><b>Neues Menü</b><span class="hint">mit Inhalt und Pauschalpreis je Person</span></button>` : ''}
      ${!s.menues.length && !s.pflegen ? html`<div class="leer">Es sind noch keine Menüs hinterlegt.</div>` : ''}</div>`;
    case 'Buffet': return html`<div class="tiles wahl drei">${s.buffets.map(t => t.id ? pauschale(t, s.pflegen, t.label)
      : html`<button class="tile neu" data-a="s-neu" data-kat="G:Buffet" data-stufe="${t.stufe}"><span class="chip gold">${t.label}</span><span class="plus">+</span><span class="hint">${t.beschr}</span></button>`)}
      ${!s.buffets.length ? html`<div class="leer">Es sind noch keine Buffets hinterlegt.</div>` : ''}</div>`;
    case 'Tagung': return html`<div class="tiles wahl">${s.tagung.map(t => pauschale(t, false, ''))}${!s.tagung.length ? html`<div class="leer">Es sind noch keine Tagungspauschalen hinterlegt (Artikel &amp; Preise › Tagungspauschalen).</div>` : ''}</div>`;
    case 'Ohne': return html`<div class="note">Es werden keine Speisen vereinbart.</div>`;
  }
  return html`<div class="hint">Bitte oben antippen, wie gegessen wird.</div>`;
}
/** Karte B: Speisen – À la carte | Kleines Menü | Menü (Pauschale) | Buffet | Keine Speisen. */
const speisenHtml = s => !s ? '' : html`<section class="card sec" id="l-speisen"><h2>Speisen</h2><div class="hint">Wie wird gegessen?</div>
    <div class="choice gross" style="margin-bottom:12px">${s.modi.map(m => html`<button data-a="s-modus" data-modus="${m.v}" class="${m.v === s.modus ? 'on' : ''}">${m.t}</button>`)}</div>
    ${speisenInhalt(s)}</section>`;

function auswahlHtml(a) {
  return html`<div class="scroll grow" id="l-pos">${a.pos.length ? a.pos.map(p => html`<div class="pos${p.id === V.sel ? ' on' : ''}" data-pid="${p.id}">
        <button class="kopf" data-a="l-sel" data-id="${p.id}"><span class="grow" style="min-width:0"><b>${p.name}</b><div class="z${p.warn ? ' warn' : ''}">${p.zeile}</div></span><b>${p.summe}</b></button>
        ${p.id === V.sel ? html`<div class="akt"><button class="btn" data-a="l-menge" data-d="-1" aria-label="weniger">${icon('minus')}</button><button class="btn" data-a="l-menge" data-d="1" aria-label="mehr">${icon('plus')}</button>
          <button class="btn" data-a="l-preis">Preis</button><button class="btn danger" data-a="l-del">Löschen</button></div>` : ''}</div>`)
      : leer('teller', 'Noch nichts ausgewählt. Was Sie links antippen, erscheint hier.')}</div>
    <div class="summen">
      ${a.noshow ? html`<div class="noshow"><span class="grow">${a.noshow.text}</span>${a.noshow.btn ? html`<button class="btn gold" data-a="l-noshow" style="min-height:44px;padding:0 12px">Übernehmen</button>` : ''}</div>` : ''}
      <div class="z"><span>Summe netto</span><span>${a.netto}</span></div><div class="z"><span>Umsatzsteuer</span><span>${a.ust}</span></div>
      <div class="tot"><span>Gesamt</span><b id="l-tot">${a.brutto}</b></div>
      ${a.mu ? html`<div class="hint">${a.mu}</div>` : ''}
      ${a.intern ? html`<div class="intern t-${a.intern.stufe}">${a.intern.text}</div>` : ''}
    </div>`;
}
const leistungenView = d => html`<div class="split split-l2">
    <div class="scroll" id="l-scroll" style="padding:2px 6px 2px 2px">
      ${begrHtml(d.begruessung)}${speisenHtml(d.speisen)}
      <section class="card sec"><h2>Weitere Leistungen</h2>
        <div class="kats" id="l-kat">${d.kategorien.map(k => html`<button class="kat${k.tag === d.katalog.tag && !V.suche ? ' on' : ''}" data-a="l-kat" data-tag="${k.tag}">${k.text}</button>`)}
          <input class="inp" data-i="l-suche" id="l-suche" placeholder="Suche …" value="${V.suche}" autocomplete="off" spellcheck="false"></div>
        <div class="tiles" id="l-tiles">${tilesHtml(d.katalog)}</div>
        <div class="hint cut" id="l-hinweis" style="padding:6px 4px 0">${V.hinweis || d.hinweis}</div></section>
    </div>
    <div class="card panel" style="padding:14px 14px"><h2 style="padding:0 6px 4px">Ihre Auswahl</h2><div class="col grow" id="l-auswahl">${auswahlHtml(d.auswahl)}</div></div>
  </div>`;

function zeigeAuswahl(a, neu) {
  const alt = V.data.auswahl.pos.length, vorher = new Set(V.data.auswahl.pos.map(p => p.id)), altTot = V.data.auswahl.brutto;
  V.data.auswahl = a;
  if (neu && a.pos.length > alt) V.sel = a.pos[a.pos.length - 1].id;
  if (!a.pos.some(p => p.id === V.sel)) V.sel = 0;
  const sc = $('#l-pos') ? $('#l-pos').scrollTop : 0;
  $('#l-auswahl').innerHTML = auswahlHtml(a);
  $('#l-pos').scrollTop = neu && a.pos.length > alt ? 1e6 : sc;
  landen(vorher, altTot);
}
/** Neu hinzugekommene Positionen gleiten in die Auswahl, die Gesamtsumme zählt auf den neuen Wert. */
function landen(vorher, altTot) {
  for (const p of $$('#l-pos .pos')) if (!vorher.has(+p.dataset.pid)) p.classList.add('lande');
  const t = $('#l-tot'); if (t && altTot && altTot !== t.textContent) { const neu = t.textContent; t.textContent = altTot; zaehle(t, neu); }
}
function setAuswahl(r, neu) {
  zeigeAuswahl(r.auswahl, neu);
  setHead(r.head);
  if (r.hinweis) { V.hinweis = r.hinweis; $('#l-hinweis').textContent = r.hinweis; }
}
/** Antwort von vorgang.speisen / vorgang.begruessung übernehmen; neu zeichnen (Bildlauf bleibt) oder nur Auswahl und Kopf auffrischen. */
function setLeistungen(r, zeichnen = true) {
  V.head = r.head;
  if (zeichnen) { const top = $('#l-scroll').scrollTop, vorher = new Set(V.data.auswahl.pos.map(p => p.id)), altTot = V.data.auswahl.brutto; V.data = r.data; V.sel = 0; render(); $('#l-scroll').scrollTop = top; landen(vorher, altTot); }
  else { V.data.begruessung = r.data.begruessung; V.data.speisen = r.data.speisen; zeigeAuswahl(r.data.auswahl, false); $('#v-hero').innerHTML = heroHtml(); }
  if (r.hinweis) toast(r.hinweis);
}
const lArgs = x => ({ vid: V.vid, tag: V.tag, suche: V.suche, ...x });
const numVal = sel => { const e = $(sel); return e ? +e.dataset.v || 0 : 0; };
const sendeBegr = (x, z) => call('vorgang.begruessung', lArgs(x)).then(r => setLeistungen(r, z));
const sendeSpeisen = (x, z) => call('vorgang.speisen', lArgs(x)).then(r => setLeistungen(r, z));
/** Freitext (eigene Absprache, kleines Menü, Anmerkung) sichern – beim Tippen verzögert, beim Verlassen des Schritts sofort. */
async function sichereTexte(zeichnen = false) {
  if (!V.dirty || V.view !== 'leistungen') return;
  V.dirty = false;
  const b = $('#b-text'), t = $('#s-text');
  const ba = b && { art: 'EIGEN', text: b.value, preis: numVal('[data-f="b.preis"]') };
  const sa = t && { modus: V.data.speisen.modus, text: t.value, preis: numVal('[data-f="s.preis"]') };
  if (ba) await sendeBegr(ba, false);
  if (sa) await sendeSpeisen(sa, false);
  if (zeichnen) { const top = $('#l-scroll').scrollTop; render(); $('#l-scroll').scrollTop = top; }
}
document.addEventListener('input', ev => { if (ev.target.id === 'b-text' || ev.target.id === 's-text') V.dirty = true; });
onInput('l-text', el => document.body.contains(el) ? sichereTexte() : null, 700);
document.addEventListener('fchange', ev => {
  if (S.seite !== 'vorgang' || V.view !== 'leistungen') return;
  if (ev.detail.id === 'b.preis' || ev.detail.id === 's.preis') { V.dirty = true; guard(() => sichereTexte(true)); }
});
on('b-art', async el => { await sichereTexte(); await measure('speisen:begrüßung', () => sendeBegr({ art: el.dataset.art, leistungId: +el.dataset.id || 0, text: el.dataset.art === 'EIGEN' ? (V.data.begruessung.text || '') : '' })); });
on('s-modus', async el => {
  await sichereTexte();
  const m = el.dataset.modus, s = V.data.speisen;
  if (m === s.modus) return;
  await measure('speisen:art', () => sendeSpeisen({ modus: m, text: m === 'Kleines Menü' ? s.menueText : m === 'À-la-carte' ? s.hinweisText : '' }));
});
on('s-wahl', el => measure('speisen:auswahl', () => sendeSpeisen({ modus: V.data.speisen.modus, leistungId: +el.dataset.id })));
const neuLaden = () => laden('leistungen', { save: false, scroll: true });
on('s-edit', async el => { if (await artikelDialog(+el.dataset.id, '', '')) await neuLaden(); });
on('s-neu', async el => { if (await artikelDialog(0, el.dataset.kat, '', el.dataset.stufe || '')) await neuLaden(); });
on('b-neu', async () => { if (await artikelDialog(0, 'G:Begrüßungsgetränk', '')) await neuLaden(); });

async function tiles() {
  const k = await call('vorgang.tiles', { vid: V.vid, tag: V.tag, suche: V.suche });
  V.data.katalog = k;
  $('#l-tiles').innerHTML = tilesHtml(k);
  for (const b of $$('#l-kat .kat')) b.classList.toggle('on', b.dataset.tag === k.tag && !V.suche);
}
on('l-kat', el => measure('leistungen:kategorie', async () => { V.tag = el.dataset.tag; V.suche = ''; $('#l-suche').value = ''; await tiles(); }));
onInput('l-suche', async el => { V.suche = el.value.trim(); await tiles(); }, 250);
on('l-add', el => measure('leistungen:hinzufügen', async () => setAuswahl(await call('vorgang.posAdd', { vid: V.vid, id: +el.dataset.id }), true)));
on('l-sel', el => { V.sel = V.sel === +el.dataset.id ? 0 : +el.dataset.id; const sc = $('#l-pos').scrollTop; $('#l-auswahl').innerHTML = auswahlHtml(V.data.auswahl); $('#l-pos').scrollTop = sc; });
on('l-menge', async el => setAuswahl(await call('vorgang.posMenge', { vid: V.vid, posId: V.sel, delta: +el.dataset.d })));
on('l-del', async () => { await call('vorgang.posRemove', { vid: V.vid, posId: V.sel }); V.sel = 0; await neuLaden(); });   // Karten oben zeigen danach wieder »nicht gewählt«
on('l-noshow', async () => setAuswahl(await call('vorgang.noshow', { vid: V.vid })));
on('l-edit', async el => { if (await artikelDialog(+el.dataset.id, '', '')) await tiles(); });
on('l-neu', async () => { const n = V.data.katalog.neu; if (await artikelDialog(0, n.kat, n.gang)) await tiles(); });
on('l-preis', async () => {
  const posId = V.sel;
  const p = await call('vorgang.posPreisInfo', { vid: V.vid, posId });
  const r = await modal({
    title: 'Preis anpassen', width: 500,
    body: html`<h2>${p.name}</h2><div class="hint" style="margin:4px 0">${p.uvpText}</div>${p.intern ? html`<div class="hint">${p.intern}</div>` : ''}
      <div class="fgrid" style="margin-top:12px">${field({ id: 'preis', typ: 'num', label: p.label, wert: p.wert, span: 12, titel: p.label, einheit: '€' })}</div>`,
    foot: html`<button class="btn ghost left" id="pp-uvp">Empfehlung übernehmen</button><button class="btn ghost" data-close="">Abbrechen</button><button class="btn primary" id="pp-ok" style="min-width:140px">Übernehmen</button>`,
    setup(el, close) {
      $('#pp-uvp', el).addEventListener('click', () => setNum($('[data-f="preis"]', el), p.uvp));
      $('#pp-ok', el).addEventListener('click', () => close('w:' + collect(el).preis));
    },
  });
  if (r && r.startsWith('w:')) setAuswahl(await call('vorgang.posPreis', { vid: V.vid, posId, wert: +r.slice(2) }));
});

// ================================================================ Kalkulation (intern)
const kalkView = d => html`<div class="split split-k">
    <div class="col" style="gap:12px"><div class="card panel grow" style="flex:3"><h2>Interne Kalkulation</h2><div class="scroll grow box mono">${d.report}</div></div>
      <div class="card panel grow" style="flex:2"><h2>Richtlinien und Beratungsregeln</h2><div class="scroll grow box">${d.policy}</div></div></div>
    <div class="card panel"><h2>Abrechnungsmodelle – unverbindliche Preisempfehlungen</h2>
      <div class="scroll grow list" id="k-liste">${d.modelle.map(m => html`<button class="li${m.i === V.modell ? ' on' : ''}" data-a="k-sel" data-i="${m.i}" style="${m.machbar ? '' : 'opacity:.6'}"><b style="width:22px;flex:none">${m.modell}</b><b class="grow cut">${m.titel}</b><span class="cut" style="flex:0 1 auto">${m.werte}</span><span class="hint" style="width:78px;flex:none;text-align:right">${m.db}</span></button>`)}</div>
      <div class="box scroll" id="k-grund" style="height:78px;flex:none;margin-top:8px">${V.modell >= 0 && d.modelle[V.modell] ? d.modelle[V.modell].begruendung : 'Modell antippen, um die wirtschaftliche Begründung anzuzeigen.'}</div>
      <div class="row" style="margin:8px 0;flex:none"><button class="btn primary" data-a="k-apply">Empfehlung übernehmen</button>${d.rabattGenehmigen ? html`<button class="btn" data-a="k-rabatt">Rabatt genehmigen (GF)</button>` : ''}</div>
      <div class="box scroll" style="height:78px;flex:none">${d.empfehlungen}</div></div>
  </div>`;
on('k-sel', el => { V.modell = +el.dataset.i; for (const b of $$('#k-liste .li')) b.classList.toggle('on', b === el); $('#k-grund').textContent = V.data.modelle[V.modell].begruendung; });
on('k-apply', async () => {
  const f = await call('kalk.apply', { vid: V.vid, i: V.modell });
  if (!await ask(f.frage)) return;
  const r = await call('kalk.apply', { vid: V.vid, i: V.modell, bestaetigt: true });
  V.data = r.data; V.head = r.head; render();
});
on('k-rabatt', async () => { const r = await call('kalk.rabatt', { vid: V.vid }); V.data = r.data; V.head = r.head; render(); toast('Rabatt genehmigt.'); });

// ================================================================ Vertrag
const vertragView = d => html`<div class="col" style="height:100%">
    <div class="vbar"><button class="pick" data-a="c-version"><span>${(d.versionen.find(v => v.cid === d.cid) || d.versionen[0]).text}</span>${icon('down')}</button>
      <button class="btn primary" data-a="c-save">${d.intern ? 'Speichern und prüfen' : 'Version speichern'}</button>
      ${d.intern ? html`<button class="btn" data-a="c-approve">Freigeben</button><button class="btn" data-a="c-adv">Gegenprüfung</button>` : ''}
      <button class="btn" data-a="c-pdf">PDF</button><button class="btn" data-a="c-compare">Vergleichen</button></div>
    ${d.impact ? html`<div class="impact">${d.impact}</div>` : ''}
    <div class="split grow ${d.intern ? 'split-v' : ''}">
      <div class="paper scroll" id="c-paper">${raw(d.html)}</div>
      ${d.intern ? html`<aside class="card panel"><div class="row" style="margin-bottom:8px;flex:none"><h2 class="grow">Prüfergebnis</h2>${d.gesamt ? html`<span class="chip st-${d.gesamt}">${d.gesamtText}</span>` : ''}</div>
        <div class="scroll grow" id="c-find">${d.findings.length ? d.findings.map((f, i) => html`<button class="find" data-a="c-find" data-i="${i}"><span class="chip st-${f.stufe}">${f.stufeText}</span><span class="grow">${f.titel}</span></button>`) : ''}</div>
        <div class="vdetail">${d.detail}</div>
        ${d.cid > 0 && d.findings.length ? html`<div class="row" style="margin-top:8px;flex:none"><button class="btn grow" data-a="c-report" data-inst="VALIDIERUNG">Alle Feststellungen</button><button class="btn grow" data-a="c-report" data-inst="GEGENPRUEFUNG">Gegenprüfung</button></div>` : ''}</aside>` : ''}
    </div></div>`;
function setVertrag(r) { if (r.head) V.head = r.head; V.data = r.data; V.cid = r.data.cid; render(); }
on('c-version', async () => {
  const v = await pickOption({ titel: 'Version wählen', opt: V.data.versionen.map(x => ({ v: String(x.cid), t: x.text })), wert: String(V.cid) });
  if (v == null) return;
  await measure('vertrag:version', async () => setVertrag({ data: await call('vertrag.view', { vid: V.vid, cid: +v }) }));
});
on('c-save', async () => {
  const r = await measure('vertrag:speichern+prüfen', async () => { const x = await call('vertrag.save', { vid: V.vid }); setVertrag(x); return x; });
  for (const m of r.meldungen) await info(m);
});
on('c-approve', async () => {
  let r = await call('vertrag.approve', { vid: V.vid, cid: V.cid });
  if (r.eingabe) {
    const hinweis = await input(r.eingabe.titel, r.eingabe.frage);
    if (!hinweis) return;
    r = await call('vertrag.approve', { vid: V.vid, cid: V.cid, hinweis });
  }
  setVertrag(r);
  await info(r.meldung);
});
on('c-adv', async () => { const r = await call('vertrag.adversarial', { vid: V.vid, cid: V.cid }); setVertrag(r); await textDialog(r.titel, r.text); });
on('c-pdf', async () => { await call('vertrag.pdf', { vid: V.vid, cid: V.cid }); toast('PDF wird geöffnet.'); });
on('c-compare', async () => { const r = await call('vertrag.compare', { vid: V.vid, cid: V.cid }); await textDialog(r.titel, r.text || 'Keine Unterschiede.'); });
on('c-find', el => { const f = V.data.findings[+el.dataset.i]; return textDialog(f.titel, f.detail); });
on('c-report', async el => textDialog(el.dataset.inst === 'GEGENPRUEFUNG' ? 'Gegenprüfung' : 'Alle Feststellungen', (await call('vertrag.report', { vid: V.vid, cid: V.cid, instanz: el.dataset.inst })).text));

// ================================================================ Unterschrift / Abschluss
const ustep = (nr, ok, titel, body) => html`<div class="card ustep${ok ? ' ok' : ''}"><div class="nr">${ok ? icon('check') : nr}</div><div class="ubody"><h2>${titel}</h2>${body}</div></div>`;
const abschlussView = d => html`<div class="split split-u">
    <div class="scroll" style="padding:2px 6px 2px 2px">
      ${ustep(1, false, 'Vertrag gemeinsam lesen', html`<button class="btn" data-a="u-pdf">${icon('doc')} Vertragsvorschau (PDF) öffnen</button>`)}
      ${ustep(2, d.bestaetigt, 'Inhalt bestätigen', html`<button class="check${d.bestaetigt ? ' on' : ''}" data-a="u-best"><span class="box">${icon('check')}</span><span>Der Auftraggeber hat den Vertrag vollständig gelesen und bestätigt den Inhalt ausdrücklich.</span></button>`)}
      ${ustep(3, d.sigKunde && d.sigFirma, 'Unterschreiben', html`<div class="row wrap"><button class="btn ${d.sigKunde ? '' : 'primary'}" data-a="u-sign" data-rolle="KUNDE">${icon(d.sigKunde ? 'check' : 'pen')}Unterschrift Auftraggeber</button><button class="btn ${d.sigFirma ? '' : 'primary'}" data-a="u-sign" data-rolle="FIRMA">${icon(d.sigFirma ? 'check' : 'pen')}Unterschrift Unternehmen</button></div>`)}
      ${ustep(4, d.abgeschlossen, 'Abschließen', d.abgeschlossen ? html`<span class="chip pri" style="font-size:14px;padding:6px 12px">Vertrag abgeschlossen</span>` : html`<button class="btn gold" data-a="u-final">Vertrag abschließen – finale PDF mit Prüfwert</button>`)}
      ${ustep(5, false, 'Drucken und versenden', html`<div class="row wrap"><button class="btn ${d.abgeschlossen ? 'primary' : ''}" data-a="u-druck">${icon('print')} Drucken</button><button class="btn" data-a="u-mail" data-vorlage="VERTRAG">E-Mail senden</button>
        <button class="btn" data-a="u-mail" data-vorlage="ANZAHLUNG_ANFORDERUNG">Anzahlung anfordern</button><button class="btn" data-a="u-mail" data-vorlage="ERINNERUNG_UNTERSCHRIFT">Erinnerung</button></div>`)}
    </div>
    <aside class="card panel"><h2>Stand</h2>
      <div class="scroll grow"><div style="font-weight:600;margin-bottom:8px">${d.kopf}</div><dl class="kv">${d.stand.map(z => html`<dt>${z.k}</dt><dd>${z.v}</dd>`)}</dl>
        ${d.pruefwerte ? html`<div class="box mono" style="margin-top:10px;font-size:12px">${d.pruefwerte}</div>` : ''}</div>
      <div class="row wrap" style="margin-top:10px;flex:none"><button class="btn" data-a="u-signed">Unterzeichnete PDF öffnen</button><button class="btn" data-a="u-integ">Integrität prüfen</button></div>
      <div class="hint" style="margin-top:10px;font-size:12.5px;flex:none">${d.hinweis}</div></aside>
  </div>`;
function setAbschluss(d, head) { V.data = d; if (head) V.head = head; render(); }
on('u-pdf', async () => { await call('abschluss.pdf', { vid: V.vid }); toast('PDF wird geöffnet.', 'info'); });
on('u-best', async () => setAbschluss(await call('abschluss.bestaetigen', { vid: V.vid, wert: !V.data.bestaetigt })));
on('u-signed', async () => { await call('abschluss.openSigned', { vid: V.vid }); toast('PDF wird geöffnet.', 'info'); });
on('u-integ', async () => info((await call('abschluss.integritaet', { vid: V.vid })).meldung));
async function drucken() {
  const r = await call('abschluss.drucken', { vid: V.vid });
  toast(r.entwurf ? 'Entwurf wird zum Drucken geöffnet.' : 'Vertrag wird zum Drucken geöffnet.', 'info');
}
on('u-druck', drucken);
on('u-final', async () => {
  if (!await ask('Vertrag jetzt abschließen? Die unterzeichnete Version wird als PDF gespeichert und gesperrt; spätere Änderungen sind nur über einen Nachtrag möglich.')) return;
  const r = await call('abschluss.final', { vid: V.vid });
  setAbschluss(r.data, r.head);
  await feier(r.pfad);
});
/** Der Moment des Abschlusses: Siegel, einmal Konfetti (ca. 1,4 s, nur transform/opacity) und die nächsten Schritte. */
async function feier(pfad) {
  const farben = ['#0E7C6B', '#C9A227', '#16233F', '#E3F4F0', '#F3D77A'];
  const konfetti = ruhig() ? '' : html`<div class="konfetti" aria-hidden="true">${[...Array(28).keys()].map(n => html`<i style="left:${4 + (n * 37) % 92}%;background:${farben[n % 5]};--dx:${(n % 7 - 3) * 22}px;--dr:${(n % 5 - 2) * 160}deg;animation-delay:${(n % 9) * 45}ms"></i>`)}</div>`;
  for (;;) {
    const w = await modal({
      title: '', width: 740, cls: 'feier',
      body: html`${konfetti}<div class="siegel">${icon('check')}</div><h2>Vertrag abgeschlossen</h2>
        <div class="hint" style="font-size:15.5px;margin:6px 0 4px">Unterzeichnet, als PDF mit Prüfwert gespeichert und gesperrt.</div>
        <div class="msg pfad">${pfad}</div>
        <div class="feier-akt"><button class="btn primary big" data-close="druck">${icon('print')} Drucken</button><button class="btn big" data-close="mail">${icon('mail')} Per E-Mail senden</button><button class="btn big" data-close="pdf">${icon('doc')} PDF öffnen</button></div>`,
      foot: html`<button class="btn ghost" data-close="">Fertig</button>`,
    });
    if (w === 'druck') await drucken();
    else if (w === 'mail') await mailDialog('VERTRAG_UNTERZEICHNET');
    else if (w === 'pdf') { await call('abschluss.openSigned', { vid: V.vid }); toast('PDF wird geöffnet.', 'info'); }
    else return;
    if (w === 'mail') return;
  }
}
on('u-mail', el => mailDialog(el.dataset.vorlage));
on('u-sign', async el => {
  const rolle = el.dataset.rolle;
  const i = await call('abschluss.signInfo', { vid: V.vid, rolle });
  const d = await signDialog(i);
  if (d) setAbschluss(d);
});

export async function mailDialog(vorlage, vid = V.vid) {
  let m = await call('mail.prepare', { vid: vid, vorlage });
  if (!m.eingerichtet) {
    // Noch kein Versandweg: statt eines Fehlers direkt in die Einrichtung führen (nicht vor dem Gast im Kundenmodus).
    if (S.session.kundenmodus) { await info('Die E-Mail ist noch nicht eingerichtet. Bitte nach dem Gespräch unter Einstellungen › »E-Mail einrichten« nachholen – der Vertrag kann jetzt gedruckt werden.'); return false; }
    if (!await ask('Die E-Mail ist noch nicht eingerichtet.\n\nJetzt einrichten? Das dauert nur einen Moment: Anbieter antippen, Adresse und Passwort eintragen.')) return false;
    if (!await mailEinrichten()) return false;
    m = await call('mail.prepare', { vid: vid, vorlage });
  }
  const r = await modal({
    title: 'E-Mail an den Kunden', width: 840,
    body: html`<div class="fgrid">
      <div class="field s6"><label>An</label><input class="inp" id="m-an" value="${m.an}" autocomplete="off" spellcheck="false"></div>
      <div class="field s6"><label>Blindkopie an das Unternehmen</label><input class="inp" id="m-cc" value="${m.cc}" autocomplete="off" spellcheck="false"></div>
      <div class="field s12"><label>Betreff</label><input class="inp" id="m-betreff" value="${m.betreff}" autocomplete="off"></div>
      <div class="field s12"><label>Nachricht</label><textarea class="inp" id="m-text" style="min-height:220px">${m.text}</textarea></div>
      <div class="hint s12">${m.fuss}</div></div>`,
    foot: html`<button class="btn ghost" data-close="">Abbrechen</button><button class="btn" id="m-q">In Warteschlange legen</button><button class="btn primary" id="m-s" style="min-width:170px">Jetzt senden</button>`,
    setup(el, close) {
      const send = sofort => guard(async () => {
        const x = await call('mail.send', { vid: vid, vorlage: m.vorlage, an: $('#m-an', el).value, cc: $('#m-cc', el).value, betreff: $('#m-betreff', el).value, text: $('#m-text', el).value, sofort });
        close('ok');
        await info(x.meldung);
        if (S.seite === 'vorgang' && vid === V.vid && V.view === 'unterschrift') setAbschluss(x.data);
      });
      $('#m-q', el).addEventListener('click', () => send(false));
      $('#m-s', el).addEventListener('click', () => send(true));
    },
  });
  return r === 'ok';
}

/** Unterschrift mit Finger oder Stift (druckempfindlich). Rückgabe: neuer Stand oder null. */
function signDialog(i) {
  let res = null;
  return modal({
    title: i.titel, width: 920,
    body: html`<div class="hint" style="font-size:14.5px">${i.text}</div>
      <div class="field" style="margin:10px 0"><label>Name des Unterzeichnenden</label><input class="inp" id="sg-name" value="${i.name}" autocomplete="off" spellcheck="false"></div>
      <div class="sigwrap"><canvas id="sg-canvas"></canvas><div class="linie"></div><div class="x">✕</div><div class="sig-hinweis" id="sg-hinweis">Hier unterschreiben</div></div>`,
    foot: html`<button class="btn left" id="sg-clear">Löschen und wiederholen</button><button class="btn ghost" data-close="">Abbrechen</button><button class="btn primary" id="sg-ok" style="min-width:240px">Unterschrift übernehmen</button>`,
    setup(el, close) {
      const cv = $('#sg-canvas', el);
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      const box = cv.getBoundingClientRect();
      cv.width = Math.round(box.width * dpr); cv.height = Math.round(box.height * dpr);
      const cx = cv.getContext('2d', { desynchronized: true });
      const stil = c => { c.lineCap = 'round'; c.lineJoin = 'round'; c.strokeStyle = 'rgb(20,20,90)'; };
      cx.scale(dpr, dpr); stil(cx);
      const striche = [];
      let akt = null;
      const breite = p => 1.6 + p * 2.8;
      const punkt = e => { const r = cv.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top, p: e.pointerType === 'pen' && e.pressure > 0 ? e.pressure : 0.5 }; };
      const mitte = (a, b) => ({ x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 });
      // Weiche Striche: Kurvenstück vom Mittelpunkt des vorigen zum Mittelpunkt des neuen Abschnitts, der Punkt dazwischen lenkt.
      const kurve = (c, s, n) => {
        const b = s[n], a = s[n - 1], von = n > 1 ? mitte(s[n - 2], a) : a, bis = n === s.length - 1 && s.fertig ? b : mitte(a, b);
        c.lineWidth = breite((a.p + b.p) / 2); c.beginPath(); c.moveTo(von.x, von.y); c.quadraticCurveTo(a.x, a.y, bis.x, bis.y); c.stroke();
      };
      cv.addEventListener('pointerdown', e => { e.preventDefault(); try { cv.setPointerCapture(e.pointerId); } catch { /* synthetische Zeiger */ } akt = [punkt(e)]; striche.push(akt); $('#sg-hinweis', el).hidden = true; });
      cv.addEventListener('pointermove', e => {
        if (!akt) return;
        const evs = e.getCoalescedEvents ? e.getCoalescedEvents() : [];
        for (const x of evs.length ? evs : [e]) { const p = punkt(x), l = akt[akt.length - 1]; if (Math.abs(p.x - l.x) + Math.abs(p.y - l.y) < 1.2) continue; akt.push(p); kurve(cx, akt, akt.length - 1); }
      });
      const ende = () => { if (akt && akt.length > 1) { const l = akt[akt.length - 1], m = mitte(akt[akt.length - 2], l); cx.lineWidth = breite(l.p); cx.beginPath(); cx.moveTo(m.x, m.y); cx.lineTo(l.x, l.y); cx.stroke(); akt.fertig = true; }
        if (akt && akt.length === 1) { const p = akt[0]; cx.beginPath(); cx.arc(p.x, p.y, breite(p.p) / 2, 0, 7); cx.fillStyle = 'rgb(20,20,90)'; cx.fill(); } akt = null; };
      cv.addEventListener('pointerup', ende); cv.addEventListener('pointercancel', ende);
      $('#sg-clear', el).addEventListener('click', () => { striche.length = 0; cx.clearRect(0, 0, box.width, box.height); $('#sg-hinweis', el).hidden = false; });
      $('#sg-ok', el).addEventListener('click', () => guard(async () => {
        const pts = striche.flat();
        if (!pts.length) { await warn('Die Unterschrift ist leer.'); return; }
        // freigestellt (transparenter Hintergrund), doppelte Auflösung
        const pad = 8, sc = 2;
        const x0 = Math.min(...pts.map(p => p.x)), y0 = Math.min(...pts.map(p => p.y)), x1 = Math.max(...pts.map(p => p.x)), y1 = Math.max(...pts.map(p => p.y));
        const o = document.createElement('canvas');
        o.width = Math.ceil((x1 - x0 + 2 * pad) * sc); o.height = Math.ceil((y1 - y0 + 2 * pad) * sc);
        const oc = o.getContext('2d');
        oc.scale(sc, sc); oc.translate(pad - x0, pad - y0); stil(oc);
        for (const s of striche) {
          if (s.length === 1) { oc.beginPath(); oc.arc(s[0].x, s[0].y, breite(s[0].p) / 2, 0, 7); oc.fillStyle = 'rgb(20,20,90)'; oc.fill(); }
          s.fertig = true;
          for (let n = 1; n < s.length; n++) kurve(oc, s, n);
        }
        const tinte = JSON.stringify(striche.map(s => s.map(p => [Math.round(p.x * 10) / 10, Math.round(p.y * 10) / 10, Math.round(p.p * 100) / 100])));
        res = await call('abschluss.sign', { vid: V.vid, rolle: i.rolle, name: $('#sg-name', el).value, png: o.toDataURL('image/png'), tinte });
        close('ok');
      }));
    },
  }).then(v => v === 'ok' ? res : null);
}

// ================================================================ Akte (intern)
const akteView = d => html`<div class="split split-a">
    <div class="card panel"><h2>Verlauf</h2>
      <div class="scroll grow list" id="ak-liste">${d.journal.length ? d.journal.map(j => html`<button class="li" data-a="ak-j" data-id="${j.id}"><span style="width:150px;flex:none" class="hint">${j.zeit}</span><b style="width:128px;flex:none" class="cut">${j.typ}</b><span class="grow cut">${j.relevant ? '● ' : ''}${j.betreff}</span></button>`) : html`<div class="leer">Noch keine Einträge.</div>`}</div>
      <div class="box scroll" id="ak-detail" style="height:96px;flex:none;margin:8px 0">Eintrag antippen, um den Inhalt zu sehen.</div>
      <div class="row wrap" style="flex:none;gap:8px">${d.typen.map(t => html`<button class="btn" data-a="ak-note" data-typ="${t}" style="padding:0 12px">+ ${t}</button>`)}</div></div>
    <div class="col" style="gap:12px">
      <div class="card panel grow" style="flex:3"><div class="row" style="flex:none;margin-bottom:8px"><h2 class="grow">Dokumente</h2><button class="btn" data-a="ak-export" style="min-height:44px">Akte exportieren</button></div>
        ${d.dokumente.length > 6 ? html`<input class="inp" data-i="ak-suche" placeholder="Dokument suchen …" autocomplete="off" spellcheck="false" style="margin-bottom:6px;flex:none">` : ''}
        <div class="scroll grow list" id="ak-docs">${d.dokumente.length ? d.dokumente.map((x, n) => html`<div class="li zeile-dok"><button class="grow cut dokname" data-a="ak-doc" data-n="${n}">${x.name}</button>${/\.pdf$/i.test(x.name) ? html`<button class="btn sq" data-a="ak-druck" data-n="${n}" aria-label="Drucken">${icon('print')}</button>` : ''}<button class="btn sq" data-a="ak-doc" data-n="${n}" aria-label="Öffnen">${icon('right')}</button></div>`) : leer('liste', 'Noch keine Dokumente. Sie entstehen beim Abschluss des Vertrags oder mit »Akte exportieren«.')}</div></div>
      <div class="card panel grow" style="flex:2"><div class="row" style="flex:none;margin-bottom:8px"><h2 class="grow">Zahlungen</h2><button class="btn danger" data-a="ak-storno" style="min-height:44px">Stornierung erfassen</button></div>
        <div class="scroll grow list">${d.zahlungen.length ? d.zahlungen.map(z => html`<div class="li"><span class="grow">${z.text}</span>${z.offen ? html`<button class="btn" data-a="ak-zahl" data-id="${z.id}" style="min-height:44px;padding:0 12px">Erhalten buchen</button>` : ''}</div>`) : html`<div class="leer">Keine Zahlungen erfasst.</div>`}</div></div>
    </div></div>`;
on('ak-j', el => { const j = V.data.journal.find(x => x.id === +el.dataset.id); for (const b of $$('#ak-liste .li')) b.classList.toggle('on', b === el); $('#ak-detail').textContent = j.detail; });
onInput('ak-suche', el => { const t = el.value.trim().toLowerCase(); for (const b of $$('#ak-docs .li')) b.hidden = !!t && !b.textContent.toLowerCase().includes(t); }, 150);
on('ak-druck', async el => { await call('akte.drucken', { vid: V.vid, pfad: V.data.dokumente[+el.dataset.n].pfad }); toast('Dokument wird zum Drucken geöffnet.', 'info'); });
on('ak-doc', async el => { await call('akte.open', { vid: V.vid, pfad: V.data.dokumente[+el.dataset.n].pfad }); toast('Dokument wird geöffnet.'); });
on('ak-export', async () => { V.data = await call('akte.export', { vid: V.vid }); render(); toast('Akte exportiert.'); });
on('ak-zahl', async el => { const r = await call('akte.zahlung', { vid: V.vid, id: +el.dataset.id }); V.data = r.data; V.head = r.head; render(); });
on('ak-storno', async () => {
  if (!await ask('Stornierung für diesen Vorgang erfassen? Als Zugangsdatum wird das heutige Datum dokumentiert.')) return;
  const grund = await input('Stornierung', 'Grund / Erklärung des Auftraggebers (optional):');
  const r = await call('akte.storno', { vid: V.vid, grund });
  V.data = r.data; V.head = r.head; render();
  await info(r.meldung);
});
on('ak-note', async el => {
  const typ = el.dataset.typ;
  const r = await modal({
    title: typ + ' dokumentieren', width: 700,
    body: html`<div class="fgrid"><div class="field s12"><label>Betreff</label><input class="inp" id="nt-b" autocomplete="off" autofocus></div>
      <div class="field s12"><label>${typ === 'Aushandlung' ? 'Verhandlungsverlauf (Wunsch des Kunden, besprochene Alternativen, Ergebnis)' : 'Inhalt'}</label><textarea class="inp" id="nt-i" style="min-height:180px"></textarea></div>
      ${field({ id: 'rel', typ: 'check', label: 'Vertragsrelevante Absprache', wert: ['Telefonat', 'Aushandlung', 'Gesprächsnotiz'].includes(typ), span: 12 })}</div>`,
    foot: html`<button class="btn ghost" data-close="">Abbrechen</button><button class="btn primary" id="nt-ok" style="min-width:170px">Speichern</button>`,
    setup(el2, close) {
      $('#nt-ok', el2).addEventListener('click', () => guard(async () => {
        V.data = await call('akte.note', { vid: V.vid, typ, betreff: $('#nt-b', el2).value, inhalt: $('#nt-i', el2).value, relevant: collect(el2).rel });
        close('ok');
      }));
    },
  });
  if (r === 'ok') render();
});

const VIEWS = { kunde: formView, veranstaltung: formView, gaeste: formView, konditionen: formView, leistungen: leistungenView, kalkulation: kalkView, vertrag: vertragView, unterschrift: abschlussView, akte: akteView };
