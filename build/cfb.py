"""Minimaler Writer fuer Compound File Binary (MS-CFB, Version 3, 512-Byte-Sektoren).

Wird ausschliesslich benoetigt, um vbaProject.bin ohne Microsoft Office zu erzeugen.
Unterstuetzt verschachtelte Storages, Mini-Stream und regulaere Streams.
"""
import struct

SECT = 512
MINI = 64
CUTOFF = 4096
FREESECT = 0xFFFFFFFF
ENDOFCHAIN = 0xFFFFFFFE
FATSECT = 0xFFFFFFFD
NOSTREAM = 0xFFFFFFFF


class Node:
    def __init__(self, name, kind, data=b"", clsid=b"\0" * 16):
        self.name = name
        self.kind = kind  # 5 root, 1 storage, 2 stream
        self.data = data
        self.clsid = clsid
        self.children = []
        self.left = self.right = self.child = NOSTREAM
        self.color = 1
        self.start = ENDOFCHAIN
        self.size = 0
        self.sid = None


class Storage:
    """Baumstruktur: dict name -> bytes (Stream) oder dict (Storage)."""


def _key(n):
    return (len(n.name.encode("utf-16-le")), n.name.upper())


def _build_tree(nodes):
    """Balancierter Suchbaum; unterste (unvollstaendige) Ebene rot -> gueltiger Rot-Schwarz-Baum."""
    nodes = sorted(nodes, key=_key)
    n = len(nodes)
    if n == 0:
        return NOSTREAM
    height = n.bit_length()  # Anzahl Ebenen
    perfect = (n == (1 << height) - 1)

    def rec(lo, hi, depth):
        if lo > hi:
            return NOSTREAM
        mid = (lo + hi) // 2
        nd = nodes[mid]
        nd.color = 0 if (depth == height and not perfect) else 1
        nd.left = rec(lo, mid - 1, depth + 1)
        nd.right = rec(mid + 1, hi, depth + 1)
        return nd.sid

    return rec(0, n - 1, 1)


def build(tree, root_clsid=b"\0" * 16):
    """tree: dict name -> bytes | dict. Liefert Bytes der CFB-Datei."""
    root = Node("Root Entry", 5, clsid=root_clsid)
    entries = [root]

    def add(parent, d):
        for name, val in d.items():
            if isinstance(val, dict):
                nd = Node(name, 1)
                entries.append(nd)
                parent.children.append(nd)
            else:
                nd = Node(name, 2, bytes(val))
                entries.append(nd)
                parent.children.append(nd)
        for nd in parent.children:
            if nd.kind == 1:
                add(nd, d[nd.name])

    add(root, tree)
    for i, e in enumerate(entries):
        e.sid = i
    for e in entries:
        if e.kind in (1, 5):
            e.child = _build_tree(e.children)

    # Mini-Stream aufbauen
    mini = bytearray()
    minifat = []
    for e in entries:
        if e.kind == 2:
            e.size = len(e.data)
            if 0 < e.size < CUTOFF:
                first = len(mini) // MINI
                cnt = (e.size + MINI - 1) // MINI
                mini += e.data + b"\0" * (cnt * MINI - e.size)
                for i in range(cnt):
                    minifat.append(first + i + 1 if i < cnt - 1 else ENDOFCHAIN)
                e.start = first
                e.mini = True
            else:
                e.mini = False

    sectors = []  # Liste von 512-Byte-Bloecken (ohne FAT)
    fat = []

    def alloc(data):
        if not data:
            return ENDOFCHAIN
        cnt = (len(data) + SECT - 1) // SECT
        first = len(sectors)
        for i in range(cnt):
            sectors.append(data[i * SECT:(i + 1) * SECT].ljust(SECT, b"\0"))
            fat.append(first + i + 1 if i < cnt - 1 else ENDOFCHAIN)
        return first

    for e in entries:
        if e.kind == 2 and e.size >= CUTOFF:
            e.start = alloc(e.data)
    root.start = alloc(bytes(mini))
    root.size = len(mini)
    minifat_bytes = b"".join(struct.pack("<I", x) for x in minifat)
    if len(minifat_bytes) % SECT:
        minifat_bytes += struct.pack("<I", FREESECT) * ((SECT - len(minifat_bytes) % SECT) // 4)
    minifat_start = alloc(minifat_bytes)
    n_minifat = len(minifat_bytes) // SECT

    # Verzeichnis
    dirbytes = bytearray()
    for e in entries:
        nm = e.name.encode("utf-16-le")
        assert len(nm) <= 62, e.name
        rec = nm.ljust(64, b"\0")
        rec += struct.pack("<HBB", len(nm) + 2, e.kind, e.color)
        rec += struct.pack("<III", e.left, e.right, e.child)
        rec += e.clsid
        rec += struct.pack("<I", 0) + b"\0" * 16
        start = e.start if (e.kind != 1 and e.size > 0) else (0 if e.kind == 1 else ENDOFCHAIN)
        rec += struct.pack("<IQ", start, e.size if e.kind != 1 else 0)
        assert len(rec) == 128
        dirbytes += rec
    while len(dirbytes) % SECT:
        dirbytes += (b"\0" * 64 + struct.pack("<HBB", 0, 0, 0) +
                     struct.pack("<III", NOSTREAM, NOSTREAM, NOSTREAM) + b"\0" * 16 +
                     b"\0" * 20 + struct.pack("<IQ", 0, 0))
    dir_start = alloc(bytes(dirbytes))

    # FAT-Sektoren anhaengen
    n_data = len(sectors)
    n_fat = 1
    while n_fat * (SECT // 4) < n_data + n_fat:
        n_fat += 1
    assert n_fat <= 109, "Datei zu gross fuer einfachen DIFAT"
    fat_first = n_data
    full_fat = fat + [FATSECT] * n_fat
    full_fat += [FREESECT] * (n_fat * (SECT // 4) - len(full_fat))
    fat_bytes = b"".join(struct.pack("<I", x) for x in full_fat)

    hdr = bytearray()
    hdr += bytes.fromhex("D0CF11E0A1B11AE1")
    hdr += b"\0" * 16
    hdr += struct.pack("<HHHHH", 0x003E, 0x0003, 0xFFFE, 9, 6)
    hdr += b"\0" * 6
    hdr += struct.pack("<III", 0, n_fat, dir_start)
    hdr += struct.pack("<II", 0, CUTOFF)
    hdr += struct.pack("<II", minifat_start if n_minifat else ENDOFCHAIN, n_minifat)
    hdr += struct.pack("<II", ENDOFCHAIN, 0)
    for i in range(109):
        hdr += struct.pack("<I", fat_first + i if i < n_fat else FREESECT)
    assert len(hdr) == 512
    return bytes(hdr) + b"".join(sectors) + fat_bytes
