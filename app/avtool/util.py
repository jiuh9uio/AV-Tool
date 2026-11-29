"""Hilfsfunktionen. Formatierungen sind unabhaengig von Systemeinstellungen (deterministische Vertragstexte)."""
import datetime
import hashlib
import math
import re


class AppError(Exception):
    """Fachlicher Fehler mit verstaendlicher Meldung fuer den Benutzer."""


def to_num(v):
    if v is None or v == "":
        return 0.0
    if isinstance(v, bool):
        return 1.0 if v else 0.0
    if isinstance(v, (int, float)):
        return float(v)
    s = str(v).strip().replace("€", "").replace("%", "").replace(" ", "")
    if "," in s:
        s = s.replace(".", "").replace(",", ".")
    m = re.match(r"-?\d+(\.\d+)?", s)
    return float(m.group(0)) if m else 0.0


def to_date(v):
    """Liefert datetime.date oder None. Akzeptiert date, ISO-Text, TT.MM.JJJJ."""
    if v is None or v == "":
        return None
    if isinstance(v, datetime.datetime):
        return v.date()
    if isinstance(v, datetime.date):
        return v
    s = str(v).strip().split(" ")[0]
    try:
        if "." in s:
            d, m, y = [int(x) for x in s.split(".")]
            if y < 100:
                y += 2000
            return datetime.date(y, m, d)
        if "-" in s:
            y, m, d = [int(x) for x in s.split("-")]
            return datetime.date(y, m, d)
    except (ValueError, TypeError):
        return None
    return None


def fmt_date(v):
    d = to_date(v)
    return d.strftime("%d.%m.%Y") if d else ""


def iso_stamp(dt=None):
    return (dt or datetime.datetime.now()).strftime("%Y-%m-%d %H:%M:%S")


def file_stamp(dt=None):
    return (dt or datetime.datetime.now()).strftime("%Y%m%d_%H%M%S")


def round2(x):
    return math.floor(x * 100 + 0.5 + 1e-7) / 100


def fmt_num(d, dec=2):
    neg = d < 0
    d = abs(d)
    f = 10 ** dec
    n = int(math.floor(d * f + 0.5 + 1e-7))
    ip, fp = divmod(n, f)
    s = f"{ip:,}".replace(",", ".")
    if dec > 0:
        s += "," + str(fp).rjust(dec, "0")
    return ("-" if neg and n > 0 else "") + s


def fmt_euro(d):
    return fmt_num(d, 2) + " €"


def fmt_pct(d):
    if abs(d - round(d)) < 0.005:
        return f"{int(round(d))} %"
    return fmt_num(d, 1) + " %"


def ceil(x):
    return max(0, int(math.ceil(x - 1e-7)))


def round_up(x, schritt):
    if x <= 0:
        return 0.0
    return math.ceil((x - 1e-7) / schritt) * schritt


def time_min(s):
    """'18:30' -> Minuten seit Mitternacht; -1 wenn ungueltig."""
    s = str(s or "").strip().replace(".", ":")
    if not s:
        return -1
    if ":" not in s:
        s += ":00"
    try:
        h, m = [int(x) for x in s.split(":")[:2]]
    except ValueError:
        return -1
    if h > 24 or m > 59:
        return -1
    return h * 60 + m


def dauer_std(von, bis):
    a, b = time_min(von), time_min(bis)
    if a < 0 or b < 0:
        return 0.0
    if b <= a:
        b += 1440
    return (b - a) / 60.0


def in_list(wert, liste, sep="|"):
    if not liste:
        return False
    return str(wert).strip().lower() in [x.strip().lower() for x in str(liste).split(sep)]


def has_any(text, begriffe):
    t = text.lower()
    return any(b and b.lower() in t for b in begriffe.split("|"))


def has_all(text, begriffe):
    t = text.lower()
    return all(b.lower() in t for b in begriffe.split("|"))


def max_percent(text):
    """Groesste Zahl, die unmittelbar vor einem Prozentzeichen steht."""
    best = 0.0
    for m in re.finditer(r"(\d+(?:,\d+)?)[  ]*%", text):
        best = max(best, to_num(m.group(1)))
    return best


WOCHENTAGE = ["Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag"]


def wochentag(d):
    return WOCHENTAGE[d.weekday()]


def safe_name(s):
    return re.sub(r'[\\/:*?"<>|]', "_", str(s)).strip()


def sha256_text(s):
    return hashlib.sha256(s.encode("utf-8")).hexdigest()


def sha256_file(path):
    h = hashlib.sha256()
    try:
        with open(path, "rb") as f:
            for block in iter(lambda: f.read(65536), b""):
                h.update(block)
    except OSError:
        return ""
    return h.hexdigest()


def nz(v, ersatz=""):
    return ersatz if v is None or str(v) == "" else str(v)
