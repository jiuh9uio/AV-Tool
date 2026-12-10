// Bereiche »Verträge« und »E-Mails«: alles je Vorgang gruppiert, neueste zuerst, mit Suche und Filter.
import { call } from './bridge.js';
import { $, $$, html, raw, icon, on, onInput, info, ask, toast, leer } from './ui.js';
import { go, route, mainEl, setNav, neuHier } from './core.js';
import { mailDialog } from './vorgang.js';

const neuBtn = raw('<button class="btn primary" data-a="neu">Neue Absprache anlegen</button>');
const kopf = g => html`<div class="gkopf"><span class="grow cut"><b>${g.kopf || g.vid}</b>${g.kunde ? html` · ${g.kunde}` : ''}${g.titel ? html`<span class="hint"> · ${g.titel}</span>` : ''}</span>
    ${g.vid ? html`<button class="btn" data-a="x-vorgang" data-vid="${g.vid}" data-view="${g.view || ''}">Zum Vorgang ${icon('right')}</button>` : ''}</div>`;
on('x-vorgang', el => go('vorgang', { vid: el.dataset.vid, view: el.dataset.view || undefined }));

// ================================================================ Verträge
const VT = { d: null, filter: 'alle', suche: '' };
route('vertraege', async () => {
  VT.d = await call('vertraege.list');
  setNav('vertraege');
  mainEl().innerHTML = html`<div class="page${neuHier('vertraege')}">
    <div class="page-head"><div><h1>Verträge</h1><div class="hint">Alle Verträge und Nachträge, nach Vorgang geordnet – die neuesten zuerst.</div></div></div>
    <div class="kats" style="flex:none;margin:0">${[['alle', 'Alle'], ['unterzeichnet', 'Unterzeichnet'], ['offen', 'Offen']].map(([v, t]) => html`<button class="kat${VT.filter === v ? ' on' : ''}" data-a="vt-filter" data-f="${v}">${t}</button>`)}
      <input class="inp" data-i="vt-suche" placeholder="Suche nach Nummer, Kunde oder Status …" value="${VT.suche}" autocomplete="off" spellcheck="false"></div>
    <div class="scroll grow" id="vt-liste" style="padding:2px 6px 2px 2px"></div></div>`;
  vtZeigen();
});
function vtZeigen() {
  const s = VT.suche.trim().toLowerCase();
  const gr = VT.d.gruppen.filter(g => (VT.filter === 'alle' || g[VT.filter]) && (!s || g.such.includes(s)));
  for (const b of $$('[data-a="vt-filter"]')) b.classList.toggle('on', b.dataset.f === VT.filter);
  $('#vt-liste').innerHTML = gr.length ? html`${gr.slice(0, 150).map(g => html`<section class="card gruppe">${kopf({ ...g, view: 'vertrag' })}
      ${g.items.filter(i => VT.filter === 'alle' || (VT.filter === 'unterzeichnet') === i.unterzeichnet).map(i => html`<div class="gzeile">
        <span class="chip f-${i.farbe}">${i.status}</span>
        <span class="grow" style="min-width:0"><span class="t1 cut">${i.titel}</span><span class="t2 cut">${i.datum} · ${i.von}</span></span>
        <button class="btn" data-a="vt-pdf" data-vid="${g.vid}" data-cid="${i.cid}">${icon('doc')} PDF</button>
        <button class="btn" data-a="vt-druck" data-vid="${g.vid}" data-cid="${i.cid}">${icon('print')} Drucken</button>
        ${i.mail ? html`<button class="btn" data-a="vt-mail" data-vid="${g.vid}">${icon('mail')} E-Mail</button>` : html`<span style="width:116px;flex:none"></span>`}</div>`)}</section>`)}`
    : VT.d.gruppen.length ? leer('liste', 'Kein Vertrag passt zu Suche oder Filter.') : leer('liste', VT.d.leer, neuBtn);
}
on('vt-filter', el => { VT.filter = el.dataset.f; vtZeigen(); });
onInput('vt-suche', el => { VT.suche = el.value; vtZeigen(); });
on('vt-pdf', async el => { await call('vertrag.pdf', { vid: el.dataset.vid, cid: +el.dataset.cid }); toast('PDF wird geöffnet.', 'info'); });
on('vt-druck', async el => { await call('abschluss.drucken', { vid: el.dataset.vid, cid: +el.dataset.cid }); toast('Vertrag wird zum Drucken geöffnet.', 'info'); });
on('vt-mail', async el => { if (await mailDialog('VERTRAG', el.dataset.vid)) await go('vertraege'); });

// ================================================================ E-Mails
const EM = { d: null, filter: 'alle', suche: '' };
route('emails', async () => {
  EM.d = await call('emails.list');
  setNav('emails');
  emSeite();
});
function emSeite() {
  const d = EM.d;
  mainEl().innerHTML = html`<div class="page${neuHier('emails')}">
    <div class="page-head"><div><h1>E-Mails</h1><div class="hint">Gesendete, wartende und fehlgeschlagene E-Mails, nach Vorgang geordnet. »Gesendet« heißt: an den Mailserver bzw. Outlook übergeben.</div></div>
      <div class="btns"><button class="btn ${d.wartend ? 'primary' : ''}" data-a="em-alle">${icon('mail')} Warteschlange jetzt senden (${d.wartend})</button></div></div>
    <div class="kats" style="flex:none;margin:0">${[['alle', 'Alle'], ['GESENDET', 'Gesendet'], ['WARTEND', 'Wartet'], ['FEHLER', 'Fehlgeschlagen']].map(([v, t]) => html`<button class="kat${EM.filter === v ? ' on' : ''}" data-a="em-filter" data-f="${v}">${t}</button>`)}
      <input class="inp" data-i="em-suche" placeholder="Suche nach Empfänger, Betreff oder Nummer …" value="${EM.suche}" autocomplete="off" spellcheck="false"></div>
    <div class="scroll grow" id="em-liste" style="padding:2px 6px 2px 2px"></div></div>`;
  emZeigen();
}
function emZeigen() {
  const s = EM.suche.trim().toLowerCase(), f = EM.filter;
  const gr = EM.d.gruppen.filter(g => (f === 'alle' || g.items.some(i => i.status === f)) && (!s || g.such.includes(s)));
  for (const b of $$('[data-a="em-filter"]')) b.classList.toggle('on', b.dataset.f === f);
  $('#em-liste').innerHTML = gr.length ? html`${gr.slice(0, 150).map(g => html`<section class="card gruppe">${kopf({ ...g, view: 'unterschrift' })}
      ${g.items.filter(i => f === 'alle' || i.status === f).map(i => html`<div class="gzeile">
        <span class="chip f-${i.farbe}">${i.statusText}</span>
        <span class="grow" style="min-width:0"><span class="t1 cut">${i.betreff}</span><span class="t2 cut">an ${i.an} · ${i.zeit}${i.anhang ? ' · Anhang: ' + i.anhang : ''}</span>${i.fehler ? html`<span class="t2 cut" style="color:var(--danger)">${i.fehler}</span>` : ''}</span>
        ${i.senden ? html`<button class="btn" data-a="em-senden" data-id="${i.id}">${icon('mail')} ${i.status === 'FEHLER' ? 'Erneut senden' : 'Jetzt senden'}</button>` : ''}</div>`)}</section>`)}`
    : EM.d.gruppen.length ? leer('liste', 'Keine E-Mail passt zu Suche oder Filter.') : leer('liste', EM.d.leer);
}
on('em-filter', el => { EM.filter = el.dataset.f; emZeigen(); });
onInput('em-suche', el => { EM.suche = el.value; emZeigen(); });
on('em-senden', async el => {
  const r = await call('emails.senden', { id: +el.dataset.id });
  EM.d = r.data; emSeite();
  if (r.ok) toast('E-Mail gesendet.'); else await info(r.meldung);
});
on('em-alle', async () => {
  if (EM.d.wartend && !await ask(`${EM.d.wartend} E-Mail(s) warten auf den Versand. Jetzt senden? (Internetverbindung erforderlich)`)) return;
  const r = await call('emails.alleSenden');
  EM.d = r.data; emSeite();
  await info(r.meldung);
});
