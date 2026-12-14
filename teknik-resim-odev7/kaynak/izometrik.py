"""Şekil 3.8.A: iki görünüşü verilen parçanın 3. görünüşü (üst) ve izometrik perspektifi.

Antetli A3 kağıt, ölçek 1:1. Ön + sol yan (verilen) + üst (çıkarılan) görünüş ve izometrik resim.
Model ekseni: X = derinlik (ön yüz +X), Y = sağa, Z = yukarı.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
for d in ("teknik-resim-odev4", "teknik-resim-odev2"):
    sys.path.insert(0, os.path.join(HERE, "..", "..", d, "kaynak"))

from ezdxf.enums import TextEntityAlignment  # noqa: E402

import hafta7 as h7  # noqa: E402
import uc_gorunus as ug  # noqa: E402
from olculer import Olcu  # noqa: E402
from uc_gorunus import add_prims, bbox, box, clean, cut, fuse, merge_lines, new_doc, prism  # noqa: E402

TARIH = "14.12.2026"
H = 95.0            # toplam yükseklik

# izometrik bakış: önden-soldan-üstten; ekran sağı (1, 1, 0) yönü
ug.VIEWS["ISO"] = ((1, -1, 1), (1, 1, 0))
ISO_K = 1.0 / 0.816497   # izometrik çizim: eksen boyları gerçek ölçüde


def parca():
    taban = box(0, 45, 0, 60, 0, 10)
    duvar = box(0, 10, 0, 60, 0, H)
    baslik = box(0, 13, 0, 60, H - 22, H)
    basamak = box(10, 28, 0, 60, 10, 22)
    s = fuse(taban, duvar, baslik, basamak)
    s = cut(s,
            box(10, 28.1, 10, 20, 9.99, 22.1),       # 10'luk basamak boşlukları
            box(10, 28.1, 40, 50, 9.99, 22.1),
            box(10, 13.1, 10, 50, H - 22, H + 1),    # başlıkta 40 genişlik, 3 derinlik oyuk
            box(5, 10.1, 10, 50, H - 52, H - 22))    # 40 x 30, 5 derin pencere cebi
    return s


def olcular():
    D = Olcu()
    # ÖN (Y, Z)
    D.h("ON", (0, 0), (60, 0), -10)
    D.v("ON", (60, 0), (60, H), 70)
    for a, b in ((0, 10), (10, 20), (20, 40), (40, 50), (50, 60)):
        D.h("ON", (a, 22), (b, 22), 30)
    D.h("ON", (10, H - 52), (50, H - 52), H - 45)
    # SOL YAN (X, Z)
    D.h("SOL", (0, H), (13, H), H + 8)
    D.v("SOL", (13, H), (13, H - 22), 24)
    D.v("SOL", (10, H - 22), (10, H - 52), 24)
    D.h("SOL", (5, H - 37), (10, H - 37), H - 37)
    D.h("SOL", (0, 22), (10, 22), 34)
    D.h("SOL", (10, 22), (28, 22), 34)
    D.v("SOL", (45, 0), (45, 10), 53)
    D.v("SOL", (45, 10), (28, 22), 53)
    # ÜST (Y, -X)
    D.v("UST", (60, 0), (60, -45), 70)
    return D


def build(outdir, name="Sekil_3_8_A"):
    shape = clean(parca())
    views = ("ON", "SOL", "UST")
    data = {}
    for v in views:
        vv, hh = ug.hlr(shape, v)
        vv = merge_lines(vv)
        hh = merge_lines(ug.remove_hidden_under_visible(vv, merge_lines(hh)))
        data[v] = (vv, hh)
    iso, _ = ug.hlr(shape, "ISO")
    iso = merge_lines(iso)
    iso = [("L", (a[0] * ISO_K, a[1] * ISO_K), (b[0] * ISO_K, b[1] * ISO_K)) for _, a, b in iso]

    olcu = olcular()
    gap = 14.0
    bb = {v: bbox(data[v][0]) for v in views}
    full = {}
    for v in views:
        e = olcu.extents(v)
        x0, y0, x1, y1 = bb[v]
        if e:
            x0, y0, x1, y1 = min(x0, e[0]), min(y0, e[1]), max(x1, e[2]), max(y1, e[3])
        full[v] = [x0, y0 - 9, x1, y1]
    off = {"ON": (0.0, 0.0)}
    off["SOL"] = (full["ON"][2] + gap - full["SOL"][0], 0.0)
    full["ON"][1] = full["SOL"][1] = min(full["ON"][1], full["SOL"][1])
    off["UST"] = (0.0, full["ON"][1] - gap - full["UST"][3])
    bi = bbox(iso)
    full["ISO"] = [bi[0], bi[1] - 9, bi[2], bi[3]]
    xr = max(full[v][2] + off[v][0] for v in views)
    yt = max(full[v][3] + off[v][1] for v in views)
    off["ISO"] = (xr + 2 * gap - bi[0], yt - bi[3])
    allv = views + ("ISO",)
    gx0 = min(full[v][0] + off[v][0] for v in allv)
    gy0 = min(full[v][1] + off[v][1] for v in allv)
    gx1 = max(full[v][2] + off[v][0] for v in allv)
    gy1 = max(full[v][3] + off[v][1] for v in allv)

    paper = None
    for p in ("A4Y", "A4D", "A3Y"):
        ax0, ay0, ax1, ay1 = h7.drawing_area(p, 1.0)
        if gx1 - gx0 <= ax1 - ax0 and gy1 - gy0 <= ay1 - ay0:
            paper = p
            break
    assert paper, f"sığmıyor {gx1 - gx0:.0f} x {gy1 - gy0:.0f}"
    ax0, ay0, ax1, ay1 = h7.drawing_area(paper, 1.0)
    print(f"{paper}: yerleşim {gx1 - gx0:.0f} x {gy1 - gy0:.0f}")

    doc = new_doc()
    L = doc.layers
    L.add("CERCEVE", color=7, linetype="Continuous", lineweight=70)
    L.add("CERCEVE_INCE", color=7, linetype="Continuous", lineweight=25)
    msp = doc.modelspace()
    h7.frame(msp, "ŞEKİL 3.8.A", paper, 1.0, "1:1")
    W, Hp = h7.KAGIT[paper]
    msp.add_text(TARIH, height=2.5, dxfattribs={"layer": "YAZI", "style": "TR"}).set_placement(
        (W - 10 - 180 + 20 + 1.5, 10 + 7 + 3.5), align=TextEntityAlignment.MIDDLE_LEFT)
    sx = (ax0 + ax1) / 2 - (gx0 + gx1) / 2
    sy = (ay0 + ay1) / 2 - (gy0 + gy1) / 2

    labels = {"ON": "ÖN GÖRÜNÜŞ", "SOL": "SOL YAN GÖRÜNÜŞ", "UST": "ÜST GÖRÜNÜŞ",
              "ISO": "İZOMETRİK PERSPEKTİF"}
    for v in allv:
        dx, dy = off[v][0] + sx, off[v][1] + sy
        if v == "ISO":
            add_prims(msp, iso, "GORUNEN", dx, dy)
            x0, _, x1, _ = bi
        else:
            vis, hid = data[v]
            add_prims(msp, vis, "GORUNEN", dx, dy)
            add_prims(msp, hid, "GIZLI", dx, dy)
            olcu.render(msp, v, dx, dy)
            x0, _, x1, _ = bb[v]
        if v == "ON":      # simetri ekseni
            msp.add_line((30 + dx, -3 + dy), (30 + dx, H + 3 + dy), dxfattribs={"layer": "EKSEN"})
        if v == "UST":
            msp.add_line((30 + dx, 3 + dy), (30 + dx, -48 + dy), dxfattribs={"layer": "EKSEN"})
        msp.add_text(labels[v], height=3.5, dxfattribs={"layer": "YAZI", "style": "TR"}).set_placement(
            ((x0 + x1) / 2 + dx, full[v][1] + dy + 4), align=TextEntityAlignment.TOP_CENTER)
    doc.set_modelspace_vport(height=Hp + 10, center=(W / 2, Hp / 2))
    path = os.path.join(outdir, f"{name}.dxf")
    doc.saveas(path)
    print("yazıldı:", path)
    return path


if __name__ == "__main__":
    outdir = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(outdir, exist_ok=True)
    build(outdir)
