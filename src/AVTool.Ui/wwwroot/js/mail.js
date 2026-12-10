// E-Mail einrichten: Anbieter antippen, Adresse und Passwort eintragen, Testmail senden.
// Das Passwort wird nur an den Kern übergeben (Schlüsselspeicher des Betriebssystems) und nie wieder angezeigt.
import { call } from './bridge.js';
import { $, $$, html, icon, guard, modal } from './ui.js';
import { field, collect } from './form.js';

/** Öffnet den Dialog. Rückgabe: true, wenn die E-Mail danach eingerichtet ist. */
export async function mailEinrichten() {
  let d = await call('mail.setup.get');
  let wahl = d.aktuell || '';
  await modal({
    title: 'E-Mail einrichten', width: 900,
    body: html`<div class="flabel" style="margin-bottom:8px">Über welchen Anbieter senden Sie?</div>
      <div class="anbieter" id="me-anbieter">${d.anbieter.map(a => html`<button data-id="${a.id}">${a.titel}</button>`)}</div>
      <div id="me-form"></div><div id="me-status"></div>`,
    foot: html`<button class="btn ghost left" data-close="">Schließen</button><button class="btn" id="me-save">Speichern</button><button class="btn primary" id="me-test" style="min-width:250px">${icon('mail')} Speichern und Testmail senden</button>`,
    setup(el) {
      const status = (art, text) => { $('#me-status', el).innerHTML = text ? html`<div class="status ${art}">${icon(art === 'ok' ? 'check' : art === 'fehler' ? 'x' : 'info')}<span>${text}</span></div>` : ''; };
      const zeigen = () => {
        for (const b of $$('#me-anbieter button', el)) b.classList.toggle('on', b.dataset.id === wahl);
        const a = d.anbieter.find(x => x.id === wahl);
        $('#me-save', el).disabled = $('#me-test', el).disabled = !a;
        if (!a) { $('#me-form', el).innerHTML = html`<div class="hint" style="margin-top:14px">Bitte oben Ihren Anbieter antippen.</div>`; return; }
        const gleich = d.aktuell === a.id;
        const outlook = a.id === 'OUTLOOK';
        $('#me-form', el).innerHTML = html`<div class="fgrid" style="margin-top:14px">
          <div class="field s6"><label>${outlook ? 'Ihre E-Mail-Adresse (für Testmail und Kopie)' : 'Ihre E-Mail-Adresse'}</label><input class="inp" data-f="adresse" data-t="text" type="email" inputmode="email" autocapitalize="off" autocomplete="off" spellcheck="false" value="${d.adresse}" placeholder="${a.id === 'GMX' ? 'name@gmx.de' : 'name@beispiel.de'}"></div>
          ${outlook ? '' : html`<div class="field s6"><label>Passwort des Postfachs</label><input class="inp" data-f="passwort" data-t="text" type="password" autocomplete="new-password" placeholder="${gleich && d.passwortGesetzt ? '•••••••• (gespeichert – leer lassen, um es zu behalten)' : ''}"></div>`}
          ${a.id === 'SMTP' ? html`<div class="field s6"><label>SMTP-Server</label><input class="inp" data-f="host" data-t="text" autocapitalize="off" autocomplete="off" spellcheck="false" value="${gleich ? d.host : ''}" placeholder="z. B. smtp.anbieter.de"></div>
            ${field({ id: 'port', typ: 'stepper', label: 'Port', wert: gleich && d.port ? d.port : 587, span: 3, max: 65535 })}
            <div class="field s3"><label>Benutzername (falls abweichend)</label><input class="inp" data-f="benutzer" data-t="text" autocapitalize="off" autocomplete="off" spellcheck="false" value="${gleich && d.benutzer !== d.adresse ? d.benutzer : ''}"></div>` : ''}
          ${field({ id: 'kopie', typ: 'check', label: 'Kopie jeder E-Mail an mich', wert: d.kopie, span: 6 })}
          ${a.host ? html`<div class="s6 hint" style="align-self:center">Server ${a.host} · Port ${a.port} (STARTTLS)<br>${a.preset}</div>` : ''}
          <div class="s12 note gelb">${a.hinweis}</div>
          ${outlook ? (d.outlookVerfuegbar ? '' : html`<div class="s12 status fehler">${icon('x')}<span>Outlook ist auf diesem Gerät nicht verfügbar. Bitte einen anderen Anbieter wählen.</span></div>`) : html`<div class="s12 hint">${d.passwortHinweis}</div>`}
        </div>`;
      };
      const speichern = async () => { const v = collect($('#me-form', el)); d = await call('mail.setup.save', { anbieter: wahl, ...v }); zeigen(); };
      $('#me-anbieter', el).addEventListener('click', ev => { const b = ev.target.closest('button'); if (b) { wahl = b.dataset.id; status('', ''); zeigen(); } });
      $('#me-save', el).addEventListener('click', () => guard(async () => { await speichern(); status('ok', 'Gespeichert. Mit »Testmail senden« prüfen Sie, ob der Versand wirklich funktioniert.'); }));
      $('#me-test', el).addEventListener('click', () => guard(async () => {
        await speichern();
        status('info', 'Testmail wird gesendet …');
        const r = await call('mail.setup.test');
        status(r.ok ? 'ok' : 'fehler', r.meldung);
      }));
      zeigen();
    },
  });
  return (await call('mail.setup.get')).eingerichtet;
}
