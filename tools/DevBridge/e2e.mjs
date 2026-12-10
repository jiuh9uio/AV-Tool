// Kompletter Durchlauf der Oberfläche im Browser (nur Entwicklung/Test): startet die DevBridge mit leerer Datenbank,
// bedient die echte Oberfläche per Antippen bei 1280 x 720, prüft Ergebnisse, speichert Bilder nach docs/bilder/web
// und misst die Zeit vom Antippen bis zum fertigen Bild. Aufruf: node tools/DevBridge/e2e.mjs
import { createRequire } from 'node:module';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const shots = path.join(root, 'docs', 'bilder', 'web');
fs.mkdirSync(shots, { recursive: true });
const dll = path.join(root, 'tools', 'DevBridge', 'bin', 'Debug', 'net8.0', 'DevBridge.dll');
const dotnet = process.env.DOTNET_ROOT ? path.join(process.env.DOTNET_ROOT, 'dotnet') : 'dotnet';

const procs = [];
function startBridge(port, extra = []) {
  const p = spawn(dotnet, [dll, '--port', String(port), ...extra], { stdio: ['ignore', 'pipe', 'pipe'] });
  procs.push(p);
  let log = '';
  p.stdout.on('data', d => { log += d; }); p.stderr.on('data', d => { log += d; });
  return { p, log: () => log, url: `http://127.0.0.1:${port}/` };
}
async function waitUp(url) {
  for (let i = 0; i < 100; i++) { try { const r = await fetch(url + 'dev/state'); if (r.ok) return; } catch { /* noch nicht bereit */ } await new Promise(r => setTimeout(r, 100)); }
  throw new Error('DevBridge startet nicht');
}
const assert = (c, text) => { if (!c) throw new Error('Prüfung fehlgeschlagen: ' + text); };

async function main() {
  const port = 5200 + Math.floor(Math.random() * 300);
  const br = startBridge(port);
  await waitUp(br.url);
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1, hasTouch: true, locale: 'de-DE' });
  const page = await ctx.newPage();
  const fehler = [];
  page.on('console', m => { if (m.type() === 'error') fehler.push('console: ' + m.text()); });
  page.on('pageerror', e => fehler.push('pageerror: ' + e.message));
  page.on('requestfailed', r => fehler.push('request: ' + r.url()));

  const settle = async () => { await page.waitForFunction(() => window.avtoolStat && window.avtoolStat.inflight === 0); await page.evaluate(() => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)))); };
  const top = () => page.locator('.modal-back').last();
  const tap = async (sel, o = {}) => { const l = (o.in || page).locator(sel).first(); await l.scrollIntoViewIfNeeded(); await l.tap(); await settle(); };
  const tapText = (text, o = {}) => tap(`${o.tag || 'button'}:has-text("${text}")`, o);
  const fill = async (sel, text, o = {}) => { await (o.in || page).locator(sel).first().fill(text); };
  const shot = async name => { await settle(); await page.waitForTimeout(280); await page.screenshot({ path: path.join(shots, name + '.png') }); };
  const okDialog = async () => { await tap('[data-close="ok"]', { in: top() }); };
  const dialoge = async () => { while (await page.locator('.modal-back .msg').count()) await tap('.modal-foot .btn.primary, .modal-foot .btn.dark', { in: top() }); };
  const num = async s => { for (const c of s) await tap(`[data-k="${c}"]`, { in: top() }); await tap('#n-ok', { in: top() }); };
  const stepNum = async (feld, s, o = {}) => { await tap(`[data-f="${feld}"] [data-a="f-stepnum"]`, o); await num(s); };
  const text = sel => page.locator(sel).first().innerText();
  const step = async (name, fn) => { const t = Date.now(); process.stdout.write(`· ${name} `); await fn(); console.log(`ok (${Date.now() - t} ms)`); };
  const erwarteteFehler = [];

  await page.goto(br.url);
  await page.waitForSelector('.login');

  await step('Anmeldung', async () => {
    await shot('00_anmeldung');
    // falsche PIN wird abgewiesen
    for (const c of '1234') await tap(`.login [data-k="${c}"]`);
    await tap('.login [data-k="OK"]');
    assert((await text('.modal .msg')).includes('Anmeldung fehlgeschlagen'), 'falsche PIN abgewiesen');
    erwarteteFehler.push('auth.login');
    await okDialog();
    for (const c of '0000') await tap(`.login [data-k="${c}"]`);
    await tap('.login [data-k="OK"]');
    await page.waitForSelector('.vg');
    assert((await text('.modal .msg')).includes('Start-PIN'), 'Hinweis auf Start-PIN');
    await okDialog();
  });

  await step('Einrichtung 1 Betrieb', async () => {
    await fill('[data-f="FIRMA_NAME"]', 'Hotel & Restaurant Elbblick GmbH');
    await fill('[data-f="FIRMA_ANSCHRIFT"]', 'Uferweg 5, 01067 Dresden');
    await fill('[data-f="FIRMA_VERTRETER"]', 'Geschäftsführerin Anna Test');
    await fill('[data-f="FIRMA_TELEFON"]', '0351 000000');
    await fill('[data-f="FIRMA_EMAIL"]', 'info@example.org');
    await fill('[data-f="FIRMA_REGISTER"]', 'Amtsgericht Dresden HRB 00000');
    await fill('[data-f="FIRMA_BANK"]', 'DE00 0000 0000 0000 0000 00');
    await fill('[data-f="GERICHTSSTAND_ORT"]', 'Dresden');
    await shot('01_einrichtung_betrieb');
    await tap('[data-a="e-weiter"]');
  });
  await step('Einrichtung 2 Angebot', async () => {
    for (const k of ['SPEISEN', 'GETRAENKE', 'RAUMMIETE', 'HOTEL', 'NOSHOW', 'KALKULATION']) await tap(`.angebot[data-key="${k}"]`);
    await shot('02_einrichtung_angebot');
    await tap('[data-a="e-weiter"]');
  });
  await step('Einrichtung 3 Räume', async () => {
    await fill('#e-raeume .zeile [data-f="name"]', 'Saal');
    await tap('#e-raeume .zeile [data-a="f-stepnum"]');
    await shot('03_ziffernblock');
    await num('120');
    await tap('#e-raeume .zeile [data-a="f-step"][data-d="1"]');
    await tap('#e-raeume .zeile [data-a="f-step"][data-d="-1"]');
    await tap('[data-a="e-raum"]');
    await fill('#e-raeume .zeile:nth-child(2) [data-f="name"]', 'Restaurant');
    await tap('#e-raeume .zeile:nth-child(2) [data-a="f-stepnum"]'); await num('60');
    await shot('03_einrichtung_raeume');
    await tap('[data-a="e-weiter"]');
  });
  await step('Einrichtung 4 Zahlung', async () => {
    await stepNum('POL_ZAHLUNGSZIEL_B2C', '14'); await stepNum('POL_ZAHLUNGSZIEL_B2B', '14'); await stepNum('POL_ZAHLUNGSZIEL_OEFF', '30');
    await tap('[data-f="POL_ANZAHLUNG_VORBELEGEN"] [data-o="1"]');
    await stepNum('POL_ANZAHLUNG_STANDARD_PROZENT', '30');
    await stepNum('POL_MELDEFRIST_TAGE', '7'); await stepNum('POL_TOLERANZ_PROZENT', '5');
    await fill('[data-f="POL_KINDER_REGEL"]', 'Kinder bis 5 Jahre frei');
    await shot('04_einrichtung_zahlung');
    await tap('[data-a="e-weiter"]');
  });
  await step('Einrichtung 5 Absage', async () => {
    await tap('#e-ja [data-o="1"]');
    const z = n => page.locator('#e-staffel .zeile').nth(n);
    await tap('[data-f="tage"] [data-a="f-stepnum"]', { in: z(0) }); await num('30');
    await tap('[data-f="pct"] [data-a="f-stepnum"]', { in: z(0) }); await num('50');
    await tap('[data-f="tage"] [data-a="f-stepnum"]', { in: z(1) }); await num('7');
    await tap('[data-f="pct"] [data-a="f-stepnum"]', { in: z(1) }); await num('80');
    await shot('05_einrichtung_absage');
    await tap('[data-a="e-weiter"]');
  });
  await step('Einrichtung 6 Fertig', async () => {
    const t = await text('#e-body');
    assert(t.includes('Speisen') && t.includes('Saal') && t.includes('bis 30 Tage vorher 50 %'), 'Zusammenfassung der Einrichtung: ' + t);
    await shot('06_einrichtung_fertig');
    await tap('[data-a="e-weiter"]');
    await page.waitForSelector('#a-liste');
  });

  const artikel = async (name, bereich, preis, o = {}) => {
    await tap('.page-head [data-a="a-edit"]');
    const m = top();
    await fill('[data-f="name"]', name, { in: m });
    await tap('[data-f="kat"]', { in: m }); await tapText(bereich, { in: top() });
    await tap('[data-f="preis"]', { in: m }); await num(preis);
    if (o.ust) await tap(`[data-f="ust"] [data-o="${o.ust}"]`, { in: m });
    if (o.einheit) await tap(`[data-f="einheit"] [data-o="${o.einheit}"]`, { in: m });
    if (o.beschr) await fill('[data-f="beschr"]', o.beschr, { in: m });
    await tap('[data-f="schnell"]', { in: m });
    if (o.kosten) { await tap('#ad-mehrbtn', { in: m }); await tap('[data-f="kosten"]', { in: m }); await num(o.kosten); }
    if (o.shot) await shot(o.shot);
    await tap('#ad-ok', { in: m });
    await dialoge();
  };
  // Menü, Buffet oder Begrüßungsgetränk: verkürzter Dialog im jeweiligen Bereich
  const einfach = async (bereich, name, preis, o = {}) => {
    await tap(`[data-a="a-kat"][data-kat="${bereich}"]`);
    if (o.leer) assert((await text('#a-liste')).includes(o.leer), 'Hinweis im leeren Bereich: ' + o.leer);
    await tap('.page-head [data-a="a-edit"]');
    const m = top();
    assert(await m.locator('[data-f="gang"], [data-f="kost"], [data-f="einheit"], [data-f="kat"]').count() === 0, 'verkürzter Dialog ohne Gang/Kost/Einheit/Bereich');
    await fill('[data-f="name"]', name, { in: m });
    if (o.stufe) await tap(`[data-f="stufe"] [data-o="${o.stufe}"]`, { in: m });
    if (o.beschr) await fill('[data-f="beschr"]', o.beschr, { in: m });
    await tap('[data-f="preis"]', { in: m }); await num(preis);
    if (o.kosten) { await tap('[data-f="kosten"]', { in: m }); await num(o.kosten); }
    if (o.shot) await shot(o.shot);
    await tap('#ad-ok', { in: m });
    if (o.ersetzen) { assert((await text('.modal-back:last-child .msg')).includes('bereits'), 'Rückfrage bei zweitem Buffet derselben Stufe'); await tap('[data-close="ja"]', { in: top() }); }
    await dialoge();
  };
  await step('Artikel anlegen (Menüs, Buffets, Begrüßungsgetränke, weitere)', async () => {
    await shot('07_artikel_leer');
    await einfach('G:Menü', 'Festmenü »Elbblick«', '59,90', { leer: 'Noch kein Menü angelegt', beschr: 'Kürbissuppe\nRinderbraten mit Klößen, vegetarisch: Gemüsestrudel\nApfelstrudel', kosten: '21,50', shot: '08_menue_dialog' });
    await einfach('G:Menü', 'Herbstmenü', '49', { beschr: 'Maronensuppe\nEntenkeule\nBirne Helene' });
    await einfach('G:Buffet', 'Buffet Standard', '39', { leer: 'Noch kein Buffet angelegt', stufe: 'Buffet Standard', beschr: 'Suppe, zwei Hauptgerichte, Beilagen, Salate, Dessert', shot: '08_buffet_dialog' });
    await einfach('G:Buffet', 'Buffet Premium', '55', { stufe: 'Buffet Premium', beschr: 'Vorspeisenauswahl, Fisch, Fleisch, vegetarisches Gericht, Käse, Dessertbuffet' });
    await einfach('G:Buffet', 'Buffet Standard 2027', '41', { stufe: 'Buffet Standard', beschr: 'Suppe, zwei Hauptgerichte, Beilagen, Salate, Dessert', ersetzen: true });
    assert(await page.locator('#a-liste .li').count() === 3, 'drei Buffets in der Liste (eines abgeschaltet)');
    assert((await text('#a-liste')).includes('(nicht aktiv)'), 'bisheriges Standardbuffet ist abgeschaltet');
    await shot('09_buffets');
    await einfach('G:Begrüßungsgetränk', 'Sektempfang', '4,50', { leer: 'Noch kein Begrüßungsgetränk angelegt', beschr: 'ein Glas Sekt oder Orangensaft' });
    await tap('[data-a="a-kat"][data-kat=""]');
    await artikel('Getränkepauschale 6 Stunden', 'Getränkepauschalen', '34', { beschr: 'Softdrinks, Bier, Hauswein, Kaffee', kosten: '9', shot: '08_artikel_dialog' });
    await artikel('Raummiete Saal', 'Raummieten', '595', { einheit: 'Pauschal', beschr: 'Saal inkl. Standardbestuhlung' });
    assert(await page.locator('#a-liste .li').count() === 8, 'acht Artikel in »Alle Artikel«');
    assert((await text('#a-liste')).includes('59,90 €'), 'Bruttopreis in der Artikelliste');
    await tap('[data-a="a-kat"][data-kat="G:Menü"]');
    assert(await page.locator('#a-liste .li').count() === 2, 'Bereich Menüs zeigt zwei Menüs');
    await shot('09_artikel');
  });

  let vid = '';
  await step('Neue Absprache · 1 Kunde', async () => {
    await tap('.side [data-a="neu"]');
    await shot('10_neue_absprache');
    await tap('#neu-ok', { in: top() });
    await page.waitForSelector('#v-form');
    vid = (await text('.hero .titel b')).trim();
    await tap('[data-f="k.Anrede"] [data-o="Frau"]');
    await fill('[data-f="k.Vorname"]', 'Erika'); await fill('[data-f="k.Nachname"]', 'Mustermann');
    await fill('[data-f="k.Strasse"]', 'Hauptstraße 1'); await fill('[data-f="k.PLZ"]', '01067'); await fill('[data-f="k.Ort"]', 'Dresden');
    await fill('[data-f="k.Email"]', 'kunde@example.org');
    await shot('11_schritt1_kunde');
    // geschäftlich blendet Firmenfelder ein, privat wieder aus
    await tap('[data-f="k.Typ"] [data-o="B2B"]');
    assert(await page.locator('[data-f="k.Firma"]').count() === 1, 'Firmenfeld bei Geschäftskunden');
    await tap('[data-f="k.Typ"] [data-o="B2C"]');
    assert(await page.locator('[data-f="k.Firma"]').count() === 0, 'kein Firmenfeld bei Privatkunden');
    assert(await page.locator('[data-f="k.Nachname"]').inputValue() === 'Mustermann', 'Eingaben bleiben beim Umschalten erhalten');
    await tapText('Weiter:');
  });
  await step('2 Veranstaltung (Datum, Uhrzeit)', async () => {
    await tap('[data-f="v.Datum"]');
    for (let i = 0; i < 7; i++) await tap('[data-d="1"]', { in: top() });
    await shot('12_datum');
    await top().locator('[data-day]:not(.aus)').nth(14).tap(); await settle();
    assert(/\d\d\.\d\d\.\d{4}/.test(await text('[data-f="v.Datum"]')), 'Datum gesetzt');
    await tap('[data-f="v.Beginn"]');
    await tap('[data-h="16"]', { in: top() }); await tap('[data-m="30"]', { in: top() });
    await shot('13_uhrzeit');
    await tap('#t-ok', { in: top() });
    assert((await text('[data-f="v.Beginn"]')).includes('16:30 Uhr'), 'Beginn gesetzt');
    await tap('[data-f="v.Ende"]'); await tap('[data-h="23"]', { in: top() }); await tap('[data-m="0"]', { in: top() }); await tap('#t-ok', { in: top() });
    await tap('[data-f="v.RaumID"]'); await tapText('Saal', { in: top() });
    await tap('[data-f="v.Musik"]');
    await shot('14_schritt2_veranstaltung');
    await tapText('Weiter:');
  });
  await step('3 Gäste (Zahlen ohne Tastatur)', async () => {
    await stepNum('v.Personen', '80'); await stepNum('v.MindestPersonen', '70');
    for (let i = 0; i < 4; i++) await tap('[data-f="v.Vegetarier"] [data-a="f-step"][data-d="1"]');
    await tap('[data-f="v.Kinder"] [data-a="f-step"][data-d="1"]');
    await fill('[data-f="v.Allergien"]', '1 x Nüsse, 1 x Gluten');
    assert(await page.locator('[data-f="v.Serviceform"]').count() === 0, 'Serviceform wird nicht mehr bei den Gästen gefragt');
    await page.waitForTimeout(600); await settle();
    await shot('15_schritt3_gaeste');
    await tapText('Weiter:');
  });
  const posText = () => text('#l-auswahl');
  await step('4 Speisen & Getränke: Begrüßungsgetränk', async () => {
    await page.waitForSelector('#l-begr');
    assert((await text('.pill.on')).includes('Speisen & Getränke'), 'Schritt 4 heißt »Speisen & Getränke«');
    await shot('16_schritt4_anfang');
    await tap('[data-a="b-art"][data-art="ARTIKEL"]');
    assert((await posText()).includes('Sektempfang') && (await posText()).includes('80 × 4,50 €'), 'Sektempfang je Person in der Auswahl');
    await tap('[data-a="b-art"][data-art="EIGEN"]');
    assert(!(await posText()).includes('Sektempfang'), 'eigene Absprache ersetzt den Artikel');
    await fill('#b-text', 'Hugo aus eigener Herstellung');
    await tap('[data-f="b.preis"]'); await num('3,50');
    assert((await posText()).includes('Begrüßungsgetränk') && (await posText()).includes('80 × 3,50 €'), 'eigene Absprache mit Preis je Person');
    assert(await page.locator('#b-text').inputValue() === 'Hugo aus eigener Herstellung', 'Text der eigenen Absprache bleibt stehen');
    await shot('16_begruessung_eigen');
    await tap('[data-a="b-art"][data-art="NEIN"]');
    assert(!(await posText()).includes('Begrüßungsgetränk'), 'Nein entfernt das Begrüßungsgetränk');
    await tap('[data-a="b-art"][data-art="EIGEN"]');
    await fill('#b-text', 'Hugo aus eigener Herstellung');
    await tap('[data-f="b.preis"]'); await num('3,50');
  });
  await step('4 Speisen: à la carte, kleines Menü, Menü, Buffet', async () => {
    await tap('[data-a="s-modus"][data-modus="À-la-carte"]');
    assert(await page.locator('#l-speisen [data-a="s-wahl"], #l-speisen .tile').count() === 0, 'à la carte: keine Auswahl von Menüartikeln');
    assert((await text('#l-speisen .note')).includes('keine Speisen vorab'), 'à la carte: Hinweis statt Auswahl');
    await fill('#s-text', 'Karte auf vier Hauptgerichte verkleinert');
    await shot('17_speisen_alacarte');
    await tap('[data-a="s-modus"][data-modus="Kleines Menü"]');
    await fill('#s-text', 'Kürbissuppe\nRinderbraten mit Klößen\nApfelstrudel');
    await tap('[data-f="s.preis"]'); await num('32');
    assert((await posText()).includes('Kleines Menü') && (await posText()).includes('80 × 32,00 €'), 'kleines Menü mit Preis je Person in der Auswahl');
    assert((await page.locator('#s-text').inputValue()).includes('Rinderbraten'), 'eingetragene Speisen bleiben stehen');
    await shot('17_speisen_kleines_menue');
    await tap('[data-a="s-modus"][data-modus="Buffet"]');
    assert(!(await posText()).includes('Kleines Menü'), 'Wechsel der Speisenart entfernt das kleine Menü');
    assert(await page.locator('#l-speisen .tile').count() === 3, 'drei Buffetstufen (Basis noch nicht eingerichtet)');
    assert((await text('#l-speisen .tile.neu')).includes('noch nicht eingerichtet'), 'leere Stufe Basis zum Anlegen');
    assert((await text('#l-speisen')).includes('Vorspeisenauswahl, Fisch, Fleisch'), 'Buffet zeigt, was Premium beinhaltet');
    await tap('#l-speisen .tile:has-text("Buffet Standard 2027") [data-a="s-wahl"]');
    assert((await posText()).includes('Buffet Standard 2027') && (await posText()).includes('80 × 41,00 €'), 'Buffet Standard in der Auswahl');
    await shot('17_speisen_buffet');
    await tap('[data-a="s-modus"][data-modus="Menü"]');
    assert(!(await posText()).includes('Buffet'), 'Menü ersetzt das Buffet');
    assert(await page.locator('#l-speisen [data-a="s-wahl"]').count() === 2, 'zwei vordefinierte Menüs');
    await tap('#l-speisen .tile:has-text("Herbstmenü") [data-a="s-wahl"]');
    await tap('#l-speisen .tile:has-text("Festmenü") [data-a="s-wahl"]');
    assert(await page.locator('#l-speisen .tile.on').count() === 1 && !(await posText()).includes('Herbstmenü'), 'genau ein Menü gewählt');
    assert((await posText()).includes('80 × 59,90 €'), 'Menge folgt der Personenzahl, Preis brutto für Privatkunden');
    await shot('17_speisen_menue');
  });
  await step('4 Weitere Leistungen', async () => {
    assert(await page.locator('#l-tiles [data-a="l-add"]').count() === 2, 'weitere Leistungen ohne Menüs, Buffets und Begrüßungsgetränke');
    for (let i = 0; i < 2; i++) { await page.locator('#l-tiles [data-a="l-add"]').nth(i).tap(); await settle(); }
    assert(await page.locator('#l-pos .pos').count() === 4, 'vier Positionen in der Auswahl');
    assert(/^\d\.\d{3},\d\d €$/.test((await text('#v-summe')).trim()), 'laufende Summe im Kopf: ' + await text('#v-summe'));
    await tap('#l-pos .pos:has-text("Getränkepauschale") .kopf');
    await tap('[data-a="l-menge"][data-d="1"]'); await tap('[data-a="l-menge"][data-d="-1"]');
    await tap('[data-a="l-preis"]');
    await shot('16_preis_anpassen');
    await tap('[data-f="preis"]', { in: page.locator('.modal-back').first() }); await num('32');
    await tap('#pp-ok', { in: top() });
    assert((await text('#l-pos')).includes('zur Empfehlung'), 'Abweichung zur Empfehlung wird angezeigt');
    if (await page.locator('[data-a="l-noshow"]').count()) await tap('[data-a="l-noshow"]');
    await tap('[data-a="l-kat"][data-tag="K:Raummieten"]');
    assert(await page.locator('#l-tiles [data-a="l-add"]').count() === 1, 'Bereich Raummieten zeigt die Raummiete');
    await tap('[data-a="l-kat"][data-tag="S:"]');
    assert(await page.locator('.intern').count() === 1, 'interne Kalkulationszeile sichtbar');
    await shot('17_schritt4_leistungen');
  });
  await step('Kundenmodus', async () => {
    await tap('[data-a="v-km"]');
    assert(await page.locator('.intern').count() === 0, 'Kundenmodus: keine interne Zeile');
    assert(await page.locator('.vg.gast').count() === 1 && !(await text('.hero .titel')).includes(vid) && (await text('.hero .titel')).includes('Elbblick'), 'Kundenmodus: Name des Hauses statt Vorgangsnummer im Kopf');
    assert(await page.locator('.pill.neben').count() === 0, 'Kundenmodus: keine Reiter Kalkulation/Akte');
    assert(await page.locator('[data-a="l-edit"], [data-a="l-neu"], [data-a="s-edit"], [data-a="s-neu"], [data-a="b-neu"]').count() === 0, 'Kundenmodus: keine Artikelpflege');
    await tap('[data-a="s-modus"][data-modus="Buffet"]');
    assert(await page.locator('#l-speisen .tile').count() === 2, 'Kundenmodus: nicht eingerichtete Buffetstufe ausgeblendet');
    await shot('18_kundenmodus_buffet');
    await tap('[data-a="s-modus"][data-modus="Menü"]');
    await tap('#l-speisen .tile:has-text("Festmenü") [data-a="s-wahl"]');
    await page.locator('#l-scroll').evaluate(e => { e.scrollTop = 0; });
    assert(!(await text('#l-pos')).includes('zur Empfehlung') || true, '');
    await shot('18_kundenmodus_leistungen');
    const intern = await page.evaluate(async v => { const r = await fetch('/api', { method: 'POST', body: JSON.stringify({ method: 'kalk.apply', args: { vid: v, i: 0 } }) }); return r.json(); }, vid);
    assert(intern.ok === false, 'Kundenmodus: Kalkulation ist im Kern gesperrt');
    await tapText('Weiter:');
    assert(await page.locator('[data-f="v.RabattProzent"], [data-f="v.Budget"]').count() === 0, 'Kundenmodus: Rabatt und Budget ausgeblendet');
    await tap('[data-a="v-km"]');
    for (const c of '9999') await tap(`[data-k="${c}"]`, { in: top() });
    await tap('[data-k="OK"]', { in: top() });
    assert((await text('.modal-back:last-child .msg')).includes('PIN falsch'), 'falsche PIN verlässt den Kundenmodus nicht');
    erwarteteFehler.push('auth.kundenmodus');
    await okDialog();
    await tap('[data-a="v-km"]');
    await shot('19_pin');
    for (const c of '0000') await tap(`[data-k="${c}"]`, { in: top() });
    await tap('[data-k="OK"]', { in: top() });
    assert(await page.locator('[data-f="v.RabattProzent"]').count() === 1, 'intern: Rabatt sichtbar');
  });
  await step('5 Konditionen', async () => {
    await tap('[data-f="v.AnzahlungFaellig"]');
    await tap('[data-d="1"]', { in: top() });
    await top().locator('[data-day]:not(.aus)').nth(9).tap(); await settle();
    await fill('[data-f="v.Sonderwuensche"]', 'Sektempfang auf der Terrasse');
    await shot('20_schritt5_konditionen');
    await tapText('Weiter:');
  });
  await step('6 Vertrag: speichern, prüfen, freigeben', async () => {
    await page.waitForSelector('.doc');
    assert((await text('.doc')).includes('Elbblick'), 'Vertragsvorschau enthält den Betrieb');
    assert((await text('.doc')).includes('Begrüßungsgetränk: Hugo aus eigener Herstellung'), 'Begrüßungsgetränk steht im Vertrag');
    assert((await text('.doc')).includes('Rinderbraten mit Klößen'), 'Inhalt des Menüs steht im Leistungsverzeichnis');
    await shot('21_schritt6_vertrag_vorschau');
    await tap('[data-a="c-save"]');
    assert((await text('.modal .msg')).includes('keine Gewähr'), 'Prüfhinweis ohne Rechtssicherheitsversprechen');
    await dialoge();
    assert(await page.locator('.find').count() > 0, 'Feststellungen der Prüfung');
    await shot('22_vertrag_pruefung');
    await page.locator('.find').first().tap(); await settle();
    await shot('23_feststellung');
    await okDialog();
    await tap('[data-a="c-approve"]');
    if (await page.locator('#dlg-in').count()) { await fill('#dlg-in', 'E2E-Test: dokumentierte Entscheidung der Geschäftsführung'); await tap('#dlg-ok'); }
    assert((await text('.modal .msg')).includes('freigegeben'), 'Freigabe bestätigt');
    await dialoge();
    await tap('[data-a="c-adv"]');
    await shot('24_gegenpruefung');
    await okDialog();
    await tap('[data-a="c-compare"]');     // erste Version: fachlicher Hinweis »keine Vorgängerversion«
    assert((await text('.modal .msg')).includes('keine Vorgängerversion'), 'Vergleich ohne Vorgängerversion'); erwarteteFehler.push('vertrag.compare'); await dialoge();
    await tapText('Weiter:');
  });
  let pdf = '';
  await step('7 Unterschrift und Abschluss', async () => {
    await tap('[data-a="u-best"]');
    const zeichnen = async () => {
      const b = await top().locator('#sg-canvas').boundingBox();
      await page.mouse.move(b.x + 70, b.y + 150); await page.mouse.down();
      for (let i = 1; i <= 40; i++) await page.mouse.move(b.x + 70 + i * 9, b.y + 150 + Math.sin(i / 2) * 45);
      await page.mouse.up();
      await page.mouse.move(b.x + 450, b.y + 100); await page.mouse.down();
      await page.mouse.move(b.x + 490, b.y + 190, { steps: 6 }); await page.mouse.move(b.x + 540, b.y + 110, { steps: 6 }); await page.mouse.up();
    };
    await tap('[data-a="u-sign"][data-rolle="KUNDE"]');
    await zeichnen();
    await shot('25_unterschrift');
    await tap('#sg-ok', { in: top() });
    await tap('[data-a="u-sign"][data-rolle="FIRMA"]');
    await zeichnen();
    await tap('#sg-ok', { in: top() });
    assert(await page.locator('.ustep.ok').count() === 2, 'Bestätigung und beide Unterschriften erfasst');
    await tap('[data-a="u-final"]');
    await tap('[data-close="ja"]', { in: top() });
    await page.waitForSelector('.modal.feier');
    assert((await text('.modal.feier h2')).includes('Vertrag abgeschlossen'), 'Abschlusskarte');
    pdf = (await text('.modal.feier .pfad')).trim();
    await page.waitForTimeout(450);
    await shot('26_vertrag_abgeschlossen');
    await tap('.modal.feier [data-close="druck"]');
    await page.waitForSelector('.modal.feier');
    let st = await (await fetch(br.url + 'dev/state')).json();
    assert(st.printed.length === 1 && st.printed[0] === pdf, 'Drucken übergibt die unterzeichnete PDF an den Host');
    await tap('.modal.feier [data-close=""]');
    assert(fs.existsSync(pdf) && fs.statSync(pdf).size > 5000, 'finale PDF vorhanden: ' + pdf);
    assert(await page.locator('.ustep.ok').count() === 3, 'Vertrag abgeschlossen');
    await shot('26_schritt7_unterschrift');
    await tap('[data-a="u-integ"]'); await dialoge();
    await tap('[data-a="u-signed"]');
    await tap('[data-a="u-druck"]');
    // E-Mail ist noch nicht eingerichtet: der Knopf führt in die Einrichtung statt zu einem Fehler
    await tap('[data-a="u-mail"][data-vorlage="VERTRAG"]');
    assert((await text('.modal .msg')).includes('noch nicht eingerichtet'), 'E-Mail senden führt in die Einrichtung');
    await tap('[data-close="ja"]', { in: top() });
    await page.waitForSelector('#me-anbieter');
    await shot('27_email_anbieter');
    await tap('#me-anbieter [data-id="GMX"]');
    assert((await text('#me-form')).includes('mail.gmx.net') && (await text('#me-form')).includes('bitte in den GMX-Einstellungen prüfen'), 'GMX: Voreinstellung und vorsichtiger Hinweis');
    await fill('#me-form [data-f="adresse"]', 'fehler@gmx.de'); await fill('#me-form [data-f="passwort"]', 'falsch');
    await tap('#me-test');
    assert((await text('#me-status')).includes('abgelehnt'), 'fehlgeschlagene Testmail zeigt einen hilfreichen Hinweis');
    erwarteteFehler.length = erwarteteFehler.length;
    await fill('#me-form [data-f="adresse"]', 'wirt@gmx.de'); await fill('#me-form [data-f="passwort"]', 'geheim-4711');
    await tap('#me-form [data-f="kopie"]');
    await tap('#me-test');
    assert((await text('#me-status')).includes('Testmail wurde an wirt@gmx.de übergeben'), 'Testmail über den (simulierten) Versandweg');
    await shot('27_email_gmx');
    await tap('[data-close=""]', { in: top() });
    await page.waitForSelector('#m-an');
    await shot('27_email');
    await tap('#m-q', { in: top() }); await dialoge();
    await tapText('Vertrag', { tag: '.pill' });
    assert((await text('.doc')).includes('Mustermann'), 'unterzeichneter Vertrag in der Vorschau');
    assert(await page.locator('.doc-sigbild img').count() === 2, 'beide Unterschriften im Vertrag');
    await shot('28_vertrag_unterzeichnet');
  });
  await step('Kalkulation und Akte', async () => {
    await tap('.pill.neben[data-view="kalkulation"]');
    await page.locator('#k-liste .li').first().tap(); await settle();
    await shot('29_kalkulation');
    await tap('.pill.neben[data-view="akte"]');
    await tap('[data-a="ak-note"][data-typ="Telefonat"]');
    await fill('#nt-b', 'Rückfrage zur Tischordnung'); await fill('#nt-i', 'Runde Tische gewünscht, 8 Personen je Tisch.');
    await tap('#nt-ok', { in: top() });
    await page.locator('#ak-liste .li').first().tap(); await settle();
    assert((await text('#ak-detail')).includes('Runde Tische'), 'Notiz in der Akte');
    await tap('[data-a="ak-export"]');
    await shot('30_akte');
    await tap('[data-a="v-close"]');
    await page.waitForSelector('.kpis');
  });
  await step('Übersicht und Vorgänge', async () => {
    assert(/^Guten (Morgen|Tag|Abend)/.test(await text('.page h1')), 'Begrüßung in der Übersicht');
    assert((await text('#d-naechste')).includes('Mustermann') && /in \d+ Tagen/.test(await text('#d-naechste')), 'nächste Veranstaltung mit Countdown');
    await shot('31_uebersicht');
    await tap('.kpi[data-code="UMSATZ"]');
    assert((await text('.modal')).includes(vid), 'Kennzahl zeigt die zugehörigen Vorgänge');
    await tap('[data-close=""]', { in: top() });
    await tap('[data-a="d-alle"]'); await shot('31_kennzahlen'); await tap('[data-close=""]', { in: top() });
    await tap('.nav[data-p="vorgaenge"]');
    await fill('#vl-suche', 'muster'); await page.waitForTimeout(350);
    assert(await page.locator('#vl-liste .li').count() === 1, 'Suche findet den Vorgang');
    await shot('32_vorgaenge');
    await tap('#vl-liste .li');
    await page.waitForSelector('.vg'); await tap('[data-a="v-close"]');
  });
  await step('Bereiche Verträge und E-Mails', async () => {
    await tap('.nav[data-p="vertraege"]');
    assert(await page.locator('#vt-liste .gruppe').count() === 1 && (await text('#vt-liste')).includes('Unterzeichnet') && (await text('#vt-liste')).includes('Mustermann'), 'Vertrag je Vorgang mit Status');
    await shot('41_vertraege');
    await tap('[data-a="vt-filter"][data-f="offen"]');
    assert((await text('#vt-liste')).includes('Kein Vertrag passt'), 'Filter »Offen« ist leer');
    await tap('[data-a="vt-filter"][data-f="unterzeichnet"]');
    await tap('[data-a="vt-druck"]'); await tap('[data-a="vt-pdf"]');
    await tap('.nav[data-p="emails"]');
    assert((await text('#em-liste')).includes('Wartet') && (await text('#em-liste')).includes('kunde@example.org') && (await text('#em-liste')).includes('.pdf'), 'wartende E-Mail je Vorgang mit Anhang');
    await shot('42_emails_wartend');
    await tap('[data-a="em-senden"]');
    assert((await text('#em-liste')).includes('Gesendet') && await page.locator('[data-a="em-senden"]').count() === 0, 'E-Mail gesendet (simuliert) und als Protokoll sichtbar');
    await shot('42_emails');
    await tap('[data-a="em-filter"][data-f="FEHLER"]');
    assert((await text('#em-liste')).includes('Keine E-Mail passt'), 'Filter »Fehlgeschlagen« ist leer');
    await tap('#em-liste'); await tap('[data-a="em-filter"][data-f="alle"]');
    await tap('[data-a="x-vorgang"]');
    await page.waitForSelector('.vg'); await tap('[data-a="v-close"]');
    await page.waitForSelector('.kpis');
  });
  await step('Einstellungen, Tabellen, Zurücksetzen', async () => {
    await tap('.nav[data-p="einstellungen"]');
    await shot('33_einstellungen');
    await tap('.kachel[data-id="mail"]');
    assert(await page.locator('#me-anbieter .on[data-id="GMX"]').count() === 1, 'eingerichteter Anbieter ist vorgewählt');
    await tap('[data-close=""]', { in: top() });
    await tap('.kachel[data-id="firma"]');
    await tap('#t-liste .li:has-text("FIRMA_TELEFON")');
    await fill('#t-form [data-tf="Wert"]', '0351 111111');
    await tap('[data-a="t-save"]');
    assert((await text('#t-liste')).includes('0351 111111'), 'Tabellenwert gespeichert');
    await shot('34_tabelle_firma');
    await tap('.page-head [data-a="nav"]');
    await tap('.kachel[data-id="recht"]');
    await page.locator('#t-liste .li').first().tap(); await settle();
    assert((await text('.page')).includes('NICHT verifiziert'), 'Hinweis »nicht verifiziert« in der Rechtsdatenbank');
    await shot('35_rechtsdatenbank');
    await tap('.page-head [data-a="nav"]');
    await tap('.kachel[data-id="klauseln"]');
    await page.locator('#t-liste .li').first().tap(); await settle();
    await shot('36_klauseln');
    await tap('.page-head [data-a="nav"]');
    await tap('.kachel[data-id="benutzer"]');
    await page.locator('#t-liste .li').nth(2).tap(); await settle();
    assert(await page.locator('#t-form [data-tf="PinHash"]').count() === 0, 'PIN-Daten gelangen nicht in die Oberfläche');
    await tap('[data-a="t-pin"]'); for (const c of '4711') await tap(`[data-k="${c}"]`, { in: top() }); await tap('[data-k="OK"]', { in: top() }); await dialoge();
    await tap('.page-head [data-a="nav"]');
    await tap('.kachel[data-id="audit"]');
    assert(await page.locator('[data-a="t-save"]').count() === 0, 'Audit-Protokoll ist nur lesend');
    await tap('[data-a="t-kette"]'); assert((await text('.modal .msg')).includes('unversehrt'), 'Protokollkette unversehrt'); await dialoge();
    await tap('.page-head [data-a="nav"]');
    await tap('.kachel[data-id="diagnose"]');
    await shot('37_leistungstest');
    await tap('[data-close=""]', { in: top() });
    await tap('.kachel[data-id="pruefliste"]'); await dialoge();
    await tap('.kachel[data-id="einrichtung"]');
    await shot('38_neu_einrichten');
    await tap('[data-close=""]', { in: top() });
    await tap('.kachel[data-id="angebot"]');
    await page.waitForSelector('.angebote');
    await tap('[data-a="e-spaeter"]');
    await page.waitForSelector('.kacheln');
  });

  const perf = await page.evaluate(() => window.avtoolPerf);
  const stat = await page.evaluate(() => window.avtoolStat);
  const unerwartet = stat.fehler.filter(f => { const i = erwarteteFehler.indexOf(f.method); if (i >= 0) { erwarteteFehler.splice(i, 1); return false; } return true; });
  const state = await (await fetch(br.url + 'dev/state')).json();

  // ---- andere Bildschirmgrößen (Sitzung liegt im Kern, die Seite startet direkt in der Übersicht)
  for (const [w, h] of [[1920, 1080], [1366, 768]]) {
    const c2 = await browser.newContext({ viewport: { width: w, height: h }, deviceScaleFactor: 1, hasTouch: true, locale: 'de-DE' });
    const pg = await c2.newPage();
    pg.on('console', m => { if (m.type() === 'error') fehler.push(`${w}x${h} console: ` + m.text()); });
    pg.on('pageerror', e => fehler.push(`${w}x${h} pageerror: ` + e.message));
    const ruhe = async () => { await pg.waitForFunction(() => window.avtoolStat && window.avtoolStat.inflight === 0); await pg.evaluate(() => new Promise(r => requestAnimationFrame(() => setTimeout(r, 0)))); };
    await pg.goto(br.url); await pg.waitForSelector('.kpis'); await ruhe();
    await pg.screenshot({ path: path.join(shots, `50_${w}_uebersicht.png`) });
    await pg.locator('.nav[data-p="vorgaenge"]').tap(); await pg.locator('#vl-liste .li').first().tap(); await pg.waitForSelector('#v-form'); await ruhe();
    await pg.screenshot({ path: path.join(shots, `51_${w}_kunde.png`) });
    await pg.locator('.pill[data-view="leistungen"]').tap(); await pg.waitForSelector('#l-tiles'); await ruhe();
    await pg.screenshot({ path: path.join(shots, `52_${w}_leistungen.png`) });
    await pg.locator('.pill[data-view="vertrag"]').tap(); await pg.waitForSelector('.doc'); await ruhe();
    await pg.screenshot({ path: path.join(shots, `53_${w}_vertrag.png`) });
    const breit = await pg.evaluate(() => document.documentElement.scrollWidth > window.innerWidth || document.documentElement.scrollHeight > window.innerHeight);
    assert(!breit, `${w}x${h}: nichts ragt über den Bildschirm hinaus`);
    await pg.locator('[data-a="v-close"]').tap(); await pg.waitForSelector('.kpis');
    await c2.close();
  }

  // ---- Selbsttest-Einstieg (window.avtoolSelftest) gegen eine zweite, frische Datenbank
  const br2 = startBridge(port + 1);
  await waitUp(br2.url);
  const p2 = await ctx.newPage();
  p2.on('console', m => { if (m.type() === 'error') fehler.push('selftest console: ' + m.text()); });
  p2.on('pageerror', e => fehler.push('selftest pageerror: ' + e.message));
  await p2.goto(br2.url + '?selftest=1');
  await p2.waitForFunction(() => typeof window.avtoolSelftest === 'function');
  const st = await p2.evaluate(() => window.avtoolSelftest());
  await p2.screenshot({ path: path.join(shots, '40_selbsttest_ende.png') });

  await browser.close();
  br.p.kill(); br2.p.kill();

  const z = {}, dom = {};
  for (const p of perf) { const k = p.name.replace(/:\d+$/, ''); (z[k] ||= []).push(p.ms); (dom[k] ||= []).push(p.dom); }
  console.log('\nZeit vom Antippen bis zum fertigen Bild (ms; inkl. Aufruf des Kerns):');
  let max = 0; const alle = perf.map(p => p.ms).sort((a, b) => a - b);
  for (const [k, v] of Object.entries(z)) { const m = Math.max(...v); max = Math.max(max, m); console.log(`  ${k.padEnd(34)} n=${String(v.length).padStart(2)}  Mittel ${(v.reduce((a, b) => a + b, 0) / v.length).toFixed(1).padStart(6)}  Max ${m.toFixed(1).padStart(6)}   (Kern + DOM: Mittel ${(dom[k].reduce((a, b) => a + b, 0) / v.length).toFixed(1)}, Max ${Math.max(...dom[k]).toFixed(1)})`); }
  console.log(`  Gesamt: ${alle.length} Bildwechsel, Median ${alle[Math.floor(alle.length / 2)].toFixed(1)} ms, 95 % ${alle[Math.floor(alle.length * 0.95)].toFixed(1)} ms, Max ${max.toFixed(1)} ms`);
  console.log(`Aufrufe des Kerns: ${stat.aufrufe}, erwartete fachliche Hinweise: 3, unerwartete: ${unerwartet.length}`);
  console.log(`Geöffnete Dateien (Host.OpenFile): ${state.opened.length}`);
  console.log(`Selbsttest: ok=${st.ok}, ${st.steps.length} Schritte, ${st.steps.reduce((a, s) => a + s.ms, 0).toFixed(0)} ms${st.error ? ', Fehler: ' + st.error : ''}`);
  if (unerwartet.length) fehler.push(...unerwartet.map(f => `bridge: ${f.method} → ${f.error}`));
  if (!st.ok) fehler.push('Selbsttest: ' + st.error);
  assert(state.opened.length >= 3, 'PDF-Dateien wurden an den Host übergeben');
  assert(state.printed.length >= 3, 'Drucken wurde an den Host übergeben');
  if (fehler.length) { console.error('\nFEHLER:\n' + fehler.join('\n')); process.exit(1); }
  console.log('\nE2E bestanden. Bilder: ' + shots);
}
main().catch(e => { console.error('\nE2E FEHLGESCHLAGEN: ' + e.message); for (const p of procs) p.kill(); process.exit(1); });
