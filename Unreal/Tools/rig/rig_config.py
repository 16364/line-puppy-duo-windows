"""Skeleton layout, part seeds and prop rules for the two puppies.

All coordinates are glTF world space of the source model, in metres:
X = the character's left, Y = up, Z = front.

Both characters use the same bone names / hierarchy (BONES), so the
animation code is shared; only the joint positions differ.
"""

BONES = [
    ("root", None),
    ("pelvis", "root"),
    ("spine_01", "pelvis"),
    ("spine_02", "spine_01"),
    ("neck", "spine_02"),
    ("head", "neck"),
    ("ear_L_01", "head"),
    ("ear_L_02", "ear_L_01"),
    ("ear_R_01", "head"),
    ("ear_R_02", "ear_R_01"),
    ("upperarm_L", "spine_02"),
    ("lowerarm_L", "upperarm_L"),
    ("hand_L", "lowerarm_L"),
    ("prop_L_01", "hand_L"),
    ("prop_L_02", "prop_L_01"),
    ("upperarm_R", "spine_02"),
    ("lowerarm_R", "upperarm_R"),
    ("hand_R", "lowerarm_R"),
    ("prop_R_01", "hand_R"),
    ("prop_R_02", "prop_R_01"),
    ("thigh_L", "pelvis"),
    ("calf_L", "thigh_L"),
    ("foot_L", "calf_L"),
    ("thigh_R", "pelvis"),
    ("calf_R", "thigh_R"),
    ("foot_R", "calf_R"),
    ("tail_01", "pelvis"),
    ("tail_02", "tail_01"),
    ("tail_03", "tail_02"),
]

BONE_INDEX = {name: i for i, (name, _) in enumerate(BONES)}
BONE_PARENT = [BONE_INDEX[p] if p is not None else -1 for _, p in BONES]


def _mirror(p):
    return (-p[0], p[1], p[2])


# --------------------------------------------------------------------------
# Tan puppy (bear_hearts): both arms raised, a pink heart in each paw.
# --------------------------------------------------------------------------
TAN = {
    "key": "tan",
    "asset_name": "TanPuppy",
    "joints": {
        "root": (0.0, 0.0, 0.0),
        "pelvis": (0.0, 0.22, -0.02),
        "spine_01": (0.0, 0.33, -0.02),
        "spine_02": (0.0, 0.44, -0.02),
        "neck": (0.0, 0.535, -0.02),
        "head": (0.0, 0.60, -0.01),
        "head_top": (0.0, 0.88, -0.02),
        "ear_L_01": (0.19, 0.76, -0.05),
        "ear_L_02": (0.25, 0.82, -0.06),
        "ear_L_tip": (0.30, 0.87, -0.07),
        "ear_R_01": (-0.19, 0.77, -0.05),
        "ear_R_02": (-0.25, 0.84, -0.06),
        "ear_R_tip": (-0.30, 0.90, -0.07),
        "upperarm_L": (0.18, 0.50, 0.0),
        "lowerarm_L": (0.27, 0.59, 0.03),
        "hand_L": (0.32, 0.67, 0.06),
        "hand_L_tip": (0.35, 0.71, 0.07),
        "prop_L_01": (0.36, 0.70, 0.07),
        "prop_L_02": (0.42, 0.745, 0.08),
        "prop_L_tip": (0.47, 0.80, 0.09),
        "upperarm_R": (-0.18, 0.50, 0.0),
        "lowerarm_R": (-0.27, 0.59, 0.02),
        "hand_R": (-0.32, 0.67, 0.04),
        "hand_R_tip": (-0.35, 0.71, 0.04),
        "prop_R_01": (-0.37, 0.70, 0.04),
        "prop_R_02": (-0.445, 0.745, 0.036),
        "prop_R_tip": (-0.50, 0.80, 0.03),
        "thigh_L": (0.11, 0.21, 0.0),
        "calf_L": (0.125, 0.12, 0.01),
        "foot_L": (0.13, 0.05, 0.0),
        "foot_L_tip": (0.135, 0.02, 0.10),
        "thigh_R": (-0.13, 0.21, 0.0),
        "calf_R": (-0.15, 0.12, 0.01),
        "foot_R": (-0.155, 0.05, 0.0),
        "foot_R_tip": (-0.16, 0.02, 0.10),
        "tail_01": (0.20, 0.15, -0.19),
        "tail_02": (0.29, 0.15, -0.22),
        "tail_03": (0.36, 0.18, -0.24),
        "tail_tip": (0.41, 0.22, -0.25),
    },
    "parts": [
        {
            "name": "torso", "bones": ["pelvis", "spine_01", "spine_02", "neck"],
            "chain": ["pelvis", "spine_01", "spine_02", "neck", "head"], "blend": 0.05,
            "seeds": [
                (0.0, 0.20, 0.20), (0.0, 0.20, -0.18), (0.2, 0.25, 0.0), (-0.2, 0.25, 0.0),
                (0.0, 0.32, 0.24), (0.0, 0.32, -0.22), (0.22, 0.36, 0.0), (-0.22, 0.36, 0.0),
                (0.0, 0.44, 0.19), (0.0, 0.44, -0.19), (0.17, 0.45, 0.05), (-0.17, 0.45, 0.05),
                (0.0, 0.52, 0.17), (0.0, 0.52, -0.17), (0.19, 0.53, 0.0), (-0.19, 0.53, 0.0),
                (0.0, 0.14, 0.0),
            ],
        },
        {
            "name": "head", "bones": ["head"], "chain": ["head"], "blend": 0.0,
            "seeds": [
                (0.0, 0.70, 0.24), (0.0, 0.80, 0.16), (0.15, 0.78, 0.10), (-0.15, 0.78, 0.10),
                (0.0, 0.60, 0.20), (0.17, 0.66, 0.15), (-0.17, 0.66, 0.15),
                (0.27, 0.70, 0.0), (-0.27, 0.70, 0.0), (0.0, 0.87, -0.02), (0.0, 0.72, -0.24),
                (0.17, 0.72, -0.20), (-0.17, 0.72, -0.20), (0.12, 0.61, 0.05), (-0.12, 0.61, 0.05),
            ],
        },
        {
            "name": "ear_L", "bones": ["ear_L_01", "ear_L_02"],
            "chain": ["ear_L_01", "ear_L_02", "ear_L_tip"], "blend": 0.03,
            "seeds": [(0.27, 0.84, -0.06)],
        },
        {
            "name": "ear_R", "bones": ["ear_R_01", "ear_R_02"],
            "chain": ["ear_R_01", "ear_R_02", "ear_R_tip"], "blend": 0.03,
            "seeds": [(-0.27, 0.86, -0.06)],
        },
        {
            "name": "arm_L", "bones": ["upperarm_L", "lowerarm_L", "hand_L"],
            "chain": ["upperarm_L", "lowerarm_L", "hand_L", "hand_L_tip"], "blend": 0.03,
            "seeds": [(0.38, 0.60, 0.05), (0.30, 0.64, 0.10)],
        },
        {
            "name": "arm_R", "bones": ["upperarm_R", "lowerarm_R", "hand_R"],
            "chain": ["upperarm_R", "lowerarm_R", "hand_R", "hand_R_tip"], "blend": 0.03,
            "seeds": [(-0.38, 0.60, 0.04), (-0.30, 0.64, 0.09)],
        },
        {
            "name": "leg_L", "bones": ["thigh_L", "calf_L", "foot_L"],
            "chain": ["thigh_L", "calf_L", "foot_L", "foot_L_tip"], "blend": 0.035,
            "seeds": [(0.13, 0.04, 0.18), (0.25, 0.05, 0.05), (0.13, 0.13, 0.16)],
        },
        {
            "name": "leg_R", "bones": ["thigh_R", "calf_R", "foot_R"],
            "chain": ["thigh_R", "calf_R", "foot_R", "foot_R_tip"], "blend": 0.035,
            "seeds": [(-0.15, 0.04, 0.18), (-0.26, 0.05, 0.05), (-0.15, 0.13, 0.16)],
        },
        {
            "name": "tail", "bones": ["tail_01", "tail_02", "tail_03"],
            "chain": ["tail_01", "tail_02", "tail_03", "tail_tip"], "blend": 0.03,
            "seeds": [(0.40, 0.21, -0.25), (0.30, 0.16, -0.24)],
        },
    ],
    "hard_parts": [
        {"name": "heart_L", "bone": "prop_L_01",
         "test": lambda p, c: c == "P" and p[0] > 0.30},
        {"name": "heart_R", "bone": "prop_R_01",
         "test": lambda p, c: c == "P" and p[0] < -0.30},
    ],
}


# --------------------------------------------------------------------------
# White puppy (generated_model): left arm raised with the flower, right arm
# hanging down and out, long tail.
# --------------------------------------------------------------------------
WHITE = {
    "key": "white",
    "asset_name": "WhitePuppy",
    "joints": {
        "root": (0.0, 0.0, 0.0),
        "pelvis": (0.02, 0.17, -0.02),
        "spine_01": (0.02, 0.26, -0.02),
        "spine_02": (0.02, 0.35, -0.02),
        "neck": (0.0, 0.44, -0.02),
        "head": (0.0, 0.50, -0.01),
        "head_top": (-0.02, 0.72, -0.01),
        "ear_L_01": (0.14, 0.68, -0.03),
        "ear_L_02": (0.19, 0.73, -0.04),
        "ear_L_tip": (0.24, 0.78, -0.05),
        "ear_R_01": (-0.24, 0.66, -0.03),
        "ear_R_02": (-0.31, 0.65, -0.04),
        "ear_R_tip": (-0.37, 0.63, -0.05),
        "upperarm_L": (0.17, 0.40, 0.0),
        "lowerarm_L": (0.25, 0.46, 0.03),
        "hand_L": (0.29, 0.52, 0.06),
        "hand_L_tip": (0.31, 0.56, 0.07),
        "prop_L_01": (0.30, 0.54, 0.06),
        "prop_L_02": (0.335, 0.66, 0.11),
        "prop_L_tip": (0.35, 0.76, 0.14),
        "upperarm_R": (-0.15, 0.38, 0.0),
        "lowerarm_R": (-0.24, 0.32, 0.02),
        "hand_R": (-0.30, 0.27, 0.03),
        "hand_R_tip": (-0.33, 0.23, 0.04),
        "prop_R_01": (-0.32, 0.25, 0.04),
        "prop_R_02": (-0.34, 0.22, 0.05),
        "prop_R_tip": (-0.35, 0.19, 0.05),
        "thigh_L": (0.11, 0.16, 0.0),
        "calf_L": (0.13, 0.09, 0.01),
        "foot_L": (0.14, 0.04, 0.0),
        "foot_L_tip": (0.145, 0.015, 0.09),
        "thigh_R": (-0.12, 0.16, 0.0),
        "calf_R": (-0.15, 0.09, 0.01),
        "foot_R": (-0.17, 0.04, 0.0),
        "foot_R_tip": (-0.18, 0.015, 0.09),
        "tail_01": (-0.12, 0.12, -0.14),
        "tail_02": (-0.21, 0.10, -0.22),
        "tail_03": (-0.30, 0.08, -0.29),
        "tail_tip": (-0.38, 0.06, -0.35),
    },
    "parts": [
        {
            "name": "torso", "bones": ["pelvis", "spine_01", "spine_02", "neck"],
            "chain": ["pelvis", "spine_01", "spine_02", "neck", "head"], "blend": 0.05,
            "seeds": [
                (0.02, 0.16, 0.18), (0.02, 0.16, -0.16), (0.2, 0.20, 0.0), (-0.16, 0.20, 0.0),
                (0.02, 0.27, 0.21), (0.02, 0.27, -0.19), (0.22, 0.30, 0.0), (-0.17, 0.30, 0.0),
                (0.02, 0.37, 0.17), (0.02, 0.37, -0.16), (0.16, 0.38, 0.06), (-0.12, 0.38, 0.06),
                (0.0, 0.43, 0.12), (0.0, 0.43, -0.14), (0.0, 0.11, 0.0),
            ],
        },
        {
            "name": "head", "bones": ["head"], "chain": ["head"], "blend": 0.0,
            "seeds": [
                (-0.02, 0.56, 0.19), (-0.02, 0.66, 0.12), (0.10, 0.64, 0.08), (-0.14, 0.64, 0.08),
                (-0.02, 0.49, 0.16), (0.13, 0.54, 0.12), (-0.17, 0.54, 0.12),
                (0.22, 0.58, 0.0), (-0.26, 0.58, 0.0), (-0.02, 0.71, -0.01), (-0.02, 0.60, -0.20),
                (0.13, 0.60, -0.16), (-0.17, 0.60, -0.16), (0.08, 0.50, 0.05), (-0.12, 0.50, 0.05),
            ],
        },
        {
            "name": "ear_L", "bones": ["ear_L_01", "ear_L_02"],
            "chain": ["ear_L_01", "ear_L_02", "ear_L_tip"], "blend": 0.03,
            "seeds": [(0.21, 0.75, -0.04)],
        },
        {
            "name": "ear_R", "bones": ["ear_R_01", "ear_R_02"],
            "chain": ["ear_R_01", "ear_R_02", "ear_R_tip"], "blend": 0.03,
            "seeds": [(-0.33, 0.65, -0.04)],
        },
        {
            "name": "arm_L", "bones": ["upperarm_L", "lowerarm_L", "hand_L"],
            "chain": ["upperarm_L", "lowerarm_L", "hand_L", "hand_L_tip"], "blend": 0.03,
            "seeds": [(0.33, 0.50, 0.04), (0.29, 0.53, 0.10)],
        },
        {
            "name": "arm_R", "bones": ["upperarm_R", "lowerarm_R", "hand_R"],
            "chain": ["upperarm_R", "lowerarm_R", "hand_R", "hand_R_tip"], "blend": 0.035,
            "seeds": [(-0.33, 0.25, 0.03), (-0.28, 0.30, 0.08), (-0.25, 0.27, -0.04)],
        },
        {
            "name": "leg_L", "bones": ["thigh_L", "calf_L", "foot_L"],
            "chain": ["thigh_L", "calf_L", "foot_L", "foot_L_tip"], "blend": 0.035,
            "seeds": [(0.14, 0.03, 0.16), (0.24, 0.04, 0.04), (0.14, 0.10, 0.14)],
        },
        {
            "name": "leg_R", "bones": ["thigh_R", "calf_R", "foot_R"],
            "chain": ["thigh_R", "calf_R", "foot_R", "foot_R_tip"], "blend": 0.035,
            "seeds": [(-0.18, 0.03, 0.16), (-0.28, 0.04, 0.04), (-0.17, 0.10, 0.14)],
        },
        {
            "name": "tail", "bones": ["tail_01", "tail_02", "tail_03"],
            "chain": ["tail_01", "tail_02", "tail_03", "tail_tip"], "blend": 0.03,
            "seeds": [(-0.36, 0.065, -0.33), (-0.27, 0.085, -0.27), (-0.18, 0.105, -0.19)],
        },
    ],
    "hard_parts": [
        {"name": "flower_head", "bone": "prop_L_02",
         "test": lambda p, c: p[0] > 0.255 and p[1] > 0.645 and p[2] > 0.07 and c != "W"},
        {"name": "flower_stem", "bone": "prop_L_01",
         "test": lambda p, c: c == "G" and not (p[0] > 0.255 and p[1] > 0.645 and p[2] > 0.07)},
    ],
}

CHARACTERS = {"tan": TAN, "white": WHITE}

PART_COLORS = {
    "torso": (90, 150, 255), "head": (255, 200, 80), "ear_L": (255, 120, 40), "ear_R": (220, 90, 30),
    "arm_L": (90, 230, 120), "arm_R": (40, 180, 90), "leg_L": (200, 110, 255), "leg_R": (150, 70, 220),
    "tail": (255, 90, 160), "heart_L": (255, 60, 60), "heart_R": (200, 30, 30),
    "flower_head": (255, 240, 60), "flower_stem": (60, 200, 60),
}
