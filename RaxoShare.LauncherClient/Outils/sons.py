"""Génère les sons originaux de RaxoShare (aucun échantillon externe)."""
import math
import os
import struct
import sys
import wave

RATE = 44100


def render(notes, seconds, path, echo=0.28, peak=0.55):
    n = int(RATE * seconds)
    left = [0.0] * n
    right = [0.0] * n

    for start, freq, length, gain, pan, kind in notes:
        s0 = int(start * RATE)

        for i in range(min(int(length * RATE), n - s0)):
            t = i / RATE

            if kind == "cloche":   # partiels légèrement inharmoniques, attaque nette
                env = min(1, t / 0.004) * math.exp(-t * 3.2)
                v = (math.sin(2 * math.pi * freq * t) + 0.45 * math.exp(-t * 4) * math.sin(2 * math.pi * freq * 2.004 * t)
                     + 0.18 * math.exp(-t * 9) * math.sin(2 * math.pi * freq * 5.02 * t))
            elif kind == "nappe":  # entrée et sortie douces, léger battement
                x = t / length
                env = math.sin(math.pi * min(1, x)) ** 1.5
                v = 0.5 * (math.sin(2 * math.pi * freq * t) + math.sin(2 * math.pi * freq * 1.004 * t)) + 0.2 * math.sin(4 * math.pi * freq * t)
            else:                  # impact grave qui descend
                env = min(1, t / 0.003) * math.exp(-t * 6)
                v = math.sin(2 * math.pi * (freq * t + 9 * (1 - math.exp(-t * 14)) / 14 * 4))

            v *= env * gain
            left[s0 + i] += v * (1 - pan)
            right[s0 + i] += v * pan

    d = int(0.19 * RATE)

    for i in range(d, n):  # écho croisé
        gauche = left[i] + echo * right[i - d]
        droite = right[i] + echo * left[i - d]
        left[i] = gauche
        right[i] = droite

    top = max(max(map(abs, left)), max(map(abs, right)))
    fade = int(0.25 * RATE)

    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(RATE)
        out = bytearray()

        for i in range(n):
            k = 32767 * peak / top * min(1, (n - i) / fade)
            out += struct.pack("<hh", int(left[i] * k), int(right[i] * k))

        w.writeframes(bytes(out))


out = sys.argv[1]
E3 = 164.81
B3 = 246.94
E4 = 329.63
GS4 = 415.30
B4 = 493.88
CS5 = 554.37
FS5 = 739.99
GS5 = 830.61

# Les attaques suivent l'animation : barre, boucle, jambe, point, puis le nom.
render([
    (0.15, 55, 0.9, 0.9, 0.5, "impact"),
    (0.15, E4, 1.4, 0.50, 0.35, "cloche"), (0.50, B4, 1.4, 0.48, 0.65, "cloche"),
    (0.80, CS5, 1.4, 0.44, 0.40, "cloche"), (1.10, GS5, 1.8, 0.50, 0.60, "cloche"), (1.32, FS5, 1.6, 0.26, 0.5, "cloche"),
    (0.70, E3, 2.4, 0.34, 0.4, "nappe"), (0.70, B3, 2.4, 0.28, 0.6, "nappe"), (0.90, GS4, 2.2, 0.18, 0.5, "nappe"),
], 3.2, os.path.join(out, "demarrage.wav"))
render([(0, 1174.66, 0.12, 0.6, 0.4, "cloche"), (0.07, 1567.98, 0.25, 0.6, 0.6, "cloche")], 0.45, os.path.join(out, "capture.wav"), echo=0.1, peak=0.35)
