#!/usr/bin/env python3
"""Statische Pruefung des VBA-Quelltexts auf Fehler, die der Excel-Compiler melden wuerde
(LibreOffice prueft diese nicht oder nur zur Laufzeit):
  - reservierte VBA-Woerter als Bezeichner
  - nicht deklarierte Bezeichner (Option Explicit)
  - doppelte Deklarationen in einer Prozedur
  - Verweise Modul.Name auf nicht vorhandene oeffentliche Elemente, falsche Argumentanzahl
  - For-Each-Laufvariablen mit unzulaessigem Typ
  - unausgeglichene Bloecke, zu viele Zeilenfortsetzungen, ueberlange Zeilen
Kein Ersatz fuer "Debuggen > Kompilieren" in Excel, aber eine wirksame Vorpruefung.
"""
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "src", "vba")

RESERVED = set("""call case close const declare defbool defbyte defcur defdate defdbl defint deflng deflnglng deflngptr defobj defsng defstr defvar
dim do else elseif end endif enum erase event exit for friend function get global gosub goto if implements input let lock loop lset next on open option
print private public put raiseevent redim resume return rset seek select set static stop sub type unlock wend while with write
any as byref byval each in new shared until withevents optional paramarray preserve spc tab then to
addressof and eqv imp is like mod not or typeof xor
abs cbool cbyte ccur cdate cdbl cdec cint clng clnglng clngptr csng cstr cvar cverr date debug doevents fix int len lenb me pset scale sgn string
array circle inputb lbound ubound empty false nothing null true rem
boolean byte currency double integer long longlong longptr single variant attribute""".split())

BUILTIN = set("""abs array asc ascw cbool cbyte ccur cdate cdbl cint clng csng cstr cvar chr chrw date dateserial day dir doevents environ eof err error
fix format freefile hex hour iif instr instrrev int isarray isdate isempty iserror ismissing isnull isnumeric isobject join kill lbound lcase left len lenb loadpicture lof
ltrim mid minute mkdir month msgbox now replace rgb right rnd rtrim second setattr sgn space split sqr str strcomp string strptr varptr time timer timeserial timevalue trim typename
ubound ucase val vartype weekday year filecopy randomize unload createobject erl
application thisworkbook vba me debug nothing empty null true false
vbcrlf vblf vbcr vbtab vbnullstring vbtextcompare vbbinarycompare vbmonday vbdirectory vbreadonly vbexclamation vbinformation vbcritical vbquestion vbyesno vbyes vbno
vbstring vbboolean vbdate vbdouble vbcurrency vbsingle vbmodal
xlsheetvisible xlsheetveryhidden xlsheethidden xlup
msforms userforms
string integer long double boolean byte variant object currency single longptr collection any
left$ right$ mid$ trim$ ucase$ lcase$ chr$ chrw$ hex$ dir$ space$ string$ format$ environ$ ltrim$ rtrim$
and or not xor mod is like to step in each new as byval byref optional paramarray preserve
if then else elseif end select case for next do loop while wend until with exit sub function property set let get call goto resume on
dim redim static const private public declare ptrsafe lib alias type open close print line input output append binary access read write
erase stop option explicit withevents global rem""".split())

OBJ_TYPES_OK = {"variant", "object", ""}


def strip(line):
    """Entfernt Kommentare; Zeichenketten werden zu leeren Literalen."""
    out = []
    i = 0
    n = len(line)
    instr = False
    while i < n:
        ch = line[i]
        if instr:
            if ch == '"':
                if i + 1 < n and line[i + 1] == '"':
                    i += 2
                    continue
                instr = False
                out.append('"')
            i += 1
            continue
        if ch == '"':
            instr = True
            out.append('"')
            i += 1
            continue
        if ch == "'":
            break
        out.append(ch)
        i += 1
    s = "".join(out)
    if re.match(r"\s*Rem\b", s, re.I):
        return ""
    return s


def logical_lines(text, errors, fname):
    res = []
    buf = ""
    start = 0
    cont = 0
    for no, line in enumerate(text.split("\n"), start=1):
        if len(line) > 1000:
            errors.append("%s:%d: Zeile laenger als 1000 Zeichen" % (fname, no))
        s = strip(line)
        if not buf:
            start = no
        if s.rstrip().endswith(" _"):
            buf += s.rstrip()[:-1]
            cont += 1
            continue
        buf += s
        if cont > 23:
            errors.append("%s:%d: mehr als 24 Zeilenfortsetzungen" % (fname, start))
        res.append((start, buf))
        buf = ""
        cont = 0
    return res


def split_args(s):
    args = []
    depth = 0
    cur = ""
    for ch in s:
        if ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
        elif ch == "," and depth == 0:
            args.append(cur)
            cur = ""
            continue
        cur += ch
    if cur.strip() or args:
        args.append(cur)
    return args


PROC_RE = re.compile(r"^\s*(Public |Private |Friend )?(Static )?(Sub|Function|Property Get|Property Let|Property Set)\s+(\w+)\s*\((.*)\)(\s+As\s+[\w.]+(\(\))?)?\s*$", re.I)
DECL_RE = re.compile(r"^\s*(Public|Private|Dim|Global)\s+(Const\s+)?(WithEvents\s+)?(.*)$", re.I)


def parse_params(p):
    params = []
    for a in split_args(p):
        a = a.strip()
        if not a:
            continue
        opt = bool(re.match(r"Optional\b", a, re.I))
        pa = bool(re.search(r"\bParamArray\b", a, re.I))
        m = re.match(r"(?:Optional\s+)?(?:ByVal\s+|ByRef\s+)?(?:ParamArray\s+)?(\w+)(\(\))?(?:\s+As\s+([\w.]+))?", a, re.I)
        params.append((m.group(1), opt, pa, (m.group(3) or "").lower()))
    return params


class Module:
    def __init__(self, path):
        self.name = os.path.splitext(os.path.basename(path))[0]
        self.is_class = path.endswith(".cls")
        self.text = open(path, encoding="utf-8").read()
        self.public = {}
        self.private = {}
        self.procs = []


def main():
    errors = []
    mods = {}
    for f in sorted(glob.glob(os.path.join(SRC, "*.bas")) + glob.glob(os.path.join(SRC, "*.cls"))):
        m = Module(f)
        mods[m.name.lower()] = m
        fname = os.path.basename(f)
        try:
            m.text.encode("cp1252")
        except UnicodeEncodeError as e:
            errors.append("%s: Zeichen ausserhalb Windows-1252: %r" % (fname, m.text[e.start:e.end]))
        cur = None
        in_type = False
        for no, s in logical_lines(m.text, errors, fname):
            t = s.strip()
            if not t or t.startswith("#"):
                continue
            if cur is None and re.match(r"(Private |Public )?Type\s+\w+", t, re.I):
                in_type = True
                m.private[re.match(r"(?:Private |Public )?Type\s+(\w+)", t, re.I).group(1).lower()] = ("type", None)
                continue
            if in_type:
                if re.match(r"End Type", t, re.I):
                    in_type = False
                continue
            pm = PROC_RE.match(t)
            if pm:
                if cur is not None:
                    errors.append("%s:%d: Prozedur beginnt innerhalb einer Prozedur" % (fname, no))
                vis = (pm.group(1) or "Public ").strip().lower()
                params = parse_params(pm.group(5))
                cur = [pm.group(4), params, []]
                (m.public if vis != "private" else m.private)[pm.group(4).lower()] = ("proc", params)
                if pm.group(4).lower() in RESERVED:
                    errors.append("%s:%d: reserviertes Wort als Prozedurname: %s" % (fname, no, pm.group(4)))
                for p in params:
                    if p[0].lower() in RESERVED:
                        errors.append("%s:%d: reserviertes Wort als Parameter: %s" % (fname, no, p[0]))
                continue
            dm = re.match(r"\s*(?:Public |Private )?Declare\s+(?:PtrSafe\s+)?(?:Sub|Function)\s+(\w+)", t, re.I)
            if dm:
                m.private[dm.group(1).lower()] = ("api", None)
                continue
            if re.match(r"End (Sub|Function|Property)\b", t, re.I):
                if cur is None:
                    errors.append("%s:%d: End ohne Prozedur" % (fname, no))
                else:
                    m.procs.append(cur)
                    cur = None
                continue
            if cur is not None:
                cur[2].append((no, s))
                continue
            dm = DECL_RE.match(t)
            if dm and not re.match(r"Option\b", t, re.I):
                vis = dm.group(1).lower()
                for part in split_args(dm.group(4)):
                    nm = re.match(r"\s*(\w+)", part)
                    if nm:
                        (m.public if vis in ("public", "global") else m.private)[nm.group(1).lower()] = ("var", None)
                        if nm.group(1).lower() in RESERVED:
                            errors.append("%s:%d: reserviertes Wort als Bezeichner: %s" % (fname, no, nm.group(1)))
        if cur is not None:
            errors.append("%s: Prozedur %s nicht abgeschlossen" % (fname, cur[0]))

    global_public = set()
    for m in mods.values():
        if not m.is_class:
            global_public |= set(m.public)

    ident = re.compile(r"(?<![\w.])([A-Za-z_]\w*\$?)")
    blocks = [("If", r"^If\b.*\bThen\s*$", r"^End If\b"), ("For", r"^For\b", r"^Next\b"), ("Do", r"^Do\b", r"^Loop\b"),
              ("With", r"^With\b", r"^End With\b"), ("Select", r"^Select Case\b", r"^End Select\b")]
    for m in mods.values():
        for pname, params, body in m.procs:
            local = {p[0].lower(): p[3] for p in params}
            local[pname.lower()] = ""
            labels = set()
            stack = []
            for no, s in body:
                t = s.strip()
                lm = re.match(r"^(\w+):\s*$", t)
                if lm:
                    labels.add(lm.group(1).lower())
                    continue
                dm = re.match(r"^(Dim|Static|Const)\s+(.*)$", t, re.I)
                if dm:
                    for part in split_args(dm.group(2)):
                        nm = re.match(r"\s*(\w+)(\([^)]*\))?(?:\s+As\s+(?:New\s+)?([\w.]+))?", part)
                        if not nm:
                            continue
                        key = nm.group(1).lower()
                        if key in local:
                            errors.append("%s.%s:%d: doppelte Deklaration: %s" % (m.name, pname, no, nm.group(1)))
                        if key in RESERVED:
                            errors.append("%s.%s:%d: reserviertes Wort als Variable: %s" % (m.name, pname, no, nm.group(1)))
                        local[key] = (nm.group(3) or "").lower() + ("()" if nm.group(2) else "")
            for no, s in body:
                t = s.strip()
                if re.match(r"^\w+:\s*$", t) or re.match(r"^(Dim|Static|Const)\b", t, re.I):
                    continue
                for stmt in [x.strip() for x in re.split(r":(?!=)", t)]:
                    for name, op, cl in blocks:
                        if re.match(op, stmt, re.I):
                            stack.append(name)
                        elif re.match(cl, stmt, re.I):
                            if not stack or stack.pop() != name:
                                errors.append("%s.%s:%d: Blockende ohne passenden Beginn (%s)" % (m.name, pname, no, name))
                fe = re.match(r"^For Each\s+(\w+)\s+In\b", t, re.I)
                if fe:
                    ty = local.get(fe.group(1).lower())
                    if ty is not None and ty not in OBJ_TYPES_OK and ty not in mods:
                        errors.append("%s.%s:%d: For-Each-Variable %s hat Typ %s (Variant/Object erforderlich)" % (m.name, pname, no, fe.group(1), ty))
                code = re.sub(r"&H[0-9A-Fa-f]+&?", "0", s)
                code = re.sub(r"\b\d+(\.\d+)?[#&!@]?", "0", code)
                code = re.sub(r"\bGoTo\s+\w+|\bResume\s+\w+", "", code, flags=re.I)
                code = re.sub(r"\w+\s*:=", "", code)
                for im in ident.finditer(code):
                    w = im.group(1).lower()
                    if w in BUILTIN or w in local or w in m.private or w in m.public or w in mods or w in labels or w in global_public:
                        continue
                    errors.append("%s.%s:%d: nicht deklariert: %s" % (m.name, pname, no, im.group(1)))
                cands = list(re.finditer(r"\b(mod\w+)\.(\w+)(\s*\()?", s)) + list(re.finditer(r"(?<![\w.])()(\w+)(\s*\()?", s))
                for qm in cands:
                    if qm.group(1) == "":
                        # Aufruf einer Prozedur desselben Moduls (unqualifiziert)
                        nm = qm.group(2).lower()
                        if nm in local or nm == pname.lower():
                            continue
                        ent = m.private.get(nm) or m.public.get(nm)
                        if ent is None or ent[0] != "proc":
                            continue
                        tm = m
                    else:
                        tm = mods.get(qm.group(1).lower())
                        if tm is None:
                            errors.append("%s.%s:%d: unbekanntes Modul %s" % (m.name, pname, no, qm.group(1)))
                            continue
                        ent = tm.public.get(qm.group(2).lower())
                        if ent is None:
                            errors.append("%s.%s:%d: %s.%s nicht vorhanden oder nicht Public" % (m.name, pname, no, qm.group(1), qm.group(2)))
                            continue
                    if ent[0] != "proc":
                        continue
                    rest = s[qm.end():]
                    if qm.group(3):
                        depth = 1
                        j = 0
                        while j < len(rest) and depth > 0:
                            if rest[j] == "(":
                                depth += 1
                            elif rest[j] == ")":
                                depth -= 1
                            j += 1
                        argstr = rest[:j - 1]
                    else:
                        before = s[:qm.start()].strip()
                        if before and not re.search(r"(Then|Else|:)\s*$", before, re.I):
                            if rest.strip()[:1] not in ("", ")", ",", "&", "+", "-", "=", "<", ">", "*", "/"):
                                continue
                            argstr = ""
                        else:
                            argstr = re.split(r"\s+Else\b|:(?!=)", rest)[0]
                    n = len(split_args(argstr)) if argstr.strip() else 0
                    req = len([p for p in ent[1] if not p[1] and not p[2]])
                    mx = 99 if any(p[2] for p in ent[1]) else len(ent[1])
                    if n < req or n > mx:
                        errors.append("%s.%s:%d: %s.%s erwartet %d-%d Argumente, uebergeben %d" % (m.name, pname, no, tm.name, qm.group(2), req, mx, n))
            if stack:
                errors.append("%s.%s: nicht geschlossene Bloecke: %s" % (m.name, pname, stack))
    for e in errors:
        print(e)
    print("lint_vba: %d Module, %d Befunde" % (len(mods), len(errors)))
    sys.exit(1 if errors else 0)


main()
