"""Three original scores for Wimpeltal, for both the tracker and the browser.

Run py -E Musik/spielmann.py [kornwind weiden zunft] with numpy, scipy and
FFmpeg including libopenmpt and libmp3lame. All instrument samples are
synthesized here. The web master uses the actual eight-channel module.
"""

import argparse
from pathlib import Path
import struct
import subprocess

import numpy as np
from scipy import signal


# Eight bars per stave. Each character is an eighth note. 1..7 are scale
# degrees, 8..e their octave, 0 and + are the leading tones below 1 and 8.
# Dots leave space for the other player, underscores tie notes. In the first
# two songs the lower voice is written up an octave. Arrangement: stanza,
# lead, answer, intensity from 0 to 3.

# G Mixolydian, 6/8. A two-note lift in the cantus, answered by the fiddle.
CORN = {
    "call": (
        "G C G Dm G F C G",
        "1_235_ 4__..2 3_531_ 2___.. 3__5_8 7__5_4 6_542_ 3___23",
        "...5__ 6__4__ 3__... 5__72_ ...5__ 7__4__ 4__... 5__..."),
    "road": (
        "G Dm C G Am F C D",
        "5__3_1 2_457_ 6__5_4 3___.. 2_345_ 7_654_ 6__4_1 2___23",
        "1__... 5__7_5 6__4__ 3__5_3 4__... 2__4__ 6__4__ +___.."),
    "bundles": (
        "G Dm C G/B F C Am D",
        "3_5123 5___45 6__5_4 3__... 4_7276 8__6_4 2_3421 2___45",
        "1__5__ 7__... 4__6__ 5__3_5 2__4__ 6__... 4__6__ +__..."),
    "reel": (
        "G F C G G F Am D",
        "5_3889 8_767_ 6_54_2 3___23 5_3889 8_767_ 6__4_2 2___23",
        "3__5__ 2__4__ 4__6__ 5__3__ 3__5__ 2__4__ 6__4__ +__..."),
    "ring": (
        "G F C Em F C D G",
        "5_3889 8_767_ 6_56_8 5___35 7_67_4 6__5_4 2_50_2 1___..",
        "3__5__ 2__4__ 4__... 3__5_6 4__2__ 1__6__ 5__+__ 8___.."),
    "sun": (
        "Em Am Dm G F C/E Am D",
        "3___.. 2__4_6 5___.. 3__1__ 4___21 1___.. ...142 5___45",
        "...6_5 4___.. ...7_4 5___.. 7__..4 6__4_1 2__... +___.."),
    "home": (
        "G F C G Am D G G",
        "5_3889 8_767_ 6__5_4 3___.. 2_4123 2__0__ 1_____ ......",
        "3__... 2__... 4__6__ 5__3_5 6__4__ 5_____ 8_____ ......"),
}
CORN_ORDER = [
    ("call", "pipe", "lute", 0), ("road", "lute", "pipe", 1),
    ("bundles", "cittern", "bow", 2), ("reel", "cittern", "pipe", 3),
    ("ring", "pipe", "bow", 3), ("sun", "harp", "reed", 0),
    ("road", "pipe", "cittern", 2), ("sun", "pipe", "bow", 1),
    ("bundles", "bow", "hammer", 2), ("reel", "pipe", "bow", 3),
    ("ring", "bow", "pipe", 3), ("home", "lute", "pipe", 1),
]

# D minor, 3/4. A descending bass under the first phrase. The reed
# pauses on A in the refrain, letting the answering harp climb past it.
WILLOW = {
    "dew": (
        "Dm C Bb F/A Gm Dm/F Em7b5 A",
        "5__321 2___.. 3_16__ 5___.. 4__648 5___31 2__4_2 0___..",
        "8___.. ...742 6___.. ...531 ..4_6_ 8___.. ..4_6_ 5___.."),
    "bend": (
        "Dm C Bb F/A Gm Dm/F Em7b5 A",
        "5__321 2__457 6___43 5___.. 4__648 5_32_1 2__4_2 0___..",
        "5__..8 7__4__ 3__..6 5_3_1_ 6__..4 3__5__ 4__6__ +__5__"),
    "oars": (
        "Dm Am/C Bb F Gm Bb A7 Dm",
        "1__235 7___.. 8__765 3___35 4__648 6___32 1_20_2 1___..",
        "8___.. ..579_ 6__3__ 5__..3 1___.. 3__6__ 5__4__ 3__5__"),
    "river": (
        "F C Dm Bb F/A Gm Em7b5 A7",
        "3_5_8_ 7__59_ 8__5_3 6___.. 3_5_8_ b__a98 6_4_2_ 5___..",
        "3___.. 4__..7 ..3589 a___.. 3___.. 4__6__ 4__6__ ..45+_"),
    "bank": (
        "F C/E Dm Bb Gm Dm/F A7 Dm",
        "3_5_8_ 7__59_ 8__5_3 6___68 b__a98 5__31_ 2___+_ 8___..",
        "3__5__ 4__7__ ..3589 a___.. 6__4__ 3__5__ 4__5__ 3___.."),
    "rain": (
        "Gm Dm/F Eb Bb Gm Dm/A Bb A",
        "4___.. ..138_ 6___.. ..368_ 9_86__ 5___.. 3_6_4_ 2___..",
        "..461_ 3___.. ..468_ 3___.. 4___.. ..351_ 6__4__ +__5__"),
    "sleep": (
        "F C/E Dm Bb Gm A Dm Dm",
        "3_5_8_ 7__59_ 8__5_3 6___.. 4_61_4 2___0_ 1_____ ......",
        "...3_5 7___.. ..3589 a___.. 6___.. 5___.. 8_____ ......"),
}
WILLOW_ORDER = [
    ("dew", "harp", "pipe", 0), ("bend", "alto", "harp", 1),
    ("oars", "bow", "alto", 2), ("river", "alto", "harp", 3),
    ("bank", "bow", "harp", 2), ("rain", "hammer", "alto", 0),
    ("oars", "bow", "hammer", 1), ("river", "bow", "pipe", 3),
    ("bank", "pipe", "bow", 3), ("sleep", "harp", "pipe", 0),
]

# A Dorian, 4/4. Syncopated timber knocks lead to the long-short-short
# figure in the guild song. Open fifths on the way to the major dominant.
GUILD = {
    "gate": (
        "Am G D Am F G D E",
        "....5_3_ 2__47_4_ 6_4_1_2_ 3_____.. 1__35_8_ 7___4_2_ 4___6___ 5_____..",
        "........ ....4___ 6___4___ 8___..35 6___..8_ 7___..4_ 6___4___ +___5___"),
    "beams": (
        "Am C G D Am G D E",
        "5_3_1__3 5___7_5_ 4_2_7__4 6_____45 5_3_1__3 7___4_2_ 1_4_6_4_ 5_____35",
        "8___5___ 3___..57 7___4___ 6___4___ 8___5___ 7___..42 4___6___ +_____.."),
    "steps": (
        "Am Em D Am/C F G D/F# E",
        "5_3_1__3 7___5_7_ 8__64_6_ 5_____.. 8___3__5 7___4__5 6_8_9_8_ +_____57",
        "8___5___ 7___2___ 6___4___ 3___5_8_ 3___1___ 2___4___ 4___6___ 5___2___"),
    "guild": (
        "Am G D Am C G D E",
        "5_58__9a 9__75_4_ 6_8_46_8 5_____35 5_58__9a 9__75_4_ 6_8_b_8_ 9____.45",
        "5___3___ 4___2___ 4___6___ 5___3_5_ 7___5___ 4___2___ 4___6___ +___5___"),
    "toast": (
        "Am G D Am F G Em Am",
        "5_58__9a 9__75_4_ 6_8_46_8 5_____35 8_8a__98 7__54_2_ 5_7_9_7_ 8_____..",
        "5___3___ 4___2___ 4___6___ 5___3_5_ 8___6___ 7___4___ 2___5___ 3___1___"),
    "rafters": (
        "C Em D Am G D/F# F E",
        "3_____.. ..57_95_ 6_____.. ..35_85_ 7_45_7__ 6_45_8__ a___8_5_ +_____57",
        "....5_73 2_____.. ....4_68 3_____.. 4___2___ 4___6___ 3___1___ 2___5___"),
    "roof": (
        "Am G D Am F G Am Am",
        "5_58__9a 9__75_4_ 6___8_9_ 8_____.. 3___6___ 7___4___ 1_______ ........",
        "5___3___ 4___2___ 4___6___ 5___3_5_ 8___3___ 2___4___ 8_______ ........"),
}
GUILD_ORDER = [
    ("gate", "cittern", "lute", 1), ("beams", "reed", "lute", 2),
    ("steps", "pipe", "reed", 2), ("guild", "pipe", "cittern", 3),
    ("toast", "cittern", "bow", 3), ("rafters", "hammer", "pipe", 0),
    ("beams", "bow", "hammer", 1), ("guild", "bow", "pipe", 3),
    ("toast", "pipe", "cittern", 3), ("roof", "lute", "reed", 1),
]

# Bass and close voicings for two held notes and an arpeggio.
CHORDS = {
    "G": (43, 55, 59, 62), "G/B": (35, 55, 59, 62),
    "Am": (45, 52, 57, 60), "Am/C": (36, 52, 57, 60),
    "C": (36, 55, 60, 64), "C/E": (40, 55, 60, 64),
    "D": (38, 54, 57, 62), "D/F#": (42, 54, 57, 62),
    "Dm": (38, 53, 57, 62), "Dm/F": (41, 53, 57, 62),
    "Dm/A": (45, 53, 57, 62), "Gm": (43, 55, 58, 62),
    "E": (40, 52, 56, 59), "Em": (40, 55, 59, 64),
    "Em7b5": (40, 55, 58, 62), "Eb": (39, 55, 58, 63),
    "F": (41, 53, 57, 60), "F/A": (45, 53, 57, 60),
    "Bb": (34, 53, 58, 62), "A": (45, 52, 57, 61),
    "A7": (45, 55, 57, 61),
}

MIXOLYDIAN = (0, 2, 4, 5, 7, 9, 10)
MINOR = (0, 2, 3, 5, 7, 8, 10)
DORIAN = (0, 2, 3, 5, 7, 9, 10)
SCORES = {
    "kornwind": ("06 Korn im Wind", CORN, CORN_ORDER, 67, MIXOLYDIAN, 132),
    "weiden": ("07 Unter den Weiden", WILLOW, WILLOW_ORDER, 62, MINOR, 90),
    "zunft": ("08 Zunft der Zimmerleute", GUILD, GUILD_ORDER, 57, DORIAN, 118),
}

# PAL playback rates, using the standard ProTracker period table.
PERIODS = (856, 808, 762, 720, 678, 640, 604, 570, 538, 508, 480, 453,
           428, 404, 381, 360, 339, 320, 302, 285, 269, 254, 240, 226,
           214, 202, 190, 180, 170, 160, 151, 143, 135, 127, 120, 113)
RATE = 3546895 / 428
TAU = np.pi * 2
# Slot order, key at period 428, default level.
VOICES = {
    "pipe": (60, 25), "bow": (60, 32), "reed": (60, 27), "choir": (60, 10),
    "lute": (60, 42), "harp": (60, 39), "hammer": (60, 38), "bass": (36, 39),
    "frame": (60, 44), "rim": (60, 21), "tabor": (60, 32), "bells": (60, 11),
    "cittern": (60, 41), "alto": (60, 27), "psaltery": (60, 36),
}


def instrument(name, key):
    """One-shot signed 8-bit samples. The tracker controls articulation."""
    rng = np.random.default_rng(823 + list(VOICES).index(name))
    t = np.arange(int(RATE * 3)) / RATE
    noise = rng.standard_normal(t.size)
    phase = TAU * t * 440 * 2 ** ((key - 69) / 12)
    if name in ("cittern", "psaltery"):
        # Paired strings: excitation at the pick point, bridge damping,
        # slightly different tuning and attack time on the second course.
        sound = np.zeros_like(t)
        for delay, tuning in ((0, 1), (.008, 1.0035)):
            local = np.maximum(t-delay, 0)
            for n in range(1, 14):
                pick = np.sin((.22 if name == "cittern" else .35)*np.pi*n)
                decay = (2.7 if name == "cittern" else 1.6) + .22*n**1.6
                angle = phase * tuning * n * (1 + .00006*n*n)
                sound += (pick / n**1.04 * np.cos(angle - 1643*delay*n)
                          * np.exp(-decay*local) * np.minimum(1, local/.002))
        sound += signal.lfilter([.4], [1, -.6], noise)*.21*np.exp(-110*t)
        attack = .002
    elif name in ("pipe", "bow", "reed", "choir", "alto"):
        overtones, attack, bend = {
            "pipe": ((1, .17, .09, .045, .02, .01), .035, .23),
            "alto": ((1, .08, .15, .03, .05), .063, .34),
            "reed": ((1, .19, .28, .06, .08, .04, .04), .029, .19),
            "bow": ((1, .55, .31, .19, .11, .09, .06, .04, .03), .075, .37),
            "choir": ((1, .44, .18, .12, .09, .03), .24, .21),
        }[name]
        wobble = TAU * (3.1 * t + .045 * np.sin(7 * t))
        phase += .7 * np.exp(-55*t) + bend * np.sin(wobble) * (1 - np.exp(-5*t))
        sound = sum(a * np.sin(n * phase + .7*n*n)
                    for n, a in enumerate(overtones, 1))
        if name in ("choir", "bow"):
            sound += sum(a * .7 * np.sin(n * phase * .996 + .7*n*n + .8)
                         for n, a in enumerate(overtones, 1))
        breath = signal.lfilter([.45], [1, -.55], noise)
        sound += breath * (.029 + .18 * np.exp(-30*t))
        if name in ("pipe", "alto"):
            sound += (.055 + .25*np.exp(-30*t))*breath
        sound *= (1 + .062*np.sin(wobble + .3)) * np.exp(-.63*t)
    elif name in ("bass", "harp", "lute", "hammer"):
        decay, edge, attack = {
            "bass": (1.53, .32, .012), "lute": (3.7, .9, .004),
            "harp": (1.8, .43, .007), "hammer": (2.25, .72, .002),
        }[name]
        sound = np.sin(phase) + .46 * np.sin(phase * 2.001 + .9)
        if name in ("hammer", "lute"):
            sound += .58 * np.sin(phase * 1.005)
        sound += edge * np.exp(-6*t) * sum(
            a * np.sin(phase * n * (1 + n*n*.00016) + n)
            for n, a in enumerate((.56, .33, .22, .11, .15, .1, .05), 3))
        if name == "hammer":
            sound += .31 * np.sin(phase * 4.014) + .12 * np.sin(phase * 6.05)
        sound += noise * .19 * np.exp(-100*t)
        sound *= np.exp(-decay*t)
    else:
        # Skin modes, pitch drop and the brief buzz of the tabor's gut snare.
        pitch, decay, snap, attack = {
            "frame": (78, 5.3, .3, .0035), "rim": (204, 24, .31, .0018),
            "tabor": (132, 11, .33, .002), "bells": (843, 20, 1.5, .003),
        }[name]
        skin = TAU * (pitch*t - .48*np.exp(-55*t))
        sound = sum(a * np.sin(k*skin) * np.exp(-decay*d*t)
                    for k, a, d in ((1, 1, 1), (1.59, .64, 1.3),
                                    (2.14, .42, 2), (2.91, .21, 2.8)))
        sound += snap * noise * np.exp(-100*t)
        if name in ("tabor", "bells"):
            sound += signal.lfilter([.33, 0, -.33], [1], noise) * np.exp(-28*t)
        t, sound = t[:6400], sound[:6400]
    sound *= np.minimum(t/attack, 1) * np.minimum((t[-1]-t)/.24, 1)
    # A little air around the player also in native MOD playback.
    for delay, strength in ((.037, .10), (.063, .067), (.112, .05)):
        lag = round(delay * RATE)
        sound[lag:] += sound[:-lag] * strength
    sound = np.rint(sound * (122 / np.max(np.abs(sound)))).astype('i1')
    return sound[:len(sound)//2*2].tobytes()


class Module:
    def __init__(self, title):
        self.title = title
        self.rows = {}
        self.row = 0

    def put(self, pos, channel, slot, period, command, value):
        cell = (self.row + pos, channel)
        assert cell not in self.rows, (self.title, cell)
        self.rows[cell] = bytes([(slot & 16) | period >> 8, period & 255,
                                 (slot & 15) << 4 | command, value])

    def note(self, pos, channel, voice, key, strength, duration=None):
        root, volume = VOICES[voice]
        assert -12 <= key - root <= 23, (voice, key)
        volume = round(volume * strength * 1.36)
        assert 0 < volume <= 64
        self.put(pos, channel, list(VOICES).index(voice)+1, PERIODS[key-root+12], 12, volume)
        if duration is not None:
            # A0x: five steps of fade over the final sixteenth before the next attack.
            self.put(pos + duration - 1, channel, 0, 0, 10, (volume + 4)//5)

    def write(self, path):
        bank = bytearray()
        header = bytearray(self.title.encode().ljust(20, b"\0"))
        for name, (root, volume) in VOICES.items():
            data = instrument(name, root)
            header.extend(struct.pack(">22sHBBHH", name.encode(), len(data)//2, 0, volume, 0, 1))
            bank.extend(data)
        count = (self.row + 63)//64
        assert count < 128 and len(header) <= 950
        header = header.ljust(950, b"\0") + bytes([count, 127]) + bytes(range(count)).ljust(128, b"\0") + b"8CHN"
        patterns = bytearray(count * 64 * 8 * 4)
        for (row, channel), cell in self.rows.items():
            start = (row * 8 + channel)*4
            assert start < len(patterns)
            patterns[start:start+4] = cell
        path.write_bytes(header + patterns + bank)

# Arpeggio degrees and the two percussion staves. Lower-case taps are
# ghost notes. The six-eighth dance and the waltz share twelve rows,
# with different accents. Each line contains two alternating bars.
STROKES = {
    "kornwind": ("1.2.3.2...3.", "1...2.3.2.1.", "F...r.T...r.", "F..f..T.r...", "....B.....b."),
    "weiden": ("1.2.3...2...", "1...2.3...2.", "F.......r...", "F...t.....r.", "....b...b..."),
    "zunft": ("1..23...2.3..2..", "1...3.2..13...2.", "F..fT.r.F...T.r.", "F...T..f..F.T...", "..b...b...B...b."),
}
DRUMS = {"F": "frame", "T": "tabor", "R": "rim", "B": "bells"}


def compose(name):
    title, phrases, order, tonic, scale, tempo = SCORES[name]
    song = Module(title[3:][:20])
    notes = {k: tonic + 12*(n//7) + scale[n % 7] for n, k in enumerate("123456789abcde")}
    notes.update({"0": tonic-1, "+": tonic+11})
    strokes = STROKES[name]
    meter = len(strokes[0])
    assert all(len(s) == meter for s in strokes)
    rng = np.random.default_rng(tonic)
    for section, (label, solo, second, level) in enumerate(order):
        staves = [line.split() for line in phrases[label]]
        assert all(len(line) == 8 for line in staves)
        last = section == len(order)-1
        for bar, (chord, melody, answer) in enumerate(zip(*staves)):
            bass, low, middle, high = chord_notes = CHORDS[chord]
            end = last and bar == 6
            if last and bar == 7:
                song.row += meter
                continue
            # The bell channel is free for Fxx on the downbeat.
            if bar == 0 or (last and bar >= 4):
                bpm = tempo + (-5, -1, 1, 4)[level] - (max(0, bar-3)*6 if last else 0)
                song.put(0, 7, 0, 0, 15, bpm)
            feel = (.81, .9, .97, 1.03)[level] * (1, .95, 1, .91, 1.03, 1.01, 1.05, .9)[bar]
            # F natural in the guild song's borrowed VI chord.
            pitch = notes | ({"6": 65} if name == "zunft" and chord == "F" else {})
            for ch, (voice, line) in enumerate(((solo, melody), (second, answer))):
                assert len(line)*2 == meter, (label, line)
                for step, key in enumerate(line):
                    if key in "._":
                        continue
                    length = 1
                    while step+length < len(line) and line[step+length] == "_":
                        length += 1
                    shift = -12 if ch and name != "zunft" else 0
                    strength = (1 if not ch else .61) * feel
                    strength *= (1.04 if step == 0 else .9 if length == 1 else 1)
                    song.note(step*2, ch, voice, pitch[key]+shift, strength, length*2)

            # The foreman calls the tempo alone before the first reply.
            if label == "gate" and bar == 0:
                for pos, hit, key, strength in ((0, "frame", 58, .95), (3, "rim", 60, .76),
                                                (4, "tabor", 61, .88), (6, "rim", 57, .54),
                                                (8, "frame", 60, .76), (12, "tabor", 59, .71)):
                    song.note(pos, 3, hit, key, strength)
                song.row += meter
                continue
            if level or bar % 2 == 0 or bar == 7:
                song.note(0, 2, "bass", bass, feel * (.71 if name == "weiden" else .86), meter)
            if not end and level >= 2 and bar != 7:
                # Pick up the beat with a lighter fifth or octave.
                pos = {"kornwind": 6, "weiden": 8, "zunft": 8}[name]
                pickup = low - 12 if low-12 != bass else bass+12
                song.note(pos, 2, "bass", pickup, feel*.49)
            if level >= 2 or bar in (0, 3, 6, 7):
                for ch, key in ((4, middle if bar%2 else low), (5, high)):
                    song.note(0, ch, "choir", key, feel*(.62 + level*.16), meter)
            pluck = "psaltery" if name == "weiden" or level == 0 else "lute"
            # In a waltz leave air for the flute. In the dance the
            # answering plucked notes land between the melody attacks.
            if name == "weiden" and label in ("dew", "rain", "sleep"):
                pluck = "harp"
            for row, digit in enumerate(strokes[bar%2]):
                if digit == "." or (end and row > 4) or (level == 0 and row % 4):
                    continue
                key = chord_notes[int(digit)]
                if bar in (2, 5, 7) and row >= meter//2 and digit == "1":
                    key += 12
                song.note(row, 6, pluck, key, feel * (.61 if row == 0 else .48) * rng.uniform(.87,1.06))
            if level and not end:
                rhythm = strokes[2+bar%2]
                if label == "gate":
                    rhythm = "F..rT...F...T.r." if bar%2 else "F...T.r..fF.T..."
                elif level == 1:
                    rhythm = rhythm[0] + "."*(meter-1)
                elif bar == 7:
                    rhythm = rhythm[:-6] + ("T.rtf." if level == 3 else "t...r.")
                elif bar == 3:
                    rhythm = rhythm[:-4] + "r.f."
                if name == "weiden":
                    rhythm = "F.......r..." if level == 3 else "F..........."
                for ch, staff in ((3, rhythm), (7, strokes[4])):
                    if ch == 7 and (level < 3 or name == "weiden" or bar in (0,4,7)):
                        continue
                    for row, hit in enumerate(staff):
                        if hit != ".":
                            amount = (.9 if hit.isupper() else .45) * (.55 + level*.15)
                            song.note(row, ch, DRUMS[hit.upper()], int(rng.integers(58, 63)), amount*feel)
            elif not end and bar % 2:
                song.note(meter//2, 7, "hammer", high+12, .29)
            song.row += meter
    return song


def master(source, destination, title, gain):
    # Print the same module with a short diffuse stereo room. No extra
    # voices or percussion in the MP3, so both editions keep the same phrasing.
    rate = 32000
    pcm = subprocess.check_output([
        "ffmpeg", "-v", "error", "-f", "libopenmpt", "-i", str(source),
        "-ar", str(rate), "-ac", "2", "-f", "f32le", "-"])
    mix = np.frombuffer(pcm, dtype="<f4").reshape(-1, 2).copy()
    mono = mix.mean(axis=1)
    rng = np.random.default_rng(734)
    t = np.arange(2*rate)/rate
    for channel in (0, 1):
        room = rng.standard_normal(len(t)) * np.exp(-4*t) * np.clip((t-.035)*25, 0, 1)
        room = signal.lfilter([.35], [1, -.65], room)
        room *= .32 / np.linalg.norm(room)
        room[round(rate * (.026 + .015 * channel))] = .14
        room[round(rate * (.123 - .035 * channel))] = .07
        mix[:, channel] += signal.oaconvolve(mono, room.astype(np.float32))[:len(mix)]
    # Lower the stereo separation of the original tracker hard pans.
    mix = .7*mix + .3*mix.mean(axis=1, keepdims=True)
    mix = .8 * np.tanh(mix*gain)
    mix[-rate:] *= np.linspace(1, 0, rate)[:, None]
    subprocess.run([
        "ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(rate),
        "-ac", "2", "-i", "-", "-c:a", "libmp3lame", "-q:a", "3",
        "-metadata", "title="+title, "-metadata", "album=Wimpeltal",
        str(destination)], input=mix.astype("<f4").tobytes(), check=True)
    print(f"{title}: {len(mix)/rate:.1f} s, {destination.stat().st_size} bytes", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tracks", nargs="*", metavar="TRACK")
    folder = Path(__file__).resolve().parent
    for name in parser.parse_args().tracks or SCORES:
        if name not in SCORES:
            parser.error("choose from " + ", ".join(SCORES))
        title = SCORES[name][0]
        mod = folder / (title + ".mod")
        web = folder.parent / "Wimpeltal.Web" / "wwwroot" / "audio" / (name + ".mp3")
        compose(name).write(mod)
        master(mod, web, title[3:], {"kornwind": 3.86, "weiden": 4.2, "zunft": 4.0}[name])

