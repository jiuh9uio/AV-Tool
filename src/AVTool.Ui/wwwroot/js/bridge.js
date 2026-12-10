// Brücke zum Programmkern. Im Programm: Nachrichten über WebView2 (kein Webserver, kein Netzwerk).
// Nur in der Entwicklung (ohne WebView2): POST /api an die DevBridge.
const wv = window.chrome && window.chrome.webview;
const offen = new Map();
let nr = 0;

export const stat = { inflight: 0, fehler: [], aufrufe: 0 };
const hoerer = [];
/** Weitere Nachrichten des Fensterprogramms (z. B. Selbsttest). */
export function onHostMessage(fn) { hoerer.push(fn); }
export function postHost(msg) { if (wv) wv.postMessage(msg); return !!wv; }
export const imProgramm = !!wv;

if (wv) {
  wv.addEventListener('message', ev => {
    let m = ev.data;
    if (typeof m === 'string') { try { m = JSON.parse(m); } catch { return; } }
    if (m && m.id != null && offen.has(m.id)) {
      const p = offen.get(m.id); offen.delete(m.id);
      p(m);
    } else for (const h of hoerer) h(m);
  });
}

export class ApiError extends Error {
  constructor(text, kind, method) { super(text); this.kind = kind; this.method = method; }
}

function roh(method, args) {
  if (wv) return new Promise(res => { const id = ++nr; offen.set(id, res); wv.postMessage({ id, method, args }); });
  return fetch('/api', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ method, args }) })
    .then(r => r.json()).then(m => { if (m && m.open && m.open.length) dateienAnbieten(m.open); return m; });
}

// Im Browser (iPad/Handy): Dateien, die das Programm sonst selbst öffnet (z. B. PDF), zum Antippen anbieten.
function dateienAnbieten(liste) {
  const alt = document.getElementById('dl-angebot'); if (alt) alt.remove();
  const d = document.createElement('div');
  d.id = 'dl-angebot'; d.className = 'modal-back';
  d.style.zIndex = 9999;
  const k = document.createElement('div');
  k.className = 'modal'; k.style.width = '520px';
  const h = document.createElement('div'); h.textContent = 'Dokument bereit'; h.className = 'modal-title';
  const t = document.createElement('div'); t.className = 'hint'; t.style.marginBottom = '14px';
  t.textContent = 'Antippen, um das Dokument zu öffnen. Zum Drucken danach »Teilen« bzw. »Drucken« des Geräts wählen.';
  k.appendChild(h); k.appendChild(t);
  for (const f of liste) {
    const a = document.createElement('a');
    const pdf = /\.pdf$/i.test(f.name || f.url || '');
    a.href = f.url; a.target = '_blank'; a.rel = 'noopener'; a.textContent = f.name + (pdf ? ' öffnen und drucken' : ' öffnen');
    a.className = 'btn primary big block'; a.style.cssText = 'text-decoration:none;margin-bottom:10px;white-space:normal;text-align:center;padding:12px 16px';
    a.addEventListener('click', () => setTimeout(() => d.remove(), 300));
    k.appendChild(a);
  }
  const z = document.createElement('button'); z.textContent = 'Schließen'; z.className = 'btn block';
  z.addEventListener('click', () => d.remove());
  k.appendChild(z); d.appendChild(k); document.body.appendChild(d);
}

/** Ruft den Kern auf. Ergebnis: result; Fehler: ApiError mit kind app | auth | bug. */
export async function call(method, args = {}) {
  stat.inflight++; stat.aufrufe++;
  try {
    let m;
    try { m = await roh(method, args); }
    catch (e) { m = { ok: false, error: 'Keine Verbindung zum Programmkern: ' + e.message, kind: 'bug' }; }
    if (m.ok) return m.result;
    const err = new ApiError(m.error || 'Unbekannter Fehler', m.kind || 'bug', method);
    stat.fehler.push({ method, kind: err.kind, error: err.message });
    throw err;
  } finally { stat.inflight--; }
}
window.avtoolStat = stat;
