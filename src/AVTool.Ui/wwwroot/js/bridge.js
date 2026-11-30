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
  return fetch('/api', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ method, args }) }).then(r => r.json());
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
