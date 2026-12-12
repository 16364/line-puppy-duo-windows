"""The 13 pet animations, authored procedurally on the shared puppy skeleton.

Every animation is a function  fn(t, cfg) -> pose  where t is the time in
seconds inside one loop (0 <= t < loop).  All motions use integer harmonics
of the loop phase, so the loops are seamless.  The states mirror the 13
PuppyState values of the desktop pet (Idle, Walk, Happy, Eat, Sleep, Dragged,
Talking, Dizzy, Signature, Jump, Spin, Wave, Laugh) and their durations in
PetAnimator.DefaultDuration().

Rotation conventions (glTF world, bind pose): X = character's left, Y = up,
Z = front.  See rig_pose.euler_quat for the composition order.
"""
import math

TAU = math.pi * 2.0


class Loop:
    """Phase helpers for one loop of the given length."""

    def __init__(self, t, length):
        self.t = t
        self.u = (t / length) % 1.0
        self.phase = TAU * self.u

    def s(self, k=1, lag=0.0):
        return math.sin(k * self.phase - lag)

    def c(self, k=1, lag=0.0):
        return math.cos(k * self.phase - lag)

    @staticmethod
    def bump(u, a, b):
        if u <= a or u >= b:
            return 0.0
        return math.sin(math.pi * (u - a) / (b - a)) ** 2


def _side(side):
    return 1.0 if side == "L" else -1.0


def arm(pose, side, raise_=0.0, fwd=0.0, twist=0.0, elbow=0.0, hand=0.0):
    """raise_: lift the arm sideways/up, fwd: swing forward, elbow/hand: bend in the frontal plane."""
    g = _side(side)
    pose["upperarm_" + side] = (-fwd, twist * g, raise_ * g)
    if elbow or hand:
        pose["lowerarm_" + side] = (0.0, 0.0, elbow * g)
    if hand:
        pose["hand_" + side] = (0.0, 0.0, hand * g)


def leg(pose, side, fwd=0.0, knee=0.0, toes=0.0, out=0.0):
    """fwd: swing the leg forward, knee: fold the lower leg back, toes: tip the foot down."""
    g = _side(side)
    pose["thigh_" + side] = (-fwd, 0.0, out * g)
    pose["calf_" + side] = (knee, 0.0, 0.0)
    pose["foot_" + side] = (fwd - knee + toes, 0.0, 0.0)


def tail(pose, lp, wag=0.0, k=2, lag=0.6, lift=0.0):
    pose["tail_01"] = (-lift, wag * lp.s(k), 0.0)
    pose["tail_02"] = (-lift * 0.5, wag * 1.15 * lp.s(k, lag), 0.0)
    pose["tail_03"] = (0.0, wag * 1.3 * lp.s(k, 2.0 * lag), 0.0)


def ears(pose, lp, flap=0.0, k=2, lag=0.5, back=0.0):
    a = flap * lp.s(k, lag)
    b = back
    pose["ear_L_01"] = (b, 0.0, a)
    pose["ear_R_01"] = (b, 0.0, -a)
    pose["ear_L_02"] = (b * 0.6, 0.0, a * 0.7)
    pose["ear_R_02"] = (b * 0.6, 0.0, -a * 0.7)


def props(pose, lp, shake=0.0, k=4, lag=0.9):
    g = shake * lp.s(k, lag)
    pose["prop_L_01"] = (0.0, 0.0, g)
    pose["prop_R_01"] = (0.0, 0.0, -g)


def leg_drop(cfg, deg):
    """How much the legs shorten when both segments fold by deg (thigh fwd, calf back)."""
    j = cfg["joints"]
    l1 = math.sqrt(sum((j["thigh_L"][i] - j["calf_L"][i]) ** 2 for i in range(3)))
    l2 = math.sqrt(sum((j["calf_L"][i] - j["foot_L"][i]) ** 2 for i in range(3)))
    return (l1 + l2) * (1.0 - math.cos(math.radians(deg)))


def is_tan(cfg):
    return cfg["key"] == "tan"


# --------------------------------------------------------------------------
def idle(t, cfg):
    lp = Loop(t, 3.4)
    b = lp.s(1)
    pose = {
        "pelvis.pos": (0.0, -0.003 * b, 0.0),
        "spine_01": (-1.2 * b, 0.0, 0.0),
        "spine_02": (-1.5 * b, 0.0, 0.0),
        "neck": (1.0 * b, 0.0, 0.0),
        "head": (1.2 * b, 2.0 * lp.s(1, 1.0), 3.0 * lp.s(1, 0.4)),
    }
    sway = 2.0 * lp.s(1, 2.0)
    arm(pose, "L", raise_=sway)
    if is_tan(cfg):
        arm(pose, "R", raise_=sway)
    else:
        arm(pose, "R", fwd=2.0 * lp.s(1, 0.7))
    tail(pose, lp, wag=12.0, k=2)
    ears(pose, lp, flap=3.0, k=1, back=-2.0 * b)
    return pose


def walk(t, cfg):
    lp = Loop(t, 1.4)
    s1 = lp.s(1)
    c1 = lp.c(1)
    pose = {
        "pelvis": (0.0, 3.0 * s1, 4.0 * c1),
        "pelvis.pos": (0.0, 0.012 * (abs(c1) - 0.6), 0.0),
        "spine_01": (2.0, -2.0 * s1, -3.0 * c1),
        "spine_02": (2.0, -2.0 * s1, -3.0 * c1),
        "head": (3.0 * abs(s1), 2.0 * s1, 1.5 * c1),
    }
    leg(pose, "L", fwd=24.0 * s1, knee=30.0 * max(0.0, c1), toes=8.0 * max(0.0, -s1))
    leg(pose, "R", fwd=-24.0 * s1, knee=30.0 * max(0.0, -c1), toes=8.0 * max(0.0, s1))
    if is_tan(cfg):
        arm(pose, "L", fwd=-7.0 * s1, raise_=2.0 * c1)
        arm(pose, "R", fwd=7.0 * s1, raise_=2.0 * c1)
    else:
        arm(pose, "L", fwd=-5.0 * s1, raise_=2.0 * c1)
        arm(pose, "R", fwd=12.0 * s1)
    tail(pose, lp, wag=14.0, k=2)
    ears(pose, lp, flap=4.0, k=2, back=-4.0 - 3.0 * lp.c(2))
    return pose


def happy(t, cfg):
    lp = Loop(t, 1.2)
    hop = abs(lp.s(2))
    pose = {
        "pelvis": (0.0, 0.0, 5.0 * lp.s(1)),
        "pelvis.pos": (0.0, 0.022 * hop - 0.006, 0.0),
        "spine_01": (0.0, 0.0, 4.0 * lp.s(1, 0.4)),
        "spine_02": (-3.0, 0.0, 4.0 * lp.s(1, 0.8)),
        "head": (-4.0, 0.0, 8.0 * lp.s(1, 1.2)),
    }
    pump = 9.0 * lp.s(2, 0.3)
    arm(pose, "L", raise_=pump)
    if is_tan(cfg):
        arm(pose, "R", raise_=pump)
    else:
        arm(pose, "R", fwd=8.0 * lp.s(2))
    leg(pose, "L", fwd=8.0 * (1.0 - hop), knee=16.0 * (1.0 - hop))
    leg(pose, "R", fwd=8.0 * (1.0 - hop), knee=16.0 * (1.0 - hop))
    tail(pose, lp, wag=20.0, k=4)
    ears(pose, lp, flap=8.0, k=4, back=-6.0 * lp.s(4))
    props(pose, lp, shake=5.0, k=4)
    return pose


def eat(t, cfg):
    lp = Loop(t, 1.6)
    dip = lp.s(2)
    pose = {
        "pelvis": (4.0, 0.0, 0.0),
        "pelvis.pos": (0.0, -0.012 - 0.008 * dip, 0.0),
        "spine_01": (8.0 + 2.0 * dip, 0.0, 0.0),
        "spine_02": (6.0 + 2.0 * dip, 0.0, 0.0),
        "neck": (4.0, 0.0, 0.0),
        "head": (10.0 + 5.0 * dip, 0.0, 0.0),
    }
    if is_tan(cfg):
        arm(pose, "L", fwd=10.0, raise_=-4.0)
        arm(pose, "R", fwd=10.0, raise_=-4.0)
    else:
        arm(pose, "L", raise_=-6.0, fwd=4.0)
        arm(pose, "R", fwd=10.0)
    tail(pose, lp, wag=8.0, k=2)
    ears(pose, lp, flap=2.0, k=2, back=12.0 + 4.0 * dip)
    return pose


def sleep(t, cfg):
    lp = Loop(t, 5.4)
    b = lp.s(1)
    fold = 22.0
    pose = {
        "pelvis.pos": (0.0, -leg_drop(cfg, fold) - 0.002 * b, 0.0),
        "spine_01": (10.0 + 1.5 * b, 0.0, 0.0),
        "spine_02": (8.0 + 1.5 * b, 0.0, 0.0),
        "spine_02.scale": (1.0 + 0.015 * b,) * 3,
        "neck": (5.0, 0.0, 0.0),
        "head": (12.0 + 2.0 * b, 0.0, 6.0),
    }
    leg(pose, "L", fwd=fold, knee=2.0 * fold)
    leg(pose, "R", fwd=fold, knee=2.0 * fold)
    if is_tan(cfg):
        arm(pose, "L", raise_=-14.0 + 1.5 * b)
        arm(pose, "R", raise_=-14.0 + 1.5 * b)
    else:
        arm(pose, "L", raise_=-14.0 + 1.5 * b)
        arm(pose, "R", fwd=4.0)
    tail(pose, lp, wag=2.0, k=1)
    ears(pose, lp, flap=0.0, back=14.0 + 2.0 * b)
    return pose


def dragged(t, cfg):
    lp = Loop(t, 1.2)
    pose = {
        "pelvis": (0.0, 0.0, 3.0 * lp.s(1, 0.5)),
        "spine_02": (0.0, 0.0, 2.0 * lp.s(1, 1.0)),
        "head": (-4.0, 0.0, 5.0 * lp.s(1, 1.5)),
    }
    leg(pose, "L", fwd=6.0 + 9.0 * lp.s(1), knee=14.0 + 6.0 * lp.s(1, 0.8), toes=12.0)
    leg(pose, "R", fwd=6.0 - 9.0 * lp.s(1), knee=14.0 - 6.0 * lp.s(1, 0.8), toes=12.0)
    lift = 8.0 + 5.0 * lp.s(1, 0.8)
    arm(pose, "L", raise_=lift)
    if is_tan(cfg):
        arm(pose, "R", raise_=lift)
    else:
        arm(pose, "R", raise_=20.0 + 6.0 * lp.s(1, 0.8))
    tail(pose, lp, wag=14.0, k=1, lift=10.0)
    ears(pose, lp, flap=6.0, k=2, back=-10.0)
    return pose


def talking(t, cfg):
    lp = Loop(t, 1.2)
    nod = lp.s(4)
    pose = {
        "pelvis.pos": (0.0, 0.003 * nod, 0.0),
        "spine_02": (1.5 * nod, 0.0, 0.0),
        "head": (3.0 + 4.0 * nod, 5.0 * lp.s(1, 2.0), 4.0 * lp.s(1, 0.5)),
    }
    lift = 3.0 * lp.s(2)
    arm(pose, "L", raise_=lift)
    if is_tan(cfg):
        arm(pose, "R", raise_=lift)
    else:
        arm(pose, "R", fwd=5.0 * lp.s(2))
    tail(pose, lp, wag=10.0, k=2)
    ears(pose, lp, flap=3.0, k=4, lag=0.8)
    props(pose, lp, shake=2.0, k=4, lag=0.4)
    return pose


def dizzy(t, cfg):
    lp = Loop(t, 1.5)
    pose = {
        "pelvis": (4.0 * lp.c(1), 0.0, 6.0 * lp.s(1)),
        "pelvis.pos": (0.012 * lp.s(1), 0.0, 0.008 * lp.c(1)),
        "spine_01": (0.0, 0.0, 3.0 * lp.s(1, 0.5)),
        "head": (7.0 * lp.c(1, 1.0), 8.0 * lp.s(1, 1.5), 10.0 * lp.s(1, 1.0)),
    }
    droop = -6.0 + 4.0 * lp.s(1, 1.2)
    arm(pose, "L", raise_=droop)
    arm(pose, "R", raise_=droop)
    tail(pose, lp, wag=16.0, k=1, lag=0.8)
    ears(pose, lp, flap=6.0, k=1, lag=1.8)
    return pose


def signature(t, cfg):
    lp = Loop(t, 1.4)
    if is_tan(cfg):
        beat = lp.s(4)
        lift = abs(lp.s(2))
        pose = {
            "pelvis.pos": (0.0, 0.012 * lift, 0.0),
            "spine_02": (-5.0 + 2.0 * lift, 0.0, 0.0),
            "head": (-5.0, 0.0, 8.0 * lp.s(1)),
        }
        arm(pose, "L", raise_=10.0 + 5.0 * beat, fwd=8.0, elbow=6.0 * beat, hand=5.0 * lp.s(4, 0.6))
        arm(pose, "R", raise_=10.0 + 5.0 * beat, fwd=8.0, elbow=6.0 * beat, hand=5.0 * lp.s(4, 0.6))
        up_l = max(0.0, lp.s(1))
        up_r = max(0.0, -lp.s(1))
        leg(pose, "L", fwd=18.0 * up_l, knee=36.0 * up_l)
        leg(pose, "R", fwd=18.0 * up_r, knee=36.0 * up_r)
        props(pose, lp, shake=6.0, k=4)
    else:
        sway = lp.s(1)
        wave = lp.s(2)
        pose = {
            "pelvis": (0.0, 0.0, 5.0 * sway),
            "pelvis.pos": (0.0, 0.008 * abs(wave), 0.0),
            "spine_01": (0.0, 0.0, 4.0 * lp.s(1, 0.4)),
            "head": (-4.0, 0.0, 8.0 * lp.s(1, 0.8)),
        }
        arm(pose, "L", raise_=14.0 + 4.0 * wave, elbow=10.0 * wave, hand=8.0 * lp.s(2, 0.7))
        pose["prop_L_01"] = (0.0, 0.0, 8.0 * lp.s(2, 1.2))
        pose["prop_L_02"] = (0.0, 0.0, 6.0 * lp.s(2, 1.6))
        arm(pose, "R", raise_=12.0 + 6.0 * lp.s(1, 0.5))
    tail(pose, lp, wag=22.0, k=4)
    ears(pose, lp, flap=6.0, k=4)
    return pose


def jump(t, cfg):
    lp = Loop(t, 0.75)
    u = lp.u
    height = 0.19 if is_tan(cfg) else 0.17
    v = (u - 0.18) / 0.54
    air = 4.0 * v * (1.0 - v) if 0.0 < v < 1.0 else 0.0
    crouch = Loop.bump(u, 0.0, 0.20) + 0.8 * Loop.bump(u, 0.70, 1.0)
    stretch = Loop.bump(u, 0.16, 0.38)
    sy = 1.0 - 0.07 * crouch + 0.05 * stretch
    sxz = 1.0 / math.sqrt(sy)
    pose = {
        "pelvis.pos": (0.0, height * air - 0.035 * crouch, 0.0),
        "pelvis.scale": (sxz, sy, sxz),
        "spine_01": (8.0 * crouch - 6.0 * air, 0.0, 0.0),
        "head": (6.0 * crouch - 8.0 * air, 0.0, 0.0),
    }
    fwd = 22.0 * crouch + 30.0 * air
    knee = 44.0 * crouch + 50.0 * air
    leg(pose, "L", fwd=fwd, knee=knee, toes=18.0 * air)
    leg(pose, "R", fwd=fwd, knee=knee, toes=18.0 * air)
    lift = 16.0 * air - 6.0 * crouch
    arm(pose, "L", raise_=lift)
    if is_tan(cfg):
        arm(pose, "R", raise_=lift)
    else:
        arm(pose, "R", raise_=25.0 * air - 4.0 * crouch)
    launch = Loop.bump(u, 0.14, 0.42)
    fall = Loop.bump(u, 0.44, 0.82)
    ears(pose, lp, flap=0.0, back=10.0 * launch - 15.0 * fall)
    tail(pose, lp, wag=0.0, lift=15.0 * air - 6.0 * crouch)
    return pose


def spin(t, cfg):
    lp = Loop(t, 1.1)
    hop = math.sin(math.pi * lp.u) ** 2
    pose = {
        "root": (0.0, 360.0 * lp.u, 0.0),
        "pelvis.pos": (0.0, 0.018 * hop, 0.0),
        "head": (0.0, 0.0, 6.0 * lp.s(1)),
    }
    leg(pose, "L", fwd=10.0 * hop, knee=20.0 * hop)
    leg(pose, "R", fwd=10.0 * hop, knee=20.0 * hop)
    arm(pose, "L", raise_=10.0)
    arm(pose, "R", raise_=10.0)
    ears(pose, lp, flap=0.0, back=-12.0 * hop)
    tail(pose, lp, wag=0.0, lift=8.0 * hop)
    pose["tail_01"] = (0.0, -20.0 * hop, 0.0)
    return pose


def wave(t, cfg):
    lp = Loop(t, 1.2)
    w = lp.s(2)
    pose = {
        "pelvis": (0.0, 0.0, -3.0),
        "spine_02": (0.0, 0.0, 3.0 * lp.s(1)),
        "head": (0.0, -6.0, 8.0),
    }
    if is_tan(cfg):
        arm(pose, "R", raise_=6.0 + 12.0 * w, elbow=10.0 * lp.s(2, 0.6), hand=8.0 * lp.s(2, 1.2))
        arm(pose, "L", raise_=-4.0)
        pose["prop_R_01"] = (0.0, 0.0, -6.0 * lp.s(2, 1.8))
    else:
        arm(pose, "R", raise_=38.0 + 12.0 * w, elbow=10.0 * lp.s(2, 0.6), hand=8.0 * lp.s(2, 1.2))
        arm(pose, "L", raise_=-3.0)
    tail(pose, lp, wag=16.0, k=2)
    ears(pose, lp, flap=5.0, k=2)
    return pose


def laugh(t, cfg):
    lp = Loop(t, 1.3)
    b = lp.s(3)
    ab = abs(b)
    pose = {
        "pelvis": (-3.0, 0.0, 0.0),
        "pelvis.pos": (0.0, 0.014 * ab - 0.004, 0.0),
        "spine_01": (-6.0 + 2.0 * b, 0.0, 0.0),
        "spine_02": (-8.0 + 2.0 * lp.s(3, 0.5), 0.0, 0.0),
        "head": (-14.0 + 5.0 * lp.s(3, 1.0), 0.0, 4.0 * lp.s(1)),
    }
    lift = 5.0 * b
    arm(pose, "L", raise_=lift)
    if is_tan(cfg):
        arm(pose, "R", raise_=lift)
    else:
        arm(pose, "R", fwd=6.0 * b)
    leg(pose, "L", fwd=8.0 * (1.0 - ab), knee=16.0 * (1.0 - ab))
    leg(pose, "R", fwd=8.0 * (1.0 - ab), knee=16.0 * (1.0 - ab))
    tail(pose, lp, wag=20.0, k=6)
    ears(pose, lp, flap=6.0, k=6)
    props(pose, lp, shake=4.0, k=6)
    return pose


# name -> (state, loop seconds, loops, sprite frames, fps target, function)
ANIMS = {
    "Idle":      dict(fn=idle, loop=3.4, loops=1, frames=24),
    "Walk":      dict(fn=walk, loop=1.4, loops=5, frames=20),
    "Happy":     dict(fn=happy, loop=1.2, loops=2, frames=18),
    "Eat":       dict(fn=eat, loop=1.6, loops=2, frames=18),
    "Sleep":     dict(fn=sleep, loop=5.4, loops=1, frames=16),
    "Dragged":   dict(fn=dragged, loop=1.2, loops=1, frames=14),
    "Talking":   dict(fn=talking, loop=1.2, loops=1, frames=18),
    "Dizzy":     dict(fn=dizzy, loop=1.5, loops=2, frames=18),
    "Signature": dict(fn=signature, loop=1.4, loops=2, frames=21),
    "Jump":      dict(fn=jump, loop=0.75, loops=2, frames=18),
    "Spin":      dict(fn=spin, loop=1.1, loops=2, frames=22),
    "Wave":      dict(fn=wave, loop=1.2, loops=2, frames=18),
    "Laugh":     dict(fn=laugh, loop=1.3, loops=2, frames=20),
}

ORDER = ["Idle", "Walk", "Happy", "Eat", "Sleep", "Dragged", "Talking", "Dizzy",
         "Signature", "Jump", "Spin", "Wave", "Laugh"]


def duration(name):
    a = ANIMS[name]
    return a["loop"] * a["loops"]


if __name__ == "__main__":
    for name in ORDER:
        a = ANIMS[name]
        print("%-10s loop %.2fs x%d = %.2fs  %d sprite frames (%.1f fps)" % (
            name, a["loop"], a["loops"], duration(name), a["frames"], a["frames"] / a["loop"]))
    print("sprite frames per character:", sum(ANIMS[n]["frames"] for n in ORDER))
