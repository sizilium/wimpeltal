"""Four original scores for Wimpeltal. No external samples or MIDI files.

Run python Wimpeltal.Web/spielmusik.py [muehlbach marktsonntag abendrot burgwacht]
with NumPy, SciPy and FFmpeg. Talwind supplies the shared tracker instruments.
Only the encoded performances go into wwwroot.
"""

import argparse
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path
import subprocess

import numpy as np
from scipy import signal

from talwind import RATE, TAU, cycle, play, sample


@dataclass(frozen=True)
class Score:
    title: str
    pitches: dict
    # Each phrase has eight chords, eight melody bars and eight answering bars.
    phrases: dict
    # Name, soloist, answering voice, accompaniment, dynamics, beats per minute.
    order: list
    beats: int
    division: int
    seed: int


def scale(tonic, intervals, **alterations):
    """Scale degrees 1..7, 8..e in the upper octave, 0 below the tonic."""
    notes = {"0": tonic + intervals[-1] - 12}
    for index, key in enumerate("123456789abcde"):
        notes[key] = tonic + intervals[index % 7] + 12 * (index // 7)
    return notes | alterations


MAJOR = (0, 2, 4, 5, 7, 9, 11)
MINOR = (0, 2, 3, 5, 7, 8, 10)
DORIAN = (0, 2, 3, 5, 7, 9, 10)

# The first pitch is the bass. Upper notes stay close across chord changes.
VOICINGS = {
    "C": (36, 55, 60, 64),
    "C/E": (40, 55, 60, 64),
    "C/G": (43, 55, 60, 64),
    "C7": (36, 58, 60, 64),
    "D": (38, 54, 57, 62),
    "D/F#": (42, 54, 57, 62),
    "D7": (38, 54, 60, 62),
    "Dm": (38, 53, 57, 62),
    "Dm/F": (41, 53, 57, 62),
    "Dm/A": (45, 53, 57, 62),
    "Eb": (39, 55, 58, 63),
    "Em": (40, 55, 59, 64),
    "Em/G": (43, 55, 59, 64),
    "Em/B": (47, 55, 59, 64),
    "E": (40, 56, 59, 64),
    "E7": (40, 56, 59, 62),
    "F": (41, 53, 57, 60),
    "F/A": (45, 53, 57, 60),
    "F/C": (36, 53, 57, 60),
    "Fm": (41, 53, 56, 60),
    "F#m": (42, 54, 57, 61),
    "G": (43, 55, 59, 62),
    "G/B": (35, 55, 59, 62),
    "G7": (43, 53, 59, 62),
    "Gm": (43, 55, 58, 62),
    "Gm/Bb": (46, 55, 58, 62),
    "A": (45, 52, 57, 61),
    "A/C#": (37, 52, 57, 61),
    "A7": (45, 55, 57, 61),
    "Asus": (45, 52, 57, 62),
    "Am": (45, 52, 57, 60),
    "Am/G": (43, 52, 57, 60),
    "Bb": (46, 53, 58, 62),
    "Bb/D": (38, 53, 58, 62),
    "Bbm": (46, 53, 58, 61),
    "Bm": (35, 54, 59, 62),
    "B7": (35, 57, 59, 63),
}

# An underscore sustains the preceding note, a dot is a rest. The second
# melodic staff usually sounds one octave below the first.

# Die Brücke am Mühlbach. Three swaying groups of three, a Dorian pipe tune.
# H sharpens the leading note over B7, L is the borrowed minor sixth.
BRIDGE = Score(
    "Die Brücke am Mühlbach",
    scale(64, DORIAN, H=75, L=72),
    {
        "wheel": (
            "Em D/F# G A Em/G D A B7",
            "1__..23_5 2____.... 3__..57_8 6____.... 5__3212__ 0__2__4__ 6___54... 5_____..2",
            "...5__8__ 7__4__2__ ...7__8__ 9__8__6__ ......5__ 7_____... 4__..26__ H_____...",
        ),
        "crossing": (
            "Em G D A Em Bm A Em",
            "3_25__321 0_13__5__ 4_24_5754 6____..54 3_25__578 7_55__2__ 4_26_5423 1_____..2",
            "1_____... 3__5__7__ 2_____4__ ...4__2__ 1__3__5__ 2_____7__ 6__4__... 5__321...",
        ),
        "eddy": (
            "G D/F# Em A G D/F# Em B7",
            "7_58_75__ 4__2420__ 1_235_321 4_____..5 7_58_79__ 7__4__2__ 3__5__878 H_____...",
            "3_____5__ 2__4__... ...3__5__ 6__4__2__ 3__5__7__ 9_____... 8__7__5__ 5__2__H__",
        ),
        "stones": (
            "A G D/F# Em A C B7 Em",
            "6__..54_6 5__..37_5 4_242_420 3_____..5 6__8__9__ a__8__L__ H__52_45H 8_____...",
            "4__6__... 3__5__... 2_____... ...5__3__ 4__6__8__ L_____... 5_____2__ 1__3__5__",
        ),
        "mist": (
            "C G/B Am Em/G D/F# Em/B C B7",
            "L_____5__ 3___2_0__ 1__..4_3_ 5_____... 2__4__7__ 8__5__3__ 1__3__L__ 5_____...",
            "...3__1__ ...5__7__ 4_____... ...3__1__ 4_____2__ ...3__5__ L_____... 2__H__...",
        ),
        "sun": (
            "Em D/F# G D A Em/G F#m B7",
            "..51__3_2 4__2__0__ ..35__7_8 9_____..7 6_48_64__ 5__3_21__ 2_46_49__ H_____..2",
            "1_____5__ 7__4__... 3_____5__ 4__7__9__ 8_____... ...5__8__ 6_____4__ 5__2__...",
        ),
        "home": (
            "Em G D A Em/G D B7 Em",
            "3_25__321 0_13__5__ 4_24_5754 6____..54 3_25__578 9__7__4__ 5__H_959H 8_____...",
            "1_____... 3__5__7__ 2_____4__ ...4__2__ 1__3__5__ 4__2__... H_____5__ 8_____...",
        ),
        "shore": (
            "G D A Em/G C B7 Em Em",
            "7__..5_3_ 4__2__0__ 1_24__6__ 5___3_1__ L__5__3__ 2__H__5__ 8_____... .........",
            "3_____... 2__4__... 4_____... ...3__1__ 3_____... 5__2__... 1_____... 1________",
        ),
    },
    [
        ("wheel", "harp", "flute", "spring", 0.80, 73),
        ("crossing", "flute", "mandola", "brook", 0.96, 78),
        ("eddy", "reed", "harp", "rapids", 0.98, 80),
        ("stones", "fiddle", "flute", "brook", 1.04, 80),
        ("crossing", "mandola", "reed", "spring", 0.91, 76),
        ("mist", "flute", "gamba", "pool", 0.76, 68),
        ("sun", "harp", "fiddle", "spring", 0.86, 76),
        ("eddy", "fiddle", "mandola", "rapids", 1.05, 83),
        ("crossing", "reed", "harp", "brook", 0.98, 81),
        ("home", "flute", "fiddle", "rapids", 1.06, 80),
        ("shore", "harp", "flute", "pool", 0.80, 70),
    ],
    3,
    3,
    726,
)

# Marktsonntag. A duple dance in sixteenths. The steps of the opening dance
# come back first in A minor, then with the second player taking the tune.
MARKET = Score(
    "Marktsonntag",
    scale(60, MAJOR, R=66, S=68, L=70),
    {
        "gate": (
            "C G/B C G Am D7 G G7",
            "5_..5_68 7___.... 8_..8_9a 9___.... 8_6_3_45 R_2_..2_ 5___5_4_ 3_2_..23",
            "..3_..3_ ..2_5_7_ ..5_..5_ ..7_5_2_ 1___..3_ ..6_..6_ ..7_..5_ 4___....",
        ),
        "dance": (
            "C G/B Am G F C/E Dm G7",
            "5__38_58 7_5_2___ 6__58_67 5___..35 6_43.246 5_31..35 4_26_543 2___..23",
            "1___..3_ ..2_..5_ 3___..1_ ..2_5_7_ 4___..4_ ..3_..1_ 2___..6_ 7_5_4_..",
        ),
        "turn": (
            "C G/B Am Em F C/G G7 C",
            "5__38_58 7_5_2___ 6_8_9_8_ a___..98 6_4_689_ 8_5_3_58 7_9_5_7_ 8_____..",
            "1___3_.. 2_..5_.. 1___3_.. 5_7_5_3_ 4___..6_ 5___..3_ 4_2_..5_ 3___1_..",
        ),
        "copper": (
            "G D7 G G7 C Am D7 G",
            "7_..5_79 6_..2_4R 5_7_9_7_ 5___.... 3_..5_38 6_..8_6_ R_9_6_R_ 5___..56",
            "..5_..2_ ..2_..6_ ..2_..5_ 4_5_7_5_ ..1_..3_ ..1_..3_ ..2_..6_ 7_5_2_..",
        ),
        "crowd": (
            "G Em Am D7 G F Dm G7",
            "7_98.757 a_7_5___ 6_87.656 9_6_R___ 7_5_2_57 6_4_1_46 54326_4_ 5_____..",
            "5_..5_.. 3_..3_5_ 1_..3_.. 2_..2_6_ 5___..2_ 4___..1_ 2___..6_ 7_5_4_2_",
        ),
        "ribbon": (
            "Am Em Am E7 Dm Am E Am",
            "8__36_78 7_5_3___ 8__76_58 S___..36 9_8_6_4_ 3_1_..36 S_78.7S_ 6_____..",
            "6___..1_ 3_..5_.. 1___..3_ 3_S_7_.. 4___..2_ 6_..1_.. 3___..7_ 8_6_3_..",
        ),
        "silk": (
            "F C/E Dm Am F Dm E7 E7",
            "6___8_9_ a___..98 9___6_4_ 3___..36 8___6_8_ 9_6_4_2_ 3_7_S_9_ a___....",
            "4_..1_.. 3_5_8_.. 4_..6_.. 1_3_6_.. 4_..6_.. 2_..6_.. S___..7_ S_7_S_7_",
        ),
        "chorus": (
            "F C7 F Bb F/A Dm G G7",
            "8_6_4_68 L_5_3_5_ 6_45.646 9_____.. 8_6_4_68 9_6_4_2_ 5_7_9_b_ 7___..23",
            "4___..6_ 3___..5_ 4___..1_ L_9_6_4_ 1___..6_ 4_..2_.. 2_..5_.. 4_2_..5_",
        ),
        "skip": (
            "C F C G C F D7 G7",
            "..3_5_8_ ..4_6_9_ ..5_8_a_ 9_7_5___ ..3_5_8_ ..4_6_9_ 6_R_2_R_ 5_____..",
            "1_..1_.. 4_..4_.. 3_..3_.. ..2_..7_ 1_..1_.. 4_..4_.. 2___..6_ 7_5_4_2_",
        ),
        "bow": (
            "F C/E Dm G7 C/G G7 C C",
            "6_43.246 5_31..35 4_26_543 2_5_7_9_ 8_5_3_58 7_9_5_7_ 8_..5_.. 8_____..",
            "4___..4_ ..3_..1_ 2___..6_ 7_5_4_.. 3___..1_ 4_2_..5_ 3_..3_.. 1_____..",
        ),
    },
    [
        ("gate", "mandola", "reed", "step", 0.86, 94),
        ("dance", "reed", "lute", "step", 0.99, 101),
        ("turn", "flute", "reed", "heel", 1.04, 103),
        ("copper", "psaltery", "flute", "stall", 0.92, 105),
        ("crowd", "fiddle", "reed", "heel", 1.00, 106),
        ("dance", "mandola", "flute", "stall", 0.94, 101),
        ("turn", "reed", "fiddle", "step", 0.97, 102),
        ("ribbon", "fiddle", "harp", "lace", 0.85, 96),
        ("silk", "flute", "mandola", "lace", 0.78, 92),
        ("ribbon", "psaltery", "fiddle", "stall", 0.90, 98),
        ("chorus", "reed", "mandola", "step", 1.00, 102),
        ("skip", "flute", "reed", "heel", 1.01, 105),
        ("dance", "fiddle", "psaltery", "heel", 1.04, 107),
        ("turn", "psaltery", "fiddle", "stall", 0.94, 105),
        ("copper", "reed", "flute", "step", 0.93, 102),
        ("crowd", "mandola", "reed", "stall", 0.95, 104),
        ("chorus", "fiddle", "flute", "heel", 1.02, 105),
        ("skip", "psaltery", "mandola", "step", 1.03, 108),
        ("dance", "flute", "fiddle", "heel", 1.03, 108),
        ("bow", "reed", "flute", "heel", 1.06, 101),
    ],
    2,
    4,
    853,
)

# Abendrot über den Zinnen. A quiet four-beat nocturne. A natural (3)
# darkens to Ab (L) on the return of the evening horn. H leads into D minor.
EVENING = Score(
    "Abendrot über den Zinnen",
    scale(65, MAJOR, H=73, L=68),
    {
        "distance": (
            "F C/E Dm Bb F/A Gm Bb C",
            "3_____.. ..2_5___ 6____5_3 4_____.. 1_______ ..2_4_62 1___4___ 2_____..",
            "1___5___ 0_______ ..1_3___ 6___5_4_ ..3_5_3_ 2_______ ..6_4_.. 5_____..",
        ),
        "lanterns": (
            "F C Dm F/A Bb F/A Gm C7",
            "3__21_5_ 2_____02 3__56_8_ 5_____.. 4__56_1_ 3___..21 2___46_4 5_____..",
            "1_____.. 5___2___ 6_____3_ 1___3_5_ 6_______ ..1_3___ 4___2___ ..4_2_0_",
        ),
        "arc": (
            "F C/E Dm Am Bb Gm C7 F",
            "3__21_5_ 2_____02 3__56_8_ 7_____.. 8___6_4_ 2__46_9_ 8__75_7_ 8_____..",
            "1_____.. 5___2___ 6_____3_ 5___3_.. 4_____1_ 2___4___ 5___2___ 3___1_..",
        ),
        "watch": (
            "Dm A/C# F/C G/B Bb F/A Gm A7",
            "6___5_3_ H_____.. 1___3_5_ 2_____.. 4___6_8_ 5___3_1_ 2__46_2_ 3_____..",
            "..3_1___ 3___H_.. ..5_3___ 2___5_.. ..1_4___ ..1_5___ 4___2___ H___3_..",
        ),
        "shadows": (
            "Dm Bb F/A C Dm Bb Gm C7",
            "6_____.. ..1_4_68 5_____.. ..7_9_75 6___5_3_ 4___6_8_ 9__86_4_ 5_____..",
            "3___1_3_ 4_______ 3___1_3_ 2_______ ..3_6___ ..1_4___ 2___4___ ..4_2_0_",
        ),
        "glow": (
            "Bb C Am Dm Gm F/A Bb C7",
            "8___6_4_ 5___7_9_ a_____95 6_____.. 9___8_6_ 5__31_3_ 4___6_8_ 7_____..",
            "4_____.. 2_____.. 3___5___ 1___3_6_ 4___2___ 3_____.. 1___4___ ..5_4_2_",
        ),
        "horn": (
            "F Fm C/E F/A Bb Bbm F/C C7",
            "3_____1_ L_____.. 2__05_2_ 3_____.. 6___8_6_ H_____.. 5___3_1_ 2_______",
            "..5_3___ 1___5___ ..0_2___ 1___3_5_ 4_______ 4___1___ ..5_3___ 4___2_0_",
        ),
        "lights": (
            "Bb F/A Gm C7 F Bb F F",
            "4___6_8_ 5___3_1_ 2__46_2_ 5_____.. 3__21_5_ 4___6_4_ 3___1___ ........",
            "1_______ ..3_1___ 4_____.. 2___4_0_ 1_____.. 6___4___ 5___3___ 1_______",
        ),
    },
    [
        ("distance", "horn", "harp", "bells", 0.75, 72),
        ("lanterns", "flute", "gamba", "embers", 0.90, 76),
        ("arc", "fiddle", "harp", "sky", 0.96, 78),
        ("watch", "gamba", "psaltery", "lamp", 0.82, 74),
        ("shadows", "harp", "flute", "bells", 0.77, 73),
        ("glow", "fiddle", "horn", "sky", 1.02, 79),
        ("lanterns", "mandola", "fiddle", "lamp", 0.85, 76),
        ("horn", "horn", "harp", "embers", 0.80, 72),
        ("arc", "flute", "fiddle", "sky", 0.99, 78),
        ("lights", "harp", "horn", "bells", 0.78, 69),
    ],
    4,
    2,
    739,
)

# Die letzte Wacht. A call across the walls, two assaults separated by a
# night watch, a broad counterattack and a return to the open dominant.
# P is the Phrygian second, H the leading note, R the major third.
WATCH = Score(
    "Die letzte Wacht",
    scale(62, MINOR, H=73, P=63, R=66, K=71),
    {
        "signal": (
            "Dm Bb Gm A7 Dm Bb C A",
            "1__15_4_ 3___..13 4__46_8_ H___5_.. 1__15_4_ 3_6___5_ 4_27_42_ H___..5_",
            "1___..5_ 6_3_1___ 4___..6_ 5___H_2_ 1___..5_ 6___3___ 2___4___ 5___22H_",
        ),
        "walls": (
            "Dm C Bb A Dm/F Gm Asus A7",
            "8__58_9_ 7_4_2___ 6__36_8_ H_5_2___ 3_13_45_ 6_46_78_ 9___8___ H_____..",
            "1_1_5_.. 7___4_2_ 6_6_3_.. 5___2_H_ 1___3___ 4___6___ 5_555_.. 5__52_5_",
        ),
        "rush": (
            "Dm Dm/F C Gm Bb Gm A A7",
            "15531554 35_48_5_ 24472442 46_58_6_ 63386335 468_9_8_ H_95_2H_ 5___..55",
            "1___..5_ 3_1_..3_ 2___..4_ 4_1_..4_ 6___..3_ 4___6___ 5___2___ H_5_2_..",
        ),
        "pass": (
            "Dm Bb F C Dm Bb Gm A7",
            "5___3_15 6___8_6_ 5__78_a_ 9___7_.. 8___5_35 6_8_a_8_ b__a9_8_ H___5_..",
            "1__15_.. 3_6_..3_ 3__35_.. 2_4_..7_ 1__15_.. 3_6_..3_ 4___6___ 5_2_H_..",
        ),
        "riders": (
            "F C Gm Dm Bb F/A Gm C7",
            "a_7_5_35 7_4_2_47 6__46_78 5___..35 6_8_68a_ 7_5_35a_ b_a_9_8_ 7___..79",
            "3___..3_ 2___..4_ 4___..6_ 1_5_3_.. 3___..6_ 3___..5_ 4_46_4__ 2_4_3_2_",
        ),
        "ridge": (
            "F C/E Dm Am Bb Gm A7 Dm",
            "a__79_a_ 9__47_9_ 8__58_9_ 7___5_.. 6_8_a_8_ 6_4_1_46 5_H_9_H_ 8_____..",
            "3___..5_ 2___..4_ 1___..3_ 5_2_..7_ 3___..6_ 4___..6_ 2___..5_ 1_15_4_3",
        ),
        "breach": (
            "Gm Dm/F Eb Dm Gm Eb A A7",
            "4_4_6_54 3_3_5_43 P_P_4_3P 1___..11 4_6_8_64 P_4_6_4P 2__25_H_ 9___H___",
            "1___..1_ 1___..5_ 6___..4_ 5_4_3_1_ 4___..1_ 6___..4_ 5___..5_ 5_555_..",
        ),
        "embers": (
            "Dm Bb Gm Dm/F Eb Gm Asus A",
            "1_____.. ..3_6_5_ 4___1___ 3_____.. P___4_6_ 8___..64 5___8___ H_____..",
            "5___3_1_ 6_______ ..4_6_4_ ..5_3_1_ 4_____.. 6___4_.. 2_____.. 5_2_H_..",
        ),
        "night": (
            "Gm Dm Bb F/A Gm Dm A7 Dm",
            "..1_4_68 5___3_.. ..3_6_8a 7___5_.. 4__16_54 3___..15 H___2_5_ 1_____..",
            "4___..6_ 1___..3_ 3___..6_ 3___..5_ 1___..4_ 5___3___ 5___H___ 5_4_3_..",
        ),
        "return": (
            "Bb C Dm Dm/F Gm Bb A A7",
            "3_6_..36 4_7_..47 5_8_..58 a___9_8_ 6__48_64 3__16_31 2_5_H_9_ 5___555_",
            "1___3___ 2___4___ 3___5___ 1_5_3_.. 4___6___ 6___3___ 5_2_..H_ 5___22H_",
        ),
        "iron": (
            "Dm C Dm Bb Gm Dm/F Eb A7",
            "1_115_11 2_224_22 3_335_43 6___..65 4_446_44 3_335_33 P_4_6_4P 2___5_..",
            "..5___3_ ..7___4_ ..5___3_ 6_8_6_3_ ..6___4_ ..5___3_ 6___4___ 5_2_H_..",
        ),
        "arrows": (
            "Dm Bb Gm A Dm C Bb A7",
            "8_53.135 6_31.136 4_16.146 5_2H.25H 8_58a_85 7_479_74 6_368_63 5__52_H_",
            "1___5___ 3___6___ 4___6___ 2___5___ 1_____5_ 2_____4_ 3_____6_ 5_55H_..",
        ),
        "banner": (
            "D G D/F# A Bm G Asus A",
            "5___R_15 K___8_9_ 5__R2_R_ 5___..25 K_R_5_K_ 8_4_K_8_ 9___8___ H___..5_",
            "1__15_.. 4___..K_ 1___5___ 2_H_5_.. K___R___ 4___1___ 2___5___ 5_2_H_..",
        ),
        "break": (
            "D D7 Gm Bb Dm/A Gm A7 Dm",
            "8__95_R_ 7__85_R_ 6___4_16 8___a_8_ 5__35_8_ b_8_6_4_ 2_5_H_9_ 8_____..",
            "1___5___ R___5___ 4_1_..4_ 3_6_..3_ 1___5___ 4___6___ 5___2___ 1_15_4_3",
        ),
        "counter": (
            "Dm C/E F Gm Dm/F C Bb A7",
            "5_35_18_ 7_47_29_ a_7_a_79 b___8_.. a_85_35_ 9_74_24_ 8_63_13_ 2_5_H_..",
            "1___..3_ 2___..4_ 3___..5_ 4__46_8_ 3___..1_ 2___..7_ 6___..3_ 5_2_H_5_",
        ),
        "hold": (
            "Gm Bb Dm/A Dm/F Gm Eb Asus A7",
            "8___4_68 a___..86 5___3_15 8___..53 4_16_4_1 P_46_4_P 2___1___ H___5_..",
            "4_446_.. 3_336_.. 1_115_.. 3_335_.. 4___6___ 6___4___ 5___2___ 5__52_H_",
        ),
    },
    [
        ("signal", "horn", "gamba", "alarm", 1.05, 120),
        ("walls", "fiddle", "horn", "march", 0.99, 121),
        ("rush", "fiddle", "brass", "gallop", 1.02, 126),
        ("pass", "brass", "fiddle", "charge", 1.07, 124),
        ("signal", "gamba", "reed", "pursuit", 0.92, 122),
        ("riders", "fiddle", "horn", "gallop", 0.98, 126),
        ("ridge", "horn", "fiddle", "charge", 1.04, 123),
        ("breach", "brass", "gamba", "siege", 1.07, 116),
        ("embers", "gamba", "harp", "hush", 0.76, 104),
        ("night", "flute", "horn", "hush", 0.79, 102),
        ("return", "horn", "mandola", "pursuit", 0.89, 110),
        ("walls", "reed", "gamba", "march", 0.95, 118),
        ("iron", "gamba", "brass", "siege", 1.03, 122),
        ("arrows", "fiddle", "horn", "gallop", 1.02, 128),
        ("counter", "brass", "fiddle", "charge", 1.07, 127),
        ("hold", "horn", "gamba", "march", 0.96, 121),
        ("signal", "brass", "fiddle", "siege", 1.05, 121),
        ("rush", "mandola", "horn", "pursuit", 0.94, 125),
        ("arrows", "reed", "fiddle", "gallop", 0.98, 128),
        ("iron", "fiddle", "horn", "march", 1.01, 124),
        ("breach", "gamba", "fiddle", "pursuit", 0.93, 117),
        ("night", "horn", "psaltery", "hush", 0.82, 106),
        ("return", "fiddle", "gamba", "march", 0.94, 114),
        ("banner", "brass", "fiddle", "charge", 1.05, 120),
        ("break", "horn", "brass", "siege", 1.03, 123),
        ("riders", "mandola", "fiddle", "pursuit", 0.94, 128),
        ("ridge", "brass", "horn", "charge", 1.04, 126),
        ("pass", "fiddle", "gamba", "march", 0.99, 124),
        ("arrows", "mandola", "brass", "gallop", 1.02, 129),
        ("counter", "fiddle", "horn", "charge", 1.06, 128),
        ("walls", "horn", "brass", "siege", 1.05, 123),
        ("hold", "brass", "fiddle", "alarm", 1.03, 120),
    ],
    4,
    2,
    945,
)


# The extra instruments also use short 8-bit cycles. Varying the harmonic
# balance during the attack keeps the calls, bows and double courses distinct.
SUSTAINED = {
    # attack, release, settled spectrum, stronger upper partials
    "horn": (
        0.077,
        0.20,
        (1, 0.54, 0.30, 0.15, 0.07, 0.03),
        (0, 0.33, 0.64, 0.41, 0.25, 0.16, 0.09),
    ),
    "brass": (
        0.034,
        0.15,
        (1, 0.83, 0.56, 0.36, 0.28, 0.20, 0.14, 0.09),
        (0, 0.12, 0.32, 0.64, 0.56, 0.43, 0.32, 0.21, 0.12, 0.07),
    ),
    "gamba": (
        0.055,
        0.19,
        (1, 0.47, 0.45, 0.24, 0.20, 0.17, 0.11, 0.09),
        (0, 0.15, 0.24, 0.29, 0.44, 0.28, 0.19, 0.08, 0.05),
    ),
    "fiddle": (
        0.038,
        0.15,
        (1, 0.55, 0.42, 0.22, 0.28, 0.17, 0.13, 0.09, 0.04),
        (0, 0.13, 0.31, 0.57, 0.39, 0.23, 0.25, 0.18, 0.07),
    ),
}


@lru_cache(512)
def instrument(name, key, duration):
    if name not in SUSTAINED and name not in (
        "mandola",
        "psaltery",
        "kettle",
        "tabor",
        "cymbal",
    ):
        return sample(name, key, duration)
    attack, release = 0.003, 0.28
    if name in SUSTAINED:
        attack, release, body, edge = SUSTAINED[name]
        attack = min(attack, duration * 0.35)
    elif name == "psaltery":
        release = 0.73
    t = np.arange(round((duration + release) * RATE)) / RATE
    f = 440 * 2 ** ((key - 69) / 12)
    phase = f * t
    noise = np.random.default_rng(340 + key).standard_normal(len(t))
    if name in SUSTAINED:
        bowed = name in ("gamba", "fiddle")
        vibrato = (0.00018 if bowed else 0.00006) * np.sin(
            TAU * (4.7 + key % 5 * 0.12) * t
        )
        phase += f * (0.00050 * np.exp(-64 * t) + vibrato * (1 - np.exp(-3 * t)))
        tone = 0.72 * play(cycle(body), phase)
        tone += 0.28 * play(cycle(body), phase * (1.0028 if bowed else 0.9981))
        bright = (
            0.21 * np.exp(-10 * t)
            if bowed
            else 0.32 * (1 - np.exp(-26 * t)) * np.exp(-2.6 * t)
        )
        tone += bright * play(cycle(edge), phase)
        tone += signal.lfilter([0.3], [1, -0.70], noise) * (
            0.008 + 0.083 * np.exp(-37 * t)
        )
        tone *= 0.88 + 0.12 * np.cos(4.5 * t)
    elif name in ("psaltery", "mandola"):
        # A harder hammer excites two nearly unison metal strings. The
        # mandola course has a softer pick and damps more quickly.
        metal = name == "psaltery"
        wave = cycle((1, 0.37, 0.18, 0.10, 0.09))
        tone = 0.57 * play(wave, phase) + 0.43 * play(
            wave, phase * (1.0036 if metal else 0.997)
        )
        tone += (
            0.44
            * play(cycle((0, 0.33, 0.43, 0.16, 0.26, 0.28, 0.19, 0.08)), phase)
            * np.exp(-9 * t)
        )
        if metal:
            tone += 0.16 * np.sin(TAU * phase * 3.018) * np.exp(-4 * t)
            tone += 0.09 * np.sin(TAU * phase * 5.084) * np.exp(-3 * t)
        tone += noise * 0.11 * np.exp(-157 * t)
        tone *= np.exp((-1.95 if metal else -3.54) * t)
    elif name == "kettle":
        # Drumhead with a small pitch drop, two resonant modes and a felt hit.
        phase -= 0.24 * np.exp(-53 * t)
        tone = np.sin(TAU * phase) * np.exp(-4.2 * t)
        tone += 0.36 * np.sin(TAU * phase * 1.499) * np.exp(-6 * t)
        tone += 0.22 * np.sin(TAU * phase * 2.008) * np.exp(-9 * t)
        tone += 0.45 * signal.lfilter([0.24], [1, -0.76], noise) * np.exp(-75 * t)
    elif name == "tabor":
        tone = 0.68 * np.sin(TAU * phase) * np.exp(-21 * t)
        tone += 0.48 * np.sin(TAU * phase * 1.62) * np.exp(-33 * t)
        tone += (
            0.46 * signal.lfilter([0.55, 0, -0.55], [1, -0.44], noise) * np.exp(-17 * t)
        )
    else:
        tone = signal.lfilter([0.42, 0, -0.42], [1, -0.29], noise) * np.exp(-3.8 * t)
    envelope = (
        np.minimum(1, t / attack) * np.clip(1 - (t - duration) / release, 0, 1) ** 2
    )
    return (tone * envelope).astype(np.float32)


# Lead gain. The answering voice plays more softly. Horns and lower strings
# double each other in octaves in the high-energy passages of the siege.
LEVEL = {
    "flute": 0.46,
    "reed": 0.44,
    "fiddle": 0.70,
    "gamba": 0.69,
    "brass": 0.66,
    "horn": 0.67,
    "mandola": 0.67,
    "psaltery": 0.60,
    "harp": 0.61,
    "lute": 0.64,
}


class Bar:
    def __init__(self, out, rng, start, step, level, chord, index, closing):
        self.out, self.rng, self.start, self.step = out, rng, start, step
        self.level, self.index, self.closing = level, index, closing
        self.bass, *self.chord = VOICINGS[chord]

    def note(self, voice, pitch, pos, length, gain, pan=0):
        onset = self.start + pos * self.step + self.rng.uniform(-0.006, 0.006)
        start = round(onset * RATE)
        # Quantised gates let a whole section share a small instrument cache.
        wave = instrument(voice, pitch, max(0.03, round(50 * length * self.step) / 50))
        level = gain * self.level * self.rng.uniform(0.93, 1.05)
        for channel, side in enumerate((-1, 1)):
            self.out[start : start + len(wave), channel] += wave * (
                level * np.sqrt((1 + side * pan) / 2)
            )

    def line(self, score, notes, voice, answer=False, double=False):
        assert len(notes) == score.beats * score.division and "._" not in notes, notes
        pan = 0.32 if answer else -0.09
        octave = -12 if answer or voice == "gamba" else 0
        for pos, symbol in enumerate(notes):
            if symbol in "._":
                continue
            rest = notes[pos + 1 :]
            hold = 1 + len(rest) - len(rest.lstrip("_"))
            pitch = score.pitches[symbol] + octave
            gain = LEVEL[voice] * (0.53 if answer else 1)
            gain *= 1 if pos % score.division == 0 else 0.87
            if hold == 1:
                gain *= 0.89
            gate = hold - (0.24 if score is MARKET else 0.13)
            if (
                not answer
                and voice in ("reed", "flute", "fiddle")
                and pos == 0
                and hold >= 2
            ):
                if self.index in (2, 6) and score is not WATCH and symbol in "23456789":
                    self.note(
                        voice,
                        score.pitches[str(int(symbol) - 1)],
                        -0.31,
                        0.26,
                        gain * 0.64,
                        pan,
                    )
            self.note(voice, pitch, pos, gate, gain, pan)
            if double and hold >= 2 and not answer:
                self.note(
                    "horn" if voice == "gamba" else "gamba",
                    pitch + 12 if voice == "gamba" else pitch - 12,
                    pos + 0.05,
                    gate,
                    gain * 0.44,
                    -0.34,
                )

    def roll(self, voice, pattern, length, gain, pan):
        notes = self.chord + [n + 12 for n in self.chord]
        for pos, symbol in enumerate(pattern):
            if symbol != ".":
                self.note(
                    voice,
                    notes[int(symbol)],
                    pos,
                    length,
                    gain * (0.88 if pos % 2 else 1),
                    pan,
                )

    def strings(self, length, gain):
        for i, note in enumerate(self.chord):
            self.note("strings", note, i * 0.045, length - 0.3, gain, -0.28 + i * 0.29)

    def second_bass(self):
        # Keep the walking bass consonant even underneath a chord inversion.
        steps = [(pitch - self.bass) % 12 for pitch in self.chord]
        return self.bass + min(steps, key=lambda d: abs(d - 7))

    def bridge(self, style):
        n, i = self.note, self.index
        n("bass", self.bass, 0, 3.7, 0.52)
        if self.closing:
            self.strings(7, 0.19)
            self.roll("harp", "01234....", 3, 0.29, -0.35)
            return
        pattern = {
            "spring": ("012.1.21.", "01.2.132."),
            "pool": ("0..1..2..", "0.1...21."),
            "brook": ("0.121.21.", "0.12.10.1"),
            "rapids": ("012.1201.", ".12.2101."),
        }[style][i % 2]
        self.roll(
            "harp" if style in ("spring", "pool") else "lute", pattern, 1.8, 0.32, -0.39
        )
        if style != "spring":
            self.strings(8.75, 0.14 if style == "pool" else 0.12)
        if style in ("brook", "rapids") and i != 7:
            n("bass", self.second_bass(), 6, 1.8, 0.36)
            n("drum", 0, 0, 1, 0.30)
            n("rim", 0, 3, 0.55, 0.15, 0.26)
            n("brush", 0, 6, 0.75, 0.063, -0.38)
            if style == "rapids":
                n("bass", self.bass + 12, 3, 1.1, 0.21)
                n("brush", 0, 5, 0.55, 0.041, -0.19)
                for pos in (3, 6):
                    for j in (1, 2):
                        n("mandola", self.chord[j], pos + 0.06 * j, 0.7, 0.19, 0.43)
        if i in (1, 5) and style in ("spring", "pool"):
            n("chime", self.chord[2] + 12, 6, 2.5, 0.13, 0.46)

    def market(self, style):
        n, i = self.note, self.index
        n("bass", self.bass, 0, 2.8, 0.53)
        if self.closing:
            self.roll("mandola", "0123....", 3, 0.30, -0.38)
            n("drum", 0, 0, 2, 0.39)
            return
        if style in ("lace", "stall"):
            self.roll(
                "harp" if style == "lace" else "lute",
                ("0..12.1.", "0.1.2.10")[i % 2],
                2.1,
                0.36,
                -0.38,
            )
            if style == "lace":
                self.strings(7.8, 0.14)
                return
        else:
            # Quick upstrokes follow the bass on both offbeats.
            for pos in (2, 6):
                for j in (0, 1, 2):
                    n(
                        "mandola",
                        self.chord[j],
                        pos + j * 0.082,
                        0.95,
                        0.22 if pos == 2 else 0.18,
                        -0.40,
                    )
            if style == "heel":
                self.roll("lute", ("0..1.2..", "0...21..")[i % 2], 1.75, 0.28, 0.38)
                self.strings(7.4, 0.095)
        if i != 7:
            n("bass", self.second_bass(), 4, 2, 0.34)
            n("drum", 0, 0, 1.5, 0.27)
            n("rim", 0, 4, 0.65, 0.20, 0.25)
            if style == "heel":
                n("brush", 0, 2, 0.7, 0.079, -0.21)
                n("brush", 0, 6, 0.7, 0.061, -0.21)
            if i in (3, 6):
                n("drum", 0, 7, 0.83, 0.15)

    def evening(self, style):
        n, i = self.note, self.index
        n("bass", self.bass, 0, 4.7, 0.48)
        self.strings(7.45, 0.19 if style == "sky" else 0.16)
        if self.closing:
            self.roll("harp", "01234...", 3, 0.25, -0.36)
            return
        pattern = {
            "bells": ("0..1.2..", "0.1...2."),
            "embers": ("0.12.1.0", "0.1.2.10"),
            "sky": ("012.32.1", "0.121.23"),
            "lamp": ("0.1..21.", "0..1.2.1"),
        }[style][i % 2]
        self.roll("lute" if style == "lamp" else "harp", pattern, 2.55, 0.31, -0.39)
        if style in ("bells", "sky") and i in (0, 3, 5):
            n("chime", self.chord[2] + 12, 4.07, 2.4, 0.11, 0.49)
            n("chime", self.chord[1] + 12, 6.09, 1.9, 0.084, 0.49)
        if style in ("sky", "embers") and i != 7:
            n("gamba", self.bass, 0.15, 6.9, 0.23, 0.04)
            n("bass", self.second_bass(), 4, 2.65, 0.32)
            if style == "sky" and i % 2 == 0:
                n("brush", 0, 6, 0.6, 0.040, -0.26)

    def siege(self, style):
        n, i = self.note, self.index
        n("bass", self.bass, 0, 3.1, 0.50)
        if style == "hush":
            self.strings(7.7, 0.19)
            self.roll("harp", ("0..1.2..", "0.1.21..")[i % 2], 2.5, 0.32, -0.39)
            if i in (0, 4, 7):
                n("kettle", self.bass, 0, 3.5, 0.21)
            return
        heavy = style in ("alarm", "siege", "charge")
        running = style in ("pursuit", "gallop")
        low = self.second_bass()
        # Short, accented lower strings and contrasting sustained upper desks.
        if style in ("alarm", "siege"):
            n("gamba", self.bass, 0, 3.6, 0.33, -0.24)
            n("gamba", low, 4, 2.5, 0.29, -0.24)
        else:
            for pos in (0, 1, 3, 4, 5, 7) if running else (0, 2, 4, 6):
                n(
                    "gamba",
                    low if pos in (3, 6) else self.bass,
                    pos,
                    0.70 if running else 1.08,
                    0.34 if pos % 2 == 0 else 0.25,
                    -0.27,
                )
        if style != "pursuit":
            self.strings(7.5, 0.16 if heavy else 0.12)
        pattern = {
            "alarm": ("0...1.0.", "0..12..."),
            "march": ("0.10.210", "0.1.21.0"),
            "pursuit": ("01.21012", "0.1201.2"),
            "siege": ("0.0.1.0.", "0..12.10"),
            "gallop": ("01210121", "01020120"),
            "charge": ("01.212.1", "012.0121"),
        }[style][i % 2]
        self.roll("mandola" if running else "lute", pattern, 1.37, 0.29, 0.41)
        n("bass", low if i % 2 else self.bass, 4, 2.1, 0.37)
        n("kettle", self.bass, 0, 2.9, 0.44 if heavy else 0.32)
        if heavy:
            n("kettle", low, 4, 2.5, 0.34)
            if i in (0, 4):
                n("cymbal", 37 + i, 0, 4.0, 0.099, -0.31)
        if style in ("march", "charge", "gallop"):
            for pos in (2, 6):
                n("tabor", 55 + i % 2, pos, 1, 0.22, 0.26)
                if i in (1, 5):
                    n("tabor", 55, pos - 0.17, 0.39, 0.11, 0.21)
            if running:
                for pos in (1, 3, 5, 7):
                    n("brush", 0, pos, 0.65, 0.054, -0.37)
        elif style == "siege":
            n("tabor", 52, 4, 1.15, 0.27, 0.23)
            n("drum", 0, 3.5, 0.7, 0.16)
        elif style == "pursuit":
            for pos in (2, 5, 6):
                n("rim", 0, pos, 0.58, 0.165, -0.32)
        if i in (3, 7):
            # Soft pickups and rolls lead into the new phrase instead of a rest.
            for j in range(2 if i == 3 else 4):
                n("tabor", 55 + j % 2, 6 + j * 0.5, 0.47, 0.085 + 0.038 * j, 0.24)
            n("kettle", low, 7, 0.94, 0.20)


def conduct(score):
    """Flux within eight-bar phrases, with a ritardando only for closed endings."""
    for section, (theme, solo, reply, style, level, bpm) in enumerate(score.order):
        parts = score.phrases[theme]
        final = score is not WATCH and section == len(score.order) - 1
        for i, (chord, tune, answer) in enumerate(
            zip(*(p.split() for p in parts), strict=True)
        ):
            pace = 60 / (bpm * score.division)
            if final and i >= 5:
                pace *= (1.035, 1.09, 1.17)[i - 5]
            elif i == 7 and score is not WATCH:
                pace *= 1.034
            swell = (1, 0.96, 1.01, 0.93, 1.02, 1.05, 1.09, 0.95)[i]
            yield (
                (pace, level * swell, chord, i, final and i == 7),
                (tune, solo, answer, reply, style),
            )


def performance(score):
    rng = np.random.default_rng(score.seed)
    meter = score.beats * score.division
    bars = list(conduct(score))
    total = sum(timing[0] for timing, _ in bars) * meter
    out = np.zeros((round((total + 5) * RATE), 2), np.float32)
    start = 0.018 if score is WATCH else 0.052
    for timing, (tune, solo, answer, reply, style) in bars:
        bar = Bar(out, rng, start, *timing)
        bar.line(score, tune, solo, double=style in ("charge", "alarm", "siege"))
        bar.line(score, answer, reply, answer=True)
        if score is BRIDGE:
            bar.bridge(style)
        elif score is MARKET:
            bar.market(style)
        elif score is EVENING:
            bar.evening(style)
        else:
            bar.siege(style)
        start += timing[0] * meter

    # Early reflections and a diffuse, darker stereo tail. Slightly longer
    # decay for the evening calls over the valley.
    t = np.arange(RATE * 2) / RATE
    mono = out.mean(axis=1)
    for channel in (0, 1):
        ir = rng.normal(size=len(t)) * np.exp((-3.7 if score is EVENING else -5) * t)
        ir *= np.clip((t - 0.026) * 28, 0, 1)
        ir = signal.lfilter([0.30], [1, -0.70], ir)
        ir *= (0.29 if score is EVENING else 0.23) / np.linalg.norm(ir)
        ir[round((0.024 + 0.017 * channel) * RATE)] += 0.12
        ir[round((0.105 - 0.034 * channel) * RATE)] += 0.07
        out[:, channel] += signal.oaconvolve(mono, ir.astype(np.float32))[: len(out)]
    if score is WATCH:
        # Fold the release of the last bar into the opening at the exact beat.
        end = round(total * RATE)
        out[: len(out) - end] += out[end:]
        out = out[:end]
        ramp = np.linspace(0, 1, round(0.007 * RATE))[:, None]
        out[: len(ramp)] *= ramp
        out[-len(ramp) :] *= ramp[::-1]
    else:
        out = out[: round((start + 1.45) * RATE)]
        out[-RATE:] *= np.linspace(1, 0, RATE)[:, None]
    return out


# Pre-saturation trim for the level of Talwind (-15.5 LUFS integrated).
TRACKS = {
    "muehlbach": (BRIDGE, 0.77),
    "marktsonntag": (MARKET, 0.76),
    "abendrot": (EVENING, 0.91),
    "burgwacht": (WATCH, 0.65),
}


def encode(name):
    score, gain = TRACKS[name]
    mix = performance(score)
    mix = np.tanh(mix * gain) * 0.68
    target = Path(__file__).parent / "wwwroot" / "audio" / (name + ".mp3")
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
            "title=" + score.title,
            "-metadata",
            "album=Wimpeltal",
            str(target),
        ],
        input=mix.astype("<f4", copy=False).tobytes(),
        check=True,
    )
    print(f"{name}: {len(mix) / RATE:.2f} s, {target.stat().st_size} bytes", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tracks", nargs="*", metavar="TRACK")
    names = parser.parse_args().tracks or TRACKS
    for name in names:
        if name not in TRACKS:
            parser.error("choose from " + ", ".join(TRACKS))
    for name in names:
        encode(name)
