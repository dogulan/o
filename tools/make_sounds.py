"""Mac Mode seslerini sifirdan sentezler (Apple kaydi icermez). Kullanim: python tools/make_sounds.py"""
import wave
from pathlib import Path
import numpy as np

SR = 44100
OUT = Path(__file__).resolve().parent.parent / "src/MacMode/Assets/Sounds"
rng = np.random.default_rng(7)

def t(sec): return np.arange(int(SR * sec)) / SR

def save(name, x, peak):
    x = np.atleast_2d(x)
    x = x / np.abs(x).max() * peak
    n = min(400, x.shape[1] // 8)
    x[:, -n:] *= np.linspace(1, 0, n)          # tik sesi kalmasin
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(x.shape[0]); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x.T * 32767).astype("<i2").tobytes())

def reverb(x, sec=1.6, mix=.35):
    n = t(sec)
    out = []
    for _ in range(2):
        ir = rng.standard_normal(len(n)) * np.exp(-n * 4.2)
        ir = np.convolve(ir, np.ones(24) / 24, "same")
        L = len(x) + len(ir)
        wet = np.fft.irfft(np.fft.rfft(x, L) * np.fft.rfft(ir, L), L)
        dry = np.pad(x, (0, L - len(x)))
        out.append(dry + wet / np.abs(wet).max() * np.abs(x).max() * mix)
    return np.array(out)

def chime():
    """Genis, sicak bir major akor; yumusak vurus, uzun sonus."""
    n = t(2.6); x = np.zeros_like(n)
    for f, a in ((92.5, .9), (138.6, .55), (185, .9), (277.2, .6), (370, .65), (466.2, .5), (554.4, .28), (740, .18)):
        for h in range(1, 7):
            for det in (-.0011, .0013):
                x += a / h ** 1.7 * np.sin(2 * np.pi * f * h * (1 + det) * n + rng.uniform(0, 6.28)) * np.exp(-n * (1.0 + .55 * h))
    x *= np.minimum(1, n / .012)
    s = reverb(x, 1.6, .4)[:, : int(SR * 3.4)]
    save("chime", s, .62)

def pop():
    n = t(.09)
    f = 620 * np.exp(-n * 16) + 260
    save("pop", np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-n * 60) * np.minimum(1, n / .0015), .5)

def notification():
    n = t(.9); x = np.zeros_like(n)
    for f, d in ((1046.5, 0), (1568, .085)):
        m = np.clip(n - d, 0, None)
        x += (n >= d) * np.minimum(1, m / .002) * np.exp(-m * 7.5) * (np.sin(2 * np.pi * f * m) + .22 * np.sin(2 * np.pi * f * 2.76 * m) * np.exp(-m * 14))
    save("notification", reverb(x, .7, .2)[:, : SR], .42)

def alert():
    n = t(.32)
    save("alert", np.exp(-n * 15) * np.minimum(1, n / .002) * (np.sin(2 * np.pi * 392 * n) + .5 * np.sin(2 * np.pi * 587 * n) + .2 * np.sin(2 * np.pi * 1176 * n)), .45)

def trash():
    """Burusan kagit: rastgele kisa cizirti taneleri."""
    n = t(.75); x = np.zeros_like(n)
    for _ in range(70):
        s = int(rng.beta(1.6, 2.4) * .62 * SR); L = int(rng.uniform(.004, .03) * SR)
        g = np.diff(rng.standard_normal(L + 1)) * np.exp(-np.linspace(0, 5, L)) * rng.uniform(.2, 1)
        x[s:s + L] += g[: len(x) - s]
    save("trash", np.convolve(x, np.ones(3) / 3, "same"), .42)

OUT.mkdir(parents=True, exist_ok=True)
for f in (chime, pop, notification, alert, trash): f()
