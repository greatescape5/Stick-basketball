"""Everything you would tune about the base bodies. Weights are MakeHuman target names and strengths.

Once clothing work starts, only shape-key strengths and face presets may change here. Anything in
BODIES moves the skin that clothes are fitted to.
"""

# "lr:" loads the target on both sides.
BODIES = {
    "M": {
        "height": 1.98,
        "macro": {"gender": 1.0, "age": 0.5, "muscle": 0.74, "weight": 0.5, "proportions": 0.8, "height": 0.7, "cupsize": 0.5, "firmness": 0.5},
        "targets": {
            "arms/measure-upperarm-length-decr": 0.2, "arms/measure-lowerarm-length-decr": 0.1,
            "lr:arms/upperarm-scale-horiz-decr": 0.2, "lr:arms/upperarm-scale-depth-decr": 0.2, "lr:arms/lowerarm-scale-horiz-decr": 0.2, "lr:arms/lowerarm-scale-depth-decr": 0.2,
            "legs/measure-upperleg-height-incr": 0.35, "legs/measure-lowerleg-height-incr": 0.45,
            "lr:hands/hand-scale-incr": 0.15, "lr:feet/foot-scale-incr": 0.6,
            "torso/measure-shoulder-dist-incr": 0.2, "torso/torso-vshape-decr": 0.35, "torso/torso-muscle-dorsi-decr": 0.5, "torso/measure-waist-circ-incr": 0.4,
            "lr:legs/lowerleg-muscle-incr": 0.3,
            "chin/chin-bones-incr": 0.25, "lr:cheek/cheek-bones-incr": 0.25,
        },
    },
    "F": {
        "height": 1.85,
        "macro": {"gender": 0.0, "age": 0.5, "muscle": 0.8, "weight": 0.5, "proportions": 0.8, "height": 0.7, "cupsize": 0.35, "firmness": 0.8},
        "targets": {
            "arms/measure-upperarm-length-incr": 0.3, "arms/measure-lowerarm-length-incr": 0.35,
            "legs/measure-upperleg-height-incr": 0.3, "legs/measure-lowerleg-height-incr": 0.4,
            "lr:hands/hand-scale-incr": 0.1, "lr:feet/foot-scale-incr": 0.45,
            "torso/measure-shoulder-dist-incr": 0.35, "lr:arms/upperarm-shoulder-muscle-incr": 0.1,
            "lr:legs/lowerleg-muscle-incr": 0.2, "lr:cheek/cheek-bones-incr": 0.25,
        },
    },
}

# Every slider is a pair of shape keys, because Unity clamps blend shapes at 0-100.
# "macro" changes a whole-body setting; everything else is a list of targets.
BODY_KEYS = {
    "Weight_Up": {"macro": {"weight": 1.0, "muscle": 0.5}, "stomach/stomach-tone-decr": 0.8, "stomach/stomach-pregnant-incr": 0.25,
                  "torso/torso-scale-depth-incr": 0.6, "torso/torso-scale-horiz-incr": 0.5, "torso/measure-waist-circ-incr": 0.8, "hip/hip-scale-horiz-incr": 0.4,
                  "lr:arms/upperarm-fat-incr": 1.0, "lr:arms/lowerarm-fat-incr": 0.8, "lr:legs/upperleg-fat-incr": 1.0, "lr:legs/lowerleg-fat-incr": 0.8,
                  "neck/neck-double-incr": 0.6, "head/head-fat-incr": 0.6},
    "Weight_Down": {"macro": {"weight": 0.0}},
    "Muscle_Up": {"macro": {"muscle": 1.0}},
    "Muscle_Down": {"macro": {"muscle": 0.3}},
    "Chest_Up": {"torso/measure-bust-circ-incr": 0.35, "torso/torso-muscle-pectoral-incr": 0.6},
    "Chest_Down": {"torso/measure-bust-circ-decr": 0.35, "torso/torso-muscle-pectoral-decr": 0.6},
    "Hips_Up": {"hip/hip-scale-horiz-incr": 0.5, "buttocks/buttocks-volume-incr": 0.5},
    "Hips_Down": {"hip/hip-scale-horiz-decr": 0.4, "buttocks/buttocks-volume-decr": 0.5},
    "Belly_Up": {"stomach/stomach-pregnant-incr": 0.45, "stomach/stomach-tone-decr": 0.7},
    "Belly_Down": {"stomach/stomach-tone-incr": 0.8, "torso/measure-waist-circ-decr": 0.2},
}

FACE_KEYS = {
    "JawWidth": ({"chin/chin-bones-incr": 1.0, "head/head-square": 0.4}, {"chin/chin-bones-decr": 1.0, "head/head-invertedtriangular": 0.4}),
    "Chin": ({"chin/chin-height-incr": 0.5, "chin/chin-prominent-incr": 0.8}, {"chin/chin-height-decr": 0.6, "chin/chin-prominent-decr": 0.7}),
    "Cheekbones": ({"lr:cheek/cheek-bones-incr": 0.55}, {"lr:cheek/cheek-bones-decr": 0.7}),
    "NoseWidth": ({"nose/nose-scale-horiz-incr": 0.6, "nose/nose-width3-incr": 0.6}, {"nose/nose-scale-horiz-decr": 0.6, "nose/nose-width3-decr": 0.6}),
    "NoseLength": ({"nose/nose-scale-vert-incr": 0.8, "nose/nose-scale-depth-incr": 0.4}, {"nose/nose-scale-vert-decr": 0.8, "nose/nose-scale-depth-decr": 0.4}),
    "EyeSize": ({"lr:eyes/eye-scale-incr": 0.8}, {"lr:eyes/eye-scale-decr": 0.7}),
    "EyeSpacing": ({"lr:eyes/eye-trans-out": 0.8}, {"lr:eyes/eye-trans-in": 0.7}),
    "BrowHeight": ({"eyebrows/eyebrows-trans-up": 0.9}, {"eyebrows/eyebrows-trans-down": 0.9}),
    "LipFullness": (
        {"mouth/mouth-upperlip-volume-incr": 0.8, "mouth/mouth-lowerlip-volume-incr": 0.8, "mouth/mouth-upperlip-height-incr": 0.7, "mouth/mouth-lowerlip-height-incr": 0.7},
        {"mouth/mouth-upperlip-volume-decr": 0.7, "mouth/mouth-lowerlip-volume-decr": 0.7, "mouth/mouth-upperlip-height-decr": 0.6, "mouth/mouth-lowerlip-height-decr": 0.6}),
    "EarSize": ({"lr:ears/ear-scale-incr": 0.8}, {"lr:ears/ear-scale-decr": 0.7}),
}

# -100..100 for each face slider: Jaw, Chin, Cheekbones, NoseWidth, NoseLength, EyeSize, EyeSpacing, BrowHeight, LipFullness, EarSize
FACE_ORDER = list(FACE_KEYS)
FACE_PRESETS = {
    "M": [
        ("Default", (0, 0, 0, 0, 0, 0, 0, 0, 0, 0)),
        ("Square", (90, 40, 10, 30, 0, -30, 10, -50, -10, 10)),
        ("Lean", (-70, 30, 80, -40, 40, 0, -20, 20, -20, 20)),
        ("Broad", (60, -10, 30, 100, -10, 10, 40, -10, 90, 0)),
        ("Long", (-20, 100, 30, -10, 90, -20, -40, 30, 10, 60)),
        ("Round", (20, -80, -80, 60, -50, 40, 30, 40, 50, -20)),
        ("Sharp", (-40, 60, 100, -80, 60, -40, 0, -40, -50, -40)),
        ("Young", (-50, -50, -20, 10, -60, 90, 10, 60, 40, 30)),
        ("Heavy", (100, 80, 40, 70, 30, -60, -20, -90, 20, 40)),
        ("Wide-set", (30, 10, 60, 40, 20, 30, 100, 10, 70, -50)),
    ],
    "F": [
        ("Default", (0, 0, 0, 0, 0, 0, 0, 0, 0, 0)),
        ("Heart", (-80, 10, 70, -30, -20, 50, 10, 40, 30, -20)),
        ("Strong", (90, 40, 40, 10, 10, -20, 0, -40, 0, 0)),
        ("Broad", (30, -10, 30, 90, -10, 20, 40, 0, 100, 0)),
        ("Long", (-20, 90, 30, -20, 80, -10, -30, 30, 10, 30)),
        ("Round", (20, -80, -80, 40, -60, 60, 30, 40, 50, -10)),
        ("Sharp", (-50, 40, 100, -80, 40, -20, -10, -20, -40, -40)),
        ("Young", (-40, -50, -20, 0, -70, 100, 10, 60, 30, 20)),
        ("High-cheek", (0, 20, 100, 30, 20, -30, 40, 20, 70, -30)),
        ("Wide-set", (20, 0, 50, 50, 10, 30, 100, 0, 60, -50)),
    ],
}
