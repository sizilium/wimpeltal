"""Talwind – original score and offline instruments for the browser edition.

Run python Wimpeltal.Web/talwind.py with NumPy, SciPy and ffmpeg (libmp3lame).
Only the resulting stereo mix belongs in wwwroot. No samples or MIDI input.
"""

from functools import lru_cache
from pathlib import Path
import subprocess

import numpy as np
from scipy import signal


# Each character is an eighth note. Degrees 1…9, a, b ascend from the
# movement's tonic. Underscores hold a note, dots give the player a rest.
# Each line pairs eight bars of harmony with their melody.
HILLS = [  # D major, 6/8 – Über die Hügel
    ("D D G A Bm G Em A", "1__..3 5__... 4__..6 5___.. 3__2_1 4__... 2__..4 5__..2"),
    ("D A G D Bm Em A D", "3_253_ 2__..3 4_6564 3___5_ 6_583_ 4__432 3_272_ 1___.."),
    ("D F#m G A Bm G A D", "3_253_ 5__..5 6_586_ 7__..5 8_765_ 4__643 2_372_ 1___.."),
    ("G D Em Bm G D Em A", "6___54 3_5..3 2_4_65 3___.. 4_168_ 5__..3 4_654_ 2__..2"),
    ("D A G D Bm Em A D", "3_2535 2__..3 4_6564 3__..5 6_5898 6___4_ 5_279_ 8___.."),
    ("G A F#m Bm Em G A D", "8__6_4 5___.. 3_523_ 1__..3 4__6_9 8___64 2_372_ 1___.."),
]
BROOK = [  # B minor, 4/4 – Steg am Bach
    ("Bm G D A Bm G Em F#m", "1_____.. ..3_5___ 6___5_3_ 2_____.. 5_____.. ..3_1___ 4___3_4_ 2_____.."),
    ("Bm D G Em A D G F#m", "5__3565_ 3___..23 4_3_1___ ..4_6_54 2__42_7_ 6___..5_ 3_4_6_1_ 2_____.."),
    ("Bm A G D Em Bm G A", "5__3565_ 7___..76 8__76_4_ 5_____.. 4__3465_ 3___..21 3_4_6_8_ 7___..54"),
    ("D A Bm G D Em G F#m", "3___5___ 4___2___ 1_____.. ..3_4_6_ 5___3___ 4___6___ 8__76_3_ 2_____.."),
    ("Bm D G Em A D G F#m", "5__35658 3___..23 4_3_1_3_ ..4_6_54 2__42_7_ 6___5_65 3_4_6_8_ 9_____.."),
    ("Bm G D A Em G F#m Bm", "8___5_3_ 6_____.. 5___6_5_ 4__32___ 4_3_1___ ..3_4_6_ 5___2___ 1_____.."),
]
SQUARE = [  # G major, 3/4 – Unter der Dorflinde
    ("G C D G Em Am D G", "3_5_8_ 6___.. 7_5_2_ 3___.. 5_3_1_ 2_4_6_ 5___7_ 8___.."),
    ("G Bm C G Am Em D G", "5__321 2_3_5_ 6__584 3___.. 4_246_ 5_313_ 2__372 1___.."),
    ("G D Em Bm C G Am D", "5__321 2_5_7_ 8__659 7___.. 6_48a_ 9_8_5_ 6__542 5___.."),
    ("Em C G D Em Bm C D", "3___5_ 6_8_6_ 5___3_ 2___.. 1___3_ 2_3_5_ 4__684 5___.."),
    ("G Bm C G Am Em D G", "5__321 2_3_5_ 6__586 8___.. 9_642_ 3_5_8_ 7__657 8___.."),
    ("C G Am D G Em A D", "6___4_ 3___5_ 4_6_9_ 7___.. 8__653 1___.. 2___6_ 5___.."),
]

# Bass followed by a close voicing for lute, harp or strings.
CHORDS = {
    "G": (43, 55, 59, 62),
    "A": (45, 57, 61, 64),
    "Bm": (47, 54, 59, 62),
    "C": (48, 55, 60, 64),
    "D": (38, 54, 57, 62),
    "Em": (40, 55, 59, 64),
    "F#m": (42, 54, 57, 61),
    "Am": (45, 57, 60, 64),
}
RATE = 32000
TAU = 2 * np.pi


@lru_cache(None)
def cycle(partials):
    """Small signed 8-bit single-cycle samples, like a tracker's instrument bank."""
    grid = TAU * np.arange(128) / 128
    wave = sum(a * np.sin(h * grid) for h, a in enumerate(partials, 1))
    return np.rint(wave * (127 / np.max(np.abs(wave)))) / 127


def play(wave, phase):
    # Linear interpolation keeps upper-register transpositions soft.
    index = phase * len(wave)
    left = index.astype(np.int32)
    mix = index - left
    return wave[left % len(wave)] * (1 - mix) + wave[(left + 1) % len(wave)] * mix


@lru_cache(384)
def sample(voice, key, duration):
    f = 440 * 2 ** ((key - 69) / 12)
    release = {"lute": 0.26, "harp": 0.48, "chime": 0.78, "strings": 0.35}.get(voice, 0.12)
    t = np.arange(round((duration + release) * RATE)) / RATE
    phase = t * f
    noise = np.random.default_rng(key).standard_normal(len(t))
    if voice in ("flute", "reed", "strings"):
        # Slight scoop, late vibrato and breath. Two gently detuned desks for strings.
        phase += 0.0006 * f * np.exp(-50 * t) + 0.00011 * f * np.sin(TAU * 4.8 * t) * (1 - np.exp(-4 * t))
        if voice == "strings":
            wave = cycle((1, 0.55, 0.34, 0.24, 0.13, 0.09, 0.05, 0.03))
            tone = 0.5 * (play(wave, phase * 0.997) + play(wave, phase * 1.003))
            attack = 0.19
        elif voice == "reed":
            tone = play(cycle((1, 0.16, 0.47, 0.10, 0.17, 0.05, 0.06)), phase)
            attack = 0.038
        else:
            tone = play(cycle((1, 0.26, 0.09, 0.04)), phase)
            breath = signal.lfilter([0.45], [1, -0.55], noise)
            tone += breath * (0.022 + 0.10 * np.exp(-22 * t))
            attack = 0.052
        tone *= 0.78 + 0.22 * np.cos(2.8 * t)
    elif voice in ("drum", "brush", "rim"):
        attack = 0.003
        if voice == "drum":
            tone = np.sin(TAU * (84 * t - 1.8 * np.exp(-46 * t))) * np.exp(-13 * t)
            tone += noise * 0.12 * np.exp(-92 * t)
        elif voice == "rim":
            tone = (0.7 * np.sin(TAU * 517 * t) + 0.3 * np.sin(TAU * 835 * t) + noise * 0.3) * np.exp(-51 * t)
        else:
            tone = signal.lfilter([0.55, 0, -0.55], [1], noise) * np.exp(-32 * t)
    else:
        # Plucked instruments lose their bright harmonics before their fundamental.
        attack = 0.005
        decay = {"bass": 1.8, "lute": 3.5, "harp": 2.25, "chime": 1.65}[voice]
        tone = play(cycle((1, 0.32, 0.13)), phase)
        if voice == "chime":
            tone = np.sin(TAU * phase) + 0.24 * np.sin(TAU * phase * 2.006) + 0.11 * np.sin(TAU * phase * 4.18)
        else:
            edge = play(cycle((0, 0.45, 0.52, 0.27, 0.12, 0.13, 0.04)), phase)
            tone += edge * np.exp(-8 * t) * (0.7 if voice == "lute" else 0.38)
            tone += noise * 0.09 * np.exp(-120 * t)
        tone *= np.exp(-decay * t)
    envelope = np.minimum(t / attack, 1) * np.clip(1 - (t - duration) / release, 0, 1) ** 2
    return (tone * envelope).astype(np.float32)


def render(score, scale, beat, leads):
    """Conduct in eighths, leaving space between phrases for instrumental answers."""
    rand = np.random.default_rng(scale[0])
    meter = 8 if score is BROOK else 6
    out = np.zeros((round((len(score) * 8 * meter * beat * 1.04 + 4) * RATE), 2), np.float32)
    now = 0.055

    def note(voice, key, pos, length, gain, pan):
        start = round((now + pos * step + rand.uniform(-0.008, 0.008)) * RATE)
        wave = sample(voice, key, round(length * beat, 2))
        level = gain * dynamic * rand.uniform(0.93, 1.05)
        for channel, side in enumerate((-1, 1)):
            out[start : start + len(wave), channel] += wave * (level * np.sqrt((1 + side * pan) / 2))

    for section, (harmony, tune) in enumerate(score):
        lead = leads[section]
        lively = section in (1, 2, 4)
        for bar, (symbol, line) in enumerate(zip(harmony.split(), tune.split(), strict=True)):
            assert len(line) == meter and "._" not in line, line
            closing = section == len(score) - 1 and bar >= 6
            dynamic = (0.79, 0.94, 1, 0.76, 1, 0.84)[section] * (1 + 0.055 * np.sin(bar * 1.2))
            # A little give at cadences, and a broader ritardando between movements.
            step = beat * (1.09 if closing else 1.035 if bar == 7 else 1)
            bass, *chord = CHORDS[symbol]
            note("bass", bass, 0, 3.6 if score is BROOK else 2.3, 0.53, 0)
            if lively and bar != 7:
                if score is HILLS:
                    note("bass", bass + 7, 3, 1.45, 0.39, 0)
                elif score is BROOK:
                    note("bass", bass + 7, 5, 2, 0.35, 0)
                elif bar % 2:
                    note("bass", bass + 7, 4, 1.2, 0.32, 0)

            if score is HILLS:
                pattern = ("012.1.", ".12.21", "01.210", "0.1.2.", ".12.12", "01.2..")[section]
            elif score is BROOK:
                pattern = ("0.12.1.0", "0..12.1.", "0.1..21.", "0...1.2.", "0.12.1.2", "0.1..2..")[section]
            else:
                pattern = ("0.1.2.", "..01.2", ".01.21", "0.2...", "..12.1", "01.2..")[section]
            for i, degree in enumerate(pattern):
                if degree != "." and not (closing and bar == 7 and i >= 3):
                    pluck = "harp" if score is BROOK or section == 3 else "lute"
                    note(pluck, chord[int(degree)], i, 2, 0.39 if i % 2 == 0 else 0.32, -0.42)
            if section in (2, 3, 4) or score is BROOK:
                for j, key in enumerate(chord):
                    note("strings", key, j * 0.05, meter - 0.65, 0.14, 0.12 + j * 0.17)
            if score is SQUARE and lively:
                for pos in (2, 4):
                    note("lute", chord[1], pos, 0.65, 0.19, 0.34)
                    note("lute", chord[2], pos + 0.08, 0.65, 0.17, 0.34)

            for i, token in enumerate(line):
                if token in "._":
                    continue
                held = 1 + len(line[i + 1 :]) - len(line[i + 1 :].lstrip("_"))
                degree = int(token, 12) - 1
                key = scale[degree]
                if score is SQUARE and lead == "flute":
                    key += 12
                level = (0.61 if lead in ("harp", "lute") else 0.45) * (1 if held > 1 else 0.84)
                if lead in ("reed", "flute") and i == 0 and bar in (2, 6) and degree:
                    note(lead, key - (scale[degree] - scale[degree - 1]), -0.24, 0.21, level * 0.65, 0)
                note(lead, key, i, held - 0.16, level, -0.09 if lead == "flute" else 0.09)
                if held >= 3 and section in (0, 4):
                    note("chime", key + 12 if key < 76 else key, i + 0.05, 2, 0.095, 0.46)
                if section == 0 and score is HILLS and held >= 3:
                    note("flute", key, i + 0.09, held - 0.17, 0.30, -0.16)
            if line.endswith("..") and bar != 7 and not closing:
                note("harp", chord[2] + 12, meter - 2, 1.6, 0.24, 0.41)
                note("harp", chord[1] + 12, meter - 1, 1.5, 0.19, 0.41)
            if lively and bar != 7:
                note("drum", 0, 0, 1, 0.32, -0.06)
                if score is BROOK:
                    for pos in (2, 6) if bar % 2 else (2,):
                        note("brush", 0, pos, 0.45, 0.06, -0.29)
                else:
                    note("rim", 0, 3 if score is HILLS else 2, 0.4, 0.18, 0.26)
                    if bar % 3 != 1:
                        note("brush", 0, 5 if score is HILLS else 4, 0.5, 0.048, -0.29)
                if bar in (3, 6):
                    note("drum", 0, meter - 1, 0.8, 0.13, -0.06)
            now += step * meter

    # Early wood reflections followed by a darker, diffuse stereo tail.
    room = np.arange(RATE * 2) / RATE
    mono = out.mean(axis=1)
    for channel in range(2):
        ir = rand.normal(size=len(room)) * np.exp(-4.7 * room) * np.clip((room - 0.032) * 28, 0, 1)
        ir = signal.lfilter([0.32], [1, -0.68], ir)
        ir *= 0.26 / np.linalg.norm(ir)
        ir[round((0.026 + 0.013 * channel) * RATE)] += 0.12
        ir[round((0.104 - 0.025 * channel) * RATE)] += 0.08
        out[:, channel] += signal.oaconvolve(mono, ir.astype(np.float32))[: len(out)]
    out = out[: round((now + 1.55) * RATE)]
    out[-RATE:] *= np.linspace(1, 0, RATE)[:, None]
    return out


def master():
    movements = [
        (
            HILLS,
            [62, 64, 66, 67, 69, 71, 73, 74, 76],
            60 / 76 / 3,
            ("harp", "flute", "reed", "lute", "flute", "reed"),
        ),
        (
            BROOK,
            [59, 61, 62, 64, 66, 67, 69, 71, 73],
            60 / 84 / 2,
            ("harp", "reed", "flute", "lute", "reed", "harp"),
        ),
        (
            SQUARE,
            [55, 57, 59, 60, 62, 64, 66, 67, 69, 71],
            60 / 98 / 2,
            ("lute", "reed", "flute", "harp", "flute", "reed"),
        ),
    ]
    mix = np.concatenate([render(*movement) for movement in movements])
    # Soft peak control. Leave space for the game's foreground sound effects.
    mix = np.tanh(mix * 0.91) * 0.68
    destination = Path(__file__).parent / "wwwroot/audio/talwind.mp3"
    subprocess.run(
        [
            "ffmpeg",
            "-v",
            "error",
            "-y",
            "-f",
            "f32le",
            "-ar",
            str(RATE),
            "-ac",
            "2",
            "-i",
            "-",
            "-c:a",
            "libmp3lame",
            "-q:a",
            "3",
            "-metadata",
            "title=Talwind",
            "-metadata",
            "album=Wimpeltal",
            str(destination),
        ],
        input=mix.astype("<f4").tobytes(),
        check=True,
    )


if __name__ == "__main__":
    master()
