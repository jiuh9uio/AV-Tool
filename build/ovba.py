"""Erzeugt ein vbaProject.bin (MS-OVBA) rein aus VBA-Quelltext - ohne Microsoft Office.

Das Projekt enthaelt ausschliesslich komprimierten Quelltext (kein P-Code); Excel
kompiliert beim ersten Oeffnen neu. UserForms werden hier bewusst NICHT erzeugt
(Designer-Binaerformat); sie werden beim Erststart per VBA angelegt (modInstall).
"""
import struct
import uuid

import cfb

CP = "cp1252"

GUID_WORKBOOK = "{00020819-0000-0000-C000-000000000046}"
GUID_SHEET = "{00020820-0000-0000-C000-000000000046}"
GUID_CLASS = "{FCFB3D2A-A0FA-1068-A738-08002B3371B5}"


def compress(data: bytes) -> bytes:
    """MS-OVBA 2.4.1 Compression."""
    out = bytearray(b"\x01")
    pos = 0
    n = len(data)
    while pos < n:
        cstart = pos
        cend = min(pos + 4096, n)
        chunk = bytearray()
        index = {}
        cur = cstart
        while cur < cend:
            flag_pos = len(chunk)
            chunk.append(0)
            flags = 0
            for bit in range(8):
                if cur >= cend:
                    break
                best_len = 0
                best_off = 0
                diff = cur - cstart
                if diff > 0:
                    bit_count = max((diff - 1).bit_length(), 4)
                    max_len = (0xFFFF >> bit_count) + 3
                    max_len = min(max_len, cend - cur)
                    key = data[cur:cur + 3]
                    if len(key) == 3 and max_len >= 3:
                        for cand in reversed(index.get(key, ())):
                            l = 3
                            while l < max_len and data[cand + l] == data[cur + l]:
                                l += 1
                            if l > best_len:
                                best_len = l
                                best_off = cur - cand
                                if l == max_len:
                                    break
                if best_len >= 3:
                    token = ((best_off - 1) << (16 - bit_count)) | (best_len - 3)
                    chunk += struct.pack("<H", token)
                    flags |= 1 << bit
                    step = best_len
                else:
                    chunk.append(data[cur])
                    step = 1
                for p in range(cur, cur + step):
                    k = data[p:p + 3]
                    if len(k) == 3:
                        index.setdefault(k, []).append(p)
                cur += step
            chunk[flag_pos] = flags
        if len(chunk) > 4096:
            raise ValueError("nicht komprimierbarer Chunk - nicht unterstuetzt")
        out += struct.pack("<H", 0xB000 | (len(chunk) + 2 - 3))
        out += chunk
        pos = cend
    return bytes(out)


def decompress(buf: bytes) -> bytes:
    assert buf[0] == 1
    out = bytearray()
    p = 1
    while p < len(buf):
        hdr = struct.unpack_from("<H", buf, p)[0]
        size = (hdr & 0x0FFF) + 3
        end = p + size
        p += 2
        cstart = len(out)
        if not hdr & 0x8000:
            out += buf[p:p + 4096]
            p = end
            continue
        while p < end:
            flags = buf[p]
            p += 1
            for bit in range(8):
                if p >= end:
                    break
                if flags & (1 << bit):
                    token = struct.unpack_from("<H", buf, p)[0]
                    p += 2
                    diff = len(out) - cstart
                    bc = max((diff - 1).bit_length(), 4)
                    length = (token & (0xFFFF >> bc)) + 3
                    off = (token >> (16 - bc)) + 1
                    for _ in range(length):
                        out.append(out[-off])
                else:
                    out.append(buf[p])
                    p += 1
    return bytes(out)


def _encrypt(project_id: str, data: bytes, seed=0x41) -> str:
    """MS-OVBA 2.4.3.2 Data Encryption (fuer CMG/DPB/GC)."""
    proj_key = sum(project_id.encode(CP)) & 0xFF
    version = 2
    out = [seed, seed ^ version, seed ^ proj_key]
    unenc1 = proj_key
    enc1 = seed ^ proj_key
    enc2 = seed ^ version

    def put(b):
        nonlocal unenc1, enc1, enc2
        e = b ^ ((enc2 + unenc1) & 0xFF)
        out.append(e)
        enc2, enc1, unenc1 = enc1, e, b

    for _ in range((seed & 6) // 2):
        put(0x07)
    for b in struct.pack("<I", len(data)):
        put(b)
    for b in data:
        put(b)
    return "".join("%02X" % b for b in out)


def _rec(rid, payload):
    return struct.pack("<HI", rid, len(payload)) + payload


def header_for(name, kind):
    """Attribut-Kopf eines Moduls. kind: std | class | workbook | sheet."""
    if kind == "std":
        return 'Attribute VB_Name = "%s"\r\n' % name
    base = {"class": GUID_CLASS, "workbook": GUID_WORKBOOK, "sheet": GUID_SHEET}[kind]
    doc = kind != "class"
    t = lambda b: "True" if b else "False"
    return (
        'Attribute VB_Name = "%s"\r\n'
        'Attribute VB_Base = "0%s"\r\n'
        "Attribute VB_GlobalNameSpace = False\r\n"
        "Attribute VB_Creatable = False\r\n"
        "Attribute VB_PredeclaredId = %s\r\n"
        "Attribute VB_Exposed = %s\r\n"
        "Attribute VB_TemplateDerived = False\r\n"
        "Attribute VB_Customizable = %s\r\n" % (name, base, t(doc), t(doc), t(doc))
    )


def build_vba_project(modules, project_name="VBAProject"):
    """modules: Liste (name, kind, source) - source ohne Attribut-Kopf, beliebige Zeilenenden."""
    project_id = "{%s}" % str(uuid.uuid5(uuid.NAMESPACE_DNS, "av-tool.vertragsmanagement")).upper()

    # ---- dir-Stream
    d = bytearray()
    d += _rec(0x0001, struct.pack("<I", 1))            # SYSKIND Win32 (ohne P-Code plattformneutral; Excel kompiliert neu)
    d += _rec(0x0002, struct.pack("<I", 0x0409))       # LCID
    d += _rec(0x0014, struct.pack("<I", 0x0409))       # LCIDINVOKE
    d += _rec(0x0003, struct.pack("<H", 1252))         # CODEPAGE
    d += _rec(0x0004, project_name.encode(CP))         # NAME
    d += _rec(0x0005, b"") + _rec(0x0040, b"")         # DOCSTRING
    d += _rec(0x0006, b"") + _rec(0x003D, b"")         # HELPFILE
    d += _rec(0x0007, struct.pack("<I", 0))            # HELPCONTEXT
    d += _rec(0x0008, struct.pack("<I", 0))            # LIBFLAGS
    d += struct.pack("<HIIH", 0x0009, 4, 1, 1)         # VERSION
    d += _rec(0x000C, b"") + _rec(0x003C, b"")         # CONSTANTS

    refs = [
        ("stdole", "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation"),
        ("Office", "*\\G{2DF8D04C-5BFA-101B-BDE5-00AA0044DE52}#2.0#0#C:\\Program Files\\Common Files\\Microsoft Shared\\OFFICE16\\MSO.DLL#Microsoft Office 16.0 Object Library"),
        ("MSForms", "*\\G{0D452EE1-E08F-101A-852E-02608C4D0BB4}#2.0#0#C:\\Windows\\System32\\FM20.DLL#Microsoft Forms 2.0 Object Library"),
    ]
    for name, libid in refs:
        nb = name.encode(CP)
        d += _rec(0x0016, nb) + _rec(0x003E, name.encode("utf-16-le"))
        lb = libid.encode(CP)
        d += struct.pack("<HII", 0x000D, 4 + len(lb) + 6, len(lb)) + lb + struct.pack("<IH", 0, 0)

    d += _rec(0x000F, struct.pack("<H", len(modules)))
    d += _rec(0x0013, struct.pack("<H", 0xFFFF))
    streams = {}
    for name, kind, src in modules:
        nb = name.encode(CP)
        nu = name.encode("utf-16-le")
        d += _rec(0x0019, nb) + _rec(0x0047, nu)
        d += _rec(0x001A, nb) + _rec(0x0032, nu)
        d += _rec(0x001C, b"") + _rec(0x0048, b"")
        d += _rec(0x0031, struct.pack("<I", 0))
        d += _rec(0x001E, struct.pack("<I", 0))
        d += _rec(0x002C, struct.pack("<H", 0xFFFF))
        d += struct.pack("<HI", 0x0021 if kind == "std" else 0x0022, 0)
        d += struct.pack("<HI", 0x002B, 0)
        text = header_for(name, kind) + src.replace("\r\n", "\n").replace("\r", "\n").replace("\n", "\r\n")
        if not text.endswith("\r\n"):
            text += "\r\n"
        streams[name] = compress(text.encode(CP))
    d += struct.pack("<HI", 0x0010, 0)

    # ---- PROJECT-Stream
    lines = ['ID="%s"' % project_id]
    for name, kind, _ in modules:
        if kind in ("workbook", "sheet"):
            lines.append("Document=%s/&H00000000" % name)
    for name, kind, _ in modules:
        if kind == "std":
            lines.append("Module=%s" % name)
        elif kind == "class":
            lines.append("Class=%s" % name)
    lines += [
        'Name="%s"' % project_name,
        'HelpContextID="0"',
        'VersionCompatible32="393222000"',
        'CMG="%s"' % _encrypt(project_id, b"\0\0\0\0"),
        'DPB="%s"' % _encrypt(project_id, b"\0"),
        'GC="%s"' % _encrypt(project_id, b"\xFF"),
        "",
        "[Host Extender Info]",
        "&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000",
        "",
    ]
    project = "\r\n".join(lines).encode(CP)

    wm = bytearray()
    for name, _, _ in modules:
        wm += name.encode(CP) + b"\0" + name.encode("utf-16-le") + b"\0\0"
    wm += b"\0\0"

    vba = {"_VBA_PROJECT": bytes.fromhex("CC61FFFF000000"), "dir": compress(bytes(d))}
    vba.update(streams)
    return cfb.build({"VBA": vba, "PROJECT": project, "PROJECTwm": bytes(wm)})
