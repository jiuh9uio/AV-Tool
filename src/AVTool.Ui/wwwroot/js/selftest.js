// Selbsttest im laufenden Programm (wird nur mit ?selftest=1 geladen): bedient die echte Oberfläche wie ein Benutzer –
// Anmeldung, Einrichtung, Artikel, neue Absprache, alle sieben Schritte bis zur unterzeichneten PDF, Kundenmodus.
// Ergebnis: { ok, steps: [{ name, ms }], error, perf }. Nur gegen eine Wegwerf-Datenbank ausführen (es werden Daten angelegt).
// Bildschirmfotos: an jedem Haltepunkt geht { selftestShot: name } an das Fensterprogramm; es antwortet mit { selftestShotDone: name }.
import { stat, postHost, onHostMessage } from './bridge.js';

const wait = ms => new Promise(r => setTimeout(r, ms));
const frame = () => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)));
async function settle() { do { while (stat.inflight > 0) await wait(4); await frame(); } while (stat.inflight > 0); }
const q = (sel, root = document) => root.querySelector(sel);
const top = () => { const m = document.querySelectorAll('.modal-back'); return m[m.length - 1] || document; };
async function waitFor(sel, root = document, ms = 8000) {
  const t = performance.now();
  for (;;) {
    const el = typeof root === 'function' ? q(sel, root()) : q(sel, root);
    if (el) return el;
    if (performance.now() - t > ms) throw new Error('Element nicht gefunden: ' + sel);
    await wait(15);
  }
}
async function tap(sel, root = document) { const el = typeof sel === 'string' ? await waitFor(sel, root) : sel; el.scrollIntoView({ block: 'nearest' }); el.click(); await settle(); return el; }
async function type(sel, text, root = document) { const el = await waitFor(sel, root); el.value = text; el.dispatchEvent(new Event('input', { bubbles: true })); return el; }
const typeIfEmpty = async (sel, text) => { const el = await waitFor(sel); if (!el.value.trim()) await type(sel, text); };
async function num(s) { for (const c of s) await tap(`[data-k="${c}"]`, top); await tap('#n-ok', top); }
async function dialoge() { for (let i = 0; i < 8 && q('.modal-back .msg'); i++) await tap('.modal-foot .btn.primary, .modal-foot .btn.dark', top); }
async function pin(p) { for (const c of p) await tap(`[data-k="${c}"]`, top); await tap('[data-k="OK"]', top); }

const shotWaiter = new Map();
onHostMessage(m => { if (m && m.selftestShotDone && shotWaiter.has(m.selftestShotDone)) { shotWaiter.get(m.selftestShotDone)(); shotWaiter.delete(m.selftestShotDone); } });
async function shot(name) {
  await settle();
  if (!postHost({ selftestShot: name })) return;
  await Promise.race([new Promise(r => shotWaiter.set(name, r)), wait(5000)]);
}

function zeichnen(cv) {
  const b = cv.getBoundingClientRect();
  const ev = (typ, x, y) => cv.dispatchEvent(new PointerEvent(typ, { bubbles: true, clientX: b.left + x, clientY: b.top + y, pointerId: 7, pointerType: 'pen', pressure: 0.3 + 0.4 * Math.abs(Math.sin(x / 40)), buttons: 1 }));
  ev('pointerdown', 70, 150);
  for (let i = 1; i <= 40; i++) ev('pointermove', 70 + i * 9, 150 + Math.sin(i / 2) * 45);
  ev('pointerup', 430, 150);
  ev('pointerdown', 450, 100); ev('pointermove', 490, 190); ev('pointermove', 540, 110); ev('pointerup', 540, 110);
}

window.avtoolSelftest = async function (pinCode = '0000') {
  const steps = [];
  let name = 'Start';
  const step = async (n, fn) => { name = n; const t = performance.now(); await fn(); await settle(); steps.push({ name: n, ms: Math.round(performance.now() - t) }); };
  try {
    await settle();
    await step('Anmeldung', async () => {
      if (q('.login')) { await shot('00_anmeldung'); for (const c of pinCode) await tap(`.login [data-k="${c}"]`); await tap('.login [data-k="OK"]'); }
      await waitFor('.vg, .shell');
      await dialoge();
    });
    await step('Einrichtung öffnen', async () => {
      if (!q('#e-body')) {
        await tap('.nav[data-p="einstellungen"]');
        await shot('14_einstellungen');
        await tap('.kachel[data-id="einrichtung"]');
        await shot('15_neu_einrichten');
        await tap('[data-close="EINRICHTEN"]', top);
      }
      await waitFor('#e-form');
    });
    await step('Einrichtung 1 Betrieb', async () => {
      await typeIfEmpty('[data-f="FIRMA_NAME"]', 'Hotel & Restaurant Elbblick GmbH');
      await typeIfEmpty('[data-f="FIRMA_ANSCHRIFT"]', 'Uferweg 5, 01067 Dresden');
      await typeIfEmpty('[data-f="FIRMA_VERTRETER"]', 'Geschäftsführerin Anna Test');
      await typeIfEmpty('[data-f="FIRMA_EMAIL"]', 'info@example.org');
      await shot('16_einrichtung_1');
      await tap('[data-a="e-weiter"]');
    });
    await step('Einrichtung 2 Angebot', async () => {
      await waitFor('.angebote');
      for (const k of ['SPEISEN', 'GETRAENKE', 'KALKULATION']) { const b = q(`.angebot[data-key="${k}"]`); if (!b.classList.contains('on')) await tap(b); }
      await shot('16_einrichtung_2');
      await tap('[data-a="e-weiter"]');
    });
    await step('Einrichtung 3 Räume', async () => {
      const n = await waitFor('#e-raeume .zeile [data-f="name"]');
      if (!n.value.trim()) { await type('#e-raeume .zeile [data-f="name"]', 'Saal'); await tap('#e-raeume .zeile [data-a="f-stepnum"]'); await shot('13c_ziffernblock'); await num('120'); }
      await shot('16_einrichtung_3');
      await tap('[data-a="e-weiter"]');
    });
    await step('Einrichtung 4 Zahlung', async () => {
      for (const [f, w] of [['POL_ZAHLUNGSZIEL_B2C', '14'], ['POL_ZAHLUNGSZIEL_B2B', '14'], ['POL_ZAHLUNGSZIEL_OEFF', '30'], ['POL_MELDEFRIST_TAGE', '7']]) {
        const g = await waitFor(`[data-f="${f}"]`);
        if (g.dataset.v === '0') { await tap(`[data-f="${f}"] [data-a="f-stepnum"]`); await num(w); }
      }
      await shot('16_einrichtung_4');
      await tap('[data-a="e-weiter"]');
    });
    await step('Einrichtung 5 Absage', async () => { await waitFor('#e-ja'); await shot('16_einrichtung_5'); await tap('[data-a="e-weiter"]'); });
    await step('Einrichtung 6 Fertig', async () => { await waitFor('#e-body .kv'); await shot('16_einrichtung_6'); await tap('[data-a="e-weiter"]'); await waitFor('#a-liste'); });
    const artikelName = 'Selbsttest-Menü ' + new Date().toISOString().slice(11, 19);
    await step('Artikel anlegen', async () => {
      await tap('.page-head [data-a="a-edit"]');
      await waitFor('[data-f="name"]', top);
      await type('[data-f="name"]', artikelName, top());
      await tap('[data-f="kat"]', top); await tap('.optlist button:first-child', top);
      const dlg = document.querySelector('.modal-back');
      await tap('[data-f="preis"]', dlg); await num('49,90');
      if (q('[data-f="schnell"]', dlg).dataset.v !== '1') await tap('[data-f="schnell"]', dlg);
      await shot('13a_artikel_aendern');
      await tap('#ad-ok', dlg);
      await dialoge();
      await waitFor('#a-liste .li');
      await shot('13_artikel');
    });
    const menueName = 'Selbsttest-Festmenü ' + new Date().toISOString().slice(11, 19);
    await step('Menü anlegen', async () => {
      if (!q('[data-a="a-kat"][data-kat="G:Menü"]')) return;          // Speisen nicht freigeschaltet
      await tap('[data-a="a-kat"][data-kat="G:Menü"]');
      await tap('.page-head [data-a="a-edit"]');
      await waitFor('[data-f="name"]', top);
      await type('[data-f="name"]', menueName, top());
      await type('[data-f="beschr"]', 'Suppe\nBraten, vegetarisch: Gemüsestrudel\nDessert', top());
      await tap('[data-f="preis"]', top); await num('45');
      await shot('13e_menue_anlegen');
      await tap('#ad-ok', top);
      await dialoge();
      await waitFor('#a-liste .li');
    });
    await step('Neue Absprache · Kunde', async () => {
      await tap('.side [data-a="neu"]');
      await tap('#neu-ok', top);
      await waitFor('#v-form');
      await type('[data-f="k.Vorname"]', 'Erika'); await type('[data-f="k.Nachname"]', 'Mustermann');
      await type('[data-f="k.Strasse"]', 'Hauptstraße 1'); await type('[data-f="k.PLZ"]', '01067'); await type('[data-f="k.Ort"]', 'Dresden'); await type('[data-f="k.Email"]', 'kunde@example.org');
      await shot('02_schritt1_kunde');
      await tap('.vfoot .btn.primary');
    });
    await step('Veranstaltung', async () => {
      await tap('[data-f="v.Datum"]');
      for (let i = 0; i < 7; i++) await tap('[data-d="1"]', top);
      await shot('13d_datum');
      await tap(top().querySelectorAll('[data-day]:not(.aus)')[14]);
      await tap('[data-f="v.Beginn"]'); await tap('[data-h="16"]', top); await tap('[data-m="0"]', top); await shot('13b_uhrzeit'); await tap('#t-ok', top);
      await tap('[data-f="v.Ende"]'); await tap('[data-h="23"]', top); await tap('[data-m="0"]', top); await tap('#t-ok', top);
      await shot('03_schritt2_veranstaltung');
      await tap('.vfoot .btn.primary');
    });
    await step('Gäste', async () => {
      await tap('[data-f="v.Personen"] [data-a="f-stepnum"]'); await num('40');
      await tap('[data-f="v.MindestPersonen"] [data-a="f-stepnum"]'); await num('35');
      await shot('03_schritt3_gaeste');
      await tap('.vfoot .btn.primary');
    });
    await step('Speisen & Getränke', async () => {
      await waitFor('#l-tiles');
      if (q('#l-begr')) {
        await tap('[data-a="b-art"][data-art="EIGEN"]');
        await type('#b-text', 'Sekt zur Begrüßung');
        await tap('[data-a="b-art"][data-art="NEIN"]');
        await tap('[data-a="b-art"][data-art="EIGEN"]');
        await type('#b-text', 'Sekt zur Begrüßung');
      }
      if (q('#l-speisen')) {
        await tap('[data-a="s-modus"][data-modus="À-la-carte"]');
        if (q('#l-speisen [data-a="s-wahl"]')) throw new Error('À la carte darf keine Menüauswahl zeigen');
        await tap('[data-a="s-modus"][data-modus="Kleines Menü"]');
        await type('#s-text', 'Suppe\nBraten\nDessert');
        await shot('04a_kleines_menue');
        await tap('[data-a="s-modus"][data-modus="Menü"]');
        const kachel = [...document.querySelectorAll('#l-speisen .tile')].find(t => t.textContent.includes(menueName));
        if (!kachel) throw new Error('Angelegtes Menü wird nicht angeboten');
        await tap(kachel.querySelector('[data-a="s-wahl"]'));
        if (!q('#l-speisen .tile.on') || !q('#l-pos .pos')) throw new Error('Menü wurde nicht gewählt');
        await shot('04b_speisen_menue');
      }
    });
    await step('Leistungen', async () => {
      await waitFor('#l-tiles');
      await type('#l-suche', artikelName); await wait(320); await settle();
      await tap('#l-tiles [data-a="l-add"]');
      if (![...document.querySelectorAll('#l-pos .pos')].some(p => p.textContent.includes(artikelName))) throw new Error('Position wurde nicht hinzugefügt');
      await shot('04_schritt4_leistungen');
    });
    await step('Kundenmodus ein/aus', async () => {
      await tap('[data-a="v-km"]');
      if (q('.intern') || q('.pill.neben')) throw new Error('Kundenmodus zeigt interne Angaben');
      await shot('05_leistungen_kundenmodus');
      await tap('[data-a="v-km"]'); await pin(pinCode);
      if (!q('.pill.neben')) throw new Error('Kundenmodus wurde nicht verlassen');
      await tap('.vfoot .btn.primary');
    });
    await step('Konditionen', async () => { await waitFor('[data-f="v.ZahlungszielTage"]'); await shot('06_schritt5_konditionen'); await tap('.vfoot .btn.primary'); });
    await step('Vertrag speichern, prüfen, freigeben', async () => {
      await waitFor('.doc');
      await shot('07_vertrag_vorschau');
      await tap('[data-a="c-save"]'); await dialoge();
      await shot('08_vertrag_pruefung');
      await tap('[data-a="c-approve"]');
      if (q('#dlg-in')) { await type('#dlg-in', 'Automatisierter Selbsttest – dokumentierte Begründung'); await tap('#dlg-ok'); }
      await dialoge();
      await tap('.vfoot .btn.primary');
    });
    await step('Unterschrift und Abschluss', async () => {
      await tap('[data-a="u-best"]');
      for (const rolle of ['KUNDE', 'FIRMA']) {
        await tap(`[data-a="u-sign"][data-rolle="${rolle}"]`);
        zeichnen(await waitFor('#sg-canvas', top));
        if (rolle === 'KUNDE') await shot('09_unterschrift');
        await tap('#sg-ok', top);
      }
      await tap('[data-a="u-final"]');
      await tap('[data-close="ja"]', top);
      await waitFor('.modal.feier');
      await shot('10a_vertrag_abgeschlossen');
      // Drucken wird im Selbsttest bewusst nicht ausgelöst (das Fensterprogramm würde einen Druckdialog zeigen).
      await tap('.modal.feier [data-close=""]');
      if (document.querySelectorAll('.ustep.ok').length !== 3) throw new Error('Vertrag wurde nicht abgeschlossen');
      await shot('10_abschluss');
    });
    await step('Kalkulation, Akte, Übersicht', async () => {
      if (q('.pill.neben[data-view="kalkulation"]')) { await tap('.pill.neben[data-view="kalkulation"]'); await shot('06_kalkulation'); }
      await tap('.pill.neben[data-view="akte"]'); await shot('11_vorgangsakte');
      await tap('[data-a="v-close"]');
      await waitFor('.kpis');
      await shot('12_uebersicht_mit_vorgang');
    });
    return melden({ ok: true, steps, error: '', perf: window.avtoolPerf, fehler: stat.fehler });
  } catch (e) {
    return melden({ ok: false, steps, error: `Schritt »${name}«: ${e && e.message || e}`, perf: window.avtoolPerf, fehler: stat.fehler });
  }
};
// Das Ergebnis geht zusätzlich als Nachricht { selftestResult: … } an das Fensterprogramm.
function melden(bericht) { postHost({ selftestResult: bericht }); return bericht; }
// Mit ?selftest=1&auto=1 startet der Durchlauf von selbst, sobald die Oberfläche steht.
if (new URLSearchParams(location.search).get('auto') === '1') setTimeout(() => window.avtoolSelftest(new URLSearchParams(location.search).get('pin') || '0000'), 300);
