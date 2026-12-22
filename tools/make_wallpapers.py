"""Ozgun, yuksek cozunurluklu duvar kagitlari uretir (Apple gorseli icermez). Kullanim: python tools/make_wallpapers.py [ad ...]"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter

W, H = 3840, 2400
OUT = Path(__file__).resolve().parent.parent / "src/MacMode/Assets/Wallpapers"
X, Y = np.meshgrid(np.linspace(0, 1, W, dtype=np.float32), np.linspace(0, 1, H, dtype=np.float32))
rng = np.random.default_rng(3)

def ramp(v, stops):
    p = [s[0] for s in stops]; c = np.array([s[1] for s in stops], np.float32)
    return np.stack([np.interp(v, p, c[:, i]).astype(np.float32) for i in range(3)], -1)

def smooth(a, b, v):
    s = np.clip((v - a) / (b - a), 0, 1); return s * s * (3 - 2 * s)

def curve(seed, amp, freqs=(.6, 1.1, 2.0)):
    r = np.random.default_rng(seed)
    return sum(amp / (i + 1) * np.sin(2 * np.pi * f * X[0] + r.uniform(0, 6.28)) for i, f in enumerate(freqs)).astype(np.float32)

def finish(img, name):
    img = img + rng.normal(0, 1.1, (H, W, 1)).astype(np.float32)   # bantlanmayi kirar
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).save(OUT / f"{name}.jpg", quality=88, subsampling=0, optimize=True)

def ribbons(name, sky, layers, light):
    """Ust uste akan isikli kivrimlar."""
    img = ramp(np.clip(Y + .12 * np.sin(2.2 * X + .6), 0, 1), sky)
    for base, amp, seed, stops, edge in layers:
        c = base + curve(seed, amp)
        d = Y - c[None, :]
        depth = np.clip(d / .55, 0, 1)
        body = ramp(np.clip(depth + .16 * np.sin(3.1 * X + seed), 0, 1), stops)
        rim = np.exp(-np.clip(d, 0, None) / .016) * edge * (.35 + .65 * np.exp(-((X - light) / .33) ** 2))
        body = body + rim[..., None] * np.array([255, 236, 214], np.float32)
        shade = 1 - .30 * np.exp(-np.clip(-d, 0, None) / .05) * (d < 0)
        img = img * shade[..., None]
        a = smooth(-.0006, .0006, d)[..., None]
        img = img * (1 - a) + body * a
    finish(img, name)

def lake():
    """Sabah golu: kat kat siradaglar ve yansima."""
    hor = .60
    img = ramp(np.clip(Y / hor, 0, 1), [(0, (24, 62, 128)), (.45, (92, 150, 208)), (.8, (238, 200, 178)), (1, (255, 226, 190))])
    sun = np.exp(-(((X - .66) * 1.6) ** 2 + (Y - .52) ** 2) / .012)[..., None]
    img = img + sun * np.array([90, 62, 26], np.float32)
    for i, (b, amp, col) in enumerate([(.44, .055, (140, 160, 196)), (.485, .05, (98, 126, 170)), (.53, .042, (58, 90, 134)), (.572, .022, (24, 50, 82))]):
        r = np.random.default_rng(40 + i); line = np.zeros(W, np.float32)
        for o in range(9):
            f = 2.2 * 1.9 ** o; line += amp * .56 ** o * np.sin(2 * np.pi * f * X[0] + r.uniform(0, 6.28))
        c = b + line - amp * .25 * np.abs(np.sin(2 * np.pi * 3.1 * X[0] + i))
        d = Y - c[None, :]; a = smooth(-.0005, .0005, d)[..., None] * (Y < hor)[..., None]
        haze = np.clip(d / .16, 0, 1)[..., None] * .5
        img = img * (1 - a) + (np.array(col, np.float32) * (1 - haze) + np.array([226, 200, 190], np.float32) * haze) * a
    h = int(hor * H); refl = img[:h][::-1]
    n = H - h; yy = np.arange(n); amp = 1 + yy / n * 16
    src = np.clip(yy * .92, 0, h - 1).astype(int)
    out = np.empty((n, W, 3), np.float32)
    for j in range(n):
        s = int(amp[j] * np.sin(j * .42 / (1 + j * .004)) * .8); out[j] = np.roll(refl[src[j]], s, 0)
    k = np.linspace(.92, .5, n, dtype=np.float32)[:, None, None]
    img[h:] = out * k + np.array([18, 44, 84], np.float32) * (1 - k)
    finish(img, "SabahGolu")

def petals(name, back, leaves, edge=(255, 244, 226), rim=1.0):
    """Ust uste binen buyuk cam yapraklar: ince parlak kenar, icte yumusak isik, altta golge."""
    A = W / H; x = X * A
    img = ramp(np.clip(.75 * Y + .25 * X, 0, 1), back)
    for cx, cy, rx, ry, rot, stops, ang in leaves:
        c, s = np.cos(rot), np.sin(rot)
        u = ((x - cx * A) * c + (Y - cy) * s) / rx; v = (-(x - cx * A) * s + (Y - cy) * c) / ry
        r = np.sqrt(u * u + v * v)
        d = (1 - r) * min(rx, ry)                       # >0 icerisi, yaklasik uzaklik
        img = img * (1 - .26 * np.exp(-np.clip(-d, 0, None) / .10) * (d < 0))[..., None]
        t = .5 + .5 * (u * np.cos(ang) + v * np.sin(ang))  # yuzeydeki isik yonu
        body = ramp(np.clip(t + .05 * np.sin(5 * u + 2 * v), 0, 1), stops)
        body = body + (255 - body) * (.16 * np.exp(-np.clip(d, 0, None) / .11) * np.clip(u * np.cos(ang) + v * np.sin(ang), 0, 1))[..., None]
        glow = np.clip(.5 + .5 * np.cos(np.arctan2(v, u) - ang), 0, 1)
        line = np.exp(-((d - .0042) / .0024) ** 2) * (.30 + .70 * glow) + .20 * np.exp(-np.clip(d, 0, None) / .018) * glow
        body = body + (np.array(edge, np.float32) - body) * np.clip(line * rim, 0, 1)[..., None]
        a = smooth(-.0007, .0007, d)[..., None]
        img = img * (1 - a) + body * a
    finish(img, name)

def bridge(name, sky, sea, tower, fog, sun, lights):
    """Asma kopru: kule, ana halat, tabliye ve sis (kendi cizimimiz)."""
    hor = .70; img = ramp(np.clip(Y / hor, 0, 1), sky)
    sx, sy, sr, sc = sun
    dist = np.sqrt(((X - sx) * W / H) ** 2 + (Y - sy) ** 2)
    img = img + (255 - img).clip(0) / 255 * 1.6 * np.exp(-dist / .20)[..., None] * np.array(sc, np.float32) * .55
    img = img * (1 - smooth(sr + .0012, sr, dist)[..., None]) + np.array(sc, np.float32) * smooth(sr + .0012, sr, dist)[..., None]
    def hills(base, amp, seed, col):
        nonlocal img
        r = np.random.default_rng(seed); line = np.zeros(W, np.float32)
        for o in range(6): line += amp * .5 ** o * np.sin(2 * np.pi * 1.1 * 1.9 ** o * X[0] + r.uniform(0, 6.28))
        a = smooth(-.0006, .0006, Y - (base + line)[None, :])[..., None]
        img = img * (1 - a) + np.array(col, np.float32) * a
    hills(.640, .035, 61, np.array(tower) * .30 + np.array(fog) * .55); hills(.675, .022, 62, np.array(tower) * .38 + np.array(fog) * .30)
    w = Y > hor; k = np.clip((Y - hor) / (1 - hor), 0, 1)
    water = ramp(k, sea)
    z = 1 / (k + .06)                                    # perspektif: yakinda iri, uzakta sik dalga
    r = np.random.default_rng(5); wave = np.zeros((H, W), np.float32)
    for i in range(16):
        fx, fz = r.uniform(4, 30), r.uniform(5, 34)
        wave += np.sin((X - .5) * z * fx + z * fz + r.uniform(0, 6.28)) / 4
    ripple = np.clip(wave * .8 + .25, 0, 1.3) * np.clip(k * 9, .25, 1)
    water += (np.exp(-((X - sx) / (.03 + .16 * k)) ** 2) * ripple * .75)[..., None] * np.array(sc, np.float32) * .6
    img = np.where(w[..., None], water, img)
    S = 1; mask = Image.new("L", (W * S, H * S)); from PIL import ImageDraw
    g = ImageDraw.Draw(mask); P = lambda a, b: (a * W, b * H)
    deck = lambda q: .690 - .020 * (1 - ((q - .5) / .75) ** 2)
    def tow(cx, k):                                      # kule: iki ayak, dort capraz kiris
        top, foot, half, leg = deck(cx) - .50 * k, deck(cx) + .115 * k, .030 * k, .0085 * k
        for sgn in (-1, 1):
            for i in range(4):
                y0 = top + (deck(cx) - top) * i / 4; ww = leg * (.72 + .10 * i)
                g.rectangle([*P(cx + sgn * half - ww, y0), *P(cx + sgn * half + ww, foot)], fill=255)
        for i in range(4):
            y0 = top + (deck(cx) - top) * (i / 4 + .012); hh = .020 * k
            g.rectangle([*P(cx - half, y0), *P(cx + half, y0 + hh)], fill=255)
        g.rectangle([*P(cx - half, deck(cx) + .050 * k), *P(cx + half, deck(cx) + .066 * k)], fill=255)
        return top
    ax, bx = .27, .80; ta, tb = tow(ax, 1), tow(bx, .62)
    def cable(x0, y0, x1, y1, sag, dy=0):
        q = np.linspace(0, 1, 500); xs = x0 + (x1 - x0) * q; ys = y0 + (y1 - y0) * q + sag * 4 * q * (1 - q)
        g.line([P(a, b + dy) for a, b in zip(xs, ys)], fill=255, width=13)
        for a, b in list(zip(xs, ys))[::9]:
            if b < deck(a): g.line([P(a, b), P(a, deck(a))], fill=150, width=3)
    cable(ax, ta + .006, bx, tb + .006, .215); cable(ax, ta + .006, -.12, .66, .03); cable(bx, tb + .006, 1.12, .665, .02)
    g.polygon([P(q, deck(q)) for q in np.linspace(-.02, 1.02, 200)] + [P(q, deck(q) + .017) for q in np.linspace(1.02, -.02, 200)], fill=255)
    m = np.asarray(mask.filter(ImageFilter.GaussianBlur(1.2)), np.float32)[..., None] / 255
    paint = np.array(tower, np.float32) * (1.10 - .45 * smooth(.15, .75, Y))[..., None] + np.array(sc, np.float32) * .16 * np.exp(-dist / .35)[..., None]
    img = img * (1 - m) + paint * m
    if lights:
        glow = Image.new("L", (W, H)); gd = ImageDraw.Draw(glow)
        for q in np.linspace(0, 1, 74): gd.ellipse([q * W - 6, (deck(q) - .004) * H - 6, q * W + 6, (deck(q) - .004) * H + 6], fill=255)
        for cx, t in ((ax, ta), (bx, tb)): gd.ellipse([cx * W - 12, (t - .008) * H - 12, cx * W + 12, (t - .008) * H + 12], fill=255)
        core = np.asarray(glow.filter(ImageFilter.GaussianBlur(3)), np.float32) / 255; halo = np.asarray(glow.filter(ImageFilter.GaussianBlur(34)), np.float32) / 255
        img = img + (core * 230 + halo * 900)[..., None] * np.array([1, .80, .50], np.float32)
    r = np.random.default_rng(8); f = np.zeros((H, W), np.float32)
    for i in range(26):                                  # sis bankalari
        cx, cy, rx, ry = r.uniform(-.1, 1.1), r.normal(.735, .030), r.uniform(.12, .34), r.uniform(.010, .036)
        f = np.maximum(f, np.exp(-((X - cx) / rx) ** 2 - ((Y - cy) / ry) ** 2) * r.uniform(.35, .85))
    img = img * (1 - f[..., None]) + np.array(fog, np.float32) * f[..., None]
    finish(img, name)

OUT.mkdir(parents=True, exist_ok=True)
want = lambda name: len(sys.argv) == 1 or name in sys.argv[1:]
BRONZE = [(0, (44, 32, 26)), (.40, (112, 84, 62)), (.75, (178, 144, 110)), (1, (236, 214, 184))]
SAND = [(0, (94, 68, 48)), (.45, (168, 134, 102)), (.8, (222, 198, 168)), (1, (250, 238, 218))]
TAUPE = [(0, (48, 40, 44)), (.5, (118, 102, 102)), (1, (204, 190, 184))]
SLATE = [(0, (34, 32, 50)), (.5, (80, 78, 106)), (1, (170, 168, 194))]
LEAVES = [(.30, .10, 1.10, .80, .25, TAUPE, 2.2), (.06, -.34, .86, .86, .10, SAND, 1.9), (1.10, -.10, 1.04, .72, .28, TAUPE, 2.7), (.46, -.44, .86, .80, .30, BRONZE, 1.9),
          (.90, 1.00, 1.02, .80, .35, BRONZE, 4.1), (-.10, .94, 1.02, .66, .22, SAND, 5.6), (1.00, 1.32, 1.06, .74, .18, SLATE, 4.0), (.30, 1.42, .92, .74, -.12, TAUPE, 5.4)]
if want("AltinKapi"): petals("AltinKapi", [(0, (58, 46, 40)), (1, (30, 28, 36))], LEAVES)
night = lambda st: [(p, (int(r * .30 + 4), int(g * .34 + 8), int(b * .52 + 16))) for p, (r, g, b) in st]
if want("AltinKapiGece"): petals("AltinKapiGece", [(0, (14, 14, 26)), (1, (8, 8, 18))], [(*l[:5], night(l[5]), l[6]) for l in LEAVES], edge=(206, 214, 240), rim=.72)
if want("KopruGunBatimi"): bridge("KopruGunBatimi", [(0, (58, 74, 128)), (.38, (176, 116, 142)), (.70, (246, 158, 110)), (1, (255, 214, 150))], [(0, (232, 158, 120)), (.35, (134, 98, 118)), (1, (38, 40, 74))],
       (178, 62, 36), (255, 214, 190), (.56, .575, .035, (255, 246, 214)), False)
if want("KopruGece"): bridge("KopruGece", [(0, (6, 8, 28)), (.5, (22, 28, 70)), (1, (76, 72, 118))], [(0, (50, 52, 94)), (.4, (20, 24, 56)), (1, (6, 8, 22))],
       (124, 48, 36), (96, 96, 140), (.60, .18, .024, (226, 228, 240)), True)
if want("Alacakaranlik"): ribbons("Alacakaranlik", [(0, (20, 18, 62)), (.35, (92, 44, 132)), (.62, (232, 98, 122)), (1, (255, 190, 120))], [
    (.40, .085, 1, [(0, (252, 132, 104)), (.4, (206, 62, 118)), (1, (84, 26, 110))], .55),
    (.52, .080, 5, [(0, (240, 92, 128)), (.4, (138, 40, 134)), (1, (48, 22, 98))], .50),
    (.65, .075, 9, [(0, (164, 66, 176)), (.45, (74, 34, 132)), (1, (24, 16, 70))], .42),
    (.79, .060, 14, [(0, (84, 58, 176)), (.5, (34, 26, 98)), (1, (10, 10, 40))], .36)], .62)
if want("MaviDalga"): ribbons("MaviDalga", [(0, (196, 226, 250)), (.5, (128, 192, 244)), (1, (70, 142, 232))], [
    (.34, .090, 21, [(0, (176, 222, 252)), (.45, (84, 160, 240)), (1, (24, 92, 208))], .32),
    (.50, .085, 25, [(0, (128, 196, 252)), (.45, (38, 120, 232)), (1, (10, 58, 170))], .32),
    (.64, .075, 30, [(0, (84, 170, 250)), (.5, (16, 86, 208)), (1, (6, 34, 120))], .30),
    (.80, .055, 33, [(0, (48, 132, 240)), (.5, (8, 54, 158)), (1, (2, 16, 72))], .28)], .4)
if want("SabahGolu"): lake()
for f in OUT.glob("*.jpg"): print(f.name, f.stat().st_size // 1024, "KB")
