#!/usr/bin/env python3
"""120 BPM chiptune in C major, 20 s; every part on one beat grid counted from frame 0."""
import wave, numpy as np
SR, DUR, BEAT = 44100, 20.0, 0.5
N = int(SR * DUR)
out = np.zeros(N)
rng = np.random.default_rng(7)

def hz(m): return 440.0 * 2 ** ((m - 69) / 12)

def add(sig, t0, gain):
    i = int(round(t0 * SR)); j = min(N, i + len(sig))
    if i < N: out[i:j] += sig[: j - i] * gain

def env(n, a=0.005, r=0.05):
    e = np.ones(n); na, nr = max(1, int(a * SR)), max(1, int(r * SR))
    e[:na] = np.linspace(0, 1, na); e[-nr:] *= np.linspace(1, 0, nr); return e

def square(f, d, harm=7):
    t = np.arange(int(d * SR)) / SR
    s = sum(np.sin(2 * np.pi * f * k * t) / k for k in range(1, harm * 2, 2))
    return s * env(len(t)) * np.exp(-t * 3.0)

def tri(f, d):
    t = np.arange(int(d * SR)) / SR
    s = sum(((-1) ** i) * np.sin(2 * np.pi * f * (2 * i + 1) * t) / (2 * i + 1) ** 2 for i in range(4))
    return s * env(len(t), r=0.08)

def kick():
    t = np.arange(int(0.22 * SR)) / SR
    return np.sin(2 * np.pi * (48 * t + 60 * (1 - np.exp(-t * 28)) / 28)) * np.exp(-t * 14)

def hat():
    n = int(0.05 * SR); x = rng.standard_normal(n)
    x = x - np.convolve(x, np.ones(8) / 8, mode="same")
    return x * np.exp(-np.arange(n) / SR * 90)

def blip(m, d=0.12):
    t = np.arange(int(d * SR)) / SR
    return np.sin(2 * np.pi * hz(m) * t * (1 + 0.5 * t / d)) * np.exp(-t * 22) * env(len(t))

CHORDS = [(48, [60, 64, 67]), (45, [57, 60, 64]), (41, [57, 60, 65]), (43, [59, 62, 67])]  # C Am F G
MEL = {  # bar -> 8 eighth notes (None = rest), lead enters at the reveal (bar 1.5 = 3.0 s)
    2: [72, None, 76, 79, None, 76, 72, None], 3: [74, None, 79, 83, None, 79, 74, None],
}
for bar in range(10):
    t0 = bar * 4 * BEAT
    root, tri_ = CHORDS[bar % 4] if bar < 9 else CHORDS[0]
    last = bar == 9
    for b in range(4):
        tb = t0 + b * BEAT
        if not (last and b > 0):
            add(kick(), tb, 0.55 if b % 2 == 0 else 0.35)
            add(tri(hz(root - 12 if b % 2 == 0 else root), BEAT * 0.9), tb, 0.38)
            add(hat(), tb + BEAT / 2, 0.07)
        if bar >= 1 and not last:  # arpeggio, eighths
            for e in range(2):
                note = tri_[(b * 2 + e) % 3] + (12 if (b * 2 + e) % 4 == 3 else 0)
                add(square(hz(note), BEAT / 2 * 0.95), tb + e * BEAT / 2, 0.10)
    if 2 <= bar < 9:
        pat = MEL[2 + (bar % 2)]
        shift = [0, -3, -7 + 12 - 5, -5][bar % 4] if False else 0
        chord = CHORDS[bar % 4][1]
        for i, m in enumerate(pat):
            if m is None: continue
            # snap melody to the bar's chord tones
            cand = [c + o for c in chord for o in (12, 24)]
            m2 = min(cand, key=lambda c: abs(c - m))
            add(square(hz(m2), BEAT * 0.9, harm=5), t0 + i * BEAT / 2, 0.14)
    if last:
        for m in (48, 60, 64, 67, 72):
            t = np.arange(int(2.0 * SR)) / SR
            add(sum(np.sin(2 * np.pi * hz(m) * k * t) / k for k in (1, 3, 5)) * np.exp(-t * 1.6) * env(len(t), r=0.4), t0, 0.10)

# effects, on the grid, in C
t = np.arange(int(0.3 * SR)) / SR
add(np.sin(2 * np.pi * hz(36) * t) * np.exp(-t * 16), 1.0, 0.5)          # landing thump (C2)
for tt, m in ((1.0, 84), (11.5, 88), (13.0, 91), (15.0, 84), (16.0, 88), (17.5, 79)):
    add(blip(m), tt, 0.10)                                               # bubble pops
for i, tt in enumerate((7.5, 8.0, 8.5, 9.0, 9.5)):
    add(blip(72 + [0, 4, 7, 12, 7][i], 0.08), tt, 0.06)                  # action switches
for tt in (3.0, 6.0, 10.0, 14.0, 17.0):                                  # soft whoosh into each cut
    n = int(0.25 * SR); x = np.cumsum(rng.standard_normal(n)); x -= np.linspace(x[0], x[-1], n)
    x /= max(1e-9, np.abs(x).max()); add(x * np.linspace(0, 1, n) ** 2, tt - 0.25, 0.05)

out[: int(0.01 * SR)] *= np.linspace(0, 1, int(0.01 * SR))
fo = int(0.6 * SR); out[-fo:] *= np.linspace(1, 0, fo)
out = np.tanh(out * 1.3) / np.tanh(1.3)
out *= 0.8 / np.abs(out).max()
st = np.stack([out, out], 1)
with wave.open("music.wav", "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((st * 32767).astype("<i2").tobytes())
print("peak", float(np.abs(out).max()), "rms", float(np.sqrt((out ** 2).mean())))
