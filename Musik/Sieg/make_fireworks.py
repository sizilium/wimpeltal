"""Fireworks of the victory page: four generated booms plus synthesised crackle.

py -X utf8 make_fireworks.py <fire.wav as 32 kHz mono f32le raw> <out.wav>
Four slots of 2.4 s, each boom 60 ms after the slot starts (victory.js: SLOT, slots).
"""
import array, math, random, struct, sys, wave

RATE, SLOT = 32000, 2.4
src = array.array("f", open(sys.argv[1], "rb").read())
out = []
for n, rough in enumerate((1.40, 3.80, 8.10, 11.95)):
    rnd = random.Random(40 + n)
    a, b = int((rough - .1) * RATE), int((rough + .25) * RATE)
    onset = next(i for i in range(a, b) if abs(src[i]) > .06)
    size = int(SLOT * RATE)
    mix = [0.0] * size
    lead = int(.06 * RATE)
    for i in range(size - lead):  # the boom itself, tail lifted a little
        t = i / RATE
        mix[i + lead] = (src[onset + i] if onset + i < len(src) else 0) * min(3.2, 1 + 2.4 * t) * .8
    low = band = 0.0  # a mid-range thud, or small speakers stay silent
    for i in range(int(.9 * RATE)):
        noise = rnd.uniform(-1, 1)
        low += .16 * (noise - low)
        band += .035 * (low - band)
        mix[i + lead] += (low - band) * .85 * math.exp(-i / RATE / .13) * min(1, i / 60)
    for _ in range(190):  # sparks
        t = .16 + 1.75 * rnd.random() ** 1.5
        amp = .34 * rnd.random() ** 1.6 * math.exp(-t / .8)
        start, decay, prev = int(t * RATE) + lead, rnd.uniform(25, 110), 0.0
        for i in range(int(decay * 6)):
            if start + i >= size:
                break
            noise = rnd.uniform(-1, 1)
            mix[start + i] += (noise - .75 * prev) * amp * math.exp(-i / decay)
            prev = noise
    fade = int(.3 * RATE)
    for i in range(fade):
        mix[size - 1 - i] *= i / fade
    peak = max(map(abs, mix))
    out += [math.tanh(1.35 * v / peak) / math.tanh(1.35) * .84 for v in mix]
with wave.open(sys.argv[2], "wb") as w:
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(RATE)
    w.writeframes(struct.pack(f"<{len(out)}h", *(int(v * 32767) for v in out)))
