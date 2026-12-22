"""Ozgun, yuksek cozunurluklu duvar kagitlari uretir (Apple gorseli icermez). Kullanim: python tools/make_wallpapers.py"""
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

OUT.mkdir(parents=True, exist_ok=True)
ribbons("Alacakaranlik", [(0, (20, 18, 62)), (.35, (92, 44, 132)), (.62, (232, 98, 122)), (1, (255, 190, 120))], [
    (.40, .085, 1, [(0, (252, 132, 104)), (.4, (206, 62, 118)), (1, (84, 26, 110))], .55),
    (.52, .080, 5, [(0, (240, 92, 128)), (.4, (138, 40, 134)), (1, (48, 22, 98))], .50),
    (.65, .075, 9, [(0, (164, 66, 176)), (.45, (74, 34, 132)), (1, (24, 16, 70))], .42),
    (.79, .060, 14, [(0, (84, 58, 176)), (.5, (34, 26, 98)), (1, (10, 10, 40))], .36)], .62)
ribbons("MaviDalga", [(0, (196, 226, 250)), (.5, (128, 192, 244)), (1, (70, 142, 232))], [
    (.34, .090, 21, [(0, (176, 222, 252)), (.45, (84, 160, 240)), (1, (24, 92, 208))], .32),
    (.50, .085, 25, [(0, (128, 196, 252)), (.45, (38, 120, 232)), (1, (10, 58, 170))], .32),
    (.64, .075, 30, [(0, (84, 170, 250)), (.5, (16, 86, 208)), (1, (6, 34, 120))], .30),
    (.80, .055, 33, [(0, (48, 132, 240)), (.5, (8, 54, 158)), (1, (2, 16, 72))], .28)], .4)
lake()
for f in OUT.glob("*.jpg"): print(f.name, f.stat().st_size // 1024, "KB")
