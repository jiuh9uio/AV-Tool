// Start, Anmeldung, Rahmen mit Navigation, Übersicht, Vorgangsliste, Artikel & Preise, Einstellungen, Stammdatentabellen.
import { call } from './bridge.js';
import { $, $$, html, raw, icon, on, onInput, guard, modal, info, warn, ask, input, toast, pickPin, pinKeys, pinLogik, pickOption, fmtEuro, round2, leer, ruhigGesetzt, setRuhig } from './ui.js';
import { mailEinrichten } from './mail.js';
import { S, go, route, mainEl, fullEl, setNav, runMeldungen, neuHier } from './core.js';
import { field, collect, setNum } from './form.js';
import './vorgang.js';
import './setup.js';
import './listen.js';

// ================================================================ Anmeldung
function showLogin() {
  const users = S.session.users;
  let user = users[0] || '', pin = '';
  $('#app').innerHTML = html`<div class="login"><div class="login-card">
      <div class="login-bild" style="background-image:linear-gradient(180deg,rgba(22,35,63,0) 45%,rgba(12,21,40,.92)),url(img/start.jpg)"><b>Von der Absprache zum Vertrag</b><span>Beraten, kalkulieren, prüfen, unterschreiben.</span></div>
      <div class="login-form">
        <div class="login-kopf"><img src="img/logo.png" alt=""><div><h1>Willkommen</h1><div class="hint">Smart Contract &amp; Agreement Management</div></div></div>
        <div class="field"><label>Benutzer</label><button class="pick" id="l-user"><span>${user}</span>${icon('down')}</button></div>
        <div class="field"><label>PIN</label><div class="pindots leer" style="margin:0"></div></div>
        ${pinKeys()}
        <button class="btn ghost" id="l-exit" style="align-self:flex-end;min-height:44px">Beenden</button>
      </div></div></div>`;
  const el = $('.login');
  let zeigen;
  const anmelden = () => guard(async () => {
    try {
      const r = await call('auth.login', { name: user, pin });
      S.session = r.session;
      if (r.einrichtung) { await go('einrichtung', { schritt: 0 }); await runMeldungen(r.meldungen); }
      else { await go('dashboard'); await runMeldungen(r.meldungen); }
    } catch (e) { pin = ''; zeigen(); throw e; }
  });
  zeigen = pinLogik(el, () => pin, v => { pin = v; }, anmelden);
  $('#l-user').addEventListener('click', () => guard(async () => {
    const v = await pickOption({ titel: 'Benutzer wählen', opt: users.map(u => ({ v: u, t: u })), wert: user });
    if (v) { user = v; $('#l-user span').textContent = v; pin = ''; zeigen(); }
  }));
  $('#l-exit').addEventListener('click', () => guard(() => call('app.quit')));
  // Mit angeschlossener Tastatur: Ziffern, Rücktaste und Eingabe wirken wie der Ziffernblock.
  const taste = ev => {
    if (!document.body.contains(el)) { document.removeEventListener('keydown', taste); return; }
    if ($('.modal-back')) return;
    const k = /^\d$/.test(ev.key) ? ev.key : ev.key === 'Backspace' ? 'B' : ev.key === 'Enter' ? 'OK' : '';
    if (k) { ev.preventDefault(); $(`.login [data-k="${k}"]`).click(); }
  };
  document.addEventListener('keydown', taste);
}

async function boot() {
  const r = await call('app.start');
  S.session = r.session;
  if (!S.session.loggedIn) { showLogin(); return; }
  if (S.session.kundenmodus) { showLogin(); return; }   // Sicherheitsnetz: nach einem Neuladen nie ungeprüft im Kundenmodus weiterarbeiten
  if (r.einrichtung) await go('einrichtung', { schritt: 0 }); else await go('dashboard');
  await runMeldungen(r.meldungen);
}

on('nav', el => go(el.dataset.p));
on('quit', async () => { await call('app.quit'); });
on('logout', async () => { S.session = await call('auth.logout'); showLogin(); });

// ================================================================ Übersicht
let dash = null;
const neuBtn = raw('<button class="btn primary" data-a="neu">Neue Absprache anlegen</button>');
route('dashboard', async () => {
  dash = await call('dashboard.get');
  setNav('dashboard');
  const zeigen = ['OFFENE_ABSPRACHEN', 'ANSTEHEND', 'ANZAHLUNG_OFFEN', 'UMSATZ'].map(c => dash.kpis.find(k => k.code === c)).filter(Boolean);
  const warn = dash.kpis.filter(k => k.kritisch && !dash.wichtig.some(w => w.code === k.code));
  mainEl().innerHTML = html`<div class="page${neuHier('dashboard')}">
    <div class="page-head"><div><div class="eyebrow">${dash.datum}</div><h1>${dash.gruss}${S.session.user && S.session.user !== 'Administrator' ? ', ' + S.session.user : ''}</h1></div>
      <div class="btns"><button class="btn" data-a="d-queue">${icon('mail')} Versand (${dash.queue})</button><button class="btn" data-a="d-backup">Datensicherung</button><button class="btn" data-a="d-alle">Alle Kennzahlen</button></div></div>
    ${dash.offen.length ? html`<div class="banner"><span class="grow">Noch einrichten: ${dash.offen.join(', ')}</span><button class="btn" data-a="s-einrichtung" data-schritt="0" style="min-height:44px">Einrichtung öffnen</button></div>` : ''}
    <div class="kpis vier">${zeigen.map(k => html`<button class="kpi${k.code === 'UMSATZ' ? ' geld' : ''}" data-a="d-kpi" data-code="${k.code}"><b>${k.wert}</b><span>${k.titel}</span></button>`)}</div>
    <div class="split grow" style="grid-template-columns:minmax(0,7fr) minmax(0,5fr)">
      <section class="card col" style="padding:14px 16px"><h2>Nächste Veranstaltungen</h2>
        <div class="scroll grow" id="d-naechste">${dash.naechste.length ? dash.naechste.map(e => html`<button class="termin" data-a="v-open" data-vid="${e.vid}">
            <span class="blatt${e.bald ? ' bald' : ''}"><b>${e.tag}</b><i>${e.monat}</i></span>
            <span class="grow" style="min-width:0"><span class="t1 cut">${e.titel}${e.kunde ? ' · ' + e.kunde : ''}</span><span class="t2 cut">${[e.wochentag, e.zeit, e.personen, e.status].filter(Boolean).join(' · ')}</span></span>
            <span class="chip ${e.bald ? 'gold' : 'pri'}">${e.in}</span>${icon('right')}</button>`)
          : leer('kalender', 'Es stehen noch keine Veranstaltungen an. Mit einer neuen Absprache geht es los.', neuBtn)}</div></section>
      <section class="card col" style="padding:14px 16px"><h2>Heute wichtig</h2>
        <div class="scroll grow list">${dash.wichtig.length || warn.length || dash.queue > 0 ? html`
            ${dash.wichtig.map(w => html`<button class="li" data-a="d-kpi" data-code="${w.code}"><span class="zahl">${w.n}</span><span class="grow">${w.text}</span>${icon('right')}</button>`)}
            ${warn.map(k => html`<button class="li" data-a="d-kpi" data-code="${k.code}"><span class="zahl rot">${k.n}</span><span class="grow">${k.titel}</span>${icon('right')}</button>`)}
            ${dash.queue > 0 ? html`<button class="li" data-a="d-queue"><span class="zahl">${dash.queue}</span><span class="grow">E-Mail(s) warten auf den Versand</span>${icon('right')}</button>` : ''}`
          : leer('haken', 'Alles erledigt – im Moment wartet nichts auf Sie.')}</div></section>
    </div></div>`;
});
/** Vorgänge hinter einer Kennzahl als Liste zum Antippen. */
async function kpiListe(code) {
  const k = dash.kpis.find(x => x.code === code);
  if (!k) return;
  const w = await modal({
    title: `${k.titel} (${k.liste.length})`, width: 820,
    body: k.liste.length ? html`<div class="list">${k.liste.map(e => html`<button class="li" data-close="v:${e.vid}"><span class="grow cut">${e.text}</span>${icon('right')}</button>`)}</div>` : leer('haken', 'Dazu gibt es im Moment keine Vorgänge.'),
    foot: html`<button class="btn" data-close="">Schließen</button>`,
  });
  if (w && w.startsWith('v:')) await go('vorgang', { vid: w.slice(2) });
}
on('d-kpi', el => kpiListe(el.dataset.code));
on('d-alle', async () => {
  const w = await modal({
    title: 'Alle Kennzahlen', width: 980,
    body: html`<div class="kpis">${dash.kpis.map(k => html`<button class="kpi${k.kritisch ? ' krit' : ''}${k.code === 'UMSATZ' ? ' geld' : ''}" data-close="${k.code}"><b>${k.wert}</b><span>${k.titel}</span></button>`)}</div>`,
    foot: html`<button class="btn" data-close="">Schließen</button>`,
  });
  if (w) await kpiListe(w);
});
on('d-backup', async () => { const r = await call('dashboard.backup'); await info(r.meldung); });
on('d-queue', async () => {
  const r = await call('mail.queue', {});
  if (r.n === 0) await info(r.meldung);
  else if (await ask(r.meldung)) await info((await call('mail.queue', { senden: true })).meldung);
  await go('dashboard');
});

// ================================================================ Vorgänge
let vliste = [];
route('vorgaenge', async () => {
  vliste = (await call('vorgaenge.list')).rows;
  setNav('vorgaenge');
  mainEl().innerHTML = html`<div class="page${neuHier('vorgaenge')}">
    <div class="page-head"><h1>Vorgänge</h1><div class="btns"><button class="btn primary" data-a="neu">${icon('plus')} Neue Absprache</button></div></div>
    <div class="card grow col" style="padding:14px 16px">
      <div class="field" style="margin-bottom:8px"><label>Suche nach Nummer, Kunde, Art oder Status</label><input class="inp" data-i="vl-suche" id="vl-suche" autocomplete="off" spellcheck="false"></div>
      <div class="scroll grow list" id="vl-liste"></div>
    </div></div>`;
  fuelleVorgaenge('');
});
function fuelleVorgaenge(s) {
  s = s.trim().toLowerCase();
  const rows = s ? vliste.filter(v => v.such.includes(s)) : vliste;
  $('#vl-liste').innerHTML = rows.length ? html`${rows.slice(0, 400).map(v => html`<button class="li" data-a="v-open" data-vid="${v.vid}">
      <b style="width:128px;flex:none">${v.vid}</b><span style="width:96px;flex:none">${v.datum}</span><span class="cut" style="width:190px;flex:none">${v.art}</span>
      <span class="grow cut">${v.kunde}</span><span class="chip">${v.status}</span><span style="width:78px;flex:none;text-align:right" class="hint">${v.pers}</span>${icon('right')}</button>`)}`
    : vliste.length ? leer('liste', 'Kein Vorgang passt zur Suche.') : leer('liste', 'Noch keine Vorgänge. Legen Sie die erste Absprache an.', neuBtn);
}
onInput('vl-suche', el => fuelleVorgaenge(el.value));
on('v-open', el => go('vorgang', { vid: el.dataset.vid }));

on('neu', async () => {
  const d = await call('vorgang.neuInfo');
  if (!d.arten.length) { await warn('Es sind keine Veranstaltungsarten hinterlegt (Einstellungen > Veranstaltungsarten).'); return; }
  const kunden = [{ v: '0', t: 'Neuer Kunde' }].concat(d.kunden.map(k => ({ v: String(k.id), t: `${k.id}: ${k.name}` })));
  const r = await modal({
    title: 'Neue Absprache', width: 640,
    body: html`<div class="fgrid">
      ${field({ id: 'typ', typ: 'choice', label: 'Privat oder geschäftlich?', wert: 'B2C', span: 12, opt: [{ v: 'B2C', t: 'Privat' }, { v: 'B2B', t: 'Geschäftlich' }, { v: 'OEFF', t: 'Öffentliche Einrichtung' }] })}
      ${field({ id: 'art', typ: 'select', label: 'Veranstaltungsart', wert: d.arten[0], span: 12, opt: d.arten.map(a => ({ v: a, t: a })) })}
      ${field({ id: 'kundeId', typ: 'select', label: 'Auftraggeber', wert: '0', span: 12, opt: kunden })}</div>`,
    foot: html`<button class="btn ghost" data-close="">Abbrechen</button><button class="btn primary" id="neu-ok" style="min-width:220px">Anlegen und öffnen</button>`,
    setup(el, close) { $('#neu-ok', el).addEventListener('click', () => close(JSON.stringify(collect(el)))); },
  });
  if (!r) return;
  const w = JSON.parse(r);
  const { vid } = await call('vorgang.neu', { typ: w.typ, art: w.art, kundeId: +w.kundeId });
  await go('vorgang', { vid });
});

// ================================================================ Artikel & Preise
let artKat = '';
route('artikel', async a => {
  if (a && a.kat != null) artKat = a.kat;
  const d = await call('artikel.list', { kat: artKat });
  artKat = d.kat;
  setNav('artikel');
  const bereich = b => html`<button class="kat row${b.tag === d.kat ? ' on' : ''}" data-a="a-kat" data-kat="${b.tag}"><span class="grow cut">${b.text}</span><span class="hint">${b.n}</span></button>`;
  const oben = d.bereiche.filter(b => b.oben);
  mainEl().innerHTML = html`<div class="page${neuHier('artikel')}">
    <div class="page-head"><div><h1>Artikel &amp; Preise</h1><div class="hint">Links den Bereich antippen. Einen Eintrag antippen, um ihn zu ändern – oder rechts »${d.neu}«.</div></div>
      <div class="btns"><button class="btn primary big" data-a="a-edit" data-id="0">${icon('plus')} ${d.neu}</button></div></div>
    <div class="split grow" style="grid-template-columns:250px minmax(0,1fr)">
      <div class="card col" style="padding:14px 10px"><div class="scroll grow col">
        ${oben.length ? html`<div class="eyebrow" style="padding:2px 10px 4px">Speisen &amp; Getränke</div>${oben.map(bereich)}<div class="eyebrow" style="padding:12px 10px 4px">Weitere Leistungen</div>` : ''}
        ${d.bereiche.filter(b => !b.oben).map(bereich)}</div></div>
      <div class="card col" style="padding:14px 16px"><h2>${d.titel}</h2><div class="scroll grow list" id="a-liste">${d.items.length ? d.items.map(i => html`<button class="li" data-a="a-edit" data-id="${i.id}" style="${i.aktiv ? '' : 'opacity:.55'}">
          <span class="grow" style="min-width:0"><div class="t1">${i.name}</div><div class="t2">${i.unter}</div></span>
          <span style="text-align:right;flex:none"><div style="font-weight:600;font-size:17px;color:var(--primary)">${i.brutto}</div><div class="hint" style="font-size:12.5px">${i.netto}</div></span>
          <span class="hint" style="width:86px;flex:none">${i.einheit}</span>${icon('right')}</button>`) : leer('liste', d.leer, html`<button class="btn primary" data-a="a-edit" data-id="0">${d.neu}</button>`)}</div></div>
    </div></div>`;
});
on('a-kat', el => go('artikel', { kat: el.dataset.kat }));
on('a-edit', async el => { if (await artikelDialog(+el.dataset.id, artKat, '')) await go('artikel'); });

/** Artikel anlegen oder ändern – wenige Felder, Preise und Mengen ohne Tastatur. Menüs, Buffets und Begrüßungsgetränke
 *  (kat = "G:Menü" | "G:Buffet" | "G:Begrüßungsgetränk" bzw. vorhandener Artikel dieser Art) haben einen verkürzten Dialog.
 *  Rückgabe: true, wenn gespeichert. */
export async function artikelDialog(id, kat, gang, stufe = '') {
  const d = await call('artikel.form', { id, kat, gang, stufe });
  const w = d.werte, einfach = d.einfach;
  let netto = w.netto;            // maßgeblich; ändert sich nur, wenn Preis oder Steuersatz wirklich geändert werden
  const faktor = ust => 1 + (+ust || 0) / 100;
  const O = l => l.map(x => ({ v: x, t: x || '–' }));
  const preisFelder = label => html`
      ${field({ id: 'preis', typ: 'num', label, wert: round2(w.netto * faktor(w.ust)), span: 3, titel: 'Preis in Euro', einheit: '€' })}
      ${field({ id: 'art', typ: 'choice', label: 'Preis ist', wert: 'B', span: 4, opt: [{ v: 'B', t: 'inkl. MwSt.' }, { v: 'N', t: 'netto' }] })}
      ${field({ id: 'ust', typ: 'choice', label: 'Mehrwertsteuer', wert: w.ust, span: 5, opt: [{ v: '7', t: '7 %' }, { v: '19', t: '19 %' }, { v: '0', t: '0 %' }] })}
      <div class="s12 hint" id="ad-info" style="margin-top:-4px"></div>`;
  const body = einfach ? html`<div class="fgrid">
      ${field({ id: 'name', typ: 'text', label: 'Bezeichnung', wert: w.name, span: 12 })}
      ${einfach === 'BUFFET' ? field({ id: 'stufe', typ: 'choice', label: 'Stufe', wert: w.stufe, span: 12, opt: d.stufen }) : ''}
      ${field({ id: 'beschr', typ: 'area', label: 'Was ist enthalten?', wert: w.beschr, span: 12 })}
      ${preisFelder('Preis je Person')}
      ${field({ id: 'aktiv', typ: 'check', label: 'Aktiv (wird angeboten)', wert: w.aktiv, span: 6 })}
      ${d.hatKalkulation ? field({ id: 'kosten', typ: 'num', label: 'Eigene Kosten je Person (intern)', wert: w.kosten, span: 6, titel: 'Eigene Kosten je Person in Euro', einheit: '€' }) : ''}
    </div>` : html`<div class="fgrid">
      ${field({ id: 'name', typ: 'text', label: 'Bezeichnung', wert: w.name, span: 7 })}
      ${field({ id: 'kat', typ: 'select', label: 'Bereich', wert: w.kat, span: 5, opt: O(d.kategorien) })}
      ${preisFelder('Preis')}
      ${field({ id: 'einheit', typ: 'choice', label: 'Abrechnung je', wert: w.einheit, span: 12, opt: O(d.einheiten) })}
      ${field({ id: 'beschr', typ: 'text', label: 'Beschreibung (erscheint im Vertrag)', wert: w.beschr, span: 12 })}
      ${field({ id: 'schnell', typ: 'check', label: 'In der Schnellwahl zeigen', wert: w.schnell, span: 6 })}
      ${field({ id: 'aktiv', typ: 'check', label: 'Aktiv (wird angeboten)', wert: w.aktiv, span: 6 })}
      <div class="s12 fgrid" id="ad-mehr" hidden>
        ${d.hatKalkulation ? field({ id: 'kosten', typ: 'num', label: 'Eigene Kosten je Einheit (intern)', wert: w.kosten, span: 5, titel: 'Eigene Kosten je Einheit in Euro', einheit: '€' }) : ''}
        ${field({ id: 'mind', typ: 'stepper', label: 'Mindestmenge', wert: w.mind, span: 4 })}</div>
    </div>`;
  const r = await modal({
    title: d.titel, width: einfach ? 860 : 920, body,
    foot: html`${einfach ? '' : html`<button class="btn ghost left" id="ad-mehrbtn">Weitere Angaben</button>`}<button class="btn ghost" data-close="">Abbrechen</button><button class="btn primary" id="ad-ok" style="min-width:190px">Speichern</button>`,
    setup(el, close) {
      const zeigen = () => {
        const v = collect(el);
        const b = round2(netto * faktor(v.ust));
        $('#ad-info', el).textContent = netto > 0 ? `Privatkunden sehen ${fmtEuro(b)} (inkl. MwSt.), Geschäftskunden ${fmtEuro(netto)} netto – jeweils als unverbindliche Preisempfehlung.` : 'Bitte den Preis antippen und eingeben.';
      };
      el.addEventListener('fchange', ev => {
        const v = collect(el), f = faktor(v.ust);
        if (ev.detail.id === 'preis') netto = v.art === 'B' ? Math.round(v.preis / f * 10000) / 10000 : v.preis;
        else if (ev.detail.id === 'ust') { if (v.art === 'B') netto = Math.round(v.preis / f * 10000) / 10000; }
        else if (ev.detail.id === 'art') setNum($('[data-f="preis"]', el), round2(v.art === 'B' ? netto * f : netto));
        zeigen();
      });
      if (!einfach) $('#ad-mehrbtn', el).addEventListener('click', () => { const m = $('#ad-mehr', el); m.hidden = !m.hidden; });
      $('#ad-ok', el).addEventListener('click', () => guard(async () => {
        const v = collect(el);
        const a = einfach
          ? { id, einfach, stufe: v.stufe || '', name: v.name, beschr: v.beschr, ust: v.ust, netto, aktiv: v.aktiv, kosten: v.kosten ?? w.kosten }
          : { id, name: v.name, beschr: v.beschr, kat: v.kat, ust: v.ust, netto, einheit: v.einheit, schnell: v.schnell, aktiv: v.aktiv, kosten: v.kosten ?? w.kosten, mind: v.mind };
        let res = await call('artikel.save', a);
        if (res.frage) { if (!await ask(res.frage)) return; res = await call('artikel.save', { ...a, ersetzen: true }); }
        close('ok');
        if (res.meldung) await info(res.meldung);
      }));
      zeigen();
    },
  });
  return r === 'ok';
}

// ================================================================ Einstellungen
let settings = null;
route('einstellungen', async () => {
  settings = await call('settings.get');
  setNav('einstellungen');
  mainEl().innerHTML = html`<div class="page${neuHier('einstellungen')}">
    <div class="page-head"><h1>Einstellungen</h1><div class="btns"><span class="hint cut" style="max-width:520px">${settings.fuss}</span></div></div>
    <div class="scroll grow" style="padding:2px 6px 2px 2px">${settings.gruppen.map(g => html`<h2>${g.titel}</h2><div class="hint" style="margin:0 0 10px">${g.hinweis}</div>
      <div class="kacheln">${g.kacheln.map(k => html`<button class="kachel" data-a="s-kachel" data-id="${k.id}"><b>${k.titel}</b><span>${k.text}</span></button>`)}</div>`)}</div>
  </div>`;
});
on('s-kachel', async el => {
  const k = settings.gruppen.flatMap(g => g.kacheln).find(x => x.id === el.dataset.id);
  switch (k.typ) {
    case 'tabelle': await go('tabelle', { id: k.id }); break;
    case 'einrichtung': await go('einrichtung', { schritt: k.arg, zurueck: 'einstellungen' }); break;
    case 'reset': await go('reset'); break;
    case 'diagnose': await diagnose(false); break;
    case 'mail': await mailEinrichten(); break;
    case 'darstellung': {
      const w = await modal({
        title: 'Darstellung', width: 560,
        body: html`<div class="hint" style="font-size:15px;margin-bottom:12px">Sanfte Übergänge und kleine Bewegungen machen die Bedienung angenehmer. Wer es lieber ruhig mag oder ein langsames Gerät hat, schaltet sie hier aus. Die Einstellung gilt für dieses Gerät.</div>
          <div class="choice gross"><button data-close="an" class="${ruhigGesetzt() ? '' : 'on'}">Mit Bewegung</button><button data-close="aus" class="${ruhigGesetzt() ? 'on' : ''}">Ruhig (ohne Bewegung)</button></div>`,
        foot: html`<button class="btn" data-close="">Schließen</button>`,
      });
      if (w) { setRuhig(w === 'aus'); toast(w === 'aus' ? 'Bewegungen sind ausgeschaltet.' : 'Bewegungen sind eingeschaltet.'); }
      break;
    }
    case 'smtp': {
      const f = await call('settings.smtp', {});
      const pw = await input('SMTP-Passwort', f.frage, { passwort: true });
      if (pw) await info((await call('settings.smtp', { pw })).meldung);
      break;
    }
    case 'backupExtern': { const r = await call('settings.backupExtern'); if (r.meldung) await info(r.meldung); break; }
    case 'lan': {
      let r = await call('lan.get', {});
      for (;;) {
        if (!r.verfuegbar) { await info('Der Zugriff im Netzwerk steht in dieser Programmversion nicht zur Verfügung.'); break; }
        const body = r.an
          ? html`<div style="display:flex;gap:22px;align-items:flex-start">
                   <div style="flex:0 0 250px;background:#fff;border-radius:14px;padding:10px;border:1px solid #d5dbe6">${r.qr ? raw(r.qr.replace('<svg ', '<svg style="width:100%;height:auto;display:block" ')) : ''}</div>
                   <div class="msg" style="flex:1">${r.hinweis ? r.hinweis + '\n\n' : ''}1. iPad oder Handy mit demselben WLAN verbinden wie dieses Gerät.
2. Kamera öffnen und den QR-Code scannen.
3. Den angezeigten Link antippen – das Programm öffnet sich im Browser.

Adresse: ${r.adresse}${r.weitere && r.weitere.length ? '\nWeitere Adressen dieses Geräts: ' + r.weitere.join(', ') : ''}

Der QR-Code enthält einen Zugangscode – nicht weitergeben. Die Verbindung ist nicht verschlüsselt: nur im eigenen, passwortgeschützten WLAN verwenden. Fragt Windows beim ersten Einschalten nach der Firewall, bitte »Private Netzwerke« erlauben.</div>
                 </div>`
          : html`<div class="msg">Ausgeschaltet. Wenn Sie den Zugriff einschalten, zeigt das Programm einen QR-Code. Damit öffnen Sie das Programm auf einem iPad oder Handy im selben WLAN im Browser – mit denselben Daten.\n\nDas Programm muss dafür auf diesem Gerät geöffnet bleiben.</div>`;
        const w = await modal({ title: 'Zugriff vom iPad oder Handy', width: r.an ? 780 : 560, body,
          foot: html`<button class="btn" data-close="">Schließen</button>${r.an ? html`<button class="btn" data-close="neu">Neuer Zugangscode</button><button class="btn" data-close="aus">Ausschalten</button>` : html`<button class="btn primary" data-close="an">Einschalten</button>`}` });
        if (w === 'an') r = await call('lan.get', { an: true });
        else if (w === 'aus') r = await call('lan.get', { an: false });
        else if (w === 'neu') { if (await ask('Neuen Zugangscode erzeugen?\n\nBereits verbundene Geräte verlieren den Zugang und müssen den neuen QR-Code scannen.')) r = await call('lan.get', { an: true, neu: true }); }
        else break;
      }
      break;
    }
    case 'anmeldung': {
      const r = await call('settings.anmeldung', {});
      const frage = r.mitPin ? 'Derzeit fragt das Programm beim Start nach Benutzer und PIN.\n\nAnmeldung ausschalten? Das Programm startet dann direkt in der Übersicht.'
                             : 'Derzeit startet das Programm ohne Anmeldung.\n\nAnmeldung mit Benutzer und PIN wieder einschalten?';
      if (await ask(frage)) await info((await call('settings.anmeldung', { an: !r.mitPin })).text);
      break;
    }
    case 'loeschkonzept': {
      const r = await call('settings.loeschkonzept', {});
      if (r.frage) { if (await ask(r.frage)) await info((await call('settings.loeschkonzept', { ausfuehren: true })).meldung); }
      else await info(r.meldung);
      break;
    }
    case 'pruefliste': await info((await call('settings.pruefliste')).meldung); break;
  }
});

export async function diagnose(schnell) {
  const d = await call('diagnose.get', { schnell });
  const p = (window.avtoolPerf || []).filter(x => x.ms >= 120).slice(-15).reverse();
  const oberflaeche = p.length ? `Bildwechsel über 0,12 Sekunden (Antippen bis fertig gezeichnet):\n` + p.map(x => `${Math.round(x.ms)} ms  ${x.name}`).join('\n') : 'Seit Programmstart war jeder Bildwechsel schneller als 0,12 Sekunden.';
  const r = await modal({
    title: 'Leistungstest', width: 920,
    body: html`<h2 style="margin-bottom:12px">${d.kopf}</h2>
      ${d.befunde.map(b => html`<div class="befund"><span class="chip st-${b.stufe}">${b.label}</span>
        <div><b>${b.titel}${b.wert ? ':  ' + b.wert : ''}</b><div class="hint">${b.text}</div></div>
        ${b.fix ? html`<button class="btn ${b.ampel === 'PROBLEM' || b.ampel === 'ACHTUNG' ? 'primary' : ''}" data-close="fix:${b.fix}">${b.fixText}</button>` : html`<span></span>`}</div>`)}
      <div class="hint pre">${oberflaeche}\n\n${d.langsam}</div>`,
    foot: html`<button class="btn ghost left" id="dg-copy">Ergebnis kopieren</button><button class="btn primary" data-close="" style="min-width:160px">Schließen</button>`,
    setup(el) {
      $('#dg-copy', el).addEventListener('click', async () => {
        const text = d.text + '\n' + oberflaeche;
        try { await navigator.clipboard.writeText(text); toast('Das Ergebnis liegt in der Zwischenablage.'); }
        catch { toast('Kopieren ist hier nicht möglich.'); }
      });
    },
  });
  if (r && r.startsWith('fix:')) { const m = await call('diagnose.fix', { fix: r.slice(4) }); if (m.meldung) await info(m.meldung); }
}

// ================================================================ Stammdatentabellen
let tab = null, tabKey = null, tabSuche = '';
route('tabelle', async a => {
  tab = await call('table.get', { id: a.id });
  tabKey = null; tabSuche = '';
  setNav('einstellungen');
  const k = tab.knoepfe;
  mainEl().innerHTML = html`<div class="page" style="gap:8px">
    <div class="page-head"><button class="btn" data-a="nav" data-p="einstellungen">${icon('left')} Zurück</button><h1 class="cut">${tab.titel}</h1>
      <div class="btns">${k.pruefen ? html`<button class="btn" data-a="t-verify">Als geprüft dokumentieren</button>` : ''}${k.csv ? html`<button class="btn" data-a="t-csv">CSV-Import</button>` : ''}
        ${k.pin ? html`<button class="btn" data-a="t-pin">PIN setzen</button>` : ''}${k.kette ? html`<button class="btn" data-a="t-kette">Protokollkette prüfen</button>` : ''}
        ${k.neu ? html`<button class="btn" data-a="t-neu">${icon('plus')} Neu</button>` : ''}${k.speichern ? html`<button class="btn primary" data-a="t-save" style="min-width:140px">Speichern</button>` : ''}</div></div>
    <div class="hint" style="flex:none">${tab.hinweis}</div>
    <div class="split split-t grow">
      <div class="card col" style="padding:12px 12px"><input class="inp" data-i="t-suche" placeholder="Suchen …" autocomplete="off" spellcheck="false" style="margin-bottom:8px;flex:none"><div class="scroll grow list" id="t-liste"></div></div>
      <div class="card col" style="padding:14px 16px"><div class="scroll grow" id="t-form" style="padding:2px"></div></div>
    </div></div>`;
  fuelleTab();
  formTab(null);
});
function fuelleTab() {
  const s = tabSuche.trim().toLowerCase();
  const rows = tab.rows.filter(r => s ? r.such.includes(s) : !r.nurSuche);
  $('#t-liste').innerHTML = rows.length ? html`${rows.slice(0, 500).map(r => html`<button class="li${r.key === tabKey ? ' on' : ''}" data-a="t-row" data-key="${r.key}"><b style="width:188px;flex:none" class="cut">${r.a}</b><span class="grow cut">${r.b}</span></button>`)}` : html`<div class="leer">Keine Einträge.</div>`;
}
function formTab(werte) {
  $('#t-form').innerHTML = werte || tab.knoepfe.neu
    ? html`<div class="fgrid">${tab.felder.map(f => {
        const v = werte ? werte[f.name] ?? '' : f.name === 'Aktiv' ? '1' : '';
        return html`<div class="field s12"><label>${f.label}</label>${f.lang
          ? html`<textarea class="inp" data-tf="${f.name}" style="min-height:${f.gross ? 260 : 100}px"${raw(f.ro ? ' readonly' : '')}>${v}</textarea>`
          : html`<input class="inp" data-tf="${f.name}" value="${v}" autocomplete="off" spellcheck="false"${raw(f.ro ? ' readonly' : '')}>`}</div>`;
      })}</div>`
    : html`<div class="leer">Bitte links einen Eintrag antippen.</div>`;
}
onInput('t-suche', el => { tabSuche = el.value; fuelleTab(); });
on('t-row', async el => {
  const r = await call('table.row', { id: tab.id, key: el.dataset.key });
  tabKey = r.key;
  for (const b of $$('#t-liste .li')) b.classList.toggle('on', b === el);
  formTab(r.werte);
});
on('t-neu', () => { tabKey = null; for (const b of $$('#t-liste .li.on')) b.classList.remove('on'); formTab(null); const f = $('#t-form .inp:not([readonly])'); if (f) f.focus(); });
on('t-save', async () => {
  const werte = {};
  for (const el of $$('#t-form [data-tf]')) werte[el.dataset.tf] = el.value;
  let r = await call('table.save', { id: tab.id, key: tabKey, werte });
  if (r.frage) { if (!await ask(r.frage)) return; r = await call('table.save', { id: tab.id, key: tabKey, werte, bestaetigt: true }); }
  if (!r.data) return;
  tab = r.data; tabKey = r.key;
  fuelleTab();
  formTab((await call('table.row', { id: tab.id, key: tabKey })).werte);
  toast('Gespeichert.');
  if (r.meldung) await info(r.meldung);
});
on('t-verify', async () => {
  const f = await call('table.verify', { id: tab.id, key: tabKey });
  const stand = await input('Prüfung dokumentieren', f.frage, { einzeilig: true });
  if (!stand) return;
  tab = (await call('table.verify', { id: tab.id, key: tabKey, stand })).data;
  fuelleTab();
  formTab((await call('table.row', { id: tab.id, key: tabKey })).werte);
  toast('Prüfung dokumentiert.');
});
on('t-csv', async () => { const r = await call('table.csv', { id: tab.id }); if (r.data) { tab = r.data; fuelleTab(); } if (r.meldung) await info(r.meldung); });
on('t-pin', async () => {
  const f = await call('table.pin', { id: tab.id, key: tabKey });
  const pin = await pickPin({ titel: 'PIN setzen', text: f.frage });
  if (pin == null) return;
  await info((await call('table.pin', { id: tab.id, key: tabKey, pin })).meldung);
});
on('t-kette', async () => info((await call('table.kette', { id: tab.id })).meldung));

guard(boot);
if (new URLSearchParams(location.search).get('selftest') === '1') import('./selftest.js');
